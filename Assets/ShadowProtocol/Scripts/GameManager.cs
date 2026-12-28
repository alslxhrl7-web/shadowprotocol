using System;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 게임 흐름(타이틀 → 브리핑 → 플레이 ⇄ 일시정지 → 결과), 승패 판정, 기록(시간·발각·기절), 체크포인트 재시작.
    /// 화면은 GameUI(uGUI)가 이 상태를 읽어 그린다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class GameManager : MonoBehaviour
    {
        public enum Result { Playing, Won, Lost }
        public enum MissionPhase { Infiltrate, Extract }
        public enum FlowState { Title, Briefing, Playing, Paused, Result }

        public static GameManager Instance { get; private set; }
        public static bool IsOver => Instance != null && Instance.result != Result.Playing;
        /// <summary>경비 AI·플레이어 입력이 돌아가는 중(타이틀·브리핑·일시정지·결과에서는 false)</summary>
        public static bool GameplayActive => Instance == null || (Instance.Flow == FlowState.Playing && Instance.result == Result.Playing && !Instance.ChoiceOpen);

        public static event Action PlayBegan;
        public static event Action<FlowState> FlowChanged;

        public PlayerController player;
        public PlayerTools tools;
        [Tooltip("NavMesh 데이터가 비어 있으면 시작 시 다시 굽는다")]
        public NavMeshSurface[] surfaces;
        [Tooltip("기록 회수 후 탈출 지점까지 돌아가야 성공")]
        public bool requireExtraction = true;
        [Tooltip("이 시간 안에 끝내면 시간 감점 없음(초)")]
        public float parTime = 210f;
        public float resultDelay = 1.6f;

        public FlowState Flow { get; private set; } = FlowState.Title;
        public MissionPhase Phase { get; private set; } = MissionPhase.Infiltrate;
        public Result CurrentResult => result;
        public float Elapsed { get; private set; }
        /// <summary>경보(!) 발생 횟수(동시에 여러 명이 경보여도 한 번)</summary>
        public int Detections { get; private set; }
        public int Knockouts { get; private set; }
        /// <summary>근접전에서 쓰러뜨린 경비(암살 기절과 따로 센다)</summary>
        public int CombatKnockouts { get; private set; }
        /// <summary>전투에서 받은 피해 합계(점수 벌칙)</summary>
        public float CombatDamage { get; private set; }
        public string CaughtBy { get; private set; }
        /// <summary>시험 기록용: 쓰러짐 동작 시간(초), 실패한 시각(실제 시간)</summary>
        public float FallSeconds { get; private set; }
        public float LostAt { get; private set; } = -1f;
        /// <summary>실패 사유 동사("붙잡힘" / "쓰러짐")</summary>
        public string LostReason { get; private set; }
        public bool HasData => Phase == MissionPhase.Extract || result == Result.Won;
        public bool StartedFromCheckpoint { get; private set; }
        public string Banner => bannerTimer > 0f ? banner : null;
        public float BannerTimer => bannerTimer;

        public string CurrentObjective
        {
            get
            {
                if (result == Result.Won) return "임무 완료";
                if (Phase == MissionPhase.Extract) return !Chapters.ChapterRunner.IsFinal ? Chapters.NightLayout.ReturnText(Chapters.ChapterRunner.Active) : "탈출: 서쪽 부두의 오토바이(녹색 표시)로 복귀";
                if (!Chapters.ChapterRunner.IsFinal) return Chapters.ChapterRunner.ObjectiveText; // 2026-12-16 사흘 밤: 첫째·둘째 밤 목표
                return "목표: 금고의 사고 원본 기록을 회수하라"; // 어디인지는 화면 표시 · 아래 줄(ObjectiveMarker)
            }
        }

        Result result = Result.Playing;
        string banner;
        float bannerTimer;
        float resultTimer = -1f;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (surfaces != null)
            {
                foreach (var s in surfaces)
                    if (s != null && s.navMeshData == null) s.BuildNavMesh();
            }
            GuardAI.StateChanged += OnGuardStateChanged;
        }

        void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (tools == null && player != null) tools = player.GetComponent<PlayerTools>();
            if (Session.Started) BeginPlay();
            else if (Chapters.ChapterRunner.ConsumeBriefingRequest()) SetFlow(FlowState.Briefing); // 결과 화면 「다음 밤」
            else SetFlow(FlowState.Title);
        }

        void OnDestroy()
        {
            GuardAI.StateChanged -= OnGuardStateChanged;
            if (Instance == this) Instance = null;
        }

        void SetFlow(FlowState f)
        {
            Flow = f;
            bool playing = f == FlowState.Playing;
            if (player != null) player.InputEnabled = playing && result == Result.Playing;
            Time.timeScale = f == FlowState.Paused ? 0f : 1f;
            AudioListener.pause = f == FlowState.Paused;
            ThirdPersonCamera.LockCursor(playing && result == Result.Playing);
            FlowChanged?.Invoke(f);
        }

        // ---------------- 흐름 ----------------

        public void OpenBriefing() { if (Flow == FlowState.Title) SetFlow(FlowState.Briefing); }
        public void BackToTitleScreen() { if (Flow == FlowState.Briefing) { TutorialStage.CancelPractice(); SetFlow(FlowState.Title); } }

        /// <summary>브리핑에서 작전 시작</summary>
        public void StartMission()
        {
            Session.Started = true;
            BeginPlay();
        }

        void BeginPlay()
        {
            StartedFromCheckpoint = false;
            if (CheckpointData.Has && player != null)
            {
                StartedFromCheckpoint = true;
                var cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(CheckpointData.Position, Quaternion.Euler(0f, CheckpointData.Yaw, 0f));
                if (cc != null) cc.enabled = true;
                if (CheckpointData.Extract) Phase = MissionPhase.Extract;
                Elapsed = CheckpointData.Elapsed;
                Detections = CheckpointData.Detections;
                CombatDamage = CheckpointData.CombatDamage;
                if (tools != null) tools.Throwables = CheckpointData.Throwables;
                ShowBanner("체크포인트에서 재시작: " + CheckpointData.Label, 3f);
                CheckpointData.CountRetry();
            }
            KillLedger.Reset(); if (StartedFromCheckpoint) { KillLedger.Carry(CheckpointData.Kills, CheckpointData.Knockouts); GuardAI.BlindUntil = Time.time + GuardAI.CheckpointBlindSeconds; } else GuardAI.BlindUntil = 0f; // 2026-12-25 Fable 3차 5번 · 버그. 어디서 시작하든 경비가 모두 다시 서 있으므로 장부도 비운다(체크포인트의 수를 되살렸더니 같은 경비가 두 번 세어지고 다음 밤 명단과 어긋났다)
            PlayerBehaviorLog.Attempts++;
            SetFlow(FlowState.Playing);
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            if (tpc != null && player != null) tpc.SnapBehindPlayer();
            PlayBegan?.Invoke();
            Debug.Log($"[ShadowProtocol] 시도 #{PlayerBehaviorLog.Attempts} 시작" + (StartedFromCheckpoint ? $" (체크포인트: {CheckpointData.Label})" : ""));
        }

        public void Pause()
        {
            if (Flow == FlowState.Playing && result == Result.Playing) SetFlow(FlowState.Paused);
        }

        /// <summary>자동 시험 사진용(-autotest-ui): 플레이 중에 브리핑 화면을 잠깐 띄웠다가(open) 다시 플레이로</summary>
        public void BriefingForCapture(bool open) => SetFlow(open ? FlowState.Briefing : FlowState.Playing);

        public void Resume()
        {
            if (Flow == FlowState.Paused) SetFlow(FlowState.Playing);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (bannerTimer > 0f) bannerTimer -= dt;

            bool pauseKey = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
            switch (Flow)
            {
                case FlowState.Playing:
                    if (result == Result.Playing)
                    {
                        Elapsed += Time.deltaTime;
                        if (pauseKey)
                        {
                            if (GameUI.Instance != null && GameUI.Instance.PuzzleOpen) GameUI.Instance.ClosePuzzle();
                            else if (!ChoiceOpen) Pause(); // 결말 선택 중에 멈췄다 돌아오면 마우스가 잠겨 단추를 못 눌렀다
                        }
                    }
                    // 결말 장면 중에는 아무 키나 길게 누르면 건너뛰기라, R로 다시 시작하지 않는다
                    if (Input.GetKeyDown(KeyCode.R) && !EndingCinematics.Playing && result != Result.Won) Restart(); // 성공 직후(결과 화면 전)에 누르면 그 밤 성공이 사라졌다
                    break;
                case FlowState.Paused:
                    if (pauseKey) Resume();
                    break;
                case FlowState.Result:
                    if (Input.GetKeyDown(KeyCode.R)) Restart();
                    break;
            }

            if (resultTimer >= 0f)
            {
                resultTimer -= dt;
                if (resultTimer < 0f) SetFlow(FlowState.Result);
            }
        }

        // ---------------- 판정 ----------------

        void OnGuardStateChanged(GuardAI g, GuardState prev, GuardState next)
        {
            if (result != Result.Playing || next != GuardState.Alert || prev == GuardState.Alert) return;
            if (TutorialStage.Active) return; // 연습 상대에게 들킨 것은 발각 수에 넣지 않는다
            foreach (var o in GuardAI.All)
                if (o != g && o.State == GuardState.Alert && !o.IsKnockedOut) return;
            Detections++;
            // 2026-12-26 Fable 6차 1번: 발각 순간 0.3초 안에 주인공 등 뒤에서 발견한 경비 쪽을 보는 어깨 너머 화면으로
            if (player != null && g != null)
            {
                Vector3 d = g.transform.position - player.transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.04f) ThirdPersonCamera.RecenterBehind(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0.3f);
            }
        }

        public void RegisterKnockout() { Knockouts++; }
        /// <summary>2026-12-27 10차: 기본 조작 연습이 끝나면 그동안 흐른 시간 · 발각 · 쓰러뜨린 수 · 받은 피해를 연습 전 값으로 되돌린다</summary>
        public void RestoreRunStats(float elapsed, int detections, int knockouts, int combatKnockouts, float combatDamage)
        { Elapsed = elapsed; Detections = detections; Knockouts = knockouts; CombatKnockouts = combatKnockouts; CombatDamage = combatDamage; }
        public void RegisterCombatKnockout() { CombatKnockouts++; }
        public void RegisterCombatDamage(float d) { CombatDamage += d; }

        /// <summary>경비 시야 외의 발각(레이저 경보 등)</summary>
        public void RegisterDetection(string reason)
        {
            if (result != Result.Playing) return;
            Detections++;
            ShowBanner("경보! " + reason, 2.5f);
        }

        /// <summary>퍼즐 힌트 등 시간 패널티</summary>
        public void AddTimePenalty(float seconds)
        {
            Elapsed += seconds;
            ShowBanner($"힌트 사용: 시간 +{seconds:0}초, 소음 발생", 2.5f);
        }

        /// <summary>전투 컴포넌트가 없을 때의 예전 실패(붙잡힘)</summary>
        public void PlayerCaught(GuardAI guard) => Lose(guard, "붙잡힘", "발각! {0}에게 붙잡혔다");
        /// <summary>근접전에서 체력 0</summary>
        public void PlayerDefeated(GuardAI guard) => Lose(guard, "쓰러짐", "{0}에게 쓰러졌다");

        void Lose(GuardAI guard, string reason, string bannerFormat)
        {
            if (result != Result.Playing) return;
            if (TutorialStage.HandleLose(guard, reason)) return; // 2026-12-27 10차: 연습 중 실패는 결과 화면 대신 그 단계를 바로 다시
            result = Result.Lost;
            CaughtBy = guard != null ? guard.callSign : "경비병";
            LostReason = reason;
            if (player != null) player.InputEnabled = false;
            ThirdPersonCamera.LockCursor(false);
            resultTimer = resultDelay;
            // 2026-12-25 Fable 블라인드 평가 7번 「주인공이 쓰러지는 동작 1초 뒤 실패 화면」: 체력이 다해 쓰러지면 쓰러짐 동작을 틀고, 다 쓰러진 뒤 1초에 결과 화면
            if (reason == "쓰러짐" && player != null) { FallSeconds = PlayerFall.Play(player); resultTimer = FallSeconds + 1f; }
            LostAt = Time.unscaledTime;
            ShowBanner(string.Format(bannerFormat, CaughtBy), resultDelay + 0.5f);
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.failSting, 0.9f);
            Debug.Log($"[ShadowProtocol] 실패: {CaughtBy}에게 {reason} ({Elapsed:0.0}s)");
        }

        public void PlayerReachedGoal()
        {
            if (result != Result.Playing || Phase == MissionPhase.Extract) return;
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.dataJingle, 0.9f);
            if (player != null) VarcoSound.PlayAt("vault_door", player.transform.position + player.transform.forward * 1.2f, 0.9f, 2f, 18f, 0f);
            if (requireExtraction)
            {
                Phase = MissionPhase.Extract;
                ShowBanner("기록 회수!  곧 수색조가 홀을 뒤진다 — 서쪽 부두의 오토바이(녹색 표시)로 탈출하라", 5f);
                Debug.Log($"[ShadowProtocol] 기록 회수 → 탈출 단계 ({Elapsed:0.0}s)");
                return;
            }
            Win();
        }

        /// <summary>2026-12-16 사흘 밤: 첫째·둘째 밤 목표(기록판 · 열쇠)를 이뤘다 → 부두로 복귀 단계</summary>
        public void ChapterGoalReached(string bannerText)
        {
            if (result != Result.Playing || Phase == MissionPhase.Extract) return;
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.dataJingle, 0.9f);
            Phase = MissionPhase.Extract;
            ShowBanner(bannerText, 5f);
            Debug.Log($"[ShadowProtocol] 밤 목표 완료 → 복귀 단계 ({Elapsed:0.0}s)");
        }

        // 결말 선택(2026-12-11, STORY.md 5판): 탈출 지점에서 기록을 마더에게 맡길지(1) 모두에게 공개할지(2) 고른다
        // 6판(2026-12-14): 여기에 죽인 수가 얹힌다 — KillLedger.Kills 0명이면 「유령」, 1명 이상이면 「피의 밤」(StoryDirector.ToneTitle)
        /// <summary>0 = 아직 없음, 1 = 돌려줄 곳으로(마더에게 맡긴다), 2 = 모두가 보는 곳으로(모두에게 공개한다)</summary>
        public int Ending { get; private set; }
        public bool ChoiceOpen { get; private set; }

        public void PlayerExtracted()
        {
            if (result != Result.Playing || Phase != MissionPhase.Extract || ChoiceOpen) return;
            if (StoryDirector.Instance == null) { Win(); return; }
            if (!Chapters.ChapterRunner.IsFinal) { Win(); return; } // 첫째·둘째 밤은 결말 선택 없이 밤 끝
            // 자동 시험(배치·-autotest)은 선택 창에서 멈추지 않는다
            // 잠입 플레이(-autotest-stealth)는 사람처럼 선택 창을 실제로 띄운다
            if ((Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-autotest") >= 0) && Array.IndexOf(Environment.GetCommandLineArgs(), "-autotest-stealth") < 0) { Ending = 2; Win(); return; }
            ChoiceOpen = true;
            if (player != null) player.InputEnabled = false;
            ThirdPersonCamera.LockCursor(false);
            StoryDirector.SayChoicePrompt();
        }

        /// <summary>자동 시험 촬영용: 선택 창만 연다</summary>
        public void OpenChoiceForCapture() { ChoiceOpen = true; }

        public void ChooseEnding(int ending)
        {
            if (!ChoiceOpen || result != Result.Playing) return;
            ChoiceOpen = false;
            Ending = Mathf.Clamp(ending, 1, 2);
            Debug.Log($"[ShadowProtocol] 결말 선택: {Ending} ({StoryDirector.EndingTitle(Ending)}) 죽임 {KillLedger.Kills} 기절 {KillLedger.Knockouts}");
            // 결말 장면(2026-12-15, Story/EndingCinematics.cs): 결과 화면 전에 20~40초 장면을 보여 준다. 자동 시험에서는 재생하지 않는다(false)
            endingScene = EndingCinematics.Play(Ending, ShowResultAfterEnding);
            Win();
        }

        /// <summary>결말 장면이 재생 중이라 결과 화면을 미뤄 둔 상태</summary>
        bool endingScene;

        /// <summary>결말 장면이 끝났거나 건너뛰었을 때: 미뤄 둔 성공 소리를 내고 결과 화면으로</summary>
        void ShowResultAfterEnding()
        {
            if (!endingScene) return;
            endingScene = false;
            if (result != Result.Won) return;
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.winSting, 0.9f);
            if (Challenges.NewMask != 0) VarcoSound.PlayUIDelayed("achievement", 1.2f, 0.7f);
            SetFlow(FlowState.Result);
        }

        void Win()
        {
            result = Result.Won;
            if (Chapters.ChapterRunner.IsFinal) Challenges.Record(this); // 도전 과제 · 최고 기록은 마지막 밤(지금 데모 기준)만
            if (player != null) player.InputEnabled = false;
            ThirdPersonCamera.LockCursor(false);
            if (endingScene)
            {
                // 배너 · 성공 소리 · 오토바이 소리는 결말 장면이 맡는다. 결과 화면은 장면이 끝나면 연다(ShowResultAfterEnding)
                resultTimer = -1f;
            }
            else
            {
                resultTimer = resultDelay * 0.75f;
                ShowBanner(Ending > 0 ? "결말 — " + StoryDirector.EndingTitle(Ending) : !Chapters.ChapterRunner.IsFinal ? Chapters.ChapterRunner.Title(Chapters.ChapterRunner.Active) + " 끝" : "임무 성공", resultDelay);
                var am = AudioManager.Instance;
                if (am != null) am.PlayUI(am.winSting, 0.9f);
                if (Ending > 0) VarcoSound.PlayUI("bike_leave", 0.8f);
                if (Chapters.ChapterRunner.IsFinal && Challenges.NewMask != 0) VarcoSound.PlayUIDelayed("achievement", 2.2f, 0.7f);
            }
            Debug.Log($"[ShadowProtocol] 성공: 임무 완료 ({Elapsed:0.0}s, 발각 {Detections}, 암살 {Knockouts}, 전투 {CombatKnockouts}, 죽임 {KillLedger.Kills}, 기절 {KillLedger.Knockouts})");
        }

        public void ShowBanner(string text, float seconds)
        {
            banner = text;
            bannerTimer = seconds;
        }

        // ---------------- 등급 ----------------

        public int Score
        {
            get
            {
                var cs = CombatSettings.Current;
                float s = 100f - Detections * 22f - Knockouts * 4f - CombatKnockouts * cs.scorePerCombatKnockout - CombatDamage / 10f * cs.scorePerDamage10;
                if (Elapsed > parTime) s -= Mathf.Min(30f, (Elapsed - parTime) / 6f);
                return Mathf.Clamp(Mathf.RoundToInt(s), 0, 100);
            }
        }

        /// <summary>2026-12-26 Fable 7차 9번 「결과 화면 점수 두 밤 모두 0」(50, 84): 오류가 아니라 감점 합이 100을 넘어 0에서 잘린 것 → 무엇에서 깎였는지 결과 화면에 함께 보인다</summary>
        public string ScoreWhy
        {
            get
            {
                var cs = CombatSettings.Current;
                var parts = new System.Collections.Generic.List<string>();
                void Add(string what, float v) { int n = Mathf.RoundToInt(v); if (n > 0) parts.Add($"{what}−{n}"); }
                Add("발각", Detections * 22f);
                Add("기절", Knockouts * 4f);
                Add("전투", CombatKnockouts * cs.scorePerCombatKnockout);
                Add("피해", CombatDamage / 10f * cs.scorePerDamage10);
                if (Elapsed > parTime) Add("시간", Mathf.Min(30f, (Elapsed - parTime) / 6f));
                return string.Join(" · ", parts);
            }
        }

        public string Grade
        {
            get
            {
                if (result != Result.Won) return "-";
                int s = Score;
                // 2026-12-17: S는 「유령」 등급 — 한 명이라도 죽였으면 최고 A(점검: 1명 죽였는데 S가 주제와 어긋남)
                if (s >= 90 && Detections == 0 && KillLedger.Kills == 0) return "S";
                if (s >= 72) return "A";
                if (s >= 50) return "B";
                return "C";
            }
        }

        // ---------------- 재시작 ----------------

        /// <summary>R 키·실패 화면: 체크포인트가 있으면 거기서, 없으면 처음부터(적응 AI 기록은 유지)</summary>
        public void Restart()
        {
            if (result == Result.Won) CheckpointData.Clear();
            else if (!CheckpointData.Has) PuzzleState.NewRun();
            Session.Started = true;
            Reload();
        }

        public void RestartFromBeginning()
        {
            CheckpointData.Clear();
            Session.Started = true;
            Reload();
        }

        public void QuitToTitle()
        {
            CheckpointData.Clear();
            Session.Started = false;
            Reload();
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Reload()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
            else SceneManager.LoadScene(scene.name);
        }

        /// <summary>체크포인트 저장(CheckpointZone이 호출)</summary>
        public void SaveCheckpoint(int key, string label)
        {
            if (player == null) return;
            CheckpointData.Has = true;
            CheckpointData.Index = key;
            CheckpointData.Label = label;
            CheckpointData.Position = key % 100 == 3 ? new Vector3(7f, 0.05f, 15.3f) : player.transform.position; // 서버실은 한 자리로: 덕트로 나온 자리는 레이저 줄 위나 낮은 천장 속이었다
            CheckpointData.Yaw = player.transform.eulerAngles.y;
            CheckpointData.Throwables = tools != null ? tools.Throwables : 0;
            CheckpointData.Extract = Phase == MissionPhase.Extract;
            CheckpointData.Elapsed = Elapsed;
            CheckpointData.Detections = Detections;
            CheckpointData.CombatDamage = CombatDamage;
            CheckpointData.Kills = KillLedger.ShownKills; CheckpointData.Knockouts = KillLedger.ShownKnockouts;
            CheckpointData.SavedKeys.Add(key);
            foreach (var d in FindObjectsByType<SecurityDoor>()) if (!d.locked || (d.guardOverride && key % 100 == 3)) CheckpointData.Opened.Add(d.name); // 경비를 따라 서버실에 들어온 경우도 갇히지 않게
            foreach (var b in FindObjectsByType<BreakerPanel>()) if (b.Solved) CheckpointData.Opened.Add(b.name);
            ShowBanner("체크포인트 저장: " + label, 2.5f);
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.checkpoint, 0.7f);
            Debug.Log($"[ShadowProtocol] 체크포인트 저장: {label} ({player.transform.position.x:0.0}, {player.transform.position.z:0.0})");
        }
    }
}

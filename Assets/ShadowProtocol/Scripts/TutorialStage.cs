using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-27 10차 「처음 하는 사람도 이해할 수 있게」(사용자 "듀토리얼도 만들어서 처음하는사람도 이해할수있개해놔"): 첫째 밤 시작(오프닝 다음)에 직접 해 보며 배우는 짧은 연습.
    /// 한 번에 하나씩, 해내면 다음으로: 이동·시점 → 앉기와 소음 → 어두운 곳에 숨기와 머리 위 표시 → 휘파람 → 등 뒤 암살 → 시체 끌기 → 막기·베기 → 고스트 비전과 목표 표시.
    /// 연습 상대는 장면을 불러온 직후 떠 둔 꺼진 견본 경비(권총 없음)에서 만들고, 연습 동안 실제 경비는 잠시 꺼 둔다(무전 · 경보 · 시체 확인이 본편 경비에게 가지 않게).
    /// 연습 중 죽임 · 기절은 KillLedger · GameManager에 올리지 않고(PlayerTools · GuardCombat의 Active 검사), 끝나면 시간 · 발각 · 휘파람 · 행동 기록을 연습 전 값으로 되돌린다.
    /// 실패(들킴 · 쓰러짐)는 결과 화면 대신 그 단계를 바로 다시. 건너뛰기(Backspace 1초 · 단추), 끝내면(건너뛰어도) 다시 강요하지 않음(PlayerPrefs), 타이틀 「조작 연습」으로 다시 보기.
    /// 자동 시험(-batchmode · -autotest* · 편집기 플레이 시험)에서는 만들지 않고, 사람플레이는 「start 1 tutorial」일 때만 돈다(AutoSkip).
    /// </summary>
    public class TutorialStage : MonoBehaviour
    {
        public const string DoneKey = "sp.tutorial.done";
        public static TutorialStage Instance { get; private set; }
        /// <summary>연습 중(연습 상대 · 기록 막기 · 결과 화면 막기가 이것을 본다)</summary>
        public static bool Active { get; private set; }
        /// <summary>사람플레이 장치가 정한다: 「start N tutorial」이 아니면 true(연습을 건너뛰고 바로 본편)</summary>
        public static bool AutoSkip;
        /// <summary>오프닝 연출이 도는 동안 true로(오프닝 쪽이 켜고 끈다). 꺼진 뒤에 연습이 시작된다</summary>
        public static bool OpeningRunning;
        public static void OpeningFinished() { OpeningRunning = false; }
        /// <summary>타이틀 「조작 연습」으로 들어온 판: 연습만 하고 타이틀로 돌아간다</summary>
        public static bool PracticeOnly { get; private set; }
        public static bool Done => PlayerPrefs.GetInt(DoneKey, 0) == 1;
        /// <summary>2027-01-01: 첫째 밤에서 연습을 열지 아직 정하는 중(오프닝 뒤 1초). 이 사이에 본편 도움말(TutorialDirector)이 먼저 떠 연습 창과 겹쳤다</summary>
        public static bool Pending => Instance != null && Instance.phase == Phase.Waiting && !AutoSkip && Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard;
        /// <summary>시험 기록용: 지금 단계 번호(1부터, 0 = 연습 아님) · 이름 · 진행 기록</summary>
        public static int StepNo => Active && Instance != null ? (int)Instance.step + 1 : 0;
        public static string StepName => Active && Instance != null ? Names[(int)Instance.step] : "";
        public static readonly List<string> History = new List<string>();
        public static int Retries;

        public static bool IsDummy(GuardAI g) => Instance != null && g != null && Instance.dummies.Contains(g);
        /// <summary>암살 · 끌기 단계에서는 연습 상대가 주인공을 보거나 듣지 못한다(등 뒤를 잡는 법만 익히게)</summary>
        public static bool Blind(GuardAI g) => Active && Instance != null && Instance.blindDummy && !GuardAI.WhistleNoise && IsDummy(g); // 2027-01-01: 휘파람은 듣는다(「15m 안에 경비 없음」)
        /// <summary>2027-01-01 감독 · Fable 재미 검수 「3단계 숨기에서 5번 연속 실패(앉아 약 1m/초로 고리까지 4m 가기 전에 막대가 다 참)」: 숨기 · 휘파람 단계의 연습 상대는 의심 막대가 0.35배로 찬다(본편 경비는 그대로)</summary>
        public static float RiseScale(GuardAI g) => Active && Instance != null && IsDummy(g) ? (Instance.step == Step.Hide ? HideRise : Instance.step == Step.Whistle ? 0.35f : 1f) : 1f;
        const float HideRise = 1f; // 2027-01-01: 0.35배로는 고리까지 가는 동안 막대가 거의 안 찼다(감독 지시 「30~60%」). 휘파람 단계는 0.35배 그대로

        /// <summary>2027-01-01 사용자 「8도 더하고」: 숨기 단계의 연습 상대 의심 상한. 되돌린 직후 3초는 0(막대가 안 참), 그 뒤 80%</summary>
        public static float SuspicionCap(GuardAI g) => Active && Instance != null && Instance.step == Step.Hide && IsDummy(g) ? (Time.time < Instance.graceUntil || Instance.AtStart ? 0f : HideCap) : 1f;
        bool AtStart => player != null && Flat(player.transform.position - origin) < 1.5f; // 서서 안내를 읽는 출발 자리(1.5m 안)는 막대가 차지 않는다
        const float HideCap = 0.8f, HideGrace = 3f, HideCapFailSeconds = 5f;
        float graceUntil, capHeld, hideMax, dummyView, faceYaw;
        const float HideViewDistance = 15f;

        /// <summary>연습 창 아래끝(위에서부터, 1920×1080 기준). 본편 알림 띠는 이 아래에 둔다</summary>
        public static float PanelBottom => Instance != null && Instance.panel != null && Instance.panel.activeSelf ? 92f + ((RectTransform)Instance.panel.transform).sizeDelta.y : 92f;

        /// <summary>타이틀 「조작 연습」: 첫째 밤을 연습 판(저장 안 함)으로 열고 브리핑으로</summary>
        public static void StartPractice()
        {
            PracticeOnly = true;
            Chapters.ChapterRunner.PlayNight(Chapters.ChapterId.Night1Yard);
            Chapters.ChapterRunner.Campaign = false; // 저장 · 다음 밤 명단을 건드리지 않는다
            GameManager.Instance?.OpenBriefing();
        }

        /// <summary>브리핑에서 「뒤로」: 연습 판 표시를 지운다(다음에 고르는 판이 연습으로 끝나지 않게)</summary>
        public static void CancelPractice() { PracticeOnly = false; }

        /// <summary>GameManager.Lose가 부른다: 연습 중이면 결과 화면 대신 그 단계를 다시 하고 true</summary>
        public static bool HandleLose(GuardAI guard, string reason)
        {
            if (!Active || Instance == null) return false;
            Instance.Fail(reason == "쓰러짐" ? "쓰러졌다 — 그 자리에서 다시" : "붙잡혔다 — 그 자리에서 다시");
            return true;
        }

        // ---------------- 만들기 ----------------

        static bool Automated
        {
            get
            {
                if (Application.isBatchMode) return true;
                foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("-autotest", StringComparison.OrdinalIgnoreCase)) return true;
#if UNITY_EDITOR
                if (UnityEditor.SessionState.GetBool("sp.playtest.running", false)) return true;
#endif
                return false;
            }
        }
        static bool Recording => Automated || Array.IndexOf(Environment.GetCommandLineArgs(), "-humanplay") >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            Make();
        }
        static void OnLoaded(Scene s, LoadSceneMode m) => Make();
        static void Make()
        {
            if (Automated || Instance != null) return;
            if (FindAnyObjectByType<GameManager>() == null) return;
            new GameObject("TutorialStage").AddComponent<TutorialStage>();
        }

        GameObject template, holder;

        void Awake()
        {
            Instance = this;
            // 연습 상대 견본: 장면을 불러온 직후(모든 Start 전)라 뼈가 저장된 자세 그대로이고 장비(GuardGear)도 아직 붙지 않았다 → 꺼진 채 떠 둔다
            holder = new GameObject("TutorialTemplates");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            GuardAI src = null;
            foreach (var g in FindObjectsByType<GuardAI>(FindObjectsSortMode.None))
            {
                if (g == null) continue;
                if (src == null || g.name == "Guard_Vault") src = g;
                if (g.name == "Guard_Vault") break;
            }
            if (src != null)
            {
                template = Instantiate(src.gameObject, holder.transform, true); // 세계 자리 · 크기 그대로(부모 크기가 달라도)
                template.name = "TutorialDummyTemplate";
            }
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; if (Active) { Active = false; PracticeOnly = false; } } // 연습 중 타이틀로 · 다시 시작(장면을 다시 불러옴)
        }

        // ---------------- 단계 ----------------

        enum Step { Move, Crouch, Hide, Whistle, Takedown, Drag, Combat, Vision }
        static readonly string[] Names = { "이동 · 시점", "앉기와 소음", "어두운 곳에 숨기", "휘파람", "등 뒤 암살", "시체 끌기", "싸우기 · 쳐내기 · 구르기", "고스트 비전 · 목표" }; // 2026-12-28: 「막기 · 베기」 → 과제 셋
        Step step;
        enum Phase { Waiting, Running, Busy, Off }
        Phase phase = Phase.Waiting;
        float stableFor, stepTime;
        bool blindDummy;

        PlayerController player;
        PlayerTools tools;
        GameManager gm;
        readonly HashSet<GuardAI> dummies = new HashSet<GuardAI>();
        readonly List<GameObject> spawned = new List<GameObject>();
        readonly List<GameObject> hiddenGuards = new List<GameObject>();
        GuardAI dummy;
        Vector3 origin, post, hideSpot, dragFrom;
        float originYaw, postYaw;

        // 단계 진행 값
        float walked, turned, lastYaw, crouchWalked, hideHeld, visionHeld, skipHeld;
        Vector3 lastPos;
        int blocks; float lastHurtSeen; int parriesAtStart;
        // 2026-12-28 싸우기 단계 과제(단계를 다시 해도 이미 한 과제는 남는다. ToCombat에서만 지운다)
        bool combatParried, combatRolled, combatFinished; int heavyWhiffsAtStart;
        /// <summary>쳐내기 대신 막아 낸 횟수로 ①을 채우는 수(쳐내기 박자가 어려운 사람용)</summary>
        const int BlocksInsteadOfParry = 3;
        string failMsg; float failMsgUntil;

        void Update()
        {
            if (gm == null) gm = GameManager.Instance;
            if (player == null) { player = FindAnyObjectByType<PlayerController>(); if (player != null) tools = player.GetComponent<PlayerTools>(); }
            if (gm == null || player == null) return;
            if (phase == Phase.Waiting) { Wait(); return; }
            if (phase != Phase.Running) { UpdateUi(); return; }
            if (!GameManager.GameplayActive) { UpdateUi(); return; }

            // 건너뛰기: Backspace 1초
            if (Input.GetKey(KeyCode.Backspace)) { skipHeld += Time.unscaledDeltaTime; if (skipHeld >= 1f) { Skip(); return; } }
            else skipHeld = 0f;

            stepTime += Time.deltaTime;
            Vector3 p = player.transform.position;
            float moved = Flat(p - lastPos); lastPos = p;
            if (moved > 1.5f) moved = 0f; // 순간 이동(다시 하기)
            switch (step)
            {
                case Step.Move:
                    walked += moved;
                    var cam = Camera.main;
                    if (cam != null)
                    {
                        Vector3 f = cam.transform.forward; f.y = 0f;
                        if (f.sqrMagnitude > 0.01f) { float y = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; turned += Mathf.Abs(Mathf.DeltaAngle(lastYaw, y)); lastYaw = y; }
                    }
                    if (walked >= 3f && turned >= 60f) Next();
                    break;
                case Step.Crouch:
                    if (player.IsCrouching) crouchWalked += moved;
                    if (crouchWalked >= 2f) Next();
                    break;
                case Step.Hide:
                    if (DummyAlerted()) { Fail("들켰다 — 다시"); return; }
                    bool inSpot = Flat(p - hideSpot) <= 1.1f && player.IsCrouching;
                    hideHeld = inSpot ? hideHeld + Time.deltaTime : 0f;
                    float sus = dummy != null ? dummy.Suspicion : 0f;
                    hideMax = Mathf.Max(hideMax, sus);
                    // 막대가 80%에서 멈추므로 실패 조건: 고리 밖에서 80%인 채 5초
                    capHeld = !inSpot && sus >= HideCap - 0.01f ? capHeld + Time.deltaTime : 0f;
                    if (capHeld >= HideCapFailSeconds) { Fail("너무 오래 눈에 띄었다 — 다시"); return; }
                    if (hideHeld >= 2f) { Debug.Log($"[Tutorial] 숨기 통과: 막대 최대 {hideMax * 100f:0}% · 되돌림 {Retries}번"); Next(); }
                    break;
                case Step.Whistle:
                    if (DummyAlerted()) { Fail("들켰다 — 다시"); return; }
                    if (dummy != null && dummy.State == GuardState.Suspicious && StealthSkills.LastWhistleHeard > 0) Next(); // 휘파람을 실제로 듣고 온다(숨기 단계의 의심만으로는 넘어가지 않음)
                    break;
                case Step.Takedown:
                    if (dummy != null && dummy.IsKnockedOut) { dragFrom = dummy.transform.position; Next(); }
                    break;
                case Step.Drag:
                    if (dummy == null) { Next(); break; }
                    float d = Flat(dummy.transform.position - dragFrom);
                    if ((d >= 2.5f && !dummy.BeingDragged) || d >= 4.5f) Next();
                    break;
                case Step.Combat:
                    // 2026-12-28 Fable 10차 블라인드 「구르기 · 숨통 끊기 · 쳐내기는 실습이 없음」: 과제 셋 — ① 쳐내기 1번(또는 막기 3번) ② 강공격을 굴러 피하기 ③ [E] 숨통 끊기
                    var pc = PlayerCombat.Instance;
                    if (pc != null)
                    {
                        if (pc.LastHurtAt > lastHurtSeen) { if (pc.Blocking) blocks++; lastHurtSeen = pc.LastHurtAt; }
                        if (pc.Parries > parriesAtStart) { blocks++; parriesAtStart = pc.Parries; combatParried = true; }
                    }
                    if (blocks >= BlocksInsteadOfParry) combatParried = true;
                    if (GuardCombat.HeavyWhiffs > heavyWhiffsAtStart) { heavyWhiffsAtStart = GuardCombat.HeavyWhiffs; combatRolled = true; }
                    GuardCombat.ForceHeavyForDummy = combatParried && !combatRolled; // ①이 끝나면 연습 상대가 강공격만 한다(빨간 「!!!」)
                    if (dummy != null && dummy.IsKnockedOut && (tools == null || !tools.InTakedown))
                    {
                        if (dummy.IsDead) combatFinished = true;
                        if (combatParried && combatRolled && combatFinished) { GuardCombat.ForceHeavyForDummy = false; Next(); }
                        else StartCoroutine(RespawnCombatDummy());
                    }
                    break;
                case Step.Vision:
                    if (StealthSkills.VisionActive) visionHeld += Time.deltaTime;
                    if (visionHeld >= 1.2f) Next();
                    break;
            }
            UpdateUi();
        }

        /// <summary>실제 경비가 모두 순찰 중(아무도 주인공을 의심하지 않음)일 때만 연습을 시작한다 — 끄는 동안 의심 · 경보 상태가 얼어붙지 않게</summary>
        static bool AllPatrolling()
        {
            foreach (var g in GuardAI.All) if (g != null && !g.IsKnockedOut && g.State != GuardState.Patrol) return false;
            return true;
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
        bool DummyAlerted() => dummy != null && !dummy.IsKnockedOut && dummy.State == GuardState.Alert;

        /// <summary>오프닝이 끝나고 첫째 밤 플레이가 1초 넘게 이어지면 한 번 정한다: 연습을 할지 말지</summary>
        void Wait()
        {
            bool playing = gm.Flow == GameManager.FlowState.Playing && GameManager.GameplayActive && player.InputEnabled
                           && !OpeningRunning && !StoryDirector.IntroPlaying && AllPatrolling();
            stableFor = playing ? stableFor + Time.deltaTime : 0f;
            if (stableFor < 1f) return;
            phase = Phase.Off;
            bool night1 = Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard;
            bool want = night1 && !gm.StartedFromCheckpoint && PlayerBehaviorLog.Attempts <= 1 && !AutoSkip
                        ; // 2027-01-01 사용자 「튜토리얼을 메뉴에서 따로 만들기보다 게임 시작하면 할 수 있게」: 첫째 밤을 처음 시작할 때마다(작전 시작 · 새 작전 · 밤 고르기) 연다. 해 본 사람은 건너뛰기(Backspace 길게 · 단추)로 바로 작전. 예전: 캠페인 첫 판이고 이 PC에서 끝낸 적 없을 때만, 다시 보기는 타이틀 「조작 연습」.
                        // 예전 주석: 2026-12-27: 사람플레이(-tutorial)는 이 PC에서 연습을 끝낸 적이 있어도 연다(Recording이면 완료 값을 저장하지 않으므로 사용자 저장은 그대로)
            if (!want || template == null)
            {
                if (PracticeOnly) PracticeOnly = false;
                if (want) Debug.Log("[Tutorial] 연습 상대 견본이 없어 연습을 건너뜀");
                return;
            }
            StartCoroutine(Begin());
        }

        // ---------------- 시작 · 끝 ----------------

        float snapElapsed, snapDamage; int snapDet, snapKo, snapCko, snapKills, snapKnock, snapLures;
        readonly Dictionary<Vector2Int, float> sHeat = new Dictionary<Vector2Int, float>();
        readonly Dictionary<string, int> sUses = new Dictionary<string, int>();
        readonly Dictionary<string, float> sCover = new Dictionary<string, float>();
        readonly Dictionary<string, Vector3> sHide = new Dictionary<string, Vector3>();
        readonly List<string> sApplied = new List<string>(), sHistory = new List<string>();
        static void Copy<K, V>(Dictionary<K, V> a, Dictionary<K, V> b) { b.Clear(); foreach (var kv in a) b[kv.Key] = kv.Value; }
        static void Copy(List<string> a, List<string> b) { b.Clear(); b.AddRange(a); }

        IEnumerator Begin()
        {
            phase = Phase.Busy;
            Active = true;
            History.Clear(); Retries = 0;
            BuildUi();
            yield return Fade(1f, 0.35f);
            // 본편 기록을 찍어 둔다(연습이 끝나면 이 값으로 되돌림)
            snapElapsed = gm.Elapsed; snapDet = gm.Detections; snapKo = gm.Knockouts; snapCko = gm.CombatKnockouts; snapDamage = gm.CombatDamage;
            snapKills = KillLedger.Kills; snapKnock = KillLedger.Knockouts; snapLures = Challenges.WhistleLures;
            Copy(PlayerBehaviorLog.Heat, sHeat); Copy(PlayerBehaviorLog.RouteUses, sUses); Copy(PlayerBehaviorLog.CoverSeconds, sCover);
            Copy(PlayerBehaviorLog.CoverHidePos, sHide); Copy(PlayerBehaviorLog.Applied, sApplied); Copy(PlayerBehaviorLog.History, sHistory);
            // 실제 경비는 잠시 끈다
            hiddenGuards.Clear();
            foreach (var g in GuardAI.All.ToArray()) if (g != null && g.gameObject.activeSelf) { hiddenGuards.Add(g.gameObject); g.gameObject.SetActive(false); }
            origin = player.transform.position; originYaw = player.transform.eulerAngles.y;
            PlanArea();
            Debug.Log($"[Tutorial] 시작: 출발 ({origin.x:0.0}, {origin.z:0.0}) · 연습 상대 자리 ({post.x:0.0}, {post.z:0.0}) · 숨을 곳 ({hideSpot.x:0.0}, {hideSpot.z:0.0}, 밝기 {LightZone.BrightnessAt(hideSpot):0.00}) · 실제 경비 {hiddenGuards.Count}명 잠시 끔");
            StartCoroutine(HoldDummy());
            EnterStep(Step.Move);
            yield return Fade(0f, 0.45f);
            phase = Phase.Running;
        }

        /// <summary>숨기 단계의 연습 상대는 다가오지 않고 제자리에서 보기만 한다. 코루틴은 GuardAI.Update 뒤 · 길 이동 앞에 돌아서, 그 프레임에 잡은 길을 지운다</summary>
        IEnumerator HoldDummy()
        {
            while (Active)
            {
                yield return null;
                if (step != Step.Hide || dummy == null) continue;
                if (dummy.State != GuardState.Patrol) faceYaw = dummy.transform.eulerAngles.y;
                if (dummy.State == GuardState.Patrol)
                {   // 제자리에서 출발 자리 쪽을 좌우 25°로 둘러본다(등만 보이면 막대가 전혀 차지 않았다)
                    float face = postYaw + 180f + Mathf.Sin(Time.time * 0.8f) * 25f;
                    faceYaw = Mathf.MoveTowardsAngle(faceYaw, face, 200f * Time.deltaTime); // GuardAI가 초소 방향으로 돌려 놓은 것을 덮어쓰려면 각을 따로 들고 간다
                    dummy.transform.rotation = Quaternion.Euler(0f, faceYaw, 0f);
                }
                var a = dummy.GetComponent<NavMeshAgent>();
                if (a != null && a.isOnNavMesh && (a.hasPath || a.pathPending)) { a.ResetPath(); a.velocity = Vector3.zero; }
            }
        }

        /// <summary>출발 자리 앞쪽에서 연습 상대 자리(8~11m, 걸어서 닿음)와 그 사이의 가장 어두운 숨을 곳을 고른다</summary>
        void PlanArea()
        {
            Vector3 fwd = Quaternion.Euler(0f, originYaw, 0f) * Vector3.forward;
            var path = new NavMeshPath();
            var posts = new List<Vector3>();
            foreach (float dist in new[] { 9f, 10f, 8f, 11f, 7f })
                foreach (float ang in new[] { 0f, 20f, -20f, 40f, -40f, 60f, -60f, 80f, -80f })
                {
                    Vector3 want = origin + Quaternion.Euler(0f, ang, 0f) * fwd * dist;
                    if (!NavMesh.SamplePosition(want, out NavMeshHit h, 0.6f, NavMesh.AllAreas)) continue;
                    if (Mathf.Abs(h.position.y - origin.y) > 0.6f) continue;
                    if (!NavMesh.CalculatePath(origin, h.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    if (GuardPursuit.PathLength(path) > dist * 1.5f) continue;
                    posts.Add(h.position);
                }
            if (posts.Count == 0) posts.Add(NavMesh.SamplePosition(origin + fwd * 8f, out NavMeshHit h2, 4f, NavMesh.AllAreas) ? h2.position : origin + fwd * 8f);
            // 숨을 곳: 출발 → 상대 사이 30~50% 지점 둘레에서 「상대 눈에서 가려지는 상자 뒤」·「어두운 곳」을 먼저 고른다(2027-01-01 사용자: 고리가 밝은 바닥 위에 있었다)
            var tg = template != null ? template.GetComponent<GuardAI>() : null;
            int mask = tg != null ? (int)tg.sightMask : ~0;
            Vector3 eye = Vector3.zero;
            bool Hidden(Vector3 q, float h) => Physics.Linecast(eye, q + Vector3.up * h, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(player.transform);
            // 출발에서 3.5~6m 안에서 「가림+어두움 → 어두움 → 가림」 순서로 고른다. 상대는 출발 자리가 보이는 자리만 쓴다(고리까지 가는 동안 막대가 올라야 배운다)
            float best = float.MaxValue, bestSeen = 0f; int bestTier = 3; Vector3 bestPost = posts[0]; hideSpot = Vector3.Lerp(origin, posts[0], 0.45f);
            foreach (var at in posts)
            {
                post = at; eye = at + Vector3.up * (tg != null ? tg.eyeHeight : 1.6f);
                float startSeen = Hidden(origin, 1.0f) ? 0f : 2f; // 서서 안내를 읽는 출발 자리는 안 보이는 쪽을 고른다
                foreach (float r in new[] { 3.5f, 4.2f, 5f, 6f })
                    for (int i = 0; i < 24; i++)
                    {
                        Vector3 q = origin + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * r;
                        if (!NavMesh.SamplePosition(q, out NavMeshHit h, 0.4f, NavMesh.AllAreas)) continue;
                        if (Mathf.Abs(h.position.y - origin.y) > 0.6f || Flat(h.position - at) < 3f) continue;
                        if (!NavMesh.CalculatePath(origin, h.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                        if (GuardPursuit.PathLength(path) > r * 1.4f + 0.5f) continue;
                        bool cover = Hidden(h.position, 0.5f) && Hidden(h.position, 1.1f);
                        float light = LightZone.BrightnessAt(h.position);
                        bool dark = light < 0.6f;
                        int tier = cover && dark ? 0 : dark ? 1 : cover ? 2 : 3;
                        if (tier == 3) continue;
                        // 고리까지 가는 길 가운데 「앉은 높이(0.5m)로도 상대에게 보이는」 길이. 2m 안팎이면 막대가 30~60% 오른다(0이면 아무것도 못 배운다)
                        float seen = 0f; Vector3 face = origin - at; face.y = 0f;
                        var pc = path.corners;
                        for (int k = 1; k < pc.Length; k++)
                        {
                            float len = Vector3.Distance(pc[k - 1], pc[k]);
                            for (float d = 0.25f; d < len; d += 0.25f)
                            {
                                Vector3 s = Vector3.Lerp(pc[k - 1], pc[k], d / len); Vector3 to = s - at; to.y = 0f;
                                if (to.magnitude <= 8.5f && Vector3.Angle(face, to) <= 35f && !Hidden(s, 0.5f)) seen += 0.25f;
                            }
                        }
                        if (seen < 1.25f) continue;
                        float clear = NavMesh.FindClosestEdge(h.position, out NavMeshHit edge, NavMesh.AllAreas) ? Mathf.Min(edge.distance, 0.9f) : 0f; // 고리(반지름 0.9m)가 상자에 덜 파묻히게
                        float score = tier * 10f + light - clear * 0.5f + Mathf.Abs(r - 4.5f) * 0.1f + Mathf.Abs(Flat(h.position - at) - 5f) * 0.05f + Mathf.Abs(seen - 2.2f) * 1.5f + startSeen;
                        if (score < best) { best = score; bestSeen = seen; bestTier = tier; bestPost = at; hideSpot = h.position; }
                    }
            }
            post = bestPost;
            Vector3 away = post - origin; away.y = 0f;
            postYaw = away.sqrMagnitude > 0.01f ? Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg : originYaw; // 연습 상대는 출발 자리 반대쪽을 본다(다가가면 등 뒤)
            Debug.Log($"[Tutorial] 숨을 곳 그늘 등급 {bestTier}(0 가림+어두움, 1 어두움, 2 가림, 3 없음) · 원래 밝기 {LightZone.BrightnessAt(hideSpot):0.00} · 출발에서 {Flat(hideSpot - origin):0.0}m, 상대와 {Flat(hideSpot - post):0.0}m · 가는 길 중 앉아도 보이는 길이 {bestSeen:0.0}m");
        }

        void Skip()
        {
            if (phase != Phase.Running) return;
            History.Add($"건너뜀({Names[(int)step]} 단계에서)");
            StartCoroutine(Finish(false));
        }

        IEnumerator Finish(bool completed)
        {
            phase = Phase.Busy;
            if (completed) { SetText("연습 끝", "이제 실제 작전이다. 화면의 목표 표시를 따라가라.\n<size=18>암살 · 전투 연습은 본편 기록(죽인 수 · 등급 · 도전 과제 · 결말)에 들어가지 않는다.</size>", ""); yield return new WaitForSeconds(2.5f); }
            yield return Fade(1f, 0.4f);
            if (tools != null && tools.Dragging != null) tools.ToggleDrag();
            ClearDummies();
            foreach (var go in spawned) if (go != null) Destroy(go);
            spawned.Clear();
            yield return null; // 연습 상대가 GuardAI.All에서 빠진 뒤
            BloodFx.ClearMarks(); // 2027-01-01: 연습에서 생긴 핏자국이 본편 시작 자리에 남지 않게
            // 본편 기록 되돌리기
            int leakKills = KillLedger.Kills - snapKills, leakKnock = KillLedger.Knockouts - snapKnock;
            gm.RestoreRunStats(snapElapsed, snapDet, snapKo, snapCko, snapDamage);
            KillLedger.Restore(snapKills, snapKnock);
            Challenges.WhistleLures = snapLures;
            Copy(sHeat, PlayerBehaviorLog.Heat); Copy(sUses, PlayerBehaviorLog.RouteUses); Copy(sCover, PlayerBehaviorLog.CoverSeconds);
            Copy(sHide, PlayerBehaviorLog.CoverHidePos); Copy(sApplied, PlayerBehaviorLog.Applied); Copy(sHistory, PlayerBehaviorLog.History);
            MovePlayer(origin, originYaw); // 경비를 켜기 전에 출발 자리로(켜진 첫 프레임에 연습 자리의 주인공을 보지 않게)
            foreach (var go in hiddenGuards) if (go != null) go.SetActive(true);
            yield return null; // 에이전트가 길 위에 다시 올라온 뒤
            foreach (var go in hiddenGuards) { var ga = go != null ? go.GetComponent<GuardAI>() : null; if (ga != null) ga.ResumeAfterPause(); }
            int back = hiddenGuards.Count; hiddenGuards.Clear();
            PlayerCombat.Instance?.TutorialHeal();
            PlayerCombat.Instance?.TutorialEndCombat(); // 2027-01-01: 싸우다 건너뛰면 본편에 「전투 이탈」 띠 · 경계 경비가 남았다
            GuardDirector.Instance?.TutorialClearAlarm();
            GuardCombat.ForceHeavyForDummy = false;
            gm.ShowBanner("", 0f);
            foreach (var k in new[] { "move", "crouch", "icons", "hide", "whistle", "vision", "takedown" }) Session.TutorialShown.Add(k);
            if (!Recording) { PlayerPrefs.SetInt(DoneKey, 1); PlayerPrefs.Save(); }
            Active = false;
            blindDummy = false;
            Debug.Log($"[Tutorial] {(completed ? "끝" : "건너뜀")}: 다시 {Retries}번 · 본편 기록 되돌림(시간 {snapElapsed:0.0}초 · 발각 {snapDet} · 죽임 {snapKills} · 기절 {snapKnock}, 연습 중 새어 든 죽임 {leakKills} · 기절 {leakKnock}) · 실제 경비 {back}명 다시 켬 · 기록: {string.Join(" / ", History)}");
            if (PracticeOnly)
            {
                PracticeOnly = false;
                gm.QuitToTitle();
                yield break;
            }
            SetText("", "", "");
            if (panel != null) panel.SetActive(false);
            yield return Fade(0f, 0.5f);
            phase = Phase.Off;
            if (GameUI.Instance != null) GameUI.Instance.ShowTutorial("<b>작전 시작</b>  목표 표시(◆)를 따라가라.\n막히면 Esc 일시정지에 조작표가 있다.", 6f);
        }

        void MovePlayer(Vector3 p, float yaw)
        {
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.SetPositionAndRotation(p + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
            if (cc != null) cc.enabled = true;
            lastPos = player.transform.position;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            if (tpc != null) tpc.SnapBehindPlayer();
        }

        // ---------------- 단계 넘기기 · 실패 ----------------

        void Next()
        {
            History.Add($"{Names[(int)step]} {stepTime:0.0}초" + (step == Step.Combat ? $"(막기 {blocks}번)" : ""));
            if (step == Step.Vision) { StartCoroutine(Finish(true)); return; }
            if (step == Step.Drag) { StartCoroutine(ToCombat()); return; }
            EnterStep(step + 1);
        }

        IEnumerator ToCombat()
        {
            phase = Phase.Busy;
            SetText(Names[(int)Step.Drag], "잘했다. 다음은 들켰을 때 싸우는 법.", "");
            yield return new WaitForSeconds(1.2f);
            yield return Fade(1f, 0.3f);
            if (tools != null && tools.Dragging != null) tools.ToggleDrag();
            ClearDummies();
            yield return null;
            MovePlayer(hideSpot, originYaw);
            combatParried = combatRolled = combatFinished = false; // 2026-12-28 싸우기 과제는 여기서만 지운다
            EnterStep(Step.Combat);
            yield return Fade(0f, 0.35f);
            phase = Phase.Running;
        }

        /// <summary>2026-12-28: 싸우기 과제가 남았는데 연습 상대가 쓰러졌다(베어 쓰러뜨림 · 숨통 끊기) → 실패가 아니라 새 연습 상대로 이어 간다(한 과제는 남긴다)</summary>
        IEnumerator RespawnCombatDummy()
        {
            phase = Phase.Busy;
            GuardCombat.ForceHeavyForDummy = false;
            History.Add($"{Names[(int)Step.Combat]} 새 상대(쳐내기 {combatParried}, 구르기 {combatRolled}, 숨통 {combatFinished})");
            failMsg = !combatFinished ? "쓰러뜨렸다 — 이번엔 비틀거릴 때 [E]로 숨통을 끊어 보자" : "좋다. 남은 과제를 새 상대로 해 보자";
            failMsgUntil = Time.unscaledTime + 3f;
            UpdateUi();
            yield return new WaitForSeconds(1.0f);
            yield return Fade(1f, 0.3f);
            ClearDummies();
            yield return null;
            MovePlayer(hideSpot, originYaw);
            EnterStep(Step.Combat);
            yield return Fade(0f, 0.35f);
            phase = Phase.Running;
        }

        void Fail(string msg)
        {
            if (phase != Phase.Running) return;
            Retries++;
            History.Add($"{Names[(int)step]} 실패({msg})");
            StartCoroutine(Retry(msg));
        }

        IEnumerator Retry(string msg)
        {
            phase = Phase.Busy;
            failMsg = msg; failMsgUntil = Time.unscaledTime + 3f;
            UpdateUi();
            yield return new WaitForSeconds(0.6f);
            yield return Fade(1f, 0.3f);
            if (tools != null && tools.Dragging != null) tools.ToggleDrag();
            ClearDummies();
            yield return null;
            // 그 자리에서 다시: 숨기 · 휘파람은 출발 자리 / 숨을 곳, 전투는 숨을 곳에서
            Step s = step == Step.Whistle ? Step.Whistle : step;
            MovePlayer(s == Step.Whistle ? hideSpot : (s == Step.Combat ? hideSpot : origin), s == Step.Combat ? originYaw : postYaw);
            PlayerCombat.Instance?.TutorialHeal();
            if (s == Step.Hide) { graceUntil = Time.time + 0.35f + HideGrace; Debug.Log($"[Tutorial] 숨기 되돌림: {HideGrace:0}초 유예(직전까지 막대 최대 {hideMax * 100f:0}%) · {msg}"); }
            EnterStep(s);
            yield return Fade(0f, 0.35f);
            phase = Phase.Running;
        }

        void EnterStep(Step s)
        {
            step = s;
            stepTime = 0f;
            lastPos = player.transform.position;
            blindDummy = s == Step.Takedown || s == Step.Drag;
            switch (s)
            {
                case Step.Move:
                    walked = turned = 0f;
                    var cam = Camera.main;
                    if (cam != null) { Vector3 f = cam.transform.forward; lastYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; }
                    break;
                case Step.Crouch: crouchWalked = 0f; break;
                case Step.Hide:
                    hideHeld = 0f; capHeld = 0f;
                    graceUntil = Mathf.Max(graceUntil, Time.time + HideGrace); // 안내를 읽는 3초는 막대가 차지 않는다
                    if (dummy == null) dummy = SpawnDummy(post, postYaw, true);
                    if (dummy != null) { dummyView = dummyView > 0f ? dummyView : dummy.viewDistance; dummy.viewDistance = HideViewDistance; } // 앉은 주인공은 기본 10m 설정이면 약 5.9m 안에서만 보여, 6.5m 밖 상대에게 막대가 차지 않았다
                    faceYaw = postYaw;
                    ShowSpot(hideSpot);
                    break;
                case Step.Whistle:
                    StealthSkills.LastWhistleHeard = 0;
                    if (dummy != null && dummyView > 0f) dummy.viewDistance = dummyView;
                    if (dummy == null) dummy = SpawnDummy(post, postYaw, true);
                    ShowSpot(hideSpot);
                    break;
                case Step.Takedown: HideSpot(); break;
                case Step.Combat:
                    blocks = 0;
                    var pc = PlayerCombat.Instance;
                    lastHurtSeen = pc != null ? pc.LastHurtAt : 0f;
                    parriesAtStart = pc != null ? pc.Parries : 0;
                    heavyWhiffsAtStart = GuardCombat.HeavyWhiffs;
                    pc?.TutorialHeal();
                    Vector3 fwd = Quaternion.Euler(0f, originYaw, 0f) * Vector3.forward;
                    Vector3 at = player.transform.position + fwd * 5f;
                    if (NavMesh.SamplePosition(at, out NavMeshHit h, 2f, NavMesh.AllAreas)) at = h.position;
                    dummy = SpawnDummy(at, originYaw + 180f, true);
                    if (dummy != null) StartCoroutine(Engage(dummy));
                    break;
                case Step.Vision: visionHeld = 0f; break;
            }
            UpdateUi();
        }

        IEnumerator Engage(GuardAI g)
        {
            yield return null; yield return null; // Start(길 위에 올리기)가 돈 뒤
            if (g != null && player != null) g.JoinCombat(player.transform.position);
        }

        // ---------------- 연습 상대 ----------------

        GuardAI SpawnDummy(Vector3 at, float yaw, bool stationary)
        {
            if (template == null) return null;
            var go = Instantiate(template, holder.transform); // 꺼진 부모 아래라 Awake가 아직 돌지 않는다
            go.SetActive(false);
            go.transform.SetParent(null, false);
            go.name = "TutorialDummy";
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            // 연습 상대는 권총을 들지 않는다(근접 연습만). 견본에 장비 자식이 남아 있으면 지운다(다시 붙을 때 겹치지 않게)
            foreach (var c in go.GetComponents<GuardPistol>()) DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t != null && t != go.transform && t.name.StartsWith("GuardGear_")) DestroyImmediate(t.gameObject);
            var g = go.GetComponent<GuardAI>();
            var postGo = new GameObject("TutorialPost");
            postGo.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            spawned.Add(postGo);
            g.patrolPoints = new[] { postGo.transform };
            g.pointWaitScale = null; g.designWaitScale = null;
            g.stationary = stationary;
            g.scanAngle = 35f;
            g.departSignalPoint = -1;
            g.callSign = "연습 상대";
            dummies.Add(g);
            go.SetActive(true);
            return g;
        }

        void ClearDummies()
        {
            foreach (var g in dummies) if (g != null) Destroy(g.gameObject);
            dummies.Clear();
            dummy = null;
            HideSpot();
        }

        GameObject spotGo;
        void ShowSpot(Vector3 p)
        {
            if (spotGo == null)
            {
                spotGo = new GameObject("TutorialHideSpot");
                var lr = spotGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false; lr.loop = true; lr.positionCount = 40; lr.widthMultiplier = 0.06f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.startColor = lr.endColor = new Color(0.25f, 0.6f, 1f, 1f); // 안내 글의 「파란 고리」
                var sh = Shader.Find("Sprites/Default");
                if (sh != null) lr.sharedMaterial = new Material(sh) { name = "TutorialSpot" };
                for (int i = 0; i < 40; i++) { float a = i / 40f * Mathf.PI * 2f; lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.9f, 0f, Mathf.Sin(a) * 0.9f)); }
                spawned.Add(spotGo);
            }
            spotGo.transform.position = p + Vector3.up * 0.06f;
            if (spotGo.transform.childCount == 0 && LightZone.BrightnessAt(p + Vector3.up) >= 0.6f) MakeShade(spotGo.transform);
            spotGo.SetActive(true);
        }
        void HideSpot() { if (spotGo != null) spotGo.SetActive(false); }

        /// <summary>고른 자리가 밝으면 어둡게 만든다: 눈에는 바닥 그늘(가운데 진하고 가장자리가 옅은 원), 판정에는 밝기 0.2 구역(노출 「낮음」 · 경비 시야 거리 감소)</summary>
        void MakeShade(Transform parent)
        {
            var z = new GameObject("TutorialShadeZone");
            z.transform.SetParent(parent, false); z.transform.localPosition = Vector3.up;
            var lz = z.AddComponent<LightZone>(); lz.size = new Vector3(2.2f, 3f, 2.2f); lz.brightness = 0.2f; lz.label = "연습 그늘";
            // 파란 고리와 같은 방식(바닥에 눕힌 넓은 선)으로 그린다. 메시 원반 · HDRP 데칼은 이 바닥에서 화면에 안 나왔다
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) return;
            var mat = new Material(sh) { name = "TutorialShade" };
            void Band(float radius, float width, float alpha)
            {
                var go = new GameObject("TutorialShadeBand");
                go.transform.SetParent(parent, false); go.transform.localPosition = Vector3.down * 0.004f; go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false; lr.loop = true; lr.positionCount = 48; lr.alignment = LineAlignment.TransformZ; lr.widthMultiplier = width;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false; lr.sharedMaterial = mat;
                lr.startColor = lr.endColor = new Color(0f, 0f, 0f, alpha);
                for (int i = 0; i < 48; i++) { float a = i / 48f * Mathf.PI * 2f; lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f)); }
            }
            Band(0.48f, 0.96f, 0.85f); // 가운데
            for (int k = 0; k < 10; k++) Band(0.96f + 0.03f + k * 0.06f, 0.062f, 0.85f * (1f - (k + 1) / 11f)); // 가장자리는 조금씩 옅게
        }

        // ---------------- 화면 ----------------

        GameObject canvasGo, panel, skipGo;
        Text title, body, checks, skipLabel, failLabel;
        Image fade, skipFill;
        Font font;

        void BuildUi()
        {
            if (canvasGo != null) { panel.SetActive(true); return; }
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Arial" }, 32); } catch { font = null; }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvasGo = new GameObject("TutorialCanvas");
            canvasGo.transform.SetParent(transform, false);
            var cv = canvasGo.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 90;
            var sc = canvasGo.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f); sc.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(canvasGo.transform, false);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 1f); prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -92f); prt.sizeDelta = new Vector2(820f, 172f); // 2027-01-01: 위 가운데 탐지 막대(14~80px) 아래로. 전에는 막대 글자가 창 뒤로 비쳐 겹쳐 보였다
            panel.AddComponent<Image>().color = new Color(0.04f, 0.06f, 0.08f, 0.94f);
            var accent = NewRect("Accent", panel.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(6f, 0f));
            accent.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.95f, 0.55f, 1f);
            title = NewText(panel.transform, 28, new Color(0.6f, 1f, 0.72f), FontStyle.Bold, new Vector2(24f, -14f), new Vector2(770f, 36f));
            body = NewText(panel.transform, 26, Color.white, FontStyle.Normal, new Vector2(24f, -54f), new Vector2(780f, 68f));
            checks = NewText(panel.transform, 22, new Color(0.85f, 0.9f, 0.95f), FontStyle.Normal, new Vector2(24f, -128f), new Vector2(770f, 40f));
            failLabel = NewText(canvasGo.transform, 30, new Color(1f, 0.45f, 0.4f), FontStyle.Bold, Vector2.zero, new Vector2(900f, 50f));
            var frt = failLabel.rectTransform; failLabel.transform.SetParent(panel.transform, false); frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(0f, 1f); frt.sizeDelta = new Vector2(770f, 36f); failLabel.fontSize = 24; failLabel.alignment = TextAnchor.MiddleLeft; // 2027-01-01: 화면 가운데 물체 위에 겹치던 붉은 글을 창 맨 아랫줄로

            // 건너뛰기: 오른쪽 아래 작게(키 + 단추)
            var sk = skipGo = new GameObject("Skip", typeof(RectTransform));
            sk.transform.SetParent(canvasGo.transform, false);
            var srt = (RectTransform)sk.transform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 0f); srt.anchoredPosition = new Vector2(-28f, 28f); srt.sizeDelta = new Vector2(430f, 44f); // 2027-01-01: 글자가 두 줄로 넘쳐 넓힘
            sk.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
            var btn = sk.AddComponent<Button>(); btn.onClick.AddListener(Skip);
            var fillRt = NewRect("Fill", sk.transform, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 0f));
            skipFill = fillRt.gameObject.AddComponent<Image>(); skipFill.color = new Color(0.35f, 0.95f, 0.55f, 0.35f); skipFill.raycastTarget = false;
            skipLabel = NewText(sk.transform, 18, new Color(0.85f, 0.88f, 0.9f), FontStyle.Normal, Vector2.zero, new Vector2(430f, 44f));
            var lrt = skipLabel.rectTransform; lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f); lrt.anchoredPosition = Vector2.zero;
            skipLabel.alignment = TextAnchor.MiddleCenter; skipLabel.text = "연습 건너뛰고 바로 작전 [Backspace 길게]";

            var fr = NewRect("Fade", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            fade = fr.gameObject.AddComponent<Image>(); fade.color = new Color(0f, 0f, 0f, 0f); fade.raycastTarget = false;
        }

        static RectTransform NewRect(string n, Transform parent, Vector2 amin, Vector2 amax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(n, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = amin; rt.anchorMax = amax; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        Text NewText(Transform parent, int size, Color c, FontStyle st, Vector2 pos, Vector2 box)
        {
            var rt = NewRect("Text", parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), pos, box);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.color = c; t.fontStyle = st; t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            return t;
        }

        IEnumerator Fade(float to, float seconds)
        {
            if (fade == null) yield break;
            float from = fade.color.a, t = 0f;
            while (t < seconds) { t += Time.unscaledDeltaTime; fade.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t / seconds)); yield return null; }
            fade.color = new Color(0f, 0f, 0f, to);
        }

        void SetText(string t, string b, string c)
        {
            if (title == null) return;
            title.text = t; body.text = b; checks.text = c;
            float h = Mathf.Max(60f, body.preferredHeight);
            body.rectTransform.sizeDelta = new Vector2(770f, h);
            checks.rectTransform.anchoredPosition = new Vector2(24f, -60f - h);
            baseHeight = 60f + h + (c.Length > 0 ? 44f : 12f);
            LayoutPanel();
        }

        float baseHeight = 172f;
        void LayoutPanel()
        {
            bool failOn = Time.unscaledTime < failMsgUntil;
            ((RectTransform)panel.transform).sizeDelta = new Vector2(820f, baseHeight + (failOn ? 36f : 0f));
            if (failLabel != null) failLabel.rectTransform.anchoredPosition = new Vector2(24f, -baseHeight + 4f);
        }

        static string Box(bool on, string s) => (on ? "<color=#59F273>■</color> " : "<color=#8899AA>□</color> ") + s;

        void UpdateUi()
        {
            if (canvasGo == null) return;
            bool show = Active && gm != null && gm.Flow == GameManager.FlowState.Playing; // 일시정지 · 결과 화면 위에 겹치지 않게
            if (panel.activeSelf != show && (show || phase != Phase.Busy)) panel.SetActive(show);
            if (skipGo.activeSelf != show) skipGo.SetActive(show);
            if (failLabel != null) { failLabel.text = Time.unscaledTime < failMsgUntil ? failMsg : ""; LayoutPanel(); }
            if (skipFill != null) skipFill.rectTransform.sizeDelta = new Vector2(430f * Mathf.Clamp01(skipHeld), 0f);
            if (phase != Phase.Running) return;
            string head = $"기본 조작 연습  {(int)step + 1}/{Names.Length} · {Names[(int)step]}";
            switch (step)
            {
                case Step.Move:
                    SetText(head, "<b>WASD</b> 이동 · <b>마우스</b> 둘러보기\n<b>Shift</b> 달리기(소리 큼) · <b>Space</b> 뛰어넘기",
                        Box(walked >= 3f, $"3m 걷기 ({Mathf.Min(walked, 3f):0.0}/3)") + "    " + Box(turned >= 60f, "시점 돌려 둘러보기"));
                    break;
                case Step.Crouch:
                    SetText(head, "<b>Ctrl</b>(또는 <b>C</b>) 앉기 — 발소리가 작고 눈에 덜 띈다.\n발밑 고리 = 발소리가 닿는 거리",
                        Box(crouchWalked >= 2f, $"앉아서 2m 걷기 ({Mathf.Min(crouchWalked, 2f):0.0}/2)"));
                    break;
                case Step.Hide:
                    SetText(head, "앉아서 <b>파란 고리(그늘)</b>까지 가 숨어라.\n머리 위 <color=#FFD933>? 의심</color> → <color=#FF8C26>? 수색</color> → <color=#FF3333>! 경보</color> (연습은 80%에서 멈춤)",
                        Box(hideHeld >= 2f, $"고리 안에 앉아 2초 숨기 ({Mathf.Min(hideHeld, 2f):0.0}/2)"));
                    break;
                case Step.Whistle:
                    SetText(head, "<b>Z</b> 휘파람 — 숨은 채 불면 경비가 소리 난 곳으로 온다.",
                        Box(false, "숨은 채 Z로 연습 상대 부르기"));
                    break;
                case Step.Takedown:
                    SetText(head, "상대의 <b>등 뒤</b>로 붙어 <b>E</b> — 암살.\n본편에서는 <color=#FF6A5A>죽인 수</color>가 결말을 가른다.",
                        Box(false, "등 뒤에서 E"));
                    break;
                case Step.Drag:
                    float d = dummy != null ? Flat(dummy.transform.position - dragFrom) : 0f;
                    SetText(head, "<b>F</b>로 몸을 끌어 어두운 곳에 놓고 다시 <b>F</b>.\n다른 경비가 보면 경보가 울린다.",
                        Box(d >= 2.5f, $"2.5m 끌어 옮기기 ({Mathf.Min(d, 2.5f):0.0}/2.5)") + "    " + Box(d >= 2.5f && dummy != null && !dummy.BeingDragged, "F로 내려놓기"));
                    break;
                case Step.Combat:
                    // 2026-12-28 Fable 10차: 과제 셋(쳐내기 → 강공격 구르기 → 숨통 끊기). 지금 할 과제의 설명만 보인다
                    string how = !combatParried
                        ? "상대 머리 위 <color=#FFC205>노란 !</color> 이 번쩍일 때 <b>우클릭</b> = 쳐내기.\n또는 <b>우클릭</b> 누른 채 3번 막기 · <b>좌클릭</b> = 베기"
                        : !combatRolled
                        ? "<color=#FF5040>빨간 !</color> = 막을 수 없는 강공격. <b>Space</b>로 굴러라.\n왼쪽 아래 가는 막대가 구르기 힘이다."
                        : "비틀거리는 상대에게 <b>E</b> = 숨통 끊기(<color=#FF6A5A>죽인다</color>).\n베어 쓰러뜨리면 기절만 한다.";
                    SetText(head, how,
                        Box(combatParried, $"쳐내기(또는 막기 {Mathf.Min(blocks, BlocksInsteadOfParry)}/{BlocksInsteadOfParry})") + "   " + Box(combatRolled, "강공격 굴러 피하기") + "   " + Box(combatFinished, "E 숨통 끊기"));
                    break;
                case Step.Vision:
                    SetText(head, "<b>Q</b> 누르고 있기 — 벽 너머 경비와 목표가 보인다.\n<b>◆</b> 표시가 다음 갈 곳이다.",
                        Box(visionHeld >= 1.2f, $"Q를 1초 넘게 누르고 있기 ({Mathf.Min(visionHeld, 1.2f):0.0}/1.2)"));
                    break;
            }
        }
    }
}

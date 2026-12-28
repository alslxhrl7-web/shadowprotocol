using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace ShadowProtocol.Chapters
{
    // 2026-12-16 「사흘 밤」 3밤 구성(본선 기준으로 6장 계획을 줄임, Docs/design/분량_계획.md 0절)
    //  첫째 밤: 야드 — 크레인 7 정지 기록판 촬영 → 부두로 복귀
    //  둘째 밤: 홀 — 경비실 사물함에서 사무동 열쇠 본뜨기 → 부두로 복귀
    //  마지막 밤: 금고 — 지금 데모 그대로(기록 회수 → 탈출 → 결말 선택)
    // 같은 씬을 밤마다 다시 쓴다. 정적 상태(Active·Campaign)는 씬을 다시 불러와도 남는다.
    public enum ChapterId { Night1Yard = 1, Night2Hall = 2, Night3Vault = 3 }

    [Serializable]
    public class GuardFateRecord { public string id; public int fate; public int night; } // fate 1 = 기절, 2 = 죽음

    [Serializable]
    public class CampaignData
    {
        public int version = 1;
        public int next = 1;                     // 다음에 할 밤(4 = 사흘 모두 끝)
        public int[] kills = new int[4];         // 밤별 죽인 수(0번 칸은 안 씀)
        public int[] knockouts = new int[4];
        public int[] detections = new int[4];
        public float[] bestTime = new float[4];
        public List<GuardFateRecord> roster = new List<GuardFateRecord>();
        public int[] guards = new int[4];        // 밤별 근무한 경비 수(2026-12-27 결말의 「전원」 판정용, 밤을 깰 때 적는다. 0 = 이 칸이 없던 옛 저장)
        public int interludeSeen;                // 본 밤 사이 장면 중 가장 늦은 밤(1·2). 이어 하기로 들어오면 못 본 장면을 띄운다

        public int TotalKills { get { int s = 0; for (int i = 1; i < 4; i++) s += kills[i]; return s; } }
        public int TotalKnockouts { get { int s = 0; for (int i = 1; i < 4; i++) s += knockouts[i]; return s; } }
    }

    /// <summary>밤 진행기: 지금 밤·저장·이어 하기·밤 표지 카드·밤별 목표. 씬 편집 없이 스스로 생긴다.</summary>
    public class ChapterRunner : MonoBehaviour
    {
        /// <summary>지금 하는 밤. 기본값은 마지막 밤 — 자동 시험(-autotest 등)이 지금 데모 그대로 돌게.</summary>
        public static ChapterId Active = ChapterId.Night3Vault;
        /// <summary>true = 이어지는 작전(결과를 저장), false = 밤 고르기로 다시 하는 연습 판(저장을 바꾸지 않음)</summary>
        public static bool Campaign;
        /// <summary>밤 고르기 · 이어 하기 · 새 작전 · 다음 밤 · -chapter로 들어온 판: 밤별 장소(NightLayout)를 적용한다. 자동 시험·봇은 false(지금 데모 그대로)</summary>
        public static bool FromMenu;
        public static CampaignData Data = new CampaignData();
        public static bool IsFinal => Active == ChapterId.Night3Vault;
        public static bool HasSave => File.Exists(SavePath) && Data.next >= 1;
        /// <summary>다음 씬이 열리면 타이틀 대신 브리핑을 바로 연다(결과 화면의 「다음 밤」)</summary>
        static bool briefingOnLoad;
        static int interludeAfter; // 방금 끝낸 밤(1·2): 다음 밤 브리핑 위에 분식집 장면을 띄운다
        public static bool ConsumeBriefingRequest() { bool b = briefingOnLoad; briefingOnLoad = false; return b; }

        static ChapterRunner inst;
        static string savePathOverride;
        /// <summary>시험용: 저장 파일 위치를 바꾸고 진행을 비운다(사용자 저장을 건드리지 않게)</summary>
        public static void UseTestSave(string path) { savePathOverride = path; Data = new CampaignData(); Active = ChapterId.Night3Vault; Campaign = false; FromMenu = false; }
        public static string SavePath => savePathOverride ?? Path.Combine(Application.persistentDataPath, "ghost7_campaign.json");

        public static string Title(ChapterId id)
        {
            switch (id)
            {
                case ChapterId.Night1Yard: return "첫째 밤 — 야드";
                case ChapterId.Night2Hall: return "둘째 밤 — 홀";
                default: return "마지막 밤 — 금고";
            }
        }

        public static string Subtitle(ChapterId id)
        {
            switch (id)
            {
                case ChapterId.Night1Yard: return "폐기 이틀 전 · 01:40";
                case ChapterId.Night2Hall: return "폐기 하루 전 · 01:55";
                default: return "폐기 당일 · 02:10";
            }
        }

        // ---------------- 밤별 목표 ----------------

        /// <summary>마지막 밤이 아니면 이 밤의 목표 문구(탈출 전)</summary>
        public static string ObjectiveText => Active == ChapterId.Night1Yard
            ? "목표: 크레인 7 정지 기록판을 찍어라" // 어디인지는 화면 표시 · 목표 칸 아래 줄(ObjectiveMarker)
            : "목표: 사무동 열쇠를 본떠라";

        public static string GoalBanner => Active == ChapterId.Night1Yard
            ? "촬영 완료 — 부두의 오토바이로 돌아가라"
            : "본뜨기 완료 — 하역문 밖으로 돌아가라";

        public static Vector3 ObjectivePos => ObjectiveHint;
        static Vector3 ObjectiveHint => Active == ChapterId.Night1Yard ? new Vector3(-26f, 0f, -6.05f) : new Vector3(-13.7f, 0f, 16.2f);

        /// <summary>브리핑 본문(핵심 3줄, 2026-12-22에 줄임). 마지막 밤이면 null(GameUI의 원래 브리핑)</summary>
        public static string BriefingStory()
        {
            switch (Active)
            {
                case ChapterId.Night1Yard:
                    return GameUI.ThreeLines("한도윤 사고의 원본 기록이 <color=#FFE0A0>모레 아침 9시</color>에 폐기된다.",
                        "야드에 걸린 <b>크레인 7 정지 기록판</b>을 찍는다.", "서쪽 부두 <b>오토바이</b>로 돌아온다.");
                case ChapterId.Night2Hall:
                    return GameUI.ThreeLines("금고로 가려면 <color=#FFE0A0>사무동 열쇠</color>가 있어야 한다.",
                        "홀 경비실 <b>사물함</b>에서 열쇠의 본을 뜬다.", "하역문 밖 <b>시작 지점</b>으로 돌아온다.");
                default:
                    return null;
            }
        }

        // ---------------- 시작 ----------------

        /// <summary>저장은 첫 씬보다 먼저 읽는다(2026-12-23). 제목 화면은 GameUI.Awake에서 만드는데 저장을 그 뒤(Boot)에 읽어,
        /// 게임을 껐다 켜면 「이어 하기」가 안 나오고 깬 밤도 잠겨 보였다(「작전 시작」을 누르면 저장이 새로 만들어져 진행이 사라졌다).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LoadBeforeTitle()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-chapter-save") savePathOverride = args[i + 1];
            Load();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("ChapterRunner");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<ChapterRunner>();
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-chapter-save") savePathOverride = args[i + 1];
                if (args[i] == "-chapter" && int.TryParse(args[i + 1], out int n)) { Active = (ChapterId)Mathf.Clamp(n, 1, 3); Campaign = false; FromMenu = true; }
            }
            Load();
            GameManager.PlayBegan += inst.OnPlayBegan;
            GameManager.FlowChanged += inst.OnFlowChanged;
            // AfterSceneLoad는 첫 씬의 PlayBegan(자동 시험이 바로 시작하는 경우)보다 늦을 수 있다 → 이미 플레이 중이면 한 번 적용
            var gm = GameManager.Instance;
            if (gm != null && gm.Flow == GameManager.FlowState.Playing) inst.OnPlayBegan();
            Debug.Log($"[Chapter] 시작: 밤 {(int)Active}, 저장 다음 밤 {Data.next}, 파일 {SavePath}");
        }

        // ---------------- 타이틀 · 결과 화면에서 부르는 것 ----------------

        public static void NewCampaign()
        {
            pendingNew = true; // 저장은 작전 개시(OnPlayBegan) 때 새로 만든다 — 브리핑에서 「뒤로」 가면 이어 하기가 그대로 남는다
            Active = ChapterId.Night1Yard;
            Campaign = true;
            FromMenu = true;
            CheckpointData.Clear(); PlayerBehaviorLog.Reset(); // 지휘가 배운 것은 그 밤 안에서만(재시도 때) 쓴다: 앞 밤의 기록이 남아 새 밤 첫 시도부터 경비 자리가 바뀌고, 껐다 켜면 또 달랐다(2026-12-24)
            PuzzleState.NewRun(); Session.TutorialShown.Clear(); // 새로 잡은 사람에게 도움말을 처음부터
            OpeningCinematic.Arm(); // 2026-12-27 오프닝: 새 작전의 브리핑이 열릴 때 한 번 재생(Story/OpeningCinematic.cs)
            Debug.Log("[Chapter] 새 작전(작전 개시 때 저장을 새로 만듦)");
        }

        static bool pendingNew;

        public static void ContinueCampaign()
        {
            pendingNew = false; OpeningCinematic.Disarm(); // 이어 하기에는 오프닝 없음
            Active = (ChapterId)Mathf.Clamp(Data.next, 1, 3);
            Campaign = true;
            FromMenu = true;
            CheckpointData.Clear(); PlayerBehaviorLog.Reset();
            // 결과 화면에서 「다음 밤」 대신 타이틀로 나갔다가 이어 하면 분식집 장면을 건너뛰던 문제(2026-12-16 점검 13)
            int last = (int)Active - 1;
            if (last >= 1 && Data.interludeSeen < last) interludeAfter = last;
        }

        /// <summary>밤 고르기: 다음 밤을 고르면 이어지는 작전, 이미 깬 밤이면 연습 판(저장을 바꾸지 않음)</summary>
        public static void PlayNight(ChapterId id)
        {
            if ((int)id == Data.next) { ContinueCampaign(); return; } // 이어 하기와 같다(못 본 밤 사이 장면까지)
            pendingNew = false; OpeningCinematic.Disarm(); // 밤 고르기(연습 판)에는 오프닝 없음
            Active = id;
            Campaign = false;
            FromMenu = true;
            CheckpointData.Clear(); PlayerBehaviorLog.Reset();
        }

        public static bool Unlocked(ChapterId id) => (int)id <= Mathf.Max(1, Data.next);

        public static bool CanGoNext => GameManager.Instance != null && GameManager.Instance.CurrentResult == GameManager.Result.Won && !IsFinal;

        /// <summary>결과 화면 「다음 밤」: 씬을 다시 불러 다음 밤 브리핑을 연다</summary>
        public static void GoToNextNight()
        {
            if (!CanGoNext) return;
            Active = (ChapterId)((int)Active + 1);
            Campaign = Campaign || (int)Active == Data.next;
            interludeAfter = Campaign && Data.interludeSeen < (int)Active - 1 ? (int)Active - 1 : 0; // 연습 판에는 밤 사이 장면 없음
            // 2026-12-25 Fable 블라인드 평가 4번: 깬 밤에 배운 것은 다음 밤에 쓴다(예전엔 여기서 지웠다). 같은 밤 재시도에는 쌓이지 않는다(GuardDirector)
            CheckpointData.Clear(); PlayerBehaviorLog.CarryToNextNight((int)Active - 1);
            PuzzleState.NewRun();
            briefingOnLoad = true;
            FromMenu = true;
            Session.Started = false;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        // ---------------- 진행 이벤트 ----------------

        GameObject objective;

        void OnPlayBegan()
        {
            var gm = GameManager.Instance;
            // 마지막 밤이 아니면 금고 목표를 끄고 이 밤 목표를 놓는다
            foreach (var gz in FindObjectsByType<GoalZone>(FindObjectsSortMode.None)) gz.SetActiveGoal(IsFinal);
            if (objective != null) Destroy(objective);
            if (!IsFinal && gm != null && gm.Phase == GameManager.MissionPhase.Infiltrate)
                objective = ChapterObjective.Spawn(ObjectiveHint, Active == ChapterId.Night1Yard);
            if (!FromMenu) return; // 자동 시험 · 기존 데모: 예전 그대로
            if (pendingNew) { pendingNew = false; Data = new CampaignData(); Save(); }
            bool fromCp = gm != null && gm.StartedFromCheckpoint;
            StartCoroutine(ApplyLayoutNextFrame(fromCp));
            GuardRoster.Apply(Active, Campaign);
            if (!fromCp) TitleCard.Show(Title(Active), Subtitle(Active));
        }

        /// <summary>GuardDirector(적응형 지휘)가 같은 PlayBegan에서 순찰을 바꾼 뒤에 밤 배치를 건다(구독 차례가 씬마다 달라짐). 지휘가 옮긴 경비는 그대로 두고, 순찰 강화는 정해진 순찰에 건다</summary>
        System.Collections.IEnumerator ApplyLayoutNextFrame(bool fromCheckpoint)
        {
            yield return null;
            NightLayout.Apply(Active, fromCheckpoint);
            if (GuardDirector.Instance != null) GuardDirector.Instance.ApplyHeatWeights();
        }

        void OnFlowChanged(GameManager.FlowState f)
        {
            if (f != GameManager.FlowState.Result) return;
            var gm = GameManager.Instance;
            if (gm == null || gm.CurrentResult != GameManager.Result.Won || !FromMenu) return;
            int n = (int)Active;
            if (Campaign)
            {
                Data.kills[n] = KillLedger.Kills;
                Data.knockouts[n] = KillLedger.Knockouts;
                Data.detections[n] = gm.Detections;
                if (Data.guards == null || Data.guards.Length < 4) Data.guards = new int[4];
                Data.guards[n] = GuardsOnDuty;
                GuardRoster.Record(Active);
                Data.next = Mathf.Max(Data.next, n + 1);
            }
            if (Data.bestTime[n] <= 0f || gm.Elapsed < Data.bestTime[n]) Data.bestTime[n] = gm.Elapsed;
            Save();
            Debug.Log($"[Chapter] 밤 {n} 끝: 죽임 {KillLedger.Kills} 기절 {KillLedger.Knockouts} 발각 {gm.Detections} {gm.Elapsed:0.0}s, 캠페인 {Campaign}, 다음 {Data.next}");
        }

        /// <summary>마지막 밤 결말이 사흘 동안 쌓인 죽인 수를 보도록(이번 밤 포함)</summary>
        public static int CampaignKillsIncludingNow
        {
            get
            {
                int s = KillLedger.Kills;
                if (!Campaign) return s;
                for (int i = 1; i < (int)Active; i++) s += Data.kills[i];
                return s;
            }
        }

        /// <summary>지금 장면에 나와 있는 경비 수(쓰러진 경비도 센다, 조작 연습 상대는 뺀다). 조작 연습 중에는 실제 경비가 꺼져 있어 0일 수 있다 → TutorialStage.Active가 아닐 때 읽을 것</summary>
        public static int GuardsOnDuty
        {
            get
            {
                int n = 0;
                foreach (var g in GuardAI.All) if (g != null && !g.gameObject.name.StartsWith("TutorialDummy")) n++;
                return n;
            }
        }

        /// <summary>사흘 동안 근무한 경비 수의 합(이번 밤 포함). 밤마다 빈 자리를 용역이 메우므로 밤별 수를 더한다. 결말의 「전원」은 죽인 수가 이 수에 닿았을 때만 쓴다</summary>
        public static int CampaignGuardsIncludingNow
        {
            get
            {
                int now = GuardsOnDuty, s = now;
                if (!Campaign) return s;
                for (int i = 1; i < (int)Active; i++)
                    s += Data.guards != null && i < Data.guards.Length && Data.guards[i] > 0 ? Data.guards[i] : now; // 옛 저장(수가 없음)은 오늘 밤 수로 어림한다
                return s;
            }
        }

        public static int CampaignKnockoutsIncludingNow
        {
            get
            {
                int s = KillLedger.Knockouts;
                if (!Campaign) return s;
                for (int i = 1; i < (int)Active; i++) s += Data.knockouts[i];
                return s;
            }
        }

        // ---------------- 저장 ----------------

        public static void Save()
        {
            try
            {
                string path = SavePath, tmp = path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tmp, JsonUtility.ToJson(Data, true));
                if (File.Exists(path)) File.Copy(path, path + ".bak", true);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e) { Debug.LogWarning("[Chapter] 저장 실패: " + e.Message); }
        }

        static void Load()
        {
            Data = TryRead(SavePath) ?? TryRead(SavePath + ".bak") ?? new CampaignData();
        }

        static CampaignData TryRead(string p)
        {
            try
            {
                if (!File.Exists(p)) return null;
                var d = JsonUtility.FromJson<CampaignData>(File.ReadAllText(p));
                if (d == null || d.kills == null || d.kills.Length < 4) return null;
                if (d.roster == null) d.roster = new List<GuardFateRecord>();
                if (d.guards == null || d.guards.Length < 4) d.guards = new int[4];
                return d;
            }
            catch { return null; }
        }

        void Update()
        {
            // 시험용: 결과 화면에서 N = 다음 밤
            var gm = GameManager.Instance;
            if (interludeAfter > 0 && gm != null && gm.Flow == GameManager.FlowState.Briefing)
            {
                int n = interludeAfter; interludeAfter = 0;
                if (Data.interludeSeen < n) { Data.interludeSeen = n; Save(); }
                int before = 0; for (int i = 1; i < n; i++) before += Data.kills[i];
                Interlude.Show(Interlude.LinesFor(n, Data.kills[n], before));
            }
            if (gm != null && Input.GetKeyDown(KeyCode.N) && CanGoNext && gm.Flow == GameManager.FlowState.Result) GoToNextNight();
        }
    }

    /// <summary>
    /// 밤 표지: 밤 제목 한 줄, 2.9초에 걸쳐 사라진다(시간은 멈추지 않는다).
    /// 2026-12-22: 화면 전체를 어둡게 덮어 뒤에서 도는 시작 연출(얼굴 → 야드 전경)이 안 보였다 → 처음 0.35초만 검은 막, 글은 아래쪽 옅은 어둠 위에 둔다.
    /// </summary>
    public class TitleCard : MonoBehaviour
    {
        const float Hold = 2.2f, Total = 2.9f, OpenSeconds = 0.35f;
        CanvasGroup group;
        Image black;
        float t;
        static TitleCard current;
        /// <summary>밤 표지가 떠 있는 동안 true(도입 글 상자가 겹치지 않게 기다린다)</summary>
        public static bool Showing => current != null;
        void OnDestroy() { if (current == this) current = null; }

        public static void Show(string title, string sub)
        {
            var go = new GameObject("ChapterTitleCard");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            canvas.pixelPerfect = true;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var card = go.AddComponent<TitleCard>();
            current = card;
            card.group = go.AddComponent<CanvasGroup>();
            card.group.blocksRaycasts = false;
            var shade = new GameObject("Shade").AddComponent<RawImage>();
            shade.transform.SetParent(go.transform, false);
            shade.texture = Interlude.ShadeTexture(); shade.raycastTarget = false;
            var sr = shade.rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = new Vector2(1f, 0.5f); sr.offsetMin = sr.offsetMax = Vector2.zero;
            card.black = new GameObject("Bg").AddComponent<Image>();
            card.black.transform.SetParent(go.transform, false);
            card.black.color = Color.black; card.black.raycastTarget = false;
            var r = card.black.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            Font font = null;
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Arial" }, 32); } catch { }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            MakeText(go.transform, title, 76, new Color(0.62f, 0.92f, 1f), new Vector2(90f, 160f), font, FontStyle.Bold); // 2026-12-22: 왼쪽 아래 모서리. 줄 높이 약 1.3배: 작은 줄 중심 70(아래 여백 48, 위 92), 큰 줄 중심 160(아래 110 = 작은 줄 위 92 + 간격 18) 화면 맨 아래로(-270 → -430)
            MakeText(go.transform, sub, 34, new Color(0.9f, 0.93f, 0.95f), new Vector2(94f, 70f), font, FontStyle.Normal);
        }

        static void MakeText(Transform p, string s, int size, Color c, Vector2 pos, Font font, FontStyle style)
        {
            var t = new GameObject("Text").AddComponent<Text>();
            t.transform.SetParent(p, false);
            t.font = font; t.fontSize = size; t.color = c; t.text = s; t.fontStyle = style;
            t.alignment = TextAnchor.MiddleLeft; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0f, 0f, 0f, 0.85f); sh.effectDistance = new Vector2(2f, -2f);
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero; r.pivot = new Vector2(0f, 0.5f); // 왼쪽 아래 모서리 기준
            r.anchoredPosition = pos; r.sizeDelta = new Vector2(1100f, 90f);
        }

        void Update()
        {
            t += Time.unscaledDeltaTime;
            if (Input.anyKeyDown && t > 0.1f && t < Hold) t = Hold; // 아무 키나 누르면 빨리 넘긴다
            black.color = new Color(0f, 0f, 0f, Mathf.Clamp01(1f - t / OpenSeconds));
            group.alpha = t < Hold ? 1f : Mathf.Clamp01((Total - t) / (Total - Hold));
            if (t > Total) Destroy(gameObject);
        }
    }
}

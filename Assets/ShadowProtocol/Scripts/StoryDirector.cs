using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 이야기 연출(2026-12-11, STORY.md 5판 「7번 창고」): 무전 대사(마더·아르고스·경비 잡담·기록 조각),
    /// 아르고스 「침입자 정체 확신도」, 금고의 사고 원본 기록, 수색조 출동, 탈출 지점의 결말 선택.
    /// 씬을 고치지 않도록 GameManager가 있는 씬이 열리면 스스로 생긴다.
    /// 5판: 화면(밤 항구·레이저·무장 경비)의 무게에 맞춰 목표를 "아침 9시에 폐기될 사고 기록"으로 바꿨다(사용자 지시 2026-12-11).
    /// 게임 장치와 이야기를 묶는다: 적응형 경비 AI가 플레이어 행동을 배울수록 침입자를 좁혀 가고(미확인 → 내부 구조를 아는 자 → 전문 침입자),
    /// 금고에서 GHOST-7이라고 맞힌다. 그 기록을 지우지 않고 남긴 것도 아르고스였다.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class StoryDirector : MonoBehaviour
    {
        public static StoryDirector Instance { get; private set; }

        // 화자 색(STORY.md 대사 원칙)
        public const string Mother = "<color=#FF9EC8>마더</color>  ";
        public const string Argus = "<color=#7FD8FF>아르고스</color>  ";
        public const string Record = "<color=#A9B4BC>기록</color>  ";
        public const string Self = "<color=#FFFFFF><b>GHOST-7</b></color>  ";
        static string Guard(string callSign) => $"<color=#FFD24D>{callSign}</color>  ";

        /// <summary>재시작해도 같은 대사를 되풀이하지 않는다(처음부터 다시 하면 비운다)</summary>
        static readonly HashSet<string> spoken = new HashSet<string>();
        /// <summary>아르고스가 잰 침입자 정체 확신도(%)</summary>
        public static int Certainty { get; private set; } = 61;
        static readonly List<string> reasons = new List<string>();
        public static IReadOnlyList<string> CertaintyReasons => reasons;

        /// <summary>확신도에 따른 아르고스의 분류(서버실 화면 문구와 같은 문턱: 74·85·98)</summary>
        public static string ClassName(int c) =>
            c >= 98 ? "GHOST-7" : c >= 85 ? "전문 침입자" : c >= 74 ? "내부 구조를 아는 자" : "미확인 침입체";

        /// <summary>서버실 정문 홀 쪽(정문은 x 9~11, z 11.5)</summary>
        public static readonly Vector3 VaultDoorHall = new Vector3(10f, 0f, 9.6f);
        /// <summary>수색조가 뒤지는 곳: 탈출 길목인 홀 가운데(금고 문 앞이 아니다 — 레이저 칸 안에서는 피할 곳이 없다)</summary>
        public static readonly Vector3 SearchPoint = new Vector3(4.5f, 0f, 3.5f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null || FindAnyObjectByType<GameManager>() == null) return;
            new GameObject("StoryDirector").AddComponent<StoryDirector>();
        }

        GameManager gm;
        PlayerController player;
        int lastKo, lastDet, lastNotes;
        GameManager.MissionPhase lastPhase;
        float chatterCool = 12f, darkStill, t;
        int chatterIdx;
        readonly List<(string label, Bounds b)> zones = new List<(string, Bounds)>();
        bool begun;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; GameManager.PlayBegan -= OnPlayBegan; }

        void Start()
        {
            gm = GameManager.Instance;
            player = gm != null ? gm.player : FindAnyObjectByType<PlayerController>();
            foreach (var z in FindObjectsByType<CheckpointZone>(FindObjectsSortMode.None))
                zones.Add((z.label, new Bounds(z.transform.position, z.size)));
            GameManager.PlayBegan += OnPlayBegan;
            if (gm != null && gm.Flow == GameManager.FlowState.Playing) OnPlayBegan();
        }

        void OnPlayBegan()
        {
            if (begun) return;
            begun = true;
            if (gm != null && !gm.StartedFromCheckpoint) { spoken.Clear(); Certainty = 61; reasons.Clear(); }
            lastKo = gm != null ? gm.Knockouts : 0;
            lastDet = gm != null ? gm.Detections : 0;
            lastNotes = PuzzleState.NotesRead.Count;
            lastPhase = gm != null ? gm.Phase : GameManager.MissionPhase.Infiltrate;
            // STORY.md 5판: 새로 시작할 때만 프롤로그 카드
            if (gm == null || !gm.StartedFromCheckpoint) StartCoroutine(Prologue());
            StartCoroutine(Lines("intro", 7.5f,
                (Mother + "7번 창고 앞이지? 거기가 그 야드야. 아침 9시 전에 기록 가져와.", 5f),
                (Argus + "야간 경계 시작. 침입체 정체 분석 가동. 이상 없음.", 4.5f)));
        }

        bool Once(string key) => spoken.Add(key);

        /// <summary>프롤로그(STORY.md 5판): 해령항의 새벽, 3주 전의 사고. 6초 뒤 사라진다.</summary>
        IEnumerator Prologue()
        {
            if (!Once("prologue")) yield break;
            yield return new WaitForSeconds(0.6f);
            if (GameUI.Instance != null)
                GameUI.Instance.ShowStoryCard("해령항, 새벽 1시 40분",
                    "바람은 잦아들었고, 부두의 크레인 경고등만 붉게 깜박인다.\n\n" +
                    "3주 전 이 시각, 7번 창고에서 한 사람이 쓰러졌다.\n" +
                    "회사는 그를 탓하고 서류를 닫았다.\n\n" +
                    "<color=#FFE0A0>아침 9시, 그날 밤의 기록이 지워진다.</color>", 6.5f, false);
        }

        static void Say(string text, float seconds) => GuardDirector.Say(text, seconds);

        IEnumerator Lines(string key, float delay, params (string text, float sec)[] lines)
        {
            if (!Once(key)) yield break;
            if (delay > 0f) yield return new WaitForSeconds(delay);
            foreach (var l in lines) Say(l.text, l.sec);
        }

        /// <summary>다른 장치(휘파람 등)가 아르고스에게 단서를 넘긴다</summary>
        public static void Evidence(int amount, string reason, string key)
        {
            if (Instance != null && Instance.begun) Instance.AddCertainty(amount, reason, key);
        }

        void AddCertainty(int amount, string reason, string key)
        {
            if (!Once("h_" + key)) return;
            int before = Certainty;
            Certainty = Mathf.Min(97, Certainty + amount); // 98%는 금고에서
            reasons.Add(reason);
            // 10% 단위를 넘을 때마다 아르고스 방송(침입자가 좁혀지는 압박)
            if (Certainty / 10 > before / 10)
                Say(Argus + $"침입체 분석 — {reason}. 확신도 {Certainty}%. 분류: {ClassName(Certainty)}.", 5.5f);
        }

        void Update()
        {
            if (gm == null || !begun || !GameManager.GameplayActive || player == null) return;
            float dt = Time.deltaTime;
            t += dt;

            // 첫 기절: 아무도 다치게 하지 않는 이유 = 그날 밤 같은 야드에 있던 사람들
            if (gm.Knockouts > lastKo)
            {
                lastKo = gm.Knockouts;
                StartCoroutine(Lines("ko1", 1.4f, (Mother + "기절만 시켰지? 잘했어. 저 사람들도 그날 밤 그 야드에 있었어.", 5f)));
                AddCertainty(9, "경비를 해치지 않고 재움", "ko");
            }
            // 첫 발각
            if (gm.Detections > lastDet)
            {
                lastDet = gm.Detections;
                StartCoroutine(Lines("det1", 2.5f, (Mother + "들켰어? 괜찮아. 나도 처음엔 그랬어. 숨 한 번 고르고 다시 해.", 4.5f)));
                AddCertainty(6, "발각 직후 엄폐 — 훈련된 반응", "det");
            }
            // 기록 조각(코드 쪽지): 읽은 순서대로 그날 밤의 은폐가 드러난다
            int notes = PuzzleState.NotesRead.Count;
            if (notes > lastNotes)
            {
                lastNotes = notes;
                ShowFragment(notes);
                if (notes == 2) AddCertainty(7, "사고 관련 서류만 골라 읽음", "notes");
            }
            // 어두운 곳에서 꼼짝 않고 오래 머묾
            darkStill = !player.IsMoving && player.Brightness < 0.5f ? darkStill + dt : 0f;
            if (darkStill > 7f) AddCertainty(8, "감시 사각을 알고 기다림 — 내부 구조 숙지", "still");

            // 구역 진입
            Vector3 p = player.transform.position + Vector3.up * 0.5f;
            foreach (var z in zones)
            {
                if (!z.b.Contains(p)) continue;
                if (z.label.Contains("홀")) StartCoroutine(Lines("z_hall", 0.5f, (Mother + "천창 달빛 보이지? 빛줄기는 밟지 말고 그림자로만 가. 금고는 북동쪽 서버실.", 5.5f)));
                else if (z.label.Contains("사무")) StartCoroutine(Lines("z_office", 0.5f, (Mother + "쪽지 보이면 읽어 둬. 덮은 일은 늘 서류에 자국을 남겨.", 4.5f)));
                else if (z.label.Contains("서버")) StartCoroutine(Lines("z_server", 0.5f, (Mother + "레이저는 숨 쉬듯 켜졌다 꺼져. 박자를 세. 서두르지 마.", 4.5f)));
            }

            // 금고 회수 → 탈출 단계로 바뀐 순간 = 기록 공개 + 수색조 출동
            if (gm.Phase != lastPhase)
            {
                lastPhase = gm.Phase;
                if (gm.Phase == GameManager.MissionPhase.Extract) StartCoroutine(Reveal());
            }

            Chatter(dt);
        }

        // ---------------- 기록 조각 ----------------
        static readonly string[][] Fragments =
        {
            new[] { "11월 20일 하역 일지 — 「마감 03:00. 크레인7 안전 정지 해제 승인: ______」 서명란이 긁혀 지워져 있다." },
            new[] { "근무 수칙 개정(11월 21일) — 「7번 야드 사고 언급 금지. 외부 문의는 홍보팀으로.」" },
            new[] { "폐기 예정 목록 — 「#0417 사고 원본 기록. 감사 보존 종료 내일 09:00, 금고에서 꺼내 물리 폐기.」" },
            new[] { "아르고스 기록 — 「02:14 안전 정지 해제, 사유: 마감. 이후 삭제 요청 3회 — 거부.」" },
        };

        void ShowFragment(int n)
        {
            if (n < 1 || n > Fragments.Length) return;
            if (!Once("frag" + n)) return;
            foreach (var line in Fragments[n - 1]) Say(Record + line, 6.5f);
            if (n == 3) StartCoroutine(Lines("frag3m", 6.8f, (Mother + "9시라…… 시간 없어. 서둘러.", 4f)));
        }

        // ---------------- 경비 잡담 ----------------
        static readonly string[] ChatterLines =
        {
            "도윤이 형, 아직 못 깨어났대.",
            "그날 밤 나도 야드에 있었어. 크레인 소리가 평소랑 달랐는데……",
            "금고에 종이 몇 장 넣어 놓고 레이저까지 깔았어. 뭘 그렇게 숨기는지.",
            "사고 얘기 하지 말래. 하지 말라니까 더 생각나.",
            "부두 앞 분식집, 새벽에도 불 켜져 있더라. 형 자리 아직 비워 둔대.",
            "……그날 안전장치, 누가 끈 건지 다들 알잖아.",
        };

        void Chatter(float dt)
        {
            chatterCool -= dt;
            if (chatterCool > 0f || chatterIdx >= ChatterLines.Length) return;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State != GuardState.Patrol || g.Suspicion > 0.05f) continue;
                if ((g.transform.position - player.transform.position).sqrMagnitude > 9f * 9f) continue;
                Say(Guard(g.callSign) + ChatterLines[chatterIdx++], 5f);
                chatterCool = 28f;
                return;
            }
        }

        // ---------------- 기록 공개 + 수색조 ----------------
        IEnumerator Reveal()
        {
            if (!Once("reveal")) yield break;
            Certainty = 98;
            reasons.Add("금고에서 사고 원본 기록만 가져감");
            yield return new WaitForSeconds(1.2f);
            ShowRevealCard(9f);
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.radioBeep, 0.3f);
            yield return new WaitForSeconds(2.5f);
            Say(Self + "……사고가 아니었네.", 3.5f);
            Say(Mother + "그래. 사고가 아니었어.", 3.5f);
            Say(Mother + "40년 전엔 금고 앞에서 사람 얼굴 보고 손을 거뒀어. 오늘은 그 얼굴들 때문에 열어 달라고 한 거야.", 6f);
            Say(Argus + "경고. 침입체 재분석. 확신도 98%.", 4.5f);
            Say(Argus + "분류 확정 — GHOST-7. 수색조, 홀을 수색하라.", 5f);
            Say(Mother + "수색조가 홀로 온대. 오토바이 시동 걸어 놨어. 뒤돌아보지 말고 시작 지점으로 와.", 5f);
            // 레이저 칸을 빠져나올 시간을 준 뒤 출발한다
            yield return new WaitForSeconds(8f);
            int sent = DispatchSearchTeam(2);
            if (sent > 0) Say("<color=#FFD24D>수색조</color>  홀 수색 시작! 구석구석 봐!", 3.5f);
        }

        /// <summary>
        /// 수색조(액션 요소, 2026-12-11): 깨어 있는 순찰 경비 중 홀 가운데(SearchPoint)에서 가까운 n명이 그곳을 뒤지러 온다.
        /// 들킨 것은 아니다(의심 상태) — 탈출 길에 긴장을 더할 뿐, 숨거나 캣워크로 돌아가면 피할 수 있다.
        /// 금고 문 8 m 안의 경비는 뽑지 않는다(1차: 정문 경비가 문 앞으로 와 레이저 칸 안의 주인공을 봐 피할 길 없이 잡혔다).
        /// </summary>
        public static int DispatchSearchTeam(int n)
        {
            var list = new List<GuardAI>();
            foreach (var g in GuardAI.All)
                if (g != null && !g.IsKnockedOut && g.State == GuardState.Patrol && !g.stationary
                    && (g.transform.position - VaultDoorHall).sqrMagnitude > 8f * 8f) list.Add(g);
            list.Sort((a, b) => (a.transform.position - SearchPoint).sqrMagnitude.CompareTo((b.transform.position - SearchPoint).sqrMagnitude));
            int sent = 0;
            foreach (var g in list)
            {
                if (sent >= n) break;
                g.Investigate(SearchPoint);
                sent++;
            }
            Debug.Log($"[ShadowProtocol] 수색조 출동: {sent}명 → 홀 가운데");
            return sent;
        }

        public static void ShowRevealCard(float seconds)
        {
            if (GameUI.Instance == null) return;
            GameUI.Instance.ShowStoryCard("벨로스 기밀 보관 #0417",
                "<b>아르고스 원본 로그</b> — 11월 20일, 7번 야드\n" +
                "02:14  크레인7 안전 정지 해제 · 사유: 하역 마감\n" +
                "02:31  크레인7 하역 중 충돌 · 02:32 작업자 1명 부상\n" +
                "<color=#8C99A3>보고서 기재: 「작업자 부주의」</color>\n\n" +
                "<color=#FFE0A0>삭제 요청 3회 — 거부. 사실 기록은 삭제하지 않는다.</color>", seconds);
        }

        // ---------------- 결말 ----------------
        public static readonly string[] EndingTitles = { "", "돌려줄 곳으로", "모두가 보는 곳으로" };

        public static string EndingText(int ending)
        {
            switch (ending)
            {
                case 1:
                    return "아침 8시, 기록은 한도윤의 가족과 변호사에게 넘어갔다.\n" +
                           "9시, 폐기 대신 <color=#7CFFB0>재조사</color>가 시작됐다.\n" +
                           Mother + "수고했어, 일곱째. 오늘은 그 자리에 네가 앉아.";
                case 2:
                    return "새벽 3시, 원본 로그가 공개됐다. 아침이 오기 전에 항구의 크레인이 멈췄고, 벨로스는 <color=#7CFFB0>재조사</color>를 발표했다.\n" +
                           "뉴스에는 「GHOST-7」이라는 이름도 함께 실렸다.\n" +
                           Mother + "……이제 숨을 데가 없겠네. 그래도 잘했어.";
            }
            return "";
        }

        /// <summary>탈출 지점 선택 직전 대사</summary>
        public static void SayChoicePrompt()
        {
            Say(Mother + "기록은 무사하지? 이제 이걸 어디로 보낼래?", 4f);
        }
    }
}

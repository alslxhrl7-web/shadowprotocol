using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 이야기 연출(2026-12-11, STORY.md 3판 「한밤의 레시피」): 무전 대사(마더·아르고스·경비 잡담·기록 조각),
    /// 아르고스 「침입자 정체 확신도」, 금고의 레시피 카드, 수색조 출동, 탈출 지점의 결말 선택.
    /// 씬을 고치지 않도록 GameManager가 있는 씬이 열리면 스스로 생긴다.
    /// 2판(침몰선 금관·기억 상실)의 역사 요소를 빼고 가볍게 즐기는 도둑 활극으로 바꿨다(사용자 지시 2026-12-11).
    /// 게임 장치와 이야기를 묶는다: 적응형 경비 AI가 플레이어 행동을 배울수록 침입자 정체를 다시 짚는데,
    /// 고양이 → 너구리 → 택배 상자로 계속 틀리다가 금고에서야 "전설의 도둑 GHOST-7"이라고 맞힌다.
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
            c >= 98 ? "전설의 도둑 GHOST-7" : c >= 85 ? "움직이는 택배 상자" : c >= 74 ? "대형 너구리" : "길고양이";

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
            StartCoroutine(Lines("intro", 1.2f,
                (Mother + "7번 창고 도착했지? 아침 9시 전에 내 레시피 찾아와.", 4.5f),
                (Argus + "야간 경계 시작. 침입체 정체 분석 가동. 오늘도 완벽할 예정.", 4.5f)));
        }

        bool Once(string key) => spoken.Add(key);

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
            // 10% 단위를 넘을 때마다 아르고스 방송(분류가 바뀌는 순간이 웃음 포인트)
            if (Certainty / 10 > before / 10)
                Say(Argus + $"침입체 분석 — {reason}. 확신도 {Certainty}%. 분류: {ClassName(Certainty)}.", 5.5f);
        }

        void Update()
        {
            if (gm == null || !begun || !GameManager.GameplayActive || player == null) return;
            float dt = Time.deltaTime;
            t += dt;

            // 첫 기절: 아무도 다치게 하지 않는 이유 = 다 가게 손님 될 사람들
            if (gm.Knockouts > lastKo)
            {
                lastKo = gm.Knockouts;
                StartCoroutine(Lines("ko1", 1.4f, (Mother + "기절만 시켰지? 착하다. 다 우리 가게 손님 될 사람들이야.", 5f)));
                AddCertainty(9, "경비를 재우고 바르게 눕힘(고양이는 이러지 않음)", "ko");
            }
            // 첫 발각
            if (gm.Detections > lastDet)
            {
                lastDet = gm.Detections;
                StartCoroutine(Lines("det1", 2.5f, (Mother + "들켰어? 괜찮아, 괜찮아. 숨 한 번 고르고 다시 해.", 4.5f)));
                AddCertainty(6, "들키자 숨음(너구리 행동과 일치)", "det");
            }
            // 기록 조각(코드 쪽지): 읽은 순서대로 벨로스가 꾸민 일이 드러난다
            int notes = PuzzleState.NotesRead.Count;
            if (notes > lastNotes)
            {
                lastNotes = notes;
                ShowFragment(notes);
                if (notes == 2) AddCertainty(7, "서류를 읽음(너구리는 글을 못 읽음)", "notes");
            }
            // 어두운 곳에서 꼼짝 않고 오래 머묾
            darkStill = !player.IsMoving && player.Brightness < 0.5f ? darkStill + dt : 0f;
            if (darkStill > 7f) AddCertainty(8, "어둠 속에서 미동 없음(택배 상자 의심)", "still");

            // 구역 진입
            Vector3 p = player.transform.position + Vector3.up * 0.5f;
            foreach (var z in zones)
            {
                if (!z.b.Contains(p)) continue;
                if (z.label.Contains("홀")) StartCoroutine(Lines("z_hall", 0.5f, (Mother + "금고는 북동쪽 서버실 안쪽. 연구팀이 거기 꽁꽁 숨겨 놨대.", 5f)));
                else if (z.label.Contains("사무")) StartCoroutine(Lines("z_office", 0.5f, (Mother + "쪽지 보이면 읽어 둬. 금고 비밀번호가 조각조각 흩어져 있어.", 4.5f)));
                else if (z.label.Contains("서버")) StartCoroutine(Lines("z_server", 0.5f, (Mother + "거의 다 왔어. 레이저 조심하고, 카드 구기지 마.", 4.5f)));
            }

            // 금고 회수 → 탈출 단계로 바뀐 순간 = 레시피 공개 + 수색조 출동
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
            new[] { "벨로스 연구팀 메모 — 「소스 재현 실험 212번째: 실패. 맵기만 하고 그 맛이 안 남. 팀장님 우심.」" },
            new[] { "야간 근무 수칙 — 「창고 안 떡볶이 배달 금지. 아르고스가 냄새를 침입자로 오인함(3회).」" },
            new[] { "특허 출원서 초안 — 「'벨로스 황금소스' 출원 내일 09:00. 원본 카드는 금고 #0417 보관.」" },
            new[] { "아르고스 학습 로그 — 「어제 침입체: 고양이 1, 바람 2, 퇴근 안 한 팀장님 1.」" },
        };

        void ShowFragment(int n)
        {
            if (n < 1 || n > Fragments.Length) return;
            if (!Once("frag" + n)) return;
            foreach (var line in Fragments[n - 1]) Say(Record + line, 6.5f);
            if (n == 3) StartCoroutine(Lines("frag3m", 6.8f, (Mother + "내일 아침 9시라…… 시간 없다. 서둘러.", 4f)));
        }

        // ---------------- 경비 잡담 ----------------
        static readonly string[] ChatterLines =
        {
            "아르고스가 또 나를 침입자로 찍었어. 화장실 다녀온 건데.",
            "연구팀이 또 떡볶이 시켰대. 3년째 그 맛을 못 낸다나.",
            "금고에 쪽지 한 장 넣어 놓고 레이저까지 깔았어. 그게 그렇게 대단해?",
            "어제 고양이 한 마리 때문에 경보가 세 번 울렸잖아.",
            "솔직히 나도 그 분식집 단골이었어. ……쉿, 회사엔 비밀.",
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

        // ---------------- 레시피 공개 + 수색조 ----------------
        IEnumerator Reveal()
        {
            if (!Once("reveal")) yield break;
            Certainty = 98;
            reasons.Add("금고 앞에서 레시피를 읽고 감탄함");
            yield return new WaitForSeconds(1.2f);
            ShowRevealCard(9f);
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.radioBeep, 0.3f);
            yield return new WaitForSeconds(2.5f);
            Say(Self + "……비법이 이 한 줄이야?", 3.5f);
            Say(Mother + "그 한 줄이 40년이야. 구기지 말고 들고 와.", 4.5f);
            Say(Argus + "경고. 침입체 재분석. 확신도 98%.", 4.5f);
            Say(Argus + "분류 변경 — 택배 상자 → 전설의 도둑 GHOST-7. 수색조, 홀을 뒤져라!", 5f);
            Say(Mother + "수색조가 홀로 온대. 오토바이 시동 걸어 놨어, 시작 지점으로 와!", 5f);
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
                "<b>원본 레시피 카드</b> — 「마더 떡볶이」 소스, 1986년 손글씨\n" +
                "연구팀 메모: 성분 분석 완료, 같은 맛 재현 실패(212회)\n\n" +
                "<size=30><b>비법 마지막 줄</b></size>\n" +
                "<color=#FFE0A0>「손님 얼굴 보고, 고춧가루 한 숟갈 더.」</color>", seconds);
        }

        // ---------------- 결말 ----------------
        public static readonly string[] EndingTitles = { "", "원조의 귀환", "모두의 떡볶이" };

        public static string EndingText(int ending)
        {
            switch (ending)
            {
                case 1:
                    return Mother + "수고했어. 오늘 밤 떡볶이는 곱빼기다.\n" +
                           "아침 9시, 벨로스 특허 출원은 <color=#7CFFB0>「원본 증빙 없음」으로 보류</color>됐다.\n" +
                           "「마더 떡볶이」 앞에는 여느 때처럼 긴 줄이 섰다.";
                case 2:
                    return "새벽 3시, 레시피 카드 사진이 인터넷에 올라간다 — <color=#7CFFB0>「이미 공개된 레시피는 특허를 받을 수 없습니다」</color>\n" +
                           "벨로스 황금소스 출시 취소. 전국에서 따라 만든 떡볶이 사진이 쏟아진다.\n" +
                           Mother + "……그래 봤자 이 맛은 아무도 못 내. 원조는 하나거든.";
            }
            return "";
        }

        /// <summary>탈출 지점 선택 직전 대사</summary>
        public static void SayChoicePrompt()
        {
            Say(Mother + "카드는 무사하지? 자, 이제 이걸 어떻게 할래?", 4f);
        }
    }
}

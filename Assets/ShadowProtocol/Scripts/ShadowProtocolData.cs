using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>플레이어 설정(PlayerPrefs 저장).</summary>
    public static class GameSettings
    {
        public static event System.Action Changed;

        static bool loaded;
        static float sens, music, sfx, fov;
        static bool invertY, blood;

        static float Safe(float v, float lo, float hi, float def) => float.IsNaN(v) || float.IsInfinity(v) ? def : Mathf.Clamp(v, lo, hi);

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            // 2026-12-11 점검: 레지스트리 값이 깨지면(NaN·범위 밖) 카메라·소리가 망가지므로 메뉴 슬라이더 범위로 제한한다
            sens = Safe(PlayerPrefs.GetFloat("sp.sens", 2.2f), 0.5f, 6f, 2.2f);
            invertY = PlayerPrefs.GetInt("sp.invy", 0) == 1;
            music = Safe(PlayerPrefs.GetFloat("sp.music", 0.6f), 0f, 1f, 0.6f);
            sfx = Safe(PlayerPrefs.GetFloat("sp.sfx", 0.85f), 0f, 1f, 0.85f);
            fov = Safe(PlayerPrefs.GetFloat("sp.fov", 60f), 50f, 85f, 60f);
            blood = PlayerPrefs.GetInt("sp.blood", 1) == 1;
        }

        public static float MouseSensitivity { get { Load(); return sens; } set { Load(); sens = value; PlayerPrefs.SetFloat("sp.sens", value); Changed?.Invoke(); } }
        public static bool InvertY { get { Load(); return invertY; } set { Load(); invertY = value; PlayerPrefs.SetInt("sp.invy", value ? 1 : 0); Changed?.Invoke(); } }
        public static float MusicVolume { get { Load(); return music; } set { Load(); music = value; PlayerPrefs.SetFloat("sp.music", value); Changed?.Invoke(); } }
        public static float SfxVolume { get { Load(); return sfx; } set { Load(); sfx = value; PlayerPrefs.SetFloat("sp.sfx", value); Changed?.Invoke(); } }
        public static float Fov { get { Load(); return fov; } set { Load(); fov = value; PlayerPrefs.SetFloat("sp.fov", value); Changed?.Invoke(); } }
        /// <summary>피 표현(19세 기준: 암살 · 전투의 피 튀김과 바닥 핏자국). 끄면 피 튀김 · 핏자국이 나오지 않는다.</summary>
        public static bool Blood { get { Load(); return blood; } set { Load(); blood = value; PlayerPrefs.SetInt("sp.blood", value ? 1 : 0); Changed?.Invoke(); } }
    }

    /// <summary>한 번 실행하는 동안 유지되는 상태(씬을 다시 불러와도 남는다).</summary>
    public static class Session
    {
        /// <summary>타이틀을 지나 임무를 시작한 적이 있으면 true(재시작 시 타이틀을 건너뛴다)</summary>
        public static bool Started;
        public static readonly HashSet<string> TutorialShown = new HashSet<string>();
    }

    /// <summary>마지막 체크포인트(실패 시 여기서 다시 시작).</summary>
    public static class CheckpointData
    {
        public static bool Has;
        public static int Index = -1;
        public static string Label;
        public static Vector3 Position;
        public static float Yaw;
        public static int Throwables = 0;
        public static bool Extract;
        public static float Elapsed;
        public static int Detections;
        public static float CombatDamage;
        public static int Kills, Knockouts; // 2026-12-25 3차: 체크포인트 전에 죽이거나 기절시킨 수(결과 화면 표시)
        /// <summary>2026-12-26 Fable 4차 10번: 같은 체크포인트(Index)에서 다시 시작한 횟수(= 그 체크포인트 뒤 쓰러진 횟수)</summary>
        public static int Retries, RetryIndex = -1;
        /// <summary>체크포인트에서 다시 시작할 때 GameManager가 부른다</summary>
        public static void CountRetry() { if (RetryIndex == Index) Retries++; else { RetryIndex = Index; Retries = 1; } }
        public static readonly HashSet<int> SavedKeys = new HashSet<int>();
        /// <summary>열어 둔 보안문 · 내린 배전반(이름). 2026-12-24: 되살리지 않아 서버실에서 다시 시작하면 두 문이 다시 잠겨 갇혔다</summary>
        public static readonly HashSet<string> Opened = new HashSet<string>();

        public static void Clear()
        {
            Has = false; Index = -1; Label = null; Throwables = 0; Extract = false;
            Elapsed = 0f; Detections = 0; CombatDamage = 0f; Kills = Knockouts = 0; Retries = 0; RetryIndex = -1;
            SavedKeys.Clear(); Opened.Clear();
            PuzzleState.NewRun();
        }
    }

    /// <summary>
    /// 퍼즐 상태. 보안 코드(4자리)와 색 순서는 판마다 무작위(처음부터 다시 시작하면 새로 만든다).
    /// 체크포인트 재시작에서는 같은 코드·읽은 쪽지를 유지한다.
    /// </summary>
    public static class PuzzleState
    {
        public static readonly string[] ColorNames = { "빨강", "파랑", "초록", "노랑" };
        public static readonly string[] ColorHex = { "FF5A4D", "4DA6FF", "5AE07A", "FFD24D" };
        public static readonly Color[] Colors = { new Color(1f, 0.35f, 0.3f), new Color(0.3f, 0.65f, 1f), new Color(0.35f, 0.88f, 0.48f), new Color(1f, 0.82f, 0.3f) };
        public static readonly string[] Icons = { "▲", "●", "■", "★" };
        // 2026-12-14 사용자: "소품이나 힌트얻는거 보면 지금 대충만든게임 그이상 그이하도 아니니까 신경좀써"
        // 쪽지 카드 본문(색 순서 = 쪽지 순서). 누가 왜 적었는지 드러나는 짧은 손글씨. 줄은 \n으로 끊어 둔다(한 줄 14자 안팎)
        public static readonly string[] NoteLines =
        {
            "교대 인수인계 메모.\n비번 또 잊으면 안 돼,\n보면 바로 찢을 것. -박",   // 경비실: 야간조 경비
            "도윤이 사물함 정리하다\n나온 쪽지. 사고 난 날\n직접 적어 둔 숫자야.",       // 사물함: 한도윤 동료
            "근무표 구석 낙서.\n지워진 '도윤 형 언제 와?'\n옆에 급히 적은 숫자.",         // 화이트보드
            "하역 반장 메모. 사고 뒤\n위에서 숫자 바꾸래서\n나는 따로 적어 둔다.",         // 상자 메모
        };

        static bool made;
        static int[] digitByColor = new int[4];
        static int[] colorOrder = new int[4];
        public static readonly HashSet<int> NotesRead = new HashSet<int>();
        /// <summary>2026-12-26 Fable 8차 3번 · 8번: 쪽지를 직접 읽어 안 조각(키패드 힌트로 안 것은 빼고) / 힌트로 안 조각</summary>
        public static readonly HashSet<int> NotesFound = new HashSet<int>(), Hinted = new HashSet<int>();
        static int seed;
        public static int Seed { get { Ensure(); return seed; } }

        public static void NewRun()
        {
            made = false;
            NotesRead.Clear(); NotesFound.Clear(); Hinted.Clear();
            Challenges.NewRun();
        }

        static void Ensure()
        {
            if (made) return;
            made = true;
            seed = System.Environment.TickCount ^ UnityEngine.Random.Range(0, int.MaxValue);
            var rng = new System.Random(seed);
            for (int i = 0; i < 4; i++) { digitByColor[i] = rng.Next(0, 10); colorOrder[i] = i; }
            for (int i = 3; i > 0; i--) { int j = rng.Next(0, i + 1); int t = colorOrder[i]; colorOrder[i] = colorOrder[j]; colorOrder[j] = t; }
        }

        /// <summary>색(쪽지) 별 숫자</summary>
        public static int DigitOf(int color) { Ensure(); return digitByColor[color]; }
        /// <summary>키패드에 표시되는 색 순서(자리 i의 색)</summary>
        public static int ColorAt(int slot) { Ensure(); return colorOrder[slot]; }
        public static string Code
        {
            get { Ensure(); var s = ""; for (int i = 0; i < 4; i++) s += digitByColor[colorOrder[i]]; return s; }
        }
    }

    /// <summary>
    /// 적응형 경비 AI가 학습하는 플레이어 행동 기록. 재시작·체크포인트 재시작에도 유지된다.
    /// </summary>
    public static class PlayerBehaviorLog
    {
        public const float CellSize = 3f;
        public static readonly Dictionary<Vector2Int, float> Heat = new Dictionary<Vector2Int, float>();
        public static readonly Dictionary<string, int> RouteUses = new Dictionary<string, int>();
        public static readonly Dictionary<string, float> CoverSeconds = new Dictionary<string, float>();
        public static readonly Dictionary<string, Vector3> CoverHidePos = new Dictionary<string, Vector3>();
        /// <summary>적용된 적응(다음 시도에도 다시 적용)</summary>
        public static readonly List<string> Applied = new List<string>();
        /// <summary>사람이 읽는 적응 기록</summary>
        public static readonly List<string> History = new List<string>();
        public static int Attempts;

        public static Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));
        public static Vector3 CellCenter(Vector2Int c) => new Vector3((c.x + 0.5f) * CellSize, 0f, (c.y + 0.5f) * CellSize);

        public static int Uses(string route) => RouteUses.TryGetValue(route, out int n) ? n : 0;

        public static void Reset()
        {
            Heat.Clear(); RouteUses.Clear(); CoverSeconds.Clear(); CoverHidePos.Clear();
            Applied.Clear(); History.Clear(); Attempts = 0;
            NightSnapshot = false; LearnCap = int.MaxValue;
        }

        // ---------------- 2026-12-25 Fable 블라인드 평가 4번 「실패로 쌓이는 어려움 막기」 ----------------
        // 「경비가 배운 것」(경로 감시 · 순찰 강화)은 쓰러져 다시 할 때 쌓지 않는다: 밤 첫 시도 때 기록을 찍어 두고, 다시 할 때마다 그 자리로 되돌린다.
        // 밤을 깨면 그 판에 배운 것을 다음 밤으로 넘긴다(CarryToNextNight). 첫째 밤에서 넘어가는 것은 한 가지(1단계)까지만.
        public static bool NightSnapshot { get; private set; }
        /// <summary>이번 밤에 걸 수 있는 「배운 것」 수 상한(경로 감시 + 순찰 강화 경비 수). 첫째 밤에서 넘어온 밤은 1</summary>
        public static int LearnCap = int.MaxValue;
        static readonly Dictionary<Vector2Int, float> sHeat = new Dictionary<Vector2Int, float>();
        static readonly Dictionary<string, int> sUses = new Dictionary<string, int>();
        static readonly Dictionary<string, float> sCover = new Dictionary<string, float>();
        static readonly Dictionary<string, Vector3> sHide = new Dictionary<string, Vector3>();
        static readonly List<string> sApplied = new List<string>(), sHistory = new List<string>();

        static void Copy<K, V>(Dictionary<K, V> from, Dictionary<K, V> to) { to.Clear(); foreach (var kv in from) to[kv.Key] = kv.Value; }
        static void Copy(List<string> from, List<string> to) { to.Clear(); to.AddRange(from); }

        /// <summary>밤 첫 시도 시작: 지금 기록(앞 밤에서 넘어온 것)을 찍어 둔다</summary>
        public static void TakeNightSnapshot()
        {
            Copy(Heat, sHeat); Copy(RouteUses, sUses); Copy(CoverSeconds, sCover); Copy(CoverHidePos, sHide); Copy(Applied, sApplied); Copy(History, sHistory);
            NightSnapshot = true;
        }

        /// <summary>같은 밤을 다시 할 때: 실패한 판에서 배운 것을 버리고 밤 시작 때로 되돌린다(시도 횟수는 그대로 센다)</summary>
        public static void RestoreNightSnapshot()
        {
            Copy(sHeat, Heat); Copy(sUses, RouteUses); Copy(sCover, CoverSeconds); Copy(sHide, CoverHidePos); Copy(sApplied, Applied); Copy(sHistory, History);
        }

        /// <summary>2026-12-26 Fable 4차 10번 「같은 체크포인트에서 3번 죽으면 배운 것 하나 줄이기」: 마지막에 배운 감시 하나를 지금 기록 · 밤 시작 기록 둘 다에서 지운다. 지운 id(없으면 null)</summary>
        public static string ForgetOne()
        {
            if (Applied.Count == 0) return null;
            string id = Applied[Applied.Count - 1];
            Applied.RemoveAt(Applied.Count - 1);
            sApplied.Remove(id);
            RouteUses.Remove(id); sUses.Remove(id); // 다음 판에 같은 길을 바로 다시 배우지 않게 센 수도 비운다
            return id;
        }

        /// <summary>밤을 깨고 다음 밤으로: 이번 판에 배운 것을 넘긴다. 첫째 밤에서 넘어가면 한 가지까지만</summary>
        public static void CarryToNextNight(int clearedNight)
        {
            NightSnapshot = false;
            LearnCap = clearedNight == 1 ? 1 : int.MaxValue;
            if (Applied.Count > LearnCap) Applied.RemoveRange(LearnCap, Applied.Count - LearnCap);
        }
    }
}

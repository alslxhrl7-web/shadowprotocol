using System;
using System.Text;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 도전 과제·최고 기록(2026-12-11, 사용자 "1등 상 탈 확률을 올려서"): 한 판을 다른 방식으로 다시 하게 만드는 장치.
    /// 잠입 액션 장르의 숙련 과제처럼 서로 부딪히는 목표(아무도 안 쓰러뜨리기 ↔ 사냥꾼, 쪽지 다 읽기 ↔ 기준 시간)를 둬서
    /// 한 번에 다 깰 수 없게 했다. 승리 순간 <see cref="Record"/>가 한 번 판정·저장하고, 결과 화면·타이틀은 읽기만 한다.
    /// 자동 시험(배치 모드·-autotest)에서는 판정·표시는 하되 저장하지 않는다(사용자 기록을 더럽히지 않게).
    /// </summary>
    public static class Challenges
    {
        public struct Def { public string name, desc; }

        public static readonly Def[] All =
        {
            new Def { name = "유령", desc = "한 번도 들키지 않고 탈출" },
            new Def { name = "그림자", desc = "아무도 쓰러뜨리지 않고 탈출" },
            new Def { name = "번개 손", desc = "3분 30초 안에 탈출" },
            new Def { name = "기록 수집가", desc = "쪽지를 모두 읽고 탈출" },
            new Def { name = "휘파람 연주자", desc = "휘파람으로 경비를 2번 불러내기" },
            new Def { name = "사냥꾼", desc = "경비 4명을 몰래 제압" },
            new Def { name = "두 개의 결말", desc = "두 결말을 모두 보기" },
        };

        const string KeyMask = "sp.ach", KeyBestTime = "sp.best.time", KeyBestGrade = "sp.best.grade", KeyEndings = "sp.endings";
        static readonly string[] GradeOrder = { "C", "B", "A", "S" };

        /// <summary>이번 판에 달성한 과제(비트)</summary>
        public static int RunMask { get; private set; }
        /// <summary>이번 판에 처음 달성한 과제(비트)</summary>
        public static int NewMask { get; private set; }
        public static bool NewBestTime { get; private set; }
        public static bool NewBestGrade { get; private set; }
        /// <summary>휘파람에 경비가 반응한 횟수(이번 판, 체크포인트 재시작에도 유지, 처음부터 하면 0)</summary>
        public static int WhistleLures;

        public static int SavedMask => PlayerPrefs.GetInt(KeyMask, 0);
        public static float BestTime => PlayerPrefs.GetFloat(KeyBestTime, 0f);
        public static string BestGrade { get { int g = PlayerPrefs.GetInt(KeyBestGrade, -1); return g >= 0 && g < GradeOrder.Length ? GradeOrder[g] : ""; } }
        public static int Count(int mask) { int n = 0; for (int i = 0; i < All.Length; i++) if ((mask & (1 << i)) != 0) n++; return n; }

        static bool Testing => Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-autotest") >= 0;

        public static void NewRun() { WhistleLures = 0; }

        /// <summary>승리 순간 한 번 부른다</summary>
        public static void Record(GameManager gm)
        {
            if (gm == null) return;
            int notesTotal = UnityEngine.Object.FindObjectsByType<CodeNote>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int endings = PlayerPrefs.GetInt(KeyEndings, 0) | (gm.Ending > 0 ? 1 << gm.Ending : 0);
            bool[] done =
            {
                gm.Detections == 0,
                gm.Knockouts == 0 && gm.CombatKnockouts == 0,
                gm.Elapsed <= gm.parTime,
                notesTotal > 0 && PuzzleState.NotesRead.Count >= notesTotal,
                WhistleLures >= 2,
                gm.Knockouts >= 4,
                (endings & 6) == 6,
            };
            int run = 0;
            for (int i = 0; i < done.Length; i++) if (done[i]) run |= 1 << i;
            int saved = SavedMask;
            RunMask = run;
            NewMask = run & ~saved;

            float best = BestTime;
            NewBestTime = best <= 0f || gm.Elapsed < best;
            int g = Array.IndexOf(GradeOrder, gm.Grade);
            NewBestGrade = g > PlayerPrefs.GetInt(KeyBestGrade, -1);

            Debug.Log($"[Challenges] 이번 판 {Count(run)}/{All.Length}(새로 {Count(NewMask)}) 쪽지 {PuzzleState.NotesRead.Count}/{notesTotal} 휘파람 유인 {WhistleLures} 결말 비트 {endings}");
            if (Testing) return;
            PlayerPrefs.SetInt(KeyMask, saved | run);
            PlayerPrefs.SetInt(KeyEndings, endings);
            if (NewBestTime) PlayerPrefs.SetFloat(KeyBestTime, gm.Elapsed);
            if (NewBestGrade) PlayerPrefs.SetInt(KeyBestGrade, g);
            PlayerPrefs.Save();
        }

        /// <summary>결과 화면 오른쪽 칸</summary>
        public static string ResultText()
        {
            int saved = Testing ? (SavedMask | RunMask) : SavedMask;
            var sb = new StringBuilder();
            sb.Append($"<color=#FFD24D><b>도전 과제</b></color>  {Count(saved)}/{All.Length}\n");
            for (int i = 0; i < All.Length; i++)
            {
                int bit = 1 << i;
                bool now = (RunMask & bit) != 0, ever = (saved & bit) != 0;
                string mark = now ? "<color=#7CFFB0>●</color>" : ever ? "<color=#5E8A74>●</color>" : "<color=#56616A>○</color>";
                string col = now ? "#FFFFFF" : ever ? "#8FA3AD" : "#6F7D86";
                sb.Append($"{mark} <color={col}><b>{All[i].name}</b></color>");
                if ((NewMask & bit) != 0) sb.Append(" <color=#FFD24D>NEW</color>");
                sb.Append($"\n   <size=15><color=#7F909A>{All[i].desc}</color></size>\n");
            }
            return sb.ToString();
        }

        /// <summary>타이틀 한 줄(기록이 없으면 빈 문자열)</summary>
        public static string TitleLine()
        {
            int saved = SavedMask;
            float best = BestTime;
            if (saved == 0 && best <= 0f) return "";
            int m = Mathf.FloorToInt(best / 60f);
            return $"도전 과제 {Count(saved)}/{All.Length}" +
                   (BestGrade != "" ? $"  ·  최고 등급 <b>{BestGrade}</b>" : "") +
                   (best > 0f ? $"  ·  최고 기록 {m:00}:{best - m * 60f:00.0}" : "");
        }
    }
}

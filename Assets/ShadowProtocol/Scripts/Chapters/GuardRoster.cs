using System.Collections;
using UnityEngine;

namespace ShadowProtocol.Chapters
{
    /// <summary>
    /// 경비 명단 이어받기(2026-12-15 사용자 결정: 깨어나는 기능 없음).
    /// 죽인 경비 · 기절시킨 경비는 다음 밤 근무에서 빠지고 그 자리를 용역이 메운다(같은 오브젝트, 호출 부호 · 옷 색만 바뀜).
    /// 창고(아르고스)가 기억한다: 빈 자리 · 사망 보고 · 발각 기록이 경계 단계 0~3으로 쌓여 모든 경비 시야가 길어진다.
    /// </summary>
    public static class GuardRoster
    {
        // 경계 단계 식(균형 조정은 여기 한곳에서): min(3, ceil(빈 자리 / 2) + 사망 보고 있음 + 지난 밤 발각 있음)
        public static int AlertLevelFor(ChapterId night)
        {
            var d = ChapterRunner.Data;
            int deaths = 0;
            var seats = new System.Collections.Generic.HashSet<string>(); // 같은 자리의 용역이 또 쓰러져도 빈 자리는 하나
            foreach (var r in d.roster) if (r.night < (int)night) { seats.Add(r.id); if (r.fate == 2) deaths++; }
            int prev = (int)night - 1;
            bool detectedLastNight = prev >= 1 && d.detections[prev] > 0;
            return Mathf.Min(3, Mathf.CeilToInt(seats.Count / 2f) + (deaths > 0 ? 1 : 0) + (detectedLastNight ? 1 : 0));
        }

        static readonly float[] ViewMul = { 1f, 1.08f, 1.16f, 1.25f };
        public static int AlertLevel { get; private set; }

        /// <summary>밤 끝(성공, 이어지는 작전일 때만): 이번 밤 쓰러진 경비를 적는다</summary>
        public static void Record(ChapterId night)
        {
            var d = ChapterRunner.Data;
            int n = (int)night;
            d.roster.RemoveAll(r => r.night >= n); // 같은 밤을 다시 이기면 그 밤(과 뒤) 기록을 새로 쓴다
            foreach (var g in GuardAI.All)
            {
                if (g == null || !(g.IsDead || g.IsKnockedOut)) continue;
                d.roster.Add(new GuardFateRecord { id = g.gameObject.name, fate = g.IsDead ? 2 : 1, night = (int)night });
            }
        }

        /// <summary>밤 시작: 지난 밤들 기록을 적용한다(연습 판이어도 그 밤까지의 기록을 그대로 보여 준다)</summary>
        public static void Apply(ChapterId night, bool campaign)
        {
            var d = ChapterRunner.Data;
            int replaced = 0, deaths = 0, kos = 0;
            var block = new MaterialPropertyBlock();
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                bool gone = false;
                foreach (var r in d.roster)
                {
                    if (r.night >= (int)night || r.id != g.gameObject.name) continue;
                    gone = true;
                    if (r.fate == 2) deaths++; else kos++;
                }
                if (!gone) continue;
                replaced++;
                g.callSign = "용역 경비 " + replaced;
                // 용역은 회사 경비와 다른 옷: 짙은 국방색 쪽으로 물들인다(텍스처는 그대로)
                foreach (var rend in g.GetComponentsInChildren<Renderer>())
                {
                    if (rend is ParticleSystemRenderer || rend.gameObject.name.StartsWith("GuardGear_")) continue;
                    // 2026-12-20: 색을 덮어쓰면 검은 권총 · 권총집이 밝은 올리브색으로 빛났다 → 재질마다 원래 색에 곱한다
                    var mats = rend.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null || !mats[i].HasProperty("_BaseColor")) continue;
                        rend.GetPropertyBlock(block, i);
                        block.SetColor("_BaseColor", mats[i].GetColor("_BaseColor") * new Color(0.62f, 0.66f, 0.5f, 1f));
                        rend.SetPropertyBlock(block, i);
                    }
                }
            }
            AlertLevel = (int)night > 1 ? AlertLevelFor(night) : 0;
            float mul = ViewMul[AlertLevel];
            if (mul > 1f) foreach (var g in GuardAI.All) if (g != null) g.viewDistance *= mul;
            Debug.Log($"[Chapter] 경비 명단: 용역 {replaced}명(사망 {deaths} · 이탈 {kos}), 경계 단계 {AlertLevel}, 시야 ×{mul:0.00}");
            if ((int)night > 1 && !CheckpointData.Has) NightRadio.Begin(ArgusLine(deaths, kos, replaced, (int)night > 2 ? "이틀 동안" : "지난밤"));
        }

        static string ArgusLine(int deaths, int kos, int replaced, string when)
        {
            const string A = StoryDirector.Argus;
            if (deaths > 0) return A + $"{when} 경비 {deaths}명 사망" + (kos > 0 ? $", {kos}명 근무 이탈" : "") + $". 경계 등급 {AlertLevel}. 용역 {replaced}명 배치.";
            if (kos > 0) return A + $"{when} 경비 {kos}명 근무 이탈. 사유 불명. 용역 {replaced}명 배치." + (AlertLevel > 0 ? $" 경계 등급 {AlertLevel}." : "");
            return A + (AlertLevel > 0 ? $"{(ChapterRunner.Data.detections[1] > 0 ? when : "지난밤")} 침입 흔적. 경계 등급 {AlertLevel}." : (ChapterRunner.Data.detections[1] > 0 ? "지난밤" : when) + " 이상 없음. …기록상으로는."); // 첫째 밤에 들켰으면 「이틀 동안 이상 없음」은 거짓말
        }

        /// <summary>밤 시작 3.5초 뒤 무전 한 줄(밤 표지 카드가 걷힌 뒤)</summary>
        class NightRadio : MonoBehaviour
        {
            public static void Begin(string line)
            {
                var go = new GameObject("ArgusNightLine");
                go.AddComponent<NightRadio>().StartCoroutine(Run(go, line));
            }

            static IEnumerator Run(GameObject go, string line)
            {
                yield return new WaitForSeconds(3.5f);
                GuardDirector.Say(line, 5f);
                Object.Destroy(go);
            }
        }
    }
}

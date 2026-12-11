using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 모든 동작의 해부학 검사(2026-12-11): 씬의 주인공·경비·반장 컨트롤러가 쓰는 모든 클립을 1/30초마다 자세로 놓고
    /// AnatomyCheck로 "사람이라면 절대 나올 수 없는" 자세를 센다. 결과: Captures/anatomy_audit/report.txt (+ 로그 요약).
    /// 배치: -executeMethod ShadowProtocol.EditorTools.ShadowProtocolAnatomyAudit.RunBatch
    /// </summary>
    public static class ShadowProtocolAnatomyAudit
    {
        static string DirPath()
        {
            string d = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "anatomy_audit");
            Directory.CreateDirectory(d);
            return d;
        }
        static string San(string x) => new string(x.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

        /// <summary>뼈대를 앞(오른쪽·위)과 옆(앞·위) 두 면으로 그린다. 골반 기준 축, 1 m = 220 px.</summary>
        static void Sketch(AnatomyCheck chk, string path, string label)
        {
            const int W = 440, H = 480, S = 220;
            var tex = new Texture2D(W * 2, H, TextureFormat.RGB24, false);
            var px = Enumerable.Repeat(new Color32(18, 20, 26, 255), W * 2 * H).ToArray();
            chk.Frame(out var f, out var u, out var r);
            Vector3 o = chk.hips.position;
            void Line(int view, Vector3 a, Vector3 b, Color32 c)
            {
                Vector2 P(Vector3 q) { var d = q - o; float x = view == 0 ? Vector3.Dot(d, r) : Vector3.Dot(d, f); return new Vector2(view * W + W / 2 + x * S, H * 0.42f + Vector3.Dot(d, u) * S); }
                Vector2 p0 = P(a), p1 = P(b);
                int n = Mathf.CeilToInt(Vector2.Distance(p0, p1)) + 1;
                for (int i = 0; i <= n; i++)
                {
                    var q = Vector2.Lerp(p0, p1, i / (float)n);
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    {
                        int x = (int)q.x + dx, y = (int)q.y + dy;
                        if (x >= view * W && x < (view + 1) * W && y >= 0 && y < H) px[y * W * 2 + x] = c;
                    }
                }
            }
            bool left = label.StartsWith("왼"), right = label.StartsWith("오른");
            var segs = chk.Segments();
            for (int view = 0; view < 2; view++)
            {
                Line(view, o + u * -1.1f, o + u * -1.1f + (view == 0 ? r : f) * 0.01f, new Color32(60, 60, 60, 255));
                foreach (var (a, b) in segs)
                {
                    // 왼쪽 뼈 = 하늘색, 오른쪽 = 주황, 몸통 = 흰색. 걸린 쪽은 빨강
                    float side = Vector3.Dot(((a + b) * 0.5f) - o, r);
                    bool isL = side < -0.03f, isR = side > 0.03f;
                    Color32 c = isL ? new Color32(110, 190, 255, 255) : isR ? new Color32(255, 170, 80, 255) : new Color32(230, 230, 230, 255);
                    if ((left && isL) || (right && isR)) c = new Color32(255, 60, 60, 255);
                    Line(view, a, b, c);
                }
            }
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        [MenuItem("ShadowProtocol/Anatomy Audit (all clips)")]
        public static void RunMenu() => Debug.Log(Run());

        public static void RunBatch() => Debug.Log(Run());

        public static string Run()
        {
            EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            var groups = new List<(string who, Animator an)>();
            var seen = new HashSet<RuntimeAnimatorController>();
            var pc = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            if (pc != null) { var a = pc.GetComponentInChildren<Animator>(true); if (a != null && a.runtimeAnimatorController != null && seen.Add(a.runtimeAnimatorController)) groups.Add(("주인공 GHOST-7", a)); }
            foreach (var g in Object.FindObjectsByType<GuardAI>(FindObjectsInactive.Include))
            {
                var a = g.GetComponentInChildren<Animator>(true);
                if (a == null || a.runtimeAnimatorController == null || !seen.Add(a.runtimeAnimatorController)) continue;
                groups.Add((a.runtimeAnimatorController.name.Contains("Captain") ? "경비 반장" : "경비", a));
            }

            var lim = AnatomyCheck.Limits.Human;
            var sb = new StringBuilder();
            var summary = new StringBuilder();
            sb.AppendLine("# 해부학 검사 — 모든 클립 (1/30초 간격)");
            sb.AppendLine($"문턱: 무릎·팔꿈치 과신전 {lim.hingeHyper}°, 허벅지 돌림 {lim.hipRot}°, 위팔 돌림 {lim.shoulderRot}°, 고관절 굽힘 {lim.hipFlex}°/젖힘 {lim.hipExt}°/벌림 {lim.hipAbd}°/모음 {lim.hipAdd}°, 허리 비틂 {lim.spineTwist}°/옆 {lim.spineSide}°/뒤 {lim.spineBack}°, 목 돌림 {lim.neckYaw}°/숙임 {lim.neckFwd}°/젖힘 {lim.neckBack}°/기울임 {lim.neckRoll}°, 손목 {lim.wrist}°");
            int totalFrames = 0, totalBad = 0, totalAfter = 0, totalStream = 0;
            if (Directory.Exists(DirPath())) foreach (var f in Directory.GetFiles(DirPath(), "*.png")) File.Delete(f);
            AnimationMode.StartAnimationMode();
            try
            {
                foreach (var (who, an) in groups)
                {
                    var go = an.gameObject;
                    var chk = AnatomyCheck.Build(go);
                    sb.AppendLine();
                    sb.AppendLine($"## {who} ({an.runtimeAnimatorController.name}, {(an.isHuman ? "Humanoid" : "Generic")}) — {chk.Describe()}");
                    if (!chk.Valid) continue;
                    // 검사기 자체 점검: 바인드 자세(클립을 놓기 전)는 깨끗해야 한다
                    var rest = chk.Measure(lim);
                    if (rest.Count > 0) sb.AppendLine("  (주의) 지금 자세에서 이미 걸림: " + string.Join(", ", rest.Select(h => $"{h.kind} {h.value:0.#}")));
                    int whoBad = 0, whoFrames = 0, whoAfter = 0, whoStream = 0;
                    var hits = new List<AnatomyCheck.Hit>();
                    int clipNo = 0;
                    foreach (var clip in an.runtimeAnimatorController.animationClips.Distinct().OrderBy(c => c.name))
                    {
                        if (clip == null || clip.name.StartsWith("__preview")) continue;
                        clipNo++;
                        int n = Mathf.Max(1, Mathf.CeilToInt(clip.length * 30f));
                        var count = new Dictionary<string, int>();
                        var worst = new Dictionary<string, (float v, float t)>();
                        int bad = 0, badAfter = 0;
                        var countAfter = new Dictionary<string, int>();
                        for (int i = 0; i <= n; i++)
                        {
                            float t = Mathf.Min(clip.length, i / 30f);
                            AnimationMode.BeginSampling();
                            AnimationMode.SampleAnimationClip(go, clip, t);
                            AnimationMode.EndSampling();
                            chk.Measure(lim, hits);
                            if (hits.Count > 0) bad++;
                            foreach (var h in hits)
                            {
                                count[h.kind] = count.TryGetValue(h.kind, out var c) ? c + 1 : 1;
                                if (!worst.TryGetValue(h.kind, out var w) || h.value > w.v) worst[h.kind] = (h.value, t);
                            }
                            // 한계 지킴이(AnatomyLimiter와 같은 Correct)를 건 뒤 다시 잰다
                            if (hits.Count > 0)
                            {
                                chk.Correct(lim);
                                chk.Measure(lim, hits);
                                if (hits.Count > 0) badAfter++;
                                foreach (var h in hits) countAfter[h.kind] = countAfter.TryGetValue(h.kind, out var c2) ? c2 + 1 : 1;
                            }
                        }
                        // 실전 조건(Fable 2차): 게임은 매 프레임 Correct(…, dt)로 시간에 걸러 고친다 → 1/30초씩 이어 재생하며 고친 뒤 잰다
                        chk.ResetSmooth();
                        int badStream = 0;
                        var countStream = new Dictionary<string, int>();
                        for (int i = 0; i <= n; i++)
                        {
                            float t = Mathf.Min(clip.length, i / 30f);
                            AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, clip, t); AnimationMode.EndSampling();
                            chk.Correct(lim, 2f, 1f / 30f);
                            chk.Measure(lim, hits);
                            if (hits.Count > 0) badStream++;
                            foreach (var h in hits) countStream[h.kind] = countStream.TryGetValue(h.kind, out var c3) ? c3 + 1 : 1;
                        }
                        int soft = chk.SoftTouches;
                        whoFrames += n + 1; whoBad += bad; whoAfter += badAfter; whoStream += badStream;
                        string softNote = soft > 0 ? $" · 문턱 아래 부드러운 눌림 {soft}회" : "";
                        if (bad == 0 && badStream == 0) { sb.AppendLine($"- [{clipNo}] {clip.name} ({clip.length:0.00}s): 깨끗{softNote}"); continue; }
                        sb.AppendLine($"- [{clipNo}] {clip.name} ({clip.length:0.00}s): 걸린 프레임 {bad}/{n + 1} → 지킴이 뒤 {badAfter} (실전 조건 {badStream}{(countStream.Count > 0 ? ": " + string.Join(", ", countStream.Select(k => k.Key + " " + k.Value)) : "")}){softNote}");
                        foreach (var kv in count.OrderByDescending(k => k.Value))
                        {
                            var w = worst[kv.Key];
                            // 가장 심한 프레임을 뼈대 그림으로(앞·옆)
                            AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, clip, w.t); AnimationMode.EndSampling();
                            Sketch(chk, Path.Combine(DirPath(), $"{San(who)}_{clipNo:00}{San(clip.name)}_{San(kv.Key)}_전.png"), kv.Key);
                            chk.Correct(lim);
                            Sketch(chk, Path.Combine(DirPath(), $"{San(who)}_{clipNo:00}{San(clip.name)}_{San(kv.Key)}_후.png"), kv.Key);
                            bool m = kv.Key.Contains("뚫음");
                            sb.AppendLine($"    · {kv.Key}: {kv.Value}프레임 → {(countAfter.TryGetValue(kv.Key, out var ca) ? ca : 0)}, 최악 {(m ? (w.v * 100f).ToString("0.0") + "cm" : w.v.ToString("0.0") + "°")} @ {w.t:0.00}s");
                        }
                    }
                    totalFrames += whoFrames; totalBad += whoBad;
                    summary.AppendLine($"[AnatomyAudit] {who}: 걸린 프레임 {whoBad}/{whoFrames} → 지킴이 뒤 {whoAfter} (실전 조건 {whoStream})");
                    totalAfter += whoAfter; totalStream += whoStream;
                }
            }
            finally { AnimationMode.StopAnimationMode(); }
            summary.AppendLine($"[AnatomyAudit] 합계: 걸린 프레임 {totalBad}/{totalFrames} → 지킴이 뒤 {totalAfter} (실전 조건 {totalStream})");
            sb.AppendLine(); sb.Append(summary);
            string dir = DirPath();
            File.WriteAllText(Path.Combine(dir, "report.txt"), sb.ToString(), new UTF8Encoding(false));
            return summary.ToString() + "보고서: " + Path.Combine(dir, "report.txt");
        }
    }
}

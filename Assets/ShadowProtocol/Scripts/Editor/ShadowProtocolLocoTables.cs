using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-13: 출발·멈춤 클립의 거리 표(Ghost7LocoTables.cs)를 유니티가 가져온 클립의 몸 이동 곡선(RootT, 무게중심)으로 다시 만든다.
    /// 블렌더 골반 기준 표는 유니티 몸 이동보다 11~19% 길었다(평균 속도 비교). 재생 때 몸 이동을 버리므로(applyRootMotion 꺼짐)
    /// 디딘 발이 고정되려면 게임 몸 이동 = 이 곡선의 이동이어야 한다.
    /// </summary>
    public static class ShadowProtocolLocoTables
    {
        const float Fps = 30f;
        /// <summary>
        /// 2026-12-13 하회탈 주인공: 클립 아바타(옛 리그, 클립 파일 자기 뼈대)와 모델 아바타의 몸 크기(humanScale)가 다르다(다리가 짧다).
        /// 재생 때 몸 이동 = RootT × 모델 humanScale 이므로 표도 모델 크기로 잰다. averageSpeed는 클립 아바타 크기 기준이라 비율을 곱한다.
        /// </summary>
        static float HumanScale(string path)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) return 0f;
            var go = (GameObject)Object.Instantiate(src);
            try
            {
                var a = go.GetComponentInChildren<Animator>();
                if (a == null) a = go.AddComponent<Animator>();
                if (a.avatar == null) a.avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
                if (a.avatar == null || !a.avatar.isHuman) return 0f;
                a.Rebind(); a.Update(0f);
                return a.humanScale;
            }
            finally { Object.DestroyImmediate(go); }
        }
        static float scaleModel = 1f, scaleRatio = 1f;

        static AnimationClip Load(string name) => AssetDatabase.LoadAllAssetsAtPath(ShadowProtocolGhost7.ClipPath(name)).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
        static AnimationCurve Cv(AnimationClip c, string prop) => AnimationUtility.GetEditorCurve(c, EditorCurveBinding.FloatCurve("", typeof(Animator), prop));

        /// <summary>(간 거리, 왼발이 더 높음) 프레임별</summary>
        static (float[] dist, bool[] leftHigh, string log) Sample(string name)
        {
            var c = Load(name);
            if (c == null) return (null, null, name + " 없음");
            var tx = Cv(c, "RootT.x"); var tz = Cv(c, "RootT.z");
            var ly = Cv(c, "LeftFootT.y"); var ry = Cv(c, "RightFootT.y");
            if (tx == null || tz == null) return (null, null, name + " RootT 곡선 없음");
            int n = Mathf.RoundToInt(c.length * Fps) + 1;
            var d = new float[n]; var lh = new bool[n];
            Vector2 prev = new Vector2(tx.Evaluate(0f), tz.Evaluate(0f)), p0 = prev;
            float acc = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.Min(c.length, i / Fps);
                var p = new Vector2(tx.Evaluate(t), tz.Evaluate(t));
                acc += (p - prev).magnitude; prev = p; d[i] = acc;
                lh[i] = ly != null && ry != null && ly.Evaluate(t) > ry.Evaluate(t);
            }
            // 곡선 단위(사람 크기로 나눈 값) → 미터: 클립 평균 속도(m/s, 유니티가 아바타 크기로 계산)에 맞춘다
            float disp = (prev - p0).magnitude, real = c.averageSpeed.magnitude * c.length;
            float k = (disp > 1e-4f ? real / disp : 1f) * scaleRatio;
            for (int i = 0; i < n; i++) d[i] *= k;
            return (d, lh, $"{name}: {n}프레임 {c.length:0.00}s 간 거리 {d[n - 1]:0.000}m (배율 {k:0.000})");
        }

        /// <summary>몸 방향(RootQ)의 누적 회전각(도, 첫 프레임 기준, 오른쪽 돌기 = +) 프레임별 — 회전 클립은 이 곡선대로 캐릭터를 돌린다</summary>
        static (float[] yaw, string log) SampleYaw(string name)
        {
            var c = Load(name);
            if (c == null) return (null, name + " 없음");
            var qx = Cv(c, "RootQ.x"); var qy = Cv(c, "RootQ.y"); var qz = Cv(c, "RootQ.z"); var qw = Cv(c, "RootQ.w");
            if (qx == null || qy == null || qz == null || qw == null) return (null, name + " RootQ 곡선 없음");
            int n = Mathf.RoundToInt(c.length * Fps) + 1;
            var y = new float[n]; float prev = 0f, acc = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.Min(c.length, i / Fps);
                var q = new Quaternion(qx.Evaluate(t), qy.Evaluate(t), qz.Evaluate(t), qw.Evaluate(t));
                var f = q * Vector3.forward;
                float a = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                if (i > 0) acc += Mathf.DeltaAngle(prev, a);
                prev = a; y[i] = acc;
            }
            return (y, $"{name}: {n}프레임 회전 끝 {y[n - 1]:0.0}° (최대 {y.Max():0.0} 최소 {y.Min():0.0})");
        }

        /// <summary>몸 위치(RootT, m)를 첫 프레임 몸 방향 기준(앞 +Z, 오른쪽 +X)으로 — 제자리 돌기 중 몸 무게 옮기기를 캐릭터 이동으로 그대로 옮긴다</summary>
        static (float[] x, float[] z) SamplePos(string name)
        {
            var c = Load(name);
            if (c == null) return (null, null);
            var tx = Cv(c, "RootT.x"); var tz = Cv(c, "RootT.z");
            var qx = Cv(c, "RootQ.x"); var qy = Cv(c, "RootQ.y"); var qz = Cv(c, "RootQ.z"); var qw = Cv(c, "RootQ.w");
            if (tx == null || tz == null || qx == null) return (null, null);
            int n = Mathf.RoundToInt(c.length * Fps) + 1;
            var f0 = new Quaternion(qx.Evaluate(0f), qy.Evaluate(0f), qz.Evaluate(0f), qw.Evaluate(0f)) * Vector3.forward;
            var inv = Quaternion.Inverse(Quaternion.Euler(0f, Mathf.Atan2(f0.x, f0.z) * Mathf.Rad2Deg, 0f));
            var p0 = new Vector3(tx.Evaluate(0f), 0f, tz.Evaluate(0f));
            var xs = new float[n]; var zs = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.Min(c.length, i / Fps);
                var d = inv * (new Vector3(tx.Evaluate(t), 0f, tz.Evaluate(t)) - p0);
                xs[i] = d.x * scaleModel; zs[i] = d.z * scaleModel;
            }
            return (xs, zs);
        }

        static string Arr(string nm, float[] v) => $"        public static readonly float[] {nm} = {{ " + string.Join(", ", v.Select(x => x.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + "f")) + " };";
        static string BArr(string nm, bool[] v) => $"        public static readonly bool[] {nm} = {{ " + string.Join(", ", v.Select(x => x ? "true" : "false")) + " };";

        public static string Generate()
        {
            var sb = new StringBuilder(); var log = new StringBuilder();
            float hsM = HumanScale(ShadowProtocolGhost7.ModelPath), hsC = HumanScale(ShadowProtocolGhost7.ClipPath("Walk"));
            scaleModel = hsM > 0.1f ? hsM : 1f; scaleRatio = hsM > 0.1f && hsC > 0.1f ? hsM / hsC : 1f;
            log.Append($"몸 크기 모델 {hsM:0.000} 클립 {hsC:0.000} 비율 {scaleRatio:0.000} / ");
            var (lD, lH, l1) = Sample("StopL"); var (rD, rH, l2) = Sample("StopR"); var (sD, _, l3) = Sample("StartWalk");
            log.Append(l1).Append(" / ").Append(l2).Append(" / ").Append(l3);
            if (lD == null || rD == null || sD == null) return "거리 표 못 만듦: " + log;
            // 남은 거리는 "발을 다 디딘 순간"(클립 몸 속도가 초속 0.12 m 아래로 처음 떨어지는 프레임)까지. 그 뒤 마무리(무게 옮기기)는
            // 몸이 거의 안 움직이며 1초쯤 이어져, 끝까지 재면 남은 1cm가 클립 끝을 가리켜 마무리를 건너뛰었다(편집기 시험 v7)
            float[] Rem(float[] d, float still = 0.12f)
            {
                int n = d.Length, peak = 0; float best = 0f;
                var sp = new float[n];
                for (int i = 0; i < n; i++) { sp[i] = (d[Mathf.Min(n - 1, i + 1)] - d[Mathf.Max(0, i - 1)]) * Fps * 0.5f; if (sp[i] > best) { best = sp[i]; peak = i; } }
                int ks = n - 1;
                for (int i = peak; i < n; i++) if (sp[i] < still) { ks = i; break; }
                var r = new float[n]; for (int i = 0; i < n; i++) r[i] = Mathf.Max(0f, d[ks] - d[i]);
                log.Append($" [디딤 {ks}/{n}]");
                return r;
            }
            sb.AppendLine("// 자동 생성(ShadowProtocolLocoTables.Generate, 2026-12-13): 유니티로 가져온 VARCO 출발·멈춤 클립의 몸 이동(RootT) 거리 표(30fps).");
            sb.AppendLine("// 언리얼 Distance Matching처럼 \"남은 거리(멈춤)\"·\"간 거리(출발)\"로 재생 위치를 고른다. 손으로 고치지 말 것.");
            sb.AppendLine("namespace ShadowProtocol\n{\n    public static class Ghost7LocoTables\n    {\n        public const float Fps = 30f;");
            sb.AppendLine(Arr("StopLRem", Rem(lD))); sb.AppendLine(BArr("StopLLeftHigh", lH));
            sb.AppendLine(Arr("StopRRem", Rem(rD))); sb.AppendLine(BArr("StopRLeftHigh", rH));
            sb.AppendLine(Arr("StartDist", sD));
            // 2026-12-13: 뛰다 멈춤(디딘 순간 = 몸 속도 초속 0.25 m 아래 — 멈춘 뒤 무게 옮기며 0.17 m/s로 흔들려 0.12는 너무 늦다) · 회전 곡선
            var (runD, _, l4) = Sample("RunStop"); log.Append(" / ").Append(l4);
            if (runD != null) sb.AppendLine(Arr("RunStopRem", Rem(runD, 0.25f)));
            foreach (var nm in new[] { "Turn90R", "Turn180L", "Turn180R", "WalkTurnL", "WalkTurnR" })
            {
                var (yw, ly) = SampleYaw(nm); log.Append(" / ").Append(ly);
                if (yw != null) sb.AppendLine(Arr(nm + "Yaw", yw));
                if (nm.StartsWith("Turn")) { var (px, pz) = SamplePos(nm); if (px != null) { sb.AppendLine(Arr(nm + "PX", px)); sb.AppendLine(Arr(nm + "PZ", pz)); log.Append($" 이동 끝 ({px[px.Length - 1]:0.00},{pz[pz.Length - 1]:0.00})m"); } }
            }
            sb.AppendLine("    }\n}");
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Assets/ShadowProtocol/Scripts/Ghost7LocoTables.cs"), sb.ToString(), new UTF8Encoding(false));
            AssetDatabase.Refresh();
            return "거리 표 만듦: " + log;
        }
    }
}

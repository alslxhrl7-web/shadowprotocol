using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 클립을 모델에 적용해(편집 모드 SampleAnimation) 팔 벌림·무릎/발 간격을 잰다. 리타깃 결과 비교용.
    /// 팔 벌림: 위팔을 정면 평면에 투영했을 때 몸 아래 방향과의 각도(평균). 간격: 좌우 무릎/발의 좌우 거리 ÷ 골반 폭(음수면 교차).
    /// </summary>
    public static class ShadowProtocolPoseMeasure
    {
        public static AnimationClip LoadClip(string p)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
                if (o is AnimationClip c && !c.name.StartsWith("__")) return c;
            return null;
        }

        public static string Measure(string modelPath, string[] clipPaths, int samples = 8)
        {
            var sb = new StringBuilder();
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
            var an = go.GetComponent<Animator>();
            if (an == null) an = go.AddComponent<Animator>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath)) if (o is Avatar av) an.avatar = av;
            foreach (var cp in clipPaths)
            {
                var clip = LoadClip(cp);
                if (clip == null) { sb.AppendLine("클립 없음 " + cp); continue; }
                float arm = 0, knee = 0, foot = 0, kneeMin = 9;
                for (int i = 0; i < samples; i++)
                {
                    clip.SampleAnimation(go, clip.length * i / samples);
                    Vector3 up = (an.GetBoneTransform(HumanBodyBones.Head).position - an.GetBoneTransform(HumanBodyBones.Hips).position).normalized;
                    Vector3 right = go.transform.right, fwd = go.transform.forward;
                    arm += Abd(an, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, up, fwd);
                    arm += Abd(an, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, up, fwd);
                    float hipW = Vector3.Distance(an.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position, an.GetBoneTransform(HumanBodyBones.RightUpperLeg).position);
                    float k = Vector3.Dot(an.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position - an.GetBoneTransform(HumanBodyBones.RightLowerLeg).position, right) / hipW;
                    knee += k; kneeMin = Mathf.Min(kneeMin, k);
                    foot += Vector3.Dot(an.GetBoneTransform(HumanBodyBones.LeftFoot).position - an.GetBoneTransform(HumanBodyBones.RightFoot).position, right) / hipW;
                }
                sb.AppendLine($"{System.IO.Path.GetFileNameWithoutExtension(modelPath)} ← {System.IO.Path.GetFileNameWithoutExtension(cp)}: 팔 벌림 {arm / (2 * samples):0.0}°, 무릎 간격 {knee / samples:0.00}(최소 {kneeMin:0.00}), 발 간격 {foot / samples:0.00} (골반 폭 배)");
            }
            Object.DestroyImmediate(go);
            return sb.ToString();
        }

        /// <summary>클립 한 주기 동안 발(발목·발끝) 최저 높이(모델 원점 기준, m): 최소·최대·평균 — 바닥 뚫음/뜸 확인</summary>
        public static string FootHeights(string modelPath, string clipPath, int samples = 40)
        {
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
            var an = go.GetComponent<Animator>();
            if (an == null) an = go.AddComponent<Animator>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath)) if (o is Avatar av) an.avatar = av;
            var clip = LoadClip(clipPath);
            float mn = 9, mx = -9, sum = 0; var sb = new StringBuilder();
            for (int i = 0; i < samples; i++)
            {
                clip.SampleAnimation(go, clip.length * i / samples);
                float low = 9;
                foreach (var b in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes })
                { var t = an.GetBoneTransform(b); if (t != null) low = Mathf.Min(low, t.position.y - go.transform.position.y); }
                mn = Mathf.Min(mn, low); mx = Mathf.Max(mx, low); sum += low;
                if (i % 5 == 0) sb.Append($"{low:0.00} ");
            }
            Object.DestroyImmediate(go);
            return $"{System.IO.Path.GetFileNameWithoutExtension(clipPath)}: 발 최저 높이 최소 {mn:0.000} 최대 {mx:0.000} 평균 {sum / samples:0.000} | {sb}";
        }

        /// <summary>
        /// 클립의 "디딘 발 뒤로 가는 속도"(몸 기준, m/s): 낮은 발이 바닥 근처(최저+2cm)에 있는 동안의 전후 속도 중앙값.
        /// 루트 모션 평균 속도(averageSpeed)와 같아야 게임에서 디딘 발이 멈춰 보인다.
        /// </summary>
        public static string StanceSpeed(string modelPath, string clipPath, int samples = 120)
        {
            float med = StanceSpeedValue(modelPath, clipPath, out int n, samples);
            var clip = LoadClip(clipPath);
            return $"{System.IO.Path.GetFileNameWithoutExtension(clipPath)}: 디딘 발 뒤로 {med:0.00} m/s (표본 {n}), 평균 이동 {new Vector2(clip.averageSpeed.x, clip.averageSpeed.z).magnitude:0.00} m/s";
        }

        public static float StanceSpeedValue(string modelPath, string clipPath, out int count, int samples = 120)
        {
            count = 0;
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var clipChk = LoadClip(clipPath);
            if (src == null || clipChk == null) return 0f;
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
            var an = go.GetComponent<Animator>();
            if (an == null) an = go.AddComponent<Animator>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath)) if (o is Avatar av) an.avatar = av;
            var clip = LoadClip(clipPath);
            float dtS = clip.length / samples;
            var ys = new float[samples + 1]; var zs = new float[samples + 1]; var who = new bool[samples + 1];
            float minY = 9;
            for (int i = 0; i <= samples; i++)
            {
                clip.SampleAnimation(go, dtS * i);
                var l = an.GetBoneTransform(HumanBodyBones.LeftToes); var r = an.GetBoneTransform(HumanBodyBones.RightToes);
                bool left = l.position.y < r.position.y; var t = left ? l : r;
                ys[i] = t.position.y; zs[i] = go.transform.InverseTransformPoint(t.position).z; who[i] = left;
                minY = Mathf.Min(minY, ys[i]);
            }
            var v = new System.Collections.Generic.List<float>();
            for (int i = 1; i <= samples; i++)
                if (who[i] == who[i - 1] && ys[i] < minY + 0.02f && ys[i - 1] < minY + 0.02f) v.Add(-(zs[i] - zs[i - 1]) / dtS);
            Object.DestroyImmediate(go);
            v.Sort();
            count = v.Count;
            return v.Count > 0 ? v[v.Count / 2] : 0f;
        }

        /// <summary>플레이 중 현재 자세(이미 재생·보정된 결과)를 같은 방식으로 잰다</summary>
        public static string MeasureLive(Animator an)
        {
            Transform go = an.transform;
            Vector3 up = (an.GetBoneTransform(HumanBodyBones.Head).position - an.GetBoneTransform(HumanBodyBones.Hips).position).normalized;
            float arm = (Abd(an, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, up, go.forward) + Abd(an, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, up, go.forward)) * 0.5f;
            float hipW = Vector3.Distance(an.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position, an.GetBoneTransform(HumanBodyBones.RightUpperLeg).position);
            float k = Vector3.Dot(an.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position - an.GetBoneTransform(HumanBodyBones.RightLowerLeg).position, go.right) / hipW;
            float f = Vector3.Dot(an.GetBoneTransform(HumanBodyBones.LeftFoot).position - an.GetBoneTransform(HumanBodyBones.RightFoot).position, go.right) / hipW;
            return $"팔 벌림 {arm:0.0}°, 무릎 간격 {k:0.00}, 발 간격 {f:0.00}";
        }

        static float Abd(Animator an, HumanBodyBones a, HumanBodyBones b, Vector3 up, Vector3 fwd)
        {
            Vector3 d = an.GetBoneTransform(b).position - an.GetBoneTransform(a).position;
            return Vector3.Angle(Vector3.ProjectOnPlane(d, fwd), -up);
        }
    }
}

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

using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 클립 자세 덤프(2026-12-08 동작 검수용): 게임 플레이어 모델에 클립만 입혀(발 IK·절차적 보정 없음) 30fps로
    /// 휴머노이드 주요 뼈의 위치(모델 기준)를 Captures/clip_dump/<클립>.csv에 쓴다. 막대 인형 그림으로 클립 자체 자세를 본다.
    /// Unity.exe -batchmode -quit -projectPath . -executeMethod ShadowProtocol.EditorTools.ShadowProtocolClipDump.Run
    /// </summary>
    public static class ShadowProtocolClipDump
    {
        static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        };

        public static void Run()
        {
            const string D = ShadowProtocolAnimBuilder.Dir;
            var list = new System.Collections.Generic.List<(string, AnimationClip)>
            {
                ("Slide", ShadowProtocolPoseMeasure.LoadClip(D + "MixamoParkour/slide_mixamo.fbx")),
                ("Vault", ShadowProtocolPoseMeasure.LoadClip(D + "MixamoParkour/vault_mixamo.fbx")),
            };
            foreach (var n in new[] { "HitReact", "Attack1", "Attack2", "Attack3", "StandStab", "Block", "Walk", "CrouchWalk", "Run", "Idle", "CrouchIdle" })
                list.Add((n, ShadowProtocolAnimBuilder.Clip(ShadowProtocolAnimBuilder.Player, n)));

            string modelPath = ShadowProtocolAnimBuilder.PlayerGameModelPath;
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
            var an = go.GetComponent<Animator>();
            if (an == null) an = go.AddComponent<Animator>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath)) if (o is Avatar av) an.avatar = av;
            Directory.CreateDirectory("Captures/clip_dump");
            var log = new StringBuilder($"모델 {modelPath}\n");
            foreach (var (name, clip) in list)
            {
                if (clip == null) { log.AppendLine(name + ": 클립 없음"); continue; }
                var sb = new StringBuilder("t");
                foreach (var b in Bones) sb.Append($",{b}.x,{b}.y,{b}.z");
                sb.AppendLine();
                int n = Mathf.Max(2, Mathf.RoundToInt(clip.length * 30f));
                for (int i = 0; i <= n; i++)
                {
                    float t = clip.length * i / n;
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    clip.SampleAnimation(go, t);
                    sb.Append(t.ToString("0.000"));
                    foreach (var b in Bones)
                    {
                        var tr = an.GetBoneTransform(b);
                        Vector3 p = tr != null ? go.transform.InverseTransformPoint(tr.position) : Vector3.zero;
                        sb.Append($",{p.x:0.000},{p.y:0.000},{p.z:0.000}");
                    }
                    sb.AppendLine();
                }
                File.WriteAllText($"Captures/clip_dump/{name}.csv", sb.ToString());
                log.AppendLine($"{name}: {clip.name} 길이 {clip.length:0.000}s humanMotion {clip.humanMotion} 프레임 {n + 1}");
            }
            Object.DestroyImmediate(go);
            File.WriteAllText("Captures/clip_dump/log.txt", log.ToString());
            Debug.Log("[ShadowProtocol] 클립 덤프: " + log);
        }
    }
}

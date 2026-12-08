using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 적 NPC 손가락(2026-12-08): 경비·대장 FBX에 Blender로 손가락 뼈(LeftHandThumb1~RightHandPinky3)를 넣은 뒤,
    /// 휴머노이드 아바타에 손가락 15개×2를 연결하고 skeleton(기준 자세)을 새 모델 계층에서 다시 만든다.
    /// 끝나면 아바타 유효성과, 손가락 근육을 접었을 때 손끝이 손바닥 쪽으로 얼마나 오는지를 Captures/guard_finger_avatar.txt에 남긴다.
    /// 명령줄: Unity.exe -batchmode -projectPath . -executeMethod ShadowProtocol.EditorTools.GuardFingerAvatar.Run -quit
    /// </summary>
    public static class GuardFingerAvatar
    {
        static readonly string[] Models =
        {
            "Assets/ShadowProtocol/Models/CharactersFinal/heavyguard_v2_final.fbx",
            "Assets/ShadowProtocol/Models/CharactersFinal/supervisor_v2_final.fbx",
        };
        static readonly string[] HumanFinger = { "Thumb", "Index", "Middle", "Ring", "Little" };
        static readonly string[] BoneFinger = { "Thumb", "Index", "Middle", "Ring", "Pinky" };
        static readonly string[] Seg = { "Proximal", "Intermediate", "Distal" };

        [MenuItem("ShadowProtocol/Characters/Map Guard Fingers")]
        public static void Run()
        {
            var log = new StringBuilder($"경비 손가락 아바타 {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            foreach (var p in Models) Map(p, log);
            foreach (var p in Models) Check(p, log);
            Directory.CreateDirectory("Captures");
            File.WriteAllText("Captures/guard_finger_avatar.txt", log.ToString());
            Debug.Log("[ShadowProtocol] " + log);
        }

        static void Map(string path, StringBuilder log)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var hd = mi.humanDescription;
            var human = new List<HumanBone>(hd.human);
            var names = new HashSet<string>(go.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            int added = 0;
            foreach (var side in new[] { "Left", "Right" })
                for (int f = 0; f < 5; f++)
                    for (int s = 0; s < 3; s++)
                    {
                        string hn = $"{side} {HumanFinger[f]} {Seg[s]}", bn = $"{side}Hand{BoneFinger[f]}{s + 1}";
                        if (!names.Contains(bn)) { log.AppendLine($"  {path}: 뼈 없음 {bn}"); continue; }
                        human.RemoveAll(h => h.humanName == hn);
                        human.Add(new HumanBone { humanName = hn, boneName = bn, limit = new HumanLimit { useDefaultValues = true } });
                        added++;
                    }
            hd.human = human.ToArray();
            // skeleton: 첫 항목(루트, "이름(Clone)")은 그대로, 나머지는 새 모델의 실제 계층 값으로 다시 만든다
            var sk = new List<SkeletonBone> { hd.skeleton.Length > 0 ? hd.skeleton[0] : new SkeletonBone { name = go.name + "(Clone)", rotation = Quaternion.identity, scale = Vector3.one } };
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t == go.transform) continue;
                sk.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
            }
            hd.skeleton = sk.ToArray();
            mi.humanDescription = hd;
            mi.SaveAndReimport();
            log.AppendLine($"{Path.GetFileName(path)}: 손가락 {added}개 연결, 휴머노이드 뼈 {hd.human.Length}개, skeleton {sk.Count}개");
        }

        static HumanBodyBones Mirror(HumanBodyBones b, bool left) => left ? b : b + (HumanBodyBones.RightThumbProximal - HumanBodyBones.LeftThumbProximal);

        static void Check(string path, StringBuilder log)
        {
            var av = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            try
            {
                log.AppendLine($"{Path.GetFileName(path)} 아바타 유효 {av != null && av.isValid}, 사람형 {av != null && av.isHuman}");
                if (av == null || !av.isValid) return;
                var an = go.GetComponent<Animator>();
                if (an == null) an = go.AddComponent<Animator>();
                an.avatar = av;
                var hph = new HumanPoseHandler(av, go.transform);
                var pose = new HumanPose(); hph.GetHumanPose(ref pose);
                var open = (float[])pose.muscles.Clone();
                foreach (bool left in new[] { true, false })
                {
                    var hand = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var tips = new[] { HumanBodyBones.LeftThumbDistal, HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftLittleDistal }
                        .Select(b => an.GetBoneTransform(Mirror(b, left))).ToArray();
                    var idx = an.GetBoneTransform(Mirror(HumanBodyBones.LeftIndexProximal, left));
                    var lit = an.GetBoneTransform(Mirror(HumanBodyBones.LeftLittleProximal, left));
                    if (tips.Any(t => t == null) || idx == null || lit == null) { log.AppendLine($"  {(left ? "왼손" : "오른손")}: 손가락 뼈 연결 실패"); continue; }
                    // 손바닥 가운데: 손목과 검지·소지 첫 마디의 평균
                    Vector3 Palm() => (hand.position + idx.position + lit.position) / 3f;
                    var d0 = tips.Select(t => Vector3.Distance(t.position, Palm())).ToArray();
                    var pz = pose; pz.muscles = (float[])open.Clone();
                    for (int i = 0; i < HumanTrait.MuscleCount; i++)
                        if (HumanTrait.MuscleName[i].StartsWith(left ? "Left" : "Right") && HumanTrait.MuscleName[i].Contains("Stretched")) pz.muscles[i] = -1f;
                    hph.SetHumanPose(ref pz);
                    var d1 = tips.Select(t => Vector3.Distance(t.position, Palm())).ToArray();
                    var sb = new StringBuilder($"  {(left ? "왼손" : "오른손")} 접기(근육 −1) 끝 마디→손바닥 거리(cm):");
                    for (int f = 0; f < 5; f++) sb.Append($" {BoneFinger[f]} {d0[f] * 100:0.0}→{d1[f] * 100:0.0}");
                    log.AppendLine(sb.ToString());
                    hph.SetHumanPose(ref pose);
                }
                hph.Dispose();
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}

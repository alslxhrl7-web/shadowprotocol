// 2026-12-28 걸음새 진단용(편집기 전용).
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 걸음새 덤프(2026-12-28 「발이 옆으로 돌아간 걸음」 진단): 게임 모델에 클립만 입혀(발 IK·절차 보정 없음) 30fps로
    /// 발끝 방향(바인드 자세의 발목→발끝 방향을 발 회전으로 돌린 수평 방향), 골반 돌림·기울기, 무릎·엉덩관절·어깨·팔꿈치 각,
    /// 발·골반 위치(모델 기준, 게임 크기 m)를 Captures/gait_dump/<누구>_<클립>.csv에 쓴다. 편집기 메뉴로만 돈다(게임 빌드에 안 들어감).
    /// </summary>
    public static class ShadowProtocolGaitDump
    {
        [MenuItem("ShadowProtocol/Gait Dump 1228")]
        public static void Run()
        {
            const string D = "Captures/gait_dump";
            Directory.CreateDirectory(D);
            var log = new StringBuilder();
            string P = ShadowProtocolAnimBuilder.Player, H = ShadowProtocolAnimBuilder.Heavy;
            DumpSet(log, D, "player", ShadowProtocolAnimBuilder.PlayerGameModelPath, ShadowProtocolAnimBuilder.PlayerGameHeight,
                new[] { "Walk", "Run", "CrouchWalk", "Idle", "StartWalk", "StopL", "StopR" }, n => ShadowProtocolAnimBuilder.Clip(P, n));
            DumpSet(log, D, "heavy", ShadowProtocolAnimBuilder.ModelPath(H), 0f,
                new[] { "Walk", "FastWalk", "Run", "Idle" }, n => ShadowProtocolAnimBuilder.Clip(H, n));
            File.WriteAllText(D + "/log.txt", log.ToString());
            Debug.Log("[걸음새 덤프] " + log);
        }

        static void DumpSet(StringBuilder log, string dir, string who, string modelPath, float gameHeight, string[] names, System.Func<string, AnimationClip> get)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null) { log.AppendLine($"{who}: 모델 없음 {modelPath}"); return; }
            var go = (GameObject)Object.Instantiate(asset);
            try
            {
                var an = go.GetComponent<Animator>();
                if (an == null) an = go.AddComponent<Animator>();
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath)) if (o is Avatar av) an.avatar = av;
                if (!an.isHuman) { log.AppendLine($"{who}: Humanoid 아님"); return; }
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Transform hips = an.GetBoneTransform(HumanBodyBones.Hips), head = an.GetBoneTransform(HumanBodyBones.Head);
                Transform[] foot = { an.GetBoneTransform(HumanBodyBones.LeftFoot), an.GetBoneTransform(HumanBodyBones.RightFoot) };
                Transform[] toe = { an.GetBoneTransform(HumanBodyBones.LeftToes), an.GetBoneTransform(HumanBodyBones.RightToes) };
                Transform[] thigh = { an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), an.GetBoneTransform(HumanBodyBones.RightUpperLeg) };
                Transform[] shin = { an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), an.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
                Transform[] ua = { an.GetBoneTransform(HumanBodyBones.LeftUpperArm), an.GetBoneTransform(HumanBodyBones.RightUpperArm) };
                Transform[] la = { an.GetBoneTransform(HumanBodyBones.LeftLowerArm), an.GetBoneTransform(HumanBodyBones.RightLowerArm) };
                Transform[] hand = { an.GetBoneTransform(HumanBodyBones.LeftHand), an.GetBoneTransform(HumanBodyBones.RightHand) };
                Transform chest = an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine);
                // 바인드 자세 기준: 발 로컬 발끝 방향(수평), 게임 크기 배율(머리 높이 → 게임 키)
                var fwdLocal = new Vector3[2]; var bindYaw = new float[2];
                for (int s = 0; s < 2; s++)
                {
                    Vector3 v = toe[s] != null ? toe[s].position - foot[s].position : go.transform.forward;
                    v.y = 0f; if (v.sqrMagnitude < 1e-8f) v = Vector3.forward;
                    v.Normalize(); bindYaw[s] = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                    fwdLocal[s] = Quaternion.Inverse(foot[s].rotation) * v;
                }
                // 2026-12-28 메시 발 방향: 발·발끝 뼈에 주로 묶인 정점 중 발목 높이 아래에서 발목과 수평으로 가장 먼 점(발끝)과 반대쪽 가장 먼 점(뒤꿈치)을 잇는 방향
                var meshYaw = new float[] { float.NaN, float.NaN };
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (smr.sharedMesh == null || !smr.sharedMesh.isReadable) { log.AppendLine($"{who}: 메시 {smr.name} 읽기 불가"); continue; }
                    var baked = new Mesh(); smr.BakeMesh(baked, true);
                    var verts = baked.vertices; var bw = smr.sharedMesh.boneWeights; var bones = smr.bones;
                    for (int s = 0; s < 2; s++)
                    {
                        int fi = System.Array.IndexOf(bones, foot[s]), ti = toe[s] != null ? System.Array.IndexOf(bones, toe[s]) : -1;
                        if (fi < 0) continue;
                        Vector3 a = foot[s].position; float best = -1f; Vector3 tip = a;
                        var pts = new System.Collections.Generic.List<Vector3>();
                        for (int i = 0; i < verts.Length && i < bw.Length; i++)
                        {
                            var w = bw[i]; int b = w.boneIndex0;
                            if (w.weight0 < 0.5f || (b != fi && b != ti)) continue;
                            Vector3 wp = smr.transform.TransformPoint(verts[i]);
                            if (wp.y > a.y) continue;
                            pts.Add(wp);
                            Vector3 d = wp - a; d.y = 0f; if (d.sqrMagnitude > best) { best = d.sqrMagnitude; tip = wp; }
                        }
                        if (pts.Count < 10) continue;
                        Vector3 tdir = tip - a; tdir.y = 0f; tdir.Normalize();
                        Vector3 heel = a; float hb = 1e9f;
                        foreach (var q in pts) { float u = Vector3.Dot(q - a, tdir); if (u < hb) { hb = u; heel = q; } }
                        Vector3 ax = tip - heel; ax.y = 0f;
                        meshYaw[s] = Mathf.Atan2(ax.x, ax.z) * Mathf.Rad2Deg;
                        log.AppendLine($"{who}: 메시 {smr.name} {(s == 0 ? "L" : "R")} 정점 {pts.Count} 발끝 방향 {meshYaw[s]:0.0}° (발목→끝 {Mathf.Atan2(tdir.x, tdir.z) * Mathf.Rad2Deg:0.0}°, 길이 {ax.magnitude:0.000}m)");
                    }
                    Object.DestroyImmediate(baked);
                }
                float headH = head.position.y;
                float scale = gameHeight > 0f && headH > 0.1f ? gameHeight / (headH * 1.07f) : 1f; // 머리 뼈는 키의 약 93%
                float legLen = ((shin[0].position - thigh[0].position).magnitude + (foot[0].position - shin[0].position).magnitude) * scale;
                log.AppendLine($"{who}: 모델 {modelPath} 머리뼈 높이 {headH:0.000} 배율 {scale:0.000} 다리 길이(게임 m) {legLen:0.000} 바인드 발끝 방향 L {bindYaw[0]:0.0}° R {bindYaw[1]:0.0}° (+ = 오른쪽)");
                foreach (var name in names)
                {
                    var clip = get(name);
                    if (clip == null) { log.AppendLine($"  {name}: 클립 없음"); continue; }
                    var sb = new StringBuilder("t,hx,hy,hz,pelvisYaw,pelvisObliq,trunkLean,shoulderYaw");
                    foreach (var sd in new[] { "L", "R" })
                        sb.Append($",{sd}fx,{sd}fy,{sd}fz,{sd}toeY,{sd}footYaw,{sd}footPitch,{sd}knee,{sd}hipFlex,{sd}hipAbd,{sd}shFlex,{sd}shAbd,{sd}elbow");
                    sb.AppendLine();
                    int n = Mathf.Max(2, Mathf.RoundToInt(clip.length * 30f));
                    for (int i = 0; i <= n; i++)
                    {
                        float t = clip.length * i / n;
                        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        clip.SampleAnimation(go, t);
                        Vector3 hp = hips.position * scale;
                        Vector3 hipLine = thigh[1].position - thigh[0].position;
                        float pelvisYaw = Mathf.Atan2(-hipLine.z, hipLine.x) * Mathf.Rad2Deg; // + = 왼쪽 엉덩이가 앞(몸이 오른쪽으로 돈 것)
                        float obliq = Mathf.Atan2(hipLine.y, new Vector2(hipLine.x, hipLine.z).magnitude) * Mathf.Rad2Deg; // + = 오른쪽 엉덩이가 높음
                        Vector3 trunk = (chest.position - hips.position);
                        float lean = Mathf.Atan2(trunk.z, trunk.y) * Mathf.Rad2Deg; // + = 앞으로 숙임
                        Vector3 shLine = ua[1].position - ua[0].position;
                        float shYaw = Mathf.Atan2(-shLine.z, shLine.x) * Mathf.Rad2Deg;
                        sb.Append($"{t:0.000},{hp.x:0.0000},{hp.y:0.0000},{hp.z:0.0000},{pelvisYaw:0.00},{obliq:0.00},{lean:0.00},{shYaw:0.00}");
                        Vector3 trunkDown = (hips.position - chest.position).normalized;
                        for (int s = 0; s < 2; s++)
                        {
                            Vector3 fp = foot[s].position * scale;
                            float toeY = toe[s] != null ? toe[s].position.y * scale : fp.y;
                            Vector3 f = foot[s].rotation * fwdLocal[s];
                            float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; // + = 발끝이 오른쪽
                            float pitch = Mathf.Atan2(f.y, new Vector2(f.x, f.z).magnitude) * Mathf.Rad2Deg; // + = 발끝 들림
                            Vector3 th = shin[s].position - thigh[s].position, sh = foot[s].position - shin[s].position;
                            float knee = Vector3.Angle(th, sh);
                            float hipFlex = Mathf.Atan2(th.z, -th.y) * Mathf.Rad2Deg; // + = 허벅지가 앞
                            float hipAbd = Mathf.Atan2(th.x * (s == 0 ? -1f : 1f), -th.y) * Mathf.Rad2Deg; // + = 바깥으로 벌림
                            Vector3 u = la[s].position - ua[s].position, l = hand[s].position - la[s].position;
                            Vector3 uS = Vector3.ProjectOnPlane(u, Vector3.right), dS = Vector3.ProjectOnPlane(trunkDown, Vector3.right);
                            // 오른쪽 축 기준 아래→앞은 음의 회전이라 부호를 뒤집는다: + = 팔이 앞으로(굽힘), − = 뒤로(폄)
                            float shFlex = -Vector3.SignedAngle(dS, uS, Vector3.right);
                            float shAbd = Mathf.Atan2(u.x * (s == 0 ? -1f : 1f), -u.y) * Mathf.Rad2Deg;
                            float elbow = Vector3.Angle(u, l);
                            sb.Append($",{fp.x:0.0000},{fp.y:0.0000},{fp.z:0.0000},{toeY:0.0000},{yaw:0.00},{pitch:0.00},{knee:0.00},{hipFlex:0.00},{hipAbd:0.00},{shFlex:0.00},{shAbd:0.00},{elbow:0.00}");
                        }
                        sb.AppendLine();
                    }
                    File.WriteAllText($"{dir}/{who}_{name}.csv", sb.ToString());
                    Vector3 avg = clip.averageSpeed;
                    log.AppendLine($"  {name}: {clip.name} 길이 {clip.length:0.000}s 프레임 {n + 1} averageSpeed ({avg.x:0.000},{avg.y:0.000},{avg.z:0.000}) apparentSpeed {clip.apparentSpeed:0.000} averageAngularSpeed {clip.averageAngularSpeed:0.00}");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}

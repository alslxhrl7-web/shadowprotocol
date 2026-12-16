using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 경비 달리기 사진(2026-12-16, 사용자 지시 "적이 뛰어올 때 손도 고쳐놔"): 야적장에서 경비 한 명을 11m 떨어진 주인공에게 달려들게 하고
    /// 달리는 동안 3프레임마다 옆·앞·오른손 가까이 세 방향을 찍는다(Captures/guard_run/). 시작 때 주인공 칼집(옆구리) 사진도 찍는다.
    /// 손 뼈 각(손목 꺾임·손가락 굽힘)을 log.csv에 남긴다.
    /// </summary>
    public static class ShadowProtocolGuardRunShots
    {
        public static string Report = "";
        static StringBuilder log;
        static string dir, guardName = "Guard_West";
        /// <summary>"captain"이면 경비 반장(애니메이터 이름에 Captain)을 고른다. 폴더도 guard_run_captain</summary>
        public static string Pick = "";
        /// <summary>2026-12-16 반장 팔 주황 얼룩 원인 확인: 켜면 화면 간접광(SSGI)만 끈 우선순위 높은 볼륨을 잠시 두고 찍는다(폴더 이름 끝 _nogi)</summary>
        public static bool NoGI;
        /// <summary>2026-12-16 반장 팔 잡티 비교: 간접광은 켠 채 한 항목만 바꾼 볼륨(full = 전체 해상도, thin = 깊이 두께 0.02, steps = 광선 단계 64). 폴더 끝 _gi_이름</summary>
        public static string GIVariant = "";
        static GameObject noGiVol;
        static int frame, shots, phase;
        static GuardAI guard; static GuardCombat gc; static PlayerController player; static Animator anim;
        static Camera cam; static RenderTexture rt;
        // 2026-12-16: 위 cam은 한 프레임에 세 자리를 번갈아 찍어 SSGI·TAA의 이전 프레임 기록이 매번 깨진다(손 안쪽 주황 잡티가 실제보다 크게 보였다).
        // steady는 게임 카메라처럼 매 프레임 같은 사진기로 손을 부드럽게 따라가며 찍는다 → 실제 화면에 가까운 판정용.
        static Camera steady; static RenderTexture steadyRt; static Vector3 steadyPos;
        static Vector3 prevPos;

        public static void Begin()
        {
            Report = ""; log = new StringBuilder("frame,speed,dist,state,rWristBendDeg,rIndexCurlDeg,lWristBendDeg\n");
            frame = 0; shots = 0; phase = 0; guard = null;
            dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", (Pick == "captain" ? "guard_run_captain" : "guard_run") + (NoGI ? "_nogi" : "") + (GIVariant != "" ? "_gi_" + GIVariant : ""));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
        }

        static Vector3 OnNav(float x, float z)
        {
            return NavMesh.SamplePosition(new Vector3(x, 1f, z), out var h, 3f, NavMesh.AllAreas) ? h.position : new Vector3(x, 0f, z);
        }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            if (!NoGI && GIVariant != "" && noGiVol == null)
            {
                noGiVol = new GameObject("SSGI_Variant_Test");
                var vol = noGiVol.AddComponent<UnityEngine.Rendering.Volume>(); vol.isGlobal = true; vol.priority = 1000f;
                var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                var gi = prof.Add<UnityEngine.Rendering.HighDefinition.GlobalIllumination>(false);
                gi.enable.Override(true);
                if (GIVariant == "full") gi.fullResolutionSS.Override(true);
                else if (GIVariant == "thin") gi.depthBufferThickness.Override(0.02f);
                else if (GIVariant == "steps") { var f = typeof(UnityEngine.Rendering.HighDefinition.GlobalIllumination).GetField("m_MaxRaySteps", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); (f.GetValue(gi) as UnityEngine.Rendering.VolumeParameter<int>).Override(64); }
                vol.sharedProfile = prof;
            }
            if (NoGI && noGiVol == null)
            {
                noGiVol = new GameObject("NoSSGI_Test");
                var vol = noGiVol.AddComponent<UnityEngine.Rendering.Volume>(); vol.isGlobal = true; vol.priority = 1000f;
                var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                var gi = prof.Add<UnityEngine.Rendering.HighDefinition.GlobalIllumination>(true);
                gi.enable.Override(false);
                vol.sharedProfile = prof;
            }
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            EditorApplication.Step(); frame++;
            var gm = GameManager.Instance;
            if (gm == null) return true;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return true; }
            if (player == null) player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return true;
            player.UseVirtualInput = true; player.VirtualMoveIsWorld = true; player.VirtualMove = Vector2.zero;
            if (phase == 0)
            {
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut) continue;
                    var an = g.GetComponentInChildren<Animator>();
                    bool cap = an != null && an.runtimeAnimatorController != null && an.runtimeAnimatorController.name.Contains("Captain");
                    if (Pick == "captain" ? cap : g.name == guardName) { guard = g; break; }
                }
                if (guard != null) Report += $"경비: {guard.name} ({guard.callSign})\n";
                if (guard == null) { Report += "경비 없음\n"; return false; }
                gc = guard.GetComponent<GuardCombat>(); anim = guard.GetComponentInChildren<Animator>();
                Vector3 gp = OnNav(-46.6f, -11.4f), pp = OnNav(-38.6f, -4.4f);
                var ag = guard.GetComponent<NavMeshAgent>(); ag.Warp(gp);
                guard.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(pp - gp, Vector3.up));
                var cc = player.GetComponent<CharacterController>(); cc.enabled = false;
                player.transform.position = pp; player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(gp - pp, Vector3.up));
                cc.enabled = true; player.ResetMotion(); Physics.SyncTransforms();
                phase = 1; frame = 0; return true;
            }
            if (phase == 1)
            {
                if (frame < 20) return true;
                if (Pick != "captain") Report += "칼집: " + ShadowProtocolPoseShot.Take("sheath_hip", 2.2f, 900, 1.05f).Replace("\n", " ") + "\n";
                // 2026-12-16 피부 이음새: 서 있을 때 목·얼굴·두 손목·두 손을 가까이(경비), 주인공도 같은 자리
                var go0 = new GameObject("SkinCam"); cam = go0.AddComponent<Camera>(); cam.nearClipPlane = 0.02f;
                rt = new RenderTexture(900, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
                CloseUps(anim, guard.transform, "stand");
                var pa = player.GetComponentInChildren<Animator>();
                if (Pick != "captain" && pa != null) CloseUps(pa, player.transform, "player");
                Object.DestroyImmediate(go0); Object.DestroyImmediate(rt);
                if (gc != null) gc.Guard.JoinCombat(player.transform.position); else guard.ReceiveAlert(player.transform.position);
                prevPos = guard.transform.position; phase = 2; frame = 0;
                var go = new GameObject("GuardRunCam"); cam = go.AddComponent<Camera>(); cam.nearClipPlane = 0.05f;
                rt = new RenderTexture(900, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
                var sg = new GameObject("GuardRunSteadyCam"); steady = sg.AddComponent<Camera>(); steady.nearClipPlane = 0.05f; steady.fieldOfView = 40f;
                steadyRt = new RenderTexture(900, 900, 24, RenderTextureFormat.ARGB32); steady.targetTexture = steadyRt; steadyPos = Vector3.zero;
                return true;
            }
            // phase 2: 달리는 동안 찍기
            Vector3 p = guard.transform.position;
            float speed = (p - prevPos).magnitude / Mathf.Max(Time.deltaTime, 1e-4f); prevPos = p;
            float dist = Vector3.Distance(p, player.transform.position);
            Transform rh = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
            Transform rl = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
            Transform ri = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightIndexProximal) : null;
            Transform lh = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            Transform ll = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftLowerArm) : null;
            float rw = rh && rl ? Vector3.Angle(rh.position - rl.position, (ri ? ri.position : rh.position + rh.up * 0.05f) - rh.position) : -1f;
            float ic = ri && ri.childCount > 0 ? Vector3.Angle(ri.position - rh.position, ri.GetChild(0).position - ri.position) : -1f;
            float lw = lh && ll ? Vector3.Angle(lh.position - ll.position, (lh.childCount > 0 ? lh.GetChild(0).position : lh.position) - lh.position) : -1f;
            log.AppendLine($"{frame},{speed:0.00},{dist:0.00},{guard.State},{rw:0},{ic:0},{lw:0}");
            if (steady != null && rh != null)
            {
                Vector3 sf = Vector3.ProjectOnPlane(guard.transform.forward, Vector3.up).normalized, sr = Vector3.Cross(Vector3.up, sf);
                Vector3 want = guard.transform.position + Vector3.up * 1.0f + sr * 1.1f + sf * 0.9f;
                steadyPos = steadyPos == Vector3.zero ? want : Vector3.Lerp(steadyPos, want, 0.25f);
                steady.transform.position = steadyPos; steady.transform.rotation = Quaternion.LookRotation(rh.position - steadyPos);
                steady.Render(); // 매 프레임 그려 이전 프레임 기록을 이어 간다
                if (frame % 3 == 0 && speed > 1.2f && dist > 1.6f)
                {
                    var prev = RenderTexture.active; RenderTexture.active = steadyRt;
                    var tex = new Texture2D(steadyRt.width, steadyRt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, steadyRt.width, steadyRt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, $"f{frame:0000}_steady.jpg"), tex.EncodeToJPG(88)); Object.DestroyImmediate(tex);
                }
            }
            if (frame % 3 == 0 && speed > 1.2f && dist > 1.6f)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(guard.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, fwd);
                Vector3 chest = p + Vector3.up * 1.1f;
                Shoot(chest + right * 3.2f + Vector3.up * 0.1f, chest, 40f, $"f{frame:0000}_side.jpg");
                Shoot(chest + fwd * 3.0f + Vector3.up * 0.2f, chest, 42f, $"f{frame:0000}_front.jpg");
                if (rh != null) Shoot(rh.position + right * 0.45f + fwd * 0.85f + Vector3.up * 0.15f, rh.position, 38f, $"f{frame:0000}_hand.jpg");
                shots++;
            }
            bool done = frame > 400 || shots >= 30 || (dist < 1.6f && frame > 30);
            if (done)
            {
                File.WriteAllText(Path.Combine(dir, "log.csv"), log.ToString());
                if (noGiVol != null) { Object.DestroyImmediate(noGiVol); noGiVol = null; }
                if (cam != null) Object.DestroyImmediate(cam.gameObject);
                if (steady != null) Object.DestroyImmediate(steady.gameObject);
                if (steadyRt != null) Object.DestroyImmediate(steadyRt);
                if (rt != null) Object.DestroyImmediate(rt);
                Report += $"찍은 순간 {shots}개, 프레임 {frame}, 마지막 거리 {dist:0.0}m, 상태 {guard.State}\n";
                return false;
            }
            return true;
        }

        static void CloseUps(Animator an, Transform root, string tag)
        {
            if (an == null || !an.isHuman) { Report += tag + ": 사람 뼈대 아님\n"; return; }
            Vector3 f = Vector3.ProjectOnPlane(root.forward, Vector3.up).normalized, r = Vector3.Cross(Vector3.up, f);
            var neck = an.GetBoneTransform(HumanBodyBones.Neck); var head = an.GetBoneTransform(HumanBodyBones.Head);
            if (neck != null)
            {
                Vector3 c = Vector3.Lerp(neck.position, head != null ? head.position : neck.position, 0.5f);
                Shoot(c + f * 0.55f + r * 0.15f, c, 38f, $"{tag}_neck_front.jpg");
                Shoot(c - f * 0.55f - r * 0.15f, c, 38f, $"{tag}_neck_back.jpg");
                Shoot(c + r * 0.55f + f * 0.1f, c, 38f, $"{tag}_neck_side.jpg");
            }
            foreach (var (b, side) in new[] { (HumanBodyBones.RightHand, "R"), (HumanBodyBones.LeftHand, "L") })
            {
                var h = an.GetBoneTransform(b); if (h == null) continue;
                float sg = side == "R" ? 1f : -1f;
                Shoot(h.position + r * sg * 0.45f + f * 0.25f + Vector3.up * 0.1f, h.position, 34f, $"{tag}_hand{side}_out.jpg");
                Shoot(h.position + f * 0.5f + r * sg * 0.1f, h.position, 34f, $"{tag}_hand{side}_front.jpg");
                Shoot(h.position - f * 0.5f + r * sg * 0.15f, h.position, 34f, $"{tag}_hand{side}_back.jpg");
            }
        }

        static void Shoot(Vector3 from, Vector3 at, float fov, string name)
        {
            cam.transform.position = from; cam.transform.rotation = Quaternion.LookRotation(at - from); cam.fieldOfView = fov;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToJPG(88)); Object.DestroyImmediate(tex);
        }
    }
}

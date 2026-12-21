using System.IO;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-14 전투 손맛 확인용 사진기: 전투·암살 시험이 도는 동안 every 편집기 갱신마다(약 4프레임)
    /// 게임 카메라 화면(_game)과, 주인공과 가장 가까운 경비를 옆에서 가까이 본 사진(_side)을 Captures/combat_shots/<이름>/에 남긴다.
    /// 옆 사진은 두 사람을 잇는 선에 수직으로 2.3m 떨어져 가슴 높이를 본다(주먹·칼끝·피가 보이게).
    /// </summary>
    public static class ShadowProtocolCombatShots
    {
        static string dir;
        static int lastFrame = -1, count;
        static bool active;
        public static int MaxShots = 400;

        public static void Begin(string name)
        {
            dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "combat_shots", name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            // 맨 뒤 세 열(2026-12-14 사진 검수 2차): 칼날이 수평에서 위(+)·아래(−)로 기운 각(도), 주먹 손목 ↔ 겨냥점 거리(m, 주먹을 뻗는 동안만), 팔이 안 닿아 빗나간 타 수
            // 뒤 열(2026-12-14 사진 검수): 주인공 엉덩관절 높이·상체 기울기(도)·오른손목 높이, 경비 머리 뼈 높이, 칼 표시·그려짐·칼끝 높이·칼날과 주인공 앞 방향 사이 각(도)
            File.WriteAllText(Path.Combine(dir, "log.csv"), "frame,time,timeScale,dist,strikeWeight,attacking,guardHp,stagger,ko,dead,hipY,tiltDeg,rHandY,guardHeadY,knifeShown,knifeVisible,tipY,bladeAngle,bladePitch,punchGap,whiffs,camDist,playerScreen,combatCam,punchCam,bladeLen,gripFingers,guardTilt,guardStepBack,gripCm\n");
            GameSettings.Blood = true; // 이 편집기의 PlayerPrefs sp.blood가 0이라 시험 사진에 피가 안 보였다(게임 기본값은 켜짐). 게임 기본값과 같은 값이라 저장돼도 무방
            lastFrame = -1; count = 0; active = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void End()
        {
            active = false;
            EditorApplication.update -= Tick;
        }

        static void Tick()
        {
            if (!active || !EditorApplication.isPlaying) { End(); return; }
            int f = Time.frameCount;
            if (f == lastFrame || count >= MaxShots) return;
            // 2026-12-21: 맞는 순간 시간 멈춤(배율 0.03) 동안은 같은 화면이 수십 장 찍혀 사진 한도를 다 썼다 → 멈춘 동안은 24프레임에 한 장만
            if (Time.timeScale < 0.05f && f - lastFrame < 24) return;
            lastFrame = f;
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return;
            GuardAI near = null; float best = 6f;
            foreach (var g in Object.FindObjectsByType<GuardAI>())
            {
                float d = Vector3.Distance(g.transform.position, player.transform.position);
                if (d < best) { best = d; near = g; }
            }
            if (near == null) return; // 가까이 경비가 없으면 찍지 않는다(이동 구간)
            count++;
            Shoot(Camera.main, Path.Combine(dir, $"f{f:00000}_game.jpg"), 960, 540);
            Vector3 a = player.transform.position, b = near.transform.position;
            Vector3 mid = (a + b) * 0.5f + Vector3.up * 1.15f;
            Vector3 line = b - a; line.y = 0f;
            if (line.sqrMagnitude < 0.0001f) line = player.transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, line.normalized);
            // 가리는 물체(팔레트 등)가 없는 쪽·높이를 고른다
            Vector3 camPos = mid + side * 2.3f + Vector3.up * 0.3f;
            foreach (var cand in new[] { side * 2.3f + Vector3.up * 0.3f, -side * 2.3f + Vector3.up * 0.3f, side * 2.0f + Vector3.up * 0.9f, -side * 2.0f + Vector3.up * 0.9f })
            {
                Vector3 c = mid + cand;
                if (!Blocked(c, a + Vector3.up * 1.2f, player.transform, near.transform) && !Blocked(c, b + Vector3.up * 1.2f, player.transform, near.transform)) { camPos = c; break; }
            }
            var go = new GameObject("CombatShotCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 45f; cam.nearClipPlane = 0.05f;
            go.transform.position = camPos;
            go.transform.LookAt(mid);
            var pc = player.GetComponent<PlayerCombat>(); var gc = near.GetComponent<GuardCombat>();
            File.AppendAllText(Path.Combine(dir, "log.csv"), $"{f},{Time.time:0.000},{Time.timeScale:0.00},{best:0.00},{(pc != null ? pc.StrikeWeight : 0f):0.00},{(pc != null && pc.Attacking ? 1 : 0)},{(gc != null ? gc.Health : 0f):0},{(gc != null && gc.Staggered ? 1 : 0)},{(near.IsKnockedOut ? 1 : 0)},{(near.IsDead ? 1 : 0)},{PoseColumns(player, near)},{CamColumns(player)},{ExtraColumns(player, near)}\n");
            Shoot(cam, Path.Combine(dir, $"f{f:00000}_side.jpg"), 640, 480);
            Object.DestroyImmediate(go);
        }

        /// <summary>
        /// 게임 카메라 확인 열(2026-12-14 전투 가까운 화면): 카메라 ↔ 주인공 가슴(발밑 + 1.3m) 거리(m),
        /// 주인공이 화면 세로에서 차지하는 비율 어림값(발밑~머리 꼭대기 1.8m를 화면에 비춘 높이, 화면 안에 든 부분만 0~1. 카메라 뒤면 0),
        /// 전투 가까운 화면 · 주먹 강조 화면이 섞인 정도(0~1).
        /// </summary>
        static string CamColumns(PlayerController player)
        {
            var cam = Camera.main;
            if (cam == null) return "0.00,0.00,0.00,0.00";
            Vector3 feet = player.transform.position, head = feet + Vector3.up * 1.8f;
            float dist = Vector3.Distance(cam.transform.position, feet + Vector3.up * 1.3f), share = 0f;
            Vector3 a = cam.WorldToViewportPoint(feet), b = cam.WorldToViewportPoint(head);
            if (b.z > 0.05f)
            {
                // 발이 카메라 뒤(아주 가까운 화면)면 화면 아래 끝까지 차 있는 것으로 본다
                float lo = a.z > 0.05f ? Mathf.Clamp01(Mathf.Min(a.y, b.y)) : 0f, hi = Mathf.Clamp01(Mathf.Max(a.z > 0.05f ? a.y : b.y, b.y));
                bool inX = b.x > -0.1f && b.x < 1.1f;
                share = inX ? Mathf.Max(0f, hi - lo) : 0f;
            }
            var tpc = cam.GetComponent<ThirdPersonCamera>();
            return $"{dist:0.00},{share:0.00},{(tpc != null ? tpc.CombatWeight : 0f):0.00},{(tpc != null ? tpc.PunchShotWeight : 0f):0.00}";
        }

        /// <summary>2026-12-21 확인 열: 드러난 칼날 길이(m), 칼 손잡이에 닿은 오른손 손가락 수(0~5), 경비 상체 기울기(도), 경비가 맞아서 물러선 거리 합(m)</summary>
        static string ExtraColumns(PlayerController player, GuardAI near)
        {
            var props = player.GetComponentInChildren<StabProps>();
            var a = player.GetComponentInChildren<Animator>();
            var gc = near.GetComponent<GuardCombat>();
            var gp = near.GetComponentInChildren<CharacterProceduralPose>();
            int fingers = props != null ? props.GripFingers(a) : 0;
            string cm = props != null && props.Shown ? string.Join("/", System.Array.ConvertAll(props.GripDist, d => (d * 100f).ToString("0.0"))) : "";
            return $"{(props != null ? props.BladeLength : 0f):0.000},{fingers},{(gp != null ? gp.TorsoTilt : 0f):0},{(gc != null ? gc.SteppedBack : 0f):0.00},{cm}";
        }

        /// <summary>자세·칼 확인 열: 높이는 모두 주인공 발밑(루트) 기준 m</summary>
        static string PoseColumns(PlayerController player, GuardAI near)
        {
            float baseY = player.transform.position.y, hipY = 0f, tilt = 0f, handY = 0f, gHead = 0f, tipY = 0f, bladeAng = 0f, bladePitch = 0f, punchGap = 0f;
            var pcl = player.GetComponent<PlayerCombat>();
            var pose = player.GetComponentInChildren<CharacterProceduralPose>();
            if (pcl != null && pose != null && pcl.StrikeWeight > 0.01f && pose.PunchGap >= 0f) punchGap = pose.PunchGap;
            var a = player.GetComponentInChildren<Animator>();
            if (a != null && a.isHuman)
            {
                Transform lu = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg), ru = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                Transform sp = a.GetBoneTransform(HumanBodyBones.Spine), nk = a.GetBoneTransform(HumanBodyBones.Neck), rh = a.GetBoneTransform(HumanBodyBones.RightHand);
                if (nk == null) nk = a.GetBoneTransform(HumanBodyBones.Head);
                if (lu != null && ru != null) hipY = (lu.position.y + ru.position.y) * 0.5f - baseY;
                if (sp != null && nk != null) tilt = Vector3.Angle(nk.position - sp.position, Vector3.up);
                if (rh != null) handY = rh.position.y - baseY;
            }
            var ga = near.GetComponentInChildren<Animator>();
            Transform gh = ga != null && ga.isHuman ? ga.GetBoneTransform(HumanBodyBones.Head) : null;
            if (gh != null) gHead = gh.position.y - baseY;
            var props = player.GetComponentInChildren<StabProps>();
            bool shown = props != null && props.Shown, vis = props != null && props.KnifeVisible;
            if (shown && props.KnifeTip(out Vector3 tip, out Vector3 blade))
            {
                tipY = tip.y - baseY;
                bladeAng = Vector3.Angle(blade, player.transform.forward);
                bladePitch = Mathf.Asin(Mathf.Clamp(blade.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
            return $"{hipY:0.00},{tilt:0},{handY:0.00},{gHead:0.00},{(shown ? 1 : 0)},{(vis ? 1 : 0)},{tipY:0.00},{bladeAng:0},{bladePitch:0},{punchGap:0.00},{(pcl != null ? pcl.Whiffs : 0)}";
        }

        static bool Blocked(Vector3 from, Vector3 to, Transform p, Transform g)
        {
            foreach (var h in Physics.RaycastAll(from, to - from, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(p) && !h.transform.IsChildOf(g)) return true;
            return false;
        }

        static void Shoot(Camera cam, string path, int w, int h)
        {
            if (cam == null) return;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevT = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = prevT;
            File.WriteAllBytes(path, tex.EncodeToJPG(85));
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
        }
    }
}

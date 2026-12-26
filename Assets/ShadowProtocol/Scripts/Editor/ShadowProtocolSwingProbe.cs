using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 시험 「경비 봉 휘두르기」(2026-12-18): 경비 앞 1.4m에 주인공을 세워 근접전을 일으키고, 봉을 치켜든 순간 · 내려치는 순간을 옆에서 찍는다(Captures/swing/).
    /// 판정: 두 순간 모두 찍힘, 콘솔 오류 없음. 15초 안에 못 찍으면 실패.
    /// </summary>
    public static class ShadowProtocolSwingProbe
    {
        static int stage; static double t0; static readonly StringBuilder rep = new StringBuilder();
        public static string Report => rep.ToString();
        static GuardAI target; static bool gotRaise, gotStrike, gotRaiseMid, gotEnd; static float worstPen, worstFace = 9f, hitGap = 9f, hitTilt, hitHead = 180f, armStretch;
        static void Log(string s) { rep.AppendLine(s); Debug.Log("[SwingProbe] " + s); }

        public static void Begin() { stage = 0; rep.Clear(); target = null; gotRaise = gotStrike = gotRaiseMid = gotEnd = false; worstPen = 0f; worstFace = 9f; hitGap = 9f; hitTilt = 0f; hitHead = 180f; armStretch = 0f; Directory.CreateDirectory(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "swing")); }

        static void Snap(GuardAI g, string name)
        {
            var cam = Camera.main; var pl = Object.FindAnyObjectByType<PlayerController>();
            if (cam == null || pl == null) return;
            Vector3 fw = pl.transform.position - g.transform.position; fw.y = 0f; fw.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fw);
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation;
            // 찍는 순간 양옆 · 거리 후보 중 경비 가슴이 막힘 없이 보이는 빈 자리(경비가 돌아서 처음 자리가 벽 속이 됐다)
            Vector3 aim = g.transform.position + fw * 0.6f + Vector3.up * 1.25f, best = g.transform.position + side * 3.4f + fw * 0.7f + Vector3.up * 1.6f;
            foreach (float sg in new[] { 1f, -1f })
            {
                bool found = false;
                foreach (float d in new[] { 3.4f, 2.8f, 2.2f })
                    foreach (float f in new[] { 0.7f, 1.4f, 0f })
                    {
                        Vector3 c = g.transform.position + side * (sg * d) + fw * f + Vector3.up * 1.6f;
                        if (Physics.CheckSphere(c, 0.25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (Physics.Linecast(c, aim, out var hh, ~0, QueryTriggerInteraction.Ignore) && hh.collider.GetComponentInParent<GuardAI>() == null && hh.collider.GetComponentInParent<PlayerController>() == null) continue;
                        best = c; found = true; break;
                    }
                if (found) break;
            }
            cam.transform.position = best;
            cam.transform.LookAt(aim);
            var lg = new GameObject("SwingProbeLight"); var L = lg.AddComponent<Light>(); L.type = LightType.Point; L.range = 6f; L.intensity = 2500f; L.shadows = LightShadows.None;
            lg.transform.position = cam.transform.position + Vector3.up * 0.6f;
            var canv = new System.Collections.Generic.List<Canvas>();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.enabled) { c.enabled = false; canv.Add(c); }
            ShadowProtocolNoteShot.Grab(Path.Combine("swing", name));
            foreach (var c in canv) c.enabled = true;
            Object.Destroy(lg);
            cam.transform.SetPositionAndRotation(p0, r0);
        }

        /// <summary>2026-12-25 사용자 「이게 제대로 된 봉 잡는 걸로 보이니?」: 봉 쥔 오른손을 가까이(45cm) 앞 · 바깥 옆에서 찍는다(쥔 모양 확인용)</summary>
        static void HandSnap(GuardAI g, string name)
        {
            var cam = Camera.main; var an = g.GetComponentInChildren<Animator>();
            Transform hand = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.RightHand) : null;
            Transform mid = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.RightMiddleProximal) : null;
            if (cam == null || hand == null) return;
            var gear = g.GetComponent<GuardGear>();
            if (gear != null && gear.baton != null)
            {
                Vector3 o = gear.baton.transform.position, ax = gear.baton.transform.TransformDirection(Vector3.back).normalized;
                string line = $"{name} 쥠 k {gear.GripK:0.00} 손가락별 {gear.GripFit}원 {gear.GripRadius * 100f:0.0}cm · 마디-봉 축 거리(cm, 뿌리/가운데/끝마디):";
                string[] fn = { "엄지", "검지", "중지", "약지", "새끼" };
                for (int f = 0; f < 5; f++)
                {
                    line += $" {fn[f]}";
                    for (int sg = 0; sg < 3; sg++)
                    {
                        var b = an.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.RightThumbProximal + f * 3 + sg));
                        if (b == null) { line += " -"; continue; }
                        Vector3 v = b.position - o; line += $" {Vector3.Cross(v, ax).magnitude * 100f:0.0}";
                    }
                }
                Log(line);
            }
            Vector3 c = mid != null ? Vector3.Lerp(hand.position, mid.position, 0.6f) : hand.position;
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; float f0 = cam.fieldOfView;
            var canv = new System.Collections.Generic.List<Canvas>();
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (cv.enabled) { cv.enabled = false; canv.Add(cv); }
            var lg = new GameObject("SwingProbeHandLight"); var L = lg.AddComponent<Light>(); L.type = LightType.Point; L.range = 3f; L.intensity = 900f; L.shadows = LightShadows.None;
            foreach (var (tag, dir) in new[] { ("front", g.transform.forward), ("side", g.transform.right), ("under", g.transform.right * 0.5f - Vector3.up * 1.15f) })
            {
                cam.transform.position = c + (dir + Vector3.up * 0.15f).normalized * 0.45f;
                cam.transform.LookAt(c); cam.fieldOfView = 32f;
                lg.transform.position = cam.transform.position + Vector3.up * 0.3f;
                ShadowProtocolNoteShot.Grab(Path.Combine("swing", name.Replace(".png", "_hand_" + tag + ".png")));
            }
            Object.Destroy(lg);
            foreach (var cv in canv) cv.enabled = true;
            cam.fieldOfView = f0; cam.transform.SetPositionAndRotation(p0, r0);
        }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            var gm = GameManager.Instance; if (gm == null) return true;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); t0 = EditorApplication.timeSinceStartup; return true; }
            var pl = Object.FindAnyObjectByType<PlayerController>(); if (pl == null) return true;
            double t = EditorApplication.timeSinceStartup - t0;
            if (stage == 0)
            {
                if (t < 12) return true; // 시작 설명 글(해령항, 새벽…)이 사라진 뒤 — 2초에 찍었더니 사진 위를 가렸다
                GuardGear.AttachAll();
                foreach (var g in GuardAI.All)
                {
                    if (g == null || !g.isActiveAndEnabled || g.IsKnockedOut) continue;
                    for (int a = 0; a < 8 && target == null; a++)
                    {
                        Vector3 dir = Quaternion.Euler(0f, a * 45f, 0f) * g.transform.forward;
                        if (!UnityEngine.AI.NavMesh.SamplePosition(g.transform.position + dir * 1.4f, out var hit, 0.3f, ~0)) continue;
                        if (Physics.Linecast(g.transform.position + Vector3.up * 1.4f, hit.position + Vector3.up * 1.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        // 옆 사진기 자리도 비어 있어야
                        Vector3 side = Vector3.Cross(Vector3.up, dir);
                        if (Physics.CheckSphere(g.transform.position + side * 3.4f + dir * 0.7f + Vector3.up * 1.6f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        target = g; g.transform.rotation = Quaternion.LookRotation(dir);
                        var cc = pl.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
                        pl.transform.SetPositionAndRotation(hit.position + Vector3.up * 0.05f, Quaternion.LookRotation(-dir));
                        if (cc) cc.enabled = true;
                        var tpc = Object.FindFirstObjectByType<ThirdPersonCamera>(); if (tpc != null) tpc.SnapBehindPlayer(); // 순간이동 뒤 카메라가 따라가며 벽을 지나는 1틱 없앰(검토 11차)
                    }
                    if (target != null) break;
                }
                if (target == null) { Log("실패: 1.4m 빈 자리 있는 경비 없음"); return false; }
                pl.UseVirtualInput = true; pl.VirtualMove = Vector2.zero;
                Log($"경비 {target.name} 앞 1.4m에 섬");
                stage = 1; t0 = EditorApplication.timeSinceStartup; return true;
            }
            // 근접전에 들어온 아무 경비나 본다(무전으로 다른 경비가 먼저 붙을 수 있다)
            GuardBatonSwing sw = null;
            foreach (var s in Object.FindObjectsByType<GuardBatonSwing>(FindObjectsSortMode.None)) if (s.Weight > 0.01f) { sw = s; break; }
            if (sw != null)
            {
                var g = sw.GetComponent<GuardAI>();
                if (!gotRaiseMid && sw.Stage == "치켜듦" && sw.RaiseK > 0.4f && sw.RaiseK < 0.7f) { gotRaiseMid = true; Snap(g, "1_raise_mid.png"); Log($"{g.name} 치켜드는 중 사진(진행 {sw.RaiseK:0.00})"); }
                if (!gotRaise && sw.Stage == "치켜듦" && sw.RaiseK > 0.99f) { gotRaise = true; Snap(g, "2_raised.png"); HandSnap(g, "2_raised.png"); Log($"{g.name} 치켜든 사진, 얼굴과 손 최소 거리 {sw.MinFaceDist * 100f:0}cm"); }
                // 타격 순간(예고 끝 = 피해가 들어가는 프레임) 사진
                var gc = sw.GetComponent<GuardCombat>();
                if (!gotStrike && gc != null && gc.RecoverLeft >= 0f && sw.Stage == "내려침")
                {
                    gotStrike = true; Snap(g, "3_strike.png"); HandSnap(g, "3_strike.png");
                    var pc = PlayerCombat.Instance;
                    hitGap = sw.Gap; hitTilt = sw.HitTilt; hitHead = sw.HeadAim; Log($"{g.name} 타격 순간 사진(내려치기 진행 {sw.SwingK:0.00}), 봉과 몸(뼈 캡슐) 간격 {sw.Gap * 100f:0.0}cm, 봉 기울기 수평 아래 {sw.HitTilt:0}도, 머리-상대 각도 {sw.HeadAim:0}도(기준 {sw.HeadRef}, 서 있을 때 기준-몸 정면 {sw.HeadRestCheck:0}도), 상체 숙임 {sw.Lean:0}도, 파고듦 {sw.Lunge * 100f:0}cm, 주인공과 거리 {(pc != null ? Vector3.Distance(g.transform.position, pc.transform.position) : -1f):0.00}m, 봉 침범 최대 {sw.MaxPenetration * 100f:0.0}cm, 손목 보정 {sw.WristFixes}프레임");
                }
                if (sw.Stage == "풀어줌") { worstPen = Mathf.Max(worstPen, sw.MaxPenetration); worstFace = Mathf.Min(worstFace, sw.MinFaceDist); }
                if (gotStrike && !gotEnd && sw.Stage == "풀어줌") { gotEnd = true; armStretch = Mathf.Max(armStretch, sw.MaxArmStretch); Snap(g, "4_follow.png"); Log($"{g.name} 끝 자세 사진, 팔 펴짐 최대 {sw.MaxArmStretch * 100f:0}%, 이번 휘두르기 봉 침범 최대 {sw.MaxPenetration * 100f:0.0}cm, 손 물림 {sw.WristFixes}프레임, 손목 각 최대 벗어남 {sw.MaxWristDev:0}도, 얼굴 최소 {sw.MinFaceDist * 100f:0}cm"); }
            }
            if ((gotRaise && gotStrike && gotEnd) || t > 15 || GameManager.IsOver)
            {
                // 판정(2026-12-18 검토 반영): 사진 4장 + 봉이 몸에 2cm 넘게 안 들어감 + 치켜들 때 손이 얼굴 앞 점에서 15cm 넘게 떨어짐
                string why = !(gotRaise && gotStrike && gotEnd) ? $"사진 못 찍음(치켜듦 {gotRaise} 타격 {gotStrike} 끝 {gotEnd})" : worstPen > 0.02f ? $"봉이 몸에 {worstPen * 100f:0.0}cm 들어감" : worstFace < 0.15f ? $"치켜들 때 손이 얼굴에 {worstFace * 100f:0}cm까지 닿음" : hitGap > 0.03f ? $"타격 순간 봉이 몸에 {hitGap * 100f:0}cm 모자람"
                    : hitTilt > 65f ? $"타격 순간 봉이 거의 세로({hitTilt:0}도) — 내려치는 면이 없음"
                    : armStretch > 0.96f ? $"팔이 일자로 펴짐({armStretch * 100f:0}%)"
                    : hitHead > 35f ? $"타격 순간 머리가 상대를 안 봄({hitHead:0}도)" : "";
                Log(why == "" ? $"통과: 치켜듦 · 타격 · 끝 자세 찍음, 타격 순간 간격 {hitGap * 100f:0.0}cm, 봉 기울기 {hitTilt:0}도, 팔 펴짐 최대 {armStretch * 100f:0}%, 머리-상대 {hitHead:0}도, 봉 침범 최대 {worstPen * 100f:0.0}cm, 얼굴과 손 최소 {worstFace * 100f:0}cm" : "실패: " + why);
                return false;
            }
            return true;
        }
    }
}

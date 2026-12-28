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

        // ---- 2026-12-26 관절 한계 · 동작 순서 기록(사용자 "사람의 손이면 절대 나올 수 없는 각도로 꺾이니까 고쳐") ----
        // 그리기 직전(모든 자세 보정이 끝난 뒤)마다 봉 쥔 팔의 손목 세 축 · 팔꿈치 각을 재서 최댓값과 한계 위반 틱을 센다. 손 · 봉 끝 · 몸통 속도도 적어 채찍 순서를 본다.
        struct Tick { public float t, swingK, w; public string stage; public Vector3 hand, tip, hips; public float yaw, pitch, elbowClear; public ArmJoints.Angles a; public bool bad; }
        static readonly System.Collections.Generic.List<Tick> ticks = new System.Collections.Generic.List<Tick>();
        static GuardBatonSwing cur; static ArmJoints arm; static int lastFrame = -1; static bool hooked, swingDone, firstDone, sawRelease; static float hitTime = -1f; static int firstTicks;
        static Transform neckT, hipsT, lShT; static GuardCombat curGc;
        static void Hook(bool on)
        {
            if (hooked) Application.onBeforeRender -= Track;
            hooked = false;
            if (on) { Application.onBeforeRender += Track; hooked = true; }
        }
        static void Track()
        {
            if (!Application.isPlaying || cur == null || Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (cur.Weight <= 0.01f) return;
            var gear = cur.GetComponent<GuardGear>();
            if (arm == null)
            {
                var an = cur.GetComponentInChildren<Animator>();
                arm = cur.Arm ?? ArmJoints.Build(an, true); // 게임 코드가 쓰는 것과 같은 기준 축으로 잰다
                if (an != null && an.isHuman) { neckT = an.GetBoneTransform(HumanBodyBones.Neck) ?? an.GetBoneTransform(HumanBodyBones.Head); hipsT = an.GetBoneTransform(HumanBodyBones.Hips); lShT = an.GetBoneTransform(HumanBodyBones.LeftUpperArm); }
                curGc = cur.GetComponent<GuardCombat>();
            }
            if (arm == null || gear == null || gear.baton == null || !arm.Measure(out var A)) return;
            Transform root = cur.transform, bt = gear.baton.transform;
            // 몸통: 골반 → 목 선의 앞 기울기(도, + 앞으로 숙임), 두 어깨 선의 돌림(도). 팔꿈치와 몸통 축(골반 → 목) 사이 거리
            Vector3 sp = neckT != null && hipsT != null ? root.InverseTransformDirection(neckT.position - hipsT.position) : Vector3.up;
            Vector3 sh = lShT != null ? root.InverseTransformDirection(arm.upper.position - lShT.position) : Vector3.right;
            float clear = 9f;
            if (neckT != null && hipsT != null) { Vector3 ab = neckT.position - hipsT.position, q = arm.lower.position - hipsT.position; float u = Mathf.Clamp01(Vector3.Dot(q, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); clear = (q - ab * u).magnitude; }
            if (hitTime < 0f && !firstDone && cur.Stage == "내려침" && curGc != null && curGc.RecoverLeft >= 0f) hitTime = Time.time;
            ticks.Add(new Tick
            {
                t = Time.time, swingK = cur.SwingK, w = cur.Weight, stage = cur.Stage, hand = arm.hand.position, tip = bt.position + bt.TransformDirection(Vector3.back) * 0.5f,
                hips = hipsT != null ? root.InverseTransformPoint(hipsT.position) : Vector3.zero,
                yaw = Mathf.Atan2(-sh.z, sh.x) * Mathf.Rad2Deg, pitch = Mathf.Atan2(sp.z, sp.y) * Mathf.Rad2Deg, elbowClear = clear, a = A,
                bad = A.Excess > 0.5f || A.elbow > ArmJoints.ElbowMax + 0.5f
            });
        }
        static string Now() { return arm != null && arm.Measure(out var A) ? A.ToString() : "관절 못 잼"; }

        static int JointReport()
        {
            int bad = 0, badFull = 0;
            if (ticks.Count == 0) { Log("관절 기록 없음"); return -1; }
            string[] stages = { "치켜듦", "내려침", "풀어줌", "-" };
            foreach (string st in stages)
            {
                float fl = 0f, ex = 0f, ra = 0f, ul = 0f, pr = 0f, su = 0f, eMin = 999f, eMax = 0f, cl = 9f; int n = 0, b = 0;
                foreach (var k in ticks)
                {
                    if (k.stage != st) continue;
                    n++; if (k.bad) { b++; if (k.w >= 0.3f) badFull++; }
                    fl = Mathf.Max(fl, k.a.flex); ex = Mathf.Max(ex, -k.a.flex); ul = Mathf.Max(ul, k.a.dev); ra = Mathf.Max(ra, -k.a.dev); pr = Mathf.Max(pr, k.a.pron); su = Mathf.Max(su, -k.a.pron);
                    eMin = Mathf.Min(eMin, k.a.elbow); eMax = Mathf.Max(eMax, k.a.elbow); cl = Mathf.Min(cl, k.elbowClear);
                }
                if (n == 0) continue;
                bad += b;
                Log($"관절 최댓값 [{(st == "-" ? "풀린 뒤" : st)}] {n}틱: 손목 굽힘 {fl:0} · 젖힘 {ex:0}(한계 75 · 65) · 엄지 쪽 {ra:0} · 새끼 쪽 {ul:0}(20 · 35) · 엎침 {pr:0} · 뒤침 {su:0}(85 · 85) · 팔꿈치 {eMin:0}~{eMax:0}(0~145) · 팔꿈치-몸통 축 최소 {cl * 100f:0}cm · 한계 위반 {b}틱");
            }
            Log($"관절 한계 위반 합계 {bad}틱 / {ticks.Count}틱(덮어쓰기 30% 이상인 틱 중 {badFull}틱)");
            // 내려치기 앞뒤 속도(채찍 순서 · 중력 가속 · 따라가기): 틱마다 손 · 봉 끝 속도(m/s), 몸통 돌림 속도(도/s)
            var sb = new StringBuilder(); float vH = 0f, vT = 0f, vY = 0f, tH = 0f, tT = 0f, tY = 0f; float t0s = -1f;
            for (int i = 1; i < Mathf.Min(ticks.Count, firstTicks > 0 ? firstTicks : ticks.Count); i++) // 사진을 찍지 않은 첫 휘두르기만(사진을 찍으면 그 프레임 시간이 튄다)
            {
                var k = ticks[i]; var p = ticks[i - 1]; float dt = k.t - p.t;
                if (dt <= 1e-5f || (k.stage != "내려침" && !(k.stage == "풀어줌" && hitTime > 0f && k.t - hitTime < 0.45f) && !(k.stage == "치켜듦" && hitTime > 0f && hitTime - k.t < 0.3f))) continue;
                if (t0s < 0f) t0s = hitTime > 0f ? hitTime : k.t;
                float h = (k.hand - p.hand).magnitude / dt, tp = (k.tip - p.tip).magnitude / dt, y = Mathf.Abs(Mathf.DeltaAngle(p.yaw, k.yaw)) / dt + Mathf.Abs(Mathf.DeltaAngle(p.pitch, k.pitch)) / dt;
                if (dt > 0.05f) continue; // 끊긴 프레임은 속도를 믿을 수 없다
                if (h > vH) { vH = h; tH = k.t; }
                if (tp > vT) { vT = tp; tT = k.t; }
                if (y > vY) { vY = y; tY = k.t; }
                sb.Append($" [{(k.t - t0s) * 1000f:0}ms 손 {h:0.0} 끝 {tp:0.0} 몸 {y:0} 숙임 {k.pitch:0} 골반앞 {k.hips.z * 100f:0}cm {(k.a.dev >= 0f ? "새" : "엄")}{Mathf.Abs(k.a.dev):0}]");
            }
            Log("내려치기 속도(타격 순간 기준 ms · 손 m/s · 봉 끝 m/s · 몸통 도/s · 몸통 숙임 도 · 골반 앞 cm · 손목 꺾임):" + sb);
            if (hitTime > 0f)
            {   // 맞히는 시점이 그대로인지: 첫 휘두르기의 예고 시작(치켜듦 첫 틱) → 타격까지 걸린 시간과 설정값
                float tStart = -1f; foreach (var k in ticks) if (k.stage == "치켜듦") { tStart = k.t; break; }
                var cs = CombatSettings.Current;
                Log($"예고 시작 → 타격 {(tStart >= 0f ? hitTime - tStart : -1f):0.000}초(설정 guardWindup {cs.guardWindup:0.00} · guardRecover {cs.guardRecover:0.00} · guardAttackRange {cs.guardAttackRange:0.00} · guardHitReachScale {cs.guardHitReachScale:0.00}, 첫 틱은 예고 시작 한두 프레임 뒤)");
            }
            if (hitTime > 0f) Log($"최고 속도 시각(타격 기준 ms): 몸통 {(tY - hitTime) * 1000f:0}({vY:0}도/s) → 손 {(tH - hitTime) * 1000f:0}({vH:0.0}m/s) → 봉 끝 {(tT - hitTime) * 1000f:0}({vT:0.0}m/s)");
            return badFull;
        }

        static bool exitHooked;
        public static void Begin() { Time.captureFramerate = 0; if (!exitHooked) { exitHooked = true; EditorApplication.playModeStateChanged += st => { if (st == PlayModeStateChange.ExitingPlayMode) Time.captureFramerate = 0; }; } stage = 0; rep.Clear(); target = null; gotRaise = gotStrike = gotRaiseMid = gotEnd = false; ticks.Clear(); cur = null; arm = null; lastFrame = -1; swingDone = firstDone = sawRelease = false; firstTicks = 0; hitTime = -1f; Hook(true); worstPen = 0f; worstFace = 9f; hitGap = 9f; hitTilt = 0f; hitHead = 180f; armStretch = 0f; Directory.CreateDirectory(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "swing")); }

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
                Time.captureFramerate = 60; // 편집기가 느려도 게임 시간은 프레임당 1/60초씩: 속도 곡선을 촘촘히 잰다(끝나면 되돌림)
                stage = 1; t0 = EditorApplication.timeSinceStartup; return true;
            }
            // 근접전에 들어온 아무 경비나 본다(무전으로 다른 경비가 먼저 붙을 수 있다)
            GuardBatonSwing sw = null;
            foreach (var s in Object.FindObjectsByType<GuardBatonSwing>(FindObjectsSortMode.None)) if (s.Weight > 0.01f) { sw = s; break; }
            if (cur != null && gotEnd && cur.Weight <= 0.01f) swingDone = true; // 풀어 주는 동안의 관절 각까지 잰 뒤 끝낸다
            if (sw != null && cur == null) { cur = sw; arm = null; ticks.Clear(); }
            // 첫 휘두르기는 사진 없이 틱마다 관절 · 속도만 잰다(사진을 찍으면 프레임이 멈춰 속도 곡선을 못 본다). 두 번째 휘두르기에서 사진
            if (cur != null && !firstDone)
            {
                if (cur.Stage == "풀어줌") sawRelease = true;
                if (sawRelease && cur.Weight <= 0.01f) { firstDone = true; firstTicks = ticks.Count; Log($"첫 휘두르기 기록 끝({firstTicks}틱) — 두 번째 휘두르기에서 사진"); }
            }
            if (cur != null && sw != cur) sw = cur.Weight > 0.01f ? cur : null; // 처음 잡은 경비의 한 번 휘두르기만 본다
            Track(); // 그리기 직전 알림이 안 오는 경우(창 최소화)에도 틱마다 한 번은 잰다
            if (sw != null)
            {
                var g = sw.GetComponent<GuardAI>();
                if (firstDone && !gotRaiseMid && sw.Stage == "치켜듦" && sw.RaiseK > 0.4f && sw.RaiseK < 0.7f) { gotRaiseMid = true; Snap(g, "1_raise_mid.png"); Log($"{g.name} 치켜드는 중 사진(진행 {sw.RaiseK:0.00})"); }
                if (firstDone && !gotRaise && sw.Stage == "치켜듦" && sw.RaiseK > 0.99f) { gotRaise = true; Snap(g, "2_raised.png"); HandSnap(g, "2_raised.png"); Log($"{g.name} 치켜든 사진, 얼굴과 손 최소 거리 {sw.MinFaceDist * 100f:0}cm, 관절 {Now()}"); }
                // 타격 순간(예고 끝 = 피해가 들어가는 프레임) 사진
                var gc = sw.GetComponent<GuardCombat>();
                if (firstDone && !gotStrike && gc != null && gc.RecoverLeft >= 0f && sw.Stage == "내려침")
                {
                    gotStrike = true; Log($"타격 순간 관절 {Now()}(휘두르기 코드가 프레임 끝에 잰 값 {sw.LastAngles}), 봉 축(손 기준: 손가락 쪽 · 엄지 쪽 · 손바닥 쪽) {(arm != null ? arm.InHandAxes(g.GetComponent<GuardGear>().baton.transform.TransformDirection(Vector3.back)).ToString("0.00") : "-")}, 봉 끝 방향 못 맞춘 최대 {sw.MaxAimMiss:0}도"); Snap(g, "3_strike.png"); HandSnap(g, "3_strike.png");
                    var pc = PlayerCombat.Instance;
                    hitGap = sw.Gap; hitTilt = sw.HitTilt; hitHead = sw.HeadAim; Log($"{g.name} 타격 순간 사진(내려치기 진행 {sw.SwingK:0.00}), 봉과 몸(뼈 캡슐) 간격 {sw.Gap * 100f:0.0}cm, 봉 기울기 수평 아래 {sw.HitTilt:0}도, 머리-상대 각도 {sw.HeadAim:0}도(기준 {sw.HeadRef}, 서 있을 때 기준-몸 정면 {sw.HeadRestCheck:0}도), 상체 숙임 {sw.Lean:0}도, 파고듦 {sw.Lunge * 100f:0}cm, 주인공과 거리 {(pc != null ? Vector3.Distance(g.transform.position, pc.transform.position) : -1f):0.00}m, 봉 침범 최대 {sw.MaxPenetration * 100f:0.0}cm, 손목 보정 {sw.WristFixes}프레임");
                }
                if (sw.Stage == "풀어줌") { worstPen = Mathf.Max(worstPen, sw.MaxPenetration); worstFace = Mathf.Min(worstFace, sw.MinFaceDist); }
                if (gotStrike && !gotEnd && sw.Stage == "풀어줌") { gotEnd = true; armStretch = Mathf.Max(armStretch, sw.MaxArmStretch); Snap(g, "4_follow.png"); Log($"{g.name} 끝 자세 사진, 관절 {Now()}, 팔 펴짐 최대 {sw.MaxArmStretch * 100f:0}%, 이번 휘두르기 봉 침범 최대 {sw.MaxPenetration * 100f:0.0}cm, 손 물림 {sw.WristFixes}프레임, 손목 각 최대 벗어남 {sw.MaxWristDev:0}도, 얼굴 최소 {sw.MinFaceDist * 100f:0}cm"); }
            }
            if ((gotRaise && gotStrike && gotEnd && swingDone) || t > 60 || GameManager.IsOver)
            {
                Hook(false); Time.captureFramerate = 0;
                int jointBad = JointReport();
                // 판정(2026-12-18 검토 반영): 사진 4장 + 봉이 몸에 2cm 넘게 안 들어감 + 치켜들 때 손이 얼굴 앞 점에서 15cm 넘게 떨어짐
                string why = !(gotRaise && gotStrike && gotEnd) ? $"사진 못 찍음(치켜듦 {gotRaise} 타격 {gotStrike} 끝 {gotEnd})" : worstPen > 0.02f ? $"봉이 몸에 {worstPen * 100f:0.0}cm 들어감" : worstFace < 0.15f ? $"치켜들 때 손이 얼굴에 {worstFace * 100f:0}cm까지 닿음" : hitGap > 0.03f ? $"타격 순간 봉이 몸에 {hitGap * 100f:0}cm 모자람"
                    : hitTilt > 65f ? $"타격 순간 봉이 거의 세로({hitTilt:0}도) — 내려치는 면이 없음"
                    : armStretch > 0.96f ? $"팔이 일자로 펴짐({armStretch * 100f:0}%)"
                    : hitHead > 35f ? $"타격 순간 머리가 상대를 안 봄({hitHead:0}도)"
                    : jointBad != 0 ? (jointBad < 0 ? "관절 각을 못 잼" : $"관절 한계 위반 {jointBad}틱(손목 세 축 · 팔꿈치)") : "";
                Log(why == "" ? $"통과: 치켜듦 · 타격 · 끝 자세 찍음, 타격 순간 간격 {hitGap * 100f:0.0}cm, 봉 기울기 {hitTilt:0}도, 팔 펴짐 최대 {armStretch * 100f:0}%, 머리-상대 {hitHead:0}도, 봉 침범 최대 {worstPen * 100f:0.0}cm, 얼굴과 손 최소 {worstFace * 100f:0}cm" : "실패: " + why);
                return false;
            }
            return true;
        }
    }
}

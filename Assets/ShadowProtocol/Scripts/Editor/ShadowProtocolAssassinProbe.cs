using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 암살 시험(플레이 모드): 에디터를 멈춘 채 프레임을 직접 진행한다(창 포커스와 무관).
    /// 지상: 경비 등 뒤 1.3m에 플레이어를 놓고 TryTakedown. 공중: 플레이어를 playerPos(높은 곳)에, 경비를 guardPos로 옮긴 뒤 TryTakedown.
    /// 프레임마다 플레이어 위치·애니메이터 상태·경비 쓰러짐을 기록하고, PauseAtFrame에서 멈춘다(스크린샷용, Resume()으로 계속).
    /// </summary>
    public static class ShadowProtocolAssassinProbe
    {
        public static bool Running { get; private set; }
        public static string Report { get; private set; } = "";
        public static int PauseAtFrame = -1;
        public static int Frame { get; private set; }

        static bool air, started, holding;
        static string guardName;
        static Vector3 playerPos, guardPos;
        static int endFrame;
        static StringBuilder log;
        static PlayerController player;
        static PlayerTools tools;
        static GuardAI guard;

        public static void Ground(string guard = "Guard_Yard") { drag = false; behind = 1.3f; Begin(false, guard, Vector3.zero, Vector3.zero); }
        /// <summary>2026-12-13: 판정을 2.4m로 넓힌 뒤 — 등 뒤 2.2m에서 E(먼저 달려 붙고 찌름)</summary>
        public static void GroundFar(string guard) { drag = false; behind = 2.2f; Begin(false, guard, Vector3.zero, Vector3.zero); }
        static float behind = 1.3f;
        /// <summary>지상 암살 뒤 기절체 끌기(2026-12-08): 쓰러지면 잡고 뒷걸음 90프레임·돌며 70° 끌고 내려놓음. 두 손 가운데 ↔ 경비 목 거리를 기록</summary>
        public static void GroundDrag(string guard) { drag = true; behind = 1.3f; Begin(false, guard, Vector3.zero, Vector3.zero); }
        static bool IsCaptainModel(GuardAI g) { var a = g.GetComponentInChildren<Animator>(); return a != null && a.avatar != null && a.avatar.name.Contains("supervisor"); } // 몸집이 다른 모델에서도 끄는 손이 맞는지(2026-12-22)
        static bool drag; static int dragFrame; static Vector3 dragDir; static float dragTurn = 70f;
        // 2026-12-13 하회탈 주인공: 손에 칼이 나온 순간(칼집 손잡이가 숨는지)과 끝난 뒤 선 모습을 사진으로(지상 암살만)
        static bool stabShot, afterShot;
        public static void Air(string guard, Vector3 playerAt, Vector3 guardAt) => Begin(true, guard, playerAt, guardAt);
        public static void Resume() { holding = false; PauseAtFrame = -1; }

        static void Begin(bool isAir, string g, Vector3 p, Vector3 gp)
        {
            air = isAir; guardName = g; playerPos = p; guardPos = gp;
            if (g == "반장") GuardAI.IgnorePlayer = true; // 끄는 손만 보는 시험이라 들키지 않게(Stop에서 되돌린다)
            Frame = 0; started = false; holding = false; endFrame = -1; dragFrame = -1; stabShot = afterShot = false;
            log = new StringBuilder();
            shotBlood = shotFall = false; impactReal = -1; reactLogged = false; bloodGapMin = float.PositiveInfinity; bloodGapWho = "-"; bloodStartLogged = false; lastAlign = "로그 없음";
            Running = true;
            if (isAir) { ShadowProtocolCombatShots.Begin("air"); airShots = true; } // 2026-12-21: 공중 암살도 게임 화면 · 옆 사진을 남긴다(Captures/combat_shots/air/)
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
        }

        static bool airShots;
        static void Stop()
        {
            if (guardName == "반장") GuardAI.IgnorePlayer = false;
            if (airShots) { airShots = false; ShadowProtocolCombatShots.End(); }
            Running = false;
            EditorApplication.update -= Tick;
            Report = log.ToString();
        }

        static void Tick()
        {
            if (!Running) { EditorApplication.update -= Tick; return; }
            if (!EditorApplication.isPlaying) { Stop(); return; }
            if (holding) return;
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            for (int i = 0; i < 4 && Running; i++)
            {
                Step();
                EditorApplication.Step();
                Frame++;
                if (Frame == PauseAtFrame) { holding = true; Report = log.ToString(); return; }
            }
        }

        static void Step()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (player == null) { player = Object.FindAnyObjectByType<PlayerController>(); if (player != null) tools = player.GetComponent<PlayerTools>(); }
            if (player == null) return;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return; }
            player.UseVirtualInput = true;
            if (tools == null || !tools.InTakedown) player.VirtualMove = Vector2.zero; // 달려 붙는 동안은 PlayerTools가 입력을 맡는다
            if (tools == null || !tools.InTakedown) player.VirtualCrouch = !air && tools != null && !tools.InTakedown && endFrame != -1; // 실제처럼 웅크려 다가감(서 있으면 1.6m 안에서 들킴)
            if (!started)
            {
                foreach (var g in GuardAI.All) if (g.name == guardName || (guardName == "반장" && IsCaptainModel(g))) guard = g;
                if (guard == null) { log.AppendLine("경비 없음: " + guardName); Stop(); return; }
                var cc = player.GetComponent<CharacterController>();
                cc.enabled = false;
                if (air)
                {
                    var ag = guard.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    if (ag != null && ag.enabled) ag.Warp(guardPos); else guard.transform.position = guardPos;
                    player.transform.position = playerPos;
                    Vector3 f = guardPos - playerPos; f.y = 0f;
                    player.transform.rotation = Quaternion.LookRotation(f.normalized);
                }
                else
                {
                    player.transform.position = guard.transform.position - guard.transform.forward * behind;
                    player.transform.rotation = Quaternion.LookRotation(guard.transform.forward);
                }
                cc.enabled = true;
                if (!air) cc.Move(Vector3.down * 0.3f); // 경비 루트 높이(길찾기 높이, 바닥보다 4cm 위)로 옮기면 떠 있다가 암살이 끝날 때 뚝 떨어져 다리가 튀었다(끌기 9차 F184) → 바닥에 붙인다
                player.ResetMotion();
                Physics.SyncTransforms();
                // 경비가 한 프레임 움직인 뒤 판정
                started = true;
                endFrame = -30; // 경비 시야가 새 위치로 갱신되도록 잠시 대기
                return;
            }
            if (air && endFrame <= -2) { var ag2 = guard.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag2 != null && ag2.enabled) ag2.Warp(guardPos); }
            if (endFrame == -4 && !air && behind > 2f) // 2026-12-13: 등 뒤 2.2m에서 경비 머리 위 [E] 표시 사진
            {
                var cc3 = player.GetComponent<CharacterController>();
                cc3.enabled = false;
                player.transform.position = guard.transform.position - guard.transform.forward * behind;
                player.transform.rotation = Quaternion.LookRotation(guard.transform.forward);
                cc3.enabled = true; cc3.Move(Vector3.down * 0.3f); Physics.SyncTransforms();
            }
            if (endFrame == -3 && !air && behind > 2f)
                log.AppendLine($"[E] 표시 사진(대상={(tools.TakedownTarget != null ? tools.TakedownTarget.name : "없음")}): " + ShadowProtocolPoseShot.Take("takedown_mark", 3.2f, 800, 1.3f).Replace("\n", " "));
            if (endFrame < -2) { endFrame++; return; }
            if (endFrame == -2)
            {
                if (!air)
                {
                    var cc2 = player.GetComponent<CharacterController>();
                    cc2.enabled = false;
                    player.transform.position = guard.transform.position - guard.transform.forward * behind;
                    player.transform.rotation = Quaternion.LookRotation(guard.transform.forward);
                    cc2.enabled = true; cc2.Move(Vector3.down * 0.3f); Physics.SyncTransforms();
                }
                Vector3 dd = player.transform.position - guard.transform.position;
                log.AppendLine($"경비 상태={guard.State} 봄={guard.CanSeePlayer} 각도={Vector3.Angle(guard.transform.forward, new Vector3(dd.x, 0, dd.z)):0} 높이차={dd.y:0.00}");
                bool ok = tools.TryTakedown();
                log.AppendLine($"F{Frame} 시작 air={air} ok={ok} 지상대상={(tools.TakedownTarget != null)} 공중대상={(tools.AirTarget != null)} 플레이어={player.transform.position} 경비={guard.transform.position}");
                if (!ok) { Stop(); return; }
                endFrame = -1;
                return;
            }
            var a = player.GetComponentInChildren<Animator>();
            var st = a.GetCurrentAnimatorStateInfo(0);
            string name = st.IsName("AssassinGround") ? "Ground" : st.IsName("AssassinAir") ? "Air" : st.IsName("Locomotion") ? "Loco" : "?";
            if (Frame % 3 == 0 || !tools.InTakedown)
                log.AppendLine($"F{Frame} t={Time.time:0.00} {name} n={st.normalizedTime:0.00} pos={player.transform.position.x:0.00},{player.transform.position.y:0.00},{player.transform.position.z:0.00} 경비쓰러짐={guard.ShowDown} 거리={Vector3.Distance(player.transform.position, guard.transform.position):0.00} inTD={tools.InTakedown}");
            if (!air && !drag) GrabStep();
            if (!air && !stabShot && name == "Ground")
            {
                var knife = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name.StartsWith("ghost7_prop_knife"));
                if (knife != null && knife.gameObject.activeInHierarchy)
                {
                    stabShot = true;
                    var hilt = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name.StartsWith("ghost7_sheathHilt"));
                    log.AppendLine($"F{Frame} 칼 나옴 n={st.normalizedTime:0.00} 칼집 손잡이 보임={(hilt != null && hilt.gameObject.activeInHierarchy)} 사진: Captures/{(guardName == "반장" ? "captain_" : "")}stab_moment_(front|side|back).png");
                    { var pp = player.GetComponentInChildren<CharacterProceduralPose>(); var pa0 = player.GetComponentInChildren<Animator>(); if (pp != null && pa0 != null) log.AppendLine($"F{Frame} 칼 나옴 팔(뼈 기준, 소매 천 아님): {StabArmsInfo(pp, pa0)}"); }
                    MomentShots();
                }
            }
            if (!air && !drag && !afterShot && !tools.InTakedown && guard.FallShown && endFrame > 0 && Frame == endFrame - 2)
            {
                afterShot = true;
                // 2026-12-21 판단 보류 확인: 무릎 꿇은 주인공이 쓰러진 경비 몸을 뚫는지 재고, 위 · 네 옆에서 찍는다
                ShadowProtocolHoldProbe.Log(ShadowProtocolHoldProbe.Overlap("암살 뒤(behind " + behind + ")", player.transform, guard.transform));
                ShadowProtocolHoldProbe.Log(ShadowProtocolHoldProbe.Overlap("암살 뒤 반대로(behind " + behind + ")", guard.transform, player.transform));
                ShadowProtocolHoldProbe.Log("암살 뒤 사진: " + ShadowProtocolHoldProbe.Shots("stab_b" + behind, (player.transform.position + guard.transform.position) * 0.5f + Vector3.up * 0.3f));
                var hilt = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name.StartsWith("ghost7_sheathHilt"));
                log.AppendLine($"F{Frame} 암살 뒤 칼집 손잡이 보임={(hilt != null && hilt.gameObject.activeInHierarchy)} 사진: " + ShadowProtocolPoseShot.Take("after_stab", 2.6f, 900, 1.15f).Replace("\n", " "));
            }
            if (!tools.InTakedown && drag) { DragStep(); return; }
            if (!tools.InTakedown)
            {
                if (endFrame < 0) endFrame = Frame + 20;
                if (Frame >= endFrame) Stop();
            }
        }

        static void DragStep()
        {
            player.VirtualCrouch = false;
            if (dragFrame < 0)
            {
                if (!guard.Settled && Frame < 1500) return; // 끌기는 다 쓰러진 뒤(Settled)부터 된다 — ShowDown에 눌러 ok=False였다(2026-12-18)
                bool ok = tools.ToggleDrag();
                Vector3 a = player.transform.position - guard.transform.position; a.y = 0f;
                dragDir = a.sqrMagnitude > 1e-4f ? a.normalized : -player.transform.forward;
                log.AppendLine($"F{Frame} 끌기 시작 ok={ok} 거리={Vector3.Distance(player.transform.position, guard.transform.position):0.00}");
                dragFrame = 0;
                return;
            }
            dragFrame++;
            player.VirtualMoveIsWorld = true;
            if (dragFrame == 40) dragDir = -Flat(player.transform.forward).normalized; // 몸을 다 마주 본 뒤 똑바로 뒷걸음. 경비 루트 자리로 정한 방향은 46~110° 옆걸음이었다(2026-12-22)
            // 5차: 반장 방에선 오른쪽(+70°)으로 돌자 벽에 막혀 끌기147부터 멈췄다(몸 이동 176cm, 진압 경비 260cm) → 돌기 직전 두 쪽의 빈 거리를 재어
            // 오른쪽이 남은 길(약 1.6m)만큼 비어 있으면 그대로, 아니면 더 빈 쪽으로 돈다. 두 경비가 같은 거리를 끌어야 미끄러짐을 견줄 수 있다
            if (dragFrame == 110)
            {
                float right = DragFree(Quaternion.AngleAxis(70f, Vector3.up) * dragDir), left = DragFree(Quaternion.AngleAxis(-70f, Vector3.up) * dragDir), straight = DragFree(dragDir);
                dragTurn = right >= 1.8f || right >= left ? 70f : -70f;
                if (Mathf.Max(right, left) < 1.5f && straight > Mathf.Max(right, left)) dragTurn = 0f; // 두 옆이 다 막혔으면 곧장
                log.AppendLine($"F{Frame} 끌기110 빈 거리 오른쪽 {right:0.0}m · 왼쪽 {left:0.0}m · 곧장 {straight:0.0}m → {(dragTurn > 0f ? "오른쪽으로 70°" : dragTurn < 0f ? "왼쪽으로 70°" : "돌지 않음")}");
            }
            Vector3 d = dragFrame < 110 ? dragDir : Quaternion.AngleAxis(Mathf.Min(1f, (dragFrame - 110) / 40f) * dragTurn, Vector3.up) * dragDir;
            player.VirtualMove = dragFrame > 40 && dragFrame < 190 ? new Vector2(d.x, d.z) : Vector2.zero;
            FootSlip();
            if (dragFrame % 6 == 0 && dragFrame > 20)
            {   // 4차: 쥔 손 숫자(경비 손목 마디 ↔ 주인공 손바닥) · 주인공 상체 각(골반→목, 세로 0°, + = 경비 쪽으로 숙임)
                var grip6 = player.GetComponent<DragGrip>(); var pa6 = player.GetComponentInChildren<Animator>();
                Vector3 tor = pa6.GetBoneTransform(HumanBodyBones.Neck).position - pa6.GetBoneTransform(HumanBodyBones.Hips).position;
                float lean = Mathf.Atan2(Vector3.Dot(tor, Flat(player.transform.forward).normalized), tor.y) * Mathf.Rad2Deg;
                log.AppendLine($"F{Frame} 끌기{dragFrame} 상체 {lean:0}° · 쥔 손 {(grip6 != null ? grip6.Measure() : "없음")}");
            }
            if (dragFrame % 6 == 0)
            {
                var pa = player.GetComponentInChildren<Animator>(); var ga = guard.GetComponentInChildren<Animator>();
                Transform lh = pa.GetBoneTransform(HumanBodyBones.LeftHand), rh = pa.GetBoneTransform(HumanBodyBones.RightHand), nk = ga.GetBoneTransform(HumanBodyBones.Neck), hp = ga.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 mid = (lh.position + rh.position) * 0.5f;
                Vector3 pv = player.PlanarVelocity;
                log.AppendLine($"F{Frame} 끌기{dragFrame} 손가운데↔경비목 {Vector3.Distance(mid, nk.position) * 100:0}cm 손높이 {mid.y - player.transform.position.y:0.00} 목높이 {nk.position.y - player.transform.position.y:0.00} 골반높이 {hp.position.y - player.transform.position.y:0.00} 플레이어↔골반 {Vector3.Distance(Flat(player.transform.position), Flat(hp.position)):0.00} 속도 {pv.magnitude:0.00} 뒷걸음 {(Vector3.Dot(pv, player.transform.forward) < 0f)} 정면↔진행 {(pv.sqrMagnitude > 1e-4f ? Vector3.Angle(Flat(player.transform.forward), pv) : 0f):0}° 정면↔골반 {Vector3.Angle(Flat(player.transform.forward), Flat(hp.position - player.transform.position)):0}°");
            }
            if (dragFrame == 90 || dragFrame == 200)
            {   // 2026-12-22: 손이 무엇을 쥐었는지 보는 사진(움직일 때 · 멈췄을 때) + 게임 화면
                var pa = player.GetComponentInChildren<Animator>(); Vector3 a = pa.GetBoneTransform(HumanBodyBones.LeftHand).position, b = pa.GetBoneTransform(HumanBodyBones.RightHand).position, m = (a + b) * 0.5f, f = player.transform.forward, r = player.transform.right;
                string pre = (guardName == "반장" ? "captain_" : "") + (dragFrame == 90 ? "drag_move" : "drag_stop");
                FadeOff(pre); // 11차: 게임 카메라가 흐리게 만든 물건(뒤 선반 등)을 이 사진들 찍는 동안만 불투명으로
                Vector3 u = Vector3.up;
                ShadowProtocolHumanProbe.HandShot(pre + "_front", m + f * 0.75f + r * 0.12f + u * 0.5f, m, 42f); ShadowProtocolHumanProbe.HandShot(pre + "_handR", b + r * 0.40f + f * 0.16f + u * 0.14f, b + f * 0.05f, 36f);
                ShadowProtocolHumanProbe.HandShot(pre + "_handL", a - r * 0.40f + f * 0.16f + u * 0.14f, a + f * 0.05f, 36f); SideShot(pre + "_side", m + f * 0.45f, r, u);
                // 3차: inR · inL은 너무 가까워 장갑만 보였다 → 경비 팔이 들어오는 앞쪽에서 조금 물러나 경비 손목과 주인공 손이 함께 들어오게(벽에 막히면 당긴다)
                WristShot(pre + "_wristR", b, f, r, u, 1f); WristShot(pre + "_wristL", a, f, r, u, -1f);
                // 4차: 손가락이 경비 손목 밑을 돌아 나왔는지 — 손목 아래 · 앞에서 올려다본다
                ShadowProtocolHumanProbe.HandShot(pre + "_underR", b + f * 0.22f + r * 0.10f - u * 0.30f, b + f * 0.05f, 50f); ShadowProtocolHumanProbe.HandShot(pre + "_underL", a + f * 0.22f - r * 0.10f - u * 0.30f, a + f * 0.05f, 50f);                ShadowProtocolHumanProbe.HandShot(pre + "_inR", b - r * 0.13f + f * 0.34f - u * 0.02f, b + f * 0.03f, 40f); ShadowProtocolHumanProbe.HandShot(pre + "_inL", a + r * 0.13f + f * 0.34f - u * 0.02f, a + f * 0.03f, 40f); // 손가락이 손목 안쪽을 감았는지
                FadeRestore();
                var grip = player.GetComponent<DragGrip>(); log.AppendLine($"F{Frame} 끌기 손 사진 Captures/hands/{pre}_*.jpg · {(grip != null ? grip.Info : "움켜쥐기 없음")} · {ShadowProtocolHumanProbe.ArmGirth(player.transform)}");
            }
            if (dragFrame == 210) { tools.ToggleDrag(); log.AppendLine($"F{Frame} 내려놓음"); }
            if (dragFrame >= 240) Stop();
        }

        /// <summary>주인공 허리 높이에서 dir 쪽으로 벽 · 물건까지의 거리(m, 3m까지 · 두 사람 몸은 뺀다). 몸 폭만큼 양옆 두 줄도 잰다</summary>
        static float DragFree(Vector3 dir)
        {
            dir.y = 0f; dir.Normalize(); Vector3 side = Vector3.Cross(Vector3.up, dir) * 0.3f; float best = 3f;
            foreach (Vector3 o in new[] { Vector3.zero, side, -side })
                foreach (var h in Physics.RaycastAll(player.transform.position + Vector3.up * 0.5f + o, dir, 3f, ~0, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(player.transform) && !h.collider.transform.IsChildOf(guard.transform)) best = Mathf.Min(best, h.distance);
            return best;
        }

        // 11차(2026-12-22): runs/184435 drag_stop_side에서 뒤 선반이 게임 카메라 가림 흐리기(CameraFadeable)로 반투명하게 찍혔다.
        // 끌기 사진 찍는 동안만 흐린 물건을 불투명으로 돌리고(알파 · 목표를 1로 두고 그 자리에서 한 번 갱신), 찍은 뒤 원래 알파로 되돌린다. CameraFadeable 자체 동작은 그대로
        static readonly System.Collections.Generic.List<(CameraFadeable f, float a)> fadeSaved = new System.Collections.Generic.List<(CameraFadeable, float)>();
        static readonly System.Reflection.FieldInfo fadeAlphaF = typeof(CameraFadeable).GetField("alpha", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance),
            fadeTargetF = typeof(CameraFadeable).GetField("target", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        static readonly System.Reflection.MethodInfo fadeLateM = typeof(CameraFadeable).GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        static void FadeOff(string shot)
        {
            fadeSaved.Clear(); var sb = new StringBuilder();
            foreach (var f in CameraFadeable.All) if (f != null && f.Alpha < 0.995f) { fadeSaved.Add((f, f.Alpha)); sb.Append(sb.Length > 0 ? ", " : "").Append($"{f.name} {f.Alpha:0.00}"); }
            Vector3 cp = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            log.AppendLine($"F{Frame} 사진 반투명: {shot} 게임카메라 ({cp.x:0.00},{cp.y:0.00},{cp.z:0.00}) · 반투명 {fadeSaved.Count}개 [{sb}]");
            if (fadeAlphaF == null || fadeTargetF == null || fadeLateM == null) { if (fadeSaved.Count > 0) log.AppendLine($"F{Frame} 사진 반투명 끄기 못 함(CameraFadeable 필드 없음)"); return; }
            foreach (var (f, _) in fadeSaved) { fadeAlphaF.SetValue(f, 1f); fadeTargetF.SetValue(f, 1f); fadeLateM.Invoke(f, null); }
        }
        static void FadeRestore()
        {
            if (fadeAlphaF != null && fadeTargetF != null && fadeLateM != null)
                foreach (var (f, a) in fadeSaved) if (f != null) { fadeAlphaF.SetValue(f, a); fadeTargetF.SetValue(f, a); fadeLateM.Invoke(f, null); }
            fadeSaved.Clear();
        }

        static void WristShot(string name, Vector3 hand, Vector3 f, Vector3 r, Vector3 u, float side)
        {
            Vector3 look = hand + f * 0.06f - u * 0.02f, from = look + f * 0.48f + r * (0.26f * side) + u * 0.06f;
            float blocked = BlockAt(look, from);
            if (blocked >= 0f) from = look + (from - look).normalized * Mathf.Max(0.14f, blocked - 0.05f);
            ShadowProtocolHumanProbe.HandShot(name, from, look, Mathf.Clamp(2f * Mathf.Atan(0.2f / Vector3.Distance(from, look)) * Mathf.Rad2Deg, 40f, 90f));
        }

        /// <summary>두 사람 전체 옆모습: 벽에 덜 막힌 쪽에서, 벽 앞까지만 물러나 그만큼 넓게 찍는다(반장 방은 한쪽이 벽이라 벽만 찍혔다)</summary>
        static void SideShot(string name, Vector3 at, Vector3 r, Vector3 u)
        {
            // 4차: 좁은 복도에서 0.6m 앞 · 화각 95°로 찍혀 몸이 숙여 보였다(반장) → 옆 · 비스듬한 뒤 여섯 방향 중 가장 멀리 물러날 수 있는 곳에서,
            // 카메라를 겨누는 점과 같은 높이에 두어 수평으로 찍는다(세로선이 기울지 않게)
            Vector3 f = Vector3.Cross(r, u), eye = at + u * 0.35f; float best = -1f; Vector3 bestDir = r;
            foreach (float deg in new[] { 0f, 30f, -30f, 180f, 150f, 210f })
            {
                Vector3 dir = Quaternion.AngleAxis(deg, u) * r; if (Vector3.Dot(dir, f) > 0.6f) continue;
                float d = 3.2f;
                foreach (var h in Physics.RaycastAll(eye, dir, 3.4f, ~0, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(player.transform) && !h.collider.transform.IsChildOf(guard.transform)) d = Mathf.Min(d, h.distance - 0.2f);
                if (d > best + 0.25f) { best = d; bestDir = dir; }
            }
            float dist = Mathf.Max(0.8f, best);
            ShadowProtocolHumanProbe.HandShot(name, eye + bestDir * dist, eye, Mathf.Clamp(2f * Mathf.Atan(1.1f / dist) * Mathf.Rad2Deg, 40f, 90f));
        }

        /// <summary>발 미끄러짐: 발끝이 바닥에 닿아 있는 동안(발 아래 바닥에서 2cm 안, 연속 3프레임 — 사람처럼 조작 시험과 같은 기준) 발끝이 수평으로 움직인 거리</summary>
        static readonly Vector3[] slipPos = new Vector3[2]; static readonly int[] slipOn = new int[2]; static float slipMax, slipSum, slipPath; static int slipN, slipBad;
        // 측정 기준 2(2026-12-22 끌기 10a): 「닿음」은 몸 높이가 아니라 그 발끝이 디뎌 쉬는 높이(restY, 몸 높이 기준 m) + 2cm 아래. 기준 1(몸 높이 + 2cm)은 디딘 발끝이 −4.0cm에 쉬어
        // 쉬는 높이 + 6cm 아래를 모두 닿음으로 셌다(8차 기록 「멈춘 뒤 발」). 쉬는 높이는 발끝이 수평 · 높이 모두 1mm 안으로 3프레임 머문 곳에서 다시 잰다
        static readonly float[] restY = new float[2]; static readonly int[] stillN = new int[2]; static float swingTopMove, swingTopStop;
        // 11차: 착지 직전 — 옮겨 딛는 발의 프레임마다(발끝 자리, 쉬는 높이 위 높이)를 모았다가, 그 발이 다시 디디면(3프레임 머묾) 디딘 자리까지 수평 3cm 안 프레임들의 최대 높이
        static readonly System.Collections.Generic.List<Vector4>[] swingBuf = { new System.Collections.Generic.List<Vector4>(), new System.Collections.Generic.List<Vector4>() }; static float landTop; static int landN;
        // 12차: 착지 직전 상세 — 버퍼 프레임마다 끌기 번호 · 수평 속도(m/s)를 같이 두고, 3cm 안 프레임 중 높은 5개를 적는다(드는 순간까지 세는지 가린다)
        static readonly System.Collections.Generic.List<Vector2>[] swingInfo = { new System.Collections.Generic.List<Vector2>(), new System.Collections.Generic.List<Vector2>() };
        static readonly System.Collections.Generic.List<(float up, string row)> landRows = new System.Collections.Generic.List<(float, string)>(); static float landFallTop;
        static void FootSlip()
        {
            var pa = player.GetComponentInChildren<Animator>(); float floor = player.transform.position.y;
            if (dragFrame == 1)
            {
                slipMax = slipSum = slipPath = 0f; slipN = slipBad = 0; slipOn[0] = slipOn[1] = 0; stillN[0] = stillN[1] = 0; swingTopMove = swingTopStop = 0f;
                swingBuf[0].Clear(); swingBuf[1].Clear(); landTop = 0f; landN = 0; swingInfo[0].Clear(); swingInfo[1].Clear(); landRows.Clear(); landFallTop = 0f;
                CharacterProceduralPose.DiagArcMove = CharacterProceduralPose.DiagArcStop = CharacterProceduralPose.DiagToeCond = CharacterProceduralPose.DiagToeNeed = 0;
                float r0 = float.MaxValue;
                for (int k = 0; k < 2; k++) { var tk = pa.GetBoneTransform(k == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes); if (tk != null) r0 = Mathf.Min(r0, tk.position.y - floor); }
                restY[0] = restY[1] = r0 == float.MaxValue ? 0f : r0; // 처음엔 두 발끝 중 낮은 쪽
            }
            string stopRow = ""; // 8차: 몸이 멈춘 뒤(끌기190~199) 매 프레임 두 발끝 높이 · 수평 이동 · 발 고정 상태
            slipPath += player.PlanarVelocity.magnitude * Time.deltaTime;
            for (int i = 0; i < 2; i++)
            {
                var toe = pa.GetBoneTransform(i == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes); if (toe == null) continue;
                Vector3 p = toe.position;
                if (dragFrame > 1)
                {
                    float mv = Flat(p - slipPos[i]).magnitude;
                    stillN[i] = mv < 0.001f && Mathf.Abs(p.y - slipPos[i].y) < 0.001f ? stillN[i] + 1 : 0;
                    if (stillN[i] >= 3) restY[i] = p.y - floor;
                    if (dragFrame > 45 && dragFrame < 210)
                    {
                        if (stillN[i] >= 3)
                        {
                            if (swingBuf[i].Count > 0)
                            {
                                bool moved = false;
                                foreach (var q in swingBuf[i]) if (Flat((Vector3)q - p).magnitude > 0.03f) { moved = true; break; }
                                if (moved)
                                    for (int k = 0; k < swingBuf[i].Count; k++)
                                    {
                                        var q = swingBuf[i][k]; float rem = Flat((Vector3)q - p).magnitude; if (rem >= 0.03f) continue;
                                        landTop = Mathf.Max(landTop, q.w); landN++;
                                        bool rising = k > 0 && q.w > swingBuf[i][k - 1].w + 0.001f;
                                        if (!rising) landFallTop = Mathf.Max(landFallTop, q.w);
                                        landRows.Add((q.w, $"끌기{(int)swingInfo[i][k].x} 발 {(i == 0 ? "L" : "R")} 높이−쉬는 높이 {q.w * 100f:0.0}cm 남은 수평 {rem * 100f:0.0}cm 수평 속도 {swingInfo[i][k].y:0.00}m/s 단계({(rising ? "드는 중" : "내리는 중")}) · 버퍼 {k + 1}/{swingBuf[i].Count}"));
                                    }
                                swingBuf[i].Clear(); swingInfo[i].Clear();
                            }
                        }
                        else { Vector4 q = p; q.w = p.y - floor - restY[i]; swingBuf[i].Add(q); swingInfo[i].Add(new Vector2(dragFrame, mv / Mathf.Max(1e-4f, Time.deltaTime))); }
                    }
                    // 옮겨 딛는 발(이 프레임 수평 0.5cm 넘게 움직임)의 쉬는 높이 위 최고 높이
                    if (mv > 0.005f && dragFrame > 45 && dragFrame < 210)
                    {
                        float up = p.y - floor - restY[i];
                        if (dragFrame < 190) swingTopMove = Mathf.Max(swingTopMove, up); else swingTopStop = Mathf.Max(swingTopStop, up);
                    }
                }
                slipOn[i] = p.y - floor < restY[i] + 0.02f ? slipOn[i] + 1 : 0;
                if (slipOn[i] >= 3 && dragFrame > 45 && Time.deltaTime >= 0.01f)
                {
                    float d = Flat(p - slipPos[i]).magnitude; slipMax = Mathf.Max(slipMax, d); slipSum += d; slipN++;
                    if (d > 0.5f * Time.deltaTime)
                    {
                        slipBad++;
                        if (slipBad <= 40)
                        {   // 4차: 미끄러진 프레임 · 발 · 무릎 각 · 걷기 클립 시간(걸음 주기와 몸 속도가 맞는지)
                            Transform th = pa.GetBoneTransform(i == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg), sh = pa.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg), ft = pa.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                            log.AppendLine($"F{Frame} 끌기{dragFrame} 미끄러짐 {(i == 0 ? "왼" : "오른")}발끝 {d * 100f:0.0}cm 무릎 {Vector3.Angle(th.position - sh.position, ft.position - sh.position):0}° 몸속도 {player.PlanarVelocity.magnitude:0.00} 클립 n={pa.GetCurrentAnimatorStateInfo(0).normalizedTime:0.00} · {(player.GetComponentInChildren<CharacterProceduralPose>() is CharacterProceduralPose fp ? fp.FeetDebug : "")}");
                        }
                    }
                }
                if (dragFrame >= 190 && dragFrame < 200) stopRow += $"{(i == 0 ? "왼" : "오른")}발끝 높이 {(p.y - floor) * 100f:0.0}cm(쉬는 높이 {restY[i] * 100f:0.0}) 이동 {Flat(p - slipPos[i]).magnitude * 100f:0.0}cm · ";
                slipPos[i] = p;
            }
            if (stopRow.Length > 0) { var fp8 = player.GetComponentInChildren<CharacterProceduralPose>(); log.AppendLine($"F{Frame} 끌기{dragFrame} 멈춘 뒤 발: {stopRow}몸속도 {player.PlanarVelocity.magnitude:0.00} · {(fp8 != null ? fp8.FeetDebug : "")}"); }
            if (dragFrame == 189 || dragFrame == 209)
                log.AppendLine($"F{Frame} 끌기 발 분기 진단({(dragFrame == 189 ? "끄는 동안까지" : "멈춘 뒤까지")}, 누적 프레임·발 합): 옮겨 딛는 발(6차 호 높이 조건) 움직일 때 {CharacterProceduralPose.DiagArcMove} · 멈췄을 때 {CharacterProceduralPose.DiagArcStop}, 7차 발끝 띄우기 조건 {CharacterProceduralPose.DiagToeCond} · 그중 발끝이 낮아 띄울 필요 {CharacterProceduralPose.DiagToeNeed}");
            if (dragFrame == 189 || dragFrame == 209)
            {
                log.AppendLine($"F{Frame} 발 미끄러짐({(dragFrame == 189 ? "끄는 동안" : "멈춘 뒤")}): 바닥에 닿은 발끝 한 프레임 최대 {slipMax * 100f:0.0}cm, 합 {slipSum * 100f:0}cm / 몸 이동 {slipPath * 100f:0}cm, 닿은 발 {slipN}프레임 중 초속 0.5m 넘음 {slipBad} · 측정 기준 2(닿음 = 쉬는 높이 왼 {restY[0] * 100f:0.0} · 오른 {restY[1] * 100f:0.0}cm + 2cm 아래)");
                if (dragFrame == 209)
                {
                    log.AppendLine($"F{Frame} 착지 직전 발끝 높이−쉬는 높이 최대 {landTop * 100f:0.0}cm (디딘 자리 수평 3cm 안 {landN}프레임, 끄는 중·멈춘 뒤 합침)");
                    landRows.Sort((x, y) => y.up.CompareTo(x.up));
                    for (int k = 0; k < Mathf.Min(5, landRows.Count); k++) log.AppendLine($"F{Frame} 착지 직전 상세: {landRows[k].row}");
                    log.AppendLine($"F{Frame} 참고(문지기 항목 아님): 3cm 안 내리는 중 프레임만의 최대 {landFallTop * 100f:0.0}cm");
                }
                log.AppendLine($"F{Frame} {(dragFrame == 189 ? "끄는 중" : "멈춘 뒤")} 옮겨 딛는 발 최고 높이−쉬는 높이 {(dragFrame == 189 ? swingTopMove : swingTopStop) * 100f:0.0}cm");
                slipMax = slipSum = slipPath = 0f; slipN = slipBad = 0;
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // ---------------- 2026-12-22 등 뒤 암살 손맛 확인: 붙은 거리 · 앞손 · 경비 반응을 재고, 찌르는 순간과 무너지는 중간을 가까이서 찍는다 ----------------
        static bool shotBlood, shotFall; static double impactReal = -1; static float impactHipY, impactHeadY; static bool reactLogged; static float bloodGapMin = float.PositiveInfinity; static string bloodGapWho = "-"; static bool bloodStartLogged;
        static string lastAlign = "로그 없음"; static bool alignHooked; static Vector3 prePos;
        static void AlignLog(string msg, string st, LogType t) { if (msg != null && msg.Contains("찌르기 맞춤")) { int k = msg.IndexOf("옮김"); lastAlign = k >= 0 ? msg.Substring(k) : msg; } }
        static void GrabStep()
        {
            var pose = player.GetComponent<CharacterProceduralPose>(); if (pose == null) pose = player.GetComponentInChildren<CharacterProceduralPose>();
            var ga = guard.GetComponentInChildren<Animator>(); var pa = player.GetComponentInChildren<Animator>();
            if (pose == null || ga == null || pa == null || !ga.isHuman || !pa.isHuman) return;
            Transform gh = ga.GetBoneTransform(HumanBodyBones.Hips), gHead = ga.GetBoneTransform(HumanBodyBones.Head), gSh = ga.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lh = pa.GetBoneTransform(HumanBodyBones.LeftHand), pChest = pa.GetBoneTransform(HumanBodyBones.Chest) ?? pa.GetBoneTransform(HumanBodyBones.Spine);
            float dist = Flat(player.transform.position - guard.transform.position).magnitude;
            if (tools.InTakedown && Frame % 6 == 0)
                log.AppendLine($"F{Frame} 붙기 중심거리={dist:0.00} 앞손w={pose.StabGrabWeight:0.00} 손목↔잡을자리={pose.StabGrabGap * 100:0}cm 손↔경비어깨={Vector3.Distance(lh.position, gSh.position) * 100:0}cm 경비골반y={gh.position.y - guard.transform.position.y:0.00} 머리y={gHead.position.y - guard.transform.position.y:0.00} 배율={Time.timeScale:0.00} | {StabArmsInfo(pose, pa)}");
            if (!alignHooked) { alignHooked = true; Application.logMessageReceived += AlignLog; }
            if (impactReal < 0) prePos = player.transform.position; // 9차: 찌르는 순간 직전 주인공 자리(자리 맞춤 이동을 잰다)
            if (impactReal < 0 && tools.InTakedown && Time.timeScale < 0.05f)
            {
                impactReal = Time.unscaledTimeAsDouble; impactHipY = gh.position.y; impactHeadY = gHead.position.y;
                log.AppendLine($"F{Frame} 찌르는 순간: 중심거리={dist:0.00} 앞손w={pose.StabGrabWeight:0.00} 손목↔잡을자리={pose.StabGrabGap * 100:0}cm 가슴↔경비등(가슴뼈 사이 수평)={Flat(pChest.position - (ga.GetBoneTransform(HumanBodyBones.Chest) ?? gh).position).magnitude:0.00}");
                log.AppendLine($"F{Frame} 찌르는 순간 팔: {StabArmsInfo(pose, pa)} · {MomentExtra(pa)} · 칼끝↔경비 몸 겉면 {TipToSurface()}");
                log.AppendLine($"F{Frame} {Cause("찌르는 순간", pose, pa)}");
            }
            if (impactReal >= 0 && !reactLogged && Time.unscaledTimeAsDouble - impactReal >= 0.15)
            {
                reactLogged = true;
                log.AppendLine($"F{Frame} 찌른 뒤 실제 {Time.unscaledTimeAsDouble - impactReal:0.00}초: 경비 골반 {(impactHipY - gh.position.y) * 100:0}cm 내려감, 머리 {(impactHeadY - gHead.position.y) * 100:0}cm 내려감, 배율={Time.timeScale:0.00} · (impact 사진) {MomentExtra(pa)}");
                log.AppendLine($"F{Frame} {Cause("0.15초", pose, pa)}");
                GrabShot("stab_grab_impact", gSh.position, lh.position);
            }
            // 무너지는 중간(경비 머리가 0.35m 내려왔을 때) 한 번 더
            // 찌른 뒤 실제 0.4초: 반응(등 휨 → 앞으로 꺾임, 손)과 피가 게임 화면에서 읽히는지
            if (impactReal >= 0 && !shotBlood)
            {
                float gapNow = BloodFx.MinGapToBody(pa);
                if (gapNow < bloodGapMin) { bloodGapMin = gapNow; bloodGapWho = $"{BloodFx.SegName(BloodFx.MinGapSeg)} · 방울 {GLoc(BloodFx.MinGapDrop)} · 실제 {Time.unscaledTimeAsDouble - impactReal:0.00}초"; }
                if (!bloodStartLogged && BloodFx.BurstStart(out Vector3 bAt, out Vector3 bDir))
                {
                    bloodStartLogged = true;
                    var gpb = guard.GetComponentInChildren<CharacterProceduralPose>(); Transform wbb = PF<Transform>(gpb, "woundBone");
                    log.AppendLine($"F{Frame} 피 시작점({guardName}): {GLoc(bAt)} · 상처↔피 시작점 {(wbb != null ? $"{(wbb.TransformPoint(PF<Vector3>(gpb, "woundRealLocal")) - bAt).magnitude * 100:0}cm" : "못 잼")} · 피 시작점↔경비 겉면 {GapText(bAt)} · 방향 {GLoc(guard.transform.position + bDir.normalized)} · 주인공 오른손목 {GLoc(pa.GetBoneTransform(HumanBodyBones.RightHand).position)}");
                }
            } // 2026-12-22 8차: 찌른 순간부터 0.4초까지 매 프레임
            if (impactReal >= 0 && reactLogged && !shotBlood && Time.unscaledTimeAsDouble - impactReal >= 0.4)
            {
                shotBlood = true; GrabShot("stab_grab_blood", gSh.position, lh.position);
                var gp = guard.GetComponentInChildren<CharacterProceduralPose>();
                log.AppendLine($"F{Frame} 찌른 뒤 실제 0.4초 팔: {StabArmsInfo(pose, pa)} · 경비 상처 쪽 손↔상처 목표 {(gp != null && gp.BackStabWoundHandGap >= 0f ? $"{gp.BackStabWoundHandGap * 100:0}cm" : "못 잼")} · 경비 두 손 높이(발밑) 왼 {GuardHandY(HumanBodyBones.LeftHand):0.00} 오른 {GuardHandY(HumanBodyBones.RightHand):0.00} 머리 {GuardHandY(HumanBodyBones.Head):0.00} · 주인공 몸에서 지운 피 방울 누적 {BloodFx.AvoidKilled}개 · 피 방울↔주인공 몸 최소 {(float.IsInfinity(bloodGapMin) ? "방울 없음" : $"{bloodGapMin * 100:0}cm")} · 칼끝↔경비 몸 겉면 {TipToSurface()} · {PalmToMouth(pa)}");
                log.AppendLine($"F{Frame} {Cause("0.4초", pose, pa)}");
                log.AppendLine($"F{Frame} 피 가장 가까운 곳({guardName}): {bloodGapWho}");
            }
            if (impactReal >= 0 && reactLogged && !shotFall && impactHeadY - gHead.position.y > 0.35f) { shotFall = true; GrabShot("stab_grab_fall", gSh.position, lh.position); log.AppendLine($"F{Frame} 쓰러지는 중 팔: {StabArmsInfo(pose, pa)} · (fall 사진) {MomentExtra(pa)}"); log.AppendLine($"F{Frame} {Cause("쓰러지는 중", pose, pa)}"); }
        }

        /// <summary>2026-12-22 5차: 칼 쥔 오른팔(목표와 실제 손목 거리 · IK 가중치 · 위팔 방향)과 앞손(자세를 다 넣은 뒤 실제 손목 ↔ 목표)을 한 줄로</summary>
        static string StabArmsInfo(CharacterProceduralPose pose, Animator pa)
        {
            Transform ru = pa.GetBoneTransform(HumanBodyBones.RightUpperArm), rl = pa.GetBoneTransform(HumanBodyBones.RightLowerArm), rh = pa.GetBoneTransform(HumanBodyBones.RightHand), lh = pa.GetBoneTransform(HumanBodyBones.LeftHand);
            if (ru == null || rl == null || rh == null || lh == null) return "팔 뼈 없음";
            Vector3 f = Flat(player.transform.forward); f = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            Vector3 ua = (rl.position - ru.position).normalized;
            float below = Mathf.Asin(Mathf.Clamp(-ua.y, -1f, 1f)) * Mathf.Rad2Deg; // 수평에서 아래로(도). 90 = 팔꿈치가 어깨 바로 아래
            // 옆에서 본 위팔: 0 = 아래, + = 뒤(+90 = 뒤 수평), − = 앞. 2026-12-22 7차: 예전 설명은 부호가 거꾸로였다(실행 173313 +55~58° = 사진에서 팔꿈치가 뒤)
            float backDeg = Vector3.SignedAngle(Vector3.down, Vector3.ProjectOnPlane(ua, Vector3.Cross(Vector3.up, f)), Vector3.Cross(Vector3.up, f));
            string knife = pose.StabKnifeIKWeight > 0.001f ? $"오른손↔칼 목표 {(rh.position - pose.StabKnifeHandTarget).magnitude * 100:0}cm" : "오른손↔칼 목표 (당김 꺼짐)";
            string grab = pose.StabGrabWeight > 0.001f ? $"왼손↔앞손 목표(최종) {(lh.position - pose.StabGrabTarget).magnitude * 100:0}cm 잡은곳={(pose.StabGrabSpot == 1 ? "입·턱" : pose.StabGrabSpot == 2 ? "등 위쪽" : "어깨")}" : "앞손 꺼짐";
            return $"{knife} 오른팔 IK w={pose.StabKnifeIKWeight:0.00} 오른 위팔 수평아래 {below:0}° 옆에서 본 각 {backDeg:0}°(0=아래, +=뒤, −=앞) 팔꿈치 바깥 {Vector3.Dot(rl.position - ru.position, Vector3.Cross(Vector3.up, f)) * 100:0}cm 팔꿈치-어깨 높이 {(rl.position.y - ru.position.y) * 100:0}cm 손목 앞 {Vector3.Dot(rh.position - player.transform.position, f):0.00}m 옆 {Vector3.Dot(rh.position - player.transform.position, Vector3.Cross(Vector3.up, f)):0.00}m · {grab}";
        }

        // ---------------- 2026-12-22 3차 과제: 사진이 벽 속 · 새까만 화면이 되지 않게 ----------------
        // 카메라마다 대상 → 카메라로 선을 쏴서 막히면 대상 쪽으로 당기거나(화각을 넓힌다) 반대편 · 다른 방위 · 위로 옮기고,
        // 찍은 뒤 평균 밝기와 대상 뼈(경비 머리 · 가슴 · 골반, 주인공 머리 · 가슴)가 카메라에서 보이는지를 재서 보고서에 「사진 사용 가능/불가」를 적는다.
        static bool SceneHit(Collider c) => c != null && c.GetComponentInParent<GuardAI>() == null && c.GetComponentInParent<PlayerController>() == null;
        /// <summary>대상 → 카메라 선에서 인물이 아닌 것에 처음 막히는 거리. 안 막히면 −1</summary>
        static float BlockAt(Vector3 target, Vector3 camPos)
        {
            Vector3 d = camPos - target; float len = d.magnitude;
            if (len < 0.01f) return -1f;
            float best = -1f;
            foreach (var h in Physics.RaycastAll(target, d / len, len, ~0, QueryTriggerInteraction.Ignore))
                if (SceneHit(h.collider) && (best < 0f || h.distance < best)) best = h.distance;
            return best;
        }
        static bool InSolid(Vector3 p)
        {
            foreach (var c in Physics.OverlapSphere(p, 0.1f, ~0, QueryTriggerInteraction.Ignore)) if (SceneHit(c)) return true;
            return false;
        }
        static Vector3[] ShotPoints()
        {
            var pts = new System.Collections.Generic.List<Vector3>();
            var ga = guard != null ? guard.GetComponentInChildren<Animator>() : null; var pa = player != null ? player.GetComponentInChildren<Animator>() : null;
            if (ga != null && ga.isHuman) foreach (var b in new[] { HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips }) { var t = ga.GetBoneTransform(b); if (t != null) pts.Add(t.position); }
            if (pa != null && pa.isHuman) foreach (var b in new[] { HumanBodyBones.Head, HumanBodyBones.Chest }) { var t = pa.GetBoneTransform(b); if (t != null) pts.Add(t.position); }
            if (pts.Count == 0 && guard != null) pts.Add(guard.transform.position + Vector3.up);
            return pts.ToArray();
        }
        /// <summary>
        /// path에 한 장 찍는다. fixedCam = 자리를 옮기지 않는다(게임 화면 자리). 막힌 자리는 후보(당김 → 반대편 → 옆 90° → 45° → 위)로 옮기고,
        /// 찍은 사진이 어둡거나 대상이 안 보이면 다음 후보로 다시 찍는다. 보고서에 사용 가능/불가를 적고 사용 가능 여부를 돌려준다.
        /// </summary>
        /// closeUp(2026-12-22 10차) = 얼굴 가까이: 쪽을 바꾸지 않는다. 얼굴 옆 사진이 실행마다 반대쪽 · 위에서 찍힌 까닭은, 가까이 찍는데도 가슴 · 골반 · 주인공까지 5곳 중 3곳이 화면에
        /// 보여야 「사용 가능」이라 모자라면 방위 +45° · +90° · 「위에서」 후보로 넘어갔기 때문이다 → 이 점들(머리 · 입)만 보고, 막히면 같은 쪽에서 당기기만 한다
        static bool SafeShot(string path, Vector3 pos, Vector3 look, float fov, int size, bool fixedCam, Vector3[] closeUp = null)
        {
            var cands = new System.Collections.Generic.List<(Vector3 p, float fov, string note)>();
            Vector3 off = pos - look; float d0 = off.magnitude;
            void Add(Vector3 p, string note)
            {
                float blk = BlockAt(look, p);
                float f = fov;
                if (blk >= 0f)
                {
                    float d1 = blk - 0.2f;
                    if (d1 < (closeUp != null ? 0.3f : 0.6f)) return; // 너무 가까워 쓸 수 없다
                    p = look + (p - look).normalized * d1;
                    f = Mathf.Clamp(2f * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * d0 / d1) * Mathf.Rad2Deg, fov, 80f);
                    note += " 당김 " + d1.ToString("0.0") + "m";
                }
                if (InSolid(p)) return;
                cands.Add((p, f, note));
            }
            if (fixedCam) cands.Add((pos, fov, "게임 화면 자리"));
            else if (closeUp != null) { Add(pos, "정한 쪽"); if (cands.Count == 0) cands.Add((pos, fov, "정한 쪽(막힘)")); }
            else
            {
                Add(pos, "원래 자리");
                Add(look + new Vector3(-off.x, off.y, -off.z), "반대편");
                foreach (float a in new[] { 90f, -90f, 45f, -45f, 135f, -135f }) Add(look + Quaternion.AngleAxis(a, Vector3.up) * off, "방위 " + a.ToString("+0;-0") + "°");
                Add(look + new Vector3(off.x * 0.6f, off.y + d0 * 0.6f, off.z * 0.6f), "위에서");
                if (cands.Count == 0) cands.Add((pos, fov, "원래 자리(옮길 곳 없음)"));
            }
            var go = new GameObject("ProbeShotCam");
            var cam = go.AddComponent<Camera>(); cam.nearClipPlane = 0.05f;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            Vector3[] pts = closeUp ?? ShotPoints(); Vector3 bestPos = pos;
            bool ok = false; string status = ""; float bestScore = -1f; byte[] bestBytes = null; string bestStatus = "";
            bool png = path.EndsWith(".png");
            for (int i = 0; i < cands.Count && !ok; i++)
            {
                var (p, f, note) = cands[i];
                go.transform.position = p;
                if (fixedCam && Camera.main != null) go.transform.rotation = Camera.main.transform.rotation; else go.transform.LookAt(look);
                cam.fieldOfView = f;
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                var px = tex.GetPixels32(); long sum = 0; int n = 0;
                for (int k = 0; k < px.Length; k += 37) { sum += (px[k].r * 3 + px[k].g * 6 + px[k].b) / 10; n++; }
                float bright = n > 0 ? (float)sum / n : 0f;
                int seen = 0, inView = 0;
                foreach (var q in pts)
                {
                    Vector3 v = cam.WorldToViewportPoint(q);
                    bool inside = v.z > 0f && v.x > 0.02f && v.x < 0.98f && v.y > 0.02f && v.y < 0.98f;
                    if (inside) inView++;
                    if (inside && BlockAt(q, p) < 0f) seen++;
                }
                ok = bright >= 12f && seen * 2 >= pts.Length;
                status = $"밝기 {bright:0}/255, 보이는 곳 {seen}/{pts.Length}(화면 안 {inView}), {note}";
                float score = (ok ? 1000f : 0f) + seen * 10f + Mathf.Min(bright, 60f) * 0.1f;
                if (score > bestScore) { bestScore = score; bestPos = p; bestBytes = png ? tex.EncodeToPNG() : tex.EncodeToJPG(88); bestStatus = status; }
            }
            if (bestBytes != null) System.IO.File.WriteAllBytes(path, bestBytes);
            cam.targetTexture = null;
            Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            log.AppendLine($"F{Frame} 사진 사용 {(ok ? "가능" : "불가")}: {System.IO.Path.GetFileName(path)} ({bestStatus})");
            if (guard != null) log.AppendLine($"F{Frame} 카메라 자리(경비 발밑 기준 앞,옆,높이): {System.IO.Path.GetFileName(path)} {GLoc(bestPos)}");
            return ok;
        }

        static string CapturesDir => System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, "Captures");

        /// <summary>칼이 나온 순간: 두 사람 가운데를 앞 · 옆 · 뒤에서(예전 stab_moment_*.png 자리 — 벽 속 · 검은 사진이 나와 가림 확인을 넣었다)</summary>
        static void MomentShots()
        {
            Vector3 pf = player.transform.forward, pr = player.transform.right;
            Vector3 look = (player.transform.position + guard.transform.position) * 0.5f + Vector3.up * 1.1f;
            string pre = guardName == "반장" ? "captain_" : "";
            SafeShot(System.IO.Path.Combine(CapturesDir, pre + "stab_moment_front.png"), look + pf * 2.2f + Vector3.up * 0.15f, look, 40f, 900, false);
            SafeShot(System.IO.Path.Combine(CapturesDir, pre + "stab_moment_side.png"), look + pr * 2.2f + Vector3.up * 0.15f, look, 40f, 900, false);
            SafeShot(System.IO.Path.Combine(CapturesDir, pre + "stab_moment_back.png"), look - pf * 2.2f + Vector3.up * 0.15f, look, 40f, 900, false);
        }

        /// <summary>2026-12-22 8차: 사진 시점마다 남길 것 — 경비 두 손 · 머리 높이, 손바닥↔경비 입 실제 거리</summary>
        static string MomentExtra(Animator pa) =>
            $"경비 두 손 높이(발밑) 왼 {GuardHandY(HumanBodyBones.LeftHand):0.00} 오른 {GuardHandY(HumanBodyBones.RightHand):0.00} 머리 {GuardHandY(HumanBodyBones.Head):0.00} · {PalmToMouth(pa)}";
        /// <summary>주인공 왼손 손바닥 가운데(손목 뼈 ↔ 가운뎃손가락 첫 마디 사이) ↔ 경비 입(머리 뼈에서 경비 수평 앞 backStabMouthFwd · 아래 backStabMouthDown — 모자와 무관).
        /// 진압 경비(헬멧, 어깨를 잡는 설계)는 「해당 없음」</summary>
        static string PalmToMouth(Animator pa)
        {
            if (guardName != "반장") return "손바닥↔경비 입 실제 해당 없음(어깨를 잡는 경비)";
            var ga = guard.GetComponentInChildren<Animator>();
            Transform h = ga != null && ga.isHuman ? ga.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform lh = pa.GetBoneTransform(HumanBodyBones.LeftHand), lm = pa.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            if (h == null || lh == null) return "손바닥↔경비 입 실제 못 잼";
            var S = CombatSettings.Current;
            Vector3 gf = Flat(guard.transform.forward); gf = gf.sqrMagnitude > 1e-6f ? gf.normalized : Vector3.forward;
            Vector3 mouth = h.position + gf * S.backStabMouthFwd + Vector3.down * S.backStabMouthDown;
            Vector3 palm = lm != null ? (lh.position + lm.position) * 0.5f : lh.position;
            // 10차: 예전 입 자리(머리 뼈 앞 12 · 아래 3cm, 고개 방향 무시)는 반장 모델 실측으로 턱 밑 목이었다 → 머리 뼈 회전을 따라가는 진짜 입(앞 14.8 · 위 3.7cm)으로 재고, 예전 기준 값도 함께 남긴다
            var gp = guard.GetComponentInChildren<CharacterProceduralPose>();
            if (gp == null || !gp.FaceFrame(out Vector3 lips, out Quaternion fr)) return "손바닥↔경비 입 실제 못 잼";
            Vector3 ff = fr * Vector3.forward, rr = fr * Vector3.right, gr = Vector3.Cross(Vector3.up, gf), ffl = Flat(ff);
            float pitch = -Mathf.Asin(Mathf.Clamp(ff.y, -1f, 1f)) * Mathf.Rad2Deg, yaw = ffl.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(gf, ffl, Vector3.up) : 0f, roll = -Mathf.Asin(Mathf.Clamp(rr.y, -1f, 1f)) * Mathf.Rad2Deg;
            var pp = player.GetComponentInChildren<CharacterProceduralPose>();
            Vector3 inFace = Quaternion.Inverse(fr) * (palm - lips);
            Transform tip = pa.GetBoneTransform(HumanBodyBones.LeftIndexDistal);
            return $"손바닥↔경비 입 실제 {Vector3.Distance(palm, lips) * 100:0}cm (얼굴 기준 앞 {inFace.z * 100:0} 옆 {inFace.x * 100:0} 위 {inFace.y * 100:0}cm, 옛 턱 밑 기준 {Vector3.Distance(palm, mouth) * 100:0}cm)"
                + $" · 입 자리 {GLoc(lips)} · 고개 숙임 {pitch:0}° 돌림 {yaw:0}°(+=경비 오른쪽) 기울임 {roll:0}°(+=오른쪽) [얼굴 방향: {gp.FaceSource}]"
                + $" · 얼굴 겉면까지(안쪽이면 −): 손바닥 {GapText(palm)} 손목 {GapText(lh.position)} 검지 끝마디 {(tip != null ? GapText(tip.position) : "없음")}"
                + (pp != null ? $" · 앞손 덮음 {pp.StabFaceHold:0.00} 모자란 거리 {pp.StabFaceShort * 100:0}cm 상체 틀기 {pp.StabReachYawUsed:0}° 숙임 {pp.StabReachLeanUsed:0}° 골반 옮김 앞 {Vector3.Dot(pp.StabReachHip, player.transform.forward) * 100:0} 위 {pp.StabReachHip.y * 100:0}cm · 자르기 전 손목 목표↔실제 손목 {Vector3.Distance(pp.StabFaceWrist, lh.position) * 100:0}cm" : "");
        }

        /// <summary>2026-12-22 9차: 칼끝 ↔ 경비 몸 겉면(보이는 스킨 메시 실제 모양) 거리. 안쪽이면 음수. 잰 메시 이름 · 가장 가까운 꼭짓점 · 칼끝(경비 발밑 기준 앞/옆/높이 m)을 함께 적는다.
        /// 실행 182355에서 모든 구간 105~110cm로 나왔다(사진에서는 칼이 경비 바로 옆): 구운 메시를 월드로 옮기는 행렬이 틀렸던 것으로 본다(BakeMesh 결과의 축척 처리).
        /// → 행렬 후보 셋(localToWorld · 축척 뺀 TRS · 뿌리 뼈 기준) 가운데 구운 메시 상자 중심이 렌더러 월드 상자 중심과 가장 가까운 것을 쓰고, 그 어긋남도 적는다.
        /// 경비 자신의 렌더러만(다른 경비 · 주인공 · 칼 제외), 칼끝에서 30cm 안 상자만 본다</summary>
        static string TipToSurface()
        {
            var sp = player.GetComponentInChildren<StabProps>();
            if (sp == null || !sp.Shown || !sp.KnifeTip(out Vector3 tip, out _)) return "못 잼(칼 없음)";
            return SurfText(tip, true);
        }
        static string GapText(Vector3 p) => SurfText(p, false);
        static string SurfText(Vector3 tip, bool detail)
        {
            float best = float.PositiveInfinity; Vector3 bp = Vector3.zero, bn = Vector3.zero; string bName = "-"; float bMis = 0f; int nR = 0;
            foreach (var r in guard.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.sharedMesh == null) continue;
                if (r.GetComponentInParent<GuardAI>() != guard) continue;
                if (r.bounds.SqrDistance(tip) > 0.09f) continue;
                nR++;
                if (gapMesh == null) gapMesh = new Mesh();
                r.BakeMesh(gapMesh);
                gapMesh.RecalculateBounds();
                Transform rb = r.rootBone != null ? r.rootBone : r.transform;
                var cands = new[] { r.transform.localToWorldMatrix, Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one), rb.localToWorldMatrix };
                Matrix4x4 m = cands[0]; float mis = float.PositiveInfinity;
                foreach (var c in cands) { float e = (c.MultiplyPoint3x4(gapMesh.bounds.center) - r.bounds.center).magnitude; if (e < mis) { mis = e; m = c; } }
                gapMesh.GetVertices(gapV); gapMesh.GetNormals(gapN);
                for (int i = 0; i < gapV.Count; i++)
                {
                    Vector3 wv = m.MultiplyPoint3x4(gapV[i]);
                    float d = (wv - tip).sqrMagnitude;
                    if (d < best) { best = d; bp = wv; bn = i < gapN.Count ? m.MultiplyVector(gapN[i]) : Vector3.zero; bName = r.name; bMis = mis; }
                }
            }
            Transform gt = guard.transform;
            string Loc(Vector3 p) { Vector3 o = p - gt.position; return $"앞 {Vector3.Dot(o, Flat(gt.forward).normalized):0.00} 옆 {Vector3.Dot(o, Flat(gt.right).normalized):0.00} 높이 {o.y:0.00}"; }
            if (!detail) return float.IsInfinity(best) ? "못 잼" : $"{(Vector3.Dot(tip - bp, bn) >= 0f ? 1f : -1f) * Mathf.Sqrt(best) * 100:0.0}cm";
            if (float.IsInfinity(best)) return $"못 잼(30cm 안 경비 메시 없음, 칼끝 {Loc(tip)})";
            float dist = Mathf.Sqrt(best), sg = Vector3.Dot(tip - bp, bn) >= 0f ? dist : -dist;
            return $"{sg * 100:0}cm (메시 {bName} · 메시 {nR}개 · 상자 어긋남 {bMis * 100:0}cm · 가까운 꼭짓점 {Loc(bp)} · 칼끝 {Loc(tip)})";
        }
        static Mesh gapMesh; static readonly System.Collections.Generic.List<Vector3> gapV = new System.Collections.Generic.List<Vector3>(), gapN = new System.Collections.Generic.List<Vector3>();

        // ---------------- 2026-12-22 9차: 「암살 인과」 — 팔꿈치 · 손목 변경이 반장 손 · 입 막기에 닿는 경로를 게임 기록으로 가린다(값만 남김, 동작 안 바꿈) ----------------
        static readonly System.Reflection.BindingFlags AnyInst = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        static T PF<T>(object o, string n) { var f = o != null ? o.GetType().GetField(n, AnyInst) : null; return f != null && f.GetValue(o) is T v ? v : default; }
        /// <summary>경비 발밑 기준 (앞, 옆(+ = 경비 오른쪽), 높이) m</summary>
        static string GLoc(Vector3 p)
        {
            Transform gt = guard.transform; Vector3 o = p - gt.position;
            Vector3 f = Flat(gt.forward).normalized, r = Flat(gt.right).normalized;
            return $"({Vector3.Dot(o, f):0.00},{Vector3.Dot(o, r):0.00},{o.y:0.00})";
        }
        static float SegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a; float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return (p - (a + ab * t)).magnitude;
        }
        static string Cause(string when, CharacterProceduralPose pose, Animator pa)
        {
            var sb = new StringBuilder($"암살 인과({when}, {guardName}): ");
            var sp = player.GetComponentInChildren<StabProps>();
            sb.Append(sp != null && sp.Shown && sp.KnifeTip(out Vector3 tip, out _) ? $"칼끝 {GLoc(tip)}" : "칼끝 없음");
            var gp = guard.GetComponentInChildren<CharacterProceduralPose>(); var ga = guard.GetComponentInChildren<Animator>();
            Transform wb = PF<Transform>(gp, "woundBone"); Vector3 wl = PF<Vector3>(gp, "woundRealLocal"); bool wr = PF<bool>(gp, "woundRight"), wbs = PF<bool>(gp, "woundBackStab");
            Vector3 wound = wb != null ? wb.TransformPoint(wl) : Vector3.zero;
            sb.Append(wbs && wb != null ? $" · 상처 {GLoc(wound)} 옆구리 {(wr ? "R" : "L")}" : " · 상처 아직 없음");
            bool held = Time.frameCount - PF<int>(gp, "grabHandFrame") <= 2;
            Transform pll = pa.GetBoneTransform(HumanBodyBones.LeftLowerArm), plh = pa.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform prl = pa.GetBoneTransform(HumanBodyBones.RightLowerArm), prh = pa.GetBoneTransform(HumanBodyBones.RightHand);
            if (ga != null && ga.isHuman)
            {
                for (int s = 0; s < 2; s++)
                {
                    Transform h = ga.GetBoneTransform(s == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    if (h == null) continue;
                    bool woundSide = wbs && (s == 1) == wr;
                    string role = !wbs ? "반응 전" : woundSide ? "상처" : held ? "팔뚝" : "몸 앞(잡은 손 없음)";
                    sb.Append($" · 경비 {(s == 0 ? "왼손" : "오른손")} 목표={role} 실제 {GLoc(h.position)}");
                    if (wbs && wb != null) sb.Append($" ↔상처 {(h.position - wound).magnitude * 100:0}cm");
                    if (prl != null && prh != null) sb.Append($" ↔칼팔 팔뚝 {SegDist(h.position, prl.position, prh.position) * 100:0}cm");
                    if (pll != null && plh != null) sb.Append($" ↔앞손 팔뚝 {SegDist(h.position, pll.position, plh.position) * 100:0}cm");
                }
            }
            Vector3 mv = Flat(player.transform.position - prePos), pf = Flat(player.transform.forward).normalized;
            sb.Append($" · 주인공 자리 맞춤 [{lastAlign}] · 찌르기 직전부터 주인공 이동 앞 {Vector3.Dot(mv, pf) * 100:0}cm 옆 {Vector3.Dot(mv, Vector3.Cross(Vector3.up, pf)) * 100:0}cm");
            sb.Append($" · 경비 머리 높이 {GuardHandY(HumanBodyBones.Head):0.00}");
            Transform lm = pa.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            if (plh != null)
            {
                Vector3 palm = lm != null ? (plh.position + lm.position) * 0.5f : plh.position;
                sb.Append($" · 입막는 손 손목 목표 {(pose.StabGrabWeight > 0.001f ? GLoc(pose.StabGrabTarget) : "꺼짐")} 손목 실제 {GLoc(plh.position)} 손바닥 실제 {GLoc(palm)}");
            }
            return sb.ToString();
        }

        static float GuardHandY(HumanBodyBones b)
        {
            var ga = guard.GetComponentInChildren<Animator>();
            Transform t = ga != null && ga.isHuman ? ga.GetBoneTransform(b) : null;
            return t != null ? t.position.y - guard.transform.position.y : -1f;
        }
        static Vector3 FaceAt()
        {
            var ga = guard.GetComponentInChildren<Animator>();
            Transform h = ga != null && ga.isHuman ? ga.GetBoneTransform(HumanBodyBones.Head) : null;
            return h != null ? h.position : guard.transform.position + Vector3.up * 1.55f;
        }
        static void GrabShot(string name, Vector3 shoulder, Vector3 hand)
        {
            if (guardName == "반장") name = "captain_" + name;
            var mainCam = Camera.main;
            Vector3 gf = guard.transform.forward, gr = guard.transform.right;
            Vector3 mid = (player.transform.position + guard.transform.position) * 0.5f;
            // 앞손 가까이(경비 왼쪽 앞 · 왼쪽 뒤 위), 두 사람 전체(양옆), 찔린 등 · 허리, 경비 정면(반응), 게임 화면 자리
            var views = new (string, Vector3, Vector3)[]
            {
                ("handL", shoulder + (-gr * 0.9f + gf * 0.55f + Vector3.up * 0.25f), shoulder),
                ("handTop", shoulder + (-gr * 0.5f - gf * 0.5f + Vector3.up * 0.8f), shoulder),
                ("bodyL", mid + Vector3.up * 1.0f - gr * 2.3f, mid + Vector3.up * 0.95f),
                ("bodyR", mid + Vector3.up * 1.0f + gr * 2.3f, mid + Vector3.up * 0.95f),
                ("backR", shoulder + (gr * 1.1f - gf * 0.45f + Vector3.up * 0.15f), shoulder + gr * 0.2f - Vector3.up * 0.25f),
                ("front", guard.transform.position + gf * 2.0f - gr * 0.5f + Vector3.up * 1.35f, guard.transform.position + Vector3.up * 1.15f),
                // 2026-12-22 5차: 입 · 턱과 앞손이 함께 보이게 — 경비 왼쪽 앞 45°, 얼굴 높이
                ("faceL45", FaceAt() + (-gr * 0.62f + gf * 0.62f) + Vector3.up * 0.03f, FaceAt() + gf * 0.06f),
            };
            var fgp = guard.GetComponentInChildren<CharacterProceduralPose>();
            Vector3 lipPt = fgp != null && fgp.FaceFrame(out Vector3 lp, out _) ? lp : FaceAt();
            var facePts = new[] { FaceAt(), lipPt };
            int good = 0, all = 0;
            foreach (var (view, pos, look) in views)
            {
                all++;
                if (SafeShot(System.IO.Path.Combine(CapturesDir, $"{name}_b{behind:0.0}_{view}.jpg"), pos, look, 40f, 800, false, view == "faceL45" ? facePts : null)) good++;
                else if (view == "faceL45") // 경비 왼쪽이 막히면 오른쪽도 다른 이름으로 — 두 쪽을 섞지 않는다
                    SafeShot(System.IO.Path.Combine(CapturesDir, $"{name}_b{behind:0.0}_faceR45.jpg"), FaceAt() + (gr * 0.62f + gf * 0.62f) + Vector3.up * 0.03f, look, 40f, 800, false, facePts);
            }
            if (mainCam != null)
            {
                all++;
                if (SafeShot(System.IO.Path.Combine(CapturesDir, $"{name}_b{behind:0.0}_game.jpg"), mainCam.transform.position, mainCam.transform.position + mainCam.transform.forward, mainCam.fieldOfView, 800, true)) good++;
            }
            log.AppendLine($"F{Frame} 사진 Captures/{name}_b{behind:0.0}_(handL|handTop|bodyL|bodyR|backR|front|faceL45|game).jpg — 사용 가능 {good}/{all}장");
        }
    }
}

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
        static bool drag; static int dragFrame; static Vector3 dragDir;
        // 2026-12-13 하회탈 주인공: 손에 칼이 나온 순간(칼집 손잡이가 숨는지)과 끝난 뒤 선 모습을 사진으로(지상 암살만)
        static bool stabShot, afterShot;
        public static void Air(string guard, Vector3 playerAt, Vector3 guardAt) => Begin(true, guard, playerAt, guardAt);
        public static void Resume() { holding = false; PauseAtFrame = -1; }

        static void Begin(bool isAir, string g, Vector3 p, Vector3 gp)
        {
            air = isAir; guardName = g; playerPos = p; guardPos = gp;
            Frame = 0; started = false; holding = false; endFrame = -1; dragFrame = -1; stabShot = afterShot = false;
            log = new StringBuilder();
            Running = true;
            if (isAir) { ShadowProtocolCombatShots.Begin("air"); airShots = true; } // 2026-12-21: 공중 암살도 게임 화면 · 옆 사진을 남긴다(Captures/combat_shots/air/)
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
        }

        static bool airShots;
        static void Stop()
        {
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
                foreach (var g in GuardAI.All) if (g.name == guardName) guard = g;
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
            if (!air && !stabShot && name == "Ground")
            {
                var knife = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name.StartsWith("ghost7_prop_knife"));
                if (knife != null && knife.gameObject.activeInHierarchy)
                {
                    stabShot = true;
                    var hilt = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name.StartsWith("ghost7_sheathHilt"));
                    log.AppendLine($"F{Frame} 칼 나옴 n={st.normalizedTime:0.00} 칼집 손잡이 보임={(hilt != null && hilt.gameObject.activeInHierarchy)} 사진: " + ShadowProtocolPoseShot.Take("stab_moment", 2.2f, 900, 1.1f).Replace("\n", " "));
                }
            }
            if (!air && !drag && !afterShot && !tools.InTakedown && guard.ShowDown && endFrame > 0 && Frame == endFrame - 2)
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
            Vector3 d = dragFrame < 110 ? dragDir : Quaternion.AngleAxis(Mathf.Min(1f, (dragFrame - 110) / 40f) * 70f, Vector3.up) * dragDir;
            player.VirtualMove = dragFrame > 20 && dragFrame < 190 ? new Vector2(d.x, d.z) : Vector2.zero;
            if (dragFrame % 6 == 0)
            {
                var pa = player.GetComponentInChildren<Animator>(); var ga = guard.GetComponentInChildren<Animator>();
                Transform lh = pa.GetBoneTransform(HumanBodyBones.LeftHand), rh = pa.GetBoneTransform(HumanBodyBones.RightHand), nk = ga.GetBoneTransform(HumanBodyBones.Neck), hp = ga.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 mid = (lh.position + rh.position) * 0.5f;
                Vector3 pv = player.PlanarVelocity;
                log.AppendLine($"F{Frame} 끌기{dragFrame} 손가운데↔경비목 {Vector3.Distance(mid, nk.position) * 100:0}cm 손높이 {mid.y - player.transform.position.y:0.00} 목높이 {nk.position.y - player.transform.position.y:0.00} 골반높이 {hp.position.y - player.transform.position.y:0.00} 플레이어↔골반 {Vector3.Distance(Flat(player.transform.position), Flat(hp.position)):0.00} 속도 {pv.magnitude:0.00} 뒷걸음 {(Vector3.Dot(pv, player.transform.forward) < 0f)} 정면↔진행 {(pv.sqrMagnitude > 1e-4f ? Vector3.Angle(Flat(player.transform.forward), pv) : 0f):0}° 정면↔골반 {Vector3.Angle(Flat(player.transform.forward), Flat(hp.position - player.transform.position)):0}°");
            }
            if (dragFrame == 210) { tools.ToggleDrag(); log.AppendLine($"F{Frame} 내려놓음"); }
            if (dragFrame >= 240) Stop();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}

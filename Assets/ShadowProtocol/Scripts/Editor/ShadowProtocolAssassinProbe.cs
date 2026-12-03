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

        public static void Ground(string guard = "Guard_Yard") => Begin(false, guard, Vector3.zero, Vector3.zero);
        public static void Air(string guard, Vector3 playerAt, Vector3 guardAt) => Begin(true, guard, playerAt, guardAt);
        public static void Resume() { holding = false; PauseAtFrame = -1; }

        static void Begin(bool isAir, string g, Vector3 p, Vector3 gp)
        {
            air = isAir; guardName = g; playerPos = p; guardPos = gp;
            Frame = 0; started = false; holding = false; endFrame = -1;
            log = new StringBuilder();
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
        }

        static void Stop()
        {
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
            player.VirtualMove = Vector2.zero;
            player.VirtualCrouch = !air && tools != null && !tools.InTakedown && endFrame != -1; // 실제처럼 웅크려 다가감(서 있으면 1.6m 안에서 들킴)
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
                    player.transform.position = guard.transform.position - guard.transform.forward * 1.3f;
                    player.transform.rotation = Quaternion.LookRotation(guard.transform.forward);
                }
                cc.enabled = true;
                player.ResetMotion();
                Physics.SyncTransforms();
                // 경비가 한 프레임 움직인 뒤 판정
                started = true;
                endFrame = -30; // 경비 시야가 새 위치로 갱신되도록 잠시 대기
                return;
            }
            if (air && endFrame <= -2) { var ag2 = guard.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag2 != null && ag2.enabled) ag2.Warp(guardPos); }
            if (endFrame < -2) { endFrame++; return; }
            if (endFrame == -2)
            {
                if (!air)
                {
                    var cc2 = player.GetComponent<CharacterController>();
                    cc2.enabled = false;
                    player.transform.position = guard.transform.position - guard.transform.forward * 1.3f;
                    player.transform.rotation = Quaternion.LookRotation(guard.transform.forward);
                    cc2.enabled = true; Physics.SyncTransforms();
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
            if (!tools.InTakedown)
            {
                if (endFrame < 0) endFrame = Frame + 20;
                if (Frame >= endFrame) Stop();
            }
        }
    }
}

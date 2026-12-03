using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 사람처럼 조작하는 시험(플레이 모드, 프레임 직접 진행): 방향 전환·멈춤·웅크림 전환·달리다 멈춤·뒤돌기·뛰어넘기·암살을
    /// 섞은 입력을 넣으며 프레임마다 자세 이상을 잡아낸다.
    /// 잡는 것: 발이 바닥을 뚫음, 디딘 발 미끄러짐, 팔 벌어짐, 무릎 교차, 골반 높이 튐(한 프레임), 몸 방향 튐,
    /// 움직이는데 대기 동작만 재생, 서 있는데 걷기 동작, 플레이어 멈춤(입력 있는데 이동 없음), 바닥 아래로 빠짐.
    /// 사용: ShadowProtocolHumanProbe.Run() → Running false가 되면 Report(요약 + 이상 프레임 목록).
    /// </summary>
    public static class ShadowProtocolHumanProbe
    {
        public struct Act { public string name; public float seconds; public Vector2 move; public bool run, crouch, action, takedown; public float turnRate; }

        public static bool Running { get; private set; }
        public static string Report { get; private set; } = "";
        public static int Frame { get; private set; }
        public static int PauseAtFrame = -1;
        public static readonly List<string> Issues = new List<string>();

        static List<Act> acts;
        static int idx;
        static float actStart, lastHipsY = float.NaN, lastYaw = float.NaN;
        static Vector3 lastL, lastR, lastPos;
        static bool started, holding;
        static PlayerController player;
        static PlayerTools tools;
        static Animator anim;
        static StringBuilder log;
        static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        static readonly Dictionary<string, float> worst = new Dictionary<string, float>();
        static float stuckTime;

        /// <summary>야드 시작 지점에서 북쪽(+Z) 빈 공간을 쓰는 기본 시나리오(경비 Yard를 피해 서쪽 가장자리)</summary>
        public static List<Act> Default()
        {
            var N = new Vector2(0f, 1f); var NE = new Vector2(0.7071f, 0.7071f); var E = new Vector2(1f, 0f); var S = new Vector2(0f, -1f); var W = new Vector2(-1f, 0f);
            return new List<Act>
            {
                new Act { name = "가만히", seconds = 1.0f },
                new Act { name = "북쪽 걷기", seconds = 1.5f, move = N },
                new Act { name = "걷다 멈춤", seconds = 0.6f },
                new Act { name = "다시 걷기", seconds = 0.4f, move = N },
                new Act { name = "걷다 웅크림", seconds = 1.2f, move = N, crouch = true },
                new Act { name = "웅크려 멈춤", seconds = 0.8f, crouch = true },
                new Act { name = "웅크려 오른쪽", seconds = 1.0f, move = E, crouch = true },
                new Act { name = "웅크린 채 일어나 걷기", seconds = 0.8f, move = E },
                new Act { name = "달리기 북동", seconds = 1.4f, move = NE, run = true },
                new Act { name = "달리다 급정지", seconds = 0.8f },
                new Act { name = "뒤돌아 남쪽 걷기", seconds = 1.2f, move = S },
                new Act { name = "서쪽으로 꺾기", seconds = 0.8f, move = W },
                new Act { name = "남쪽 달리기", seconds = 1.0f, move = S, run = true },
                new Act { name = "달리다 웅크림", seconds = 0.8f, move = S, crouch = true },
                new Act { name = "웅크려 북쪽", seconds = 1.0f, move = N, crouch = true },
                new Act { name = "제자리 웅크림 해제", seconds = 0.8f },
                new Act { name = "원 그리며 걷기", seconds = 2.4f, move = N, turnRate = 120f },
                new Act { name = "원 그리며 달리기", seconds = 2.0f, move = N, run = true, turnRate = 150f },
                new Act { name = "멈춤", seconds = 1.0f },
            };
        }

        public static void Run(List<Act> seq = null)
        {
            acts = seq ?? Default();
            idx = 0; Frame = 0; started = false; holding = false; actStart = -1f;
            lastHipsY = float.NaN; lastYaw = float.NaN; stuckTime = 0f;
            Issues.Clear(); counts.Clear(); worst.Clear();
            log = new StringBuilder();
            player = null; anim = null;
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
        }

        public static void Resume() { holding = false; PauseAtFrame = -1; }

        static void Stop()
        {
            Running = false;
            EditorApplication.update -= Tick;
            if (player != null) { player.VirtualMove = Vector2.zero; player.VirtualRun = false; player.VirtualCrouch = false; }
            var sb = new StringBuilder();
            sb.AppendLine($"[사람처럼 시험] 프레임 {Frame}, 단계 {idx}/{acts.Count}");
            if (counts.Count == 0) sb.AppendLine("이상 없음");
            foreach (var kv in counts) sb.AppendLine($"  {kv.Key}: {kv.Value}프레임 (최악 {worst[kv.Key]:0.00})");
            sb.AppendLine("--- 이상 프레임(앞 60개) ---");
            for (int i = 0; i < Issues.Count && i < 60; i++) sb.AppendLine(Issues[i]);
            sb.AppendLine("--- 진행 ---");
            sb.Append(log);
            Report = sb.ToString();
        }

        static void Tick()
        {
            if (!Running) { EditorApplication.update -= Tick; return; }
            if (!EditorApplication.isPlaying) { Stop(); return; }
            if (holding) return;
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            for (int f = 0; f < 4 && Running; f++)
            {
                Step();
                EditorApplication.Step();
                Frame++;
                if (Frame == PauseAtFrame) { holding = true; return; }
            }
        }

        static void Flag(string kind, float value, string detail)
        {
            counts.TryGetValue(kind, out int c); counts[kind] = c + 1;
            if (!worst.TryGetValue(kind, out float w) || value > w) worst[kind] = value;
            if (Issues.Count < 400) Issues.Add($"F{Frame} t={Time.time:0.00} [{acts[Mathf.Min(idx, acts.Count - 1)].name}] {kind} {value:0.00} {detail}");
        }

        static void Step()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (player == null) { player = Object.FindAnyObjectByType<PlayerController>(); if (player != null) { tools = player.GetComponent<PlayerTools>(); anim = player.GetComponentInChildren<Animator>(); } }
            if (player == null) return;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return; }
            if (gm.CurrentResult != GameManager.Result.Playing) { log.AppendLine($"t={Time.time:0.0} 임무 종료: {gm.CurrentResult} ({gm.CaughtBy})"); Stop(); return; }
            player.UseVirtualInput = true;
            player.VirtualMoveIsWorld = true;
            if (actStart < 0f) { actStart = Time.time; log.AppendLine($"t={Time.time:0.0} ▶ {acts[0].name}"); }
            var a = acts[idx];
            if (Time.time - actStart >= a.seconds)
            {
                idx++; actStart = Time.time;
                if (idx >= acts.Count) { Stop(); return; }
                a = acts[idx];
                log.AppendLine($"t={Time.time:0.0} ▶ {a.name} @ {player.transform.position.x:0.0},{player.transform.position.z:0.0}");
            }
            Vector2 mv = a.move;
            if (a.turnRate != 0f && mv.sqrMagnitude > 0f)
            {
                float ang = (Time.time - actStart) * a.turnRate * Mathf.Deg2Rad;
                mv = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
            }
            player.VirtualMove = mv;
            player.VirtualRun = a.run;
            player.VirtualCrouch = a.crouch;
            if (a.action) { var pk = player.GetComponent<ParkourController>(); if (pk != null && !pk.Busy) pk.TryAction(); }
            if (a.takedown && tools != null && !tools.InTakedown) tools.TryTakedown();
            Check(mv);
        }

        static void Check(Vector2 mv)
        {
            if (anim == null || !anim.isHuman) return;
            bool busy = tools != null && tools.InTakedown;
            var pk = player.GetComponent<ParkourController>();
            if (pk != null && pk.Busy) busy = true;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Transform T(HumanBodyBones b) => anim.GetBoneTransform(b);
            float ground = player.transform.position.y;
            Vector3 lf = T(HumanBodyBones.LeftFoot).position, rf = T(HumanBodyBones.RightFoot).position;
            Vector3 lt = T(HumanBodyBones.LeftToes) != null ? T(HumanBodyBones.LeftToes).position : lf;
            Vector3 rt = T(HumanBodyBones.RightToes) != null ? T(HumanBodyBones.RightToes).position : rf;
            float speed = player.PlanarVelocity.magnitude;

            // 발이 바닥 아래로(발목 기준 3cm보다 낮으면)
            float lowest = Mathf.Min(lf.y, rf.y, lt.y, rt.y) - ground;
            if (lowest < -0.06f && !busy) Flag("발 바닥 뚫음", -lowest, $"{lowest:0.00}m");
            // 바닥 아래로 빠짐/공중
            if (ground < -0.5f) Flag("플레이어 바닥 아래", -ground, "");

            // 디딘 발 미끄러짐: 두 발 중 낮은 쪽이 바닥 가까이(5cm)에 있고 수직으로 거의 안 움직일 때(=디딤) 수평 속도
            if (Frame > 2 && !busy && lastL != Vector3.zero)
            {
                bool leftLow = lt.y <= rt.y;
                Vector3 cur = leftLow ? lt : rt, prev = leftLow ? lastL : lastR;
                Vector3 d = cur - prev;
                float vy = Mathf.Abs(d.y) / dt; d.y = 0f;
                float v = d.magnitude / dt;
                if (cur.y - ground < 0.05f && vy < 0.3f && v > 1.0f && speed > 0.3f) Flag("디딘 발 미끄러짐", v, $"{(leftLow ? "왼발" : "오른발")} 몸속도 {speed:0.00}");
            }
            lastL = lt; lastR = rt;

            // 팔 벌림·무릎 교차
            Transform chestT = T(HumanBodyBones.Chest) != null ? T(HumanBodyBones.Chest) : T(HumanBodyBones.Spine);
            Vector3 up = (chestT.position - T(HumanBodyBones.Hips).position).normalized; // 팔 벌림 상한 보정과 같은 축
            Vector3 fwd = player.transform.forward, right = player.transform.right;
            float Abd(HumanBodyBones u, HumanBodyBones l)
            {
                Vector3 full = T(l).position - T(u).position;
                Vector3 fr = Vector3.ProjectOnPlane(full, fwd);
                if (fr.sqrMagnitude < full.sqrMagnitude * 0.25f) return 0f;
                return Vector3.Angle(fr, -up);
            }
            float arm = Mathf.Max(Abd(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), Abd(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm));
            float armLimit = player.IsCrouching ? 40f : 32f;
            if (arm > armLimit && !busy) Flag("팔 벌어짐", arm, $"웅크림={player.IsCrouching}");
            float hipW = Vector3.Distance(T(HumanBodyBones.LeftUpperLeg).position, T(HumanBodyBones.RightUpperLeg).position);
            float knee = Vector3.Dot(T(HumanBodyBones.LeftLowerLeg).position - T(HumanBodyBones.RightLowerLeg).position, right) / hipW;
            if (knee > 0.15f && !busy) Flag("무릎 교차", knee, "");

            // 골반 높이·몸 방향이 한 프레임에 튐
            float hipsY = T(HumanBodyBones.Hips).position.y - ground;
            if (!float.IsNaN(lastHipsY) && Mathf.Abs(hipsY - lastHipsY) > 0.08f && !busy) Flag("골반 높이 튐", Mathf.Abs(hipsY - lastHipsY), $"{lastHipsY:0.00}→{hipsY:0.00}");
            lastHipsY = hipsY;
            Vector3 hipLine = T(HumanBodyBones.LeftUpperLeg).position - T(HumanBodyBones.RightUpperLeg).position; hipLine.y = 0f;
            float yaw = Mathf.Atan2(hipLine.x, hipLine.z) * Mathf.Rad2Deg; // 양쪽 엉덩이를 잇는 선의 방향
            if (!float.IsNaN(lastYaw) && Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) > 25f && !busy) Flag("몸 방향 튐", Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)), "");
            lastYaw = yaw;

            // 동작과 속도 불일치
            if (!busy && anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"))
            {
                float idleW = 0f, moveW = 0f;
                foreach (var ci in anim.GetCurrentAnimatorClipInfo(0))
                {
                    string n = ci.clip.name;
                    if (n.Contains("Idle")) idleW += ci.weight; else moveW += ci.weight;
                }
                if (speed > 1.0f && idleW > 0.6f) Flag("움직이는데 대기 동작", speed, $"대기 가중치 {idleW:0.00}");
                if (speed < 0.05f && moveW > 0.6f && Frame > 30) Flag("서 있는데 걷는 동작", moveW, "");
            }

            // 입력이 있는데 움직이지 않음(벽에 막힘 포함)
            if (mv.sqrMagnitude > 0.1f && !busy)
            {
                stuckTime = (player.transform.position - lastPos).magnitude / dt < 0.1f ? stuckTime + dt : 0f;
                if (stuckTime > 0.5f) { Flag("입력 있는데 멈춤", stuckTime, $"@{player.transform.position.x:0.0},{player.transform.position.z:0.0}"); stuckTime = 0f; }
            }
            lastPos = player.transform.position;
        }
    }
}

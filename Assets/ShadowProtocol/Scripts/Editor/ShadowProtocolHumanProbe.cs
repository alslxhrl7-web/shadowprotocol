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
        public struct Act { public string name; public float seconds; public Vector2 move; public bool run, crouch, action, takedown, sit; public float turnRate; public float guardDist; }

        public static bool Running { get; private set; }
        public static string Report { get; private set; } = "";
        public static int Frame { get; private set; }
        public static int PauseAtFrame = -1;
        /// <summary>손이 이 깊이(m)보다 깊이 파고든 프레임에서 한 번 멈춘다(확인 캡처용). 음수면 끔</summary>
        public static float PauseIfHandPen = -1f;
        /// <summary>이 프레임 구간에서 두 발(발끝) 위치·높이와 발 고정 상태를 Trace에 기록</summary>
        public static int TraceFrom = -1, TraceTo = -1; // 추적할 프레임 구간(-1이면 안 함)
        /// <summary>이름에 이 글자(쉼표로 여럿)가 든 단계도 추적한다. 단계마다 처음 TraceActFrames프레임만</summary>
        public static string TraceActs = "";
        public static int TraceActFrames = 60;
        public static readonly StringBuilder Trace = new StringBuilder();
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
        static int lContact, rContact;
        static float ankleH = -1f;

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

        static Vector3? startPos; static float startYaw;

        /// <summary>파쿠르 시험: 야드 북쪽 팔레트(Pallets_Y2, 1.12m) 남쪽 3m에서 북쪽으로 걸어가 뛰어넘고, 이어서 북쪽으로 달리다 슬라이딩</summary>
        public static List<Act> Parkour()
        {
            var N = new Vector2(0f, 1f); var E = new Vector2(1f, 0f);
            return new List<Act>
            {
                new Act { name = "가만히", seconds = 0.6f },
                new Act { name = "걸어가며 뛰어넘기", seconds = 3.2f, move = N, action = true },
                new Act { name = "뛰어넘은 뒤 멈춤", seconds = 0.6f },
                new Act { name = "북쪽 달리기", seconds = 1.0f, move = N, run = true }, // 동쪽은 Container_Y5에 막힌다
                new Act { name = "슬라이딩", seconds = 1.2f, move = N, run = true, action = true },
                new Act { name = "멈춤", seconds = 1.0f },
            };
        }

        /// <summary>제자리 뛰어넘기(2026-12-08 "아무 난간에서 스페이스"): 장애물(z≈8) 앞 z 7.1에 멈춰 서서 Space. 시작 RunAt(StandVault(), StandVaultStart, 0f)</summary>
        public static readonly Vector3 StandVaultStart = new Vector3(-32.5f, 0.1f, 7.1f);
        public static List<Act> StandVault() => new List<Act>
        {
            new Act { name = "가만히", seconds = 0.8f },
            new Act { name = "멈춰 서서 Space", seconds = 2.6f, action = true },
            new Act { name = "넘은 뒤 멈춤", seconds = 0.8f },
        };

        /// <summary>캣워크 북쪽 난간(z −9.23, 높이 1m, 너머 3.2m 아래 바닥) 앞에 멈춰 서서 Space → 넘어 내려가기. 시작 RunAt(RailDrop(), RailDropStart, 0f)</summary>
        public static readonly Vector3 RailDropStart = new Vector3(-6f, 3.25f, -9.85f);
        public static List<Act> RailDrop() => new List<Act>
        {
            new Act { name = "가만히", seconds = 0.8f },
            new Act { name = "난간 앞에서 Space", seconds = 2.8f, action = true },
            new Act { name = "착지 뒤 멈춤", seconds = 1.0f },
            new Act { name = "걸어 나가기", seconds = 1.0f, move = new Vector2(0f, 1f) },
        };

        /// <summary>달리기 영상(2026-12-23): 서 있다 → 걷기 → 곧게 달리기 → 급정지 → 돌아 달리기 → 원 그리며 달리기</summary>
        public static List<Act> RunShow() => new List<Act>
        {
            new Act { name = "가만히", seconds = 0.5f },
            new Act { name = "걷기", seconds = 1.0f, move = new Vector2(0f, 1f) },
            new Act { name = "달리기", seconds = 2.4f, move = new Vector2(0f, 1f), run = true },
            new Act { name = "급정지", seconds = 1.0f },
            new Act { name = "돌아 달리기", seconds = 2.0f, move = new Vector2(0f, -1f), run = true },
            new Act { name = "원 그리며 달리기", seconds = 2.0f, move = new Vector2(0f, 1f), run = true, turnRate = 120f },
            new Act { name = "멈춤", seconds = 0.6f },
        };

        /// <summary>경사로 시험(Ramp_W: z −2.5 바닥 → −9.3 캣워크 3.2m). 시작 RunAt(Ramp(), RampStart, 180f)</summary>
        public static readonly Vector3 RampStart = new Vector3(-13f, 0.1f, -1.2f);
        public static List<Act> Ramp()
        {
            var N = new Vector2(0f, 1f); var S = new Vector2(0f, -1f);
            return new List<Act>
            {
                new Act { name = "가만히", seconds = 0.6f },
                new Act { name = "오르막 걷기", seconds = 2.2f, move = S },
                new Act { name = "경사에서 멈춤", seconds = 0.6f },
                new Act { name = "경사에서 웅크림", seconds = 0.9f, crouch = true },
                new Act { name = "경사에서 일어남", seconds = 0.7f },
                new Act { name = "내리막 걷기", seconds = 2.2f, move = N },
                new Act { name = "경사 아래 멈춤", seconds = 0.5f },
                new Act { name = "오르막 달리기", seconds = 1.2f, move = S, run = true },
                new Act { name = "내리막 달리기", seconds = 1.2f, move = N, run = true },
                new Act { name = "멈춤", seconds = 0.8f },
            };
        }

        /// <summary>2026-12-13 사물함 앞(경비실 Lockers_GuardRoom, 사용자 사진 자리): 웅크려 멈춤 → 앉기. ShadowProtocolPlaytest가 사진을 찍는다</summary>
        public static readonly Vector3 LockerStart = new Vector3(-13.6f, 0.05f, 16.6f);
        public static List<Act> LockerSit() => new List<Act>
        {
            new Act { name = "가만히", seconds = 0.8f },
            new Act { name = "웅크려 멈춤", seconds = 2.2f, crouch = true },
            new Act { name = "앉기", seconds = 3.0f, crouch = true, sit = true },
        };

        public static void RunAt(List<Act> seq, Vector3 pos, float yaw) { Run(seq); startPos = pos; startYaw = yaw; }

        // ---------------- 웅크려 걷기 시험(2026-12-11 사용자 지시 "웅크리면서 걸을 때 문제없는지도 확인해") ----------------
        // 앞부분: 웅크림 키로 낮춘 채 여러 방향·뒤돌기·원·짧은 출발/멈춤. 뒷부분: 자동 잠행 — 경비 1명(Guard_Yard)을 주인공에게서
        // 정한 거리(guardDist, 초속 5m로 바뀜)에 매 프레임 옮겨 세우고, 걷는 중에 가까워지면 저절로 낮추는지, 경계 거리(9~12m)에서
        // 깜빡이지 않는지, 멀어지면 1초 뒤 서는지, 달리면 서는지, 웅크림 고정이 자동보다 우선인지 본다. 경비는 주인공을 못 본다.
        static bool autoMode;
        static GuardAI pinned;
        static int pinDir;
        static float gCur, lastChangeT, nearT, farT, crouchSince, standSince;
        static bool lastCrouch;
        static int crouchChanges;
        static double crouchMoveSpeed, crouchMoveHips, standMoveHips; static int crouchMoveN, standMoveN;
        static float crouchSpeedMin = 99f;
        // 2026-12-21 웅크림 전환 시간(Fable "0.13초로 툭 꺼진다"): 자세가 바뀐 뒤 1.2초 동안 골반 높이를 모아 10→90% 걸린 시간을 잰다
        static readonly List<Vector2> transSamples = new List<Vector2>();
        static float transT0 = -1f; static bool transDown; static string transAct = "";
        static readonly List<string> transLines = new List<string>();
        // 2026-12-21 웅크려 걷기 팔 흔들림(Fable "왼팔이 굳어 있다"): 단계마다 몸통 기준 위팔 앞뒤 각의 최소·최대
        static float armLMin, armLMax, armRMin, armRMax, clipLMin, clipLMax, clipRMin, clipRMax; static string armAct = ""; static int armN;
        static readonly List<string> armLines = new List<string>();
        static void FlushArm()
        {
            if (armN >= 15) armLines.Add($"  [{armAct}] 왼팔 앞뒤 폭 {armLMax - armLMin:0.0}° ({armLMin:0}~{armLMax:0}), 오른팔 {armRMax - armRMin:0.0}° ({armRMin:0}~{armRMax:0}), {armN}프레임 · 클립 그대로였다면 왼 {clipLMax - clipLMin:0.0}° 오른 {clipRMax - clipRMin:0.0}°");
            armN = 0; armAct = ""; armLMin = armRMin = clipLMin = clipRMin = 999f; armLMax = armRMax = clipLMax = clipRMax = -999f;
        }
        static float ArmFwd(HumanBodyBones u, HumanBodyBones l, Vector3 right, Vector3 down)
        {
            Transform U = anim.GetBoneTransform(u), L = anim.GetBoneTransform(l);
            if (U == null || L == null) return 0f;
            Vector3 v = Vector3.ProjectOnPlane(L.position - U.position, right);
            return -Vector3.SignedAngle(down, v, right);
        }
        static void EndTrans()
        {
            if (transT0 < 0f || transSamples.Count < 4) { transT0 = -1f; transSamples.Clear(); return; }
            float h0 = transSamples[0].y, h1 = transSamples[transSamples.Count - 1].y, dh = h1 - h0;
            float t10 = -1f, t90 = -1f, vMax = 0f;
            for (int i = 0; i < transSamples.Count; i++)
            {
                float k = Mathf.Abs(dh) > 1e-4f ? (transSamples[i].y - h0) / dh : 0f;
                if (t10 < 0f && k >= 0.1f) t10 = transSamples[i].x;
                if (t90 < 0f && k >= 0.9f) t90 = transSamples[i].x;
                if (i > 0) { float dt2 = transSamples[i].x - transSamples[i - 1].x; if (dt2 > 1e-4f) vMax = Mathf.Max(vMax, Mathf.Abs(transSamples[i].y - transSamples[i - 1].y) / dt2); }
            }
            string line = $"  {(transDown ? "웅크리기" : "일어서기")} [{transAct}]: 골반 {h0:0.00}→{h1:0.00} m, 10→90% {(t10 >= 0f && t90 >= 0f ? (t90 - t10).ToString("0.00") + "초" : "못 잼")}, 골반 최대 속도 {vMax:0.00} m/s";
            if (Mathf.Abs(dh) > 0.05f) transLines.Add(line);
            transT0 = -1f; transSamples.Clear();
        }
        // 2026-12-12 다리 모양(사용자 "골반·다리 움직임이 사람 같지 않다"): 골반 기준 허벅지 굽힘·벌림, 무릎이 발보다 바깥으로 나간 거리, 두 발 간격/고관절 간격
        class LegStat { public double flex, abd, kneeOut, width, hipH, yaw, roll; public float abdMax, kneeOutMax, widthMax, yawMax, rollMax, kneeLow = 9f, toeLow = 9f; public int n; public string lowWhy = ""; }
        static readonly Dictionary<string, LegStat> legStats = new Dictionary<string, LegStat>();
        static readonly HashSet<string> legShots = new HashSet<string>();
        public static string LegShotPrefix = "leg";

        public static List<Act> CrouchWalk()
        {
            var N = new Vector2(0f, 1f); var S = new Vector2(0f, -1f); var E = new Vector2(1f, 0f); var NW = new Vector2(-0.7071f, 0.7071f);
            return new List<Act>
            {
                new Act { name = "가만히", seconds = 0.8f, guardDist = 30f },
                new Act { name = "서서 걷기", seconds = 1.2f, move = N },
                new Act { name = "걷다 웅크려 걷기", seconds = 2.5f, move = N, crouch = true },
                new Act { name = "웅크려 뒤돌아 남쪽", seconds = 2.5f, move = S, crouch = true },
                new Act { name = "웅크려 동쪽", seconds = 1.5f, move = E, crouch = true },
                new Act { name = "웅크려 북서 대각", seconds = 1.5f, move = NW, crouch = true },
                new Act { name = "웅크려 원 그리기", seconds = 4.0f, move = N, crouch = true, turnRate = 90f },
                new Act { name = "웅크려 멈춤", seconds = 1.2f, crouch = true },
                // 2026-12-13 사용자 지시 "웅크리기랑 앉기 구별": 웅크려 멈춤 = 두 발로 낮춘 대기, 앉기(X) = 한쪽 무릎 꿇기
                new Act { name = "앉기", seconds = 2.0f, crouch = true, sit = true },
                new Act { name = "앉았다 웅크려 출발", seconds = 1.2f, move = N, crouch = true },
                new Act { name = "웅크려 짧게 출발1", seconds = 0.35f, move = N, crouch = true },
                new Act { name = "웅크려 짧게 멈춤1", seconds = 0.35f, crouch = true },
                new Act { name = "웅크려 짧게 출발2", seconds = 0.35f, move = S, crouch = true },
                new Act { name = "웅크려 짧게 멈춤2", seconds = 0.5f, crouch = true },
                new Act { name = "웅크려 멈춤(북)", seconds = 0.9f, move = Vector2.zero, crouch = true },
                new Act { name = "웅크려 멈췄다 옆으로 출발(동)", seconds = 1.0f, move = E, crouch = true },
                new Act { name = "웅크려 멈춤(동)", seconds = 0.9f, crouch = true },
                new Act { name = "웅크려 멈췄다 뒤로 출발(서)", seconds = 1.2f, move = -E, crouch = true },
                new Act { name = "웅크린 채 달리기 입력", seconds = 1.0f, move = S, crouch = true, run = true },
                new Act { name = "일어나 걷기", seconds = 1.0f, move = S },
                // 자동 잠행
                new Act { name = "[경비 근접] 경비 멀리 걷기", seconds = 1.5f, move = N, guardDist = 20f },
                new Act { name = "[경비 근접] 걷는 중 경비 다가옴", seconds = 2.8f, move = S, guardDist = 7f },
                new Act { name = "[경비 근접] 경비 7m 원 걷기", seconds = 3.0f, move = N, turnRate = 90f, guardDist = 7f },
                new Act { name = "[경비 근접] 경계 10.5m(가까이서)", seconds = 2.0f, move = N, guardDist = 10.5f },
                new Act { name = "[경비 근접] 경비 멀어짐", seconds = 3.0f, move = N, guardDist = 16f },
                new Act { name = "[경비 근접] 경계 10.5m(멀리서)", seconds = 2.0f, move = S, guardDist = 10.5f },
                new Act { name = "[경비 근접] 경비 6m 멈춤", seconds = 1.5f, guardDist = 6f },
                new Act { name = "[경비 근접] 경비 6m 달리기", seconds = 1.0f, move = N, run = true, guardDist = 6f },
                new Act { name = "[경비 근접] 달리기 놓고 걷기", seconds = 1.5f, move = S, guardDist = 6f },
                new Act { name = "[경비 근접] 앉기 고정 + 경비 멀어짐", seconds = 2.5f, move = S, crouch = true, guardDist = 20f },
                new Act { name = "[경비 근접] 고정 풀고 걷기", seconds = 1.5f, move = N, guardDist = 20f },
                new Act { name = "멈춤", seconds = 1.0f },
            };
        }

        public static void RunCrouch()
        {
            Run(CrouchWalk());
            autoMode = true;
            TraceActs = "웅크려 뒤돌아,웅크려 동쪽,짧게 출발"; TraceActFrames = 75; // 2026-12-11 원 돌기·멈췄다 옆 출발 발 미끄러짐 진단, 12-13 짧게 출발2(180° 뒤돌아 출발) 추가
        }

        static float NearestGuard()
        {
            float best = 99f; Vector3 p = player.transform.position;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State == GuardState.Alert) continue;
                Vector3 d = g.transform.position - p;
                if (Mathf.Abs(d.y) > 2.5f) continue;
                d.y = 0f; best = Mathf.Min(best, d.magnitude);
            }
            return best;
        }

        static void PinGuard(Act a)
        {
            if (pinned == null) { foreach (var g in GuardAI.All) if (g != null && g.name == "Guard_Yard") pinned = g; }
            if (pinned == null) return;
            float target = a.guardDist > 0f ? a.guardDist : gCur;
            gCur = gCur <= 0f ? target : Mathf.MoveTowards(gCur, target, 5f * Time.deltaTime);
            Vector3 pp = player.transform.position;
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            int bestI = -1; float bestErr = 99f; Vector3 bestP = Vector3.zero;
            for (int i = 0; i < 4; i++)
            {
                if (!UnityEngine.AI.NavMesh.SamplePosition(pp + dirs[i] * gCur, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                Vector3 d = hit.position - pp; float dy = Mathf.Abs(d.y); d.y = 0f;
                float err = Mathf.Abs(d.magnitude - gCur) + (dy > 2f ? 50f : 0f) + (i == pinDir ? 0f : 0.5f); // 같은 방향을 이어 쓴다
                if (err < bestErr) { bestErr = err; bestI = i; bestP = hit.position; }
            }
            if (bestI < 0) return;
            pinDir = bestI;
            var ag = pinned.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (ag != null && ag.enabled) ag.Warp(bestP);
        }

        static void CheckAuto(Act a, Vector2 mv)
        {
            float dt = Time.deltaTime; if (dt <= 0f) return;
            float dN = NearestGuard();
            bool c = player.IsCrouching;
            float crouchAnim = anim != null ? anim.GetFloat("Crouch") : 0f;
            if (Frame > 8 && c != lastCrouch)
            {
                crouchChanges++;
                float gap = Time.time - lastChangeT;
                if (gap < 0.6f) Flag("웅크림 깜빡임", gap, $"경비 {dN:0.0}m");
                lastChangeT = Time.time;
                log.AppendLine($"t={Time.time:0.00} 자세 → {(c ? "웅크림" : "섬")} (경비 {dN:0.0}m, 키 {a.crouch}, 달리기 {a.run})");
                EndTrans();
                transT0 = Time.time; transDown = c; transAct = a.name;
            }
            if (transT0 >= 0f && anim != null)
            {
                transSamples.Add(new Vector2(Time.time - transT0, anim.GetBoneTransform(HumanBodyBones.Hips).position.y - player.transform.position.y));
                if (Time.time - transT0 > 1.2f) EndTrans();
            }
            lastCrouch = c;
            crouchSince = c ? crouchSince + dt : 0f; standSince = c ? 0f : standSince + dt;
            // 판정
            nearT = dN < 8.5f ? nearT + dt : 0f;
            bool settled = Time.time - actStart > 0.1f; // 단계가 바뀐 첫 프레임은 입력이 한 프레임 늦게 반영된다
            // 2026-12-13 자동 잠행을 없앴다: 키(앉기)를 누르지 않았으면 경비가 가까워도 서 있어야 한다
            if (c && !a.crouch && !a.sit && Time.time - actStart > 0.3f) Flag("키 없이 앉음", dN, "");
            if (a.run && !a.crouch && c && Time.time - actStart > 0.2f) Flag("달리는데 웅크림", dN, "");
            if (a.crouch && !c && Time.time - actStart > 0.1f) Flag("웅크림 키인데 섬", dN, "");
            if (crouchSince > 0.6f && crouchAnim < 0.8f) Flag("웅크렸는데 동작은 서 있음", crouchAnim, "");
            if (standSince > 0.6f && crouchAnim > 0.2f) Flag("섰는데 동작은 웅크림", crouchAnim, "");
            // 통계(속도가 붙은 뒤의 이동 구간만)
            float speed = player.PlanarVelocity.magnitude;
            float hips = anim.GetBoneTransform(HumanBodyBones.Hips).position.y - player.transform.position.y;
            if (mv.sqrMagnitude > 0.1f && Time.time - actStart > 0.6f && a.turnRate == 0f)
            {
                if (c && crouchSince > 0.6f) { crouchMoveSpeed += speed; crouchMoveHips += hips; crouchMoveN++; crouchSpeedMin = Mathf.Min(crouchSpeedMin, speed); }
                else if (!c && standSince > 0.6f && !a.run) { standMoveHips += hips; standMoveN++; }
            }
            if (c && crouchSince > 0.6f && mv.sqrMagnitude > 0.1f && a.turnRate == 0f && Time.time - actStart > 0.5f && anim != null)
            {
                if (armAct != a.name) { FlushArm(); armAct = a.name; }
                Transform hp = anim.GetBoneTransform(HumanBodyBones.Hips), ch = anim.GetBoneTransform(HumanBodyBones.Chest);
                if (hp != null && ch != null)
                {
                    Vector3 dn = (hp.position - ch.position).normalized, rt = player.transform.right;
                    float la = ArmFwd(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, rt, dn), ra = ArmFwd(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, rt, dn);
                    armLMin = Mathf.Min(armLMin, la); armLMax = Mathf.Max(armLMax, la); armRMin = Mathf.Min(armRMin, ra); armRMax = Mathf.Max(armRMax, ra); armN++;
                    var cp = player.GetComponentInChildren<CharacterProceduralPose>();
                    if (cp != null) { clipLMin = Mathf.Min(clipLMin, cp.ClipArmL); clipLMax = Mathf.Max(clipLMax, cp.ClipArmL); clipRMin = Mathf.Min(clipRMin, cp.ClipArmR); clipRMax = Mathf.Max(clipRMax, cp.ClipArmR); }
                }
            }
            else if (armAct != "" && armAct != a.name) FlushArm();
            LegShape(a, mv, c);
        }

        static void LegShape(Act a, Vector2 mv, bool c)
        {
            if (anim == null || Time.time - actStart < 0.5f) return;
            Transform H = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform[] up = { anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), anim.GetBoneTransform(HumanBodyBones.RightUpperLeg) };
            Transform[] lo = { anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg), anim.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
            Transform[] ft = { anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
            if (H == null || up[0] == null || up[1] == null || lo[0] == null || lo[1] == null || ft[0] == null || ft[1] == null) return;
            // 골반 틀: 오른쪽 = 두 고관절을 잇는 방향(수평), 위 = 세계 위, 앞 = 몸 앞
            Vector3 hR = up[1].position - up[0].position; hR.y = 0f; float hipW = hR.magnitude; if (hipW < 1e-3f) return; hR /= hipW;
            Vector3 hU = Vector3.up, hF = Vector3.Cross(hR, hU);
            if (Vector3.Dot(hF, player.transform.forward) < 0f) hF = -hF;
            string key = !c ? (mv.sqrMagnitude > 0.1f ? (a.run ? "서서 달리기" : "서서 걷기") : "서서 대기")
                            : (mv.sqrMagnitude > 0.1f ? (a.turnRate != 0f ? "웅크려 돌기" : "웅크려 걷기") : "웅크려 대기");
            if (!legStats.TryGetValue(key, out var st)) legStats[key] = st = new LegStat();
            float flexS = 0f, abdS = 0f, koS = 0f;
            for (int s2 = 0; s2 < 2; s2++)
            {
                Vector3 outDir = s2 == 0 ? -hR : hR;
                Vector3 d = (lo[s2].position - up[s2].position).normalized;
                float flex = Mathf.Atan2(Vector3.Dot(d, hF), -Vector3.Dot(d, hU)) * Mathf.Rad2Deg;
                float abd = Mathf.Asin(Mathf.Clamp(Vector3.Dot(d, outDir), -1f, 1f)) * Mathf.Rad2Deg;
                float kneeOut = Vector3.Dot(lo[s2].position - ft[s2].position, outDir); // + 무릎이 발목보다 바깥
                flexS += flex; abdS += abd; koS += kneeOut;
                st.abdMax = Mathf.Max(st.abdMax, abd); st.kneeOutMax = Mathf.Max(st.kneeOutMax, kneeOut);
            }
            float width = Vector3.Dot(ft[1].position - ft[0].position, hR) / hipW;
            st.flex += flexS * 0.5f; st.abd += abdS * 0.5f; st.kneeOut += koS * 0.5f; st.width += width; st.widthMax = Mathf.Max(st.widthMax, width);
            st.hipH += H.position.y - player.transform.position.y; st.n++;
            Vector3 hr3 = up[1].position - up[0].position;
            float pyaw = Mathf.Abs(Vector3.SignedAngle(player.transform.right, hR, Vector3.up));
            float proll = Mathf.Abs(Mathf.Asin(Mathf.Clamp(hr3.normalized.y, -1f, 1f)) * Mathf.Rad2Deg);
            st.yaw += pyaw; st.roll += proll; st.yawMax = Mathf.Max(st.yawMax, pyaw); st.rollMax = Mathf.Max(st.rollMax, proll);
            for (int s4 = 0; s4 < 2; s4++)
            {
                Transform tb = anim.GetBoneTransform(s4 == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                if (tb != null) st.toeLow = Mathf.Min(st.toeLow, tb.position.y - player.transform.position.y);
            }
            for (int s3 = 0; s3 < 2; s3++)
            {
                float g0 = player.transform.position.y, kh = lo[s3].position.y - g0;
                if (kh < st.kneeLow)
                {
                    st.kneeLow = kh;
                    Vector3 th = lo[s3].position - up[s3].position, sh = ft[s3].position - lo[s3].position;
                    Transform toe = anim.GetBoneTransform(s3 == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                    float phi = Mathf.Atan2(Vector3.Dot(th, player.transform.forward), -th.y) * Mathf.Rad2Deg;
                    st.lowWhy = $"F{Frame} {(s3 == 0 ? "왼" : "오른")} 무릎 {kh:0.00} 발목 {ft[s3].position.y - g0:0.00} 발끝 {(toe != null ? toe.position.y - g0 : -1f):0.00} 반대 발목 {ft[1 - s3].position.y - g0:0.00} 허벅지 앞 {phi:0}° 무릎 굽힘 {Vector3.Angle(th, sh):0}° 발목 앞뒤 {Vector3.Dot(ft[s3].position - up[s3].position, player.transform.forward):0.00} [{a.name}]";
                }
            }
            // 자세 사진(앞·옆·뒤): 단계마다 한 번, 0.9초쯤
            bool still = autoMode && (a.name == "웅크려 멈춤" || a.name == "앉기");
            if (!legShots.Contains(a.name) && Time.time - actStart > (still ? 1.1f : 0.9f) && (still || a.name == "서서 걷기" || a.name == "걷다 웅크려 걷기" || a.name == "웅크려 동쪽" || a.name == "웅크려 원 그리기"))
            {
                legShots.Add(a.name);
                string tag = a.name == "서서 걷기" ? "stand_walk" : a.name == "걷다 웅크려 걷기" ? "crouch_walk" : a.name == "웅크려 동쪽" ? "crouch_walk_e"
                    : a.name == "웅크려 멈춤" ? "crouch_idle" : a.name == "앉기" ? "sit" : "crouch_turn";
                if (still) log.AppendLine($"t={Time.time:0.00} {a.name}: 앉음 {player.IsSitting} 키 {player.CurrentHeight:0.00} 골반 {(anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips).position.y - player.transform.position.y : -1f):0.00} Crouch {(anim != null ? anim.GetFloat("Crouch") : -1f):0.00}");
                log.AppendLine($"t={Time.time:0.00} 자세 사진 {LegShotPrefix}_{tag}: " + ShadowProtocolPoseShot.Take($"{LegShotPrefix}_{tag}", 2.6f, 640, c ? 0.5f : 0.9f).Replace("\n", " "));
            }
        }

        // ---- 걸음·웅크림 자세 실측(2026-12-22): 진행 방향 옆 축의 두 발 간격, 디딘 다리 무릎, 팔 흔들림, 상체 숙임, 머리 꼭대기 ----
        class GaitStat { public int n, stN; public double gap, stKnee, hips, lean, kneeUnder, head; public float gapMax = -9f, stKneeMax, headMax, aLMin = 999f, aLMax = -999f, aRMin = 999f, aRMax = -999f, hipMin = 9f, hipMax; public double cov, sL, sR, vA, vS; }
        static readonly Dictionary<string, GaitStat> gaitStats = new Dictionary<string, GaitStat>();
        static float mGap, mKneeL, mKneeR, mLean, mHead, mSag;
        static void MeasureGait(Act a, Vector2 mv, float dt, float ground, float lToeH, float rToeH, float armL, float armR, bool busy)
        {
            Transform T(HumanBodyBones b) => anim.GetBoneTransform(b);
            Vector3 rt = player.transform.right, fw = player.transform.forward;
            Vector3 lf = T(HumanBodyBones.LeftFoot).position, rf = T(HumanBodyBones.RightFoot).position;
            mGap = Vector3.Dot(rf - lf, rt); mSag = Vector3.Dot(rf - lf, fw);
            float Knee(HumanBodyBones u, HumanBodyBones l, Vector3 ank) => Vector3.Angle(T(l).position - T(u).position, ank - T(l).position);
            mKneeL = Knee(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, lf); mKneeR = Knee(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, rf);
            Vector3 hp = T(HumanBodyBones.Hips).position, tr = T(HumanBodyBones.Neck).position - hp;
            mLean = Mathf.Atan2(Vector3.Dot(tr, fw), tr.y) * Mathf.Rad2Deg;
            mHead = T(HumanBodyBones.Head).position.y - ground;
            if (busy || Time.time - actStart < 0.6f) return;
            bool c = player.IsCrouching, m = mv.sqrMagnitude > 0.1f;
            string key = c ? (m ? "웅크려 걷기" : "웅크려 멈춤") : m ? (a.run ? "달리기" : "걷기") : "서서 멈춤";
            if (!gaitStats.TryGetValue(key, out var g)) gaitStats[key] = g = new GaitStat();
            g.n++; g.gap += mGap; g.gapMax = Mathf.Max(g.gapMax, mGap); g.hips += hp.y - ground; g.hipMin = Mathf.Min(g.hipMin, hp.y - ground); g.hipMax = Mathf.Max(g.hipMax, hp.y - ground);
            g.lean += mLean; g.head += mHead; g.headMax = Mathf.Max(g.headMax, mHead);
            g.kneeUnder += hp.y - Mathf.Max(T(HumanBodyBones.LeftLowerLeg).position.y, T(HumanBodyBones.RightLowerLeg).position.y);
            for (int i = 0; i < 2; i++)
            {
                // 디딘 다리: 발끝이 바닥 2cm 안이고 발목이 골반 앞 10cm ~ 뒤 15cm(몸이 그 다리 위를 지나는 동안)
                float h = i == 0 ? lToeH : rToeH, x = Vector3.Dot((i == 0 ? lf : rf) - hp, fw), k = i == 0 ? mKneeL : mKneeR;
                if (h < 0.02f && x < 0.10f && x > -0.15f) { g.stN++; g.stKnee += k; g.stKneeMax = Mathf.Max(g.stKneeMax, k); }
            }
            g.aLMin = Mathf.Min(g.aLMin, armL); g.aLMax = Mathf.Max(g.aLMax, armL); g.aRMin = Mathf.Min(g.aRMin, armR); g.aRMax = Mathf.Max(g.aRMax, armR);
            double da = armL - armR; g.sL += da; g.sR += mSag; g.cov += da * mSag; g.vA += da * da; g.vS += mSag * mSag;
        }
        static string GaitSummary()
        {
            var sb = new StringBuilder("[걸음 실측] 단계 시작 0.6초 뒤부터\n");
            foreach (var kv in gaitStats)
            {
                var g = kv.Value; if (g.n == 0) continue;
                double r = (g.cov - g.sL * g.sR / g.n) / System.Math.Sqrt(System.Math.Max(1e-9, (g.vA - g.sL * g.sL / g.n) * (g.vS - g.sR * g.sR / g.n)));
                sb.AppendLine($"  {kv.Key}: 두 발 좌우 간격 평균 {g.gap / g.n * 100:0.0} 최대 {g.gapMax * 100:0.0}cm · 디딘 무릎 굽힘 평균 {(g.stN > 0 ? g.stKnee / g.stN : -1):0} 최대 {g.stKneeMax:0}° · 골반 평균 {g.hips / g.n:0.00} ({g.hipMin:0.00}~{g.hipMax:0.00})m, 높은 무릎보다 {g.kneeUnder / g.n * 100:0}cm 위 · 상체 숙임 {g.lean / g.n:0}° · 머리 뼈 평균 {g.head / g.n:0.00} 최대 {g.headMax:0.00}m · 팔 왼 {g.aLMin:0}~{g.aLMax:0}° 오른 {g.aRMin:0}~{g.aRMax:0}° · 팔과 반대 발 맞음 {r:0.00} ({g.n}프레임)");
            }
            return sb.ToString();
        }

        static string LegSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[다리 모양] 골반 기준 허벅지 굽힘·벌림(°), 무릎이 발목보다 바깥(cm), 두 발 간격 ÷ 고관절 간격, 골반 높이(m)");
            foreach (var kv in legStats)
            {
                var t = kv.Value; if (t.n == 0) continue;
                sb.AppendLine($"  {kv.Key}: 굽힘 {t.flex / t.n:0} · 벌림 평균 {t.abd / t.n:0.0} 최대 {t.abdMax:0.0} · 무릎 바깥 평균 {t.kneeOut / t.n * 100:0.0} 최대 {t.kneeOutMax * 100:0.0} · 발 간격 평균 {t.width / t.n:0.00} 최대 {t.widthMax:0.00} · 골반 {t.hipH / t.n:0.00} · 골반 돌림 평균 {t.yaw / t.n:0.0} 최대 {t.yawMax:0.0} · 기울기 평균 {t.roll / t.n:0.0} 최대 {t.rollMax:0.0} · 무릎 최저 {t.kneeLow:0.00}m · 발끝 뼈 최저 {t.toeLow:0.00}m ({t.n}프레임)");
                if (t.lowWhy != "") sb.AppendLine("      무릎 최저 순간: " + t.lowWhy);
            }
            return sb.ToString();
        }

        static string AutoSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[웅크려 걷기] 자세 바뀜 {crouchChanges}회");
            EndTrans();
            if (transLines.Count > 0) { sb.AppendLine("[웅크림 전환 시간] 골반 높이 10→90%"); foreach (var l in transLines) sb.AppendLine(l); }
            FlushArm();
            if (armLines.Count > 0) { sb.AppendLine("[웅크려 걷기 팔 흔들림] 몸통 기준 위팔 앞뒤 각(+앞)"); foreach (var l in armLines) sb.AppendLine(l); }
            if (crouchMoveN > 0) sb.AppendLine($"  웅크려 걷는 속도 평균 {crouchMoveSpeed / crouchMoveN:0.00} m/s(설정 {player.crouchSpeed:0.00}), 최저 {crouchSpeedMin:0.00} · 골반 높이 평균 {crouchMoveHips / crouchMoveN:0.000} m ({crouchMoveN}프레임)");
            if (standMoveN > 0) sb.AppendLine($"  서서 걷는 골반 높이 평균 {standMoveHips / standMoveN:0.000} m ({standMoveN}프레임)");
            return sb.ToString();
        }

        public static void Run(List<Act> seq = null)
        {
            CharacterProceduralPose.ForceRawOff = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-varco-raw-off") >= 0;
            Csv.Clear(); csvPrevOk = false;
            startPos = null; camCheck = seq == null; camT0 = -1f; camInfo = "";
            acts = seq ?? Default();
            idx = 0; Frame = 0; started = false; holding = false; actStart = -1f;
            lastHipsY = float.NaN; lastYaw = float.NaN; stuckTime = 0f; lContact = rContact = 0; ankleH = -1f;
            Issues.Clear(); counts.Clear(); worst.Clear(); Trace.Clear();
            autoMode = false; pinned = null; pinDir = 0; gCur = 0f; lastChangeT = -10f; nearT = farT = crouchSince = standSince = 0f; lastCrouch = false; crouchChanges = 0;
            crouchMoveSpeed = crouchMoveHips = standMoveHips = 0; crouchMoveN = standMoveN = 0; crouchSpeedMin = 99f;
            gaitStats.Clear(); legStats.Clear(); legShots.Clear(); transLines.Clear(); transSamples.Clear(); transT0 = -1f; armLines.Clear(); armN = 0; armAct = ""; armLMin = armRMin = 999f; armLMax = armRMax = -999f;
            log = new StringBuilder();
            player = null; anim = null; handSmr = null; vertClass = null; bodyTris = null;
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
        }

        public static void Resume() { holding = false; PauseAtFrame = -1; }

        /// <summary>프레임별 원자료(CSV). Stop에서 Captures/gait_&lt;시험&gt;_&lt;raw|fix&gt;.csv로 쓴다</summary>
        public static readonly StringBuilder Csv = new StringBuilder();
        static readonly Vector3[] csvPrev = new Vector3[4]; static bool csvPrevOk; static float lastHandPen;

        static void Stop()
        {
            Running = false;
            if (Csv.Length > 0)
            {
                string tag = (autoMode ? "sitwalk" : acts != null && acts.Count > 25 ? "human" : "probe") + (CharacterProceduralPose.ForceRawOff ? "_fix" : "_raw");
                string path = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, "Captures", "gait_" + tag + ".csv");
                System.IO.File.WriteAllText(path, Csv.ToString());
                Debug.Log("[HumanProbe] 원자료 " + path);
                Csv.Clear(); csvPrevOk = false;
            }
            EditorApplication.update -= Tick;
            if (player != null) { player.VirtualMove = Vector2.zero; player.VirtualRun = false; player.VirtualCrouch = false; player.VirtualSit = false; }
            var sb = new StringBuilder();
            sb.AppendLine($"[사람처럼 시험] 프레임 {Frame}, 단계 {idx}/{acts.Count}");
            if (legStats.Count > 0) sb.Append(LegSummary());
            if (gaitStats.Count > 0) sb.Append(GaitSummary());
            if (camInfo.Length > 0) sb.AppendLine("[두 손 사진기] " + camInfo);
            if (autoMode && player != null) { sb.Append(AutoSummary()); GuardAI.IgnorePlayer = false; autoMode = false; TraceFrom = TraceTo = -1; TraceActs = ""; }
            if (counts.Count == 0) sb.AppendLine("이상 없음");
            foreach (var kv in counts) sb.AppendLine($"  {kv.Key}: {kv.Value}프레임 (최악 {worst[kv.Key]:0.00})");
            sb.AppendLine("--- 이상 프레임(앞 60개) ---");
            for (int i = 0; i < Issues.Count && i < 60; i++) sb.AppendLine(Issues[i]);
            sb.AppendLine("--- 진행 ---");
            sb.Append(log);
            if (Trace.Length > 0) { sb.AppendLine("--- 추적 ---"); sb.Append(Trace); }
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

        /// <summary>프레임마다 진행 전에 부른다(영상 녹화용)</summary>
        public static System.Action BeforeStep;
        /// <summary>지금 하는 동작 이름(돌기 시험 기록용, 2026-12-14)</summary>
        public static string CurrentActName => acts != null && acts.Count > 0 ? acts[Mathf.Min(idx, acts.Count - 1)].name : "";

        // ---- 물건 쥔 손 점검 도구(2026-12-22) ----
        /// <summary>사진기 · 점토 통을 든 손만 본다(몇 초)</summary>
        public static void RunHands() { Run(new List<Act> { new Act { name = "서 있기", seconds = 0.6f } }); camCheck = true; }

        /// <summary>손 확대 사진(Captures/hands/): 게임 카메라의 화면 설정을 그대로 쓰고, 어두운 곳에서도 손가락이 보이게 시험용 등 하나를 카메라 옆에 둔다</summary>
        public static void HandShot(string name, Vector3 from, Vector3 look, float fov = 32f)
        {
            string dir = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, "Captures", "hands"); System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("HandShotCam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = fov; cam.nearClipPlane = 0.02f;
            var hd = Camera.main != null ? Camera.main.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>() : null;
            if (hd != null) hd.CopyTo(go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>());
            go.transform.position = from; go.transform.LookAt(look);
            var lg = new GameObject("HandShotLight"); lg.transform.position = from + go.transform.right * 0.35f + Vector3.up * 0.35f;
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 4f; l.shadows = LightShadows.None; l.lightUnit = UnityEngine.Rendering.LightUnit.Candela; l.intensity = 3f;
            var lh = lg.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(); if (lh == null) lh = lg.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(); lh.affectsVolumetric = false;
            var rt = new RenderTexture(900, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            for (int k = 0; k < 6; k++) cam.Render(); // 노출이 자리 잡게
            var prev = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(900, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 900, 900), 0, 0); tex.Apply(); RenderTexture.active = prev; cam.targetTexture = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
            Object.DestroyImmediate(go); Object.DestroyImmediate(lg); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }

        /// <summary>
        /// 관절 둘레가 원래(바인드 자세)의 몇 배인가: 관절 앞 10cm ~ 뒤 4cm를 1cm씩 잘라 단면 크기(꼭짓점 퍼짐)를 비교한 가장 작은 값. 0.8 아래면 꼬여 가늘어진 것이다.
        /// </summary>
        public static string ArmGirth(Transform root)
        {
            var sb = new StringBuilder("둘레비(원래=1)");
            SkinnedMeshRenderer s = null; int count = 0;
            foreach (var x in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (x.enabled && x.sharedMesh != null && x.sharedMesh.vertexCount > count && System.Array.FindIndex(x.bones, b => b != null && b.name.EndsWith("RightHand")) >= 0) { s = x; count = x.sharedMesh.vertexCount; }
            if (s == null || !s.sharedMesh.isReadable) return sb + ": 메시를 못 읽음";
            var baked = new Mesh(); s.BakeMesh(baked, true); var now = baked.vertices; var v = s.sharedMesh.vertices; var bw = s.sharedMesh.boneWeights; var bp = s.sharedMesh.bindposes; var bones = s.bones;
            int Find(string n) => System.Array.FindIndex(bones, b => b != null && (b.name == n || b.name.EndsWith(":" + n)));
            foreach (var side in new[] { "Right", "Left" })
                foreach (var (a, c, label) in new[] { ("Arm", "ForeArm", "팔꿈치"), ("ForeArm", "Hand", "손목") })
                {
                    int ia = Find(side + a), ic = Find(side + c); if (ia < 0 || ic < 0) continue;
                    var set = new bool[bones.Length]; for (int i = 0; i < bones.Length; i++) set[i] = i == ia || (bones[i] != null && bones[i].IsChildOf(bones[ic]));
                    Vector3 pa = bp[ia].inverse.GetColumn(3), pc = bp[ic].inverse.GetColumn(3), ax = (pc - pa).normalized; float unit = (pc - pa).magnitude / Mathf.Max(1e-4f, (bones[ic].position - bones[ia].position).magnitude); // 메시 단위/m
                    float min = 9f; int at = 0;
                    for (int q = -10; q < 4; q++)
                    {
                        var pick = new List<int>();
                        for (int i = 0; i < v.Length; i++)
                        {
                            float d = Vector3.Dot(v[i] - pc, ax) / unit; if (d <= q * 0.01f || d > q * 0.01f + 0.012f) continue;
                            var w = bw[i]; float k = (set[w.boneIndex0] ? w.weight0 : 0f) + (set[w.boneIndex1] ? w.weight1 : 0f) + (set[w.boneIndex2] ? w.weight2 : 0f) + (set[w.boneIndex3] ? w.weight3 : 0f);
                            if (k > 0.8f) pick.Add(i);
                        }
                        if (pick.Count < 8) continue;
                        float r = Mathf.Pow(Section(now, pick) * Mathf.Pow(unit, 4f) / Section(v, pick), 0.25f); if (r < min) { min = r; at = q; }
                    }
                    sb.Append($" · {(side == "Right" ? "오른" : "왼")} {label} {min:0.00}({at}cm)");
                }
            Object.DestroyImmediate(baked);
            return sb.ToString();
        }
        /// <summary>점들이 퍼진 정도(공분산의 둘째 불변량 = 단면 두 축 분산의 곱)</summary>
        static float Section(Vector3[] p, List<int> pick)
        {
            Vector3 m = Vector3.zero; foreach (int i in pick) m += p[i]; m /= pick.Count;
            double xx = 0, yy = 0, zz = 0, xy = 0, yz = 0, zx = 0;
            foreach (int i in pick) { Vector3 d = p[i] - m; xx += d.x * d.x; yy += d.y * d.y; zz += d.z * d.z; xy += d.x * d.y; yz += d.y * d.z; zx += d.z * d.x; }
            double n = pick.Count; return (float)((xx * yy - xy * xy + yy * zz - yz * yz + zz * xx - zx * zx) / (n * n) * 1e6);
        }

        // ---- 두 손 사진기 자세 점검(2026-12-22): 19단계 끝에 제자리에서 사진기를 들어 보고 앞·옆·뒤로 찍는다(사흘 밤 시험은 6분이라) ----
        static bool camCheck; static float camT0 = -1f; static bool camShot; static GameObject camHeld; static ShadowProtocol.Chapters.PlayerReach camReach; static string camInfo = ""; static GameObject tinHeld; static bool tinShot = true;
        static void CamBegin()
        {
            player.VirtualMove = Vector2.zero; player.VirtualRun = player.VirtualCrouch = false; camShot = false; camInfo = "";
        }
        static bool CamStep()
        {
            float t = Time.time - camT0;
            player.VirtualMove = Vector2.zero;
            if (t > 0.9f && camReach == null)
            {
                var pre = Resources.Load<GameObject>("NightProps/NP_HeldCam");
                if (pre == null) { camInfo = "사진기 모델 없음"; camT0 = -1f; return true; }
                camHeld = Object.Instantiate(pre);
                camReach = player.GetComponent<ShadowProtocol.Chapters.PlayerReach>(); if (camReach == null) camReach = player.gameObject.AddComponent<ShadowProtocol.Chapters.PlayerReach>();
                camReach.Begin(player.transform.position + player.transform.forward * 1.2f + Vector3.up * 1.35f, true, camHeld.transform);
            }
            if (!camShot && t > 1.12f && t < 1.16f) ShadowProtocolPoseShot.Take("campose_raise", 1.6f, 640, 1.3f);
            if (!camShot && t > 1.7f)
            {
                camShot = true;
                ShadowProtocolPoseShot.Take("campose", 1.6f, 800, 1.3f); ShadowProtocolPoseShot.Take("campose_near", 0.75f, 900, 1.5f);
                camInfo = $"{camReach.GripInfo} · 손목 오른 {camReach.WristR:0}° 왼 {camReach.WristL:0}° · {ArmGirth(player.transform)}";
                Vector3 p = camHeld.transform.position, f = player.transform.forward, r = player.transform.right, u = Vector3.up;
                HandShot("cam_front", p + f * 0.5f + u * 0.08f, p); HandShot("cam_left", p - r * 0.5f + u * 0.12f, p - f * 0.08f - u * 0.03f);
                HandShot("cam_right", p + r * 0.5f + u * 0.05f, p - f * 0.08f - u * 0.03f); HandShot("cam_back", p - r * 0.36f - f * 0.34f + u * 0.26f, p, 40f);
            }
            if (t > 1.75f && camShot && tinHeld == null)
            {   // 이어서 점토 통(오른손)
                var tin = Resources.Load<GameObject>("NightProps/NP_HeldTin"); if (tin == null) { t = 9f; tinShot = true; }
                else { Object.DestroyImmediate(camHeld); camHeld = null; tinHeld = Object.Instantiate(tin); tinShot = false; camReach.Begin(player.transform.position + player.transform.forward * 0.62f + Vector3.up * 1.36f, false, tinHeld.transform); }
            }
            if (!tinShot && t > 2.5f)
            {
                tinShot = true; camInfo += "\n[점토 통] " + ArmGirth(player.transform);
                Vector3 p = tinHeld.transform.position, f = player.transform.forward, r = player.transform.right;
                HandShot("tin_left", p - r * 0.45f + Vector3.up * 0.2f, p - f * 0.05f); HandShot("tin_right", p + r * 0.5f + Vector3.up * 0.12f, p - f * 0.08f);
            }
            if (t < 2.6f) return false;
            Object.DestroyImmediate(tinHeld); tinHeld = null;
            Object.DestroyImmediate(camReach); camReach = null; Object.DestroyImmediate(camHeld); camHeld = null; camT0 = -1f;
            return true;
        }

        static void Step()
        {
            BeforeStep?.Invoke();
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (player == null) { player = Object.FindAnyObjectByType<PlayerController>(); if (player != null) { tools = player.GetComponent<PlayerTools>(); anim = player.GetComponentInChildren<Animator>(); } }
            if (player == null) return;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return; }
            if (gm.CurrentResult != GameManager.Result.Playing) { log.AppendLine($"t={Time.time:0.0} 임무 종료: {gm.CurrentResult} ({gm.CaughtBy})"); Stop(); return; }
            player.UseVirtualInput = true;
            player.VirtualMoveIsWorld = true;
            if (startPos.HasValue)
            {
                var cc = player.GetComponent<CharacterController>();
                cc.enabled = false; player.transform.SetPositionAndRotation(startPos.Value, Quaternion.Euler(0f, startYaw, 0f)); cc.enabled = true;
                player.ResetMotion(); Physics.SyncTransforms(); startPos = null; return;
            }
            if (actStart < 0f) { actStart = Time.time; log.AppendLine($"t={Time.time:0.0} ▶ {acts[0].name}"); }
            if (camT0 >= 0f) { if (CamStep()) Stop(); return; }
            var a = acts[idx];
            if (Time.time - actStart >= a.seconds)
            {
                idx++; actStart = Time.time;
                if (idx >= acts.Count)
                {
                    if (camCheck) { idx = acts.Count - 1; camCheck = false; camT0 = Time.time; CamBegin(); }
                    else { Stop(); return; }
                }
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
            player.VirtualSit = a.sit;
            if (autoMode) { GuardAI.IgnorePlayer = true; PinGuard(a); }
            if (a.action) { var pk = player.GetComponent<ParkourController>(); if (pk != null && !pk.Busy && pk.TryAction()) log.AppendLine($"t={Time.time:0.00} 동작 시작 @ {player.transform.position.x:0.0},{player.transform.position.z:0.0} 속도 {player.PlanarVelocity.magnitude:0.0}"); }
            if (a.takedown && tools != null && !tools.InTakedown) tools.TryTakedown();
            Check(mv);
            if (autoMode) CheckAuto(a, mv);
        }

        /// <summary>그 위치 아래 실제 바닥 높이(플레이어·경비 충돌체 제외). 못 찾으면 fallback</summary>
        static float GroundAt(Vector3 at, float fallback)
        {
            var self = player.GetComponentsInChildren<Collider>();
            float best = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 0.6f, Vector3.down, 1.4f, ~0, QueryTriggerInteraction.Ignore))
            {
                bool mine = false; foreach (var c in self) if (c == hit.collider) mine = true;
                if (!mine && hit.collider.GetComponentInParent<GuardAI>() == null && hit.point.y > best) best = hit.point.y;
            }
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        public static string DbgHandPen = "";
        static int[] bodyTris;
        static Mesh bakeBuf;

        static Vector3 ClosestOnTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cpv = p - c; float d5 = Vector3.Dot(ab, cpv), d6 = Vector3.Dot(ac, cpv);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }
        static int[] vertClass; // 0 몸, 1 손(손바닥), 2 제외(팔), 3 손가락
        /// <summary>켜면 손가락 꼭짓점도 손으로 잰다(손 확대 시험용). 끄면 전과 같이 손바닥만</summary>
        public static bool HandPenFingers;
        static SkinnedMeshRenderer handSmr;

        /// <summary>손 꼭짓점이 몸(팔 제외) 표면 안으로 들어간 최대 깊이(m). 가장 가까운 몸 꼭짓점의 법선 기준.</summary>
        public static float HandPenetration(PlayerController pc)
        {
            var an = pc.GetComponentInChildren<Animator>();
            if (handSmr != null && vertClass != null && handSmr.sharedMesh != null && handSmr.sharedMesh.vertexCount != vertClass.Length) { handSmr = null; bodyTris = null; } // 손 모델을 바꿔 끼운 뒤(HeroHands)에는 다시 센다
            if (handSmr == null || vertClass == null)
            {
                handSmr = null;
                foreach (var s in pc.GetComponentsInChildren<SkinnedMeshRenderer>()) if (s.enabled && s.gameObject.activeInHierarchy && s.sharedMesh != null && s.sharedMesh.isReadable) { handSmr = s; break; }
                if (handSmr == null || an == null) return 0f;
                var bones = handSmr.bones; var bw = handSmr.sharedMesh.boneWeights;
                int Idx(HumanBodyBones h) { var t = an.GetBoneTransform(h); return t == null ? -2 : System.Array.IndexOf(bones, t); }
                var hand = new HashSet<int> { Idx(HumanBodyBones.LeftHand), Idx(HumanBodyBones.RightHand) };
                // 2026-12-26 손가락 뼈에 실린 꼭짓점은 「몸」에서 뺀다(전에는 몸으로 세어, 굽힌 손가락이 제 손바닥에 닿으면 파고듦 2.5cm로 잘못 셌다). HandPenFingers를 켜면 손가락도 손으로 잰다
                var finger = new HashSet<int>(); { Transform lhT = an.GetBoneTransform(HumanBodyBones.LeftHand), rhT = an.GetBoneTransform(HumanBodyBones.RightHand); for (int k = 0; k < bones.Length; k++) if (bones[k] != null && !hand.Contains(k) && ((lhT != null && bones[k].IsChildOf(lhT)) || (rhT != null && bones[k].IsChildOf(rhT)))) finger.Add(k); }
                var arm = new HashSet<int> { Idx(HumanBodyBones.LeftUpperArm), Idx(HumanBodyBones.RightUpperArm), Idx(HumanBodyBones.LeftLowerArm), Idx(HumanBodyBones.RightLowerArm),
                                             Idx(HumanBodyBones.LeftShoulder), Idx(HumanBodyBones.RightShoulder) };
                vertClass = new int[bw.Length];
                for (int i = 0; i < bw.Length; i++)
                {
                    int b = bw[i].boneIndex0;
                    bool anyArm = arm.Contains(b) || hand.Contains(b) || (bw[i].weight1 > 0.2f && (arm.Contains(bw[i].boneIndex1) || hand.Contains(bw[i].boneIndex1)));
                    vertClass[i] = hand.Contains(b) && bw[i].weight0 > 0.9f ? 1 : finger.Contains(b) ? (bw[i].weight0 > 0.9f ? 3 : 2) : anyArm || (bw[i].weight1 > 0.2f && finger.Contains(bw[i].boneIndex1)) ? 2 : 0;
                }
            }
            if (bakeBuf == null) bakeBuf = new Mesh();
            handSmr.BakeMesh(bakeBuf, true);
            var v = bakeBuf.vertices; var n = bakeBuf.normals;
            if (v.Length != vertClass.Length) return 0f;
            // 몸 꼭짓점 3cm 격자
            const float cell = 0.03f;
            var grid = new Dictionary<long, List<int>>();
            long Key(int x, int y, int z) => ((long)(x + 4096) << 26) | ((long)(y + 4096) << 13) | (long)(z + 4096);
            for (int i = 0; i < v.Length; i++)
            {
                if (vertClass[i] != 0) continue;
                long k = Key(Mathf.FloorToInt(v[i].x / cell), Mathf.FloorToInt(v[i].y / cell), Mathf.FloorToInt(v[i].z / cell));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(i);
            }
            // 몸 삼각형(세 꼭짓점 모두 몸)을 무게중심 격자에 — 가장 가까운 "면"과 그 면 법선으로 안팎을 정한다
            // (꼭짓점 법선 방식은 줄인 메시의 넓은 꼭짓점 간격 때문에 1~3cm 오판이 났다)
            if (bodyTris == null)
            {
                var tri = handSmr.sharedMesh.triangles; var list = new List<int>();
                for (int t = 0; t < tri.Length; t += 3) if (vertClass[tri[t]] == 0 && vertClass[tri[t + 1]] == 0 && vertClass[tri[t + 2]] == 0) { list.Add(tri[t]); list.Add(tri[t + 1]); list.Add(tri[t + 2]); }
                bodyTris = list.ToArray();
            }
            var tgrid = new Dictionary<long, List<int>>();
            for (int t = 0; t < bodyTris.Length; t += 3)
            {
                Vector3 c = (v[bodyTris[t]] + v[bodyTris[t + 1]] + v[bodyTris[t + 2]]) / 3f;
                long k = Key(Mathf.FloorToInt(c.x / cell), Mathf.FloorToInt(c.y / cell), Mathf.FloorToInt(c.z / cell));
                if (!tgrid.TryGetValue(k, out var l)) tgrid[k] = l = new List<int>();
                l.Add(t);
            }
            float worst = 0f;
            for (int i = 0; i < v.Length; i++)
            {
                if (vertClass[i] != 1 && !(HandPenFingers && vertClass[i] == 3)) continue;
                int cx = Mathf.FloorToInt(v[i].x / cell), cy = Mathf.FloorToInt(v[i].y / cell), cz = Mathf.FloorToInt(v[i].z / cell);
                float best = float.MaxValue; Vector3 bestP = Vector3.zero, bestN = Vector3.zero; int bestT = 0;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    if (tgrid.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var l))
                        foreach (int t in l)
                        {
                            Vector3 a = v[bodyTris[t]], b = v[bodyTris[t + 1]], c = v[bodyTris[t + 2]];
                            Vector3 cp = ClosestOnTri(v[i], a, b, c);
                            float d = (v[i] - cp).sqrMagnitude;
                            if (d < best) { best = d; bestP = cp; bestN = Vector3.Cross(b - a, c - a).normalized; bestT = t; }
                        }
                if (best > 0.03f * 0.03f) continue; // 표면 3cm 안만
                float depth = -Vector3.Dot(v[i] - bestP, bestN);
                if (depth > worst)
                {
                    worst = depth;
                    var bwA = handSmr.sharedMesh.boneWeights;
                    DbgHandPen = $"손 v{i}({handSmr.bones[bwA[i].boneIndex0].name}) ↔ 몸 면({handSmr.bones[bwA[bodyTris[bestT]].boneIndex0].name}) 법선 {bestN:F2} 거리 {Mathf.Sqrt(best) * 100f:0.0}cm";
                }
            }
            return worst;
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
            // 골반(몸) 방향(월드 요, 도): 좌우 엉덩이를 잇는 선의 수직 — 회전 클립이 몸을 얼마나 돌리는지 캐릭터 방향과 비교(2026-12-13)
            float HipsYaw()
            {
                Vector3 rt = T(HumanBodyBones.RightUpperLeg).position - T(HumanBodyBones.LeftUpperLeg).position; rt.y = 0f;
                Vector3 fw = Vector3.Cross(rt, Vector3.up);
                return Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg;
            }
            // 바닥: 플레이어 원점(캐릭터 컨트롤러가 피부 두께 4cm만큼 떠 있음)이 아니라 발 아래 실제 충돌체 높이
            float ground = player.transform.position.y;
            {
                var self = player.GetComponentsInChildren<Collider>();
                float best = float.NegativeInfinity;
                foreach (var hit in Physics.RaycastAll(player.transform.position + Vector3.up * 0.5f, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    bool mine = false; foreach (var c in self) if (c == hit.collider) mine = true;
                    if (!mine && hit.collider.GetComponentInParent<GuardAI>() == null && hit.point.y > best) best = hit.point.y;
                }
                if (!float.IsNegativeInfinity(best)) ground = best;
            }
            Vector3 lf = T(HumanBodyBones.LeftFoot).position, rf = T(HumanBodyBones.RightFoot).position;
            Vector3 lt = T(HumanBodyBones.LeftToes) != null ? T(HumanBodyBones.LeftToes).position : lf;
            Vector3 rt = T(HumanBodyBones.RightToes) != null ? T(HumanBodyBones.RightToes).position : rf;
            float speed = player.PlanarVelocity.magnitude;
            bool traceAct = false;
            if (!string.IsNullOrEmpty(TraceActs) && Time.time - actStart < TraceActFrames * 0.02f)
                foreach (var w in TraceActs.Split(',')) if (w.Length > 0 && acts[Mathf.Min(idx, acts.Count - 1)].name.Contains(w)) traceAct = true;
            if ((Frame >= TraceFrom && Frame <= TraceTo) || traceAct)
            {
                var pose = player.GetComponentInChildren<CharacterProceduralPose>();
                string Lk(string fld)
                {
                    if (pose == null) return "-";
                    var fi = typeof(CharacterProceduralPose).GetField(fld, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var o = fi != null ? fi.GetValue(pose) : null;
                    if (o == null) return "-";
                    var t = o.GetType();
                    return $"{(bool)t.GetField("locked").GetValue(o)}/{(float)t.GetField("w").GetValue(o):0.0} p{(float)t.GetField("pinW").GetValue(o):0.0} a{((bool)t.GetField("armed").GetValue(o) ? 1 : 0)} st{((bool)t.GetField("stepArc").GetValue(o) ? 1 : 0)}{((bool)t.GetField("liftFirst").GetValue(o) ? 1 : 0)} sw{(float)t.GetField("swingKs").GetValue(o):0.0} pk{(float)t.GetField("plantK").GetValue(o):0.0} s{(float)t.GetField("dbgSole").GetValue(o):0.000} v{(float)t.GetField("dbgV").GetValue(o):0.0}";
                }
                string clips = ""; foreach (var ci in anim.GetCurrentAnimatorClipInfo(0)) if (ci.weight > 0.01f) clips += ci.clip.name + ":" + ci.weight.ToString("0.00") + " ";
                var stI = anim.GetCurrentAnimatorStateInfo(0);
                clips += (anim.IsInTransition(0) ? "[전환] " : "") + "Speed=" + anim.GetFloat("Speed").ToString("0.00") + " ";
                string stg = "";
                Trace.AppendLine(stg + $" F{Frame} dt={dt:0.0000} {clips} v={speed:0.00}hips={T(HumanBodyBones.Hips).position.y - ground:0.000} crouch={anim.GetFloat("Crouch"):0.00} L({lt.x:0.000},{lt.z:0.000},h{lt.y - ground:0.000}) {Lk("lLock")} R({rt.x:0.000},{rt.z:0.000},h{rt.y - ground:0.000}) {Lk("rLock")} {(pose != null ? pose.DebugFootR() : "")}");
            }

            // 발이 바닥 아래로(발목 기준 3cm보다 낮으면)
            // 각 발 아래 바닥 기준(경사로에서 내리막 쪽 발은 몸 중심 바닥보다 낮은 게 정상)
            float gLf = GroundAt(lf, ground), gRf = GroundAt(rf, ground), gLt = GroundAt(lt, ground), gRt = GroundAt(rt, ground);
            float lowest = Mathf.Min(lf.y - gLf, rf.y - gRf, lt.y - gLt, rt.y - gRt);
            if (lowest < -0.06f && !busy) Flag("발 바닥 뚫음", -lowest, $"{lowest:0.00}m");
            // 바닥 아래로 빠짐/공중
            if (ground < -0.5f) Flag("플레이어 바닥 아래", -ground, "");
            if (ankleH < 0f) ankleH = Mathf.Clamp(lf.y - lt.y, 0f, 0.2f); // 첫 프레임(대기, 발 평평)의 발목−발끝 높이 차
            float lowestAbove = Mathf.Min(lf.y - ankleH - gLf, rf.y - ankleH - gRf, lt.y - gLt, rt.y - gRt); // 뒤꿈치·발끝 중 가장 낮은 곳(발별 바닥 기준)
            if (Frame > 12 && lowestAbove > 0.03f && speed < 0.05f && !busy && player.GetComponent<CharacterController>().isGrounded) Flag("서 있는데 발이 뜸", lowestAbove, "");

            // 디딘 발 미끄러짐(2차): 발끝이 바닥에 닿아 있고(캐릭터 원점 기준 0.5cm 아래 — 디딘 발 −0.3~−1.4cm, 스치며 내려오는 발 +1.4~+3.4cm로 실측)
            // 그 상태가 연속 3프레임일 때만 디딘 발로 보고 수평 속도를 잰다(착지하러 낮게 지나가는 발을 디딘 발로 세던 문제)
            if (Frame > 12 && !busy && lastL != Vector3.zero)
            {
                foreach (var (cur, prev, nm, isL) in new[] { (lt, lastL, "왼발", true), (rt, lastR, "오른발", false) })
                {
                    bool contact = cur.y - (isL ? gLt : gRt) < 0.02f; // 그 발 아래 실제 바닥 기준 2cm 안
                    if (isL) lContact = contact ? lContact + 1 : 0; else rContact = contact ? rContact + 1 : 0;
                    int n = isL ? lContact : rContact;
                    if (n < 3) continue;
                    Vector3 d = cur - prev; d.y = 0f;
                    float v = d.magnitude / dt;
                    // 에디터 한 프레임 진행이 가끔 dt 0.002초로 튀면 0.1cm 움직임이 초속 0.5m로 잡혔다 → 그런 프레임은 거른다
                    if (v > 0.5f && speed > 0.3f && dt >= 0.01f) Flag("디딘 발 미끄러짐", v, $"{nm} 몸속도 {speed:0.00} 이동 {d.magnitude * 100f:0.0}cm dt {dt:0.000}");
                }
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
            float armLimit = Mathf.Lerp(32f, 40f, anim.GetFloat("Crouch")); // 팔 상한 보정처럼 웅크림 정도에 따라
            if (arm > armLimit && !busy)
            {
                // 진단(2026-12-14): 어느 팔이 정면 비율 얼마에서 벌어졌는지(보정 코드는 비율 0.15~0.35에서 보정을 서서히 뺀다)
                string Side(HumanBodyBones u, HumanBodyBones l, string nm)
                {
                    Vector3 full = T(l).position - T(u).position; Vector3 fr = Vector3.ProjectOnPlane(full, fwd);
                    return $"{nm} {Abd(u, l):F0}° 비율 {fr.sqrMagnitude / Mathf.Max(1e-8f, full.sqrMagnitude):F2}";
                }
                { var cpA = player.GetComponentInChildren<CharacterProceduralPose>(); Flag("팔 벌어짐", arm, $"웅크림={player.IsCrouching} {Side(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, "왼")} {Side(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, "오른")} | {(cpA != null ? cpA.DebugArm : "")}"); }
            }
            float hipW = Vector3.Distance(T(HumanBodyBones.LeftUpperLeg).position, T(HumanBodyBones.RightUpperLeg).position);
            float knee = Vector3.Dot(T(HumanBodyBones.LeftLowerLeg).position - T(HumanBodyBones.RightLowerLeg).position, right) / hipW;
            if (knee > 0.15f && !busy) { var cpp = player.GetComponentInChildren<CharacterProceduralPose>(); Flag("무릎 교차", knee, cpp != null ? cpp.FeetDebug : ""); }

            // 골반 높이·몸 방향이 한 프레임에 튐
            float hipsY = T(HumanBodyBones.Hips).position.y - ground;
            if (!float.IsNaN(lastHipsY) && Mathf.Abs(hipsY - lastHipsY) > 0.08f && !busy) Flag("골반 높이 튐", Mathf.Abs(hipsY - lastHipsY), $"{lastHipsY:0.00}→{hipsY:0.00}");
            lastHipsY = hipsY;
            Vector3 hipLine = T(HumanBodyBones.LeftUpperLeg).position - T(HumanBodyBones.RightUpperLeg).position; hipLine.y = 0f;
            float yaw = Mathf.Atan2(hipLine.x, hipLine.z) * Mathf.Rad2Deg; // 양쪽 엉덩이를 잇는 선의 방향
            if (!float.IsNaN(lastYaw) && Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) > 25f && !busy) Flag("몸 방향 튐", Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)), "");
            lastYaw = yaw;

            // 손이 자기 몸을 파고듦(2026-12-04): 실제 스킨 메시를 구워 손 꼭짓점이 몸 표면(법선 기준) 안으로 1cm 넘게 들어가면 기록
            {
                float hp = HandPenetration(player); lastHandPen = hp;
                if (hp > 0.01f) { var cpH = player.GetComponentInChildren<CharacterProceduralPose>(); Flag("손이 몸 파고듦", hp, $"{hp * 100f:0.0}cm {DbgHandPen} [칼 {(player.GetComponentInChildren<StabProps>() is StabProps sp0 && sp0.Shown)} 전투 {(PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat)}] 시험메시 {(handSmr != null ? handSmr.name + "(" + handSmr.sharedMesh.vertexCount + ")" : "-")} | {(cpH != null ? cpH.DebugHandClear() : "")}"); }
                if (PauseIfHandPen > 0f && hp > PauseIfHandPen) { holding = true; PauseIfHandPen = -1f; }
            }

            // 2026-12-13 실제 사람과 비교용 프레임별 원자료(사용자 "실제 사람과 차이가 얼마나 나는지 세세하고 꼼꼼하게 분석")
            {
                Vector3 trunkUp = up;
                Vector3 bodyFwd = Vector3.ProjectOnPlane(fwd, trunkUp).normalized;
                Vector3 bodyRight = Vector3.Cross(trunkUp, bodyFwd);
                float Flex(HumanBodyBones u, HumanBodyBones l) // 위팔의 앞뒤 흔들기(몸통 기준 옆 평면, +앞)
                {
                    Vector3 h = T(l).position - T(u).position;
                    Vector3 sg = Vector3.ProjectOnPlane(h, bodyRight);
                    if (sg.sqrMagnitude < h.sqrMagnitude * 0.05f) return 0f;
                    return Vector3.SignedAngle(-trunkUp, sg, bodyRight) * -1f;
                }
                float AbdS(HumanBodyBones u, HumanBodyBones l, float side) // 몸통 기준 정면 평면, +바깥
                {
                    Vector3 h = T(l).position - T(u).position;
                    Vector3 fr = Vector3.ProjectOnPlane(h, bodyFwd);
                    if (fr.sqrMagnitude < h.sqrMagnitude * 0.05f) return 0f;
                    return Vector3.SignedAngle(-trunkUp, fr, bodyFwd) * side;
                }
                float Elbow(HumanBodyBones u, HumanBodyBones l, HumanBodyBones h) => Vector3.Angle(T(l).position - T(u).position, T(h).position - T(l).position);
                Vector3 lh = T(HumanBodyBones.LeftFoot).position, rh = T(HumanBodyBones.RightFoot).position;
                float vlt = 0f, vrt = 0f, vlf = 0f, vrf = 0f;
                if (csvPrevOk && dt >= 0.01f)
                {
                    Vector3 d1 = lt - csvPrev[0]; d1.y = 0f; vlt = d1.magnitude / dt;
                    Vector3 d2 = rt - csvPrev[1]; d2.y = 0f; vrt = d2.magnitude / dt;
                    Vector3 d3 = lh - csvPrev[2]; d3.y = 0f; vlf = d3.magnitude / dt;
                    Vector3 d4 = rh - csvPrev[3]; d4.y = 0f; vrf = d4.magnitude / dt;
                }
                csvPrev[0] = lt; csvPrev[1] = rt; csvPrev[2] = lh; csvPrev[3] = rh; csvPrevOk = true;
                var poseC = player.GetComponentInChildren<CharacterProceduralPose>();
                var drvC = player.GetComponentInChildren<CharacterAnimDriver>();
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string actName = acts[Mathf.Min(idx, acts.Count - 1)].name.Replace(',', ' ');
                if (Csv.Length == 0) Csv.AppendLine("frame,t,dt,act,actT,crouch,crouchAnim,running,speed,busy,rawW,ground,lToeH,rToeH,lFootH,rFootH,lToeV,rToeV,lFootV,rFootV,lAbd,rAbd,lFlex,rFlex,lElbow,rElbow,handPen,hipsH,moveScale,stride,strideTarget,loco,locoT,moverYaw,hipsYaw,gap,sag,kneeL,kneeR,lean,headH,animN,inTr");
                MeasureGait(acts[Mathf.Min(idx, acts.Count - 1)], mv, dt, ground, lt.y - gLt, rt.y - gRt, Flex(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), Flex(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm), busy);
                Csv.AppendLine(string.Format(inv, "{0},{1:0.000},{2:0.0000},{3},{4:0.000},{5},{6:0.000},{7},{8:0.000},{9},{10:0.00},{11:0.000},{12:0.0000},{13:0.0000},{14:0.0000},{15:0.0000},{16:0.000},{17:0.000},{18:0.000},{19:0.000},{20:0.0},{21:0.0},{22:0.0},{23:0.0},{24:0.0},{25:0.0},{26:0.0000},{27:0.000},{28:0.000},{29:0.000},{30:0.000},{31},{32:0.000},{33:0.0},{34:0.0},{35:0.000},{36:0.000},{37:0.0},{38:0.0},{39:0.0},{40:0.000},{41:0.000},{42}",
                    Frame, Time.time, dt, actName, Time.time - actStart, player.IsCrouching ? 1 : 0, anim.GetFloat("Crouch"), player.IsRunning ? 1 : 0, speed, busy ? 1 : 0,
                    poseC != null ? poseC.RawWeight : -1f, ground, lt.y - gLt, rt.y - gRt, lh.y - ground, rh.y - ground, vlt, vrt, vlf, vrf,
                    AbdS(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -1f), AbdS(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 1f),
                    Flex(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), Flex(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm),
                    Elbow(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand), Elbow(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
                    lastHandPen, T(HumanBodyBones.Hips).position.y - ground, anim.GetFloat("MoveScale"), poseC != null ? poseC.StandStrideNow : -1f, poseC != null ? poseC.standStrideTarget : -1f, drvC != null ? drvC.LocoMode : -1, anim.GetFloat("LocoT"),
                    player.transform.eulerAngles.y, HipsYaw(), mGap, mSag, mKneeL, mKneeR, mLean, mHead, anim.GetCurrentAnimatorStateInfo(0).normalizedTime % 1f, anim.IsInTransition(0) ? 1 : 0));
            }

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
            if (mv.sqrMagnitude > 0.1f && !busy && player.ExternalTurn != 1) // 제자리 돌기(2026-12-13)는 일부러 선 채 돈다
            {
                stuckTime = (player.transform.position - lastPos).magnitude / dt < 0.1f ? stuckTime + dt : 0f;
                if (stuckTime > 0.5f) { Flag("입력 있는데 멈춤", stuckTime, $"@{player.transform.position.x:0.0},{player.transform.position.z:0.0}"); stuckTime = 0f; }
            }
            lastPos = player.transform.position;
        }
    }
}

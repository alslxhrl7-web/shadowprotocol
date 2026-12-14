using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 제자리 돌기 확인 시험(2026-12-14, 사용자 "확인마저하라고해"): 경사로 무릎 꼬임을 고친 준비 걸음(CharacterProceduralPose.pivotRestepCross)이
    /// 오른쪽 180°에서만 실측됐다 → 입력을 살짝 비틀어 왼쪽·오른쪽 180°, 오른쪽·왼쪽 90°, 왼쪽 180° 달려 나가기를 평지·경사로에서 일부러 낸다.
    /// (정확히 뒤로 누르면 SignedAngle이 +180이라 늘 오른쪽 클립이었다.)
    /// 돌기 상태마다 무릎 교차 최대(사람처럼 시험과 같은 식, +0.15 넘으면 이상), 두 발이 함께 뜬 높이 최대, 땅 판정(isGrounded) 꺼진 프레임 수를 따로 적고,
    /// 첫 왼쪽·오른쪽 180°는 돌기 시작 뒤 0.05~0.6초 자세 사진을 찍는다(Captures/turn_*).
    /// </summary>
    public static class ShadowProtocolTurnProbe
    {
        public static readonly Vector3 FlatStart = new Vector3(-46.4f, 0.05f, -9f);   // 부두 쪽 통로(봇이 웅크려 지나가는 곳), 북쪽을 봄
        public static readonly Vector3 RampStart = new Vector3(-13f, 0.1f, -1.2f);     // 경사로 아래, 남쪽(오르막)을 봄

        static Vector2 D(float yaw) => new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
        static ShadowProtocolHumanProbe.Act A(string n, float s, float yaw = float.NaN, bool run = false) =>
            new ShadowProtocolHumanProbe.Act { name = n, seconds = s, move = float.IsNaN(yaw) ? Vector2.zero : D(yaw), run = run };

        /// <summary>평지: 북쪽(0°)을 보고 시작. 각 입력 방향은 그때 몸 방향에서 계산(SignedAngle +는 시계 방향 = 오른쪽)</summary>
        public static List<ShadowProtocolHumanProbe.Act> Flat() => new List<ShadowProtocolHumanProbe.Act>
        {
            A("가만히", 0.6f),
            A("북쪽 걷기", 0.8f, 0f), A("멈춤", 0.9f),
            A("왼쪽 180 돌기", 0.7f, 190f), A("멈춤", 0.9f),        // 0° → 190°: −170° 왼쪽
            A("오른쪽 180 돌기", 0.7f, 350f), A("멈춤", 0.9f),      // 190° → 350°: +160° 오른쪽
            A("오른쪽 90 돌기", 0.6f, 80f), A("멈춤", 0.9f),        // 350° → 80°: +90°
            A("왼쪽 90 돌기", 0.6f, 350f), A("멈춤", 0.9f),         // 80° → 350°: −90°
            A("왼쪽 180 달려 나가기", 1.2f, 180f, true), A("멈춤", 0.9f), // 350° → 180°: −170°
        };

        // 돌기 입력은 돌기가 끝날 만큼만(180° 0.7초, 90° 0.6초): 1.1초 누르면 돌고 나서 0.6초 더 걸어 폭 2m 경사로(x -14~-12) 옆으로 떨어졌다(첫 실행)
        /// <summary>경사로: 남쪽(180°, 오르막)을 보고 시작해 경사 위로 걸어 올라가 멈춘 뒤 경사에서 돈다</summary>
        public static List<ShadowProtocolHumanProbe.Act> Ramp() => new List<ShadowProtocolHumanProbe.Act>
        {
            A("가만히", 0.6f),
            A("오르막 걷기", 1.6f, 180f), A("경사에서 멈춤", 0.9f),
            A("경사 왼쪽 180 돌기", 0.7f, 10f), A("멈춤", 0.9f),     // 180° → 10°: −170°
            A("경사 오른쪽 180 돌기", 0.7f, 185f), A("멈춤", 0.9f),  // 10° → 185°: +175°
            A("경사 오른쪽 90 돌기", 0.6f, 275f), A("멈춤", 0.9f),   // 185° → 275°: +90°
            A("경사 왼쪽 90 돌기", 0.6f, 185f), A("멈춤", 0.9f),     // 275° → 185°: −90°
            A("경사 왼쪽 180 달려 나가기", 1.1f, 15f, true), A("멈춤", 0.9f), // 185° → 15°: −170°
        };

        /// <summary>사람이 경사로에서 하듯: 오르다 멈칫, 정확히 뒤로(S키) 돌아 내려가다 다시 돌아서기, 왼쪽으로 돌아 뛰어 내려가기</summary>
        public static List<ShadowProtocolHumanProbe.Act> RampHuman() => new List<ShadowProtocolHumanProbe.Act>
        {
            A("가만히", 0.8f),
            A("오르막 걷기", 1.3f, 180f), A("멈칫", 0.4f), A("다시 오르막", 0.5f, 180f), A("경사에서 멈춤", 0.9f),
            A("정확히 뒤로 돌기", 0.8f, 0f), A("내리막 조금", 0.5f, 0f), A("멈춤", 0.8f),
            A("다시 위로 돌기", 0.8f, 180f), A("멈춤", 1.0f),
            A("왼쪽 돌아 뛰어 내려가기", 1.1f, 15f, true), A("멈춤", 1.2f),
        };

        class Rec { public string state, act; public float t0, t1, maxKnee = -9f, maxBothUp, maxPivotUp; public int frames, airFrames; public int kneeOver; }
        static readonly List<Rec> recs = new List<Rec>();
        static Rec cur;
        static float baseSum; static int baseN; // "가만히" 동안 두 발목 중 낮은 쪽 높이 평균(발목 뼈는 서 있어도 바닥 위 10cm 남짓)
        static string shotTag;
        static readonly HashSet<string> shotStates = new HashSet<string>();
        static int shotIdx;
        static readonly float[] ShotAt = { 0.05f, 0.15f, 0.25f, 0.4f, 0.6f };
        static readonly int[] Hashes = { Animator.StringToHash("Turn180R"), Animator.StringToHash("Turn180L"), Animator.StringToHash("Turn90R"), Animator.StringToHash("Turn90L") };
        static readonly string[] Names = { "Turn180R", "Turn180L", "Turn90R", "Turn90L" };

        public static void Begin(string tag, List<ShadowProtocolHumanProbe.Act> seq, Vector3 pos, float yaw)
        {
            recs.Clear(); cur = null; baseSum = 0f; baseN = 0; shotTag = tag; shotStates.Clear(); shotIdx = 0;
            var prev = ShadowProtocolHumanProbe.BeforeStep; // 영상 녹화(ShadowProtocolCrouchVideo)와 함께 쓸 때 둘 다 부른다
            ShadowProtocolHumanProbe.BeforeStep = prev == null ? (System.Action)Track : () => { prev(); Track(); };
            ShadowProtocolHumanProbe.RunAt(seq, pos, yaw);
        }

        static void Track()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return;
            var anim = player.GetComponentInChildren<Animator>();
            if (anim == null || !anim.isHuman) return;
            var st = anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
            int k = System.Array.IndexOf(Hashes, st.shortNameHash);
            string name = k >= 0 && player.ExternalTurn == 1 ? Names[k] : null;
            if (ShadowProtocolHumanProbe.CurrentActName == "가만히")
            {
                float bl = FootH(player, anim, HumanBodyBones.LeftFoot), br = FootH(player, anim, HumanBodyBones.RightFoot);
                baseSum += Mathf.Min(bl, br); baseN++;
            }
            if (name == null) { if (cur != null) { cur.t1 = Time.time; cur = null; } return; }
            if (cur == null || cur.state != name)
            {
                if (cur != null) cur.t1 = Time.time;
                cur = new Rec { state = name, act = ShadowProtocolHumanProbe.CurrentActName, t0 = Time.time };
                recs.Add(cur);
            }
            cur.frames++;
            var cc = player.GetComponent<CharacterController>();
            if (cc != null && !cc.isGrounded) cur.airFrames++;
            Transform T(HumanBodyBones b) => anim.GetBoneTransform(b);
            Vector3 right = player.transform.right;
            float hipW = Vector3.Distance(T(HumanBodyBones.LeftUpperLeg).position, T(HumanBodyBones.RightUpperLeg).position);
            float knee = Vector3.Dot(T(HumanBodyBones.LeftLowerLeg).position - T(HumanBodyBones.RightLowerLeg).position, right) / Mathf.Max(0.01f, hipW);
            cur.maxKnee = Mathf.Max(cur.maxKnee, knee);
            if (knee > 0.15f) cur.kneeOver++;
            float hl = FootH(player, anim, HumanBodyBones.LeftFoot), hr = FootH(player, anim, HumanBodyBones.RightFoot);
            cur.maxBothUp = Mathf.Max(cur.maxBothUp, Mathf.Min(hl, hr));
            // 사진: 첫 왼쪽·오른쪽 180°
            if ((name == "Turn180L" || name == "Turn180R") && !shotStates.Contains(name + "_done"))
            {
                float e = Time.time - cur.t0;
                if (shotIdx < ShotAt.Length && e >= ShotAt[shotIdx])
                {
                    ShadowProtocolPoseShot.Take($"turn_{shotTag}_{name}_{shotIdx}_{e:0.00}s".Replace(".", "p"), 2.4f, 600, 0.6f);
                    shotIdx++;
                    if (shotIdx >= ShotAt.Length) { shotStates.Add(name + "_done"); shotIdx = 0; }
                }
            }
        }

        static float FootH(PlayerController player, Animator anim, HumanBodyBones b)
        {
            Vector3 p = anim.GetBoneTransform(b).position;
            return Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(player.transform)
                ? p.y - hit.point.y : 0f;
        }

        public static string Summary()
        {
            ShadowProtocolHumanProbe.BeforeStep = null;
            var sb = new StringBuilder();
            sb.AppendLine("--- 돌기별 기록(무릎 교차 +0.15 넘으면 이상, 두 발 함께 뜬 높이는 발목 뼈 기준, 땅 판정 꺼짐 = CharacterController.isGrounded false) ---");
            float bas = baseN > 0 ? baseSum / baseN : 0f;
            sb.AppendLine($"  서 있을 때 낮은 발목 높이 {bas * 100f:0.0}cm (아래 '뜸'은 이 값을 뺀 것)");
            foreach (var r in recs)
                sb.AppendLine($"  t={r.t0:0.00}~{(r.t1 > 0f ? r.t1 : Time.time):0.00} [{r.act}] {r.state}: 프레임 {r.frames}, 무릎 교차 최대 {r.maxKnee:+0.00;-0.00} (넘은 프레임 {r.kneeOver}), 두 발 함께 뜸 최대 {(r.maxBothUp - bas) * 100f:0.0}cm, 땅 판정 꺼짐 {r.airFrames}프레임");
            sb.AppendLine($"사진 Captures/turn_{shotTag}_*_front/side/back.png");
            return sb.ToString() + ShadowProtocolHumanProbe.Report;
        }
    }
}

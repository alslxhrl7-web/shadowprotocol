using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 진압봉 휘두르기(2026-12-18 사용자 "봉있는데 봉으로 휘둘러야지 손이 나가는것도 이상하다"):
    /// 경비 근접 공격 클립은 주먹 지르기라, 봉을 쥔 오른팔을 코드로 덮어써 내려치기로 바꾼다.
    ///  - 예고(GuardCombat 예고): 손이 오른쪽 옆으로 돌아 어깨 위 뒤로 치켜든다(봉 끝은 뒤 · 위), 몸통은 오른 어깨를 뒤로.
    ///  - 예고 끝 0.1초 전부터 0.14초: 어깨 위 → 몸 앞 왼쪽 아래로 대각선 내려치기. 피해가 들어가는 순간 봉은 몸 앞 높이.
    ///  - 회복: 남은 회복 시간 동안 원래 자세로 풀어 준다. 봉이 주인공 몸에 들어가면 손목을 꺾어 막는다.
    /// 팔은 두 마디 IK(위팔 · 아래팔, 팔꿈치는 바깥 · 뒤), 손목은 봉 끝 방향을 맞춘다. 봉을 놓쳤거나 쓰러졌으면 하지 않는다.
    /// GuardGear(실행 순서 960, 봉 쥐기) 뒤에 돈다.
    /// </summary>
    [DefaultExecutionOrder(965)]
    public class GuardBatonSwing : MonoBehaviour
    {
        // 경비 몸 기준 자리(오른쪽 x · 위 y · 앞 z, m)
        // 2026-12-18 검토(Fable 5.2): ① 치켜드는 중간에 주먹이 헬멧 얼굴을 스침 → 바깥(오른쪽 옆)으로 도는 곡선 경로
        // ② 피해는 예고 끝에 들어가는데 봉이 아직 머리 위 → 내려치기를 예고 끝 Lead초 전에 시작해 피해 순간 몸 앞 높이
        // ③ 봉 끝이 주인공 몸을 관통 → 끝 자세를 아래로 낮추고, 매 프레임 주인공 몸(원기둥)에 들어가면 손목을 아래로 꺾는다
        // ④ 몸통 회전 없음 → 치켜들 때 오른 어깨를 뒤로, 내려칠 때 앞으로 숙이며 비튼다 ⑤ 비틀거림으로 끊기면 0.15초에 걸쳐 푼다
        public static Vector3 RaisedHand = new Vector3(0.30f, 1.78f, -0.12f), StrikeHand = new Vector3(-0.10f, 0.95f, 0.42f);
        public static Vector3 RaiseCtrl = new Vector3(0.62f, 1.30f, 0.15f), SwingCtrl = new Vector3(0.22f, 1.62f, 0.42f);
        public static Vector3 RaisedTip = new Vector3(0.15f, 0.55f, -0.82f), MidTip = new Vector3(0.05f, 0.35f, 1f), StrikeTip = new Vector3(-0.45f, -0.80f, 0.40f);
        public static float SwingTime = 0.14f, Lead = 0.10f, RaiseYaw = 22f, StrikeYaw = -18f, StrikePitch = 9f;
        const float PlayerRadius = 0.30f, PlayerHeight = 1.85f;

        GuardAI guard; GuardCombat combat; GuardGear gear;
        Transform upper, lower, hand, lUpper, lLower, lHand, spine, chest, head;
        /// <summary>왼손 자리(주먹 클립이 왼팔을 앞으로 뻗어 주먹질처럼 보였다 → 가슴 앞 막는 자세로)</summary>
        public static Vector3 LeftGuardHand = new Vector3(-0.16f, 1.22f, 0.30f);
        float w, restW;
        Transform hips;
        Vector3 startHand, startTip, lastHand, lastTip; float lastYaw, lastPitch; bool started;
        Vector3 tipLocalPt, gripLocalPt; bool batonMeasured;
        /// <summary>시험용: 쓰러진 뒤 팔 내려놓기 정도(0~1)</summary>
        public float RestWeight => restW;
        /// <summary>시험용: 지금 덮어쓰는 정도(0~1)와 단계</summary>
        public float Weight => w;
        public string Stage { get; private set; } = "-";
        /// <summary>시험용: 치켜들기 진행(0~1) · 내려치기 진행(0~1)</summary>
        public float RaiseK { get; private set; }
        public float SwingK { get; private set; }
        /// <summary>시험용: 이번 휘두르기에서 봉이 주인공 몸 원기둥에 가장 깊이 들어간 깊이(m, 손목 보정 뒤). 0이면 안 들어감</summary>
        public float MaxPenetration { get; private set; }
        /// <summary>시험용: 손목 보정이 걸린 프레임 수</summary>
        public int WristFixes { get; private set; }
        /// <summary>시험용: 치켜드는 동안 손이 얼굴(머리 앞 구)에 가장 가까웠던 거리(m)</summary>
        public float MinFaceDist { get; private set; } = 9f;

        void Start()
        {
            guard = GetComponent<GuardAI>();
            combat = GetComponent<GuardCombat>();
            gear = GetComponent<GuardGear>();
            var an = GetComponentInChildren<Animator>();
            if (an != null && an.isHuman)
            {
                upper = an.GetBoneTransform(HumanBodyBones.RightUpperArm);
                lower = an.GetBoneTransform(HumanBodyBones.RightLowerArm);
                hand = an.GetBoneTransform(HumanBodyBones.RightHand);
                lUpper = an.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                lLower = an.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                lHand = an.GetBoneTransform(HumanBodyBones.LeftHand);
                hips = an.GetBoneTransform(HumanBodyBones.Hips);
                spine = an.GetBoneTransform(HumanBodyBones.Spine);
                chest = an.GetBoneTransform(HumanBodyBones.Chest);
                head = an.GetBoneTransform(HumanBodyBones.Head);
            }
        }

        static Vector3 Bez(Vector3 a, Vector3 c, Vector3 b, float k) { float u = 1f - k; return u * u * a + 2f * u * k * c + k * k * b; }
        static Vector3 BezDir(Vector3 a, Vector3 c, Vector3 b, float k) => Vector3.Slerp(Vector3.Slerp(a.normalized, c.normalized, k), Vector3.Slerp(c.normalized, b.normalized, k), k);

        /// <summary>봉 끝 · 손잡이 끝 자리(봉 로컬). 메시 범위의 봉 로컬 -Z 끝 · +Z 끝</summary>
        void MeasureBaton()
        {
            batonMeasured = true;
            var bt = gear.baton.transform;
            tipLocalPt = new Vector3(0f, 0f, -0.55f); gripLocalPt = new Vector3(0f, 0f, 0.05f);
            float zMin = 1e9f, zMax = -1e9f;
            foreach (var mf in gear.baton.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var bb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 l = bt.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (l.z < zMin) { zMin = l.z; tipLocalPt = new Vector3(0f, 0f, l.z); }
                    if (l.z > zMax) { zMax = l.z; gripLocalPt = new Vector3(0f, 0f, l.z); }
                }
            }
        }

        /// <summary>봉이 주인공 몸 원기둥에 들어간 깊이(봉 위 6점 중 최대)</summary>
        float Penetration(Transform pl)
        {
            var bt = gear.baton.transform;
            Vector3 a = bt.TransformPoint(gripLocalPt), b = bt.TransformPoint(tipLocalPt);
            float worst = 0f;
            for (int i = 0; i <= 5; i++)
            {
                Vector3 q = Vector3.Lerp(a, b, i / 5f);
                if (q.y < pl.position.y || q.y > pl.position.y + PlayerHeight) continue;
                Vector3 d = q - pl.position; d.y = 0f;
                worst = Mathf.Max(worst, PlayerRadius - d.magnitude);
            }
            return worst;
        }

        void LateUpdate()
        {
            if (combat == null || gear == null || upper == null || lower == null || hand == null) return;
            if (guard != null && guard.IsKnockedOut) { w = 0f; Stage = "쓰러짐"; started = false; RestArms(); return; }
            restW = 0f;
            if (gear.baton == null || gear.BatonDropped || !gear.baton.activeInHierarchy) { w = 0f; Stage = "-"; started = false; return; }
            if (!batonMeasured) MeasureBaton();
            var S = CombatSettings.Current;
            Transform root = transform;
            float wl = combat.WindupLeft, rl = combat.RecoverLeft;
            float lead = Mathf.Min(Lead, S.guardWindup * 0.4f);
            Vector3 handLocal, tipLocal; float target, yaw, pitch;
            // 내려치기 진행: 예고 끝 lead초 전에 시작, 타격 순간 lead/SwingTime(≈0.7) 지점
            float swingS = -1f;
            if (wl >= 0f && wl <= lead) swingS = (lead - wl) / SwingTime;
            else if (rl >= 0f) swingS = (lead + S.guardRecover - rl) / SwingTime;
            if (wl > lead)
            {
                if (!started)
                {   // 휘두르기 시작: 클립 자세의 손 · 봉 방향에서 출발(튀지 않게)
                    started = true; MaxPenetration = 0f; WristFixes = 0; MinFaceDist = 9f;
                    startHand = root.InverseTransformPoint(hand.position);
                    startTip = root.InverseTransformDirection(gear.baton.transform.TransformDirection(Vector3.back));
                }
                float tw = S.guardWindup - wl, raiseTime = Mathf.Max(0.05f, (S.guardWindup - lead) * 0.6f);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tw / raiseTime)); RaiseK = k; SwingK = 0f;
                handLocal = Bez(startHand, RaiseCtrl, RaisedHand, k);
                tipLocal = Vector3.Slerp(startTip.normalized, RaisedTip.normalized, k);
                target = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 3f));
                yaw = RaiseYaw * k; pitch = -4f * k; Stage = "치켜듦";
            }
            else if (swingS >= 0f && swingS < 1f)
            {
                float k = Mathf.SmoothStep(0f, 1f, swingS); SwingK = swingS; RaiseK = 1f;
                handLocal = Bez(RaisedHand, SwingCtrl, StrikeHand, k);
                tipLocal = BezDir(RaisedTip, MidTip, StrikeTip, k);
                target = 1f; yaw = Mathf.Lerp(RaiseYaw, StrikeYaw, k); pitch = Mathf.Lerp(-4f, StrikePitch, k); Stage = "내려침";
            }
            else if (rl >= 0f)
            {
                handLocal = StrikeHand; tipLocal = StrikeTip; SwingK = 1f;
                float rest = (S.guardRecover - rl - (SwingTime - lead)) / Mathf.Max(0.05f, S.guardRecover - (SwingTime - lead));
                target = 1f - Mathf.SmoothStep(0f, 1f, rest); yaw = StrikeYaw; pitch = StrikePitch; Stage = "풀어줌";
            }
            else
            {   // 휘두르기 밖(비틀거림으로 끊김 포함): 마지막 자세에서 0.15초에 걸쳐 푼다
                started = false;
                handLocal = lastHand; tipLocal = lastTip; yaw = lastYaw; pitch = lastPitch; target = 0f; Stage = "-";
            }
            w = target > w ? target : Mathf.Max(target, w - Time.deltaTime / 0.15f);
            lastHand = handLocal; lastTip = tipLocal; lastYaw = yaw; lastPitch = pitch;
            if (w <= 0.001f) return;

            // 몸통: 척추 · 가슴에 반씩
            Quaternion twist = Quaternion.AngleAxis(yaw * 0.5f * w, root.up) * Quaternion.AngleAxis(pitch * 0.5f * w, root.right);
            if (spine != null) spine.rotation = twist * spine.rotation;
            if (chest != null) chest.rotation = twist * chest.rotation;

            Vector3 wantHand = root.TransformPoint(handLocal);
            Vector3 elbowHint = root.TransformPoint(new Vector3(0.55f, 1.25f, -0.35f));
            Vector3 wantTip = root.TransformDirection(tipLocal).normalized;
            var pc = PlayerCombat.Instance; Transform pl = pc != null ? pc.transform : null;
            if (pl != null)
            {   // 손이 주인공 몸 안이면 경비 쪽으로 당긴다
                Vector3 d = wantHand - pl.position; d.y = 0f;
                if (d.magnitude < PlayerRadius + 0.06f && wantHand.y > pl.position.y && wantHand.y < pl.position.y + PlayerHeight)
                    wantHand += Vector3.ProjectOnPlane(root.position - pl.position, Vector3.up).normalized * (PlayerRadius + 0.06f - d.magnitude);
            }

            // 원래 자세 저장 → IK 결과와 섞는다
            Quaternion u0 = upper.rotation, l0 = lower.rotation, h0 = hand.rotation;
            TwoBone(upper, lower, hand, wantHand, elbowHint);
            // 손목: 봉 끝 방향(봉 로컬 -Z)을 원하는 방향으로
            Vector3 tipNow = gear.baton.transform.TransformDirection(Vector3.back);
            hand.rotation = Quaternion.FromToRotation(tipNow, wantTip) * hand.rotation;
            Quaternion u1 = upper.rotation, l1 = lower.rotation, h1 = hand.rotation;
            upper.rotation = Quaternion.Slerp(u0, u1, w);
            lower.rotation = Quaternion.Slerp(l0, l1, w);
            hand.rotation = Quaternion.Slerp(h0, h1, w);
            if (pl != null && Stage != "-")
            {   // 봉이 몸에 들어가면 손목을 아래 · 바깥으로 꺾어 몸 앞에서 멈춘 것처럼(최대 10번 × 7도)
                bool fixedNow = false;
                for (int it = 0; it < 10 && Penetration(pl) > 0.005f; it++)
                {
                    Vector3 tip = gear.baton.transform.TransformDirection(Vector3.back);
                    Vector3 axis = Vector3.Cross(tip, Vector3.down); if (axis.sqrMagnitude < 1e-4f) break;
                    hand.rotation = Quaternion.AngleAxis(7f, axis.normalized) * hand.rotation; fixedNow = true;
                }
                if (fixedNow) WristFixes++;
                MaxPenetration = Mathf.Max(MaxPenetration, Penetration(pl));
            }
            if (Stage == "치켜듦" && RaiseK > 0.05f)
            {   // 얼굴: 머리뼈 앞 8cm 점
                if (head != null) MinFaceDist = Mathf.Min(MinFaceDist, Vector3.Distance(hand.position, head.position + root.forward * 0.08f));
            }
            if (lUpper != null && lLower != null && lHand != null)
            {
                Quaternion a0 = lUpper.rotation, b0 = lLower.rotation;
                TwoBone(lUpper, lLower, lHand, root.TransformPoint(LeftGuardHand), root.TransformPoint(new Vector3(-0.55f, 1.0f, -0.1f)));
                lUpper.rotation = Quaternion.Slerp(a0, lUpper.rotation, w * 0.85f);
                lLower.rotation = Quaternion.Slerp(b0, lLower.rotation, w * 0.85f);
            }
        }

        /// <summary>
        /// 쓰러진 뒤 팔 내려놓기(2026-12-18, 12-16 마감 기록 8번 "쓰러진 경비의 빈 오른손이 허공에 들림"):
        /// 쓰러짐 동작이 끝난 자세에서 손이 바닥보다 18cm 넘게 떠 있으면, 쓰러지는 동작이 거의 끝난 1.2초 뒤부터 0.6초에 걸쳐
        /// 손을 어깨 옆 · 골반 쪽 바닥(어깨에서 0.5m)에 내려놓는다. 팔꿈치는 바깥쪽 바닥으로. 끌려가는 동안에도 매 프레임 다시 잰다.
        /// </summary>
        void RestArms()
        {
            if (hips == null) return;
            float since = Time.time - guard.KnockedOutTime - guard.FallDelay; // 쓰러지는 동작 시작부터(암살 연출은 FallDelay만큼 늦게 넘어간다)
            restW = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((since - 1.2f) / 0.6f));
            if (restW <= 0.001f) return;
            float floorY = transform.position.y + 0.07f;
            RestOne(upper, lower, hand, floorY);
            if (lUpper != null && lLower != null && lHand != null) RestOne(lUpper, lLower, lHand, floorY);
        }

        void RestOne(Transform a, Transform b, Transform c, float floorY)
        {
            if (c.position.y - floorY < 0.18f) return; // 이미 바닥에 있음
            Vector3 sh = a.position;
            Vector3 toHip = hips.position - sh; toHip.y = 0f;
            if (toHip.sqrMagnitude < 1e-4f) return;
            Vector3 along = toHip.normalized;
            Vector3 outward = Vector3.Cross(Vector3.up, along);
            // 몸 바깥쪽: 골반에서 어깨 쪽이 아닌, 몸 가운데에서 먼 쪽
            Vector3 centre = (hips.position + sh) * 0.5f;
            if (Vector3.Dot(outward, sh - centre) < 0f) outward = -outward;
            Vector3 target = sh + along * 0.42f + outward * 0.18f; target.y = floorY;
            Vector3 hint = sh + along * 0.15f + outward * 0.35f; hint.y = floorY;
            Quaternion a0 = a.rotation, b0 = b.rotation, c0 = c.rotation;
            TwoBone(a, b, c, target, hint);
            a.rotation = Quaternion.Slerp(a0, a.rotation, restW);
            b.rotation = Quaternion.Slerp(b0, b.rotation, restW);
            // 손목은 로컬 회전 그대로(손가락 모양 유지)
        }

        /// <summary>두 마디 IK: 위팔 길이 · 아래팔 길이는 지금 뼈 사이 거리, 팔꿈치는 hint 쪽으로 굽힌다</summary>
        static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 hint)
        {
            float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position);
            Vector3 toT = target - a.position;
            float d = Mathf.Clamp(toT.magnitude, 0.05f, (la + lb) * 0.999f);
            Vector3 dir = toT.normalized;
            // 팔꿈치 자리: 어깨-목표 선에서 hint 쪽으로
            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f);
            Vector3 hintDir = Vector3.ProjectOnPlane(hint - a.position, dir);
            if (hintDir.sqrMagnitude < 1e-6f) hintDir = Vector3.ProjectOnPlane(Vector3.down, dir);
            hintDir.Normalize();
            Vector3 elbow = a.position + dir * (la * cosA) + hintDir * (la * Mathf.Sqrt(1f - cosA * cosA));
            a.rotation = Quaternion.FromToRotation(b.position - a.position, elbow - a.position) * a.rotation;
            Vector3 handPos = a.position + dir * d;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, handPos - b.position) * b.rotation;
        }
    }
}

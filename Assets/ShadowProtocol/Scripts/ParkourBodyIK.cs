using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 오르기 · 매달리기 · 내려가기 몸 자세(2026-12-28). 이 동작들은 전용 클립이 없어, 애니메이터가 입힌 자세 위에
    /// 골반 자리 · 기울기, 허리 굽힘, 두 손(실제 모서리 · 윗면), 두 발(바닥 · 벽 · 윗면)을 덮어쓴다.
    /// 실행 순서 880: 절차 자세(CharacterProceduralPose, 0)가 끝난 뒤, 해부학 지킴이(AnatomyLimiter, 900)가 관절 한계를 다시 보기 전.
    /// - 팔 · 다리: 두 마디 IK(뼈 길이는 실제 캐릭터에서 잰다), 팔꿈치 · 무릎 방향은 동작에 맞춘 극(pole)
    /// - 손: 짚기 = 손바닥 아래 · 손가락 안쪽, 매달리기 = 손바닥 벽 쪽 · 손가락이 모서리를 넘어 굽음(첫마디 70° · 둘째 40° · 끝 20°)
    /// - 몸 뚫음: 골반 · 가슴 · 머리 구(반지름 0.12 · 0.13 · 0.10m)가 물체와 겹치면 골반째 밖으로 민다. 무릎 · 팔꿈치 겹침은 시험 기록으로 잰다
    /// 손은 이 컴포넌트가 실제 손목 뼈를 목표로 옮긴 뒤 어긋난 거리를 잰다(maxHandErrCm).
    /// </summary>
    [DefaultExecutionOrder(880)]
    public class ParkourBodyIK : MonoBehaviour
    {
        /// <summary>두 손 사이 반(어깨 너비 0.259H/2 ≈ 0.227m) · 두 발 사이 반(골반 너비 0.191H의 2/3 ≈ 0.11m)</summary>
        public const float HandHalfWidth = 0.22f, FootHalfWidth = 0.11f;
        public const int FootAir = 0, FootFlat = 1, FootWall = 2;

        // ---------------- ParkourController가 매 프레임 넣는 값
        [System.NonSerialized] public float weight;
        [System.NonSerialized] public Vector3 pelvis;
        [System.NonSerialized] public float pitch, bend;
        [System.NonSerialized] public Vector3 handL, handR;
        [System.NonSerialized] public float handW, grip;
        [System.NonSerialized] public Vector3 footL, footR;
        [System.NonSerialized] public float footLW, footRW;
        [System.NonSerialized] public int footLMode, footRMode;

        // ---------------- 잰 몸 치수(서 있을 때 한 번)
        public bool Measured { get; private set; }
        [System.NonSerialized] public float hipH, ankleH, legLen, armLen, shoulderH, gripReach;
        /// <summary>2026-12-29 B3: 골반 뼈 → 엉덩관절(허벅지 뼈 원점) 아래 거리 · 두 엉덩관절 사이 반(m). 발 목표를 다리 길이 안에 두는 데 쓴다</summary>
        [System.NonSerialized] public float thighDrop, thighHalf = 0.09f;

        // ---------------- 시험 기록(동작마다 Begin에서 0)
        [System.NonSerialized] public float maxPenCm, maxResidualCm, maxHandErrCm, maxFootErrCm, maxLimbPenCm;

        Animator anim;
        PlayerController player;
        Transform root;
        Transform hips, spine, chest, upperChest, neck, head;
        readonly Transform[] arm = new Transform[6];   // L 위팔 · 아래팔 · 손, R …
        readonly Transform[] leg = new Transform[8];   // L 허벅지 · 정강이 · 발 · 발가락, R …
        readonly Transform[][] fingers = new Transform[2][]; // 손마다 검지 · 중지 · 약지 · 새끼 × 세 마디(12)
        readonly Transform[] indexRoot = new Transform[2], littleRoot = new Transform[2], middleRoot = new Transform[2];
        Transform[] all;
        Quaternion[] savedRot;
        Vector3 hipsSavedPos;
        readonly Vector3[] footUpLocal = new Vector3[2];
        readonly bool[] footUpKnown = new bool[2];
        Vector3 inward = Vector3.forward;
        Collider ledge;
        SphereCollider probe;
        static readonly Collider[] near = new Collider[24];
        bool ready;

        void Start()
        {
            anim = GetComponent<Animator>();
            if (anim == null) anim = GetComponentInChildren<Animator>();
            player = GetComponentInParent<PlayerController>();
            root = player != null ? player.transform : transform.root;
            if (anim == null || !anim.isHuman) { enabled = false; return; }
            Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
            hips = B(HumanBodyBones.Hips); spine = B(HumanBodyBones.Spine); chest = B(HumanBodyBones.Chest); upperChest = B(HumanBodyBones.UpperChest);
            neck = B(HumanBodyBones.Neck); head = B(HumanBodyBones.Head);
            arm[0] = B(HumanBodyBones.LeftUpperArm); arm[1] = B(HumanBodyBones.LeftLowerArm); arm[2] = B(HumanBodyBones.LeftHand);
            arm[3] = B(HumanBodyBones.RightUpperArm); arm[4] = B(HumanBodyBones.RightLowerArm); arm[5] = B(HumanBodyBones.RightHand);
            leg[0] = B(HumanBodyBones.LeftUpperLeg); leg[1] = B(HumanBodyBones.LeftLowerLeg); leg[2] = B(HumanBodyBones.LeftFoot); leg[3] = B(HumanBodyBones.LeftToes);
            leg[4] = B(HumanBodyBones.RightUpperLeg); leg[5] = B(HumanBodyBones.RightLowerLeg); leg[6] = B(HumanBodyBones.RightFoot); leg[7] = B(HumanBodyBones.RightToes);
            var fl = new System.Collections.Generic.List<Transform>();
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                var ids = left
                    ? new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
                              HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal }
                    : new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
                              HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal, HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal };
                fingers[s] = new Transform[12];
                for (int i = 0; i < 12; i++) { fingers[s][i] = B(ids[i]); if (fingers[s][i] != null) fl.Add(fingers[s][i]); }
                indexRoot[s] = fingers[s][0]; middleRoot[s] = fingers[s][3]; littleRoot[s] = fingers[s][9];
            }
            if (hips == null || spine == null || System.Array.IndexOf(arm, null) >= 0 || leg[0] == null || leg[4] == null || leg[2] == null || leg[6] == null) { enabled = false; return; }
            var list = new System.Collections.Generic.List<Transform> { hips, spine };
            foreach (var t in new[] { chest, upperChest, neck }) if (t != null) list.Add(t);
            list.AddRange(arm); foreach (var t in leg) if (t != null) list.Add(t);
            list.AddRange(fl);
            all = list.ToArray();
            savedRot = new Quaternion[all.Length];
            // 몸 뚫음 재기용 구(충돌체는 꺼 둔다: 다른 물리에 끼지 않고 ComputePenetration에만 쓴다)
            var pg = new GameObject("ParkourProbeSphere");
            pg.transform.SetParent(transform, false);
            probe = pg.AddComponent<SphereCollider>();
            probe.isTrigger = true; probe.enabled = false;
            ready = true;
        }

        public void Begin(Vector3 inwardDir, Collider ledgeCol)
        {
            inward = inwardDir; ledge = ledgeCol;
            maxPenCm = maxResidualCm = maxHandErrCm = maxFootErrCm = maxLimbPenCm = 0f;
            weight = 0f; handW = 0f; footLW = footRW = 0f;
        }

        public void End() { weight = 0f; handW = 0f; footLW = footRW = 0f; }

        /// <summary>서 있을 때(느리고 땅에 닿음, 발가락이 수평) 몸 치수 · 발 윗방향을 잰다</summary>
        void TryMeasure()
        {
            if (player == null || root == null) return;
            var cc = player.GetComponent<CharacterController>();
            if (cc == null || !cc.enabled || !cc.isGrounded || player.MotionLocked || player.IsCrouching || player.PlanarVelocity.sqrMagnitude > 0.04f) return;
            for (int s = 0; s < 2; s++)
            {
                Transform f = leg[s * 4 + 2], toe = leg[s * 4 + 3];
                if (f == null || toe == null || footUpKnown[s]) continue;
                Vector3 td = toe.position - f.position;
                if (Mathf.Abs(td.normalized.y) < 0.35f) { footUpLocal[s] = Quaternion.Inverse(f.rotation) * Vector3.up; footUpKnown[s] = true; }
            }
            if (Measured) return;
            float ry = root.position.y;
            hipH = hips.position.y - ry;
            ankleH = Mathf.Clamp((leg[2].position.y + leg[6].position.y) * 0.5f - ry, 0.04f, 0.12f);
            legLen = (Vector3.Distance(leg[0].position, leg[1].position) + Vector3.Distance(leg[1].position, leg[2].position));
            armLen = (Vector3.Distance(arm[3].position, arm[4].position) + Vector3.Distance(arm[4].position, arm[5].position));
            shoulderH = arm[3].position.y - ry;
            gripReach = shoulderH + ParkourController.ShoulderElevation + armLen + ParkourController.WristToGrip;
            if (hipH < 0.7f || hipH > 1.15f || armLen < 0.45f || armLen > 0.75f) return; // 이상한 순간(넘어짐 등)은 건너뛴다
            thighDrop = Mathf.Clamp(hips.position.y - (leg[0].position.y + leg[4].position.y) * 0.5f, -0.05f, 0.15f);
            Vector3 tl = leg[0].position - leg[4].position; tl.y = 0f;
            thighHalf = Mathf.Clamp(tl.magnitude * 0.5f, 0.05f, 0.15f);
            Measured = true;
            Debug.Log($"[Parkour] 몸 치수(뼈로 잼): 골반 {hipH:0.000} · 발목 {ankleH:0.000} · 다리 {legLen:0.000} · 어깨 {shoulderH:0.000} · 팔 {armLen:0.000} · 손 닿는 높이 {gripReach:0.000} m (키 1.75m 기준 {ParkourController.NominalGripReach:0.000}) · 엉덩관절 아래 {thighDrop:0.000} · 옆 {thighHalf:0.000}");
        }

        void LateUpdate()
        {
            if (!ready) return;
            if (weight <= 0.001f) { TryMeasure(); return; }
            float w = Mathf.Clamp01(weight);
            Vector3 up = Vector3.up;
            Vector3 fwd = inward; fwd.y = 0f; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : root.forward;
            Vector3 right = Vector3.Cross(up, fwd);
            for (int i = 0; i < all.Length; i++) savedRot[i] = all[i].localRotation;
            hipsSavedPos = hips.localPosition;

            // 1) 골반 자리 · 기울기, 허리 · 가슴 굽힘(+ = 앞으로), 목은 굽힘의 40%를 되돌려 시선이 모서리를 보게
            hips.position = pelvis;
            hips.rotation = Quaternion.AngleAxis(pitch, right) * hips.rotation;
            float b1 = bend * 0.45f, b2 = bend * 0.55f;
            spine.rotation = Quaternion.AngleAxis(b1, right) * spine.rotation;
            Transform c = upperChest != null ? upperChest : chest;
            if (c != null) c.rotation = Quaternion.AngleAxis(b2, right) * c.rotation;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(-(pitch + bend) * 0.4f, right) * neck.rotation;

            // 2) 몸 뚫음: 골반 · 가슴 · 머리 구가 물체와 겹치면 골반째 민다(두 번까지)
            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 push = Vector3.zero; float pen = 0f;
                pen = Mathf.Max(pen, Depenetrate(hips.position, 0.12f, ref push));
                if (c != null) pen = Mathf.Max(pen, Depenetrate(c.position, 0.13f, ref push));
                if (head != null) pen = Mathf.Max(pen, Depenetrate(head.position + up * 0.07f, 0.10f, ref push));
                if (pass == 0) maxPenCm = Mathf.Max(maxPenCm, pen * 100f * w);
                else maxResidualCm = Mathf.Max(maxResidualCm, pen * 100f * w);
                if (pen < 0.002f) break;
                hips.position += push;
            }
            // 몸통 섞기(애니메이션 ↔ 파쿠르 자세)
            hips.localPosition = Vector3.Lerp(hipsSavedPos, hips.localPosition, w);
            BlendLocal(0, IndexOf(arm[0]), w); // hips ~ 목까지(팔 앞)

            // 3) 두 팔
            float aw = w * Mathf.Clamp01(handW);
            if (aw > 0.001f)
            {
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    Transform ua = arm[s * 3], la = arm[s * 3 + 1], hd = arm[s * 3 + 2];
                    Vector3 target = s == 0 ? handL : handR;
                    // 팔꿈치: 짚기 = 뒤 · 바깥 · 아래, 매달리기 = 바깥 · 뒤
                    Vector3 pole = Vector3.Lerp(-fwd * 1.0f + right * side * 0.6f - up * 0.3f, right * side * 1.0f - fwd * 0.5f, grip);
                    // 손 어긋남은 손이 닿을 수 있는 거리(팔 길이 99.5% 안)일 때만 잰다(뛰어오르는 중 아직 못 닿은 것은 빼고)
                    bool reachable = Vector3.Distance(ua.position, target) < (Vector3.Distance(ua.position, la.position) + Vector3.Distance(la.position, hd.position)) * 0.995f;
                    TwoBone(ua, la, hd, target, pole);
                    OrientHand(s, fwd, up, right);
                    CurlFingers(s, Mathf.Lerp(8f, 70f, grip), Mathf.Lerp(8f, 40f, grip), Mathf.Lerp(4f, 20f, grip));
                    if (reachable && aw > 0.95f) maxHandErrCm = Mathf.Max(maxHandErrCm, Vector3.Distance(hd.position, target) * 100f);
                }
                int a0 = IndexOf(arm[0]);
                BlendLocal(a0, a0 + 6, aw);
                foreach (var t in fingers[0]) if (t != null) BlendOne(t, aw);
                foreach (var t in fingers[1]) if (t != null) BlendOne(t, aw);
            }

            // 4) 두 다리
            for (int s = 0; s < 2; s++)
            {
                float lw = w * Mathf.Clamp01(s == 0 ? footLW : footRW);
                if (lw <= 0.001f) continue;
                Transform th = leg[s * 4], sh = leg[s * 4 + 1], ft = leg[s * 4 + 2], toe = leg[s * 4 + 3];
                Vector3 target = s == 0 ? footL : footR;
                int mode = s == 0 ? footLMode : footRMode;
                float side = s == 0 ? -1f : 1f;
                Vector3 pole = mode == FootWall ? fwd - up * 0.2f + right * side * 0.1f : fwd + right * side * 0.15f + up * 0.1f;
                TwoBone(th, sh, ft, target, pole);
                if (toe != null) OrientFoot(s, ft, toe, sh, mode, fwd, up);
                maxFootErrCm = Mathf.Max(maxFootErrCm, Vector3.Distance(ft.position, target) * 100f * (lw > 0.95f ? 1f : 0f));
                BlendOne(th, lw); BlendOne(sh, lw); BlendOne(ft, lw); if (toe != null) BlendOne(toe, lw);
            }

            // 5) 무릎 · 팔꿈치 겹침(고치지 않고 잰다)
            Vector3 dummy = Vector3.zero;
            float lp = 0f;
            lp = Mathf.Max(lp, Depenetrate(leg[1].position, 0.06f, ref dummy));
            lp = Mathf.Max(lp, Depenetrate(leg[5].position, 0.06f, ref dummy));
            lp = Mathf.Max(lp, Depenetrate(arm[1].position, 0.05f, ref dummy));
            lp = Mathf.Max(lp, Depenetrate(arm[4].position, 0.05f, ref dummy));
            maxLimbPenCm = Mathf.Max(maxLimbPenCm, lp * 100f * w);
        }

        int IndexOf(Transform t) { for (int i = 0; i < all.Length; i++) if (all[i] == t) return i; return -1; }

        void BlendLocal(int from, int to, float w)
        {
            if (from < 0 || to < 0) return;
            for (int i = from; i < to && i < all.Length; i++) all[i].localRotation = Quaternion.Slerp(savedRot[i], all[i].localRotation, w);
        }

        void BlendOne(Transform t, float w)
        {
            int i = IndexOf(t);
            if (i >= 0) t.localRotation = Quaternion.Slerp(savedRot[i], t.localRotation, w);
        }

        /// <summary>구(p, r)가 주변 물체와 겹친 깊이(m). push에 빠져나갈 방향 × 깊이를 더한다(가장 깊은 것만)</summary>
        float Depenetrate(Vector3 p, float r, ref Vector3 push)
        {
            int n = Physics.OverlapSphereNonAlloc(p, r, near, ~0, QueryTriggerInteraction.Ignore);
            float best = 0f; Vector3 bestDir = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                var col = near[i];
                if (col == null || col.transform == root || col.transform.IsChildOf(root)) continue;
                if (col.GetComponentInParent<GuardAI>() != null) continue; // 사람끼리는 판정하지 않는다
                probe.radius = r;
                if (Physics.ComputePenetration(probe, p, Quaternion.identity, col, col.transform.position, col.transform.rotation, out Vector3 dir, out float dist))
                {
                    if (dist > best) { best = dist; bestDir = dir; }
                }
                else if (!(col is MeshCollider mc && !mc.convex))
                {
                    Vector3 cp = col.ClosestPoint(p);
                    float d = Vector3.Distance(cp, p);
                    if (d > 1e-5f && d < r && r - d > best) { best = r - d; bestDir = (p - cp) / d; }
                }
            }
            if (best > 0f) push += bestDir * best;
            return best;
        }

        static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 poleDir)
        {
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            float l1 = (pb - pa).magnitude, l2 = (pc - pb).magnitude;
            Vector3 toT = target - pa; float d = toT.magnitude;
            if (d < 1e-4f || l1 < 1e-4f || l2 < 1e-4f) return;
            d = Mathf.Clamp(d, Mathf.Abs(l1 - l2) + 1e-3f, (l1 + l2) * 0.999f);
            Vector3 dir = toT / toT.magnitude;
            Vector3 bendDir = Vector3.ProjectOnPlane(poleDir, dir);
            if (bendDir.sqrMagnitude < 1e-6f) bendDir = Vector3.ProjectOnPlane(pb - pa, dir);
            if (bendDir.sqrMagnitude < 1e-6f) return;
            bendDir.Normalize();
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 mid = pa + dir * (cosA * l1) + bendDir * (sinA * l1);
            a.rotation = Quaternion.FromToRotation(pb - pa, mid - pa) * a.rotation;
            pb = b.position; pc = c.position;
            b.rotation = Quaternion.FromToRotation(pc - pb, pa + dir * d - pb) * b.rotation;
        }

        /// <summary>손 방향: 짚기(grip 0) = 손가락 안쪽 · 손바닥 아래, 매달리기(grip 1) = 손가락 위 · 손바닥 벽 쪽</summary>
        void OrientHand(int s, Vector3 fwd, Vector3 up, Vector3 right)
        {
            Transform hd = arm[s * 3 + 2];
            if (middleRoot[s] == null || indexRoot[s] == null || littleRoot[s] == null) return;
            Vector3 finger = (middleRoot[s].position - hd.position).normalized;
            Vector3 lateral = (indexRoot[s].position - littleRoot[s].position).normalized;
            Vector3 palm = Vector3.Cross(finger, lateral) * (s == 1 ? 1f : -1f); // 오른손: 손가락 × 검지쪽 = 손바닥 방향
            if (finger.sqrMagnitude < 0.5f || palm.sqrMagnitude < 0.25f) return;
            Quaternion cur = Quaternion.LookRotation(finger, -palm);
            Quaternion down = Quaternion.LookRotation(fwd, up);          // 손가락 fwd, 손등 up(손바닥 아래)
            Quaternion hook = Quaternion.LookRotation(up, -fwd);         // 손가락 up, 손등 뒤(손바닥 벽 쪽)
            Quaternion want = Quaternion.Slerp(down, hook, grip);
            hd.rotation = want * Quaternion.Inverse(cur) * hd.rotation;
        }

        /// <summary>네 손가락을 손바닥 쪽으로 굽힌다(마디별 각°)</summary>
        void CurlFingers(int s, float a1, float a2, float a3)
        {
            Transform hd = arm[s * 3 + 2];
            if (indexRoot[s] == null || littleRoot[s] == null || middleRoot[s] == null) return;
            Vector3 finger = (middleRoot[s].position - hd.position).normalized;
            Vector3 lateral = (indexRoot[s].position - littleRoot[s].position).normalized;
            Vector3 palm = Vector3.Cross(finger, lateral) * (s == 1 ? 1f : -1f);
            var f = fingers[s];
            for (int k = 0; k < 4; k++)
            {
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = f[k * 3 + j];
                    if (bone == null) continue;
                    Transform child = j < 2 ? f[k * 3 + j + 1] : null;
                    Vector3 segDir = child != null ? (child.position - bone.position) : (j > 0 && f[k * 3 + j - 1] != null ? bone.position - f[k * 3 + j - 1].position : finger);
                    if (segDir.sqrMagnitude < 1e-8f) continue;
                    segDir.Normalize();
                    float ang = j == 0 ? a1 : j == 1 ? a2 : a3;
                    // 굽힘 축: 마디 방향을 손바닥 쪽으로 돌리는 쪽
                    Vector3 axis = Vector3.Cross(segDir, palm);
                    if (axis.sqrMagnitude < 1e-6f) axis = lateral;
                    axis.Normalize();
                    if (Vector3.Dot(Quaternion.AngleAxis(5f, axis) * segDir, palm) < Vector3.Dot(segDir, palm)) axis = -axis;
                    bone.rotation = Quaternion.AngleAxis(ang, axis) * bone.rotation;
                }
            }
        }

        /// <summary>발 방향: 바닥 · 윗면 = 발바닥 아래(발끝은 지금 방향 그대로 수평으로), 벽 = 발볼이 벽에 닿게 발끝 위 · 안쪽(48°)</summary>
        void OrientFoot(int s, Transform ft, Transform toe, Transform shin, int mode, Vector3 fwd, Vector3 up)
        {
            if (mode == FootAir) return;
            Vector3 toeDir = (toe.position - ft.position).normalized;
            Vector3 curUp = footUpKnown[s] ? ft.rotation * footUpLocal[s] : (shin.position - ft.position).normalized;
            curUp = Vector3.ProjectOnPlane(curUp, toeDir);
            if (curUp.sqrMagnitude < 1e-4f || toeDir.sqrMagnitude < 0.5f) return;
            Quaternion cur = Quaternion.LookRotation(toeDir, curUp);
            Quaternion want;
            if (mode == FootWall) want = Quaternion.LookRotation((up * 0.75f + fwd * 0.66f).normalized, (-fwd * 0.75f + up * 0.66f).normalized);
            else
            {
                Vector3 flatToe = Vector3.ProjectOnPlane(toeDir, up);
                if (flatToe.sqrMagnitude < 1e-4f) flatToe = fwd;
                want = Quaternion.LookRotation(flatToe.normalized, up);
            }
            ft.rotation = want * Quaternion.Inverse(cur) * ft.rotation;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 해부학 검사(2026-12-11, 사용자 "모든 동작에 사람이라면 절대 나올 수 없는 구조인 것을 고칠 수 있도록 해").
    /// Unity 근육값 범위(MotionAuditRecorder)와 달리 뼈의 실제 방향으로 잰다 — 리그마다 뼈 축이 달라도 되게
    /// 기준 방향(앞·위·오른쪽, 관절이 굽는 쪽)은 스킨 메시의 바인드 자세에서 한 번 구해 각 뼈의 로컬 축으로 들고 다닌다.
    /// 문턱은 "사람이라면 절대 못 하는" 쪽으로 넉넉하게 잡았다(유연한 사람도 넘지 못하는 값 + 여유).
    ///   무릎·팔꿈치: 반대로 꺾임(과신전) −12° 넘음. 굽는 면이 몸 기준으로 돌아간 각(= 허벅지·위팔을 제 길이 축으로 돌린 각)이
    ///     고관절 70°(사람 최대 안쪽·바깥 돌림 약 45°) / 어깨 120°(약 90°) 넘음. 굽는 면은 세 관절 위치로 정하고, 기준은 골반·가슴에서
    ///     기본 자세의 굽는 면을 최소 회전(스윙)으로 옮긴 것 — 아바타가 비틂을 윗뼈·아랫뼈에 나눠 실어도(armTwist 0.5) 영향이 없다.
    ///     (1판은 윗뼈의 로컬 축으로 재서 비틂 분배를 "옆꺾임"으로 잘못 셌다 — Fable 5.2 독립 검증이 짚음)
    ///   고관절: 앞으로 굽힘 140° / 뒤로 젖힘 35° / 바깥 벌림 60° / 안으로 모음 35° 넘음
    ///   허리(골반 대비 가슴): 비틂 60° / 옆 굽힘 45° / 뒤 젖힘 50° 넘음
    ///   목(가슴 대비 머리): 좌우 돌림 85° / 앞 숙임 75° / 뒤 젖힘 70° / 옆 기울임 50° 넘음
    ///   손목: 아래팔과 손 사이 100° 넘음
    ///   뚫음: 손·팔꿈치가 몸통 깊숙이(반지름의 55%) 들어감, 무릎이 반대쪽 허벅지를 지나감(4cm 안)
    ///     (2026-12-28부터 손·팔꿈치 몸통 뚫음도 고친다: 위팔을 몸통 축 바깥으로 — FixTorso)
    /// </summary>
    public class AnatomyCheck
    {
        public struct Limits
        {
            public float hingeHyper, hipRot, shoulderRot;
            public float hipFlex, hipExt, hipAbd, hipAdd;
            public float spineTwist, spineSide, spineBack;
            public float neckYaw, neckFwd, neckBack, neckRoll;
            public float wrist, torsoDepth, kneeCross;
            // 되돌릴 목표(재는 문턱과 따로): 문턱을 넘은 돌림은 클립 오류라 문턱 바로 아래(68°)로 두면 무릎이 여전히 옆으로 접혀 보였다
            // (Fable 2차 검증: Attack1 고친 뒤 정강이 바깥 약 35°). 사람 고관절 안·바깥 돌림은 각각 약 45°, 어깨는 약 90° →
            // 돌림이 soft를 넘으면 cap을 향해 부드럽게 눌러(tanh, 이어지는 곡선이라 튀지 않음) 문턱을 넘은 값도 cap 안에 둔다.
            public float hipRotSoft, hipRotCap, shoulderRotSoft, shoulderRotCap;
            public static Limits Human => new Limits
            {
                hingeHyper = 12f, hipRot = 70f, shoulderRot = 120f,
                hipFlex = 140f, hipExt = 35f, hipAbd = 60f, hipAdd = 35f,
                spineTwist = 60f, spineSide = 45f, spineBack = 50f,
                neckYaw = 85f, neckFwd = 75f, neckBack = 70f, neckRoll = 50f,
                wrist = 100f, torsoDepth = 0.55f, kneeCross = 0.04f,
                hipRotSoft = 35f, hipRotCap = 45f, shoulderRotSoft = 90f, shoulderRotCap = 110f,
            };
        }

        public Transform hips, chest, neck, head;
        public Transform[] upLeg = new Transform[2], leg = new Transform[2], foot = new Transform[2];
        public Transform[] upArm = new Transform[2], foreArm = new Transform[2], hand = new Transform[2], finger = new Transform[2];
        public bool Valid { get; private set; }
        public string Problem { get; private set; } = "";
        bool bindFromPose; // bindposes가 비어 지금 자세를 바인드로 썼다(HeadFace가 믿지 않는다)

        // 바인드 자세의 기준 방향을 각 뼈 로컬 축으로(바인드 회전의 역 × 메시 공간 방향)
        readonly Dictionary<Transform, Quaternion> bindRot = new Dictionary<Transform, Quaternion>();
        Vector3 bFwd, bUp, bRight;
        Vector3[] kneeN = new Vector3[2], elbowN = new Vector3[2], thighB = new Vector3[2], armB = new Vector3[2];
        // 시간 거르기 칸(매 프레임 문자열을 만들지 않게 번호로): 0~3 무릎·팔꿈치 돌림, 4~7 반대 꺾임, 8~9 고관절 굽힘·젖힘, 10~11 벌림·모음, 12 두 다리 겹침
        readonly float[] smooth = new float[16];
        public int SoftTouches { get; private set; }   // 문턱 아래지만 부드러운 눌림이 걸린 횟수(검사 보고용)
        public void ResetSmooth() { System.Array.Clear(smooth, 0, smooth.Length); SoftTouches = 0; }
        float torsoRadius;

        static readonly string[] SideL = { "Left", "Right" };

        public static AnatomyCheck Build(GameObject root)
        {
            var a = new AnatomyCheck();
            a.Init(root);
            return a;
        }

        Transform Find(Transform root, params string[] names)
        {
            foreach (var n in names)
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == n || t.name.EndsWith(":" + n) || t.name.EndsWith("_" + n) && n.Length > 4) return t;
            return null;
        }

        void Init(GameObject root)
        {
            var an = root.GetComponentInChildren<Animator>();
            var r = root.transform;
            if (an != null && an.isHuman && an.avatar != null)
            {
                hips = an.GetBoneTransform(HumanBodyBones.Hips);
                chest = an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine);
                neck = an.GetBoneTransform(HumanBodyBones.Neck);
                head = an.GetBoneTransform(HumanBodyBones.Head);
                for (int s = 0; s < 2; s++)
                {
                    bool L = s == 0;
                    upLeg[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                    leg[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                    foot[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    upArm[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    foreArm[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    hand[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    finger[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                }
            }
            else
            {
                hips = Find(r, "Hips", "pelvis");
                neck = Find(r, "Neck", "neck_01");
                head = Find(r, "Head", "head");
                chest = neck != null ? neck.parent : Find(r, "Spine2", "Spine1", "Chest");
                for (int s = 0; s < 2; s++)
                {
                    string S = SideL[s];
                    upLeg[s] = Find(r, S + "UpLeg", S + "UpperLeg");
                    leg[s] = Find(r, S + "Leg", S + "LowerLeg");
                    foot[s] = Find(r, S + "Foot");
                    upArm[s] = Find(r, S + "Arm", S + "UpperArm");
                    foreArm[s] = Find(r, S + "ForeArm", S + "LowerArm");
                    hand[s] = Find(r, S + "Hand");
                    finger[s] = Find(r, S + "HandMiddle1", S + "MiddleProximal");
                }
            }
            var need = new List<Transform> { hips, chest, neck, head, upLeg[0], upLeg[1], leg[0], leg[1], foot[0], foot[1], upArm[0], upArm[1], foreArm[0], foreArm[1], hand[0], hand[1] };
            if (need.Contains(null)) { Problem = "뼈를 못 찾음"; return; }

            // 바인드 자세: 스킨 메시들의 bindposes(메시 공간). 없는 뼈는 지금 자세로 대신한다
            var bindPos = new Dictionary<Transform, Vector3>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                var bp = smr.sharedMesh.bindposes;
                var bs = smr.bones;
                for (int i = 0; i < bs.Length && i < bp.Length; i++)
                {
                    if (bs[i] == null || bindRot.ContainsKey(bs[i])) continue;
                    var m = bp[i].inverse;
                    bindRot[bs[i]] = m.rotation;
                    bindPos[bs[i]] = m.GetColumn(3);
                }
            }
            Quaternion BR(Transform t) => bindRot.TryGetValue(t, out var q) ? q : t.rotation;
            Vector3 BP(Transform t) => bindPos.TryGetValue(t, out var p) ? p : t.position;
            foreach (var t in need) if (!bindRot.ContainsKey(t)) { bindRot[t] = t.rotation; bindPos[t] = t.position; }
            // bindposes가 비어 있거나(모두 단위 행렬) 어깨가 한 점에 모인 리그(경비 FBX) → 지금(프리팹 기본) 자세를 바인드로 쓴다
            if (Vector3.Distance(BP(upArm[0]), BP(upArm[1])) < 0.05f)
            {
                Problem = "bindposes 비어 지금 자세를 기준으로 씀";
                bindFromPose = true;
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) { bindRot[t] = t.rotation; bindPos[t] = t.position; }
            }

            bRight = (BP(upArm[1]) - BP(upArm[0])).normalized;
            bUp = Vector3.ProjectOnPlane(BP(head) - BP(hips), bRight).normalized;
            bFwd = Vector3.Cross(bRight, bUp).normalized;
            // 발끝이 앞이어야 한다(아니면 손잡이 방향이 거꾸로 된 리그) — 앞을 뒤집고 오른쪽도 맞춘다
            var toe = foot[0].childCount > 0 ? BP(foot[0].GetChild(0)) - BP(foot[0]) : bFwd;
            if (Vector3.Dot(Vector3.ProjectOnPlane(toe, bUp), bFwd) < 0f) { bFwd = -bFwd; Problem = "앞 방향 뒤집음"; }
            torsoRadius = 0.45f * Vector3.Distance(BP(upArm[0]), BP(upArm[1]));

            for (int s = 0; s < 2; s++)
            {
                // 무릎: 정강이가 뒤(−앞)로 굽는다. 팔꿈치: 아래팔이 앞으로 굽는다.
                // 바인드(메시) 공간 값 — 재는 때 골반(다리)·가슴(팔)의 지금 회전으로 옮긴다
                thighB[s] = (BP(leg[s]) - BP(upLeg[s])).normalized;
                kneeN[s] = Vector3.Cross(thighB[s], -bFwd).normalized;
                armB[s] = (BP(foreArm[s]) - BP(upArm[s])).normalized;
                elbowN[s] = Vector3.Cross(armB[s], bFwd).normalized;
            }
            Valid = true;
        }

        /// <summary>바인드 메시 공간의 방향 v를 뼈 b의 지금 회전으로 옮긴다</summary>
        Vector3 Now(Transform b, Vector3 bindDir) => b.rotation * (Quaternion.Inverse(bindRot[b]) * bindDir);

        /// <summary>2026-12-29 전투 중 상대 보기(CharacterProceduralPose.ApplyCombatGaze): 머리 뼈의 지금 얼굴 앞 · 위 방향(월드).
        /// 바인드(메시) 자세에서 얼굴이 몸 앞을 본다는 것을 기준으로 잰다 — 시작 때의 자세(첫 프레임 클립)를 기준으로 쓴 CharacterProceduralPose.headFwdLocal은
        /// 실제 얼굴과 60°쯤 어긋나 있었다(LimitPlayerHitLean 2026-12-22 3차 설명). bindposes가 비어 지금 자세를 기준으로 쓴 리그는 믿을 수 없어 거짓을 돌려준다.</summary>
        public bool HeadFace(out Vector3 fwd, out Vector3 up)
        {
            fwd = up = Vector3.zero;
            if (!Valid || head == null || bindFromPose) return false;
            fwd = Now(head, bFwd); up = Now(head, bUp);
            return true;
        }
        Vector3 NowLocal(Transform b, Vector3 localAxis) => b.rotation * localAxis;

        static float Deg(float rad) => rad * Mathf.Rad2Deg;

        /// <summary>
        /// 팔다리 하나(뿌리 a, 가운데 b, 끝 c, 부모 par): 기준 굽는 면 = 부모의 지금 회전으로 옮긴 바인드 면을 윗마디 방향까지
        /// 최소 회전(스윙)으로 돌린 것. rot = 기준 면에서 실제 면(세 관절 위치)까지 윗마디 축 둘레 각(굽힘 25° 이상일 때만),
        /// hyper = 기준 면에서 굽는 반대쪽으로 넘어간 각(굽힘 45° 미만일 때만 — 크게 굽으면 rot가 대신 잡는다). bend = 굽힘 각.
        /// </summary>
        public void Limb(Transform par, Transform a, Transform b, Transform c, Vector3 segB, Vector3 nB, out float rot, out float hyper, out float bend, bool arm = false)
        {
            Vector3 p = (b.position - a.position).normalized, q = (c.position - b.position).normalized;
            Vector3 pRef = Now(par, segB), nRef = Now(par, nB);
            nRef = Quaternion.FromToRotation(pRef, p) * nRef;
            bend = Vector3.Angle(p, q);
            rot = 0f; hyper = 0f;
            // 팔을 어깨 높이보다 45° 넘게 들면(머리 위 내려치기 등) 위팔 돌림의 기준 자체가 흔들린다(어깨 관절의 Codman 역설 —
            // 최소 회전 기준이 드는 경로에 따라 수십 도 달라짐). 그 구간은 돌림을 재지 않는다(Attack2·3의 122°가 이 거짓 경보였다).
            bool unreliable = arm && Vector3.Dot(p, Now(par, bUp)) > 0.7071f;
            // 다리도 같은 이유로: 허벅지가 아래에서 110° 넘게 접히면(깊은 웅크림·구르기) 최소 회전 기준이 흔들린다
            if (!arm && Vector3.Dot(p, -Now(par, bUp)) < -0.342f) unreliable = true;
            if (bend >= 25f && !unreliable)
            {
                Vector3 nPos = Vector3.Cross(p, q).normalized;
                rot = Vector3.SignedAngle(Vector3.ProjectOnPlane(nRef, p), nPos, p);
            }
            if (bend < 45f)
            {
                Vector3 bendDir = Vector3.Cross(nRef, p).normalized;   // 바르게 굽으면 끝마디가 가는 쪽
                float signed = Deg(Mathf.Atan2(Vector3.Dot(q, bendDir), Vector3.Dot(q, p)));
                if (signed < 0f) hyper = -signed;
            }
        }

        /// <summary>경첩 관절: 굽힘(+), 과신전(−), 굽는 면에서 옆으로 빠진 각</summary>
        public static void Hinge(Vector3 a, Vector3 b, Vector3 c, Vector3 n, out float flex, out float offPlane)
        {
            Vector3 p = (b - a).normalized, q = (c - b).normalized;
            offPlane = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(q, n), -1f, 1f)));
            Vector3 qp = Vector3.ProjectOnPlane(q, n);
            flex = qp.sqrMagnitude < 1e-6f ? 0f : Vector3.SignedAngle(p, qp, n);
        }

        static float SegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector3.Distance(p, a + ab * t);
        }

        static float SegSegDist(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            float best = float.MaxValue;
            for (int i = 0; i <= 8; i++)
            {
                Vector3 x = Vector3.Lerp(p1, q1, i / 8f);
                best = Mathf.Min(best, SegDist(x, p2, q2));
            }
            return best;
        }

        public struct Hit { public string kind; public float value, limit; }

        /// <summary>지금 자세를 재서 넘은 항목을 돌려준다. value는 넘은 값(도 또는 m), limit은 문턱.</summary>
        public List<Hit> Measure(Limits L, List<Hit> into = null)
        {
            var hits = into ?? new List<Hit>();
            hits.Clear();
            if (!Valid) return hits;
            void Add(string k, float v, float lim) => hits.Add(new Hit { kind = k, value = v, limit = lim });

            Vector3 hF = Now(hips, bFwd), hU = Now(hips, bUp), hR = Now(hips, bRight);
            Vector3 cF = Now(chest, bFwd), cU = Now(chest, bUp), cR = Now(chest, bRight);
            Vector3 dF = Now(head, bFwd), dU = Now(head, bUp), dR = Now(head, bRight);

            for (int s = 0; s < 2; s++)
            {
                string S = s == 0 ? "왼" : "오른";
                // 무릎·팔꿈치: 반대로 꺾임 / 허벅지·위팔이 제 길이 축으로 불가능하게 돌아감
                Limb(hips, upLeg[s], leg[s], foot[s], thighB[s], kneeN[s], out float kRot, out float kHyper, out _);
                if (kHyper > L.hingeHyper) Add(S + " 무릎 반대로 꺾임", kHyper, L.hingeHyper);
                if (Mathf.Abs(kRot) > L.hipRot) Add(S + " 무릎이 몸 기준으로 돌아감", Mathf.Abs(kRot), L.hipRot);
                Limb(chest, upArm[s], foreArm[s], hand[s], armB[s], elbowN[s], out float eRot, out float eHyper, out _, true);
                if (eHyper > L.hingeHyper) Add(S + " 팔꿈치 반대로 꺾임", eHyper, L.hingeHyper);
                if (Mathf.Abs(eRot) > L.shoulderRot) Add(S + " 팔꿈치가 몸 기준으로 돌아감", Mathf.Abs(eRot), L.shoulderRot);
                // 고관절(골반 기준 허벅지 방향)
                Vector3 d = (leg[s].position - upLeg[s].position).normalized;
                float sag = Deg(Mathf.Atan2(Vector3.Dot(d, hF), -Vector3.Dot(d, hU)));
                // 허벅지가 골반 위쪽으로 넘어가면 atan2가 ±180°에서 뒤집혀 깊은 굽힘(예: 190°)이 뒤로 젖힘(−170°)으로 읽힌다(전투 구르기 169.5°).
                // 사람 고관절은 뒤로 120° 넘게 젖혀지지 않으므로 그 구간은 굽힘으로 읽는다(되돌릴 때도 가까운 쪽으로 돈다).
                if (sag < -120f) sag += 360f;
                float outward = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(d, s == 0 ? -hR : hR), -1f, 1f)));
                if (sag > L.hipFlex) Add(S + " 고관절 과굴곡", sag, L.hipFlex);
                if (sag < -L.hipExt) Add(S + " 고관절 뒤로 과신전", -sag, L.hipExt);
                if (outward > L.hipAbd) Add(S + " 다리 과하게 벌림", outward, L.hipAbd);
                if (outward < -L.hipAdd) Add(S + " 다리가 몸 안쪽으로 넘어감", -outward, L.hipAdd);
                // 손목
                if (finger[s] != null)
                {
                    float w = Vector3.Angle(hand[s].position - foreArm[s].position, finger[s].position - hand[s].position);
                    if (w > L.wrist) Add(S + " 손목 꺾임", w, L.wrist);
                }
                // 몸통 뚫음: 손·팔꿈치가 몸통 축에 너무 가까움(어깨 아래만 — 어깨 관절 자체는 몸통 가장자리다)
                Vector3 a0 = hips.position, a1 = Vector3.Lerp(hips.position, neck.position, 0.8f);
                float deep = L.torsoDepth * torsoRadius;
                Vector3 hp = finger[s] != null ? Vector3.Lerp(hand[s].position, finger[s].position, 0.5f) : hand[s].position;
                float dh = SegDist(hp, a0, a1);
                if (dh < deep) Add(S + " 손이 몸통을 뚫음", deep - dh, deep);
                float de = SegDist(foreArm[s].position, a0, a1);
                if (de < deep) Add(S + " 팔꿈치가 몸통을 뚫음", deep - de, deep);
            }
            // 무릎이 반대쪽 허벅지를 지나감
            float kx = Mathf.Min(SegSegDist(upLeg[0].position, leg[0].position, upLeg[1].position, leg[1].position),
                                 SegSegDist(leg[0].position, foot[0].position, leg[1].position, foot[1].position));
            if (kx < L.kneeCross) Add("두 다리가 서로 뚫음", L.kneeCross - kx, L.kneeCross);

            // 허리: 골반 대비 가슴
            // 비틂은 오른쪽 축으로 잰다(앞으로 크게 숙이면 가슴 앞 방향이 골반 위쪽과 겹쳐 비틂이 엉터리가 된다)
            float twist = Vector3.SignedAngle(Vector3.ProjectOnPlane(hR, hU), Vector3.ProjectOnPlane(cR, hU), hU);
            float side = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(cU, hR), -1f, 1f)));
            float back = Deg(Mathf.Atan2(-Vector3.Dot(cU, hF), Vector3.Dot(cU, hU)));
            if (Mathf.Abs(twist) > L.spineTwist) Add("허리 과하게 비틂", Mathf.Abs(twist), L.spineTwist);
            if (Mathf.Abs(side) > L.spineSide) Add("허리 옆으로 과하게 굽음", Mathf.Abs(side), L.spineSide);
            if (back > L.spineBack) Add("허리 뒤로 과하게 젖힘", back, L.spineBack);
            // 목: 가슴 대비 머리
            float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(cR, cU), Vector3.ProjectOnPlane(dR, cU), cU);
            float pitch = Deg(Mathf.Atan2(Vector3.Dot(dF, -cU), Vector3.Dot(dF, cF)));   // + 숙임
            float roll = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(dU, cR), -1f, 1f)));
            if (Mathf.Abs(yaw) > L.neckYaw) Add("고개 과하게 돌림", Mathf.Abs(yaw), L.neckYaw);
            if (pitch > L.neckFwd) Add("고개 과하게 숙임", pitch, L.neckFwd);
            if (-pitch > L.neckBack) Add("고개 과하게 젖힘", -pitch, L.neckBack);
            if (Mathf.Abs(roll) > L.neckRoll) Add("고개 옆으로 과하게 기울임", Mathf.Abs(roll), L.neckRoll);
            return hits;
        }

        // ---------------------------------------------------------------- 고치기
        static Quaternion RotAbout(Vector3 axis, float deg) => Quaternion.AngleAxis(deg, axis);

        /// <summary>뼈 b를 피벗(b 자신) 기준으로 세계 회전 q만큼 돌리되, 자식 child의 세계 회전은 그대로 둔다(child가 있으면)</summary>
        static void TurnKeepChild(Transform b, Quaternion q, Transform child)
        {
            Quaternion keep = child != null ? child.rotation : Quaternion.identity;
            b.rotation = q * b.rotation;
            if (child != null) child.rotation = keep;
        }

        /// <summary>
        /// 문턱을 넘은 자세를 문턱 안(여유 margin°)으로 되돌린다. 돌려준 값 = 고친 항목 수.
        /// 무릎·팔꿈치 옆꺾임은 윗뼈(허벅지·위팔)를 제 길이 축으로 돌려(관절 위치 그대로) 굽는 면을 맞추고 아랫뼈의 세계 회전은 지켜
        /// 발·손 자리가 움직이지 않는다. 나머지는 넘은 만큼만 되돌린다.
        /// </summary>
        public int Correct(Limits L, float margin = 2f, float dt = -1f)
        {
            if (!Valid) return 0;
            int fixedN = 0;
            for (int s = 0; s < 2; s++)
            {
                // 고관절(허벅지 방향): 굽힘·젖힘은 골반 오른쪽 축, 벌림·모음은 골반 앞 축으로 돌린다(발이 조금 움직인다)
                Vector3 hF = Now(hips, bFwd), hU = Now(hips, bUp), hR = Now(hips, bRight);
                Vector3 d = (leg[s].position - upLeg[s].position).normalized;
                float sag = Deg(Mathf.Atan2(Vector3.Dot(d, hF), -Vector3.Dot(d, hU)));
                // 허벅지가 골반 위쪽으로 넘어가면 atan2가 ±180°에서 뒤집혀 깊은 굽힘(예: 190°)이 뒤로 젖힘(−170°)으로 읽힌다(전투 구르기 169.5°).
                // 사람 고관절은 뒤로 120° 넘게 젖혀지지 않으므로 그 구간은 굽힘으로 읽는다(되돌릴 때도 가까운 쪽으로 돈다).
                if (sag < -120f) sag += 360f;
                Vector3 outAx = s == 0 ? -hR : hR;
                float outward = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(d, outAx), -1f, 1f)));
                // 고관절도 시간에 거른다(Fable 2차: 전투 65.8° 젖힘을 한 프레임에 33° 돌려 발이 0.4~0.5m 튀었다)
                float dSag0 = sag > L.hipFlex ? L.hipFlex - margin - sag : sag < -L.hipExt ? -L.hipExt + margin - sag : 0f;
                float dSag = Smooth(8 + s, dSag0, dt);
                if (Mathf.Abs(dSag) > 0.01f)
                {
                    // 앞으로 굽힘(+) = 아래에서 앞으로 → 오른쪽 축 기준 회전 방향은 실제로 재서 맞춘다
                    Vector3 ax = Vector3.Cross(-hU, hF).normalized;
                    TurnKeepChild(upLeg[s], RotAbout(ax, dSag), null);
                    if (dSag0 != 0f) fixedN++;
                }
                float dOut0 = outward > L.hipAbd ? L.hipAbd - margin - outward : outward < -L.hipAdd ? -L.hipAdd + margin - outward : 0f;
                float dOut = Smooth(10 + s, dOut0, dt);
                if (Mathf.Abs(dOut) > 0.01f)
                {
                    Vector3 cur = (leg[s].position - upLeg[s].position).normalized;
                    Vector3 ax = Vector3.Cross(Vector3.ProjectOnPlane(cur, outAx).normalized, outAx).normalized;
                    TurnKeepChild(upLeg[s], RotAbout(ax, dOut), null);
                    if (dOut0 != 0f) fixedN++;
                }
                fixedN += FixLimb(hips, upLeg[s], leg[s], foot[s], thighB[s], kneeN[s], L.hipRot, L.hipRotSoft, L.hipRotCap, L.hingeHyper, margin, dt, s);
                fixedN += FixLimb(chest, upArm[s], foreArm[s], hand[s], armB[s], elbowN[s], L.shoulderRot, L.shoulderRotSoft, L.shoulderRotCap, L.hingeHyper, margin, dt, 2 + s, true);
                // 손목
                if (finger[s] != null)
                {
                    Vector3 fa = hand[s].position - foreArm[s].position, hd = finger[s].position - hand[s].position;
                    float w = Vector3.Angle(fa, hd);
                    if (w > L.wrist)
                    {
                        Vector3 ax = Vector3.Cross(hd, fa).normalized;
                        if (ax.sqrMagnitude > 0.5f) { TurnKeepChild(hand[s], RotAbout(ax, w - (L.wrist - margin)), null); fixedN++; }
                    }
                }
            }
            // 두 다리가 서로 뚫음: 허벅지를 바깥으로 벌려 뼈 축 사이를 kneeCross + 1cm로(무릎·발이 1~2cm 바깥으로 간다)
            // 원인(웅크려 걷기 보폭 줄이기)은 CharacterProceduralPose.ApplyStealthCrouch에서 고쳤고 이것은 안전망이다
            {
                float kx = Mathf.Min(SegSegDist(upLeg[0].position, leg[0].position, upLeg[1].position, leg[1].position),
                                     SegSegDist(leg[0].position, foot[0].position, leg[1].position, foot[1].position));
                float need = kx < L.kneeCross ? L.kneeCross + 0.01f - kx : 0f;
                // 2026-12-28 실행판 웅크려 걷기 「두 다리가 서로 뚫음」 3프레임: 천천히 따라가(Smooth) 갑자기 깊어지는 프레임에 2~3프레임 늦었다 →
                // 깊어질 때는 이 프레임에 바로 벌리고, 풀릴 때만 천천히 돌아온다
                float amt = SmoothRise(12, need, dt);
                if (amt > 0.0005f)
                {
                    Vector3 hR = Now(hips, bRight);
                    for (int s = 0; s < 2; s++)
                    {
                        Vector3 outAx = s == 0 ? -hR : hR;
                        Vector3 cur = leg[s].position - upLeg[s].position;
                        float len = cur.magnitude;
                        if (len < 0.05f) continue;
                        Vector3 ax = Vector3.Cross(Vector3.ProjectOnPlane(cur / len, outAx).normalized, outAx).normalized;
                        TurnKeepChild(upLeg[s], RotAbout(ax, Deg(amt * 0.5f / len)), null);
                    }
                    if (need > 0f) fixedN++;
                }
            }
            // 허리(골반 대비 가슴): 가슴 뼈를 넘은 만큼 되돌림(팔·머리는 따라간다)
            {
                Vector3 hF = Now(hips, bFwd), hU = Now(hips, bUp), hR = Now(hips, bRight);
                Vector3 cU = Now(chest, bUp), cR = Now(chest, bRight);
                float twist = Vector3.SignedAngle(Vector3.ProjectOnPlane(hR, hU), Vector3.ProjectOnPlane(cR, hU), hU);
                if (Mathf.Abs(twist) > L.spineTwist) { TurnKeepChild(chest, RotAbout(hU, -(Mathf.Abs(twist) - L.spineTwist + margin) * Mathf.Sign(twist)), null); fixedN++; }
                cU = Now(chest, bUp);
                float side = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(cU, hR), -1f, 1f)));
                if (Mathf.Abs(side) > L.spineSide) { TurnKeepChild(chest, Quaternion.FromToRotation(cU, Vector3.Slerp(cU, Vector3.ProjectOnPlane(cU, hR).normalized, (Mathf.Abs(side) - L.spineSide + margin) / Mathf.Abs(side))), null); fixedN++; }
                cU = Now(chest, bUp);
                float back = Deg(Mathf.Atan2(-Vector3.Dot(cU, hF), Vector3.Dot(cU, hU)));
                if (back > L.spineBack) { TurnKeepChild(chest, RotAbout(Vector3.Cross(cU, hF).normalized, back - L.spineBack + margin), null); fixedN++; }
            }
            // 목(가슴 대비 머리): 머리 뼈를 넘은 만큼 되돌림
            {
                Vector3 cF = Now(chest, bFwd), cU = Now(chest, bUp), cR = Now(chest, bRight);
                Vector3 dR = Now(head, bRight);
                float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(cR, cU), Vector3.ProjectOnPlane(dR, cU), cU);
                if (Mathf.Abs(yaw) > L.neckYaw) { TurnKeepChild(head, RotAbout(cU, -(Mathf.Abs(yaw) - L.neckYaw + margin) * Mathf.Sign(yaw)), null); fixedN++; }
                Vector3 dF = Now(head, bFwd);
                float pitch = Deg(Mathf.Atan2(Vector3.Dot(dF, -cU), Vector3.Dot(dF, cF)));
                float over = pitch > L.neckFwd ? pitch - L.neckFwd + margin : -pitch > L.neckBack ? pitch + L.neckBack - margin : 0f;
                if (over != 0f) { TurnKeepChild(head, RotAbout(Vector3.Cross(dF, -cU).normalized, -over), null); fixedN++; }
                Vector3 dU = Now(head, bUp);
                float roll = Deg(Mathf.Asin(Mathf.Clamp(Vector3.Dot(dU, cR), -1f, 1f)));
                if (Mathf.Abs(roll) > L.neckRoll) { TurnKeepChild(head, Quaternion.FromToRotation(dU, Vector3.Slerp(dU, Vector3.ProjectOnPlane(dU, cR).normalized, (Mathf.Abs(roll) - L.neckRoll + margin) / Mathf.Abs(roll))), null); fixedN++; }
            }
            // 손 · 팔꿈치 몸통 뚫음(허리 · 목 보정 뒤: 가슴이 돌면 팔도 따라 움직인다)
            for (int s = 0; s < 2; s++) fixedN += FixTorso(s, L, dt);
            return fixedN;
        }

        /// <summary>Smooth와 같되 목표가 지금 양보다 크면(더 깊어짐) 이 프레임에 바로 그 양으로</summary>
        float SmoothRise(int key, float target, float dt)
        {
            if (dt < 0f || target >= smooth[key]) { smooth[key] = target; return target; }
            return Smooth(key, target, dt);
        }

        // ---------------------------------------------------------------- 몸통 뚫음 보정(2026-12-28)
        // 실행판 웅크려 걷기(CrouchWalk): 「왼 팔꿈치가 몸통을 뚫음 1~2프레임」, 「왼 손이 몸통을 뚫음 2프레임, 최악 6.4cm」. 전에는 재기만 하고 고치지 않았다.
        // 손(손바닥 가운데) · 팔꿈치가 몸통 축(골반~목 80%)에서 torsoDepth × 반지름 + TorsoClear보다 가까우면, 더 깊은 점을 골라
        // 어깨를 피벗으로 위팔을 그 점이 몸통 축에서 멀어지는 쪽으로 모자란 만큼 돌린다(아래팔 · 손은 위팔을 따라간다).
        // 떨림 방지(HandClear의 HcKeepFromLastFrame과 같은 방식): 앞 프레임에 쓴 위팔 보정(부모 기준)에서 이번 답 쪽으로
        // TorsoKeepTime초 시간 상수로 옮긴 자세를 먼저 대 보고, 이번 답보다 0.5mm 넘게 깊지 않으면 그것을 쓴다. 더 깊으면 이번 답(바로 늘림).
        const float TorsoKeepTime = 0.12f;   // 이어 받기 시간 상수(초)
        const float TorsoClear = 0.005f;     // 문턱보다 이만큼(m) 더 밖으로(문턱에 걸친 채 재기 · 고치기가 오가지 않게)
        const float TorsoStepMax = 20f, TorsoTotalMax = 45f; // 한 번 · 합쳐 돌리는 위팔 각 상한(도)
        readonly Quaternion[] torsoKeep = { Quaternion.identity, Quaternion.identity };
        readonly int[] torsoKeepFrame = { -9, -9 };
        /// <summary>시험 기록용: 몸통 뚫음을 고친 프레임 수 / 이어 받은 자세를 쓴 횟수 / 깊어서 이번 답을 쓴 횟수</summary>
        public static long TorsoFixes, TorsoKeepUsed, TorsoKeepSnap;

        static Vector3 ClosestOnSeg(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return a + ab * t;
        }

        /// <summary>손 · 팔꿈치가 몸통 축에서 want(m)보다 가까운 양(m, 없으면 0). pt = 더 깊은 점, outDir = 그 점이 축에서 멀어지는 방향</summary>
        float TorsoShort(int s, float want, out Vector3 pt, out Vector3 outDir)
        {
            Vector3 a0 = hips.position, a1 = Vector3.Lerp(hips.position, neck.position, 0.8f);
            Vector3 hp = finger[s] != null ? Vector3.Lerp(hand[s].position, finger[s].position, 0.5f) : hand[s].position;
            float best = 0f; pt = hp; outDir = Vector3.zero;
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = i == 0 ? hp : foreArm[s].position;
                Vector3 off = p - ClosestOnSeg(p, a0, a1);
                float d = off.magnitude, sh = want - d;
                if (sh <= best) continue;
                best = sh; pt = p;
                outDir = d > 1e-4f ? off / d : Now(hips, bRight) * (s == 0 ? -1f : 1f); // 축 위에 있으면 그 쪽 옆으로
            }
            return best;
        }

        int FixTorso(int s, Limits L, float dt)
        {
            Transform up = upArm[s];
            float want = L.torsoDepth * torsoRadius + TorsoClear;
            Quaternion bu = up.localRotation;
            float sh0 = TorsoShort(s, want, out Vector3 p, out Vector3 od);
            bool hit = sh0 > 0.0005f;
            float total = 0f;
            for (int it = 0; it < 4 && sh0 > 0.0005f && total < TorsoTotalMax; it++)
            {
                Vector3 r = p - up.position;
                Vector3 ax = Vector3.Cross(r, od);   // r을 od 쪽으로 돌리는 축(Unity: AngleAxis(+, a×b)는 a를 b 쪽으로)
                if (ax.sqrMagnitude < 1e-8f) break;
                ax.Normalize();
                float rp = Vector3.ProjectOnPlane(r, ax).magnitude;
                if (rp < 0.05f) break;
                float deg = Mathf.Min(Mathf.Min(Deg((sh0 + 0.002f) / rp), TorsoStepMax), TorsoTotalMax - total); // 인자 셋 Min은 배열을 만들어 쓰지 않는다
                up.rotation = Quaternion.AngleAxis(deg, ax) * up.rotation;
                total += deg;
                sh0 = TorsoShort(s, want, out p, out od);
            }
            if (hit) TorsoFixes++;
            // 앞 프레임 보정 이어 받기(dt < 0 = 검사기: 바로 · dt == 0 = 일시정지: 앞 보정 그대로)
            Quaternion su = up.localRotation, dU = su * Quaternion.Inverse(bu);
            int fr = Time.frameCount;
            bool had = torsoKeepFrame[s] == fr - 1;
            torsoKeepFrame[s] = fr;
            Quaternion prev = torsoKeep[s];
            torsoKeep[s] = dU;
            if (!had || dt < 0f) return hit ? 1 : 0;
            if (Quaternion.Angle(prev, dU) < 0.05f) return hit ? 1 : 0;
            float a = dt > 0f ? 1f - Mathf.Exp(-dt / TorsoKeepTime) : 0f;
            Quaternion c = Quaternion.Slerp(prev, dU, a);
            float solSh = TorsoShort(s, want, out _, out _);
            up.localRotation = c * bu;
            float keepSh = TorsoShort(s, want, out _, out _);
            if (keepSh <= Mathf.Max(solSh, 0f) + 0.0005f) { torsoKeep[s] = c; TorsoKeepUsed++; return hit ? 1 : 0; }
            up.localRotation = su; TorsoKeepSnap++; // 이어 받은 자세가 더 깊음 → 이번 답
            return hit ? 1 : 0;
        }

        /// <summary>뚫음 항목만 잰다(손 · 팔꿈치 몸통 뚫음, 두 다리 서로 뚫음) — 지킴이가 고친 뒤 남은 것을 세려고(2026-12-28)</summary>
        public List<Hit> MeasurePen(Limits L, List<Hit> into)
        {
            var hits = into ?? new List<Hit>();
            hits.Clear();
            if (!Valid) return hits;
            float deep = L.torsoDepth * torsoRadius;
            for (int s = 0; s < 2; s++)
            {
                string S = s == 0 ? "왼" : "오른";
                Vector3 a0 = hips.position, a1 = Vector3.Lerp(hips.position, neck.position, 0.8f);
                Vector3 hp = finger[s] != null ? Vector3.Lerp(hand[s].position, finger[s].position, 0.5f) : hand[s].position;
                float dh = SegDist(hp, a0, a1);
                if (dh < deep) hits.Add(new Hit { kind = S + " 손이 몸통을 뚫음", value = deep - dh, limit = deep });
                float de = SegDist(foreArm[s].position, a0, a1);
                if (de < deep) hits.Add(new Hit { kind = S + " 팔꿈치가 몸통을 뚫음", value = deep - de, limit = deep });
            }
            float kx = Mathf.Min(SegSegDist(upLeg[0].position, leg[0].position, upLeg[1].position, leg[1].position),
                                 SegSegDist(leg[0].position, foot[0].position, leg[1].position, foot[1].position));
            if (kx < L.kneeCross) hits.Add(new Hit { kind = "두 다리가 서로 뚫음", value = L.kneeCross - kx, limit = L.kneeCross });
            return hits;
        }

        /// <summary>
        /// 고칠 양을 시간에 거른다(dt ≤ 0이면 바로). 문턱을 넘는 첫 프레임에 관절이 한 번에 튀지 않게 — 올라갈 때 빠르게(약 0.05초),
        /// 내려갈 때 조금 느리게(약 0.1초). 애니메이터가 매 프레임 자세를 새로 쓰므로 쌓이지 않는다.
        /// </summary>
        float Smooth(int key, float target, float dt)
        {
            if (dt < 0f) { smooth[key] = target; return target; }   // 검사기: 바로
            float cur = smooth[key];
            if (dt == 0f) return cur;                                 // 일시정지: 지난 양 그대로(바로 고치면 멈춘 화면에서 튄다)
            float rate = Mathf.Abs(target) > Mathf.Abs(cur) ? 20f : 10f;
            cur = Mathf.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));
            smooth[key] = cur;
            return cur;
        }

        /// <summary>
        /// 팔다리: (1) 몸 기준으로 너무 돌아간 굽는 면은 뿌리→끝 축 둘레로 가운데 관절을 돌려(무릎·팔꿈치 방향 IK) 되돌린다 —
        /// 뿌리·끝 위치와 끝 뼈(발·손)의 세계 회전은 그대로. (2) 반대로 꺾인 것은 아랫마디를 굽는 쪽으로 돌린다(끝이 조금 움직인다).
        /// </summary>
        static float SoftCap(float r, float soft, float cap) => r <= soft ? r : soft + (cap - soft) * (float)System.Math.Tanh((r - soft) / (cap - soft));

        int FixLimb(Transform par, Transform a, Transform b, Transform c, Vector3 segB, Vector3 nB, float rotLim, float soft, float cap, float hyperLim, float margin, float dt, int key, bool arm = false)
        {
            int n = 0;
            Limb(par, a, b, c, segB, nB, out float rot, out float hyper, out float bend, arm);
            float ar = Mathf.Abs(rot);
            float over0 = ar > soft ? (ar - SoftCap(ar, soft, cap)) * Mathf.Sign(rot) : 0f;
            if (Mathf.Abs(over0) < 0.05f) over0 = 0f;
            else if (ar <= rotLim) SoftTouches++;
            float amt = Smooth(key, over0, dt);
            // 뿌리→끝 축 둘레 회전은 윗마디 축 둘레 각과 1:1이 아니므로 3번 나눠 맞춘다.
            // 목표: 넘은 양 over0 중 거른 비율 k만큼 없앤다 → 남길 넘침 = over0·(1−k).
            float k = Mathf.Abs(over0) > 1e-3f ? Mathf.Clamp01(amt / over0) : 0f;
            for (int it = 0; it < 3; it++)
            {
                float step;
                if (Mathf.Abs(over0) > 1e-3f)
                {
                    Limb(par, a, b, c, segB, nB, out rot, out _, out _, arm);
                    float target = (ar - Mathf.Abs(over0)) * Mathf.Sign(over0);
                    float excess = Mathf.Sign(rot) == Mathf.Sign(over0) && Mathf.Abs(rot) > Mathf.Abs(target) ? rot - target : 0f;
                    step = excess - over0 * (1f - k);
                    if (step * over0 <= 0f) break;            // 이미 목표만큼 줄었다
                }
                else step = it == 0 ? amt : 0f;               // 문턱 아래로 돌아온 뒤 거름이 남은 양만 한 번
                if (Mathf.Abs(step) < 0.01f) break;
                Vector3 axis = c.position - a.position;
                if (axis.sqrMagnitude < 1e-6f) break;
                Quaternion keep = c.rotation;
                a.rotation = Quaternion.AngleAxis(-step, axis.normalized) * a.rotation;
                c.rotation = keep;
                if (ar > rotLim) n = 1;
                if (Mathf.Abs(over0) <= 1e-3f) break;
            }
            Limb(par, a, b, c, segB, nB, out rot, out hyper, out bend, arm);
            float hov = hyper > hyperLim ? hyper - (hyperLim - margin) : 0f;
            float hamt = Smooth(4 + key, hov, dt);
            if (hamt > 0.01f)
            {
                Vector3 p = (b.position - a.position).normalized;
                Vector3 nRef = Quaternion.FromToRotation(Now(par, segB), p) * Now(par, nB);
                Vector3 ax = Vector3.ProjectOnPlane(nRef, p).normalized;
                if (ax.sqrMagnitude > 0.5f) { b.rotation = Quaternion.AngleAxis(hamt, ax) * b.rotation; if (hov > 0f) n = 1; }
            }
            return n;
        }

        /// <summary>뼈대 그림용 선분(골반 기준 앞·위·오른쪽 축과 함께)</summary>
        public List<(Vector3 a, Vector3 b)> Segments()
        {
            var l = new List<(Vector3, Vector3)> { (hips.position, chest.position), (chest.position, neck.position), (neck.position, head.position) };
            for (int s = 0; s < 2; s++)
            {
                l.Add((hips.position, upLeg[s].position)); l.Add((upLeg[s].position, leg[s].position)); l.Add((leg[s].position, foot[s].position));
                if (foot[s].childCount > 0) l.Add((foot[s].position, foot[s].GetChild(0).position));
                l.Add((chest.position, upArm[s].position)); l.Add((upArm[s].position, foreArm[s].position)); l.Add((foreArm[s].position, hand[s].position));
                if (finger[s] != null) l.Add((hand[s].position, finger[s].position));
            }
            return l;
        }
        public void Frame(out Vector3 fwd, out Vector3 up, out Vector3 right) { fwd = Now(hips, bFwd); up = Now(hips, bUp); right = Now(hips, bRight); }

        /// <summary>바인드 자세 스스로 재기: 문턱을 넘으면 리그 기준이 잘못된 것(검사기 자체 점검)</summary>
        public string Describe() => Valid ? $"몸통 반지름 {torsoRadius:0.00}m" + (Problem != "" ? " · " + Problem : "") : Problem;
    }
}

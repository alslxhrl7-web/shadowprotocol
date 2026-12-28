using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 진압봉 휘두르기(2026-12-18 사용자 "봉있는데 봉으로 휘둘러야지 손이 나가는것도 이상하다"):
    /// 경비 근접 공격 클립은 주먹 지르기라, 봉을 쥔 오른팔을 코드로 덮어써 내려치기로 바꾼다.
    ///  - 예고(GuardCombat 예고): 손이 오른쪽 옆으로 돌아 머리 오른쪽 앞 위로 치켜든다(봉 끝은 위 · 뒤), 몸통은 오른 어깨를 뒤로.
    ///  - 예고 끝 Lead초 전부터: 머리 위 → 몸 앞 왼쪽 아래로 대각선 내려치기. 피해가 들어가는 순간 봉은 상대 어깨 높이.
    ///  - 회복: 남은 회복 시간 동안 원래 자세로 풀어 준다. 봉이 주인공 몸에 들어가면 손목을 꺾어 막는다.
    /// 팔은 두 마디 IK(위팔 · 아래팔), 손목은 봉 끝 방향을 맞춘다. 봉을 놓쳤거나 쓰러졌으면 하지 않는다.
    /// 2026-12-26 다시(사용자 "사람 몸은 중력으로 자연스럽게 내려치는데 … 사람의 손이면 절대 나올 수 없는 각도로 꺾이니까 고쳐"):
    ///  - 손목은 세 축(굽힘 · 젖힘 / 엄지 쪽 · 새끼 쪽 꺾임 / 아래팔 비틀림) 모두 사람 한계 안(ArmJoints). 팔꿈치 방향은 고정점이 아니라 단계마다 옮긴다
    ///    (치켜들 때 어깨 앞 · 바깥 위, 내려칠 때 아래 · 바깥, 끝에는 아래 · 뒤).
    ///  - 치켜듦(느리게 올려 꼭대기에서 TopPause초 멈칫, 봉 끝이 무게로 조금 더 넘어감) → 내려침(Lead초, 몸통 → 손 → 손목 순서, 처음 느리고 끝이 빠름)
    ///    → 타격(예고 끝, 시점은 그대로) → 따라가기(Follow초, 감속) → 풀어 줌. 손목은 내려오는 동안 엄지 쪽으로 젖혀 봉 끝이 손보다 늦게 따라오다 맞는 순간 새끼 쪽으로 꺾인다.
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
        // 2026-12-26: 꼭대기 손 자리를 머리 옆 뒤(0.30, 1.78, −0.12) → 머리 오른쪽 앞 위로. 뒤에 두면 팔꿈치가 옆 · 뒤로 빠져 봉을 뒤로 넘기려면 아래팔을 90도 넘게 뒤쳐야 했다
        // 손 자리는 「파고든 몸」 기준이다(골반이 앞으로 나간 만큼 함께 옮긴다) — 예전엔 발 기준이라 파고들수록 손이 몸 뒤로 처졌다가 맞는 순간 앞으로 튀었다
        public static Vector3 RaisedHand = new Vector3(0.28f, 1.72f, 0.0f), StrikeHand = new Vector3(-0.10f, 0.95f, 0.28f);
        /// <summary>내려치는 길: 꼭대기 → (SwingCtrl) → 맞는 자리 HitHand → (FollowCtrl) → 끝 StrikeHand. 팔꿈치를 굽힌 채 머리 높이에서 앞 · 바깥으로 나갔다가 펴지며 왼쪽 아래로</summary>
        public static Vector3 RaiseCtrl = new Vector3(0.62f, 1.30f, 0.15f), SwingCtrl = new Vector3(0.36f, 1.80f, 0.22f), HitHand = new Vector3(0.28f, 1.55f, 0.40f), FollowCtrl = new Vector3(0.25f, 1.25f, 0.40f);
        /// <summary>봉 끝 방향: 꼭대기(뒤 · 조금 위 — 머리 위로 넘긴 봉) · 멈칫하는 동안 무게로 더 넘어간 방향.
        /// 손이 머리 위에 있으면 엄지 쪽(봉 끝)은 어깨 쪽 = 뒤를 향한다. 봉을 곧추세우려면 손목을 새끼 쪽으로 한계(35도)까지 꺾어야 해서 뒤로 눕힌다</summary>
        public static Vector3 RaisedTip = new Vector3(0.05f, 0.22f, -0.97f), RaisedTipSettle = new Vector3(0.05f, -0.05f, -1.0f);
        /// <summary>팔꿈치가 향하는 자리(경비 몸 기준): 꼭대기 · 타격 · 끝</summary>
        public static Vector3 ElbowTop = new Vector3(0.50f, 1.45f, 0.50f), ElbowHit = new Vector3(0.80f, 1.15f, 0.15f), ElbowEnd = new Vector3(0.50f, 0.85f, -0.15f);
        /// <summary>내려치는 시간(타격 전, 초) · 따라가는 시간(타격 뒤, 초) · 꼭대기 멈칫(초)</summary>
        public static float Lead = 0.18f, Follow = 0.24f, TopPause = 0.07f;
        /// <summary>몸통: 치켜들 때 오른 어깨 뒤로 · 뒤로 젖힘 → 타격 때 앞으로 돌고 숙임 → 따라가며 조금 더 숙임(도)</summary>
        public static float RaiseYaw = 22f, StrikeYaw = -18f, RaisePitch = -7f, StrikePitch = 8f, FollowPitch = 12f;
        /// <summary>내려오는 동안 손목(봉 끝이 늦게 따라옴): 손등 쪽 젖힘 · 엄지 쪽 꺾임(도). 맞는 순간까지 아래팔이 엎쳐 가는 각(도). 따라가기 끝: 새끼 쪽 꺾임 · 더 엎침(도)</summary>
        public static float CockExt = 10f, CockRadial = 15f, HitPron = 45f, EndUlnar = 28f, EndPron = 15f;
        const float PlayerRadius = 0.30f, PlayerHeight = 1.85f;
        /// <summary>타격 순간 봉이 어깨에 내려오는 각도(수평 아래로, 도) · 봉에서 맞는 자리(손잡이에서 봉 길이의 비율) · 팔을 펴는 한도(팔 길이 비율)</summary>
        public static float HitAngle = 5f, HitAlong = 0.93f, ArmLimit = 0.94f, MaxLean = 6f;
        /// <summary>
        /// 타격 순간 봉이 누운 방향(위에서 볼 때 경비 정면에서 왼쪽으로, 도). 2026-12-26: 예전엔 봉을 팔과 같은 세로 면에서 28도 아래로 꽂았는데,
        /// 주먹으로 쥔 봉은 아래팔과 직각에서 새끼 쪽 35도까지만 눕는다 — 앞으로 뻗은 팔에서 봉을 앞 · 아래로 꽂으려면 아래팔을 90도 넘게 엎치고 손목을 76도 굽혀야 했다.
        /// 사람이 봉으로 어깨를 내려칠 때처럼 팔꿈치를 바깥으로 벌리고 봉을 비스듬히 눕혀(앞 · 왼쪽) 위에서 내려 얹는다.
        /// </summary>
        public static float HitSide = 60f;
        /// <summary>내려칠 때 파고들어 맞출 거리(m) · 파고드는 최대 거리(m)</summary>
        public static float LungeTo = 0.75f, MaxLunge = 0.8f, LungeSpeed = 3.0f;
        Vector3 lungeDir; float lungeMax, lungeNow;
        /// <summary>시험용: 지금 · 이번 휘두르기 최대 파고든 거리(m)</summary>
        public float Lunge { get; private set; }
        public float MaxLungeUsed { get; private set; }
        /// <summary>시험용: 이번 휘두르기에서 상체를 숙인 최대 각도(도)</summary>
        public float Lean { get; private set; }
        /// <summary>시험용: 지금 봉과 주인공 몸(뼈 캡슐) 표면 사이 간격(m, 내려치는 동안만, 아니면 9)</summary>
        public float Gap { get; private set; } = 9f;
        /// <summary>시험용: 내려치는 동안 팔(어깨-손목)이 가장 많이 펴진 비율(팔 길이 대비)</summary>
        public float MaxArmStretch { get; private set; }
        /// <summary>시험용: 타격 순간 봉이 수평 아래로 기운 각도(도, 90이면 수직)</summary>
        public float HitTilt { get; private set; }
        /// <summary>시험용: 타격 순간 머리 정면과 주인공 머리 방향 사이 각도(도)</summary>
        public float HeadAim { get; private set; } = 180f;

        GuardAI guard; GuardCombat combat; GuardGear gear;
        Transform upper, lower, hand, lUpper, lLower, lHand, spine, chest, head, neck;
        /// <summary>왼손 자리(주먹 클립이 왼팔을 앞으로 뻗어 주먹질처럼 보였다 → 가슴 앞 막는 자세로)</summary>
        public static Vector3 LeftGuardHand = new Vector3(-0.17f, 1.08f, 0.30f);
        float w, restW;
        Transform hips;
        Vector3 startHand, startTip, lastHand, lastTip, lastElbow; float lastYaw, lastPitch; bool started;
        ArmJoints arm, lArm;
        /// <summary>손목을 방향(wantTip)으로 맞추는 정도(1 = 봉 끝 방향 그대로, 0 = 손목 각 baseA 그대로)와 손목 각</summary>
        float aimW = 1f; ArmJoints.Angles baseA, topA, hitA, lastA; bool topSet, hitSet;
        float swivelNow; int swivelFrame = -1;
        /// <summary>시험용: 이번 휘두르기에서 손목 한계 때문에 봉 끝 방향을 못 맞춘 최대 각(도)</summary>
        public float MaxAimMiss { get; private set; }
        /// <summary>시험용: 봉 쥔 팔의 관절 재는 도구 · 이번 프레임 끝에 잰 각</summary>
        public ArmJoints Arm => arm;
        public ArmJoints.Angles LastAngles => lastA;
        Vector3 tipLocalPt, gripLocalPt; bool batonMeasured;
        Vector3 headFwdLocal = Vector3.forward; bool headMeasured;
        // 주인공 몸 뼈(캡슐로 간격 · 침범을 잰다). 2026-12-18 검토 3차: 반지름 0.30m 원기둥은 앉으면 허공까지 "몸"이 되고, 눈에 보이는 간격을 못 잡았다
        Transform plCached; Transform[] pb; bool plHuman;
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
        /// <summary>시험용: 봉이 몸에 들어가 손을 물린 프레임 수(2026-12-25 전에는 손목을 꺾던 프레임 수)</summary>
        public int WristFixes { get; private set; }
        /// <summary>시험용: 이번 휘두르기에서 아래팔과 봉 사이 각도가 가장 많이 벗어난 값(도, 90 = 주먹을 쥔 그대로)</summary>
        public float MaxWristDev { get; private set; }
        /// <summary>
        /// 2026-12-25 사용자 "내려칠때 손목이 이상하게 꺽여서 때리질 않나": 봉이 주인공 몸에 들어가면 손목을 7도씩 최대 70도 꺾어
        /// 봉을 몸 앞에 세웠다 → 맞는 순간 손목이 꺾여 치지 않는 것처럼 보였다. 이제 ① 손목은 사람이 움직일 수 있는 범위
        /// (2026-12-26부터 세 축 모두 ArmJoints 한계: 굽힘 75 · 젖힘 65 · 엄지 쪽 20 · 새끼 쪽 35 · 비틀림 85도)로만 돌리고
        /// ② 봉이 몸에 들어가면 손 전체를 경비 쪽 · 조금 위로 물려 봉이 어깨 겉면에서 멈추게 한다(팔이 덜 뻗는다).
        /// </summary>
        public static float PullStep = 0.025f;
        const int PullMax = 12;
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
                neck = an.GetBoneTransform(HumanBodyBones.Neck);
                MeasureHead(an);
                arm = ArmJoints.Build(an, true); lArm = ArmJoints.Build(an, false);
            }
        }

        static Vector3 Bez(Vector3 a, Vector3 c, Vector3 b, float k) { float u = 1f - k; return u * u * a + 2f * u * k * c + k * k * b; }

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

        void CachePlayer(Transform pl)
        {
            if (plCached == pl) return;
            plCached = pl; plHuman = false;
            var a = pl.GetComponentInChildren<Animator>();
            if (a == null || !a.isHuman) return;
            HumanBodyBones[] ids = { HumanBodyBones.Hips, HumanBodyBones.Neck, HumanBodyBones.Head,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
                HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
            pb = new Transform[ids.Length];
            for (int i = 0; i < ids.Length; i++) { pb[i] = a.GetBoneTransform(ids[i]); if (pb[i] == null) return; }
            plHuman = true;
        }

        static float SegDist(Vector3 p, Vector3 a, Vector3 b) { Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); return Vector3.Distance(p, a + ab * t); }

        /// <summary>점에서 주인공 몸 표면까지(m, 안이면 음수). 몸통 · 머리 · 위팔 · 아래팔 캡슐. 뼈가 없으면 예전 원기둥</summary>
        float BodyDist(Transform pl, Vector3 q)
        {
            if (!plHuman)
            {
                if (q.y < pl.position.y || q.y > pl.position.y + PlayerHeight) return 9f;
                Vector3 d = q - pl.position; d.y = 0f; return d.magnitude - PlayerRadius;
            }
            float best = SegDist(q, pb[0].position, pb[1].position) - 0.15f;                   // 몸통
            best = Mathf.Min(best, Vector3.Distance(q, pb[2].position + Vector3.up * 0.06f) - 0.13f); // 머리
            best = Mathf.Min(best, SegDist(q, pb[3].position, pb[4].position) - 0.085f);        // 왼 위팔(어깨 보호대 · 겉옷 두께 포함)
            best = Mathf.Min(best, SegDist(q, pb[5].position, pb[6].position) - 0.085f);        // 오른 위팔
            best = Mathf.Min(best, SegDist(q, pb[4].position, pb[7].position) - 0.05f);         // 왼 아래팔
            best = Mathf.Min(best, SegDist(q, pb[6].position, pb[8].position) - 0.05f);         // 오른 아래팔
            return best;
        }

        /// <summary>봉과 주인공 몸 표면 사이 가장 가까운 간격(m, 들어갔으면 음수)</summary>
        float BatonGap(Transform pl)
        {
            var bt = gear.baton.transform;
            Vector3 a = bt.TransformPoint(gripLocalPt), b = bt.TransformPoint(tipLocalPt);
            float best = 9f;
            for (int i = 0; i <= 12; i++) best = Mathf.Min(best, BodyDist(pl, Vector3.Lerp(a, b, i / 12f)));
            return best;
        }

        /// <summary>봉이 주인공 몸에 들어간 깊이(0 이상)</summary>
        float Penetration(Transform pl) => Mathf.Max(0f, -BatonGap(pl));

        /// <summary>맞힐 자리: 경비 쪽 어깨(위팔 윗부분) 겉면. 뼈가 없으면 원기둥 위쪽</summary>
        Vector3 HitPoint(Transform pl, Vector3 from)
        {
            if (!plHuman) return pl.position + Vector3.up * 1.45f + Vector3.ProjectOnPlane(from - pl.position, Vector3.up).normalized * PlayerRadius;
            bool leftNear = Vector3.Distance(from, pb[3].position) < Vector3.Distance(from, pb[5].position);
            Transform ua = leftNear ? pb[3] : pb[5], la = leftNear ? pb[4] : pb[6];
            return Vector3.Lerp(ua.position, la.position, 0.2f) + Vector3.up * 0.085f; // 어깨 바로 아래 위팔 윗면
        }

        Animator cullAnim; SkinnedMeshRenderer[] cullRends;
        bool Culled()
        {
            if (cullAnim == null) { cullAnim = GetComponentInChildren<Animator>(); cullRends = GetComponentsInChildren<SkinnedMeshRenderer>(true); }
            if (cullAnim == null || cullAnim.cullingMode == AnimatorCullingMode.AlwaysAnimate || cullRends.Length == 0) return false;
            foreach (var r in cullRends) if (r != null && r.isVisible) return false;
            return true;
        }

        /// <summary>
        /// 머리 정면(검토 5차 「턱을 당긴 클립 자세를 정면으로 재서, 시험은 0도인데 헬멧은 40~50도 아래를 봄」):
        /// 클립 자세와 무관한 기준으로 한 번 정한다. ① 눈 뼈가 있으면 머리 → 두 눈 가운데를 머리 위 방향에 수직으로 ② 없으면 바인드 포즈(모델 기본 자세, 정면 = 모델 +Z)의 머리 회전
        /// ③ 둘 다 없으면 첫 휘두르기 밖 자세(예전 방식).
        /// </summary>
        void MeasureHead(Animator an)
        {
            if (head == null) return;
            Transform le = an.GetBoneTransform(HumanBodyBones.LeftEye), re = an.GetBoneTransform(HumanBodyBones.RightEye);
            Vector3 hu = neck != null ? (head.position - neck.position).normalized : transform.up;
            if (le != null && re != null)
            {
                Vector3 f = Vector3.ProjectOnPlane((le.position + re.position) * 0.5f - head.position, hu);
                if (f.sqrMagnitude > 1e-6f) { headFwdLocal = Quaternion.Inverse(head.rotation) * f.normalized; headMeasured = true; HeadRef = "눈 뼈"; return; }
            }
            foreach (var sm in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (sm.sharedMesh == null) continue;
                var bs = sm.bones; var bp = sm.sharedMesh.bindposes;
                for (int i = 0; i < bs.Length && i < bp.Length; i++)
                {
                    if (bs[i] != head) continue;
                    Quaternion bindRot = bp[i].inverse.rotation; // 메시 공간에서 머리 뼈의 기본 회전
                    // 검토 6차: 메시 공간 +Z를 정면으로 가정했는데 이 모델(축 변환 안 구움, 노드 X -90도)은 +Z가 위였다 → 모델 정면을 메시 공간으로 옮겨 쓴다
                    Vector3 fMesh = Quaternion.Inverse(sm.transform.rotation) * an.transform.forward;
                    headFwdLocal = (Quaternion.Inverse(bindRot) * fMesh).normalized; headMeasured = true; HeadRef = "바인드 포즈"; return;
                }
            }
        }
        /// <summary>시험용: 머리 정면 기준을 어디서 얻었나</summary>
        public string HeadRef { get; private set; } = "첫 자세";
        /// <summary>시험용: 서 있는 자세에서 머리 정면 기준과 몸 정면 사이 각도(도, -1이면 기준 없음). 자기 참조가 아닌 검증값</summary>
        public float HeadRestCheck { get; private set; } = -1f;
        bool headChecked;

        /// <summary>
        /// 파고들기(검토 4차): 공격 거리(1.6m)에서 봉이 닿게 내려치는 동안 몸(골반)을 상대 쪽으로 옮긴다. 보이는 모습만, 판정 · 위치는 그대로.
        ///  - 방향 · 거리는 휘두르기 시작 때 한 번 정한다(회복 중 상대를 따라 미끄러지지 않게). 너무 멀면 파고들지 않는다.
        ///  - 사이에 벽 · 다른 경비가 있으면 그 앞 15cm에서 멈춘다.
        ///  - 들어가고 되돌아오는 속도에 상한(LungeSpeed)을 둬, 쓰러짐 · 비틀거림으로 끊겨도 한 프레임에 튀지 않는다.
        /// </summary>
        void ApplyLunge(float want)
        {
            lungeNow = Mathf.MoveTowards(lungeNow, want, LungeSpeed * Time.deltaTime);
            Lunge = lungeNow;
            if (lungeNow > 0.001f && hips != null) hips.position += lungeDir * lungeNow;
        }

        void PlanLunge(Transform pl)
        {
            lungeDir = Vector3.zero; lungeMax = 0f;
            if (pl == null || hips == null) return;
            Vector3 toP = Vector3.ProjectOnPlane(pl.position - transform.position, Vector3.up);
            float dist = toP.magnitude; if (dist < 0.01f) return;
            if (dist > LungeTo + MaxLunge + 0.1f) return; // 닿지 않을 거리: 헛친다
            lungeDir = toP / dist;
            float L = Mathf.Clamp(dist - LungeTo, 0f, MaxLunge);
            if (L <= 0.001f) return;
            Vector3 o = hips.position;
            foreach (var h in Physics.SphereCastAll(o, 0.22f, lungeDir, L + 0.15f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(pl.root)) continue;
                if (h.distance <= 0f) continue; // 처음부터 겹친 것(바닥 등)
                L = Mathf.Min(L, Mathf.Max(0f, h.distance - 0.15f));
            }
            lungeMax = L; MaxLungeUsed = L;
        }

        void LateUpdate()
        {
            if (combat == null || gear == null || upper == null || lower == null || hand == null) return;
            // 검토 5차: 애니메이터가 뼈를 새로 쓰지 않는 프레임(일시정지 · 화면 밖 CullUpdateTransforms)에 골반 이동 · 회전을 더하면 매 프레임 쌓인다 → 건너뛴다
            if (Time.deltaTime <= 0f) return;
            if (Culled()) { started = false; w = 0f; lungeNow = 0f; lungeMax = 0f; Stage = "-"; return; } // 다시 보일 때 옛 휘두르기 상태로 이어지지 않게 지운다(검토 6차)
            if (guard != null && guard.IsKnockedOut) { w = 0f; Stage = "쓰러짐"; started = false; ApplyLunge(0f); RestArms(); return; }
            restW = 0f;
            if (gear.baton == null || gear.BatonDropped || !gear.baton.activeInHierarchy) { w = 0f; Stage = "-"; started = false; ApplyLunge(0f); return; }
            if (!batonMeasured) MeasureBaton();
            if (head != null && !headChecked && combat.WindupLeft < 0f && combat.RecoverLeft < 0f)
            {   // 기준 검증(검토 6차): 휘두르기 밖 서 있는 자세에서 기준 정면과 몸 정면의 각도. 45도 넘으면 기준이 틀린 것 → 버리고 이 자세로 다시 잰다
                headChecked = true;
                HeadRestCheck = headMeasured ? Vector3.Angle(head.rotation * headFwdLocal, transform.forward) : -1f;
                if (!headMeasured || HeadRestCheck > 45f)
                {
                    if (headMeasured) Debug.LogWarning($"[GuardBatonSwing] {name}: 머리 정면 기준({HeadRef})이 서 있는 자세와 {HeadRestCheck:0}도 어긋나 버림");
                    headMeasured = true; headFwdLocal = Quaternion.Inverse(head.rotation) * transform.forward; HeadRef = "첫 자세";
                }
            }
            var S = CombatSettings.Current;
            Transform root = transform;
            float wl = combat.WindupLeft, rl = combat.RecoverLeft;
            // 시간 배분(타격 = 예고 끝, 그대로): 내려치기 lead초 → 타격 → 따라가기 follow초. 내려치기 진행 swingS는 이 둘을 합친 구간의 0~1, 타격은 hitS 지점
            float lead = Mathf.Min(Lead, S.guardWindup * 0.4f), follow = Mathf.Min(Follow, S.guardRecover * 0.5f);
            float swingTime = Mathf.Max(0.02f, lead + follow), hitS = lead / swingTime;
            Vector3 handLocal, tipLocal, elbowLocal; float target, yaw, pitch;
            float swingS = -1f;
            if (wl >= 0f && wl <= lead) swingS = (lead - wl) / swingTime;
            else if (rl >= 0f) swingS = (lead + S.guardRecover - rl) / swingTime;
            float hw = 0f; // 맞는 순간 둘레 종 모양 가중치(타격 전 0.04초 · 뒤 0.06초 폭)
            ArmJoints.Angles endA = new ArmJoints.Angles { flex = 5f, dev = EndUlnar, pron = Mathf.Min(ArmJoints.TwistMax - 5f, (hitSet ? hitA.pron : 0f) + EndPron) };
            if (wl > lead)
            {
                if (!started)
                {   // 휘두르기 시작: 클립 자세의 손 · 봉 방향에서 출발(튀지 않게)
                    started = true; PlanLunge(PlayerCombat.Instance != null ? PlayerCombat.Instance.transform : null); MaxPenetration = 0f; WristFixes = 0; MaxWristDev = 0f; MinFaceDist = 9f; MaxArmStretch = 0f; Lean = 0f; MaxAimMiss = 0f;
                    topSet = hitSet = false;
                    startHand = root.InverseTransformPoint(hand.position);
                    startTip = root.InverseTransformDirection(gear.baton.transform.TransformDirection(Vector3.back));
                }
                // 치켜듦: 느리게 올려(처음 · 끝 속도 0) 꼭대기에서 TopPause초 멈칫. 멈칫하는 동안 봉 끝은 제 무게로 조금 더 뒤로 넘어간다
                float tw = S.guardWindup - wl, pause = Mathf.Min(TopPause, (S.guardWindup - lead) * 0.25f), raiseTime = Mathf.Max(0.05f, S.guardWindup - lead - pause);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tw / raiseTime)); RaiseK = k; SwingK = 0f;
                float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((tw - raiseTime) / Mathf.Max(0.01f, pause)));
                handLocal = Bez(startHand, RaiseCtrl, RaisedHand, k) + Vector3.up * (0.015f * settle);
                tipLocal = Vector3.Slerp(Vector3.Slerp(startTip.normalized, RaisedTip.normalized, k), RaisedTipSettle.normalized, settle);
                elbowLocal = ElbowTop;
                target = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 3f));
                yaw = RaiseYaw * k; pitch = RaisePitch * k; Stage = "치켜듦"; aimW = 1f;
            }
            else if (swingS >= 0f && swingS < 1f)
            {
                SwingK = swingS; RaiseK = 1f; Stage = "내려침"; target = 1f; tipLocal = lastTip;
                Vector3 top = RaisedHand + Vector3.up * 0.015f;
                if (swingS < hitS)
                {   // 타격 전: 몸통이 먼저 돌고(앞 75% 구간에 끝남) 손은 처음 느리다가 끝으로 갈수록 빨라진다(중력 가속, 진행의 제곱)
                    float x = swingS / Mathf.Max(0.01f, hitS), kb = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x / 0.75f));
                    handLocal = Bez(top, SwingCtrl, HitHand, x * x);
                    yaw = Mathf.Lerp(RaiseYaw, StrikeYaw, kb); pitch = Mathf.Lerp(RaisePitch, StrikePitch, kb);
                    elbowLocal = Vector3.Lerp(ElbowTop, ElbowHit, x * x);
                    // 손목: 꼭대기 각에서 손등 쪽 · 엄지 쪽으로 젖혀진 채 끌려 내려온다(봉 끝이 손보다 늦음) → 맞는 순간(hw) 봉을 맞힐 자리로 꺾는다
                    if (!topSet) { topSet = true; topA = lastA; } // 꼭대기에서 푼 손목 각(지난 프레임 결과)에서 이어 간다
                    float kc = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x / 0.55f));
                    baseA = new ArmJoints.Angles { flex = Mathf.Lerp(topA.flex, -CockExt, kc), dev = Mathf.Lerp(topA.dev, -CockRadial, kc), pron = Mathf.Lerp(topA.pron, HitPron, x * x) }; // 던질 때처럼 내려오며 아래팔이 엎쳐진다
                    hw = Mathf.Exp(-Mathf.Pow((x - 1f) * lead / 0.04f, 2f));
                }
                else
                {   // 타격 뒤 따라가기: 봉이 관성으로 더 내려가며 느려진다(끝 속도 0)
                    float y = (swingS - hitS) / Mathf.Max(0.01f, 1f - hitS), ke = 1f - (1f - y) * (1f - y);
                    handLocal = Bez(HitHand, FollowCtrl, StrikeHand, ke);
                    yaw = StrikeYaw; pitch = Mathf.Lerp(StrikePitch, FollowPitch, ke);
                    elbowLocal = Vector3.Lerp(ElbowHit, ElbowEnd, ke);
                    if (!hitSet) { hitSet = true; hitA = lastA; endA.pron = Mathf.Min(ArmJoints.TwistMax - 5f, hitA.pron + EndPron); } // 맞는 순간의 손목 각에서 이어 간다
                    baseA = new ArmJoints.Angles { flex = Mathf.Lerp(hitA.flex, endA.flex, ke), dev = Mathf.Lerp(hitA.dev, endA.dev, ke), pron = Mathf.Lerp(hitA.pron, endA.pron, ke) };
                    hw = Mathf.Exp(-Mathf.Pow(y * follow / 0.06f, 2f));
                }
                aimW = hw;
            }
            else if (rl >= 0f)
            {
                handLocal = StrikeHand; tipLocal = lastTip; elbowLocal = ElbowEnd; SwingK = 1f;
                float rest = (S.guardRecover - rl - follow) / Mathf.Max(0.05f, S.guardRecover - follow);
                target = 1f - Mathf.SmoothStep(0f, 1f, rest); yaw = StrikeYaw; pitch = FollowPitch; Stage = "풀어줌";
                baseA = endA; aimW = 0f;
            }
            else
            {   // 휘두르기 밖(비틀거림으로 끊김 포함): 마지막 자세에서 0.15초에 걸쳐 푼다
                started = false;
                handLocal = lastHand; tipLocal = lastTip; elbowLocal = lastElbow; yaw = lastYaw; pitch = lastPitch; target = 0f; Stage = "-";
            }
            w = target > w ? target : Mathf.Max(target, w - Time.deltaTime / 0.15f);
            lastHand = handLocal; lastTip = tipLocal; lastElbow = elbowLocal; lastYaw = yaw; lastPitch = pitch;
            {   // 파고드는 정도: 치켜드는 뒤 절반에 반까지, 내려치며 맞는 순간 전부, 풀어 주며 w와 함께 되돌림
                float prof;
                if (Stage == "치켜듦") prof = 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((RaiseK - 0.5f) / 0.5f));
                else if (Stage == "내려침") prof = 0.5f + 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(SwingK / Mathf.Max(0.05f, hitS)));
                else if (Stage == "풀어줌") prof = target;
                else prof = 0f;
                ApplyLunge(lungeMax * prof);
            }
            if (w <= 0.001f) return;

            // 몸통: 척추 · 가슴에 반씩
            Quaternion twist = Quaternion.AngleAxis(yaw * 0.5f * w, root.up) * Quaternion.AngleAxis(pitch * 0.5f * w, root.right);
            if (spine != null) spine.rotation = twist * spine.rotation;
            if (chest != null) chest.rotation = twist * chest.rotation;
            // 목은 반대로: 몸통 비틀기가 머리까지 돌려 시선이 주인공에서 22도 벗어났다(검토 2차) → 머리는 상대를 계속 본다
            var nk = neck != null ? neck : head;
            if (nk != null) nk.rotation = Quaternion.AngleAxis(-yaw * w, root.up) * nk.rotation;

            Vector3 lungeOff = lungeDir * lungeNow; // 골반이 파고든 만큼 손 · 팔꿈치 목표도 함께
            Vector3 wantHand = root.TransformPoint(handLocal) + lungeOff;
            Vector3 elbowHint = root.TransformPoint(elbowLocal) + lungeOff;
            Vector3 wantTip = root.TransformDirection(tipLocal).normalized;
            var pc = PlayerCombat.Instance; Transform pl = pc != null ? pc.transform : null;
            if (pl != null) CachePlayer(pl);
            Vector3 T = Vector3.zero, offDir = Vector3.up; float c = 0.4f;
            if (pl != null && Stage == "내려침")
            {   // 맞힐 자리 · 봉이 내려오는 방향
                T = HitPoint(pl, upper.position);
                Vector3 back = Vector3.ProjectOnPlane(root.position - pl.position, Vector3.up).normalized;
                Vector3 flat = (back * Mathf.Cos(HitSide * Mathf.Deg2Rad) + Vector3.Cross(Vector3.up, -back) * Mathf.Sin(HitSide * Mathf.Deg2Rad)).normalized; // 손은 맞힐 자리에서 경비 쪽 · 경비 오른쪽
                offDir = (flat * Mathf.Cos(HitAngle * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(HitAngle * Mathf.Deg2Rad)).normalized;
                float batonLen = Mathf.Abs(tipLocalPt.z - gripLocalPt.z) * gear.baton.transform.lossyScale.z;
                // 2026-12-25: 쥔 손 고침으로 봉 밑동이 새끼손가락 밖으로 나왔다 → 맞힐 점에서 손까지 = 밑동에서 맞힐 점까지 − 밑동에서 손까지(봉 축 위)
                { var btr = gear.baton.transform; Vector3 bA = btr.TransformPoint(gripLocalPt), bB = btr.TransformPoint(tipLocalPt);
                  c = Mathf.Max(0.1f, batonLen * HitAlong - Mathf.Max(0f, Vector3.Dot(hand.position - bA, (bB - bA).normalized))); }
                // 멀면(검토 3차 시험: 1.2m에서 22cm 모자람) 팔을 펴는 대신 상체를 상대 쪽으로 숙인다(척추 · 가슴, 최대 MaxLean도)
                float armL = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
                float need = Vector3.Distance(upper.position, T + offDir * c) - armL * ArmLimit * 0.95f;
                if (need > 0f && spine != null)
                {
                    float lean = Mathf.Min(MaxLean, need / 0.5f * Mathf.Rad2Deg) * hw * w;
                    Vector3 ax = Vector3.Cross(Vector3.up, -back).normalized;
                    Quaternion lq = Quaternion.AngleAxis(lean * 0.6f, ax), lq2 = Quaternion.AngleAxis(lean * 0.4f, ax);
                    spine.rotation = lq * spine.rotation;
                    if (chest != null) chest.rotation = lq2 * chest.rotation;
                    Lean = Mathf.Max(Lean, lean);
                }
            }
            if (pl != null && head != null && headMeasured)
            {   // 머리: 클립의 숙임이 커서 타격 · 끝 자세에서 바닥을 봤다(검토 3차) → 주인공 머리를 본다(최대 60도)
                Vector3 cur = head.rotation * headFwdLocal;
                Vector3 want = (plHuman ? pb[2].position : pl.position + Vector3.up * 1.6f) - head.position;
                Quaternion look = Quaternion.FromToRotation(cur, want);
                look.ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) ang -= 360f;
                if (Mathf.Abs(ang) > 0.01f && ax.sqrMagnitude > 1e-6f) head.rotation = Quaternion.AngleAxis(Mathf.Clamp(ang, -60f, 60f) * w, ax) * head.rotation;
                HeadAim = Vector3.Angle(head.rotation * headFwdLocal, want);
            }
            if (pl != null)
            {   // 손이 주인공 몸 안이면 경비 쪽으로 당긴다
                Vector3 d = wantHand - pl.position; d.y = 0f;
                if (d.magnitude < PlayerRadius + 0.06f && wantHand.y > pl.position.y && wantHand.y < pl.position.y + PlayerHeight)
                    wantHand += Vector3.ProjectOnPlane(root.position - pl.position, Vector3.up).normalized * (PlayerRadius + 0.06f - d.magnitude);
            }

            // 원래 자세 저장 → IK 결과와 섞는다
            Quaternion u0 = upper.rotation, l0 = lower.rotation, h0 = hand.rotation;
            float miss = 0f;
            // 팔 한 번 풀기: 팔꿈치는 hint를 어깨 → 손 축 둘레로 swivel도 돌린 쪽. 손목은 봉 끝 방향(aimW)과 손목 각(baseA)을 섞어 세 축 한계 안에 둔다
            void Pose(Vector3 wh, float swivel)
            {
                upper.rotation = u0; lower.rotation = l0; hand.rotation = h0;
                Vector3 hint = elbowHint;
                if (Mathf.Abs(swivel) > 0.01f) { Vector3 ax = wh - upper.position; if (ax.sqrMagnitude > 1e-6f) hint = upper.position + Quaternion.AngleAxis(swivel, ax.normalized) * (elbowHint - upper.position); }
                TwoBone(upper, lower, hand, wh, hint);
                miss = 0f;
                if (arm == null)
                {   // 손가락 뼈가 없는 뼈대: 예전처럼 봉 끝 방향만 맞춘다
                    hand.rotation = Quaternion.FromToRotation(gear.baton.transform.TransformDirection(Vector3.back), wantTip) * hand.rotation;
                    return;
                }
                Vector3 tL = Quaternion.Inverse(hand.rotation) * gear.baton.transform.TransformDirection(Vector3.back);
                if (aimW >= 0.999f) miss = arm.Aim(tL, wantTip);
                else
                {
                    arm.Compose(baseA, out Quaternion qb);
                    if (aimW > 0.001f) { miss = arm.Aim(tL, wantTip) * aimW; hand.rotation = Quaternion.Slerp(qb, hand.rotation, aimW); }
                    else hand.rotation = qb;
                    arm.Clamp();
                }
            }
            void Solve(Vector3 wh)
            {
                wh = ClampArm(wh); // 어느 단계에서도 팔이 일자로 잠기지 않게(끝 자세에서 팔꿈치 5도까지 펴졌다)
                // 손목이 한계에 걸려 봉 끝 방향을 못 맞추면 팔꿈치를 조금 돌려 본다(±40도 안, 덜 돌린 쪽을 우선). 고른 각은 프레임당 한 번, 초당 240도로만 움직인다
                if (arm != null && aimW > 0.05f && Time.frameCount != swivelFrame)
                {
                    float best = 0f, bc = 1e9f;
                    foreach (float sv in new[] { 0f, -20f, 20f, -40f, 40f })
                    {
                        Pose(wh, sv);
                        float cost = miss + Mathf.Abs(sv) * 0.15f;
                        if (cost < bc - 0.01f) { bc = cost; best = sv; }
                    }
                    swivelNow = Mathf.MoveTowards(swivelNow, best * aimW, 240f * Time.deltaTime); swivelFrame = Time.frameCount;
                }
                else if (Time.frameCount != swivelFrame) { swivelNow = Mathf.MoveTowards(swivelNow, 0f, 240f * Time.deltaTime); swivelFrame = Time.frameCount; }
                Pose(wh, swivelNow);
                Quaternion u1 = upper.rotation, l1 = lower.rotation, h1 = hand.rotation;
                upper.rotation = Quaternion.Slerp(u0, u1, w);
                lower.rotation = Quaternion.Slerp(l0, l1, w);
                hand.rotation = Quaternion.Slerp(h0, h1, w);
                // 섞는 중(들어가고 빠질 때)에도 한계 안: 클립 자세의 손목이 한계 밖일 수 있다
                if (arm != null && w < 0.999f) arm.Clamp(Mathf.Clamp01(w / 0.3f));
            }
            float armLen = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
            Vector3 ClampArm(Vector3 p) { Vector3 d = p - upper.position; return d.magnitude > armLen * ArmLimit ? upper.position + d.normalized * armLen * ArmLimit : p; }
            Gap = 9f;
            if (pl != null && Stage == "내려침")
            {   // 타격(검토 3차 「봉이 세로로 서서 허벅지 앞을 찍음 · 팔이 일자로 잠김」): 타격 순간 앞뒤로 봉을 어깨에 비스듬히(HitAngle) 내려오게 하고,
                // 봉의 HitAlong 자리가 어깨 겉면에 오도록 손 자리를 정한다. 손은 팔 길이 ArmLimit 안. 맞는 순간 둘레로 종 모양(hw)으로 섞는다
                // 2026-12-26: 봉 방향을 먼저 정하고(−offDir: 앞 · 왼쪽으로 HitSide도 눕히고 HitAngle도 아래) 손 자리를 거기서 구한다. 예전엔 「손 → 맞힐 자리」를 봉 방향으로 삼고
                // 봉의 가장 가까운 점을 맞힐 자리로 끌어, 손이 맞힐 자리 바로 뒤로 가며 봉이 팔과 일직선 앞 · 아래를 향했다(주먹 쥔 손으로는 아래팔을 90도 넘게 엎쳐야 하는 방향)
                Vector3 hitHand = T + offDir * c, baseHand = wantHand;
                wantTip = -offDir;
                if (hw > 0.02f)
                {   // 맞는 자리의 손을 먼저 끝까지 구한다: 실제 봉의 HitAlong 자리가 맞힐 자리에 얹히도록 손을 옮긴다(최대 3번. 손목 뼈 · 손잡이 · 봉 축 어긋남, 손목 한계로 못 맞춘 방향을 실제로 맞춘다)
                    float keepAim = aimW; aimW = 1f;
                    hitHand = ClampArm(hitHand); Solve(hitHand);
                    for (int it = 0; it < 3; it++)
                    {
                        var bt = gear.baton.transform;
                        Vector3 delta = T - Vector3.Lerp(bt.TransformPoint(gripLocalPt), bt.TransformPoint(tipLocalPt), HitAlong);
                        if (delta.magnitude < 0.008f) break;
                        hitHand = ClampArm(hitHand + delta);
                        Solve(hitHand);
                    }
                    aimW = keepAim;
                    // 그 자리와 내려오는 길을 종 모양 가중치로 한 번만 섞는다(예전엔 반복마다 가중치를 곱해 손이 33ms 먼저 도착해 멈췄다가 한 프레임에 0.29m 튀어 나갔다 — 2026-12-26 시험)
                    wantHand = ClampArm(Vector3.Lerp(baseHand, hitHand, hw));
                }
                Solve(wantHand);
                Gap = BatonGap(pl);
                MaxArmStretch = Mathf.Max(MaxArmStretch, Vector3.Distance(upper.position, hand.position) / Mathf.Max(0.01f, armLen));
                Vector3 bd = gear.baton.transform.TransformDirection(Vector3.back);
                HitTilt = Mathf.Asin(Mathf.Clamp(-bd.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
            else Solve(wantHand);
            if (pl != null && Stage != "-")
            {   // 봉이 몸에 들어가면 손목은 그대로 두고 손 전체를 경비 쪽 · 조금 위로 물린다(봉이 몸 겉면에서 멈춰 실제로 맞은 모습)
                bool fixedNow = false;
                Vector3 away = (Vector3.ProjectOnPlane(root.position - pl.position, Vector3.up).normalized + Vector3.up * 0.35f).normalized;
                for (int it = 0; it < PullMax && Penetration(pl) > 0.005f; it++)
                {
                    wantHand = ClampArm(wantHand + away * PullStep);
                    Solve(wantHand); fixedNow = true;
                }
                if (fixedNow) WristFixes++;
                MaxPenetration = Mathf.Max(MaxPenetration, Penetration(pl));
                if (Stage == "내려침")
                {   // 손 물린 뒤 최종 간격 · 봉 기울기
                    Gap = BatonGap(pl);
                    Vector3 bd = gear.baton.transform.TransformDirection(Vector3.back);
                    HitTilt = Mathf.Asin(Mathf.Clamp(-bd.y, -1f, 1f)) * Mathf.Rad2Deg;
                }
            }
            if (arm != null && arm.Measure(out ArmJoints.Angles nowA))
            {
                lastA = nowA;
                MaxWristDev = Mathf.Max(MaxWristDev, Mathf.Abs(nowA.dev));
                if (aimW > 0.5f) MaxAimMiss = Mathf.Max(MaxAimMiss, miss);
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
                if (lArm != null) lArm.Clamp(Mathf.Clamp01(w / 0.3f)); // 왼 손목도 세 축 한계 안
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
            // 팔꿈치: 다 펴짐(뒤로 꺾임 0) ~ 굽힘 145도(어깨-손 거리의 가장 짧은 값)
            float dMin = Mathf.Sqrt(Mathf.Max(0.0025f, la * la + lb * lb - 2f * la * lb * Mathf.Cos((180f - ArmJoints.ElbowMax) * Mathf.Deg2Rad)));
            float d = Mathf.Clamp(toT.magnitude, dMin, (la + lb) * 0.999f);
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

    /// <summary>
    /// 팔 관절 각 재기 · 제한(2026-12-26 사용자 "사람의 손이면 절대 나올 수 없는 각도로 꺾이니까 고쳐").
    /// 예전 손목 제한(ClampWrist)은 봉과 아래팔 사이 각 하나(엄지 쪽 · 새끼 쪽 꺾임)만 막아, 손등 쪽 젖힘과 아래팔 비틀림이 얼마든지 나왔다.
    /// 여기서는 뼈대(리그) 축에 기대지 않고 해부학 기준으로 세 축을 잰다:
    ///  - 아래팔 축 f = 팔꿈치 → 손목. 중립 엄지 방향 a0 = 팔꿈치를 굽힐 때 손이 가는 쪽(아래팔에 수직, 어깨 쪽). 악수 자세(엄지 위)가 비틀림 0도.
    ///  - 손 축: 손가락 방향 d = 손목 → 가운뎃손가락 뿌리, 엄지 쪽 a = 새끼 뿌리 → 검지 뿌리(d에 수직). 손바닥뼈는 움직이지 않아 손 뼈에 고정이다.
    ///  - 비틀림(엎침 + / 뒤침 −): 손의 휘어짐을 뺀 엄지 방향이 a0에서 f 둘레로 돈 각. 굽힘(+ 손바닥 쪽) / 젖힘(− 손등 쪽), 꺾임(+ 새끼 쪽 / − 엄지 쪽)은 비틀린 아래팔 끝 기준.
    /// 한계: 굽힘 75 · 젖힘 65 · 엄지 쪽 20 · 새끼 쪽 35 · 엎침 · 뒤침 85 · 팔꿈치 굽힘 145도(뒤로 꺾임 0).
    /// </summary>
    public class ArmJoints
    {
        public const float FlexMax = 75f, ExtMax = 65f, RadialMax = 20f, UlnarMax = 35f, TwistMax = 85f, ElbowMax = 145f;
        public struct Angles
        {
            /// <summary>굽힘(+ 손바닥 쪽, − 손등 쪽) · 꺾임(+ 새끼 쪽, − 엄지 쪽) · 비틀림(+ 엎침, − 뒤침) · 팔꿈치 굽힘(0 = 다 폄), 도</summary>
            public float flex, dev, pron, elbow;
            /// <summary>손목 세 축이 한계를 넘은 각의 합(도)</summary>
            public float Excess => Mathf.Max(0f, flex - FlexMax) + Mathf.Max(0f, -flex - ExtMax) + Mathf.Max(0f, dev - UlnarMax) + Mathf.Max(0f, -dev - RadialMax) + Mathf.Max(0f, Mathf.Abs(pron) - TwistMax);
            public override string ToString() => $"{(flex >= 0f ? "굽힘" : "젖힘")} {Mathf.Abs(flex):0} · {(dev >= 0f ? "새끼 쪽" : "엄지 쪽")} {Mathf.Abs(dev):0} · {(pron >= 0f ? "엎침" : "뒤침")} {Mathf.Abs(pron):0} · 팔꿈치 {elbow:0}도";
        }

        public Transform upper, lower, hand;
        float sgn; Vector3 dL, aL; Quaternion frameLInv;
        Vector3 eUpperLocal; bool eKnown;
        float pronNow; int pronFrame = -1; bool pronInit;

        public static ArmJoints Build(Animator an, bool right)
        {
            if (an == null || !an.isHuman) return null;
            var j = new ArmJoints
            {
                upper = an.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm),
                lower = an.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm),
                hand = an.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand),
                sgn = right ? 1f : -1f
            };
            Transform idx = an.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform mid = an.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform lit = an.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            if (j.upper == null || j.lower == null || j.hand == null || idx == null || mid == null || lit == null) return null;
            Quaternion inv = Quaternion.Inverse(j.hand.rotation);
            Vector3 d = inv * (mid.position - j.hand.position), a = inv * (idx.position - lit.position);
            if (d.sqrMagnitude < 1e-10f) return null;
            d.Normalize(); a = Vector3.ProjectOnPlane(a, d);
            if (a.sqrMagnitude < 1e-10f) return null;
            a.Normalize();
            j.dL = d; j.aL = a; j.frameLInv = Quaternion.Inverse(Quaternion.LookRotation(d, a));
            return j;
        }

        /// <summary>아래팔 축 · 중립 엄지 방향 · 팔꿈치 굽힘 각. 팔이 거의 다 펴지면(6도 안) 굽는 면을 알 수 없어 마지막으로 안 방향(위팔 기준)을 쓴다</summary>
        bool Frame(out Vector3 f, out Vector3 a0, out float elbow)
        {
            f = hand.position - lower.position; Vector3 u = lower.position - upper.position; a0 = Vector3.zero; elbow = 0f;
            if (f.sqrMagnitude < 1e-8f || u.sqrMagnitude < 1e-8f) return false;
            f.Normalize(); u.Normalize();
            elbow = Vector3.Angle(u, f);
            Vector3 e = Vector3.ProjectOnPlane(-u, f);
            if (e.magnitude > 0.1f) { e.Normalize(); eUpperLocal = Quaternion.Inverse(upper.rotation) * e; eKnown = true; }
            else
            {
                if (!eKnown) return false;
                e = Vector3.ProjectOnPlane(upper.rotation * eUpperLocal, f);
                if (e.sqrMagnitude < 1e-6f) return false;
                e.Normalize();
            }
            a0 = e; return true;
        }

        public bool Measure(out Angles A) => Measure(hand.rotation, out A);

        /// <summary>세계 방향을 손 축 성분(손가락 쪽 · 엄지 쪽 · 손바닥 쪽)으로</summary>
        public Vector3 InHandAxes(Vector3 worldDir) { Vector3 l = Quaternion.Inverse(hand.rotation) * worldDir.normalized; return new Vector3(Vector3.Dot(l, dL), Vector3.Dot(l, aL), sgn * Vector3.Dot(l, Vector3.Cross(dL, aL))); }

        /// <summary>손 뼈가 handRot일 때의 각(팔 뼈 자리는 지금 그대로)</summary>
        public bool Measure(Quaternion handRot, out Angles A)
        {
            A = default;
            if (!Frame(out Vector3 f, out Vector3 a0, out A.elbow)) return false;
            Vector3 d = handRot * dL, a = handRot * aL;
            Vector3 au = Vector3.ProjectOnPlane(Quaternion.Inverse(Quaternion.FromToRotation(f, d)) * a, f);
            if (au.sqrMagnitude < 1e-8f) return false;
            au.Normalize();
            A.pron = sgn * Vector3.SignedAngle(a0, au, f);
            Vector3 p = sgn * Vector3.Cross(f, au);
            A.dev = Mathf.Asin(Mathf.Clamp(-Vector3.Dot(d, au), -1f, 1f)) * Mathf.Rad2Deg;
            A.flex = Mathf.Atan2(Vector3.Dot(d, p), Vector3.Dot(d, f)) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>주어진 손목 각이 되는 손 뼈 회전(세계)</summary>
        public bool Compose(Angles A, out Quaternion rot)
        {
            rot = hand.rotation;
            if (!Frame(out Vector3 f, out Vector3 a0, out _)) return false;
            Vector3 at = Quaternion.AngleAxis(sgn * A.pron, f) * a0;
            Vector3 p = sgn * Vector3.Cross(f, at);
            float F = A.flex * Mathf.Deg2Rad, D = A.dev * Mathf.Deg2Rad;
            Vector3 d = (f * Mathf.Cos(F) + p * Mathf.Sin(F)) * Mathf.Cos(D) - at * Mathf.Sin(D);
            Vector3 a = Quaternion.FromToRotation(f, d) * at;
            rot = Quaternion.LookRotation(d, a) * frameLInv;
            return true;
        }

        static Angles Limit(Angles A, float margin)
        {
            A.flex = Mathf.Clamp(A.flex, -ExtMax + margin, FlexMax - margin);
            A.dev = Mathf.Clamp(A.dev, -RadialMax + margin, UlnarMax - margin);
            A.pron = Mathf.Clamp(A.pron, -TwistMax + margin, TwistMax - margin);
            return A;
        }

        /// <summary>손목 세 축을 한계 안으로(weight = 되돌리는 정도). 넘어 있던 각의 합(도)을 돌려준다</summary>
        public float Clamp(float weight = 1f)
        {
            if (weight <= 0.001f || !Measure(out Angles A)) return 0f;
            float ex = A.Excess;
            if (ex < 0.01f) return 0f;
            if (Compose(Limit(A, 0.5f), out Quaternion q)) hand.rotation = weight >= 0.999f ? q : Quaternion.Slerp(hand.rotation, q, weight);
            return ex;
        }

        /// <summary>
        /// 쥔 물건의 축(tipLocal, 손 로컬)이 wantTip(세계)을 향하게 손목을 돌린다. 축만 맞추면 축 둘레 돌림이 하나 남는데(예전엔 클립 자세에서 가장 덜 도는 쪽 —
        /// 그래서 손등 쪽으로 90도 넘게 젖혀지거나 아래팔이 180도 비틀렸다), 그 돌림을 「손목이 가장 편한 쪽」으로 고른 뒤 세 축을 한계 안에 둔다.
        /// 한계 때문에 못 맞춘 각(도)을 돌려준다. 한 프레임에 여러 번 불러도 고른 비틀림은 프레임당 한 번만 움직인다(튀지 않게 초당 540도).
        /// </summary>
        public float Aim(Vector3 tipLocal, Vector3 wantTip)
        {
            if (!Frame(out _, out _, out _)) return 0f;
            float Cost(float p)
            {
                Compose(new Angles { pron = p }, out Quaternion rn);
                Quaternion r = Quaternion.FromToRotation(rn * tipLocal, wantTip) * rn;
                if (!Measure(r, out Angles A)) return 1e6f;
                float cf = A.flex / (A.flex >= 0f ? FlexMax : ExtMax), cd = A.dev / (A.dev >= 0f ? UlnarMax : RadialMax), cp = A.pron / TwistMax;
                return A.Excess * 5f + (cf * cf + cd * cd + cp * cp) * 10f;
            }
            float best = 0f, bc = 1e9f;
            for (float p = -80f; p <= 80.01f; p += 10f) { float c = Cost(p); if (c < bc) { bc = c; best = p; } }
            for (float step = 5f; step > 1f; step *= 0.5f)
                foreach (float p in new[] { best - step, best + step })
                { if (Mathf.Abs(p) > TwistMax - 1f) continue; float c = Cost(p); if (c < bc) { bc = c; best = p; } }
            if (Time.frameCount != pronFrame)
            {
                pronNow = pronInit && Time.frameCount - pronFrame < 4 ? Mathf.MoveTowards(pronNow, best, 540f * Time.deltaTime) : best;
                pronInit = true; pronFrame = Time.frameCount;
            }
            Compose(new Angles { pron = pronNow }, out Quaternion r0);
            hand.rotation = Quaternion.FromToRotation(r0 * tipLocal, wantTip) * r0;
            Clamp();
            return Vector3.Angle(hand.rotation * tipLocal, wantTip);
        }
    }
}

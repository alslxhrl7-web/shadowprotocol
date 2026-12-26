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
        public static float SwingTime = 0.14f, Lead = 0.10f, RaiseYaw = 22f, StrikeYaw = -18f, StrikePitch = 4f;
        const float PlayerRadius = 0.30f, PlayerHeight = 1.85f;
        /// <summary>타격 순간 봉이 어깨에 내려오는 각도(수평 아래로, 도) · 봉에서 맞는 자리(손잡이에서 봉 길이의 비율) · 팔을 펴는 한도(팔 길이 비율)</summary>
        public static float HitAngle = 28f, HitAlong = 0.93f, ArmLimit = 0.94f, MaxLean = 6f;
        /// <summary>내려칠 때 파고들어 맞출 거리(m) · 파고드는 최대 거리(m)</summary>
        public static float LungeTo = 0.85f, MaxLunge = 0.8f, LungeSpeed = 3.0f;
        Vector3 lungeDir; float lungeMax, lungeNow;
        /// <summary>시험용: 지금 · 이번 휘두르기 최대 파고든 거리(m)</summary>
        public float Lunge { get; private set; }
        public float MaxLungeUsed { get; private set; }
        /// <summary>시험용: 이번 휘두르기에서 상체를 숙인 최대 각도(도)</summary>
        public float Lean { get; private set; }
        /// <summary>방향이 수평 아래로 최소 deg도 기울게</summary>
        static Vector3 DownAtLeast(Vector3 d, float deg)
        {
            Vector3 h = Vector3.ProjectOnPlane(d, Vector3.up); if (h.sqrMagnitude < 1e-6f) return d;
            float cur = Mathf.Asin(Mathf.Clamp(-d.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (cur >= deg) return d;
            return (h.normalized * Mathf.Cos(deg * Mathf.Deg2Rad) + Vector3.down * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
        }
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
        Vector3 startHand, startTip, lastHand, lastTip; float lastYaw, lastPitch; bool started;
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
        /// (아래팔과 봉 사이 WristMin~WristMax도: 새끼손가락 쪽으로 꺾음 35도, 엄지 쪽 25도)로만 돌리고
        /// ② 봉이 몸에 들어가면 손 전체를 경비 쪽 · 조금 위로 물려 봉이 어깨 겉면에서 멈추게 한다(팔이 덜 뻗는다).
        /// </summary>
        public static float WristMin = 55f, WristMax = 115f, PullStep = 0.025f;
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

        /// <summary>
        /// 손목 가동 범위: 주먹으로 쥔 봉은 아래팔과 거의 직각이다. 새끼손가락 쪽 · 엄지 쪽으로 꺾는 만큼만 그 각이 바뀐다
        /// (봉 끝 ↔ 아래팔 방향 WristMin~WristMax도). 넘으면 넘친 만큼만 되돌린다. 손목을 앞뒤로 굽히는 움직임은 봉을 굴릴 뿐이라 각이 바뀌지 않는다.
        /// </summary>
        void ClampWrist()
        {
            Vector3 fore = hand.position - lower.position; if (fore.sqrMagnitude < 1e-6f) return;
            fore.Normalize();
            Vector3 tip = gear.baton.transform.TransformDirection(Vector3.back);
            float ang = Vector3.Angle(fore, tip);
            if (started) MaxWristDev = Mathf.Max(MaxWristDev, Mathf.Abs(Mathf.Clamp(ang, WristMin, WristMax) - 90f));
            float clamped = Mathf.Clamp(ang, WristMin, WristMax);
            if (Mathf.Abs(clamped - ang) < 0.05f) return;
            Vector3 axis = Vector3.Cross(fore, tip);
            if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(fore, Vector3.up);
            if (axis.sqrMagnitude < 1e-6f) return;
            hand.rotation = Quaternion.AngleAxis(clamped - ang, axis.normalized) * hand.rotation;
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
                    started = true; PlanLunge(PlayerCombat.Instance != null ? PlayerCombat.Instance.transform : null); MaxPenetration = 0f; WristFixes = 0; MaxWristDev = 0f; MinFaceDist = 9f; MaxArmStretch = 0f; Lean = 0f;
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
            {   // 파고드는 정도: 치켜드는 뒤 절반에 반까지, 내려치며 맞는 순간 전부, 풀어 주며 w와 함께 되돌림
                float hitS0 = Mathf.Min(Lead, S.guardWindup * 0.4f) / SwingTime, prof;
                if (Stage == "치켜듦") prof = 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((RaiseK - 0.5f) / 0.5f));
                else if (Stage == "내려침") prof = 0.5f + 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(SwingK / Mathf.Max(0.05f, hitS0)));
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

            Vector3 wantHand = root.TransformPoint(handLocal);
            Vector3 elbowHint = root.TransformPoint(new Vector3(0.55f, 1.25f, -0.35f));
            Vector3 wantTip = root.TransformDirection(tipLocal).normalized;
            var pc = PlayerCombat.Instance; Transform pl = pc != null ? pc.transform : null;
            if (pl != null) CachePlayer(pl);
            float hw = 0f; Vector3 T = Vector3.zero, offDir = Vector3.up; float c = 0.4f;
            if (pl != null && Stage == "내려침")
            {   // 맞는 순간(내려치기 진행 lead/SwingTime) 둘레 종 모양 가중치 · 맞힐 자리 · 봉이 내려오는 방향
                float hitS = Mathf.Min(Lead, CombatSettings.Current.guardWindup * 0.4f) / SwingTime;
                hw = Mathf.Exp(-Mathf.Pow((SwingK - hitS) / 0.28f, 2f));
                T = HitPoint(pl, upper.position);
                Vector3 back = Vector3.ProjectOnPlane(root.position - pl.position, Vector3.up).normalized;
                offDir = (back * Mathf.Cos(HitAngle * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(HitAngle * Mathf.Deg2Rad) + root.right * 0.25f).normalized;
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
            void Solve(Vector3 wh)
            {
                upper.rotation = u0; lower.rotation = l0; hand.rotation = h0;
                TwoBone(upper, lower, hand, wh, elbowHint);
                // 손목: 봉 끝 방향(봉 로컬 -Z)을 원하는 방향으로
                Vector3 tipNow = gear.baton.transform.TransformDirection(Vector3.back);
                hand.rotation = Quaternion.FromToRotation(tipNow, wantTip) * hand.rotation;
                ClampWrist();
                Quaternion u1 = upper.rotation, l1 = lower.rotation, h1 = hand.rotation;
                upper.rotation = Quaternion.Slerp(u0, u1, w);
                lower.rotation = Quaternion.Slerp(l0, l1, w);
                hand.rotation = Quaternion.Slerp(h0, h1, w);
            }
            float armLen = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
            Vector3 ClampArm(Vector3 p) { Vector3 d = p - upper.position; return d.magnitude > armLen * ArmLimit ? upper.position + d.normalized * armLen * ArmLimit : p; }
            Gap = 9f;
            if (pl != null && Stage == "내려침")
            {   // 타격(검토 3차 「봉이 세로로 서서 허벅지 앞을 찍음 · 팔이 일자로 잠김」): 타격 순간 앞뒤로 봉을 어깨에 비스듬히(HitAngle) 내려오게 하고,
                // 봉의 HitAlong 자리가 어깨 겉면에 오도록 손 자리를 정한다. 손은 팔 길이 ArmLimit 안. 맞는 순간(내려치기 진행 lead/SwingTime) 둘레로 종 모양으로 섞는다
                Vector3 hitHand = T + offDir * c;
                wantHand = ClampArm(Vector3.Lerp(wantHand, hitHand, hw));
                wantTip = Vector3.Slerp(wantTip, DownAtLeast((T - wantHand).normalized, 15f), hw).normalized;
                Solve(wantHand);
                // 실제 봉에서 맞힐 자리까지 가장 가까운 점을 재서 손을 그만큼 옮긴다(최대 3번). 손목 뼈 · 손잡이 · 봉 축 어긋남을 실제로 맞춘다
                for (int it = 0; it < 3 && hw > 0.3f; it++)
                {
                    var bt = gear.baton.transform;
                    Vector3 ga = bt.TransformPoint(gripLocalPt), gb = bt.TransformPoint(tipLocalPt), ab = gb - ga;
                    float t = Mathf.Clamp01(Vector3.Dot(T - ga, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                    Vector3 delta = T - (ga + ab * t);
                    if (delta.magnitude < 0.008f) break;
                    wantHand = ClampArm(wantHand + delta * hw);
                    wantTip = Vector3.Slerp(wantTip, DownAtLeast((T - wantHand).normalized, 15f), hw).normalized;
                    Solve(wantHand);
                }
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
                {   // 손목 보정 뒤 최종 간격 · 봉 기울기
                    Gap = BatonGap(pl);
                    Vector3 bd = gear.baton.transform.TransformDirection(Vector3.back);
                    HitTilt = Mathf.Asin(Mathf.Clamp(-bd.y, -1f, 1f)) * Mathf.Rad2Deg;
                }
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

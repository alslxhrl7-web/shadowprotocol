using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 편하게 선 팔(2026-12-26, 사용자 "사람이 서있을때 손이 저런식으로 벌어져있게 그리는지 생각해보고 고쳐", "팔을 고치면 어깨도 같이").
    /// 실측(시험 「팔 자세 사진」): 서 있을 때 위팔이 정면에서 10° 벌어져 팔꿈치가 어깨 관절보다 4~5cm 바깥, 걸을 때는 평균 22°(19~26°)였고 손가락이 갈퀴처럼 펴져 있었다.
    /// 편하게 선 사람: 위팔은 거의 수직(벌림 3~5°), 팔꿈치 10~15° 굽힘, 손바닥은 허벅지 쪽, 손가락은 힘을 빼고 가볍게 말림.
    /// 도포 치마가 넓어 손목은 어깨 관절보다 약 8cm 바깥에 있어야 치마를 뚫지 않는다 → 벌림을 키우지 않고
    /// 위팔만 세운 뒤 아래팔을 그만큼 바깥으로 돌려 손목을 치마 옆에 둔다(팔꿈치는 몸에 붙고 아래팔이 치마 위에 얹힌 모양).
    /// 전투 · 달리기 · 웅크림 · 끌기 · 암살 · 뛰어넘기에서는 빠진다(그 자세는 예전 그대로).
    /// </summary>
    public partial class CharacterProceduralPose
    {
        // 값은 씬에 저장하지 않는다(NonSerialized): 열린 씬의 부품이 옛 기본값을 쥐고 있으면 코드 값을 바꿔도 따라오지 않는다
        [System.NonSerialized] public bool relaxedArms = true;
        /// <summary>위팔 벌림 상한(도): 가만히 서 있을 때 / 걸을 때 / 경계 자세</summary>
        [System.NonSerialized] public float relaxArmSpread = 4.5f, relaxWalkArmSpread = 7f, relaxAlertArmSpread = 14f;
        /// <summary>손목이 어깨 관절보다 바깥에 놓이는 거리(m) — 도포 치마 옆. 클립이 이보다 안쪽이면 클립 그대로</summary>
        [System.NonSerialized] public float relaxHandOut = 0.08f;
        /// <summary>위팔을 세운 만큼 아래팔을 바깥으로 돌리는 각의 상한(도)</summary>
        [System.NonSerialized] public float relaxCarryMax = 13f;
        /// <summary>팔꿈치 최소 굽힘(도)</summary>
        [System.NonSerialized] public float relaxElbow = 10f;
        /// <summary>가만히 서 있을 때 위팔을 앞으로 돌리는 각(도) — 손이 허벅지 옆 약간 앞에 오게</summary>
        [System.NonSerialized] public float relaxArmForward = 4f;
        /// <summary>손가락: 주먹 값 대비 굽힘(검지, 음수 = 근육값 0 자세보다 폄 — 0 자세가 이미 검지 굽힘 합 80°쯤) / 새끼 쪽으로 갈수록 더하는 양 / 엄지 굽힘 / 손가락 붙임(주먹 벌림 값 대비)</summary>
        [System.NonSerialized] public float relaxHandCurl = -0.22f, relaxHandCurlStep = 0.055f, relaxThumbCurl = 0.12f, relaxFingerClose = 1f;
        // 2026-12-27 Fable 9차 「서 있을 때 두 팔이 양쪽으로 똑같이 뻣뻣하게 벌어져 인형 같다」(본판 밤1_다시 1_4 · 28).
        // 실측(시험 「팔 자세 사진 전」): 가만히 설 때 벌림 4.9/4.7°, 팔꿈치 17.3/17.3°, 검지 굽힘 합 55/55° — 좌우가 똑같았다.
        // 사람은 쉬어 설 때 주로 쓰는 쪽 어깨가 1~2cm 낮고, 두 팔꿈치 굽힘이 몇 도 다르며, 손가락은 반쯤 말린다(첫 마디 약 30° + 둘째 마디 약 45°).
        // 가만히 서 있을 때(idle)만 넣는다 → 걷기 · 달리기 · 경계 · 웅크림 · 전투는 예전 그대로.
        /// <summary>가만히 설 때 팔꿈치 굽힘 목표(도, 왼 / 오른). 해부학 범위 10~15° 안에서 좌우를 다르게</summary>
        [System.NonSerialized] public float relaxElbowIdleL = 12.5f, relaxElbowIdleR = 12.5f;
        /// <summary>2026-12-27 1차 실행판 확인 18번: 걸을 때도 팔꿈치가 이보다 굽으면 이만큼까지만(도). 팔을 펴면서 손목이 안으로 들어온 만큼은 어깨 · 위팔을 바깥으로 벌려 되돌린다</summary>
        [System.NonSerialized] public float relaxElbowMax = 15f, relaxElbowWalkMax = 22f;
        /// <summary>팔을 펴며 생긴 손목 안쪽 이동을 되돌릴 때 어깨(빗장뼈)가 맡는 몫(나머지는 위팔), 되돌리는 벌림 각 상한(도)</summary>
        [System.NonSerialized] public float relaxShoulderShare = 0.4f, relaxCompMax = 6f;
        /// <summary>시험 기록용: 마지막 프레임 팔꿈치 굽힘(왼 / 오른, 도)과 되돌린 벌림(도)</summary>
        public float RelaxElbowL { get; private set; }
        public float RelaxElbowR { get; private set; }
        public float RelaxCompL { get; private set; }
        public float RelaxCompR { get; private set; }
        /// <summary>가만히 설 때 위팔을 앞으로 돌리는 각(도, 왼 / 오른) — 오른손(칼 쓰는 손)이 조금 더 앞</summary>
        [System.NonSerialized] public float relaxArmForwardL = 1.5f, relaxArmForwardR = 6f;
        /// <summary>가만히 설 때 오른 어깨(빗장뼈)를 내리는 각(도). 3.5° = 어깨 끝 약 1.2cm</summary>
        [System.NonSerialized] public float relaxShoulderDropR = 3.5f;
        /// <summary>가만히 설 때 쉬는 손을 「반쯤 쥔 손」 쪽으로 마는 정도(왼 / 오른, 0 = 힘 뺀 손 그대로)</summary>
        [System.NonSerialized] public float relaxIdleCurlL = 0.30f, relaxIdleCurlR = 0.44f;
        /// <summary>시험용: 끄고 비교</summary>
        public static bool RelaxArmsOff;
        /// <summary>시험용: 좌우 다르게 서기(2026-12-27)를 끄고 비교</summary>
        public static bool RelaxAsymOff;
        float standArmW, standArmRunW, standArmNow, standIdleNow;

        /// <summary>팔 벌림 상한(ApplySituationArms)을 지킨 바로 뒤에 부른다. busy = 주먹 · 끌기처럼 팔을 따로 쓰는 중</summary>
        void ApplyRelaxedArms(float dt, Vector3 fwd, Vector3 right, bool busy)
        {
            standArmNow = 0f; standIdleNow = 0f;
            bool fighting = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat;
            bool on = relaxedArms && !RelaxArmsOff && !busy && !fighting && player != null;
            standArmW = Mathf.MoveTowards(standArmW, on ? 1f : 0f, dt * 3f);
            standArmRunW = Mathf.MoveTowards(standArmRunW, player != null && player.IsRunning ? 1f : 0f, dt * 3f);
            float w = Mathf.SmoothStep(0f, 1f, standArmW) * (1f - crouch) * (1f - Mathf.SmoothStep(0f, 1f, standArmRunW));
            if (w < 0.001f || hips == null || chest == null) return;
            standArmNow = w;
            float sp = Mathf.Clamp01(player.PlanarVelocity.magnitude / Mathf.Max(0.1f, player.walkSpeed));
            float a = Mathf.SmoothStep(0f, 1f, alertW);
            float max = Mathf.Lerp(Mathf.Lerp(relaxArmSpread, relaxWalkArmSpread, sp), relaxAlertArmSpread, a);
            Vector3 down = (hips.position - chest.position).normalized;
            float idle = (1f - sp) * (1f - a);
            bool asym = !RelaxAsymOff;
            standIdleNow = asym ? idle * w : 0f;
            // 오른 어깨를 조금 내린다(바깥 → 아래 쪽으로 빗장뼈를 돌림). 팔 전체가 따라 내려간다
            if (asym && rShoulder != null && idle > 0.001f) Rotate(rShoulder, Vector3.Cross(right, down), relaxShoulderDropR * idle * w);
            RelaxArm(lShoulder, lUpperArm, lLowerArm, lHand, fwd, right, -right, down, max, w, idle, asym ? relaxArmForwardL : relaxArmForward, asym ? relaxElbowIdleL : -1f, true);
            RelaxArm(rShoulder, rUpperArm, rLowerArm, rHand, fwd, right, right, down, max, w, idle, asym ? relaxArmForwardR : relaxArmForward, asym ? relaxElbowIdleR : -1f, false);
        }

        void RelaxArm(Transform shoulder, Transform up, Transform lo, Transform hand, Vector3 fwd, Vector3 right, Vector3 outward, Vector3 down, float max, float w, float idle, float armForward, float elbowIdle, bool left)
        {
            if (up == null || lo == null || hand == null) return;
            float h0 = Vector3.Dot(hand.position - up.position, outward);
            // ① 위팔을 세운다(앞뒤 흔들림은 그대로)
            ClampArm(up, lo, fwd, down, max, w);
            // ② 가만히 서 있을 때는 위팔을 조금 앞으로(오른쪽 축 기준 음의 회전이 앞)
            if (idle > 0.001f) Rotate(up, right, -armForward * idle * w);
            // ③ 팔꿈치: 모자란 만큼만 굽힌다
            float bend = Vector3.Angle(lo.position - up.position, hand.position - lo.position);
            // 가만히 설 때는 목표 굽힘(좌우 다름)으로 맞춘다 — 클립이 더 굽혀 놓았으면(실측 17°) 그만큼 편다
            float wantBend = Mathf.Max(relaxElbow, elbowIdle >= 0f ? Mathf.Lerp(bend, elbowIdle, idle) : bend);
            if (Mathf.Abs(wantBend - bend) > 0.01f) Rotate(lo, right, -(wantBend - bend) * w);
            // ④ 손목은 도포 치마 옆(클립 자리보다 바깥으로는 내지 않는다)
            Vector3 v = hand.position - lo.position;
            float h1 = Vector3.Dot(hand.position - up.position, outward);
            float want = Mathf.Min(h0, Mathf.Max(h1, relaxHandOut));
            if (want > h1 + 0.0005f && v.sqrMagnitude > 0.0025f)
            {
                Vector3 v2 = Vector3.RotateTowards(v, v + outward * (want - h1), relaxCarryMax * Mathf.Deg2Rad, 0f);
                lo.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(v, v2), w) * lo.rotation;
            }
            // ⑤ 2026-12-27 1차 실행판 확인 18번 「9차 실측 팔꿈치 17~21°(목표 10~15°), 좌우가 다름」: ③에서 오른쪽 축으로만 폈는데 ④가 아래팔을 바깥으로 돌려(최대 13°) 굽힘이 다시 늘었고,
            // 걸을 때는 펴지 않았다 → 마지막에 실제 굽힘 면(위팔 × 아래팔)에서 상한(서기 15° · 걷기 22°, 가만히 설 때는 목표 12.5°)까지 편다.
            // 펴서 손목이 안쪽으로 들어온 만큼은 위팔과 어깨(빗장뼈)를 함께 바깥으로 벌려 되돌린다(사용자 「팔을 고치면 어깨도 같이」, 도포 치마를 뚫지 않게)
            {
                Vector3 ua = lo.position - up.position, fa = hand.position - lo.position;
                float bendNow = Vector3.Angle(ua, fa);
                float cap = Mathf.Lerp(relaxElbowWalkMax, relaxElbowMax, idle);
                if (elbowIdle >= 0f && idle > 0.001f) cap = Mathf.Min(cap, Mathf.Lerp(cap, elbowIdle, idle));
                cap = Mathf.Max(cap, relaxElbow);
                float comp = 0f;
                if (bendNow > cap + 0.05f)
                {
                    Vector3 axis = Vector3.Cross(ua, fa);
                    if (axis.sqrMagnitude > 1e-8f)
                    {
                        float hBefore = Vector3.Dot(hand.position - up.position, outward);
                        Rotate(lo, axis.normalized, -(bendNow - cap) * w);
                        float lost = hBefore - Vector3.Dot(hand.position - up.position, outward);
                        float reach = (hand.position - up.position).magnitude;
                        if (lost > 0.001f && reach > 0.1f)
                        {
                            comp = Mathf.Min(Mathf.Asin(Mathf.Clamp01(lost / reach)) * Mathf.Rad2Deg, relaxCompMax);
                            // 바깥으로 벌리는 축: 앞 방향 기준, 바깥쪽(outward)으로 손이 나가는 쪽
                            Vector3 abdAxis = Vector3.Cross(down, outward).normalized;
                            if (shoulder != null) Rotate(shoulder, abdAxis, comp * relaxShoulderShare);
                            Rotate(up, abdAxis, comp * (shoulder != null ? 1f - relaxShoulderShare : 1f));
                        }
                    }
                }
                float bendEnd = Vector3.Angle(lo.position - up.position, hand.position - lo.position);
                if (left) { RelaxElbowL = bendEnd; RelaxCompL = comp; } else { RelaxElbowR = bendEnd; RelaxCompR = comp; }
            }
        }

        // ---------------- 새 손 모델(2026-12-26, HeroHands.cs) ----------------
        // 원인: 옛 손 메시는 손가락이 빠지거나 뿔처럼 뾰족했고 마디 뼈가 몰려 있어, 근육값을 어떻게 줘도 갈퀴 · 갈고리였다.
        // 또 예전 「힘 뺀 손」은 주먹 값에 음수(−0.22)를 곱해 세 마디를 똑같은 비율로 「펴는」 쪽으로 돌렸다(첫 마디가 젖혀지고 끝마디만 굽은 갈고리 손).
        // → 손 모델을 사람 손으로 바꾸고, 손가락은 해부학 각도(첫 마디 < 둘째 마디, 끝 마디 = 둘째 마디의 약 2/3, 새끼 쪽이 더 굽음)로 준다.
        HeroHandRig heroRig; bool heroRigLooked;
        /// <summary>시험용: 0 이상이면 주먹 쥔 정도를 이 값으로(사진 시험)</summary>
        public static float HeroTestFist = -1f;
        HeroHandRig HeroRig()
        {
            if (heroRig == null && (!heroRigLooked || Time.frameCount % 60 == 0))
            {
                heroRigLooked = true;
                heroRig = player != null && mover != null ? HeroHands.Apply(mover.gameObject) : null;
            }
            return heroRig != null && heroRig.Ready ? heroRig : null;
        }
        /// <summary>웅크린 손(반쯤 쥠). 무릎에 얹은 왼손은 덜 쥔다. 새 손 모델이 아니면 false</summary>
        bool HeroCrouchHands(float wAll)
        {
            var r = HeroRig(); if (r == null) return false;
            var p = r.Pose("crouch");
            r.Blend(true, p, wAll);
            // 허벅지에 얹은 왼손: 손가락이 허벅지 면을 따라 눕는다(웅크린 손 그대로 굽히면 새끼 · 약지 끝이 허벅지에 2.9cm 박혔다)
            var rest = r.Pose("rest");
            if (rest != null && restHandW > 0.001f) { r.Blend(false, p, wAll * (1f - restHandW)); r.Blend(false, rest, restHandW); }
            else r.Blend(false, p, wAll * (1f - 0.6f * restHandW));
            return true;
        }
        /// <summary>주먹(전투 · 달리기는 느슨하게)과 칼 쥔 오른손. 새 손 모델이 아니면 false</summary>
        bool HeroFists(float wFist, float wKnife)
        {
            var r = HeroRig(); if (r == null) return false;
            if (HeroTestFist >= 0f) wFist = HeroTestFist;
            var fist = r.Pose("fist");
            r.Blend(false, fist, wFist);
            r.Blend(true, fist, r.Pose("knife"), wKnife, Mathf.Max(wFist, wKnife));
            return true;
        }

        /// <summary>힘 뺀 손: 손가락을 서로 붙이고 새끼 쪽으로 갈수록 조금 더 만다(마무리 맨 끝, 웅크린 손 · 주먹 · 칼 쥐기가 이 위를 덮는다)</summary>
        void ApplyRelaxedHands()
        {
            var hr = HeroRig();
            if (hr != null && standIdleNow > 0.001f)
            {
                // 2026-12-27 쉬는 손: 가만히 설 때는 「반쯤 쥔 손」(웅크린 손 자세) 쪽으로 좌우 다르게 조금 만다. 걷기의 편 손은 그대로(「자연스럽다」 평가)
                var half = hr.Pose("crouch");
                hr.Blend(false, half, relaxIdleCurlL * standIdleNow); hr.Blend(true, half, relaxIdleCurlR * standIdleNow);
            }
            if (hr != null) return; // 새 손 모델이면 손가락 장치(HeroHandRig)가 「힘 뺀 손」을 늘 깔아 둔다(서기 · 걷기뿐 아니라 모든 동작의 바탕)
            if (standArmNow < 0.001f || player == null || bodyLimits.Length == 0) return;
            if (playerFingers == null) InitPlayerFists();
            foreach (var j in playerFingers)
            {
                float v = j.finger == 0 ? playerThumbFist[j.seg] * relaxThumbCurl : playerFist[j.seg] * (relaxHandCurl + relaxHandCurlStep * (j.finger - 1));
                Quaternion q = j.m.zero;
                if (j.spread != null)
                {
                    float sv = Mathf.Clamp(j.finger == 0 ? playerThumbSpreadFist * 0.3f : playerFingerSpreadFist * relaxFingerClose, -j.spread.lim, j.spread.lim);
                    q *= Quaternion.AngleAxis(sv >= 0f ? sv * j.spread.aPos : -sv * j.spread.aNeg, j.spread.axis);
                }
                v = Mathf.Clamp(v, -j.m.lim, j.m.lim);
                q *= Quaternion.AngleAxis(v >= 0f ? v * j.m.aPos : -v * j.m.aNeg, j.m.axis);
                j.m.bone.localRotation = Quaternion.Slerp(j.m.bone.localRotation, q, standArmNow);
            }
        }
    }
}

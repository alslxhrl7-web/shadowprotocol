using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 전투 타격감 덧입힘(2026-12-14, 사용자 "주먹을 쥐고 때리는 느낌 / 칼로 찌르는 느낌이 전혀 없다").
    /// 원인: ① 주인공 손가락을 쥐는 코드가 없었다(경비만 guardFist) — 공격 클립은 칼 휘두르기라 손이 반쯤 펴진 채 팔만 지나갔다.
    ///       ② 주먹이 상대 몸을 겨냥하지 않았다(클립 궤적 그대로, 상대와 1.0~1.15m 떨어져 허공을 지남).
    ///       ③ 맞은 쪽이 맞은 방향으로 젖혀지지 않았다(늘 같은 피격 클립).
    /// 여기서 하는 일(모두 클립 위에 덧입히며, 가중치 0이면 원래 자세 그대로):
    ///   주인공 — 전투 중 두 손을 주먹으로(칼을 들면 오른손은 칼 쥔 모양), 타격 직전 허리·어깨를 돌리고 골반을 앞으로 실어 주먹을 겨냥점까지 뻗음, 손목 곧게.
    ///   공통   — 맞은 방향으로 머리·상체가 젖혀졌다 돌아옴(HitKick).
    ///   경비   — 칼에 찔리면 두 손으로 상처를 움켜쥐고 몸을 접음(Wound).
    /// 수치는 CombatSettings(「타격감」·「마무리 찌르기」)와 아래 인스펙터 값.
    /// </summary>
    public partial class CharacterProceduralPose
    {
        // ---------------- 주인공 주먹·칼 쥐기 ----------------
        [Header("주인공 주먹(2026-12-14)")]
        [Tooltip("주먹: 네 손가락 굽힘(근육값, −1 = 다 접음), 마디 1·2·3")]
        public Vector3 playerFist = new Vector3(-0.92f, -0.97f, -0.8f);
        [Tooltip("주먹: 엄지 마디 1·2·3 굽힘 — 엄지가 검지·중지 위로 감긴다")]
        public Vector3 playerThumbFist = new Vector3(-0.25f, -0.65f, -0.7f);
        [Tooltip("주먹: 엄지 벌림(−쪽 = 손바닥 쪽으로 붙임) / 네 손가락 벌림(−쪽 = 서로 붙임). 엄지가 바깥으로 뜨면 엄지 값을 반대 부호로")]
        public float playerThumbSpreadFist = -0.45f, playerFingerSpreadFist = -0.15f;
        [Tooltip("칼 쥔 오른손: 네 손가락 굽힘(손잡이 굵기만큼 덜 접음)")]
        public Vector3 playerKnifeGrip = new Vector3(-0.8f, -0.85f, -0.62f);
        [Tooltip("주먹을 쥐고 푸는 시간(초)")]
        public float fistCloseTime = 0.15f;

        struct FistJoint { public MuscleLimit m, spread; public int finger, seg; public bool right; }
        FistJoint[] playerFingers;
        float fistW, knifeGripW;
        StabProps fistProps; bool fistPropsLooked;
        Transform rMiddle1;

        void InitPlayerFists()
        {
            var list = new System.Collections.Generic.List<FistJoint>();
            string[] fn = { "Thumb", "Index", "Middle", "Ring", "Little" };
            foreach (var m in bodyLimits)
            {
                if (!m.name.EndsWith("Stretched")) continue;
                int f = System.Array.FindIndex(fn, x => m.name.Contains(" " + x + " "));
                if (f < 0) continue;
                int s = m.name.Contains(" 1 ") ? 0 : m.name.Contains(" 2 ") ? 1 : 2;
                MuscleLimit sp = null;
                if (s == 0) // 첫 마디 뼈에는 벌림 근육도 실린다
                    foreach (var o in bodyLimits)
                        if (o.bone == m.bone && o.name.EndsWith("Spread")) { sp = o; break; }
                list.Add(new FistJoint { m = m, spread = sp, finger = f, seg = s, right = m.name.StartsWith("Right") });
            }
            playerFingers = list.ToArray();
            if (animator != null && animator.isHuman) rMiddle1 = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        }

        /// <summary>전투 중 두 손 주먹, 칼이 손에 보이는 동안 오른손은 칼 쥔 모양. 그 밖에는 클립 손가락 그대로.</summary>
        void ApplyPlayerFists(float dt)
        {
            if (player == null || bodyLimits.Length == 0) return;
            if (playerFingers == null) InitPlayerFists();
            if (playerFingers.Length == 0) return;
            if (!fistPropsLooked) { fistPropsLooked = true; fistProps = mover != null ? mover.GetComponentInChildren<StabProps>() : null; }
            var pc = PlayerCombat.Instance;
            bool knife = fistProps != null && fistProps.Shown;
            bool fight = pc != null && pc.InCombat && pc.Health > 0f;
            float step = dt / Mathf.Max(0.02f, fistCloseTime);
            // 2026-12-16: 달리는 동안에도 손을 느슨히 쥔다(편 손 조깅 → 주먹 쥔 암살자 달리기). 칼을 든 오른손은 칼 쥔 모양이 덮는다
            fistW = Mathf.MoveTowards(fistW, fight ? 1f : Mathf.Clamp01(runStyleW * runFistAmount), step);
            knifeGripW = Mathf.MoveTowards(knifeGripW, knife ? 1f : 0f, step * 2f);
            if (fistW < 0.001f && knifeGripW < 0.001f) return;
            float wFist = Mathf.SmoothStep(0f, 1f, fistW), wKnife = Mathf.SmoothStep(0f, 1f, knifeGripW);
            foreach (var j in playerFingers)
            {
                // 오른손: 칼을 들면 칼 쥔 모양이 주먹을 덮는다. 왼손: 전투 중 주먹만
                float w = j.right ? Mathf.Max(wFist, wKnife) : wFist;
                if (w < 0.001f) continue;
                float v;
                if (j.finger == 0) v = playerThumbFist[j.seg];
                else v = j.right ? Mathf.Lerp(playerFist[j.seg], playerKnifeGrip[j.seg], wKnife) : playerFist[j.seg];
                Quaternion q = j.m.zero;
                if (j.spread != null)
                {
                    float sv = Mathf.Clamp(j.finger == 0 ? playerThumbSpreadFist : playerFingerSpreadFist, -j.spread.lim, j.spread.lim);
                    q *= Quaternion.AngleAxis(sv >= 0f ? sv * j.spread.aPos : -sv * j.spread.aNeg, j.spread.axis);
                }
                v = Mathf.Clamp(v, -j.m.lim, j.m.lim);
                q *= Quaternion.AngleAxis(v >= 0f ? v * j.m.aPos : -v * j.m.aNeg, j.m.axis);
                j.m.bone.localRotation = w >= 0.999f ? q : Quaternion.Slerp(j.m.bone.localRotation, q, w);
            }
        }

        // ---------------- 주먹 지르기(주인공) ----------------
        // 공격 클립(칼 휘두르기)은 준비 동작으로 쓰고, 타격 직전(PlayerCombat.StrikeWeight 0→1)에
        // 허리·가슴을 주먹 쪽으로 돌리고 골반을 앞으로 실어(발은 제자리) 오른 주먹을 겨냥점(상대 턱·명치)까지 곧게 뻗는다.
        // 2026-12-14 사진 검수: 1·3타 클립은 골반을 0.81m까지 낮추고 깊게 내딛어(앞발 +0.62m, 뒷발 −0.51m) 주먹이 턱이 아니라 허리띠에 닿았다
        // → 공격 중(punchUpW)에는 엉덩관절 최소 높이를 지키고 발을 다리가 닿는 범위로 당겨 모으며, 상체 기울기를 punchMaxTilt 안에 둔다.
        float punchUpW, punchTiltNow = 30f;
        // 2026-12-14 사진 검수 2차(주먹 F1017: strikeWeight 0.88인데 오른손 0.89m, 팔이 처진 채 맞음):
        // 경비가 공격 예고로 몸을 세우면(머리 뼈 1.5 → 1.74m) 턱이 주인공 어깨보다 높아져 팔이 앞·위로 뻗는데,
        // 마무리의 팔 벌림 상한(ClampArmSpread — 달릴 때 팔이 옆으로 벌어지는 것을 막는 보정)이 위로 든 팔을 「옆으로 벌린 팔」로 보고
        // 정면에서 본 각이 상한(약 30°)이 되도록 위팔을 아래로 150° 가까이 접었다. 겨냥점이 어깨 높이 근처인 타(F425)는 앞으로만 뻗어 걸리지 않았다.
        // → 주먹을 뻗는 만큼(punchArmW) 오른팔은 마무리 팔 벌림 상한에서 뺀다.
        float punchArmW;
        /// <summary>이번 프레임 주먹 뻗기 IK가 든 정도(0~1)와, 마무리 자세에서 잰 오른 손목 ↔ 겨냥점 거리(m). PlayerCombat이 「팔을 뻗었나」 확인에 쓴다</summary>
        public float PunchAimWeight { get; private set; }
        public float PunchGap { get; private set; } = -1f;
        /// <summary>PunchGap을 잰 프레임 번호(자세 보정이 돌지 않은 프레임에는 갱신되지 않는다)</summary>
        public int PunchGapFrame { get; private set; } = -1;

        void RecordPunchGap()
        {
            var pc = PlayerCombat.Instance;
            if (pc == null || rHand == null) return;
            PunchAimWeight = punchArmW;
            PunchGap = (rHand.position - pc.StrikePoint).magnitude;
            PunchGapFrame = Time.frameCount;
        }

        void ApplyPunch(Vector3 fwd, Vector3 right)
        {
            punchArmW = 0f;
            var pc = PlayerCombat.Instance;
            if (pc == null || rHand == null || rUpperArm == null || rLowerArm == null) { punchUpW = 0f; return; }
            var S = CombatSettings.Current;
            int i = pc.ComboIndex;
            float dt = Time.deltaTime, stand = 1f - crouch;
            // 서서 치기 가중치: 공격하는 동안 오르고(punchStanceIn), 끝나면 punchStanceOut초에 빠진다
            float upWant = pc.InCombat && pc.Attacking ? Mathf.Clamp01(At(S.punchUpright, i, 1f)) : 0f;
            punchUpW = Mathf.MoveTowards(punchUpW, upWant, dt / Mathf.Max(0.02f, upWant > punchUpW ? S.punchStanceIn : S.punchStanceOut));
            if (pc.Attacking) punchTiltNow = Mathf.Lerp(punchTiltNow, At(S.punchMaxTilt, i, 10f), 1f - Mathf.Exp(-14f * dt)); // 타가 바뀔 때 상한이 뚝 바뀌지 않게
            float u = Mathf.SmoothStep(0f, 1f, punchUpW) * stand;
            float w = pc.StrikeWeight * stand;
            if (w < 0.001f && u < 0.001f) return;
            float e = Mathf.SmoothStep(0f, 1f, w);
            float twist = At(S.punchTwist, i, 16f), shift = At(S.punchWeightShift, i, 0.07f), lean = At(S.punchLean, i, 6f);
            Vector3 up = Vector3.up;
            // 체중: 골반이 앞으로 나간다. 세우는 만큼(u) 예전의 내려앉기는 빼고, 엉덩관절을 최소 높이까지 올린다
            Vector3 off = fwd * (shift * e) + Vector3.down * (shift * 0.35f * e * (1f - u)) + UprightHipLift(u);
            // 팔이 겨냥점에 못 닿으면 골반을 겨냥점 쪽으로 더 싣는다(최대 punchReachShiftMax)
            if (e > 0.001f && u > 0.001f)
            {
                float armLen = (rLowerArm.position - rUpperArm.position).magnitude + (rHand.position - rLowerArm.position).magnitude;
                Vector3 to = pc.StrikePoint - (rUpperArm.position + off);
                float lack = to.magnitude - armLen * 0.97f;
                to.y = 0f;
                if (lack > 0f && to.sqrMagnitude > 1e-6f) off += to.normalized * (Mathf.Min(lack, Mathf.Max(0f, S.punchReachShiftMax)) * e * u);
            }
            UprightStance(off, u);
            if (e > 0.001f)
            {
                // 허리·어깨: 오른 어깨가 앞으로 나오게(위에서 볼 때 왼쪽으로 돎 = 위 축 기준 −각). 척추 40%·가슴 60%
                bool hasChest = chest != null && chest != spine;
                Rotate(spine, up, -twist * (hasChest ? 0.4f : 1f) * e);
                if (hasChest) Rotate(chest, up, -twist * 0.6f * e);
                Rotate(spine, right, lean * e);
                // 고개는 상대를 본 채로(몸이 돈 만큼·숙인 만큼 일부 되돌림)
                if (head != null) { Rotate(head, up, twist * 0.75f * e); Rotate(head, right, -lean * 0.7f * e); }
            }
            LimitTorsoTilt(punchTiltNow, u); // 숙임을 더한 뒤 잰다: 클립의 숙임 + punchLean이 상한을 넘지 않게
            if (e < 0.001f) return;
            // 주먹: 겨냥점까지. 팔꿈치는 아래·바깥(겨드랑이를 닫고 뻗는 직선 지르기)
            Vector3 pole = rLowerArm.position + (Vector3.down * 0.7f + right * 0.45f) * 0.4f;
            TwoBoneIKBlend(rUpperArm, rLowerArm, rHand, pc.StrikePoint, pole, e);
            punchArmW = e;
            // 손목 곧게: 손등(손목→가운뎃손가락 첫 마디)이 아래팔과 한 줄이 되게
            if (rMiddle1 == null && animator != null && animator.isHuman) rMiddle1 = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            if (rMiddle1 != null)
            {
                Vector3 handDir = rMiddle1.position - rHand.position, armDir = rHand.position - rLowerArm.position;
                if (handDir.sqrMagnitude > 1e-6f && armDir.sqrMagnitude > 1e-6f)
                    rHand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(handDir, armDir), e) * rHand.rotation;
            }
        }

        // ---------------- 서서 치기·서서 찌르기 공통: 골반 높이·발 모으기·상체 기울기 ----------------
        bool HasLegs => hips != null && lUpperLeg != null && lLowerLeg != null && lFoot != null && rUpperLeg != null && rLowerLeg != null && rFoot != null;

        /// <summary>엉덩관절(두 허벅지 뼈 가운데)을 최소 높이(낮은 쪽 발목 + 다리 길이 × punchHipHeight01)까지 올리는 양 × w</summary>
        Vector3 UprightHipLift(float w)
        {
            if (w < 0.001f || !HasLegs) return Vector3.zero;
            float legLen = (lLowerLeg.position - lUpperLeg.position).magnitude + (lFoot.position - lLowerLeg.position).magnitude;
            float minY = Mathf.Min(lFoot.position.y, rFoot.position.y) + legLen * Mathf.Clamp(CombatSettings.Current.punchHipHeight01, 0.5f, 0.99f);
            float jointY = (lUpperLeg.position.y + rUpperLeg.position.y) * 0.5f;
            return Vector3.up * (Mathf.Clamp(minY - jointY, 0f, 0.5f) * w);
        }

        /// <summary>골반을 off만큼 옮기고, 그 골반에서 다리가 닿지 않는 발은 골반 쪽으로(수평) 당겨 모은다(w = 당기는 정도)</summary>
        void UprightStance(Vector3 off, float w)
        {
            if (!HasLegs) return;
            Vector3 lPull = w > 0.001f ? FootPull(lUpperLeg, lLowerLeg, lFoot, off) * w : Vector3.zero;
            Vector3 rPull = w > 0.001f ? FootPull(rUpperLeg, rLowerLeg, rFoot, off) * w : Vector3.zero;
            LowerHipsKeepFeet(off, lPull, rPull);
        }

        Vector3 FootPull(Transform upLeg, Transform lowLeg, Transform foot, Vector3 hipOff)
        {
            float reach = ((lowLeg.position - upLeg.position).magnitude + (foot.position - lowLeg.position).magnitude) * Mathf.Clamp(CombatSettings.Current.punchLegReach01, 0.6f, 0.995f);
            Vector3 d = foot.position - (upLeg.position + hipOff);
            Vector3 h = new Vector3(d.x, 0f, d.z);
            float hm = h.magnitude, maxH = Mathf.Sqrt(Mathf.Max(0f, reach * reach - d.y * d.y));
            return hm > maxH && hm > 1e-4f ? -h / hm * (hm - maxH) : Vector3.zero;
        }

        /// <summary>상체(허리→목) 선이 수직에서 maxDeg보다 더 기울었으면 넘친 만큼 × w 를 허리에서 세운다</summary>
        void LimitTorsoTilt(float maxDeg, float w)
        {
            Transform top = neck != null ? neck : head;
            if (spine == null || top == null || w < 0.001f) return;
            Vector3 v = top.position - spine.position;
            if (v.sqrMagnitude < 1e-6f) return;
            float over = Vector3.Angle(v, Vector3.up) - Mathf.Max(0f, maxDeg);
            if (over <= 0f) return;
            Vector3 n = v.normalized;
            Vector3 to = Vector3.RotateTowards(n, Vector3.up, over * w * Mathf.Deg2Rad, 0f);
            spine.rotation = Quaternion.FromToRotation(n, to) * spine.rotation;
        }

        // ---------------- 서서 찌르기(등 뒤 E 암살·전투 마무리): 칼끝 높이·칼날 방향 ----------------
        // PlayerTools.AssassinRoutine이 찌르기를 시작할 때 BeginStabAim, 끝날 때 EndStabAim을 부른다.
        // 클립 재생 중(overlaySuppressed)이라 다른 보정은 쉬고, 아래 두 가지만 한다:
        //   ① 전투 중 낮은 공격 자세에서 넘어올 때 서 있는 보정(punchUpW)을 stabStanceOut초에 걸쳐 뺀다(뚝 빼면 골반이 꺼졌다 올라온다).
        //      잠입 중 등 뒤 암살은 punchUpW가 0이라 아무것도 하지 않는다(웅크린 자세에서 일어서는 긴 섞기 그대로).
        //   ② 찌르는 순간 앞뒤로 칼끝 높이를 stabHeight에, 칼날을 경비 몸통 쪽 수평으로 맞춘다(오른팔만).
        bool stabAimOn;
        Vector3 stabAimPoint;
        float stabAimImpact, stabAimT;

        /// <summary>point = 칼끝이 갈 자리(경비 몸통 중심, 높이는 칼끝 목표 높이), impact = 시작부터 찌르는 순간까지(초)</summary>
        /// draw = 칼집에서 칼을 뽑는 동작을 넣는다(잠입 중 등 뒤 암살: 시작할 때 칼이 손에 없다). CombatSettings.stabDrawTime
        public void BeginStabAim(Vector3 point, float impact, bool draw = false) { stabAimOn = true; stabAimPoint = point; stabAimImpact = impact; stabAimT = 0f; stabDraw = draw && CombatSettings.Current.stabDrawTime > 0.01f; }
        bool stabDraw;

        /// <summary>
        /// 칼 뽑기(2026-12-21 "뽑기 0.3초 → 찌름이 보일 것"): 예전엔 찌르기 시작과 함께 칼이 손에 그냥 나타났다.
        /// stabDrawTime 동안 오른손이 허리 뒤 칼집 손잡이로 갔다가(가운데쯤 칼이 손에 나타남 — PlayerTools가 켠다) 클립의 찌르기 준비 자세로 돌아온다.
        /// 가중치는 0 → 1 → 0으로 부드럽게(처음 · 끝 속도 0) 들어 손이 튀지 않는다.
        /// </summary>
        void ApplyStabDraw(Vector3 fwd, Vector3 right)
        {
            if (!stabDraw) return;
            float D = CombatSettings.Current.stabDrawTime;
            if (stabAimT >= D || fistProps == null || !fistProps.SheathPoint(out Vector3 hilt)) { if (stabAimT >= D) stabDraw = false; return; }
            float x = Mathf.Clamp01(stabAimT / D);
            float w = Mathf.Sin(x * Mathf.PI); w *= w; // 0 → 1(가운데) → 0
            if (w < 0.001f) return;
            // 팔꿈치는 뒤 · 바깥으로(등 뒤로 손을 돌리는 모양)
            Vector3 pole = rUpperArm.position + (-fwd * 0.5f + right * 0.6f + Vector3.down * 0.15f) * 0.4f;
            TwoBoneIKBlend(rUpperArm, rLowerArm, rHand, hilt, pole, w);
        }
        public void EndStabAim() { stabAimOn = false; }

        void ApplyStabPose(float dt, Vector3 fwd, Vector3 right)
        {
            var S = CombatSettings.Current;
            punchUpW = Mathf.MoveTowards(punchUpW, 0f, dt / Mathf.Max(0.05f, S.stabStanceOut));
            float u = Mathf.SmoothStep(0f, 1f, punchUpW);
            if (u > 0.001f) { UprightStance(UprightHipLift(u), u); LimitTorsoTilt(Mathf.Max(punchTiltNow, 18f), u); } // 서서 찌르기 클립의 숙임(약 17°)은 그대로 둔다
            if (!stabAimOn || rHand == null || rUpperArm == null || rLowerArm == null) return;
            stabAimT += dt;
            if (!fistPropsLooked) { fistPropsLooked = true; fistProps = mover != null ? mover.GetComponentInChildren<StabProps>() : null; }
            ApplyStabDraw(fwd, right);
            if (fistProps == null || !fistProps.Shown) return;
            // 찌르는 순간 직전에 들어가 찌른 채 누르는 동안 유지, 칼을 빼기 전에 빠진다(클립: 13프레임 찌름, 30까지 누름, 36 놓음)
            float a = Mathf.Max(0.1f, stabAimImpact);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a + 0.4f, a + 0.65f, stabAimT));
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * 0.45f, a, stabAimT)) * fade;
            // 칼날 방향은 높이보다 먼저 든다(2026-12-14 사진 검수 2차: 준비 동작 F853~F913에 칼끝이 바닥을 보며 0.54m까지 처졌다)
            float lead = Mathf.Clamp(S.stabBladeLead01, 0f, 0.4f);
            float wDir = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * lead, a * 0.45f, stabAimT)) * fade;
            if (w < 0.001f && wDir < 0.001f) return;
            if (w > 0.001f) LimitTorsoTilt(S.stabMaxTilt, w); // 클립은 찌를 때 약 17° 숙여 머리가 경비 등에 닿았다 → 덜 숙이게
            fistProps.ResetBladeAim(); // 지난 프레임에 소품을 돌려 둔 것을 풀고 손 기준으로 잰다
            if (!fistProps.KnifePose(out Vector3 tip, out Vector3 blade, out Vector3 grip)) return;
            Quaternion handRot = rHand.rotation;
            Vector3 wrist = rHand.position, tipOff = tip - wrist, gripOff = grip - wrist;
            // 칼날 방향(2026-12-14 사진 검수 2차, 찌르는 순간 44~48°): 목표 = 주인공 앞 방향 수평, 경비 몸통 중심 쪽으로는 stabBladeInwardMax까지만 꺾는다
            // (예전 목표 「손목 → 몸통 중심」은 손이 몸 옆에 있을 때 앞 방향에서 30° 넘게 벗어났다. 칼끝의 좌우 자리는 PlayerTools가 주인공 자리로 맞춘다).
            // 손목이 stabBladeAlignMax까지 돌고, 남은 각은 칼 소품이 손아귀에서 stabBladeGripMax까지 돈다(StabProps.LateUpdate — 손목 가동 범위 보정 뒤에 실제 남은 각으로).
            Vector3 f0 = fwd; f0.y = 0f;
            Vector3 want = stabAimPoint - wrist; want.y = 0f;
            if (f0.sqrMagnitude < 1e-6f) f0 = want;
            if (want.sqrMagnitude < 1e-4f) want = f0;
            float wristMax = Mathf.Max(0f, S.stabBladeAlignMax), gripMax = Mathf.Max(0f, S.stabBladeGripMax);
            if (wDir > 0.001f && wristMax + gripMax > 0f && f0.sqrMagnitude > 1e-6f)
            {
                want = Vector3.RotateTowards(f0.normalized, want.normalized, Mathf.Max(0f, S.stabBladeInwardMax) * Mathf.Deg2Rad, 0f);
                Quaternion q1 = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(blade, want), wristMax), wDir);
                // 소품이 채울 나머지(어림): 칼끝 높이를 미리 맞추려고 여기서도 같은 식으로 구한다
                Quaternion q2 = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(q1 * blade, want), gripMax), wDir);
                handRot = q1 * handRot;
                Vector3 g1 = q1 * gripOff;
                tipOff = g1 + q2 * (q1 * tipOff - g1);
                if (gripMax > 0f) fistProps.AimBlade(want, wDir, gripMax);
            }
            // 칼끝 높이: 손목을 위아래로만 옮긴다(앞뒤 깊이는 PlayerTools가 주인공 자리로 맞춘다). 팔꿈치 굽는 면은 클립 그대로
            float dy = Mathf.Clamp(stabAimPoint.y - (wrist.y + tipOff.y), -S.stabHeightMaxShift, S.stabHeightMaxShift) * w;
            if (Mathf.Abs(dy) > 1e-4f) TwoBoneIK(rUpperArm, rLowerArm, rHand, wrist + Vector3.up * dy, rLowerArm.position, 1f);
            rHand.rotation = handRot;
        }

        static float At(float[] a, int i, float fallback) => a != null && a.Length > 0 ? a[Mathf.Clamp(i, 0, a.Length - 1)] : fallback;

        // ---------------- 맞은 방향으로 젖혀짐(주인공·경비 공통) ----------------
        Vector3 kickDir;
        float kickDeg, kickYaw, kickT = -1f;

        /// <summary>
        /// 맞았다: worldDir(때린 쪽 → 맞은 쪽 수평 방향)로 머리·상체가 degrees만큼 젖혀졌다가 CombatSettings.kickRecover초에 돌아온다.
        /// yawDegrees = 얼굴이 옆으로 돌아가는 각(+ = 위에서 볼 때 오른쪽으로). 맞은 프레임에 바로 최대(히트스톱에 걸려 멈춘 화면에서도 젖혀진 모습이 보이게).
        /// </summary>
        public void HitKick(Vector3 worldDir, float degrees, float yawDegrees = 0f)
        {
            worldDir.y = 0f;
            if (worldDir.sqrMagnitude < 1e-6f || degrees <= 0f) return;
            kickDir = worldDir.normalized;
            kickDeg = degrees;
            kickYaw = yawDegrees;
            kickT = 0f;
        }

        // 2026-12-21 「경비가 맞으면 뒤로 크게 젖혀진다」: 젖혀짐 각을 줄여도 피격 클립 자체가 상체를 크게 젖히면 그대로 보인다
        // → 맞은 뒤 guardHitLeanHold초 동안 경비 상체(허리→목)가 수직에서 guardHitLeanMax(15°)보다 더 기울지 않게 허리에서 세운다(0.08초에 들고 guardHitLeanFade초에 빠짐).
        // 쓰러지는 타(기절 · 죽음)는 쓰러짐 클립이 맡으므로 하지 않는다.
        /// <summary>시험 기록용: 상체(허리→목)가 수직에서 기운 각(도)</summary>
        public float TorsoTilt
        {
            get
            {
                Transform top = neck != null ? neck : head;
                return spine != null && top != null ? Vector3.Angle(top.position - spine.position, Vector3.up) : 0f;
            }
        }

        // 2026-12-21 2차: 사진(전투 사진 찌르기 F818)에서 맞는 프레임에 이미 38° 뒤로 누워 있었다 — 젖혀짐(HitKick)이 아니라 피격 클립(쓰러짐 클립 앞부분을 빌려 씀)이
        // 뒤로 넘어가는 자세였고, 반격당한 비틀거림(Stagger)처럼 HitKick 없이 그 클립만 트는 경우도 있었다
        // → 맞은 뒤 몇 초가 아니라, 싸우는 동안(쓰러지기 전) 내내 「뒤로」 기운 각만 guardHitLeanMax 안으로 세운다. 앞으로 숙이는 것(봉 내려치기 · 상처 움켜쥐기)은 그대로.
        float hitLeanW;
        void LimitHitLean(float dt)
        {
            var S = CombatSettings.Current;
            bool on = guard != null && player == null && !guard.IsKnockedOut && guardCombat != null && guardCombat.Engaged;
            hitLeanW = Mathf.MoveTowards(hitLeanW, on ? 1f : 0f, dt / Mathf.Max(0.05f, S.guardHitLeanFade));
            if (hitLeanW < 0.001f || mover == null) return;
            Transform top = neck != null ? neck : head;
            if (spine == null || top == null) return;
            Vector3 v = top.position - spine.position, h = new Vector3(v.x, 0f, v.z);
            if (h.sqrMagnitude < 1e-6f) return;
            float back = Mathf.Clamp01(-Vector3.Dot(h.normalized, mover.forward) * 3f); // 뒤로 기운 정도(옆 · 앞이면 0)
            if (back < 0.001f) return;
            LimitTorsoTilt(S.guardHitLeanMax, Mathf.SmoothStep(0f, 1f, hitLeanW) * back);
        }

        void ApplyHitKick(float dt)
        {
            if (kickT < 0f) return;
            float rec = Mathf.Max(0.05f, CombatSettings.Current.kickRecover);
            float e = 1f - kickT / rec;
            kickT += dt;
            if (e <= 0f) { kickT = -1f; return; }
            e *= e; // 처음에 빨리 돌아오고 끝은 천천히
            // 위 × 방향 축으로 +각 = 위쪽이 그 방향으로 넘어간다. 자식이 부모 회전을 물려받으므로 합계가 kickDeg(머리 기준)
            Vector3 axis = Vector3.Cross(Vector3.up, kickDir);
            float a = kickDeg * e;
            bool hasChest = chest != null && chest != spine;
            Rotate(spine, axis, a * (hasChest ? 0.15f : 0.35f));
            if (hasChest) Rotate(chest, axis, a * 0.2f);
            if (neck != null) Rotate(neck, axis, a * 0.25f);
            if (head != null) Rotate(head, axis, a * (neck != null ? 0.4f : 0.65f));
            if (Mathf.Abs(kickYaw) > 0.01f)
            {
                float y = kickYaw * e;
                if (hasChest) Rotate(chest, Vector3.up, y * 0.3f);
                if (head != null) Rotate(head, Vector3.up, y * 0.7f);
            }
        }

        // ---------------- 찔린 경비: 상처 움켜쥐기 ----------------
        Transform woundBone;
        Vector3 woundLocal;
        float woundT = -1f, woundFold, woundHold;
        int woundHand; // 0 = 두 손(찔림), −1 = 왼손만, +1 = 오른손만(전투 베임)

        /// <summary>
        /// 칼에 찔렸다(경비): 두 손으로 상처 높이의 몸 앞을 움켜쥐고 몸을 접는다(등 뒤에서 찔리면 뒤로 젖혀짐).
        /// worldPoint = 상처 위치, stabDir = 칼이 들어간 수평 방향.
        /// </summary>
        public void Wound(Vector3 worldPoint, Vector3 stabDir, bool slash = false)
        {
            woundBone = chest != null ? chest : spine;
            if (woundBone == null || mover == null) return;
            stabDir.y = 0f;
            bool fromBehind = stabDir.sqrMagnitude > 1e-6f && Vector3.Dot(stabDir.normalized, mover.forward) > 0f;
            // 손은 등까지 닿지 않는다 → 늘 몸 앞, 상처 높이를 쥔다
            Vector3 front = woundBone.position + mover.forward * 0.13f;
            front.y = Mathf.Clamp(worldPoint.y, woundBone.position.y - 0.3f, woundBone.position.y + 0.15f);
            woundLocal = woundBone.InverseTransformPoint(front);
            woundFold = fromBehind ? -10f : 16f; // 앞에서 찔리면 칼 위로 접히고, 뒤에서 찔리면 가슴이 들린다
            woundHold = CombatSettings.Current.woundClutchSeconds; woundHand = 0;
            // 2026-12-16 전투 베임: 베인 쪽 손 하나로 짧게 감싸 쥐고 몸을 반쯤 접는다(다시 싸워야 하므로 0.45초)
            if (slash)
            {
                woundFold *= 0.65f; woundHold = 0.45f;
                woundHand = Vector3.Dot(worldPoint - woundBone.position, mover.right) >= 0f ? -1 : 1; // 오른쪽 베임은 왼손이 건너와 감싼다
            }
            woundT = 0f;
        }

        void ApplyWoundClutch(float dt)
        {
            LimitHitLean(dt); // 경비 마무리 자세에서(범위 보정 뒤) 상체 기울기 상한 — 움켜쥐며 접는 것은 그 뒤에 더한다
            if (woundT < 0f || woundBone == null) return;
            float hold = Mathf.Max(0.1f, woundHold > 0f ? woundHold : CombatSettings.Current.woundClutchSeconds);
            const float rise = 0.12f, fade = 0.5f;
            woundT += dt;
            if (woundT > hold + fade) { woundT = -1f; return; }
            float w = woundT < rise ? woundT / rise : woundT < hold ? 1f : 1f - (woundT - hold) / fade;
            w = Mathf.SmoothStep(0f, 1f, w);
            Vector3 side = mover.right;
            if (spine != null) Rotate(spine, side, woundFold * w);
            if (head != null) Rotate(head, side, woundFold * 0.5f * w); // 고개도 상처 쪽으로 떨군다(뒤에서 찔리면 젖혀짐)
            Vector3 p = woundBone.TransformPoint(woundLocal);
            if (woundHand <= 0) GuardArm(lUpperArm, lLowerArm, lHand, p - side * (woundHand < 0 ? 0f : 0.05f), -side, w);
            if (woundHand >= 0) GuardArm(rUpperArm, rLowerArm, rHand, p + side * (woundHand > 0 ? 0f : 0.05f) + Vector3.up * 0.04f, side, w * 0.9f);
        }
    }
}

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
            if (HeroTestFist >= 0f) fistW = HeroTestFist; // 시험용(손 확대)
            if (fistW < 0.001f && knifeGripW < 0.001f) return;
            float wFist = Mathf.SmoothStep(0f, 1f, fistW), wKnife = Mathf.SmoothStep(0f, 1f, knifeGripW);
            if (HeroFists(wFist, wKnife)) return; // 2026-12-26 새 손 모델: 해부학 각도로(CharacterProceduralPose.StandArms.cs)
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

        // ---------------- 2026-12-22 맞은 주인공: 뒤로 꺾이는 허리 · 목 상한 ----------------
        // 평가 사진(전투 사진 주먹 f00298): 피격 클립(HitReact)이 상체를 크게 젖히는 데다 젖혀짐(HitKick 16°)이 더해져 허리가 뒤로 35° 넘게 꺾였다.
        // 막기 · 피격 자세(ApplyCombatPose)가 절반을 되돌려도 남았다 → 맞은 뒤 0.9초 동안 「뒤로」 기운 각만 허리→목 playerHitLeanMax, 목→머리 playerHitNeckMax 안으로 세운다
        // (경비의 LimitHitLean과 같은 방식. 앞 · 옆으로 숙이는 것은 그대로).
        float playerLeanUntil = -1f, playerLeanW, playerBasePitch; bool playerBaseSet;
        void LimitPlayerHitLean(float dt, Vector3 fwd)
        {
            if (player == null) return;
            bool on = Time.time < playerLeanUntil;
            playerLeanW = Mathf.MoveTowards(playerLeanW, on ? 1f : 0f, dt / (on ? 0.05f : 0.3f));
            // 맞기 전 고개 높이(얼굴 앞 방향의 위아래 각)를 천천히 따라가며 기억한다 — 맞은 뒤에는 여기서 playerHitNeckMax보다 더 젖혀지지 않게 한다
            if (head != null && hasYawRef && !on && playerLeanW < 0.001f)
            {
                float p0 = Mathf.Asin(Mathf.Clamp((head.rotation * headFwdLocal).y, -1f, 1f)) * Mathf.Rad2Deg;
                playerBasePitch = playerBaseSet ? Mathf.Lerp(playerBasePitch, p0, 1f - Mathf.Exp(-2f * dt)) : p0;
                playerBaseSet = true;
            }
            if (playerLeanW < 0.001f) return;
            var S = CombatSettings.Current;
            float w = Mathf.SmoothStep(0f, 1f, playerLeanW);
            // 2026-12-22 2차: 첫 시험에서 그대로였다 — 허리→목 각은 9°뿐이었고, 뒤로 꺾여 보인 것은 ① 골반부터 통째로 뒤로 기운 몸(골반→목)과 ② 하늘을 보는 얼굴(머리 뼈의 방향)이었다
            // (목→머리 뼈 사이 벡터는 짧고 거의 수직이라 얼굴이 젖혀져도 각이 안 나온다) → 골반→목 각과 얼굴 앞 방향(바인드 자세 기준 headFwdLocal)을 잰다
            Transform top = neck != null ? neck : head;
            if (hips != null && spine != null && top != null)
            {
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                bool hasChest = chest != null && chest != spine;
                for (int it = 0; it < 2; it++) // 허리에서 세우면 골반→허리 구간은 그대로라 한 번에 다 안 돌아온다
                {
                    Vector3 v = top.position - hips.position;
                    float back = Mathf.Atan2(-Vector3.Dot(v, fwd), Mathf.Max(Vector3.Dot(v, Vector3.up), 0.01f)) * Mathf.Rad2Deg;
                    float over = back - Mathf.Max(0f, S.playerHitLeanMax);
                    if (over <= 0f) break;
                    float a = over * w; // 오른쪽 축 +각 = 위가 앞으로
                    if (hasChest) { Rotate(spine, right, a * 0.5f); Rotate(chest, right, a * 0.5f); }
                    else Rotate(spine, right, a);
                }
            }
            // 2026-12-22 3차: 진단 로그로 보니 얼굴 앞 방향 기준(headFwdLocal)이 실제 얼굴과 60°쯤 어긋나 있어(맞기 전에 이미 −35°) 절대 각으로는 상한에 걸리지 않았다
            // → 절대 각이 아니라 「맞기 전 고개(playerBasePitch)보다 더 젖혀진 각」을 재서, playerHitNeckMax를 넘는 만큼 목 40% · 머리 60%로 숙인다(오른쪽 축 +각 = 숙임)
            if (head != null && hasYawRef && playerBaseSet)
            {
                float pitch = Mathf.Asin(Mathf.Clamp((head.rotation * headFwdLocal).y, -1f, 1f)) * Mathf.Rad2Deg;
                float over = (pitch - playerBasePitch - Mathf.Max(0f, S.playerHitNeckMax)) * w;
                if (over > 0f)
                {
                    over = Mathf.Min(over, 45f);
                    Vector3 right = Vector3.Cross(Vector3.up, fwd);
                    if (neck != null) { Rotate(neck, right, over * 0.4f); Rotate(head, right, over * 0.6f); }
                    else Rotate(head, right, over);
                }
            }
        }

        // ---------------- 2026-12-22 전투 대기: 칼을 낮게 겨눈 자세 ----------------
        // 평가: 「칼을 뽑고도 두 팔을 내리고 서 있다」 — 전투 대기 · 걷기 클립은 잠입 때와 같은 팔이라 칼 든 손이 허벅지 옆에 늘어져 있었다.
        // → 칼을 들고 있고 공격 · 막기 · 구르기 · 피격 중이 아니면 두 손을 몸 앞으로 든다: 칼 든 오른손은 허리 앞(칼날은 앞 · 조금 위), 왼손은 그보다 조금 높이 앞.
        // 공격이 시작되면 0.1초에 빠져 클립이 팔을 맡고, 끝나면 0.25초에 다시 든다(Slerp 섞기라 0에서 원래 자세 그대로).
        float readyW;
        void ApplyKnifeReady(float dt, Vector3 fwd, Vector3 right)
        {
            if (player == null) return;
            var pc = PlayerCombat.Instance;
            bool knife = fistProps != null && fistProps.Shown;
            bool want = pc != null && pc.InCombat && pc.Health > 0f && knife && !pc.Blocking && !pc.Dodging && !pc.Attacking && pc.StrikeWeight < 0.01f;
            readyW = Mathf.MoveTowards(readyW, want ? 1f : 0f, dt / (want ? 0.25f : 0.1f));
            float w = Mathf.SmoothStep(0f, 1f, readyW) * (1f - crouch) * (1f - Mathf.Clamp01(hitEnv));
            if (w < 0.001f || neck == null) return;
            var S = CombatSettings.Current;
            Vector3 n = neck.position, up = Vector3.up;
            Rotate(spine, right, S.readyLean * w);
            if (head != null) Rotate(head, right, -S.readyLean * 0.7f * w); // 숙인 만큼 고개는 들어 상대를 본다
            GuardArm(lUpperArm, lLowerArm, lHand, n + right * S.readyLeftHand.x + up * S.readyLeftHand.y + fwd * S.readyLeftHand.z, -right, w);
            GuardArm(rUpperArm, rLowerArm, rHand, n + right * S.readyRightHand.x + up * S.readyRightHand.y + fwd * S.readyRightHand.z, right, w);
            // 칼날: 앞 · 조금 위 · 조금 안쪽으로 겨눈다(손목이 readyBladeMax까지만 돈다)
            if (rHand != null && fistProps.KnifePose(out _, out Vector3 blade, out _) && blade.sqrMagnitude > 1e-6f)
            {
                Vector3 aim = (fwd + up * 0.15f - right * 0.12f).normalized;
                Quaternion q = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(blade, aim), Mathf.Max(0f, S.readyBladeMax));
                rHand.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * rHand.rotation;
                if (PlayerArms()) pArmR.Clamp(w); // 2026-12-26: 칼날을 돌린 손목을 세 축 한계 안에(예전엔 readyBladeMax도까지 어느 축으로든 돌았다)
            }
        }

        void ApplyPunch(Vector3 fwd, Vector3 right)
        {
            LimitPlayerHitLean(Time.deltaTime, fwd);
            ApplyKnifeReady(Time.deltaTime, fwd, right);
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
            if (w < 0.001f && u < 0.001f && punchTorsoE < 0.001f) { punchPrevW = w; punchArmE = 0f; return; }
            // 2026-12-26 사용자 "사람 몸은 … 자연스럽게 내려치는데": 예전엔 허리 · 골반 · 팔이 같은 가중치로 한꺼번에 움직였다.
            // 힘은 몸통에서 시작해 팔로 이어진다 → 뻗는 동안 몸통(허리 돌림 · 체중)은 앞 70% 구간에 먼저 끝나고, 팔은 20% 늦게 출발해 끝에서 따라잡는다(맞는 순간 w = 1에는 둘 다 1 — 닿는 자리 · 시점은 그대로).
            // 거둘 때는 팔이 먼저 돌아오고 몸통은 1.6배 느리게 풀린다(따라가기: 친 쪽으로 실린 몸이 잠깐 남는다).
            float e0 = Mathf.SmoothStep(0f, 1f, w);
            bool rising = w >= punchPrevW - 1e-4f; punchPrevW = w;
            if (rising && w < 0.999f && (!punchWasRising || !punchFromSet)) { punchFrom = rHand.position; punchFromSet = true; punchPeakT = -1f; } // 뻗기 시작한 손 자리(베는 방향의 출발점)
            if (w >= 0.999f && punchPeakT < 0f) punchPeakT = Time.time; // 맞는 순간(맞음 확인을 기다리는 동안 w는 1에 붙들린다)
            punchWasRising = rising;
            float torsoWant = rising ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(w / 0.7f)) : e0;
            punchTorsoE = Mathf.Clamp(torsoWant, punchTorsoE - dt / Mathf.Max(0.02f, S.punchRetract * 1.6f), punchTorsoE + dt / 0.04f);
            punchArmE = rising ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((w - 0.2f) / 0.8f)) : Mathf.Min(e0, punchArmE);
            float e = punchTorsoE, eArm = punchArmE;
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
            if (eArm < 0.001f) return;
            // 주먹: 겨냥점까지. 팔꿈치는 아래·바깥(겨드랑이를 닫고 뻗는 직선 지르기)
            Vector3 pole = rLowerArm.position + (Vector3.down * 0.7f + right * 0.45f) * 0.4f;
            // 2026-12-29 Fable 검사 「주인공 공격은 맞는 순간이 가장 느림」: 겨냥점을 멈출 자리로 써서 손이 맞는 순간 멈췄다.
            // → IK 목표를 겨냥점을 지나는 선 위에서 움직인다: 뻗는 동안 겨냥점 앞 PunchPassBefore(m)에서 출발해 맞는 순간(w = 1) 겨냥점, 거둘 때 PunchPassAfter(m)만큼 지나 베고 나간다.
            //    방향 = 출발한 손 → 겨냥점을 어깨 → 겨냥점 축에 수직인 면으로 눕힌 것(살갗을 베고 지나감) 85% + 깊이 15%. 타의 방향(1타 올려 베기 등)은 클립 그대로다.
            Vector3 aimP = pc.StrikePoint;
            if (punchFromSet && !PunchPassOff)
            {
                Vector3 n = aimP - rUpperArm.position, d = aimP - punchFrom;
                if (n.sqrMagnitude > 1e-6f && d.sqrMagnitude > 1e-6f)
                {
                    Vector3 tan = Vector3.ProjectOnPlane(d, n.normalized);
                    Vector3 dir = tan.sqrMagnitude > 1e-4f ? (tan.normalized * 0.85f + n.normalized * 0.15f).normalized : d.normalized;
                    // 맞은 뒤는 w가 아니라 흐른 시간으로 지나간다: w는 맞음 확인 동안 1에 머물러 손이 겨냥점에 멈췄다(2026-12-29 시험 맞는 프레임 1.2~2.5m/s)
                    float pass = punchPeakT >= 0f ? PunchPassAfter * Mathf.Clamp01((Time.time - punchPeakT) / PunchPassTime) : -PunchPassBefore * (1f - w);
                    aimP += dir * pass;
                }
            }
            TwoBoneIKBlend(rUpperArm, rLowerArm, rHand, aimP, pole, eArm);
            punchArmW = eArm;
            // 손목 곧게: 손등(손목→가운뎃손가락 첫 마디)이 아래팔과 한 줄이 되게
            // 2026-12-26: 굽힘 · 꺾임만 곧게 펴고 아래팔 비틀림은 그대로 두던 것을, 비틀림도 사람 한계(엎침 · 뒤침 85도) 안에 둔다
            if (PlayerArms() && pArmR.Measure(out ArmJoints.Angles wa))
            {
                wa.flex = Mathf.Lerp(wa.flex, 0f, eArm); wa.dev = Mathf.Lerp(wa.dev, 0f, eArm);
                wa.pron = Mathf.Lerp(wa.pron, Mathf.Clamp(wa.pron, -(ArmJoints.TwistMax - 5f), ArmJoints.TwistMax - 5f), eArm);
                if (pArmR.Compose(wa, out Quaternion wq)) rHand.rotation = wq;
                return;
            }
            if (rMiddle1 == null && animator != null && animator.isHuman) rMiddle1 = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            if (rMiddle1 != null)
            {
                Vector3 handDir = rMiddle1.position - rHand.position, armDir = rHand.position - rLowerArm.position;
                if (handDir.sqrMagnitude > 1e-6f && armDir.sqrMagnitude > 1e-6f)
                    rHand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(handDir, armDir), eArm) * rHand.rotation;
            }
        }

        // ---------------- 2026-12-26 전투 중 주인공 손목: 세 축 한계(모든 보정이 끝난 뒤) ----------------
        // 사용자 "주인공 손도 … 사람의 손이면 절대 나올 수 없는 각도로 꺾이니까 고쳐". 공격 클립 · 팔 IK · 막기 · 칼 겨눔 · 해부학 지킴이(팔꿈치 면을 돌린다)가
        // 차례로 팔을 만지는데 손목은 「아래팔과 손 사이 100도」 한 가지만 막고 있었다 → 지킴이 뒤(실행 순서 946, 칼날 마무리 950 앞)에
        // 두 손목의 굽힘 · 젖힘 / 엄지 쪽 · 새끼 쪽 꺾임 / 아래팔 비틀림을 ArmJoints 한계 안으로 되돌린다. 손가락은 건드리지 않는다. 등 뒤 암살 · 마무리 찌르기(stabAimOn) 중에는 쉬고 0.2초에 걸쳐 들고 난다.
        float punchPrevW, punchTorsoE, punchArmE;
        Vector3 punchFrom; bool punchFromSet, punchWasRising;
        /// <summary>2026-12-29: 겨냥점 앞에서 출발하는 거리 · 지나 베고 나가는 거리(m). PunchPassOff = 시험용 끔(예전처럼 겨냥점에 멈춤)</summary>
        public static float PunchPassBefore = 0.12f, PunchPassAfter = 0.20f, PunchPassTime = 0.08f;
        float punchPeakT = -1f;
        public static bool PunchPassOff;
        ArmJoints pArmR, pArmL; bool pArmsLooked; float wristLateW;
        bool PlayerArms()
        {
            if (!pArmsLooked)
            {
                pArmsLooked = true;
                if (player != null && animator != null && animator.isHuman)
                {
                    pArmR = ArmJoints.Build(animator, true); pArmL = ArmJoints.Build(animator, false);
                    if (pArmR != null) { var late = GetComponent<CombatWristLate>(); if (late == null) late = gameObject.AddComponent<CombatWristLate>(); late.pose = this; }
                }
            }
            return pArmR != null;
        }

        [DefaultExecutionOrder(946)]
        public class CombatWristLate : MonoBehaviour
        {
            public CharacterProceduralPose pose;
            void LateUpdate() { if (pose != null) pose.CombatWristLateFix(); }
        }

        // 시험 기록용: 전투 중 잰 틱 수, 고치기 전 · 뒤 최댓값(굽힘, 젖힘, 엄지 쪽, 새끼 쪽, 엎침, 뒤침), 팔꿈치 범위, 한계 넘은 틱
        static int wsTicks, wsBadBefore, wsBadAfter; static readonly float[] wsBefore = new float[6], wsAfter = new float[6]; static float wsElbowMin = 999f, wsElbowMax;
        public static void ResetCombatWristStats() { wsTicks = wsBadBefore = wsBadAfter = 0; System.Array.Clear(wsBefore, 0, 6); System.Array.Clear(wsAfter, 0, 6); wsElbowMin = 999f; wsElbowMax = 0f; }
        public static string CombatWristReport()
        {
            if (wsTicks == 0) return "주인공 손목: 전투 중 잰 틱 없음";
            string F(float[] a) => $"굽힘 {a[0]:0} · 젖힘 {a[1]:0} · 엄지 쪽 {a[2]:0} · 새끼 쪽 {a[3]:0} · 엎침 {a[4]:0} · 뒤침 {a[5]:0}";
            return $"주인공 손목(전투 중 {wsTicks}틱, 두 손, 한계 75 · 65 · 20 · 35 · 85 · 85): 보정 전 최댓값 {F(wsBefore)}, 한계 넘은 틱 {wsBadBefore} → 보정 뒤 최댓값 {F(wsAfter)}, 한계 넘은 틱 {wsBadAfter} · 오른 팔꿈치 {wsElbowMin:0}~{wsElbowMax:0}도(0~145)";
        }
        static void WsAdd(float[] m, ArmJoints.Angles a)
        {
            m[0] = Mathf.Max(m[0], a.flex); m[1] = Mathf.Max(m[1], -a.flex); m[2] = Mathf.Max(m[2], -a.dev); m[3] = Mathf.Max(m[3], a.dev); m[4] = Mathf.Max(m[4], a.pron); m[5] = Mathf.Max(m[5], -a.pron);
        }

        void CombatWristLateFix()
        {
            if (player == null || pArmR == null) return;
            var pc = PlayerCombat.Instance;
            bool on = pc != null && pc.InCombat && pc.Health > 0f && !stabAimOn;
            wristLateW = Mathf.MoveTowards(wristLateW, on ? 1f : 0f, Time.deltaTime / 0.2f);
            if (wristLateW < 0.001f || Time.deltaTime <= 0f) return;
            float cw = Mathf.SmoothStep(0f, 1f, wristLateW);
            bool full = wristLateW >= 0.999f, badB = false, badA = false;
            for (int i = 0; i < 2; i++)
            {
                var arm = i == 0 ? pArmR : pArmL;
                if (arm == null || !arm.Measure(out ArmJoints.Angles a)) continue;
                if (full) { WsAdd(wsBefore, a); if (a.Excess > 0.5f) badB = true; if (i == 0) { wsElbowMin = Mathf.Min(wsElbowMin, a.elbow); wsElbowMax = Mathf.Max(wsElbowMax, a.elbow); } }
                arm.Clamp(cw);
                if (full && arm.Measure(out a)) { WsAdd(wsAfter, a); if (a.Excess > 0.5f) badA = true; }
            }
            if (full) { wsTicks++; if (badB) wsBadBefore++; if (badA) wsBadAfter++; }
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
            // 팔꿈치는 뒤 · 조금 바깥 · 아래로(등 뒤로 손을 돌리는 모양)
            // 2026-12-22 5차(실행 163934 「칼 나옴」 사진): 예전 극 벡터(뒤 0.5, 바깥 0.6, 아래 0.15)는 위팔이 어깨 높이에서 몸 뒤로 수평으로 뻗었다
            Vector3 pole = rUpperArm.position + (-fwd * 0.55f + right * 0.35f + Vector3.down * 0.75f) * 0.4f;
            TwoBoneIKBlend(rUpperArm, rLowerArm, rHand, hilt, pole, w);
            // 6차: 뒤 보정에 밀리지 않게 지킴이 뒤에 한 번 더(StabArmsLate) — 등 뒤 암살만
            if (stabGrab != null) { lateDrawFrame = Time.frameCount; lateDrawW = w; lateDrawTarget = hilt; lateDrawPoleOff = pole - rUpperArm.position; EnsureStabLate(); }
        }
        public void EndStabAim() { stabAimOn = false; stabGrab = null; }

        // ---------------- 2026-12-22 등 뒤 암살: 바짝 붙어 앞손으로 잡아 당기고 찌른다 ----------------
        // 평가 3차: 「두 사람 사이가 떠 있다 · 앞손이 허공에 떠 있어 붙잡지 않는다」. 클립은 팔을 뻗어 찔러 중심 사이가 0.98m였다.
        // ① 칼 쥔 손을 찌르는 순간 몸 쪽으로 backStabArmPull만큼 당겨 둔다(팔꿈치는 뒤로) — 칼끝 자리는 PlayerTools가 주인공 자리로 맞추므로 그만큼 몸이 붙는다.
        // ② 앞손(왼손)은 경비 왼 어깨 위 · 앞(목 옆)을 덮어 쥔다. 자리는 경비 뼈에서 구하므로 키가 달라도 맞고, 경비가 무너지면 팔이 닿는 데까지 따라 내려간다.
        //    헬멧은 건드리지 않는다(손목은 어깨 관절 위 backStabGrabUp).
        CharacterProceduralPose stabGrab; // 잡힌 경비의 자세(등 뒤 암살 중에만)
        float grabPulled;                 // 경비 쪽: 앞손이 잡아 당기는 정도(주인공 자세가 프레임마다 알려 준다)
        Transform lIndex1, lLittle1; bool grabBonesLooked;
        Vector3 grabSeenHead;
        Vector3 grabHandPos, grabElbowPos; int grabHandFrame = -9; bool grabOnFace; float grabPullSeen; // 경비 쪽: 나를 잡은 손의 자리(주인공 자세가 알려 준다)
        /// <summary>헬멧을 쓴 경비 모델인가(진압 경비). 헬멧이 없으면 등 뒤 암살의 앞손이 입 · 턱을 덮는다</summary>
        bool GrabHelmet => animator == null || animator.avatar == null || animator.avatar.name.Contains("heavyguard");
        Vector3 grabSeenShoulder, grabSeenNeck, grabSeenChest; int grabSeenFrame = -9; // 경비 쪽: 자세를 다 넣은 뒤의 왼 어깨 관절 · 목 자리
        /// <summary>등 뒤 암살에서 앞손이 닿은 정도(0~1) — 시험 기록용</summary>
        public float StabGrabWeight { get; private set; }
        /// <summary>앞손 손목 ↔ 잡을 자리 거리(m, 못 재면 −1) — 시험 기록용</summary>
        public float StabGrabGap { get; private set; } = -1f;
        /// <summary>앞손 손목 목표(월드) — 시험 기록용(자세를 다 넣은 뒤 실제 손목과 비교)</summary>
        public Vector3 StabGrabTarget { get; private set; }
        /// <summary>앞손이 잡은 곳(시험 기록용): 0 = 어깨, 1 = 입 · 턱, 2 = 등 위쪽(닿지 않아 미끄러져 내려옴)</summary>
        public int StabGrabSpot { get; private set; }
        /// <summary>칼 쥔 손목 목표(월드)와 그 IK 가중치(0~1, 등 뒤 암살 당김) — 시험 기록용</summary>
        public Vector3 StabKnifeHandTarget { get; private set; }
        public float StabKnifeIKWeight { get; private set; }

        /// <summary>등 뒤 암살 시작(BeginStabAim 뒤에 부른다): guardPose = 잡을 경비</summary>
        public void BeginStabGrab(CharacterProceduralPose guardPose) { stabGrab = guardPose; StabGrabWeight = 0f; StabGrabGap = -1f; }

        /// <summary>칼 쥔 손 당김(등 뒤 암살만): 가중치와 팔꿈치 방향</summary>
        float StabPullWeight(float a)
        {
            if (stabGrab == null) return 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * 0.3f, a * 0.92f, stabAimT)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a + 0.5f, a + 0.77f, stabAimT)));
        }

        void ApplyStabGrab(Vector3 fwd, Vector3 right)
        {
            StabGrabWeight = 0f;
            var gp = stabGrab;
            if (gp == null || !stabAimOn || lUpperArm == null || lLowerArm == null || lHand == null || gp.lUpperArm == null || gp.mover == null) return;
            var S = CombatSettings.Current;
            float a = Mathf.Max(0.1f, stabAimImpact);
            // 찌르기 조금 전에 손이 닿고, 찌르기가 끝날 때(EndStabAim)까지 붙든다
            // 2026-12-22 5차(실행 163934 피 · 쓰러짐 사진): 예전엔 찌른 뒤 a+0.45~0.75초에 놓아, 클립의 왼팔(원본은 더 먼 경비를 잡는 자리)이 경비 머리 위로 치켜든 채 드러났다
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * 0.35f, a * 0.9f, stabAimT));
            if (w < 0.001f) return;
            Vector3 gf = gp.mover.forward; gf.y = 0f; gf = gf.sqrMagnitude > 1e-6f ? gf.normalized : fwd;
            // 경비 자세(움찔 · 무너짐)는 경비 쪽 LateUpdate에서 들어간다 — 여기서 뼈를 바로 읽으면 애니메이터의 선 자세라, 경비가 주저앉아도 손이 허공(예전 어깨 높이)에 남았다(1차 시험 사진)
            // → 경비가 자세를 다 넣은 뒤 기억해 둔 자리(한 프레임 전 것까지)를 쓴다
            bool cached = Time.frameCount - gp.grabSeenFrame <= 1;
            Vector3 sh = cached ? gp.grabSeenShoulder : gp.lUpperArm.position;
            Transform nb = gp.neck != null ? gp.neck : gp.head;
            Vector3 nk = cached ? gp.grabSeenNeck : nb != null ? nb.position : sh; nk.y = sh.y;
            Vector3 target = Vector3.Lerp(sh, nk, Mathf.Clamp01(S.backStabGrabToNeck)) + Vector3.up * S.backStabGrabUp + gf * S.backStabGrabForward;
            // 2026-12-22 헬멧 없는 경비(반장): 손이 왼뺨 옆에서 돌아 들어가 입 · 턱을 덮는다. 팔이 모자라면 어깨 자리로 물러난다
            bool face = !gp.GrabHelmet && gp.head != null;
            Vector3 shoulderTarget = target;
            if (face)
            {
                Vector3 hd = cached ? gp.grabSeenHead : gp.head.position;
                target = hd + gf * S.backStabFaceForward + Vector3.up * S.backStabFaceUp + Vector3.Cross(gf, Vector3.up) * S.backStabFaceSide;
            }
            // 팔이 닿는 데까지만: 경비가 무너져 멀어지면 상체를 조금 숙여 따라가다 놓는다
            float armLen = (lLowerArm.position - lUpperArm.position).magnitude + (lHand.position - lLowerArm.position).magnitude;
            float far = (target - lUpperArm.position).magnitude;
            float over = Mathf.InverseLerp(armLen * 0.8f, armLen * 1.3f, far);
            if (over > 0.001f && spine != null) Rotate(spine, right, (face ? 32f : 24f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(over * 2f)) * w); // 내려 주듯 상체를 숙여 따라간다
            far = (target - lUpperArm.position).magnitude;
            float faceK = 0f;
            if (face)
            {
                faceK = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(armLen * 1.0f, armLen * 1.2f, far)); // 모델 치수 계산: 중심 거리 0.63m · 숙임 다 들어가면 팔 길이의 0.92~0.98배(닿음), 0.80m면 1.23배(어깨 자리로 물러남)
                target = Vector3.Lerp(shoulderTarget, target, faceK);
                far = (target - lUpperArm.position).magnitude;
            }
            // 2026-12-22 5차: 닿지 않으면 가중치를 빼지 않고(빼면 클립의 치켜든 팔이 드러났다) 경비 등 위쪽(가슴 뼈 뒤 겉)으로 미끄러져 내려오고, 그래도 멀면 팔 길이 안에서 그쪽으로 뻗는다
            StabGrabSpot = faceK > 0.5f ? 1 : 0;
            if (far > armLen * 0.97f)
            {
                Transform gc = gp.chest != null ? gp.chest : gp.spine;
                Vector3 back = (cached ? gp.grabSeenChest : gc != null ? gc.position : sh) - gf * 0.13f + Vector3.up * 0.05f;
                float slide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(armLen * 0.97f, armLen * 1.12f, far));
                target = Vector3.Lerp(target, back, slide);
                if (slide > 0.5f) StabGrabSpot = 2;
                far = (target - lUpperArm.position).magnitude;
                if (far > armLen * 0.97f) { target = lUpperArm.position + (target - lUpperArm.position) * (armLen * 0.97f / far); far = armLen * 0.97f; }
            }
            StabGrabTarget = target;
            StabGrabWeight = w;
            // 늦은 재적용(StabArmsLate): 목표를 붙잡은 경비 뼈 기준 차이로 기억한다 — 그 뼈가 이 프레임 뒤 보정으로 움직여도 따라간다
            lateGrabAnchor = StabGrabSpot == 1 ? gp.head : StabGrabSpot == 2 ? (gp.chest != null ? gp.chest : gp.spine) : gp.lUpperArm;
            if (lateGrabAnchor == null) lateGrabAnchor = gp.lUpperArm;
            Vector3 anchorSeen = StabGrabSpot == 1 ? (cached ? gp.grabSeenHead : gp.head.position) : StabGrabSpot == 2 ? (cached ? gp.grabSeenChest : lateGrabAnchor.position) : sh;
            lateGrabOffset = target - anchorSeen;
            if (w < 0.001f) return;
            gp.grabPulled = w;
            if (!grabBonesLooked)
            {
                grabBonesLooked = true;
                if (animator != null && animator.isHuman)
                {
                    lIndex1 = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal); lLittle1 = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
                    if (lMiddle1 == null) lMiddle1 = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                }
            }
            // 팔꿈치는 바깥 · 아래로(어깨 너머로 팔을 건 모양)
            Vector3 pole = lUpperArm.position + (-right * 0.55f + Vector3.down * 0.6f + fwd * 0.2f) * 0.4f;
            Quaternion handBefore = lHand.rotation;
            TwoBoneIKBlend(lUpperArm, lLowerArm, lHand, target, pole, w);
            lHand.rotation = handBefore;
            StabGrabGap = (lHand.position - target).magnitude;
            if (w > 0.5f) { gp.grabHandPos = lHand.position; gp.grabElbowPos = lLowerArm.position; gp.grabHandFrame = Time.frameCount; gp.grabOnFace = faceK > 0.5f; }
            // 손바닥이 어깨를 덮게: 손가락은 경비 앞 · 아래로, 손바닥은 아래 · 뒤(당기는 쪽)로
            if (lMiddle1 != null && lIndex1 != null && lLittle1 != null)
            {
                Vector3 f0 = lMiddle1.position - lHand.position, across = lIndex1.position - lLittle1.position;
                Vector3 n0 = Vector3.Cross(across, f0); // 왼손: 새끼 → 검지 × 손가락 방향 = 손바닥이 보는 쪽
                if (f0.sqrMagnitude > 1e-8f && n0.sqrMagnitude > 1e-10f)
                {
                    Vector3 fd = (gf * 0.72f + Vector3.down * 0.69f).normalized, nd = (-gf * 0.69f + Vector3.down * 0.72f).normalized;
                    if (faceK > 0.001f)
                    {
                        // 입을 덮을 때: 손가락은 경비 오른쪽으로 입을 가로지르고, 손바닥은 얼굴(뒤쪽)을 본다
                        // 손목은 왼턱 모서리 앞, 손가락이 얼굴 앞면을 따라 오른쪽 · 조금 앞으로 감긴다(뒤로 향하면 얼굴을 파고든다)
                        Vector3 gRight = Vector3.Cross(Vector3.up, gf);
                        // 2026-12-22 5차: 69°(0.93/0.36)는 손목 가동 범위를 넘어, 범위 보정이 아래팔을 돌리며 손이 모자 위로 밀렸던 것으로 본다 → 50°
                        fd = Vector3.Slerp(fd, (gRight * 0.77f + gf * 0.64f).normalized, faceK);
                        nd = Vector3.Slerp(nd, (-gf * 0.77f + gRight * 0.64f).normalized, faceK);
                    }
                    Quaternion q = Quaternion.LookRotation(fd, -nd) * Quaternion.Inverse(Quaternion.LookRotation(f0.normalized, -n0.normalized));
                    lHand.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * lHand.rotation;
                }
            }
            else if (lMiddle1 != null)
            {
                Vector3 cur = lMiddle1.position - lHand.position;
                lHand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, (gf * 0.72f + Vector3.down * 0.69f).normalized), w) * lHand.rotation;
            }
            lateGrabFrame = Time.frameCount; lateGrabW = w; lateGrabPoleOff = pole - lUpperArm.position; lateGrabRot = lHand.rotation;
            EnsureStabLate();
        }

        // ---------------- 2026-12-22 6차: 해부학 지킴이 · 범위 보정 뒤에 두 팔을 한 번 더 ----------------
        // 실행 171648 보고서: 앞손 IK 직후 손목↔목표 0cm인데, 자세를 다 넣은 뒤 실제 손목은 목표에서 반장 27cm(찌르는 순간) → 57 → 61cm, 진압 경비 11~14cm,
        // 칼 쥔 손 4~10cm 떨어져 있었다(사진: 주인공 손이 반장 얼굴에 없고 팔이 머리 위). 이 자세 뒤에 도는 근육 범위 보정(ClampMuscles · 실측 범위 보정)과
        // 해부학 지킴이(AnatomyLimiter, 실행 순서 900)가 머리 높이로 든 팔을 되돌린 것이다(그 코드는 다른 작업자 담당이라 건드리지 않는다).
        // → 등 뒤 암살 중에만, 지킴이 뒤(실행 순서 945, 칼날 마무리 StabProps 950 앞)에 같은 목표로 두 팔 IK를 다시 걸고 손 방향을 되돌린다.
        int lateKnifeFrame = -9, lateGrabFrame = -9, lateDrawFrame = -9; float lateDrawW; Vector3 lateDrawTarget, lateDrawPoleOff;
        Vector3 lateKnifeTarget, lateKnifePoleOff, lateGrabOffset, lateGrabPoleOff;
        Quaternion lateKnifeRot, lateGrabRot; float lateGrabW; Transform lateGrabAnchor;
        StabArmsLate stabLate;
        void EnsureStabLate()
        {
            if (stabLate != null) return;
            stabLate = GetComponent<StabArmsLate>();
            if (stabLate == null) stabLate = gameObject.AddComponent<StabArmsLate>();
            stabLate.pose = this;
        }

        [DefaultExecutionOrder(945)]
        public class StabArmsLate : MonoBehaviour
        {
            public CharacterProceduralPose pose;
            void LateUpdate() { if (pose != null) pose.StabArmsLateFix(); }
        }

        // ---------------- 2026-12-22 10차: 입을 덮은 손이 머리를 따라간다 ----------------
        // 실행 192542 · 194706: 입 막는 손목이 「목표와 0cm」인데 입에서는 6 → 20cm로 멀어졌다. 까닭(코드):
        //  ① 앞손 목표는 머리 뼈 「자리」만 따라가고 방향은 세계 위 · 경비 몸 앞으로 고정이라, 고개가 숙고 돌면 입과 어긋난다.
        //  ② 팔이 모자라면 목표를 팔 길이 안으로 자른 뒤 그 자른 자리를 StabGrabTarget에 적는다 → 닿지 않아도 0cm로 나온다(사진: 왼팔이 곧게 다 펴져 있다).
        //  ③ 따라가려고 숙인 상체는 곧바로 LimitTorsoTilt(stabMaxTilt 12°)가 되돌린다.
        // → 모든 보정이 끝난 뒤(실행 순서 945), 머리 뼈의 자리 · 회전에서 입을 구해 손바닥을 얹고, 모자란 만큼만 상체를 튼다(왼 어깨 앞으로) · 숙인다.
        //   그래도 모자라면(경비가 바닥으로 무너짐) 예전 앞손 자리로 부드럽게 넘긴다.
        bool faceLooked; Quaternion faceBindInv = Quaternion.identity;
        /// <summary>얼굴 방향을 무엇으로 정했나(시험 기록용)</summary>
        public string FaceSource { get; private set; } = "없음";
        void LookFace()
        {
            faceLooked = true;
            if (head == null || mover == null) return;
            // 묶음(바인드) 자세의 머리 회전: 그 자세에서 몸 앞이 어디인지는 두 위팔 · 골반 → 머리로 안다. 지금 고개가 어디를 보든 맞다
            if (hips != null && lUpperArm != null && rUpperArm != null)
                foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (r.sharedMesh == null) continue;
                    var bs = r.bones; var bp = r.sharedMesh.bindposes;
                    if (bs == null || bp == null || bs.Length != bp.Length) continue;
                    int iH = System.Array.IndexOf(bs, head), iP = System.Array.IndexOf(bs, hips), iL = System.Array.IndexOf(bs, lUpperArm), iR = System.Array.IndexOf(bs, rUpperArm);
                    if (iH < 0 || iP < 0 || iL < 0 || iR < 0) continue;
                    Matrix4x4 mh = bp[iH].inverse;
                    Vector3 up = (Vector3)mh.GetColumn(3) - (Vector3)bp[iP].inverse.GetColumn(3);
                    Vector3 rt = (Vector3)bp[iR].inverse.GetColumn(3) - (Vector3)bp[iL].inverse.GetColumn(3);
                    if (up.sqrMagnitude < 1e-10f || rt.sqrMagnitude < 1e-10f) continue;
                    Vector3 fw = Vector3.Cross(rt, up);
                    Vector3 hz = mh.GetColumn(2), hy = mh.GetColumn(1);
                    if (fw.sqrMagnitude < 1e-12f || hz.sqrMagnitude < 1e-12f || hy.sqrMagnitude < 1e-12f) continue;
                    faceBindInv = Quaternion.Inverse(Quaternion.LookRotation(hz, hy)) * Quaternion.LookRotation(fw, up);
                    FaceSource = "바인드 자세"; return;
                }
            faceBindInv = Quaternion.Inverse(head.rotation) * Quaternion.LookRotation(mover.forward, Vector3.up);
            FaceSource = "처음 본 순간의 고개(어림)";
        }
        /// <summary>얼굴 방향(z = 얼굴 앞, y = 정수리)과 입 자리(월드). 머리 뼈의 지금 자리 · 회전을 따라간다</summary>
        public bool FaceFrame(out Vector3 lips, out Quaternion rot)
        {
            lips = Vector3.zero; rot = Quaternion.identity;
            if (head == null) return false;
            if (!faceLooked) LookFace();
            var S = CombatSettings.Current;
            rot = head.rotation * faceBindInv;
            lips = head.position + rot * new Vector3(0f, S.backStabLipUp, S.backStabLipFwd);
            return true;
        }
        /// <summary>시험 기록용(10차): 입을 덮은 정도(0~1), 상체를 다 써도 모자란 거리(m), 쓴 틀기 · 숙임(도), 팔 길이로 자르기 전 손목 목표</summary>
        public float StabFaceHold { get; private set; }
        public float StabFaceShort { get; private set; }
        public float StabReachYawUsed { get; private set; }
        public float StabReachLeanUsed { get; private set; }
        public Vector3 StabFaceWrist { get; private set; }
        /// <summary>시험 기록용(11차): 앞손이 닿게 골반을 옮긴 양(월드, m)</summary>
        public Vector3 StabReachHip { get; private set; }
        bool faceThumbLooked; Transform faceThumb1, faceThumb3;
        /// <summary>입을 덮은 손의 엄지를 손가락 쪽으로 눕힌다(실행 211713 사진: 엄지가 위로 뻗어 눈썹 · 눈을 가렸다)</summary>
        void StabFaceThumb(float w)
        {
            if (!faceThumbLooked)
            {
                faceThumbLooked = true;
                if (animator != null && animator.isHuman) { faceThumb1 = animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal); faceThumb3 = animator.GetBoneTransform(HumanBodyBones.LeftThumbDistal); }
            }
            if (w < 0.001f || faceThumb1 == null || faceThumb3 == null || lMiddle1 == null) return;
            Vector3 cur = faceThumb3.position - faceThumb1.position, to = lMiddle1.position - lHand.position;
            if (cur.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) return;
            Vector3 want = Vector3.RotateTowards(cur.normalized, to.normalized, CombatSettings.Current.backStabThumbFold * Mathf.Deg2Rad * w, 0f);
            faceThumb1.rotation = Quaternion.FromToRotation(cur, want) * faceThumb1.rotation;
        }

        /// <summary>입 위에 손바닥을 얹을 손목 자리 · 손 방향을 구하고, 모자란 만큼 상체를 튼다 · 숙인다</summary>
        void StabFaceReach(out Vector3 wrist, out Quaternion rot)
        {
            wrist = Vector3.zero; rot = Quaternion.identity;
            StabFaceHold = StabFaceShort = StabReachYawUsed = StabReachLeanUsed = 0f; StabReachHip = Vector3.zero;
            var gp = stabGrab;
            if (gp == null || gp.GrabHelmet || spine == null || mover == null || lMiddle1 == null || lIndex1 == null || lLittle1 == null) return;
            if (!gp.FaceFrame(out Vector3 lips, out Quaternion face)) return;
            var S = CombatSettings.Current;
            // 손가락은 입에서 경비 오른뺨 쪽으로 가로지르며 조금 앞(5차의 손 모양 그대로, 다만 얼굴 기준), 손바닥은 얼굴을 본다
            Vector3 fd = face * new Vector3(0.85f, 0f, 0.53f).normalized, nd = face * new Vector3(0.53f, 0f, -0.85f).normalized;
            Vector3 f0 = lMiddle1.position - lHand.position, n0 = Vector3.Cross(lIndex1.position - lLittle1.position, f0);
            if (f0.sqrMagnitude < 1e-8f || n0.sqrMagnitude < 1e-10f) return;
            rot = Quaternion.LookRotation(fd, -nd) * Quaternion.Inverse(Quaternion.LookRotation(f0.normalized, -n0.normalized)) * lHand.rotation;
            Vector3 palm = lips + face * new Vector3(-S.backStabPalmLeft, -S.backStabPalmDown, S.backStabPalmOff);
            wrist = palm - fd * (f0.magnitude * 0.5f);
            StabFaceWrist = wrist;
            float reach = ((lLowerArm.position - lUpperArm.position).magnitude + (lHand.position - lLowerArm.position).magnitude) * 0.97f;
            Quaternion sp0 = spine.localRotation; bool two = chest != null && chest != spine; Quaternion ch0 = two ? chest.localRotation : Quaternion.identity;
            Vector3 rt = mover.right, tgt = wrist;
            // 11차(실행 211713): 모자란 거리를 숙임(42~44°)으로 채우니 주인공 머리가 경비 어깨뼈 높이까지 내려갔고, 목표가 어깨보다 44cm 위라 숙일수록 어깨가 낮아져 오히려 8cm 모자랐다.
            // → 골반을 경비 쪽(앞) · 손이 갈 높이 쪽(위아래)으로 붙인다. 발은 제자리(무릎이 펴지고 굽는다)
            Vector3 hf = mover.forward; hf.y = 0f; hf.Normalize();
            Vector3 lack = tgt - lUpperArm.position;
            Vector3 hipOff = HasLegs ? hf * S.backStabReachHipFwd + Vector3.up * (Mathf.Clamp(lack.y / Mathf.Max(0.05f, Mathf.Abs(Vector3.Dot(lack, hf))), -1f, 1f) * S.backStabReachHipUp) : Vector3.zero;
            float Turn(float s)
            {
                spine.localRotation = sp0; if (two) chest.localRotation = ch0;
                float y = S.backStabReachYaw * Mathf.Min(1f, s * 1.5f), p = S.backStabReachLean * s;
                Rotate(spine, Vector3.up, two ? y * 0.5f : y); Rotate(spine, rt, two ? p * 0.6f : p);
                if (two) { Rotate(chest, Vector3.up, y * 0.5f); Rotate(chest, rt, p * 0.4f); }
                return (tgt - lUpperArm.position - hipOff * Mathf.Min(1f, s * 1.5f)).magnitude - reach;
            }
            float s1 = 0f;
            if (Turn(0f) > 0f)
            {
                float over = Turn(1f);
                if (over > 0f) { s1 = 1f; StabFaceShort = over; }
                else { float lo = 0f, hi = 1f; for (int i = 0; i < 9; i++) { float m = (lo + hi) * 0.5f; if (Turn(m) > 0f) lo = m; else hi = m; } s1 = hi; }
            }
            StabFaceHold = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.18f, StabFaceShort));
            float use = s1 * StabFaceHold * lateGrabW;
            Turn(use);
            StabReachHip = hipOff * Mathf.Min(1f, use * 1.5f);
            if (StabReachHip.sqrMagnitude > 1e-8f) // 다리가 모자라면 그만큼만 발을 당긴다(이미 뻗어 있던 몫은 빼서 튀지 않게)
                LowerHipsKeepFeet(StabReachHip, FootPull(lUpperLeg, lLowerLeg, lFoot, StabReachHip) - FootPull(lUpperLeg, lLowerLeg, lFoot, Vector3.zero),
                                                FootPull(rUpperLeg, rLowerLeg, rFoot, StabReachHip) - FootPull(rUpperLeg, rLowerLeg, rFoot, Vector3.zero));
            StabReachYawUsed = S.backStabReachYaw * Mathf.Min(1f, use * 1.5f); StabReachLeanUsed = S.backStabReachLean * use;
            Transform hb = neck != null ? neck : head; // 고개는 경비를 계속 보게 절반쯤 되돌린다
            if (hb != null && use > 1e-3f) { Rotate(hb, Vector3.up, -StabReachYawUsed * 0.6f); Rotate(hb, rt, -StabReachLeanUsed * 0.45f); }
        }

        void StabArmsLateFix()
        {
            int fc = Time.frameCount;
            if (!stabAimOn) return;
            Vector3 faceWrist = Vector3.zero; Quaternion faceRot = Quaternion.identity;
            StabFaceHold = 0f;
            if (lateGrabFrame == fc && lateGrabW > 0.001f && lUpperArm != null && lLowerArm != null && lHand != null) StabFaceReach(out faceWrist, out faceRot); // 상체가 먼저(두 팔 IK는 그 뒤에 다시 건다)
            if (lateDrawFrame == fc && lateKnifeFrame != fc && rUpperArm != null && rLowerArm != null && rHand != null)
            {
                Quaternion hr = rHand.rotation;
                TwoBoneIKBlend(rUpperArm, rLowerArm, rHand, lateDrawTarget, rUpperArm.position + lateDrawPoleOff, lateDrawW);
                rHand.rotation = hr;
            }
            if (lateKnifeFrame == fc && rUpperArm != null && rLowerArm != null && rHand != null)
            {
                TwoBoneIK(rUpperArm, rLowerArm, rHand, lateKnifeTarget, rUpperArm.position + lateKnifePoleOff, 1f);
                rHand.rotation = lateKnifeRot;
            }
            if (lateGrabFrame == fc && lateGrabW > 0.001f && lateGrabAnchor != null && lUpperArm != null && lLowerArm != null && lHand != null)
            {
                Vector3 t = Vector3.Lerp(lateGrabAnchor.position + lateGrabOffset, faceWrist, StabFaceHold);
                float armLen = (lLowerArm.position - lUpperArm.position).magnitude + (lHand.position - lLowerArm.position).magnitude;
                float far = (t - lUpperArm.position).magnitude;
                if (far > armLen * 0.97f) t = lUpperArm.position + (t - lUpperArm.position) * (armLen * 0.97f / far);
                TwoBoneIKBlend(lUpperArm, lLowerArm, lHand, t, lUpperArm.position + lateGrabPoleOff, lateGrabW);
                lHand.rotation = Quaternion.Slerp(lHand.rotation, Quaternion.Slerp(lateGrabRot, faceRot, StabFaceHold), lateGrabW);
                StabFaceThumb(StabFaceHold * lateGrabW);
                if (StabFaceHold > 0.5f) StabGrabSpot = 1;
                StabGrabTarget = t;
                if (stabGrab != null && lateGrabW > 0.5f) { stabGrab.grabHandPos = lHand.position; stabGrab.grabElbowPos = lLowerArm.position; stabGrab.grabHandFrame = fc; } // 경비 손이 실제 손 자리로 오게
                // 2026-12-26 Fable 5차 6번: 얼굴이 경비 등판에 묻히지 않게 고개를 칼 든 쪽(오른쪽)으로 기울이고 조금 젖힌다(팔 IK 뒤라 팔에는 영향 없음)
                Transform hb = neck != null ? neck : head;
                if (stabGrab != null && hb != null && mover != null)
                {
                    var S = CombatSettings.Current;
                    Rotate(hb, mover.forward, -S.backStabHeroHeadRoll * lateGrabW);
                    Rotate(hb, mover.right, -S.backStabHeroHeadBack * lateGrabW);
                }
            }
        }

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
            ApplyStabGrab(fwd, right); // 2026-12-22: 등 뒤 암살 앞손(칼이 나오기 전부터 뻗는다)
            if (fistProps == null || !fistProps.Shown) return;
            // 찌르는 순간 직전에 들어가 찌른 채 누르는 동안 유지, 칼을 빼기 전에 빠진다(10차 클립: 18프레임 찌름, 30까지 멈춤, 30~35 비틀어 뺌 — a+0.4~0.65초 = 30~37프레임에 빠짐)
            float a = Mathf.Max(0.1f, stabAimImpact);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a + 0.4f, a + 0.65f, stabAimT));
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * 0.45f, a, stabAimT)) * fade;
            // 칼날 방향은 높이보다 먼저 든다(2026-12-14 사진 검수 2차: 준비 동작 F853~F913에 칼끝이 바닥을 보며 0.54m까지 처졌다)
            float lead = Mathf.Clamp(S.stabBladeLead01, 0f, 0.4f);
            float wDir = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * lead, a * 0.45f, stabAimT)) * fade;
            float wPull = StabPullWeight(a) * Mathf.Max(0f, S.backStabArmPull);
            if (w < 0.001f && wDir < 0.001f && wPull < 0.001f) return;
            if (w > 0.001f) LimitTorsoTilt(S.stabMaxTilt, w); // 클립은 찌를 때 약 17° 숙여 머리가 경비 등에 닿았다 → 덜 숙이게
            fistProps.ResetBladeAim(); // 지난 프레임에 소품을 돌려 둔 것을 풀고 손 기준으로 잰다
            if (!fistProps.KnifePose(out Vector3 tip, out Vector3 blade, out Vector3 grip)) return;
            Quaternion handRot = rHand.rotation;
            Vector3 wrist = rHand.position, tipOff = tip - wrist, gripOff = grip - wrist;
            // 칼날 방향(2026-12-14 사진 검수 2차, 찌르는 순간 44~48°): 목표 = 주인공 앞 방향 수평, 경비 몸통 중심 쪽으로는 stabBladeInwardMax까지만 꺾는다
            // (예전 목표 「손목 → 몸통 중심」은 손이 몸 옆에 있을 때 앞 방향에서 30° 넘게 벗어났다. 칼끝의 좌우 자리는 PlayerTools가 주인공 자리로 맞춘다).
            // 손목이 stabBladeAlignMax까지 돌고, 남은 각은 칼 소품이 손아귀에서 stabBladeGripMax까지 돈다(StabProps.LateUpdate — 손목 가동 범위 보정 뒤에 실제 남은 각으로).
            Vector3 f0 = fwd; f0.y = 0f;
            // 7차: 등 뒤 암살은 손목이 갈 자리(골반 앞 · 경비 옆구리 바깥)에서 경비 몸통 중심 쪽으로 칼날을 겨눈다
            float upK = stabGrab != null ? StabPullWeight(a) : 0f;
            Vector3 fB = f0.sqrMagnitude > 1e-6f ? f0.normalized : Vector3.forward, rB = Vector3.Cross(Vector3.up, fB);
            Vector3 rootB = mover != null ? mover.position : transform.position;
            Vector3 wristWant = rootB + fB * S.backStabWristFwd + rB * S.backStabWristSide;
            Vector3 want = stabAimPoint - Vector3.Lerp(wrist, wristWant, upK); want.y = 0f;
            if (f0.sqrMagnitude < 1e-6f) f0 = want;
            if (want.sqrMagnitude < 1e-4f) want = f0;
            float wristMax = Mathf.Max(0f, S.stabBladeAlignMax), gripMax = Mathf.Max(0f, S.stabBladeGripMax);
            if (wDir > 0.001f && wristMax + gripMax > 0f && f0.sqrMagnitude > 1e-6f)
            {
                want = Vector3.RotateTowards(f0.normalized, want.normalized, Mathf.Lerp(Mathf.Max(0f, S.stabBladeInwardMax), Mathf.Max(0f, S.backStabBladeInward), upK) * Mathf.Deg2Rad, 0f);
                // 2026-12-22 6차: 등 뒤 암살은 칼날을 위로 backStabBladeUp° 세워 옆구리를 아래에서 올려 찌른다
                if (upK > 0.001f && S.backStabBladeUp > 0.01f) want = Quaternion.AngleAxis(-S.backStabBladeUp * upK, Vector3.Cross(Vector3.up, want).normalized) * want;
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
            StabKnifeIKWeight = 0f;
            if (wPull > 1e-4f)
            {
                // 2026-12-22 등 뒤 암살: 칼 쥔 손을 몸 쪽으로 접어 둔다. 주인공 자리는 PlayerTools가 실제 칼끝으로 맞춘다
                // 2026-12-22 5차(실행 163934 사진 「칼 든 오른팔이 어깨 높이에서 몸 뒤로 수평으로 뻗음」): 예전 목표 = 클립 손목 − 뒤로 backStabArmPull(0.38m)은
                // 어깨 바로 앞(시험 로그 칼끝 거리 0.29~0.33m)이라 어깨↔손목이 짧았고, 이때 위팔은 거의 극 벡터(뒤 0.7 · 아래 0.45) 쪽을 그대로 가리켜 수평으로 뒤로 튀었다.
                // → 칼끝 자리(발밑에서 앞 backStabTipReach · 오른쪽 backStabTipSide, 높이 = 겨냥 높이)에서 손목을 거꾸로 구하고, 팔꿈치는 어깨 아래 · 조금 뒤 · 바깥(옆구리 옆)으로.
                //   암살 클립 중엔 위팔 비틀림 실측 범위 보정이 빠져 있다(CharacterProceduralPose.StabArmFree, 손 작업자 hand_3)
                Vector3 fN = f0.sqrMagnitude > 1e-6f ? f0 : fwd; fN.y = 0f; fN.Normalize();
                Vector3 rN = Vector3.Cross(Vector3.up, fN);
                float k = Mathf.Clamp01(wPull / Mathf.Max(0.01f, S.backStabArmPull));
                Vector3 root = mover != null ? mover.position : transform.position;
                // 7차: 손목 자리를 직접 정한다(골반 앞 backStabWristFwd · 오른쪽 backStabWristSide, 높이 = 칼끝이 겨냥 높이에 오게). 칼끝은 경비 옆구리 안으로 들어간다
                Vector3 wW = root + fN * S.backStabWristFwd + rN * S.backStabWristSide; wW.y = stabAimPoint.y - tipOff.y;
                Vector3 handT = Vector3.Lerp(wrist + Vector3.up * dy, wW, k);
                Vector3 elbowDir = Vector3.down * S.backStabElbowDown - fN * S.backStabElbowBack + rN * S.backStabElbowOut;
                Vector3 pole = Vector3.Lerp(rLowerArm.position, rUpperArm.position + elbowDir.normalized * 0.4f, k);
                // 2026-12-22 4차 시험: 팔꿈치를 아래 · 안쪽(뒤 0.55, 옆 0.05, 아래 0.85)으로 내렸더니 칼끝이 옆으로 14cm · 앞으로 13cm 밀려(찌르기 맞춤 로그: 칼끝 거리 0.33→0.46m, 옆 −0.18→−0.32m)
                // 두 사람 사이가 0.63→0.80m로 다시 벌어졌다 — 이 자세 뒤에 도는 근육 범위 제한(ClampMuscles, 위팔 비틀림)이 팔을 되돌린 것으로 보인다. 그래서 극 벡터는 3차 값 그대로 둔다
                {
                    // 8차: 팔꿈치 자리를 직접 정한다 — 위팔을 거의 아래로(앞 backStabUpperArmFwd° · 바깥 backStabUpperArmOut°) 늘어뜨리고, 손목은 예전 손목 쪽으로 아래팔 길이만큼 나간 자리로 옮긴다.
                    // 10차: 늦은 단계(StabArmsLateFix)는 이 손목 자리(월드)와 어깨 기준 극을 그대로 쓴다 → 반장에서 상체가 돌아도 칼끝 자리는 안 바뀌고, 팔꿈치 각만 어깨가 옮겨진 만큼(2cm에 약 3~4°) 달라진다
                    Vector3 s0 = rUpperArm.position;
                    float la = (rLowerArm.position - s0).magnitude, lb = (rHand.position - rLowerArm.position).magnitude;
                    // 10차: 감았다가 내지르기(cock 0 → 1 → 0, 찌르는 순간 0). 위팔이 뒤로 기울고 손목 자리가 뒤로 물러났다가 마지막 몫에 앞으로
                    Vector4 ca = S.backStabCockAt01;
                    float cock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * ca.x, a * ca.y, stabAimT)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a * ca.z, a * ca.w, stabAimT)));
                    float uaFwd = Mathf.Lerp(S.backStabUpperArmFwd, -S.backStabCockArmBack, cock);
                    Vector3 wWc = wW - fN * (S.backStabCockBack * cock);
                    Vector3 uaDir = (Vector3.down + fN * Mathf.Tan(uaFwd * Mathf.Deg2Rad) + rN * Mathf.Tan(S.backStabUpperArmOut * Mathf.Deg2Rad)).normalized;
                    Vector3 elbowAt = s0 + uaDir * la;
                    Vector3 toW = wWc - elbowAt;
                    Vector3 wFix = elbowAt + (toW.sqrMagnitude > 1e-6f ? toW.normalized : fN) * (lb * 0.995f);
                    handT = Vector3.Lerp(wrist + Vector3.up * dy, wFix, k);
                    pole = Vector3.Lerp(rLowerArm.position, elbowAt, k);
                }
                TwoBoneIK(rUpperArm, rLowerArm, rHand, handT, pole, 1f);
                StabKnifeHandTarget = handT; StabKnifeIKWeight = k;
                lateKnifeFrame = Time.frameCount; lateKnifeTarget = handT; lateKnifePoleOff = pole - rUpperArm.position; lateKnifeRot = handRot;
                EnsureStabLate();
            }
            else if (Mathf.Abs(dy) > 1e-4f) TwoBoneIK(rUpperArm, rLowerArm, rHand, wrist + Vector3.up * dy, rLowerArm.position, 1f);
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
            if (player != null) playerLeanUntil = Time.time + 0.9f; // 맞은 뒤 한동안 뒤로 꺾이는 각을 묶는다(LimitPlayerHitLean)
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
        public void Wound(Vector3 worldPoint, Vector3 stabDir, bool slash = false, bool backStab = false)
        {
            woundBone = chest != null ? chest : spine;
            woundBackStab = false;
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
            woundRealLocal = woundBone.InverseTransformPoint(worldPoint);
            woundRight = Vector3.Dot(worldPoint - woundBone.position, mover.right) >= 0f;
            // 2026-12-22 등 뒤 암살: 칼이 들어간 순간 실제 시간으로 바로 반응한다(정지 · 느린 화면 속에서도 굳어 있지 않게)
            if (backStab && !slash)
            {
                woundBackStab = true; woundRealAt = Time.unscaledTime; woundGameAt = Time.time;
                if (fromBehind) woundFold = -Mathf.Abs(CombatSettings.Current.backStabWoundArch);
            }
        }

        bool woundBackStab; float woundRealAt, woundGameAt;
        Vector3 woundRealLocal; bool woundRight; // 실제 상처 자리(상처 뼈 기준) · 몸 오른쪽인가
        /// <summary>찔린 순간 굳어 등이 휜 정도(0~1, 실제 시간): 0.08초 안에 다 휘고 backStabArchHold 뒤 0.35초에 걸쳐 풀린다</summary>
        float BackStabArch01
        {
            get
            {
                if (!woundBackStab) return 0f;
                float tr = BackStabReal, hold = Mathf.Max(0.05f, CombatSettings.Current.backStabArchHold);
                return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tr / 0.08f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hold, hold + 0.35f, tr)));
            }
        }

        /// <summary>
        /// 2026-12-22 3차 과제 「찔리는 순간에도 꼿꼿이 서서 팔을 늘어뜨린다」: 등 뒤에서 찔린 경비의 반응(실제 시간 — 정지 · 느린 화면 속에서도 보인다).
        /// ① 굳으며 등이 휜다(가슴이 앞으로 밀리고 고개가 젖혀짐) ② 곧 앞으로 꺾인다(무너짐이 이어받는다)
        /// ③ 상처 쪽 손은 옆구리 뒤 상처로, 반대 손은 나를 잡은 손으로 간다(잡은 손이 없으면 상처 높이의 몸 앞)
        /// </summary>
        /// <summary>등 뒤에서 찔린 경비: 상처 쪽 손목 ↔ 상처(옆구리 뒤) 목표 거리(m, 반응 IK 직후, −1 = 아직) — 시험 기록용</summary>
        public float BackStabWoundHandGap { get; private set; } = -1f;
        void BackStabReact(float w, Vector3 side, Vector3 front)
        {
            var S = CombatSettings.Current;
            float tr = BackStabReal, hold = Mathf.Max(0.05f, S.backStabArchHold);
            float arch = BackStabArch01;
            float fold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hold, hold + 0.5f, tr));
            float deg = (woundFold * arch + S.backStabFoldAfter * fold) * w; // woundFold는 음수(뒤로 젖힘)
            bool twoSpine = chest != null && chest != spine;
            if (spine != null) Rotate(spine, side, deg * (twoSpine ? 0.45f : 1f));
            if (twoSpine) Rotate(chest, side, deg * 0.55f);
            if (head != null) Rotate(head, side, (woundFold * S.backStabHeadArch * arch + 18f * fold) * w); // 조금 젖혀졌다가 떨군다(5차: 0.5 · 10° → 반장이 고개만 젖혀 하늘을 봤다)
            Vector3 f = mover.forward;
            Vector3 s = side * (woundRight ? 1f : -1f);
            Transform wU = woundRight ? rUpperArm : lUpperArm, wL = woundRight ? rLowerArm : lLowerArm, wH = woundRight ? rHand : lHand;
            Transform oU = woundRight ? lUpperArm : rUpperArm, oL = woundRight ? lLowerArm : rLowerArm, oH = woundRight ? lHand : rHand;
            // 상처 쪽 손: 손은 등 한가운데까지 닿지 않는다 → 상처 높이의 옆구리 뒤쪽(몸 겉에서 벗어나지 않게 가슴 중심에서 옆으로 19cm 넘게)
            if (wU != null && wL != null && wH != null)
            {
                Vector3 t1 = woundBone.TransformPoint(woundRealLocal) + s * 0.07f + f * 0.07f;
                float lat = Vector3.Dot(t1 - woundBone.position, s);
                if (lat < 0.19f) t1 += s * (0.19f - lat);
                Vector3 pole1 = wL.position + (-f * 0.6f + s * 0.6f + Vector3.down * 0.2f) * 0.4f; // 팔꿈치는 뒤 · 바깥
                TwoBoneIKBlend(wU, wL, wH, t1, pole1, w * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.42f, tr)));
                BackStabWoundHandGap = (wH.position - t1).magnitude;
            }
            // 반대 손: 나를 잡은 손 위로(입 · 어깨), 잡은 손이 없으면 상처 높이의 몸 앞
            if (oU != null && oL != null && oH != null)
            {
                bool held = Time.frameCount - grabHandFrame <= 2;
                Vector3 t2 = front;
                if (held)
                {
                    // 7차(실행 173313 사진: 경비 두 팔이 머리 뒤로 올라가 항복 자세처럼 보임): 예전엔 내 손(어깨 위 · 뒤, 입)을 바로 쫓아 팔이 머리 뒤로 갔다
                    // → 나를 막은 팔뚝(손목에서 팔꿈치 쪽)을 잡아 끌어내린다. 높이는 가슴 ~ 턱, 가슴 중심보다 앞
                    Vector3 onArm = Vector3.Lerp(grabHandPos, grabElbowPos, Mathf.Clamp01(S.backStabGuardGrabAlongArm));
                    float lo = woundBone.position.y, hi = head != null ? head.position.y - 0.12f : lo + 0.3f;
                    onArm.y = Mathf.Clamp(onArm.y, lo, Mathf.Max(lo, hi));
                    float ahead = Vector3.Dot(onArm - woundBone.position, f);
                    if (ahead < S.backStabGuardGrabFront) onArm += f * (S.backStabGuardGrabFront - ahead);
                    t2 = onArm;
                }
                Vector3 pole2 = oL.position + (Vector3.down * 0.8f - s * 0.3f + f * 0.25f) * 0.4f; // 팔꿈치는 아래 · 바깥 · 조금 앞
                TwoBoneIKBlend(oU, oL, oH, t2, pole2, w * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.3f, tr)));
            }
        }

        // 찔린 경비 손가락: 대기 동작의 굽은 손가락(갈퀴 모양)을 힘 빠진 손으로
        // 2026-12-22 5차(실행 163934 반장 사진: 두 손이 여전히 갈퀴): 아바타 기준 자세(humanDescription.skeleton) 쪽으로 섞는 방식은 반장 모델에 안 먹었다
        // → 마디마다 「부모 마디 방향 ↔ 지금 방향」 사이 굽힘을 backStabFingerKeepBend만 남기고 편다(굽는 면은 그대로라 손가락이 조금 굽은 채 남는다).
        //   손가락 첫 마디의 부모 방향은 손목 → 그 마디(손바닥 뼈 방향). 엄지는 첫 마디를 두고 둘째 · 끝 마디만 반쯤 편다
        Transform[] relaxBones, relaxFrom, relaxTo; bool[] relaxThumb; bool relaxLooked; float relaxNow;
        void RelaxFingers(float dt, bool on)
        {
            relaxNow = Mathf.MoveTowards(relaxNow, on ? 1f : 0f, Mathf.Max(dt, Time.unscaledDeltaTime) * 4f);
            if (relaxNow < 0.001f) return;
            if (!relaxLooked)
            {
                relaxLooked = true;
                if (animator != null && animator.isHuman)
                {
                    var bl = new System.Collections.Generic.List<Transform>(); var fl = new System.Collections.Generic.List<Transform>();
                    var tl = new System.Collections.Generic.List<Transform>(); var th = new System.Collections.Generic.List<bool>();
                    for (int hs = 0; hs < 2; hs++)
                    {
                        int first = hs == 0 ? (int)HumanBodyBones.LeftThumbProximal : (int)HumanBodyBones.RightThumbProximal;
                        Transform hand = animator.GetBoneTransform(hs == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                        if (hand == null) continue;
                        for (int finger = 0; finger < 5; finger++)
                        {
                            Transform prev = hand;
                            for (int seg = 0; seg < 3; seg++)
                            {
                                Transform t = animator.GetBoneTransform((HumanBodyBones)(first + finger * 3 + seg));
                                if (t == null) break;
                                Transform next = seg < 2 ? animator.GetBoneTransform((HumanBodyBones)(first + finger * 3 + seg + 1)) : null;
                                if (next == null && t.childCount > 0) next = t.GetChild(0); // 끝 마디: 손끝 뼈
                                bool thumb = finger == 0;
                                if (next != null && !(thumb && seg == 0))
                                {
                                    float len = (next.position - t.position).magnitude;
                                    if (len > 0.003f && len < 0.08f) { bl.Add(t); fl.Add(prev); tl.Add(next); th.Add(thumb); }
                                }
                                prev = t;
                            }
                        }
                    }
                    if (bl.Count > 0) { relaxBones = bl.ToArray(); relaxFrom = fl.ToArray(); relaxTo = tl.ToArray(); relaxThumb = th.ToArray(); }
                }
            }
            if (relaxBones == null) return;
            float keep = Mathf.Lerp(1f, Mathf.Clamp01(CombatSettings.Current.backStabFingerKeepBend), relaxNow);
            float keepThumb = Mathf.Lerp(1f, keep, 0.5f);
            for (int i = 0; i < relaxBones.Length; i++)
            {
                Transform t = relaxBones[i];
                if (t == null || relaxFrom[i] == null || relaxTo[i] == null) continue;
                Vector3 pdir = t.position - relaxFrom[i].position, cur = relaxTo[i].position - t.position;
                if (pdir.sqrMagnitude < 1e-8f || cur.sqrMagnitude < 1e-8f) continue;
                Vector3 want = Vector3.Slerp(pdir.normalized, cur.normalized, relaxThumb[i] ? keepThumb : keep);
                t.rotation = Quaternion.FromToRotation(cur, want) * t.rotation; // 앞 마디부터 차례로(뒷 마디는 바뀐 자리에서 다시 잰다)
            }
        }
        /// <summary>등 뒤 암살로 찔린 뒤 실제 시간(초). 아니면 −1</summary>
        float BackStabReal => woundBackStab ? Time.unscaledTime - woundRealAt : -1f;
        /// <summary>정지 · 느린 화면으로 잃은 시간 가운데 무너짐에 돌려주는 몫(초): 「지금 시각」만으로 정해진다(쌓지 않음)</summary>
        float BackStabCatchUp()
        {
            if (!woundBackStab) return 0f;
            var S = CombatSettings.Current;
            float lost = (Time.unscaledTime - woundRealAt) - (Time.time - woundGameAt);
            return Mathf.Clamp(lost * S.backStabCatchUp, 0f, Mathf.Max(0f, S.backStabCatchUpMax));
        }
        /// <summary>경비가 찔린 순간 움찔한 정도(0~1, 실제 시간) — 시험 기록용</summary>
        public float BackStabFlinch => woundBackStab ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(BackStabReal / Mathf.Max(0.02f, CombatSettings.Current.backStabFlinchTime))) : 0f;

        /// <summary>앞손에 잡혀 당겨짐(등 뒤 암살, 칼이 들어가기 전): 상체 · 고개가 뒤로 조금 젖혀진다. 주인공 자세가 알려 주지 않으면 곧 풀린다</summary>
        void ApplyGrabPull(float dt)
        {
            if (grabPulled < 0.001f) { grabPulled = 0f; grabPullSeen = 0f; return; }
            float w = grabPulled;
            grabPullSeen = w;
            grabPulled = Mathf.MoveTowards(grabPulled, 0f, Mathf.Max(dt, Time.unscaledDeltaTime) * 6f);
            if (guard == null || mover == null || spine == null || woundT >= 0f || woundBackStab) return; // 찔린 뒤로는 상처 반응이 맡는다(5차: 앞손을 끝까지 붙들므로 반응이 끝난 뒤에도 다시 젖히지 않게)
            float deg = -Mathf.Abs(CombatSettings.Current.backStabPullArch) * w * (grabOnFace ? 1.4f : 1f);
            Rotate(spine, mover.right, deg * 0.6f);
            if (chest != null && chest != spine) Rotate(chest, mover.right, deg * 0.4f);
            if (head != null) Rotate(head, mover.right, deg * (grabOnFace ? CombatSettings.Current.backStabFaceHeadTilt : 0.7f)); // 입 · 턱을 잡혀 당겨지면 고개가 젖혀진다(5차: 1.7배는 하늘을 봤다)
        }

        void ApplyWoundClutch(float dt)
        {
            ApplyGrabPull(dt);
            LimitHitLean(dt); // 경비 마무리 자세에서(범위 보정 뒤) 상체 기울기 상한 — 움켜쥐며 접는 것은 그 뒤에 더한다
            BlendFromCrumple(dt);
            bool crumple = ApplyCrumple();
            if (!crumple) RestDownLegs();
            ClutchWound(dt, crumple);
            if (guard != null) RelaxFingers(dt, grabPullSeen > 0.01f || (woundBackStab && (woundT >= 0f || crumple)));
            if (crumple) CrumpleFinish();
            SettleBodyOnFloor(crumple);
            if (guard != null && lUpperArm != null)
            {
                Transform nb = neck != null ? neck : head;
                grabSeenShoulder = lUpperArm.position; grabSeenNeck = nb != null ? nb.position : lUpperArm.position; grabSeenFrame = Time.frameCount;
                grabSeenHead = head != null ? head.position : grabSeenNeck;
                Transform cb = chest != null ? chest : spine;
                grabSeenChest = cb != null ? cb.position : grabSeenNeck;
            }
        }

        // ---------------- 2026-12-22 칼에 찔린 경비: 무릎부터 꺾여 옆으로 무너진다 ----------------
        // 평가: 「찔린 뒤 한참 꼿꼿이 서 있다가 다리를 하늘로 든 채 넘어진다」 — 쓰러짐 클립(HitFall)은 주먹에 맞아 뒤로 날아가 대자로 눕는 동작이고,
        // 게임에서는 마지막 자세의 다리가 바닥에서 떠 있었다. 칼에 찔린 몸에는 맞지 않는다.
        // → GuardAI.Crumple이 켜진 경비(지상 등 뒤 암살 · 전투 마무리 찌르기)는 클립을 틀지 않고(서 있는 자세 그대로) 여기서 몸 전체를 움직인다:
        //   ① 무릎 꺾임(CrumpleKneel초): 발은 제자리에 둔 채 골반이 다리 길이의 절반쯤 내려앉고(다리 IK로 무릎이 접힘) 상체가 앞으로 접힌다.
        //   ② 옆으로 무너짐(CrumpleTipStart부터 CrumpleTip초): 넘어지는 쪽 발 바닥을 축으로 몸 전체가 옆으로 90° 넘어간다 — 주인공 반대쪽(벽이 있으면 그 반대).
        //      넘어가는 동안 몸에서 가장 낮은 곳(발 · 무릎 · 엉덩이 · 어깨 · 머리)이 늘 바닥에 닿게 높이를 맞춘다.
        //   ③ 눕고 나서: 아래 다리 · 위 다리(조금 앞으로)를 바닥에 놓고, 두 팔은 몸 앞 바닥에 놓는다. 머리도 바닥 쪽으로 떨군다. 다 누우면 애니메이터를 멈춰 숨 쉬는 대기 동작이 보이지 않게 한다.
        //   모두 「지금 시각」만으로 정해지는 자세라(쌓지 않음) 화면 밖에 있다가 들어와도 같은 자세다.
        //   끌기 시작(BeingDragged)하면 그 프레임 자세를 기억해 두고 누운 클립 자세(HitFall 끝)로 0.35초에 걸쳐 넘긴다 — 끌기 자세는 누운 클립 기준으로 맞춰져 있다.
        const float CrumpleKneel = 0.55f, CrumpleTipStart = 0.42f, /* 2026-12-25 Fable 2차 7번 「무릎부터 무너짐」: 0.28 → 0.42(무릎이 다 꺾인 뒤에 넘어진다) */ CrumpleTip = 0.62f, CrumpleAnkle = 0.09f;
        static readonly int HHitFall = Animator.StringToHash("HitFall");
        int crumpleSide; float crumpleFloor, crumpleTip01, crumpleT;
        Transform[] snapBones; Quaternion[] snapRot; Vector3 snapHipsPos; float snapT = -1f;

        /// <summary>넘어질 쪽(+1 = 경비의 오른쪽): 주인공 반대쪽, 주인공이 바로 뒤면 칼 든 손 반대쪽(왼쪽). 그쪽이 벽 · 상자로 막혀 있고 반대쪽이 비었으면 반대쪽</summary>
        int PickCrumpleSide(Vector3 right)
        {
            int side = -1;
            var pc = PlayerCombat.Instance;
            if (pc != null)
            {
                float lat = Vector3.Dot(pc.transform.position - mover.position, right);
                if (lat > 0.15f) side = -1; else if (lat < -0.15f) side = 1;
            }
            if (!CrumpleFree(right * side) && CrumpleFree(-right * side)) side = -side;
            return side;
        }

        bool CrumpleFree(Vector3 dir)
        {
            foreach (var h in Physics.SphereCastAll(mover.position + Vector3.up * 0.55f, 0.2f, dir, 1.25f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.GetComponentInParent<GuardAI>() == null && h.collider.GetComponentInParent<PlayerController>() == null) return false;
            return true;
        }

        bool ApplyCrumple()
        {
            if (guard == null || !guard.Crumple) { crumpleSide = 0; return false; }
            float t = guard.FallTime;
            // 2026-12-22 등 뒤 암살: 칼이 들어간 순간부터(쓰러짐 시각이 조금 늦게 잡혀 있어도) 움찔하고, 정지 · 느린 화면으로 잃은 시간의 일부를 돌려받아 바로 무너지기 시작한다
            float flinch = BackStabFlinch;
            if (t < 0f) { if (flinch <= 0f || BackStabReal > 2f) return false; t = 0f; }
            t += BackStabCatchUp();
            if (!HasLegs || spine == null || mover == null) return false;
            Vector3 f = mover.forward, r = mover.right, up = Vector3.up;
            if (crumpleSide == 0) crumpleSide = PickCrumpleSide(r);
            Vector3 s = r * crumpleSide, axis = Vector3.Cross(up, s); // 이 축으로 +각 = 위쪽이 s 쪽으로 넘어간다
            crumpleT = t;
            crumpleFloor = Mathf.Min(lFoot.position.y, rFoot.position.y) - CrumpleAnkle;
            float legLen = (lLowerLeg.position - lUpperLeg.position).magnitude + (lFoot.position - lLowerLeg.position).magnitude;
            // ① 무릎 꺾임: 처음에 빨리(느린 화면 속에서도 무릎이 꺾이는 것이 보이게) 끝은 천천히
            float a = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / CrumpleKneel), 1.7f);
            if (flinch > 0f) a = Mathf.Max(a, Mathf.Clamp01(CombatSettings.Current.backStabFlinchKnee) * flinch);
            LowerHipsKeepFeet(Vector3.down * (legLen * 0.5f * a) - f * (0.04f * a) + s * (0.05f * a) + f * (CombatSettings.Current.backStabArchHips * BackStabArch01)); // 굳는 순간 골반 · 가슴이 앞으로 밀린다
            Rotate(spine, r, 24f * a);
            if (chest != null && chest != spine) Rotate(chest, r, 14f * a);
            Rotate(spine, axis, 7f * a);
            if (head != null) Rotate(head, r, 16f * a);
            // ② 옆으로 무너짐: 천천히 기울다 빨라져 바닥에 닿는다
            float x = Mathf.Clamp01((t - CrumpleTipStart) / CrumpleTip);
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Pow(x, 1.5f));
            crumpleTip01 = e;
            if (e > 0.0005f)
            {
                Transform pf = crumpleSide > 0 ? rFoot : lFoot;
                Vector3 P = pf.position; P.y = crumpleFloor;
                Quaternion Q = Quaternion.AngleAxis(90f * e, axis);
                hips.position = P + Q * (hips.position - P);
                hips.rotation = Q * hips.rotation;
                if (neck != null) Rotate(neck, axis, 14f * e);
                if (head != null) Rotate(head, axis, 16f * e);
                // 가장 낮은 곳이 바닥에 닿게(서 있을 때는 발이 가장 낮아 0)
                // 2026-12-22 4차: 「몸통이 바닥에서 떠 있고 그림자가 아래로 떨어져 보인다」 — 넘어지는 반대쪽 발이 회전으로 바닥 아래 30cm까지 내려가는데
                // 그 발을 가장 낮은 곳으로 보고 몸 전체를 그만큼 들어 올렸다(다리는 어차피 ③에서 바닥에 놓는다)
                // → 다리가 바닥에 놓이는 만큼(e2) 다리를 빼고 몸통(골반 · 가슴 · 어깨 · 머리)만으로 높이를 맞춘다
                float e2 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, e));
                float legLow = Mathf.Min(lFoot.position.y, rFoot.position.y) - CrumpleAnkle;
                legLow = Mathf.Min(legLow, Mathf.Min(lLowerLeg.position.y, rLowerLeg.position.y) - 0.08f);
                // 뼈에서 몸 겉까지: 어깨 · 엉덩이 관절은 겉에 가깝다(7cm · 10cm). 0.12 · 0.15로 잡았더니 몸통이 10cm쯤 떠 보였다
                // 5차: 그래도 몸통 밑에 틈이 남았다 — 옆으로 꺾인 머리가 먼저 바닥에 닿아 몸통을 받치고 있었다 → 머리는 높이 맞춤에서 빼고 아래에서 목을 들어 바닥 위로 올린다
                float bodyLow = Mathf.Min(lUpperLeg.position.y, rUpperLeg.position.y) - 0.08f;
                bodyLow = Mathf.Min(bodyLow, hips.position.y - 0.16f);
                Transform cb0 = chest != null ? chest : spine;
                bodyLow = Mathf.Min(bodyLow, cb0.position.y - 0.19f);
                if (lUpperArm != null && rUpperArm != null) bodyLow = Mathf.Min(bodyLow, Mathf.Min(lUpperArm.position.y, rUpperArm.position.y) - 0.05f);
                float lowest = Mathf.Lerp(Mathf.Min(legLow, bodyLow), bodyLow, e2);
                hips.position += up * (crumpleFloor - lowest);
                if (head != null)
                {
                    Transform nb = neck != null ? neck : head;
                    for (int it = 0; it < 10 && head.position.y - 0.11f < crumpleFloor; it++)
                    {
                        float y0 = head.position.y; Quaternion r0 = nb.rotation;
                        Rotate(nb, axis, -4f); // 넘어진 쪽으로 꺾인 목을 되든다
                        if (head.position.y <= y0 + 1e-4f) { nb.rotation = r0; break; }
                    }
                }
                // ③ 다리를 바닥에: 아래 다리(넘어진 쪽)는 그 자리에서, 위 다리는 무릎 · 발을 조금 앞으로 내어 바닥에 놓는다
                if (e2 > 0.001f)
                {
                    bool rb = crumpleSide > 0;
                    Transform bu = rb ? rUpperLeg : lUpperLeg, bl = rb ? rLowerLeg : lLowerLeg, bf = rb ? rFoot : lFoot;
                    Transform tu = rb ? lUpperLeg : rUpperLeg, tl = rb ? lLowerLeg : rLowerLeg, tf = rb ? lFoot : rFoot;
                    Vector3 bt = bf.position; bt.y = crumpleFloor + 0.07f;
                    Vector3 bp = bl.position; bp.y = crumpleFloor + 0.08f;
                    TwoBoneIKBlend(bu, bl, bf, bt, bp, e2);
                    Vector3 tt = tf.position + f * 0.12f; tt.y = crumpleFloor + 0.08f;
                    Vector3 tp = tl.position + f * 0.22f; tp.y = crumpleFloor + 0.10f;
                    TwoBoneIKBlend(tu, tl, tf, tt, tp, e2);
                }
            }
            return true;
        }

        /// <summary>무너지는 경비의 마무리(상처 움켜쥐기 뒤): 두 팔을 몸 앞 바닥에 놓고, 다 누우면 애니메이터를 멈춘다. 끌기가 시작되면 누운 클립 자세로 넘긴다</summary>
        void CrumpleFinish()
        {
            float e3 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, crumpleTip01));
            if (e3 > 0.001f)
            {
                Vector3 f = mover.forward;
                Transform cb = chest != null ? chest : spine;
                Vector3 cp = cb.position;
                Vector3 dn = hips.position - cp; dn.y = 0f; dn = dn.sqrMagnitude > 1e-4f ? dn.normalized : -mover.right * crumpleSide; // 몸 아래쪽(발 쪽) 수평 방향
                bool rb = crumpleSide > 0;
                Transform bU = rb ? rUpperArm : lUpperArm, bL = rb ? rLowerArm : lLowerArm, bH = rb ? rHand : lHand;
                Transform tU = rb ? lUpperArm : rUpperArm, tL = rb ? lLowerArm : rLowerArm, tH = rb ? lHand : rHand;
                if (bU != null && bL != null && bH != null)
                {
                    Vector3 bh = cp + f * 0.36f + dn * 0.04f; bh.y = crumpleFloor + 0.05f;
                    Vector3 bpole = bU.position + f * 0.25f + dn * 0.2f; bpole.y = crumpleFloor + 0.06f;
                    TwoBoneIKBlend(bU, bL, bH, bh, bpole, e3);
                }
                if (tU != null && tL != null && tH != null)
                {
                    Vector3 th = cp + f * 0.33f + dn * 0.24f; th.y = crumpleFloor + 0.06f;
                    Vector3 tpole = tU.position + f * 0.25f + dn * 0.1f + Vector3.up * 0.05f;
                    TwoBoneIKBlend(tU, tL, tH, th, tpole, e3);
                }
            }
            if (animator == null) return;
            if (guard.BeingDragged)
            {
                // 끌기 시작: 지금(무너진) 자세를 기억하고 누운 클립의 끝 자세로 넘긴다
                if (snapBones == null) { snapBones = hips.GetComponentsInChildren<Transform>(); snapRot = new Quaternion[snapBones.Length]; }
                for (int i = 0; i < snapBones.Length; i++) snapRot[i] = snapBones[i].localRotation;
                snapHipsPos = hips.localPosition; snapT = 0f;
                guard.Crumple = false; crumpleSide = 0;
                animator.speed = 1f;
                if (animator.HasState(0, HHitFall)) animator.Play(HHitFall, 0, 1f);
            }
            else if (crumpleT > CrumpleTipStart + CrumpleTip + 0.6f && animator.speed != 0f) animator.speed = 0f; // 다 누웠다: 대기 클립의 숨 쉬는 움직임을 멈춘다
        }

        /// <summary>무너진 자세 → 누운 클립 자세(끌기 시작): 기억해 둔 뼈 회전 · 골반 자리에서 0.35초에 걸쳐 넘어간다</summary>
        void BlendFromCrumple(float dt)
        {
            if (snapT < 0f || snapBones == null || hips == null) return;
            snapT += dt;
            float k = Mathf.SmoothStep(0f, 1f, snapT / 0.35f);
            if (k >= 0.999f) { snapT = -1f; return; }
            for (int i = 0; i < snapBones.Length; i++)
                if (snapBones[i] != null) snapBones[i].localRotation = Quaternion.Slerp(snapRot[i], snapBones[i].localRotation, k);
            hips.localPosition = Vector3.Lerp(snapHipsPos, hips.localPosition, k);
        }

        // ---------------- 2026-12-27 죽은 경비가 허리 높이 공중에 뜸(실행판 1차 밤3 30_1 · 31_1, Guard_Vault 전투 숨통 끊기) ----------------
        // 원인 ①: 무너짐(ApplyCrumple)은 골반을 「지금 자리에서」 내리고(LowerHipsKeepFeet) 발을 축으로 90° 돌린다(hips.position = P + Q * (hips.position − P)).
        //   애니메이터가 이번 프레임 뼈를 새로 쓰지 않으면(화면 밖 CullUpdateTransforms에서 다시 보이는 프레임 · 다 누운 뒤 animator.speed = 0)
        //   이미 누운 몸을 한 번 더 내리고 돌려 몸이 쌓여 움직인다. → 지난 프레임 무너짐이 남긴 골반 그대로면(애니메이터가 안 씀) 자세를 다시 하지 않는다(AssistPose 첫머리).
        // 원인 ②: 몸 높이를 바닥이 아닌 발 높이(crumpleFloor = 발 − 9cm, 쓰러짐 클립은 루트 높이)로만 맞춰, 발 · 루트가 바닥과 어긋나면 몸 전체가 떴다.
        //   → 쓰러짐이 끝난 몸(무너짐 · 쓰러짐 클립 · 공중 암살 · 전투 기절 · 끌다 놓은 몸 모두)은 골반 아래 실제 바닥(인물 · 트리거 제외 레이캐스트)에
        //     몸통(골반 · 가슴 · 엉덩이 · 어깨 · 머리) · 다리의 가장 낮은 곳을 맞춘다. 「지금 자세」만으로 정해져 쌓이지 않는다. 끌리는 중에는 끌기가 맡는다.
        [System.NonSerialized] public float settleShift; // 시험 기록용: 이번 프레임 바닥 맞춤으로 옮긴 높이(m, −면 내림)
        float settleFloor; Vector3 settleFloorAt = new Vector3(1e9f, 0f, 0f); float settleFloorTime = -99f;
        Vector3 crumpleAfterPos; Quaternion crumpleAfterRot; bool crumpleAfterValid;

        /// <summary>무너지는 경비인데 애니메이터가 이번 프레임 뼈를 새로 쓰지 않았다(골반이 지난 프레임 무너짐이 남긴 그대로): 자세를 다시 하면 쌓인다</summary>
        bool CrumpleStaleFrame()
        {
            if (guard == null || !guard.Crumple || hips == null || !crumpleAfterValid) return false;
            return hips.localPosition == crumpleAfterPos && hips.localRotation == crumpleAfterRot;
        }

        float BodyFloorY()
        {
            Vector3 hp = hips.position;
            Vector3 flat = hp - settleFloorAt; flat.y = 0f;
            if (flat.sqrMagnitude < 0.01f && Time.time - settleFloorTime < 0.25f) return settleFloor;
            settleFloorAt = hp; settleFloorTime = Time.time;
            float g = mover.position.y, best = float.NegativeInfinity;
            // 골반 위 0.4m에서 아래로: 골반보다 10cm 넘게 높은 것(탁자 윗면 · 문짝)은 몸 아래 바닥이 아니다. 루트에서 0.7m 넘게 어긋난 것도 뺀다
            foreach (var h in Physics.RaycastAll(hp + Vector3.up * 0.4f, Vector3.down, 2.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponentInParent<GuardAI>() != null || h.collider.GetComponentInParent<PlayerController>() != null) continue;
                if (h.point.y > hp.y + 0.1f || Mathf.Abs(h.point.y - g) > 0.7f) continue;
                if (h.point.y > best) best = h.point.y;
            }
            settleFloor = best > float.NegativeInfinity ? best : g;
            return settleFloor;
        }

        void SettleBodyOnFloor(bool crumple)
        {
            settleShift = 0f;
            if (guard == null || !guard.IsKnockedOut || guard.BeingDragged || snapT >= 0f || !HasLegs || hips == null || mover == null) { crumpleAfterValid = false; return; }
            float w;
            if (crumple) w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, crumpleTip01)); // 옆으로 넘어가 바닥에 닿을 무렵부터
            else if (guard.ShowDown) w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.1f, 1.5f, guard.FallTime)); // 쓰러짐 클립: 가슴이 바닥에 닿은(약 1초) 뒤
            else w = 0f;
            if (w > 0.001f)
            {
                float floor = BodyFloorY();
                // 뼈에서 몸 겉까지(무너짐 높이 맞춤과 같은 값): 엉덩이 8 · 골반 16 · 가슴 19 · 어깨 5 · 머리 11 · 무릎 8 · 발목 7cm
                float low = Mathf.Min(lUpperLeg.position.y, rUpperLeg.position.y) - 0.08f;
                low = Mathf.Min(low, hips.position.y - 0.16f);
                Transform cb = chest != null ? chest : spine;
                if (cb != null) low = Mathf.Min(low, cb.position.y - 0.19f);
                if (lUpperArm != null && rUpperArm != null) low = Mathf.Min(low, Mathf.Min(lUpperArm.position.y, rUpperArm.position.y) - 0.05f);
                if (head != null) low = Mathf.Min(low, head.position.y - 0.11f);
                low = Mathf.Min(low, Mathf.Min(lLowerLeg.position.y, rLowerLeg.position.y) - 0.08f);
                low = Mathf.Min(low, Mathf.Min(lFoot.position.y, rFoot.position.y) - 0.07f);
                float gap = low - floor; // +면 떠 있음, −면 바닥에 묻힘
                float shift = gap > 0.015f ? -gap : gap < -0.04f ? -(gap + 0.02f) : 0f;
                shift = Mathf.Clamp(shift, -1.5f, 0.5f) * w;
                if (Mathf.Abs(shift) > 1e-4f) { hips.position += Vector3.up * shift; settleShift = shift; }
            }
            crumpleAfterValid = crumple;
            if (crumple) { crumpleAfterPos = hips.localPosition; crumpleAfterRot = hips.localRotation; }
        }

        // ---------------- 2026-12-22 쓰러짐 클립(HitFall)으로 누운 경비: 다리를 바닥에 ----------------
        // 클립 끝 자세의 다리가 게임에서는 바닥에서 떠 있었다(무릎이 하늘을 봄). 엉덩이가 바닥 가까이 내려온 뒤로는
        // 무릎 · 발이 바닥에서 뜬 다리를 엉덩이에서 발 쪽으로 곧게 뻗어 바닥에 놓는다(뜬 만큼만 — 이미 놓인 다리는 그대로).
        float downFloor, downFloorAt = -99f;
        void RestDownLegs()
        {
            if (guard == null || !guard.ShowDown || !HasLegs || mover == null) return;
            float t = guard.FallTime;
            if (t < 0.2f) return;
            if (Time.time - downFloorAt > 0.25f)
            {
                downFloorAt = Time.time;
                downFloor = mover.position.y - 0.04f;
                float bestY = float.NegativeInfinity;
                foreach (var h in Physics.RaycastAll(hips.position + Vector3.up * 0.4f, Vector3.down, 1.6f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider.GetComponentInParent<GuardAI>() != null || h.collider.GetComponentInParent<PlayerController>() != null) continue;
                    if (h.point.y > bestY) bestY = h.point.y;
                }
                if (bestY > float.NegativeInfinity) downFloor = bestY;
            }
            float tw = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.6f, t));
            RestLeg(lUpperLeg, lLowerLeg, lFoot, rUpperLeg, tw);
            RestLeg(rUpperLeg, rLowerLeg, rFoot, lUpperLeg, tw);
        }

        void RestLeg(Transform upLeg, Transform lowLeg, Transform foot, Transform otherHip, float tw)
        {
            Vector3 hip = upLeg.position;
            float hipH = hip.y - downFloor;
            float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.32f, hipH)); // 엉덩이가 바닥 가까이 왔을 때만
            float over = Mathf.Max(lowLeg.position.y - downFloor - 0.13f, foot.position.y - downFloor - 0.11f);
            float w = tw * near * Mathf.SmoothStep(0f, 1f, over / 0.1f);
            if (w < 0.001f) return;
            Vector3 dir = foot.position - hip; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) { dir = lowLeg.position - hip; dir.y = 0f; }
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            float reach = ((lowLeg.position - hip).magnitude + (foot.position - lowLeg.position).magnitude) * 0.96f;
            float dy = hip.y - (downFloor + 0.09f);
            float horiz = Mathf.Sqrt(Mathf.Max(reach * reach - dy * dy, reach * reach * 0.25f));
            Vector3 target = hip + dir * horiz; target.y = downFloor + 0.09f;
            Vector3 outward = hip - otherHip.position; outward.y = 0f;
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.Cross(Vector3.up, dir);
            Vector3 pole = hip + dir * (horiz * 0.5f) + outward * 0.3f; pole.y = downFloor + 0.1f;
            TwoBoneIKBlend(upLeg, lowLeg, foot, target, pole, w);
        }

        void ClutchWound(float dt, bool crumple)
        {
            if (woundT < 0f || woundBone == null) return;
            float hold = Mathf.Max(0.1f, woundHold > 0f ? woundHold : CombatSettings.Current.woundClutchSeconds);
            if (crumple) hold = Mathf.Min(hold, 0.4f); // 옆으로 넘어가기 전에 손을 푼다(누운 몸에서는 팔꿈치가 바닥을 뚫는다)
            const float rise = 0.12f, fade = 0.5f;
            woundT += dt;
            if (woundT > hold + fade) { woundT = -1f; return; }
            float wt = woundT + (crumple ? BackStabCatchUp() : 0f); // 무너짐이 앞당겨진 만큼 손도 일찍 푼다
            float w = wt < rise ? wt / rise : wt < hold ? 1f : Mathf.Max(0f, 1f - (wt - hold) / fade);
            if (woundBackStab && wt < hold) w = Mathf.Max(w, Mathf.Clamp01(BackStabReal / 0.1f)); // 실제 시간 0.1초 안에 젖혀진다
            w = Mathf.SmoothStep(0f, 1f, w);
            Vector3 side = mover.right;
            if (woundBackStab) { BackStabReact(w, side, woundBone.TransformPoint(woundLocal)); return; }
            if (spine != null) Rotate(spine, side, woundFold * w);
            if (head != null) Rotate(head, side, woundFold * 0.5f * w); // 고개도 상처 쪽으로 떨군다(뒤에서 찔리면 젖혀짐)
            Vector3 p = woundBone.TransformPoint(woundLocal);
            if (woundHand <= 0) GuardArm(lUpperArm, lLowerArm, lHand, p - side * (woundHand < 0 ? 0f : 0.05f), -side, w);
            if (woundHand >= 0) GuardArm(rUpperArm, rLowerArm, rHand, p + side * (woundHand > 0 ? 0f : 0.05f) + Vector3.up * 0.04f, side, w * 0.9f);
        }
    }
}

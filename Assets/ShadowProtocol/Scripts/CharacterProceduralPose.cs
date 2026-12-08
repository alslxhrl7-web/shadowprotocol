using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 애니메이션 없는 리깅 캐릭터용 절차적 포즈.
    /// T-포즈 팔 내리기, 이동 속도 기반 걷기 흔들기, 상하 흔들림, 웅크리기 낮추기.
    /// Humanoid면 Animator.GetBoneTransform, 아니면 본 이름으로 찾는다.
    /// 모델 루트(캐릭터 오브젝트의 자식)에 붙인다.
    /// </summary>
    public class CharacterProceduralPose : MonoBehaviour
    {
        [Tooltip("이동 속도를 잴 대상. 비우면 부모")]
        public Transform mover;
        public PlayerController player;

        [Header("Pose")]
        public float armDownAngle = 72f;
        public float walkSpeedForFullSwing = 3.5f;
        public float legSwing = 28f;
        public float armSwing = 22f;
        public float strideFrequency = 1.6f;
        public float bobHeight = 0.04f;
        [Tooltip("정지 시 호흡(상체 앞뒤 흔들림, 도)")]
        public float idleBreath = 2f;

        [Header("Crouch")]
        [Tooltip("발 고정을 못 쓸 때(발 본 없음)만 쓰는 웅크리기 낮추기 값")]
        public float crouchDrop = 0.3f;
        [Tooltip("포즈 변화 후 더 낮은 발이 바닥에 닿도록 모델 높이를 맞춘다")]
        public bool plantFeet = true;
        public float crouchThigh = 75f;
        public float crouchKnee = 120f;
        public float crouchSpine = 35f;

        Animator animator;
        Transform hips, spine, lUpperArm, rUpperArm, lLowerArm, rLowerArm, lUpperLeg, rUpperLeg, lLowerLeg, rLowerLeg;
        Transform lFoot, rFoot, lToe, rToe;
        float restFootHeight;
        Quaternion[] footRest;
        Transform[] bones;
        Quaternion[] rest;
        Vector3 basePos;
        Vector3 lastMoverPos;
        float speed, phase, crouch;

        void Start()
        {
            if (mover == null) mover = transform.parent != null ? transform.parent : transform;
            if (player == null) player = GetComponentInParent<PlayerController>();
            animator = GetComponentInChildren<Animator>();
            basePos = transform.localPosition;
            lastMoverPos = mover.position;

            if (animator != null && animator.isHuman)
            {
                hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                lUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                rUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                lLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                rLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                lUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                rUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                lLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                rLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                lToe = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                rToe = animator.GetBoneTransform(HumanBodyBones.RightToes);
            }
            else
            {
                hips = Find("Hips", "pelvis");
                spine = Find("Spine", "spine_01");
                lUpperArm = Find("LeftArm", "LeftUpperArm", "upperarm_l", "UpperArm.L");
                rUpperArm = Find("RightArm", "RightUpperArm", "upperarm_r", "UpperArm.R");
                lLowerArm = Find("LeftForeArm", "LeftLowerArm", "lowerarm_l", "Forearm.L");
                rLowerArm = Find("RightForeArm", "RightLowerArm", "lowerarm_r", "Forearm.R");
                lUpperLeg = Find("LeftUpLeg", "LeftUpperLeg", "thigh_l", "Thigh.L");
                rUpperLeg = Find("RightUpLeg", "RightUpperLeg", "thigh_r", "Thigh.R");
                lLowerLeg = Find("LeftLeg", "LeftLowerLeg", "calf_l", "Shin.L");
                rLowerLeg = Find("RightLeg", "RightLowerLeg", "calf_r", "Shin.R");
                lFoot = Find("LeftFoot", "foot_l", "Foot.L");
                rFoot = Find("RightFoot", "foot_r", "Foot.R");
                lToe = Find("LeftToeBase", "ball_l", "Toe.L");
                rToe = Find("RightToeBase", "ball_r", "Toe.R");
            }

            // 컨트롤러 없는 Animator가 포즈를 덮어쓰지 않게 끈다.
            if (animator != null && animator.runtimeAnimatorController == null) animator.enabled = false;
            // Animator Controller가 있으면 보조 모드: 머리 둘러보기·제압 동작만 덧입힌다.
            assist = animator != null && animator.enabled && animator.runtimeAnimatorController != null;
            guard = GetComponentInParent<GuardAI>();
            if (animator != null && animator.isHuman)
            {
                neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }
            else
            {
                // Generic(플레이어): 뼈 이름으로
                neck = Find("Neck", "neck_01");
                head = Find("Head", "head");
                chest = Find("Spine1", "Chest", "spine_02");
                lHand = Find("LeftHand", "hand_l", "Hand.L");
                rHand = Find("RightHand", "hand_r", "Hand.R");
            }
            lookPhase = Random.value * 10f;
            // 머리 꺾임 상한 기준: 바인드 자세(첫 평가 전)의 목 방향을 머리 로컬로 기억
            if (neck != null && head != null && (head.position - neck.position).sqrMagnitude > 1e-6f)
            { headUpLocal = Quaternion.Inverse(head.rotation) * (head.position - neck.position).normalized; hasHeadRef = true; }

            bones = new[] { hips, spine, lUpperArm, rUpperArm, lLowerArm, rLowerArm, lUpperLeg, rUpperLeg, lLowerLeg, rLowerLeg };
            rest = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) rest[i] = bones[i].localRotation;
            if (lFoot != null && rFoot != null) restFootHeight = LowestFootY() - mover.position.y;
            footRest = new[] { lFoot != null ? lFoot.localRotation : Quaternion.identity, rFoot != null ? rFoot.localRotation : Quaternion.identity };
        }

        Transform Find(params string[] names)
        {
            var all = GetComponentsInChildren<Transform>(true);
            foreach (var n in names)
                foreach (var t in all)
                    if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t;
            foreach (var n in names)
                foreach (var t in all)
                    if (t.name.EndsWith(n, System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        void LateUpdate()
        {
            if (bones == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-5f);
            if (assist) { AssistPose(dt); return; }

            Vector3 delta = mover.position - lastMoverPos;
            lastMoverPos = mover.position;
            delta.y = 0f;
            float instSpeed = delta.magnitude / dt;
            if (instSpeed > 15f) instSpeed = 0f; // 순간이동·튐 무시(웅크린 정지가 걷기처럼 보이던 문제)
            speed = Mathf.Lerp(speed, instSpeed, 1f - Mathf.Exp(-10f * dt));
            if (speed < 0.25f) speed = Mathf.Max(0f, speed - dt * 2f);
            float move01 = Mathf.Clamp01(speed / walkSpeedForFullSwing);
            phase += dt * strideFrequency * Mathf.PI * 2f * Mathf.Clamp(speed / walkSpeedForFullSwing, 0f, 1.8f);

            bool crouching = player != null && player.IsCrouching;
            crouch = Mathf.Lerp(crouch, crouching ? 1f : 0f, 1f - Mathf.Exp(-12f * dt));

            // 매 프레임 휴식 포즈에서 다시 계산한다(누적 방지).
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) bones[i].localRotation = rest[i];
            if (footRest != null)
            {
                if (lFoot != null) lFoot.localRotation = footRest[0];
                if (rFoot != null) rFoot.localRotation = footRest[1];
            }

            Vector3 fwd = mover.forward;
            Vector3 right = mover.right;
            float s = Mathf.Sin(phase);

            // T-포즈 풀기: 위팔을 몸 쪽으로 내린다.
            Rotate(lUpperArm, fwd, armDownAngle);
            Rotate(rUpperArm, fwd, -armDownAngle);
            Rotate(lLowerArm, right, -10f);
            Rotate(rLowerArm, right, -10f);

            // 걷기: 다리와 팔을 반대로 흔든다.
            float leg = legSwing * move01 * s;
            float arm = armSwing * move01 * s;
            float lThigh = leg - crouchThigh * crouch;
            float rThigh = -leg - crouchThigh * crouch;
            float lKnee = Mathf.Max(0f, -leg) * 0.8f + crouchKnee * crouch;
            float rKnee = Mathf.Max(0f, leg) * 0.8f + crouchKnee * crouch;
            Rotate(lUpperLeg, right, lThigh);
            Rotate(rUpperLeg, right, rThigh);
            Rotate(lLowerLeg, right, lKnee);
            Rotate(rLowerLeg, right, rKnee);
            // 발바닥을 바닥과 평행하게(허벅지+무릎 회전만큼 되돌린다). 안 하면 까치발이 되어 몸이 뜬다.
            Rotate(lFoot, right, -(lThigh + lKnee));
            Rotate(rFoot, right, -(rThigh + rKnee));
            Rotate(lUpperArm, right, -arm);
            Rotate(rUpperArm, right, arm);
            float idle = 1f - move01;
            float breath = Mathf.Sin(Time.time * 1.6f) * idleBreath * idle;
            Rotate(spine, right, crouchSpine * crouch + breath);
            Rotate(lUpperArm, fwd, -breath * 0.5f);
            Rotate(rUpperArm, fwd, breath * 0.5f);

            // 상하 흔들림 + 웅크리기 낮추기(모델 루트 이동)
            float bob = Mathf.Abs(Mathf.Sin(phase)) * bobHeight * move01;
            transform.localPosition = basePos;
            if (plantFeet && lFoot != null && rFoot != null)
            {
                float footNow = LowestFootY() - mover.position.y;
                transform.position += Vector3.up * (restFootHeight - footNow + bob);
            }
            else
            {
                transform.localPosition = basePos + Vector3.up * (bob - crouchDrop * crouch);
            }
        }

        // ---------------- 보조 모드(Animator 사용 시) ----------------

        bool assist;
        GuardAI guard;
        Transform neck, head, chest;
        float lookYaw, lookPitch, lookPhase, strikeT = -1f;
        const float StrikeDuration = 0.5f;

        /// <summary>등 뒤 제압 동작(오른팔 내려치기) 재생 — 대상 경비를 모를 때의 예비 동작</summary>
        public void PlayStrike() { strikeT = 0f; }

        // ---------------- 암살(AC3 참고: 뒤에서 입·어깨를 붙잡고 목덜미를 찌름) ----------------
        Transform lHand, rHand;
        Transform assassinTarget; // 경비 목 뼈
        Transform assassinHead;
        Transform assassinRoot;
        float assassinT = -1f;
        /// <summary>돌진 시간(이 시점에 찌름이 닿는다) — PlayerTools 돌진과 맞춘다</summary>
        public float assassinReach = 0.2f;
        const float AssassinDuration = 0.8f;

        public void PlayAssassinate(GuardAI g)
        {
            if (g == null) { PlayStrike(); return; }
            var an = g.GetComponentInChildren<Animator>();
            assassinRoot = g.transform;
            assassinTarget = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Neck) : null;
            assassinHead = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Head) : null;
            if (assassinTarget == null || lHand == null || rHand == null) { PlayStrike(); return; }
            assassinT = 0f;
        }

        void ApplyAssassinate(float dt, Vector3 right)
        {
            if (assassinT < 0f) return;
            assassinT += dt;
            float t = assassinT;
            if (t >= AssassinDuration || assassinTarget == null) { assassinT = -1f; return; }
            float reach = assassinReach;
            Vector3 gf = assassinRoot.forward, gr = assassinRoot.right;
            Vector3 neckP = assassinTarget.position;
            Vector3 headP = assassinHead != null ? assassinHead.position : neckP + Vector3.up * 0.12f;
            // 왼손: 경비 입 앞을 덮어 잡는다(돌진하며 뻗음) → 0.45s부터 놓음
            float wL = t < reach ? Mathf.SmoothStep(0f, 1f, t / reach) : (t < 0.45f ? 1f : Mathf.SmoothStep(1f, 0f, (t - 0.45f) / 0.3f));
            Vector3 mouth = headP + gf * 0.13f - Vector3.up * 0.05f;
            // 오른손: 돌진 동안 몸쪽으로 당겨 두었다가(준비) 닿는 순간 목덜미로 찌름 → 유지 → 놓음
            Vector3 wind = rUpperArm != null ? rUpperArm.position - mover.forward * 0.05f - Vector3.up * 0.25f + mover.right * 0.12f : rHand.position;
            Vector3 stab = neckP - gf * 0.06f + gr * 0.04f;
            Vector3 rTarget; float wR;
            if (t < reach) { rTarget = wind; wR = Mathf.SmoothStep(0f, 1f, t / reach); }
            else if (t < reach + 0.07f) { rTarget = Vector3.Lerp(wind, stab, (t - reach) / 0.07f); wR = 1f; }
            else if (t < 0.45f) { rTarget = stab; wR = 1f; }
            else { rTarget = stab; wR = Mathf.SmoothStep(1f, 0f, (t - 0.45f) / 0.3f); }
            // 붙잡아 뒤로 당기는 동안 상체를 살짝 젖힘
            float pull = t > reach && t < 0.5f ? Mathf.Sin((t - reach) / (0.5f - reach) * Mathf.PI) : 0f;
            if (chest != null) Rotate(chest, right, -8f * pull);
            Vector3 down = Vector3.down * 0.3f;
            TwoBoneIK(lUpperArm, lLowerArm, lHand, mouth, lLowerArm.position + down - mover.right * 0.25f, wL);
            TwoBoneIK(rUpperArm, rLowerArm, rHand, rTarget, rLowerArm.position + down + mover.right * 0.25f, wR);
        }

        // 몸 기울기(관성): 회전할 때 안쪽으로, 가속할 때 앞으로·감속할 때 뒤로
        [Header("Lean (assist 모드)")]
        [Tooltip("회전 기울기 최대(도). 실제 원심 기울기 atan(v·ω/g)의 절반을 상체에만 준다")]
        public float maxBank = 9f;
        [Tooltip("가속 1 m/s²당 앞으로 숙임(도)")]
        public float accelLean = 1.1f;
        public float maxAccelLean = 6f;
        [Tooltip("급제동 때 상체를 뒤로 버티는 최대 각(도). 2026-12-08 동작 검수: 3.6°(가속의 0.6배)라 달리다 서면 0.2초 만에 꼿꼿이 선 것처럼 보였다")]
        public float maxBrakeLean = 9f;
        float bank, leanPitch, prevYaw, prevSpeed;
        Vector3 prevLeanPos;
        bool leanInit;

        void ApplyLean(float dt, Vector3 fwd, Vector3 right)
        {
            if (spine == null && chest == null) return;
            Vector3 pos = mover.position;
            float yaw = mover.eulerAngles.y;
            if (!leanInit) { prevLeanPos = pos; prevYaw = yaw; leanInit = true; }
            Vector3 v = (pos - prevLeanPos) / dt; v.y = 0f;
            float yawRate = Mathf.DeltaAngle(prevYaw, yaw) / dt; // 도/초, 오른쪽 회전이 +
            prevLeanPos = pos; prevYaw = yaw;
            float spd = v.magnitude;
            if (spd > 15f) { spd = prevSpeed; yawRate = 0f; } // 순간 이동 무시
            float acc = (spd - prevSpeed) / dt;
            prevSpeed = spd;

            bool down = guard != null && guard.IsKnockedOut;
            float bankT = down ? 0f : Mathf.Clamp(Mathf.Atan2(spd * yawRate * Mathf.Deg2Rad, 9.81f) * Mathf.Rad2Deg * 0.5f, -maxBank, maxBank);
            float pitchT = down ? 0f : Mathf.Clamp(acc * accelLean, -maxBrakeLean, maxAccelLean);
            bank = Mathf.Lerp(bank, bankT, 1f - Mathf.Exp(-6f * dt));
            leanPitch = Mathf.Lerp(leanPitch, pitchT, 1f - Mathf.Exp(-5f * dt));
            if (Mathf.Abs(bank) < 0.05f && Mathf.Abs(leanPitch) < 0.05f) return;
            // 오른쪽으로 돌면 몸 위쪽이 오른쪽으로(전진축 기준 음의 회전), 가속하면 앞으로 숙임(오른쪽 축 기준 양의 회전)
            if (spine != null) { Rotate(spine, fwd, -bank * 0.6f); Rotate(spine, right, leanPitch * 0.6f); }
            if (chest != null) { Rotate(chest, fwd, -bank * 0.4f); Rotate(chest, right, leanPitch * 0.4f); }
        }

        // 웅크린 자세 보정: Blender 클립 위에 덧입힌다.
        // 2026-11-24 끔(모두 0, 사용자 결정): 7차 클립(오리진 참고, 골반 0.52m·상체 66°)이 이미 원하는 자세라서,
        // 6차 클립(상체 41°)에 맞춘 이전 값(22/0.10/14/22/14)이 겹쳐 들어가면 상체 83°·골반 0.62m가 됐다.
        [Header("웅크린 자세 보정(기본 꺼짐 — 7차 클립이 자세를 담당)")]
        [Tooltip("상체를 더 숙임(도). 7차 클립 기준 0")]
        public float stealthExtraLean = 0f;
        [Tooltip("골반을 올림(m). 7차 클립 기준 0")]
        public float stealthHipRaise = 0f;
        [Tooltip("위팔을 뒤로(도). 7차 클립 기준 0")]
        public float stealthArmBack = 0f;
        [Tooltip("팔꿈치 펴기(도). 7차 클립 기준 0")]
        public float stealthElbowRelax = 0f;
        [Tooltip("고개를 들어 앞을 봄(도). 7차 클립 기준 0")]
        public float stealthHeadUp = 0f;

        // 웅크려 걷기 보폭(2026-12-08 사용자 지시 "사람 기준 앉아서 걸을 때 보폭"): 클립은 앞뒤 발 간격 최대 0.82m(한 걸음 약 0.95m)의
        // 깊은 런지라 뒷무릎이 바닥 13cm까지 내려가 무릎 꿇고 기는 것처럼 보였다. 걷는 동안만 발의 앞뒤 거리를 골반 기준으로 줄이고
        // (CharacterAnimDriver가 그만큼 걸음을 빠르게 → 한 걸음 약 0.6m·분당 120걸음, 사람이 살금살금 걷는 정도) 골반을 조금 올린다.
        // 자세(상체 숙임·골반 높이 기본)는 7차 클립 그대로. 덤프 계산(ShadowProtocolClipDump): 0.62·6cm면 무릎 최저 0.23m, 다리 최대 폄 0.77.
        [Header("웅크려 걷기 보폭(2026-12-08)")]
        [Tooltip("걷는 동안 발의 앞뒤 거리 배율(1 = 클립 그대로)")]
        public float crouchStrideScale = 0.62f;
        [Tooltip("걷는 동안 골반을 올림(m): 줄인 보폭에서 뒷무릎이 바닥에 닿지 않게")]
        public float crouchStrideHipRaise = 0.06f;
        float crouchMoveW;
        /// <summary>지금 웅크려 걷기 보폭 배율(CharacterAnimDriver가 재생 속도를 이만큼 빠르게 해 발이 미끄러지지 않게)</summary>
        public float CrouchStrideNow => Mathf.Lerp(1f, crouchStrideScale, crouchMoveW * crouch);

        // 서서 걷기 팔(2026-12-08 사용자 지시 "서서 걸어갈 때 팔 움직임을 사람처럼 부드럽게"): 클립 팔은 팔꿈치를 거의 편 채
        // 몸 뒤쪽으로 더 흔들려 막대처럼 보였다. 사람은 팔꿈치를 15° 안팎 굽히고, 앞으로 올 때 더 굽히며, 앞뒤가 비슷하게 흔든다.
        [Header("서서 걷기 팔(2026-12-08)")]
        [Tooltip("걸을 때 팔 흔들림 중심을 앞으로(도)")]
        public float walkArmForward = 6f;
        [Tooltip("걸을 때 팔꿈치 기본 굽힘(도)")]
        public float walkElbowBase = 14f;
        // 2026-12-08 2차 검수: 클립 자체가 앞으로 올 때 팔꿈치를 약 19° 굽혀(Walk 덤프) 0.5배를 더하면 앞쪽에서 50° 가까이 굽어
        // 아래팔이 들린 "물건 든" 모양이 됐다 → 0.3배·추가 상한 30°. 손 앞뒤 흔들림도 클립이 ±29°(손 0.55m)로 사람 보통 걸음(±20° 안팎)보다 커서 줄인다
        [Tooltip("팔이 앞으로 온 각도 1°마다 팔꿈치를 더 굽힘(도)")]
        public float walkElbowSwing = 0.3f;
        [Tooltip("팔꿈치 추가 굽힘 상한(도)")]
        public float walkElbowMax = 30f;
        [Tooltip("걸을 때 클립 팔 앞뒤 흔들림 배율(1 = 클립 그대로)")]
        public float walkArmSwingScale = 0.8f;

        void ApplyWalkArms(Vector3 right, float w)
        {
            if (w <= 0.01f || hips == null || chest == null) return;
            Vector3 down = (hips.position - chest.position).normalized;
            WalkArm(lUpperArm, lLowerArm, lHand, right, down, w);
            WalkArm(rUpperArm, rLowerArm, rHand, right, down, w);
        }

        void WalkArm(Transform upper, Transform lower, Transform hand, Vector3 right, Vector3 down, float w)
        {
            if (upper == null || lower == null) return;
            Vector3 a = Vector3.ProjectOnPlane(lower.position - upper.position, right);
            // 오른쪽 축 기준 음의 회전이 앞으로 → 앞으로 온 각도 = −부호각
            float fwdAng = a.sqrMagnitude > 1e-6f ? -Vector3.SignedAngle(down, a, right) : 0f;
            // 흔들림 줄이기: 앞으로 온 만큼 뒤로(양의 회전), 뒤로 간 만큼 앞으로 되돌린다
            Rotate(upper, right, (fwdAng * (1f - walkArmSwingScale) - walkArmForward) * w);
            // 팔꿈치: 앞으로 온 각도(줄인 뒤)에 따라 더 굽힘. 0°에서 꺾이지 않게 부드러운 max(폭 6°)
            float x = fwdAng * walkArmSwingScale + walkArmForward;
            float soft = 0.5f * (x + Mathf.Sqrt(x * x + 36f));
            float elbow = (walkElbowBase + walkElbowSwing * soft) * w;
            Rotate(lower, right, -Mathf.Min(elbow, walkElbowMax));
        }

        /// <summary>뛰어넘기(0~1): 왼손을 장애물 위에 짚고 몸을 옆으로 눕혀 넘는다(ParkourController가 매 프레임 넣음)</summary>
        [System.NonSerialized] public float vaultWeight;
        /// <summary>슬라이딩(0~1): 상체를 뒤로 젖히고 오른팔을 앞으로 뻗어 균형, 몸을 낮춤</summary>
        [System.NonSerialized] public float slideWeight;
        /// <summary>파쿠르 클립 재생 중에는 기울기·웅크림 보정·절차적 파쿠르를 모두 끈다</summary>
        [System.NonSerialized] public bool overlaySuppressed;
        /// <summary>슬라이드 클립 상체 세우기(0~1, ParkourController.SlideClip이 넣음). 2026-12-08 동작 검수: Mixamo "Running Slide"를
        /// GHOST-7에 입히면 상체가 오른쪽 옆으로 65° 쓰러져(뒤로는 약 20°, 클립 덤프 ShadowProtocolClipDump 실측) 등이 위로 보이는
        /// 엎어진 자세처럼 보였다 → 옆 기울기는 slideSideLean°만 남기고, 뒤로 기대는 각은 slideMaxRecline° 이하로 척추·가슴을 나눠 돌린다
        /// (사람 슬라이드처럼 앞발을 뻗고 등을 뒤로 기댄 자세, 다리·미끄러짐은 클립 그대로)</summary>
        [System.NonSerialized] public float slideUpright;
        public float slideMaxRecline = 42f;
        [Tooltip("슬라이드 때 남기는 옆 기울기(도)")]
        public float slideSideLean = 12f;
        // 2026-12-08 2차 검수: 머리 방향만 세우면 가슴이 여전히 오른쪽(옆 카메라 쪽)을 보고 왼팔이 뒤로 넘어가 바닥을 짚어
        // 옆으로 엎드린 모양이 남았다. 클립 덤프: 슬라이드 중 어깨선이 진행 방향 기준 오른쪽으로 57°(0.33초)→80°(0.5초)→92°(0.77초) 돌아감
        // → 척추 축으로 가슴을 되돌려 이 각도까지만 남긴다(골반·다리는 클립 그대로라 허리 비틀림이 커지지 않게 일부만 남김)
        [Tooltip("슬라이드 때 남기는 가슴 비틀림(도, 진행 방향 기준)")]
        public float slideMaxTwist = 30f;
        float parkourDrop;

        /// <summary>슬라이드: 어깨선을 몸 오른쪽 축 쪽으로 되돌려(척추 축 회전) 가슴이 앞·위를 보게 한다. 척추·가슴에 반씩</summary>
        void UntwistTorso(float w, float maxDeg)
        {
            if (hips == null || head == null || spine == null || lUpperArm == null || rUpperArm == null) return;
            Vector3 axis = head.position - hips.position;
            if (axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            Vector3 sh = Vector3.ProjectOnPlane(rUpperArm.position - lUpperArm.position, axis);
            Vector3 rt = Vector3.ProjectOnPlane(mover.right, axis);
            if (sh.sqrMagnitude < 1e-6f || rt.sqrMagnitude < 1e-6f) return;
            float ang = Vector3.SignedAngle(sh, rt, axis);
            float excess = ang - Mathf.Clamp(ang, -maxDeg, maxDeg);
            if (Mathf.Abs(excess) < 0.01f) return;
            var half = Quaternion.AngleAxis(excess * 0.5f * w, axis);
            spine.rotation = half * spine.rotation;
            if (chest != null && chest != spine) chest.rotation = half * chest.rotation;
            else spine.rotation = half * spine.rotation;
        }

        void UprightTorso(float w, float maxDeg)
        {
            if (hips == null || head == null || spine == null) return;
            Vector3 v = head.position - hips.position;
            Vector3 up = Vector3.up, f = mover.forward, r = mover.right;
            float y = Mathf.Max(Vector3.Dot(v, up), 0.01f), z = Vector3.Dot(v, f), x = Vector3.Dot(v, r);
            // 오른쪽 축 기준 양의 회전 = 위가 앞으로 → 뒤로 back°는 음의 회전. 앞으로 숙인 경우는 옆만 뺀다
            float back = Mathf.Atan2(-z, y) * Mathf.Rad2Deg;
            Vector3 d = back > 0f ? Quaternion.AngleAxis(-Mathf.Min(back, maxDeg), r) * up : (up * y + f * z).normalized;
            // 앞 축 기준 양의 회전 = 위가 왼쪽 → 머리가 있는 쪽(x 부호)으로 최대 slideSideLean°만 남긴다
            float side = Mathf.Min(slideSideLean, Mathf.Abs(Mathf.Atan2(x, new Vector2(y, z).magnitude) * Mathf.Rad2Deg));
            d = Quaternion.AngleAxis(-Mathf.Sign(x) * side, f) * d;
            var half = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(v.normalized, d), 0.5f * w);
            spine.rotation = half * spine.rotation;
            if (chest != null && chest != spine) chest.rotation = half * chest.rotation;
            else spine.rotation = half * spine.rotation;
        }

        void ApplyParkour(Vector3 fwd, Vector3 right)
        {
            float v = vaultWeight, s = slideWeight;
            if (v > 0.001f)
            {
                // 오른쪽 축 기준 음의 회전 = 아래를 향한 팔이 앞으로 / 전진축 기준 양의 회전 = 몸 위가 왼쪽으로
                Rotate(lUpperArm, right, -65f * v);
                Rotate(lLowerArm, right, -10f * v);
                Rotate(rUpperArm, fwd, -35f * v);   // 오른팔은 옆으로 벌려 균형
                if (spine != null) Rotate(spine, fwd, 18f * v);
                if (chest != null) Rotate(chest, fwd, 12f * v);
                if (spine != null) Rotate(spine, right, 10f * v);
            }
            if (s > 0.001f)
            {
                if (spine != null) Rotate(spine, right, -16f * s);
                if (chest != null) Rotate(chest, right, -10f * s);
                Rotate(rUpperArm, right, -55f * s);
                Rotate(lUpperArm, fwd, 30f * s);
                if (head != null) Rotate(head, right, 14f * s); // 젖힌 만큼 고개는 앞을 봄
            }
            // 슬라이딩 중 몸을 바닥 쪽으로(모델 루트만)
            float wantDrop = 0.12f * s;
            if (!Mathf.Approximately(wantDrop, parkourDrop))
            {
                transform.localPosition += Vector3.up * (parkourDrop - wantDrop); // 지난 프레임 낮춘 만큼 되돌리고 새로 낮춤
                parkourDrop = wantDrop;
            }
        }

        [Header("서 있는 자세 보정(AC2·AC3 걷기·달리기 참고)")]
        [Tooltip("걷기(약 2.4 m/s)에서 상체 숙임 추가(도). 클립 측정 9°")]
        public float walkExtraLean = 4f;
        [Tooltip("달리기(5 m/s)에서 상체 숙임 추가(도). 클립 측정 18° → 약 25°")]
        public float runExtraLean = 7f;
        [Tooltip("걷기에서 고개를 들어 앞을 봄(도). 클립은 목이 28° 숙어 바닥을 봄")]
        public float walkHeadUp = 10f;
        public float runHeadUp = 12f;
        float standSpeed;

        void ApplyStandingStyle(Vector3 right, float w)
        {
            if (player == null) return;
            standSpeed = Mathf.Lerp(standSpeed, player.PlanarVelocity.magnitude, 1f - Mathf.Exp(-6f * Time.deltaTime));
            float walkT = Mathf.Clamp01(standSpeed / Mathf.Max(0.1f, player.walkSpeed));
            float runT = Mathf.InverseLerp(player.walkSpeed, player.runSpeed, standSpeed);
            float lean = (walkExtraLean * walkT + (runExtraLean - walkExtraLean) * runT) * w;
            float headUp = (walkHeadUp * walkT + (runHeadUp - walkHeadUp) * runT) * w;
            if (spine != null) Rotate(spine, right, lean * 0.6f);
            if (chest != null) Rotate(chest, right, lean * 0.4f);
            if (neck != null) Rotate(neck, right, -headUp * 0.5f);
            if (head != null) Rotate(head, right, -headUp * 0.5f);
            // 걷기 팔: 걷는 빠르기에서 가장 크고 달리기(클립이 팔을 굽혀 흔듦)·경계 자세(따로 팔꿈치 30° 굽힘)로 갈수록 뺀다
            ApplyWalkArms(right, walkT * (1f - runT) * w * (1f - Mathf.SmoothStep(0f, 1f, alertW)));
        }

        [Header("팔 벌림 상한(2026-12-03, GHOST-7)")]
        [Tooltip("서 있을 때 위팔이 몸 옆으로 벌어지는 최대 각도(정면에서 본 각, 도). 로봇 자기 대기 자세가 약 24°")]
        public float armSpreadMax = 26f;
        public float crouchArmSpreadMax = 34f;

        // 상황별 팔(2026-12-07, 사용자 지시): 평소엔 대기 클립의 곧게 편 팔, 경계하면 굽혀 든 준비 자세, 숨으면 몸에 붙임
        [Header("상황별 팔(2026-12-07)")]
        [Tooltip("경계: 이 거리 안의 경비가 의심·경보·수색 중이면(전투 중 제외) 준비 자세")]
        public float alertRange = 30f;
        [Tooltip("경계: 팔꿈치를 더 굽히는 각 / 위팔을 앞으로 드는 각 / 아래팔을 몸 앞쪽으로 모으는 각(도)")]
        public float alertElbow = 30f, alertArmForward = 10f, alertHandsIn = 12f;
        [Tooltip("숨기: 웅크리거나 이 밝기보다 어두우면 팔을 몸에 붙임")]
        public float hiddenBrightness = 0.5f;
        [Tooltip("숨기: 팔 벌림 상한(서 있음 / 웅크림, 도)과 위팔을 뒤로 붙이는 각")]
        public float hiddenArmSpread = 12f, hiddenCrouchArmSpread = 9f, hiddenArmBack = 6f; // 서 있을 때 11° 이하면 Idle2 손이 허벅지에 9mm 안으로 붙음
        float alertW, hiddenW;

        /// <summary>경계·숨기 가중을 갱신하고 팔을 덧입힌 뒤, 팔 벌림 상한을 돌려준다(숨을수록 낮아짐)</summary>
        float ApplySituationArms(float dt, Vector3 right)
        {
            bool fighting = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat;
            bool hidden = player.IsCrouching || player.Brightness < hiddenBrightness;
            alertW = Mathf.MoveTowards(alertW, !fighting && GuardAlertNear() ? 1f : 0f, dt * 2f);
            hiddenW = Mathf.MoveTowards(hiddenW, hidden ? 1f : 0f, dt * 2f);
            float a = Mathf.SmoothStep(0f, 1f, alertW) * (player.IsRunning ? 0f : 1f - crouch); // 웅크리면 무릎에 손이 걸려 서 있을 때만
            float h = Mathf.SmoothStep(0f, 1f, hiddenW);
            // 오른쪽 축 기준: 아래를 향한 팔은 음의 회전이 앞으로(위팔 들기·팔꿈치 굽힘), 양의 회전이 뒤로
            // 걸을 땐 손 모으기를 절반으로: 12° 그대로면 팔 흔들 때 손이 허벅지에 4.5mm까지 붙음
            float handsIn = alertHandsIn * a * (1f - 0.5f * Mathf.Clamp01(player.PlanarVelocity.magnitude / Mathf.Max(0.1f, player.walkSpeed)));
            ArmOffset(lUpperArm, rUpperArm, lLowerArm, rLowerArm, mover.forward, right, -alertArmForward * a + hiddenArmBack * h, -alertElbow * a, handsIn);
            float normal = Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch);
            return Mathf.Lerp(normal, Mathf.Lerp(hiddenArmSpread, hiddenCrouchArmSpread, crouch), h);
        }

        bool GuardAlertNear()
        {
            foreach (var g in GuardAI.All)
                if (g != null && !g.IsKnockedOut && g.State != GuardState.Patrol &&
                    (g.transform.position - mover.position).sqrMagnitude < alertRange * alertRange) return true;
            return false;
        }

        /// <summary>양팔 위팔·아래팔을 몸 오른쪽 축으로 돌리고, 아래팔을 앞 축으로 몸 중심 쪽에 모은다</summary>
        static void ArmOffset(Transform lu, Transform ru, Transform ll, Transform rl, Vector3 fwd, Vector3 right, float upper, float elbow, float handsIn)
        {
            Rotate(lu, right, upper); Rotate(ru, right, upper);
            Rotate(ll, right, elbow); Rotate(rl, right, elbow);
            Rotate(ll, fwd, handsIn); Rotate(rl, fwd, -handsIn);
        }

        /// <summary>위팔을 정면 평면에 투영해 몸 아래 방향과의 각이 상한을 넘으면 넘는 만큼만 몸 쪽으로(앞뒤 흔들림은 그대로)</summary>
        void ClampArmSpread(Vector3 fwd, float max)
        {
            if (hips == null || chest == null || max <= 0f) return;
            Vector3 down = (hips.position - chest.position).normalized;
            ClampArm(lUpperArm, lLowerArm, fwd, down, max);
            ClampArm(rUpperArm, rLowerArm, fwd, down, max);
        }

        static void ClampArm(Transform upper, Transform lower, Vector3 fwd, Vector3 down, float max)
        {
            if (upper == null || lower == null) return;
            Vector3 full = lower.position - upper.position;
            Vector3 fr = Vector3.ProjectOnPlane(full, fwd);
            if (fr.sqrMagnitude < full.sqrMagnitude * 0.25f) return; // 팔이 앞뒤로 많이 나가 있으면 정면 각이 의미 없다
            float a = Vector3.Angle(fr, down);
            if (a <= max) return;
            Vector3 to = Vector3.RotateTowards(fr.normalized, down, (a - max) * Mathf.Deg2Rad, 0f);
            upper.rotation = Quaternion.FromToRotation(fr.normalized, to) * upper.rotation;
        }

        void ApplyStealthCrouch(Vector3 right, float w)
        {
            // 1) 클립이 딛은 발 위치·방향 기억 → 2) 골반 올림 → 3) 다리 IK로 발을 원래 자리에(미끄러짐 없음, 무릎이 덜 굽음)
            float mv = player != null ? player.PlanarVelocity.magnitude : 0f;
            crouchMoveW = Mathf.MoveTowards(crouchMoveW, mv > 0.25f ? 1f : 0f, Time.deltaTime * 4f);
            float stride = Mathf.Lerp(1f, crouchStrideScale, crouchMoveW * w);
            float raise = stealthHipRaise + crouchStrideHipRaise * crouchMoveW;
            if (hips != null && (raise > 0f || stride < 0.999f) && lUpperLeg != null && lLowerLeg != null && lFoot != null && rUpperLeg != null && rLowerLeg != null && rFoot != null)
            {
                Vector3 lp = lFoot.position, rp = rFoot.position;
                Quaternion lr = lFoot.rotation, rr = rFoot.rotation;
                // 보폭 줄이기: 발의 앞뒤 거리(골반 기준)만 줄인다(좌우·높이는 클립 그대로)
                Vector3 f = mover.forward, hc = hips.position;
                lp -= f * (Vector3.Dot(lp - hc, f) * (1f - stride));
                rp -= f * (Vector3.Dot(rp - hc, f) * (1f - stride));
                Vector3 kneeFwd = mover.forward * 0.4f;
                Vector3 lPole = lLowerLeg.position + kneeFwd, rPole = rLowerLeg.position + kneeFwd;
                hips.position += Vector3.up * (raise * w);
                TwoBoneIK(lUpperLeg, lLowerLeg, lFoot, lp, lPole, 1f);
                TwoBoneIK(rUpperLeg, rLowerLeg, rFoot, rp, rPole, 1f);
                lFoot.rotation = lr;
                rFoot.rotation = rr;
            }
            // 오른쪽 축 기준 양의 회전 = 위가 앞으로(숙임), 아래를 향한 팔은 뒤로
            if (spine != null) Rotate(spine, right, stealthExtraLean * 0.6f * w);
            if (chest != null) Rotate(chest, right, stealthExtraLean * 0.4f * w);
            Rotate(lUpperArm, right, stealthArmBack * w);
            Rotate(rUpperArm, right, stealthArmBack * w);
            Rotate(lLowerArm, right, stealthElbowRelax * w);
            Rotate(rLowerArm, right, stealthElbowRelax * w);
            if (neck != null) Rotate(neck, right, -stealthHeadUp * 0.5f * w);
            if (head != null) Rotate(head, right, -stealthHeadUp * 0.5f * w);
        }

        // ---------------- 발 고정·바닥 맞춤(2026-12-03, 플레이어) ----------------
        [Header("발 고정·바닥 맞춤(플레이어)")]
        [Tooltip("디딘 발을 그 자리에 붙잡는다(출발·방향 전환 때 발 미끄러짐 방지)")]
        public bool footLock = true;
        [Tooltip("발바닥이 바닥에서 이 높이(m) 안으로 내려오면 디딘 것으로 본다")]
        public float plantEnter = 0.035f;
        [Tooltip("발바닥이 이 높이(m) 위로 들리면 놓는다")]
        public float plantExit = 0.07f;
        [Tooltip("동작상 발 위치가 고정점에서 이만큼(m) 벌어지면 놓는다")]
        public float lockRelease = 0.45f;
        [Tooltip("휘두르는 발의 최소 높이(m): VARCO 걷기는 앞으로 내딛는 발이 바닥을 스치며 지나간다")]
        public float swingClearance = 0.03f;

        class FootLock
        {
            public Transform up, low, foot, toe;
            public bool locked, armed = true; // armed: 발이 한 번 들린 뒤에만 다시 고정(놓자마자 다시 잡으면 발이 순간이동했다)
            public Vector3 lockPos, lastTarget, prevClip;
            public Quaternion lockRot, lastRot = Quaternion.identity;
            public float lockYaw;
            public float dbgSole, dbgV; // 시험 도구 추적용
            public bool stepArc; // 바닥에 있는 채로 놓았으면 짧게 들어 옮겨 딛는다
            public bool hasPrev;
            public float w;
        }
        FootLock lLock, rLock;
        Vector3 feetMoverPos; bool hasFeetMoverPos;
        float ankleH = -1f, hipDrop, hipDropVel;
        CharacterController playerCC;
        [System.NonSerialized] public string dbgHip = "";
        Collider[] selfCols;
        readonly RaycastHit[] rayBuf = new RaycastHit[8];

        float GroundY(Vector3 at, float fallback) => GroundY(at, fallback, out _);

        float GroundY(Vector3 at, float fallback, out Vector3 normal)
        {
            normal = Vector3.up;
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.6f, Vector3.down, rayBuf, 1.4f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var c = rayBuf[i].collider;
                bool self = false;
                if (selfCols != null) foreach (var s in selfCols) if (s == c) { self = true; break; }
                if (self || c.GetComponentInParent<GuardAI>() != null) continue;
                if (rayBuf[i].point.y > best) { best = rayBuf[i].point.y; normal = rayBuf[i].normal; }
            }
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        /// <summary>발바닥 높이(바닥 기준): 발끝 뼈와 발목−발목높이 중 낮은 쪽</summary>
        float SoleY(FootLock f) => Mathf.Min(f.toe != null ? f.toe.position.y : f.foot.position.y, f.foot.position.y - ankleH);

        /// <summary>
        /// 디딘 발 고정 + 바닥 맞춤. lockAllowed=false(암살·파쿠르·연출 중)면 고정은 풀고 바닥 아래로 들어간 발만 올린다.
        /// 사람처럼 조작 시험에서 출발·꺾기·원 그리기 때 디딘 발이 최대 4.5 m/s로 미끄러지고, 공중 암살 누르기에서 발이 8~12cm 바닥 아래였다.
        /// </summary>
        void FeetPass(float dt, bool lockAllowed)
        {
            if (player == null || lFoot == null || rFoot == null || lUpperLeg == null || lLowerLeg == null || rUpperLeg == null || rLowerLeg == null) return;
            if (lLock == null)
            {
                lLock = new FootLock { up = lUpperLeg, low = lLowerLeg, foot = lFoot, toe = lToe };
                rLock = new FootLock { up = rUpperLeg, low = rLowerLeg, foot = rFoot, toe = rToe };
                selfCols = player.GetComponentsInChildren<Collider>(true);
            }
            if (ankleH < 0f)
            {
                // 첫 프레임(대기, 발바닥 평평)에서 발목과 발끝 뼈의 높이 차를 발목 높이로 쓴다
                float a = lFoot.position.y - (lToe != null ? lToe.position.y : lFoot.position.y);
                ankleH = Mathf.Clamp(a, 0f, 0.15f);
            }
            // 순간 이동(체크포인트 부활·시험 배치·암살 맞춤 등 한 프레임 1m 넘게): 발 고정을 바로 비운다.
            // 2026-12-08 동작 검수: 고정 가중치가 0.2초에 걸쳐 풀리는 동안 다리가 옛 발자리(몇 m 뒤)로 뻗어 L자로 앉은 자세가 됐다
            if (hasFeetMoverPos && (mover.position - feetMoverPos).sqrMagnitude > 1f)
                foreach (var f in new[] { lLock, rLock })
                { f.locked = false; f.w = 0f; f.armed = true; f.stepArc = false; f.hasPrev = false; f.lastTarget = Vector3.zero; }
            feetMoverPos = mover.position; hasFeetMoverPos = true;
            float fallback = mover.position.y;
            // 경사 발 맞춤(2026-12-03): 발 아래 바닥이 몸 중심 아래 바닥보다 낮으면(경사로 내리막 쪽 발) 그만큼 골반을 내려
            // 발이 닿게 한다. 난간 끝처럼 바닥이 멀면(광선이 못 찾으면) 중심 바닥으로 대신하므로 내려가지 않는다.
            if (hips != null)
            {
                float gRoot = GroundY(mover.position, fallback);
                float gL = GroundY(lFoot.position, gRoot), gR = GroundY(rFoot.position, gRoot);
                if (playerCC == null) playerCC = player.GetComponent<CharacterController>();
                // 기준은 모델 원점(발바닥 기준 높이). 경사에서는 캐릭터 컨트롤러의 둥근 밑면이 오르막 쪽에 닿아 원점이
                // 중심 아래 바닥보다 더 뜬다(25°에서 +3.7cm) → 몸 중심 바닥이 아니라 모델 원점에서 낮은 발 바닥까지 내린다.
                float baseY = transform.position.y;
                float want = (lockAllowed && playerCC != null && playerCC.isGrounded) ? Mathf.Clamp(baseY - Mathf.Min(gL, gR), 0f, 0.35f) : 0f;
                hipDrop = Mathf.SmoothDamp(hipDrop, want, ref hipDropVel, 0.1f, 1.5f, dt); // 지수 방식은 첫 프레임에 크게 움직여 골반이 튀었다
                if (hipDrop > 0.001f) hips.position += Vector3.down * hipDrop;
            }
            // 지면 따라가기(2026-12-03 경사로): 클립은 평평한 바닥(모델 원점, 골반을 내린 만큼 함께 내려감) 기준이다.
            // 판정(디딤·휘두름·최소 높이)은 "클립 바닥 대비 발바닥 높이(soleRel)"로 — 경사로에서도 평지와 같게.
            // 발은 그 발 아래 실제 바닥만큼 옮긴다(offset). 접지 중이고 차이가 40cm 이내일 때만(공중·난간 끝에서 끌려 내려가지 않게).
            if (playerCC == null) playerCC = player.GetComponent<CharacterController>();
            bool grounded = playerCC != null && playerCC.isGrounded;
            float flatRef = transform.position.y - hipDrop;
            float vBody = player.PlanarVelocity.magnitude;
            foreach (var f in new[] { lLock, rLock })
            {
                Vector3 clipPos = f.foot.position;
                Quaternion clipRot = f.foot.rotation;
                float ground = GroundY(clipPos, fallback, out Vector3 gNormal);
                float soleAbs = SoleY(f) - ground;           // 실제 바닥 대비
                float soleRel = SoleY(f) - flatRef;          // 클립 바닥 대비(판정용)
                float offset = (lockAllowed && grounded && Mathf.Abs(ground - flatRef) < 0.4f) ? ground - flatRef : 0f;
                float sole = lockAllowed ? soleRel : soleAbs;

                bool allow = lockAllowed && footLock && !player.MotionLocked;
                // 디딤: 클립상 발이 바닥 근처에서 월드 기준으로 거의 멈춰 있음 / 휘두름: 들림 또는 분명히 빠른 이동
                float vClip = 0f;
                if (f.hasPrev) { Vector3 dv = clipPos - f.prevClip; dv.y = 0f; vClip = dv.magnitude / dt; }
                f.prevClip = clipPos; f.hasPrev = true;
                f.dbgSole = sole; f.dbgV = vClip;
                // 발이 바닥 높이(0.5cm 이하)까지 내려왔으면 속도 기준을 넉넉히: 방향을 꺾는 동안 내려온 발이 몸 회전 때문에
                // 월드에서 초속 0.9~1.5m로 쓸려 고정되지 못하고 4프레임 미끄러졌다(2026-12-04). 공중 휘두름은 몸속도의 2배 안팎이라 안 걸린다.
                float plantV = Mathf.Max(0.8f, vBody * 0.6f), swingV = Mathf.Max(1.2f, vBody * 0.9f); // 디딤·휘두름 속도 기준(한 곳)
                bool clipPlanted = sole < plantEnter + 0.015f && (vClip < plantV
                                   || (sole < 0.005f && vClip < Mathf.Max(1.8f, vBody * 1.1f)));
                bool clipSwing = sole > plantExit || (sole > plantEnter && vClip > swingV)
                                 || vClip > Mathf.Max(2.0f, vBody * 1.3f);
                if (clipSwing) f.armed = true;
                var other = f == lLock ? rLock : lLock;
                float yawErr = Mathf.Abs(Mathf.DeltaAngle(f.lockYaw, mover.eulerAngles.y));
                if (allow)
                {
                    // 옮겨 딛는 중(호)에는 다시 고정하지 않는다 — 딛기를 끝까지 보여 준다
                    bool stepping = f.stepArc && f.w > 0.001f;
                    if (!f.locked && f.armed && clipPlanted && !stepping)
                    {
                        f.locked = true; f.armed = false;
                        f.lockPos = f.w > 0.001f ? f.lastTarget : clipPos; // 지금 보이는 발 자리에서 고정
                        f.lockRot = f.w > 0.001f ? f.lastRot : clipRot;    // 발 방향도 디딜 때 그대로
                        f.lockYaw = mover.eulerAngles.y;
                    }
                    // 몸 방향이 디딘 뒤 40° 넘게 바뀌면 놓아 새로 딛게 한다(뒤돌 때 다리가 꼬이던 문제)
                    // 2026-12-04: 제자리에서 돌며 출발할 때 두 발이 같은 프레임에 풀려 디딘 발이 없어지고 발끝이 쓸렸다(초속 3.4m)
                    // → 방향 때문에 놓는 것은 다른 발이 확실히 디뎌 있을 때만(한 발씩 옮겨 딛기). 100° 넘게 돌면 그래도 놓는다.
                    // 높이로 든 것이 아니라 빠르기만으로 휘두름이면(멈추며 대기 동작으로 바뀔 때 클립 발이 한 프레임 크게 움직임)
                    // 역시 다른 발이 디뎌 있을 때만 놓는다(멈출 때 두 발이 함께 풀려 둘 다 4~7cm 떴다, 2026-12-04)
                    // (멈추는 중일 때만 — 걷는 중 방향을 꺾을 때 이 규칙이 놓아야 할 발을 붙들어 무릎이 꼬였다)
                    else if (f.locked && ((clipSwing && (sole > plantEnter || vBody > 0.3f || (other.locked && other.w > 0.9f)))
                             || (clipPos - f.lockPos).sqrMagnitude > lockRelease * lockRelease
                             || (yawErr > 40f && ((other.locked && other.w > 0.9f) || yawErr > 100f))))
                    {
                        f.locked = false;
                        f.stepArc = !clipSwing; // 바닥에 있는 채로 놓음 → 들어 옮김
                        if (f.stepArc) f.armed = true; // 옮겨 딛은 뒤 클립 발이 바닥에 있으면 다시 고정
                    }
                }
                else f.locked = false;
                f.w = Mathf.MoveTowards(f.w, f.locked ? 1f : 0f, dt / (f.locked ? 0.05f : 0.2f));

                Vector3 target = clipPos;
                Quaternion footRot = clipRot;
                if (f.w > 0.001f)
                {
                    footRot = Quaternion.Slerp(clipRot, f.lockRot, f.w);
                    Vector3 lp = f.lockPos; lp.y = clipPos.y; // 높이는 클립(발목 굴림)을 따르고 수평만 고정
                    target = Vector3.Lerp(clipPos, lp, f.w);
                    // 땅 높이는 실제로 발을 놓을 자리에서 다시 잰다(2026-12-04: 경사에서 돌아설 때 놓은 발은 클립 발보다 0.5m 뒤(오르막 쪽)에
                    // 있는데 클립 발 아래(내리막, 20cm 넘게 낮음) 땅으로 맞춰 경사면에 묻힌 채 끌렸다)
                    if (lockAllowed && grounded && (target - clipPos).sqrMagnitude > 0.0004f)
                    {
                        float gT = GroundY(target, ground, out Vector3 nT);
                        if (Mathf.Abs(gT - flatRef) < 0.4f) { offset = gT - flatRef; ground = gT; gNormal = nT; }
                    }
                }
                float lift = -sole - 0.005f;                        // 바닥 아래면 바닥까지
                if (f.locked && f.w > 0.5f) lift = -sole;           // 디딘 발은 바닥에 정확히
                // 휘두르는 발은 최소 높이까지(VARCO 걷기는 내딛는 발 뒤꿈치가 바닥을 긁으며 지나간다)
                // 2026-12-07: 들기가 몸속도×1.1에서 시작해 ×1.6에서야 다 들려, 디딤 기준(×0.6)과의 사이에서 발이 바닥 2cm 안으로
                // 초속 1.4~2.8m 쓸려 지나갔다(사람처럼 조작 시험 "디딘 발 미끄러짐" 274프레임) → 디딤 기준에서 들기 시작해 휘두름 기준에서 다 든다
                // 속도는 클립 발과 실제 보이는 발(놓은 뒤 따라잡는 중엔 클립보다 빠름) 중 빠른 쪽. 몸이 거의 서 있으면(0.1~0.3 m/s) 들지 않는다:
                // 멈추며 대기 동작으로 바뀔 때 클립 발이 빨리 움직여 웅크려 멈춘 발이 9cm 떴다(2026-12-07 시험)
                Vector3 dT = target - f.lastTarget; dT.y = 0f;
                float vOut = f.lastTarget != Vector3.zero ? dT.magnitude / dt : 0f;
                float swingK = lockAllowed && !f.locked
                    ? Mathf.InverseLerp(plantV, swingV, Mathf.Max(vClip, vOut)) * Mathf.InverseLerp(0.1f, 0.3f, vBody) : 0f;
                if (swingK > 0f) lift = Mathf.Max(lift, (swingClearance - sole) * swingK);
                // 바닥에 있는 채로 놓은 발은 짧은 호(최고 7cm)로 들어 옮겨 딛는다
                if (f.stepArc)
                {
                    if (f.locked || f.w <= 0.001f) f.stepArc = false;
                    else lift = Mathf.Max(lift, -sole + 0.07f * Mathf.Sin(Mathf.PI * f.w)); // 바닥 기준 높이(클립 발이 바닥 아래여도)
                }
                // 놓은 발이 고정 자리에서 클립 발 자리로 따라잡는 동안도 들어서 옮긴다(2026-12-04: 클립 발이 낮게 휘두르는 출발 걸음에서
                // 따라잡는 발이 바닥 1~2cm로 초속 5m 쓸려 지나갔다). 따라잡을 거리 5cm부터 최고 6cm 호.
                else if (lockAllowed && !f.locked && f.w > 0.001f)
                {
                    Vector3 gap = f.lockPos - clipPos; gap.y = 0f;
                    float arc = Mathf.Clamp01((gap.magnitude - 0.05f) / 0.1f) * 0.06f;
                    // 바닥 기준 높이: 출발 걸음에선 클립 발이 바닥보다 5cm 아래라, 클립 기준으로 더하면 바닥 1cm로 쓸려 지나갔다
                    if (arc > 0f) lift = Mathf.Max(lift, -sole + arc * Mathf.Sin(Mathf.PI * Mathf.Clamp01(f.w)));
                }
                if (lift < 0f && !(f.locked && f.w > 0.5f)) lift = 0f; // 내리는 것은 디딘 발만
                // 휘두르는 발은 발끝 아래 바닥 기준으로도 최소 높이를 지킨다(경사로 오르막에서 발끝이 경사면을 긁으며 지나갔다)
                if (f.toe != null && swingK > 0f)
                {
                    Vector3 toeNow = f.toe.position;
                    float toeAfter = toeNow.y + offset + lift;
                    float need = GroundY(toeNow, ground) + swingClearance * swingK - toeAfter;
                    if (need > 0f) lift += need;
                }
                target.y += offset + lift;
                if ((target - clipPos).sqrMagnitude > 1e-8f || f.w > 0.001f)
                {
                    Vector3 knee = f.low.position;
                    Vector3 mid = (f.up.position + clipPos) * 0.5f;
                    // 무릎 방향: 클립 무릎이 엉덩이-발 선에서 벗어난 쪽. 2026-12-08 동작 검수: 다리가 거의 다 펴지면(칼 런지 시작 F50→51)
                    // 이 벗어남이 1~2cm로 줄어 방향이 한 프레임에 뒤집혔다(허벅지 비틀림 −0.03→+1.86) → 벗어남이 작을수록
                    // 몸 앞쪽(무릎이 늘 향하는 쪽)으로 섞는다. 6cm 넘게 굽어 있으면 클립 방향 그대로.
                    Vector3 legAxis = clipPos - f.up.position;
                    Vector3 bendDir = Vector3.ProjectOnPlane(knee - mid, legAxis);
                    Vector3 fwdBend = Vector3.ProjectOnPlane(mover.forward, legAxis);
                    if (fwdBend.sqrMagnitude < 1e-6f) fwdBend = mover.forward;
                    float bendK = Mathf.InverseLerp(0.015f, 0.06f, bendDir.magnitude);
                    Vector3 pole = bendDir.sqrMagnitude > 1e-8f ? Vector3.Slerp(fwdBend.normalized, bendDir.normalized, bendK) : fwdBend.normalized;
                    TwoBoneIK(f.up, f.low, f.foot, target, knee + pole * 0.3f, 1f);
                }
                // 경사 발 기울이기: 바닥 가까이 있을수록 발바닥을 경사면과 평행하게
                if (lockAllowed && Vector3.Angle(gNormal, Vector3.up) > 2f && Vector3.Angle(gNormal, Vector3.up) < 45f)
                {
                    float near = 1f - Mathf.Clamp01((sole + Mathf.Max(0f, lift)) / 0.12f);
                    footRot = Quaternion.Slerp(footRot, Quaternion.FromToRotation(Vector3.up, gNormal) * footRot, near);
                }
                if ((target - clipPos).sqrMagnitude > 1e-8f || f.w > 0.001f || footRot != clipRot) f.foot.rotation = footRot;
                // 발끝 맞춤: 발끝이 그 아래 바닥보다 낮으면 발목을 축으로 들어 올리고, 디딘 발의 발끝이 뜨면 내린다
                if (lockAllowed && f.toe != null)
                {
                    Vector3 ank = f.foot.position, toeP = f.toe.position;
                    float gToe = GroundY(toeP, ground);
                    float pen = gToe + 0.005f - toeP.y;                 // +: 파고듦
                    bool planted = f.locked && f.w > 0.5f;
                    if (pen > 0f || (planted && pen < -0.01f && sole < 0.03f))
                    {
                        Vector3 v = toeP - ank;
                        Vector3 flat = Vector3.ProjectOnPlane(v, Vector3.up);
                        if (flat.sqrMagnitude > 1e-4f && v.magnitude > 0.02f)
                        {
                            Vector3 axis = Vector3.Cross(Vector3.up, flat.normalized); // 이 축으로 +회전하면 발끝이 내려감
                            float ang = Mathf.Asin(Mathf.Clamp(pen / v.magnitude, -0.6f, 0.6f)) * Mathf.Rad2Deg;
                            f.foot.rotation = Quaternion.AngleAxis(-ang, axis) * f.foot.rotation;
                        }
                    }
                    footRot = f.foot.rotation;
                }
                f.lastTarget = target;
                f.lastRot = footRot;
            }
        }

        void AssistPose(float dt)
        {
            Vector3 up = Vector3.up;
            Vector3 fwd = mover.forward;
            Vector3 right = mover.right;
            if (overlaySuppressed) { if (slideUpright > 0.001f) { UprightTorso(slideUpright, slideMaxRecline); UntwistTorso(slideUpright, slideMaxTwist); } FeetPass(dt, false); return; } // 파쿠르·암살 클립 재생 중: 클립 그대로(바닥 아래 발만 올림)
            ApplyLean(dt, fwd, right);
            if (player != null)
            {
                crouch = Mathf.Lerp(crouch, player.IsCrouching ? 1f : 0f, 1f - Mathf.Exp(-8f * dt));
                bool parkour = vaultWeight > 0.01f || slideWeight > 0.01f;
                if (crouch > 0.01f && !parkour && assassinT < 0f) ApplyStealthCrouch(right, crouch);
                if (crouch < 0.99f && !parkour && assassinT < 0f) ApplyStandingStyle(right, 1f - crouch);
                if (!parkour && assassinT < 0f) ClampArmSpread(fwd, ApplySituationArms(dt, right));
                ApplyParkour(fwd, right);
                ApplyAssassinate(dt, right);
            }

            // 경비병 머리 둘러보기(상태별)
            float yawT = 0f, pitchT = 0f;
            if (guard != null && !guard.IsKnockedOut)
            {
                float t = Time.time + lookPhase;
                Vector3 delta = mover.position - lastMoverPos;
                lastMoverPos = mover.position;
                bool moving = delta.sqrMagnitude > 0.0004f;
                switch (guard.State)
                {
                    case GuardState.Patrol:
                        yawT = Mathf.Sin(t * (moving ? 0.45f : 0.7f)) * (moving ? 18f : 38f);
                        pitchT = Mathf.Sin(t * 0.31f) * 4f;
                        break;
                    case GuardState.Search:
                        yawT = Mathf.Sin(t * 0.9f) * (guard.IsLookingAround ? 15f : 40f);
                        break;
                    default:
                        if (guard.player != null && (guard.CanSeePlayer || guard.State == GuardState.Alert))
                        {
                            Vector3 to = guard.player.HeadPoint - (head != null ? head.position : mover.position + up * 1.6f);
                            Vector3 flat = Vector3.ProjectOnPlane(to, up);
                            yawT = Mathf.Clamp(Vector3.SignedAngle(fwd, flat, up), -70f, 70f);
                            pitchT = Mathf.Clamp(-Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg, -30f, 30f);
                        }
                        else yawT = Mathf.Sin(t * 1.1f) * 30f;
                        break;
                }
            }
            float k = 1f - Mathf.Exp(-5f * dt);
            lookYaw = Mathf.Lerp(lookYaw, yawT, k);
            lookPitch = Mathf.Lerp(lookPitch, pitchT, k);
            if (Mathf.Abs(lookYaw) > 0.05f || Mathf.Abs(lookPitch) > 0.05f)
            {
                if (chest != null) Rotate(chest, up, lookYaw * 0.2f);
                if (neck != null) { Rotate(neck, up, lookYaw * 0.35f); Rotate(neck, right, lookPitch * 0.4f); }
                if (head != null) { Rotate(head, up, lookYaw * 0.45f); Rotate(head, right, lookPitch * 0.6f); }
            }

            // 제압: 오른팔을 들어 앞으로 내려친다
            if (strikeT >= 0f)
            {
                strikeT += dt;
                float n = strikeT / StrikeDuration;
                if (n >= 1f) strikeT = -1f;
                else
                {
                    float w = n < 0.35f ? n / 0.35f : 1f - (n - 0.35f) / 0.65f;
                    float chop = n < 0.35f ? -120f * w : Mathf.Lerp(-120f, -40f, (n - 0.35f) / 0.65f) * w;
                    Rotate(rUpperArm, right, chop);
                    Rotate(rLowerArm, right, -40f * w);
                    Rotate(spine, right, 18f * w);
                    Rotate(lUpperArm, right, -50f * w);
                }
            }

            if (player != null) ClampHeadTilt(maxHeadTilt);

            if (player != null)
            {
                bool parkourNow = vaultWeight > 0.01f || slideWeight > 0.01f;
                FeetPass(dt, !parkourNow && assassinT < 0f && strikeT < 0f);
            }
        }

        // 머리 꺾임 상한(2026-12-08 동작 검수): 피격 클립에서 머리가 0.12초 만에 숙였다(−0.9) 뒤로 젖혀져(+1.6, 범위 밖)
        // 목이 꺾인 채찍질처럼 보였다 → 머리가 목 방향(바인드 자세 기준)에서 이 각도 넘게 꺾이지 않게 한다(플레이어만)
        [Header("머리 꺾임 상한(2026-12-08)")]
        [Tooltip("머리가 목 방향에서 꺾일 수 있는 최대 각(도)")]
        public float maxHeadTilt = 32f;
        Vector3 headUpLocal; bool hasHeadRef;

        void ClampHeadTilt(float maxDeg)
        {
            if (!hasHeadRef || neck == null || head == null) return;
            Vector3 neckDir = head.position - neck.position;
            if (neckDir.sqrMagnitude < 1e-6f) return;
            Vector3 headUp = head.rotation * headUpLocal;
            float ang = Vector3.Angle(headUp, neckDir);
            if (ang <= maxDeg) return;
            Vector3 to = Vector3.RotateTowards(headUp, neckDir.normalized, (ang - maxDeg) * Mathf.Deg2Rad, 0f);
            head.rotation = Quaternion.FromToRotation(headUp, to) * head.rotation;
        }

        /// <summary>발목·발끝 본 중 가장 낮은 높이(발끝이 바닥을 뚫지 않게)</summary>
        float LowestFootY()
        {
            float y = Mathf.Min(lFoot.position.y, rFoot.position.y);
            if (lToe != null) y = Mathf.Min(y, lToe.position.y);
            if (rToe != null) y = Mathf.Min(y, rToe.position.y);
            return y;
        }

        /// <summary>
        /// 두 관절 IK(어깨→팔꿈치→손, 골반→무릎→발): 끝(c)이 target에 오도록 a·b를 돌린다. 굽는 방향은 pole 쪽.
        /// weight만큼 현재 끝 위치에서 target으로 섞는다. Generic 리그라 Unity Humanoid IK를 못 써서 직접 푼다.
        /// </summary>
        public static void TwoBoneIK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float weight)
        {
            if (a == null || b == null || c == null || weight <= 0.001f) return;
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            target = Vector3.Lerp(pc, target, weight);
            float lab = (pb - pa).magnitude, lbc = (pc - pb).magnitude;
            if (lab < 1e-4f || lbc < 1e-4f) return;
            Vector3 at = target - pa;
            float dist = at.magnitude;
            if (dist < 1e-4f) return;
            Vector3 dir = at / dist;
            float lat = Mathf.Clamp(dist, Mathf.Abs(lab - lbc) + 1e-3f, lab + lbc - 1e-3f);
            float cosA = Mathf.Clamp((lab * lab + lat * lat - lbc * lbc) / (2f * lab * lat), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 toPole = Vector3.ProjectOnPlane(pole - pa, dir);
            if (toPole.sqrMagnitude < 1e-6f) toPole = Vector3.ProjectOnPlane(pb - pa, dir);
            if (toPole.sqrMagnitude < 1e-6f) return;
            Vector3 bend = toPole.normalized;
            Vector3 wantB = pa + dir * (cosA * lab) + bend * (sinA * lab);
            a.rotation = Quaternion.FromToRotation(pb - pa, wantB - pa) * a.rotation;
            pb = b.position; pc = c.position;
            Vector3 wantC = pa + dir * lat;
            b.rotation = Quaternion.FromToRotation(pc - pb, wantC - pb) * b.rotation;
        }

        static void Rotate(Transform bone, Vector3 axis, float angle)
        {
            if (bone == null || Mathf.Approximately(angle, 0f)) return;
            bone.rotation = Quaternion.AngleAxis(angle, axis) * bone.rotation;
        }
    }
}

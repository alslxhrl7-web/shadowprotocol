using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 애니메이션 없는 리깅 캐릭터용 절차적 포즈.
    /// T-포즈 팔 내리기, 이동 속도 기반 걷기 흔들기, 상하 흔들림, 웅크리기 낮추기.
    /// Humanoid면 Animator.GetBoneTransform, 아니면 본 이름으로 찾는다.
    /// 모델 루트(캐릭터 오브젝트의 자식)에 붙인다.
    /// </summary>
    public partial class CharacterProceduralPose : MonoBehaviour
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
                upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest); // 없으면 null(척추·가슴만 씀)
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
            // 고개 좌우 돌림 기준(2026-12-09 후드): 바인드 자세의 몸 앞·위 방향을 머리·가슴 로컬로 기억
            yawChest = upperChest != null ? upperChest : chest;
            if (head != null && yawChest != null)
            {
                Vector3 f0 = transform.forward, u0 = transform.up;
                headFwdLocal = Quaternion.Inverse(head.rotation) * f0;
                chestFwdLocal = Quaternion.Inverse(yawChest.rotation) * f0;
                chestUpLocal = Quaternion.Inverse(yawChest.rotation) * u0;
                hasYawRef = true;
            }

            bones = new[] { hips, spine, lUpperArm, rUpperArm, lLowerArm, rLowerArm, lUpperLeg, rUpperLeg, lLowerLeg, rLowerLeg };
            rest = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) rest[i] = bones[i].localRotation;
            if (lFoot != null && rFoot != null) restFootHeight = LowestFootY() - mover.position.y;
            footRest = new[] { lFoot != null ? lFoot.localRotation : Quaternion.identity, rFoot != null ? rFoot.localRotation : Quaternion.identity };
            if (player != null && animator != null && animator.isHuman) InitPlayerRig();
            else if (player == null && guard != null && animator != null && animator.isHuman) InitGuardRig();
        }

        // ---------------- 적 NPC(경비·대장) 손가락·가동 범위(2026-12-08 적 NPC 검수) ----------------
        // 검수: 경비 모델에 손가락 뼈가 없어 손이 늘 쫙 편 채였고(싸움 자세·공격·쓰러짐 모두), 클립의 어깨(Shoulder Front-Back −2.02 거의 모든 프레임)·
        // 발 비틀림(−1.31)·머리(둘러보기 더해 Turn +1.45, 피격 Nod +1.20)가 범위를 넘었다.
        // → 모델에 손가락 뼈를 넣고(Blender, GuardFingerAvatar로 아바타 연결) 클립에 손가락 곡선이 없으니 여기서 상황별 손가락 자세를 준다
        //   (평소 살짝 굽힘, 전투 중 주먹, 기절·쓰러짐 힘 빠짐). 범위 넘음은 플레이어와 같은 ClampMuscles(넘친 몫은 이웃 마디가 받음)·머리 꺾임 상한으로 들인다.
        //   허벅지(골반 나눔)·실측 보정(GetHumanPose 매 프레임)은 발 고정 IK가 없는 경비에 발 끌림·비용이 커서 넣지 않았다.
        [Header("적 NPC 손가락(2026-12-08)")]
        [Tooltip("평소 손가락 굽힘(근육값, −1 = 다 접음): 검지·중지·약지·소지 순, 마디 1·2·3")]
        public Vector3[] guardRelaxed = { new Vector3(-0.25f, -0.35f, -0.25f), new Vector3(-0.3f, -0.4f, -0.3f), new Vector3(-0.35f, -0.45f, -0.3f), new Vector3(-0.4f, -0.5f, -0.35f) };
        [Tooltip("주먹(전투 중) 손가락 굽힘")]
        public Vector3 guardFist = new Vector3(-0.9f, -0.95f, -0.75f);
        [Tooltip("엄지 마디 1·2·3: 평소 / 주먹")]
        public Vector3 guardThumbRelaxed = new Vector3(0f, -0.15f, -0.2f), guardThumbFist = new Vector3(-0.2f, -0.6f, -0.6f);
        [Tooltip("기절·쓰러짐 때 힘 빠진 손가락 굽힘(네 손가락 공통)")]
        public Vector3 guardLimp = new Vector3(-0.15f, -0.25f, -0.2f);

        struct FingerJoint { public MuscleLimit m; public int finger, seg; }
        FingerJoint[] guardFingers;
        GuardCombat guardCombat;
        float guardFistW, guardLimpW, guardRunW;
        [Tooltip("경비가 달릴 때 손가락(마디 1·2·3). 2026-12-16 2차: 주먹을 0.7만큼 섞었더니 손끝만 굽고 뿌리 마디가 펴져 갈고리처럼 벌어졌다(반장 사진)\n" +
                 "→ 달리는 사람처럼 뿌리 마디를 가장 많이, 손끝은 덜 굽힌 따로 된 자세")]
        public Vector3 guardRunHand = new Vector3(-0.8f, -0.75f, -0.4f), guardRunThumb = new Vector3(-0.15f, -0.5f, -0.35f);
        [Tooltip("경비가 달릴 때 팔이 몸 옆으로 벌어져도 되는 각(도). 2026-12-16")]
        public float guardRunArmMax = 22f;
        [Tooltip("경비 머리·목 보정량을 따라가는 시간(초) — 상한이 걸리고 풀릴 때 머리 튐 방지")]
        public float guardHeadCorrTime = 0.04f;
        Quaternion guardHeadCorr = Quaternion.identity, guardNeckCorr = Quaternion.identity;
        bool guardRig;

        void InitGuardRig()
        {
            lShoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            rShoulder = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
            guardCombat = GetComponentInParent<GuardCombat>();
            CalibrateMuscles();
            var list = new System.Collections.Generic.List<FingerJoint>();
            string[] fn = { "Thumb", "Index", "Middle", "Ring", "Little" };
            foreach (var m in bodyLimits)
            {
                if (!m.name.EndsWith("Stretched")) continue;
                int f = System.Array.FindIndex(fn, x => m.name.Contains(" " + x + " "));
                int s = m.name.Contains(" 1 ") ? 0 : m.name.Contains(" 2 ") ? 1 : 2;
                if (f >= 0) list.Add(new FingerJoint { m = m, finger = f, seg = s });
            }
            guardFingers = list.ToArray();
            guardRig = bodyLimits.Length > 0;
        }

        // ---------------- 기절체 끌기(2026-12-08, 사용자: "끌고 갈 때 조금 떨어져 있는 모양 → 끌고 가는 모양이 확실하게") ----------------
        // 전: 쓰러진 경비 루트를 플레이어 1.15m 뒤에 따라오게 옮기기만 해 손이 닿지 않고 떨어져 미끄러져 왔다.
        // 후: 플레이어는 몸 쪽을 보고 뒷걸음, 몸을 뒤로 실어 두 손으로 경비 손목을 당긴다(DragGrip). 몸이 놓일 자리는 PlayerTools.UpdateDrag가 dragHold로 정한다.
        //     경비는 골반을 바닥에 둔 채 상체(척추·가슴)를 들어 목 뿌리가 그 점에 오게 한다 — 두 캐릭터가 같은 점을 쓰므로 실행 순서와 무관하게 손과 옷깃이 맞는다.
        [System.NonSerialized] public bool dragHeld;          // 경비: 지금 끌려가는 중
        [System.NonSerialized] public Vector3 dragHold;       // 잡는 점(월드, 두 손 가운데 = 경비 목 뿌리 목표)
        [System.NonSerialized] public Vector3 dragHipsLocal, dragTorsoDirLocal; // 경비 루트 기준 골반 자리·골반→목 수평 방향(누운 클립 자세)
        [System.NonSerialized] public float dragTorsoLen;     // 골반→목 길이
        [System.NonSerialized] public bool dragInfo;
        [System.NonSerialized] public Vector3 dragNeckErr;   // 들고 난 뒤 잡는 점 − 목(월드) — PlayerTools가 몸 자리를 이만큼 당겨 맞춘다
        float dragLiftW, dragShift;  // dragShift = 몸 자리만으로 모자란 거리를 골반째 더 옮긴 양(m)
        Vector3 dragShiftDir;
        // 2026-12-22 끌기 다시(두 손목을 잡아당기는 자세): 상체는 바닥에서 조금만 들린다. 목 높이(m, 바닥 기준)
        const float DragShiftMax = 0.15f;
        // 2026-12-22 3차: 목 높이는 DragGrip이 정한다 — 끄는 사람의 손(팔을 편 높이)에 경비 팔이 약 55° 올라가 닿는 높이. 바닥 기준 m
        [System.NonSerialized] public float dragNeckHeight = 0.34f;
        Vector3 dragAim;             // 이번 프레임 목이 갈 점(골반에서 잡는 점 쪽으로, 높이는 dragNeckHeight)

        /// <summary>끌기: 팔이 펴지도록 몸을 끄는 사람에게서 need(m)만큼 더 떼어 놓는다(DragGrip). 앞뒤 성분만 — 옆을 섞으면 끄는 방향이 돌아간다</summary>
        public void DragPull(float need, Vector3 dir, float dt)
        {
            dragNeckErr = dir * Mathf.Clamp(need, -0.4f, 0.4f);
            dragShift = Mathf.MoveTowards(dragShift, Mathf.Clamp(dragShift + need, 0f, DragShiftMax), 0.25f * dt); dragShiftDir = dir;
        }

        void GuardDragLift(float dt)
        {
            if (hips == null || spine == null || neck == null || guard == null) return;
            Transform root = guard.transform;
            Vector3 hp = hips.position, tp = neck.position;
            dragHipsLocal = root.InverseTransformPoint(hp);
            Vector3 td = root.InverseTransformDirection(tp - hp); td.y = 0f;
            dragTorsoDirLocal = td; dragTorsoLen = (tp - hp).magnitude; dragInfo = true;
            dragLiftW = Mathf.MoveTowards(dragLiftW, dragHeld && guard.IsKnockedOut ? 1f : 0f, dt / 0.35f);
            if (dragLiftW < 0.001f) { dragShift = 0f; dragNeckErr = Vector3.zero; return; }
            float w = Mathf.SmoothStep(0f, 1f, dragLiftW);
            if (Time.deltaTime > 0f) hips.position += dragShiftDir * (dragShift * w); // 일시정지 프레임에는 쌓이므로 더하지 않는다
            Vector3 toHold = dragHold - hips.position; toHold.y = 0f; float rise = root.position.y + dragNeckHeight - hips.position.y;
            dragAim = hips.position + toHold.normalized * Mathf.Sqrt(Mathf.Max(dragTorsoLen * dragTorsoLen - rise * rise, 0.04f)) + Vector3.up * rise;
            // 골반→목 선을 잡는 점 쪽으로 돌린다. 옷깃을 잡혀 끌리는 사람은 주로 고관절이 접히고 등은 조금만 굽는다:
            // 척추·가슴에만 나누면 가슴이 가동 범위를 넘었다(끌기 6차: Chest Front-Back −1.59, 범위 약 18°)
            // → 골반 60%(다리는 바닥에 그대로 두어 고관절 굽힘) → 척추는 남은 것의 45% → 가슴 45% → 윗가슴 35%. 마디마다 다시 잰다.
            // 마지막 마디가 남은 각도를 다 맡으면 짧은 윗가슴에 몰렸다(끌기 7차: UpperChest −1.88) → 조금 남긴다
            Quaternion lLeg = lUpperLeg != null ? lUpperLeg.rotation : Quaternion.identity, rLeg = rUpperLeg != null ? rUpperLeg.rotation : Quaternion.identity;
            // 2026-12-11 Fable 2차: 골반을 아무 축(FromToRotation)으로 돌리면 옆구름·수평 돌림이 섞이고, 허벅지 세계 회전을 되돌리면
            // 그 성분이 그대로 고관절 돌림이 되어 끌리는 경비 무릎이 몸 기준 77~79° 돌아갔다(사무동 130프레임 넘게)
            // → 골반은 좌우(두 고관절을 잇는) 축으로만 굽힌다(= 고관절 굽힘만). 나머지는 척추·가슴이 맡는다.
            if (lUpperLeg != null && rUpperLeg != null) LiftJointAxis(hips, 0.6f * w, rUpperLeg.position - lUpperLeg.position);
            else LiftJoint(hips, 0.6f * w);
            if (lUpperLeg != null) lUpperLeg.rotation = lLeg;
            if (rUpperLeg != null) rUpperLeg.rotation = rLeg;
            Transform c2 = chest != null && chest != spine ? chest : null, c3 = upperChest != null && upperChest != c2 ? upperChest : null;
            LiftJoint(spine, 0.45f * w);
            if (c2 != null) LiftJoint(c2, 0.45f * w);
            if (c3 != null) LiftJoint(c3, 0.35f * w);
            // 팔은 DragGrip(967)이 두 손목을 주인공 손 자리로 당겨 올린다
            if (!dragHeld) dragNeckErr = Vector3.zero;
        }

        /// <summary>끌기: 정해진 축 하나로만 돌려 목이 잡는 점 쪽을 향하게(축에 수직인 면에서 잰 각의 frac만큼)</summary>
        void LiftJointAxis(Transform j, float frac, Vector3 axis)
        {
            if (j == null || frac <= 0f || axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            Vector3 pv = j.position;
            Vector3 a = Vector3.ProjectOnPlane(neck.position - pv, axis), b = Vector3.ProjectOnPlane(dragAim - pv, axis);
            if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return;
            j.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(a, b, axis) * frac, axis) * j.rotation;
        }

        /// <summary>끌기: 이 마디를 축으로 목이 잡는 점 쪽을 향하도록 남은 각도의 frac만큼 돌린다</summary>
        void LiftJoint(Transform j, float frac)
        {
            if (j == null || frac <= 0f) return;
            Vector3 pv = j.position;
            j.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(neck.position - pv, dragAim - pv), frac) * j.rotation;
        }

        // 끌 때 상체 숙임(도) / 골반 낮춤(m) / 골반 뒤로(m). 2026-12-22: 50 · 0.30 · 0.10은 머리가 경비 가슴 위까지 숙여졌다
        // 3차: 33 · 0.32 · 0.18도 손을 바닥 가까이(0.66m) 두니 깊이 쪼그려 앉았다 → 손 자리를 어깨에서 팔을 편 곳으로 바꾸고(DragGrip)
        //   무릎은 조금만 굽혀 엉덩이를 뒤로 빼고 상체를 세운다(줄다리기처럼). 경비는 그 손 높이에 맞춰 상체가 더 들린다
        // → 무릎을 더 굽혀 엉덩이를 뒤로 빼고 상체는 세워, 팔을 뻗은 채 몸무게로 당긴다. 모델에 저장된 옛 값이 덮지 않게 상수로 둔다
        const float DragLean = 10f, DragHipDrop = 0.18f, DragHipBack = 0.15f;
        [System.NonSerialized] public bool dragging;          // 플레이어: 지금 끄는 중(PlayerTools가 매 프레임)
        /// <summary>등 뒤 암살 클립 중: 칼 쥔 오른팔 위팔 비틀림(Right Arm Twist)을 실측 범위 보정에서 뺀다 — 팔꿈치를 내려 소매가 상처를 덜 가리게(2026-12-22 암살 작업 요청). 아래팔 · 손목 범위는 그대로</summary>
        bool StabArmFree => clipTakedown && player != null;
        [System.NonSerialized] public bool clipTakedown;      // 플레이어: 지상 암살 클립 재생 중(PlayerTools.AssassinRoutine) — 발 고정을 lockReleaseClip초에 놓음
        float dragW;

        void ApplyDragPose(float dt, Vector3 fwd, Vector3 right)
        {
            dragW = Mathf.MoveTowards(dragW, dragging ? 1f : 0f, dt / 0.25f);
            float w = Mathf.SmoothStep(0f, 1f, dragW);
            if (w < 0.001f) return;
            float stand = 1f - crouch;
            LowerHipsKeepFeet((Vector3.down * DragHipDrop - fwd * DragHipBack) * w * stand);
            Rotate(spine, right, DragLean * 0.6f * w);
            if (chest != null && chest != spine) Rotate(chest, right, DragLean * 0.4f * w);
            if (head != null) Rotate(head, right, -DragLean * 0.45f * w); // 숙인 만큼 고개는 들어 끄는 몸을 본다
            // 손 방향 · 손가락: 두 몸의 자세가 다 정해진 뒤 두 손목을 감아쥔다(DragGrip, 2026-12-22)
            if (dragging && !dragGripAdded && player != null) { dragGripAdded = true; if (player.GetComponent<DragGrip>() == null) player.gameObject.AddComponent<DragGrip>(); }
        }
        bool dragGripAdded, turnOnGround;

        /// <summary>경비 마무리: 범위 보정 → 머리 꺾임 상한 → 발 범위 → 상황별 손가락 자세(마지막, 손가락은 근육 0점 기준으로 새로 둔다)</summary>
        void FinishGuardPose(float dt)
        {
            if (!guardRig) return;
            // 재측정(g2): 피격 클립의 머리 채찍질(Head Nod −0.75→+0.79, 6프레임)에서 머리 꺾임 상한이 걸리고 풀리는 순간 머리가 한 프레임에 12°씩 튀었다
            // (보정이 만든 튐, 전투 기본 8·선공 5 — 모두 Head 회전). 경비에는 플레이어의 관성 블렌드가 없으므로, 머리·목 보정량만 시간에 걸러 모서리를 없앤다.
            Quaternion headIn = head != null ? head.localRotation : Quaternion.identity, neckIn = neck != null ? neck.localRotation : Quaternion.identity;
            ClampMuscles(bodyLimits);
            ClampHeadTilt(maxHeadTilt);
            float kc = 1f - Mathf.Exp(-dt / Mathf.Max(guardHeadCorrTime, 1e-3f));
            if (head != null) { guardHeadCorr = Quaternion.Slerp(guardHeadCorr, head.localRotation * Quaternion.Inverse(headIn), kc); head.localRotation = guardHeadCorr * headIn; }
            if (neck != null) { guardNeckCorr = Quaternion.Slerp(guardNeckCorr, neck.localRotation * Quaternion.Inverse(neckIn), kc); neck.localRotation = guardNeckCorr * neckIn; }
            ClampMuscles(footLimits);
            ApplyWoundClutch(dt); // 2026-12-14: 찔린 경비가 상처를 움켜쥔다
            GuardDragLift(dt); // 끌려가는 상체 들기는 범위 보정 뒤(바깥 힘 — 범위 보정이 척추 굽힘을 되돌려 목이 손에 못 미쳤다, 끌기 1차 8cm)
            bool down = guard != null && guard.IsKnockedOut;
            bool fight = !down && guardCombat != null && guardCombat.Engaged;
            // 2026-12-16 사용자 "적이 뛰어올 때 손도 고쳐놔": 경비 달리기 클립(heavyguard_v2@Run)은 한 팔을 옆으로 벌리고 손바닥을 쫙 편 채 내밀었다
            // (경비 달리기 사진 앞모습). 손가락은 싸울 때만 쥐어 달릴 땐 평소(거의 편) 손이었다.
            // → 달리는 빠르기(1.2→2.6 m/s)만큼 손을 느슨히 말아 쥐고(guardRunFist), 팔 벌림을 주인공과 같은 방식으로 guardRunArmMax°까지 들인다
            float runW = down || fight ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, 2.6f, speed)); // 1차 2.5~4: 뛰기 시작한 0.5초 동안 팔이 벌어진 채 남았다
            guardRunW = Mathf.MoveTowards(guardRunW, runW, dt * 4f);
            if (guardRunW > 0.001f && mover != null) ClampArmSpread(mover.forward, guardRunArmMax, guardRunW, 0.10f, 0.25f);
            guardFistW = Mathf.MoveTowards(guardFistW, fight ? 1f : 0f, dt * 5f);   // 0.2초에 쥠
            guardLimpW = Mathf.MoveTowards(guardLimpW, down ? 1f : 0f, dt * 2.5f);  // 0.4초에 풀림
            if (guardFingers != null) // 2026-12-15: 경비도 주인공도 아닌 사람 모델(guard 없음)은 InitGuardRig를 안 거쳐 null → 매 프레임 NullReference 1만 4천 번
            foreach (var j in guardFingers)
            {
                float relax, fist;
                if (j.finger == 0) { relax = guardThumbRelaxed[j.seg]; fist = guardThumbFist[j.seg]; }
                else { relax = guardRelaxed[j.finger - 1][j.seg]; fist = guardFist[j.seg]; }
                float limp = j.finger == 0 ? guardThumbRelaxed[j.seg] * 0.5f : guardLimp[j.seg];
                float runH = j.finger == 0 ? guardRunThumb[j.seg] : guardRunHand[j.seg];
                float v = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(relax, runH, guardRunW), fist, guardFistW), limp, guardLimpW);
                v = Mathf.Clamp(v, -j.m.lim, j.m.lim);
                float ang = v >= 0f ? v * j.m.aPos : -v * j.m.aNeg;
                j.m.bone.localRotation = j.m.zero * Quaternion.AngleAxis(ang, j.m.axis);
            }
        }

        // ---------------- 플레이어 뼈대 기준값(2026-12-08 4차, 바인드 자세에서 한 번) ----------------
        Transform lShoulder, rShoulder;
        Vector3 lKneeAxisLocal = Vector3.right, rKneeAxisLocal = Vector3.right; // 허벅지 기준 무릎 경첩 축(+회전 = 굽힘)
        Vector3 hipsFwdLocal, hipsRightLocal; bool hasHipsRef;
        Vector3 lFootFwdLocal = Vector3.forward, rFootFwdLocal = Vector3.forward; // 발 기준 발끝 방향
        Vector3 lToeOffLocal, rToeOffLocal; // 발 기준 발끝 뼈 위치(월드 길이, 회전만 발 기준)
        Vector3 lFootUpLocal = Vector3.up, rFootUpLocal = Vector3.up; // 발 기준 발등 위 방향(바인드 자세 발바닥 평평, 7차 뒤꿈치 추정)

        void InitPlayerRig()
        {
            lShoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            rShoulder = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
            // 바인드 자세(T자, 다리 곧게 아래, 몸은 mover 정면): 무릎은 몸 오른쪽 축으로 +회전하면 정강이가 뒤로(굽힘)
            if (lUpperLeg != null) lKneeAxisLocal = Quaternion.Inverse(lUpperLeg.rotation) * mover.right;
            if (rUpperLeg != null) rKneeAxisLocal = Quaternion.Inverse(rUpperLeg.rotation) * mover.right;
            if (hips != null)
            {
                hipsFwdLocal = Quaternion.Inverse(hips.rotation) * mover.forward;
                hipsRightLocal = Quaternion.Inverse(hips.rotation) * mover.right;
                hasHipsRef = true;
            }
            if (lFoot != null) lFootFwdLocal = Quaternion.Inverse(lFoot.rotation) * (lToe != null ? (lToe.position - lFoot.position).normalized : mover.forward);
            if (rFoot != null) rFootFwdLocal = Quaternion.Inverse(rFoot.rotation) * (rToe != null ? (rToe.position - rFoot.position).normalized : mover.forward);
            popBones = new[] { hips, spine, chest, upperChest, neck, head, lShoulder, rShoulder, lUpperArm, rUpperArm, lLowerArm, rLowerArm,
                               lHand, rHand, lUpperLeg, rUpperLeg, lLowerLeg, rLowerLeg, lFoot, rFoot };
            popPrevFinal = new Quaternion[popBones.Length];
            popPrev2Final = new Quaternion[popBones.Length];
            popOffset = new Quaternion[popBones.Length];
            popRaw0 = new Quaternion[popBones.Length]; popPrevAng = new Vector3[popBones.Length]; popAngV0 = new Vector3[popBones.Length];
            popPred = new Quaternion[popBones.Length];
            popIsLeg = new bool[popBones.Length];
            for (int i = 0; i < popBones.Length; i++)
                popIsLeg[i] = popBones[i] != null && (popBones[i] == lUpperLeg || popBones[i] == rUpperLeg || popBones[i] == lLowerLeg || popBones[i] == rLowerLeg || popBones[i] == lFoot || popBones[i] == rFoot);
            // 발끝(앞꿈치) 뼈의 발 기준 위치: 디딘 발은 이 점을 바닥에 붙잡는다(2026-12-08 5차)
            if (lFoot != null && lToe != null) lToeOffLocal = Quaternion.Inverse(lFoot.rotation) * (lToe.position - lFoot.position);
            if (rFoot != null && rToe != null) rToeOffLocal = Quaternion.Inverse(rFoot.rotation) * (rToe.position - rFoot.position);
            if (lFoot != null) lFootUpLocal = Quaternion.Inverse(lFoot.rotation) * Vector3.up;
            if (rFoot != null) rFootUpLocal = Quaternion.Inverse(rFoot.rotation) * Vector3.up;
            CalibrateMuscles();
            InitMeasuredLimits();
        }

        void OnDestroy()
        {
            if (limitHph != null) { limitHph.Dispose(); limitHph = null; }
            DisposeHandClear(); // 2026-12-27 손 비키기 Burst 배열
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

        // 화면 밖 경비(CullUpdateTransforms)는 애니메이터가 뼈를 덮어쓰지 않는다 — 그때 AssistPose의 더하기 회전을 하면
        // 매 프레임 쌓여 고개가 178°까지 돌아갔다(2026-12-11 해부학 검사·Fable 검증에서 발견). 보이지 않으면 건너뛴다.
        Animator cullAnim; SkinnedMeshRenderer[] cullRends; bool cullInit;
        bool CulledAnimator()
        {
            if (!cullInit)
            {
                cullInit = true;
                cullAnim = GetComponentInChildren<Animator>();
                if (cullAnim == null) cullAnim = GetComponentInParent<Animator>();
                cullRends = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            }
            if (cullAnim == null || cullAnim.cullingMode == AnimatorCullingMode.AlwaysAnimate || cullRends.Length == 0) return false;
            foreach (var r in cullRends) if (r != null && r.isVisible) return false;
            return true;
        }

        void LateUpdate()
        {
            if (bones == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-5f);
            if (onRawPose != null) onRawPose(); // 측정 도구: 보정 전(애니메이터 출력) 자세를 잰다(적 NPC 검수: 경비도)
            // 2026-12-16: 이동 속도는 애니메이터 보조(assist) 경로보다 먼저 잰다. 예전엔 아래에서만 재서 경비(assist)는 speed가 늘 0이었고,
            // 그 값을 쓰는 경비 달리기 손 쥐기·팔 모으기(FinishGuardPose runW)와 경비 발 끌림 방지가 멈춰 선 것으로 보고 있었다
            Vector3 delta = mover.position - lastMoverPos;
            lastMoverPos = mover.position;
            delta.y = 0f;
            float instSpeed = delta.magnitude / dt;
            if (instSpeed > 15f) instSpeed = 0f; // 순간이동·튐 무시(웅크린 정지가 걷기처럼 보이던 문제)
            speed = Mathf.Lerp(speed, instSpeed, 1f - Mathf.Exp(-10f * dt));
            if (speed < 0.25f) speed = Mathf.Max(0f, speed - dt * 2f);
            if (assist) { if (!CulledAnimator()) AssistPose(dt); else GuardFeetWhenCulled(dt); return; }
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
            TwoBoneIKBlend(lUpperArm, lLowerArm, lHand, mouth, lLowerArm.position + down - mover.right * 0.25f, wL);
            TwoBoneIKBlend(rUpperArm, rLowerArm, rHand, rTarget, rLowerArm.position + down + mover.right * 0.25f, wR);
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
        [Tooltip("웅크려 걸을 때 두 발 중심 사이 좌우 간격 하한(m) — 발이 엇갈려 두 다리가 서로 뚫지 않게")]
        public float crouchMinFootGap = 0.17f;
        [Tooltip("걷는 동안 골반을 올림(m): 줄인 보폭에서 뒷무릎이 바닥에 닿지 않게")]
        public float crouchStrideHipRaise = 0.06f;
        float crouchMoveW;
        CharacterAnimDriver animDriver;
        /// <summary>지금 웅크려 걷기 보폭 배율(CharacterAnimDriver가 재생 속도를 이만큼 빠르게 해 발이 미끄러지지 않게)</summary>
        public float CrouchStrideNow => Mathf.Lerp(Mathf.Lerp(1f, crouchStrideScale, crouchMoveW * crouch), 1f, rawW); // 클립 그대로면 보폭도 클립 그대로

        // 서서 걷기·뛰기 보폭 늘이기(2026-12-13 사용자 "언리얼에서의 장점도 가져다가 두개의 장점을 섞어서"): 언리얼 Stride Warping + 골반 맞추기.
        // 게임 걷기 1.7 m/s가 클립 고유 1.2 m/s보다 빠른 만큼을 예전엔 재생 속도로만(1.4배) 맞춰 걸음이 종종걸음이 됐다.
        // 사람은 빨리 걸을 때 걸음 수와 보폭을 함께 늘리므로 속도 비율의 strideWarpShare 제곱만큼 보폭(발의 앞뒤 거리, 골반 기준)을 늘리고
        // 나머지만 재생 속도로 맞춘다(CharacterAnimDriver). 늘인 발에 다리가 닿지 않으면 그만큼 골반을 내린다(최대 strideMaxDrop).
        [Header("서서 걷기 보폭 늘이기(2026-12-13, 언리얼 Stride Warping 방식)")]
        public bool standStrideWarp = true;
        [Tooltip("속도 비율 중 보폭이 맡는 몫(지수). 0 = 재생 속도만, 1 = 보폭만, 0.5 = 반반(사람 보행)")]
        public float strideWarpShare = 0.5f;
        public float strideWarpMin = 0.85f, strideWarpMax = 1.22f;
        [Tooltip("늘인 발에 다리가 닿도록 골반을 내릴 수 있는 최대 높이(m)")]
        public float strideMaxDrop = 0.06f;
        [Tooltip("두 발 중심 사이 좌우 간격 하한(m). 사람 보행 폭 약 8~12cm — 보폭을 늘이면 한 줄로 딛는 VARCO 걷기에서 무릎이 엇갈렸다")]
        public float standMinFootGap = 0.09f;
        /// <summary>CharacterAnimDriver가 매 프레임 넣는 목표 보폭 배율</summary>
        [System.NonSerialized] public float standStrideTarget = 1f;
        float standStride = 1f, strideDrop;
        /// <summary>지금 서서 걷기 보폭 배율(재생 속도를 이만큼 나눠 디딘 발이 미끄러지지 않게)</summary>
        public float StandStrideNow => Mathf.Lerp(standStride, 1f, rawW);

        void ApplyStandStride(float w)
        {
            float dt = Time.deltaTime;
            standStride = Mathf.MoveTowards(standStride, standStrideWarp ? standStrideTarget : 1f, dt * 1.5f);
            float sc = Mathf.Lerp(1f, standStride, Mathf.Clamp01(w));
            if (hips == null || lUpperLeg == null || lLowerLeg == null || lFoot == null || rUpperLeg == null || rLowerLeg == null || rFoot == null || player == null || popBones == null) return;
            // 2026-12-22 걸음새: 걷는 빠르기에서만 1(서 있기·뛰기 0)
            float spdG = player.PlanarVelocity.magnitude;
            float gaitWant = Mathf.InverseLerp(0.3f, 1.0f, spdG) * (1f - Mathf.InverseLerp(player.walkSpeed * 1.15f, player.runSpeed * 0.7f, spdG));
            gaitW = Mathf.MoveTowards(gaitW, gaitWant, dt * (gaitWant > gaitW ? 6f : 4f));
            float g = gaitW * Mathf.Clamp01(w);
            // 몸이 빨리 도는 동안(뒤돌기 초당 560°)은 발을 모으지 않는다: 디딘 발은 땅에 남고 몸만 돌아 무릎이 엇갈렸다(교차 0.20)
            float yawNow = mover.eulerAngles.y, yawRate = gaitYawOk && dt > 1e-5f ? Mathf.Abs(Mathf.DeltaAngle(gaitYaw, yawNow)) / dt : 0f;
            gaitYaw = yawNow; gaitYawOk = true;
            gaitStraight = Mathf.MoveTowards(gaitStraight, 1f - Mathf.InverseLerp(120f, 300f, yawRate), dt / (yawRate > 120f ? 0.03f : 0.25f));
            if (Mathf.Abs(sc - 1f) < 0.003f && Mathf.Abs(strideDrop) < 0.0005f && g < 0.001f && spdG < 0.2f) { strideDrop = 0f; return; }
            Vector3 lp = lFoot.position, rp = rFoot.position;
            Quaternion lr = lFoot.rotation, rr = rFoot.rotation;
            Vector3 f = mover.forward, hc = hips.position;
            lp += f * (Vector3.Dot(lp - hc, f) * (sc - 1f));
            rp += f * (Vector3.Dot(rp - hc, f) * (sc - 1f));
            Vector3 lr2 = rUpperLeg.position - lUpperLeg.position; lr2.y = 0f;
            if (lr2.sqrMagnitude > 1e-4f)
            {
                lr2.Normalize();
                float gap = Vector3.Dot(rp - lp, lr2);
                if (gap < standMinFootGap) { float d = (standMinFootGap - gap) * 0.5f * Mathf.Clamp01(w); lp -= lr2 * d; rp += lr2 * d; }
                // 2026-12-22 「다리를 넓게 벌린 엉거주춤한 걸음」: 걷기 클립의 두 발 좌우 간격이 진행 방향으로 재서 평균 14cm, 디딜 때 19cm다
                // (Blender로 잰 원본, 게임 크기로 환산). 사람은 8~12cm → 진행 방향 옆 축에서 위아래 한계 안으로 모은다(가운데는 그대로)
                if (g > 0.001f)
                {
                    Vector3 sd = mover.right; sd.y = 0f; sd.Normalize();
                    float gp = Vector3.Dot(rp - lp, sd), d2 = (Mathf.Clamp(gp, WalkGapMin, WalkGapMax) - gp) * 0.5f * g * gaitStraight;
                    lp -= sd * d2; rp += sd * d2;
                    // 출발 동작의 뒷발이 엉덩이 뒤 50cm 넘게 남아 다리를 편 채 발목이 39cm까지 들렸다 → 사람 걸음 범위로 당긴다(정상 걸음은 안 걸림)
                    lp = LimitBack(lUpperLeg.position, lp, f, g); rp = LimitBack(rUpperLeg.position, rp, f, g);
                }
            }
            // 다리 길이(넓적다리 + 정강이)의 98.5%보다 멀면 닿지 않는다 → 모자란 만큼 골반을 내린다(부드럽게)
            float lLen = Vector3.Distance(lUpperLeg.position, lLowerLeg.position) + Vector3.Distance(lLowerLeg.position, lFoot.position);
            float rLen = Vector3.Distance(rUpperLeg.position, rLowerLeg.position) + Vector3.Distance(rLowerLeg.position, rFoot.position);
            float need = Mathf.Max(0f, Vector3.Distance(lUpperLeg.position, lp) - lLen * 0.985f, Vector3.Distance(rUpperLeg.position, rp) - rLen * 0.985f);
            float target = Mathf.Min(need, strideMaxDrop);
            // 2026-12-22 「무릎을 굽힌 걸음」: 디딘 다리가 거의 펴지는(무릎 약 12°) 높이로 골반을 올린다. 사람 걸음의 골반은 디딘 다리 위를 지나는
            // 진자라, 두 다리가 각각 닿을 수 있는 가장 높은 골반 중 낮은 쪽이 곧 그 높이다(발이 바뀔 때도 이어짐). 뒷발은 뒤꿈치를 들 만큼 덜 엄격하게.
            if (g > 0.001f)
            {
                float up = Mathf.Min(HipRoom(lUpperLeg.position, lp, lLen, f), HipRoom(rUpperLeg.position, rp, rLen, f));
                // 2026-12-28 골반 위아래 줄이기: 두 다리를 거의 편 진자 높이 그대로면 골반이 걸음마다 9.2cm 오르내렸다(loco1 기록 걷기앞 p5~p95, 사람 약 4~5cm).
                // 사람은 디딤 가운데에 무릎을 15~20° 굽혀(loading response) 꼭대기를 깎는다 → 평균보다 솟는 몫만 WalkBobKeep만큼 남긴다(골짜기는 다리가 닿는 높이라 그대로)
                float hAbs = hips.position.y + up;
                walkBobAvg = walkBobOk ? Mathf.Lerp(walkBobAvg, hAbs, 1f - Mathf.Exp(-dt / WalkBobAvgSec)) : hAbs; walkBobOk = true;
                if (hAbs > walkBobAvg) up -= (hAbs - walkBobAvg) * (1f - WalkBobKeep);
                target = Mathf.Lerp(target, Mathf.Clamp(-up, -WalkHipRaiseMax, strideMaxDrop), g);
            }
            strideDrop = Mathf.Lerp(strideDrop, target, 1f - Mathf.Exp(-Mathf.Lerp(target > strideDrop ? 20f : 6f, 18f, g) * dt));
            hips.position -= Vector3.up * strideDrop;
            LegIK(lUpperLeg, lLowerLeg, lFoot, lp, 1f);
            LegIK(rUpperLeg, rLowerLeg, rFoot, rp, 1f);
            lFoot.rotation = lr; rFoot.rotation = rr;
        }

        // ---------------- 걸음새(2026-12-22 「다리를 넓게 벌리고 무릎을 굽힌 엉거주춤한 걸음, 팔 흔들림 없음」) ----------------
        // 조절 값은 씬에 저장되지 않게 상수로 둔다.
        const float WalkGapMin = 0.075f, WalkGapMax = 0.095f;   // 두 발 중심 좌우 간격(m)
        const float WalkHipRaiseMax = 0.07f;                   // 클립보다 골반을 올릴 수 있는 최대(m)
        const float WalkKneeReach = 0.994f;                    // 디딘 다리 펴짐(엉덩관절~발목 ÷ 다리 길이, 0.994 = 무릎 약 12°)
        const float WalkHeelRoom = 0.03f;                      // 뒤에 남은 발이 뒤꿈치를 들어 보태는 높이(m)
        const float WalkArmSwingDeg = 21f, WalkArmCenterDeg = 7f, WalkArmGait = 0.75f; // 어깨 흔들림 한쪽 폭 · 가운데(+앞) · 클립 대신 걸음에 맞추는 몫
        const float WalkArmSagRef = 0.50f;                     // 두 발 앞뒤 차이가 이만큼(m)이면 팔이 끝까지
        const float WalkElbowBaseDeg = 13f, WalkElbowSwingDeg = 11f;
        float gaitW, walkGaitS, gaitYaw, gaitStraight = 1f; bool gaitYawOk;

        // 2026-12-28 보폭 상한을 1.22 → 1.32배로 올린 만큼(StrideWarpMaxNow) 같은 비율로 넓힘. 예전 0.42 · 0.46 · 0.38
        const float WalkBackMax = 0.45f, WalkBackRelease = 0.50f, WalkFwdMax = 0.41f; // 걷는 발이 엉덩관절 뒤로 남는 최대 거리 / 디딘 발을 놓아 주는 거리 / 앞으로 내딛는 최대 거리(m)
        const float WalkBobKeep = 0.5f, WalkBobAvgSec = 0.45f;  // 2026-12-28 골반이 평균보다 솟는 몫 중 남길 비율 · 평균 시간(초, 걸음 두 번쯤)
        float walkBobAvg; bool walkBobOk;

        // ---------------- 걸음 보폭(2026-12-28 「발이 옆으로 돌아간 걸음, 팔다리 계산해서」) ----------------
        // 게임 걷기 2.3 m/s(PlayerController.WalkSpeedMin) · 걷기 클립 고유 1.067 m/s(한 걸음 약 0.60 m, 분당 약 106걸음).
        // 사람은 빨라질수록 보폭과 걸음 수를 함께 늘린다(보폭 ∝ 속도^0.5 안팎): 1.4 m/s 0.72 m · 117걸음/분(Murray 1964) → 2.3 m/s 약 0.92 m · 150걸음/분.
        // 예전 상한 1.22배는 보폭 0.73 m에서 막혀 나머지를 재생 속도 1.77배로 메워 분당 175~196걸음(loco1 기록)의 종종걸음이었다.
        // → 상한을 1.32배로: 재생 1.77 → 1.63배, 분당 187 → 173걸음, 한 걸음 0.74 → 0.80 m(계산). 1.40배면 163걸음 · 0.85 m지만
        //   클립 다리가 다 펴져 골반을 내려야 해(strideMaxDrop 6cm) 무릎 굽은 걸음이 되므로 실행판 시험 뒤에 더 올릴지 정한다.
        // 씬에 저장된 strideWarpMax(1.22)가 코드 기본값을 덮으므로 상수로 하한을 둔다.
        const float WalkStrideWarpMaxHuman = 1.32f;
        /// <summary>CharacterAnimDriver가 쓰는 보폭 늘이기 상한</summary>
        public float StrideWarpMaxNow => Mathf.Max(strideWarpMax, WalkStrideWarpMaxHuman);

        // ---------------- 발끝 방향(2026-12-28 사용자 「발이 일자로 걷는게 아니라 옆으로 돌아서 움직임」) ----------------
        // 진단(loco1 기록, 디딘 발만 · 발목→발끝 수평 방향 대 몸 앞 방향): 애니메이터 직후(보정 전)에 이미
        //   서기 L 28° · R 42°, 걷기 L 39° · R 32° 바깥이고, 마지막 자세도 28·42° / 39·29°로 같다 → 보정이 아니라 VARCO 대기 · 걷기 클립이 발을 벌린다.
        //   무릎 방향은 서기 −5° · 걷기 +5°로 거의 정면 → 엉덩관절이 아니라 무릎 아래(정강이 · 발) 비틀림. 달리기 클립은 같은 뼈대로 5~8°라 뼈대 기준 문제도 아니다.
        // 사람: 걸을 때 발끝 바깥 각 평균 6~7°(Murray, Drought & Kory 1964), 편히 섰을 때 한 발 10° 안팎.
        // → 정강이를 제 축(무릎→발목)으로 돌려 발을 안쪽으로 돌린다: 무릎 · 발목 자리는 그대로, 발목 아래만 돈다(발 범위 보정 Foot Twist 값도 그대로).
        //   목표보다 더 벌어진 몫의 FootOutFix만큼 줄이고(클립이 걸음마다 바꾸는 발 방향의 흐름은 남김), 안쪽으로 들어간 발은 건드리지 않는다.
        //   보폭 보정 · 발 고정보다 먼저 해서, 디딜 때 붙잡는 발 방향이 고친 방향이 된다(디딘 뒤에는 발 고정이 방향을 그대로 둔다).
        //   웅크림(무릎 꿇기 · 앉아 걷기)은 재지 못해 뺀다. 전투 · 막기 · 구르기 · 끌기 · 제압 · 돌기 클립(발을 클립이 놓음)도 뺀다.
        const float FootOutWalk = 7f, FootOutStand = 10f;  // 목표 바깥 각(도)
        const float FootOutCrouch = 15f, FootOutCombat = 10f; // 2차: 웅크려 걷기 · 전투 걷기 목표(도)
        const float FootOutFix = 0.9f;                     // 목표보다 더 벌어진 몫 중 고치는 비율(2차: 0.8이면 걷기 7+0.2×25 = 12°에 그쳐 0.9 → 9.5°)
        const float FootOutMaxDeg = 30f;                   // 한 발에 돌리는 최대 각(도)
        // 2026-12-28 클립 덤프(Captures/gait_dump/log.txt 18:47): ghost7 바인드 자세 발끝 뼈 방향은 양쪽 17.5° 바깥, 메시 발(뒤꿈치→발끝 정점)은 L 12.2° · R 25.6° 바깥.
        // 보이는 발 = 뼈 + (메시 − 뼈): L −5.3° · R +8.1°. 발끝 각은 보이는 발 기준으로 맞춘다(경비 메시는 읽기 불가라 0)
        const float FootMeshOffL = -5.3f, FootMeshOffR = 8.1f;
        const float KneeOutOk = 5f;                        // 무릎이 이보다 바깥을 보면 그 몫은 엉덩관절에서 돌린다(도)
        // 2026-12-28 3차(웅크려 걷기 오른발 26.5° 남음): before2 기록 디딘 발 프레임마다 FootIn을 그대로 계산해 보니(fix1228/footsim4.py)
        //   남는 주된 까닭은 30° 상한이 아니라 정강이 기울기 줄임(upright)이었다 — 웅크려 디딘 정강이는 연직에서 42~43° 기울어(−축.y ≈ 0.74)
        //   upright가 0.6~0.65 → 보정이 60%만 걸렸다. 그런데 그 기울기에서 정강이 축 1° 돌림은 발끝 수평 방향을 1.25~1.45° 돌리고
        //   10°에 발끝 높이가 0.1~0.5cm만 바뀐다(수평 돌림이 안 되는 것은 뒤로 접힌 흔드는 다리뿐).
        // → 웅크림에서만: 기울기 문턱을 0.35~0.6으로(디딘 정강이는 다 걸림), 고치는 비율 1.0, 한 발 최대 수평 각 45°(정강이 축 돌림 자체는 30° 그대로),
        //   돌린 뒤 실제 발끝 각을 다시 재서 한 번 맞춘다(1:1이 아니므로). 무릎 몫(엉덩관절)은 무릎이 목표 발끝 각(15°)보다 더 바깥일 때만 —
        //   쪼그린 자세에서 무릎은 발끝 방향을 따라가는 것이 맞고, 무릎을 정면(5°)까지 안으로 넣으면 무릎이 안쪽으로 약 5cm 들어가 두 다리 꼬임을 키운다.
        //   계산(before2, 디딘 발 중앙): 지금 L 17.5 · R 26.2 → L 15.0 · R 15.1, 엉덩관절 돌림 중앙 0.9°, 정강이 축 돌림 중앙 24.8° · p90 29.8°,
        //   두 다리 뼈 축 4cm 미만 프레임 1 → 1(최소 거리 2.9 → 3.0cm). 서서 걷기 · 전투 걷기 · 경비(crouchW = 0)는 전과 똑같다.
        const float FootOutFixCrouch = 1.0f, FootOutMaxCrouch = 45f;
        // 2026-12-29 4차(1차 판 웅크린 오른발 40~45° 남음): 0.35~0.6이면 딛는 동안 정강이가 더 기운 프레임(−축.y p10 0.45)에서 보정이 빠져 발 고정이 클립 쪽으로 20°까지 끌렸다.
        //   0.3~0.55로 내림. 계산상(fix1228/footsim4.py, 디딘 오른발 p90): gait2_1 58.2 → 15.6° · gait2_2 53.0 → 15.8° · gait/before2 58.5 → 24.0°, 중앙 15.0° 그대로.
        //   대신 왼발 p10이 15.0 → 3.2~7.2°(목표보다 덜 벌어진 디딤 10%), 정강이 축 돌림 p90 21~23 → 27.6~28.7°(상한 30° 안). 두 다리 4cm 미만 프레임 수는 같음.
        const float CrouchShinLo = 0.3f, CrouchShinHi = 0.55f;
        float footProgW;
        /// <summary>시험 기록용: 이번 프레임 왼발 · 오른발을 안쪽으로 돌린 각(도)</summary>
        [System.NonSerialized] public float FootProgFixL, FootProgFixR;
        // 2026-12-29 처음부터 서 있는 발끝이 안 고쳐짐(1차 판 photo1_2_1 전후 같음 · photo1_4_4 걷다 멈추면 고쳐짐): 발 고정은 디딘 순간 발 방향(lockRot)을 붙잡고
        // 클립 발과의 요 차이를 footLockMaxYaw(20°)까지 되돌린다. 게임 시작 첫 프레임엔 발끝 보정 가중치가 0이라(0.25초에 걸쳐 올라감) 보정 전 방향이 붙잡혀,
        // 발을 떼지 않는 동안 보정이 통째로 지워졌다. → 이번 프레임 실제로 돌린 발 수평 각(위 축, 부호 있음)과 가중치(SmoothStep 뒤)를 남겨,
        // 발 고정이 붙잡은 뒤 가중치가 늘어난 몫(각/가중치 × 가중치 증가)만큼 lockRot도 같이 돌린다. 가중치가 그대로(걷는 중 1)거나 줄 때는 전과 똑같다.
        float footProgWs, footProgSL, footProgSR; int footProgFrame = -1;
        float FootProgWsNow => footProgFrame == Time.frameCount ? footProgWs : 0f;

        // ---------------- 따라 움직임 · 착지 무게(2026-12-28 2차, 사용자 "팔다리 음직이는게 계산해서") ----------------
        // ① 팔 진자: 몸(루트)이 출발 · 멈춤 · 방향을 바꾸면 매달린 팔은 조금 늦게 따라오고 지나쳤다 돌아온다.
        //    팔 흔들림 고유 진동수 약 0.9~1 Hz(팔 진자 공명 — Kuo 2001 · Collins, Wisse & Kuo 2009 「팔 흔들기의 역학」) → ω0 = 2π·0.95 = 6.0 rad/s.
        //    근육이 붙잡아 감쇠 ζ = 0.6(되돌아오는 시간상수 1/(ζω0) = 0.28초). 평형각 = −G·a/g, G = 0.2(맨 팔 0.33의 근육 몫 남김), 최대 8°.
        //    손이 몸 쪽(허벅지 쪽)으로 가는 옆 흔들림은 0으로 막는다(손–허벅지 여유를 줄이지 않음 = HandClear를 새로 부르지 않음). 바깥 · 앞뒤만.
        // ② 머리 안정: 걸을 때 머리는 몸통의 앞뒤 · 옆 기울임을 늦게 따라간다(시선 안정 — Pozzo, Berthoz & Lefort 1990). 몸통 기울기를 0.10초 저역 통과,
        //    그 늦음의 절반을 머리에(최대 4°). 좌우 돌기(yaw)는 늦추지 않는다: 사람은 방향을 틀 때 머리가 몸보다 먼저 돈다(Grasso 1998). 시선(카메라) 보정은 그대로.
        // ③ 착지 무게: 낙하 속도 2.5 m/s(약 0.32m 높이) 넘게 떨어져 닿으면 골반을 깊이 S만큼 내렸다 되돌린다(발은 제자리 — LowerHipsKeepFeet).
        //    x(t) = S·(t/Tp)·e^(1 − t/Tp), Tp = 0.09초(무릎 굽힘 최대까지 70~100ms — DeVita & Skelly 1992 · Zhang 2000), 0.5초 뒤 5.8% · 0.6초 뒤 2.3%(0.6초에 끝냄).
        //    S = (v − 2.0) × 0.03 m, 최대 0.08 m (v 3 m/s → 3cm, 4.4 m/s(1m 높이) → 7.2cm). 사람은 부드러운 착지에서 무게 중심이 10~20cm 내려가나 클립 자세를 덜 흔든다.
        const float ArmPendW0 = 6.0f, ArmPendZeta = 0.6f, ArmPendGain = 0.2f, ArmPendMaxDeg = 8f;
        const float HeadLagSec = 0.10f, HeadLagShare = 0.5f, HeadLagMaxDeg = 4f;
        const float LandPeakSec = 0.09f, LandVel0 = 2.0f, LandVelMin = 2.5f, LandPerVel = 0.03f, LandMax = 0.08f;
        Vector3 ftPrevVel; bool ftHasVel; float ftPrevYaw, ftPrevYawRate;
        float armFL, armFR, armFLv, armFRv, armSL, armSR, armSLv, armSRv; // 앞뒤(+ = 손 앞) · 옆(+ = 바깥) 각(rad) · 각속도
        float followW;
        Quaternion headLagChest; bool headLagOk;
        CharacterController ftCc; bool ftAir; float ftAirMinVy, landT = -1f, landS;
        /// <summary>시험 기록용: 착지 골반 내림(m) · 왼팔 · 오른팔 앞뒤 늦음(도)</summary>
        [System.NonSerialized] public float FollowLandSink, FollowArmL, FollowArmR;

        void ApplyFollowThrough(float dt, Vector3 fwd, Vector3 right, bool allowed)
        {
            FollowLandSink = FollowArmL = FollowArmR = 0f;
            if (player == null || mover == null || dt <= 1e-5f || dt > 0.1f) { ftHasVel = false; return; }
            var pc = PlayerCombat.Instance;
            bool busy = (pc != null && (pc.InCombat || pc.Dodging)) || strikeT >= 0f || dragW > 0.001f || dragging || clipTakedown;
            followW = Mathf.MoveTowards(followW, allowed && !busy ? 1f - Mathf.Clamp01(crouch * 2f) : 0f, dt / 0.3f);

            // 몸 가속(수평): 이동 속도 차분 + 어깨가 몸 축을 돌며 생기는 접선 가속(돌기 각가속 × 어깨 반지름 0.18m)
            Vector3 vel = player.PlanarVelocity; vel.y = 0f;
            float yaw = mover.eulerAngles.y;
            float yawRate = ftHasVel ? Mathf.DeltaAngle(ftPrevYaw, yaw) * Mathf.Deg2Rad / dt : 0f;
            Vector3 acc = ftHasVel ? (vel - ftPrevVel) / dt : Vector3.zero;
            float yawAcc = ftHasVel ? (yawRate - ftPrevYawRate) / dt : 0f;
            ftPrevVel = vel; ftPrevYaw = yaw; ftPrevYawRate = yawRate; ftHasVel = true;
            acc = Vector3.ClampMagnitude(acc, 25f); yawAcc = Mathf.Clamp(yawAcc, -60f, 60f);
            float aF = Vector3.Dot(acc, fwd), aR = Vector3.Dot(acc, right);
            // 왼 어깨(−0.18 오른쪽)는 시계 방향(+yaw) 각가속에 앞으로, 오른 어깨는 뒤로 밀린다
            float aFL = aF + yawAcc * 0.18f, aFR = aF - yawAcc * 0.18f;
            StepPend(ref armFL, ref armFLv, -ArmPendGain * aFL / 9.81f, dt);
            StepPend(ref armFR, ref armFRv, -ArmPendGain * aFR / 9.81f, dt);
            // 옆: 오른쪽 가속 → 손은 왼쪽으로 = 왼팔 바깥(+), 오른팔 안쪽(−)
            StepPend(ref armSL, ref armSLv, ArmPendGain * aR / 9.81f, dt);
            StepPend(ref armSR, ref armSRv, -ArmPendGain * aR / 9.81f, dt);
            float maxR = ArmPendMaxDeg * Mathf.Deg2Rad;
            float w = Mathf.SmoothStep(0f, 1f, followW);
            if (w > 0.001f && lUpperArm != null && rUpperArm != null)
            {
                float fl = Mathf.Clamp(armFL, -maxR, maxR) * Mathf.Rad2Deg * w, fr = Mathf.Clamp(armFR, -maxR, maxR) * Mathf.Rad2Deg * w;
                float sl = Mathf.Clamp(armSL, 0f, maxR) * Mathf.Rad2Deg * w, sr = Mathf.Clamp(armSR, 0f, maxR) * Mathf.Rad2Deg * w; // 안쪽(−)은 0
                // 손 앞 = 오른쪽 축으로 −각, 바깥 = 왼팔은 앞 축 −각 · 오른팔은 +각 (Unity 왼손 좌표)
                if (Mathf.Abs(fl) + sl > 0.01f) lUpperArm.rotation = Quaternion.AngleAxis(-sl, fwd) * Quaternion.AngleAxis(-fl, right) * lUpperArm.rotation;
                if (Mathf.Abs(fr) + sr > 0.01f) rUpperArm.rotation = Quaternion.AngleAxis(sr, fwd) * Quaternion.AngleAxis(-fr, right) * rUpperArm.rotation;
                FollowArmL = fl; FollowArmR = fr;
            }

            // 머리: 몸통 기울기(좌우 돌기 뺌)를 늦게 따라감
            Transform torso = upperChest != null ? upperChest : chest;
            if (torso != null && head != null)
            {
                Quaternion cr = torso.rotation;
                headLagChest = headLagOk ? Quaternion.Slerp(headLagChest, cr, 1f - Mathf.Exp(-dt / HeadLagSec)) : cr; headLagOk = true;
                (headLagChest * Quaternion.Inverse(cr)).ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) ang -= 360f;
                Vector3 axH = ax - Vector3.up * Vector3.Dot(ax, Vector3.up);
                float a = Mathf.Clamp(ang * axH.magnitude * HeadLagShare, -HeadLagMaxDeg, HeadLagMaxDeg) * w;
                if (Mathf.Abs(a) > 0.01f && axH.sqrMagnitude > 1e-6f) head.rotation = Quaternion.AngleAxis(a, axH.normalized) * head.rotation;
            }

            // 착지
            if (ftCc == null) ftCc = player.GetComponent<CharacterController>();
            if (ftCc != null)
            {
                bool grounded = ftCc.isGrounded;
                float vy = ftCc.velocity.y;
                if (!grounded) { if (!ftAir) { ftAir = true; ftAirMinVy = 0f; } ftAirMinVy = Mathf.Min(ftAirMinVy, vy); }
                else if (ftAir)
                {
                    ftAir = false;
                    float v = -ftAirMinVy;
                    if (v > LandVelMin && allowed) { landS = Mathf.Max(landS * LandShape(landT), Mathf.Min((v - LandVel0) * LandPerVel, LandMax)); landT = 0f; }
                }
            }
            if (landT >= 0f)
            {
                landT += dt;
                float x = landS * LandShape(landT);
                if (landT > 0.6f) landT = -1f;
                else if (x > 0.0005f && allowed) { LowerHipsKeepFeet(Vector3.down * x); FollowLandSink = x; }
            }
        }
        static float LandShape(float t) { if (t < 0f) return 0f; float u = t / LandPeakSec; return u * Mathf.Exp(1f - u); }
        static void StepPend(ref float th, ref float om, float eq, float dt)
        {
            // 반암시적 오일러: θ'' = −ω0²(θ − 평형) − 2ζω0 θ'
            float acc = -ArmPendW0 * ArmPendW0 * (th - eq) - 2f * ArmPendZeta * ArmPendW0 * om;
            om += acc * dt; th += om * dt;
            if (float.IsNaN(th) || float.IsNaN(om)) { th = 0f; om = 0f; }
        }

        void ApplyFootProgression(float dt, Vector3 fwd, bool allowed)
        {
            FootProgFixL = FootProgFixR = 0f;
            footProgWs = 0f; footProgFrame = Time.frameCount;
            if (player == null || lLowerLeg == null || rLowerLeg == null || lFoot == null || rFoot == null || lUpperLeg == null || rUpperLeg == null) return;
            var pc = PlayerCombat.Instance;
            float v = player.PlanarVelocity.magnitude;
            float moveW = Mathf.InverseLerp(0.4f, 1.0f, v); // 0.4→1.0 m/s에서 0→1: 선 자리(무릎 꿇기 · 싸움 자세)는 클립 그대로
            // 2026-12-28 2차: 전투 중 걷기(단검 든 걷기)도 Walk 클립이라 같은 문제 — 공격 · 막기 · 구르기 · 피격 아닐 때, 움직일 때만
            bool combatBusy = pc != null && (pc.Dodging || pc.Attacking || pc.Blocking || pc.HurtSafe);
            bool inCombat = pc != null && pc.InCombat;
            bool ok = allowed && !combatBusy && !clipDrivesFeet && strikeT < 0f && dragW < 0.001f && !dragging && !clipTakedown;
            // 웅크림: 선 자리(무릎 꿇기)는 빼고 웅크려 걷기만(고치기 전 before2: 발끝 L 28° · R 48°, 무릎 8° · 19°)
            float crouchW = Mathf.Clamp01(crouch * 2f);
            float want = !ok ? 0f : Mathf.Lerp(inCombat ? moveW : 1f, moveW, crouchW);
            footProgW = Mathf.MoveTowards(footProgW, want, dt / 0.25f);
            if (footProgW < 0.001f) return;
            float w = Mathf.SmoothStep(0f, 1f, footProgW);
            Vector3 f = fwd; f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) return;
            f.Normalize();
            float target = Mathf.Lerp(FootOutStand, FootOutWalk, Mathf.InverseLerp(0.2f, 1.0f, v));
            // 웅크려 걷기는 무릎을 깊이 굽혀 무릎이 발끝 쪽을 보게 벌리는 것이 자연스럽다(쪼그려 앉기 발끝 15~30°) → 15°, 전투 걷기 10°
            target = Mathf.Lerp(inCombat ? FootOutCombat : target, FootOutCrouch, crouchW);
            Vector3 bL = lFoot.rotation * lFootFwdLocal, bR = rFoot.rotation * rFootFwdLocal;
            FootProgFixL = FootIn(lUpperLeg, lLowerLeg, lFoot, lFootFwdLocal, f, -1f, target, w, FootMeshOffL, crouchW);
            FootProgFixR = FootIn(rUpperLeg, rLowerLeg, rFoot, rFootFwdLocal, f, 1f, target, w, FootMeshOffR, crouchW);
            // 발 고정이 붙잡은 방향을 같이 돌리도록(위 2026-12-29 설명): 실제 수평 각 ÷ 가중치
            footProgWs = w;
            if (w > 0.01f) // 아주 작은 가중치로 나누면 오차가 커진다 — 그 아래에선 마지막 값(빠질 때 쓰는 몫, 최대 0.01 × 각)
            {
                footProgSL = FlatYaw(bL, lFoot.rotation * lFootFwdLocal) / w;
                footProgSR = FlatYaw(bR, rFoot.rotation * rFootFwdLocal) / w;
            }
        }
        static float FlatYaw(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return a.sqrMagnitude < 1e-4f || b.sqrMagnitude < 1e-4f ? 0f : Vector3.SignedAngle(a, b, Vector3.up);
        }

        /// <summary>발끝 바깥 각이 target을 넘은 몫을 줄인다. side: 왼쪽 −1 · 오른쪽 +1. 돌린 각(도) 반환.
        /// 무릎도 바깥(KneeOutOk° 넘게)을 보면 그 몫은 엉덩관절에서(엉덩관절~발목 축으로 다리째 = 고관절 안쪽 돌림),
        /// 나머지는 정강이 축(무릎~발목)으로 돌린다. 어느 쪽이든 축이 발목을 지나 발목 자리는 그대로다.</summary>
        static float FootIn(Transform thigh, Transform shin, Transform foot, Vector3 fwdLocal, Vector3 f, float side, float target, float w, float visOff = 0f, float crouchW = 0f)
        {
            Vector3 d = foot.rotation * fwdLocal; d.y = 0f;
            if (d.sqrMagnitude < 0.04f) return 0f; // 발끝이 거의 아래·위를 향함(발끝 떼기 · 흔듦 끝) — 수평 방향을 믿을 수 없음
            float outDeg = Vector3.SignedAngle(f, d, Vector3.up) * side + visOff; // + = 바깥(Unity 위 축 기준 + = 오른쪽으로 돈 것). visOff = 메시 발 − 뼈 방향
            float excess = outDeg - target;
            if (excess <= 0f || outDeg > 120f) return 0f; // 안쪽이거나 뒤를 향한 발(돌기 중 등)은 그대로
            Vector3 sAxis = foot.position - shin.position;
            if (sAxis.sqrMagnitude < 1e-6f) return 0f;
            sAxis.Normalize();
            // 정강이가 많이 기울면(흔드는 다리 뒤로 접힘) 축 회전이 수평 돌림이 아니게 되어 줄인다
            float upright = Mathf.InverseLerp(0.55f, 0.85f, -sAxis.y);
            if (crouchW > 0f) upright = Mathf.Lerp(upright, Mathf.InverseLerp(CrouchShinLo, CrouchShinHi, -sAxis.y), crouchW); // 3차: 웅크려 디딘 정강이(42°)도 다 걸리게
            float fix = Mathf.Min(excess * Mathf.Lerp(FootOutFix, FootOutFixCrouch, crouchW), Mathf.Lerp(FootOutMaxDeg, FootOutMaxCrouch, crouchW)) * w * upright;
            if (fix < 0.01f) return 0f;
            float aboutUp = -side; // 위에서 본 바깥 → 안쪽: 왼발 + · 오른발 − (위 축 기준)
            // 무릎 방향(엉덩관절~발목 선에서 무릎이 비켜난 수평 방향)
            float hipPart = 0f;
            Vector3 hAxis = foot.position - thigh.position;
            if (thigh != null && hAxis.sqrMagnitude > 1e-6f)
            {
                Vector3 hk = shin.position - thigh.position;
                Vector3 off = hk - hAxis * (Vector3.Dot(hk, hAxis) / hAxis.sqrMagnitude); off.y = 0f;
                if (off.sqrMagnitude > 0.0004f) // 무릎이 2cm 넘게 굽어 방향을 잴 수 있을 때
                {
                    float kneeOut = Vector3.SignedAngle(f, off, Vector3.up) * side;
                    hipPart = Mathf.Clamp(kneeOut - Mathf.Lerp(KneeOutOk, FootOutCrouch, crouchW), 0f, fix); // 3차: 웅크림은 무릎이 목표 발끝 각까지 바깥을 봐도 된다
                }
            }
            if (hipPart > 0.01f)
            {
                hAxis.Normalize();
                hipPart = TurnFootYaw(thigh, hAxis, aboutUp * (hAxis.y < 0f ? -1f : 1f), hipPart, Mathf.Lerp(FootOutMaxDeg, FootOutMaxCrouch, crouchW), foot, fwdLocal, f, side, crouchW);
            }
            float shinPart = fix - hipPart;
            if (shinPart > 0.01f)
            {
                sAxis = (foot.position - shin.position).normalized; // 엉덩관절 몫으로 정강이가 돌았을 수 있어 다시 잰다
                TurnFootYaw(shin, sAxis, aboutUp * (sAxis.y < 0f ? -1f : 1f), shinPart, FootOutMaxDeg, foot, fwdLocal, f, side, crouchW);
            }
            return fix;
        }

        /// <summary>뼈 t를 축 ax(부호 sgn)로 돌려 발끝 바깥 각을 want°만큼 줄인다. 실제로 줄어든 각을 돌려준다.
        /// crouchW = 0: 전과 같이 want°를 그대로 돌린다(1:1로 봄). crouchW > 0(3차): 기울어진 축은 1:1이 아니어서, 돌린 뒤 발끝 각을 다시 재
        /// 모자라거나 넘친 비율(0.5~1.5배)로 한 번 맞춘다. 축 돌림은 maxRot°를 넘지 않고, 오히려 벌어지면 되돌린다.</summary>
        static float TurnFootYaw(Transform t, Vector3 ax, float sgn, float want, float maxRot, Transform foot, Vector3 fwdLocal, Vector3 f, float side, float crouchW)
        {
            Quaternion r0 = t.rotation;
            float rot = Mathf.Min(want, maxRot);
            t.rotation = Quaternion.AngleAxis(sgn * rot, ax) * r0;
            if (crouchW <= 0f) return rot;
            float o0 = FootOutNow(r0, t, foot, fwdLocal, f, side);
            float got = o0 - FootOutNow(t.rotation, t, foot, fwdLocal, f, side);
            if (got <= 0f) { t.rotation = r0; return 0f; }
            float rot2 = Mathf.Min(rot * Mathf.Lerp(1f, Mathf.Clamp(want / got, 0.5f, 1.5f), crouchW), maxRot);
            if (Mathf.Abs(rot2 - rot) < 0.05f) return got;
            t.rotation = Quaternion.AngleAxis(sgn * rot2, ax) * r0;
            float got2 = o0 - FootOutNow(t.rotation, t, foot, fwdLocal, f, side);
            if (got2 <= 0f) { t.rotation = Quaternion.AngleAxis(sgn * rot, ax) * r0; return got; }
            return got2;
        }

        /// <summary>뼈 t가 회전 tr일 때 발(foot, t의 자손)의 수평 발끝 각(바깥 +, 뼈 기준)</summary>
        static float FootOutNow(Quaternion tr, Transform t, Transform foot, Vector3 fwdLocal, Vector3 f, float side)
        {
            Quaternion footRot = tr * (Quaternion.Inverse(t.rotation) * foot.rotation);
            Vector3 d = footRot * fwdLocal; d.y = 0f;
            return d.sqrMagnitude < 1e-6f ? 0f : Vector3.SignedAngle(f, d, Vector3.up) * side;
        }

        static Vector3 LimitBack(Vector3 hip, Vector3 ank, Vector3 fwd, float w)
        {
            float back = Vector3.Dot(hip - ank, fwd);
            if (back > WalkBackMax) return ank + fwd * ((back - WalkBackMax) * w);
            return back < -WalkFwdMax ? ank + fwd * ((back + WalkFwdMax) * w) : ank; // 앞으로 내딛는 거리도 보폭 안에서
        }

        /// <summary>엉덩관절 hip에서 발목 목표 ank까지 다리를 거의 편 채로 둘 때 골반이 더 올라갈 수 있는 높이(m, 음수 = 내려야 함)</summary>
        static float HipRoom(Vector3 hip, Vector3 ank, float legLen, Vector3 fwd)
        {
            Vector3 h = ank - hip; float vy = -h.y; h.y = 0f;
            float R = legLen * WalkKneeReach, back = -Vector3.Dot(h, fwd);
            return Mathf.Sqrt(Mathf.Max(0.01f, R * R - h.sqrMagnitude)) + WalkHeelRoom * Mathf.SmoothStep(0f, 1f, back / 0.3f) - vy;
        }

        // 서서 걷기 팔(2026-12-08 사용자 지시 "서서 걸어갈 때 팔 움직임을 사람처럼 부드럽게"): 클립 팔은 팔꿈치를 거의 편 채
        // 몸 뒤쪽으로 더 흔들려 막대처럼 보였다. 사람은 팔꿈치를 15° 안팎 굽히고, 앞으로 올 때 더 굽히며, 앞뒤가 비슷하게 흔든다.
        [Header("서서 걷기 팔(2026-12-08)")]
        [Tooltip("걸을 때 팔 흔들림 중심을 앞으로(도)")]
        public float walkArmForward = 6f;
        [Tooltip("걸을 때 팔꿈치 기본 굽힘(도)")]
        public float walkElbowBase = 2f; // 2026-12-13: 클립 팔꿈치를 사람 값(평균 12°)에 맞춰 고쳐서 14 → 2
        // 2026-12-08 2차 검수: 클립 자체가 앞으로 올 때 팔꿈치를 약 19° 굽혀(Walk 덤프) 0.5배를 더하면 앞쪽에서 50° 가까이 굽어
        // 아래팔이 들린 "물건 든" 모양이 됐다 → 0.3배·추가 상한 30°. 손 앞뒤 흔들림도 클립이 ±29°(손 0.55m)로 사람 보통 걸음(±20° 안팎)보다 커서 줄인다
        [Tooltip("팔이 앞으로 온 각도 1°마다 팔꿈치를 더 굽힘(도)")]
        public float walkElbowSwing = 0.15f;
        [Tooltip("팔꿈치 추가 굽힘 상한(도)")]
        public float walkElbowMax = 30f;
        [Tooltip("걸을 때 클립 팔 앞뒤 흔들림 배율(1 = 클립 그대로)")]
        public float walkArmSwingScale = 0.8f;

        void ApplyWalkArms(Vector3 right, float w)
        {
            if (w <= 0.01f || hips == null || chest == null) return;
            Vector3 down = (hips.position - chest.position).normalized;
            // 2026-12-22: 오른발이 앞이면 +1(왼팔 앞). 팔이 다리보다 조금 늦게 따라오게 0.05초 거른다
            float s = Mathf.Clamp(Vector3.Dot(rFoot.position - lFoot.position, mover.forward) / WalkArmSagRef, -1f, 1f);
            walkGaitS = Mathf.Lerp(walkGaitS, Mathf.Sin(s * Mathf.PI * 0.5f), 1f - Mathf.Exp(-Time.deltaTime / 0.05f));
            WalkArm(lUpperArm, lLowerArm, lHand, right, down, w, walkGaitS);
            WalkArm(rUpperArm, rLowerArm, rHand, right, down, w, -walkGaitS);
        }

        void WalkArm(Transform upper, Transform lower, Transform hand, Vector3 right, Vector3 down, float w, float gait)
        {
            if (upper == null || lower == null) return;
            Vector3 a = Vector3.ProjectOnPlane(lower.position - upper.position, right);
            // 오른쪽 축 기준 음의 회전이 앞으로 → 앞으로 온 각도 = −부호각
            float fwdAng = a.sqrMagnitude > 1e-6f ? -Vector3.SignedAngle(down, a, right) : 0f;
            // 흔들림 줄이기: 앞으로 온 만큼 뒤로(양의 회전), 뒤로 간 만큼 앞으로 되돌린다
            // 2026-12-22: 클립 팔은 좌우 폭이 다르고(왼 40° · 오른 26°) 출발·멈춤 클립에서 걸음과 어긋나 "팔이 안 흔들린다"로 보였다
            // → 걸음(두 발 앞뒤 차이)에 맞춘 흔들림을 WalkArmGait만큼 섞는다. 어두운 데서 팔을 뒤로 붙이는 보정(hiddenArmBack)은 뒤에 더해진다
            float gt = WalkArmCenterDeg + WalkArmSwingDeg * gait, clipT = fwdAng * walkArmSwingScale + walkArmForward;
            float goal = Mathf.Lerp(clipT, gt, WalkArmGait * gaitW);
            Rotate(upper, right, (fwdAng - goal) * w);
            // 팔꿈치: 앞으로 온 각도(줄인 뒤)에 따라 더 굽힘. 0°에서 꺾이지 않게 부드러운 max(폭 6°)
            float x = fwdAng * walkArmSwingScale + walkArmForward;
            float soft = 0.5f * (x + Mathf.Sqrt(x * x + 36f));
            float elbow = (walkElbowBase + walkElbowSwing * soft) * w;
            if (hand != null && gaitW > 0.001f)
            {   // 팔꿈치도 걸음에 맞춰: 앞으로 올 때 더 굽힌다
                float now = Vector3.Angle(lower.position - upper.position, hand.position - lower.position);
                float want = WalkElbowBaseDeg + WalkElbowSwingDeg * Mathf.Max(0f, gait);
                elbow = Mathf.Lerp(elbow, Mathf.Clamp(want - now, -15f, 25f) * w, WalkArmGait * gaitW);
            }
            Rotate(lower, right, -Mathf.Min(elbow, walkElbowMax));
        }

        /// <summary>뛰어넘기(0~1): 왼손을 장애물 위에 짚고 몸을 옆으로 눕혀 넘는다(ParkourController가 매 프레임 넣음)</summary>
        [System.NonSerialized] public float vaultWeight;
        /// <summary>슬라이딩(0~1): 상체를 뒤로 젖히고 오른팔을 앞으로 뻗어 균형, 몸을 낮춤</summary>
        [System.NonSerialized] public float slideWeight;
        /// <summary>파쿠르 클립 재생 중에는 기울기·웅크림 보정·절차적 파쿠르를 모두 끈다</summary>
        [System.NonSerialized] public bool overlaySuppressed;
        /// <summary>절차적 보정 직전(애니메이터가 클립을 입힌 직후)에 불림 — MotionAuditRecorder가 클립 자체 튐과 보정이 만든 튐을 가르는 데 쓴다</summary>
        [System.NonSerialized] public System.Action onRawPose;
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
        bool slideArmHold; // 슬라이드 클립 끝 무렵 팔 벌림 상한을 들인 뒤, 클립 마지막 프레임까지 유지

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
        [Tooltip("걷기에서 고개를 들어 앞을 봄(도). 클립은 목이 28° 숙어 바닥을 봄")]
        public float walkHeadUp = 10f;
        [Tooltip("달리기: 손을 느슨한 주먹으로 쥐는 정도(0~1). 클립은 손을 활짝 편 조깅 손")]
        // 이름을 runFist에서 바꿨다: 열린 장면에 처음 기본값 0.8이 남아 코드 기본값을 바꿔도 안 먹혔고, 0.8 주먹은 오른손 검지 뿌리가 손바닥을 1.0~1.1cm 눌렀다(판정 시험 F398·F454·F617)
        public float runFistAmount = 0.4f;
        float standSpeed;
        /// <summary>지금 달리기 정도(0~1, 서 있는 자세 보정이 든 만큼). 손 쥐기(ApplyPlayerFists)가 쓴다</summary>
        [System.NonSerialized] public float runStyleW;

        void ApplyStandingStyle(Vector3 right, float w)
        {
            if (player == null) return;
            standSpeed = Mathf.Lerp(standSpeed, player.PlanarVelocity.magnitude, 1f - Mathf.Exp(-6f * Time.deltaTime));
            float walkT = Mathf.Clamp01(standSpeed / Mathf.Max(0.1f, player.walkSpeed));
            float runT = Mathf.InverseLerp(player.walkSpeed, player.runSpeed, standSpeed);
            // 달리기는 사람 촬영 동작을 그대로 쓴다(2026-12-23): 숙임·고개 들기는 걷기에만
            float lean = walkExtraLean * walkT * (1f - runT) * w, headUp = walkHeadUp * walkT * (1f - runT) * w;
            runStyleW = runT * w;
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
        float armClampNow = -1f; // 이번 프레임 팔 벌림 상한(마무리에서 다시 지킨다), -1 = 안 함
        void ClampArmSpread(Vector3 fwd, float max, float w = 1f, float fadeLo = 0.15f, float fadeHi = 0.35f, float rightScale = 1f)
        {
            if (hips == null || chest == null || max <= 0f || w <= 0.001f) return;
            Vector3 down = (hips.position - chest.position).normalized;
            ClampArm(lUpperArm, lLowerArm, fwd, down, max, w, fadeLo, fadeHi);
            if (w * rightScale > 0.001f) ClampArm(rUpperArm, rLowerArm, fwd, down, max, w * rightScale, fadeLo, fadeHi); // rightScale: 주먹을 뻗는 동안 오른팔은 뺀다
        }

        void ClampArmSpreadExact(Vector3 fwd, float max, float w, float fadeLo, float fadeHi, float rightScale)
        {
            if (hips == null || chest == null || max <= 0f || w <= 0.001f || fwd.sqrMagnitude < 1e-6f) return;
            Vector3 down = (hips.position - chest.position).normalized, f = fwd.normalized;
            ClampArmExact(lUpperArm, lLowerArm, f, down, max, w, fadeLo, fadeHi);
            if (w * rightScale > 0.001f) ClampArmExact(rUpperArm, rLowerArm, f, down, max, w * rightScale, fadeLo, fadeHi);
        }

        /// <summary>정면 투영 팔과 몸 아래 방향의 각(시험 "팔 벌어짐"과 같은 식)이 max를 넘으면 정면 축으로만 돌려 max에 맞춘다</summary>
        static void ClampArmExact(Transform upper, Transform lower, Vector3 fwd, Vector3 down, float max, float w, float fadeLo, float fadeHi)
        {
            if (upper == null || lower == null) return;
            Vector3 full = lower.position - upper.position;
            Vector3 fr = Vector3.ProjectOnPlane(full, fwd);
            float ratio = fr.sqrMagnitude / Mathf.Max(1e-8f, full.sqrMagnitude);
            if (ratio < fadeLo) return;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeLo, fadeHi, ratio));
            if (Vector3.Angle(fr, down) <= max) return;
            Vector3 downP = Vector3.ProjectOnPlane(down, fwd);
            float m = downP.magnitude;
            if (m < 1e-3f) return;
            // 평면 안 각 θ(아래 방향 투영에서 잰 값)와 실제 각 a: cos a = m·cos θ
            float th = Vector3.SignedAngle(downP, fr, fwd);
            float thT = Mathf.Acos(Mathf.Clamp(Mathf.Cos(max * Mathf.Deg2Rad) / m, -1f, 1f)) * Mathf.Rad2Deg * Mathf.Sign(th);
            float delta = (thT - th) * Mathf.Clamp01(w) * fade;
            if (Mathf.Abs(delta) < 0.01f) return;
            upper.rotation = Quaternion.AngleAxis(delta, fwd) * upper.rotation;
        }

        static void ClampArm(Transform upper, Transform lower, Vector3 fwd, Vector3 down, float max, float w = 1f, float fadeLo = 0.15f, float fadeHi = 0.35f)
        {
            if (upper == null || lower == null) return;
            Vector3 full = lower.position - upper.position;
            Vector3 fr = Vector3.ProjectOnPlane(full, fwd);
            // 팔이 앞뒤로 많이 나가 있으면 정면 각이 의미 없다. 2026-12-13: 예전엔 비율 0.25에서 딱 끊어 뛰며 팔을 뒤로 50° 흔들 때
            // 경계를 넘나드는 한 프레임만 상한이 꺼져 팔이 13° 튀었다(사람처럼 F623) → 0.15~0.35에서 서서히 뺀다
            float ratio = fr.sqrMagnitude / Mathf.Max(1e-8f, full.sqrMagnitude);
            if (ratio < fadeLo) return;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeLo, fadeHi, ratio));
            float a = Vector3.Angle(fr, down);
            if (a <= max) return;
            Vector3 to = Vector3.RotateTowards(fr.normalized, down, (a - max) * Mathf.Deg2Rad, 0f);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(fr.normalized, to), Mathf.Clamp01(w) * fade) * upper.rotation;
        }

        // 2026-12-12 웅크린 다리 모양(사용자 "골반·다리 움직임이 사람 같지 않다", "복장에 맞춰서 움직이게"): 측정(Playtest "웅크려")해 보니
        // 웅크려 걸을 때 뒤에서 미는 다리의 무릎 관절이 바닥 위 0.17m까지 내려가(무릎 보호대가 바닥을 끌 높이) 무릎으로 기는 모양이었고,
        // 골반이 진행 방향에서 16°까지 돌아갔다. 계산(골반 관절 높이·발 뒤 거리 → 무릎 높이)이 측정과 맞아, 원인은 낮은 골반(서 있을 때의 70%).
        // → 걷는 동안 골반을 0.08m 더 올리고(crouchWalkExtraRaise, 0.71 → 약 0.79m = 서 있을 때의 78%), 골반 돌림·기울기는 사람 범위 밖만 되돌리며(상체 그대로),
        //   두 발 간격이 고관절 간격의 crouchMaxWidth배를 넘으면 안쪽으로 당긴다. 무릎 방향을 돌리는 보정은 측정값이 그대로여서 뺐다.
        [Header("웅크린 다리 모양(2026-12-12)")]
        [Tooltip("두 발 좌우 간격 상한(고관절 간격의 배수)")]
        public float crouchMaxWidth = 1.5f;
        [Tooltip("걷는 동안 골반을 crouchStrideHipRaise에 더해 올림(m). 씬에 저장된 값과 따로 두려고 새 항목으로 뺐다")]
        public float crouchWalkExtraRaise = 0.08f;

        [Tooltip("웅크린 골반이 진행 방향에서 수평으로 돌아가도 되는 각(도). 넘는 만큼 되돌림(상체는 그대로)")]
        public float crouchPelvisYawMax = 10f;
        [Tooltip("웅크린 골반이 옆으로 기울어도 되는 각(도)")]
        public float crouchPelvisRollMax = 8f;
        /// <summary>시험용: 다리 모양 보정을 끈다(보정 전후 비교)</summary>
        public static bool LegShapeOff;

        // 골반이 진행 방향 기준으로 넘게 돌거나 기운 만큼만 되돌린다. 척추의 세계 회전은 지켜 상체는 그대로.
        void CrouchPelvis(float w)
        {
            if (hips == null || spine == null || lUpperLeg == null || rUpperLeg == null) return;
            Vector3 hR = rUpperLeg.position - lUpperLeg.position; if (hR.sqrMagnitude < 1e-4f) return;
            Vector3 flat = hR; flat.y = 0f;
            float yaw = Vector3.SignedAngle(mover.right, flat, Vector3.up);
            float roll = Mathf.Asin(Mathf.Clamp(hR.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            float yx = Mathf.Sign(yaw) * Mathf.Max(0f, Mathf.Abs(yaw) - crouchPelvisYawMax);
            float rx = Mathf.Sign(roll) * Mathf.Max(0f, Mathf.Abs(roll) - crouchPelvisRollMax);
            if (yx == 0f && rx == 0f) return;
            Quaternion keep = spine.rotation;
            Vector3 fwd = mover.forward; fwd.y = 0f; fwd.Normalize();
            // roll > 0: 오른쪽 고관절이 높음 → 진행 방향 축으로 오른쪽을 내린다
            Quaternion q = Quaternion.AngleAxis(-yx * w, Vector3.up) * Quaternion.AngleAxis(rx * w, fwd);
            hips.rotation = q * hips.rotation;
            spine.rotation = keep;
        }

        void CrouchNarrowFeet(ref Vector3 lp, ref Vector3 rp, Vector3 lr2, float w)
        {
            float hipW = Vector3.Dot(rUpperLeg.position - lUpperLeg.position, lr2);
            if (hipW < 0.05f) return;
            float gap = Vector3.Dot(rp - lp, lr2), max = hipW * crouchMaxWidth;
            if (gap > max) { float d = (gap - max) * 0.5f * w; lp += lr2 * d; rp -= lr2 * d; }
        }

        // 2026-12-22 잠입 웅크림(상수: 씬에 저장된 값이 가리지 않게). 이동 속도·충돌체 높이(1.1m)는 PlayerController 그대로다
        const float CrouchIdleRaise = 0.32f, CrouchWalkLower = 0.03f; // 멈춤 골반 올림 / 걷기 골반 낮춤(m)
        const float CrouchIdleLean = 40f, CrouchWalkLean = 30f;       // 클립 위에 더 숙이는 각(도, 멈춤 / 걷기)
        const float CrouchHipBack = 0.04f, CrouchArmKeep = 0.8f;
        static readonly int HSpeedParam = Animator.StringToHash("Speed");
        float crouchSpeedNat = -1f;

        void ApplyStealthCrouch(Vector3 right, float w)
        {
            // 1) 클립이 딛은 발 위치·방향 기억 → 2) 골반 올림 → 3) 다리 IK로 발을 원래 자리에(미끄러짐 없음, 무릎이 덜 굽음)
            float mv = player != null ? player.PlanarVelocity.magnitude : 0f;
            crouchMoveW = Mathf.MoveTowards(crouchMoveW, mv > 0.25f ? 1f : 0f, Time.deltaTime * 4f);
            float stride = Mathf.Lerp(1f, crouchStrideScale, crouchMoveW * w);
            // 2026-12-22 「뒤꿈치에 주저앉는 쪼그려 앉기」: 멈춘 웅크림 클립(무릎 꿇은 대기)의 골반이 0.35m로 무릎보다 낮았다 → 멈춘 동안은 골반을
            // CrouchIdleRaise만큼 올려(약 0.7m) 두 발로 버틴 낮은 자세로 만들고, 걷는 동안은 예전보다 CrouchWalkLower 낮춘다.
            // 두 클립이 섞이는 비율(애니메이터 Speed)로 나눠야 멈추고 출발할 때 골반이 꺼졌다 솟지 않는다.
            if (crouchSpeedNat < 0f) { if (animDriver == null) animDriver = GetComponent<CharacterAnimDriver>(); crouchSpeedNat = animDriver != null ? Mathf.Max(0.1f, animDriver.crouchWalkNatural) : 1.2f; }
            float walkK = animator != null && player != null ? Mathf.Clamp01(animator.GetFloat(HSpeedParam) / crouchSpeedNat) : crouchMoveW;
            float raise = stealthHipRaise + (crouchStrideHipRaise + (LegShapeOff ? 0f : crouchWalkExtraRaise) - CrouchWalkLower) * walkK + CrouchIdleRaise * (1f - walkK);
            bool shape = !LegShapeOff && player != null && popBones != null;
            if (hips != null && (raise > 0f || stride < 0.999f || shape) && lUpperLeg != null && lLowerLeg != null && lFoot != null && rUpperLeg != null && rLowerLeg != null && rFoot != null)
            {
                Vector3 lp = lFoot.position, rp = rFoot.position;
                Quaternion lr = lFoot.rotation, rr = rFoot.rotation;
                // 보폭 줄이기: 발의 앞뒤 거리(골반 기준)만 줄인다(좌우·높이는 클립 그대로)
                Vector3 f = mover.forward, hc = hips.position;
                lp -= f * (Vector3.Dot(lp - hc, f) * (1f - stride));
                rp -= f * (Vector3.Dot(rp - hc, f) * (1f - stride));
                // 2026-12-11 Fable 2차: 앞뒤만 줄이면 클립이 한 줄로 딛는 웅크려 걷기에서 두 발이 엇갈려 두 다리가 서로 뚫었다(홀 42프레임)
                // → 두 발 사이 좌우 간격(두 고관절을 잇는 방향)에 하한 crouchMinFootGap을 둔다. 모자란 만큼 반씩 바깥으로.
                Vector3 lr2 = rUpperLeg.position - lUpperLeg.position; lr2.y = 0f;
                if (lr2.sqrMagnitude > 1e-4f)
                {
                    lr2.Normalize();
                    float gap = Vector3.Dot(rp - lp, lr2);
                    if (gap < crouchMinFootGap) { float d = (crouchMinFootGap - gap) * 0.5f * w; lp -= lr2 * d; rp += lr2 * d; }
                    if (shape) CrouchNarrowFeet(ref lp, ref rp, lr2, w);
                }
                if (shape) CrouchPelvis(w * crouchMoveW); // 꿇은 대기(한쪽 무릎)는 골반이 기우는 게 맞다 → 걷는 동안만
                hips.position += Vector3.up * (raise * w);
                if (player != null && spine != null)
                {   // 상체를 앞으로: 고관절에서 먼저 접고(다리는 바로 아래 IK가 제자리에) 나머지는 척추·가슴. 엉덩이를 조금 뒤로 빼 무게를 발 위에
                    float lean = Mathf.Lerp(CrouchIdleLean, CrouchWalkLean, walkK) * w * (1f - dragW);
                    hips.position -= f * (CrouchHipBack * w * (1f - dragW));
                    Rotate(hips, right, lean * 0.4f);
                    Rotate(spine, right, lean * 0.35f);
                    if (chest != null && chest != spine) Rotate(chest, right, lean * 0.25f);
                    // 고개는 앞을 보게 되들고, 팔은 상체와 함께 뒤로 돌아간 만큼 되돌려 아래로 늘어지게
                    if (neck != null) Rotate(neck, right, -lean * 0.4f);
                    if (head != null) Rotate(head, right, -lean * 0.4f);
                    Rotate(lUpperArm, right, -lean * CrouchArmKeep); Rotate(rUpperArm, right, -lean * CrouchArmKeep);
                }
                if (player != null && popBones != null)
                {
                    // 무릎은 클립이 굽힌 면 그대로(2026-12-08 4차 LegIK)
                    LegIK(lUpperLeg, lLowerLeg, lFoot, lp, 1f);
                    LegIK(rUpperLeg, rLowerLeg, rFoot, rp, 1f);
                }
                else
                {
                    Vector3 kneeFwd = mover.forward * 0.4f;
                    TwoBoneIK(lUpperLeg, lLowerLeg, lFoot, lp, lLowerLeg.position + kneeFwd, 1f);
                    TwoBoneIK(rUpperLeg, rLowerLeg, rFoot, rp, rLowerLeg.position + kneeFwd, 1f);
                }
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
        /// <summary>2026-12-13 제자리 돌기(CharacterAnimDriver): 클립 발과 캐릭터 회전이 이미 맞물려 디디므로 발 고정을 쉰다
        /// (고정 장치는 몸 속도 0이면 내딛는 발을 들지 않고, 40° 넘게 돌면 디딘 발을 놓고 바닥을 끌어 옮겨 발이 초속 1~2.7 m로 쓸렸다)</summary>
        [System.NonSerialized] public bool clipDrivesFeet;
        [Tooltip("발바닥이 바닥에서 이 높이(m) 안으로 내려오면 디딘 것으로 본다")]
        public float plantEnter = 0.035f;
        [Tooltip("발바닥이 이 높이(m) 위로 들리면 놓는다")]
        public float plantExit = 0.07f;
        [Tooltip("동작상 발 위치가 고정점에서 이만큼(m) 벌어지면 놓는다")]
        public float lockRelease = 0.45f;
        [Tooltip("휘두르는 발의 최소 높이(m): VARCO 걷기는 앞으로 내딛는 발이 바닥을 스치며 지나간다")]
        public float swingClearance = 0.03f;
        public float pivotSwingClearance = 0.05f; // 제자리 돌기 중 옮겨 딛는 발 최소 높이
        /// <summary>제자리 돌기 중 디딘 발을 놓는 몸 회전(도) — 다른 발이 디뎌 있을 때만</summary>
        public float pivotYawRelease = 60f;
        // 2026-12-14 제자리 180° 돌기 준비 걸음 — 경사로 시험 [오르막 달리기] F415~418 무릎 교차 0.15·0.28·0.32·0.26을 없앴다.
        // 진단(프레임별 발 기록): 돌기 클립 자체는 한 번도 엇갈리지 않는다(클립 원래 무릎 교차값 −0.5 ~ −1.2). 엇갈림은 발 고정이 만들었다.
        //  · 180° 돌기 클립은 한 발(축발: 오른쪽으로 돌면 왼발, 왼쪽으로 돌면 오른발)을 몸 바로 아래 제자리에 둔 채 몸이 126° 돌 때까지
        //    딛고 있고, 다른 발만 한 번 휘돌아 옮긴다(Turn180R 왼발목은 세계 좌표에서 3cm도 안 움직임, 몸이 그 위로 9.5cm 옮겨 옴).
        //  · 그런데 실제 축발은 "멈출 때 디딘 자리"에 고정돼 있다. 경사로에서는 내리막을 걷다 멈춰 왼발 고정 자리가 클립 축발 자리보다
        //    25cm(돌기 클립으로 다 섞인 뒤 30cm) 뒤, 오른발은 15cm 앞이었다. 몸이 오른쪽으로 돌면 뒤에 붙잡힌 왼발은 몸 기준 오른쪽으로
        //    넘어가(83°에서 왼발목이 몸 중심 오른쪽 25cm, 오른발목은 왼쪽 8cm) 두 다리가 X자가 됐다.
        //    평지에서 멈췄다 도는 경우도 같은 꼴이라(축발이 뒤·바깥으로 13~26cm) 교차값이 −0.09 ~ +0.02까지 올라와 있었다(판정 0.15 바로 아래).
        //  · 12-13의 60° 규칙(pivotYawRelease)은 "다른 발이 디뎌 있을 때"만 놓는데, 그때 다른 발은 클립이 휘돌리는 중이라 못 놓았고,
        //    그 조건을 빼면(실패한 시도) 두 발이 함께 떠 「서 있는데 발이 뜸」이 생겼다. 돌고 난 뒤 놓는 것으로는 늦다.
        // → 사람이 발을 엇갈려 선 채 뒤돌 때처럼, 돌기 전 준비 구간(Turn180R은 첫 0.13초 동안 몸을 돌리지 않는다)에 축발을 클립 자리(몸 아래)로
        //   한 걸음 옮겨 딛고(다른 발이 바닥에 다 내려앉아 있을 때만, 먼저 들고 옮기는 호), 그 발이 디디면 도는 쪽 발도 몸 회전에 실려
        //   축발 쪽으로 넘어갈 자리일 때 놓아 클립의 휘돌기로 이어지게 한다. 항상 한 발은 디뎌 있다.
        // 놓을지는 거리가 아니라 "몸이 도는 동안 그 발이 반대쪽 다리 쪽으로 넘어갈 거리"로 정한다(PivotCross): 축발이 앞에 있거나
        // (경사로 [내리막 달리기] 출발: 16cm 앞 — 몸이 돌면 바깥으로 벌어질 뿐) 도는 발이 뒤에 있으면(사람처럼 조작 [뒤돌아 남쪽 걷기]: 22cm 뒤)
        // 엇갈리지 않으므로 옮겨 딛지 않는다. 거리만으로 놓았더니(1차 시도) 그런 발까지 한 걸음씩 더 떼어, [내리막 달리기] 출발은
        // 교차 최대가 −0.54 → −0.15로 오히려 나빠졌다.
        // 결과(돌기별 무릎 교차 최대, 0.15를 넘으면 이상): 경사로 [오르막 달리기] +0.32 → −0.26, 사람처럼 조작 [뒤돌아 남쪽 걷기] +0.02 → −0.62,
        // 웅크려 걷기 시험의 선 채 돌기 +0.00 → −0.23 · −0.09 → −0.31. 옮겨 딛지 않는 돌기(경사로 −0.69 · −0.54 등)는 그대로.
        // 값은 상수: 공개 필드로 두면 씬에 저장된 값이 스크립트 기본값을 가려 시험한 값과 달라질 수 있다.
        /// <summary>제자리 돌기 준비 걸음: 붙잡힌 발이 몸 회전에 실려 반대쪽 다리 쪽으로 이만큼(m) 넘게 넘어갈 것 같으면 미리 옮겨 딛는다.
        /// 실측 넘어갈 거리 — 옮겨 디뎌야 했던 발: 경사로 축발 0.23→0.32·도는 발 0.15~0.17, 조작 축발 0.05→0.25(클립이 섞이는 0.12초 동안 커짐),
        /// 웅크려 걷기 시험 축발 0.13→0.17 / 그럴 필요가 없던 발: 0.06 이하</summary>
        const float pivotRestepCross = 0.10f;
        /// <summary>축발 준비 걸음을 뗄 수 있는 시간(돌기 시작부터, 초). 걸음 0.2초가 클립이 다른 발을 드는 때(시작 0.38초 뒤)보다 먼저 끝나야 한다</summary>
        const float pivotRestepWindow = 0.14f;
        static readonly int HTurn180R = Animator.StringToHash("Turn180R"), HTurn180L = Animator.StringToHash("Turn180L");
        bool pivotWas; float pivotT; int pivotAxisSide; // 지난 프레임 제자리 돌기 중이었나 · 돌기 시작 뒤 시간 · 축발(−1 왼발, +1 오른발, 0 모름)

        /// <summary>
        /// 지금 재생(또는 섞여 들어오는) 제자리 180° 돌기 클립의 축발: −1 왼발(Turn180R), +1 오른발(Turn180L), 0 모름.
        /// 2026-12-14 기록으로 확인: Turn180R은 오른발만 휘돌고(몸 55~126°) 왼발은 제자리, Turn180L은 그 반대(왼발이 87°부터 휘돎).
        /// 90° 돌기(Turn90R/L)는 클립이 첫 프레임부터 돌아(0.2초에 38°) 준비 걸음을 뗄 틈이 없고 축발을 확인할 시험이 없어 넣지 않았다.
        /// 입력 방향으로 고르면 정반대(180°) 입력에서 부호가 흔들려 CharacterAnimDriver가 고른 클립과 어긋날 수 있어 애니메이터 상태를 읽는다.
        /// </summary>
        int PivotAxisSide()
        {
            if (animator == null || !animator.isActiveAndEnabled) return 0;
            int h = (animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0)).shortNameHash;
            return h == HTurn180R ? -1 : h == HTurn180L ? 1 : 0;
        }

        /// <summary>
        /// 2026-12-14: 고정된 발이 지금 자리에 붙잡힌 채 몸이 돌면 반대쪽 다리 쪽으로 얼마나(m) 넘어가는가(+면 넘어감).
        /// 고정 자리와 클립 발 자리의 수평 차이를 몸 기준 바깥쪽(out)·앞(fwd) 성분으로 나누면, 몸이 φ만큼 돈 뒤 안쪽으로 들어온 거리는
        ///   축발: −fwd·sinφ − out·cosφ (뒤에 있을수록 넘어감) / 도는 발: +fwd·sinφ − out·cosφ (앞에 있을수록 넘어감)
        /// — 왼쪽·오른쪽 돌기 모두 같은 식(거울). φ는 그 발이 붙잡혀 있는 동안 몸이 도는 각: 축발은 다른 발이 다시 디딜 때까지(126°) 가운데
        /// 가장 많이 넘어가는 110° 근처, 도는 발은 클립이 들 때까지(Turn180R 55°, Turn180L 87°)라 60°로 본다.
        /// </summary>
        float PivotCross(FootLock f, bool axis)
        {
            if (f == null || !f.locked || f.foot == null) return 0f;
            Vector3 d = f.lockPos - f.foot.position; d.y = 0f;
            float outw = Vector3.Dot(d, mover.right) * (f == lLock ? -1f : 1f), fwd = Vector3.Dot(d, mover.forward);
            return axis ? -0.940f * fwd + 0.342f * outw   // sin110° = 0.940, −cos110° = 0.342
                        : 0.866f * fwd - 0.5f * outw;      // sin60° = 0.866, cos60° = 0.5
        }
        [Tooltip("디딘 발이 몸과 달리 수평으로 붙잡혀 있을 수 있는 최대 각(도). 넘으면 발이 같이 돈다(2026-12-08 4차)")]
        public float footLockMaxYaw = 20f;
        [Tooltip("발 방향이 클립 발 방향에서 벗어날 수 있는 최대 각(도, 경사·발끝 맞춤 포함)")]
        public float footMaxDeviation = 35f;

        /// <summary>시험 진단용(2026-12-14): 두 발 고정 상태·디딘 뒤 몸이 돈 각</summary>
        // 시험 진단용(2026-12-22 끌기 8차, 동작에는 쓰지 않음): 끄는 중 옮겨 딛는 발(stepArc · 풀림 · w>0)이 있던 프레임 수(몸 움직임 / 멈춤),
        // 그중 몸이 멈춘(0.3 m/s 미만) 「발끝 띄우기」 조건 프레임과, 그때 발끝이 바닥+남은 거리(최대 3cm)보다 낮아 띄울 필요가 있던 프레임. 시험 도구가 끌기 시작에 0으로 되돌린다
        public static int DiagArcMove, DiagArcStop, DiagToeCond, DiagToeNeed;
        public string FeetDebug => lLock == null || rLock == null ? "" :
            $"왼발 {(lLock.locked ? "고정" : "풀림")} w{lLock.w:F2} 돈각 {Mathf.Abs(Mathf.DeltaAngle(lLock.lockYaw, mover.eulerAngles.y)):F0}° / 오른발 {(rLock.locked ? "고정" : "풀림")} w{rLock.w:F2} 돈각 {Mathf.Abs(Mathf.DeltaAngle(rLock.lockYaw, mover.eulerAngles.y)):F0}°";

        class FootLock
        {
            public Transform up, low, foot, toe;
            public bool locked, armed = true; // armed: 발이 한 번 들린 뒤에만 다시 고정(놓자마자 다시 잡으면 발이 순간이동했다)
            public Vector3 lockPos, lastTarget, prevClip;
            public Quaternion lockRot, lastRot = Quaternion.identity;
            public float lockProgW, lastProgW; // 2026-12-29: lockRot · lastRot에 들어 있던 발끝 보정 가중치(ApplyFootProgression)
            public float lockYaw;
            public float dbgSole, dbgV; // 시험 도구 추적용
            public float lockKnee;           // 2026-12-22: 디딘 순간 무릎 각(끌기 놓기 기준)
            public float lastKnee, prevKnee; // 지난·그 전 프레임 최종 자세의 무릎 안쪽 각(°, 180 = 곧음). 끌기 놓기 판정용
            public bool stepArc; // 바닥에 있는 채로 놓았으면 짧게 들어 옮겨 딛는다
            public bool liftFirst; // 2026-12-11: 몸이 돌아(yawErr) 바닥에 디딘 채 놓음 → 먼저 들고 옮긴다(stepLiftFirst)
            public bool settle; // 2026-12-22: 멈춘 뒤 벌어진 발을 모으는 걸음 중(settleGap)
            public bool pivotStepped; // 2026-12-14: 이번 제자리 돌기에서 준비 걸음(pivotRestepCross)을 이미 뗐다 — 돌기마다 발당 한 번만
            public bool hasPrev;
            public float w;
            // 2026-12-08 5차: 발끝(앞꿈치) 고정점·마지막에 보인 발끝·이번 프레임 붙잡기 세기·닿으려면 골반을 내려야 하는 높이(m)
            public Vector3 lockToe, lastToe;
            public float pinW, reachNeed;
            public Vector3 toeOff; // 발 기준 발끝 뼈 위치(없으면 0 = 발목)
            // 2026-12-08 6차: 붙는 순간 이어받은 수평 속도(감쇠) / 지난 프레임 보인 발끝 수평 속도 / 바닥 붙이기·휘두름 들기 세기(시간에 걸쳐)
            public Vector3 anchorVel, visVel;
            public float plantK, swingKs;
            // 발 회전 보정 필터: 이번 프레임 클립 발 회전, 걸러 낸 보정(월드, 클립 기준)과 그 각속도(도/초)
            public Quaternion clipRot = Quaternion.identity, corr = Quaternion.identity;
            public Vector3 corrVel;
            public bool hasCorr;
            // 2026-12-08 7차: 바닥 뚫음 올림(m, 속도 제한)·디딘 채 깊이 묻힌 시간(초)·붙는 순간 밀어 줄 남은 거리(m)·지난 프레임 다리가 못 닿은 거리(m)
            public float liftOut, buriedT, settleLeft, overReach;
            // 2026-12-08: 고정이 꺼진 동안 걸러 낸 발 아래 바닥 높이(m)와 그 값이 있는지
            public float groundS; public bool hasGroundS;
            public float liftS, liftV; // 고정이 꺼진 동안 바닥 들기를 부드럽게 따라간 값(2026-12-09)
            // 2026-12-22 끌기 10b: 끄는 중 옮기는 발끝을 쉬는 높이 위로 띄운 높이(m, 시간에 걸쳐) · 지난 프레임 예상한 발끝 높이와 실제(IK 뒤) 발끝 높이 차(m)
            public float dragToeH, toeEst, toeErr; public bool hasToeEst;
            // 2026-12-22 끌기 13차(착지): 지난 프레임 발끝의 뒤쪽 자리(엉덩관절 기준 m) · 착지 높이 낮추기 세기 · 클립보다 먼저 디딘 발(남은 시간) · 디딘 뒤 내려앉는 높이
            public float landS, landCapW, landHold, landH, landCap, landK; public bool hasLandS;
            // 끌기 14차: 이 발의 발끝이 디뎌 쉰 높이(바닥 GroundY 기준 m) — 막 디뎠을 때 / 디딤 끝(뒤꿈치가 들리며 조금 올라감). restN = 수평·높이 모두 1mm 안으로 머문 프레임 수
            public float restPlant, restEnd, dragBase; public int restN; public bool hasRest, restNew;
        }
        FootLock lLock, rLock;
        // 2026-12-22 끌기 10b: 끄는 중 옮기는 발끝을 쉬는 높이 위로 띄우는 높이(m). 사람이 발을 옮길 때 발끝 들림 2~3cm 정도(9차 7cm는 걸음이 과하게 높았다)
        const float DragToeClear = 0.026f;
        // 2026-12-22 끌기 13차: 끄는 걸음은 걷기 클립을 거꾸로 튼 것이라, 앞으로 걸을 때의 「발끝 떼기」(뒤 끝에서 발끝이 쉬는 높이 +10~18cm로 솟음)가 거꾸로 착지가 된다
        // → 발이 디딜 자리 위에 먼저 와서 수직으로 떨어졌다(12차 기록 끌기88~91 오른발 13.9 → 11.7 → 9.3 → 6.6cm, 남은 수평 1.3~2.5cm. 클립 발끝을 따로 재도 14 → 10 → 6 → 4cm).
        // 사람이 뒷걸음으로 디딜 때처럼, 뒤로 뻗는 속도가 주는 것으로 남은 수평 거리를 셈해 그 거리에 비례해 낮춘다
        const float LandDecel = 22f, LandSlope = 0.5f, LandOff = 0.06f, LandMin = 0.02f, DragFastClear = 0.0212f, DragFastMax = 0.0304f; // 발이 멈추는 감속(m/s²) · 남은 거리 1m당 높이 · 미리 내려와 있을 거리(m) · 마지막 높이(m) · 빠르게 움직이는 발이 자기 디딤 끝 높이 위로 지킬 높이 · 막 디딜 때 높이 위 상한(m, 착지 직전 3cm)
        float dragToeRest; // 디딘 발끝(IK 뒤)이 그 아래 바닥(GroundY)에서 쉬는 높이(m), 디딜 때마다 다시 잰다
        const float SettleDelay = 0.12f, SettleGap = 0.10f; // 멈춘 뒤 발 모으기: 기다리는 시간(초) · 벌어진 거리(m)
        float standStillT;
        float reachDrop, reachDropVel; // 디딘 다리가 닿도록 골반을 내린 높이(m, 5차)
        [Tooltip("디딘 다리가 다 펴져도 발이 안 끌리게 골반을 내릴 수 있는 최대 높이(m)")]
        public float reachDropMax = 0.05f;
        Vector3 feetMoverPos; Quaternion feetMoverRot = Quaternion.identity; bool hasFeetMoverPos; float prevMoverSpd;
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
                lLock = new FootLock { up = lUpperLeg, low = lLowerLeg, foot = lFoot, toe = lToe, toeOff = lToeOffLocal };
                rLock = new FootLock { up = rUpperLeg, low = rLowerLeg, foot = rFoot, toe = rToe, toeOff = rToeOffLocal };
                selfCols = player.GetComponentsInChildren<Collider>(true);
            }
            if (ankleH < 0f)
            {
                // 첫 프레임(대기, 발바닥 평평)에서 발목과 발끝 뼈의 높이 차를 발목 높이로 쓴다
                float a = lFoot.position.y - (lToe != null ? lToe.position.y : lFoot.position.y);
                ankleH = Mathf.Clamp(a, 0f, 0.15f);
            }
            // 순간 이동(체크포인트 부활·시험 배치·암살 맞춤 등 한 프레임 0.5m 넘게, 달리기 한 프레임은 0.3m 안).
            // 2026-12-08 동작 검수: 고정 가중치가 0.2초에 걸쳐 풀리는 동안 다리가 옛 발자리(몇 m 뒤)로 뻗어 L자로 앉은 자세가 됐다 → 처음엔 고정을 비웠는데,
            // 그러면 붙잡혀 있던 다리가 한 프레임에 클립 자세로 돌아가 튀었다(끌기 시험 F31 허벅지 72°/프레임·발 45cm/프레임²)
            // → 고정점·지난 프레임 발 자리를 몸이 옮겨진 만큼(위치·회전) 같이 옮긴다: 몸 기준 다리 자세가 그대로 이어지고 옛 자리로 뻗지도 않는다
            // 15차: 시험이 경비 옆 30cm로 다시 옮기는 경우를 놓쳤다 → 0.5m가 아니어도 수평 15cm 넘게, 지난 프레임 속도의 3배+2.5m/s보다 빠르면 순간 이동으로 본다
            // (가속으로는 한 프레임에 속도가 그만큼 뛸 수 없다. 속도로 재야 프레임이 멈칫해 dt가 길어진 프레임을 순간 이동으로 오인하지 않는다.
            //  수평만: 계단에서 컨트롤러가 한 프레임에 높이를 올리는 것은 순간 이동이 아니다)
            float moverStep = hasFeetMoverPos ? (mover.position - feetMoverPos).magnitude : 0f;
            Vector3 moverFlat = hasFeetMoverPos ? mover.position - feetMoverPos : Vector3.zero; moverFlat.y = 0f;
            float moverSpd = dt > 1e-5f ? moverFlat.magnitude / dt : 0f;
            bool teleported = hasFeetMoverPos && (moverStep > 0.5f || (moverFlat.magnitude > 0.15f && moverSpd > prevMoverSpd * 3f + 2.5f));
            prevMoverSpd = teleported ? 0f : moverSpd;
            // 2026-12-09: 고정이 꺼진 채(암살·파쿠르) 몸이 스크립트로 빠르게 옮겨질 때도 같이 옮긴다. 공중 암살 이륙에서 발을 놓는 0.12초 동안
            // 고정점이 월드에 남아 몸(초속 4~5m)이 떠나는 만큼 다리가 뒤로 끌렸다가 놓이며 정강이가 6~10°/프레임 흔들렸다(F38~52, 클립 0.3)
            // → 몸 기준으로 섞이게(놓는 동안 다리 모양이 몸 기준 직전 자세에서 클립으로 이어짐)
            bool carry = hasFeetMoverPos && !teleported && !lockAllowed && dt > 1e-5f && moverStep / dt > releaseCarrySpeed;
            if (teleported || carry)
            {
                Quaternion dq = mover.rotation * Quaternion.Inverse(feetMoverRot);
                Vector3 oldP = feetMoverPos, newP = mover.position;
                Vector3 Map(Vector3 v) => v == Vector3.zero ? v : newP + dq * (v - oldP);
                float dYaw = Mathf.DeltaAngle(feetMoverRot.eulerAngles.y, mover.eulerAngles.y);
                foreach (var f in new[] { lLock, rLock })
                {
                    f.lockPos = Map(f.lockPos); f.lockToe = Map(f.lockToe); f.lastTarget = Map(f.lastTarget); f.lastToe = Map(f.lastToe); f.prevClip = Map(f.prevClip);
                    f.lockRot = dq * f.lockRot; f.lastRot = dq * f.lastRot; f.lockYaw += dYaw;
                    f.anchorVel = dq * f.anchorVel; f.visVel = dq * f.visVel;
                }
            }
            feetMoverPos = mover.position; feetMoverRot = mover.rotation; hasFeetMoverPos = true;
            float fallback = mover.position.y;
            // 달릴 때 발을 붙잡으면 뗀 다리가 뒤로 15cm 끌리고 골반이 4cm 내려앉는다 → 빨라질수록 빨리 놓고, 전속력에서는 새로 붙잡지 않는다(이미 디딘 발은 뗄 때까지 둔다. 2026-12-23)
            float runK = Mathf.InverseLerp(player.runSpeed * 0.7f, player.runSpeed * 0.95f, player.PlanarVelocity.magnitude);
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
                // 경사로에서 제자리로 돌 때 땅 판정이 7~14프레임 꺼져(2026-12-22 평가) 골반 내림 · 발 바닥 맞춤이 함께 풀리고 두 발이 최대 8cm 떴다
                // → 도는 동안은 바닥이 바로 아래(15cm 안)면 디디고 있는 것으로 본다
                turnOnGround = playerCC != null && !playerCC.isGrounded && lockAllowed && player.ExternalTurn == 1 && mover.position.y - gRoot < 0.15f;
                float want = (lockAllowed && playerCC != null && (playerCC.isGrounded || turnOnGround)) ? Mathf.Clamp(baseY - Mathf.Min(gL, gR), 0f, 0.35f) : 0f;
                hipDrop = Mathf.SmoothDamp(hipDrop, want, ref hipDropVel, 0.1f, 1.5f, dt); // 지수 방식은 첫 프레임에 크게 움직여 골반이 튀었다
                // 디딘 다리 닿기(2026-12-08 5차): 뒤로 뻗은 디딘 다리가 거의 다 펴질 때(걷기 F117~118 무릎 0.91) 발을 붙잡으려면 골반을 조금 내린다.
                // 필요량은 지난 프레임 IK에서 잰 값(내리기 전 골반 기준이라 내린 만큼 다시 줄어들며 흔들리지 않음). 오를 땐 빠르게, 풀 땐 천천히.
                float needReach = (lockAllowed && playerCC != null && (playerCC.isGrounded || turnOnGround)) ? Mathf.Min(reachDropMax * (1f - 0.7f * gaitW * (1f - crouch)), Mathf.Max(lLock.reachNeed, rLock.reachNeed)) : 0f; // 걷는 동안은 골반을 덜 내리고 뒤꿈치를 든다(2026-12-22)
                reachDrop = Mathf.SmoothDamp(reachDrop, needReach, ref reachDropVel, needReach > reachDrop ? 0.04f : 0.15f, 2f, dt);
                popHipDropApplied = hipDrop + reachDrop;
                if (popHipDropApplied > 0.001f) hips.position += Vector3.down * popHipDropApplied;
            }
            // 지면 따라가기(2026-12-03 경사로): 클립은 평평한 바닥(모델 원점, 골반을 내린 만큼 함께 내려감) 기준이다.
            // 판정(디딤·휘두름·최소 높이)은 "클립 바닥 대비 발바닥 높이(soleRel)"로 — 경사로에서도 평지와 같게.
            // 발은 그 발 아래 실제 바닥만큼 옮긴다(offset). 접지 중이고 차이가 40cm 이내일 때만(공중·난간 끝에서 끌려 내려가지 않게).
            if (playerCC == null) playerCC = player.GetComponent<CharacterController>();
            bool grounded = playerCC != null && (playerCC.isGrounded || turnOnGround);
            float flatRef = transform.position.y - hipDrop - reachDrop; // 디딘 다리 닿기로 내린 만큼도 클립 발이 같이 내려갔다(5차)
            float vBody = player.PlanarVelocity.magnitude;
            float gBody = lockAllowed ? 0f : GroundY(mover.position, fallback); // 고정이 꺼진 동안 옆 턱 판정 기준(몸 아래 바닥)
            // 2026-12-14 제자리 180° 돌기 준비 걸음(pivotRestepCross 설명 참고): 돌기가 시작되면 축발을 알아 두고, 두 발이 지금 자리에 붙잡힌 채
            // 몸이 돌면 반대쪽 다리 쪽으로 넘어갈 거리를 미리 잰다(아래 놓기 조건에서 발 순서와 상관없이 쓰려고 — 이 시점의 발 뼈는 아직 클립 자세)
            bool pivoting = lockAllowed && player.ExternalTurn == 1;
            if (pivoting && !pivotWas) { pivotT = 0f; pivotAxisSide = 0; lLock.pivotStepped = rLock.pivotStepped = false; }
            else if (pivoting) pivotT += dt;
            pivotWas = pivoting;
            if (pivoting && pivotAxisSide == 0) pivotAxisSide = PivotAxisSide(); // 돌기 첫 프레임엔 아직 섞기 전이라 모름 → 다음 프레임에 잡힌다
            FootLock pivotAxis = !pivoting ? null : pivotAxisSide < 0 ? lLock : pivotAxisSide > 0 ? rLock : null;
            float lPivotCross = pivotAxis != null ? PivotCross(lLock, pivotAxis == lLock) : 0f;
            float rPivotCross = pivotAxis != null ? PivotCross(rLock, pivotAxis == rLock) : 0f;
            // 2026-12-22 멈춘 뒤 발 모으기: 걷다 멈추면 두 발이 멈춘 자리(앞뒤 50~60cm)에 붙잡힌 채 남아, 클립은 뒷발을 끌어모으는데도
            // (낮게 끌어 놓기 조건 「들림·초속 2m」에 안 걸림) 무릎을 굽힌 런지 자세로 계속 서 있었다(평가 사진 cv_walkseq 뒤쪽 6칸, 골반 0.96 → 0.93m).
            // → 서 있은 지 settleDelay초가 지나고 붙잡힌 자리가 클립 발에서 settleGap 넘게 벌어졌으면 더 벌어진 발부터 한 발씩 들어 옮긴다.
            standStillT = vBody < 0.05f && lockAllowed && !pivoting && !dragging && !player.MotionLocked ? standStillT + dt : 0f;
            FootLock settleFoot = null;
            if (standStillT > SettleDelay && lLock.locked && rLock.locked && Mathf.Min(lLock.w, rLock.w) > 0.9f && Mathf.Min(lLock.plantK, rLock.plantK) > 0.99f
                && !(PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat))
            {
                Vector3 gl = lFoot.position - lLock.lockPos, gr = rFoot.position - rLock.lockPos; gl.y = gr.y = 0f;
                FootLock far = gl.sqrMagnitude > gr.sqrMagnitude ? lLock : rLock;
                if (Mathf.Max(gl.magnitude, gr.magnitude) > SettleGap) settleFoot = far;
            }
            foreach (var f in new[] { lLock, rLock })
            {
                Vector3 clipPos = f.foot.position;
                Quaternion clipRot = f.foot.rotation;
                f.clipRot = clipRot; // 발 회전 보정 필터 기준(RepinFeet)
                float ground = GroundY(clipPos, fallback, out Vector3 gNormal);
                float soleAbs = SoleY(f) - ground;           // 실제 바닥 대비
                float soleRel = SoleY(f) - flatRef;          // 클립 바닥 대비(판정용)
                float offset = (lockAllowed && grounded && Mathf.Abs(ground - flatRef) < 0.4f) ? ground - flatRef : 0f;
                // 2026-12-08 고정이 꺼진 동안(뛰어넘기·암살 클립)의 발 아래 바닥:
                //  ① 옆 턱: 바닥 광선은 발 위 0.6m에서 내려 쏘므로, 착지 직전 상자 옆을 지나는 클립 발 아래에서 상자 윗면을 잡아 발을 50cm 넘게
                //     끌어올렸다(모든 뛰어넘기 왼발 141~158cm/프레임²) → 발 아래 바닥이 몸 아래 바닥보다 25cm 넘게 높고 발이 그 면보다 25cm 넘게
                //     아래면 옆 턱으로 보고 몸 아래 바닥을 쓴다.
                //  ② 바닥이 갑자기 바뀜: 공중 암살로 캣워크에서 뛰어내리며 발이 난간 옆 구조물 위를 지나는 순간 바닥이 3.20 → 3.65로 바뀌어,
                //     풀리는 발(pk)과 바닥 아래 발 올리기가 한 프레임에 24cm 뛰었다(무릎 26°/프레임, 슬로 모션 구간이라 기록 도구 수정 전엔 안 보였음)
                //     → 바닥이 높아질 때는 발마다 groundFollowSpeed(m/s) 이하로만 따라간다(디딘·고정 중엔 그대로).
                if (!lockAllowed && !f.locked)
                {
                    float gWant = (SoleY(f) - ground < -0.25f && ground > gBody + 0.25f) ? Mathf.Min(ground, gBody) : ground;
                    // 높아질 때만 속도 제한(낮아질 때는 바로: 난간 너머로 떨어질 때 뒤처진 바닥이 발을 끌어올리지 않게)
                    f.groundS = f.hasGroundS && gWant > f.groundS ? Mathf.MoveTowards(f.groundS, gWant, groundFollowSpeed * dt) : gWant;
                    f.hasGroundS = true;
                    soleAbs = SoleY(f) - f.groundS;
                }
                else { f.groundS = ground; f.hasGroundS = true; }
                float sole = lockAllowed ? soleRel : soleAbs;

                // 막기 자세로 발을 옮겨 딛는 중(ApplyCombatPose)에는 고정하지 않는다 — 옮긴 자리에서 다시 디뎌 고정된다
                // 2026-12-13 Fable 검수 뒤: 제자리 돌기 중에도 고정은 켜 둔다. 끄면 돌기 시작에 고정된 두 발이 한꺼번에 풀려 둘 다 들어 옮겨졌다
                // (조작 F496~501 두 발 6cm·초속 2m). 돌기 클립은 몸 회전을 캐릭터로 옮겨 디딘 클립 발이 제자리에 있으므로, 클립이 발을 들 때만 놓고
                // 몸 방향 40° 규칙(아래 yawErr)은 쓰지 않는다 → 한 발씩 옮겨 딛는다
                bool allow = lockAllowed && footLock && !player.MotionLocked && !blockFeetStepping && (runK < 1f || f.locked);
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
                // 13차: 끄는 중 뒤로 뻗은 발이 바닥 가까이(3.5cm 안) 내려와 뒤로 가는 속도가 다 줄었으면 그 자리에 디딘다. 클립 발은 아직 공중(6~10cm)이라 기다리면
                // 지나친 자리에서 2cm쯤 되돌아왔다(끌기89~91 남은 수평 2.4 → 2.5 → 0.8cm). 클립 발이 내려올 때까지(최대 0.2초)는 「클립이 발을 듦」으로 놓지 않는다
                bool landNow = false;
                Vector3 dragV = dragging && player != null ? player.PlanarVelocity : Vector3.zero; dragV.y = 0f;
                bool dragMove = dragging && lockAllowed && f.toe != null && vBody > 0.3f && dragV.sqrMagnitude > 0.04f;
                if (dragMove) dragV.Normalize();
                if (dragMove && !f.locked && f.w <= 0.2f && f.landCapW > 0.9f && f.lastToe != Vector3.zero)
                    landNow = Vector3.Dot(f.lastToe - f.up.position, dragV) > 0.15f && Vector3.Dot(f.visVel, dragV) < 0.5f
                              && f.lastToe.y - GroundY(f.lastToe, ground) - (f.hasRest ? f.restPlant : dragToeRest) < 0.035f;
                if (!f.locked) f.landHold = 0f;
                else if (f.landHold > 0f)
                {
                    f.landHold = sole < plantEnter + 0.015f || !dragging ? 0f : f.landHold - dt;
                    if (f.landHold > 0f) clipSwing = false;
                }
                float yawErr = Mathf.Abs(Mathf.DeltaAngle(f.lockYaw, mover.eulerAngles.y));
                // 2026-12-14 제자리 180° 돌기 준비 걸음: 몸 회전에 실려 반대쪽 다리 쪽으로 pivotRestepCross 넘게 넘어갈 발을 놓아 클립 자리로 옮겨 딛는다.
                //  · 다른 발이 디뎌 있을 때만. 두 발을 함께 놓으면 둘 다 떠 「서 있는데 발이 뜸」(12-13 조작 F496~501, 오늘 실패한 시도)
                //  · 축발 먼저: 다른 발이 바닥에 다 내려앉아 있고(plantK 끝) 돌기 시작 pivotRestepWindow초 안일 때만 — 그래야 0.2초 걸음이
                //    클립이 다른 발을 들기 전에 끝난다
                //  · 도는 쪽 발은 축발이 제자리를 잡은 뒤(축발이 넘어갈 거리가 pivotRestepCross 안): 놓으면 클립이 곧 드는 휘돌기로 이어진다
                //    (경사로에서 15cm 앞에 붙잡힌 오른발은 놓지 않으면 몸이 55° 돌 때까지 남아 발목이 왼발 앞을 9cm 가로지른다).
                //    축발이 반쯤 내려앉으면(다시 디딘 다음 프레임, 발끝 높이 2cm) 놓는다: 같은 프레임에 놓으면 두 발 최저 높이가 2.9cm(판정 3cm,
                //    1차 시도 F406)였고, 다 내려앉기를 기다리면 그 0.04초에 몸이 10° 더 돌아 교차 최대가 −0.26 → −0.16으로 나빠졌다(2차 시도)
                bool pivotRestep = false;
                if (pivotAxis != null && f.locked && !f.pivotStepped && !clipSwing && other.locked && other.w > 0.9f
                    && (f == lLock ? lPivotCross : rPivotCross) > pivotRestepCross)
                    pivotRestep = f == pivotAxis ? other.plantK > 0.99f && pivotT < pivotRestepWindow
                                                 : other.plantK > 0.49f && (f == lLock ? rPivotCross : lPivotCross) <= pivotRestepCross;
                if (allow)
                {
                    // 옮겨 딛는 중(호)에는 다시 고정하지 않는다 — 딛기를 끝까지 보여 준다
                    bool stepping = f.stepArc && f.w > 0.001f;
                    if (!f.locked && (landNow || (f.armed && clipPlanted && !stepping)))
                    {
                        f.landHold = landNow && !clipPlanted ? 0.2f : 0f;
                        f.landH = landNow ? Mathf.Max(0f, f.lastToe.y - GroundY(f.lastToe, ground) - (f.hasRest ? f.restPlant : dragToeRest)) : -1f; // −1 = 평소 디딤
                        f.locked = true; f.armed = false; f.liftFirst = false; f.settle = false; f.lockKnee = f.lastKnee;
                        // 2026-12-08 6차: 붙는 순간 튐. 5차는 고정점을 지금 발 자리에 두고 가중 w를 0.05초(2.5프레임) 직선으로 올려,
                        // 클립 발이 아직 움직이는 동안 "멀어지는 클립 발 ↔ 고정점" 사이를 직선으로 섞어 발이 앞으로 갔다 뒤로 돌아왔고(속도 +0.6v → −0.4v → 0),
                        // w가 0.5를 넘는 프레임에 발 높이를 바닥에 한 번에 붙여(lift = −sole, 최대 5cm) 정강이·발 위치가 한 프레임 튀었다
                        // (조작 F57 발 위치 4.3~4.7cm/프레임², F60~61 정강이 0.37→4.14→0.13m/s).
                        // → 고정점을 "지난 프레임에 보인 발(발끝)"에 두고 w를 바로 1로(위치가 이어짐), 보이던 수평 속도를 이어받아
                        //   lockSettleTime에 걸쳐 0으로 줄이며 고정점을 그만큼 밀어 준다(속도도 이어짐). 높이는 plantK로 plantSettleTime에 걸쳐 붙인다.
                        bool hasVis = f.lastTarget != Vector3.zero && f.lastToe != Vector3.zero;
                        f.lockPos = hasVis ? f.lastTarget : clipPos;       // 지금 보이는 발 자리에서 고정
                        f.lockRot = f.w > 0.001f ? f.lastRot : clipRot;    // 발 방향도 디딜 때 그대로
                        f.lockProgW = f.w > 0.001f ? f.lastProgW : FootProgWsNow;
                        f.lockToe = hasVis ? f.lastToe : (f.toe != null ? f.toe.position : clipPos);
                        f.lockYaw = mover.eulerAngles.y;
                        // 7차: 6차는 이어받는 속도 상한 0.9 m/s(첫 프레임 1.8cm)라 시험의 디딘 발 미끄러짐 기준(0.5 m/s = 1cm/프레임)을 그대로 넘었다
                        // (조작 F66 0.90, F705 0.95, F241 1.02). → 상한 lockSettleSpeedCap(기준 아래), 밀어 주는 총거리 lockSettleMaxDist(1cm 안)
                        f.anchorVel = hasVis ? Vector3.ClampMagnitude(f.visVel, lockSettleSpeedCap) : Vector3.zero;
                        f.settleLeft = lockSettleMaxDist;
                        f.buriedT = 0f; f.overReach = 0f;
                        f.w = 1f;
                    }
                    // 몸 방향이 디딘 뒤 40° 넘게 바뀌면 놓아 새로 딛게 한다(뒤돌 때 다리가 꼬이던 문제)
                    // 2026-12-04: 제자리에서 돌며 출발할 때 두 발이 같은 프레임에 풀려 디딘 발이 없어지고 발끝이 쓸렸다(초속 3.4m)
                    // → 방향 때문에 놓는 것은 다른 발이 확실히 디뎌 있을 때만(한 발씩 옮겨 딛기). 100° 넘게 돌면 그래도 놓는다.
                    // 높이로 든 것이 아니라 빠르기만으로 휘두름이면(멈추며 대기 동작으로 바뀔 때 클립 발이 한 프레임 크게 움직임)
                    // 역시 다른 발이 디뎌 있을 때만 놓는다(멈출 때 두 발이 함께 풀려 둘 다 4~7cm 떴다, 2026-12-04)
                    // (멈추는 중일 때만 — 걷는 중 방향을 꺾을 때 이 규칙이 놓아야 할 발을 붙들어 무릎이 꼬였다)
                    else if (f.locked && ((clipSwing && (sole > plantEnter || vBody > 0.3f || (other.locked && other.w > 0.9f)))
                             || (clipPos - f.lockPos).sqrMagnitude > lockRelease * lockRelease
                             || (!clipDrivesFeet && yawErr > 40f && ((other.locked && other.w > 0.9f) || yawErr > 100f))
                             // 2026-12-13: 제자리 돌기 중에는 몸이 60° 넘게 돌고 다른 발이 확실히 디뎌 있을 때만 놓는다
                             // (안 놓으면 경사로 180° 돌기에서 디딘 발이 방향을 못 따라가 무릎 교차 0.71, 경사로 F415~419)
                             || (clipDrivesFeet && yawErr > pivotYawRelease && other.locked && other.w > 0.9f)
                             // 2026-12-14: 제자리 180° 돌기 준비 걸음(위 pivotRestep) — 돌기 전에 클립 발 자리로 옮겨 딛는다
                             || pivotRestep
                             || f == settleFoot
                             // 2026-12-22 출발 첫걸음: 몸이 동작보다 앞서 나가 뒷발이 80~90cm 뒤에 붙잡힌 채 다리가 다 펴지고 발끝이 21cm 떴다 → 앞발이 디뎠으면 놓는다
                             || (gaitW > 0.5f && crouch < 0.5f && !clipDrivesFeet && !dragging && Vector3.Dot(f.up.position - f.lockPos, mover.forward) > WalkBackRelease + (other.locked ? 0f : 0.08f))
                             // 7차: 디딘 자리가 바닥 속(경사에서 웅크려 4cm 넘게 묻힘 0.06초) — 다른 발이 디뎌 있으면 놓아 클립 자리로 옮겨 딛는다
                             || (f.buriedT > 0.06f && other.locked && other.w > 0.9f)
                             // 7차: 뒤에 디딘 다리를 끝까지 펴도 못 닿고(지난 프레임 5mm 넘게 모자람) 클립 뒤꿈치가 들리는 중이면 놓는다.
                             // 6차 슬라이드 끝 F332~333: 달리며 뒤에 붙잡힌 오른 다리가 Lower Leg Stretch 1.01까지 펴져 무릎 면이 뒤집히고
                             // (Upper Leg Twist −0.06→−0.72, In-Out −0.57 안쪽) 무릎 교차 0.25 — 붙잡아도 발은 끌리고 있었다
                             || (f.overReach > 0.005f && sole > plantEnter && vBody > 0.3f && f.landHold <= 0f)
                             // 기절체 끌기(뒷걸음 = 걷기 클립 거꾸로): 클립 발이 들리기 전에 바닥을 낮게 쓸며 멀어져, 위 조건(들림)을 기다리는 동안
                             // 디딘 다리가 다 펴지고(무릎 171°, 4~5cm 모자람) 놓자마자 한꺼번에 접혔다(끌기 10차 F240~243 무릎 166→132°).
                             // 1cm 모자랄 때 놓아도 이미 171°라 놓는 동안 펴짐 상한(166°)에 4프레임 걸렸다가 접혔다(13차 F237~242) → 다 펴지기 전 놓는다.
                             // 15차: 펴짐 비율(클립 엉덩관절↔목표 거리)로 재면 실제 무릎과 어긋나 160°에서야 걸렸다 → 지난 프레임 실제 무릎 각(lastKnee)으로 판정.
                             // 16차: 무릎이 프레임마다 7~9°씩 펴져 150°를 넘은 다음 프레임엔 157°, 놓는 동안 상한 166°에 부딪혀 멈췄다가 접혔다(정강이 9°/프레임)
                             // → 이번 프레임 무릎을 지난 변화로 예측해 dragReleaseKnee를 넘기 전에 놓는다
                             || (dragging && f.landHold <= 0f && vBody > 0.3f && other.locked && other.w > 0.9f && (f.overReach > 0.005f || f.lastKnee + Mathf.Max(0f, f.lastKnee - f.prevKnee) > DragReleaseKnee(f)))))
                    {
                        f.locked = false;
                        f.buriedT = 0f; f.overReach = 0f;
                        f.stepArc = !clipSwing; // 바닥에 있는 채로 놓음 → 들어 옮김
                        // 2026-12-14: 준비 걸음도 먼저 들고 옮긴다(몸이 서 있어 시험의 미끄러짐 판정은 안 걸리지만, 바닥에 붙은 채 15~32cm를 끌면 안 된다)
                        f.settle = f == settleFoot;
                        // 2026-12-22 끌기 5차: 끄는 동안 놓은 발은 클립 발이 낮게 휘둘러도(clipSwing — 거꾸로 돌린 걷기라 발이 바닥을 쓸며 멀어짐) 늘 먼저 들고 옮긴다.
                        // 4차 시험(진압 경비) 놓는 순간 발끝이 바닥 2cm 안에서 한 프레임 6~10cm 쓸렸다(끌기 75~76 · 134~136, 무릎이 접히는 쪽 106→98°, 136→116°):
                        // 고정 자리와 클립 발 사이(최대 lockRelease 45cm)를 0.3초 섞기 곡선으로 따라잡는데, 호 높이도 같은 곡선이라 첫 프레임들은 거의 수평으로만 움직였다
                        if (dragging) f.stepArc = true;
                        f.liftFirst = f.stepArc && (yawErr > 40f || pivotRestep || f.settle || dragging);
                        if (pivotRestep) f.pivotStepped = true;
                        if (f.stepArc) f.armed = true; // 옮겨 딛은 뒤 클립 발이 바닥에 있으면 다시 고정
                    }
                }
                else { f.locked = false; f.liftFirst = false; if (blockFeetStepping) { f.armed = true; f.stepArc = false; } }
                // 붙은 순간 이어받은 속도로 고정점을 밀며 멈춘다(lockSettleTime 지수 감쇠, 7차: 총거리 settleLeft ≤ lockSettleMaxDist)
                if (f.locked && f.anchorVel.sqrMagnitude > 1e-8f && f.settleLeft > 1e-5f)
                {
                    Vector3 st = f.anchorVel * dt; st.y = 0f;
                    st = Vector3.ClampMagnitude(st, f.settleLeft);
                    f.settleLeft -= st.magnitude;
                    f.lockToe += st; f.lockPos += st;
                    f.anchorVel *= Mathf.Exp(-dt / Mathf.Max(0.005f, lockSettleTime));
                    if (f.anchorVel.sqrMagnitude < 0.0004f) f.anchorVel = Vector3.zero;
                }
                else if (!f.locked) f.anchorVel = Vector3.zero;
                // 놓기: 공격·구르기(MotionLocked, 클립이 몸을 크게 옮김)는 lockReleaseMotion초 — 5차는 0.2초 동안 옛 고정 자리로 다리를 끌어
                // 칼 런지(전투 F199 공격 시작 → F209~210 놓기 끝)에 다리가 거의 다 펴진 채 허벅지 비틀림이 1.26→−0.03→1.86으로 뒤집혔다.
                // 기절체 끌기(느린 뒷걸음)는 0.3초: 0.2초면 놓는 첫 2프레임에 발끝 붙잡기가 다 빠져 발이 4~6cm/프레임² 튀었다(끌기 12차)
                // 2026-12-11 Fable 2차: 칼 런지 때 0.12초 동안 뒷발이 옛 고정 자리로 끌려 고관절이 뒤로 65.8° 젖혀졌다(전투 시험 5프레임)
                // → 고정점이 클립 발에서 멀리(20cm 넘게) 남은 발일수록 빨리 놓는다(최소 lockReleaseMotion의 35%). 가까운 발은 그대로(튐 없음).
                float relMotion = lockReleaseMotion;
                if (player.MotionLocked && !clipTakedown && !f.locked)
                {
                    Vector3 sep = f.lockPos - clipPos; sep.y = 0f;
                    relMotion *= Mathf.Clamp(0.2f / Mathf.Max(0.001f, sep.magnitude), 0.35f, 1f);
                }
                f.w = Mathf.MoveTowards(f.w, f.locked ? 1f : 0f, dt / (f.locked ? 0.05f : blockFeetStepping ? 0.06f : player.MotionLocked ? (clipTakedown ? lockReleaseClip : relMotion) : dragging || (f.settle && vBody < 0.3f) ? 0.3f : Mathf.Lerp(0.2f, 0.04f, runK)));
                // 섞기 곡선은 SmoothStep(놓기 시작·끝에서 속도 0): 직선 w는 놓는 첫 프레임에 발 속도가 (클립−고정점)/0.2초만큼 한 번에 생겼다
                // 끌기 27차: 암살 클립(clipTakedown)은 lockReleaseClip초 — 웅크린 다리(클립과 약 80° 차이)를 0.12초에 놓으면 사건 다음 프레임부터
                // 허벅지·발이 초당 600~900°로 돌기 시작해 제압 시작 F32에 12~18°/프레임 튀었다
                float ws = f.w * f.w * (3f - 2f * f.w);

                Vector3 target = clipPos;
                Quaternion footRot = clipRot;
                // 2026-12-11 웅크려 걷기 시험: 원을 돌며 걸으면 몸이 돈 각도(yawErr) 때문에 발이 아직 바닥에 디딘 채 놓이는데(stepArc),
                // 옮겨 딛기가 섞기 곡선(ws, 처음엔 느림)으로 수평 이동과 들기를 같이 시작해 첫 2~3프레임 발이 바닥 2cm 안에서 1~2.8cm씩 쓸렸다
                // (웅크려 원 그리기 30프레임). → 바닥에 디딘 채 놓은 발은 먼저 들고(호 높이는 놓기 진행 p에 바로 비례), stepLiftFirst 뒤에 옮긴다.
                float wsH = ws;
                if (f.stepArc && f.liftFirst && !f.locked && lockAllowed)
                {
                    float pr = Mathf.Clamp01((1f - f.w - stepLiftFirst) / (1f - stepLiftFirst));
                    wsH = 1f - pr * pr * (3f - 2f * pr);
                }
                // 2026-12-29: 붙잡은 뒤 발끝 보정 가중치가 늘었으면(서 있기 시작 0.25초) 그 몫만큼 붙잡은 방향도 같이 돌린다(위 footProgWs 설명).
                // 줄 때(웅크려 멈춤 · 전투 중 멈춤)는 돌리지 않는다 — 전처럼 디딘 발은 고친 방향 그대로 두고 다음에 디딜 때 클립을 따른다.
                // lockProgW = 붙잡은 뒤 본 가장 큰 가중치(줄었다 다시 늘어도 두 번 돌리지 않게)
                if (f.locked)
                {
                    float pw = FootProgWsNow, dW = pw - f.lockProgW;
                    if (dW > 1e-4f)
                    {
                        float s = f.foot == lFoot ? footProgSL : footProgSR;
                        if (Mathf.Abs(s * dW) > 1e-3f) f.lockRot = Quaternion.AngleAxis(s * dW, Vector3.up) * f.lockRot;
                        f.lockProgW = pw;
                    }
                }
                if (f.w > 0.001f)
                {
                    // 2026-12-08 4차: 발 방향은 수평 회전(요)만 고정하고 앞뒤·옆 기울기(뒤꿈치 들기·발끝 들기)는 클립을 따른다.
                    // 예전에는 디딘 순간의 회전 전체를 붙잡아, 몸이 발 위로 지나가며 정강이가 기울어도 발이 그대로라 발목이 꺾였고
                    // (Foot Up-Down −1.8~−2.2, 걸음마다 붙일 때·뗄 때 0.4~1.0 튐) 몸이 돌면 발 비틀림이 ±1.5~2.9까지 갔다.
                    // 요 차이도 footLockMaxYaw°까지만 — 그 이상 몸이 돌면 발이 앞꿈치를 축으로 같이 돈다(사람이 디딘 발로 돌 때처럼).
                    Vector3 fl = f.foot == lFoot ? lFootFwdLocal : rFootFwdLocal;
                    Vector3 fc = clipRot * fl, fk = f.lockRot * fl; fc.y = 0f; fk.y = 0f;
                    float dy = fc.sqrMagnitude > 1e-4f && fk.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(fc, fk, Vector3.up) : 0f;
                    dy = Mathf.Clamp(dy, -footLockMaxYaw, footLockMaxYaw);
                    footRot = Quaternion.AngleAxis(dy * ws, Vector3.up) * clipRot;
                    // 2026-12-08 5차: 수평으로 붙잡는 점은 발목이 아니라 발끝(앞꿈치) 뼈. 4차는 발목을 붙잡고 발 회전은 클립을 따르게 해,
                    // 뒤꿈치를 들거나(발목 축 앞뒤 회전) 발 비틀림 범위 보정이 발을 돌릴 때마다 발끝이 발목을 중심으로 돌아 끌렸다
                    // ("디딘 발 미끄러짐" 조작 5→129프레임: 웅크려 걷기 F205~212 오른발 Foot Twist 0.84→1.14로 커지는 동안 발끝 1.0~1.4cm/프레임,
                    //  북쪽 걷기 F115~118 왼발 Foot Up-Down −0.29→+0.23 뒤꿈치 들기 동안 2.1~2.6cm/프레임). 사람도 디딘 뒤 후반에는 앞꿈치를 축으로
                    // 뒤꿈치를 든다 → 발끝 고정점에서 지금 발 방향으로 발목 자리를 거꾸로 구한다(발 회전이 바뀌면 발목이 움직이고 발끝은 그대로).
                    Vector3 lp = f.toe != null ? f.lockToe - footRot * f.toeOff : f.lockPos;
                    f.lockPos.x = lp.x; f.lockPos.z = lp.z; // 놓기 판정(클립 발과의 거리)·따라잡기 호에 쓰는 발목 자리도 같이
                    lp.y = clipPos.y; // 높이는 클립(발목 굴림)을 따르고 수평만 고정
                    target = Vector3.Lerp(clipPos, lp, wsH);
                    // 땅 높이는 실제로 발을 놓을 자리에서 다시 잰다(2026-12-04: 경사에서 돌아설 때 놓은 발은 클립 발보다 0.5m 뒤(오르막 쪽)에
                    // 있는데 클립 발 아래(내리막, 20cm 넘게 낮음) 땅으로 맞춰 경사면에 묻힌 채 끌렸다)
                    if (lockAllowed && grounded && (target - clipPos).sqrMagnitude > 0.0004f)
                    {
                        float gT = GroundY(target, ground, out Vector3 nT);
                        if (Mathf.Abs(gT - flatRef) < 0.4f) { offset = gT - flatRef; ground = gT; gNormal = nT; }
                    }
                }
                // 디딘 발은 바닥에 정확히(lift = −sole) — 6차: 붙을 때·뗄 때 plantSettleTime에 걸쳐 SmoothStep으로(5차는 w > 0.5인 프레임에 한 번에)
                // 2026-12-09: 고정이 꺼진 채 몸이 스크립트로 빠르게 떠나면(carry, 공중 암살 이륙) 바로 뺀다. 0.08초에 걸쳐 빼는 동안 몸은 솟는데
                // 발은 바닥 높이로 붙잡혀(−sole이 몸이 오른 만큼 커짐) 다리가 아래로 당겨졌다가 빠지며 펴졌다(F38~52 정강이 6~10°/프레임, 빠지는 속도 최대 2.535초와 일치).
                // 떠나는 순간엔 발이 바닥에 있어 lift ≈ 0이라 바로 빼도 튀지 않는다
                f.plantK = Mathf.MoveTowards(f.plantK, f.locked ? 1f : 0f, dt / Mathf.Max(0.01f, carry && !f.locked ? 0.01f : plantSettleTime));
                if (f.liftFirst && f.stepArc && !f.locked) f.plantK = 0f; // 먼저 들기: 바닥에 눌러 두지 않는다(그동안 발끝이 몸 회전만큼 밀렸다)
                float pk = f.plantK * f.plantK * (3f - 2f * f.plantK);
                float lift = -sole - 0.005f;                        // 바닥 아래면 바닥까지
                // 휘두르는 발은 최소 높이까지(VARCO 걷기는 내딛는 발 뒤꿈치가 바닥을 긁으며 지나간다)
                // 2026-12-07: 들기가 몸속도×1.1에서 시작해 ×1.6에서야 다 들려, 디딤 기준(×0.6)과의 사이에서 발이 바닥 2cm 안으로
                // 초속 1.4~2.8m 쓸려 지나갔다(사람처럼 조작 시험 "디딘 발 미끄러짐" 274프레임) → 디딤 기준에서 들기 시작해 휘두름 기준에서 다 든다
                // 속도는 클립 발과 실제 보이는 발(놓은 뒤 따라잡는 중엔 클립보다 빠름) 중 빠른 쪽. 몸이 거의 서 있으면(0.1~0.3 m/s) 들지 않는다:
                // 멈추며 대기 동작으로 바뀔 때 클립 발이 빨리 움직여 웅크려 멈춘 발이 9cm 떴다(2026-12-07 시험)
                Vector3 dT = target - f.lastTarget; dT.y = 0f;
                float vOut = f.lastTarget != Vector3.zero ? dT.magnitude / dt : 0f;
                // 2026-12-13 제자리 돌기(clipDrivesFeet): 몸이 서 있어 위 몸속도 조건이 들기를 막아, 클립이 옮겨 딛는 발(초속 1.6~2.7m)이
                // 바닥에 붙은 채 쓸렸다(사람처럼 조작 F504~512 오른발끝 높이 0, 3.6m/s) → 돌기 중엔 클립 발 속도만으로 들고 높이는 pivotSwingClearance
                float swingRaw = lockAllowed && !f.locked
                    ? Mathf.InverseLerp(plantV, swingV, Mathf.Max(vClip, vOut)) * (clipDrivesFeet ? 1f : Mathf.InverseLerp(0.1f, 0.3f, vBody)) : 0f;
                // 6차: 들기 세기는 속도에서 바로 나와 출발 프레임(몸속도 0→2.5m/s 한 번에)에 0→1로 뛰어 발이 3cm 한 번에 들렸다 → 0.03초 올림·0.06초 내림
                // 끌기 16차: 끌며 뒷걸음질할 때 놓은 발이 0.03초 만에 들려 발이 8°/프레임 돌았고(F176), 멈출 때 0.06초 만에 내려 정강이가 튀었다(F276)
                // → 끄는 중(느린 뒷걸음 0.94m/s)엔 0.1초 올림·0.12초 내림
                f.swingKs = Mathf.MoveTowards(f.swingKs, swingRaw, dt / (swingRaw > f.swingKs ? (dragging ? 0.1f : 0.03f) : (dragging ? 0.12f : 0.06f)));
                float swingK = f.swingKs;
                if (swingK > 0f) lift = Mathf.Max(lift, ((clipDrivesFeet ? pivotSwingClearance : swingClearance) - sole) * swingK);
                // 바닥에 있는 채로 놓은 발은 짧은 호(최고 7cm)로 들어 옮겨 딛는다(호는 곡선 가중 ws로 — 시작 순간 올라가는 속도 0)
                if (f.stepArc)
                {
                    if (f.locked || f.w <= 0.001f) { f.stepArc = false; f.liftFirst = false; }
                    // 바닥 기준 높이(클립 발이 바닥 아래여도). 먼저 들기는 놓기 진행에 바로 비례(위 wsH), 그 밖엔 섞기 곡선
                    else lift = Mathf.Max(lift, -sole + 0.07f * Mathf.Sin(Mathf.PI * (f.liftFirst ? 1f - f.w : ws)));
                }
                // 놓은 발이 고정 자리에서 클립 발 자리로 따라잡는 동안도 들어서 옮긴다(2026-12-04: 클립 발이 낮게 휘두르는 출발 걸음에서
                // 따라잡는 발이 바닥 1~2cm로 초속 5m 쓸려 지나갔다). 따라잡을 거리 5cm부터 최고 6cm 호.
                else if (lockAllowed && !f.locked && f.w > 0.001f)
                {
                    Vector3 gap = f.lockPos - clipPos; gap.y = 0f;
                    float arc = Mathf.Clamp01((gap.magnitude - 0.05f) / 0.1f) * 0.06f;
                    // 바닥 기준 높이: 출발 걸음에선 클립 발이 바닥보다 5cm 아래라, 클립 기준으로 더하면 바닥 1cm로 쓸려 지나갔다
                    if (arc > 0f) lift = Mathf.Max(lift, -sole + arc * Mathf.Sin(Mathf.PI * Mathf.Clamp01(ws)));
                }
                if (lift < 0f) lift = 0f;              // 내리는 것은 디딘 발만(바로 아래 pk로)
                // 2026-12-09: 고정이 꺼진 채 클립 발이 바닥을 빠르게 뚫으면(공중 암살 착지: 뒤로 뻗는 왼발이 바닥 15cm 아래로) 한 프레임에 들어 올려
                // 허벅지가 한 프레임 12.7° 꺾이고(f145 −4.8° → f146 −17.5°), 이어 골반 나눔이 그것을 골반 12°/프레임으로 옮겼다(착지 F144~145).
                // → 고정이 꺼진 동안엔 들기가 늘어날 때만 releaseLiftSmooth초 SmoothDamp로 따라간다(두세 프레임 몇 cm 묻히는 대신 꺾이지 않음). 줄어들 땐 바로.
                if (!lockAllowed && !f.locked)
                {
                    if (lift > f.liftS) f.liftS = Mathf.SmoothDamp(f.liftS, lift, ref f.liftV, Mathf.Max(0.005f, releaseLiftSmooth), Mathf.Infinity, dt);
                    else { f.liftS = lift; f.liftV = 0f; }
                    lift = f.liftS;
                }
                else { f.liftS = lift; f.liftV = 0f; }
                lift = Mathf.Lerp(lift, -sole, pk);
                // 2026-12-22 끌기 10b: 끄는 중 옮기는 발은 발끝을 「디딘 발끝이 실제로 쉬는 높이」 + DragToeClear 위로 띄워 옮기고,
                // 수평으로 거의 멈춘 뒤에만 내려앉힌다. 8차 기록(끌기193~199): 몸이 멈춘 뒤에도 옮기던 오른발끝은 수평으로 6.3 → 6.5 → 6.5 → 6.3 → 5.6 → 4.5 → 2.9cm
                // 계속 움직였는데, 높이는 놓기 시간(w 0.40 → 0)에 묶여 먼저 내려앉아(3.7 → −4.0cm, 디딘 발끝 −4.0cm) 마지막 4프레임 약 19cm를 바닥에서 쓸었다.
                // 7차 「바닥(GroundY) + 3cm」는 디딘 발끝이 쉬는 높이보다 4cm 위 기준이 아니라 바닥 기준이라 사실상 땅에 붙어 있었다
                // → 쉬는 높이는 디딘 발끝(IK 뒤)에서 재고(dragToeRest), 높이는 w가 아니라 「아직 움직이는가」(남은 수평 거리 1cm 넘음 또는 보이는 발 속도 0.4 m/s 넘음)로 정한다.
                //   발끝 예상(클립 발끝 + 들기)과 실제 발끝의 차(toeErr, 지난 프레임)도 메운다
                if (f.toe != null && f.locked && f.w > 0.99f && f.plantK > 0.99f && f.lastToe != Vector3.zero)
                    dragToeRest = Mathf.Clamp(f.lastToe.y - GroundY(f.lastToe, ground), -0.08f, 0.05f);
                // 13차: 착지 높이 낮추기(내리기만 한다). 보이는 발끝이 엉덩관절보다 뒤에 있을 때, 뒤로 뻗는 속도 v가 일정하게(LandDecel) 줄어 멈출 때까지
                // 월드에서 더 갈 거리 = (v²/2 + 몸속도·v) / LandDecel. 디딘 직후(landHold)에는 디딜 때 높이에서 이어서 내려앉는다(클립 발 높이로 다시 솟지 않게)
                f.landCapW = Mathf.MoveTowards(f.landCapW, dragMove && !f.locked ? 1f : 0f, dt / 0.12f);
                if (dragging && f.toe != null && lockAllowed)
                {
                    float capH = float.MaxValue, capK = 1f;
                    if (f.locked) { if (f.landH >= 0f) { f.landH = Mathf.MoveTowards(f.landH, 0f, dt * 0.5f); capH = f.landH; if (f.plantK >= 1f) f.landH = -1f; } f.landK = 0f; f.hasLandS = false; }
                    else if (dragMove)
                    {
                        float s = Vector3.Dot(f.toe.position + target - clipPos - f.up.position, dragV);
                        if (f.hasLandS)
                        {
                            float v = Mathf.Max(0f, (s - f.landS) / dt);
                            capH = LandMin + LandSlope * Mathf.Max(0f, (v * v * 0.5f + vBody * v) / LandDecel - LandOff);
                            capK = Mathf.Clamp01(s / 0.15f) * Mathf.InverseLerp(0.35f, 0.1f, f.w) * f.landCapW;
                            f.landCap = capH; f.landK = capK;
                        }
                        f.landS = s; f.hasLandS = true;
                    }
                    else
                    {   // 걸음 중에 몸이 멈춤: 낮춰 둔 만큼을 한 프레임에 풀면 발이 솟는다 → 0.12초에 걸쳐 푼다
                        if (f.landCapW > 0f && f.landK > 0f) { capH = f.landCap; capK = f.landK * f.landCapW; }
                        f.hasLandS = false;
                    }
                    if (capH < 1f)
                    {
                        float over = f.toe.position.y + offset + lift - (GroundY(f.toe.position + target - clipPos, ground) + (f.hasRest ? f.restPlant : dragToeRest) + capH);
                        if (over > 0f) lift = Mathf.Max(lift - over * capK, Mathf.Min(lift, -sole)); // 뒤꿈치가 더 낮은 발은 뒤꿈치가 바닥에 닿는 데까지만
                    }
                }
                else f.hasLandS = false;
                if (dragging && f.toe != null && lockAllowed)
                {
                    Vector3 rmD = target - clipPos; rmD.y = 0f;
                    bool movingFoot = !f.locked && (rmD.magnitude > 0.01f || vOut > 0.4f);
                    // 14차: 최소 높이의 기준은 버티는 발(dragToeRest)이 아니라 그 발 자신의 쉬는 높이. 13차 기록 끌기179~183: 왼발은 디딤 끝에 발끝이 -0.1 → +0.8cm로 올라간 채 떠났는데
                    // 최소 높이를 버티던 오른발(-0.3cm)에서 재 2.5cm로 낮게 지나가, 초속 1.55 → 0.55m로 아직 미끄러지는 5프레임이 바닥에 닿은 높이(쉬는 높이 + 2cm)로 들어왔다
                    // → 빠른 동안은 자기 디딤 끝 높이 위로, 느려지면(0.9 → 0.65 m/s) 막 디딜 때 높이로 내려앉는다
                    float restP = f.hasRest ? f.restPlant : dragToeRest;
                    float fastK = movingFoot ? Mathf.InverseLerp(0.65f, 0.9f, Mathf.Max(vOut, f.visVel.magnitude * 0.8f)) : 0f;
                    f.dragBase = f.hasRest ? Mathf.Lerp(restP, Mathf.Min(f.restEnd + DragFastClear, restP + DragFastMax) - DragToeClear, fastK) : dragToeRest;
                    // 11차: 디딜 자리 3cm 안에서 느려지면(0.8 m/s 아래) 그만큼 낮춰 내려앉는다(착지 직전 떠 있다가 쿵 놓이지 않게)
                    f.dragToeH = Mathf.MoveTowards(f.dragToeH, movingFoot ? DragToeClear * Mathf.Clamp01(Mathf.Max(rmD.magnitude / 0.03f, vOut / 0.8f)) : 0f, dt * (movingFoot ? 3f : 1f));
                    if (f.dragToeH > 0f)
                    {
                        float toeNowY = f.toe.position.y + offset + lift + (f.hasToeEst ? f.toeErr : 0f);
                        float needD = GroundY(f.toe.position, ground) + f.dragBase + f.dragToeH - toeNowY;
                        if (needD > 0f) lift += needD;
                    }
                }
                else f.dragToeH = 0f;
                if (dragging && f.stepArc && !f.locked && f.w > 0.001f)
                {   // 진단만(8차): 6차 호 높이 분기 · 7차 발끝 띄우기 분기와 같은 조건이 켜졌는지 센다
                    if (vBody < 0.3f)
                    {
                        DiagArcStop++; DiagToeCond++;
                        if (f.toe != null) { Vector3 rm = target - clipPos; rm.y = 0f; if (GroundY(f.toe.position, ground) + Mathf.Min(swingClearance, rm.magnitude) > f.toe.position.y + offset + lift) DiagToeNeed++; }
                    }
                    else DiagArcMove++;
                }
                // 휘두르는 발은 발끝 아래 바닥 기준으로도 최소 높이를 지킨다(경사로 오르막에서 발끝이 경사면을 긁으며 지나갔다)
                if (f.toe != null && swingK > 0f)
                {
                    Vector3 toeNow = f.toe.position;
                    float toeAfter = toeNow.y + offset + lift;
                    float need = GroundY(toeNow, ground) + (dragging ? DragToeClear : swingClearance) * swingK - toeAfter;
                    if (need > 0f) lift += need;
                }
                if (f.toe != null) { f.toeEst = f.toe.position.y + offset + lift; f.hasToeEst = true; } // 10b: IK 뒤 실제 발끝과 견줄 예상 높이
                target.y += offset + lift;
                // 고정이 꺼진 채 풀리는 발(2026-12-08): 공중 암살은 몸이 초속 12m로 솟구치는데 놓기는 시간(0.12초) 기준이라, 디뎠던 캣워크 쪽으로
                // 끌리는 발 목표가 다리 길이 밖으로 나가 다리가 다 펴졌다가, 다시 닿는 거리에 들어오는 순간 무릎이 프레임마다 15°씩 접혔다
                // (다 펴진 다리 근처 IK는 거리 조금에 무릎이 크게 바뀜). → 목표를 다리 길이의 releaseReach 안으로 당긴다(클립 다리가 더 펴져 있으면 그만큼).
                if (!lockAllowed && f.w > 0.001f)
                {
                    Vector3 hp = f.up.position;
                    float legLen = (f.low.position - hp).magnitude + (f.foot.position - f.low.position).magnitude;
                    // 딱 자르면 목표가 상한에 붙어 있다 떨어지는 순간 무릎 속도가 0 → 12°/프레임으로 뛰었다 → 상한 releaseSoft(m) 앞부터 지수로 눌러 속도를 잇는다
                    float dClip = (clipPos - hp).magnitude;
                    float maxR = Mathf.Max(legLen * releaseReach, dClip + 0.005f);
                    float s0 = Mathf.Max(maxR - releaseSoft, dClip);
                    Vector3 ht = target - hp;
                    float dTg = ht.magnitude, span = maxR - s0;
                    if (dTg > s0 && span > 1e-4f) target = hp + ht / dTg * (s0 + span * (1f - Mathf.Exp(-(dTg - s0) / span)));
                }
                if ((target - clipPos).sqrMagnitude > 1e-8f || f.w > 0.001f)
                {
                    // 무릎 방향은 클립이 굽힌 면 그대로(LegIK: 경첩 굽힘 + 허벅지 최소 회전). 2026-12-08 4차: 극 벡터 방식은 다리가 거의 다 펴지면
                    // 방향이 뒤집히거나(칼 런지 F210 허벅지 비틀림 −0.03→+1.86) 클립 무릎 면과 어긋나 IK를 켜고 끌 때마다 허벅지가 돌았다.
                    // 디딘 발(고정 중)은 무릎을 끝까지 펴서라도 붙잡는다(5차: 4차 legMaxExtend 0.993 상한 때문에 뒤로 뻗은 디딘 다리가 못 닿아 발이 끌려왔다)
                    // 6차: 끝까지 펴는 것은 고정 중일 때만. 5차는 놓는 중(w > 0)에도 0.9995까지 펴, 칼 런지에서 옛 자리로 끌린 다리가 다 펴지며 무릎 면이 뒤집혔다
                    float shortBy = LegIK(f.up, f.low, f.foot, target, 1f, f.locked && f.w > 0.001f && lockAllowed ? legPinExtend : -1f);
                    f.overReach = f.locked ? shortBy : 0f;
                }
                else f.overReach = 0f;
                // 다음 프레임 골반 내림 필요량: 디딘 다리가 편안한 펴짐(legMaxExtend)으로 목표에 닿으려면 골반(엉덩관절)이 얼마나 낮아야 하나
                f.reachNeed = 0f;
                if (lockAllowed && f.locked && f.w > 0.001f)
                {
                    Vector3 pa = f.up.position;
                    float R = ((f.low.position - pa).magnitude + (f.foot.position - f.low.position).magnitude) * legMaxExtend;
                    Vector3 hz = target - pa; float vy = -hz.y + reachDrop; hz.y = 0f; // vy: 골반을 내리기 전 엉덩관절 → 목표 높이 차
                    float h2 = hz.sqrMagnitude;
                    float need = h2 < R * R ? vy - Mathf.Sqrt(R * R - h2) : reachDropMax;
                    f.reachNeed = Mathf.Max(0f, need) * f.w;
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
                    // 뜬 발끝 내리기는 디딘 정도(pk)·뜬 높이(0.5→1.5cm)·발바닥 높이(4→2cm)로 이어지게 섞는다.
                    // 6차: 5차는 "디딤 && 1cm 넘게 뜸 && 발바닥 3cm 아래"가 맞는 프레임에 발을 한 번에 최대 37° 돌려(조작 F58 오른발 17°, F60 28°/프레임) 튀었다.
                    float penEff = pen > 0f ? pen
                        : pen * pk * Mathf.InverseLerp(0.005f, 0.015f, -pen) * Mathf.InverseLerp(0.04f, 0.02f, sole);
                    if (Mathf.Abs(penEff) > 1e-5f)
                    {
                        Vector3 v = toeP - ank;
                        Vector3 flat = Vector3.ProjectOnPlane(v, Vector3.up);
                        if (flat.sqrMagnitude > 1e-4f && v.magnitude > 0.02f)
                        {
                            Vector3 axis = Vector3.Cross(Vector3.up, flat.normalized); // 이 축으로 +회전하면 발끝이 내려감
                            float ang = Mathf.Asin(Mathf.Clamp(penEff / v.magnitude, -0.6f, 0.6f)) * Mathf.Rad2Deg;
                            f.foot.rotation = Quaternion.AngleAxis(-ang, axis) * f.foot.rotation;
                        }
                    }
                    footRot = f.foot.rotation;
                }
                // 발이 클립 발 방향에서 footMaxDeviation°보다 많이 돌지 않게(경사·발끝 맞춤·요 고정이 겹쳐 발목이 꺾이지 않게)
                if (player != null && Quaternion.Angle(clipRot, f.foot.rotation) > footMaxDeviation)
                {
                    f.foot.rotation = Quaternion.RotateTowards(clipRot, f.foot.rotation, footMaxDeviation);
                    footRot = f.foot.rotation;
                }
                f.lastTarget = target;
                f.lastRot = footRot; f.lastProgW = FootProgWsNow;
                // 발끝 붙잡기: 위 회전 보정(경사·발끝 맞춤·방향 상한)이 발목을 축으로 발을 돌려 발끝이 움직였으면 발목을 옮겨 되돌린다
                // (고정 중일 때만 — 놓는 0.2초 동안은 목표 섞기만으로 클립 발 자리로 돌아간다)
                // 7차: 놓는 동안에도 섞기 곡선(ws)만큼 붙잡는다. 6차까지는 놓는 첫 프레임에 붙잡기가 0이 되어, 발 회전 보정(경사·발끝 맞춤·
                // 회전 필터)으로 어긋나 있던 만큼 발끝이 한 프레임에 옮겨졌다(시험 디딘 발 미끄러짐 3.0·5.3cm/프레임 — 경사로 F295, 조작 F288)
                // (공격·구르기로 놓을 때는 6차처럼 붙잡지 않는다 — 칼 런지에서 다리를 옛 자리로 끌지 않게)
                // 8차: 7차는 놓는 0.2초 내내 ws만큼 붙잡아, 따라잡으러 가는 발이 옛 발끝 자리로 계속 당겨져 다리가 뒤로 늘어나고 들기 호가 사라져
                // 발이 바닥에 붙은 채 40~60cm 끌렸다(경사로 진단: [내리막 걷기] F295~299 오른발 3.3→15.5cm/프레임·높이 −2.6~0.3cm·갭 6→57cm,
                // [멈춤] F629~631 22.7cm/프레임, 거리로 놓은 F637~643도 같음 — 놓은 이유는 휘두름·방향·거리로 평소 것). 붙잡기는 놓은 첫 0.04초에만
                // 이어 빼서(6차의 "놓는 첫 프레임에 회전 보정 차이만큼 발끝이 한 번에 옮겨짐"을 2프레임에 나눔) 그 뒤에는 따라잡기 호를 막지 않게 한다.
                float pinFade = dragging ? releasePinFadeDrag : releasePinFade;
                float relFade = Mathf.Clamp01((f.w - (1f - pinFade)) / Mathf.Max(0.01f, pinFade));
                f.pinW = lockAllowed && f.toe != null && f.w > 0.001f ? (f.locked ? f.w : player.MotionLocked ? 0f : ws * relFade * relFade * (3f - 2f * relFade)) : 0f;
                // 2026-12-11: 들려서 놓는 발(발끝 떼기)의 첫 프레임에 붙잡기가 절반으로 줄며, 아직 바닥 2cm 안인 발끝이 발 회전 보정만큼 1.1~1.6cm
                // 밀렸다(웅크려 직진 걸음마다 1프레임). 놓은 직후(놓기 진행 30% 안)만, 발끝이 바닥 1.5~3cm 안이면 붙잡아 둔다.
                // (놓는 내내 붙잡으면 8차처럼 따라잡는 발이 끌린다 → 시간·높이 둘 다로 제한)
                if (lockAllowed && f.toe != null && !f.locked && f.w > 0.7f && !player.MotionLocked && !dragging && !f.liftFirst)
                {
                    float th = f.toe.position.y - GroundY(f.toe.position, ground);
                    float hold = Mathf.InverseLerp(0.03f, 0.015f, th) * Mathf.InverseLerp(0.7f, 0.85f, f.w);
                    f.pinW = Mathf.Max(f.pinW, hold);
                }
                if (lockAllowed && f.toe != null && f.liftFirst && f.stepArc && !f.locked)
                {
                    // 먼저 드는 동안은 발끝을 붙잡고, 옮기기 시작하면 0.2(놓기 진행 비율)에 걸쳐 뺀다
                    float pf = Mathf.Clamp01((1f - f.w - stepLiftFirst) / 0.2f);
                    f.pinW = 1f - pf * pf * (3f - 2f * pf);
                }
                PinToe(f);
            }
        }

        [Tooltip("기절체 끌기: 디딘 다리의 무릎 안쪽 각이 이만큼(°) 넘게 펴지면 놓는다(지난 프레임 최종 자세 기준)")]
        public float dragReleaseKnee = 145f;
        /// <summary>끌며 디딘 발을 놓는 무릎 각. 2026-12-22 4차: 상체를 세우고 덜 앉게 바꾸니 디딜 때부터 무릎이 145°를 넘어 디딘 발이 디디자마자 풀려 바닥을 쓸었다
        /// (끌기 시험 발끝 98cm / 몸 이동 268cm) → 디딘 순간 각보다 10° 더 펴질 때, 펴짐 상한(166°) 앞 164°에서는 반드시 놓는다</summary>
        float DragReleaseKnee(FootLock f) => Mathf.Min(164f, Mathf.Max(dragReleaseKnee, f.lockKnee + 10f));

        /// <summary>
        /// 디딘 발의 발끝을 고정점(수평)에 붙잡는다: 발 회전은 그대로 두고 발목 자리만 옮겨 다리 IK(2026-12-08 5차).
        /// FeetPass 끝, 그리고 그 뒤 발·허벅지 범위 보정이 발을 돌린 다음(RepinFeet)에 부른다.
        /// </summary>
        void PinToe(FootLock f)
        {
            if (f == null || f.toe == null || f.pinW <= 0.001f) return;
            Vector3 d = f.lockToe - f.toe.position; d.y = 0f;
            d *= f.pinW;
            if (d.sqrMagnitude < 1e-8f) return;
            // 8차: 수평으로만 옮기면 경사에서 고정 자리(오르막 쪽)의 바닥이 더 높아 발끝이 바닥 속에 들어갔다
            // (경사로 진단 [경사에서 웅크림]: 바닥 올림 뒤 0.5cm였던 왼발 끝이 붙잡은 뒤 5~6.7cm 묻힘, 시험 발 바닥 뚫음 33~36프레임).
            // 옮긴 자리에서 발끝·뒤꿈치가 바닥보다 낮으면 그만큼만 올린다(내리지는 않음 — 바닥 올림과 같은 판정 BuriedDepth).
            if (ankleH >= 0f)
            {
                float fb = mover.position.y, gRoot = GroundY(mover.position, fb);
                Vector3 footUp = f.foot.rotation * (f.foot == lFoot ? lFootUpLocal : rFootUpLocal);
                float up = Mathf.Max(BuriedDepth(f.toe.position + d, gRoot, fb), BuriedDepth(f.foot.position + d - footUp * ankleH, gRoot, fb)) - 0.005f;
                if (up > 0f) d.y = Mathf.Min(up, 0.3f);
            }
            Quaternion r = f.foot.rotation;
            float shortBy = LegIK(f.up, f.low, f.foot, f.foot.position + d, 1f, f.locked ? legPinExtend : -1f); // 놓는 중엔 끝까지 펴지 않음(6차 칼 런지)
            if (f.locked) f.overReach = Mathf.Max(f.overReach, shortBy);
            f.foot.rotation = r;
            // 2026-12-16 발끝 떼기 전 뒤꿈치 들기: 원 그리며 걷기 F881에 몸이 앞으로 나가 뒤에 디딘 다리가 끝까지 펴지자(골반 0.965m)
            // 다리가 붙잡은 발끝에 못 미쳐 발끝이 몸 쪽으로 1.2cm 끌려왔다(시험 "디딘 발 미끄러짐" 0.61, 다음 프레임에야 골반 내림이 따라옴).
            // 사람은 이때 발끝을 축으로 뒤꿈치를 들어 다리 길이를 보탠다 → 모자란 만큼 발을 발끝 축으로 세워(최대 heelRaiseMaxDeg°) 다시 붙인다.
            if (f.locked && shortBy > 0.0005f) RaiseHeelToReach(f, f.lockToe);
            if (f == rLock) { dbgRShort = shortBy; dbgRToePin = f.toe.position; dbgRLockToe = f.lockToe; }
        }
        internal float dbgRShort; internal Vector3 dbgRToePin, dbgRLockToe, dbgRToeFinish, dbgRToeAnat;

        [Tooltip("디딘 다리가 고정된 발끝에 못 미칠 때 발끝 축으로 뒤꿈치를 드는 최대 각(도, 2026-12-16)")]
        public float heelRaiseMaxDeg = 35f;
        void RaiseHeelToReach(FootLock f, Vector3 lockToe)
        {
            if (f.toe == null) return;
            Vector3 toeNow = f.toe.position;
            Vector3 toeT = new Vector3(lockToe.x, toeNow.y, lockToe.z);
            Vector3 a = f.foot.position - toeNow;                      // 발끝 → 발목
            Vector3 lat = Vector3.Cross(Vector3.up, new Vector3(a.x, 0f, a.z));
            if (lat.sqrMagnitude < 1e-6f) return;
            lat.Normalize();
            float lab = (f.low.position - f.up.position).magnitude, lbc = (f.foot.position - f.low.position).magnitude;
            float reach = (lab + lbc) * legPinExtend - 0.001f;
            Vector3 hip = f.up.position;
            // 뒤꿈치가 올라가는 쪽 회전 부호
            float sgn = (Quaternion.AngleAxis(5f, lat) * a).y > a.y ? 1f : -1f;
            float lo = 0f, hi = heelRaiseMaxDeg;
            if ((toeT + Quaternion.AngleAxis(sgn * hi, lat) * a - hip).magnitude > reach) lo = hi; // 최대로 세워도 못 닿으면 최대로
            else for (int i = 0; i < 12; i++) { float m = (lo + hi) * 0.5f; if ((toeT + Quaternion.AngleAxis(sgn * m, lat) * a - hip).magnitude > reach) lo = m; else hi = m; }
            float ang = Mathf.Min(heelRaiseMaxDeg, lo == heelRaiseMaxDeg ? lo : hi);
            if (ang < 0.05f) return;
            Quaternion q = Quaternion.AngleAxis(sgn * ang, lat);
            Quaternion r = q * f.foot.rotation;
            LegIK(f.up, f.low, f.foot, toeT + q * a, 1f, legPinExtend);
            f.foot.rotation = r;
        }

        // ---------------- 발 고정 붙임·뗌 다듬기(2026-12-08 6차) ----------------
        [Header("발 고정 붙임·뗌 다듬기(2026-12-08 6차)")]
        [Tooltip("붙는 순간 이어받은 발 속도를 0으로 줄이는 시간(초, 지수 감쇠)")]
        public float lockSettleTime = 0.03f;
        [Tooltip("붙는 순간 이어받는 발 속도 상한(m/s, 7차). 시험의 디딘 발 미끄러짐 기준(0.5 m/s) 아래")]
        public float lockSettleSpeedCap = 0.35f;
        [Tooltip("붙는 순간 이어받은 속도로 고정점을 밀어 주는 총거리 상한(m, 7차)")]
        public float lockSettleMaxDist = 0.008f;
        [Tooltip("바닥에 디딘 채 놓은 발: 놓기 진행 중 이 비율까지는 들기만 하고 옮기지 않는다(2026-12-11 원 돌기)")]
        public float stepLiftFirst = 0.15f;
        [Tooltip("디딘 발을 바닥 높이에 붙이고 떼는 시간(초)")]
        public float plantSettleTime = 0.08f;
        [Tooltip("공격·구르기(MotionLocked) 때 발 고정을 놓는 시간(초)")]
        public float lockReleaseMotion = 0.12f;
        [Tooltip("암살 클립 재생(clipTakedown)이 시작될 때 발 고정을 놓는 시간(초)")]
        public float lockReleaseClip = 0.5f;
        [Tooltip("고정이 꺼진 채 몸이 이보다 빠르게(m/s) 옮겨지면 풀리는 발 고정점도 같이 옮긴다(2026-12-09)")]
        public float releaseCarrySpeed = 3f;
        [Tooltip("고정이 꺼진 채 풀리는 발의 목표를 다리 길이의 이 비율 안으로 당긴다(2026-12-08, 공중 암살 이륙)")]
        public float releaseReach = 0.95f;
        [Tooltip("그 상한 몇 m 앞부터 부드럽게 눌러 줄지")]
        public float releaseSoft = 0.08f;
        [Tooltip("놓는 발의 발끝 붙잡기를 빼는 구간(놓기 가중 w 기준 비율, 0.2 = 놓기 0.2초 중 첫 0.04초, 8차)")]
        public float releasePinFade = 0.2f;
        [Tooltip("기절체 끌기 중 놓을 때 발끝 붙잡기를 빼는 구간(놓기 가중 w 기준, 끌기 12차: 0.2면 2프레임에 빠져 발이 튐)")]
        public float releasePinFadeDrag = 0.4f;
        [Tooltip("발 회전 보정(경사·발끝 맞춤·방향 상한·수평 고정·발 범위)의 각가속도 상한(도/초²)과 각속도 상한(도/초)")]
        public float footRotAccel = 15000f, footRotMaxSpeed = 1000f;

        // 발 회전 보정 필터: FeetPass·발 범위 보정이 만든 "클립 발 회전 대비 보정"(월드)을 각가속도 상한으로 따라간다.
        // 근거: 조작 F53 출발 첫 프레임에 몸이 초당 560°로 돌기 시작하는데 디딘 두 발의 수평 방향을 붙잡아(최대 footLockMaxYaw 20°)
        // 두 발 로컬 회전이 한 프레임에 0→560°/s(11.2°/프레임), 2프레임 뒤 20°에 닿자 다시 몸을 따라 돌아 465→141°/s(F55).
        // 경사 맞춤·발끝 맞춤·방향 상한(35°)도 조건이 바뀌는 프레임에 발을 한 번에 돌렸다(F58 17.3°, F60 27.7°).
        // 목표 회전은 그대로 두고, 그리로 가는 각속도가 한 프레임에 footRotAccel×dt(0.02초에 300°/s = 6°/프레임) 넘게 바뀌지 않게 한다.
        // 발끝 자리는 뒤의 PinToe가 다시 붙잡으므로(발목이 옮겨짐) 디딘 발이 미끄러지지 않는다.
        void FilterFootRot(FootLock f, float dt)
        {
            Quaternion want = f.foot.rotation * Quaternion.Inverse(f.clipRot);
            if (!f.hasCorr) { f.corr = want; f.corrVel = Vector3.zero; f.hasCorr = true; return; }
            Quaternion e = want * Quaternion.Inverse(f.corr);
            e.ToAngleAxis(out float ang, out Vector3 ax);
            if (ang > 180f) ang -= 360f;
            Vector3 err = float.IsNaN(ax.x) || float.IsInfinity(ax.x) || ax.sqrMagnitude < 1e-8f ? Vector3.zero : ax.normalized * ang;
            float em = err.magnitude;
            // 남은 각에서 멈출 수 있는 속도(√(2·a·각))와 한 프레임에 닿는 속도 중 작은 쪽으로 — 넘치지 않고 서게
            Vector3 vWant = em > 1e-3f ? err / em * Mathf.Min(Mathf.Min(em / dt, Mathf.Sqrt(2f * footRotAccel * em)), footRotMaxSpeed) : Vector3.zero;
            f.corrVel += Vector3.ClampMagnitude(vWant - f.corrVel, footRotAccel * dt);
            float sp = f.corrVel.magnitude;
            if (sp > 1e-3f) f.corr = Quaternion.AngleAxis(sp * dt, f.corrVel / sp) * f.corr;
            f.foot.rotation = f.corr * f.clipRot;
        }

        /// <summary>
        /// 발끝·뒤꿈치가 그 아래 바닥보다 0.5cm 넘게 낮으면 발 회전은 그대로 두고 발목을 들어 올린다(다리 IK).
        /// 근거: 경사로 F185~187 "경사에서 웅크림" 발 바닥 뚫음 6~7cm — 웅크림으로 발목이 크게 젖혀진 채 오르막 경사 맞춤이 더해져
        /// 발 범위 보정(Foot Up-Down 한계)·방향 상한(35°)이 발끝을 다시 경사면 속으로 돌려 놓았다(FeetPass의 발끝 맞춤 뒤에 일어남).
        /// 2026-12-08 7차: 6차는 "8cm 넘게 묻히면 바닥 광선이 벽·상자 윗면을 잡은 것"으로 보고 건드리지 않았는데, 6차 경사로 F188~224(37프레임)
        /// 왼발이 웅크리기 전 디딘 자리(내리막 쪽 뒤)에 붙잡힌 채(5차는 F188~198에 옮겨 디딤, 6차 기록엔 그 걸음이 없음 — 왼 허벅지 Front-Back 5차 −0.88 / 6차 −0.09)
        /// 뒤꿈치 추정점(발목 − 발목 높이)이 8cm를 넘게 묻혀 통째로 건너뛰었다(시험은 발목·발끝 뼈 −6~−8cm).
        /// → 깊이 상한을 없애고, 대신 바닥 광선이 잡은 점이 몸 중심 바닥보다 "경사로 설명 안 될 만큼" 높으면(상자 윗면·벽) 그 점만 뺀다.
        ///   뒤꿈치는 발 기울기를 따라 잰다(발 위 방향으로 발목 높이만큼 아래). 올리는 양은 liftOutSpeed(m/s)로 따라가 한 프레임에 튀지 않게.
        ///   디딘 발이 4cm 넘게 묻혀 0.06초 넘게 이어지면 그 자리는 디딜 수 없는 자리로 보고 놓아 옮겨 딛게 한다(FeetPass, buriedT).
        /// </summary>
        void LiftOutOfGround(FootLock f, float dt)
        {
            if (f == null || f.foot == null || ankleH < 0f) return;
            float fb = mover.position.y;
            float gRoot = GroundY(mover.position, fb);
            Vector3 ank = f.foot.position;
            Vector3 footUp = f.foot.rotation * (f.foot == lFoot ? lFootUpLocal : rFootUpLocal);
            float p = BuriedDepth(ank - footUp * ankleH, gRoot, fb);
            if (f.toe != null) p = Mathf.Max(p, BuriedDepth(f.toe.position, gRoot, fb));
            // 8차: 디딘 발(고정 중)이 뒤 단계(회전 필터·발 범위 보정)에서 바닥 위로 떠 있으면 내린다(p < 0 = 가장 낮은 발끝·뒤꿈치가 뜬 높이).
            // 경사로 진단 [경사에서 일어남] F264~271: 두 발 모두 고정·w 1인데 발끝 2.7~5.2cm 떠 있음(시험 "서 있는데 발이 뜸" 19프레임).
            // 뒤꿈치를 든 디딤 후반은 발끝이 바닥에 있어 가장 낮은 곳이 0 → 내리지 않는다. 묻힘 쪽(0.5cm 여유)과 0에서 이어진다.
            float pkS = f.plantK * f.plantK * (3f - 2f * f.plantK);
            // 14차: 멈춰 선 몸(0.3→0.05 m/s)에서 고정이 아직 안 붙은 발도 휘두르지 않으면 내린다(조작 [웅크려 멈춤] 한 발 3cm 뜸 1프레임)
            float stillK = 0f;
            if (!f.locked && player != null && feetPlanted && playerCC != null && playerCC.isGrounded) stillK = (1f - Mathf.Clamp01(f.swingKs)) * Mathf.InverseLerp(0.3f, 0.05f, player.PlanarVelocity.magnitude) * Mathf.Clamp01(1f - f.w);
            float minP = f.locked ? -plantDownMax * pkS : -plantDownMax * stillK;
            float rawP = p;
            p = Mathf.Clamp(p > 0.005f ? p - 0.005f : (p > 0f ? 0f : p), minP, 0.3f);
            // 13차: 휘두르는 발(놓고 따라잡는 발 포함)은 실제 발 아래 바닥 기준으로 최소 높이(swingClearance × 휘두름 세기)를 지킨다.
            // FeetPass의 들기는 클립 발 아래 바닥 기준이라, 따라잡는 자리(경사 오르막 쪽)에서는 1cm까지 낮아져 발끝이 바닥 2cm 안으로
            // 한 프레임 4~6cm 지나갔다(경사로 [내리막 걷기] 출발 6.1cm·조작 [웅크려 오른쪽] 4.1cm — 시험 디딘 발 미끄러짐 최악)
            if (!f.locked && f.swingKs > 0.001f) p = Mathf.Max(p, Mathf.Min(0.1f, rawP + (dragging ? DragToeClear : swingClearance) * f.swingKs));
            // 2026-12-22 끌기 11차: 끄는 중 옮겨 딛는 발(dragToeH > 0)은 IK 뒤 실제 발끝이 「디딘 발끝이 쉬는 높이 + dragToeH」 아래로 내려가지 않게 같은 프레임에 올린다.
            // 10b는 IK 앞 목표만 올려(발끝 예상 + 지난 프레임 차) 실제 발끝이 쉬는 높이 +1.5~2.5cm에 그쳤고, 몸이 멈추면 위 stillK가 놓는 중인 발을 바닥 쪽으로 끌어내렸다(끌기193~199)
            if (dragging && !f.locked && f.dragToeH > 0.0005f && f.toe != null)
                p = Mathf.Max(p, Mathf.Min(0.15f, BuriedDepth(f.toe.position, gRoot, fb) + f.dragBase + f.dragToeH));
            // 디딘 발이 깊이 묻힌 시간(다음 프레임 FeetPass가 놓을지 판단)
            f.buriedT = f.locked && p > 0.04f ? f.buriedT + dt : 0f;
            // 올리기는 빠르게(초속 liftOutSpeed), 내리기는 같은 속도로(바닥이 갑자기 빠졌을 때 한 프레임에 떨어지지 않게)
            f.liftOut = Mathf.MoveTowards(f.liftOut, p, liftOutSpeed * dt);
            if (Mathf.Abs(f.liftOut) <= 0.0005f) return;
            Quaternion r = f.foot.rotation;
            LegIK(f.up, f.low, f.foot, ank + Vector3.up * f.liftOut, 1f, f.locked ? legPinExtend : -1f);
            f.foot.rotation = r;
        }

        [Tooltip("바닥 뚫은 발을 올리는 최대 속도(m/s, 2026-12-08 7차)")]
        public float liftOutSpeed = 1.5f;
        [Tooltip("고정이 꺼진 동안(뛰어넘기·암살 클립) 발 아래 바닥 높이를 따라가는 최대 속도(m/s) — 난간·상자 위를 지날 때 발이 한 프레임에 튀지 않게(2026-12-08)")]
        public float groundFollowSpeed = 1.5f;
        [Tooltip("고정이 꺼진 동안 바닥 뚫은 발을 들어 올리는 SmoothDamp 시간(초, 2026-12-09 공중 암살 착지)")]
        public float releaseLiftSmooth = 0.04f;
        [Tooltip("디딘 발이 떠 있을 때 내리는 최대 높이(m, 8차)")]
        public float plantDownMax = 0.08f;

        /// <summary>점 pt가 그 아래 바닥보다 얼마나 낮은가(m, +면 묻힘). 바닥 광선이 상자 윗면·벽을 잡았으면(몸 중심 바닥보다 경사로 45°로도 설명 안 되게 높음) 0</summary>
        float BuriedDepth(Vector3 pt, float gRoot, float fb)
        {
            float g = GroundY(pt, fb);
            Vector3 h = pt - mover.position; h.y = 0f;
            if (g - gRoot > 0.06f + h.magnitude) return 0f;
            return g - pt.y;
        }

        /// <summary>마무리 보정이 끝난 뒤 발 회전 보정을 걸러 내고, 바닥 위로 올리고, 디딘 발을 다시 붙잡고, 다음 프레임 고정에 쓸 "보인 발끝"·속도를 기록</summary>
        void RepinFeet(float dt)
        {
            if (lLock != null) FilterFootRot(lLock, dt);
            if (rLock != null) FilterFootRot(rLock, dt);
            // 7차: 회전 필터가 따라가는 동안 발이 범위 밖에 남았다(6차 경사로 F183 Left Foot Up-Down −1.35, 범위 넘음 4프레임) → 필터 뒤에 발 범위(부드러운 한계)를 한 번 더
            ClampMuscles(footLimits);
            foreach (var f in new[] { lLock, rLock })
            {
                if (f == null) continue;
                LiftOutOfGround(f, dt);
                PinToe(f);
                if (f.toe != null)
                {
                    Vector3 t = f.toe.position;
                    if (f.hasToeEst) f.toeErr = Mathf.Clamp(t.y - f.toeEst, -0.1f, 0.1f); // 10b: 예상 발끝 높이 ↔ 실제
                    if (f.lastToe != Vector3.zero) { Vector3 v = (t - f.lastToe) / dt; v.y = 0f; f.visVel = v; }
                    // 14차: 디딘 발끝이 쉬는 높이(발마다) — 수평·높이 모두 1mm 안으로 3프레임 머문 곳. 디딘 뒤 처음 잰 값은 restPlant, 마지막 값은 restEnd
                    if (!dragging) { f.restN = 0; f.hasRest = false; }
                    else
                    {
                        Vector3 mvR = t - f.lastToe;
                        bool rest = f.locked && f.lastToe != Vector3.zero && Mathf.Abs(mvR.y) < 0.001f && mvR.x * mvR.x + mvR.z * mvR.z < 1e-6f;
                        if (!rest) f.restN = 0;
                        else if (++f.restN >= 3)
                        {
                            float h = Mathf.Clamp(t.y - GroundY(t, mover.position.y), -0.08f, 0.05f);
                            if (f.restNew || !f.hasRest) { f.restPlant = h; f.restNew = false; }
                            f.restEnd = h; f.hasRest = true;
                        }
                        if (!f.locked) f.restNew = true;
                    }
                    f.lastToe = t;
                }
                f.lastRot = f.foot.rotation; f.lastProgW = FootProgWsNow;
                f.prevKnee = f.lastKnee;
                f.lastKnee = Vector3.Angle(f.up.position - f.low.position, f.foot.position - f.low.position);
            }
        }

        // ---------------- 뛰어넘기 클립 보정(2026-12-08 동작 검수 3차, 플레이어) ----------------
        // 클립 덤프(Vault.csv, 모델 기준) 실측: Mixamo "Vault Over Box"는 0.6초에 오른발로 상자를 딛고 왼손을 짚은 채(손 높이 거의 일정)
        // 몸을 왼쪽으로 돌리며 넘는 회전 뛰어넘기다(골반 방향 0.6초 약 10° → 1.0초 약 90° → 1.5초 약 160°).
        // 그 사이 골반→머리 선이 수직에서 1.0초 약 55°, 1.2초 약 70°(옆 카메라에선 머리부터 수평 다이빙), 착지 1.5초에도 약 57°
        // (몸 기준 앞으로 접힘 = 허리 직각) 기운다 → 상체 기울기를 공중 vaultMaxTilt°, 착지 vaultLandMaxTilt° 안으로 척추·가슴·윗가슴에
        // 나눠 세우고(골반·다리는 클립 그대로라 상자 접촉 보정과 안 부딪힘), 짚은 왼손은 장애물 윗면에 붙인다.
        [Header("뛰어넘기 클립 보정(2026-12-08)")]
        [Tooltip("공중에서 상체(골반→머리)가 수직에서 기울 수 있는 최대 각(도)")]
        public float vaultMaxTilt = 40f;
        [Tooltip("착지(클립 1.25→1.45초에 걸쳐 바뀜) 상체 최대 기울기(도)")]
        public float vaultLandMaxTilt = 18f;
        [Tooltip("왼손 짚기: 손목 뼈가 장애물 윗면에서 떠 있는 높이(m, ParkourController 접촉 보정의 손 여유와 같게)")]
        public float vaultHandClear = 0.03f;
        /// <summary>뛰어넘기 클립 보정 세기(0~1)와 클립 시각(초), 장애물 상자 — ParkourController.VaultClip이 매 프레임 넣음</summary>
        [System.NonSerialized] public float vaultClipWeight;
        [System.NonSerialized] public float vaultClipTime;
        [System.NonSerialized] public bool vaultHasBox;
        /// <summary>난간 넘어 내려가기(ParkourController): 이 클립 시각(최고점)부터 0.18초에 걸쳐 왼손 짚기를 뺀다. 음수면 평소 뛰어넘기</summary>
        [System.NonSerialized] public float vaultDropFrom = -1f;
        [System.NonSerialized] public Bounds vaultBox;
        // 클립에서 왼손이 상자 위에 머무는 구간(초): 0.6~1.2초(손 높이 변화 6cm 안), 1.2~1.32초에 뗌
        const float VaultPlantIn = 0.6f, VaultPlantOut = 1.2f, VaultPlantRelease = 0.12f;
        float vaultFixW;
        Vector3 vaultPlant; bool vaultPlantSet;
        Transform upperChest;

        void ApplyVaultFix(float dt)
        {
            vaultFixW = Mathf.MoveTowards(vaultFixW, vaultClipWeight, dt / 0.15f);
            float ct = vaultClipTime;
            if (vaultFixW <= 0.001f || ct < VaultPlantIn - 0.05f) vaultPlantSet = false; // 다음 뛰어넘기에서 새로 짚는다
            if (vaultFixW <= 0.001f) { vaultYawInit = false; return; }

            UnspinVault(ct, vaultFixW);
            float maxTilt = Mathf.Lerp(vaultMaxTilt, vaultLandMaxTilt, Mathf.InverseLerp(1.25f, 1.45f, ct));
            ClampTorsoTilt(vaultFixW, maxTilt);
            ClampHeadTilt(maxHeadTilt); // 세운 상체 위에서 머리가 뒤로 꺾여 보이지 않게
        }

        // 뛰어넘기 몸 회전(2026-12-08 4차): 클립은 왼쪽으로 돌며 넘어(골반 방향 0.6초 10° → 1.0초 90° → 착지 1.5초 160°) 착지 때 거의 뒤를 보고,
        // 클립이 끝나 이동 동작으로 넘어가는 0.15초에 몸이 160° 되돌아 돌았다. AAA 옆 넘기(speed vault)처럼 상자 위에서는 옆을 본 채(최대 vaultMaxYaw°)
        // 넘고, 손을 뗀 뒤(vaultUnspinStart초)부터 착지(vaultUnspinEnd초)까지 골반을 수직축으로 점점 되돌려 착지 때 앞을 보게 한다.
        // 골반째 돌리므로 다리·상체 모양은 클립 그대로이고, 발이 상자에 걸치면 ParkourController.contactLift가 실제 발 뼈를 보고 몸을 올린다.
        [Tooltip("뛰어넘기: 상자 위에서 허용하는 몸 회전(도) / 되돌리기 시작·끝(클립 초)")]
        public float vaultMaxYaw = 75f, vaultUnspinStart = 1.15f, vaultUnspinEnd = 1.52f;
        float vaultYaw, vaultYawRaw; bool vaultYawInit;

        void UnspinVault(float ct, float w)
        {
            if (!hasHipsRef || hips == null) return;
            Vector3 f = hips.rotation * hipsFwdLocal, r = hips.rotation * hipsRightLocal;
            f.y = 0f; r.y = 0f;
            // 몸이 앞으로 크게 숙으면 골반 앞 방향이 아래를 향해 수평 성분이 작아진다 → 골반 오른쪽 축(으로 구한 앞)과 길이 비중으로 합친다
            Vector3 est = f + Vector3.Cross(r, Vector3.up);
            if (est.sqrMagnitude < 1e-4f) return;
            // 2026-12-08 파쿠르: 클립이 왼쪽으로 돌다 −180°를 넘는 순간 SignedAngle이 +180°로 뒤집혀, 되돌리는 보정이 반대쪽으로 한 번에 바뀌었다
            // (모든 뛰어넘기 착지 직전 골반 70°/프레임·발 158cm/프레임²) → 넘침 판정은 지난 프레임에서 이어지게 풀어 잰 각도로
            float rawYaw = Vector3.SignedAngle(mover.forward, est, Vector3.up); // 오른쪽이 +
            if (!vaultYawInit) { vaultYaw = rawYaw; vaultYawInit = true; }
            else vaultYaw += Mathf.DeltaAngle(vaultYawRaw, rawYaw);
            vaultYawRaw = rawYaw;
            float yaw = vaultYaw;
            float allow = Mathf.Lerp(vaultMaxYaw, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(vaultUnspinStart, vaultUnspinEnd, ct)));
            // 돌리는 양은 −180~180°로 접는다: 클립이 끝나 이동 자세로 넘어가면 풀린 각도가 −360°까지 쌓이는데, 그대로 두면 보정 가중치가 줄 때 360°×w만큼 한 바퀴 돌았다
            float d = Mathf.DeltaAngle(0f, Mathf.Clamp(yaw, -allow, allow) - yaw) * w;
            if (Mathf.Abs(d) > 0.01f) hips.rotation = Quaternion.AngleAxis(d, Vector3.up) * hips.rotation;
        }

        /// <summary>뛰어넘기 왼손 짚기(근육 범위 보정 뒤에 둬서 어깨 보정이 손을 상자에서 떼지 않게)</summary>
        void VaultHandPlant()
        {
            if (vaultFixW <= 0.001f) return;
            float ct = vaultClipTime;
            // 왼손 짚기: 짚는 순간의 손 수평 위치(상자 안으로)를 윗면 높이에 고정하고, 팔이 닿는 동안만 IK
            float plantK = vaultHasBox ? Mathf.Clamp01(Mathf.Min((ct - VaultPlantIn) / 0.08f, (VaultPlantOut + VaultPlantRelease - ct) / VaultPlantRelease)) : 0f;
            if (plantK <= 0f || lUpperArm == null || lLowerArm == null || lHand == null) return;
            if (!vaultPlantSet)
            {
                Vector3 p = lHand.position;
                p.x = Mathf.Clamp(p.x, vaultBox.min.x + 0.05f, vaultBox.max.x - 0.05f);
                p.z = Mathf.Clamp(p.z, vaultBox.min.z + 0.05f, vaultBox.max.z - 0.05f);
                p.y = vaultBox.max.y + vaultHandClear;
                vaultPlant = p; vaultPlantSet = true;
            }
            float reach = (lLowerArm.position - lUpperArm.position).magnitude + (lHand.position - lLowerArm.position).magnitude;
            float dist = (vaultPlant - lUpperArm.position).magnitude;
            // 몸이 멀어져 팔이 다 펴지면(어깨→짚은 자리 > 팔 길이) 손을 뗀다 — 억지로 붙이면 어깨가 빠져 보인다
            // 난간 넘어 내려가기: 몸이 떨어지며 빠르게 멀어져 팔 길이 판정이 1~2프레임에 0이 되면 팔이 84°/프레임 튀었다 → 시간으로 서서히 뗀다
            float k = vaultDropFrom >= 0f
                ? plantK * vaultFixW * Mathf.Clamp01((vaultDropFrom + 0.18f - ct) / 0.18f)
                : plantK * vaultFixW * Mathf.InverseLerp(1.02f, 0.92f, dist / Mathf.Max(0.1f, reach));
            if (k <= 0.001f) return;
            Vector3 mid = (lUpperArm.position + lHand.position) * 0.5f;
            Vector3 bend = lLowerArm.position - mid;
            Vector3 pole = lLowerArm.position + (bend.sqrMagnitude > 1e-6f ? bend.normalized : -mover.right) * 0.3f; // 팔꿈치는 클립이 굽힌 쪽으로
            TwoBoneIKBlend(lUpperArm, lLowerArm, lHand, vaultPlant, pole, k);
        }

        /// <summary>골반→머리 선이 수직에서 maxDeg를 넘게 기울면 넘는 만큼 세운다(방향 무관). 척추·가슴·윗가슴에 나눠 돌림</summary>
        void ClampTorsoTilt(float w, float maxDeg)
        {
            if (hips == null || head == null || spine == null) return;
            Vector3 v = head.position - hips.position;
            if (v.sqrMagnitude < 1e-6f) return;
            float ang = Vector3.Angle(v, Vector3.up);
            if (ang <= maxDeg) return;
            Vector3 d = Vector3.RotateTowards(v.normalized, Vector3.up, (ang - maxDeg) * Mathf.Deg2Rad, 0f);
            SpreadOverTorso(Quaternion.FromToRotation(v.normalized, d), w);
        }

        /// <summary>월드 회전 q를 척추·가슴·윗가슴에 같은 몫으로 나눠 준다(자식이 부모 회전을 이어받아 합이 q가 된다)</summary>
        void SpreadOverTorso(Quaternion q, float w)
        {
            bool hasChest = chest != null && chest != spine;
            bool hasUpper = upperChest != null && upperChest != chest && upperChest != spine;
            int n = 1 + (hasChest ? 1 : 0) + (hasUpper ? 1 : 0);
            var part = Quaternion.Slerp(Quaternion.identity, q, w / n);
            spine.rotation = part * spine.rotation;
            if (hasChest) chest.rotation = part * chest.rotation;
            if (hasUpper) upperChest.rotation = part * upperChest.rotation;
        }

        // ---------------- 막기·피격 자세(2026-12-08 동작 검수 3차, 플레이어) ----------------
        // 막기: Block 클립은 무릎을 굽히고 발을 앞뒤로 벌린 자세지만 상체 레이어(다리 마스크 꺼짐)에서 돌아 다리는 대기 자세 그대로였다
        // → 골반을 낮추고 뒤로 조금 빼(발은 IK로 제자리) 무릎을 굽히고, 상체를 조금 숙이고, 두 손을 얼굴·가슴 앞으로 든다(왼손 턱 앞, 칼 든 오른손 앞으로).
        // 피격: HitReact 클립(0.867초)은 상체·머리만 뒤로 젖고 다리는 곧다 → 맞은 직후 0.1초에 가장 크게, 0.5초에 걸쳐 돌아오는
        // 곡선으로 골반을 낮추고 뒤로 빼(무릎이 꺾여 충격을 받고 뒤로 밀리는 느낌) 뒤로 젖혀진 상체를 일부 되돌린다.
        [Header("막기·피격 자세(2026-12-08)")]
        [Tooltip("막기: 골반 낮춤 / 뒤로 뺌(m), 상체 숙임(도)")]
        public float blockHipDrop = 0.09f, blockHipBack = 0.03f, blockLean = 8f;
        [Tooltip("막기 손 위치(목 뼈 기준 m, x 오른쪽·y 위·z 앞): 왼손은 턱 앞, 칼 든 오른손은 가슴 앞으로 내민다")]
        public Vector3 blockLeftHand = new Vector3(-0.06f, -0.10f, 0.28f), blockRightHand = new Vector3(0.14f, -0.24f, 0.38f);
        [Tooltip("막기 팔 IK 세기(0~1)")]
        public float blockArmIK = 1f;
        [Tooltip("피격: 골반 낮춤 / 뒤로 뺌(m)")]
        public float hitHipDrop = 0.08f, hitHipBack = 0.06f;
        [Tooltip("피격: 상체가 뒤로 젖혀진 각 중 되돌리는 비율")]
        public float hitReclineUndo = 0.5f;
        [Tooltip("피격 곡선: 최대까지(초) / 회복(초)")]
        public float hitPeak = 0.1f, hitRecover = 0.5f;
        float blockW, hitEnv;

        // 막기 발 자세(2026-12-08 4차): 무릎만 굽히고 발은 나란히 선 채였다 → AAA 막기처럼 왼발(앞발)을 반 걸음 앞으로 내딛고
        // 오른발(뒷발)은 조금 뒤·바깥으로 빼며 발끝을 바깥으로 돌린다(칼 든 오른손이 뒤에 오는 앞뒤 자세). 짧은 호(최고 blockStepLift)로 들어 옮겨
        // 미끄러져 보이지 않게 하고, 옮기는 동안은 발 고정을 풀었다가(blockFeetStepping) 다 옮기면 그 자리에서 다시 고정된다.
        [Tooltip("막기: 앞발(왼발) 내딛기 / 뒷발(오른발) 빼기 / 뒷발 바깥으로(m), 뒷발 발끝 바깥으로 돌림(도)")]
        public float blockLeadStep = 0.2f, blockRearStep = 0.06f, blockRearOut = 0.04f, blockRearYaw = 25f;
        [Tooltip("막기 발 옮기기: 걸리는 시간(초) / 앞발을 드는 최고 높이(m)")]
        public float blockStepTime = 0.18f, blockStepLift = 0.05f;
        float blockStepW;
        bool blockFeetStepping;

        void ApplyCombatPose(float dt, Vector3 fwd, Vector3 right)
        {
            var pc = PlayerCombat.Instance;
            blockW = Mathf.MoveTowards(blockW, pc != null && pc.Blocking ? 1f : 0f, dt / 0.1f);
            hitEnv = Mathf.Max(HitEnvelope(), hitEnv - dt * 4f); // 연달아 맞아 상태가 처음부터 다시 돌 때 뚝 끊기지 않게
            float stand = 1f - crouch;
            float b = Mathf.SmoothStep(0f, 1f, blockW) * stand;
            float h = hitEnv * stand;
            float stepWant = pc != null && pc.Blocking && stand > 0.5f ? 1f : 0f;
            blockStepW = Mathf.MoveTowards(blockStepW, stepWant, dt / Mathf.Max(0.02f, blockStepTime));
            blockFeetStepping = blockStepW > 0.001f && blockStepW < 0.999f;
            float sw = Mathf.SmoothStep(0f, 1f, blockStepW) * stand;
            if (b < 0.001f && h < 0.001f && sw < 0.001f) return;
            float arc = Mathf.Sin(Mathf.PI * blockStepW) * stand;
            Vector3 lOff = fwd * (blockLeadStep * sw) - right * (0.02f * sw) + Vector3.up * (blockStepLift * arc);
            Vector3 rOff = -fwd * (blockRearStep * sw) + right * (blockRearOut * sw) + Vector3.up * (blockStepLift * 0.3f * arc);
            LowerHipsKeepFeet(Vector3.down * (blockHipDrop * b + hitHipDrop * h) - fwd * (blockHipBack * b + hitHipBack * h),
                              lOff, rOff, 0f, blockRearYaw * sw);
            if (h > 0.001f) UndoRecline(fwd, right, hitReclineUndo * h);
            if (b > 0.001f)
            {
                // 오른쪽 축 기준 양의 회전 = 위가 앞으로(숙임). 숙인 만큼 고개는 들어 앞을 본다
                Rotate(spine, right, blockLean * 0.6f * b);
                if (chest != null && chest != spine) Rotate(chest, right, blockLean * 0.4f * b);
                if (head != null) Rotate(head, right, -blockLean * 0.8f * b);
                BlockArms(fwd, right, b * blockArmIK);
            }
        }

        /// <summary>애니메이터 0번 레이어의 HitReact 상태 시각으로 피격 곡선(0~1). 전환으로 들어오는 중이면 다음 상태 시각</summary>
        float HitEnvelope()
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return 0f;
            AnimatorStateInfo s;
            var next = animator.GetNextAnimatorStateInfo(0);
            if (animator.IsInTransition(0) && next.IsName("HitReact")) s = next;
            else
            {
                s = animator.GetCurrentAnimatorStateInfo(0);
                if (!s.IsName("HitReact")) return 0f;
            }
            float t = s.normalizedTime * s.length;
            if (t < hitPeak) return Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, hitPeak));
            return 1f - Mathf.SmoothStep(0f, 1f, (t - hitPeak) / Mathf.Max(0.01f, hitRecover));
        }

        /// <summary>골반을 offset만큼 옮기고 두 다리 IK로 발을 원래 자리(+발 옮김 lOff·rOff)·방향(+수평 회전 lYaw·rYaw, 오른쪽이 +)에 둔다(무릎이 굽음)</summary>
        void LowerHipsKeepFeet(Vector3 offset, Vector3 lOff = default, Vector3 rOff = default, float lYaw = 0f, float rYaw = 0f)
        {
            if (hips == null || lUpperLeg == null || lLowerLeg == null || lFoot == null || rUpperLeg == null || rLowerLeg == null || rFoot == null) return;
            if (offset.sqrMagnitude < 1e-8f && lOff.sqrMagnitude < 1e-8f && rOff.sqrMagnitude < 1e-8f) return;
            Vector3 lp = lFoot.position + lOff, rp = rFoot.position + rOff;
            Quaternion lr = Quaternion.AngleAxis(lYaw, Vector3.up) * lFoot.rotation, rr = Quaternion.AngleAxis(rYaw, Vector3.up) * rFoot.rotation;
            hips.position += offset;
            // 무릎은 클립이 굽힌 면 그대로(LegIK) — 예전 극 벡터(앞 0.4m)는 클립 무릎 면과 어긋나 막기를 누르고 뗄 때 허벅지가 돌았다
            LegIK(lUpperLeg, lLowerLeg, lFoot, lp, 1f);
            LegIK(rUpperLeg, rLowerLeg, rFoot, rp, 1f);
            lFoot.rotation = lr;
            rFoot.rotation = rr;
        }

        /// <summary>골반→머리 선이 뒤로 젖혀진 각(몸 앞뒤 평면) 중 frac만큼 앞으로 되돌린다(척추·가슴 반씩)</summary>
        void UndoRecline(Vector3 fwd, Vector3 right, float frac)
        {
            if (hips == null || head == null || spine == null) return;
            Vector3 v = head.position - hips.position;
            float back = Mathf.Atan2(-Vector3.Dot(v, fwd), Mathf.Max(Vector3.Dot(v, Vector3.up), 0.01f)) * Mathf.Rad2Deg;
            if (back <= 0f) return;
            // 오른쪽 축 기준 양의 회전 = 위가 앞으로
            float a = back * frac;
            if (chest != null && chest != spine) { Rotate(spine, right, a * 0.5f); Rotate(chest, right, a * 0.5f); }
            else Rotate(spine, right, a);
        }

        /// <summary>막기 팔: 목 뼈 기준 목표로 두 팔 IK. 팔꿈치는 아래·바깥(겨드랑이를 닫은 가드)</summary>
        void BlockArms(Vector3 fwd, Vector3 right, float w)
        {
            if (neck == null || w <= 0.001f) return;
            Vector3 n = neck.position, up = Vector3.up;
            Vector3 lt = n + right * blockLeftHand.x + up * blockLeftHand.y + fwd * blockLeftHand.z;
            Vector3 rt = n + right * blockRightHand.x + up * blockRightHand.y + fwd * blockRightHand.z;
            GuardArm(lUpperArm, lLowerArm, lHand, lt, -right, w);
            GuardArm(rUpperArm, rLowerArm, rHand, rt, right, w);
        }

        static void GuardArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 side, float w)
        {
            if (upper == null || lower == null || hand == null) return;
            Vector3 pole = lower.position + (Vector3.down * 0.7f + side * 0.5f) * 0.4f;
            TwoBoneIKBlend(upper, lower, hand, target, pole, w);
        }

        // ---------------- 몸이 뒤집히는 동작(구르기 등): 다리는 클립 그대로 (2026-12-11) ----------------
        // 전투 시험: 구르기(Roll 0.5~0.9) 동안 발 고정·바닥 맞춤·근육 범위 보정이 뒤집힌 몸의 다리를 비틀어 무릎이 몸 기준 144° 돌고
        // 다리가 안쪽으로 70° 넘어갔다(원본 클립은 깨끗 — 해부학 전수 검사). 몸통(골반→목)이 60° 넘게 기울면 발이 몸을 받치지 않으므로
        // 다리 여섯 뼈를 그 프레임 애니메이터 출력으로 되돌린다(60~78° 사이는 섞음).
        readonly Quaternion[] clipLegRot = new Quaternion[6];
        bool clipLegHas, tumbleCombatLooked;
        float tumbleW, dodgeW;
        PlayerCombat tumbleCombat;
        public float TumbleWeight => tumbleW;
        Transform ClipLegBone(int i) => i == 0 ? lUpperLeg : i == 1 ? lLowerLeg : i == 2 ? lFoot : i == 3 ? rUpperLeg : i == 4 ? rLowerLeg : rFoot;
        void CaptureClipLegs()
        {
            clipLegHas = player != null && lUpperLeg != null && lLowerLeg != null && lFoot != null && rUpperLeg != null && rLowerLeg != null && rFoot != null;
            if (!clipLegHas) return;
            for (int i = 0; i < 6; i++) clipLegRot[i] = ClipLegBone(i).localRotation;
        }
        void RestoreClipLegsWhenTumbling()
        {
            tumbleW = 0f;
            if (!clipLegHas || hips == null || neck == null) return;
            Vector3 torso = neck.position - hips.position;
            if (torso.sqrMagnitude < 1e-6f) return;
            tumbleW = Mathf.InverseLerp(0.5f, 0.2f, Vector3.Dot(torso.normalized, Vector3.up));
            // 빌드 33: 구르기 후반(몸을 일으키는 Roll 0.65~0.9)은 몸통이 60°보다 덜 기울어 위 조건에 안 걸리고 무릎 135°가 남았다
            // → 구르기(PlayerCombat.Dodging) 내내 클립 다리 그대로, 끝나면 0.15초에 걸쳐 보정으로 돌아간다
            if (tumbleCombat == null && !tumbleCombatLooked) { tumbleCombatLooked = true; tumbleCombat = player.GetComponent<PlayerCombat>(); }
            bool dodging = tumbleCombat != null && tumbleCombat.Dodging;
            dodgeW = dodging ? 1f : Mathf.MoveTowards(dodgeW, 0f, Time.deltaTime / 0.15f);
            tumbleW = Mathf.Max(tumbleW, dodgeW);
            if (tumbleW <= 0f) return;
            float w = tumbleW * tumbleW * (3f - 2f * tumbleW);
            for (int i = 0; i < 6; i++) { var b = ClipLegBone(i); b.localRotation = Quaternion.Slerp(b.localRotation, clipLegRot[i], w); }
        }

        // ---- VARCO 클립 그대로(2026-12-13 사용자 지시 "지금 애니메이션 게임에서 빼고 바르코3d 애니메이션 그대로 적용해") ----
        // 주인공이 대기 · 걷기 · 뛰기 · 앉기 · 앉아 걷기 중이면 이 스크립트가 덧입히는 자세 보정(숙임 · 잠행 낮춤 · 팔 벌림 상한 · 시선 ·
        // 발 고정 · 근육 범위 · 관성 블렌드)을 모두 빼고 애니메이터가 낸 VARCO 클립 자세를 그대로 보인다.
        // 뛰어넘기 · 슬라이딩 · 암살 · 제압 · 끌기 · 막기 · 피격 · 구르기는 예전 보정을 쓰고, 오가는 0.2초 동안 섞는다.
        [Header("VARCO 클립 그대로(2026-12-13)")]
        public bool varcoRaw = false; // 2026-12-13 사용자 지시 "모두보정해서 동작에서의 어색함이없게" → 다시 보정(발 고정·팔 상한) 켬
        /// <summary>측정 도구용: 켜면 모든 인스턴스에서 클립 그대로 모드를 끈다(예전 보정과 비교)</summary>
        public static bool ForceRawOff;
        public float varcoRawBlend = 0.2f;
        Transform[] rawBones; Quaternion[] rawRot; Vector3 rawHipPos; float rawW; bool rawCaptured;
        /// <summary>지금 클립 그대로 보이는 정도(0~1)</summary>
        public float RawWeight => rawW;
        void CaptureRaw()
        {
            rawCaptured = false;
            if (!varcoRaw || ForceRawOff || player == null || animator == null || !animator.isHuman || hips == null) return;
            if (rawBones == null)
            {
                var list = new List<Transform>();
                for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    var t = animator.GetBoneTransform((HumanBodyBones)i);
                    if (t != null && !list.Contains(t)) list.Add(t);
                }
                rawBones = list.ToArray(); rawRot = new Quaternion[rawBones.Length];
            }
            for (int i = 0; i < rawBones.Length; i++) rawRot[i] = rawBones[i].localRotation;
            rawHipPos = hips.localPosition;
            rawCaptured = true;
        }
        void ApplyRaw(float dt, bool locomotion)
        {
            if (!rawCaptured) { rawW = 0f; return; }
            rawW = Mathf.MoveTowards(rawW, locomotion ? 1f : 0f, dt / Mathf.Max(0.01f, varcoRawBlend));
            if (rawW <= 0f) return;
            float w = rawW * rawW * (3f - 2f * rawW);
            for (int i = 0; i < rawBones.Length; i++) rawBones[i].localRotation = Quaternion.Slerp(rawBones[i].localRotation, rawRot[i], w);
            hips.localPosition = Vector3.Lerp(hips.localPosition, rawHipPos, w);
        }

        void AssistPose(float dt)
        {
            // 2026-12-27 죽은 경비 공중에 뜸: 무너진 몸인데 애니메이터가 이번 프레임 뼈를 새로 쓰지 않았으면(지난 프레임 자세 그대로) 다시 무너뜨리지 않는다 — 쌓여 몸이 떴다(CharacterProceduralPose.Combat.cs SettleBodyOnFloor)
            if (CrumpleStaleFrame()) return;
            armClampNow = -1f; // 뛰어넘기·암살 클립 중엔 마무리 팔 상한도 끈다
            punchArmW = 0f; // 주먹 뻗기는 ApplyPunch가 든 프레임에만
            CaptureClipLegs();
            CaptureRaw();
            Vector3 up = Vector3.up;
            Vector3 fwd = mover.forward;
            Vector3 right = mover.right;
            ApplyHitKick(dt); // 2026-12-14 타격감: 맞은 방향으로 머리·상체가 젖혀짐(주인공·경비 공통, CharacterProceduralPose.Combat.cs)
            if (overlaySuppressed) // 파쿠르·암살 클립 재생 중: 클립 그대로(바닥 아래 발만 올림)
            {
                if (slideUpright > 0.001f)
                {
                    UprightTorso(slideUpright, slideMaxRecline); UntwistTorso(slideUpright, slideMaxTwist);
                    // 2026-12-08 6차: 슬라이드 클립이 끝나는 순간(Busy가 풀린 첫 프레임 F317~318) 팔 벌어짐 50°·41° — 클립 균형 팔(옆으로 50°)이
                    // 클립 재생 중엔 팔 벌림 상한 밖이라 그대로였고, 끝나며 보정 방식이 바뀌자 관성 블렌드가 그 팔을 0.22초 이어 붙였다.
                    // → 세우기가 빠지는 마지막 0.25초(slideUpright 1→0)에 팔 벌림 상한을 같은 곡선으로 들여, 끝날 때 이미 상한 안에 있게 한다.
                    if (player != null) ClampArmSpread(mover.forward, Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch), 1f - slideUpright);
                    slideArmHold = true;
                }
                else if (slideArmHold && player != null) ClampArmSpread(mover.forward, Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch)); // 클립 마지막 프레임(세우기 0)
                if (player != null)
                {
                    if (clipTakedown) ApplyStabPose(dt, fwd, right); // 2026-12-14: 지상 찌르기 클립 중에만 — 서 있는 보정을 천천히 빼고 칼끝 높이·칼날 방향을 맞춘다
                    ApplyVaultFix(dt); FinishPlayerPose(dt, false);
                }
                else { FinishGuardPose(dt); FeetPass(dt, false); } // 적 NPC: 암살·쓰러짐 클립 중에도 손가락·범위
                return;
            }
            ApplyLean(dt, fwd, right);
            slideArmHold = false;
            if (player != null)
            {
                // 2026-12-21: 애니메이터 Crouch 값(CharacterAnimDriver, 정한 시간 SmoothStep)과 같은 곡선을 쓴다 — 예전 지수(8/초)는 첫 0.1초에 55%가 움직여
                // 보정(골반 올림·보폭)이 클립보다 먼저 들어갔다
                if (animDriver == null) animDriver = GetComponent<CharacterAnimDriver>();
                float cb = animDriver != null ? animDriver.CrouchBlend : -1f;
                crouch = cb >= 0f ? Mathf.Clamp01(cb) : Mathf.Lerp(crouch, player.IsCrouching ? 1f : 0f, 1f - Mathf.Exp(-8f * dt));
                bool parkour = vaultWeight > 0.01f || slideWeight > 0.01f;
                ApplyFootProgression(dt, fwd, !parkour && assassinT < 0f); // 2026-12-28 발끝 바깥 벌어짐 줄이기(보폭 · 발 고정보다 먼저)
                if (crouch > 0.01f && !parkour && assassinT < 0f) ApplyStealthCrouch(right, crouch);
                runStyleW = 0f;
                if (crouch < 0.99f && !parkour && assassinT < 0f) { ApplyStandStride(1f - crouch); ApplyStandingStyle(right, 1f - crouch); }
                armClampNow = -1f;
                if (!parkour && assassinT < 0f) { armClampNow = ApplySituationArms(dt, right); ClampArmSpread(fwd, armClampNow); ApplyRelaxedArms(dt, fwd, right, strikeT >= 0f || dragW > 0.001f || dragging); } // 2026-12-26 편하게 선 팔(CharacterProceduralPose.StandArms.cs)
                else { standArmNow = 0f; standIdleNow = 0f; standArmW = Mathf.MoveTowards(standArmW, 0f, dt * 3f); }
                ApplyCrouchWalkArms(dt, fwd, right, !parkour && assassinT < 0f && strikeT < 0f && dragW < 0.001f && !dragging);
                ApplyCrouchRestHand(dt, fwd, right, !parkour && assassinT < 0f && strikeT < 0f && dragW < 0.001f && !dragging);
                ApplyParkour(fwd, right);
                ApplyAssassinate(dt, right);
                ApplyCombatPose(dt, fwd, right);
                ApplyPunch(fwd, right); // 2026-12-14: 허리·어깨를 싣고 주먹을 겨냥점까지 뻗는다
                ApplyDragPose(dt, fwd, right);
                ApplyVaultFix(dt); // 뛰어넘기가 끝난 뒤 클립→이동 동작 전환 동안 보정을 천천히 뺀다
                ApplyFollowThrough(dt, fwd, right, !parkour && assassinT < 0f); // 2026-12-28 2차 팔 진자 · 머리 안정 · 착지 무게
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
            else if (player != null && playerLook) PlayerLook(fwd, up, ref yawT, ref pitchT);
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
            if (player != null) ClampHeadYaw();
            if (player != null) ApplyCombatGaze(dt, up); // 2026-12-29 전투 중 상대 머리를 본다(고개 푹 숙임)
            if (player != null && combatGaze) ClampHeadTilt(maxHeadTilt); // 든 뒤에도 머리 꺾임 상한(넘을 때만 누름)
            if (player != null && combatGaze) ClampHeadYaw(); // 좌우로 돌린 뒤에도 가슴 기준 상한(두건 꼬임 2026-12-09)

            if (player != null)
            {
                bool parkourNow = vaultWeight > 0.01f || slideWeight > 0.01f;
                FinishPlayerPose(dt, !parkourNow && assassinT < 0f && strikeT < 0f);
                var pcNow = PlayerCombat.Instance;
                bool locomotion = !parkourNow && assassinT < 0f && strikeT < 0f && dragW < 0.001f && !dragging
                    && blockW < 0.001f && hitEnv < 0.001f && blockStepW < 0.001f && dodgeW < 0.001f && tumbleW < 0.001f
                    && !(pcNow != null && pcNow.Dodging) && !clipTakedown;
                ApplyRaw(dt, locomotion);
            }
            else { GuardFootProgression(dt); FinishGuardPose(dt); GuardFeetClearPass(dt); } // 2026-12-16 경비 흔드는 발 들기(CharacterProceduralPose.GuardFeet.cs)
        }

        // ---------------- 웅크려 걷기 팔 흔들기 · 반쯤 쥔 손(2026-12-21 Fable 지적) ----------------
        // 「웅크려 걸을 때 왼팔이 굳어 있다」: VARCO 앉아 걷기 클립이 왼팔을 앞에 든 채 거의 움직이지 않는다(웅크려 영상 F84~F112).
        // → 클립 팔의 평균 자리(몸통 기준 앞뒤 각의 이동 평균)는 그대로 두고, 그 둘레 흔들림을 걸음(두 발 앞뒤 차이)에 맞춘 약한 흔들림으로 바꾼다.
        //   반대쪽 발이 앞에 있을 때 팔이 앞으로(사람 걸음). 오른팔도 같은 식이라 두 팔이 대칭으로 흔든다.
        // 「손이 갈퀴처럼 펴져 있다」: 웅크려 있는 동안 네 손가락을 반쯤 접고 엄지를 붙인다(주먹 값의 crouchHandCurl배, 새끼 쪽일수록 더).
        [Header("웅크려 걷기 팔·손(2026-12-21)")]
        [Tooltip("웅크려 걸을 때 팔 앞뒤 흔들림 폭(도, 평균 자리에서 한쪽으로)")]
        public float crouchArmSwing = 11f;
        [Tooltip("클립 자체 흔들림을 이만큼 걸음 흔들림으로 바꾼다(0 = 클립 그대로, 1 = 전부 바꿈)")]
        public float crouchArmReplace = 0.8f;
        [Tooltip("두 발 앞뒤 차이가 이 거리(m)면 흔들림이 끝까지")]
        public float crouchArmStrideRef = 0.22f;
        [Tooltip("팔이 앞으로 온 만큼 팔꿈치를 더 굽힘(도/도)")]
        public float crouchElbowSwing = 0.5f;
        [Tooltip("웅크린 손 굽힘 = 주먹 값 × 이 배율(검지 기준, 새끼 쪽으로 갈수록 +0.08씩)")]
        public float crouchHandCurl = 0.5f;
        float crouchArmW, lArmMean = float.NaN, rArmMean = float.NaN, crouchGaitS, crouchHandW;
        /// <summary>시험 기록용: 이번 프레임 덧입히기 전 클립 위팔 앞뒤 각(도, +앞)</summary>
        [System.NonSerialized] public float ClipArmL, ClipArmR;

        void ApplyCrouchWalkArms(float dt, Vector3 fwd, Vector3 right, bool allowed)
        {
            if (player == null || hips == null || chest == null || lFoot == null || rFoot == null) return;
            bool fight = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat;
            float v = player.PlanarVelocity.magnitude;
            float want = allowed && !fight && player.IsCrouching ? crouch * Mathf.InverseLerp(0.2f, 0.5f, v) : 0f;
            crouchArmW = Mathf.MoveTowards(crouchArmW, want, dt / 0.25f);
            Vector3 down = (hips.position - chest.position).normalized;
            float la = ArmFwdAngle(lUpperArm, lLowerArm, right, down), ra = ArmFwdAngle(rUpperArm, rLowerArm, right, down);
            ClipArmL = la; ClipArmR = ra;
            // 클립 팔의 평균 자리(0.6초 이동 평균) — 걷지 않을 때도 따라가 둔다
            float k = 1f - Mathf.Exp(-dt / 0.6f);
            lArmMean = float.IsNaN(lArmMean) ? la : Mathf.Lerp(lArmMean, la, k);
            rArmMean = float.IsNaN(rArmMean) ? ra : Mathf.Lerp(rArmMean, ra, k);
            if (crouchArmW < 0.001f) return;
            // 걸음 위상: 오른발이 앞이면 +1(왼팔 앞으로), 왼발이 앞이면 −1
            float d = Vector3.Dot(rFoot.position - lFoot.position, fwd) / Mathf.Max(0.05f, crouchArmStrideRef);
            float s = (float)System.Math.Tanh(d * 1.3f);
            crouchGaitS = Mathf.Lerp(crouchGaitS, s, 1f - Mathf.Exp(-dt / 0.05f)); // 디딘 발이 바뀌는 순간 팔이 튀지 않게
            float w = Mathf.SmoothStep(0f, 1f, crouchArmW);
            SwingCrouchArm(lUpperArm, lLowerArm, right, la, lArmMean, crouchArmSwing * crouchGaitS, w);
            SwingCrouchArm(rUpperArm, rLowerArm, right, ra, rArmMean, -crouchArmSwing * crouchGaitS, w);
        }

        static float ArmFwdAngle(Transform upper, Transform lower, Vector3 right, Vector3 down)
        {
            if (upper == null || lower == null) return 0f;
            Vector3 a = Vector3.ProjectOnPlane(lower.position - upper.position, right);
            return a.sqrMagnitude > 1e-6f ? -Vector3.SignedAngle(down, a, right) : 0f; // + = 앞으로
        }

        void SwingCrouchArm(Transform upper, Transform lower, Vector3 right, float cur, float mean, float gait, float w)
        {
            if (upper == null || lower == null) return;
            float clipDev = cur - mean;
            float target = mean + Mathf.Lerp(clipDev, gait, crouchArmReplace);
            float delta = (target - cur) * w; // + = 앞으로
            Rotate(upper, right, -delta); // 오른쪽 축 기준 음의 회전이 앞으로
            // 앞으로 올 때 팔꿈치를 조금 더 굽히고, 뒤로 갈 때는 클립 그대로(펴지 않는다)
            float bend = Mathf.Max(0f, gait) * crouchElbowSwing * w;
            if (bend > 0.01f) Rotate(lower, right, -bend);
        }

        void ApplyCrouchHands()
        {
            if (player == null || bodyLimits.Length == 0) return;
            if (playerFingers == null) InitPlayerFists();
            if (playerFingers.Length == 0) return;
            float want = player.IsCrouching ? crouch : 0f;
            crouchHandW = Mathf.MoveTowards(crouchHandW, want, Time.deltaTime / 0.2f);
            if (crouchHandW < 0.001f) return;
            float wAll = Mathf.SmoothStep(0f, 1f, crouchHandW);
            if (HeroCrouchHands(wAll)) return; // 2026-12-26 새 손 모델: 해부학 각도로(CharacterProceduralPose.StandArms.cs)
            foreach (var j in playerFingers)
            {
                // 무릎에 얹은 왼손(ApplyCrouchRestHand)은 손바닥으로 덮으니 덜 쥔다
                float w = j.right ? wAll : wAll * (1f - 0.6f * restHandW);
                if (w < 0.001f) continue;
                float amt = crouchHandCurl + 0.08f * Mathf.Max(0, j.finger - 1);
                float v = j.finger == 0 ? playerThumbFist[j.seg] * 0.6f : playerFist[j.seg] * amt;
                Quaternion q = j.m.zero;
                if (j.spread != null)
                {
                    float sv = Mathf.Clamp(j.finger == 0 ? playerThumbSpreadFist * 0.5f : playerFingerSpreadFist * 0.6f, -j.spread.lim, j.spread.lim);
                    q *= Quaternion.AngleAxis(sv >= 0f ? sv * j.spread.aPos : -sv * j.spread.aNeg, j.spread.axis);
                }
                v = Mathf.Clamp(v, -j.m.lim, j.m.lim);
                q *= Quaternion.AngleAxis(v >= 0f ? v * j.m.aPos : -v * j.m.aNeg, j.m.axis);
                j.m.bone.localRotation = Quaternion.Slerp(j.m.bone.localRotation, q, w);
            }
        }

        // ---------------- 앉아 대기: 왼손을 무릎에(2026-12-14) ----------------
        // 사용자 "앉을때 왜 손한쪽이 올라가있니?" — VARCO 「앉아 대기」(ghost7@CrouchKneelIdle) 원본이 클립 내내 왼손을 골반보다 23cm 높고
        // 41cm 앞에 들고 있다(오른손은 옆에 내림, 앉아 걷기·서서 대기 클립은 양손 모두 내림 — Blender로 잰 값).
        // 클립 파일은 그대로 두고, 앉아 멈춰 있는 동안만 왼팔을 두 관절 IK로 내려 손목을 왼쪽 무릎 위에 얹는다. 움직이면 0.25초에 걸쳐 클립 팔로 돌아간다.
        [Header("앉아 대기 왼손(2026-12-14)")]
        [Tooltip("무릎 뼈 위치에서 손목까지 위로 올리는 높이(m) — 무릎뼈·손 두께만큼 띄워 손이 다리 속으로 들어가지 않게")]
        public float restHandAboveKnee = 0.11f;
        [Tooltip("손목을 무릎보다 뒤(몸 쪽)로 두는 거리(m) — 손가락이 무릎을 덮도록")]
        public float restHandBehindKnee = 0.05f;
        [Tooltip("이 속도(m/s)보다 느리면 손을 무릎에 얹기 시작, 두 배면 완전히 뗀다")]
        public float restHandSpeed = 0.25f;
        float restHandW;
        Transform lMiddle1;
        bool lMiddleSearched;

        void ApplyCrouchRestHand(float dt, Vector3 fwd, Vector3 right, bool allowed)
        {
            if (player == null || lUpperArm == null || lLowerArm == null || lHand == null || lLowerLeg == null) return;
            float v = player.PlanarVelocity.magnitude;
            float want = allowed && player.IsCrouching ? crouch * Mathf.InverseLerp(restHandSpeed * 2f, restHandSpeed, v) : 0f;
            // 내릴 때는 천천히(0.4초), 들 때는 빠르게(0.25초) — 출발하면 팔이 바로 걷기 흔들기로 돌아가게
            restHandW = Mathf.MoveTowards(restHandW, want, dt / (want > restHandW ? 0.4f : 0.25f));
            if (restHandW < 0.001f) return;
            float w = restHandW * restHandW * (3f - 2f * restHandW);
            Vector3 up = Vector3.up;
            Vector3 knee = lLowerLeg.position;
            Vector3 wrist = knee + up * restHandAboveKnee - fwd * restHandBehindKnee + right * 0.02f; // 무릎 안쪽 위
            // 팔꿈치는 바깥·뒤·아래로(무릎에 손을 얹은 사람 팔)
            // 팔꿈치는 아래·조금 뒤로(2026-12-14 시험: 바깥 0.35m로 밀면 위팔이 옆으로 48° 벌어져 「팔 벌어짐」 239프레임)
            Vector3 pole = lLowerArm.position - up * 0.35f - fwd * 0.1f - right * 0.06f;
            Quaternion handBefore = lHand.rotation;
            TwoBoneIK(lUpperArm, lLowerArm, lHand, wrist, pole, w);
            // 손바닥이 무릎을 덮도록 손가락 방향을 앞·아래로
            if (!lMiddleSearched)
            {
                lMiddleSearched = true;
                if (animator != null && animator.isHuman) lMiddle1 = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                if (lMiddle1 == null) foreach (var t in lHand.GetComponentsInChildren<Transform>()) if (t.name.Contains("Middle1")) { lMiddle1 = t; break; }
            }
            lHand.rotation = handBefore;
            if (lMiddle1 != null)
            {
                Vector3 cur = lMiddle1.position - lHand.position;
                Vector3 wantDir = (fwd * 0.75f - up * 0.65f).normalized;
                lHand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, wantDir), w) * lHand.rotation;
            }
        }

        // 주인공 시선(2026-12-11): 얼굴이 가면에 가려 표정이 없으니 "무엇을 의식하는지"를 고개로 보여 준다.
        // 가까운 깨어 있는 경비가 앞쪽 반구에 있으면 그쪽을 본다. 없으면 카메라가 보는 쪽으로 조금만 돈다.
        // 암살·제압·뛰어넘기·슬라이딩·구르기 중에는 쉰다(클립 그대로). 몸통 20% · 목 35% · 머리 45%로 나눠 돈다(경비와 같은 식).
        [Header("주인공 시선(2026-12-11)")]
        public bool playerLook = true;
        [Tooltip("이 거리 안의 깨어 있는 경비를 고개로 따라본다(m)")] public float lookGuardRange = 11f;
        [Tooltip("고개 돌림 목표의 최대각(도)")] public float lookMaxYaw = 50f;
        public bool LookingAtGuard { get; private set; }
        /// <summary>지금 실제로 돌아간 고개 각(도, +오른쪽). 자동 시험 기록용</summary>
        public float LookYaw => lookYaw;
        /// <summary>자동 시험 전용: 이 대상이 있으면 경비 대신 이쪽을 본다(정면 사진에서는 경비 AI를 꺼 두어 볼 대상이 없다)</summary>
        public static Transform LookTargetOverride;

        void PlayerLook(Vector3 fwd, Vector3 up, ref float yawT, ref float pitchT)
        {
            LookingAtGuard = false;
            if (assassinT >= 0f || strikeT >= 0f || vaultWeight > 0.01f || slideWeight > 0.01f || dodgeW > 0.01f || tumbleW > 0.01f) return;
            Vector3 eye = head != null ? head.position : mover.position + up * 1.55f;
            GuardAI best = null;
            float bestD = lookGuardRange * lookGuardRange;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                Vector3 d = g.transform.position - mover.position;
                float sq = d.sqrMagnitude;
                if (sq >= bestD || sq < 0.36f) continue;
                if (Vector3.Angle(fwd, Vector3.ProjectOnPlane(d, up)) > 105f) continue; // 등 뒤는 몸을 돌려야 보인다
                bestD = sq; best = g;
            }
            Vector3 to; float yawGain = 1f, pitchGain = 1f;
            if (LookTargetOverride != null) { to = LookTargetOverride.position + up * 1.55f - eye; LookingAtGuard = true; }
            else if (best != null) { to = best.transform.position + up * 1.55f - eye; LookingAtGuard = true; }
            else
            {
                var cam = Camera.main;
                if (cam == null) return;
                to = cam.transform.forward; yawGain = 0.55f; pitchGain = 0.25f;
            }
            Vector3 flat = Vector3.ProjectOnPlane(to, up);
            if (flat.sqrMagnitude < 1e-4f) return;
            float a = Vector3.SignedAngle(fwd, flat, up);
            if (Mathf.Abs(a) > 110f) return; // 카메라가 정면을 볼 때(뒤로 걸어올 때)는 돌리지 않는다 — ±180°에서 좌우로 튀지 않게
            yawT = Mathf.Clamp(a * yawGain, -lookMaxYaw, lookMaxYaw);
            pitchT = Mathf.Clamp(-Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg * pitchGain, -18f, 18f);
        }

        // ---------------- 2026-12-29 전투 중 상대 보기(사용자 「경비와 마주 보고 싸우는데 주인공이 고개를 푹 숙여 바닥을 본다」) ----------------
        // 실행판 12-28 18:56 사진(경비_옆_서기_1): 1.3m 앞 경비와 마주 선 채 턱이 가슴에 붙어 얼굴이 바닥을 봤다.
        // 원인: ① 전투 대기 클립(Idle)이 몸통을 숙이고, ② 칼 겨눔(ApplyKnifeReady)이 허리를 readyLean만큼 더 숙인 뒤 머리는 그 70%만 들고,
        // ③ 머리 꺾임 상한(ClampHeadTilt)은 목 방향 기준 32°까지 숙임을 그대로 두며, ④ 바라보기(PlayerLook)는 고개를 ±18°까지 「더할」 뿐
        // 지금 얼굴이 어디를 보는지는 재지 않는다(기준 headFwdLocal은 시작 자세 기준이라 실제 얼굴과 어긋남). 머리 안정(ApplyFollowThrough)은 전투 중 꺼져 있어 관계없다.
        // → 전투 중에는 바인드 자세 기준 얼굴 앞 방향(AnatomyCheck.HeadFace)을 재서, 상대 경비 머리보다 GazeSlackDown° 넘게 아래를 보면
        //   그 차이만큼 목 GazeNeckShare · 머리 나머지로 들어 올린다(눈은 조금 내려 보아도 되므로 여유각은 남긴다). 맞는 순간(hitEnv)은 클립 반동을 살린다.
        //   근육 범위 보정(FinishPlayerPose의 ClampMuscles)과 AnatomyLimiter(목 숙임 75° · 젖힘 70°)가 이 뒤에 돌아 해부학 범위는 그대로 지켜진다.
        [Header("전투 중 상대 보기(2026-12-29)")]
        public bool combatGaze = true;
        [Tooltip("얼굴이 상대 머리보다 이 각(도) 넘게 아래를 보면 그 넘은 만큼 든다")] public float gazeSlackDown = 6f;
        [Tooltip("얼굴이 상대 머리보다 이 각(도) 넘게 위를 보면 그 넘은 만큼 숙인다")] public float gazeSlackUp = 10f;
        [Tooltip("한 번에 드는 최대각(도)")] public float gazeMaxLift = 45f;
        [Tooltip("한 번에 숙이는 최대각(도) — 막은 뒤 천장을 50° 넘게 올려다본 사진(guardhand/before/주인공_막기4초뒤_밤3)")] public float gazeMaxDrop = 45f;
        [Tooltip("보는 상대: 이 거리(m) 안의 깨어 있는 경비(교전 중인 경비를 먼저)")] public float gazeRange = 4f;
        // 맞는 동안 얼굴 위아래 목표(도, + 위): 상대 머리 높이와 상관없이 이만큼 숙인 반동을 남긴다(2026-12-29 Fable 69점: Vault −17° · Office −7°로 갈림)
        const float GazeHitFace = -3f; // 5차: −7°(정점 −11°)는 상대 팔·주먹 높이를 보고 Vault 턱이 깃에 닿았다(임시 판정 76점) → 정점 약 −7~−8°
        // 싸우는 동안 고개가 어깨 쪽으로 이 각(도) 넘게 누우면 넘은 만큼 세운다(2026-12-29 짝 사진: 맞는 클립이 17° 눕힘)
        const float gazeRollSlack = 4f;
        // 좌우 보기(2026-12-29 3차): 맞는 클립이 고개를 상대 반대쪽으로 39° 돌려 놓아 때린 경비와 좌우 75° 어긋났다(Office 짝 사진)
        const float GazeYawSlack = 4f, GazeYawMax = 72f, GazeYawChestMax = 15f, GazeYawNeckShare = 0.30f; // 5차: Office 좌우 차 −19°가 남아 덜 보는 것으로 읽힘 → 여유 4° · 상한 72°(가슴 몫은 그대로) // 4차: 윗몸이 40~50° 돌아 맞는 반동이 사라졌다(Fable 75점) → 가슴은 15°까지, 맞은 직후엔 절반
        // 든 각 나누기: 윗가슴 · 목 · 머리(같은 월드 축으로 차례로). 2026-12-29 Fable: 목 0.7 · 머리 0.3이면 목이 뒤로 젖혀져 두건 뒤가 처마처럼 나옴
        //   (그전 「머리-목 −16.7」은 목의 월드 기울기를 잰 숫자였다) → 한 관절이 6° 넘게 꺾이지 않게 셋에 나눔
        const float GazeChestShare = 0.45f, GazeNeckShare = 0.25f; // 3차: 목이 기둥처럼 서 보여(Fable 68점) 윗가슴 몫을 늘림
        float gazeW, gazeLift;
        GuardAI gazeGuard; Transform gazeGuardHead;
        AnatomyCheck gazeFace; bool gazeFaceTried;
        /// <summary>시험 기록용: 이번 프레임 얼굴 위아래 각(도, + 위) · 상대 머리 쪽 각 · 든 각(+ 듦)</summary>
        [System.NonSerialized] public float GazeFacePitch, GazeWantPitch, GazeLiftNow, GazeRollNow;
        float gazeRoll, gazeYaw;
        [System.NonSerialized] public float GazeYawNow;

        void ApplyCombatGaze(float dt, Vector3 up)
        {
            GazeLiftNow = 0f; GazeRollNow = 0f; GazeYawNow = 0f;
            if (!combatGaze || head == null || mover == null) return;
            var pc = PlayerCombat.Instance;
            bool can = pc != null && pc.InCombat && pc.Health > 0f && !pc.Dodging
                && assassinT < 0f && strikeT < 0f && vaultWeight < 0.01f && slideWeight < 0.01f && dodgeW < 0.01f && tumbleW < 0.01f
                && dragW < 0.001f && !dragging && !clipTakedown;
            Vector3 eye = head.position + up * 0.06f;
            Transform tgt = can ? GazeTarget(eye, up) : null;
            float want = tgt != null ? 1f : 0f; // 맞는 반동은 GazeHitFace로 남긴다
            gazeW = Mathf.MoveTowards(gazeW, want, dt / (want > gazeW ? 0.2f : 0.3f));
            if (gazeW < 0.001f || tgt == null) { gazeLift = 0f; gazeRoll = 0f; gazeYaw = 0f; return; }
            if (!gazeFaceTried)
            {
                gazeFaceTried = true;
                var an = animator != null ? animator.gameObject : gameObject;
                gazeFace = AnatomyCheck.Build(an);
                if (!gazeFace.Valid) Debug.LogWarning($"[ShadowProtocol] 전투 중 상대 보기: 얼굴 방향 기준을 못 만듦({gazeFace.Describe()}) — 끔");
            }
            if (gazeFace == null || !gazeFace.HeadFace(out Vector3 face, out _)) return;
            Vector3 to = tgt.position + up * 0.06f - eye;
            Vector3 flat = Vector3.ProjectOnPlane(to, up), faceFlat = Vector3.ProjectOnPlane(face, up);
            if (flat.sqrMagnitude < 0.04f || faceFlat.sqrMagnitude < 1e-4f) return; // 바로 위 · 아래, 또는 얼굴이 수직이면 축이 엉터리
            float wantP = Mathf.Clamp(Mathf.Atan2(Vector3.Dot(to, up), flat.magnitude) * Mathf.Rad2Deg, -35f, 35f);
            float faceP = Mathf.Asin(Mathf.Clamp(Vector3.Dot(face.normalized, up), -1f, 1f)) * Mathf.Rad2Deg;
            GazeFacePitch = faceP; GazeWantPitch = wantP;
            float err = wantP - faceP; // + = 들어야 함
            float a = err > gazeSlackDown ? err - gazeSlackDown : err < -gazeSlackUp ? err + gazeSlackUp : 0f;
            float hw = Mathf.Clamp01(hitEnv / 0.5f); // 맞는 동안: 얼굴을 GazeHitFace로(위로 지나치면 숙이는 쪽도)
            float hitFace = Mathf.Lerp(GazeHitFace, faceP, 0.25f * hw); // 3차: 맞는 정점엔 클립 숙임을 45% 남겼다가 GazeHitFace로(머리가 뻣뻣하다는 Fable 지적)
            a = Mathf.Lerp(a, hitFace - faceP, hw);
            a = Mathf.Clamp(a, -gazeMaxDrop, gazeMaxLift);
            // 클립이 매 프레임 자세를 새로 쓰므로 목표는 매번 새로 잰다. 든 각만 부드럽게 따라가 떨림을 막는다(약 0.08초)
            bool swinging = pc.Attacking; // 2027-01-01 Fable 12차: 베는 순간 클립이 고개를 빠르게 돌려 얼굴이 카메라를 봤다 → 휘두르는 동안은 보정을 바로 따라가고 윗가슴도 더 돌린다
            float follow = swinging ? 60f : hitEnv > 0.05f ? 28f : 12f; // 맞는 클립은 0.1초 만에 고개를 꺾는다(2026-12-29 짝 사진: 0.08초 따라가기로는 반만 따라감)
            gazeLift = Mathf.Lerp(gazeLift, a, Mathf.Max(1f - Mathf.Exp(-follow * dt), hw)); // 맞는 정점에서는 바로(매 프레임 클립 자세에서 새로 재므로 되먹임 없음)
            float lift = gazeLift * Mathf.Max(Mathf.SmoothStep(0f, 1f, gazeW), hw);
            Transform gc2 = upperChest != null ? upperChest : chest;
            if (Mathf.Abs(lift) >= 0.01f)
            {
                Vector3 axis = Vector3.Cross(up, faceFlat.normalized); // 얼굴 기준 오른쪽: +각 = 숙임(Rotate 규칙과 같음)
                if (neck != null && gc2 != null) { Rotate(gc2, axis, -lift * GazeChestShare); Rotate(neck, axis, -lift * GazeNeckShare); Rotate(head, axis, -lift * (1f - GazeChestShare - GazeNeckShare)); }
                else if (neck != null) { Rotate(neck, axis, -lift * 0.5f); Rotate(head, axis, -lift * 0.5f); }
                else Rotate(head, axis, -lift);
                GazeLiftNow = lift;
            }
            // 좌우: 상대 머리 쪽으로 남은 각(GazeYawSlack 넘은 몫, 62°까지)을 윗가슴 20%(15°까지, 맞은 직후 7.5°) · 목 30% · 머리 나머지로 돌린다
            if (gazeFace.HeadFace(out Vector3 fy, out _))
            {
                Vector3 fyF = Vector3.ProjectOnPlane(fy, up);
                if (fyF.sqrMagnitude > 1e-4f)
                {
                    float ye = Vector3.SignedAngle(fyF, flat, up); // + = 상대가 얼굴 오른쪽
                    float yx = Mathf.Abs(ye) > GazeYawSlack ? (Mathf.Abs(ye) - GazeYawSlack) * Mathf.Sign(ye) : 0f;
                    yx = Mathf.Clamp(yx, -GazeYawMax, GazeYawMax);
                    gazeYaw = Mathf.Lerp(gazeYaw, yx, Mathf.Max(1f - Mathf.Exp(-follow * dt), hw));
                    float yc = gazeYaw * Mathf.Max(Mathf.SmoothStep(0f, 1f, gazeW), hw);
                    if (Mathf.Abs(yc) >= 0.01f)
                    {
                        if (neck != null && gc2 != null) { float cm = swinging ? 35f : GazeYawChestMax * (1f - 0.5f * hw); float yc2 = Mathf.Clamp(yc * (swinging ? 0.45f : 0.2f), -cm, cm); Rotate(gc2, up, yc2); Rotate(neck, up, yc * GazeYawNeckShare); Rotate(head, up, yc - yc2 - yc * GazeYawNeckShare); }
                        else if (neck != null) { Rotate(neck, up, yc * 0.5f); Rotate(head, up, yc * 0.5f); }
                        else Rotate(head, up, yc);
                        GazeYawNow = yc;
                    }
                }
            }
            // 옆으로 누운 고개 세우기(2026-12-29): 맞는 클립이 고개를 어깨 쪽으로 17°까지 눕혀 턱이 옷깃에 묻혔다 → gazeRollSlack 넘은 만큼 얼굴 앞 축으로 되돌린다
            if (gazeFace.HeadFace(out Vector3 f2, out Vector3 u2))
            {
                Vector3 ff = Vector3.ProjectOnPlane(f2, up);
                if (ff.sqrMagnitude > 1e-4f)
                {
                    ff.Normalize();
                    Vector3 fr = Vector3.Cross(up, ff), uu = Vector3.ProjectOnPlane(u2, ff);
                    float roll = Mathf.Atan2(Vector3.Dot(uu, fr), Vector3.Dot(uu, up)) * Mathf.Rad2Deg; // + = 머리 꼭대기가 오른쪽 어깨로
                    float rs = Mathf.Lerp(gazeRollSlack, 9f, hw); // 3차: 맞는 동안은 옆기울기를 9°까지 남김
                    float ex = Mathf.Abs(roll) > rs ? (Mathf.Abs(roll) - rs) * Mathf.Sign(roll) : 0f;
                    gazeRoll = Mathf.Lerp(gazeRoll, ex, 1f - Mathf.Exp(-follow * dt));
                    float rc = gazeRoll * Mathf.Max(Mathf.SmoothStep(0f, 1f, gazeW), hw); // +각 회전 = 꼭대기를 왼쪽으로(Unity 왼손 규칙)
                    if (Mathf.Abs(rc) >= 0.01f)
                    {
                        if (neck != null && gc2 != null) { Rotate(gc2, ff, rc * GazeChestShare); Rotate(neck, ff, rc * GazeNeckShare); Rotate(head, ff, rc * (1f - GazeChestShare - GazeNeckShare)); }
                        else if (neck != null) { Rotate(neck, ff, rc * 0.5f); Rotate(head, ff, rc * 0.5f); }
                        else Rotate(head, ff, rc);
                        GazeRollNow = rc;
                    }
                }
            }
        }

        /// <summary>gazeRange m 안 · 몸 앞 ±100°의 깨어 있는 경비 가운데 가장 가까운 경비의 머리 뼈(교전 중인 경비를 먼저 고른다 — 막은 뒤 잠깐 교전이 풀려도 빠지지 않게). 없으면 null(보정하지 않음)</summary>
        Transform GazeTarget(Vector3 eye, Vector3 up)
        {
            GuardAI best = null; float bestD = float.MaxValue; bool bestEngaged = false;
            Vector3 fwd = Vector3.ProjectOnPlane(mover.forward, up);
            // 2026-12-29: 방금(1초 안) 친 경비가 있으면 그 경비를 본다(Office가 쳤는데 더 가까운 Vault를 보던 것)
            var pcH = PlayerCombat.Instance;
            if (pcH != null && pcH.LastHurtBy != null && Time.time - pcH.LastHurtAt < 1f)
            {
                var hg = pcH.LastHurtBy.GetComponent<GuardAI>();
                if (hg != null && !hg.IsKnockedOut && Vector3.ProjectOnPlane(hg.transform.position - mover.position, up).sqrMagnitude < gazeRange * gazeRange) best = hg;
            }
            if (best == null)
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                Vector3 d = Vector3.ProjectOnPlane(g.transform.position - mover.position, up);
                float sq = d.sqrMagnitude;
                if (sq >= gazeRange * gazeRange || sq < 0.04f || Vector3.Angle(fwd, d) > 100f) continue;
                var gc = g.GetComponent<GuardCombat>();
                bool eng = gc != null && gc.Engaged;
                if (eng == bestEngaged ? sq < bestD : eng) { best = g; bestD = sq; bestEngaged = eng; }
            }
            if (best == null) return null;
            if (best != gazeGuard)
            {
                gazeGuard = best;
                var an = best.GetComponentInChildren<Animator>();
                gazeGuardHead = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Head) : null;
            }
            return gazeGuardHead;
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

        // 고개 좌우 돌림 상한(2026-12-09 후드 재제작): 공격·구르기·점프 찌르기 클립이 순간 ±64°까지 돌려
        // 후드 자락이 꼬이며 안쪽끼리 겹친다(45°까지는 깨끗) → 가슴 기준 돌림이 무릎각을 넘으면 부드럽게 눌러 최대각에 수렴시킨다.
        [Header("고개 좌우 돌림 상한(2026-12-09)")]
        [Tooltip("여기까지는 그대로(도)")] public float headYawKnee = 45f;
        [Tooltip("가슴 기준 고개 돌림 최대(도)")] public float headYawMax = 58f;
        Transform yawChest; Vector3 headFwdLocal, chestFwdLocal, chestUpLocal; bool hasYawRef;

        void ClampHeadYaw()
        {
            if (!hasYawRef || head == null || yawChest == null || headYawMax <= headYawKnee) return;
            Vector3 cu = yawChest.rotation * chestUpLocal, cf = Vector3.ProjectOnPlane(yawChest.rotation * chestFwdLocal, cu);
            Vector3 hf = Vector3.ProjectOnPlane(head.rotation * headFwdLocal, cu);
            if (cf.sqrMagnitude < 1e-6f || hf.sqrMagnitude < 1e-6f) return;
            float yaw = Vector3.SignedAngle(cf, hf, cu), a = Mathf.Abs(yaw);
            if (a <= headYawKnee) return;
            float span = headYawMax - headYawKnee;
            float soft = headYawKnee + span * (float)System.Math.Tanh((a - headYawKnee) / span);
            float corr = (a - soft) * Mathf.Sign(yaw);
            // 목 40%·머리 60%(머리는 목 회전을 물려받아 합계 = corr)
            Quaternion q = Quaternion.AngleAxis(-corr * 0.4f, cu);
            if (neck != null) neck.rotation = q * neck.rotation;
            head.rotation = Quaternion.AngleAxis(-corr * 0.6f, cu) * head.rotation;
        }

        // ---------------- 플레이어 마무리(2026-12-08 4차 동작 검수) ----------------
        // 순서: 근육 가동 범위 보정 → 뛰어넘기 왼손 짚기 IK → 자세 튐 완화(관성 블렌드) → 발 고정·바닥 맞춤 → 발 가동 범위 보정.
        // 발 고정이 마지막이라 블렌드·보정이 발을 바닥에서 띄우거나 파묻어도 IK가 다시 붙인다.
        // 2026-12-08 5차: 발 고정 뒤 허벅지 범위(골반이 나눠 받음)·발 범위 보정 → 디딘 발 발끝 다시 붙잡기 → 보인 자세 기록(관성 블렌드 기준).
        // 2026-12-08 6차: 다시 붙잡기 앞에 발 회전 보정 필터(각가속도 상한)·바닥 뚫음 올리기, 뒤에 근육값 실측 범위 보정(비틀림·손목, 손·발 자리 유지).
        bool feetPlanted; // 12차: 이번 프레임 발 고정이 허용됐나(무릎 펴기 보정 판단)
        void FinishPlayerPose(float dt, bool lockAllowed)
        {
            feetPlanted = lockAllowed;
            popHipDropApplied = 0f;
            ClampMuscles(bodyLimits);
            VaultHandPlant();
            PopFilter(dt, PoseMode(lockAllowed));
            // 속도 맞춤이 직전 속도를 이어 가는 동안은 범위를 한 번 더 지킨다(2026-12-09: 공중 암살 끝 F211 사건에 펴지던 팔꿈치가 이어 펴져 Forearm Stretch +1.07)
            if (popGvNow > 0f) ClampMuscles(bodyLimits);
            FeetPass(dt, lockAllowed);
            SpillThighToPelvis(); // 11차: 뛰어넘기·암살 중에도(공중 암살 Left Upper Leg Front-Back −1.19 13프레임, 뛰어넘기 착지 +1.23)
            ClampMuscles(footLimits);
            RepinFeet(dt);
            // 2026-12-09: 고정이 꺼진 동안엔 RepinFeet 안의 바닥 뚫음 올리기(LiftOutOfGround)가 묻힌 발을 들며 허벅지를 다시 범위 밖으로 밀 수 있다
            // (공중 암살 착지 Left Upper Leg Front-Back −1.02 4프레임) → 붙잡힌 발이 없으니 한 번 더 나눈다
            if (!lockAllowed) SpillThighToPelvis();
            FixMeasuredLimits(dt);
            PopFilterLate();
            // 2026-12-14: 튐 거르기·발 처리 뒤 팔이 상한보다 6~8° 더 벌어진 채 남았고(달리기 비율 0.4~0.5에서 32~34°), 앞 보정은 비율 0.15~0.35에서
            // 서서히 빠져 팔을 뒤로 흔든 비율 0.25~0.30 프레임엔 절반만 들었다(옆으로 37~41°, 조작 19단계 F626·F632).
            // → 마무리에서 5° 넉넉한 상한을 비율 0.10~0.25에서 다 넣어 한 번 더. 앞 보정(26°)을 0.25부터 다 넣으면 뒤로 흔든 손이 허벅지 바깥에 붙어
            //   손 파고듦이 4→17프레임으로 늘었다. 웅크렸을 땐 넣지 않는다(웅크려 걷기 손 파고듦 7→51프레임, 그 시험엔 팔 벌어짐이 원래 없었다).
            // 2026-12-14 사진 검수 2차: 주먹을 뻗는 오른팔은 뺀다(위로 뻗은 팔을 옆으로 벌린 팔로 보고 아래로 접었다 — CharacterProceduralPose.Combat.cs punchArmW)
            // 2026-12-16: +5° → +3°. 원 그리며 달리기 F954에 31°로 자른 팔이 시험이 재는 순간 32.6°(몸이 도는 중)였다. 이 상한 때문에 손이 허벅지에 붙는 프레임은 맨 끝 ClearHandsFromThighs가 민다
            if (armClampNow > 0f) ClampArmSpread(mover.forward, armClampNow + 3f, 1f - crouch, 0.10f, 0.25f, 1f - punchArmW);
            // 2026-12-16 정확한 2단: 위 상한은 정면 평면 밖으로도 돌려(축 = 정면 투영 × 몸 아래 방향, 몸이 기울면 정면 축이 아님) 팔이 앞뒤로 많이 나간
            // 프레임(비율 0.29, 원 그리며 달리기 F955)엔 정면 각이 29°까지 못 줄고 33.9°로 남았다(진단 DebugArm). 정면 축으로만 돌리면 앞뒤 성분이 그대로라 같은 식으로 정확히 맞춘다.
            dbgArmPre = DbgAbd();
            if (armClampNow > 0f) ClampArmSpreadExact(mover.forward, armClampNow + 3f, 1f - crouch, 0.10f, 0.25f, 1f - punchArmW);
            dbgArmExact = DbgAbd();
            RestoreClipLegsWhenTumbling();
            ApplyRelaxedHands(); ApplyCrouchHands(); ApplyPlayerFists(dt); ClearHandsFromThighs(); DbgArmAfterFinish(); // 2026-12-21 웅크린 손 반쯤 쥐기(전투 주먹·칼 쥐기가 그 위를 덮는다) // 2026-12-16 손-허벅지 겹침 방지(주먹 쥔 뒤 손 모양으로). 2026-12-14: 전투 중 주먹 쥐기·칼 쥐기(손가락은 관성 블렌드 대상이 아니라 맨 끝에)
            RecordPunchGap(); // 주먹이 겨냥점에 왔는지(PlayerCombat의 맞음 확인용)
            PopRecordFinal();
        }
        /// <summary>
        /// 해부학 지킴이(AnatomyLimiter, 실행 순서 900) 뒤 휘두르는 발 높이 되살리기(2026-12-13 발 미끄러짐).
        /// 지킴이는 몸 안쪽으로 넘어간 허벅지(앉은 자세에서 180° 뒤돌아 출발할 때 40~52°)를 바깥으로 돌려 세우는데,
        /// 다리가 곧게 서면서 발 보정이 3~8cm 들어 둔 휘두르는 발이 바닥 아래로 3~9cm 내려가 바닥을 긁으며 끌렸다
        /// (웅크려 걷기 [짧게 출발2] F976~980, 디딘 발 미끄러짐 최악 6.11). 지킴이는 바닥을 모르므로, 고정되지 않은 발만
        /// 지킴이 전 높이까지(그리고 바닥 위까지만) 무릎을 굽혀 되올린다. 디딘 발과 수평 위치·발 회전은 건드리지 않는다.
        /// </summary>
        public void KeepSwingFeetAfterAnatomy(Vector3 lBefore, Vector3 rBefore)
        {
            if (player == null || mover == null) return;
            foreach (var f in new[] { lLock, rLock })
            {
                if (f == null || f.foot == null || f.locked) continue;
                float before = (f == lLock ? lBefore : rBefore).y;
                Vector3 now = f.foot.position;
                float drop = before - now.y;
                if (drop < 0.002f) continue;
                Quaternion r = f.foot.rotation;
                LegIK(f.up, f.low, f.foot, new Vector3(now.x, before, now.z), 1f);
                f.foot.rotation = r;
            }
        }
        public Transform LeftFootBone => lLock != null ? lLock.foot : null;
        public Transform RightFootBone => rLock != null ? rLock.foot : null;

        // ---------------- 근육값 실측 범위 보정(2026-12-08 6차, 플레이어) ----------------
        // 남은 범위 넘음 대부분이 비틀림 근육이었다(전투: Right Upper Leg Twist +2.04, Right Arm Twist +1.52, Left Forearm Twist −1.48,
        // Right Foot Twist −1.19 49~63프레임, 공중 암살 Right Forearm Twist −1.50 50프레임, 뛰어넘기 Hand In-Out +1.36~1.40).
        // 아바타 비틀림 분배(humanDescription armTwist·foreArmTwist·upperLegTwist·legTwist = 0.5, 모델 meta 실측)는 한 비틀림 근육을
        // 부모 뼈와 자식 뼈에 반씩 싣는다 → 한 뼈의 축 회전으로 재는 ClampMuscles(4차)·발 범위 보정은 Unity가 읽는 값과 달랐다
        // (발 범위 보정이 0.97에서 자르는데도 측정은 −1.19). 분배 계수를 추정해 식을 세우는 대신, 측정 도구와 똑같이
        // HumanPoseHandler.GetHumanPose로 실제 근육값을 읽고, 넘은 사슬만 "끝 뼈(손·발)의 월드 위치·회전을 그대로 두는" 두 가지 움직임으로 되돌린다:
        //   ① 돌림(swivel): 위 뼈를 어깨/엉덩관절→손목/발목 축으로 돌림 — 팔꿈치·무릎 방향이 바뀜(위팔·허벅지 비틀림)
        //   ② 가운데 비틀기: 아래팔/정강이를 제 축으로 돌림 — 손목·발 방향은 그대로(아래팔·정강이·발 비틀림을 위·아래로 다시 나눔)
        // 두 움직임마다 근육 변화를 한 번씩 재(유한 차분) 2×2 최소제곱으로 각을 구한다. 칼 쥔 손목 방향(손 월드 회전)·디딘 발 자리는 그대로다.
        // 손목 꺾임(Hand Down-Up·In-Out)은 손을 그 근육 축으로 되돌린다(손 방향이 넘친 만큼만 바뀜).
        // 왜 5차 전투에서 늘었나: 4차 관성 블렌드가 공격·막기마다 다시 걸려 동작 폭을 얼렸던 것을 5차에 풀어 동작 폭이 돌아왔고(같은 클립 구간이 더 크게 보임),
        // 5차의 "놓는 중에도 다리를 끝까지 펴기(legPinExtend)"가 칼 런지에서 다리를 펴 허벅지 비틀림을 뒤집었다(F209~210, 위 FeetPass에서 고침).
        [Header("근육값 실측 범위 보정(2026-12-08 6차)")]
        public bool measuredLimitFix = true;
        [Tooltip("실측 보정이 한 프레임에 돌릴 수 있는 최대 각(도)")]
        public float measuredFixMaxDeg = 40f;
        [Tooltip("두 번 풀기를 합친 실측 보정 각 상한(도, 8차)")]
        public float measuredFixMaxTotal = 80f;

        class LimitChain
        {
            public Transform a, b, c;     // 위 뼈, 가운데 뼈, 끝 뼈(끝 뼈의 월드 회전·위치는 유지)
            public int[] mi;              // 이 사슬의 근육 번호(HumanTrait)
            public bool hand;             // 손목 사슬: 움직임 = 손을 두 근육 축(손 기준)으로 돌림
            public Vector3 ax0, ax1;
            public float[] m0 = new float[4], j0 = new float[4], j1 = new float[4], j2 = new float[4];
            public bool k2;               // 11차: 세 번째 움직임(끝 뼈를 가운데 뼈 축으로 돌림 — 손·발 방향이 바뀜, 벌점)
            public Quaternion sa, sb, sc;
            public bool active;
            // 2026-12-08 7차: 이번 프레임 풀어 낸 보정 각(목표)·실제로 쓴 보정 각·그 각속도(SmoothDamp)
            public float want0, want1, x0, x1, v0, v1;
            public float want2, x2, v2;
            public int free = -1;          // 이번 프레임 보정에서 뺀 근육(mi 번호, −1 = 없음): 목표도 붙잡기 가중도 0
        }
        LimitChain[] limitLimbs, limitHands;
        HumanPoseHandler limitHph;
        HumanPose limitPose;

        void InitMeasuredLimits()
        {
            if (!measuredLimitFix || animator == null || animator.avatar == null || !animator.avatar.isHuman) return;
            try { limitHph = new HumanPoseHandler(animator.avatar, animator.transform); }
            catch (System.Exception ex) { Debug.LogWarning("[ShadowProtocol] 근육 실측 준비 실패: " + ex.Message); limitHph = null; return; }
            int Mi(string n) => System.Array.IndexOf(HumanTrait.MuscleName, n);
            var limbs = new System.Collections.Generic.List<LimitChain>();
            var hands = new System.Collections.Generic.List<LimitChain>();
            foreach (var s in new[] { "Left", "Right" })
            {
                bool L = s == "Left";
                limbs.Add(new LimitChain { a = L ? lUpperArm : rUpperArm, b = L ? lLowerArm : rLowerArm, c = L ? lHand : rHand, k2 = true,
                                           mi = new[] { Mi($"{s} Arm Twist In-Out"), Mi($"{s} Forearm Twist In-Out") } });
                limbs.Add(new LimitChain { a = L ? lUpperLeg : rUpperLeg, b = L ? lLowerLeg : rLowerLeg, c = L ? lFoot : rFoot, k2 = true,
                                           // 11차: 허벅지 안팎도(공중 암살 Right Upper Leg In-Out +1.26 — 돌림이 바꾸는 근육, 띠 밖이면 가중 0.15로 그대로)
                                           mi = new[] { Mi($"{s} Upper Leg Twist In-Out"), Mi($"{s} Lower Leg Twist In-Out"), Mi($"{s} Foot Twist In-Out"), Mi($"{s} Upper Leg In-Out") } });
                MuscleLimit du = null, io = null;
                foreach (var m in bodyLimits) { if (m.name == $"{s} Hand Down-Up") du = m; else if (m.name == $"{s} Hand In-Out") io = m; }
                if (du != null && io != null)
                    // 11차: 아래팔 비틀림도 함께 본다 — 손목 보정이 손을 최대 40°쯤 돌리며 팔 사슬이 들여 놓은 Forearm Twist를 다시 넘겼다
                    // (뛰어넘기 F106~113 Right Forearm Twist −1.39: 팔 사슬 풀기 뒤엔 한계 안, 측정은 넘음). 띠 밖이면 가중 0.15로 되도록 그대로 둔다
                    hands.Add(new LimitChain { c = du.bone, hand = true, ax0 = du.axis, ax1 = io.axis, mi = new[] { Mi($"{s} Hand Down-Up"), Mi($"{s} Hand In-Out"), Mi($"{s} Forearm Twist In-Out") } });
                // 11차: 발목도 손목처럼 — 발을 Foot Up-Down·Foot Twist 축으로 돌린다(발목 자리 그대로). 발 범위 보정(ClampMuscles, 한 뼈 측정)이
                // 0.97에서 잘라도 실측은 1.03~1.07(뛰어넘기 Right Foot Up-Down +1.04 3프레임, 경사로 Left Foot Up-Down −1.03, 전투 Left Foot Twist +1.07)
                MuscleLimit fu = null, ft = null;
                foreach (var m in footLimits) { if (m.name == $"{s} Foot Up-Down") fu = m; else if (m.name == $"{s} Foot Twist In-Out") ft = m; }
                if (fu != null && ft != null && fu.bone == ft.bone)
                    hands.Add(new LimitChain { c = fu.bone, hand = true, ax0 = fu.axis, ax1 = ft.axis, mi = new[] { Mi($"{s} Foot Up-Down"), Mi($"{s} Foot Twist In-Out"), Mi($"{s} Lower Leg Twist In-Out") } });
            }
            limbs.RemoveAll(c => c.a == null || c.b == null || c.c == null || System.Array.IndexOf(c.mi, -1) >= 0);
            hands.RemoveAll(c => c.c == null || System.Array.IndexOf(c.mi, -1) >= 0);
            limitLimbs = limbs.ToArray();
            limitHands = hands.ToArray();
            kneeMi = new[] { Mi("Left Lower Leg Stretch"), Mi("Right Lower Leg Stretch") };
        }
        int[] kneeMi;
        readonly float[] kneeE = new float[2];

        // ---------------- 무릎 뒤로 꺾임(2026-12-08 11차) ----------------
        // 전투 칼 런지(F207~209·F335~337·F366~369) Left Lower Leg Stretch +1.05~1.09 — 클립의 뒷다리가 곧게 편 것보다 더 뒤로 꺾여 있다
        // (6차부터 늘 10~11프레임). 돌림·비틀기(사슬 움직임)는 무릎 각을 못 바꾼다 → 넘은 만큼 무릎을 굽히고 허벅지를 돌려 발목 자리를 되돌린다
        // (곧은 다리 근처라 몇 도 굽혀도 엉덩관절↔발목 거리는 1mm 안쪽으로 바뀜). 굽힘 각은 근육값의 연속 함수(부드러운 한계)라 상태 없이 이어진다.
        // 무릎 근육은 사슬 움직임으로 안 바뀌므로 사슬 풀기 뒤 마지막으로 읽은 값을 그대로 쓴다. 넘은 다리가 있을 때만 GetHumanPose 한 번 더(굽힘 기울기).
        bool FixKneeHyper(bool allowUnbend)
        {
            if (kneeMi == null || limitPose.muscles == null || kneeMi[0] < 0 || kneeMi[1] < 0) return false;
            float lim = muscleLimit, band = Mathf.Clamp(muscleSoftBand, 0f, lim * 0.5f);
            var m = limitPose.muscles;
            bool any = false;
            var e = kneeE;
            // 12차: 반대쪽(무릎을 끝까지 넘게 굽힘, 공중 암살 Right Lower Leg Stretch −1.03)은 발을 디디지 않을 때만 편다 — 펴면 엉덩관절↔발목 거리가 늘어 디딘 발이 움직인다
            for (int i = 0; i < 2; i++)
            {
                float v = m[kneeMi[i]];
                e[i] = v > lim - band || (allowUnbend && v < -(lim - band)) ? SoftLimit(v, lim, band) - v : 0f;
                if (Mathf.Abs(e[i]) > 1e-4f) any = true;
            }
            if (!any) return false;
            Transform[] ups = { lUpperLeg, rUpperLeg }, lows = { lLowerLeg, rLowerLeg }, feet = { lFoot, rFoot };
            Quaternion[] su = new Quaternion[2], sl = new Quaternion[2], sf = new Quaternion[2];
            float[] s0 = { m[kneeMi[0]], m[kneeMi[1]] };
            const float D = 5f;
            for (int i = 0; i < 2; i++)
            {
                if (Mathf.Abs(e[i]) <= 1e-4f || ups[i] == null || lows[i] == null || feet[i] == null) continue;
                su[i] = ups[i].localRotation; sl[i] = lows[i].localRotation; sf[i] = feet[i].localRotation;
                Vector3 hinge = ups[i].rotation * (i == 0 ? lKneeAxisLocal : rKneeAxisLocal);
                lows[i].rotation = Quaternion.AngleAxis(D, hinge) * lows[i].rotation;
            }
            var m2 = ReadMuscles();
            for (int i = 0; i < 2; i++)
            {
                if (Mathf.Abs(e[i]) <= 1e-4f || ups[i] == null || lows[i] == null || feet[i] == null) continue;
                float j = (m2[kneeMi[i]] - s0[i]) / D;
                ups[i].localRotation = su[i]; lows[i].localRotation = sl[i]; feet[i].localRotation = sf[i];
                if (Mathf.Abs(j) < 1e-4f) continue;
                float deg = Mathf.Clamp(e[i] / j, -30f, 30f);
                Vector3 pa = ups[i].position, ank = feet[i].position;
                Quaternion fr = feet[i].rotation;
                Vector3 hinge = ups[i].rotation * (i == 0 ? lKneeAxisLocal : rKneeAxisLocal);
                lows[i].rotation = Quaternion.AngleAxis(deg, hinge) * lows[i].rotation;
                Vector3 cur = feet[i].position - pa;
                if (cur.sqrMagnitude > 1e-8f) ups[i].rotation = Quaternion.FromToRotation(cur, ank - pa) * ups[i].rotation;
                feet[i].rotation = fr;
            }
            return true; // 굽혔든 아니든 굽힘 기울기를 재느라 다시 읽었으니 손목은 새로 읽게
        }

        void FixMeasuredLimits(float dt)
        {
            if (!measuredLimitFix || limitHph == null || !clampMuscles) return;
            // 평소(넘은 곳 없음)에는 한 프레임에 GetHumanPose 한 번. 팔 돌림이 손목 근육값도 바꾸므로 팔·다리를 고쳤으면 손목은 다시 읽는다
            bool moved = SolveLimitChains(limitLimbs, false, dt);
            moved |= FixKneeHyper(!feetPlanted);
            SolveLimitChains(limitHands, !moved && limitLimbs != null && limitLimbs.Length > 0, dt);
        }

        // ---------------- 부드러운 한계(2026-12-08 7차) ----------------
        // 6차 전투 "보정이 만든 뼈 튐" 전투 기본 105→140, 선공 109→155(RightUpperArm 회전 62건, RightHand 위치 40·회전 37건).
        // 근거(전투 선공 events): F72 Right Arm Down-Up 0.22→−0.54 한 프레임(뼈 36.8°/프레임, 클립 4.8°), F76~F85 Right Arm Twist −0.98→+0.97→−0.81
        // (8프레임 안에 한계에서 한계로), F82~83 RightUpperArm 71.6·82.0°/프레임, Right Hand In-Out −0.86→+0.28 — 모두 "보정".
        // 6차 실측 보정은 넘은 프레임에만 한계까지 딱 잘라(최대 40°×2번) 돌렸다: 한계에 닿는 순간·떨어지는 순간 보정 각이 0↔수십 도로 바뀌고,
        // 돌림(swivel)은 팔꿈치 방향(Arm Down-Up·Front-Back)까지 바꾼다. → ① 목표를 한계의 (1 − 띠)부터 tanh로 한계에 수렴하는 연속 곡선으로,
        // ② 풀어 낸 보정 각을 프레임 사이에 SmoothDamp(measuredFixSmooth초)로 따라가 각속도가 이어지게(넘은 곳이 없어지면 같은 곡선으로 0으로).
        [Tooltip("부드러운 한계 띠(근육값): 한계 − 띠부터 tanh로 한계에 수렴(7차)")]
        public float muscleSoftBand = 0.08f;
        [Tooltip("실측 보정 각을 따라가는 시간(초, SmoothDamp, 7차)")]
        public float measuredFixSmooth = 0.04f;
        [Tooltip("실측 보정 각의 최대 각속도(도/초, 7차)")]
        public float measuredFixMaxSpeed = 900f;

        /// <summary>|x| ≤ lim − band는 그대로, 그 밖은 lim에 수렴(기울기 연속, 넘지 않음)</summary>
        static float SoftLimit(float x, float lim, float band)
        {
            if (band <= 1e-5f) return Mathf.Clamp(x, -lim, lim);
            float k = lim - band, ax = Mathf.Abs(x);
            if (ax <= k) return x;
            return Mathf.Sign(x) * (k + band * (float)System.Math.Tanh((ax - k) / band));
        }

        /// <summary>lo(음수)~hi(양수) 비대칭 부드러운 한계(각도). bandLo·bandHi는 양수</summary>
        static float SoftLimit2(float x, float lo, float hi, float bandLo, float bandHi)
        {
            float kh = hi - bandHi, kl = lo + bandLo;
            if (kh <= kl) return Mathf.Clamp(x, lo, hi);
            if (x > kh) return bandHi <= 1e-5f ? Mathf.Min(x, hi) : kh + bandHi * (float)System.Math.Tanh((x - kh) / bandHi);
            if (x < kl) return bandLo <= 1e-5f ? Mathf.Max(x, lo) : kl - bandLo * (float)System.Math.Tanh((kl - x) / bandLo);
            return x;
        }

        /// <summary>보정 각 따라가기(8차): 목표가 같은 부호로 더 크면 즉시(범위 넘지 않게), 아니면 SmoothDamp로 천천히 뺀다</summary>
        float FollowFix(float x, float want, ref float vel, float sm, float dt)
        {
            if (Mathf.Abs(want) >= Mathf.Abs(x) && (x == 0f || Mathf.Sign(want) == Mathf.Sign(x)))
            {
                vel = dt > 1e-5f ? (want - x) / dt : 0f;
                vel = Mathf.Clamp(vel, -measuredFixMaxSpeed, measuredFixMaxSpeed);
                return want;
            }
            return Mathf.SmoothDamp(x, want, ref vel, sm, measuredFixMaxSpeed, dt);
        }

        float[] ReadMuscles()
        {
            limitHph.GetHumanPose(ref limitPose);
            return limitPose.muscles;
        }

        void SaveChain(LimitChain ch)
        {
            if (ch.a != null) ch.sa = ch.a.localRotation;
            if (ch.b != null) ch.sb = ch.b.localRotation;
            ch.sc = ch.c.localRotation;
        }

        void RestoreChain(LimitChain ch)
        {
            if (ch.a != null) ch.a.localRotation = ch.sa;
            if (ch.b != null) ch.b.localRotation = ch.sb;
            ch.c.localRotation = ch.sc;
        }

        /// <summary>움직임 k(0 = 돌림/손목 축0, 1 = 가운데 비틀기/손목 축1)를 deg만큼. 팔·다리는 끝 뼈의 월드 회전을 되돌려 둔다(위치는 축 위라 그대로)</summary>
        static void ChainMove(LimitChain ch, int k, float deg)
        {
            if (Mathf.Abs(deg) < 1e-4f) return;
            if (ch.hand)
            {
                Vector3 hx = ch.c.rotation * (k == 0 ? ch.ax0 : ch.ax1);
                ch.c.rotation = Quaternion.AngleAxis(deg, hx) * ch.c.rotation;
                return;
            }
            if (k == 2)
            {
                // 끝 뼈(손·발)를 가운데 뼈(아래팔·정강이) 축으로 돌림 — 손목·발목 자리는 그대로, 손·발 방향만
                Vector3 bx = ch.c.position - ch.b.position;
                if (bx.sqrMagnitude < 1e-6f) return;
                ch.c.rotation = Quaternion.AngleAxis(deg, bx.normalized) * ch.c.rotation;
                return;
            }
            Quaternion cr = ch.c.rotation;
            Transform pivot = k == 0 ? ch.a : ch.b;
            Vector3 ax = ch.c.position - pivot.position;
            if (ax.sqrMagnitude < 1e-4f) return;
            pivot.rotation = Quaternion.AngleAxis(deg, ax.normalized) * pivot.rotation;
            ch.c.rotation = cr;
        }

        /// <summary>넘은 사슬을 고친다. reuse = 방금 읽은 근육값(limitPose)을 그대로 씀. 돌려주는 값 = 무언가 움직였나</summary>
        bool SolveLimitChains(LimitChain[] list, bool reuse, float dt)
        {
            if (list == null || list.Length == 0) return false;
            float lim = muscleLimit, band = Mathf.Clamp(muscleSoftBand, 0f, lim * 0.5f);
            var m = reuse && limitPose.muscles != null ? limitPose.muscles : ReadMuscles();
            bool any = false, busy = false;
            foreach (var ch in list)
            {
                ch.active = false;
                ch.free = StabArmFree && ch.a == rUpperArm ? 0 : -1;
                // 7차: 부드러운 띠(한계 − band)에 들어온 사슬부터 다룬다 — 한계에 닿는 순간 갑자기 걸리지 않게
                for (int i = 0; i < ch.mi.Length; i++) { ch.m0[i] = m[ch.mi[i]]; if (i != ch.free && Mathf.Abs(ch.m0[i]) > lim - band + 0.002f) ch.active = true; }
                ch.want0 = 0f; ch.want1 = 0f; ch.want2 = 0f;
                any |= ch.active;
                busy |= ch.active || Mathf.Abs(ch.x0) > 0.01f || Mathf.Abs(ch.x1) > 0.01f || Mathf.Abs(ch.v0) > 0.5f || Mathf.Abs(ch.v1) > 0.5f
                     || Mathf.Abs(ch.x2) > 0.01f || Mathf.Abs(ch.v2) > 0.5f;
            }
            if (!busy) return false;
            if (any)
            {
                // 유한 차분: 띠에 든 사슬들을 같이 움직여 한 번에 잰다(사슬끼리는 서로의 근육값을 바꾸지 않음)
                const float D = 5f;
                for (int k = 0; k < 3; k++)
                {
                    bool anyK = false;
                    foreach (var ch in list) if (ch.active && (k < 2 || ch.k2)) { SaveChain(ch); ChainMove(ch, k, D); anyK = true; }
                    if (!anyK) continue;
                    m = ReadMuscles();
                    foreach (var ch in list)
                    {
                        if (!ch.active || (k == 2 && !ch.k2)) continue;
                        var j = k == 0 ? ch.j0 : k == 1 ? ch.j1 : ch.j2;
                        for (int i = 0; i < ch.mi.Length; i++) j[i] = (m[ch.mi[i]] - ch.m0[i]) / D;
                        RestoreChain(ch);
                    }
                }
                foreach (var ch in list)
                {
                    if (!ch.active) continue;
                    if (SolveChainStep(ch, ch.m0, lim, band, out float s0, out float s1, out float s2)) { ch.want0 = s0; ch.want1 = s1; ch.want2 = s2; }
                }
            }
            // 보정 각은 프레임 사이에 SmoothDamp로 이어서 쓴다(띠를 벗어나면 목표 0으로 같은 곡선). 비틀림 근육은 각도에 거의 선형이라
            // 한 번 풀어 낸 값으로 충분 — 6차의 "다시 읽어 두 번째 풀기"(GetHumanPose 1번 더)는 뺐다
            bool moved = false;
            float sm = Mathf.Max(0.005f, measuredFixSmooth);
            foreach (var ch in list)
            {
                // 8차: 7차는 늘어나는 보정도 SmoothDamp(0.04초)로 늦게 따라가 그동안 근육값이 한계를 넘었다(범위 넘음 6차→7차 전투 16→85·17→100, 조작 10→62).
                // 목표(부드러운 한계 곡선 위 값)는 근육값의 연속 함수라 늘어날 때는 바로 따라가도 튀지 않는다 → 늘어날 때(같은 부호로 더 큼)는 즉시, 줄어들 때만 SmoothDamp.
                ch.x0 = FollowFix(ch.x0, ch.want0, ref ch.v0, sm, dt);
                ch.x1 = FollowFix(ch.x1, ch.want1, ref ch.v1, sm, dt);
                ch.x2 = ch.k2 ? FollowFix(ch.x2, ch.want2, ref ch.v2, sm, dt) : 0f;
                if (Mathf.Abs(ch.x0) < 1e-3f && Mathf.Abs(ch.x1) < 1e-3f && Mathf.Abs(ch.x2) < 1e-3f) continue;
                ChainMove(ch, 0, ch.x0);
                ChainMove(ch, 1, ch.x1);
                if (ch.k2) ChainMove(ch, 2, ch.x2);
                moved = true;
            }
            // 8차: 두 번째 풀기 되살림. 띠 밖 근육을 "그대로" 붙잡는 가중(0.15) 때문에 한 번 풀기로는 넘은 양의 일부만 들어가
            // 7차부터 비틀림이 다시 넘었다(8차 전투 Right Upper Leg Twist +1.37·Right Arm Twist +1.18·Left Forearm Twist −1.16,
            // 공중 암살 Right Forearm Twist −1.19 46프레임 — 6차는 다시 읽어 한 번 더 풀어 이 근육들이 남지 않았다).
            // 다시 읽은 값의 남은 차이(부드러운 한계 − 근육값)는 근육값의 연속 함수라, 같은 야코비안으로 바로 더해도 튀지 않는다.
            // 더한 각은 보정 상태(x)에도 넣어 다음 프레임에 줄어들 때 SmoothDamp로 이어지게 한다.
            for (int pass = 0; pass < 2 && any && moved; pass++)
            {
                bool still = false;
                m = ReadMuscles();
                foreach (var ch in list)
                {
                    if (!ch.active) continue;
                    bool over = false;
                    for (int i = 0; i < ch.mi.Length; i++) { ch.m0[i] = m[ch.mi[i]]; if (i != ch.free && Mathf.Abs(ch.m0[i]) > lim - band + 0.002f) over = true; }
                    if (!over || !SolveChainStep(ch, ch.m0, lim, band, out float d0, out float d1, out float d2)) continue;
                    still = true;
                    // 합친 상한은 6차와 같게(한 번 풀기 40° × 2번). 8차 첫 시험은 합친 상한도 40°로 둬 전투 F90~98 Right Upper Leg Twist가
                    // 6차(1.02)와 달리 1.35에 그대로 남았다(두 번째 풀기 전후 값이 같음 = 상한에 걸림)
                    d0 = Mathf.Clamp(d0, -measuredFixMaxTotal - ch.x0, measuredFixMaxTotal - ch.x0);
                    d1 = Mathf.Clamp(d1, -measuredFixMaxTotal - ch.x1, measuredFixMaxTotal - ch.x1);
                    d2 = Mathf.Clamp(d2, -measuredFixMaxTotal - ch.x2, measuredFixMaxTotal - ch.x2);
                    ChainMove(ch, 0, d0); ChainMove(ch, 1, d1);
                    if (ch.k2) { ChainMove(ch, 2, d2); ch.x2 += d2; }
                    ch.x0 += d0; ch.x1 += d1;
                }
                if (!still) break; // 모두 띠 안 — 더 읽지 않음
            }
            return moved || any; // 유한 차분으로 다시 읽었으면(limitPose가 흔든 자세 값) 손목은 새로 읽게
        }

        [Tooltip("세 번째 움직임(손·발 방향을 바꾸는 돌림) 벌점 — 클수록 두 움직임으로 안 될 때만 쓴다(11차)")]
        public float limitEndRotCost = 1f;

        /// <summary>한 사슬의 정규방정식(움직임 2개, k2면 3개): 목표 = 부드러운 한계 곡선 위 값(가중 1), 띠 밖 근육은 되도록 그대로(가중 0.15).
        /// 세 번째 움직임은 손·발 방향을 바꾸므로 벌점(limitEndRotCost × 자기 대각)을 더해 앞의 두 움직임으로 모자랄 때 주로 쓴다. 각(도)을 돌려줌</summary>
        bool SolveChainStep(LimitChain ch, float[] mv, float lim, float band, out float w0, out float w1, out float w2)
        {
            w0 = 0f; w1 = 0f; w2 = 0f;
            float a00 = 1e-6f, a01 = 0f, a02 = 0f, a11 = 1e-6f, a12 = 0f, a22 = 1e-6f, g0 = 0f, g1 = 0f, g2 = 0f;
            for (int i = 0; i < ch.mi.Length; i++)
            {
                if (i == ch.free) continue; // 뺀 근육: 넘어도 맞추지 않고 붙잡지도 않는다
                float e = SoftLimit(mv[i], lim, band) - mv[i];
                float w = Mathf.Abs(e) > 1e-5f ? 1f : 0.15f;
                float x0 = ch.j0[i], x1 = ch.j1[i], x2 = ch.k2 ? ch.j2[i] : 0f;
                a00 += w * x0 * x0; a01 += w * x0 * x1; a02 += w * x0 * x2;
                a11 += w * x1 * x1; a12 += w * x1 * x2; a22 += w * x2 * x2;
                g0 += w * x0 * e; g1 += w * x1 * e; g2 += w * x2 * e;
            }
            float reg = (a00 + a11) * 1e-3f;
            a00 += reg; a11 += reg;
            if (!ch.k2) { a02 = 0f; a12 = 0f; a22 = 1f; g2 = 0f; }
            else a22 += a22 * Mathf.Max(0f, limitEndRotCost) + reg;
            // 3×3 대칭 — 크라메르
            float c00 = a11 * a22 - a12 * a12, c01 = a02 * a12 - a01 * a22, c02 = a01 * a12 - a02 * a11;
            float det = a00 * c00 + a01 * c01 + a02 * c02;
            if (Mathf.Abs(det) < 1e-15f) return false;
            float c11 = a00 * a22 - a02 * a02, c12 = a01 * a02 - a00 * a12, c22 = a00 * a11 - a01 * a01;
            w0 = Mathf.Clamp((c00 * g0 + c01 * g1 + c02 * g2) / det, -measuredFixMaxDeg, measuredFixMaxDeg);
            w1 = Mathf.Clamp((c01 * g0 + c11 * g1 + c12 * g2) / det, -measuredFixMaxDeg, measuredFixMaxDeg);
            w2 = ch.k2 ? Mathf.Clamp((c02 * g0 + c12 * g1 + c22 * g2) / det, -measuredFixMaxDeg, measuredFixMaxDeg) : 0f;
            return true;
        }

        // ---------------- 근육 가동 범위 보정 ----------------
        // 2026-12-08 4차: 동작 검수(MotionAuditRecorder) 모든 프레임에서 엄지 첫 마디(Thumb 1 Stretched)가 −2.12/−2.05로 범위 밖이었다.
        // 원인: GHOST-7 클립(VARCO)의 엄지는 모델 바인드 자세 그대로인데, 자동 생성 아바타의 엄지 근육 0점·범위(HumanTrait 기본)로 재면
        // 그 자세가 한계의 2배 넘게 꺾인 것으로 읽힌다(상체 마스크는 손가락을 포함 — 빌더 412줄은 손가락을 켠다, 마스크 문제 아님).
        // 그 밖에 전투 클립의 어깨(Shoulder Front-Back −2.2), 칼 쥔 손가락 가운데 마디(−1.2), 뛰어넘기 클립의 손가락 벌림(+2.4)·손목(+1.6),
        // 뛰어넘기 상체 세우기 뒤 윗가슴(−1.98)도 범위를 넘었다.
        // → 시작할 때 아바타로 각 근육의 0점 자세·±1 자세를 실제로 만들어(HumanPoseHandler.SetHumanPose) 근육 축과 한계각을 재 두고,
        //   매 프레임 뼈의 그 축 회전각이 한계를 넘으면 넘는 만큼만 되돌린다. 넘친 만큼은 이웃 마디가 받아(가운데 마디 → 첫 마디,
        //   윗가슴 → 가슴 → 척추, 머리 → 목) 손끝·머리 방향은 거의 그대로, 어깨(쇄골)는 위팔이 받아 팔 방향을 유지한다.
        //   비틀림 근육(Arm/Forearm/Upper Leg/Lower Leg Twist)은 두 뼈에 나눠 실리는 계산이라 한 뼈로 잴 수 없어 넣지 않았고(6차: FixMeasuredLimits가 실측값으로 다룸),
        //   다리(허벅지·무릎)는 발 고정 IK가 바닥 접촉을 맡으므로 무릎 펴짐 상한(LegIK)으로만 다룬다.
        [Header("근육 가동 범위 보정(2026-12-08 4차, 플레이어)")]
        public bool clampMuscles = true;
        [Tooltip("엄지 첫 마디를 둘 한계 비율(1 = 아바타 한계). 바인드 자세 엄지가 한계의 2.1배라 자연스러운 안쪽까지 들인다")]
        public float thumbLimit = 0.85f;
        [Tooltip("그 밖 근육의 한계 비율(측정 도구 판정 1.02보다 안쪽)")]
        public float muscleLimit = 0.97f;

        class MuscleLimit
        {
            public string name;             // 근육 이름(실측 보정이 손목 축을 찾을 때)
            public Transform bone, spillTo; // spillTo: 넘친 만큼을 받을 뼈(부모 = 같은 축으로 더 굽힘, 자식 = 월드 방향 유지)
            public bool spillToChild;
            public Quaternion zero;         // 모든 근육 0일 때 로컬 회전
            public Vector3 axis;            // 0점 자세 기준 근육 축(+1 쪽이 +각)
            public float aPos, aNeg;        // +1·−1에서의 각(도, aNeg < 0)
            public float lim;
            public int fingerFlag;          // 0 아직 안 봄, 1 손가락 근육, 2 아님
        }
        MuscleLimit[] bodyLimits = new MuscleLimit[0], footLimits = new MuscleLimit[0], thighLimits = new MuscleLimit[0];

        // (근육 이름, 넘친 몫 받는 곳 0 = 없음 1 = 부모 2 = 자식). 자식 쪽 근육을 먼저 둬서 부모가 받은 몫까지 다시 검사한다.
        static readonly (string name, int spill)[] BodyMuscleList = BuildBodyMuscleList();
        static readonly string[] FootMuscleList = { "Left Foot Up-Down", "Left Foot Twist In-Out", "Right Foot Up-Down", "Right Foot Twist In-Out" };
        static readonly string[] ThighMuscleList = { "Left Upper Leg Front-Back", "Right Upper Leg Front-Back" };

        // ---------------- 허벅지 앞뒤 범위: 골반이 나눠 받기(2026-12-08 5차) ----------------
        // 남은 범위 넘음 1위: 걷기·달리기에서 뒤로 뻗은 디딘 다리의 Upper Leg Front-Back +1.3(조작 48·47프레임, 경사로 19·10). 클립 자체가 넘고
        // (4차 전에도 +1.37~+1.45), 그 순간 발은 디뎌 붙잡혀 있어 허벅지만 되돌리면 발이 끌린다(미끄러짐 되살아남).
        // → 넘친 각을 골반이 같은 축으로 받는다: 골반을 돌리고 두 허벅지·척추의 월드 방향은 되돌려 놓으니, 다리·상체 모양과 발 자리는 그대로이고
        //   엉덩관절 각만 범위 안으로 든다(달리는 사람의 골반 앞 기울기). 골반 몫은 thighPelvisMax°까지 — 넘으면 남긴다(골반이 크게 흔들려 보이지 않게).
        //   엉덩관절 자리가 골반 원점 둘레로 조금 움직인 것은 뒤의 RepinFeet가 디딘 발을 다시 붙잡는다.
        [Tooltip("허벅지 앞뒤 범위 넘음을 골반이 받아 줄 수 있는 최대 각(도)")]
        public float thighPelvisMax = 24f; // 11차: 10°에 걸려 조작 달리기 뒷다리 +1.14가 남아 18°, 14차: 경사로 −1.08·+1.16이 남아 24°
        [Tooltip("허벅지 앞뒤 골반 나눔 목표 비율(한계 × 이 값, 12차)")]
        public float thighSpillLim = 0.93f;

        void SpillThighToPelvis()
        {
            if (!clampMuscles || thighLimits.Length == 0 || hips == null || lUpperLeg == null || rUpperLeg == null) return;
            float worst = 0f; Vector3 wAxis = Vector3.zero;
            for (int i = 0; i < thighLimits.Length; i++)
            {
                var m = thighLimits[i];
                float th = TwistDeg(Quaternion.Inverse(m.zero) * m.bone.localRotation, m.axis);
                // 12차: 한 뼈 측정은 실측(GetHumanPose)보다 덜 넘게 읽혀(공중 암살 실측 −1.05 남음) 목표를 thighSpillLim배 안쪽으로
                float e = th - Mathf.Clamp(th, m.lim * thighSpillLim * m.aNeg, m.lim * thighSpillLim * m.aPos);
                if (Mathf.Abs(e) > Mathf.Abs(worst)) { worst = e; wAxis = m.bone.rotation * m.axis; }
            }
            if (Mathf.Abs(worst) < 0.05f) return;
            // 2026-12-09: 두 허벅지는 거의 같은 축이라 골반을 돌리면 한쪽은 줄고 다른 쪽은 그만큼 는다. 예전엔 더 넘은 쪽만 맞춰
            // 달리기에서 다리가 앞뒤로 크게 벌어지면(경사로 오르막 달리기 t 10.1 오른쪽 +1.19·왼쪽 −0.91) 반대쪽을 넘겼다
            // → 두 허벅지가 모두 범위 안에 드는 골반 각 구간을 구해 0에 가장 가까운 값을, 구간이 없으면(벌어짐이 범위 폭보다 큼) 양쪽이 같은 만큼 넘는 가운데 값을 쓴다.
            float aLo = float.NegativeInfinity, aHi = float.PositiveInfinity;
            for (int i = 0; i < thighLimits.Length; i++)
            {
                var m = thighLimits[i];
                float s = Vector3.Dot(m.bone.rotation * m.axis, wAxis); // 골반을 wAxis로 a만큼 돌리면 이 허벅지 관절각은 s·a만큼 준다
                if (Mathf.Abs(s) < 0.3f) continue;
                float th = TwistDeg(Quaternion.Inverse(m.zero) * m.bone.localRotation, m.axis);
                float p = (th - m.lim * thighSpillLim * m.aPos) / s, q = (th - m.lim * thighSpillLim * m.aNeg) / s;
                if (p > q) { float t = p; p = q; q = t; }
                aLo = Mathf.Max(aLo, p); aHi = Mathf.Min(aHi, q);
            }
            float a = aLo <= aHi ? Mathf.Clamp(0f, aLo, aHi) : 0.5f * (aLo + aHi);
            if (float.IsInfinity(a) || float.IsNaN(a)) a = worst;
            a = Mathf.Clamp(a, -thighPelvisMax, thighPelvisMax);
            Quaternion sR = spine != null ? spine.rotation : Quaternion.identity, lR = lUpperLeg.rotation, rR = rUpperLeg.rotation;
            hips.rotation = Quaternion.AngleAxis(a, wAxis) * hips.rotation; // 부모가 같은 축으로 더 돌면 자식 관절각이 그만큼 준다(ClampMuscles 부모 몫과 같은 방식)
            if (spine != null) spine.rotation = sR;
            lUpperLeg.rotation = lR; rUpperLeg.rotation = rR;
            // 골반으로 다 못 받은 몫: 발이 디뎌 붙잡혀 있지 않은 다리(휘두르는 다리)는 허벅지를 직접 돌려 범위 안으로(발이 같이 움직여도 공중이라 괜찮다).
            // 디딘 다리는 발이 끌리므로 고정 가중치(w)만큼 남긴다. 넘친 양은 자세의 연속 함수라 보정도 이어진다.
            for (int i = 0; i < thighLimits.Length; i++)
            {
                var m = thighLimits[i];
                var fl = m.bone == lUpperLeg ? lLock : m.bone == rUpperLeg ? rLock : null;
                float free = 1f;
                if (fl != null) { float w = Mathf.Clamp01(fl.w); free = 1f - w * w * (3f - 2f * w); }
                if (free < 0.001f) continue;
                float th = TwistDeg(Quaternion.Inverse(m.zero) * m.bone.localRotation, m.axis);
                float e = th - Mathf.Clamp(th, m.lim * thighSpillLim * m.aNeg, m.lim * thighSpillLim * m.aPos);
                if (Mathf.Abs(e) < 0.05f) continue;
                m.bone.rotation = Quaternion.AngleAxis(-e * free, m.bone.rotation * m.axis) * m.bone.rotation;
            }
        }

        static (string, int)[] BuildBodyMuscleList()
        {
            var l = new System.Collections.Generic.List<(string, int)>();
            foreach (var s in new[] { "Left", "Right" })
            {
                l.Add(($"{s} Thumb 3 Stretched", 1)); l.Add(($"{s} Thumb 2 Stretched", 1));
                l.Add(($"{s} Thumb 1 Stretched", 0)); l.Add(($"{s} Thumb Spread", 0));
                foreach (var f in new[] { "Index", "Middle", "Ring", "Little" })
                {
                    l.Add(($"{s} {f} 3 Stretched", 1)); l.Add(($"{s} {f} 2 Stretched", 1));
                    l.Add(($"{s} {f} 1 Stretched", 0)); l.Add(($"{s} {f} Spread", 0));
                }
                l.Add(($"{s} Shoulder Down-Up", 2)); l.Add(($"{s} Shoulder Front-Back", 2));
                l.Add(($"{s} Arm Down-Up", 0)); l.Add(($"{s} Arm Front-Back", 0));
                l.Add(($"{s} Forearm Stretch", 0));
                l.Add(($"{s} Hand Down-Up", 0)); l.Add(($"{s} Hand In-Out", 0));
            }
            l.Add(("Head Nod Down-Up", 1)); l.Add(("Head Tilt Left-Right", 1)); l.Add(("Head Turn Left-Right", 1));
            l.Add(("Neck Nod Down-Up", 0)); l.Add(("Neck Tilt Left-Right", 0)); l.Add(("Neck Turn Left-Right", 0));
            l.Add(("UpperChest Front-Back", 1)); l.Add(("UpperChest Left-Right", 1)); l.Add(("UpperChest Twist Left-Right", 1));
            l.Add(("Chest Front-Back", 1)); l.Add(("Chest Left-Right", 1)); l.Add(("Chest Twist Left-Right", 1));
            l.Add(("Spine Front-Back", 0)); l.Add(("Spine Left-Right", 0)); l.Add(("Spine Twist Left-Right", 0));
            return l.ToArray();
        }

        /// <summary>쿼터니언 q의 axis 축 성분 회전각(도, −180~180, 비틀림 분해)</summary>
        static float TwistDeg(Quaternion q, Vector3 axis)
        {
            float p = q.x * axis.x + q.y * axis.y + q.z * axis.z;
            float a = 2f * Mathf.Atan2(p, q.w) * Mathf.Rad2Deg;
            if (a > 180f) a -= 360f; else if (a < -180f) a += 360f;
            return a;
        }

        /// <summary>
        /// 아바타로 근육별 0점·±1 자세를 만들어 축과 한계각을 잰다(시작 때 한 번, 바인드 자세에서). 잰 뒤 모든 뼈를 원래대로 되돌린다.
        /// Unity 근육 → 뼈 회전은 로컬 = 0점 × AngleAxis(근육 × 한계각, 축)이라 ±1 두 자세로 축·한계각이 정확히 나온다.
        /// </summary>
        void CalibrateMuscles()
        {
            if (!clampMuscles || animator.avatar == null || !animator.avatar.isHuman) return;
            var root = animator.transform;
            var all = root.GetComponentsInChildren<Transform>(true);
            var sp = new Vector3[all.Length]; var sr = new Quaternion[all.Length]; var ss = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++) { sp[i] = all[i].localPosition; sr[i] = all[i].localRotation; ss[i] = all[i].localScale; }
            var body = new System.Collections.Generic.List<MuscleLimit>();
            var feet = new System.Collections.Generic.List<MuscleLimit>();
            var thighs = new System.Collections.Generic.List<MuscleLimit>();
            HumanPoseHandler h = null;
            try
            {
                h = new HumanPoseHandler(animator.avatar, root);
                var hp = new HumanPose();
                h.GetHumanPose(ref hp);
                var zeroM = new float[hp.muscles.Length];
                foreach (var e in BodyMuscleList) { var m = MeasureMuscle(h, ref hp, zeroM, e.name, e.spill); if (m != null) body.Add(m); }
                foreach (var n in FootMuscleList) { var m = MeasureMuscle(h, ref hp, zeroM, n, 0); if (m != null) feet.Add(m); }
                foreach (var n in ThighMuscleList) { var m = MeasureMuscle(h, ref hp, zeroM, n, 0); if (m != null) thighs.Add(m); }
            }
            catch (System.Exception ex) { Debug.LogWarning("[ShadowProtocol] 근육 범위 측정 실패: " + ex.Message); body.Clear(); feet.Clear(); thighs.Clear(); }
            finally
            {
                if (h != null) h.Dispose();
                for (int i = 0; i < all.Length; i++) { all[i].localPosition = sp[i]; all[i].localRotation = sr[i]; all[i].localScale = ss[i]; }
            }
            bodyLimits = body.ToArray();
            footLimits = feet.ToArray();
            thighLimits = thighs.ToArray();
        }

        MuscleLimit MeasureMuscle(HumanPoseHandler h, ref HumanPose hp, float[] zeroM, string name, int spill)
        {
            int mi = System.Array.IndexOf(HumanTrait.MuscleName, name);
            if (mi < 0) return null;
            int bi = HumanTrait.BoneFromMuscle(mi);
            if (bi < 0) return null;
            var bone = animator.GetBoneTransform((HumanBodyBones)bi);
            if (bone == null) return null;
            hp.muscles = (float[])zeroM.Clone();
            h.SetHumanPose(ref hp);
            Quaternion z = bone.localRotation;
            hp.muscles[mi] = 1f; h.SetHumanPose(ref hp);
            Quaternion pos = Quaternion.Inverse(z) * bone.localRotation;
            hp.muscles[mi] = -1f; h.SetHumanPose(ref hp);
            Quaternion neg = Quaternion.Inverse(z) * bone.localRotation;
            pos.ToAngleAxis(out float aP, out Vector3 axis);
            if (aP > 180f) { aP = 360f - aP; axis = -axis; }
            if (aP < 0.5f || float.IsNaN(axis.x)) return null; // 이 뼈를 움직이지 않는 근육(아바타에 그 뼈 없음)
            axis.Normalize();
            float aN = TwistDeg(neg, axis);
            if (aN > -0.5f) aN = -aP;
            Transform to = null; bool child = false;
            if (spill == 1) to = bone.parent;
            else if (spill == 2) { to = bone == lShoulder ? lUpperArm : bone == rShoulder ? rUpperArm : null; child = true; }
            bool thumb1 = name.EndsWith("Thumb 1 Stretched");
            return new MuscleLimit { name = name, bone = bone, spillTo = to, spillToChild = child, zero = z, axis = axis, aPos = aP, aNeg = aN, lim = thumb1 ? thumbLimit : muscleLimit };
        }

        void ClampMuscles(MuscleLimit[] list)
        {
            if (!clampMuscles || list == null) return;
            bool heroFingers = HeroRig() != null;
            for (int i = 0; i < list.Length; i++)
            {
                var m = list[i];
                // 2026-12-26 주인공 새 손(HeroHandRig): 손가락은 해부학 각도 장치가 맡는다. 아바타의 손가락 근육 축 · 한계는 옛(망가진) 손가락 뼈 기준이라,
                // 여기서 자르면 약지 · 새끼 첫 마디가 옆으로 벌어졌다(실측: 왼손 +2.8° · +5.8°, 오른손 +7.9° · +19.6°)
                if (m.fingerFlag == 0) m.fingerFlag = m.name != null && (m.name.Contains(" Thumb ") || m.name.Contains(" Index ") || m.name.Contains(" Middle ") || m.name.Contains(" Ring ") || m.name.Contains(" Little ")) ? 1 : 2;
                if (m.fingerFlag == 1 && heroFingers) continue;
                float th = TwistDeg(Quaternion.Inverse(m.zero) * m.bone.localRotation, m.axis);
                // 7차: 딱 자르기 대신 부드러운 한계(한계 − muscleSoftBand부터 tanh로 수렴) — 한계에 닿고 떨어지는 순간 각속도가 끊겨
                // 뼈 튐이 되던 것(조작 RightFoot 회전 49건·RightLowerLeg 회전 40건, 발 범위 보정)을 줄인다. 한계는 넘지 않는다
                float b = Mathf.Min(muscleSoftBand, m.lim * 0.5f);
                float c = SoftLimit2(th, m.lim * m.aNeg, m.lim * m.aPos, -b * m.aNeg, b * m.aPos);
                float e = th - c;
                if (Mathf.Abs(e) < 0.01f) continue;
                Vector3 w = m.bone.rotation * m.axis; // 로컬 오른쪽 곱 회전의 월드 축
                if (m.spillTo != null && !m.spillToChild) m.spillTo.rotation = Quaternion.AngleAxis(e, w) * m.spillTo.rotation; // 부모가 같은 축으로 더 돈다
                m.bone.rotation = Quaternion.AngleAxis(-e, w) * m.bone.rotation; // (부모가 돈 만큼 되돌려) 이 뼈의 월드 방향은 그대로·관절각만 줄어듦
                if (m.spillTo != null && m.spillToChild) m.spillTo.rotation = Quaternion.AngleAxis(e, w) * m.spillTo.rotation; // 자식(위팔)의 월드 방향 유지
            }
        }

        // ---------------- 자세 튐 완화(관성 블렌드, AAA 게임의 inertialization) ----------------
        // 2026-12-08 4차: 암살 시작(F31) 한 프레임에 웅크림 보정(골반 6cm·보폭 IK)·발 고정이 한꺼번에 꺼져 다리 근육이 0.6~1.1 튀었고,
        // 뛰어넘기·슬라이드 시작/끝(클립 전환 0.06초 + 보정 켜고 끔)도 같았다. 튀는 순간 직전 프레임 자세와의 차이를 기억해
        // popBlendTime초에 걸쳐 0으로 줄인다(새 동작은 그대로 진행되고, 차이만 부드럽게 사라짐).
        // 2026-12-08 5차: 4차의 "뼈 각속도가 한 프레임에 10° 넘게 바뀌면 튐" 감지가 칼 공격·막기(IK 0.1초 들어감) 같은 의도된 빠른 동작에도
        // 매 프레임 다시 걸려, 매번 "직전에 보인 자세"로 차이를 다시 잡으니 자세가 얼어붙었다(칼 공격 Right Forearm Stretch 폭 −0.55~0.98 → −0.01~0.76,
        // 막기 무릎 0.83→0.39가 0.83→0.71, 막기 팔 0.97→−0.34가 0.97→0.7). → 각속도 감지를 없애고 "사건"에서만 건다:
        //   ① 보정 방식이 바뀜(클립 재생 overlaySuppressed, 파쿠르 보정, 암살 보정, 제압, 발 고정 허용 — 켜고 끌 때 웅크림 IK·팔 보정이 한 프레임에 빠짐)
        //   ② 애니메이터 0번 레이어 상태가 크로스페이드 없이 바로 바뀜(Play 등 순간 전환). 크로스페이드가 있는 전환(공격·막기·피격)은 제외.
        //   ③ 순간 이동(1m 넘게)은 블렌드하지 않고 기록을 비운다(옛 자리 자세를 끌고 오지 않게).
        // 차이는 "직전 프레임 자세 + 직전 속도로 한 프레임 외삽한 자세 − 지금 자세"로 잡아 속도까지 이어지게 하고, 블렌드 중에는 다시 잡지 않는다
        // (사건이 또 오면 그때의 보인 자세 기준으로 새로 잡음 — 매 프레임이 아니므로 얼지 않는다).
        [Header("자세 튐 완화(2026-12-08 4차, 5차 사건 기반, 플레이어)")]
        public bool popFilter = true;
        [Tooltip("튐을 지우는 시간(초)")]
        public float popBlendTime = 0.22f;
        [Tooltip("외삽할 때 한 프레임 회전 상한(도)")]
        public float popExtrapMaxDeg = 12f;
        Transform[] popBones;
        Quaternion[] popPrevFinal, popPrev2Final, popOffset;
        Vector3 popPrevHipFinal, popPrev2HipFinal, popHipOffset, popMoverPos;
        bool popHasPrev, popHasPrev2;
        int popLastMode = -1, popLastCur, popLastNext;
        float popT = -1f;
        // 끌기 24차: 발 고정이 꺼지는 사건(암살·파쿠르 시작)에서는 다리 차이를 발 처리 뒤에 잡고 더한다(PopFilterLate).
        // 발 처리 전에 다리를 직전 최종 자세(웅크린 발을 72° 고친 자세)로 되돌리면 발 처리가 그 위에 IK를 다시 걸어
        // 오른발이 한 프레임에 16°(800°/s로 돌기 시작) 튀었다(지상 암살·끌기 시험 F31).
        Quaternion[] popPred; bool[] popIsLeg; bool popLegsLate, popLatePending; float popKNow;
        float popHipDropApplied; // 이번 프레임 FeetPass가 더한 골반 내림(m) — 기록할 때 빼서 다음 프레임에 두 번 더하지 않게
        // 속도 맞춤(2026-12-09): 예전 관성 블렌드는 위치(자세) 차이만 이어 붙여, 사건 다음 프레임부터 새 클립의 속도가 그대로 나왔다.
        // 공중 암살은 도약 중간(48프레임)부터 재생해 클립 골반이 루트 기준 초속 4~5m로 솟고 허벅지가 초당 850~1100° 도는데,
        // 직전엔 거의 서 있었으므로 그 속도가 한 프레임에 생겨 F32 몸 전체가 9.8cm/프레임², 허벅지 17~22°/프레임 튀었다.
        // → 사건 다음 프레임에 "직전 속도 − 새 클립 속도"를 재고, 그 속도 차이를 g(t) = t·(1 − t/T)² 곡선으로 더했다가 뺀다
        //   (g(0) = 0, g′(0) = 1 → 보이는 속도가 직전 속도에서 이어짐, 블렌드 끝 T에 g = g′ = 0).
        [Tooltip("관성 블렌드에서 속도도 이어 붙인다(2026-12-09)")]
        public bool popMatchVel = true;
        [Tooltip("속도 맞춤 골반 속도 차이 상한(m/s)")]
        public float popMatchMaxLin = 6f;
        [Tooltip("속도 맞춤 뼈 각속도 차이 상한(도/초)")]
        public float popMatchMaxAng = 1500f;
        // 2026-12-09 전체 시험: 발 고정이 꺼진 사건(뛰어넘기 슬라이드 시작)에서 다리 속도 맞춤은 PopFilterLate, 즉 모든 한계 보정 뒤에 더해져
        // 달리던 오른 허벅지 각속도가 슬라이드로 이어지며 Right Upper Leg Front-Back +1.32(3프레임), 제자리 뛰어넘기 Left Lower Leg Stretch +1.03.
        // 속도 맞춤을 끄면 둘 다 0 → 늦게 잡는 다리에는 속도를 잇지 않는다(위치 차이 블렌드만, 이전과 같음).
        [Tooltip("발 고정이 꺼진 사건(늦게 잡는 다리)에도 다리 속도를 이을지(한계 보정 뒤라 범위를 넘길 수 있음)")]
        public bool popMatchLateLegs = false;
        Quaternion[] popRaw0; Vector3[] popPrevAng, popAngV0;
        Vector3 popRawHip0, popPrevHipVel, popHipV0;
        float popPrevDt, popTv = -1f, popGvNow;
        bool popVelPending, popVelLegPending;

        static Vector3 AngVelDeg(Quaternion now, Quaternion before, float dt)
        {
            Quaternion d = now * Quaternion.Inverse(before);
            d.ToAngleAxis(out float a, out Vector3 ax);
            if (a > 180f) a -= 360f;
            if (float.IsNaN(ax.x) || float.IsInfinity(ax.x) || dt <= 1e-6f) return Vector3.zero;
            return ax * (a / dt);
        }

        static Quaternion RotFromVec(Vector3 v)
        {
            float m = v.magnitude;
            return m > 1e-4f ? Quaternion.AngleAxis(m, v / m) : Quaternion.identity;
        }

        /// <summary>보정 방식 묶음(사건 감지용 비트): 클립 재생·파쿠르·암살·제압·발 고정 허용</summary>
        int PoseMode(bool lockAllowed)
        {
            int m = 0;
            if (overlaySuppressed) m |= 1;
            if (vaultWeight > 0.01f || slideWeight > 0.01f) m |= 2;
            if (assassinT >= 0f) m |= 4;
            if (strikeT >= 0f) m |= 8;
            if (lockAllowed) m |= 16;
            // 2026-12-28 구르기 시작 오른 위팔 한 프레임 172~228° 튐(combat3 f961): 공격 중 팔 보정(전투 쪽, 같은 프레임 122°)이 구르기와 함께 한 번에 빠졌는데
            // 구르기는 크로스페이드로 들어가 ②에도, 보정 방식 비트에도 걸리지 않아 이어 붙이지 못했다 → 구르기 시작 · 끝도 사건으로
            if (player != null && PlayerCombat.Instance != null && PlayerCombat.Instance.Dodging) m |= 32;
            return m;
        }

        void PopFilter(float dt, int mode)
        {
            if (popBones == null || hips == null || Time.deltaTime <= 1e-5f) return; // 일시정지 프레임은 건너뜀
            // ③ 순간 이동: 블렌드하지 않고 기록을 비운다
            if (popHasPrev && (mover.position - popMoverPos).sqrMagnitude > 1f) { popHasPrev = false; popHasPrev2 = false; popT = -1f; }
            popMoverPos = mover.position;
            // ① 보정 방식이 바뀜
            bool trigger = popLastMode >= 0 && mode != popLastMode;
            bool dodgeEdge = popLastMode >= 0 && ((mode ^ popLastMode) & 32) != 0;
            popLastMode = mode;
            // ② 0번 레이어가 크로스페이드 없이 바로 다른 상태로(전환이 끝나 다음 상태가 현재가 되는 것은 정상이라 제외)
            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            {
                int cur = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
                bool inTr = animator.IsInTransition(0);
                int next = inTr ? animator.GetNextAnimatorStateInfo(0).fullPathHash : 0;
                if (popLastCur != 0 && cur != popLastCur && cur != popLastNext && !inTr) trigger = true;
                popLastCur = cur; popLastNext = next;
            }

            if (trigger && popHasPrev && popFilter)
            {
                // 차이 = (직전에 보인 자세를 직전 속도로 한 프레임 외삽) × 지금 자세⁻¹(부모 기준).
                Vector3 hipRaw = hips.localPosition;
                for (int i = 0; i < popBones.Length; i++)
                {
                    if (popBones[i] == null) continue;
                    Quaternion pred = popPrevFinal[i];
                    if (popHasPrev2)
                    {
                        Quaternion d = popPrevFinal[i] * Quaternion.Inverse(popPrev2Final[i]);
                        d.ToAngleAxis(out float a, out Vector3 ax);
                        if (a > 180f) a -= 360f;
                        if (!float.IsNaN(ax.x) && !float.IsInfinity(ax.x))
                            pred = Quaternion.AngleAxis(Mathf.Clamp(a, -popExtrapMaxDeg, popExtrapMaxDeg), ax) * popPrevFinal[i];
                    }
                    popPred[i] = pred;
                    popOffset[i] = pred * Quaternion.Inverse(popBones[i].localRotation);
                }
                popLegsLate = (mode & 16) == 0; // 발 고정 허용이 꺼진 사건
                popLatePending = popLegsLate;
                Vector3 hipPred = popPrevHipFinal + (popHasPrev2 ? Vector3.ClampMagnitude(popPrevHipFinal - popPrev2HipFinal, 0.05f) : Vector3.zero);
                popHipOffset = hipPred - hipRaw;
                popT = 0f;
                // 속도 맞춤 준비: 이번 프레임 원래 자세와 사건 직전 속도(직전 두 최종 자세)
                popVelPending = popMatchVel && popHasPrev2 && popPrevDt > 1e-5f;
                // 구르기 사건은 자세만 잇고 속도는 잇지 않는다: 직전 공격 팔 각속도(f960 프레임당 34° = 초당 1700°)를 이으면 구르는 동안 팔이 그 방향으로 더 휘둘렸다
                if (dodgeEdge) popVelPending = false;
                popVelLegPending = popVelPending && popLegsLate && popMatchLateLegs;
                popTv = -1f; popHipV0 = Vector3.zero;
                popRawHip0 = hipRaw;
                popPrevHipVel = popVelPending ? (popPrevHipFinal - popPrev2HipFinal) / popPrevDt : Vector3.zero;
                for (int i = 0; i < popBones.Length; i++)
                {
                    popAngV0[i] = Vector3.zero;
                    if (popBones[i] == null) continue;
                    popRaw0[i] = popBones[i].localRotation; // 다리(늦게 잡는 사건)는 PopFilterLate에서 다시 잡는다
                    popPrevAng[i] = popVelPending ? AngVelDeg(popPrevFinal[i], popPrev2Final[i], popPrevDt) : Vector3.zero;
                }
            }
            popKNow = 0f;
            if (popT >= 0f)
            {
                popT += dt;
                float x = popT / Mathf.Max(0.02f, popBlendTime);
                if (x >= 1f) { popT = -1f; popTv = -1f; popVelPending = false; popVelLegPending = false; }
                else
                {
                    // 첫 프레임 k≈1(외삽 자세 = 속도 이어짐), 기울기 0에서 시작해 부드럽게 0으로
                    float k = 1f - Mathf.SmoothStep(0f, 1f, x);
                    popKNow = k;
                    // 속도 맞춤: 사건 다음 프레임(popT > dt)에 새 클립 속도를 재고 직전 속도와의 차이를 정한다. 시작 시각은 사건 프레임(popT − dt)
                    if (popVelPending && popT > dt + 1e-6f)
                    {
                        popVelPending = false;
                        popTv = popT - dt;
                        popHipV0 = Vector3.ClampMagnitude(popPrevHipVel - (hips.localPosition - popRawHip0) / dt, popMatchMaxLin);
                        for (int i = 0; i < popBones.Length; i++)
                        {
                            var b = popBones[i];
                            if (b == null || (popLegsLate && popIsLeg[i])) continue;
                            popAngV0[i] = Vector3.ClampMagnitude(popPrevAng[i] - AngVelDeg(b.localRotation, popRaw0[i], dt), popMatchMaxAng);
                        }
                    }
                    popGvNow = 0f;
                    if (popTv >= 0f)
                    {
                        float tg = popT - popTv, T = Mathf.Max(0.02f, popBlendTime) - popTv;
                        if (tg < T) { float u = 1f - tg / T; popGvNow = tg * u * u; }
                    }
                    for (int i = 0; i < popBones.Length; i++)
                    {
                        var b = popBones[i];
                        if (b == null || (popLegsLate && popIsLeg[i])) continue;
                        b.localRotation = RotFromVec(popAngV0[i] * popGvNow) * Quaternion.Slerp(Quaternion.identity, popOffset[i], k) * b.localRotation;
                    }
                    hips.localPosition += popHipOffset * k + popHipV0 * popGvNow;
                }
            }
        }

        /// <summary>발 고정이 꺼진 사건의 다리 차이: 발 처리·다시 붙잡기·범위 보정이 끝난 자세 기준으로 잡고 더한다</summary>
        void PopFilterLate()
        {
            if (popBones == null || !popLegsLate) return;
            if (popKNow <= 0f) { popLatePending = false; return; }
            bool legVel = popVelLegPending && !popLatePending && popTv >= 0f; // 사건 다음 프레임: 다리 속도 차이를 잰다
            float ldt = Mathf.Max(Time.deltaTime, 1e-5f);
            for (int i = 0; i < popBones.Length; i++)
            {
                var b = popBones[i];
                if (b == null || !popIsLeg[i]) continue;
                if (popLatePending) { popOffset[i] = popPred[i] * Quaternion.Inverse(b.localRotation); popRaw0[i] = b.localRotation; }
                if (legVel) popAngV0[i] = Vector3.ClampMagnitude(popPrevAng[i] - AngVelDeg(b.localRotation, popRaw0[i], ldt), popMatchMaxAng);
                b.localRotation = RotFromVec(popAngV0[i] * popGvNow) * Quaternion.Slerp(Quaternion.identity, popOffset[i], popKNow) * b.localRotation;
            }
            if (legVel) popVelLegPending = false;
            popLatePending = false;
        }

        /// <summary>
        /// 화면에 보인 최종 자세를 기록(FinishPlayerPose 끝). 4차는 발 고정 전 자세를 기록해, 발 고정·바닥 맞춤이 만든 다리 변화(암살 시작 때
        /// 발 고정이 꺼짐 등)는 블렌드할 수 없었다. 골반 위치는 FeetPass가 더한 골반 내림을 빼고 기록한다(다음 프레임에 또 더해지므로).
        /// </summary>
        void PopRecordFinal()
        {
            if (popBones == null || hips == null || Time.deltaTime <= 1e-5f) return;
            for (int i = 0; i < popBones.Length; i++)
                if (popBones[i] != null) { popPrev2Final[i] = popPrevFinal[i]; popPrevFinal[i] = popBones[i].localRotation; }
            popPrev2HipFinal = popPrevHipFinal;
            popPrevDt = Time.deltaTime; // 속도 맞춤: 직전 두 최종 자세 사이 시간
            Vector3 hp = hips.localPosition;
            if (popHipDropApplied > 1e-5f && hips.parent != null) hp -= hips.parent.InverseTransformVector(Vector3.down * popHipDropApplied);
            popPrevHipFinal = hp;
            popHasPrev2 = popHasPrev;
            popHasPrev = true;
        }

        // ---------------- 다리 IK(무릎 경첩, 비틀림 유지) ----------------
        // 2026-12-08 4차: 예전 TwoBoneIK(극 벡터 방식)는 ① 목표가 닿지 않으면 무릎을 끝까지 펴(Lower Leg Stretch +1.09, 클립보다 더 폄)
        // 굽는 면이 정해지지 않아 허벅지↔정강이 비틀림이 한 프레임에 ±2.7 뒤집혔고(칼 런지 F210), ② 극 방향이 클립 무릎 면과 조금만 달라도
        // IK를 켜고 끌 때(발 고정 붙임·뗌) 허벅지가 다리 축으로 돌아 걸음마다 Upper Leg Twist가 0.4~1.0 튀었다.
        // → 무릎은 지금 굽은 면(거의 곧으면 허벅지 기준 경첩 축)으로만 굽히거나 펴서 거리를 맞추고, 허벅지는 최소 회전으로 발을 목표로 돌린다
        //   (목표가 지금 발 자리면 아무것도 안 바뀜 = 켜고 꺼도 안 튐). 지금보다 더 펴는 것은 다리 길이의 legMaxExtend까지만.
        [Tooltip("다리 IK가 무릎을 펼 수 있는 최대 비율(골반→발목 거리 / 다리 길이). 지금 자세가 더 펴져 있으면 그만큼까지")]
        public float legMaxExtend = 0.993f;

        [Tooltip("디딘 발(고정 중)을 붙잡을 때 다리 IK가 펼 수 있는 최대 비율(2026-12-08 5차: 디딘 발 고정이 무릎 펴짐 상한보다 우선)")]
        public float legPinExtend = 0.9995f;

        /// <summary>다리 IK. maxExtend &lt; 0이면 legMaxExtend. 돌려주는 값 = 닿지 못한 거리(m, 0 = 닿음)</summary>
        float LegIK(Transform up, Transform low, Transform foot, Vector3 target, float weight, float maxExtend = -1f)
        {
            if (up == null || low == null || foot == null || weight <= 0.001f) return 0f;
            target = Vector3.Lerp(foot.position, target, weight);
            float ext = maxExtend > 0f ? maxExtend : legMaxExtend;
            float shortfall = 0f;
            // 2026-12-08 5차: 거의 곧은 다리(굽힘 4° 안)는 경첩 축과 굽은 면 법선을 섞은 축으로 돌리는데, 그 축이 허벅지·정강이 면에 수직이 아니면
            // 무릎 각이 계산만큼 바뀌지 않아 발이 목표에 몇 mm~1cm 못 미쳤다(디딘 발이 끌림) → 두 번 풀어 남은 오차를 없앤다.
            for (int iter = 0; iter < 2; iter++)
            {
                Vector3 pa = up.position, pb = low.position, pc = foot.position;
                float lab = (pb - pa).magnitude, lbc = (pc - pb).magnitude;
                if (lab < 1e-4f || lbc < 1e-4f) return 0f;
                float len = lab + lbc, dNow = (pc - pa).magnitude;
                Vector3 at = target - pa;
                float d = at.magnitude;
                if (d < 1e-4f) return 0f;
                float cap = Mathf.Min(len - 1e-3f, Mathf.Max(dNow, len * ext));
                float dc = Mathf.Clamp(d, Mathf.Abs(lab - lbc) + 1e-3f, cap);
                shortfall = Mathf.Max(0f, d - dc);
                // 1) 무릎 굽힘: 굽은 면의 법선(굽힘 방향이 경첩과 같은 쪽일 때) 또는 경첩 축
                Vector3 hinge = up.rotation * (up == lUpperLeg ? lKneeAxisLocal : rKneeAxisLocal);
                Vector3 thigh = pb - pa, shin = pc - pb;
                Vector3 c = Vector3.Cross(thigh, shin);
                float bend = Vector3.Angle(thigh, shin);
                // 4° 넘게 굽어 있으면 그 굽은 면 그대로(방향이 어떻든 뒤집지 않음), 거의 곧으면 경첩 축. 그 사이는 같은 쪽일 때만 섞는다
                float useC = c.sqrMagnitude > 1e-10f ? Mathf.InverseLerp(1f, 4f, bend) : 0f;
                if (useC < 1f && Vector3.Dot(c, hinge) < 0f) useC = 0f;
                Vector3 axis = (hinge.normalized * (1f - useC) + (useC > 0f ? c.normalized * useC : Vector3.zero)).normalized;
                float flexNow = Vector3.SignedAngle(thigh, shin, axis);
                float cosK = Mathf.Clamp((lab * lab + lbc * lbc - dc * dc) / (2f * lab * lbc), -1f, 1f);
                float flexWant = 180f - Mathf.Acos(cosK) * Mathf.Rad2Deg; // 0 = 곧음
                if (Mathf.Abs(flexWant - flexNow) > 0.01f) low.rotation = Quaternion.AngleAxis(flexWant - flexNow, axis) * low.rotation;
                // 2) 허벅지 최소 회전으로 발을 목표 방향에
                Vector3 cur = foot.position - pa;
                Vector3 want = at / d * dc;
                if (cur.sqrMagnitude > 1e-8f) up.rotation = Quaternion.FromToRotation(cur, want) * up.rotation;
                if ((foot.position - (pa + want)).sqrMagnitude < 1e-8f) break; // 0.1mm 안이면 끝
            }
            return shortfall;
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

        /// <summary>
        /// 팔 IK 섞기(2026-12-08 6차): 가중치를 목표 위치에 섞는 TwoBoneIK는 가중치가 0을 갓 넘는 순간에도 팔꿈치를 극 벡터 면으로 옮겨
        /// (손은 거의 그대로인데 위팔이 어깨→손 축으로 크게 돎) 막기·암살 팔이 들어가고 빠질 때 튀었다(전투 RightUpperArm 회전 37프레임·최대 54°/프레임,
        /// RightHand 위치 40프레임, 공중 암살 시작 F32~35 왼팔 근육 1.48). → 가중 1로 푼 회전과 원래 회전을 뼈마다 Slerp한다(가중 0에서 원래 자세 그대로).
        /// </summary>
        static void TwoBoneIKBlend(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float weight)
        {
            if (a == null || b == null || c == null || weight <= 0.001f) return;
            Quaternion la = a.localRotation, lb = b.localRotation;
            TwoBoneIK(a, b, c, target, pole, 1f);
            if (weight >= 0.999f) return;
            a.localRotation = Quaternion.Slerp(la, a.localRotation, weight);
            b.localRotation = Quaternion.Slerp(lb, b.localRotation, weight);
        }

        static void Rotate(Transform bone, Vector3 axis, float angle)
        {
            if (bone == null || Mathf.Approximately(angle, 0f)) return;
            bone.rotation = Quaternion.AngleAxis(angle, axis) * bone.rotation;
        }
    }
}

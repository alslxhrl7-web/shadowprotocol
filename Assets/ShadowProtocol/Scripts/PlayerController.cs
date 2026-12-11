using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 탑다운 잠입 플레이어. WASD 이동, Shift 달리기, Ctrl/C 웅크리기.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Speed")]
        // 애니메이션 클립 고유 속도(걷기 1.0, 달리기 3.2, 웅크려 걷기 1.0 m/s)에 맞춘 값. 걷기는 걷기·달리기 블렌드(가벼운 조깅).
        [Tooltip("2026-12-03 2.4 → 2.0 → 1.7: GHOST-7 걷기 클립의 디딘 발 속도 1.16 m/s를 약 1.47배로 재생(더 빠르면 종종걸음)")]
        public float walkSpeed = 1.7f;
        public float runSpeed = 5f;
        public float crouchSpeed = 1.20f; // 웅크림 6차(보폭 0.48m, 150걸음/분) 자연 속도 1.20에 맞춤
        [Tooltip("조준·던지기처럼 바라볼 방향이 정해졌을 때 회전 속도(도/초)")]
        public float turnSpeed = 720f;
        public float gravity = -20f;

        [Header("Inertia (사실적인 몸무게감)")]
        [Tooltip("출발 가속(m/s²): 걷기 약 0.3초, 달리기 약 0.5초에 최고 속도")]
        public float walkAccel = 8f;
        public float runAccel = 10f;
        public float crouchAccel = 6f;
        [Tooltip("멈추거나 방향을 크게 바꿀 때 감속(m/s²) — 걷기·웅크림(레이저 사이에 정확히 설 수 있게 정지 거리 약 18cm)")]
        public float brakeDecel = 16f;
        [Tooltip("달리다 멈출 때 감속(m/s²): 약 0.45초·1.1m 미끄러지며 선다")]
        public float runBrakeDecel = 11f;
        [Tooltip("이동 중 몸이 진행 방향으로 도는 속도(도/초): 걷기 → 달리기로 갈수록 회전 반경이 커진다")]
        public float turnSpeedWalk = 560f;
        public float turnSpeedRun = 340f;

        [Header("Stance")]
        public float standHeight = 1.8f;
        public float crouchHeight = 1.1f;
        public Transform visual;

        [Header("Noise (radius in meters)")]
        public float walkNoiseRadius = 3f;
        public float runNoiseRadius = 10f;
        public float crouchNoiseRadius = 0f;
        public float noiseInterval = 0.3f;

        public bool InputEnabled { get; set; } = true;
        /// <summary>이동 속도 배율(기절체 끌기 등)</summary>
        [System.NonSerialized] public float SpeedMultiplier = 1f;
        [System.NonSerialized] public bool BlockRun;
        /// <summary>퍼즐 조작 중: 서 있어야 한다(노출 위험)</summary>
        [System.NonSerialized] public bool ForceStand;
        /// <summary>슬라이딩·뛰어넘기 중: 웅크린 키(충돌체 높이)로</summary>
        [System.NonSerialized] public bool ForceCrouch;
        /// <summary>켜면 이동은 다른 컴포넌트(ParkourController)가 한다. 자세·소음·밝기 갱신만 한다.</summary>
        [System.NonSerialized] public bool MotionLocked;

        /// <summary>값이 있으면 이동 방향 대신 이 방향을 바라본다(조준·던지기)</summary>
        [System.NonSerialized] public Vector3? FaceDirection;
        [System.NonSerialized] public float FaceTurnSpeedOverride; // >0이면 FaceDirection을 이 빠르기(°/s)로 본다(기절체 끌기: 잡는 순간 몸이 휙 돌며 다리가 튀지 않게)


        // 테스트/봇용 가상 입력. UseVirtualInput이 켜져 있으면 Input 대신 이 값으로 같은 이동 코드를 탄다.
        [System.NonSerialized] public bool UseVirtualInput;
        [System.NonSerialized] public Vector2 VirtualMove;
        [System.NonSerialized] public bool VirtualRun;
        [System.NonSerialized] public bool VirtualCrouch;
        /// <summary>켜면 VirtualMove를 카메라가 아닌 월드 XZ 방향으로 해석(봇용)</summary>
        [System.NonSerialized] public bool VirtualMoveIsWorld;
        /// <summary>켜면 가상 입력에서도 자동 잠행 자세를 쓴다(사람 입력과 같은 규칙, 웅크려 걷기 시험용)</summary>
        [System.NonSerialized] public bool VirtualAutoStealth;
        bool crouchToggle; // 2026-12-04 사용자 지시: 웅크리기는 누르고 있기가 아니라 한 번 눌러 켜고 끄기. 달리기를 누르면 풀린다

        // 자동 잠행 자세(2026-12-11 사용자 지적 "걸을 때 왜 항상 웅크리고 움직이나"):
        // 웅크림이 언제나 유리해서(소리 0, 보이는 거리 0.6배) 늘 웅크린 채 다니게 되던 문제. 이제 주변에 깨어 있는 경비가
        // 없으면 똑바로 걷고, 경비가 autoStealthEnter 안에 들어오면 슈트 근접 센서가 알려 저절로 몸을 낮춘다(autoStealthExit 밖으로 멀어지면 다시 선다).
        // 웅크리기 키(Ctrl/C)는 "계속 낮춤 고정", 달리기(Shift)는 자동 낮춤을 무시한다. 이미 맞붙어 싸우는 경비(경보 상태)는 세지 않는다.
        [Header("자동 잠행 자세")]
        public bool autoStealth = true;
        public float autoStealthEnter = 9f;
        public float autoStealthExit = 12f;
        /// <summary>경비가 가까워 저절로 낮춘 상태(HUD 표시용)</summary>
        public bool AutoCrouching { get; private set; }
        float autoStandDelay;

        bool GuardWithin(float r)
        {
            Vector3 p = transform.position;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State == GuardState.Alert) continue;
                Vector3 d = g.transform.position - p;
                if (Mathf.Abs(d.y) > 2.5f) continue; // 캣워크 위·아래는 따로 본다
                d.y = 0f;
                if (d.sqrMagnitude < r * r) return true;
            }
            return false;
        }

        void UpdateAutoStealth(float dt)
        {
            if (!autoStealth) { AutoCrouching = false; return; }
            if (!AutoCrouching) { if (GuardWithin(autoStealthEnter)) { AutoCrouching = true; autoStandDelay = 1f; } }
            else if (GuardWithin(autoStealthExit)) autoStandDelay = 1f;
            else if ((autoStandDelay -= dt) <= 0f) AutoCrouching = false; // 1초 더 낮춘 채 있다가 선다(경계에서 들썩이지 않게)
        }

        /// <summary>현재 위치의 밝기(LightZone). 경비병 시야 거리 보정에 쓴다.</summary>
        public float Brightness { get; private set; } = LightZone.DefaultBrightness;
        public bool IsCrouching { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsMoving { get; private set; }
        public float CurrentNoiseRadius { get; private set; }

        /// <summary>경비병 시야 거리 배율 (웅크리면 덜 보인다)</summary>
        public float VisibilityRangeFactor => IsCrouching ? 0.6f : 1f;

        /// <summary>의심 게이지 상승 배율</summary>
        public float VisibilityExposure
        {
            get
            {
                if (IsCrouching) return 0.45f;
                if (IsRunning) return 1.4f;
                return IsMoving ? 1f : 0.8f;
            }
        }

        /// <summary>실제 수평 이동 속도(관성 포함, 벽에 막히면 줄어듦)</summary>
        public Vector3 PlanarVelocity => planarVel;

        /// <summary>순간 이동(체크포인트 복귀 등) 뒤 남은 관성을 지운다</summary>
        public void ResetMotion() { planarVel = Vector3.zero; lastPos = transform.position; }

        public Vector3 HeadPoint => transform.position + Vector3.up * (CurrentHeight * 0.85f);
        public Vector3 CenterPoint => transform.position + Vector3.up * (CurrentHeight * 0.5f);
        public float CurrentHeight => cc != null ? cc.height : standHeight;

        CharacterController cc;
        Camera cam;
        float verticalVelocity;
        float noiseTimer;
        float visualHeight;
        Vector3 planarVel, lastPos;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            visualHeight = standHeight;
            ApplyHeight(standHeight);
            lastPos = transform.position;
        }

        void Start()
        {
            cam = Camera.main;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector2 input = Vector2.zero;
            bool wantCrouch = false;
            bool wantRun = false;

            if (InputEnabled && UseVirtualInput)
            {
                input = Vector2.ClampMagnitude(VirtualMove, 1f);
                wantRun = VirtualRun && !VirtualCrouch;
                if (VirtualAutoStealth) UpdateAutoStealth(dt);
                wantCrouch = VirtualCrouch || (VirtualAutoStealth && AutoCrouching && !wantRun);
            }
            else if (InputEnabled)
            {
                input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                if (Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl) || Input.GetKeyDown(KeyCode.C)) crouchToggle = !crouchToggle;
                wantRun = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (wantRun) crouchToggle = false;
                UpdateAutoStealth(dt);
                wantCrouch = crouchToggle || (AutoCrouching && !wantRun);
            }

            if (ForceStand) wantCrouch = false;
            if (ForceCrouch) wantCrouch = true;
            if (!wantCrouch && IsCrouching && !CanStand()) wantCrouch = true;
            if (wantCrouch != IsCrouching)
            {
                IsCrouching = wantCrouch;
                ApplyHeight(IsCrouching ? crouchHeight : standHeight);
            }

            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;
            if (cam == null) cam = Camera.main;
            if (cam != null && !(UseVirtualInput && VirtualMoveIsWorld))
            {
                forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            }

            Vector3 dir = forward * input.y + right * input.x;
            if (dir.sqrMagnitude > 1f) dir.Normalize();

            if (MotionLocked)
            {
                // 파쿠르가 몸을 움직이는 중: 관성은 실제 이동으로 맞춰 두었다가 끝나면 이어받는다
                if (dt > 0f) { Vector3 v = (transform.position - lastPos) / dt; v.y = 0f; if (v.sqrMagnitude < 100f) planarVel = v; }
                IsMoving = planarVel.sqrMagnitude > 0.04f;
                lastPos = transform.position;
                UpdateNoise(dt);
                UpdateVisual(dt);
                Brightness = LightZone.BrightnessAt(CenterPoint);
                return;
            }

            // 체크포인트 복귀 등 순간 이동이면 관성을 지운다
            if ((transform.position - lastPos).sqrMagnitude > 4f) planarVel = Vector3.zero;

            bool hasInput = dir.sqrMagnitude > 0.01f;
            bool runIntent = wantRun && hasInput && !BlockRun;
            float speed = (IsCrouching ? crouchSpeed : (runIntent ? runSpeed : walkSpeed)) * SpeedMultiplier;

            // 관성: 목표 속도로 가속·감속. 반대 방향으로 꺾거나 멈출 때는 제동 감속(발을 디뎌 멈추는 시간).
            Vector3 targetVel = dir * speed;
            float accel;
            if (!hasInput || Vector3.Dot(targetVel, planarVel) < 0f || targetVel.sqrMagnitude < planarVel.sqrMagnitude * 0.81f)
                accel = planarVel.magnitude > walkSpeed * 1.1f ? runBrakeDecel : brakeDecel;
            else accel = IsCrouching ? crouchAccel : (runIntent ? runAccel : walkAccel);
            planarVel = Vector3.MoveTowards(planarVel, targetVel, accel * dt);

            IsMoving = planarVel.sqrMagnitude > 0.04f || hasInput;
            IsRunning = runIntent && planarVel.magnitude > walkSpeed * 0.9f;

            // 몸 방향: 조준 중이면 그쪽, 아니면 실제 진행 방향(관성 때문에 호를 그리며 돈다)
            Vector3 face = FaceDirection.HasValue ? FaceDirection.Value : (planarVel.sqrMagnitude > 0.04f ? planarVel : dir);
            face.y = 0f;
            if ((IsMoving || FaceDirection.HasValue) && face.sqrMagnitude > 0.0001f)
            {
                float rate = FaceDirection.HasValue ? (FaceTurnSpeedOverride > 0f ? FaceTurnSpeedOverride : turnSpeed)
                    : Mathf.Lerp(turnSpeedWalk, turnSpeedRun, Mathf.InverseLerp(walkSpeed, runSpeed, planarVel.magnitude));
                Quaternion targetRot = Quaternion.LookRotation(face.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, rate * dt);
            }

            if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            verticalVelocity += gravity * dt;

            Vector3 motion = planarVel + Vector3.up * verticalVelocity;
            cc.Move(motion * dt);

            // 벽에 막힌 만큼 관성을 버린다(벽을 따라 미끄러지는 성분만 남김)
            if (dt > 0f)
            {
                Vector3 actual = cc.velocity; actual.y = 0f;
                if (actual.sqrMagnitude < planarVel.sqrMagnitude - 0.01f) planarVel = actual;
            }
            lastPos = transform.position;

            UpdateNoise(dt);
            UpdateVisual(dt);
            Brightness = LightZone.BrightnessAt(CenterPoint);
        }

        void UpdateNoise(float dt)
        {
            if (!IsMoving) CurrentNoiseRadius = 0f;
            else if (IsCrouching) CurrentNoiseRadius = crouchNoiseRadius;
            else if (IsRunning) CurrentNoiseRadius = runNoiseRadius;
            else CurrentNoiseRadius = walkNoiseRadius;

            noiseTimer -= dt;
            if (CurrentNoiseRadius > 0f && noiseTimer <= 0f)
            {
                noiseTimer = noiseInterval;
                NoiseSystem.Emit(transform.position, CurrentNoiseRadius, gameObject);
            }
        }

        bool CanStand()
        {
            Vector3 origin = transform.position + Vector3.up * (crouchHeight - 0.05f);
            float dist = standHeight - crouchHeight + 0.1f;
            return !Physics.SphereCast(origin, cc.radius * 0.9f, Vector3.up, out _, dist, ~0, QueryTriggerInteraction.Ignore);
        }

        void ApplyHeight(float h)
        {
            cc.height = h;
            cc.center = new Vector3(0f, h * 0.5f, 0f);
        }

        void UpdateVisual(float dt)
        {
            if (visual == null) return;
            float target = IsCrouching ? crouchHeight : standHeight;
            visualHeight = Mathf.Lerp(visualHeight, target, 1f - Mathf.Exp(-14f * dt));
            visual.localScale = new Vector3(1f, visualHeight / standHeight, 1f);
        }
    }
}

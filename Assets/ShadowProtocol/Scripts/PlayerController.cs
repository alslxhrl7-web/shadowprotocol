using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 탑다운 잠입 플레이어. WASD 이동, Shift 달리기, Ctrl/C 웅크리기(낮춰 이동), X 앉기(그 자리에 무릎 꿇고 숨기).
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
        /// <summary>암살하러 달려 붙는 동안: 발소리를 내지 않는다</summary>
        [System.NonSerialized] public bool SilentMove;

        /// <summary>값이 있으면 이동 방향 대신 이 방향을 바라본다(조준·던지기)</summary>
        [System.NonSerialized] public Vector3? FaceDirection;
        [System.NonSerialized] public float FaceTurnSpeedOverride; // >0이면 FaceDirection을 이 빠르기(°/s)로 본다(기절체 끌기: 잡는 순간 몸이 휙 돌며 다리가 튀지 않게)


        // 테스트/봇용 가상 입력. UseVirtualInput이 켜져 있으면 Input 대신 이 값으로 같은 이동 코드를 탄다.
        [System.NonSerialized] public bool UseVirtualInput;
        [System.NonSerialized] public Vector2 VirtualMove;
        [System.NonSerialized] public bool VirtualRun;
        [System.NonSerialized] public bool VirtualCrouch;
        /// <summary>앉기 가상 입력(예전 이름). 2026-12-13 웅크림을 없애 앉기 하나로 합쳤으므로 VirtualCrouch와 같다</summary>
        [System.NonSerialized] public bool VirtualSit;
        /// <summary>켜면 VirtualMove를 카메라가 아닌 월드 XZ 방향으로 해석(봇용)</summary>
        [System.NonSerialized] public bool VirtualMoveIsWorld;
        bool crouchToggle; // 2026-12-04 사용자 지시: 앉기는 누르고 있기가 아니라 한 번 눌러 켜고 끄기. 달리기를 누르면 풀린다
        // 2026-12-13 사용자 지시 "저절로 몸을 낮추는 건 없애고": 경비가 가까우면 저절로 낮추던 자동 잠행(2026-12-11)을 지웠다. 앉기는 Ctrl/C로만.

        /// <summary>현재 위치의 밝기(LightZone). 경비병 시야 거리 보정에 쓴다.</summary>
        public float Brightness { get; private set; } = LightZone.DefaultBrightness;
        /// <summary>앉은 상태(Ctrl/C). 2026-12-13 사용자 지시 "웅크림 지우고 걷기 · 뛰기 · 앉기 · 앉아서 걷기":
        /// 웅크림은 없앴고 몸을 낮춘 상태는 앉기 하나다(멈추면 VARCO 무릎 꿇기, 움직이면 VARCO 앉아 걷기). 환기구 통과·발소리·시야 판정은 이것으로 본다</summary>
        public bool IsCrouching { get; private set; }
        /// <summary>앉음 = IsCrouching(예전 X 앉기와 합침)</summary>
        public bool IsSitting => IsCrouching;
        public bool IsRunning { get; private set; }
        /// <summary>2026-12-25 Fable 2차 버그 「Shift를 눌러도 걷기로 표시」: 달리기 키 + 이동 입력(가속 중 · 막혀 못 달려도 참)</summary>
        public bool RunHeld { get; private set; }
        PlayerTools toolsRef;
        bool InTakedownNow { get { if (toolsRef == null) toolsRef = GetComponent<PlayerTools>(); return toolsRef != null && toolsRef.InTakedown; } }
        public bool IsMoving { get; private set; }
        /// <summary>이번 프레임 이동 입력이 있는지(2026-12-13: 출발·멈춤 동작 거리 맞추기 — CharacterAnimDriver)</summary>
        public bool HasMoveInput { get; private set; }
        // 2026-12-27 1차 실행판 확인 3/40_1 「경비실 문짝 모서리에서 제자리걸음」 진단: 씬 · 실행 중 충돌체 어디에도 문 옆을 막는 것이 없어 원인을 못 찾았다
        // → 옆으로 막는 충돌체(경사 50° 넘는 면)를 기록해 사람플레이 기록 txt에 「막은 것」으로 남긴다(게임 동작은 바꾸지 않음)
        /// <summary>마지막으로 옆에서 막은 충돌체 경로 · 닿은 점 · 면 방향, 그 시각(Time.time)</summary>
        public string LastBlockName { get; private set; } = "";
        public Vector3 LastBlockPoint { get; private set; }
        public Vector3 LastBlockNormal { get; private set; }
        public float LastBlockTime { get; private set; } = -99f;
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.collider == null || hit.normal.y > 0.64f) return; // 바닥 · 완만한 경사는 막은 것이 아니다
            var t = hit.collider.transform;
            LastBlockName = (t.parent != null ? t.parent.name + "/" : "") + t.name + " (" + hit.collider.GetType().Name + (hit.collider.isTrigger ? ", trigger" : "") + ")";
            LastBlockPoint = hit.point; LastBlockNormal = hit.normal; LastBlockTime = Time.time;
        }
        /// <summary>이번 프레임 입력 방향(월드, 길이 ≤ 1)</summary>
        public Vector3 MoveDir { get; private set; }
        /// <summary>2026-12-13 회전 동작(CharacterAnimDriver): 0 없음, 1 제자리 돌기(이동 멈춤, 몸 방향은 드라이버가 돌림), 2 걸으며 꺾기(이동 방향 = 몸 방향)</summary>
        [System.NonSerialized] public int ExternalTurn;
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
            // 2026-12-25 Fable 블라인드 평가 2번 「앉아 걷기 ≥ 1.2m/s」: 설정 1.2에서 실측 1.15m/s(가속 포함)였다 → 1.3(실측 1.2 넘게). 씬 저장값을 여기서 덮는다
            crouchSpeed = Mathf.Max(crouchSpeed, CrouchSpeedMin);
            // 2026-12-26 Fable 5차 5번 「걷기 0.75~1 · 앉아 걷기 0.85m/s로 느림, 권장 걷기 2.5 · 앉아 1.5, 출발 가속 빠르게」: 씬 저장값(걷기 1.7 · 가속 8/6)을 여기서 덮는다
            walkSpeed = Mathf.Max(walkSpeed, WalkSpeedMin);
            walkAccel = Mathf.Max(walkAccel, WalkAccelMin); crouchAccel = Mathf.Max(crouchAccel, CrouchAccelMin);
            // 2026-12-25 Fable 2차 7번 「주인공 키를 경비의 90% 이상(실측 후)」: 실측 머리뼈 높이 주인공 1.50m · 경비 1.70m = 88% → 모델만 3.5% 키운다(1.55m = 91%). 충돌체 · 카메라 높이는 그대로
            var heroAnim = GetComponentInChildren<Animator>();
            if (heroAnim != null && heroAnim.transform != transform && heroAnim.transform != visual) heroAnim.transform.localScale *= HeroScale;
        }
        public const float HeroScale = 1.035f;
        public const float WalkSpeedMin = 2.3f, WalkAccelMin = 14f, CrouchAccelMin = 12f;
        public const float CrouchSpeedMin = 1.5f; // 2026-12-25 Fable 2차 9번: 1.3 → 1.35, 2026-12-26 Fable 5차 5번: 1.35 → 1.5

        // 2026-12-27 Fable 9차 1번 「맵 아래로 끝없이 떨어짐」 안전장치: 땅을 딛고 선 자리를 0.4초마다 적어 두고,
        // 높이가 가장 낮은 바닥(y 0)보다 5m 넘게 내려가면 떨어지기 약 1초 전 자리로 되돌린다
        public const float FallKillY = -5f;
        const float SafeMinY = -0.4f;
        public static int FallResets;
        public static Vector3 LastFallFrom, LastFallTo;
        readonly Vector3[] safePos = new Vector3[8];
        readonly float[] safeTime = new float[8];
        int safeHead, safeCount;
        float safeSampleT, lastGroundedT;
        Vector3 anySafe; bool hasAnySafe;

        void FallGuard()
        {
            float now = Time.time;
            bool grounded = cc.isGrounded && !MotionLocked;
            if (grounded)
            {
                lastGroundedT = now;
                // 같은 날 재시험: 경사판 밑(y -0.8)에 걸려 「땅을 딛음」으로 적힌 자리로 되돌려 다시 떨어지기를 56번 되풀이했다 → 가장 낮은 바닥(y 0) 근처 위만 적는다
                if (now >= safeSampleT && transform.position.y > SafeMinY)
                {
                    safeSampleT = now + 0.4f;
                    safePos[safeHead] = transform.position; safeTime[safeHead] = now;
                    safeHead = (safeHead + 1) % safePos.Length; safeCount = Mathf.Min(safeCount + 1, safePos.Length);
                    anySafe = transform.position; hasAnySafe = true;
                }
            }
            if (transform.position.y >= FallKillY) return;
            // 땅을 마지막으로 디딘 때보다 1초 앞선 자리(가장자리에서 미끄러지기 전), 없으면 가장 오래된 자리
            Vector3 to = transform.position; bool found = false; float best = float.NegativeInfinity;
            for (int i = 0; i < safeCount; i++)
            {
                float t = safeTime[i];
                if (t <= lastGroundedT - 1f && t > best) { best = t; to = safePos[i]; found = true; }
            }
            if (!found)
            {
                float oldest = float.PositiveInfinity;
                for (int i = 0; i < safeCount; i++) if (safeTime[i] < oldest) { oldest = safeTime[i]; to = safePos[i]; found = true; }
            }
            if (!found) { if (!hasAnySafe) return; to = anySafe; }
            LastFallFrom = transform.position; LastFallTo = to; FallResets++;
            bool was = cc.enabled; cc.enabled = false;
            transform.position = to + Vector3.up * 0.05f;
            cc.enabled = was;
            Physics.SyncTransforms();
            verticalVelocity = 0f; planarVel = Vector3.zero; lastPos = transform.position;
            safeCount = 0; safeSampleT = 0f;
            GameManager.Instance?.ShowBanner("발을 헛디뎠다 — 직전 자리로", 2f);
            Debug.Log($"[ShadowProtocol] 추락 안전장치: {LastFallFrom} → {to}");
        }

        void Update()
        {
            float dt = Time.deltaTime;
            FallGuard();
            Vector2 input = Vector2.zero;
            bool wantCrouch = false;
            bool wantRun = false;

            if (InputEnabled && UseVirtualInput)
            {
                input = Vector2.ClampMagnitude(VirtualMove, 1f);
                bool vSit = VirtualCrouch || VirtualSit;
                wantRun = VirtualRun && !vSit;
                wantCrouch = vSit;
            }
            else if (InputEnabled)
            {
                input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                if (Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl) || Input.GetKeyDown(KeyCode.C))
                    crouchToggle = !crouchToggle; // 앉기 켜고 끄기
                wantRun = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (wantRun) crouchToggle = false;
                wantCrouch = crouchToggle;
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
                // 2026-12-14 전투 가까운 화면: 화면이 주인공 앞쪽으로 돌아가 있는 동안은 마우스 시점(yaw) 기준으로 움직인다(W 방향이 뒤집히지 않게)
                if (ThirdPersonCamera.MoveBasis(out Vector3 bf, out Vector3 br)) { forward = bf; right = br; }
            }

            Vector3 dir = forward * input.y + right * input.x;
            if (dir.sqrMagnitude > 1f) dir.Normalize();

            if (MotionLocked)
            {
                // 파쿠르가 몸을 움직이는 중: 관성은 실제 이동으로 맞춰 두었다가 끝나면 이어받는다
                if (dt > 0f) { Vector3 v = (transform.position - lastPos) / dt; v.y = 0f; if (v.sqrMagnitude < 100f) planarVel = v; }
                IsMoving = planarVel.sqrMagnitude > 0.04f;
                // 2026-12-25 Fable 2차 버그 「암살 연출 중 상태가 달리기 · 소음 10m」: 몸을 남이 움직이는 동안 달리기가 그 전 값으로 남아 있었다 → 실제로 빠를 때만, 암살 중에는 끔
                IsRunning = IsRunning && planarVel.magnitude > walkSpeed * 0.9f && !InTakedownNow;
                RunHeld = RunHeld && IsRunning;
                lastPos = transform.position;
                UpdateNoise(dt);
                UpdateVisual(dt);
                Brightness = LightZone.BrightnessAt(CenterPoint);
                return;
            }

            // 체크포인트 복귀 등 순간 이동이면 관성을 지운다
            if ((transform.position - lastPos).sqrMagnitude > 4f) planarVel = Vector3.zero;

            bool hasInput = dir.sqrMagnitude > 0.01f;
            HasMoveInput = hasInput;
            MoveDir = dir;
            bool runIntent = wantRun && hasInput && !BlockRun;
            float speed = (IsCrouching ? crouchSpeed : (runIntent ? runSpeed : walkSpeed)) * SpeedMultiplier;

            // 관성: 목표 속도로 가속·감속. 반대 방향으로 꺾거나 멈출 때는 제동 감속(발을 디뎌 멈추는 시간).
            Vector3 targetVel = dir * speed;
            // 회전 동작 중: 제자리 돌기는 서서 돌고, 걸으며 꺾기는 몸이 도는 대로 나아간다(몸 방향은 드라이버가 클립 회전 곡선대로 돌린다)
            if (ExternalTurn == 1) targetVel = Vector3.zero;
            else if (ExternalTurn == 2) { targetVel = hasInput ? transform.forward * speed : Vector3.zero; planarVel = transform.forward * planarVel.magnitude; }
            float accel;
            if (!hasInput || Vector3.Dot(targetVel, planarVel) < 0f || targetVel.sqrMagnitude < planarVel.sqrMagnitude * 0.81f)
                accel = planarVel.magnitude > walkSpeed * 1.1f ? runBrakeDecel : brakeDecel;
            else accel = IsCrouching ? crouchAccel : (runIntent ? runAccel : walkAccel);
            planarVel = Vector3.MoveTowards(planarVel, targetVel, accel * dt);

            IsMoving = planarVel.sqrMagnitude > 0.04f || hasInput;
            // 2026-12-26 Fable 7차 9번 「달리는 중 상태가 걷기 · 소음 3m」(45_1, 47_2): Shift · 방향을 떼는 순간 몸은 아직 달리는 속도로 미끄러지는데 판정만 바로 걷기로 떨어졌다
            // → 달리던 중이면 걷기 속도의 1.15배 아래로 느려질 때까지 달리기(소리 · 상태 글자)로 남긴다
            IsRunning = runIntent ? planarVel.magnitude > walkSpeed * 0.9f : IsRunning && !IsCrouching && planarVel.magnitude > walkSpeed * 1.15f;
            RunHeld = wantRun && hasInput;

            // 몸 방향: 조준 중이면 그쪽, 아니면 실제 진행 방향(관성 때문에 호를 그리며 돈다)
            Vector3 face = FaceDirection.HasValue ? FaceDirection.Value : (planarVel.sqrMagnitude > 0.04f ? planarVel : dir);
            face.y = 0f;
            if (ExternalTurn == 0 && (IsMoving || FaceDirection.HasValue) && face.sqrMagnitude > 0.0001f)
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
            if (!IsMoving || SilentMove || InTakedownNow) CurrentNoiseRadius = 0f; // 암살 소리는 PlayerTools가 따로 낸다(takedownNoise)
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

        bool CanStand() => CanRise(standHeight);

        bool CanRise(float to)
        {
            float from = cc.height;
            if (to <= from) return true;
            float r = cc.radius * 0.9f;
            // 공의 윗면을 지금 머리 높이에 맞추고 위로 훑는다. 2026-12-24: 공이 머리보다 30cm 위에서 시작해 덕트 천장(1.35m)과 처음부터 겹쳤고, SphereCast는 겹친 것을 세지 않아 통로 안에서 일어서 버렸다
            Vector3 origin = transform.position + Vector3.up * (from - r);
            return !Physics.SphereCast(origin, r, Vector3.up, out _, to - from + 0.05f, ~0, QueryTriggerInteraction.Ignore);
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

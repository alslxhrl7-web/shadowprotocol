using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// Humanoid Animator 파라미터를 캐릭터 상태에서 채운다(모델 루트, Animator 옆에 붙인다).
    /// Speed: 실제 이동 속도(m/s) — 블렌드 트리 임계값이 클립 고유 속도라 그 범위에서는 발이 미끄러지지 않는다.
    /// MoveScale: 가장 빠른 클립보다 빠를 때만 재생 속도를 올려 보폭을 맞춘다.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class CharacterAnimDriver : MonoBehaviour
    {
        public Transform mover;
        public PlayerController player;
        public GuardAI guard;
        CharacterProceduralPose pose;

        [Header("클립 고유 속도(m/s)")]
        public float runNatural = 3.2f;
        public float crouchWalkNatural = 1f;
        [Tooltip("플레이어 걷기 클립 고유 속도(0이면 걷기 고정 재생 안 함)")]
        public float walkNatural = 0f;
        public float maxMoveScale = 1.8f;
        [Tooltip("플레이어 Speed·MoveScale 파라미터 감쇠 시간(초)")]
        public float paramDamp = 0.08f;
        [Tooltip("기절체를 끌다 멈출 때 걷기→대기 전환 감쇠(초)")]
        public float dragStopDamp = 0.16f;
        [Tooltip("감속 중일 때 이만큼(초) 뒤의 속도로 동작을 고른다(애니메이터 1프레임 지연·감쇠를 메워 멈춘 몸에 걷기 동작이 남지 않게)")]
        public float stopLead = 0.03f;

        [Header("던지기")]
        public float throwDuration = 1.15f;
        [Tooltip("던지기 시작 후 손이 앞으로 나가는(물체를 놓는) 시점")]
        public float throwReleaseDelay = 0.6f;

        public float ThrowReleaseDelay => throwReleaseDelay;
        /// <summary>상체 레이어를 계속 켠다(전투 막기). 상체 레이어에 Block 상태(클립)가 있을 때만 효과가 있다.</summary>
        [System.NonSerialized] public bool HoldUpperLayer;
        /// <summary>이 시각(Time.time)까지 웅크림·이동 속도 값을 그대로 둔다 — 암살 크로스페이드 동안(PlayerTools)</summary>
        [System.NonSerialized] public float HoldCrouchUntil = -1f;

        static readonly int HSpeed = Animator.StringToHash("Speed");
        static readonly int HCrouch = Animator.StringToHash("Crouch");
        static readonly int HMoveScale = Animator.StringToHash("MoveScale");
        static readonly int HThrow = Animator.StringToHash("Throw");
        static readonly int HSearching = Animator.StringToHash("Searching");
        static readonly int HDown = Animator.StringToHash("Down");
        static readonly int HBlockState = Animator.StringToHash("Block"), HBlockPath = Animator.StringToHash("UpperBody.Block");

        Animator anim;
        Vector3 last;
        float speed, crouch, crouchVel, layerW, throwTimer, talkTimer, lastV;
        bool kneelRise; // 무릎 꿇은 대기(멈춰 웅크림)에서 일어나는 중
        PlayerTools dragTools;
        bool dragBack; // 끄는 중 마지막 이동이 뒷걸음이었음(멈춰도 걷기 클립 거꾸로 재생 유지)
        bool hasCrouch, hasThrow, hasSearch, hasDown;

        public Animator Animator => anim;
        public float Speed => speed;

        /// <summary>걸음이 아닌 이동(전투에서 밀려남)은 속도에 넣지 않는다 — 밀려나며 앞으로 걷는 동작이 나왔다(2026-12-07)</summary>
        public void IgnoreMove(Vector3 d) => last += d;

        void Awake()
        {
            anim = GetComponent<Animator>();
            anim.applyRootMotion = false;
        }

        void Start()
        {
            if (mover == null) mover = transform.parent != null ? transform.parent : transform;
            if (player == null) player = GetComponentInParent<PlayerController>();
            if (guard == null) guard = GetComponentInParent<GuardAI>();
            pose = GetComponent<CharacterProceduralPose>();
            last = mover.position;
            if (anim.runtimeAnimatorController != null)
            {
                foreach (var p in anim.parameters)
                {
                    if (p.nameHash == HCrouch) hasCrouch = true;
                    else if (p.nameHash == HThrow) hasThrow = true;
                    else if (p.nameHash == HSearching) hasSearch = true;
                    else if (p.nameHash == HDown) hasDown = true;
                }
            }
        }

        // 2026-11-30: Update → LateUpdate. Update에서 재면 NavMeshAgent(스크립트 Update 뒤에 이동)의 "지난 프레임 이동량"을
        // "이번 프레임 dt"로 나눠, dt가 0.012↔0.016로만 흔들려도 Speed가 ±4%, 한 프레임 끊기면(dt 0.13) 1.9→0.2로 떨어져
        // 걷기·대기가 섞이며 발이 미끄러졌다. LateUpdate는 에이전트·CharacterController 이동이 모두 끝난 뒤라 같은 프레임의
        // 이동량과 dt가 짝이 맞는다(애니메이터는 다음 프레임에 반영 — 일정한 1프레임 지연).
        void LateUpdate()
        {
            if (anim.runtimeAnimatorController == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 d = mover.position - last;
            last = mover.position;
            d.y = 0f;
            float inst = d.magnitude / dt;
            if (inst > 15f) inst = speed; // 순간이동(체크포인트 등)은 무시
            speed = Mathf.Lerp(speed, inst, 1f - Mathf.Exp(-10f * dt));
            if (speed < 0.05f) speed = 0f;

            bool down = guard != null && guard.ShowDown;
            if (down) speed = 0f;

            float top = runNatural;
            if (player != null && hasCrouch)
            {
                // 2026-12-03: 지수 방식은 첫 프레임에 가장 크게 움직여(18%) 웅크림을 풀 때 골반이 한 프레임 9cm 튀었다
                // → 처음엔 천천히 출발해 가속했다 멈추는 SmoothDamp(전체 시간은 비슷, 한 프레임 최대 약 3cm)
                // 끌기 27차: 암살이 시작되면 입력이 꺼져 웅크림이 풀리는데, 크로스페이드(웅크림 → 선 찌르기) 동안 나가는 쪽 웅크림까지 풀리면
                // 골반이 두 겹으로 솟았다(제압 시작 F32~F33 초속 5~10m) → 크로스페이드가 끝날 때까지는 붙잡는다(그 뒤엔 이동 상태 가중치가 0이라 안 보임)
                if (Time.time < HoldCrouchUntil) crouchVel = 0f;
                else
                {
                    // 2026-12-11 웅크려 걷기 시험: 경비 옆에 멈춰 웅크린 자세(무릎 꿇은 대기, 골반 0.42 m)에서 바로 달리면 꿇기에서 빠지는 것과
                    // 웅크림 풀기가 겹쳐 0.24초 만에 골반이 0.57 m 솟았다(최대 프레임당 11 cm = 초속 5.5 m). 꿇은 대기에서 일어날 때만 0.26초로 천천히.
                    // 걷다가 일어나기(골반 0.71 → 1.0 m)는 그대로 0.15초.
                    if (player.IsCrouching) kneelRise = false;
                    else if (!kneelRise && crouch > 0.95f && anim.GetFloat(HSpeed) < 0.3f) kneelRise = true;
                    if (crouch < 0.05f) kneelRise = false;
                    crouch = Mathf.SmoothDamp(crouch, player.IsCrouching ? 1f : 0f, ref crouchVel, kneelRise ? 0.26f : 0.15f, Mathf.Infinity, dt); // 0.11 → 0.15(2026-12-04): 경사에서 꿇고 일어날 때 골반이 프레임당 9~10cm 움직였다
                }
                anim.SetFloat(HCrouch, crouch);
                top = Mathf.Lerp(runNatural, crouchWalkNatural, crouch);
            }
            float animSpeed = speed;
            float scale = speed > top ? Mathf.Min(speed / top, maxMoveScale) : 1f;
            // 플레이어(2026-12-03, GHOST-7 로봇 클립): 게임 속도가 클립 고유 속도보다 느릴 때(웅크림 1.2 vs 1.61, 달리기 5.0 vs 5.87)
            // 블렌드 트리가 대기·걷기 클립을 섞으면 보폭이 줄고 동작이 흐려진다 → 그 클립만 재생하고 재생 속도를 낮춰 보폭을 맞춘다.
            if (player != null)
            {
                // 2026-12-03 사람처럼 조작 시험(ShadowProtocolHumanProbe) 결과로 다시 짬:
                // - 속도는 위치 변화를 부드럽게 한 값 대신 플레이어가 아는 실제 이동 속도(지연 없음) — 출발·정지 때 대기/걷기 동작이 남던 문제
                // - 걸을 땐 걷기 클립만, 달릴 땐 달리기 클립만 재생하고 보폭은 재생 속도로 맞춘다 — 둘을 섞는 구간(1.4~5.9 m/s)에서
                //   다리 자세가 평균나 발이 바닥을 15cm 파고들고, 섞기를 켜고 끄는 순간 골반이 16~18cm 튀었다
                float v = player.PlanarVelocity.magnitude;
                // 2026-12-07: 대기로 넘어가는 것이 몸이 거의 선 뒤(웅크림 0.5 m/s 미만, 그 뒤 0.03초면 정지)에야 시작해
                // 멈춘 몸에 걷기 가중치 0.64~0.85가 1~2프레임 남았다 → 감속 중이면 stopLead초 뒤 속도로 고른다
                float vNow = v;
                if (v < lastV) v = Mathf.Max(0f, v - (lastV - v) / dt * stopLead);
                lastV = vNow;
                animSpeed = v;
                scale = 1f;
                if (crouch > 0.5f)
                {
                    // 보폭을 줄인 만큼(CharacterProceduralPose.CrouchStrideNow) 걸음을 빠르게 — 발이 미끄러지지 않게(2026-12-08)
                    float stride = pose != null ? pose.CrouchStrideNow : 1f;
                    if (v > crouchWalkNatural * 0.35f) { animSpeed = crouchWalkNatural; scale = Mathf.Clamp(v / (crouchWalkNatural * stride), 0.55f, maxMoveScale); }
                }
                else if (player.IsRunning)
                { animSpeed = runNatural; scale = Mathf.Clamp(v / runNatural, 0.55f, maxMoveScale); }
                else if (walkNatural > 0f && v > walkNatural * 0.35f)
                { animSpeed = walkNatural; scale = Mathf.Clamp(v / walkNatural, 0.55f, maxMoveScale); }
                // 기절체 끌기(2026-12-08): 몸 쪽을 보고 뒷걸음 — 걷기 클립을 거꾸로 재생(MoveScale 음수)해 발이 몸 이동과 같은 쪽으로 딛게
                if (dragTools == null) dragTools = player.GetComponent<PlayerTools>();
                // 멈출 때도 방향을 유지한다: 속도가 줄어 걷기 분기에서 빠지면 scale이 +1로 돌아가 걷기 동작이 섞여 있는 동안
                // 재생 방향이 2프레임 만에 뒤집혀 다리가 튀었다(끌기 9차 멈춤 F276 허벅지 18°/프레임) → 끄는 동안 마지막으로 뒤로 걸었으면 음수 유지
                if (dragTools != null && dragTools.Dragging != null)
                {
                    if (v > 0.1f) dragBack = Vector3.Dot(player.PlanarVelocity, player.transform.forward) < 0f;
                    if (dragBack) scale = -scale;
                }
                else dragBack = false;
                // 클립이 바뀌는 순간만 부드럽게(0.08초). 단 멈춤(대기) 쪽으로 내려갈 때는 0.03초:
                // 몸은 제동 16 m/s²로 0.1초 만에 서는데 0.08초 감쇠면 선 뒤 2~3프레임 걷기 동작이 남았다(2026-12-04, 발은 발 고정 IK가 붙든다)
                float curSpeed = anim.GetFloat(HSpeed);
                bool toIdle = animSpeed < curSpeed - 0.05f && v < Mathf.Max(walkNatural, crouchWalkNatural) * 0.35f;
                // 웅크려 멈추면 대기 = 한쪽 무릎 꿇기(골반 19cm 내려감)라 빠르면 골반이 프레임당 8cm 떨어졌다 → 0.12초로 천천히 꿇는다
                // (0.12는 멈춘 뒤 웅크려 걷기 동작이 3~4프레임 남아 0.07로 절충)
                float dmp = toIdle ? (crouch > 0.5f ? 0.07f : 0.03f) : paramDamp;
                // 끄는 중(뒷걸음 0.94 m/s)에는 멈춤도 평소 감쇠로: 0.03초면 걷기→대기가 1~2프레임에 바뀌어 놓인 발이 클립을 따라 초속 5m로 움직였다(끌기 11차 멈춤)
                // 2026-12-08: 0.08초여도 멈추는 순간 클립 발이 방향을 뒤집으며 초속 3m로 움직여(끌기 F375 정강이 8.4cm/프레임², 클립 자체 5.6) → dragStopDamp초
                if (toIdle && dragTools != null && dragTools.Dragging != null) dmp = dragStopDamp;
                // 암살 크로스페이드 동안은 나가는 이동 상태를 그대로 둔다(끌기 27차: 끌려가는 몸 이동으로 Speed가 0→0.3 오르며 웅크려 걷기가 섞여 골반이 더 솟음)
                if (Time.time >= HoldCrouchUntil)
                {
                    anim.SetFloat(HSpeed, animSpeed, dmp, dt);
                    anim.SetFloat(HMoveScale, scale, dmp, dt);
                }
            }
            else
            {
                anim.SetFloat(HSpeed, animSpeed);
                anim.SetFloat(HMoveScale, scale);
            }

            if (guard != null)
            {
                if (hasSearch) anim.SetBool(HSearching, guard.IsLookingAround && !down);
                if (hasDown) anim.SetBool(HDown, down);
            }

            // 상체 레이어(1번): 플레이어 던지기 / 경비 무전
            if (anim.layerCount > 1)
            {
                throwTimer -= dt;
                talkTimer -= dt;
                float target = (throwTimer > 0f || (talkTimer > 0f && !down)) ? (throwTimer > 0f ? 1f : 0.85f) : 0f;
                if (HoldUpperLayer && (anim.HasState(1, HBlockState) || anim.HasState(1, HBlockPath))) target = 1f;
                layerW = Mathf.MoveTowards(layerW, target, dt * 5f);
                anim.SetLayerWeight(1, layerW);
            }
        }

        public void PlayThrow()
        {
            if (anim.runtimeAnimatorController == null || !hasThrow) return;
            anim.SetTrigger(HThrow);
            throwTimer = throwDuration;
            layerW = Mathf.Max(layerW, 0.6f);
        }

        public void Talk(float seconds)
        {
            talkTimer = Mathf.Max(talkTimer, seconds);
        }
    }
}

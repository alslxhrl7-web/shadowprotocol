using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace ShadowProtocol
{
    public enum GuardState { Patrol, Suspicious, Alert, Search }

    /// <summary>
    /// 경비병 AI. Patrol -> Suspicious -> Alert(Chase) -> Search -> Patrol.
    /// 시야(각도·거리·Raycast 가림)와 청각(소음 반경)으로 플레이어를 감지한다.
    /// 기절(등 뒤 제압), 기절한 동료 발견 시 경보, 적응형 지휘(GuardDirector)의 순찰 변경을 지원한다.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class GuardAI : MonoBehaviour
    {
        public static readonly List<GuardAI> All = new List<GuardAI>();
        /// <summary>(경비, 이전 상태, 새 상태)</summary>
        public static event Action<GuardAI, GuardState, GuardState> StateChanged;
        public static event Action<GuardAI> KnockedOutEvent;
        /// <summary>(발견한 경비, 기절한 경비)</summary>
        public static event Action<GuardAI, GuardAI> BodyFound;

        [Header("References")]
        public PlayerController player;
        [Tooltip("무전 자막에 쓰는 호출명")]
        public string callSign = "경비";

        [Header("Patrol")]
        public Transform[] patrolPoints;
        public float waitAtPoint = 1.5f;
        public float patrolSpeed = 1.5f;
        [Tooltip("순찰 지점별 대기 시간 배율(적응형 지휘가 자주 쓰는 구역 쪽을 늘린다)")]
        public float[] pointWaitScale;
        [Tooltip("설계 대기 배율(순찰 지점별). 적응형 지휘가 pointWaitScale을 정하기 전, 그리고 정할 때의 출발값")]
        public float[] designWaitScale;
        [Header("출발 신호(2026-12-12: 사람이 감독관 박자를 들을 수 있게)")]
        [Tooltip("이 순찰 지점에서 기다림을 끝내고 출발할 때 혼잣말 자막과 3D 소리를 낸다. -1이면 없음")]
        public int departSignalPoint = -1;
        [Tooltip("돌려 쓰는 혼잣말(가까이 있을 때만 자막)")]
        public string[] departLines;
        [Tooltip("VarcoSound 소리 이름(없으면 AudioManager 딸깍)")]
        public string departSound = "gate_creak";
        public float departHearRadius = 18f;
        int departLineIdx;
        /// <summary>마지막 출발 신호 시각(Time.time, 없으면 음수) — 시험 봇 기록용</summary>
        public float LastDepartSignal { get; private set; } = -100f;

        void DepartSignal()
        {
            LastDepartSignal = Time.time;
            Vector3 at = transform.position + Vector3.up * 1.2f;
            if (!VarcoSound.PlayAt(departSound, at, 0.75f, 2f, departHearRadius, 0.06f))
            {
                var am = AudioManager.Instance;
                if (am != null) am.PlayAt(am.uiClick, at, 0.8f, 1.5f, departHearRadius, 0.6f);
            }
            string line = departLines != null && departLines.Length > 0 ? departLines[departLineIdx++ % departLines.Length] : null;
            bool near = player != null && Vector3.Distance(player.transform.position, transform.position) <= departHearRadius;
            if (!string.IsNullOrEmpty(line) && near) GuardDirector.Say($"<color=#9FB4C8>{(string.IsNullOrEmpty(callSign) ? name : callSign)}</color>  <i>(혼잣말)</i> {line}", 2.6f);
            Debug.Log($"[ShadowProtocol] {name} 출발 신호: {line} (가까움 {near})");
        }
        /// <summary>지점 i에서 기다리는 배율: 적응형 값 → 설계 값 → 1</summary>
        public float WaitScaleAt(int i)
        {
            var a = pointWaitScale ?? designWaitScale;
            return a != null && i >= 0 && i < a.Length ? a[i] : 1f;
        }

        [Header("Post (고정 감시형)")]
        [Tooltip("켜면 첫 순찰 지점(초소)에 서서, 그 지점 회전 방향을 중심으로 좌우를 둘러본다")]
        public bool stationary;
        public float scanAngle = 55f;
        public float scanSpeed = 0.6f;

        [Tooltip("올려다보는 시야 한계(도). 캣워크 바로 아래에서는 못 본다")]
        public float lookUpLimit = 35f;

        [Header("Light")]
        [Tooltip("플레이어 위치 밝기 0→1일 때 시야 거리 배율")]
        public float darkRangeFactor = 0.6f;
        public float brightRangeFactor = 1.15f;

        [Header("Speeds")]
        public float suspiciousSpeed = 2f;
        public float chaseSpeed = 4.2f;
        public float searchSpeed = 2.4f;

        [Header("Vision")]
        public float viewDistance = 10f;
        [Range(10f, 180f)] public float viewAngle = 90f;
        public float eyeHeight = 1.6f;
        [Tooltip("이 거리 안이면 등 뒤라도 기척을 느낀다")]
        public float proximityRadius = 1.6f;
        public LayerMask sightMask = ~0;

        [Header("Suspicion")]
        public float suspicionRiseRate = 1f;
        public float suspicionDecayRate = 0.2f;
        [Range(0f, 1f)] public float suspiciousThreshold = 0.25f;

        [Header("Chase / Search")]
        public float loseSightTime = 2.5f;
        public float searchDuration = 10f;
        public float searchRadius = 6f;
        public float catchDistance = 1.2f;
        [Tooltip("경보(!) 진입 후 이 시간이 지나야 체포할 수 있다. 바로 옆에서 들켜도 도망칠 틈을 준다.")]
        public float alertReactionTime = 0.6f;
        [Tooltip("무전으로 마지막 목격 위치를 공유하는 반경")]
        public float alertShareRadius = 22f;

        [Header("Hearing")]
        public float hearingMultiplier = 1f;
        public const float HearBodyRadius = 0.35f;
        public static int HeardSteps; // 시험 기록용
        [Range(0f, 1f)] public float wallMuffle = 0.55f;

        public bool IsKnockedOut { get; private set; }
        public float KnockedOutTime { get; private set; }
        /// <summary>기절 판정 후 쓰러지는 모습을 늦추는 시간(암살 연출에서 타격 순간에 맞춤)</summary>
        [System.NonSerialized] public float FallDelay;
        /// <summary>쓰러지는 애니메이션(뒤로 넘어가는 HitFall 클립)을 보여 줄 때인가. 무너져 내리는 중(Crumple)에는 클립을 틀지 않는다</summary>
        public bool ShowDown => FallShown && !Crumple;
        /// <summary>쓰러지기 시작했는가(클립이든 무너져 내림이든)</summary>
        public bool FallShown => IsKnockedOut && Time.time >= KnockedOutTime + FallDelay;
        /// <summary>쓰러지기 시작한 뒤 지난 시간(초, 게임 시간). 아직이면 음수</summary>
        public float FallTime => IsKnockedOut ? Time.time - (KnockedOutTime + FallDelay) : -1f;
        /// <summary>
        /// 2026-12-22 「찔린 경비가 꼿꼿이 서 있다가 다리를 하늘로 든 채 넘어진다」: 쓰러짐 클립(HitFall)은 주먹에 맞아 뒤로 날아가는 동작이라
        /// 칼에 찔린 몸에는 맞지 않았다 → 지상에서 칼에 찔린 경비는 클립 대신 무릎부터 꺾여 옆으로 무너진다(CharacterProceduralPose.Combat.cs ApplyCrumple).
        /// PlayerTools가 찌르기 전에 켠다. 끌기 시작하면 자세 코드가 끄고 누운 클립 자세로 넘긴다(끌기는 누운 자세 기준으로 맞춰져 있다).
        /// </summary>
        [System.NonSerialized] public bool Crumple;
        /// <summary>쓰러지는 동작이 끝나 바닥에 누웠다(끌기 허용). 그 전에 잡으면 팔을 든 채 서 있는 몸을 끌어 두 인물이 겹쳤다(2026-12-11).</summary>
        public bool Settled => IsKnockedOut && Time.time >= KnockedOutTime + FallDelay + SettleTime;
        public const float SettleTime = 1.5f;
        /// <summary>기절한 위치(무전이 끊긴 곳). 동료는 여기로 확인하러 온다.</summary>
        public Vector3 KnockedOutPosition { get; private set; }
        /// <summary>다른 경비가 이 기절체를 발견했다</summary>
        public bool BodyDiscovered { get; set; }
        public bool BeingDragged { get; set; }
        // ---------------- 2026-12-25 Fable 2차 8번 「시체를 컨테이너 그늘이나 바다에 숨기면 확인 실패」 ----------------
        /// <summary>바다에 빠뜨렸다(PlayerTools.ToggleDrag가 부두 끝에서 놓으면)</summary>
        public bool Sunk { get; set; }
        /// <summary>숨긴 몸: 바다에 빠졌거나, 밝지 않은 곳(밝기 HideBrightness 미만)에서 컨테이너 1.5m 안 — 동료가 보지 못한다(0.5초마다 다시 잰다)</summary>
        public bool BodyHidden
        {
            get
            {
                if (Sunk) return true;
                if (Time.time < hiddenCheckAt) return hiddenCache;
                hiddenCheckAt = Time.time + 0.5f;
                Vector3 p = transform.position + Vector3.up * 0.3f;
                hiddenCache = false;
                if (LightZone.BrightnessAt(p) < HideBrightness)
                    foreach (var c in Physics.OverlapSphere(p, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        for (Transform t = c.transform; t != null; t = t.parent) if (t.name.Contains("Container")) { hiddenCache = true; break; }
                        if (hiddenCache) break;
                    }
                return hiddenCache;
            }
        }
        public const float HideBrightness = 0.9f;
        float hiddenCheckAt; bool hiddenCache;
        public GuardState State { get; private set; } = GuardState.Patrol;
        public float Suspicion { get; private set; }
        /// <summary>2026-12-25 Fable 3번: 이 거리(m) 밖에서는 의심도가 0 → 1까지 최소 MinFillSeconds초 걸린다</summary>
        public const float NearSightDistance = 3f, MinFillSeconds = 1.6f; // 1.5초 지시에 프레임 오차 여유(시험 5m 1.49초)
        float lastSightDist, fillStartDist;
        /// <summary>주인공을 마지막으로 본 뒤 지난 시간(초). 전투 이탈 판정(PlayerCombat)이 본다</summary>
        public float TimeSinceSeen => timeSinceSeen;
        public bool CanSeePlayer { get; private set; }
        /// <summary>사람 플레이 대역(PlayTour) 전용: 켜면 주인공을 보지도 듣지도 않는다</summary>
        public static bool IgnorePlayer;
        public Vector3 LastKnownPosition { get; private set; }
        /// <summary>멈춰서 두리번거리는 중(수색·의심 조사)</summary>
        public bool IsLookingAround { get; private set; }
        public float EffectiveViewDistance => viewDistance * (State == GuardState.Alert ? 1.3f : 1f);
        public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;
        public int PatrolIndex => patrolIndex;
        public float WaitTimer => waitTimer;

        NavMeshAgent agent;
        NavMeshPath scratchPath;
        int patrolIndex;
        float waitTimer;
        float timeSinceSeen = 999f;
        float searchTimer;
        float lookTimer;
        float baseYaw;
        bool hasLookBase;
        bool investigating;
        float repathTimer;
        float alertTime;
        /// <summary>경보 단계에 들어온 뒤 지난 시간(권총 GuardPistol이 반응 시간을 본다)</summary>
        public float AlertTime => alertTime;
        float homeYaw;
        float scanPhase;
        float bodyCheckTimer;
        bool frozen;
        Vector3? priorityPoint;

        public static Color ColorFor(GuardState s)
        {
            switch (s)
            {
                case GuardState.Suspicious: return new Color(1f, 0.85f, 0.2f);
                case GuardState.Search: return new Color(1f, 0.55f, 0.15f);
                case GuardState.Alert: return new Color(1f, 0.2f, 0.2f);
                default: return new Color(0.35f, 0.95f, 0.45f);
            }
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            scratchPath = new NavMeshPath();
            if (!TryGetComponent(out combat)) combat = gameObject.AddComponent<GuardCombat>();
        }

        GuardCombat combat;
        public GuardCombat Combat => combat;

        /// <summary>동료가 전투에 들어갔다: 그 위치로 경보(추격) 상태로 합류</summary>
        public void JoinCombat(Vector3 position)
        {
            if (IsKnockedOut) return;
            LastKnownPosition = position;
            timeSinceSeen = 0f;
            if (State != GuardState.Alert) EnterState(GuardState.Alert);
        }

        void OnEnable()
        {
            All.Add(this);
            NoiseSystem.OnNoise += HandleNoise;
        }

        void OnDisable()
        {
            All.Remove(this);
            NoiseSystem.OnNoise -= HandleNoise;
        }

        /// <summary>2026-12-25 Fable 2차 9번 「앉아 걷기 속도를 순찰 걷기의 90% 이상」: 순찰 속도 상한(m/s). 앉아 걷기 PlayerController.CrouchSpeedMin 1.35 ÷ 1.48 = 91%</summary>
        public const float PatrolSpeedMax = 1.48f;

        void Start()
        {
            patrolSpeed = Mathf.Min(patrolSpeed, PatrolSpeedMax); // 씬 저장값(야드 경비 1.9 · 나머지 1.5)을 덮는다. 밤 배치(NightLayout)는 순찰점만 바꾼다
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            // 에이전트는 꺼진 채 저장된다(NavBootstrap 설명 참고). 모든 OnEnable 이후인 여기서 NavMesh를 확인하고 켠다.
            if (!NavBootstrap.EnableAgent(agent)) Debug.LogWarning($"[ShadowProtocol] {name}: NavMesh에 올리지 못함");
            LastKnownPosition = transform.position;
            patrolIndex = 0;
            RefreshHome();
            scanPhase = Random.value * Mathf.PI * 2f;
            bodyCheckTimer = Random.value * 0.2f;
            EnterState(GuardState.Patrol);
        }

        void RefreshHome()
        {
            homeYaw = (patrolPoints != null && patrolPoints.Length > 0 && patrolPoints[0] != null) ? patrolPoints[0].eulerAngles.y : transform.eulerAngles.y;
        }

        void Update()
        {
            if (IsKnockedOut) return;
            if (agent == null || !agent.isOnNavMesh) return;
            if (GameManager.IsOver || !GameManager.GameplayActive)
            {
                agent.isStopped = true;
                frozen = true;
                CanSeePlayer = false;
                return;
            }
            if (frozen)
            {
                frozen = false;
                agent.isStopped = false;
            }

            float dt = Time.deltaTime;
            repathTimer -= dt;

            float sight = IgnorePlayer ? 0f : EvaluateSight();
            CanSeePlayer = sight > 0f;

            if (CanSeePlayer)
            {
                LastKnownPosition = player.transform.position;
                timeSinceSeen = 0f;
                float mult = State == GuardState.Search ? 1.75f : (State == GuardState.Suspicious ? 1.25f : 1f);
                float rise = suspicionRiseRate * sight * mult;
                // 2026-12-25 Fable 블라인드 평가 3번 「발각 전 경고」: 3m 밖에서는 0 → 100%가 최소 1.5초(초당 1/1.5 넘게 오르지 않는다). 예전엔 가까운 정면에서 0.4초 만에 찼다
                // 기준은 「보기 시작한 거리」: 3.5m에서 보고 의심하며 다가와 3m 안이 되어도 상한은 그대로(시험: 3.5m에서 1.17초였다)
                if (Suspicion < 0.02f) fillStartDist = lastSightDist;
                if (Mathf.Max(lastSightDist, fillStartDist) > NearSightDistance) rise = Mathf.Min(rise, 1f / MinFillSeconds);
                Suspicion += rise * dt;
            }
            else
            {
                timeSinceSeen += dt;
                if (ShouldDecay()) Suspicion -= suspicionDecayRate * dt;
            }
            Suspicion = Mathf.Clamp01(Suspicion);

            bodyCheckTimer -= dt;
            if (bodyCheckTimer <= 0f)
            {
                bodyCheckTimer = 0.2f;
                CheckForBodies();
            }

            IsLookingAround = false;
            switch (State)
            {
                case GuardState.Patrol: UpdatePatrol(dt); break;
                case GuardState.Suspicious: UpdateSuspicious(dt); break;
                case GuardState.Alert: UpdateAlert(dt); break;
                case GuardState.Search: UpdateSearch(dt); break;
            }
        }

        bool ShouldDecay()
        {
            switch (State)
            {
                case GuardState.Patrol: return true;
                case GuardState.Suspicious: return investigating;
                default: return false;
            }
        }

        // ---------------- States ----------------

        void EnterState(GuardState next)
        {
            var prev = State;
            State = next;
            waitTimer = 0f;
            hasLookBase = false;
            investigating = false;
            repathTimer = 0f;
            if (agent.isOnNavMesh) agent.isStopped = false;

            switch (next)
            {
                case GuardState.Patrol:
                    Suspicion = 0f;
                    agent.speed = patrolSpeed;
                    if (patrolPoints != null && patrolPoints.Length > 0)
                    {
                        patrolIndex = NearestPatrolIndex();
                        SetDest(patrolPoints[patrolIndex].position);
                    }
                    break;
                case GuardState.Suspicious:
                    agent.speed = suspiciousSpeed;
                    SetDest(LastKnownPosition);
                    break;
                case GuardState.Alert:
                    Suspicion = 1f;
                    agent.speed = chaseSpeed;
                    alertTime = 0f;
                    ShareAlert();
                    break;
                case GuardState.Search:
                    // 2026-12-12: 경보 중 의심도는 1로 고정되고 수색 중에는 줄지 않아, 경보 → 수색 다음 프레임에 UpdateSearch가 "의심도 1 → 경보"로
                    // 되돌렸다(1초에 39번 왕복, 그때마다 무전 · 동료 호출, 수색이 끝나지 않음). 다시 보여야만 경보로 돌아가게 1 아래로 둔다
                    Suspicion = Mathf.Clamp(Suspicion, 0.6f, 0.95f);
                    agent.speed = searchSpeed;
                    searchTimer = searchDuration;
                    // 플레이어가 자주 숨던 엄폐물부터 확인(적응형 지휘)
                    priorityPoint = GuardDirector.Instance != null ? GuardDirector.Instance.PreferredSearchPoint(LastKnownPosition, this) : null;
                    SetDest(priorityPoint ?? LastKnownPosition);
                    break;
            }
            if (prev != next) StateChanged?.Invoke(this, prev, next);
        }

        void UpdatePatrol(float dt)
        {
            agent.speed = patrolSpeed;
            if (Suspicion >= 1f) { EnterState(GuardState.Alert); return; }
            if (Suspicion >= suspiciousThreshold) { EnterState(GuardState.Suspicious); return; }
            if (patrolPoints == null || patrolPoints.Length == 0) return;

            if (stationary)
            {
                // 초소에서 좌우로 천천히 둘러본다
                if (Arrived())
                {
                    float y = homeYaw + Mathf.Sin(Time.time * scanSpeed + scanPhase) * scanAngle;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, y, 0f), 1f - Mathf.Exp(-3f * dt));
                }
                return;
            }

            if (Arrived())
            {
                waitTimer += dt;
                LookAround(dt, 35f);
                float scale = WaitScaleAt(patrolIndex);
                if (waitTimer >= waitAtPoint * scale)
                {
                    if (patrolIndex == departSignalPoint) DepartSignal();
                    waitTimer = 0f;
                    hasLookBase = false;
                    patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
                    SetDest(patrolPoints[patrolIndex].position);
                }
            }
        }

        void UpdateSuspicious(float dt)
        {
            agent.speed = suspiciousSpeed;
            if (Suspicion >= 1f) { EnterState(GuardState.Alert); return; }

            if (CanSeePlayer)
            {
                investigating = false;
                hasLookBase = false;
                SetDestThrottled(LastKnownPosition);
                FaceTowards(player.transform.position, dt);
            }
            else if (!investigating && Arrived())
            {
                investigating = true;
                hasLookBase = false;
            }

            if (investigating)
            {
                IsLookingAround = true;
                LookAround(dt, 80f);
                if (Suspicion <= 0f) EnterState(GuardState.Patrol);
            }
        }

        void UpdateAlert(float dt)
        {
            agent.speed = combat.Engaged ? patrolSpeed : chaseSpeed; // 근접전에서는 걸어서 간격을 좁힌다(달리다 툭 서지 않게)
            Suspicion = 1f;
            alertTime += dt;

            // 시야를 잃은 직후 잠깐은 플레이어의 움직임을 직감으로 따라간다.
            if (!CanSeePlayer && timeSinceSeen < 0.75f && player != null &&
                (player.transform.position - transform.position).sqrMagnitude < 64f)
                LastKnownPosition = player.transform.position;

            SetDestThrottled(LastKnownPosition);

            if (player != null)
            {
                Vector3 d = player.transform.position - transform.position;
                float vertical = Mathf.Abs(d.y);
                d.y = 0f;
                // 2026-12-07: 붙잡을 거리면 즉시 실패 대신 근접전(GuardCombat). 플레이어 전투 컴포넌트가 없을 때만 예전처럼 실패.
                // 근접전은 조금 먼 거리에서 시작해야 추격 속도에서 멈출 수 있다(붙잡기 거리에서 들어가면 플레이어를 밀었다)
                bool melee = PlayerCombat.Instance != null;
                float reach = melee ? Mathf.Max(catchDistance, CombatSettings.Current.guardEngageDistance) : catchDistance;
                if (melee && !combat.Engaged) // 반응 중에 몸으로 밀고 들어가지 않는다. 멀어지면 다시 쫓는다
                {
                    if (alertTime < alertReactionTime && d.magnitude <= CombatSettings.Current.guardAttackRange) combat.Hold();
                    else agent.isStopped = false;
                }
                bool inReach = d.magnitude <= reach && vertical < 1.5f && (!melee || CombatAnim.Clear(transform, player.transform)); // 벽·철망 너머는 아니다
                if (alertTime >= alertReactionTime && inReach && !combat.Engage())
                {
                    GameManager.Instance?.PlayerCaught(this);
                    return;
                }
            }

            if (!CanSeePlayer && timeSinceSeen >= loseSightTime &&
                (Arrived() || timeSinceSeen > loseSightTime + 4f))
            {
                EnterState(GuardState.Search);
            }
        }

        void UpdateSearch(float dt)
        {
            agent.speed = searchSpeed;
            if (Suspicion >= 1f) { EnterState(GuardState.Alert); return; }

            if (CanSeePlayer)
            {
                SetDestThrottled(LastKnownPosition);
                FaceTowards(player.transform.position, dt);
                waitTimer = 0f;
            }

            searchTimer -= dt;

            if (Arrived())
            {
                waitTimer += dt;
                IsLookingAround = true;
                LookAround(dt, 60f);
                if (waitTimer >= (priorityPoint.HasValue ? 2.2f : 1.2f))
                {
                    waitTimer = 0f;
                    hasLookBase = false;
                    priorityPoint = null;
                    SetDest(RandomSearchPoint());
                }
            }

            if (searchTimer <= 0f && !CanSeePlayer)
                EnterState(GuardState.Patrol);
        }

        // ---------------- Perception ----------------

        /// <summary>0이면 안 보임. 0보다 크면 의심 게이지 상승 배율.</summary>
        /// <summary>2026-12-25 Fable 3차 5번 「체크포인트 재시작 뒤 5초 동안 못 보게」: 이 시각(Time.time) 전에는 경비가 주인공을 보지 못한다</summary>
        public static float BlindUntil;
        public const float CheckpointBlindSeconds = 5f;
        /// <summary>2026-12-25 Fable 3차 4번: 밝은 곳(밝기 BrightFrontLight 이상) 정면(±BrightFrontAngle°) BrightFrontRange m 안은 앉아 있어도 보이고 의심이 2초 안에 찬다</summary>
        public const float BrightFrontRange = 10f, BrightFrontAngle = 30f, BrightFrontLight = 0.9f /* 화면 「밝음」 기준(GameUI)과 같다 */, BrightFrontSight = 0.6f;
        float EvaluateSight()
        {
            if (player == null) return 0f;
            if (Time.time < BlindUntil) return 0f;

            Vector3 eye = EyePosition;
            Vector3 toPlayer = player.CenterPoint - eye;
            Vector3 flat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float dist = flat.magnitude;
            lastSightDist = dist;

            float light = Mathf.Lerp(darkRangeFactor, brightRangeFactor, Mathf.Clamp01(player.Brightness));
            float range = EffectiveViewDistance * player.VisibilityRangeFactor * light;
            float angle = dist > 0.001f ? Vector3.Angle(transform.forward, flat) : 0f;
            bool brightFront = player.Brightness >= BrightFrontLight && angle <= BrightFrontAngle && dist <= BrightFrontRange && Mathf.Abs(toPlayer.y) < 1.5f;
            if (brightFront) range = Mathf.Max(range, BrightFrontRange + 0.5f);
            if (dist > range) return 0f;

            float halfAngle = viewAngle * 0.5f;
            bool inCone = angle <= halfAngle;
            // 2026-12-12: 위아래 시야 제한이 없어 캣워크(높은 길) 바로 아래 경비가 3.2m 머리 위를 정면처럼 봤다.
            // 사람은 걸으며 거의 올려다보지 않는다: 눈보다 1.2m 넘게 위면 올려다보는 각이 lookUpLimit(경보 중 60°)을 넘을 때 못 본다
            if (toPlayer.y > 1.2f && Mathf.Atan2(toPlayer.y, Mathf.Max(dist, 0.01f)) * Mathf.Rad2Deg > (State == GuardState.Alert ? 60f : lookUpLimit)) inCone = false;
            bool felt = Mathf.Abs(toPlayer.y) < 1.5f && dist <= proximityRadius * (player.IsCrouching ? 0.6f : 1f);
            if (!inCone && !felt) return 0f;

            if (!HasLineOfSight(eye, player.HeadPoint) && !HasLineOfSight(eye, player.CenterPoint))
                return 0f;

            float distFactor = Mathf.Lerp(2.5f, 0.35f, dist / range);
            float angleFactor = inCone ? Mathf.Lerp(1f, 0.55f, angle / halfAngle) : 0.6f;
            float sightValue = distFactor * angleFactor * player.VisibilityExposure;
            return brightFront ? Mathf.Max(sightValue, BrightFrontSight) : sightValue; // 0.6/초 → 1.67초에 참(3m 밖 하한 1.6초는 Update가 지킨다)
        }

        public bool HasLineOfSight(Vector3 eye, Vector3 target)
        {
            Vector3 dir = target - eye;
            float len = dir.magnitude;
            if (len < 0.01f) return true;
            if (Physics.Raycast(eye, dir / len, out RaycastHit hit, len + 0.3f, sightMask, QueryTriggerInteraction.Ignore))
                return hit.collider.transform.IsChildOf(player.transform);
            return true;
        }

        /// <summary>시야 안에 기절한 동료가 보이면 경보</summary>
        void CheckForBodies()
        {
            if (State == GuardState.Alert) return;
            foreach (var other in All)
            {
                if (other == this || !other.IsKnockedOut || other.BodyDiscovered || other.BeingDragged || other.BodyHidden) continue; // 2026-12-25 2차 8번: 숨긴 몸은 못 본다
                Vector3 body = other.transform.position + Vector3.up * 0.35f;
                Vector3 eye = EyePosition;
                Vector3 to = body - eye;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                float dist = flat.magnitude;
                float light = Mathf.Lerp(darkRangeFactor, brightRangeFactor, Mathf.Clamp01(LightZone.BrightnessAt(body)));
                if (dist > viewDistance * 0.85f * light) continue;
                bool near = dist < 2f;
                if (!near && Vector3.Angle(transform.forward, flat) > viewAngle * 0.5f) continue;
                // 몸이 엄폐물 뒤(낮은 위치)에 있으면 가려진다
                if (Physics.Raycast(eye, to.normalized, out RaycastHit hit, to.magnitude - 0.2f, sightMask, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.transform.IsChildOf(other.transform)) continue;
                }
                DiscoverBody(other);
                return;
            }
        }

        void DiscoverBody(GuardAI body)
        {
            body.BodyDiscovered = true;
            LastKnownPosition = body.transform.position;
            Suspicion = Mathf.Max(Suspicion, 0.6f);
            EnterState(GuardState.Search);
            searchTimer = BodySearchSeconds; // 2026-12-25 Fable 3차 3번 「시체를 본 뒤 최소 30~45초 수색」: 10 × 1.6 = 16초 → 40초
            BodyFound?.Invoke(this, body);
        }

        /// <summary>2026-12-25 Fable 3차 3번: 시체(기절체)를 본 경비와 짝이 마지막 위치 주변을 뒤지는 시간(초)</summary>
        public const float BodySearchSeconds = 40f;
        /// <summary>경보 발령(기절체 발견 등): 주변 경비가 그 위치를 수색하러 온다. minSearch초 이상 뒤진다(0이면 searchDuration)</summary>
        public void ReceiveAlarm(Vector3 position, float minSearch = 0f)
        {
            if (IsKnockedOut || State == GuardState.Alert) return;
            LastKnownPosition = position;
            Suspicion = Mathf.Max(Suspicion, 0.6f);
            if (State != GuardState.Search) EnterState(GuardState.Search);
            else
            {
                searchTimer = Mathf.Max(searchTimer, searchDuration);
                SetDest(position);
            }
            searchTimer = Mathf.Max(searchTimer, minSearch);
        }
        /// <summary>남은 수색 시간(초, 시험 기록용)</summary>
        public float SearchTimeLeft => State == GuardState.Search ? searchTimer : 0f;

        /// <summary>지휘 명령: 특정 지점을 확인하러 간다(무전 응답 없는 동료 확인 등)</summary>
        public void Investigate(Vector3 position)
        {
            if (IsKnockedOut || State == GuardState.Alert || State == GuardState.Search) return;
            LastKnownPosition = position;
            Suspicion = Mathf.Max(Suspicion, suspiciousThreshold + 0.25f);
            if (State == GuardState.Suspicious) { investigating = false; hasLookBase = false; SetDest(position); }
            else EnterState(GuardState.Suspicious);
        }

        void HandleNoise(Vector3 pos, float radius, GameObject source)
        {
            if (IsKnockedOut || GameManager.IsOver || !GameManager.GameplayActive || agent == null || !agent.isOnNavMesh) return;
            if (IgnorePlayer && source != null && source.GetComponentInParent<PlayerController>() != null) return;

            // 2026-12-25 Fable 2차 9번 「소음 원 3m가 경비에 닿으면 탐지가 오르게」: 주인공 발소리는 발밑 원(PlayerNoiseRing, 반지름 = 소음 반경)이 경비 몸(반지름 HearBodyRadius)에 닿으면 듣는다.
            // 원은 벽을 모르므로 주인공 발소리에는 벽 너머 줄임을 쓰지 않는다(화면에 보이는 원 = 실제 범위). 던진 물건 · 다른 소리는 예전 그대로
            bool fromPlayer = source != null && source.GetComponentInParent<PlayerController>() != null;
            float r = radius * hearingMultiplier + (fromPlayer ? HearBodyRadius : 0f);
            Vector3 d = pos - transform.position;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist > r) return;
            if (fromPlayer) HeardSteps++;

            // 벽 너머 소리는 약하게 들린다.
            if (!fromPlayer && Physics.Linecast(EyePosition, pos + Vector3.up, out RaycastHit hit, sightMask, QueryTriggerInteraction.Ignore))
            {
                bool hitSource = source != null && hit.collider.transform.IsChildOf(source.transform);
                if (!hitSource)
                {
                    r *= wallMuffle;
                    if (dist > r) return;
                }
            }

            LastKnownPosition = pos;
            switch (State)
            {
                case GuardState.Patrol:
                    Suspicion = Mathf.Max(Suspicion, suspiciousThreshold + 0.1f);
                    EnterState(GuardState.Suspicious);
                    break;
                case GuardState.Suspicious:
                    Suspicion = Mathf.Min(1f, Suspicion + 0.06f);
                    investigating = false;
                    hasLookBase = false;
                    SetDest(pos);
                    break;
                case GuardState.Search:
                    searchTimer = Mathf.Max(searchTimer, searchDuration * 0.6f);
                    // 2026-12-16: 수색 중 의심도는 0.95에 머물러 소리 한 번(+0.05)에 경보 → 도착 → 수색 → 소리 → 경보가
                    // 0.3초마다 되풀이됐다(무전 자막 13번 연속, 경보 반응 시간도 매번 처음부터). 수색 중 소리는 그쪽으로 가게만 하고, 경보는 눈으로 봐야 한다
                    Suspicion = Mathf.Min(0.95f, Suspicion + 0.05f);
                    waitTimer = 0f;
                    priorityPoint = null;
                    SetDest(pos);
                    break;
                case GuardState.Alert:
                    break;
            }
        }

        float lastAlertRadio = -100f;

        void ShareAlert()
        {
            // 무전으로 마지막 목격 위치 공유(반경 안의 깨어 있는 경비)
            var heard = new List<GuardAI>();
            foreach (var g in All)
            {
                if (g == this || g.IsKnockedOut || g.State == GuardState.Alert) continue;
                if (Vector3.Distance(g.transform.position, transform.position) > alertShareRadius) continue;
                heard.Add(g);
            }
            foreach (var g in heard) g.ReceiveAlert(LastKnownPosition);
            // 2026-12-16: 같은 경비의 "침입자 발견" 무전은 6초에 한 번만(위치 공유는 매번)
            if (GuardDirector.Instance != null && Time.time - lastAlertRadio >= 6f)
            {
                lastAlertRadio = Time.time;
                GuardDirector.Instance.OnAlertShared(this, LastKnownPosition, heard.Count);
            }
        }

        public void ReceiveAlert(Vector3 position)
        {
            if (IsKnockedOut) return;
            LastKnownPosition = position;
            Suspicion = Mathf.Max(Suspicion, 0.7f);
            if (State == GuardState.Suspicious)
            {
                investigating = false;
                SetDest(position);
            }
            else if (State != GuardState.Alert)
            {
                EnterState(GuardState.Suspicious);
            }
        }

        // ---------------- Takedown ----------------

        /// <summary>플레이어가 등 뒤에서 제압할 수 있는가(못 본 상태, 등 뒤 110° 밖, 1.6m 이내)</summary>
        // 2026-12-25 Fable 블라인드 평가 1번 「등 뒤 2.5~3m 안이면 [E] 암살, 그 거리에서 달라붙어 암살」: 2.4 → 3.0(붙는 거리는 PlayerTools.ApproachThenStab이 메운다)
        public const float TakedownRange = 3.0f;
        public bool CanBeTakenDownBy(PlayerController p)
        {
            if (IsKnockedOut || p == null || State == GuardState.Alert || CanSeePlayer) return false;
            Vector3 d = p.transform.position - transform.position;
            if (Mathf.Abs(d.y) > 0.8f) return false;
            d.y = 0f;
            // 2026-12-13 사용자 지시 "적 뒤에 가면 바로 암살 키 떠서 암살": 1.6m·뒤쪽 140° → 2.4m·뒤쪽 160°.
            // 거리는 암살 동작이 찌르기 전에 메운다(PlayerTools.AssassinRoutine이 목표 지점까지 옮김). 사이가 막혔는지는 PlayerTools가 본다.
            if (d.magnitude > TakedownRange) return false;
            return Vector3.Angle(transform.forward, d) > 100f;
        }

        /// <summary>칼에 죽었다(2026-12-14 19세 개편: 칼 = 죽임, 주먹 = 기절). 죽은 경비는 IsKnockedOut도 참이며 다시 일어나지 않는다.
        /// 지금은 기절한 경비가 깨어나는 로직이 없다 — 나중에 넣을 때는 IsDead인 경비를 빼야 한다.</summary>
        public bool IsDead { get; private set; }

        /// <summary>칼로 죽임: 쓰러지는 처리는 KnockOut과 같고 IsDead만 더 선다. 이미 기절한 경비를 찔러도 죽은 것으로 바뀐다.</summary>
        public void Kill()
        {
            IsDead = true;
            KnockOut();
        }

        public void KnockOut()
        {
            if (IsKnockedOut) return;
            var prev = State;
            IsKnockedOut = true;
            KnockedOutTime = Time.time;
            KnockedOutPosition = transform.position;
            Suspicion = 0f;
            CanSeePlayer = false;
            IsLookingAround = false;
            if (agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
            agent.enabled = false;
            foreach (var c in GetComponents<Collider>()) c.isTrigger = true;
            State = GuardState.Patrol;
            if (prev != GuardState.Patrol) StateChanged?.Invoke(this, prev, GuardState.Patrol);
            KnockedOutEvent?.Invoke(this);
        }

        // ---------------- Director ----------------

        /// <summary>적응형 지휘: 순찰 경로를 바꾼다(초소형이면 stationary)</summary>
        public void SetPatrolRoute(Transform[] points, bool post, float scan)
        {
            if (departSignalPoint >= 0 && departSignalPoint < patrolPoints.Length)
            {   // 출발 신호를 내는 자리(창고)를 새 경로에서 다시 찾는다
                Vector3 at = patrolPoints[departSignalPoint].position; departSignalPoint = 0;
                for (int i = 1; i < points.Length; i++) if ((points[i].position - at).sqrMagnitude < (points[departSignalPoint].position - at).sqrMagnitude) departSignalPoint = i;
            }
            patrolPoints = points;
            stationary = post;
            scanAngle = scan;
            pointWaitScale = null;
            designWaitScale = null; // 새 경로에는 설계 배율이 맞지 않는다
            patrolIndex = 0;
            RefreshHome();
            if (!IsKnockedOut && State == GuardState.Patrol && agent != null && agent.isOnNavMesh) EnterState(GuardState.Patrol);
        }

        // ---------------- Helpers ----------------

        void SetDest(Vector3 p)
        {
            if (agent.isOnNavMesh) agent.SetDestination(p);
        }

        void SetDestThrottled(Vector3 p)
        {
            if (repathTimer > 0f) return;
            repathTimer = 0.15f;
            SetDest(p);
        }

        bool Arrived()
        {
            if (agent.pathPending) return false;
            return agent.remainingDistance <= agent.stoppingDistance + 0.15f;
        }

        void LookAround(float dt, float amplitude)
        {
            if (!hasLookBase)
            {
                baseYaw = transform.eulerAngles.y;
                lookTimer = 0f;
                hasLookBase = true;
            }
            lookTimer += dt;
            float yaw = baseYaw + Mathf.Sin(lookTimer * 1.6f) * amplitude;
            Quaternion target = Quaternion.Euler(0f, yaw, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-6f * dt));
        }

        void FaceTowards(Vector3 worldPos, float dt)
        {
            if (agent.velocity.sqrMagnitude > 0.2f) return;
            Vector3 d = worldPos - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 0.01f) return;
            Quaternion target = Quaternion.LookRotation(d, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-8f * dt));
        }

        int NearestPatrolIndex()
        {
            int best = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < patrolPoints.Length; i++)
            {
                if (patrolPoints[i] == null) continue;
                float d = (patrolPoints[i].position - transform.position).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        Vector3 RandomSearchPoint()
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 c = Random.insideUnitCircle * searchRadius;
                Vector3 p = LastKnownPosition + new Vector3(c.x, 0f, c.y);
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.2f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - transform.position.y) > 0.4f) continue; // 상자 위 고립 영역 제외
                if (!agent.CalculatePath(hit.position, scratchPath) || scratchPath.status != NavMeshPathStatus.PathComplete) continue;
                return hit.position;
            }
            return LastKnownPosition;
        }

        void OnDrawGizmosSelected()
        {
            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Gizmos.color = Application.isPlaying ? ColorFor(State) : Color.yellow;
            float half = viewAngle * 0.5f;
            Vector3 l = Quaternion.Euler(0f, -half, 0f) * transform.forward * viewDistance;
            Vector3 r = Quaternion.Euler(0f, half, 0f) * transform.forward * viewDistance;
            Gizmos.DrawLine(eye, eye + l);
            Gizmos.DrawLine(eye, eye + r);
            Vector3 prev = eye + l;
            for (int i = 1; i <= 16; i++)
            {
                Vector3 next = eye + Quaternion.Euler(0f, -half + viewAngle * i / 16f, 0f) * transform.forward * viewDistance;
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
            Gizmos.DrawWireSphere(transform.position, proximityRadius);

            if (patrolPoints != null && patrolPoints.Length > 1)
            {
                Gizmos.color = Color.cyan;
                for (int i = 0; i < patrolPoints.Length; i++)
                {
                    var a = patrolPoints[i];
                    var b = patrolPoints[(i + 1) % patrolPoints.Length];
                    if (a != null && b != null) Gizmos.DrawLine(a.position + Vector3.up * 0.1f, b.position + Vector3.up * 0.1f);
                }
            }

            if (Application.isPlaying && State != GuardState.Patrol)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(LastKnownPosition, 0.4f);
            }
        }
    }
}

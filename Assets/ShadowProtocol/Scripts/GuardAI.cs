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
        public float patrolSpeed = 1.2f; // 2026-12-26 Fable 7차 5번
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
            if (!string.IsNullOrEmpty(line) && near && !AnyAlerted) GuardDirector.Say($"<color=#9FB4C8>{(string.IsNullOrEmpty(callSign) ? name : callSign)}</color>  <i>(혼잣말)</i> {line}", 2.6f);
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
        /// <summary>2026-12-26 Fable 4차 2번: 「?」 조사 단계를 거치는 최소 시간(초) / 100% 직전 화면 테두리 경고 시간(초)</summary>
        public const float InvestigateMinSeconds = 2f, SpotWarnSeconds = 0.5f;
        float suspiciousSince = -99f, warnSince = -1f, seeSince = -99f, lookUntil;
        bool lured;
        /// <summary>2026-12-26 Fable 4차 3번: 지금 퍼지는 소음이 휘파람인가(StealthSkills.Whistle이 켰다 끈다) — 휘파람은 경보가 아니라 조사만 만든다</summary>
        public static bool WhistleNoise;
        /// <summary>2026-12-26 Fable 6차 6번: 마지막 휘파람을 실제로 들은 경비(StealthSkills.Whistle이 비우고 채운다)</summary>
        public static readonly List<GuardAI> WhistleHeard = new List<GuardAI>();
        // 2026-12-27 Fable 9차 6번 「둘째 밤 문 앞 휘파람 한 번에 6명 전원이 몰려옴」(완주판 39~41): 먼저 들을 경비만 세고(WhistleDryRun), 가까운 WhistleMaxGuards명만 오게 한다(WhistleAllowed)
        public static bool WhistleDryRun;
        public static HashSet<GuardAI> WhistleAllowed;
        public const int WhistleMaxGuards = 2;
        /// <summary>휘파람이 난 자리(끌려오는 동안은 주인공을 흘끗 보거나 발소리를 들어도 이 자리로 간다 — 9차 6번 「숨은 자리로 곧장 옴」)</summary>
        Vector3 lurePoint;
        /// <summary>2026-12-26 Fable 4차 9번: 깨어 있는 경비 중 경보(!) 상태가 있는가 — 경보 중에는 평상시 혼잣말 자막을 끊는다</summary>
        public static bool AnyAlerted { get { foreach (var g in All) if (g != null && !g.IsKnockedOut && g.State == GuardState.Alert) return true; return false; } }
        /// <summary>휘파람을 듣고 소리 난 곳에 닿은 뒤 둘러보는 시간(초)</summary>
        public const float WhistleLookSeconds = 9f;
        public const float LureBreakSuspicion = 0.8f; // 2026-12-26 Fable 7차 7번 「휘파람에 끌린 경비가 4~5초 만에 돌아감」: 3.5 → 9초(소리 난 곳에서 8~10초 둘러봄)
        /// <summary>곧 들킨다: 의심이 100%가 되기 전 SpotWarnSeconds초 동안 켜진다(GameUI 화면 테두리)</summary>
        public bool SpotWarning => warnSince >= 0f && State != GuardState.Alert && !IsKnockedOut;
        /// <summary>시험 기록용: 마지막으로 「?」 단계에 들어간 시각 / 경고가 켜진 시각</summary>
        public float SuspiciousSince => suspiciousSince;
        public float WarnSince => warnSince;
        /// <summary>주인공을 마지막으로 본 뒤 지난 시간(초). 전투 이탈 판정(PlayerCombat)이 본다</summary>
        public float TimeSinceSeen => timeSinceSeen;
        public bool CanSeePlayer { get; private set; }
        /// <summary>사람 플레이 대역(PlayTour) 전용: 켜면 주인공을 보지도 듣지도 않는다</summary>
        public static bool IgnorePlayer;
        public Vector3 LastKnownPosition { get; private set; }
        /// <summary>멈춰서 두리번거리는 중(수색·의심 조사)</summary>
        public bool IsLookingAround { get; private set; }
        // 2026-12-26 Fable 5차 4번 「수색 중인데 5m 앞 밝은 곳을 못 봄」: 수색 중에는 더 멀리(×1.25) · 더 넓게(×1.35, 90° → 약 120°) 본다
        public float EffectiveViewDistance => viewDistance * (State == GuardState.Alert ? 1.3f : State == GuardState.Search ? 1.25f : 1f);
        public float EffectiveViewAngle => Mathf.Min(170f, viewAngle * (State == GuardState.Search ? 1.35f : 1f));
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
        PlayerTools playerTools;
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
        public const float CombatWalkSpeed = 1.48f;
        public const float PatrolSpeedMax = 1.2f; // 2026-12-26 Fable 7차 5번 「앉아 걷기 1.5m/s가 순찰과 같아 등 뒤를 못 잡음」(16, 26): 1.48 → 1.2(앉아 걷기의 80%)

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

        // ---------------- 2026-12-26 Fable 7차 8번: 쓰러진 몸 자리 ----------------
        // 「암살 직후 시체가 주인공 발밑에 겹침」(3, 13, 30) · 「쓰러진 몸끼리 뚫음」(63_1): 쓰러지기 시작한 뒤 BodySpaceSeconds 동안
        // 골반이 주인공에서 BodyFromPlayer m, 다른 쓰러진 몸 골반에서 BodyFromBody m 안이면 몸 전체를 바닥(NavMesh) 위로 초당 BodyPushSpeed m까지 밀어낸다.
        // 끌려가는 몸은 건드리지 않는다. 벽 쪽(NavMesh 끝)으로는 밀지 않는다.
        public const float BodyFromPlayer = 0.8f, BodyFromBody = 0.7f, BodyPushSpeed = 1.2f, BodySpaceSeconds = 2.2f;
        Transform bodyHips; bool bodyHipsLooked;
        /// <summary>시험 기록용: 몸을 밀어낸 거리 합(m)</summary>
        public float BodyPushed { get; private set; }
        Vector3 BodyCenter()
        {
            if (!bodyHipsLooked) { bodyHipsLooked = true; var an = GetComponentInChildren<Animator>(); if (an != null && an.isHuman) bodyHips = an.GetBoneTransform(HumanBodyBones.Hips); }
            return bodyHips != null ? bodyHips.position : transform.position;
        }
        void SpaceBody()
        {
            if (BeingDragged || player == null) return;
            float t = Time.time - (KnockedOutTime + FallDelay);
            if (t < 0f || t > BodySpaceSeconds) return;
            Vector3 me = BodyCenter(), push = Vector3.zero;
            Vector3 d = me - player.transform.position; d.y = 0f;
            if (d.magnitude < BodyFromPlayer && Mathf.Abs(me.y - player.transform.position.y) < 1.5f)
                push += (d.sqrMagnitude > 1e-4f ? d.normalized : player.transform.forward) * (BodyFromPlayer - d.magnitude);
            foreach (var o in All)
            {
                if (o == this || o == null || !o.IsKnockedOut || o.BeingDragged) continue;
                Vector3 e = me - o.BodyCenter(); e.y = 0f;
                float m = e.magnitude;
                if (m >= BodyFromBody || Mathf.Abs(e.y) > 1f) continue;
                push += (m > 1e-3f ? e / m : Quaternion.Euler(0f, (Mathf.Abs(name.GetHashCode()) % 8) * 45f, 0f) * Vector3.forward) * (BodyFromBody - m) * 0.5f;
            }
            if (push.sqrMagnitude < 1e-6f) return;
            Vector3 step = Vector3.ClampMagnitude(push, BodyPushSpeed * Time.deltaTime);
            Vector3 from = transform.position;
            if (NavMesh.SamplePosition(from, out NavMeshHit a, 0.6f, NavMesh.AllAreas))
            {
                // 몸 가운데(골반)가 갈 자리까지 바닥이 이어지는지 본다(벽 · 난간 너머로 밀지 않는다)
                if (NavMesh.Raycast(a.position, a.position + step + step.normalized * 0.25f, out _, NavMesh.AllAreas)) return;
            }
            transform.position = from + step;
            BodyPushed += step.magnitude;
        }

        void Update()
        {
            if (IsKnockedOut) { SpaceBody(); return; }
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

            float sight = IgnorePlayer || TutorialStage.Blind(this) ? 0f : EvaluateSight(); // 2026-12-27 10차: 연습의 암살 · 끌기 단계에서 연습 상대는 주인공을 못 본다
            CanSeePlayer = sight > 0f;

            if (CanSeePlayer)
            {
                LastKnownPosition = player.transform.position;
                if (timeSinceSeen > 1f) seeSince = Time.time; // 한동안 못 보다 다시 봄 → 조사 단계 시간을 여기서부터 다시 센다
                timeSinceSeen = 0f;
                float mult = State == GuardState.Search ? 1.75f : (State == GuardState.Suspicious ? 1.25f : 1f);
                float rise = suspicionRiseRate * sight * mult * TutorialStage.RiseScale(this); // 2027-01-01: 연습 숨기 · 휘파람 단계만 0.35배
                // 2026-12-25 Fable 블라인드 평가 3번 「발각 전 경고」: 3m 밖에서는 0 → 100%가 최소 1.5초(초당 1/1.5 넘게 오르지 않는다). 예전엔 가까운 정면에서 0.4초 만에 찼다
                // 기준은 「보기 시작한 거리」: 3.5m에서 보고 의심하며 다가와 3m 안이 되어도 상한은 그대로(시험: 3.5m에서 1.17초였다)
                if (Suspicion < 0.02f) fillStartDist = lastSightDist;
                if (Mathf.Max(lastSightDist, fillStartDist) > NearSightDistance) rise = Mathf.Min(rise, 1f / MinFillSeconds);
                // 2026-12-26 Fable 6차 2번 「5~12m는 게이지가 천천히 차는 들킬 듯 말 듯」: 5m 3초 → 12m 6초보다 빨리 차지 않는다
                // 2026-12-26 Fable 8차 4번 「밝은 곳 7m 정면이면 1초 안에 50% 이상」(81, 82: 11%로 몇 초 버팀): 밝은 정면(brightFront)은 느린 차오름 상한에서 뺀다(1.5초 상한만)
                if (lastSightDist > SlowFillStart && !brightFrontSpot) rise = Mathf.Min(rise, 1f / Mathf.Lerp(SlowFillSecondsNear, SlowFillSecondsFar, Mathf.InverseLerp(SlowFillStart, SlowFillEnd, lastSightDist)));
                float next = Suspicion + rise * dt;
                // 8차 4번 「3.2m 『이쪽 봄』 0% → 즉시 100%」(95, 96): 바짝 붙은 정면도 InstantSpotSeconds초에 걸쳐 차 중간 단계가 보이게
                if (instantSpot) next = Mathf.Max(next, Suspicion + dt / InstantSpotSeconds);
                // 2026-12-26 Fable 4차 2번 「출입문 안에서 앉아 걷는데 4초 안에 0 → 100%」: 1.6m 밖이면
                // ① 순찰 중이거나 「?」에 들어간 지 InvestigateMinSeconds초가 안 됐으면 95%에서 멈춘다(조사 단계를 꼭 거친다)
                // ② 100%가 되기 전 SpotWarnSeconds초 동안 경고(화면 테두리)가 먼저 켜진다
                if (lastSightDist > proximityRadius)
                {
                    bool holding = State == GuardState.Patrol || (State == GuardState.Suspicious && Time.time - Mathf.Max(suspiciousSince, seeSince) < InvestigateMinSeconds);
                    if (holding) next = Mathf.Min(next, Mathf.Max(Suspicion, 0.95f));
                    if (warnSince < 0f && rise > 0f && (1f - Suspicion) / rise <= SpotWarnSeconds) warnSince = Time.time;
                    if (next >= 1f && (warnSince < 0f || Time.time - warnSince < SpotWarnSeconds)) { if (warnSince < 0f) warnSince = Time.time; next = 0.99f; }
                }
                Suspicion = next;
            }
            else
            {
                timeSinceSeen += dt;
                if (ShouldDecay()) Suspicion -= suspicionDecayRate * dt;
            }
            Suspicion = Mathf.Clamp01(Suspicion);
            Suspicion = Mathf.Min(Suspicion, TutorialStage.SuspicionCap(this)); // 2027-01-01: 연습 숨기 단계만 80% 상한 · 되돌린 뒤 3초 유예(본편은 1)
            if (warnSince >= 0f && !CanSeePlayer && Suspicion < 0.9f) warnSince = -1f;

            WitnessTakedown();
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
                    if (prev != GuardState.Suspicious) suspiciousSince = Time.time;
                    agent.speed = suspiciousSpeed;
                    SetDest(LastKnownPosition);
                    break;
                case GuardState.Alert:
                    Suspicion = 1f; warnSince = -1f;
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
                    // 2026-12-26 Fable 6차 7번 「시체 둘 + 경보인데 약 20초 뒤 전원 순찰」(26): 경보(!) 중이던 경비는 시체 경보(ReceiveAlarm)를 받지 못하고,
                    // 경보가 풀려 수색에 들어올 때 기본 10초로 덮였다 → 「경보 발령」이 남은 동안은 그 끝까지 수색(엄폐물 뒤 돌아보기 포함)
                    var gdir = GuardDirector.Instance;
                    if (gdir != null && gdir.AlarmActive)
                    {
                        searchTimer = Mathf.Max(searchTimer, gdir.AlarmUntil - Time.time);
                        if (gdir.AlarmUntil - Time.time >= 20f) coverSearchUntil = Mathf.Max(coverSearchUntil, gdir.AlarmUntil);
                    }
                    // 플레이어가 자주 숨던 엄폐물부터 확인(적응형 지휘)
                    priorityPoint = GuardDirector.Instance != null ? GuardDirector.Instance.PreferredSearchPoint(LastKnownPosition, this) : null;
                    // 2026-12-27 10차 「지금 숨은 자리로 곧장 옴」: 자주 숨던 엄폐물이 주인공 지금 자리 곁이고 마지막 본 자리와 멀면 마지막 본 자리부터
                    priorityPoint = GuardPursuit.FilterSearchPoint(priorityPoint, LastKnownPosition, player);
                    SetDestReachable(priorityPoint ?? LastKnownPosition);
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

            if (CanSeePlayer && lured && Suspicion < LureBreakSuspicion)
            {
                // 2026-12-27 Fable 9차 6번 「휘파람을 들은 경비가 분 자리가 아니라 지금 숨은 자리로 곧장 옴」(완주판 53, 본판 밤3/9→10): 흘끗 보인 것만으로는 휘파람 자리로 계속 간다
                // (의심이 LureBreakSuspicion을 넘으면 그때 주인공 쪽으로)
                LastKnownPosition = lurePoint;
                SetDestThrottled(lurePoint);
            }
            else if (CanSeePlayer)
            {
                investigating = false;
                hasLookBase = false;
                lured = false;
                SetDestThrottled(LastKnownPosition);
                FaceTowards(player.transform.position, dt);
            }
            else if (!investigating && Arrived())
            {
                investigating = true;
                hasLookBase = false;
                if (lured) { lured = false; lookUntil = Time.time + WhistleLookSeconds; } // 휘파람: 소리 난 곳에서 3~4초 살핀다
            }

            if (investigating)
            {
                IsLookingAround = true;
                LookAround(dt, 80f);
                if (Suspicion <= 0f && Time.time >= lookUntil) EnterState(GuardState.Patrol);
            }
        }

        void UpdateAlert(float dt)
        {
            agent.speed = combat.Engaged ? CombatWalkSpeed : chaseSpeed; // 근접전에서는 걸어서 간격을 좁힌다(달리다 툭 서지 않게). 7차 5번에서 순찰을 1.2로 낮춰도 근접전 걸음은 예전 1.48 그대로
            Suspicion = 1f;
            alertTime += dt;

            // 시야를 잃은 직후 잠깐은 플레이어의 움직임을 직감으로 따라간다.
            if (!CanSeePlayer && timeSinceSeen < 0.75f && player != null &&
                (player.transform.position - transform.position).sqrMagnitude < 64f)
                LastKnownPosition = player.transform.position;

            // 2026-12-26 Fable 6차 3번 「무리 전투 배치」: 둘 넘게 붙으면 주인공 둘레 반원의 제자리로(겹치지 않게)
            // 2026-12-26 Fable 7차 4번 「5명 겹침」(59, 61_2) 원인: 붙어 싸우는 동안 다른 경비 몸에 시야가 막히면(CanSeePlayer 거짓) 제자리 대신 주인공 자리로 몰려들었다 → 교전 중 · 방금 본 경비도 제자리로
            SetDestThrottled((CanSeePlayer || combat.Engaged || timeSinceSeen < 2f) && RingSlot(out Vector3 ringSlot) ? ringSlot : LastKnownPosition);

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
                bool inReach = d.magnitude <= reach && vertical < MeleeHeight && (!melee || CombatAnim.Clear(transform, player.transform)); // 벽·철망 너머는 아니다
                if (alertTime >= alertReactionTime && inReach && !combat.Engage())
                {
                    GameManager.Instance?.PlayerCaught(this);
                    return;
                }
            }

            // 2026-12-27 1차 실행판 확인 1/39_3 · 1/42_4 「철망 건너 경보 100% 경비 두 명이 2m 옆에서 쏘지도 돌아오지도 않고 따라다님」: 철망(보이지 않는 경계벽 Bound_W_N)
            // 너머로 보이기만 하고 경비 길이 끊겨(또는 크게 돌아야 해서) 철망 앞에 붙어 섰고, 권총은 5m 안이라 겨누지 않았다 → 0.5초마다 길을 재서
            // 「보이는데 닿지 못함」이면 GuardPistol이 거리와 상관없이 철망 너머로 쏜다(길이 이어져 있으면 쏘는 사이사이 돌아서 온다)
            barrierCheck -= dt;
            if (barrierCheck <= 0f)
            {
                barrierCheck = 0.5f;
                bool was = AcrossBarrier, wasDetour = DetourWalk;
                AcrossBarrier = ComputeBarrier();
                // 2026-12-28 Fable 10차 블라인드 183~202 「나무 상자(Crate_W3) 하나를 두고 약 60초 서로 못 때림」 진단: 판정이 바뀔 때마다 Player.log에 한 줄
                if (AcrossBarrier != was || DetourWalk != wasDetour) LogBarrier();
            }

            // 2026-12-27 10차: 놓친 뒤 GuardPursuit.LoseSightSeconds초(씬 저장값 2.5보다 길게)까지 마지막 본 자리로 가서 수색
            float lose = Mathf.Max(loseSightTime, GuardPursuit.LoseSightSeconds);
            if (!CanSeePlayer && timeSinceSeen >= lose &&
                (Arrived() || timeSinceSeen > lose + 4f))
            {
                EnterState(GuardState.Search);
            }
        }

        /// <summary>경보 중 주인공이 보이는데 사이가 막혀(철망 · 난간) 걸어서 닿지 못하거나 크게 돌아야 하는가(GuardPistol이 거리와 상관없이 쏜다)</summary>
        public bool AcrossBarrier { get; private set; }
        /// <summary>2026-12-28 파쿠르 「경비가 쏘게」(사용자): 발 높이 차가 이 값(m) 이상이면 봉이 닿지 않는다 → 근접전 대신 닿지 못함(권총). 1.5m 상자 위(높이 차 약 1.5m)는 근접, 1단 컨테이너(2.59m) · 선반(2.2m) · 서버 랙(2.0m) 위는 권총</summary>
        public const float MeleeHeight = 1.6f;
        /// <summary>2026-12-28: 사이가 막혔지만 걸어서 닿는 먼 길(곧은 거리 × 2.5 + 3m보다 길고 DetourMaxPath 이하)이 있다 — GuardPistol은 겨누지 않고 그 길로 걸어 온다</summary>
        public bool DetourWalk { get; private set; }
        /// <summary>2026-12-28 Fable 10차 335_1: 길이 이어져 있으면 이 길이(m)까지는 돌아서 걸어 온다(예: 울타리 너머 2.6m, 문을 거쳐 약 17m). 그보다 멀면 예전처럼 서서 쏜다</summary>
        public const float DetourMaxPath = 22f;
        float barrierCheck;
        // 진단 기록용(LogBarrier)
        NavMeshPathStatus barrierStatus; float barrierLen = -1f, barrierStraight;
        bool ComputeBarrier()
        {
            DetourWalk = false; barrierLen = -1f; barrierStraight = 0f; barrierStatus = NavMeshPathStatus.PathInvalid;
            if (!CanSeePlayer || player == null || agent == null || !agent.isOnNavMesh) return false;
            Vector3 d = player.transform.position - transform.position;
            // 2026-12-28 파쿠르 「경비가 쏘게」: 예전엔 높이 차 1.5m 넘으면 판정을 건너뛰어(false) 컨테이너 · 선반 위 주인공을 5m 안에서는 쏘지도 때리지도 못했다(안전지대)
            // → 봉이 닿지 않는 높이(MeleeHeight 이상)는 사이가 트였어도 닿지 못함. 걸어 올라가는 길(경사로 · 계단)이 DetourMaxPath m 안이면 그 길로 온다
            bool high = Mathf.Abs(d.y) >= MeleeHeight;
            d.y = 0f;
            float straight = d.magnitude;
            barrierStraight = straight;
            if (straight > GuardPistol.MaxRange || (!high && CombatAnim.Clear(transform, player.transform))) return false; // 사이가 트였으면 평소대로
            bool calc = agent.CalculatePath(player.transform.position, scratchPath);
            barrierStatus = calc ? scratchPath.status : NavMeshPathStatus.PathInvalid;
            if (!calc || scratchPath.status != NavMeshPathStatus.PathComplete) return true;
            float len = GuardPursuit.PathLength(scratchPath);
            barrierLen = len;
            if (high)
            {   // 길 끝이 주인공 높이까지 올라가야 걸어서 닿는 길이다(길 찾기가 끝점을 바로 아래 바닥에 붙여 「완성」으로 주는 경우를 거른다)
                int nc = scratchPath.corners.Length;
                Vector3 end = nc > 0 ? scratchPath.corners[nc - 1] : transform.position, pe = player.transform.position;
                bool arrives = Mathf.Abs(end.y - pe.y) < MeleeHeight && new Vector2(end.x - pe.x, end.z - pe.z).magnitude < 1.5f;
                if (arrives && len <= DetourMaxPath) { DetourWalk = true; return false; }
                return true;
            }
            if (len <= straight * 2.5f + 3f) return false;
            // 2026-12-28 Fable 10차 335_1: 예전엔 「곧은 거리 × 2.5 + 3m」만 넘어도 닿지 못함으로 보고 서서 쐈다(울타리 너머 2.6m → 문을 거쳐 17m > 9.5m)
            // → 길이 이어져 있으면 DetourMaxPath m까지는 걸어서 돌아 온다
            if (len <= Mathf.Max(straight * 2.5f + 3f, DetourMaxPath)) { DetourWalk = true; return false; }
            return true;
        }

        /// <summary>2026-12-28 진단: 「닿지 못함」 판정이 바뀔 때 Player.log 한 줄(경비, 판정, 길 상태, 길이, 곧은 거리, 주인공 자리에서 경비 길까지 거리)</summary>
        void LogBarrier()
        {
            string onMesh = "알 수 없음";
            if (player != null)
                onMesh = NavMesh.SamplePosition(player.transform.position, out NavMeshHit h, 2f, NavMesh.AllAreas)
                    ? $"{Vector3.Distance(new Vector3(h.position.x, 0f, h.position.z), new Vector3(player.transform.position.x, 0f, player.transform.position.z)):0.00}m" : "2m 안에 없음";
            Vector3 me = transform.position, pp = player != null ? player.transform.position : Vector3.zero;
            Debug.Log($"[ShadowProtocol] 닿지 못함 판정: {name} → {(AcrossBarrier ? "닿지 못함(서서 쏨)" : DetourWalk ? "돌아서 걸어 옴" : "풀림")}" +
                      $", 길 {barrierStatus}, 길이 {(barrierLen >= 0f ? barrierLen.ToString("0.0") + "m" : "-")}, 곧은 거리 {barrierStraight:0.0}m" +
                      $", 경비 ({me.x:0.0}, {me.z:0.0}) 주인공 ({pp.x:0.0}, {pp.z:0.0}), 주인공 자리 ↔ 경비 길 {onMesh}");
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
        /// <summary>2026-12-26 Fable 6차 2번: 가까운 시야(좌우 각) · 즉시 발각 · 밝은 곳 기준 · 먼 거리 느린 채움</summary>
        public const float NearWideDistance = 3f, NearHalfAngle = 55f, InstantSpotDistance = 1.5f, InstantSpotAngle = 40f, NearBrightLight = 0.65f, NearPeripheralAngle = 100f; // 밝기 0.65 = 화면 「보통」(기본 0.7) 이상, 「어두움」(0.55 미만) 제외
        public const float FringeScale = 1.3f, FringeSight = 0.12f;
        public const float SlowFillStart = 5f, SlowFillEnd = 12f, SlowFillSecondsNear = 3f, SlowFillSecondsFar = 6f;
        bool instantSpot, brightFrontSpot;
        public const float InstantSpotSeconds = 0.35f, NearPeripheralDistance = 4.5f, WitnessTakedownDistance = 5f;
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
            brightFrontSpot = false;
            if (brightFront) range = Mathf.Max(range, BrightFrontRange + 0.5f);
            // 2026-12-26 Fable 6차 2번 「5~12m는 게이지가 천천히 차는 들킬 듯 말 듯(지금은 0% 아니면 바로 100%)」: 사거리 밖 FringeScale배까지(5m 넘게)는 아주 느리게 찬다
            bool fringe = false;
            if (dist > range)
            {
                if (dist >= SlowFillStart && dist <= range * FringeScale && Mathf.Abs(toPlayer.y) < 1.5f) fringe = true;
                else return 0f;
            }

            float halfAngle = EffectiveViewAngle * 0.5f;
            // 2026-12-26 Fable 6차 2번 「3m 안은 좌우 약 110°」(5차 「옆 55° 못 봄」의 원인 = 시야각 90°, 곧 좌우 45°까지만 봤다): 3m 안은 좌우 55°, 3~6m는 점점 원래 각으로
            if (dist <= NearWideDistance) halfAngle = Mathf.Max(halfAngle, NearHalfAngle);
            else if (dist < NearWideDistance * 2f) halfAngle = Mathf.Max(halfAngle, Mathf.Lerp(NearHalfAngle, halfAngle, (dist - NearWideDistance) / NearWideDistance));
            bool inCone = angle <= halfAngle;
            // 2026-12-12: 위아래 시야 제한이 없어 캣워크(높은 길) 바로 아래 경비가 3.2m 머리 위를 정면처럼 봤다.
            // 사람은 걸으며 거의 올려다보지 않는다: 눈보다 1.2m 넘게 위면 올려다보는 각이 lookUpLimit(경보 중 60°)을 넘을 때 못 본다
            // 2026-12-28 파쿠르 「경비가 쏘게」: 주인공이 컨테이너 · 선반 · 랙 · 상자 윗면에 올라 서 있으면(ParkourController.StandingOnRaisedTop, 캣워크 제외) 이 제한을 풀어 올려다본다
            // 2026-12-29 사용자 결정 「오른다고 들키는건 아니게」(셋째 밤 9/9판 오르자마자 들킴): 위 제한 풀기는 이미 들킨(경보) 경비만. 순찰 · 의심 경비는 높은 곳도 평소 올려다보기 한계로 본다
            if (toPlayer.y > 1.2f && !(State == GuardState.Alert && PlayerOnRaisedTop()) && Mathf.Atan2(toPlayer.y, Mathf.Max(dist, 0.01f)) * Mathf.Rad2Deg > (State == GuardState.Alert ? 60f : lookUpLimit)) inCone = false;
            bool felt = Mathf.Abs(toPlayer.y) < 1.5f && dist <= proximityRadius * (player.IsCrouching ? 0.6f : 1f);
            // 2026-12-26 Fable 6차 2번: 3m 안 곁눈(좌우 55~100°)도 본다 — 밝지 않으면 느리게(사진 11: 2.7m 옆에 앉아 있는데 0%)
            // 2026-12-27 Fable 9차 6번 「밝은 복도 4.7m 옆모습을 못 봄」(완주판 145): 밝은 곳(「보통」 넘게)이면 곁눈 거리 4.5 → BrightPeripheralDistance m
            float periDist = player.Brightness >= NearBrightLight ? BrightPeripheralDistance : NearPeripheralDistance;
            bool peripheral = !inCone && dist <= periDist && angle <= NearPeripheralAngle && Mathf.Abs(toPlayer.y) < 1.5f; // 8차 4번: 3m → 4.5m(3.2m 옆에서 0%였다가 다가오면 바로 100%)
            if (!inCone && !felt && !peripheral) return 0f;

            // 2026-12-27 Fable 9차 6번 「철망 너머 3m 밝은 곳을 못 봄」(밤1_다시/28): 철망 줄의 보이지 않는 경계벽(Bound_*)과 철망 모듈이 시선을 완전히 막았다 → 그 너머는 시야 50%
            bool losH = LineOfSight(eye, player.HeadPoint, out bool fenceH), losC = LineOfSight(eye, player.CenterPoint, out bool fenceC);
            if (!losH && !losC)
                return 0f;
            bool fenced = !((losH && !fenceH) || (losC && !fenceC));
            if (fringe) { instantSpot = false; return inCone ? FringeSight : 0f; }

            float distFactor = Mathf.Lerp(2.5f, 0.35f, dist / range);
            float angleFactor = inCone ? Mathf.Lerp(1f, 0.55f, angle / halfAngle) : peripheral ? 0.45f : 0.6f;
            float sightValue = distFactor * angleFactor * player.VisibilityExposure;
            // 2026-12-26 Fable 6차 2번: 정면(±InstantSpotAngle°) InstantSpotDistance m 안은 바로 100%(사진 86: 0.5m 정면인데 88%에서 머묾)
            instantSpot = inCone && dist <= InstantSpotDistance && angle <= InstantSpotAngle && Mathf.Abs(toPlayer.y) < 1.5f;
            // 3m 안 밝은 곳(「보통」 넘게)은 0.5초 안에 50% 넘게(사진 11: 2.7m 밝은 곳 0%)
            if ((inCone || peripheral) && dist <= NearWideDistance && player.Brightness >= NearBrightLight) sightValue = Mathf.Max(sightValue, 1.05f);
            brightFrontSpot = brightFront && inCone;
            if (fenced) { instantSpot = false; brightFrontSpot = false; return (brightFront ? Mathf.Max(sightValue, BrightFrontSight) : sightValue) * FenceSightScale; }
            return brightFront ? Mathf.Max(sightValue, BrightFrontSight) : sightValue; // 0.6/초 → 1.67초에 참(3m 밖 하한 1.6초는 Update가 지킨다)
        }

        public bool HasLineOfSight(Vector3 eye, Vector3 target) => LineOfSight(eye, target, out _);

        ParkourController playerParkour;
        bool PlayerOnRaisedTop()
        {
            if (player == null) return false;
            if (playerParkour == null || playerParkour.gameObject != player.gameObject) playerParkour = player.GetComponent<ParkourController>();
            return playerParkour != null && playerParkour.StandingOnRaisedTop;
        }

        public const float BrightPeripheralDistance = 6f, FenceSightScale = 0.5f;
        static readonly RaycastHit[] losHits = new RaycastHit[12];
        static readonly Dictionary<Collider, bool> seeThroughCache = new Dictionary<Collider, bool>();

        /// <summary>철망처럼 비쳐 보이는 충돌체인가: 보이지 않는 경계벽(Bound_* · QuayBound*) 또는 울타리(Fence*) 아래의 것</summary>
        public static bool SeeThrough(Collider c)
        {
            if (c == null) return false;
            if (seeThroughCache.TryGetValue(c, out bool v)) return v;
            v = false;
            for (Transform t = c.transform; t != null && !v; t = t.parent)
            {
                string n = t.name;
                v = n.StartsWith("Bound_") || n.StartsWith("QuayBound") || n.StartsWith("Fence") || n.Contains("ChainLink");
            }
            if (!v) { var r = c.GetComponent<Renderer>(); v = c.GetComponent<MeshCollider>() != null && r != null && r.sharedMaterial != null && r.sharedMaterial.name.Contains("Fence"); }
            seeThroughCache[c] = v;
            return v;
        }

        /// <summary>눈 → 대상 시선. 막히면 false. 철망(SeeThrough)만 지났으면 true + fence = true</summary>
        public bool LineOfSight(Vector3 eye, Vector3 target, out bool fence)
        {
            fence = false;
            Vector3 dir = target - eye;
            float len = dir.magnitude;
            if (len < 0.01f) return true;
            int n = Physics.RaycastNonAlloc(eye, dir / len, losHits, len + 0.3f, sightMask, QueryTriggerInteraction.Ignore);
            if (n == 0) return true;
            System.Array.Sort(losHits, 0, n, HitDistanceComparer.Instance);
            for (int i = 0; i < n; i++)
            {
                var c = losHits[i].collider;
                if (c == null) continue;
                if (c.transform.IsChildOf(player.transform)) return true;
                // 2026-12-29 NightLayout.BoundCaps가 경계벽(Bound_*)을 8m까지 늘렸다: 원래 윗면(3m) 위를 지나는 시선은 막이 없던 곳이라 철망으로 치지 않는다
                if (SeeThrough(c) && c.name.StartsWith("Bound_") && losHits[i].point.y > 3.05f) continue;
                if (SeeThrough(c)) { fence = true; continue; }
                return false;
            }
            return true;
        }

        sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        /// <summary>시야 안에 기절한 동료가 보이면 경보</summary>
        void CheckForBodies()
        {
            if (State == GuardState.Alert) return;
            // 2026-12-26 Fable 6차 8번 「숨통 끊기 진행 중 '경비가 죽어 있다' 무전이 먼저 나옴」(41_2): 찌르는 연출이 끝난 뒤에 발견한다
            if (player != null && (playerTools != null || player.TryGetComponent(out playerTools)) && playerTools.InTakedown) return;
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

        /// <summary>2026-12-26 Fable 8차 4번 「덮치기 · 암살을 5m 안에서 다른 경비가 보면 즉시 의심 이상」(48_1: 탐지 0%): 찌르는 중인 주인공이 5m 안 · 앞쪽 100° 안 · 가리는 것 없이 보이면 의심(?)으로</summary>
        void WitnessTakedown()
        {
            if (State != GuardState.Patrol && State != GuardState.Suspicious) return;
            if (player == null || !((playerTools != null || player.TryGetComponent(out playerTools)) && playerTools.InTakedown)) return;
            Vector3 to = player.transform.position - transform.position; to.y = 0f;
            if (to.magnitude > WitnessTakedownDistance || Vector3.Angle(transform.forward, to) > NearPeripheralAngle) return;
            if (!SeesThroughGuards(EyePosition, player.HeadPoint) && !SeesThroughGuards(EyePosition, player.CenterPoint)) return; // 찔리는 경비 몸이 사이에 있어도 본다
            LastKnownPosition = player.transform.position;
            if (Suspicion < 0.6f) { Suspicion = 0.6f; Debug.Log($"[GuardAI] {name}: 암살을 봄({to.magnitude:0.0}m) → 의심"); }
            if (State == GuardState.Patrol) EnterState(GuardState.Suspicious);
        }

        bool SeesThroughGuards(Vector3 eye, Vector3 target)
        {
            Vector3 d = target - eye; float len = d.magnitude;
            if (len < 0.01f) return true;
            int n = Physics.RaycastNonAlloc(eye, d / len, witnessHits, len, sightMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = witnessHits[i].collider;
                if (c.transform.IsChildOf(player.transform) || c.GetComponentInParent<GuardAI>() != null) continue;
                return false;
            }
            return true;
        }
        static readonly RaycastHit[] witnessHits = new RaycastHit[12];

        void DiscoverBody(GuardAI body)
        {
            body.BodyDiscovered = true;
            LastKnownPosition = body.transform.position;
            Suspicion = Mathf.Max(Suspicion, 0.6f);
            EnterState(GuardState.Search);
            searchTimer = BodySearchSeconds; // 2026-12-25 Fable 3차 3번 「시체를 본 뒤 최소 30~45초 수색」: 10 × 1.6 = 16초 → 40초
            coverSearchUntil = Time.time + BodySearchSeconds;
            BodyFound?.Invoke(this, body);
        }

        /// <summary>2026-12-25 Fable 3차 3번: 시체(기절체)를 본 경비와 짝이 마지막 위치 주변을 뒤지는 시간(초)</summary>
        public const float BodySearchSeconds = 90f; // 2026-12-26 Fable 5차 3번 「약 40초 뒤 순찰 복귀」: 40 → 90초
        /// <summary>2026-12-26 Fable 5차 3번: 이 시각까지는 시체 주변 CoverSearchRadius m 안의 엄폐물 뒤(시체 자리에서 안 보이는 곳)를 골라 돌아본다</summary>
        float coverSearchUntil;
        const float CoverSearchRadius = 10f;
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
                SetDestReachable(position);
            }
            searchTimer = Mathf.Max(searchTimer, minSearch);
            if (minSearch >= BodySearchSeconds) coverSearchUntil = Time.time + minSearch;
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
            if ((IgnorePlayer || TutorialStage.Blind(this)) && source != null && source.GetComponentInParent<PlayerController>() != null) return;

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

            if (WhistleNoise && State != GuardState.Alert)
            {
                if (WhistleDryRun) { if (!WhistleHeard.Contains(this)) WhistleHeard.Add(this); return; }
                if (WhistleAllowed != null && !WhistleAllowed.Contains(this)) return;
            }
            LastKnownPosition = pos;
            if (WhistleNoise && State == GuardState.Search)
            {   // 9차 6번 「수색 상태에서 휘파람 무시」(밤1_다시/17→18): 수색 경비도 들은 것으로 세고, 그 자리를 뒤진다
                if (!WhistleHeard.Contains(this)) WhistleHeard.Add(this);
                searchTimer = Mathf.Max(searchTimer, searchDuration * 0.6f);
                waitTimer = 0f; priorityPoint = null;
                SetDestReachable(pos);
                return;
            }
            if (WhistleNoise && (State == GuardState.Patrol || State == GuardState.Suspicious))
            {
                lurePoint = pos;   // 2026-12-26 Fable 4차 3번 「휘파람을 들은 뒤 1초 만에 경보 100%」: 휘파람은 의심을 더 올리지 않고 소리 난 곳으로 걸어와 살피게만 한다
                Suspicion = Mathf.Clamp(Suspicion, suspiciousThreshold + 0.1f, 0.5f);
                lured = true;
                if (!WhistleHeard.Contains(this)) WhistleHeard.Add(this); // 2026-12-26 Fable 6차 6번: 실제로 들은 경비(벽 감쇠 포함)
                if (State == GuardState.Suspicious) { investigating = false; hasLookBase = false; SetDest(pos); }
                else EnterState(GuardState.Suspicious);
                return;
            }
            switch (State)
            {
                case GuardState.Patrol:
                    Suspicion = Mathf.Max(Suspicion, suspiciousThreshold + 0.1f);
                    EnterState(GuardState.Suspicious);
                    break;
                case GuardState.Suspicious:
                    Suspicion = Mathf.Min(1f, Suspicion + 0.06f);
                    if (lured && Suspicion < LureBreakSuspicion) { LastKnownPosition = lurePoint; break; } // 9차 6번: 끌려오는 중 발소리는 의심만 올린다(휘파람 자리로 간다)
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
            // 2026-12-27 10차 「추격」: 가까운 경비만 쫓아오고(먼저 본 경비 포함 GuardPursuit.MaxPursuers명) 나머지는 자기 자리에서 그쪽을 경계한다
            GuardPursuit.Split(this, heard, shareFollow, shareHold);
            foreach (var g in shareFollow) g.ReceiveAlert(LastKnownPosition);
            foreach (var g in shareHold) g.ReceiveAlertHold(LastKnownPosition);
            // 2026-12-16: 같은 경비의 "침입자 발견" 무전은 6초에 한 번만(위치 공유는 매번)
            if (GuardDirector.Instance != null && Time.time - lastAlertRadio >= 6f)
            {
                lastAlertRadio = Time.time;
                GuardDirector.Instance.OnAlertShared(this, LastKnownPosition, heard.Count);
            }
        }

        /// <summary>2026-12-27 10차: 기본 조작 연습 동안 꺼 뒀다가(SetActive false) 다시 켰을 때 부른다. 끌 때 NavMeshAgent 길이 지워져
        /// 걷던 경비가 「도착」으로 처리돼 다음 순찰점으로 건너뛰지 않게, 하던 상태의 목적지를 다시 준다(상태 · 의심 · 순찰 번호는 끄는 동안 그대로 남아 있다)</summary>
        public void ResumeAfterPause()
        {
            if (IsKnockedOut || agent == null || !agent.isOnNavMesh) return;
            agent.isStopped = false;
            repathTimer = 0f;
            if (State == GuardState.Patrol)
            {
                if (patrolPoints != null && patrolIndex >= 0 && patrolIndex < patrolPoints.Length && patrolPoints[patrolIndex] != null) SetDest(patrolPoints[patrolIndex].position);
            }
            else SetDestReachable(LastKnownPosition);
        }

        static readonly List<GuardAI> shareFollow = new List<GuardAI>(), shareHold = new List<GuardAI>();

        /// <summary>2026-12-27 10차: 무전을 들었지만 쫓는 인원이 찼다 — 자기 자리에서 경보 쪽으로 한 걸음 내디뎌 살피고(의심), 보이면 그때 반응한다</summary>
        public void ReceiveAlertHold(Vector3 position)
        {
            if (IsKnockedOut || State == GuardState.Alert || State == GuardState.Search) return;
            Suspicion = Mathf.Max(Suspicion, suspiciousThreshold + 0.05f);
            LastKnownPosition = GuardPursuit.HoldPoint(transform.position, position);
            if (State == GuardState.Suspicious) { investigating = false; SetDest(LastKnownPosition); }
            else EnterState(GuardState.Suspicious);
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

        /// <summary>2026-12-26 Fable 8차 4번 「시체를 본 경비가 19m에서 수색 95%로 16초 서 있다가 순찰 복귀」(8~10): 수색 목적지가 닿지 않는 곳(상자 위 · 길 밖)이면
        /// 길이 끊겨 제자리에 「도착」한 것으로 처리됐다 → 그 둘레 4m 안 걸어서 닿는 가장 가까운 곳으로 간다</summary>
        void SetDestReachable(Vector3 p)
        {
            if (!agent.isOnNavMesh) return;
            if (agent.CalculatePath(p, scratchPath) && scratchPath.status == NavMeshPathStatus.PathComplete) { agent.SetDestination(p); return; }
            for (float r = 1f; r <= 4.01f; r += 1.5f)
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, r, NavMesh.AllAreas) && agent.CalculatePath(hit.position, scratchPath) && scratchPath.status == NavMeshPathStatus.PathComplete)
                { agent.SetDestination(hit.position); return; }
            agent.SetDestination(p);
        }

        // ---------------- 2026-12-26 Fable 6차 3번: 무리 전투 배치 ----------------
        // 경보 경비가 주인공 RingJoin m 안에 둘 넘게 있으면: 가까운 RingInner명은 안쪽 원(RingNear, 칠 수 있는 거리), 나머지는 바깥 원(RingFar)에서 자세.
        // 각자 지금 방향을 기준으로, 서로 RingMinGap m 넘게 떨어지게 벌리고, 무리 평균 방향 ±RingArc° 안(반원)으로 모은다(사진 69 · 70 여섯이 한 점에 겹침 → 88_2처럼).
        // 2026-12-27 Fable 9차 2번 「전투 때는 1~2명만 붙고 나머지는 1.5~2m 밖에서 둘러싸기」: 바깥 원 2.3 → 2.8m(붙는 원 1.3m에서 1.5m 밖)
        public const float RingJoin = 7f, RingNear = 1.3f, RingFar = 2.8f, RingMinGap = 1.6f, RingArc = 100f; // 2026-12-26 Fable 7차 4번 「4~5m에서 서 있기만」: 바깥 원 2.9 → 2.3m(둘러싸 조여 온다)
        public const int RingInner = 2;
        static int ringFrame = -1;
        static readonly Dictionary<GuardAI, Vector3> ringSlots = new Dictionary<GuardAI, Vector3>();
        static readonly List<GuardAI> ringList = new List<GuardAI>();
        static float[] ringAng = new float[16], ringRad = new float[16];

        bool RingSlot(out Vector3 slot)
        {
            slot = default;
            if (player == null || PlayerCombat.Instance == null) return false;
            if (ringFrame != Time.frameCount) { ringFrame = Time.frameCount; BuildRing(player.transform.position); }
            return ringSlots.TryGetValue(this, out slot);
        }

        static void BuildRing(Vector3 c)
        {
            ringSlots.Clear(); ringList.Clear();
            foreach (var g in All)
            {
                if (g == null || g.IsKnockedOut || g.State != GuardState.Alert) continue;
                Vector3 d = g.transform.position - c;
                if (Mathf.Abs(d.y) > 1.5f) continue;
                d.y = 0f;
                if (d.sqrMagnitude < RingJoin * RingJoin) ringList.Add(g);
            }
            int n = ringList.Count;
            if (n < 2) return; // 2027-01-01: 둘도 벌린다(Fable 12차 「둘이 앞뒤로 포개짐」). 혼자면 예전처럼
            ringList.Sort((a, b) => FlatSqr(a.transform.position - c).CompareTo(FlatSqr(b.transform.position - c)));
            if (ringAng.Length < n) { ringAng = new float[n]; ringRad = new float[n]; }
            float sx = 0f, sz = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = ringList[i].transform.position - c;
                ringAng[i] = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                ringRad[i] = i < RingInner ? RingNear : RingFar;
                float w = 1f / Mathf.Max(0.5f, Mathf.Sqrt(FlatSqr(d)));
                sx += Mathf.Sin(ringAng[i] * Mathf.Deg2Rad) * w; sz += Mathf.Cos(ringAng[i] * Mathf.Deg2Rad) * w;
            }
            float mean = Mathf.Atan2(sx, sz) * Mathf.Rad2Deg;
            for (int iter = 0; iter < 10; iter++)
            {
                for (int i = 0; i < n; i++)
                    for (int j = i + 1; j < n; j++)
                    {
                        Vector3 pi = Quaternion.Euler(0f, ringAng[i], 0f) * Vector3.forward * ringRad[i];
                        Vector3 pj = Quaternion.Euler(0f, ringAng[j], 0f) * Vector3.forward * ringRad[j];
                        float gap = Vector3.Distance(pi, pj);
                        if (gap >= RingMinGap) continue;
                        float r = Mathf.Min(ringRad[i], ringRad[j]);
                        float push = (RingMinGap - gap) / r * Mathf.Rad2Deg * 0.5f + 0.5f;
                        float side = Mathf.DeltaAngle(ringAng[i], ringAng[j]) >= 0f ? 1f : -1f;
                        if (Mathf.Abs(Mathf.DeltaAngle(ringAng[i], ringAng[j])) < 0.5f) side = (i + j) % 2 == 0 ? 1f : -1f;
                        ringAng[i] -= side * push; ringAng[j] += side * push;
                    }
                for (int i = 0; i < n; i++) ringAng[i] = mean + Mathf.Clamp(Mathf.DeltaAngle(mean, ringAng[i]), -RingArc, RingArc);
            }
            for (int i = 0; i < n; i++)
            {
                Vector3 want = c + Quaternion.Euler(0f, ringAng[i], 0f) * Vector3.forward * ringRad[i];
                if (NavMesh.SamplePosition(want, out NavMeshHit hit, 0.8f, NavMesh.AllAreas)) ringSlots[ringList[i]] = hit.position;
            }
        }

        static float FlatSqr(Vector3 v) => v.x * v.x + v.z * v.z;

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
            if (Time.time < coverSearchUntil)
            {
                // 시체 자리(눈높이)에서 가려진 곳 = 엄폐물 뒤. 못 찾으면 아래 예전 방식
                Vector3 from = LastKnownPosition + Vector3.up * 1.2f;
                for (int i = 0; i < 16; i++)
                {
                    Vector2 c = Random.insideUnitCircle * CoverSearchRadius;
                    if (c.magnitude < 3f) continue;
                    Vector3 p = LastKnownPosition + new Vector3(c.x, 0f, c.y);
                    if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.2f, NavMesh.AllAreas)) continue;
                    if (Mathf.Abs(hit.position.y - LastKnownPosition.y) > 0.6f) continue;
                    if (!Physics.Linecast(from, hit.position + Vector3.up * 1.0f, sightMask, QueryTriggerInteraction.Ignore)) continue;
                    if (!agent.CalculatePath(hit.position, scratchPath) || scratchPath.status != NavMeshPathStatus.PathComplete) continue;
                    return hit.position;
                }
            }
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

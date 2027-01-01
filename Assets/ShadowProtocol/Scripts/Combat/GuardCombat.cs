using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 근접전: 경보(추격) 중 플레이어를 붙잡을 거리에 오면 즉시 실패 대신 전투에 들어간다(Engage).
    /// 공격 = 예고 동작(guardWindup, 머리 위 !!) → 타격 → 회복. 동시에 예고하는 경비 수를 제한해 차례로 공격한다.
    /// 버티는 힘(poise): 쌓인 피해가 guardPoise를 넘어야 비틀거리고, 예고 중에는 맞아도 끊기지 않는다.
    /// 체력이 다하면 기절(기존 HitFall). 경보에서 벗어나거나(수색) disengageDistance보다 멀어지면 전투에서 빠진다(추격은 계속).
    /// </summary>
    [RequireComponent(typeof(GuardAI))]
    public class GuardCombat : MonoBehaviour
    {
        public static readonly List<GuardCombat> All = new List<GuardCombat>();

        enum Phase { Ready, Windup, Recover, Stagger }

        public float Health { get; private set; }
        public float Health01 => Health / Mathf.Max(1f, S.guardHealth);
        public bool Engaged { get; private set; }
        public bool WindingUp => phase == Phase.Windup;
        /// <summary>예고 동작이 끝나(타격하)기까지 남은 시간(초), 예고 중이 아니면 -1</summary>
        public float WindupLeft => phase == Phase.Windup ? timer : -1f;
        /// <summary>타격 뒤 회복 남은 시간(없으면 -1) — 진압봉 휘두르기(GuardBatonSwing)가 내려친 뒤 자세를 본다</summary>
        public float RecoverLeft => phase == Phase.Recover ? timer : -1f;
        public GuardAI Guard => guard;

        static CombatSettings S => CombatSettings.Current;

        GuardAI guard; GuardPistol pistol;
        /// <summary>시험용: 권총 든 채 봉 금지 검사가 권총에 연결됐는가</summary>
        public bool PistolLinked { get { if (pistol == null) pistol = GetComponent<GuardPistol>(); return pistol != null; } }
        NavMeshAgent agent;
        GuardLocomotion loco;
        CombatAnim anim;
        CharacterAnimDriver drv;
        Phase phase;
        float timer, nextAttack, poiseDamage;
        static float nextAnyAttack; // 한 경비가 친 뒤 다른 경비가 예고에 들어갈 수 있는 시각(여럿이어도 한 명씩)
        Vector3 knock; // 아직 덜 밀린 거리

        void Awake()
        {
            guard = GetComponent<GuardAI>();
            agent = GetComponent<NavMeshAgent>();
            loco = GetComponent<GuardLocomotion>();
            Health = S.guardHealth;
            if (GetComponent<GuardBeamNearLimit>() == null) gameObject.AddComponent<GuardBeamNearLimit>();
        }

        /// <summary>플레이어가 내딛으며 밀어낸다. 한 번에 옮기면 튀므로 쌓아 두고 Update에서 짧게 나눠 민다</summary>
        public void Shove(Vector3 delta) => knock += delta;

        // 2026-12-21 「맞으면 뒤로 크게 젖혀진다 → 젖힘은 15° 안, 대신 한 발 물러서게」: 맞은 방향으로 guardHitStep만큼 천천히(guardHitStepRate) 물러선다
        Vector3 stepBack;
        /// <summary>시험 기록용: 지금까지 맞아서 물러선 거리 합(m)</summary>
        public float SteppedBack { get; private set; }

        void ApplyKnock(float dt)
        {
            if ((knock.sqrMagnitude < 1e-6f && stepBack.sqrMagnitude < 1e-6f) || !agent.enabled || !agent.isOnNavMesh) { knock = stepBack = Vector3.zero; return; }
            Vector3 step = knock * (1f - Mathf.Exp(-S.shoveRate * dt));
            knock -= step;
            Vector3 back = stepBack * (1f - Mathf.Exp(-Mathf.Max(1f, S.guardHitStepRate) * dt));
            stepBack -= back;
            step += back;
            Vector3 from = transform.position;
            agent.nextPosition = from + step; // NavMesh 안에서만(벽을 뚫지 않게)
            transform.position = agent.nextPosition;
            if (back.sqrMagnitude > 0f) SteppedBack += Vector3.Dot(transform.position - from, back.normalized) * Mathf.Clamp01(back.magnitude / Mathf.Max(1e-5f, step.magnitude));
            if (drv != null) drv.IgnoreMove(transform.position - from);
        }

        /// <summary>근접전 전(경보 반응 중)에 이미 가까우면 그 자리에 선다</summary>
        public void Hold()
        {
            if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
            if (loco != null) loco.Halt();
        }

        void Start()
        {
            drv = GetComponentInChildren<CharacterAnimDriver>();
            var a = drv != null ? drv.Animator : GetComponentInChildren<Animator>();
            anim = new CombatAnim(a);
            pose = GetComponentInChildren<CharacterProceduralPose>();
            if (GetComponent<GuardBodyClearance>() == null) gameObject.AddComponent<GuardBodyClearance>(); // 2026-12-30 몸 파고듦: 겹친 만큼 모델만 뒤로
            if (GetComponent<GuardBatonClear>() == null) gameObject.AddComponent<GuardBatonClear>(); // 2026-12-30 봉이 상자 뚫음: 닿으면 손목을 비켜 돌림
            Armored = a != null && a.avatar != null && a.avatar.name.ToLowerInvariant().Contains("heavyguard");
            if (a != null && a.isHuman)
            {
                headBone = a.GetBoneTransform(HumanBodyBones.Head);
                chestBone = a.GetBoneTransform(HumanBodyBones.Chest);
                if (chestBone == null) chestBone = a.GetBoneTransform(HumanBodyBones.Spine);
            }
        }

        // ---------------- 2026-12-14 타격감: 맞는 부위·젖혀짐·마무리 찌르기 ----------------
        CharacterProceduralPose pose;
        Transform headBone, chestBone;
        public CharacterProceduralPose Pose => pose;

        /// <summary>비틀거리는 중인가(버티는 힘이 꺾였거나 반격당함)</summary>
        public bool Staggered => phase == Phase.Stagger;
        /// <summary>시험 기록용 상태 한 줄(2026-12-16 경비 2명 교착 진단)</summary>
        public string DebugState => agent == null ? phase.ToString() : $"{phase} 멈춤 {(agent.enabled && agent.isOnNavMesh ? agent.isStopped.ToString() : "nav없음")} 목적지까지 {(agent.enabled && agent.isOnNavMesh ? (agent.destination - transform.position).magnitude : -1f):0.0} 속도 {agent.velocity.magnitude:0.00} 상태 {guard.State} 다음공격 {nextAttack - Time.time:0.0} 전체다음 {nextAnyAttack - Time.time:0.0}";
        /// <summary>마무리 찌르기(전투 중 E)를 받을 상태인가: 비틀거리는 중이거나 체력이 finisherHealth01 이하</summary>
        // 2026-12-25 Fable 2차 2번 「베기 3대에 기절」: 맞은 수로 체력을 깎는다(일반 3대 · 방호복 4대). 3번 쳐내기: 쳐낸 뒤 비틀거리는 동안(Broken) · 체력이 낮을 때만 숨통 끊기
        //   (맞을 때마다 0.4초 비틀거리므로 「비틀거림 = 숨통 끊기」로 두면 한 대마다 [E]가 떴다)
        public bool Finishable => Engaged && !guard.IsKnockedOut && (Health01 <= S.finisherHealth01 || Broken);
        public int HitsToKnockout => Mathf.Max(1, Armored ? S.hitsToKnockoutArmored : S.hitsToKnockoutNormal);
        /// <summary>쳐내기 신호(번쩍)가 켜져 있나: 예고 동작의 마지막 parrySignalLead초</summary>
        public bool ParrySignal => phase == Phase.Windup && !heavy && timer <= SignalLead;
        /// <summary>지금 우클릭하면 쳐내지는가: 타격 직전 판정 창(곤봉 0.35초 · 그 밖 0.25초) 안</summary>
        public bool ParryOpen => phase == Phase.Windup && !heavy && timer <= ParryWindowNow && timer > 0f;

        // ---------------- 2026-12-27 Fable 9차 3번 「막기 0.7초 → 베기 4번 → E 하나로 16명 모두 처치」: 막기를 깨는 강공격 ----------------
        // 가끔(주인공이 막기를 오래 쥐고 있으면 더 자주) 강공격: 내려치기 HeavyLead초 전부터 머리 위가 빨갛게 번쩍이고 「!!!」. 쳐내기 · 막기가 안 되고(막고 있으면 막기가 깨진다) 구르기로만 피한다
        public const float HeavyLead = 0.55f, HeavyChance = 0.15f, HeavyChanceBlocking = 0.45f, HeavyMinGap = 4f, HeavyDamageScale = 1.2f;
        bool heavy, heavyShown; int swingsThisFight;
        static float lastHeavyAt = -99f;
        public static int HeavyAttacks, HeavyHits; // 시험 기록용
        /// <summary>강공격 예고 중인가(머리 위 빨간 「!!!」)</summary>
        public bool HeavyWindup => heavy && phase == Phase.Windup;
        /// <summary>2026-12-28: 기본 조작 연습(TutorialStage)이 켠다 — 연습 상대가 강공격만 한다(PickHeavy)</summary>
        public static bool ForceHeavyForDummy;
        public bool HeavySignal => HeavyWindup && timer <= HeavyLead;
        /// <summary>교전 경비가 둘 이상이면 공격 간격을 이만큼 늘린다(무방비면 3초에 60 깎이던 것)</summary>
        public const float MultiGapExtra = 0.4f;
        static int EngagedCount() { int n = 0; foreach (var g in All) if (g.Engaged && !g.guard.IsKnockedOut) n++; return n; }

        // ---------------- 2026-12-27 1차 실행판 확인(글 3/25) 「막기 0.3초 → E → 베기 2번 하나로 다 이기는 만능 수법」: 경비가 같은 수를 읽는다 ----------------
        // 쳐내기를 당할 때마다 경비 무리 전체의 「읽기」가 1 오르고 ReadDecaySeconds초에 1씩 내려간다(다른 방법으로 싸우면 저절로 풀린다).
        // 읽기 ReadFrom 이상이면 ① 예고 시작이 0~ReadJitter초 들쭉날쭉해지고(정해진 박자로 미리 막는 것이 빗나간다 — 「!!」 신호는 그대로라 보고 누르면 된다)
        // ② 쳐내기 창보다 먼저 막기를 들고 있으면 ReadFeintChance 확률로 빨간 「!!!」 강공격으로 바꾼다(막기 뒤 바로 강공격 → 구르기로 피해야 한다).
        // 어려워지기만 하지 않게: 강공격을 구르기로 피하면(헛침) 그 경비가 크게 비틀거려 「[E] 숨통 끊기」 틈이 난다(쳐내기와 같은 보상, 읽기와 상관없이).
        public const float ReadFrom = 2f, ReadDecaySeconds = 15f, ReadJitter = 0.3f, ReadFeintChance = 0.6f;
        static float readValue, readAt;
        /// <summary>경비 무리가 주인공의 쳐내기를 읽은 정도(최근 쳐내기 수, 시간에 따라 줄어든다)</summary>
        public static float Read
        {
            get
            {
                if (readAt > Time.time) { readAt = Time.time; readValue = 0f; } // 장면을 다시 불러온 뒤
                return Mathf.Max(0f, readValue - (Time.time - readAt) / ReadDecaySeconds);
            }
        }
        static void ReadAdd(float v) { readValue = Read + v; readAt = Time.time; }
        public static int ReadFeints, HeavyWhiffs; // 시험 기록용
        bool feinted;

        // ---------------- 2026-12-28 Fable 10차 블라인드 260~270 · 300~310 「구르기 → 3번 베기 되풀이로 5명을 피해 0으로」: 경비가 구르기 박자를 읽는다 ----------------
        // 일반 공격을 구르기로 헛칠 때마다 무리 전체의 「구르기 읽기」가 1 오르고 DodgeReadDecaySeconds초에 1씩 내려간다.
        // DodgeReadFrom 이상이면 예고 시작 때 LateChance 확률로 「늦춰 치기」: 예고가 LateExtra초 길어진다(일찍 구르면 무적이 끝난 뒤 맞는다).
        // 쳐내기 신호(번쩍)는 실제 타격 시각 기준이라 보고 누르면 그대로 피한다 — 박자로 미리 구르는 것만 빗나간다.
        public const float DodgeReadFrom = 2f, DodgeReadDecaySeconds = 15f, LateChance = 0.3f, LateExtra = 0.35f;
        static float dodgeReadValue, dodgeReadAt;
        public static float DodgeRead
        {
            get
            {
                if (dodgeReadAt > Time.time) { dodgeReadAt = Time.time; dodgeReadValue = 0f; } // 장면을 다시 불러온 뒤
                return Mathf.Max(0f, dodgeReadValue - (Time.time - dodgeReadAt) / DodgeReadDecaySeconds);
            }
        }
        static void DodgeReadAdd(float v) { dodgeReadValue = DodgeRead + v; dodgeReadAt = Time.time; }
        public static int LateSwings, DodgeWhiffs; // 시험 기록용

        bool PickHeavy(PlayerCombat p)
        {
            if (lastHeavyAt > Time.time) lastHeavyAt = -99f; // 장면을 다시 불러온 뒤
            // 2026-12-28 Fable 10차: 기본 조작 연습 「강공격 굴러 피하기」 과제 동안 연습 상대는 교전 1.5초 뒤부터 2.5초 간격으로 강공격만 한다
            if (ForceHeavyForDummy && TutorialStage.Active && TutorialStage.IsDummy(guard))
            {
                if (Time.time - engagedAt < 1.5f || Time.time - lastHeavyAt < 2.5f) return false;
                lastHeavyAt = Time.time; HeavyAttacks++;
                return true;
            }
            if (swingsThisFight < 1 || Time.time - lastHeavyAt < HeavyMinGap || Time.time - engagedAt < 2.5f) return false;
            float chance = p.Blocking && p.BlockHeldFor > 0.5f ? HeavyChanceBlocking : HeavyChance;
            if (Random.value >= chance) return false;
            lastHeavyAt = Time.time; HeavyAttacks++;
            return true;
        }
        bool HasBaton { get { if (!batonLooked) { batonLooked = true; baton = GetComponent<GuardBatonSwing>() != null; } return baton; } }
        bool batonLooked, baton;
        float SignalLead => HasBaton ? S.parrySignalLead : S.parrySignalLeadOther;
        float ParryWindowNow => HasBaton ? S.parryWindow : S.parryWindowOther;
        public static int ParryCount; // 시험 기록용
        static GuardCombat lastStriker; // 2026-12-25 Fable 2차 5번: 두 명이면 번갈아 친다
        public static GuardCombat LastStriker => lastStriker; // 시험 기록용
        bool signalShown;

        /// <summary>쳐내기 성공(PlayerCombat이 부른다): 휘두르던 공격이 끊기고 parryStagger초 크게 비틀거리며 그동안 「[E] 숨통 끊기」</summary>
        public void Parried()
        {
            if (guard.IsKnockedOut) return;
            ParryCount++;
            ReadAdd(1f);
            pendingBreak = false;
            brokenUntil = Time.time + S.parryStagger;
            Stagger(S.parryStagger);
            var p = PlayerCombat.Instance;
            if (p != null) { Vector3 away = transform.position - p.transform.position; away.y = 0f; if (away.sqrMagnitude > 1e-4f) stepBack += away.normalized * S.guardHitStepHeavy; }
            // 2026-12-26 Fable 5차 2번 「쳐냈다! [E] 뒤 늦게 누르면 실패하고 맞음」: 무너진 동안(숨통 끊을 틈)은 다른 경비도 치지 않는다(예전엔 절반 1초)
            nextAnyAttack = Mathf.Max(nextAnyAttack, brokenUntil);
        }

        // ---------------- 2026-12-25 Fable 블라인드 평가 5번: 자세 무너짐 ----------------
        // 일반 경비는 3번, 방호복(heavyguard 모델) 경비는 5번 베이면 크게 비틀거리고 그동안 「[E] 숨통 끊기」. 머리 위 자세 게이지(GuardStatusIndicator)가 이 몫을 보인다
        int breakHits, landedHits; float brokenUntil;
        // 2026-12-25 Fable 3차 「경비가 한 번은 휘두르게」: 휘두르지 못한 채 guardCounterAfterHits대 맞으면 끊기지 않는 반격 휘두르기(맞아도 비틀거리지 않음, 쳐내기는 됨)
        int hitsSinceSwing; bool armoredSwing, pendingBreak; float engagedAt;
        public bool ArmoredSwing => armoredSwing && phase == Phase.Windup;
        public static int CounterSwings; // 시험 기록용
        public bool Armored { get; private set; }
        public int BreakHits => breakHits;
        public int HitsToBreak => Mathf.Max(1, Armored ? S.breakHitsArmored : S.breakHitsNormal);
        public bool Broken => Time.time < brokenUntil;
        public float Posture01 => Broken ? Mathf.Clamp01((brokenUntil - Time.time) / Mathf.Max(0.1f, S.parryStagger)) : 0f; // 2026-12-25 2차: 쳐낸 뒤 비틀거리는 남은 시간(숨통 끊을 틈)
        public static int Breaks; // 시험 기록용

        /// <summary>겨냥점(뼈 중심): 얼굴(턱 높이) 또는 몸통(명치). 뼈가 없으면 키로 어림한다.</summary>
        public Vector3 AimCenter(bool head)
        {
            // 2026-12-14 사진 검수: 머리 뼈 위 5cm는 코·눈 높이였다 → 머리 뼈 아래 punchChinBelowHead(턱)
            if (head) return headBone != null ? headBone.position - Vector3.up * S.punchChinBelowHead : transform.position + Vector3.up * 1.55f;
            return chestBone != null ? chestBone.position - Vector3.up * 0.04f : transform.position + Vector3.up * 1.2f;
        }

        /// <summary>seenFrom 쪽에서 본 겨냥 부위 앞, 주인공 손목 뼈가 멈출 자리(몸 표면에서 주먹 길이만큼 앞)</summary>
        public Vector3 AimSurface(bool head, Vector3 seenFrom)
        {
            Vector3 c = AimCenter(head), d = seenFrom - c;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-6f) return c;
            return c + d.normalized * (head ? S.punchSurfaceHead : S.punchSurfaceBody);
        }

        /// <summary>칼에 찔려 죽었다(PlayerTools.CombatFinisher): 체력 0, 전투에서 빠진다. 쓰러짐·기록은 부른 쪽이 한다.</summary>
        public void MarkKilled()
        {
            Health = 0f;
            Disengage();
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); if (stretchAnim != null && stretchSpeed > 0f && Mathf.Approximately(stretchAnim.speed, stretchSpeed)) stretchAnim.speed = 1f; stretchSpeed = -1f; } // 무너짐을 늘이던 속도 되돌림(2026-12-29)

        /// <summary>전투 시작(GuardAI가 붙잡을 거리에서 부른다). 플레이어 전투 컴포넌트가 없으면 false(예전처럼 즉시 실패).</summary>
        public bool Engage()
        {
            var p = PlayerCombat.Instance;
            if (p == null || guard.IsKnockedOut) return false;
            if (Engaged) return true;
            Engaged = true;
            phase = Phase.Ready;
            poiseDamage = 0f;
            breakHits = landedHits = 0; brokenUntil = 0f;
            hitsSinceSwing = 0; armoredSwing = pendingBreak = false; engagedAt = Time.time; heavy = false; swingsThisFight = 0;
            // 2026-12-25 Fable 3차 6번 「발각 직후 1초쯤 경비가 무기를 뽑는 틈」: 첫 공격 예고는 guardDrawTime 뒤부터(첫 타격까지 + guardWindup)
            nextAttack = Time.time + Mathf.Max(S.guardFirstAttackDelay, S.guardDrawTime);
            JoinNearby(S.joinRadius, true);
            return true;
        }

        /// <summary>주변 경비를 부른다(보이는 경비만, 또는 소리라 벽 너머도).
        /// 2026-12-28 Fable 10차 블라인드 71_2 · 85_1 「둘째 밤 한 명에게 들키면 6명이 한꺼번에 옴」(Player.log 「침입자 발견」 6줄 연쇄, 수신 5 → 4 → … → 0):
        /// 예전엔 반경 안 경비를 모두 곧장 경보(JoinCombat)로 넣어 무전 추격 상한(GuardPursuit.MaxPursuers)을 건너뛰었다 →
        /// 보이는 경비는 상한 안에서만 합류하고 나머지는 자기 자리에서 경계(ReceiveAlertHold), 칼 소리는 의심(ReceiveAlert)만 — 와서 눈으로 봐야 경보</summary>
        void JoinNearby(float radius, bool needSight)
        {
            var p = PlayerCombat.Instance;
            if (p == null) return;
            Vector3 at = p.transform.position;
            joinHeard.Clear(); joinAlerted.Clear();
            foreach (var g in GuardAI.All)
                if (g != null && g != guard && !g.IsKnockedOut && (g.transform.position - transform.position).sqrMagnitude < radius * radius &&
                    (!needSight || CombatAnim.Clear(transform, g.transform)))
                    (g.State == GuardState.Alert ? joinAlerted : joinHeard).Add(g);
            foreach (var g in joinAlerted) g.JoinCombat(at); // 이미 경보인 경비는 마지막 위치만 새로(인원은 그대로)
            if (!needSight) { foreach (var g in joinHeard) g.ReceiveAlert(at); return; }
            GuardPursuit.Split(guard, joinHeard, joinFollow, joinHold);
            foreach (var g in joinFollow) g.JoinCombat(at);
            foreach (var g in joinHold) g.ReceiveAlertHold(at);
        }
        static readonly List<GuardAI> joinHeard = new List<GuardAI>(), joinAlerted = new List<GuardAI>(), joinFollow = new List<GuardAI>(), joinHold = new List<GuardAI>();

        /// <summary>2026-12-26 Fable 7차 4번 「경비끼리 0.8m 이상」(59, 61_2에서 5명 겹침): 교전 중인 경비는 깨어 있는 다른 경비와 MinGuardGap m 안이면
        /// 서로 반씩 비켜 선다(초당 PushSpeed m까지, NavMesh 위에서만). 제자리(GuardAI 무리 배치)가 있어도 몸끼리 맞닿는 순간을 막는다.</summary>
        public const float MinGuardGap = 1.2f; // 2027-01-01 Fable 12차: 0.8m로는 두셋이 앞뒤로 포개져 한 덩어리(어깨 폭 0.6m + 장비)
        const float BrokenGrace = 0.4f;
        const float PushSpeed = 2.5f;
        /// <summary>시험 기록용: 교전 중 가장 가까웠던 경비끼리 거리(m)</summary>
        public static float MinGapSeen = 99f;
        void KeepApart(float dt)
        {
            if (!agent.enabled || !agent.isOnNavMesh) return;
            Vector3 push = Vector3.zero;
            foreach (var o in All)
            {
                if (o == this || o == null || o.guard.IsKnockedOut) continue;
                Vector3 d = transform.position - o.transform.position; d.y = 0f;
                float m = d.magnitude;
                if (Mathf.Abs(transform.position.y - o.transform.position.y) > 1.5f || m >= MinGuardGap) continue;
                if (Engaged || o.Engaged) MinGapSeen = Mathf.Min(MinGapSeen, m);
                Vector3 dir = m > 0.01f ? d / m : Quaternion.Euler(0f, (Mathf.Abs(name.GetHashCode()) % 8) * 45f, 0f) * Vector3.forward;
                push += dir * ((MinGuardGap - m) * 0.5f);
            }
            if (push.sqrMagnitude < 1e-6f) return;
            // 2026-12-27 Fable 9차 2번 「문 · 복도에서 2~4명이 한 점에 포개짐」(본판/밤1/48 · 64_3): 문틀처럼 옆이 막힌 곳에서는 서로 미는 방향이 벽이라
            // NavMesh가 막아 그대로 겹쳐 있었다 → 막히면 주인공 반대쪽(뒤로 물러서기) · 좌우 90°로 다시 시도한다
            {
                Vector3 want = Vector3.ClampMagnitude(push, PushSpeed * dt);
                if (NavMesh.Raycast(transform.position, transform.position + want, out NavMeshHit nh, NavMesh.AllAreas) && nh.distance < want.magnitude * 0.4f)
                {
                    var pcp = PlayerCombat.Instance;
                    Vector3 back = pcp != null ? transform.position - pcp.transform.position : -transform.forward; back.y = 0f;
                    Vector3[] tries = { back, Quaternion.Euler(0f, 90f, 0f) * push, Quaternion.Euler(0f, -90f, 0f) * push };
                    foreach (var t in tries)
                    {
                        if (t.sqrMagnitude < 1e-6f) continue;
                        Vector3 w = t.normalized * want.magnitude;
                        if (!NavMesh.Raycast(transform.position, transform.position + w, out NavMeshHit th, NavMesh.AllAreas) || th.distance >= w.magnitude * 0.6f) { push = w; break; }
                    }
                }
            }
            // 2026-12-26 Fable 8차 10번 「7차 KeepApart가 왜 안 먹는지」(52_2 · 54_2: 두 경비가 0.1m): 몸은 GuardLocomotion이 agent.updatePosition = false로 직접 옮긴다 —
            // agent.Move는 에이전트 자리만 바꾸고 몸(transform)은 그대로였고, 같은 프레임 LateUpdate가 에이전트 자리를 몸 기준으로 덮어썼다 → 맞아서 물러설 때(ApplyKnock)처럼 몸을 직접 옮긴다
            Vector3 from = transform.position;
            agent.nextPosition = from + Vector3.ClampMagnitude(push, PushSpeed * dt); // NavMesh 안에서만
            transform.position = agent.nextPosition;
            if (drv != null) drv.IgnoreMove(transform.position - from);
        }

        void Update()
        {
            UpdateStretch(); // 무너짐을 늘이던 애니메이터 속도를 끝나면 되돌린다(교전이 끝난 프레임에도)
            // 7차 4번 시험(밤 2, 경비 4명 0.56~0.76m): 교전 전 다가오는 경계 경비끼리도 겹쳤다 → 경계(Alert) 경비는 모두 비켜 선다
            // 2026-12-27 Fable 9차 2번: 문 · 복도에서는 경계 전(수색 · 의심 · 순찰)에도 포개졌다 → 깨어 있는 경비는 모두 비켜 선다
            if (!Engaged) { if (guard != null && !guard.IsKnockedOut && GameManager.GameplayActive) KeepApart(Time.deltaTime); return; }
            var p = PlayerCombat.Instance;
            if (guard.IsKnockedOut || guard.State != GuardState.Alert || p == null) { Disengage(); return; }
            if (!GameManager.GameplayActive) return;
            ApplyKnock(Time.deltaTime);

            Vector3 to = p.transform.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist > S.disengageDistance) { Disengage(); return; } // 일반 추격으로
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = phase != Phase.Ready || dist <= S.guardAttackRange * S.guardHoldRangeScale;
                if (agent.isStopped && loco != null) loco.Halt();
            }
            KeepApart(Time.deltaTime);
            if (phase != Phase.Stagger && dist > 0.05f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to / dist), 1f - Mathf.Exp(-S.guardTurnRate * Time.deltaTime));

            timer -= Time.deltaTime;
            switch (phase)
            {
                case Phase.Ready:
                    // 권총을 손에 든 동안은 봉으로 치지 않는다: 총을 넣은 뒤(약 0.25초) 친다(사용자 지시 2026-12-18 "권총은 휘두르지 말고")
                    if (pistol == null) pistol = GetComponent<GuardPistol>(); // 권총은 GuardGear.Boot(씬 로드 뒤)에서 늦게 붙는다 → Awake가 아니라 여기서 찾는다(검토 7차)
                    if (dist <= S.guardAttackRange && (pistol == null || !pistol.IsDrawn) && Time.time >= nextAttack && Time.time >= nextAnyAttack && CountWindingUp() < (Crowd() ? S.crowdSimultaneousAttackers : S.maxSimultaneousAttackers) && !OtherShouldGo())
                    {
                        phase = Phase.Windup; signalShown = false;
                        timer = S.guardWindup;
                        if (Read >= ReadFrom) timer += Random.value * ReadJitter; // 읽기 ①: 박자를 흔든다
                        poiseDamage = 0f;
                        heavy = PickHeavy(p); heavyShown = false; feinted = false;
                        if (!heavy && DodgeRead >= DodgeReadFrom && Random.value < LateChance) { timer += LateExtra; LateSwings++; } // 2026-12-28 구르기 읽기: 늦춰 치기
                        anim.Fire(CombatAnim.GuardAttack);
                    }
                    break;
                case Phase.Windup:
                    // 읽기 ②: 쳐내기 창이 열리기 전에 막기를 들고 있으면 막기를 깨는 강공격으로 바꾼다(빨간 「!!!」가 HeavyLead초 넘게 남게)
                    if (!heavy && !feinted && !armoredSwing && Read >= ReadFrom && p.Blocking && timer > ParryWindowNow + 0.05f && !signalShown)
                    {
                        feinted = true;
                        if (Random.value < ReadFeintChance)
                        {
                            heavy = true; heavyShown = false; ReadFeints++; HeavyAttacks++; lastHeavyAt = Time.time;
                            timer = Mathf.Max(timer, HeavyLead + 0.15f);
                        }
                    }
                    if (heavy && !heavyShown && timer <= HeavyLead) // 강공격 신호: 빨간 번쩍 + 낮은 소리(구르기)
                    {
                        heavyShown = true; signalShown = true;
                        Vector3 sp = headBone != null ? headBone.position + Vector3.up * 0.15f : transform.position + Vector3.up * 1.9f;
                        SlashFx.Flash(sp, new Color(1f, 0.25f, 0.18f));
                        VarcoSound.PlayAt("block_clang", sp, 0.6f, 0.75f, 16f, 0f);
                        if (GameManager.Instance != null) GameManager.Instance.ShowBanner("<color=#FF5040>강공격!</color>  막을 수 없다 — <color=#9FC>Space</color> 구르기", 0.9f);
                    }
                    if (!signalShown && timer <= SignalLead) // 쳐내기 신호: 번쩍 + 소리
                    {
                        signalShown = true;
                        Vector3 sp = headBone != null ? headBone.position + Vector3.up * 0.15f : transform.position + Vector3.up * 1.9f;
                        SlashFx.Flash(sp);
                        VarcoSound.PlayAt("block_clang", sp, 0.45f, 1.9f, 14f, 0f);
                    }
                    if (timer <= 0f)
                    {
                        bool wasHeavy = heavy;
                        float hpBeforeStrike = p.Health; bool rolling = p.Dodging;
                        lastStriker = this; bool reached = Strike(p, to, dist); bool whiff = (rolling && p.Health >= hpBeforeStrike) || (!reached && dist <= S.guardAttackRange * 2f); /* 헛침: 구르는 중이거나 바로 앞에서 빗나감(멀리 물러난 것은 아니다). 2026-12-28: 무적이 끝난 구르기 중에 맞았으면 헛침이 아니다 */
                        if (!wasHeavy && rolling && whiff) { DodgeReadAdd(1f); DodgeWhiffs++; } // 2026-12-28 구르기 읽기
                        phase = Phase.Recover; timer = S.guardRecover; nextAnyAttack = Time.time + (Crowd() ? S.crowdHandoffDelay : S.attackerHandoffDelay) + (EngagedCount() >= 2 ? MultiGapExtra : 0f);
                        hitsSinceSwing = 0; armoredSwing = false; heavy = false; swingsThisFight++;
                        if (pendingBreak) { pendingBreak = false; landedHits = 0; Breaks++; brokenUntil = Time.time + S.parryStagger; Stagger(S.parryStagger); }
                        else if (wasHeavy && whiff)
                        {   // 강공격을 구르기로 피했다 → 헛친 경비가 크게 비틀거린다(쳐내기와 같은 「[E] 숨통 끊기」 틈)
                            HeavyWhiffs++; landedHits = 0; brokenUntil = Time.time + S.parryStagger; Stagger(S.parryStagger);
                            nextAnyAttack = Mathf.Max(nextAnyAttack, brokenUntil);
                            if (GameManager.Instance != null) GameManager.Instance.ShowBanner("<size=36><color=#FFE070>헛쳤다!</color></size>  <color=#FF7060>[E] 숨통 끊기</color>", 1.4f);
                        }
                    }
                    break;
                default: // 회복·비틀거림
                    if (timer > 0f) break;
                    nextAttack = Time.time + (phase == Phase.Stagger ? S.guardAttackIntervalAfterStagger : S.guardAttackInterval) + (EngagedCount() >= 2 ? MultiGapExtra : 0f);
                    phase = Phase.Ready;
                    break;
            }
        }

        public static int BatonHits;

        /// <summary>내려친다. 주인공에게 닿는 자리였으면 true(피했으면 · 벽 너머면 false)</summary>
        bool Strike(PlayerCombat p, Vector3 to, float dist)
        {
            if (dist > S.guardAttackRange * S.guardHitReachScale || Vector3.Angle(transform.forward, to) > S.guardHitAngle) return false; // 피했다
            if (Mathf.Abs(p.transform.position.y - transform.position.y) > S.heightTolerance || !CombatAnim.Clear(transform, p.transform)) return false; // 높이 차·벽 너머
            float before = p.Health; p.TakeHit(this, heavy ? S.guardDamage * HeavyDamageScale : S.guardDamage, heavy); if (p.Health < before) { BatonHits++; if (heavy) HeavyHits++; } // 시험 기록용: 실제로 체력이 깎인 봉만 센다
            return true;
        }

        /// <summary>전투 중인 경비가 crowdFrom명 이상인가(2026-12-15): 1~2명은 한 명씩 넉넉한 간격으로, 3명부터는 둘이 함께 짧은 간격으로 친다</summary>
        static bool Crowd()
        {
            int n = 0;
            foreach (var g in All) if (g.Engaged && !g.guard.IsKnockedOut) n++;
            return n >= Mathf.Max(2, S.crowdFrom);
        }

        /// <summary>방금 친 경비가 나이고, 칠 수 있는 다른 경비가 있으면 그쪽이 먼저(번갈아)</summary>
        bool OtherShouldGo()
        {
            if (lastStriker != this) return false;
            var p = PlayerCombat.Instance; if (p == null) return false;
            foreach (var g in All)
            {
                if (g == this || !g.Engaged || g.guard.IsKnockedOut || g.phase != Phase.Ready) continue;
                Vector3 d = p.transform.position - g.transform.position; d.y = 0f;
                if (d.magnitude <= S.guardAttackRange && Time.time >= g.nextAttack) return true;
            }
            return false;
        }

        /// <summary>2026-12-26 Fable 4차 1번: 권총도 봉과 같은 차례를 지킨다 — 다른 경비가 예고 중이거나 직전 타격 뒤 차례 간격 안이면 쏘지 않는다</summary>
        public static bool TurnFree => Time.time >= nextAnyAttack && CountWindingUp() == 0;
        /// <summary>권총이 쏜 뒤: 봉 경비도 anyHitGap 동안 예고에 들어가지 않는다</summary>
        public static void TookTurn() => nextAnyAttack = Mathf.Max(nextAnyAttack, Time.time + S.anyHitGap);

        static int CountWindingUp()
        {
            int n = 0;
            foreach (var g in All) if (g.WindingUp) n++;
            return n;
        }

        /// <summary>플레이어에게 맞음(주먹 = 기절). 쓰러뜨렸으면 true.
        /// hitPoint = 실제 맞은 자리(없으면 가슴 높이), head = 얼굴을 맞았나, kickDegrees = 젖혀지는 각(0이면 설정의 기본값).</summary>
        public bool TakeHit(float damage, Vector3? hitPoint = null, bool head = false, float kickDegrees = 0f)
        {
            if (guard.IsKnockedOut) return false;
            var p = PlayerCombat.Instance;
            if (!Engaged && p != null) { guard.JoinCombat(p.transform.position); Engage(); }
            JoinNearby(S.hitNoiseJoinRadius, false); // 칼 소리
            // 맞은 경비 가슴 높이에서 작은 피 튀김(때린 쪽 반대 + 위로). 설정 「피 표현」을 끄면 안 나온다
            Vector3 away = p != null ? transform.position - p.transform.position : -transform.forward;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
            // 2026-12-14: 피는 실제 맞은 자리에서(주먹이 닿은 얼굴·명치). 자리를 모르면 예전처럼 가슴 높이
            // 2026-12-25 Fable 3차 7번: 칼 베기는 PlayerCombat이 맞은 자리에서 이미 피를 튀긴다(한 대에 두 번 튀어 조각 · 바닥 자국이 두 벌이었다) → 자리를 모를 때만
            if (!hitPoint.HasValue) BloodFx.Hit(transform.position + Vector3.up * 1.3f + away * 0.15f, away + Vector3.up * 0.45f);
            // 2026-12-25 Fable 2차 2번 · 확정 수치: 칼 한 대 = 정해진 몫. HitsToKnockout대째에 비틀거리며 [E] 숨통 끊기(체력 막대는 빈다), 비틀거리는 중 한 대 더 베면 기절
            bool wasBroken = Broken;
            Health = Mathf.Max(1f, Health - S.guardHealth / HitsToKnockout);
            // 2026-12-26 Fable 8차 10번 「[E] 숨통 끊기 안내 뒤 0.1초에 E가 안 먹힘」(24 → 25_2): 무너진 직후 미리 눌러 둔 베기가 먼저 닿아 기절로 끝났다 → 무너진 뒤 BrokenGrace초는 베어도 기절하지 않는다(E 몫)
            bool down = wasBroken && Time.time > brokenUntil - S.parryStagger + BrokenGrace;
            bool breakNow = !down && ++landedHits >= HitsToKnockout;
            // 맞은 방향으로 머리·상체가 젖혀진다. 얼굴을 맞으면 고개도 옆으로 돌아간다(오른 주먹에 왼뺨을 맞음)
            if (pose != null)
            {
                float deg = kickDegrees > 0f ? kickDegrees : S.guardKickLight;
                if (down) deg = Mathf.Max(deg, S.guardKickKnockout);
                // 2026-12-16 사용자 지시 "맞을 때 단순히 머리 넘어감으로 끝나 약하다": 베인 쪽으로 몸통까지 틀어지고(가슴 30%·머리 70%),
                // 베인 자리를 손으로 움켜쥐며 몸을 접는다(찔린 경비와 같은 움켜쥐기). 쓰러지는 타는 HitFall이 맡는다.
                pose.HitKick(away, head ? deg : deg * 0.8f, head ? deg * 0.6f : deg * 0.45f);
                if (!down && hitPoint.HasValue) pose.Wound(hitPoint.Value, away, true);
            }
            if (down)
            {
                Health = 0f;
                guard.FallDelay = 0f;
                guard.KnockOut(); // 기존 쓰러짐(HitFall)
                if (!TutorialStage.Active) KillLedger.KnockOut(); // 전투 베기 = 무력화(숨통은 끊지 않음). 죽임은 마무리 찌르기(E)만. 2026-12-27 10차: 연습 중에는 세지 않는다
                Intimidate(transform.position, false);
                if (GameManager.Instance != null && !TutorialStage.Active) GameManager.Instance.RegisterCombatKnockout();
                Disengage();
                return true;
            }
            if (wasBroken) return false; // 8차: 무너진 직후(BrokenGrace) 벤 것은 피해 표시만 — 비틀거림 시간을 줄이지 않는다
            // 2026-12-25 Fable 2차 1번 「맞은 경비 0.4초 비틀 + 한 걸음 밀려남」: 예고 중이어도 끊고 비틀거리며 한 걸음 밀려난다
            breakHits++;
            if (ArmoredSwing) { if (breakNow) pendingBreak = true; return false; } // 반격 휘두르는 중: 끊기지 않는다(무너짐은 휘두른 뒤)
            stepBack += away * S.guardHitPush;
            if (!breakNow && !Broken && ++hitsSinceSwing >= S.guardCounterAfterHits && CountWindingUp() == 0 && Time.time >= engagedAt + S.guardCounterDrawTime) // 반격은 무기 뽑는 틈보다 짧게(5차: 2.5초로 같이 묶으니 「전투 선공」 반격 없음)
            {
                phase = Phase.Windup; signalShown = false; timer = S.guardWindup; poiseDamage = 0f;
                armoredSwing = true; CounterSwings++;
                anim.Fire(CombatAnim.GuardAttack);
                return false;
            }
            if (breakNow) { landedHits = 0; Breaks++; brokenUntil = Time.time + S.parryStagger; Stagger(S.parryStagger); return false; }
            Stagger(S.hitStagger);
            return false;
        }

        // ---------------- 2026-12-16 위압감(사용자 "암살자로서의 위압감이 전혀 없는 것도 생각해보자") ----------------
        // 동료가 눈앞에서 쓰러지면 근처(9m) 전투 중 경비는 움찔 몸을 뒤로 빼고(젖힘 12°) 공격을 1.4초 머뭇거리며, 겁먹은 말을 한다(8초에 한 번).
        static float lastFearLine = -99f;
        static int fearIdx;
        static readonly string[] FearLines =
        {
            "저… 저거 사람 맞아? 탈 쓴 놈이 하나를…",
            "물러서! 혼자 붙지 마!",
            "유령이다… 무전 넣어, 지원 불러!",
            "칼 봤어? 소리도 없이 그었어…",
            "저 탈… 웃고 있잖아.",
        };
        public static void Intimidate(Vector3 at, bool killed)
        {
            var p = PlayerCombat.Instance;
            GuardCombat speaker = null;
            foreach (var g in All)
            {
                if (g == null || g.guard.IsKnockedOut || !g.Engaged) continue;
                if ((g.transform.position - at).sqrMagnitude > 81f) continue;
                g.nextAttack = Mathf.Max(g.nextAttack, Time.time + (killed ? 1.8f : 1.4f));
                if (g.pose != null && p != null) g.pose.HitKick(g.transform.position - p.transform.position, killed ? 14f : 10f);
                if (speaker == null) speaker = g;
            }
            if (speaker == null || Time.time - lastFearLine < 8f) return;
            lastFearLine = Time.time;
            string who = string.IsNullOrEmpty(speaker.guard.callSign) ? speaker.guard.name : speaker.guard.callSign;
            GuardDirector.Say($"<color=#9FB4C8>{who}</color>  {FearLines[fearIdx++ % FearLines.Length]}", 2.6f);
        }

        /// <summary>비틀거림: 잠시 공격하지 못한다(버티는 힘이 꺾였을 때, 반격 성공 시 길게). 예고 중이어도 끊긴다.</summary>
        public void Stagger(float seconds)
        {
            if (guard.IsKnockedOut) return;
            phase = Phase.Stagger;
            timer = seconds;
            armoredSwing = false; heavy = false;
            anim.Fire(CombatAnim.GuardHit);
            StretchStagger(seconds);
        }

        // 2026-12-29 사용자 "4가지도 같이 고치라고해" 4번 「중무장 경비가 가만히 서 있음」(실행판 기록 raw/7_1~7_3, 85.0~87.6초):
        // 쳐낸 뒤 무너짐(parryStagger 2.0초)인데 비틀거림 클립(HitReact)은 약 1.1초에 끝나, 남은 약 0.9초를 평소 서기 자세로 봉을 내린 채 서 있었다.
        // → 무너짐이 클립보다 길면 그동안 이 경비 애니메이터를 느리게(클립 길이 / 무너짐 초, 최소 StaggerSlowMin) 돌려 비틀거림이 끝까지 이어지게 한다.
        //   끝나면(무너짐 끝 · 교전 끝 · 쓰러짐) 1로 되돌린다. 다른 코드(암살 연출 PlayerTools · 쓰러짐 Crumple)가 속도를 바꿔 놓았으면 손대지 않는다
        public const float StaggerClipLen = 1.1f, StaggerSlowMin = 0.5f;
        Animator stretchAnim; float stretchSpeed = -1f;
        void StretchStagger(float seconds)
        {
            if (stretchAnim == null) stretchAnim = drv != null ? drv.Animator : GetComponentInChildren<Animator>();
            if (stretchAnim == null) return;
            if (stretchSpeed > 0f && Mathf.Approximately(stretchAnim.speed, stretchSpeed)) stretchAnim.speed = 1f; // 앞 무너짐을 늘이던 중
            stretchSpeed = -1f;
            float sp = seconds > StaggerClipLen * 1.15f ? Mathf.Max(StaggerSlowMin, StaggerClipLen / seconds) : 1f;
            if (sp < 0.999f && Mathf.Approximately(stretchAnim.speed, 1f)) { stretchAnim.speed = sp; stretchSpeed = sp; }
        }
        void UpdateStretch()
        {
            if (stretchAnim == null || stretchSpeed <= 0f) return;
            if (!Mathf.Approximately(stretchAnim.speed, stretchSpeed)) { stretchSpeed = -1f; return; } // 다른 코드가 바꿨다
            bool keep = Engaged && phase == Phase.Stagger && timer > 0f && guard != null && !guard.IsKnockedOut;
            if (!keep) { stretchAnim.speed = 1f; stretchSpeed = -1f; }
        }

        void Disengage()
        {
            Engaged = false;
            phase = Phase.Ready;
            if (agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
        }
    }

    /// <summary>
    /// 2026-12-22 「맞붙는 순간 흰 섬광이 주인공 머리를 통째로 덮는다」(전투 사진 찌르기 f00562~f00610):
    /// 경비 손전등(400cd)이 50cm 앞 주인공 얼굴(흰 탈) · 흰 옷깃을 비춰 하얗게 날아간 것이었다.
    /// 손전등의 가까운 거리 줄임(GuardGear.LimitNearBeam)은 「빛줄기가 주인공 가슴(발밑 + 1.1m) 쪽 35° 안」일 때만 걸려,
    /// 팔을 휘두르다 빛줄기가 머리 · 어깨로 올라가면(가슴 방향에서 40~50° 벗어남) 줄임 없이 그대로 비췄다.
    /// → 손전등 처리(실행 순서 960) 뒤에, 주인공 몸(무릎~머리 선분)에서 손전등에 가장 가까운 점까지 거리로 한 번 더 줄인다.
    ///   빛줄기가 수평으로 주인공 쪽 70° 안을 볼 때만. 밝기 식은 GuardGear와 같다(NearDist에서의 밝기로 맞춤) — 더 밝아지는 일은 없다.
    /// </summary>
    [DefaultExecutionOrder(970)]
    public class GuardBeamNearLimit : MonoBehaviour
    {
        Light beam; float nextLook;
        static PlayerController pl;

        void LateUpdate()
        {
            if (beam == null)
            {
                if (Time.time < nextLook) return;
                nextLook = Time.time + 1f;
                foreach (var l in GetComponentsInChildren<Light>(true)) if (l.name == "GuardGear_Beam") { beam = l; break; }
                if (beam == null) return;
            }
            if (!beam.enabled || !beam.gameObject.activeInHierarchy) return;
            if (pl == null) pl = FindAnyObjectByType<PlayerController>();
            if (pl == null) return;
            Vector3 o = beam.transform.position, feet = pl.transform.position;
            float y = Mathf.Clamp(o.y, feet.y + 0.4f, feet.y + 1.7f); // 몸 선분에서 가장 가까운 높이
            Vector3 to = new Vector3(feet.x, y, feet.z) - o;
            float d = Mathf.Max(0.15f, to.magnitude - 0.15f), nd = GuardGear.NearDist; // 몸 겉면까지(반지름 0.15m)
            if (d >= nd) return;
            Vector3 fh = beam.transform.forward, th = to; fh.y = 0f; th.y = 0f;
            if (fh.sqrMagnitude > 1e-4f && th.sqrMagnitude > 1e-4f && Vector3.Angle(fh, th) > 70f) return;
            float k = Mathf.Max(GuardGear.NearFloor, d * d / (nd * nd));
            beam.intensity = Mathf.Min(beam.intensity, GuardGear.LightCandela * k);
        }
    }
}

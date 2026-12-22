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
        public bool Finishable => Engaged && !guard.IsKnockedOut && (phase == Phase.Stagger || Health01 <= S.finisherHealth01);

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
        void OnDisable() { All.Remove(this); }

        /// <summary>전투 시작(GuardAI가 붙잡을 거리에서 부른다). 플레이어 전투 컴포넌트가 없으면 false(예전처럼 즉시 실패).</summary>
        public bool Engage()
        {
            var p = PlayerCombat.Instance;
            if (p == null || guard.IsKnockedOut) return false;
            if (Engaged) return true;
            Engaged = true;
            phase = Phase.Ready;
            poiseDamage = 0f;
            nextAttack = Time.time + S.guardFirstAttackDelay;
            JoinNearby(S.joinRadius, true);
            return true;
        }

        /// <summary>주변 경비를 경보로 합류시킨다(보이는 경비만, 또는 소리라 벽 너머도)</summary>
        void JoinNearby(float radius, bool needSight)
        {
            var p = PlayerCombat.Instance;
            if (p == null) return;
            foreach (var g in GuardAI.All)
                if (g != guard && !g.IsKnockedOut && (g.transform.position - transform.position).sqrMagnitude < radius * radius &&
                    (!needSight || CombatAnim.Clear(transform, g.transform)))
                    g.JoinCombat(p.transform.position);
        }

        void Update()
        {
            if (!Engaged) return;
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
            if (phase != Phase.Stagger && dist > 0.05f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to / dist), 1f - Mathf.Exp(-S.guardTurnRate * Time.deltaTime));

            timer -= Time.deltaTime;
            switch (phase)
            {
                case Phase.Ready:
                    // 권총을 손에 든 동안은 봉으로 치지 않는다: 총을 넣은 뒤(약 0.25초) 친다(사용자 지시 2026-12-18 "권총은 휘두르지 말고")
                    if (pistol == null) pistol = GetComponent<GuardPistol>(); // 권총은 GuardGear.Boot(씬 로드 뒤)에서 늦게 붙는다 → Awake가 아니라 여기서 찾는다(검토 7차)
                    if (dist <= S.guardAttackRange && (pistol == null || !pistol.IsDrawn) && Time.time >= nextAttack && Time.time >= nextAnyAttack && CountWindingUp() < (Crowd() ? S.crowdSimultaneousAttackers : S.maxSimultaneousAttackers))
                    {
                        phase = Phase.Windup;
                        timer = S.guardWindup;
                        poiseDamage = 0f;
                        anim.Fire(CombatAnim.GuardAttack);
                    }
                    break;
                case Phase.Windup:
                    if (timer <= 0f) { Strike(p, to, dist); phase = Phase.Recover; timer = S.guardRecover; nextAnyAttack = Time.time + (Crowd() ? S.crowdHandoffDelay : S.attackerHandoffDelay); }
                    break;
                default: // 회복·비틀거림
                    if (timer > 0f) break;
                    nextAttack = Time.time + (phase == Phase.Stagger ? S.guardAttackIntervalAfterStagger : S.guardAttackInterval);
                    phase = Phase.Ready;
                    break;
            }
        }

        public static int BatonHits;

        void Strike(PlayerCombat p, Vector3 to, float dist)
        {
            if (dist > S.guardAttackRange * S.guardHitReachScale || Vector3.Angle(transform.forward, to) > S.guardHitAngle) return; // 피했다
            if (Mathf.Abs(p.transform.position.y - transform.position.y) > S.heightTolerance || !CombatAnim.Clear(transform, p.transform)) return; // 높이 차·벽 너머
            float before = p.Health; p.TakeHit(this, S.guardDamage); if (p.Health < before) BatonHits++; // 시험 기록용: 실제로 체력이 깎인 봉만 센다
        }

        /// <summary>전투 중인 경비가 crowdFrom명 이상인가(2026-12-15): 1~2명은 한 명씩 넉넉한 간격으로, 3명부터는 둘이 함께 짧은 간격으로 친다</summary>
        static bool Crowd()
        {
            int n = 0;
            foreach (var g in All) if (g.Engaged && !g.guard.IsKnockedOut) n++;
            return n >= Mathf.Max(2, S.crowdFrom);
        }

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
            BloodFx.Hit(hitPoint ?? transform.position + Vector3.up * 1.3f + away * 0.15f, away + Vector3.up * 0.45f);
            Health -= damage;
            bool down = Health <= 0f;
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
                KillLedger.KnockOut(); // 전투 베기 = 무력화(숨통은 끊지 않음). 죽임은 마무리 찌르기(E)만
                Intimidate(transform.position, false);
                if (GameManager.Instance != null) GameManager.Instance.RegisterCombatKnockout();
                Disengage();
                return true;
            }
            // 한 발 물러선다(무거운 타는 더 크게). 예고 중에는 버틴다(공격이 끊기지 않으므로 자리도 지킨다)
            if (phase != Phase.Windup) stepBack += away * (kickDegrees >= S.guardKickHeavy - 0.01f ? S.guardHitStepHeavy : S.guardHitStep);
            poiseDamage += damage;
            if (phase != Phase.Windup && poiseDamage >= S.guardPoise) { poiseDamage = 0f; Stagger(S.guardStagger); }
            else if (phase != Phase.Windup) // 움찔하며 물러난다(밀려날 때 걷는 동작으로 미끄러지지 않게). 예고 중엔 버틴다
            {
                anim.Fire(CombatAnim.GuardHit);
                nextAttack = Mathf.Max(nextAttack, Time.time + S.guardFlinch);
            }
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
            anim.Fire(CombatAnim.GuardHit);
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

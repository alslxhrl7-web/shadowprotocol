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
        public GuardAI Guard => guard;

        static CombatSettings S => CombatSettings.Current;

        GuardAI guard;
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
        }

        /// <summary>플레이어가 내딛으며 밀어낸다. 한 번에 옮기면 튀므로 쌓아 두고 Update에서 짧게 나눠 민다</summary>
        public void Shove(Vector3 delta) => knock += delta;

        void ApplyKnock(float dt)
        {
            if (knock.sqrMagnitude < 1e-6f || !agent.enabled || !agent.isOnNavMesh) { knock = Vector3.zero; return; }
            Vector3 step = knock * (1f - Mathf.Exp(-S.shoveRate * dt));
            knock -= step;
            Vector3 from = transform.position;
            agent.nextPosition = from + step; // NavMesh 안에서만(벽을 뚫지 않게)
            transform.position = agent.nextPosition;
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
            anim = new CombatAnim(drv != null ? drv.Animator : GetComponentInChildren<Animator>());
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
                    if (dist <= S.guardAttackRange && Time.time >= nextAttack && Time.time >= nextAnyAttack && CountWindingUp() < S.maxSimultaneousAttackers)
                    {
                        phase = Phase.Windup;
                        timer = S.guardWindup;
                        poiseDamage = 0f;
                        anim.Fire(CombatAnim.GuardAttack);
                    }
                    break;
                case Phase.Windup:
                    if (timer <= 0f) { Strike(p, to, dist); phase = Phase.Recover; timer = S.guardRecover; nextAnyAttack = Time.time + S.attackerHandoffDelay; }
                    break;
                default: // 회복·비틀거림
                    if (timer > 0f) break;
                    nextAttack = Time.time + (phase == Phase.Stagger ? S.guardAttackIntervalAfterStagger : S.guardAttackInterval);
                    phase = Phase.Ready;
                    break;
            }
        }

        void Strike(PlayerCombat p, Vector3 to, float dist)
        {
            if (dist > S.guardAttackRange * S.guardHitReachScale || Vector3.Angle(transform.forward, to) > S.guardHitAngle) return; // 피했다
            if (Mathf.Abs(p.transform.position.y - transform.position.y) > S.heightTolerance || !CombatAnim.Clear(transform, p.transform)) return; // 높이 차·벽 너머
            p.TakeHit(this, S.guardDamage);
        }

        static int CountWindingUp()
        {
            int n = 0;
            foreach (var g in All) if (g.WindingUp) n++;
            return n;
        }

        /// <summary>플레이어에게 맞음. 쓰러뜨렸으면 true.</summary>
        public bool TakeHit(float damage)
        {
            if (guard.IsKnockedOut) return false;
            var p = PlayerCombat.Instance;
            if (!Engaged && p != null) { guard.JoinCombat(p.transform.position); Engage(); }
            JoinNearby(S.hitNoiseJoinRadius, false); // 칼 소리
            Health -= damage;
            if (Health <= 0f)
            {
                Health = 0f;
                guard.FallDelay = 0f;
                guard.KnockOut(); // 기존 쓰러짐(HitFall)
                if (GameManager.Instance != null) GameManager.Instance.RegisterCombatKnockout();
                Disengage();
                return true;
            }
            poiseDamage += damage;
            if (phase != Phase.Windup && poiseDamage >= S.guardPoise) { poiseDamage = 0f; Stagger(S.guardStagger); }
            else if (phase != Phase.Windup) // 움찔하며 물러난다(밀려날 때 걷는 동작으로 미끄러지지 않게). 예고 중엔 버틴다
            {
                anim.Fire(CombatAnim.GuardHit);
                nextAttack = Mathf.Max(nextAttack, Time.time + S.guardFlinch);
            }
            return false;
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
}

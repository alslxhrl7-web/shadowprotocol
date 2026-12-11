using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 플레이어 근접전(2026-12-07). 전투 중인 경비(GuardCombat.Engaged)가 있으면 전투 상태,
    /// 없어진 뒤 combatExitDelay가 지나면 잠입으로 돌아간다. 체력 0이면 임무 실패.
    /// 전투 중 조작: 좌클릭 공격(3연타 뒤 회복 시간), Space 구르기(이동 입력 방향, 없으면 뒤로), 우클릭 막기(누른 직후 맞으면 반격).
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerCombat : MonoBehaviour
    {
        public static PlayerCombat Instance { get; private set; }

        public float Health { get; private set; }
        public float Health01 => Health / Mathf.Max(1f, S.playerHealth);
        public bool InCombat { get; private set; }
        public bool Blocking { get; private set; }
        public bool Attacking => attackTimer > 0f;
        public bool Dodging => dodgeTimer > 0f;
        public bool Invulnerable => dodgeTimer > S.dodgeDuration - S.dodgeInvulnerable;
        public int ComboIndex { get; private set; }
        /// <summary>반격 성공 횟수 / 실제로 맞은 횟수(막은 것 포함)</summary>
        public int Parries { get; private set; }
        public int HitsTaken { get; private set; }

        // 봇·시험용 가상 입력(UseVirtualInput일 때 한 번 쓰고 지운다. 막기는 유지)
        [System.NonSerialized] public bool VirtualAttack, VirtualDodge, VirtualBlock;

        static CombatSettings S => CombatSettings.Current;

        PlayerController player;
        PlayerTools tools;
        ParkourController parkour;
        CharacterController cc;
        CharacterAnimDriver drv;
        CombatAnim anim;
        StabProps props;
        Camera cam;
        float attackTimer, attackLockUntil, comboTimer, dodgeTimer, dodgeCooldown, lastHurt = -99f, lastEngaged = -99f;
        float blockStart, parryLockUntil;
        bool hitDone, queued, ownsMotion, parryEligible;
        Vector3 dodgeDir;
        GuardCombat attackTarget;

        void Awake()
        {
            Instance = this;
            player = GetComponent<PlayerController>();
            tools = GetComponent<PlayerTools>();
            parkour = GetComponent<ParkourController>();
            cc = GetComponent<CharacterController>();
            Health = S.playerHealth;
        }

        void Start()
        {
            drv = GetComponentInChildren<CharacterAnimDriver>();
            anim = new CombatAnim(drv != null ? drv.Animator : GetComponentInChildren<Animator>());
            props = GetComponentInChildren<StabProps>();
            cam = Camera.main;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Update()
        {
            if (!GameManager.GameplayActive || Health <= 0f) return;
            float dt = Time.deltaTime;
            foreach (var g in GuardCombat.All) if (g.Engaged) { lastEngaged = Time.time; break; }
            bool fighting = Time.time - lastEngaged < (InCombat ? S.combatExitDelay : 0.01f);
            if (fighting != InCombat) SetCombat(fighting);

            if (!InCombat)
            {
                if (Time.time - lastHurt > S.regenDelay) Health = Mathf.Min(S.playerHealth, Health + S.regenPerSecond * dt);
                return;
            }
            if ((tools != null && tools.InTakedown) || (parkour != null && parkour.Busy)) return; // 남이 몸을 움직이는 중

            bool virt = player.UseVirtualInput, can = player.InputEnabled;
            bool atk = can && (virt ? VirtualAttack : Input.GetMouseButtonDown(0));
            bool dodge = can && (virt ? VirtualDodge : Input.GetKeyDown(KeyCode.Space));
            bool block = can && (virt ? VirtualBlock : Input.GetMouseButton(1));
            VirtualAttack = VirtualDodge = false;

            comboTimer -= dt;
            dodgeCooldown -= dt;
            SetBlocking(block && !Attacking && !Dodging);
            if (dodge && !Dodging && dodgeCooldown <= 0f) StartDodge();
            else if (atk && !Dodging && !Blocking) PressAttack();
            UpdateAttack(dt);
            UpdateDodge(dt);
        }

        void SetCombat(bool on)
        {
            InCombat = on;
            if (on && tools != null && tools.Dragging != null) tools.ToggleDrag();
            if (props != null) props.Show(on);
            if (!on) { SetBlocking(false); attackTimer = dodgeTimer = 0f; ReleaseMotion(); player.FaceDirection = null; }
            var gm = GameManager.Instance;
            if (gm != null) gm.ShowBanner(on ? "발각! 전투 돌입  좌클릭 공격 · Space 구르기 · 우클릭 막기" : "전투 이탈: 다시 몸을 숨겨라", 2.5f);
        }

        // ---------------- 공격 ----------------

        int LastIndex => S.comboDamage.Length - 1;

        void PressAttack()
        {
            if (Attacking) { if (ComboIndex < LastIndex) queued = true; return; }
            if (Time.time < attackLockUntil) return; // 3타 뒤 회복
            StartAttack(comboTimer > 0f && ComboIndex < LastIndex ? ComboIndex + 1 : 0);
        }

        void StartAttack(int index)
        {
            ComboIndex = index;
            attackTimer = S.comboDuration[index];
            hitDone = queued = false;
            LockMotion();
            VarcoSound.PlayAt("blade_swing", transform.position + Vector3.up * 1.2f, 0.55f, 1f, 9f, 0.1f);
            var t = attackTarget = Target(S.lockOnRange);
            if (t != null) Face(t.transform.position - transform.position);
            anim.SetFloat(CombatAnim.AttackSpeed, S.comboImpactFrame[index] / 30f / Mathf.Max(0.05f, S.comboHitTime[index])); // 칼이 닿는 프레임을 판정 시각에 맞춘다
            anim.SetInt(CombatAnim.AttackIndex, index);
            anim.Fire(CombatAnim.Attack);
        }

        void UpdateAttack(float dt)
        {
            if (attackTimer <= 0f) return;
            attackTimer -= dt;
            int i = ComboIndex;
            float t = S.comboDuration[i] - attackTimer, hitTime = S.comboHitTime[i];
            if (t < hitTime) { Move(transform.forward * (S.comboLunge[i] / hitTime * dt)); KeepApart(S.attackContactDistance); }
            if (!hitDone && (t >= hitTime || attackTimer <= 0f)) { hitDone = true; DealHit(); KeepApart(S.attackStopDistance); } // 프레임 시간과 상관없이 한 번은 친다. 맞는 순간 밀려난다
            if (attackTimer > 0f) return;
            ReleaseMotion();
            comboTimer = S.comboWindow;
            if (ComboIndex >= LastIndex) attackLockUntil = Time.time + S.comboEndRecover; // 연타 끝
            else if (queued) StartAttack(ComboIndex + 1);
        }

        /// <summary>내딛기는 클립만큼 늘 다 간다(덜 가면 발이 미끄러진다). 대신 상대가 min보다 가까우면 그만큼 밀어낸다.</summary>
        void KeepApart(float min)
        {
            if (attackTarget == null || attackTarget.Guard.IsKnockedOut) return;
            Vector3 d = attackTarget.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude < min) attackTarget.Shove(d.normalized * (min - d.magnitude));
        }

        void CancelAttack()
        {
            if (attackTimer <= 0f) return;
            attackTimer = 0f;
            queued = false;
            comboTimer = 0f;
            ReleaseMotion();
        }

        void DealHit()
        {
            GuardCombat best = null;
            float bestD = float.MaxValue;
            foreach (var g in GuardCombat.All)
            {
                if (g.Guard.IsKnockedOut) continue;
                Vector3 d = g.transform.position - transform.position;
                if (Mathf.Abs(d.y) > S.heightTolerance) continue;
                d.y = 0f;
                float m = d.magnitude;
                if (m > S.attackRange || m >= bestD || Vector3.Angle(transform.forward, d) > S.attackArc * 0.5f) continue;
                if (!CombatAnim.Clear(transform, g.transform)) continue; // 벽 너머
                best = g; bestD = m;
            }
            if (best == null) return;
            bool down = best.TakeHit(S.comboDamage[ComboIndex]);
            var am = AudioManager.Instance;
            if (!VarcoSound.PlayAt("hit_impact", best.transform.position + Vector3.up, down ? 1f : 0.75f, 1.5f, 14f, 0.08f) && am != null) am.PlayAt(am.knockout, best.transform.position + Vector3.up, down ? 1f : 0.6f, 1.5f, 14f, down ? 1f : 1.25f);
            if (down) VarcoSound.PlayAtDelayed("body_fall", best.transform.position, 0.55f, 0.8f, 1f, 12f);
            ActionDirector.Instance.Impact(down ? S.shakeKill : S.shakeHit);
        }

        // ---------------- 회피 ----------------

        void StartDodge()
        {
            CancelAttack();
            Vector3 dir = MoveInput();
            dodgeDir = dir.sqrMagnitude > 0.01f ? dir.normalized : -transform.forward; // 입력 방향, 없으면 뒤로
            Face(dodgeDir);
            dodgeTimer = S.dodgeDuration;
            LockMotion();
            VarcoSound.PlayAt("roll_cloth", transform.position + Vector3.up * 0.4f, 0.6f, 1f, 8f, 0.08f);
            anim.Fire(CombatAnim.Dodge);
        }

        /// <summary>카메라 기준 이동 입력(월드 XZ). 가상 입력은 PlayerController와 같은 규칙.</summary>
        Vector3 MoveInput()
        {
            Vector2 i = player.UseVirtualInput ? player.VirtualMove : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (player.UseVirtualInput && player.VirtualMoveIsWorld) return new Vector3(i.x, 0f, i.y);
            if (cam == null) cam = Camera.main;
            if (cam == null) return new Vector3(i.x, 0f, i.y);
            Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized, r = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            return f * i.y + r * i.x;
        }

        void UpdateDodge(float dt)
        {
            if (dodgeTimer <= 0f) return;
            dodgeTimer -= dt;
            Move(dodgeDir * (S.dodgeDistance / S.dodgeDuration * dt) + Vector3.down * (S.dodgeGroundStick * dt));
            if (dodgeTimer > 0f) return;
            ReleaseMotion();
            dodgeCooldown = S.dodgeCooldown;
        }

        // ---------------- 막기·피격 ----------------

        void SetBlocking(bool on)
        {
            if (on && !Blocking)
            {
                // 반격은 직전 막기가 빗나갔으면 parryWhiffPenalty 동안 안 된다(우클릭 연타 방지)
                blockStart = Time.time;
                parryEligible = Time.time >= parryLockUntil;
                parryLockUntil = Time.time + S.parryWindow + S.parryWhiffPenalty;
            }
            if (on != Blocking)
            {
                Blocking = on;
                player.SpeedMultiplier = on ? S.blockMoveScale : 1f;
                player.BlockRun = on;
                if (drv != null) drv.HoldUpperLayer = on;
                anim.SetBool(CombatAnim.Block, on);
            }
            if (!on) { if (InCombat) player.FaceDirection = null; return; }
            var t = Target(S.lockOnRange);
            player.FaceDirection = t != null ? t.transform.position - transform.position : (Vector3?)null;
        }

        /// <summary>경비의 타격. 구르기 무적이면 무시, 앞을 막고 있으면 줄이고, 막은 직후면 반격(경비가 크게 비틀거림).</summary>
        public void TakeHit(GuardCombat from, float damage)
        {
            if (Health <= 0f || Invulnerable) return;
            Vector3 d = from.transform.position - transform.position;
            d.y = 0f;
            HitsTaken++;
            if (Blocking && Vector3.Angle(transform.forward, d) < S.blockAngle)
            {
                VarcoSound.PlayAt("block_clang", transform.position + Vector3.up * 1.2f, 0.9f, 1.5f, 16f, 0.06f);
                if (parryEligible && Time.time - blockStart <= S.parryWindow)
                {
                    from.Stagger(S.parryStagger);
                    Parries++;
                    parryLockUntil = 0f; // 성공하면 벌칙 없음
                    ActionDirector.Instance.Impact(S.shakeParry);
                    if (GameManager.Instance != null) GameManager.Instance.ShowBanner("반격!", 1f);
                    return;
                }
                damage *= S.blockDamageScale;
            }
            else { CancelAttack(); anim.Fire(CombatAnim.Hit); attackLockUntil = Mathf.Max(attackLockUntil, Time.time + S.hitStun); } // 맞으면 공격이 끊기고 잠깐 경직
            Health = Mathf.Max(0f, Health - damage);
            lastHurt = Time.time;
            ActionDirector.Instance.Impact(S.shakeHurt);
            var gm = GameManager.Instance;
            if (gm == null) return;
            gm.RegisterCombatDamage(damage);
            if (Health <= 0f) gm.PlayerDefeated(from.Guard);
        }

        // ---------------- 도움 ----------------

        /// <summary>자동 조준 대상: 전투 중인 경비 우선, 그다음 가까운 경비(벽 너머 제외)</summary>
        GuardCombat Target(float range)
        {
            GuardCombat best = null;
            float bd = float.MaxValue;
            foreach (var g in GuardCombat.All)
            {
                if (g.Guard.IsKnockedOut) continue;
                float d = (g.transform.position - transform.position).sqrMagnitude;
                if (d > range * range || !CombatAnim.Clear(transform, g.transform)) continue;
                if (!g.Engaged) d += range * range; // 전투 중인 경비가 먼저
                if (d < bd) { bd = d; best = g; }
            }
            return best;
        }

        void LockMotion() { if (!player.MotionLocked) { player.MotionLocked = true; ownsMotion = true; } }
        void ReleaseMotion()
        {
            if (!ownsMotion) return; // 파쿠르·암살이 잡은 잠금은 건드리지 않는다
            ownsMotion = false;
            player.MotionLocked = false;
            player.ResetMotion();
        }

        void Face(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        void Move(Vector3 step)
        {
            if (cc != null && cc.enabled) cc.Move(step); else transform.position += step;
        }
    }
}

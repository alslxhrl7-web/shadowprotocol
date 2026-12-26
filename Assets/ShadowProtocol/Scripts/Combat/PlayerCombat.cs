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
        const int StainsPerGuard = 2; // 2026-12-25 Fable 3차 7번
        static readonly System.Collections.Generic.Dictionary<GuardCombat, int> stainCount = new System.Collections.Generic.Dictionary<GuardCombat, int>();

        public float Health { get; private set; }
        public float Health01 => Health / Mathf.Max(1f, S.playerHealth);
        public bool InCombat { get; private set; }
        public bool Blocking { get; private set; }
        public bool Attacking => attackTimer > 0f;
        public bool Dodging => dodgeTimer > 0f;
        public bool Invulnerable => dodgeTimer > S.dodgeDuration - S.dodgeInvulnerable;
        /// <summary>방금 맞아서(막은 것 포함) 잠깐 다시 맞지 않는 중인가(2026-12-15, CombatSettings.hurtInvulnerable)</summary>
        public bool HurtSafe => Time.time < hurtSafeUntil;
        float hurtSafeUntil;
        public int ComboIndex { get; private set; }
        /// <summary>반격 성공 횟수 / 실제로 맞은 횟수(막은 것 포함)</summary>
        public int Parries { get; private set; }
        public int HitsTaken { get; private set; }

        // 봇·시험용 가상 입력(UseVirtualInput일 때 한 번 쓰고 지운다. 막기는 유지)
        [System.NonSerialized] public bool VirtualAttack, VirtualDodge, VirtualBlock;

        // ---------------- 2026-12-14 타격감·마무리 찌르기 ----------------
        /// <summary>마무리 찌르기(칼 = 죽임) 키: 전투 중 경비가 비틀거리거나 체력이 낮을 때. 전투 중에는 E의 다른 쓰임(등 뒤 제압·장치)이 쉬므로 겹치지 않는다.</summary>
        public const KeyCode FinisherKey = KeyCode.E;
        /// <summary>지금 E로 찌를 수 있는 경비(없으면 null). HUD 안내("E 찌르기")를 띄울 때 쓴다.</summary>
        public GuardCombat FinisherTarget { get; private set; }
        /// <summary>주먹이 겨냥점으로 뻗은 정도(0~1): 타격 직전에 오르고 맞힌 뒤 punchRetract초에 걸쳐 내려간다(CharacterProceduralPose.ApplyPunch)</summary>
        public float StrikeWeight { get; private set; }
        /// <summary>주먹 겨냥점(월드): 맞히기 전에는 상대 턱·명치 표면을 따라가고, 맞힌 뒤에는 맞은 자리에 멈춘다</summary>
        public Vector3 StrikePoint { get; private set; }
        /// <summary>봇·시험용 가상 입력: 마무리 찌르기</summary>
        [System.NonSerialized] public bool VirtualFinisher;
        CharacterProceduralPose pose;
        bool strikeHead;
        // 2026-12-14 사진 검수 2차: 팔이 처진 채 맞은 것으로 처리된 타가 있었다 → 타격 시각에 겨냥점을 붙들고 팔을 다 뻗게 한 뒤(hitPending),
        // 다음 프레임에 자세 코드가 잰 손목 ↔ 겨냥점 거리(PunchGap)가 punchHitTolerance 안일 때만 맞힌다.
        bool hitPending;
        GuardCombat hitTarget;
        /// <summary>팔이 겨냥점에 닿지 않아 맞지 않은 것으로 처리한 타 수(시험 기록용)</summary>
        public int Whiffs { get; private set; }
        /// <summary>마지막 타의 손목 ↔ 겨냥점 거리(m, 확인하지 못했으면 −1). 시험 기록용</summary>
        public float LastPunchGap { get; private set; } = -1f;
        // 2026-12-25 Fable 2차 「베기 9번 · 변화 없음」 확인용(시험 기록): 누름 / 베기 시작 / 버려진 누름 / 닿을 경비 없음 / 맞음, 마지막 「대상 없음」 때 가장 가까운 경비 거리 · 각
        public int Presses, Started, Ignored, NoTarget, Landed;
        public string LastMissInfo = "";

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
            pose = GetComponentInChildren<CharacterProceduralPose>();
            cam = Camera.main;
            SlashFx.Attach(this, props); // 2026-12-25 Fable 2차 1번: 칼 궤적
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Update()
        {
            if (!GameManager.GameplayActive || Health <= 0f) { if (Health <= 0f) StrikeWeight = 0f; return; }
            float dt = Time.deltaTime;
            foreach (var g in GuardCombat.All) if (g.Engaged) { lastEngaged = Time.time; break; }
            // 2026-12-25 Fable 평가 「5초 달리기로 전투 이탈 + 체력 금방 참」: 전투 중에는 나를 쫓으며 방금(4초 안) 본 경비가 가까이(25m) 있으면 전투가 이어진다 — 시야를 끊어야 빠진다
            bool hunted = Hunted();
            if (InCombat && hunted) lastEngaged = Time.time;
            bool fighting = Time.time - lastEngaged < (InCombat ? S.combatExitDelay : 0.01f);
            if (fighting != InCombat) SetCombat(fighting);

            if (!InCombat)
            {
                FinisherTarget = null;
                StrikeWeight = 0f;
                if (Time.time - lastHurt > S.regenDelay && !hunted && !AnyAlert()) Health = Mathf.Min(S.playerHealth, Health + S.regenPerSecond * dt); // 경보 중(누가 쫓는 동안)에는 안 찬다
                return;
            }
            if ((tools != null && tools.InTakedown) || (parkour != null && parkour.Busy)) { StrikeWeight = 0f; FinisherTarget = null; return; } // 남이 몸을 움직이는 중
            if (props != null && !props.Shown) props.Show(true); // 마무리 찌르기 연출이 끝나며 칼을 넣었으면 다시 든다

            bool virt = player.UseVirtualInput, can = player.InputEnabled;
            bool atk = can && (virt ? VirtualAttack : Input.GetMouseButtonDown(0));
            bool dodge = can && (virt ? VirtualDodge : Input.GetKeyDown(KeyCode.Space));
            bool block = can && (virt ? VirtualBlock : Input.GetMouseButton(1));
            bool fin = can && (virt ? VirtualFinisher : Input.GetKeyDown(FinisherKey));
            VirtualAttack = VirtualDodge = VirtualFinisher = false;
            // 마무리 찌르기: 주먹이 닿기 전(뻗는 중)에는 안 된다. 닿은 뒤 남은 동작은 끊고 바로 찌른다
            FinisherTarget = FindFinisher();
            if (fin && FinisherTarget != null && !Dodging && (!Attacking || hitDone) && StartFinisher(FinisherTarget)) return;

            comboTimer -= dt;
            dodgeCooldown -= dt;
            // 2026-12-25 Fable 2차 3번 쳐내기: 우클릭을 누르는 순간 경비 머리 위가 번쩍인 뒤 parryWindow초 안이면 쳐낸다(막기는 누르고 있는 동안)
            if (BlockBroken) block = false; // 막기가 깨진 동안
            if (!block) blockedHits = 0; // 손을 떼면 다시 센다
            bool blockDown = block && !blockHeld; blockHeld = block;
            if (blockDown && !Dodging) TryParry();
            SetBlocking(block && !Attacking && !Dodging);
            if (dodge && !Dodging && dodgeCooldown <= 0f) { bufferUntil = 0f; StartDodge(); }
            else if (atk && !Dodging && !Blocking) PressAttack();
            // 미뤄 둔 좌클릭: 공격할 수 있게 되는 순간 낸다(3타 뒤에는 1타부터 다시)
            if (bufferUntil > 0f && Time.time > bufferUntil) { bufferUntil = 0f; Ignored++; }
            if (bufferUntil > 0f && !Attacking && !Dodging && !Blocking && Time.time >= attackLockUntil) { bufferUntil = 0f; StartAttack(comboTimer > 0f && ComboIndex < LastIndex ? ComboIndex + 1 : 0); }
            UpdateAttack(dt);
            UpdateDodge(dt);
            UpdateStrike(dt);
        }

        /// <summary>찌를 수 있는 경비: 비틀거리거나 체력이 낮고, 앞쪽 finisherAngle 안·finisherRange 안·벽 너머가 아닌 가장 가까운 경비</summary>
        /// <summary>경보 상태로 나를 최근(combatHuntSeen초 안)에 본 경비가 combatHuntRadius 안에 있는가</summary>
        bool Hunted()
        {
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State != GuardState.Alert || g.TimeSinceSeen > S.combatHuntSeen) continue;
                if ((g.transform.position - transform.position).sqrMagnitude <= S.combatHuntRadius * S.combatHuntRadius) return true;
            }
            return false;
        }

        static bool AnyAlert()
        {
            foreach (var g in GuardAI.All) if (g != null && !g.IsKnockedOut && g.State == GuardState.Alert) return true;
            return false;
        }

        GuardCombat FindFinisher()
        {
            if (tools == null) return null;
            GuardCombat best = null;
            float bd = S.finisherRange;
            foreach (var g in GuardCombat.All)
            {
                if (!g.Finishable) continue;
                Vector3 d = g.transform.position - transform.position;
                if (Mathf.Abs(d.y) > S.heightTolerance) continue;
                d.y = 0f;
                float m = d.magnitude;
                if (m > bd || (m > 0.3f && Vector3.Angle(transform.forward, d) > S.finisherAngle)) continue;
                if (!CombatAnim.Clear(transform, g.transform)) continue;
                best = g; bd = m;
            }
            return best;
        }

        bool StartFinisher(GuardCombat g)
        {
            CancelAttack();
            SetBlocking(false);
            StrikeWeight = 0f;
            if (!tools.CombatFinisher(g)) return false; // 몸은 PlayerTools의 찌르기 연출이 맡는다(그동안 InTakedown)
            FinisherTarget = null;
            return true;
        }

        /// <summary>주먹 뻗기 가중치·겨냥점. 공격이 끊기거나 끝나도 뚝 떨어지지 않고 punchRetract초에 걸쳐 거둔다.</summary>
        void UpdateStrike(float dt)
        {
            if (hitPending) { StrikeWeight = 1f; return; } // 맞음 확인을 기다리는 프레임: 겨냥점을 붙든 채 다 뻗는다
            float w = Mathf.MoveTowards(StrikeWeight, 0f, dt / Mathf.Max(0.02f, S.punchRetract));
            if (Attacking && !hitDone && attackTarget != null && !attackTarget.Guard.IsKnockedOut)
            {
                int i = ComboIndex;
                float t = S.comboDuration[i] - attackTimer, hitTime = S.comboHitTime[i], a = hitTime * Mathf.Clamp01(S.punchReachStart);
                w = Mathf.Max(w, Mathf.Clamp01((t - a) / Mathf.Max(0.01f, hitTime - a)));
                StrikePoint = attackTarget.AimSurface(strikeHead, transform.position + Vector3.up * 1.4f);
            }
            StrikeWeight = w;
        }

        void SetCombat(bool on)
        {
            InCombat = on;
            if (on && tools != null && tools.Dragging != null) tools.ToggleDrag();
            // 2026-12-16 사용자 지시 "칼은 냅두고 왜 주먹으로 싸우는지 이해 안 되니까": 전투에 들어가면 칼을 역수로 뽑아 든다.
            // 베기는 팔·몸을 그어 무력화(쓰러져 못 일어남 = 장부상 무력화), 숨통을 끊는 것은 마무리 찌르기(E)뿐 = 죽임. 전투가 끝나면 칼집에 넣는다.
            if (props != null && !(tools != null && tools.InTakedown))
            {
                props.Show(on);
                if (on)
                {
                    VarcoSound.PlayAt("blade_swing", transform.position + Vector3.up * 1.1f, 0.5f, 1.35f, 8f, 0.05f); // 칼 뽑는 쇳소리
                    // 위압감: 칼을 뽑는 순간 0.45초 느려지고 살짝 울린다(조작은 그대로)
                    if (ActionDirector.Instance != null) { ActionDirector.Instance.SlowMo(0.35f, 0.45f); ActionDirector.Instance.Impact(0.25f); }
                }
            }
            if (!on) { SetBlocking(false); attackTimer = dodgeTimer = 0f; ReleaseMotion(); player.FaceDirection = null; }
            var gm = GameManager.Instance;
            if (gm != null) gm.ShowBanner(on ? "발각! 칼을 뽑는다  좌클릭 베기 · Space 구르기 · 우클릭 막기 · E 숨통 끊기" : "전투 이탈: 다시 몸을 숨겨라", 2.5f);
        }

        // ---------------- 공격 ----------------

        int LastIndex => S.comboDamage.Length - 1;

        float bufferUntil; bool blockHeld;
        public int Buffered;

        void PressAttack()
        {
            Presses++;
            if (Attacking && ComboIndex < LastIndex && !hitDone) { queued = true; return; } // 닿기 전: 이 타가 끝나면 다음 타
            if (Attacking || Time.time < attackLockUntil) { bufferUntil = Time.time + S.attackBuffer; Buffered++; return; } // 미뤄 둔다(예전: 버림)
            StartAttack(comboTimer > 0f && ComboIndex < LastIndex ? ComboIndex + 1 : 0);
        }

        void StartAttack(int index)
        {
            ComboIndex = index; Started++;
            attackTimer = S.comboDuration[index];
            hitDone = queued = hitPending = false;
            hitTarget = null;
            LockMotion();
            VarcoSound.PlayAt("blade_swing", transform.position + Vector3.up * 1.2f, index >= LastIndex ? 0.95f : 0.8f, index >= LastIndex ? 0.9f : 1.05f, 9f, 0.1f); // 칼날이 바람을 가르는 소리
            strikeHead = S.punchTarget == null || S.punchTarget.Length == 0 || S.punchTarget[Mathf.Clamp(index, 0, S.punchTarget.Length - 1)] == 0;
            // 2026-12-25 Fable 블라인드 평가 6번 「베기가 상대를 따라감」: 3m 안 가장 가까운 경비 쪽으로 돌아 1.5~2m 내딛는다(붙을 거리 attackStopDistance까지만)
            var t = attackTarget = Nearest(LungeSeek) ?? Target(S.lockOnRange);
            lungeDist = S.comboLunge[index];
            if (t != null)
            {
                Face(t.transform.position - transform.position);
                Vector3 td = t.transform.position - transform.position; td.y = 0f;
                if (td.magnitude <= LungeSeek) lungeDist = Mathf.Clamp(td.magnitude - S.attackStopDistance, lungeDist, LungeMax);
            }
            LastLunge = lungeDist;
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
            if (t < hitTime && !hitPending) { Move(transform.forward * (lungeDist / hitTime * dt)); KeepApart(S.punchContactDistance); }
            if (hitPending)
            {
                // 지난 프레임에 팔을 다 뻗게 했다 → 손목이 겨냥점에 왔으면 맞힌다
                hitPending = false; hitDone = true;
                if (PunchReached()) { DealHit(hitTarget); KeepApart(S.punchStopDistance); } // 맞는 순간 밀려난다
                else Whiffs++;
                hitTarget = null;
            }
            else if (!hitDone && (t >= hitTime || attackTimer <= 0f)) // 프레임 시간과 상관없이 한 번은 친다
            {
                hitTarget = FindHitTarget();
                if (hitTarget == null) { hitDone = true; NoTarget++; LastMissInfo = MissInfo(); } // 닿을 거리·각도에 아무도 없다
                else if (S.punchHitTolerance <= 0f || pose == null) { hitDone = true; DealHit(hitTarget); KeepApart(S.punchStopDistance); hitTarget = null; } // 확인 없이(예전 방식)
                else
                {
                    hitPending = true;
                    StrikePoint = hitTarget.AimSurface(strikeHead, transform.position + Vector3.up * 1.4f); // 손목이 멈출 자리를 붙든다
                    StrikeWeight = 1f;
                    attackTimer = Mathf.Max(attackTimer, 1e-4f); // 확인할 다음 프레임까지 공격을 끝내지 않는다
                }
            }
            if (attackTimer > 0f) return;
            ReleaseMotion();
            comboTimer = S.comboWindow;
            if (ComboIndex >= LastIndex) attackLockUntil = Time.time + S.comboEndRecover; // 연타 끝
            else if (queued || bufferUntil > 0f) { bufferUntil = 0f; StartAttack(ComboIndex + 1); }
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
            hitPending = false; hitTarget = null;
            ReleaseMotion();
        }

        /// <summary>팔을 뻗었나: 지난 프레임 마무리 자세에서 손목이 겨냥점의 punchHitTolerance 안에 왔는가.
        /// 자세 코드가 지난 프레임에 돌지 않았거나(화면 밖) 주먹 뻗기가 들지 않는 상태(웅크림 등)면 확인할 수 없으므로 맞은 것으로 친다.</summary>
        bool PunchReached()
        {
            LastPunchGap = -1f;
            if (hitTarget == null || hitTarget.Guard.IsKnockedOut) return false;
            if (pose == null || pose.PunchGapFrame < Time.frameCount - 1 || pose.PunchAimWeight < 0.5f) return true;
            LastPunchGap = pose.PunchGap;
            return pose.PunchGap <= S.punchHitTolerance;
        }

        /// <summary>이번 타가 닿을 경비: attackRange·attackArc 안, 벽 너머가 아닌 가장 가까운 경비</summary>
        GuardCombat FindHitTarget()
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
            return best;
        }

        string MissInfo()
        {
            GuardCombat n = null; float bd = 99f;
            foreach (var g in GuardCombat.All) { if (g.Guard.IsKnockedOut) continue; float m = Vector3.Distance(g.transform.position, transform.position); if (m < bd) { bd = m; n = g; } }
            if (n == null) return "경비 없음";
            Vector3 d = n.transform.position - transform.position; float dy = d.y; d.y = 0f;
            return $"가장 가까운 {n.name} {d.magnitude:0.00}m 각 {Vector3.Angle(transform.forward, d):0}° 높이차 {dy:0.00}";
        }

        void DealHit(GuardCombat best)
        {
            if (best == null) return;
            Landed++;
            // 2026-12-14 타격감: 실제로 닿은 자리에서 피·소리, 맞은 방향으로 젖혀짐, 시간 멈춤
            // 2026-12-16 칼: 칼날이 그은 자리(목·가슴 표면)에서 베인 피가 칼이 지나간 방향으로 길게 뿜어진다
            bool heavy = ComboIndex >= LastIndex;
            if (stainCount.Count > 32) stainCount.Clear();
            Vector3 wristPoint = best.AimSurface(strikeHead, transform.position + Vector3.up * 1.4f); // 손목이 멈추는 자리
            Vector3 hitPoint = Vector3.Lerp(wristPoint, best.AimCenter(strikeHead), 0.45f); // 칼날이 지난 살갗(피·소리)
            if (props != null && props.Shown && props.KnifeTip(out Vector3 tip, out _)) hitPoint = Vector3.Lerp(hitPoint, tip, 0.5f);
            Vector3 swing = (ComboIndex % 2 == 0 ? transform.right : -transform.right) + transform.forward * 0.3f; // 1·3타 오른→왼 반대로, 2타 왼→오른
            BloodFx.Hit(hitPoint, (swing.normalized * -1f + Vector3.up * 0.35f));
            if (heavy || best.Health01 <= 0.35f) BloodFx.Spray(hitPoint, (-swing.normalized + transform.forward * 0.6f + Vector3.up * 0.4f).normalized);
            // 2026-12-21 옷 얼룩: 베인 자리에 번진다(얼굴 · 목을 그었으면 머리 뼈, 아니면 가슴 뼈를 따라간다)
            {
                var ga = best.GetComponentInChildren<Animator>();
                Transform bone = ga != null && ga.isHuman ? ga.GetBoneTransform(strikeHead ? HumanBodyBones.Neck : HumanBodyBones.Chest) : null;
                // 2026-12-25 Fable 3차 7번 「경비 상체 전체가 빨간 덩어리로 덮임 → 크기 · 개수 줄이고 몸 덮임 없애기」: 0.22/0.3 → 0.12/0.16m, 한 경비에 StainsPerGuard개까지
                stainCount.TryGetValue(best, out int sc);
                if (bone != null && sc < StainsPerGuard) { BloodFx.Stain(bone, hitPoint, transform.forward, heavy ? 0.16f : 0.12f); stainCount[best] = sc + 1; }
            }
            bool down = best.TakeHit(S.comboDamage[ComboIndex], hitPoint, strikeHead, heavy ? S.guardKickHeavy : S.guardKickLight);
            StrikePoint = wristPoint;
            StrikeWeight = 1f;
            var fx = ActionDirector.Instance;
            fx.HitStop(down ? S.hitStopKnockout : heavy ? S.hitStopHeavy : S.hitStopLight, S.hitStopScale);
            if (down) fx.SlowMo(S.knockoutSlowScale, S.hitStopKnockout + S.knockoutSlowSeconds); // 마지막 타: 멈춘 뒤 느린 화면으로 쓰러지는 모습
            var am = AudioManager.Instance;
            VarcoSound.PlayAt("takedown", hitPoint, down ? 0.85f : 0.55f, 1.2f, 12f, 0.1f); // 칼날이 살을 가르는 소리
            if (!VarcoSound.PlayAt("hit_impact", hitPoint, down ? 0.9f : 0.6f, 1.5f, 14f, 0.08f) && am != null) am.PlayAt(am.knockout, best.transform.position + Vector3.up, down ? 1f : 0.6f, 1.5f, 14f, down ? 1f : 1.25f);
            if (down) VarcoSound.PlayAtDelayed("body_fall", best.transform.position, 0.55f, 0.8f, 1f, 12f);
            ActionDirector.Instance.Impact(down ? S.shakeKill : S.shakeHit);
            SlashFx.Sparks(hitPoint, (-swing.normalized + Vector3.up * 0.3f).normalized, heavy || down); // 2026-12-25 Fable 2차 1번: 맞는 순간 불꽃
            fx.PunchShot(hitPoint, heavy, down); // 가까운 강조 화면(처음 타 · 마지막 타 · 쓰러뜨리는 타만, 간격 제한은 카메라가 한다)
        }

        /// <summary>쳐내기: 앞쪽(blockAngle 안) · 닿는 거리(guardAttackRange × 1.4 안)에서 신호가 켜진 경비가 있으면 쳐낸다. 성공하면 true</summary>
        float earlyLockUntil, blockBrokenUntil; int blockedHits;
        public int EarlyParries, BlockBreaks; // 시험 기록용
        public string LastHitKind = "";
        public bool BlockBroken => Time.time < blockBrokenUntil;

        bool TryParry()
        {
            GuardCombat best = null; float bd = S.guardAttackRange * 1.4f; bool early = false;
            foreach (var g in GuardCombat.All)
            {
                if (g == null || !g.Engaged || g.Guard.IsKnockedOut) continue;
                Vector3 d = g.transform.position - transform.position; d.y = 0f;
                if (d.magnitude > bd) continue;
                if (!g.ParryOpen) { if (g.WindingUp) early = true; continue; }
                best = g; bd = d.magnitude;
            }
            if (Time.time < earlyLockUntil) return false; // 일찍 누른 벌: 0.4초 동안 쳐내기 안 됨
            if (best == null) { if (early) { earlyLockUntil = Time.time + S.parryEarlyLock; EarlyParries++; } return false; }
            CancelAttack();
            Face(best.transform.position - transform.position);
            best.Parried();
            Parries++;
            Vector3 at = best.AimCenter(false) + (transform.position - best.transform.position).normalized * 0.25f;
            VarcoSound.PlayAt("block_clang", at, 1f, 1.25f, 18f, 0.05f);
            SlashFx.Sparks(at, (transform.position - best.transform.position).normalized + Vector3.up * 0.4f, true);
            ActionDirector.Instance.Impact(S.shakeParry);
            ActionDirector.Instance.HitStop(S.hitStopParry, S.hitStopScale);
            ActionDirector.Instance.SlowMo(S.parrySlowScale, S.hitStopParry + S.parrySlowSeconds); // 멈춘 뒤 0.5배속 0.15초
            if (GameManager.Instance != null) GameManager.Instance.ShowBanner("<color=#FFE070>쳐냈다!</color>  <color=#FF7060>[E] 숨통 끊기</color>", 1.2f);
            return true;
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
            if (ThirdPersonCamera.MoveBasis(out Vector3 bf, out Vector3 br)) { f = bf; r = br; } // 전투 가까운 화면 중에는 마우스 시점 기준(걷기와 같은 규칙)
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
            if (tools != null && tools.InTakedown) return; // 찌르는 연출 중에는 맞지 않는다(조작이 잠겨 있다)
            if (HurtSafe) return; // 2026-12-15: 방금 맞았다 → 연타로 몰아 맞지 않게 잠깐 무적
            hurtSafeUntil = Time.time + S.hurtInvulnerable; // 막기 · 반격 성공도 포함(여럿이 한꺼번에 칠 때)
            Vector3 d = from.transform.position - transform.position;
            d.y = 0f;
            HitsTaken++;
            if (Blocking && Vector3.Angle(transform.forward, d) < S.blockAngle)
            {
                VarcoSound.PlayAt("block_clang", transform.position + Vector3.up * 1.2f, 0.9f, 1.5f, 16f, 0.06f);
                // 2026-12-25 Fable 2차 3번: 예전 「막기를 누른 직후 맞으면 반격」은 쳐내기(타격 직전 판정 창 안 우클릭, TryParry)로 바뀌었다. 여기서는 피해만 줄인다
                damage *= S.blockDamageScale;
                LastHitKind = $"막음({from.name})";
                if (++blockedHits >= S.blockBreakHits)
                {   // 확정 수치: 막기를 누르고만 있으면 3대에 자세가 깨져 1.0초 무방비
                    blockedHits = 0; BlockBreaks++;
                    blockBrokenUntil = Time.time + S.blockBreakSeconds;
                    attackLockUntil = Mathf.Max(attackLockUntil, blockBrokenUntil);
                    SetBlocking(false); anim.Fire(CombatAnim.Hit);
                    if (GameManager.Instance != null) GameManager.Instance.ShowBanner("<color=#FF7060>막기가 깨졌다!</color>", 1f);
                }
            }
            else
            {
                LastHitKind = $"못 막음({from.name}, 막기 {Blocking}, 각 {Vector3.Angle(transform.forward, d):0})";
                CancelAttack(); anim.Fire(CombatAnim.Hit); attackLockUntil = Mathf.Max(attackLockUntil, Time.time + S.hitStun); // 맞으면 공격이 끊기고 잠깐 경직
                // 막지 못한 타격만 피가 튄다(막기·반격 성공 때는 안 튐). 때린 경비 반대쪽 + 위로
                Vector3 away = d.sqrMagnitude > 0.0001f ? -d.normalized : -transform.forward;
                BloodFx.Hit(transform.position + Vector3.up * 1.25f + away * 0.12f, away + Vector3.up * 0.45f);
            }
            Health = Mathf.Max(0f, Health - damage);
            lastHurt = Time.time;
            ActionDirector.Instance.Impact(S.shakeHurt);
            // 2026-12-14: 맞은 쪽(주인공)도 반응 — 때린 경비 반대쪽으로 머리·상체가 움찔, 막지 못했으면 짧게 멈춤
            bool guarded = Blocking && Vector3.Angle(transform.forward, d) < S.blockAngle;
            if (pose != null) pose.HitKick(-d, guarded ? S.playerKickBlocked : S.playerKick);
            if (!guarded) ActionDirector.Instance.HitStop(S.hitStopHurt, S.hitStopScale);
            var gm = GameManager.Instance;
            if (gm == null) return;
            gm.RegisterCombatDamage(damage);
            if (Health <= 0f) gm.PlayerDefeated(from.Guard);
        }

        /// <summary>
        /// 2026-12-17 경비 권총(GuardPistol): 총알은 막기·반격으로 받지 않는다(근접 막기 판정 밖). 구르기 무적·찌르기 연출·연타 보호는 그대로.
        /// </summary>
        /// <summary>총에 맞음. 실제로 피해가 들어갔으면 true(무적 · 암살 연출 중이면 false)</summary>
        public bool TakeShot(GuardCombat from, float damage, Vector3 fromPos)
        {
            if (Health <= 0f || Invulnerable || HurtSafe) return false;
            if (tools != null && tools.InTakedown) return false;
            hurtSafeUntil = Time.time + S.hurtInvulnerable;
            HitsTaken++; LastHitKind = $"총({from.name})";
            Vector3 d = fromPos - transform.position; d.y = 0f;
            Vector3 away = d.sqrMagnitude > 0.0001f ? -d.normalized : -transform.forward;
            CancelAttack(); anim.Fire(CombatAnim.Hit); attackLockUntil = Mathf.Max(attackLockUntil, Time.time + S.hitStun);
            BloodFx.Hit(transform.position + Vector3.up * 1.25f + away * 0.12f, away + Vector3.up * 0.3f);
            Health = Mathf.Max(0f, Health - damage);
            lastHurt = Time.time;
            ActionDirector.Instance.Impact(S.shakeHurt);
            if (pose != null) pose.HitKick(-d, S.playerKick);
            var gm = GameManager.Instance;
            if (gm == null) return true;
            gm.RegisterCombatDamage(damage);
            if (Health <= 0f) gm.PlayerDefeated(from.Guard);
            return true;
        }

        // ---------------- 도움 ----------------

        const float LungeSeek = 3f, LungeMax = 2f;
        float lungeDist;
        /// <summary>마지막 베기에서 내딛은 거리(m, 시험 기록용)</summary>
        public float LastLunge { get; private set; }

        /// <summary>range 안에서 가장 가까운(벽 너머 제외) 깨어 있는 경비</summary>
        GuardCombat Nearest(float range)
        {
            GuardCombat best = null;
            float bd = range * range;
            foreach (var g in GuardCombat.All)
            {
                if (g.Guard.IsKnockedOut) continue;
                Vector3 d = g.transform.position - transform.position;
                if (Mathf.Abs(d.y) > S.heightTolerance) continue;
                d.y = 0f;
                if (d.sqrMagnitude > bd || !CombatAnim.Clear(transform, g.transform)) continue;
                bd = d.sqrMagnitude; best = g;
            }
            return best;
        }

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

using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 뛰어넘기·슬라이딩(2026-11-23 사용자 지시: 액션 요소). Space 하나로 상황에 맞게:
    /// - 앞 1.1m 안에 높이 0.45~1.25m, 깊이 1.8m 이하의 장애물이 있고 넘어간 자리가 비어 있으면 → 뛰어넘기(한 손 짚고 옆으로 넘기)
    /// - 장애물이 없고 달리는 중이면 → 슬라이딩(0.8초, 웅크린 키로 낮은 틈 통과, 속도가 점점 줄어듦)
    /// 2026-12-08 사용자 지시 "아무 난간에서 스페이스 누르면 파쿠르": 멈춰 서 있어도(바라보는 쪽) 넘고, 6cm 얇은 난간도 윗면을 찾고,
    /// 난간 너머가 낭떠러지(캣워크 3.2m)면 넘어서 떨어진다(최고점 뒤 클립을 실제 낙하 시간에 맞춰 착지 프레임 = 바닥에 닿는 순간).
    /// 전용 애니메이션 클립이 없어 웅크림 다리 + 절차적 상체(CharacterProceduralPose.vaultWeight/slideWeight)로 표현한다.
    /// 클립이 생기면 PlayVault/PlaySlide에서 Animator 트리거로 바꾸면 된다.
    /// 2026-12-28: 정해진 곳만이 아니라 어디서나 — 올라서기 · 짚고 오르기 · 매달려 오르기 · 내려가기는 ParkourController.Climb.cs(판정 · 동작)와
    /// ParkourBodyIK.cs(손 · 발 · 골반 IK, 실행 순서 880)에 있다.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public partial class ParkourController : MonoBehaviour
    {
        [Header("뛰어넘기")]
        public float vaultCheckDistance = 1.1f;
        public float minVaultHeight = 0.45f;
        public float maxVaultHeight = 1.25f;
        public float maxVaultDepth = 1.8f;
        public float vaultTimeRun = 0.5f;
        public float vaultTimeWalk = 0.65f;
        public float vaultNoise = 5f;
        [Tooltip("달리는 중이면 Space 없이 자동으로 뛰어넘기(AC2·AC3 프리런)")]
        public bool autoVaultWhenRunning = true;
        /// <summary>시험용: 가상 입력(봇·측정)에서도 자동 뛰어넘기. 봇 경로가 바뀌지 않게 기본은 끔.</summary>
        public static bool AutoVaultForVirtualInput;

        [Header("난간 넘어 내려가기(2026-12-08)")]
        [Tooltip("난간·턱 너머가 낭떠러지일 때 넘어서 떨어질 수 있는 최대 높이(m). Space로만(달리며 자동으로 넘지 않음)")]
        public float maxDropHeight = 4.5f;
        [Tooltip("이보다 낮으면 같은 높이 착지로 본다(m)")]
        public float dropMinHeight = 0.6f;

        [Header("슬라이딩")]
        public float slideTime = 0.8f;
        public float slideMinSpeed = 4.5f;
        public float slideEndSpeed = 1.3f;
        public float slideNoise = 6f;
        public float slideCooldown = 0.4f;

        [Header("Mixamo 클립(있으면 클립으로, 없으면 절차적 자세로)")]
        [Tooltip("ShadowProtocolMixamoBake가 만든 이동 곡선(클립 골반의 전진 거리·높이)")]
        public ParkourMotionData motion;

        /// <summary>장애물 반대편 끝에서 착지점까지(m)</summary>
        const float LandBeyond = 0.8f;

        public bool Busy { get; private set; }
        public string Prompt { get; private set; }

        PlayerController player;
        CharacterController cc;
        CharacterProceduralPose pose;
        PlayerTools tools;
        Animator anim;
        bool hasVaultClip, hasSlideClip;
        float cooldown;
        float blockedFor, noVaultUntil;
        /// <summary>못 넘고 못 오르는 곳 기본 안내(2026-12-28: 오르기 · 내려가기가 생겨 「뛰어넘기가 뜨는 곳만」 → 「표시가 뜨는 곳만 넘고 오른다」). 까닭이 있으면 FailPrompt(까닭)</summary>
        public static readonly string NoVaultPrompt = FailPrompt(null);
        static readonly int HVault = Animator.StringToHash("Vault");
        static readonly int HSlide = Animator.StringToHash("Slide");
        static readonly int HParkourSpeed = Animator.StringToHash("ParkourSpeed");

        void Awake()
        {
            player = GetComponent<PlayerController>();
            cc = GetComponent<CharacterController>();
            tools = GetComponent<PlayerTools>();
        }

        void Start()
        {
            pose = GetComponentInChildren<CharacterProceduralPose>();
            var drv = GetComponentInChildren<CharacterAnimDriver>();
            anim = drv != null ? drv.Animator : GetComponentInChildren<Animator>();
            // 오르기 · 매달리기 · 내려가기 몸 자세(실행 순서 880, 애니메이터 물체에 붙임)
            if (anim != null)
            {
                ik = anim.GetComponent<ParkourBodyIK>();
                if (ik == null) ik = anim.gameObject.AddComponent<ParkourBodyIK>();
            }
            if (anim != null && anim.runtimeAnimatorController != null && motion != null)
                foreach (var p in anim.parameters)
                {
                    if (p.nameHash == HVault) hasVaultClip = motion.vaultLength > 0f;
                    if (p.nameHash == HSlide) hasSlideClip = motion.slideLength > 0f;
                }
        }

        void Update()
        {
            cooldown -= Time.deltaTime;
            Prompt = null;
            if (Busy || !player.InputEnabled || !GameManager.GameplayActive) return;
            if (tools != null && (tools.InTakedown || tools.Dragging != null || tools.Aiming)) return;
            if (PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat) return; // 전투 중 Space는 구르기

            bool moving = player.PlanarVelocity.sqrMagnitude > 0.5f;
            // 2026-12-29 B4: 안내와 Space 동작이 같은 결정(Decide)을 쓴다
            var ch = Decide();
            bool canVault = ch.canVault, drop = ch.drop, hasLedge = ch.hasLedge, useVault = ch.useVault;
            Vector3 top = ch.top, land = ch.land;
            ParkourLedge ledge = ch.ledge;
            bool any = useVault || hasLedge;
            bool auto = useVault && !drop && moving && autoVaultWhenRunning && player.IsRunning;
            if (useVault) Prompt = auto ? null : drop ? "[Space] 넘어 내려가기" : "[Space] 뛰어넘기";
            else if (hasLedge) Prompt = LedgePrompt(ledge.move);
            // 2027-01-01 레벨 디자인 ④(Fable 12차 n3_3 「셋째 밤 사무동 서쪽 마당 한가운데에 [Space] 뛰어 매달려 오르기가 계속 뜸」): 턱은 몸이 향한 쪽(서 있으면 몸 앞)을 재는데,
            // 카메라가 몸 반대쪽을 보고 있으면 화면에 없는 턱을 알렸다 → 안내는 그 턱이 화면 안에 보일 때만(Space 동작 자체는 그대로)
            // 같은 날 편집기 재현: 실제로는 주인공 서쪽 0.4m 컨테이너(Container_Y5)였고, 카메라가 그 너머(-25, 2.7, 11.6)에 있어 컨테이너가 카메라 투명 처리(CameraFadeable)로 사라져 「빈 마당」처럼 보였다 → 투명해진 물체의 턱도 알리지 않는다
            if (Prompt != null && (!OnScreen(useVault ? top : ledge.edge) || (!useVault && FadedByCamera(ledge.col)))) Prompt = null;
            if (!any && ledge.fail != null) lastFail = ledge.fail;
            // 2026-12-26 Fable 6차 9번 「지게차 옆 · 파란 상자 앞에서 못 감, 팔레트 · 상자 올라가기 반응 없음」(37, 39, 85, 55, 56): 막힌 채 0.5초 넘게 밀거나
            // 못 하는 곳에서 Space를 누르면 까닭(너무 높다 · 위가 낮다 · 윗면이 기울었다 …)을 분명히 알린다
            bool pushing = !any && player.HasMoveInput && player.PlanarVelocity.magnitude < 0.4f
                && Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.25f, transform.forward, out RaycastHit wallHit, 0.75f, ~0, QueryTriggerInteraction.Ignore) && !IsCharacter(wallHit.collider)
                && wallHit.collider.bounds.max.y - transform.position.y < 2.5f; // 벽(숨기 위해 붙는 곳)이 아니라 소품일 때만
            blockedFor = pushing ? blockedFor + Time.deltaTime : 0f;
            if (!any && !player.UseVirtualInput && Input.GetKeyDown(KeyCode.Space) && !player.IsRunning
                && (ledge.fail != null || Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.25f, transform.forward, out RaycastHit spHit, 1.2f, ~0, QueryTriggerInteraction.Ignore) && !IsCharacter(spHit.collider)))
            { noVaultUntil = Time.time + 1.5f; lastFail = ledge.fail; }
            if (!any && (blockedFor > 0.5f || Time.time < noVaultUntil)) Prompt = FailPrompt(ledge.fail ?? (Time.time < noVaultUntil ? lastFail : null));
            // AC2·AC3식 프리런: 달리는 중(Shift)이면 낮은 장애물을 버튼 없이 넘는다(낭떠러지 난간은 Space로만)
            if (auto && (!player.UseVirtualInput || AutoVaultForVirtualInput) && cooldown <= 0f)
            {
                StartCoroutine(Vault(top, land, false));
                return;
            }

            if (player.UseVirtualInput || !Input.GetKeyDown(KeyCode.Space)) return;
            TryAction();
        }

        /// <summary>④: 그 점이 게임 카메라 화면 안(가장자리 3% 안쪽, 카메라 앞 0.2m 넘게)에 있는가. 카메라가 없으면 true</summary>
        static bool OnScreen(Vector3 p)
        {
            var cam = Camera.main;
            if (cam == null) return true;
            Vector3 v = cam.WorldToViewportPoint(p);
            return v.z > 0.2f && v.x > 0.03f && v.x < 0.97f && v.y > 0.03f && v.y < 0.97f;
        }

        /// <summary>④: 그 충돌체의 물체가 카메라 가림 때문에 반투명(알파 0.7 미만)인가</summary>
        static bool FadedByCamera(Collider c)
        {
            if (c == null) return false;
            foreach (var f in CameraFadeable.All) if (f != null && f.Alpha < 0.7f && f.Owns(c)) return true;
            return false;
        }

        /// <summary>Space와 같은 동작(봇·시험용). 실행했으면 true.</summary>
        public bool TryAction()
        {
            if (Busy || cooldown > 0f || !player.InputEnabled) return false;
            // 멈춰 있어도 바라보는 쪽 장애물을 넘는다(2026-12-08). 2026-12-28: 올라설 수 있으면 걷는 중 · 멈춤에는 올라서고, 달리면 넘는다
            var ch = Decide();
            if (ch.useVault) { StartCoroutine(Vault(ch.top, ch.land, ch.drop)); return true; }
            if (ch.hasLedge) { StartCoroutine(Climb(ch.ledge)); return true; }
            if (player.IsRunning) { StartCoroutine(Slide()); return true; }
            lastFail = ch.ledge.fail;
            return false;
        }

        /// <summary>한 프레임의 파쿠르 결정: 안내(Update)와 Space 동작(TryAction)이 같은 값을 쓴다</summary>
        struct ParkourChoice
        {
            public bool canVault, drop, hasLedge, useVault;
            public Vector3 top, land;
            public ParkourLedge ledge;
        }
        ParkourChoice lastChoice;
        int choiceFrame = -1;
        Vector3 choicePos;
        bool choiceRun;

        /// <summary>
        /// 2026-12-29 B4 「안내는 [Space] 뛰어넘기, 실제는 올라서기 · 짚고 오르기」(시험 코스 1 · 2 · 11번): 뛰어넘기 판정(구 0.2m, 1.1m → 앞 1.3m)이
        /// 턱 판정(구 0.18m, 앞 약 1.28m)보다 조금 멀리 닿아, 걸어서 다가갈 때 턱보다 뛰어넘기가 먼저 잡혀 안내가 먼저 「뛰어넘기」로 떴다.
        /// 뛰어넘을 수 있는데 턱이 안 잡히면 0.15m 앞에서 턱을 한 번 더 재서, 올라설 수 있는 물체면 처음부터 오르기로 고른다.
        /// 같은 프레임 · 같은 자리 · 같은 달리기 상태면 앞 결과를 그대로 돌려준다.
        /// </summary>
        ParkourChoice Decide()
        {
            Vector3 pos = transform.position;
            bool run = player.IsRunning;
            if (choiceFrame == Time.frameCount && run == choiceRun && (pos - choicePos).sqrMagnitude < 1e-6f) return lastChoice;
            var ch = new ParkourChoice();
            ch.canVault = FindVault(out ch.top, out ch.land, out _, out ch.drop);
            Vector3 fwd = FacingDir();
            ch.hasLedge = ProbeLedge(pos, fwd, out ch.ledge);
            if (ch.canVault && !ch.hasLedge && !run && ProbeLedge(pos + fwd * 0.15f, fwd, out ParkourLedge ahead) && ahead.move != ParkourMove.DropDown)
            { ch.hasLedge = true; ch.ledge = ahead; }
            ch.useVault = ch.canVault && (run || !ch.hasLedge);
            lastChoice = ch; choiceFrame = Time.frameCount; choicePos = pos; choiceRun = run;
            return ch;
        }

        // ---------------------------------------------------------------- 판정

        static bool IsCharacter(Collider c) => c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null;

        /// <summary>윗면을 찾을 때 맞은 자리 뒤로 내려 쏘는 거리(m): 얇은 난간(6cm)은 12cm 뒤를 쏘면 너머 바닥에 맞았다</summary>
        static readonly float[] TopProbe = { 0.02f, 0.05f, 0.09f, 0.14f, 0.2f, 0.28f };

        public bool FindVault(out Vector3 top, out Vector3 land, out float height) => FindVault(out top, out land, out height, out _);

        /// <summary>drop = 넘은 자리 바닥이 dropMinHeight 넘게 낮음(난간 너머 낭떠러지)</summary>
        public bool FindVault(out Vector3 top, out Vector3 land, out float height, out bool drop)
        {
            top = land = Vector3.zero; height = 0f; drop = false;
            Vector3 pos = transform.position;
            Vector3 fwd = player.PlanarVelocity.sqrMagnitude > 0.25f ? player.PlanarVelocity.normalized : transform.forward;
            fwd.y = 0f; fwd.Normalize();
            Vector3 up = Vector3.up;

            if (!Physics.SphereCast(pos + up * 0.45f, 0.2f, fwd, out RaycastHit hit, vaultCheckDistance, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (IsCharacter(hit.collider)) return false;
            // 2026-12-29 B1: 움직이는 물체(시험 코스 12번 움직이는 상자 · 미닫이 보안문)는 넘지 않는다 — 오르기(ProbeLedge)와 같은 검사
            if (IsMovingCollider(hit.collider)) return false;
            // 장애물 윗면 높이: 맞은 자리 뒤 여러 곳을 내려 쏴 넘을 수 있는 높이 안에서 가장 높은 면
            RaycastHit topHit = default; bool foundTop = false;
            foreach (float o in TopProbe)
            {
                Vector3 probe = hit.point + fwd * o; probe.y = pos.y + 2.0f;
                if (!Physics.Raycast(probe, Vector3.down, out RaycastHit th, 2.0f, ~0, QueryTriggerInteraction.Ignore) || IsCharacter(th.collider)) continue;
                float h = th.point.y - pos.y;
                if (h < minVaultHeight || h > maxVaultHeight) continue;
                if (!foundTop || th.point.y > topHit.point.y) { topHit = th; foundTop = true; }
            }
            if (!foundTop) return false;
            if (IsMovingCollider(topHit.collider)) return false;
            height = topHit.point.y - pos.y;
            // 넘어가는 길 위가 비어 있어야(상인방·선반 아래는 안 됨)
            if (Physics.CheckSphere(topHit.point + up * 0.7f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) return false;
            // 반대편 바닥 찾기(낭떠러지면 maxDropHeight까지)
            for (float d = 0.2f; d <= maxVaultDepth; d += 0.1f)
            {
                Vector3 q = hit.point + fwd * d; q.y = pos.y + 2.0f;
                if (!Physics.Raycast(q, Vector3.down, out RaycastHit g, 2.0f + maxDropHeight + 0.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (g.point.y > pos.y + 0.3f) continue; // 아직 장애물 위
                bool isDrop = g.point.y < pos.y - dropMinHeight;
                land = g.point + fwd * LandBeyond; // 클립은 최고점 뒤로 약 1.5m 더 나아간다 → 넉넉히
                land.y = g.point.y;
                float r = cc != null ? cc.radius : 0.35f;
                if (isDrop)
                {
                    // 착지점 바닥을 다시 찾고(LandBeyond 앞이 다른 높이일 수 있음), 떨어지는 기둥(착지점 ~ 지금 키 높이)이 비어 있어야
                    if (!Physics.Raycast(new Vector3(land.x, pos.y + 0.5f, land.z), Vector3.down, out RaycastHit lg, maxDropHeight + 0.7f, ~0, QueryTriggerInteraction.Ignore)) return false;
                    if (lg.point.y > pos.y - dropMinHeight || lg.point.y < pos.y - maxDropHeight || IsCharacter(lg.collider)) return false;
                    land.y = lg.point.y;
                    if (Physics.CheckCapsule(land + up * (r + 0.1f), new Vector3(land.x, pos.y + 1.5f, land.z), r * 0.9f, ~0, QueryTriggerInteraction.Ignore)) return false;
                }
                // 착지 자리·넘어가는 경로가 비어 있는지
                else if (Physics.CheckCapsule(land + up * (r + 0.1f), land + up * 1.5f, r * 0.9f, ~0, QueryTriggerInteraction.Ignore)) return false;
                Vector3 over = topHit.point + up * (0.45f + r);
                if (Physics.SphereCast(over - fwd * 0.6f, r * 0.8f, fwd, out _, d + 0.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
                top = topHit.point;
                drop = isDrop;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- 접촉 보정(뛰어넘기)

        /// 2026-11-30: 클립 상자(약 1.0m)보다 높은 장애물은 골반 높이 곡선 비율로만 더 들어 올려, 상자를 딛는 순간(골반 최고점 전)
        /// 발이 윗면 속 14~20cm, 짚는 손이 4~15cm 묻혔고 착지 때 발가락이 바닥 아래 6cm였다(1배속 실측). 애니메이션이 적용된 뒤
        /// 실제 발목·발가락·손 뼈를 보고, 장애물 윗면(발자국 안) 또는 바닥보다 내려간 만큼 몸 전체를 올린다(올릴 때는 바로, 내릴 때는 천천히).
        bool liftActive;
        Bounds liftBox;
        float liftGroundY, contactLift;
        Transform[] liftBones;
        static readonly HumanBodyBones[] LiftBoneIds = { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
        /// <summary>뼈 원점이 접촉면에서 떨어져 있어야 하는 높이: 발목(발바닥 위 약 8cm), 발볼, 손목(손바닥 위 약 3cm)</summary>
        static readonly float[] LiftBoneClear = { 0.075f, 0.02f, 0.075f, 0.02f, 0.03f, 0.03f };
        const float LiftDropSpeed = 0.8f; // m/s

        void BeginContactLift(Vector3 top, float groundY)
        {
            liftActive = false; contactLift = 0f; liftGroundY = groundY;
            if (anim == null || !anim.isHuman) return;
            if (!Physics.Raycast(top + Vector3.up * 0.3f, Vector3.down, out RaycastHit h, 0.6f, ~0, QueryTriggerInteraction.Ignore)) return;
            liftBox = h.collider.bounds;
            if (liftBones == null)
            {
                liftBones = new Transform[LiftBoneIds.Length];
                for (int i = 0; i < LiftBoneIds.Length; i++) liftBones[i] = anim.GetBoneTransform(LiftBoneIds[i]);
            }
            liftActive = true;
        }

        void LateUpdate()
        {
            if (!liftActive) return;
            float need = 0f;
            for (int i = 0; i < liftBones.Length; i++)
            {
                var t = liftBones[i];
                if (t == null) continue;
                Vector3 p = t.position;
                bool overBox = p.x > liftBox.min.x - 0.03f && p.x < liftBox.max.x + 0.03f && p.z > liftBox.min.z - 0.03f && p.z < liftBox.max.z + 0.03f
                               && p.y > liftBox.max.y - 0.3f; // 옆면을 스치는 발은 윗면 기준으로 보지 않는다(1m 튀어오름 방지)
                float surface = overBox ? liftBox.max.y : liftGroundY;
                need = Mathf.Max(need, surface + LiftBoneClear[i] - p.y);
            }
            need = Mathf.Min(need, 0.35f);
            contactLift = Mathf.Max(need, contactLift - LiftDropSpeed * Time.deltaTime);
            if (contactLift > 0f) transform.position += Vector3.up * contactLift;
        }

        // ---------------------------------------------------------------- 동작

        /// <summary>
        /// 클립 뛰어넘기: Mixamo 클립의 전진 거리 곡선대로 몸을 옮긴다(발이 미끄러지지 않음). 거리 차이는 비율로 맞추고,
        /// 장애물이 클립 상자(약 1.0m)보다 높으면 골반 높이 곡선 모양으로 그만큼 더 들어 올린다.
        /// </summary>
        System.Collections.IEnumerator VaultClip(Vector3 top, Vector3 land, bool drop)
        {
            Busy = true;
            player.MotionLocked = true;
            if (pose != null) pose.overlaySuppressed = true;
            bool ccWas = cc.enabled;
            cc.enabled = false;
            Vector3 start = transform.position;
            Vector3 dir = land - start; dir.y = 0f;
            float dist = dir.magnitude;
            dir = dist > 0.001f ? dir / dist : transform.forward;
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            float a = ShadowProtocolParkourTiming.VaultStartSec, b = ShadowProtocolParkourTiming.VaultEndSec;
            float clipDist = Mathf.Max(0.5f, motion.VaultDistance(a, b));
            // 클립 최고점(상자 위)이 장애물 가운데 위에 오게: 최고점 전·후 전진 비율을 따로
            Vector3 far = land - dir * LandBeyond;
            float dApex = Mathf.Clamp(Vector3.Dot((top + far) * 0.5f - start, dir), 0.3f, dist - 0.3f);
            float cApex = Mathf.Max(0.2f, motion.VaultDistance(a, motion.vaultApex));
            float kPre = dApex / cApex, kPost = (dist - dApex) / Mathf.Max(0.2f, clipDist - cApex);
            // 클립 도움닫기 약 3 m/s 기준. 2026-12-08 동작 검수: 0.9~1.25배면 1.08~1.5초로 AAA 뛰어넘기(0.6~0.8초)보다 한참 길어
            // 하한·상한을 올렸다(0.96~1.23초). 몸 이동(vaultForward·골반 높이)과 애니메이터가 같은 rate로 가서 발이 어긋나지 않고,
            // 상자 접촉 보정(contactLift)은 매 프레임 실제 뼈를 보므로 빨라져도 발·손이 상자를 뚫지 않는다.
            float rate = Mathf.Clamp(player.PlanarVelocity.magnitude / 3.0f, ShadowProtocolParkourTiming.VaultRateMin, ShadowProtocolParkourTiming.VaultRateMax);
            float extraH = Mathf.Max(0f, (top.y - start.y) - ShadowProtocolParkourTiming.VaultClipObstacleHeight);
            float hip0 = motion.vaultHipHeight.Evaluate(a), hipTop = motion.vaultHipHeight.Evaluate(motion.vaultApex);
            float f0 = motion.vaultForward.Evaluate(a);

            // 난간 넘어 내려가기: 최고점(골반 최고)부터 몸이 중력으로 떨어지고, 최고점 → 클립 착지(골반이 출발 높이 +0.1m로 돌아옴) 구간을
            // 실제 낙하 시간에 맞춰 느리게 재생한다 — 클립 착지 프레임이 바닥에 닿는 순간과 같아진다(빠르게는 하지 않음)
            float dropH = drop ? Mathf.Max(0f, start.y - land.y) : 0f;
            float grav = Mathf.Max(1f, Mathf.Abs(player.gravity));
            float cLand = b;
            for (float c = motion.vaultApex; c <= b; c += 0.02f)
                if (motion.vaultHipHeight.Evaluate(c) <= hip0 + 0.1f) { cLand = c; break; }
            float fallT = dropH > 0f ? Mathf.Sqrt(2f * dropH / grav) : 0f;
            float ratePost = dropH > 0f ? Mathf.Min(rate, (cLand - motion.vaultApex) / Mathf.Max(0.05f, fallT)) : rate;
            float fallTime = 0f;

            anim.SetFloat(HParkourSpeed, rate);
            anim.SetTrigger(HVault);
            var am = AudioManager.Instance;
            BeginContactLift(top, start.y);
            if (pose != null)
            {
                // 상체 세우기·왼손 짚기 보정(CharacterProceduralPose.ApplyVaultFix)
                pose.vaultHasBox = liftActive; pose.vaultBox = liftBox;
                pose.vaultClipTime = a; pose.vaultClipWeight = 1f;
                pose.vaultDropFrom = dropH > 0f ? motion.vaultApex : -1f;
            }
            float ct = a;
            bool firstFrame = true;
            Vector3 lastP = start; float lastSpeed = 0f;
            while (ct < b)
            {
                // 첫 프레임은 제자리: 이 프레임에 PlayerController가 이미 한 걸음 옮겼으므로 클립 이동까지 더하면 한 프레임에 두 번 움직여 튄다(실측 0.07~0.21m)
                float curRate = dropH > 0f && ct >= motion.vaultApex && ct < cLand ? ratePost : rate;
                if (!firstFrame) ct = Mathf.Min(b, ct + Time.deltaTime * curRate);
                firstFrame = false;
                if (dropH > 0f)
                {
                    anim.SetFloat(HParkourSpeed, dropH > 0f && ct >= motion.vaultApex && ct < cLand ? ratePost : rate);
                    if (ct >= motion.vaultApex) fallTime += Time.deltaTime;
                }
                if (pose != null) pose.vaultClipTime = ct;
                float raw = motion.vaultForward.Evaluate(ct) - f0;
                float fwd = raw <= cApex ? raw * kPre : dApex + (raw - cApex) * kPost;
                float bell = Mathf.Clamp01((motion.vaultHipHeight.Evaluate(ct) - hip0) / Mathf.Max(0.05f, hipTop - hip0));
                if (ct > motion.vaultApex + 0.6f) bell = 0f;
                Vector3 p = start + dir * fwd + Vector3.up * (extraH * bell);
                float groundY = dropH > 0f ? start.y - Mathf.Min(dropH, 0.5f * grav * fallTime * fallTime)
                                           : Mathf.Lerp(start.y, land.y, Mathf.InverseLerp(a, b, ct));
                p.y = groundY + extraH * bell;
                transform.position = p;
                liftGroundY = groundY;
                Vector3 step = p - lastP; step.y = 0f;
                if (Time.deltaTime > 0f) lastSpeed = step.magnitude / Time.deltaTime;
                lastP = p;
                yield return null;
            }
            // 착지 뒤 짧게 이어 가며(같은 속도로 앞으로) 접촉 보정을 0까지 줄인다. 들린 채 끝내면 CharacterController가 내려앉는 데
            // 0.5초 넘게 걸려 발이 7cm 떠 보였다(1배속 실측). 내려가는 동안에도 발이 바닥 아래로 가지 않게 같은 보정을 계속 쓴다.
            liftGroundY = land.y;
            float release = 0.3f;
            Vector3 q = new Vector3(transform.position.x, land.y, transform.position.z);
            float relSpeed = Mathf.Min(lastSpeed, 4f), moved = 0f, rad = cc != null ? cc.radius : 0.35f;
            while (release > 0f && (contactLift > 0.002f || release > 0.2f))
            {
                release -= Time.deltaTime;
                float s = Mathf.Min(relSpeed * Time.deltaTime, 0.5f - moved);
                // 충돌체를 끈 채 옮기므로 앞이 막혀 있으면 멈춘다
                if (s > 0f && !Physics.SphereCast(q + Vector3.up * (rad + 0.3f), rad * 0.9f, dir, out _, s + 0.05f, ~0, QueryTriggerInteraction.Ignore))
                { q += dir * s; moved += s; }
                transform.position = q;
                yield return null;
            }
            liftActive = false; contactLift = 0f;
            transform.position = new Vector3(transform.position.x, land.y, transform.position.z);
            cc.enabled = ccWas;
            NoiseSystem.Emit(transform.position, vaultNoise * (dropH > 0f ? 1.6f : 1f), gameObject);
            if (!VarcoSound.PlayAt("vault_land", transform.position, dropH > 0f ? 0.9f : 0.6f, 1f, 12f) && am != null) am.PlayAt(am.canLand, transform.position, dropH > 0f ? 0.9f : 0.6f, 1f, 12f, 0.6f);
            ActionDirector.Instance.Impact(dropH > 0f ? 0.6f : 0.3f);
            // 보정은 0으로 바로 끄지 않고 CharacterProceduralPose가 0.15초에 걸쳐 뺀다(클립→이동 동작 전환 동안 허리가 다시 접히지 않게)
            if (pose != null) { pose.vaultClipWeight = 0f; pose.vaultHasBox = false; pose.vaultDropFrom = -1f; }
            if (pose != null) pose.overlaySuppressed = false;
            player.MotionLocked = false;
            cooldown = 0.2f;
            Busy = false;
        }

        /// <summary>클립 슬라이딩: Mixamo 클립의 전진 곡선(처음 약 5.2 m/s → 감속 → 일어나 다시 달림)대로 이동, 웅크린 키로 낮은 틈 통과</summary>
        System.Collections.IEnumerator SlideClip()
        {
            Busy = true;
            player.MotionLocked = true;
            player.ForceCrouch = true;
            if (pose != null) pose.overlaySuppressed = true;
            Vector3 dir = player.PlanarVelocity; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.Normalize();
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            float a = ShadowProtocolParkourTiming.SlideStartSec, b = ShadowProtocolParkourTiming.SlideEndSec;
            float rate = Mathf.Clamp(player.PlanarVelocity.magnitude / 5.2f, 0.85f, 1.15f);
            NoiseSystem.Emit(transform.position, slideNoise, gameObject);
            var am = AudioManager.Instance;
            if (!VarcoSound.PlayAt("slide_concrete", transform.position, 0.7f, 1f, 10f) && am != null) am.PlayAt(am.throwWhoosh, transform.position, 0.5f, 1f, 10f, 0.55f);
            ActionDirector.Instance.Impact(0.25f);
            anim.SetFloat(HParkourSpeed, rate);
            anim.SetTrigger(HSlide);

            float ct = a, prev = motion.slideForward.Evaluate(a), vy = -2f;
            bool blocked = false;
            while (ct < b)
            {
                float dt = Time.deltaTime;
                ct = Mathf.Min(b, ct + dt * rate);
                float f = motion.slideForward.Evaluate(ct);
                float step = f - prev; prev = f;
                // 상체 세우기: 처음 0.1초에 들어가 끝 0.25초에 빠짐(상체가 눕는 구간은 클립 0.3~0.85초)
                if (pose != null) pose.slideUpright = Mathf.Clamp01(Mathf.Min((ct - a) / 0.1f, (b - ct) / 0.25f));
                vy = cc.isGrounded ? -2f : vy + player.gravity * dt;
                cc.Move(dir * step + Vector3.up * vy * dt);
                // 일어서는 구간 전까지 웅크린 키(낮은 틈 통과), 일어설 때 위가 막혀 있으면 PlayerController가 웅크린 채 둔다
                if (ct > b - 0.35f) player.ForceCrouch = false;
                Vector3 actual = cc.velocity; actual.y = 0f;
                if (dt > 0f && step / dt > 1f && actual.magnitude < step / dt * 0.3f) { blocked = true; break; }
                yield return null;
            }
            if (blocked)
            {
                anim.CrossFade("Locomotion", 0.2f, 0);
                player.ForceCrouch = false; // 바로 일어선다(붙들고 있으면 무릎 꿇기로 꺼졌다가 솟는다)
                // 2026-12-08 7차: 막혀서 끝나면 상체 세우기(slideUpright)가 1인 채로 한 프레임에 0이 되어, 끝 0.25초에 팔 벌림 상한을 들이는
                // 6차 보정(CharacterProceduralPose.AssistPose)이 한 번도 걸리지 않았다 — 6차 슬라이드 F317~318 팔 벌어짐 50.41°·41.34°가
                // 5차와 소수 둘째 자리까지 같고 F312~319 팔 근육값도 같음(시험 슬라이드는 0.82초 만에 끝남, 클립 구간은 약 1.46초).
                // → 막혀도 클립 재생 상태(Busy·overlaySuppressed)를 0.25초 더 두고 세우기를 1→0으로 빼며 팔 상한을 들인다(제자리, 중력만).
                float su = pose != null ? pose.slideUpright : 0f, tOut = 0f;
                while (pose != null && su > 0.001f && tOut < 0.25f)
                {
                    tOut += Time.deltaTime;
                    pose.slideUpright = su * (1f - Mathf.Clamp01(tOut / 0.25f));
                    vy = cc.isGrounded ? -2f : vy + player.gravity * Time.deltaTime;
                    cc.Move(Vector3.up * vy * Time.deltaTime);
                    yield return null;
                }
            }
            if (pose != null) pose.slideUpright = 0f;
            player.ForceCrouch = false;
            if (pose != null) pose.overlaySuppressed = false;
            player.MotionLocked = false;
            cooldown = slideCooldown;
            Busy = false;
        }

        System.Collections.IEnumerator Vault(Vector3 top, Vector3 land, bool drop)
        {
            LastMove = drop ? ParkourMove.VaultDrop : ParkourMove.Vault; // 시험 기록용(저절로 넘기 포함)
            if (hasVaultClip) { yield return VaultClip(top, land, drop); yield break; }
            Busy = true;
            player.MotionLocked = true;
            player.ForceCrouch = true;
            bool ccWas = cc.enabled;
            cc.enabled = false; // 장애물을 통과
            Vector3 start = transform.position;
            Vector3 dir = land - start; dir.y = 0f;
            Quaternion face = dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : transform.rotation;
            float dur = player.PlanarVelocity.magnitude > player.walkSpeed * 1.2f ? vaultTimeRun : vaultTimeWalk;
            // 2차 베지어: 출발 → (장애물 위 0.55m) → 착지
            Vector3 ctrl = new Vector3((start.x + land.x) * 0.5f, top.y + 0.55f, (start.z + land.z) * 0.5f);
            var am = AudioManager.Instance;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                float u = Mathf.SmoothStep(0f, 1f, k * 0.85f + 0.15f * k * k);
                Vector3 a = Vector3.Lerp(start, ctrl, u), b = Vector3.Lerp(ctrl, land, u);
                transform.position = Vector3.Lerp(a, b, u);
                transform.rotation = Quaternion.Slerp(transform.rotation, face, 1f - Mathf.Exp(-14f * Time.deltaTime));
                if (pose != null) pose.vaultWeight = Mathf.Sin(k * Mathf.PI); // 넘을 때 가장 크게
                yield return null;
            }
            transform.position = land;
            if (pose != null) pose.vaultWeight = 0f;
            cc.enabled = ccWas;
            NoiseSystem.Emit(transform.position, vaultNoise, gameObject); // 착지 소리
            if (!VarcoSound.PlayAt("vault_land", transform.position, 0.6f, 1f, 12f) && am != null) am.PlayAt(am.canLand, transform.position, 0.6f, 1f, 12f, 0.6f);
            ActionDirector.Instance.Impact(0.35f);
            player.ForceCrouch = false;
            player.MotionLocked = false;
            cooldown = 0.2f;
            Busy = false;
        }

        System.Collections.IEnumerator Slide()
        {
            if (hasSlideClip) { yield return SlideClip(); yield break; }
            Busy = true;
            player.MotionLocked = true;
            player.ForceCrouch = true;
            Vector3 dir = player.PlanarVelocity; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.Normalize();
            float v0 = Mathf.Max(slideMinSpeed, player.PlanarVelocity.magnitude);
            NoiseSystem.Emit(transform.position, slideNoise, gameObject);
            var am = AudioManager.Instance;
            if (!VarcoSound.PlayAt("slide_concrete", transform.position, 0.7f, 1f, 10f) && am != null) am.PlayAt(am.throwWhoosh, transform.position, 0.5f, 1f, 10f, 0.55f);
            ActionDirector.Instance.Impact(0.25f);
            float t = 0f, vy = -2f;
            while (t < slideTime)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / slideTime);
                float v = Mathf.Lerp(v0, slideEndSpeed, 1f - (1f - k) * (1f - k)); // 처음 빠르고 끝에 느려짐
                vy = cc.isGrounded ? -2f : vy + player.gravity * Time.deltaTime;
                cc.Move((dir * v + Vector3.up * vy) * Time.deltaTime);
                if (pose != null) pose.slideWeight = Mathf.Clamp01(Mathf.Min(k * 6f, (1f - k) * 4f));
                // 벽에 부딪히면 멈춤
                Vector3 actual = cc.velocity; actual.y = 0f;
                if (t > 0.1f && actual.magnitude < v * 0.3f) break;
                yield return null;
            }
            if (pose != null) pose.slideWeight = 0f;
            player.ForceCrouch = false; // 낮은 틈 아래면 PlayerController가 웅크린 채로 둔다
            player.MotionLocked = false;
            cooldown = slideCooldown;
            Busy = false;
        }
    }
}

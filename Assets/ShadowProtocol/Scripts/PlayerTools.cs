using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 플레이어 도구: 던지기(병/캔, 개수 제한·줍기, 포물선 미리보기, 착지 소음으로 경비 유인),
    /// 등 뒤 제압(E), 기절체 끌기(F).
    /// 우클릭 누른 채 조준 → 좌클릭 던지기, G 빠른 던지기(화면 가운데 지점).
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerTools : MonoBehaviour
    {
        public PlayerController player;
        public ThirdPersonCamera cam;
        public CharacterAnimDriver anim;
        public CharacterProceduralPose pose;

        [Header("던지기")]
        public int maxThrowables = 3;
        public int startThrowables = 0;
        /// <summary>2026-12-11 사용자 지시: 던지기 기능을 게임에서 뺐다(유인은 휘파람만). 줍기·조준·던지기 입력을 모두 쉰다.</summary>
        public const bool ThrowingEnabled = false;
        public float maxThrowDistance = 16f;
        public float minThrowDistance = 2f;
        public float bottleNoise = 11f;
        public float canNoise = 8f;
        public Material bottleMat, canMat;
        public LineRenderer arc;
        public LineRenderer landingRing;

        [Header("제압·끌기")]
        public float takedownNoise = 2.5f;
        public float dragSpeedMultiplier = 0.55f;
        public float dragDistance = 1.15f; // (옛 방식: 루트 사이 거리, 2026-12-08부터 안 씀)
        [Tooltip("끌기: 잡는 점(두 손 가운데)이 플레이어 앞으로 떨어진 거리 / 바닥에서 높이(m)")]
        public float dragReach = 0.42f, dragHoldHeight = 0.6f, dragTurnSpeed = 260f;
        CharacterProceduralPose dragPose, myPose;
        float dragGripDrop; // 플레이어 손을 잡는 점보다 내린 양(m)
        float dragAdj; // 목이 잡는 점에 오도록 몸을 끄는 방향으로 당긴 누적값(m). 옆 성분은 쌓지 않는다(쌓으면 몸이 옆으로 밀려 끄는 방향이 돌아가는 되먹임, 끌기 5차)

        public int Throwables
        {
            get => kinds.Count;
            set
            {
                kinds.Clear();
                for (int i = 0; i < Mathf.Clamp(value, 0, maxThrowables); i++) kinds.Add(ThrowKind.Bottle);
            }
        }
        public ThrowKind NextKind => kinds.Count > 0 ? kinds[kinds.Count - 1] : ThrowKind.Bottle;
        public bool Aiming { get; private set; }
        public Vector3 AimPoint { get; private set; }
        public bool AimValid { get; private set; }
        public GuardAI TakedownTarget { get; private set; }
        public GuardAI DragCandidate { get; private set; }
        public GuardAI Dragging { get; private set; }
        public string Prompt { get; private set; }
        public const string FinisherPrompt = "<size=54><color=#FF7060>[E] 숨통 끊기</color></size>";
        public const string TakedownPrompt = "<size=50>[E] 암살</size>", PouncePrompt = "<size=50>[E] 덮치기</size>";
        public int ThrowsMade { get; private set; }

        readonly List<ThrowKind> kinds = new List<ThrowKind>();
        Transform hand;
        CharacterController cc;
        float pendingRelease = -1f;
        Vector3 pendingTarget;
        ThrowKind pendingKind;
        readonly Vector3[] arcPts = new Vector3[48];

        void Awake()
        {
            if (player == null) player = GetComponent<PlayerController>();
            cc = GetComponent<CharacterController>();
            Throwables = startThrowables;
            if (!TryGetComponent(out combat)) combat = gameObject.AddComponent<PlayerCombat>();
        }

        PlayerCombat combat;

        void Start()
        {
            if (cam == null) cam = FindAnyObjectByType<ThirdPersonCamera>();
            if (anim == null) anim = GetComponentInChildren<CharacterAnimDriver>();
            if (pose == null) pose = GetComponentInChildren<CharacterProceduralPose>();
            stabProps = GetComponentInChildren<StabProps>();
            var a = GetComponentInChildren<Animator>();
            if (a != null && a.isHuman) hand = a.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == "RightHand") { hand = t; break; } // Generic 플레이어
            ShowArc(false);
        }

        void Update()
        {
            Prompt = null;
            if (!GameManager.GameplayActive || !player.InputEnabled)
            {
                Aiming = false;
                ShowArc(false);
                player.FaceDirection = null;
                return;
            }
            // 전투 중: 좌·우클릭은 공격·막기(PlayerCombat), 조준·던지기·암살·끌기는 쉰다
            if (combat.InCombat)
            {
                Aiming = false; ShowArc(false); UpdatePendingThrow();
                // 2026-12-25 Fable 블라인드 평가 5번: 비틀거리는 경비가 있으면 「[E] 숨통 끊기」를 크게(머리 위 표시와 함께)
                // 2026-12-26 Fable 6차 8번 「[E] 숨통 끊기가 위 · 발밑 두 곳에 뜨고 위쪽은 붉은 삼각과 겹침」(23_3, 40_2): 글은 화면 아래 시간 막대(GameUI) 하나만
                Prompt = null;
                return;
            }

            if (ThrowingEnabled) UpdatePickups();
            UpdatePendingThrow();
            UpdateDrag();
            UpdateTakedownTarget();

            bool userInput = !player.UseVirtualInput;
            if (userInput)
            {
                Aiming = ThrowingEnabled && Input.GetMouseButton(1) && kinds.Count > 0 && Dragging == null;
                if (Aiming) ComputeAim();
                if (Aiming && Input.GetMouseButtonDown(0) && AimValid) ThrowAt(AimPoint);
                else if (ThrowingEnabled && Input.GetKeyDown(KeyCode.G) && kinds.Count > 0 && Dragging == null)
                {
                    ComputeAim();
                    if (AimValid) ThrowAt(AimPoint);
                }
                if (Input.GetKeyDown(KeyCode.E))
                {
                    if (!TryTakedown() && Dragging == null)
                    {
                        var pi = PuzzleInteractable.Nearest(transform.position);
                        if (pi != null) pi.Interact(this);
                    }
                }
                if (Input.GetKeyDown(KeyCode.F)) ToggleDrag();
            }

            if (Aiming)
            {
                Vector3 f = AimPoint - transform.position;
                f.y = 0f;
                player.FaceDirection = f.sqrMagnitude > 0.01f ? f : (Vector3?)null;
                DrawArc();
            }
            else
            {
                if (pendingRelease < 0f && Dragging == null) player.FaceDirection = null; // 끄는 중엔 UpdateDrag가 몸 쪽을 보게 둔다
                ShowArc(false);
            }

            // 안내 문구(우선순위: 내려놓기 > 제압 > 끌기)
            if (Dragging != null) Prompt = "[F] 내려놓기";
            // 2026-12-25 Fable 2차 6 · 10번: 큰 글자(탐지 막대 아래), 높은 곳에서는 「[E] 덮치기」
            else if (TakedownTarget != null) Prompt = TakedownPrompt;
            else if (AirTarget != null) Prompt = PouncePrompt;
            else if (DragCandidate != null) Prompt = "[F] 쓰러진 경비 끌기";
            else
            {
                var pi = PuzzleInteractable.Nearest(transform.position);
                if (pi != null) Prompt = pi.PromptText;
            }
        }

        // ---------------- 던지기 ----------------

        void ComputeAim()
        {
            AimValid = false;
            Camera c = cam != null ? cam.GetComponent<Camera>() : Camera.main;
            if (c == null) return;
            float skip = cam != null ? cam.CurrentDistance + 0.6f : 1f;
            Ray ray = new Ray(c.transform.position + c.transform.forward * skip, c.transform.forward);
            Vector3 target;
            if (Physics.Raycast(ray, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                target = hit.point;
            else
                target = ray.GetPoint(maxThrowDistance);
            Vector3 flat = target - transform.position;
            flat.y = 0f;
            float d = flat.magnitude;
            if (d > maxThrowDistance) target = transform.position + flat / d * maxThrowDistance + Vector3.up * (target.y - transform.position.y);
            else if (d < minThrowDistance) target = transform.position + (d > 0.01f ? flat / d : transform.forward) * minThrowDistance;
            // 공중이면 바닥으로 내린다
            if (Physics.Raycast(target + Vector3.up * 0.5f, Vector3.down, out RaycastHit down, 12f, ~0, QueryTriggerInteraction.Ignore))
                target = down.point;
            AimPoint = target;
            AimValid = true;
        }

        Vector3 ReleasePoint()
        {
            if (hand != null) return hand.position;
            return transform.position + Vector3.up * 1.6f + transform.forward * 0.35f + transform.right * 0.2f;
        }

        static Vector3 LaunchVelocity(Vector3 from, Vector3 to, out float time)
        {
            Vector3 flat = to - from;
            flat.y = 0f;
            time = Mathf.Clamp(flat.magnitude / 10.5f, 0.4f, 1.3f);
            return (to - from) / time - 0.5f * Physics.gravity * time;
        }

        /// <summary>목표 지점으로 던진다(봇·테스트도 사용)</summary>
        public bool ThrowAt(Vector3 target)
        {
            if (kinds.Count == 0 || pendingRelease >= 0f || Dragging != null) return false;
            pendingKind = kinds[kinds.Count - 1];
            kinds.RemoveAt(kinds.Count - 1);
            pendingTarget = target;
            pendingRelease = anim != null && anim.Animator != null && anim.Animator.runtimeAnimatorController != null ? anim.ThrowReleaseDelay : 0.15f;
            Vector3 f = target - transform.position;
            f.y = 0f;
            if (f.sqrMagnitude > 0.01f) player.FaceDirection = f;
            if (anim != null) anim.PlayThrow();
            Aiming = false;
            ShowArc(false);
            return true;
        }

        void UpdatePendingThrow()
        {
            if (pendingRelease < 0f) return;
            pendingRelease -= Time.deltaTime;
            if (pendingRelease > 0f) return;
            pendingRelease = -1f;
            player.FaceDirection = null;

            Vector3 origin = ReleasePoint();
            Vector3 v = LaunchVelocity(origin, pendingTarget, out _);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = pendingKind == ThrowKind.Bottle ? "Thrown_Bottle" : "Thrown_Can";
            go.transform.position = origin;
            go.transform.localScale = pendingKind == ThrowKind.Bottle ? new Vector3(0.09f, 0.13f, 0.09f) : new Vector3(0.08f, 0.06f, 0.08f);
            go.transform.rotation = Random.rotation;
            var r = go.GetComponent<Renderer>();
            if (pendingKind == ThrowKind.Bottle && bottleMat != null) r.sharedMaterial = bottleMat;
            if (pendingKind == ThrowKind.Can && canMat != null) r.sharedMaterial = canMat;
            var col = go.GetComponent<Collider>();
            if (cc != null) Physics.IgnoreCollision(col, cc);
            foreach (var pc in GetComponentsInChildren<Collider>()) if (pc != cc) Physics.IgnoreCollision(col, pc);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = v;
            rb.angularVelocity = Random.insideUnitSphere * 12f;
            var t = go.AddComponent<ThrownObject>();
            t.kind = pendingKind;
            t.noiseRadius = pendingKind == ThrowKind.Bottle ? bottleNoise : canNoise;
            ThrowsMade++;
            var am = AudioManager.Instance;
            if (am != null) am.PlayAt(am.throwWhoosh, origin, 0.6f, 1f, 8f);
        }

        void DrawArc()
        {
            if (arc == null || !AimValid) { ShowArc(false); return; }
            Vector3 origin = ReleasePoint();
            Vector3 v = LaunchVelocity(origin, AimPoint, out float T);
            int n = 1;
            arcPts[0] = origin;
            Vector3 landing = AimPoint;
            float step = T * 1.25f / (arcPts.Length - 1);
            for (int i = 1; i < arcPts.Length; i++)
            {
                float t = step * i;
                Vector3 p = origin + v * t + 0.5f * Physics.gravity * t * t;
                Vector3 prev = arcPts[n - 1];
                Vector3 seg = p - prev;
                if (Physics.Raycast(prev, seg.normalized, out RaycastHit hit, seg.magnitude, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                {
                    arcPts[n++] = hit.point;
                    landing = hit.point;
                    break;
                }
                arcPts[n++] = p;
                landing = p;
            }
            arc.enabled = true;
            arc.positionCount = n;
            arc.SetPositions(arcPts);
            if (landingRing != null)
            {
                landingRing.enabled = true;
                landingRing.transform.position = landing + Vector3.up * 0.05f;
                float r = (NextKind == ThrowKind.Bottle ? bottleNoise : canNoise) / 11f * 0.6f + 0.25f;
                landingRing.transform.localScale = Vector3.one * r;
            }
        }

        void ShowArc(bool on)
        {
            if (arc != null) arc.enabled = on;
            if (landingRing != null) landingRing.enabled = on;
        }

        void UpdatePickups()
        {
            if (kinds.Count >= maxThrowables) return;
            for (int i = ThrowablePickup.All.Count - 1; i >= 0; i--)
            {
                var p = ThrowablePickup.All[i];
                if (p == null) continue;
                Vector3 d = p.transform.position - transform.position;
                if (Mathf.Abs(d.y) > 1.2f) continue;
                d.y = 0f;
                if (d.magnitude > p.radius) continue;
                kinds.Add(p.kind);
                var am = AudioManager.Instance;
                if (am != null) am.PlayAt(am.pickup, p.transform.position, 0.8f, 1f, 6f);
                if (GameManager.Instance != null) GameManager.Instance.ShowBanner($"{ThrowablePickup.KindName(p.kind)} 획득 ({kinds.Count}/{maxThrowables})  우클릭 조준 · 좌클릭 던지기", 2.5f);
                Destroy(p.gameObject);
                if (kinds.Count >= maxThrowables) break;
            }
        }

        public void AddThrowable(ThrowKind k)
        {
            if (kinds.Count < maxThrowables) kinds.Add(k);
        }

        // ---------------- 제압 ----------------

        [Header("공중 암살(어쌔신 크리드식)")]
        [Tooltip("경비보다 이만큼(m) 이상 높은 곳에 있어야 한다")]
        public float airMinDrop = 1.2f;
        public float airMaxDrop = 7f;
        [Tooltip("경비까지 수평 거리(m)")]
        public float airMaxHorizontal = 4.5f;
        public const float AirMaxHorizontalMin = 5.0f;
        public const float AirRestScale = 0.5f; // 2026-12-25 Fable 2차 6번 「배 옆 계단 위에 [E] 덮치기」: 현문 꼭대기 발판(-61.9, 9.0)에서 부두 초소 경비까지 수평 4.65m(씬 값 4.5 밖)
        /// <summary>높은 곳에서 덮칠 수 있는 경비(캣워크·상자 위 → 아래)</summary>
        public GuardAI AirTarget { get; private set; }

        static readonly int HAssassinGround = Animator.StringToHash("AssassinGround");
        static readonly int HAssassinAir = Animator.StringToHash("AssassinAir");
        static readonly int HAssassinSpeed = Animator.StringToHash("AssassinSpeed");
        static readonly int HAssassinStand = Animator.StringToHash("AssassinStand");
        Animator assassinAnim;
        StabProps stabProps;
        bool assassinChecked, hasAssassinClip, hasStandStab, hasCrouchParam;
        static readonly int HCrouchParam = Animator.StringToHash("Crouch");
        [Tooltip("지상 암살: 웅크린 채 시작할 때 크로스페이드 시간(초). 선 채로는 0.2초")]
        public float groundAssassinCrouchFade = 0.4f;
        [Tooltip("지상 암살(클립): 시작 때 애니메이터 속도를 0.15→1로 올리는 시간(초)")]
        public float assassinEaseIn = 0.12f;
        bool assassinEase;
        const float AssassinEaseStart = 0.15f;

        bool HasAssassinClip()
        {
            if (assassinChecked) return hasAssassinClip;
            assassinChecked = true;
            assassinAnim = anim != null ? anim.Animator : GetComponentInChildren<Animator>();
            if (assassinAnim != null && assassinAnim.runtimeAnimatorController != null)
                foreach (var p in assassinAnim.parameters)
                {
                    if (p.nameHash == HAssassinGround) hasAssassinClip = true;
                    else if (p.nameHash == HAssassinStand) hasStandStab = true; // 지상은 서서 찌르기 클립
                    else if (p.nameHash == HCrouchParam) hasCrouchParam = true;
                }
            return hasAssassinClip;
        }

        static bool IsCharacter(Collider c) => c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null;

        /// <summary>공중 암살 궤적에서 처음에 솟구치는 높이(m): 난간(1m)을 넘는다</summary>
        const float AirHop = 1.3f;

        /// <summary>공중 암살 궤적(k 0→1): 수평은 일정하게, 높이는 솟구쳤다가 떨어질수록 빠르게(k³)</summary>
        static Vector3 AirArc(Vector3 start, Vector3 dest, float k)
        {
            Vector3 p = Vector3.Lerp(start, dest, k);
            p.y = Mathf.Lerp(start.y, dest.y, k * k * k) + AirHop * 4f * k * (1f - k);
            return p;
        }

        bool SegmentClear(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return true;
            foreach (var h in Physics.SphereCastAll(a, 0.2f, d / len, len, ~0, QueryTriggerInteraction.Ignore))
                if (!IsCharacter(h.collider)) return false;
            return true;
        }

        /// <summary>높은 곳 → 아래 경비로 뛰어내릴 궤적(몸통 높이)이 비어 있는가: 난간은 솟구쳐 넘고, 캣워크 바닥·벽·천장에 막히면 안 된다</summary>
        bool AirPathClear(Vector3 from, Vector3 to)
        {
            Vector3 body = Vector3.up * 1.0f;
            Vector3 prev = from + body;
            for (int i = 1; i <= 4; i++)
            {
                Vector3 p = AirArc(from, to, i / 4f) + body;
                if (!SegmentClear(prev, p)) return false;
                prev = p;
            }
            return true;
        }

        void UpdateTakedownTarget()
        {
            TakedownTarget = null;
            DragCandidate = null;
            AirTarget = null;
            if (Dragging != null) return;
            // 공중 암살 대상: 아래쪽 경비 중 가장 가까운 것
            float bestAir = float.MaxValue;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                Vector3 d = g.transform.position - transform.position;
                float drop = -d.y;
                if (drop < airMinDrop || drop > airMaxDrop) continue;
                d.y = 0f;
                float m = d.magnitude;
                if (m > Mathf.Max(airMaxHorizontal, AirMaxHorizontalMin) || m >= bestAir) continue;
                if (!AirPathClear(transform.position, g.transform.position)) continue;
                bestAir = m;
                AirTarget = g;
            }
            float best = float.MaxValue, bestBody = float.MaxValue;
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                Vector3 d = g.transform.position - transform.position;
                if (Mathf.Abs(d.y) > 1f) continue;
                d.y = 0f;
                float m = d.magnitude;
                if (g.IsKnockedOut)
                {
                    if (g.Settled && m < 1.8f && m < bestBody) { bestBody = m; DragCandidate = g; }
                }
                else if (m < best && g.CanBeTakenDownBy(player) && SegmentClear(transform.position + Vector3.up * 0.9f, g.transform.position + Vector3.up * 0.9f))
                {
                    best = m;
                    TakedownTarget = g;
                }
            }
        }

        public bool TryTakedown()
        {
            if (Dragging != null || InTakedown) return false;
            UpdateTakedownTarget();
            var g = TakedownTarget;
            bool air = false;
            if (g == null && AirTarget != null) { g = AirTarget; air = true; }
            if (g == null) return false;
            Vector3 f = g.transform.position - transform.position;
            f.y = 0f;
            // 2026-12-08 4차: 클립 암살(AssassinRoutine)은 몸을 0.25초에 걸쳐 돌린다 — 여기서 한 프레임에 돌리면 몸 전체가 뚝 돌아
            // 손·발이 한 프레임에 수십 cm 움직였다. 클립이 없는 예비 제압(TakedownRoutine)만 바로 돌린다.
            bool smoothTurn = air || HasAssassinClip();
            if (!smoothTurn && f.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
            // 판정(기절)은 바로, 쓰러지는 모습은 찌르는 순간에 맞춘다
            if (air)
            {
                // 쓰러짐 클립은 가슴이 바닥에 닿기까지 1초 → 칼 꽂는 순간(착지)에 가슴이 바닥에 오게
                // 체공이 길면 늦게 시작, 짧으면 바로 시작하고 빨리 재생(AssassinRoutine 끝에 1로 되돌림)
                float dur = AirDuration(-(g.transform.position.y - transform.position.y));
                g.FallDelay = Mathf.Max(0f, dur - ShadowProtocolAssassinTiming.GuardFallToChestDown);
                SetGuardAnimSpeed(g, Mathf.Max(1f, ShadowProtocolAssassinTiming.GuardFallToChestDown / dur));
                g.Kill(); StartCoroutine(AirAssassinRoutine(g, dur));
            }
            else if (HasAssassinClip())
            {
                // 2026-12-22: 찌르는 순간부터 무릎이 꺾인다(예전 +0.15초는 느린 화면 속에서 0.7초 가까이 꼿꼿이 서 있는 것으로 보였다)
                g.FallDelay = hasStandStab ? ShadowProtocolStandStabTiming.ToImpact + CrumpleDelay
                    : ShadowProtocolAssassinTiming.ToImpact(ShadowProtocolAssassinTiming.GroundStartFrame, ShadowProtocolAssassinTiming.Speed);
                backStabNow = hasStandStab && !g.IsKnockedOut; // 2026-12-22: 서 있는 경비를 등 뒤에서 — 바짝 붙어 앞손으로 잡고 찌른다(AssassinRoutine)
                g.Crumple = hasStandStab && !g.IsKnockedOut; // 뒤로 넘어가는 클립 대신 무릎부터 꺾여 옆으로 무너진다(이미 누운 몸은 그대로. 바닥에 눌러 찌르는 예전 클립은 쓰러짐 클립 그대로)
                g.Kill();
                // 2026-12-13: 등 뒤 판정을 2.4m로 넓혔다. 찌르기 클립은 약 1.5m 안에서 한 걸음에 붙는다 → 그보다 멀면 먼저 소리 없이 달려 붙는다
                if (f.magnitude > ApproachStart) StartCoroutine(ApproachThenStab(g));
                else StartCoroutine(GroundAssassinRoutine(g));
            }
            else { g.FallDelay = TakedownDashTime + 0.06f; g.Crumple = !g.IsKnockedOut; g.Kill(); StartCoroutine(TakedownRoutine(g)); }
            NoiseSystem.Emit(g.transform.position, takedownNoise, g.gameObject);
            // 2026-12-27 10차: 기본 조작 연습(TutorialStage.Active) 중 암살은 본편 죽인 수 · 등급 · 도전 과제 · 결말에 넣지 않는다
            // 2026-12-27 1차 실행판 글 1/7_2 「암살 때 죽임 1이 칼 닿기 전에 올라감」: 세는 것은 칼이 들어가는 순간(AssassinRoutine · TakedownRoutine의 타격)으로 미룬다.
            // 판정(g.Kill, 경비 IsDead)은 예전처럼 바로. 연출이 끊겨도 InTakedown이 풀릴 때 남은 것을 센다(FlushKillCount)
            if (!TutorialStage.Active) { pendingKnockouts++; pendingKills++; } // 2026-12-14: 칼 = 죽임(등 뒤 E·공중 암살)
            Debug.Log($"[ShadowProtocol] 제압: {g.name} ({g.transform.position.x:0.0}, {g.transform.position.z:0.0})");
            TakedownTarget = null;
            return true;
        }

        // ---------------- 전투 마무리 찌르기(2026-12-14, 전투 중 E: PlayerCombat이 부른다) ----------------
        // 경비가 비틀거리거나 체력이 낮을 때 칼을 뽑아 옆구리를 찌른다(칼 = 죽임).
        // 정면에서 찌르면 앞으로 쓰러지는 경비가 주인공과 겹친다 → 가까운 쪽 옆구리로 파고든다(경비는 주인공 앞을 가로질러 쓰러진다).
        static readonly float[] FinisherSides = { 70f, -70f, 35f, -35f, 0f, 110f, -110f };

        /// <summary>경비 기준 찌를 자리 방향(경비 → 주인공이 설 곳): 주인공에게 가까운 옆구리부터, 벽·상자와 겹치지 않는 곳</summary>
        Vector3 FinisherDir(GuardAI g, float dist)
        {
            Transform gt = g.transform;
            Vector3 toMe = transform.position - gt.position; toMe.y = 0f;
            toMe = toMe.sqrMagnitude > 0.001f ? toMe.normalized : gt.forward;
            float near = Vector3.Dot(toMe, gt.right) >= 0f ? 1f : -1f; // 주인공이 경비의 오른쪽에 있으면 오른 옆구리
            float r = cc != null ? cc.radius : 0.3f, half = cc != null ? Mathf.Max(0f, cc.height * 0.5f - r) : 0.6f;
            Vector3 center = cc != null ? cc.center : Vector3.up * 0.9f;
            foreach (float a in FinisherSides)
            {
                Vector3 d = Quaternion.AngleAxis(a * near, Vector3.up) * gt.forward;
                Vector3 c = gt.position + d * dist + center + Vector3.up * 0.05f;
                bool free = true;
                foreach (var col in Physics.OverlapCapsule(c + Vector3.up * half, c - Vector3.up * half, r, ~0, QueryTriggerInteraction.Ignore))
                    if (!IsCharacter(col)) { free = false; break; }
                if (free && SegmentClear(transform.position + Vector3.up * 0.9f, gt.position + d * dist + Vector3.up * 0.9f)) return d;
            }
            return toMe;
        }

        /// <summary>전투 마무리 찌르기. 시작했으면 true(그동안 InTakedown, 조작 잠김·무적).</summary>
        public bool CombatFinisher(GuardCombat gc)
        {
            if (gc == null || InTakedown || Dragging != null) return false;
            GuardAI g = gc.Guard;
            if (g == null || g.IsKnockedOut) return false;
            bool clip = HasAssassinClip();
            float dist = !clip ? 0.42f : hasStandStab ? ShadowProtocolStandStabTiming.GuardDistance : 0.55f;
            Vector3 side = FinisherDir(g, dist);
            // 판정(죽음)은 바로, 쓰러지는 모습은 찌르는 순간에(등 뒤 암살과 같은 방식)
            g.FallDelay = !clip ? TakedownDashTime + 0.06f
                : hasStandStab ? ShadowProtocolStandStabTiming.ToImpact + CrumpleDelay
                : ShadowProtocolAssassinTiming.ToImpact(ShadowProtocolAssassinTiming.GroundStartFrame, ShadowProtocolAssassinTiming.Speed);
            g.Crumple = !clip || hasStandStab; // 2026-12-22: 무릎부터 꺾여 주인공 반대쪽 옆으로 무너진다
            backStabNow = false; // 전투 마무리는 예전 그대로(붙지 않고 뻗어 찌른다)
            gc.MarkKilled();
            g.Kill();
            StartCoroutine(clip ? GroundAssassinRoutine(g, side) : TakedownRoutine(g, side));
            NoiseSystem.Emit(g.transform.position, takedownNoise, g.gameObject);
            if (!TutorialStage.Active) { pendingKills++; pendingCombatKnockouts++; } // 2026-12-27 10차: 연습 중 마무리 찌르기는 세지 않는다. 전투로 쓰러뜨린 수(감점)도 센다 — 둘 다 칼이 들어가는 순간에(FlushKillCount)
            Debug.Log($"[ShadowProtocol] 마무리 찌르기: {g.name} ({g.transform.position.x:0.0}, {g.transform.position.z:0.0})");
            return true;
        }

        const float TakedownDashTime = 0.2f;
        /// <summary>서서 찌르기: 칼이 들어간 뒤 무릎이 꺾이기 시작할 때까지(초, 게임 시간)</summary>
        const float CrumpleDelay = 0.03f;
        /// <summary>이보다 멀면(m) 찌르기 전에 달려 붙는다. 찌르기 클립이 한 걸음에 메우는 거리(예전 판정 1.6m 안쪽)</summary>
        const float ApproachStart = 1.5f;

        /// <summary>등 뒤 1.5~2.4m에서 E: 경비 쪽으로 소리 없이 잠깐 달려(실제 이동이라 다리 동작이 맞는다) 1.45m 안에 들면 찌르기를 시작한다</summary>
        System.Collections.IEnumerator ApproachThenStab(GuardAI g)
        {
            InTakedown = true;
            bool useV = player.UseVirtualInput, vWorld = player.VirtualMoveIsWorld, vRun = player.VirtualRun, vCrouch = player.VirtualCrouch, vSit = player.VirtualSit;
            Vector2 vMove = player.VirtualMove;
            player.UseVirtualInput = true; player.VirtualMoveIsWorld = true; player.VirtualRun = true; player.VirtualCrouch = false;
            player.VirtualSit = false; player.SilentMove = true;
            float t = 0f;
            while (g != null && t < 0.9f) // 2026-12-25: 판정 3.0m에서도 붙게 0.7 → 0.9초(달리기 가속 포함 1.55m에 약 0.56초)
            {
                Vector3 d = g.transform.position - transform.position; d.y = 0f;
                if (d.magnitude <= 1.45f) break;
                player.VirtualMove = new Vector2(d.x, d.z).normalized;
                t += Time.deltaTime;
                yield return null;
            }
            player.UseVirtualInput = useV; player.VirtualMoveIsWorld = vWorld; player.VirtualRun = vRun; player.VirtualCrouch = vCrouch;
            player.VirtualSit = vSit; player.VirtualMove = vMove; player.SilentMove = false;
            if (g == null) { InTakedown = false; yield break; }
            g.FallDelay += t; // 다가간 만큼 쓰러짐을 늦춘다(찌르는 순간에 맞춤)
            yield return StartCoroutine(GroundAssassinRoutine(g));
        }
        bool inTakedown;
        public bool InTakedown
        {
            get => inTakedown;
            private set { bool was = inTakedown; inTakedown = value; if (was && !value) { FlushKillCount(); AfterTakedown(); } }
        }

        // 2026-12-27: 죽임 · 쓰러뜨린 수는 칼이 들어가는 순간에 센다(TryTakedown · CombatFinisher가 쌓고, 타격 순간 또는 연출이 끝날 때 센다)
        int pendingKills, pendingKnockouts, pendingCombatKnockouts;
        void FlushKillCount()
        {
            var gm = GameManager.Instance;
            for (; pendingKnockouts > 0; pendingKnockouts--) if (gm != null) gm.RegisterKnockout();
            for (; pendingCombatKnockouts > 0; pendingCombatKnockouts--) if (gm != null) gm.RegisterCombatKnockout();
            for (; pendingKills > 0; pendingKills--) KillLedger.Kill();
        }

        /// <summary>
        /// 2026-12-26 Fable 6차 1번 「숨통 끊기 직후 카메라가 주인공 앞에 남고(41 · 42_2 · 43_2), 적 반대쪽 허공을 벰(42_2)」:
        /// 끝나는 순간 12m 안 가장 가까운 경보 경비 쪽으로 몸을 돌리고, 카메라를 0.3초 안에 그 등 뒤로 돌린다.
        /// </summary>
        void AfterTakedown()
        {
            if (!GameManager.GameplayActive) return;
            GuardAI best = null; float bd = 12f * 12f;
            foreach (var o in GuardAI.All)
            {
                if (o == null || o.IsKnockedOut || o.State != GuardState.Alert) continue;
                Vector3 d = o.transform.position - transform.position;
                if (Mathf.Abs(d.y) > 2f) continue;
                d.y = 0f;
                if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; best = o; }
            }
            if (best != null)
            {
                Vector3 d = best.transform.position - transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            if (best != null || PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat)
                ThirdPersonCamera.RecenterBehind(transform.eulerAngles.y, 0.3f);
        }

        /// <summary>
        /// 암살 연출(어쌔신 크리드 참고): 슬로모션·측면 클로즈업 속에서 경비 등 뒤로 짧게 돌진 →
        /// 내려치는 순간 타격음·화면 흔들림, 경비가 쓰러진다. 그동안 조작은 잠근다.
        /// </summary>
        System.Collections.IEnumerator TakedownRoutine(GuardAI g, Vector3? side = null)
        {
            InTakedown = true;
            bool prevInput = player.InputEnabled;
            player.InputEnabled = false;
            ActionDirector.Instance.Takedown(player, g);
            // AC3식: 돌진하며 왼손으로 입·어깨를 덮어 잡고, 붙는 순간 오른손으로 목덜미를 찌른다(손 IK)
            if (pose != null) { pose.assassinReach = TakedownDashTime; pose.PlayAssassinate(g); }

            var cc = player.GetComponent<CharacterController>();
            Vector3 start = transform.position;
            Vector3 gb = g.transform.position + (side ?? -g.transform.forward) * 0.42f; // 경비 등 바로 뒤(손이 입·목에 닿는 거리). 마무리 찌르기는 옆구리 쪽
            gb.y = start.y;
            float t = 0f;
            while (t < TakedownDashTime && g != null)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / TakedownDashTime));
                Vector3 target = Vector3.Lerp(start, gb, k);
                Vector3 step = target - transform.position; step.y = 0f;
                if (cc != null && cc.enabled) cc.Move(step); else transform.position += step;
                Vector3 look = g.transform.position - transform.position; look.y = 0f;
                if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
                yield return null;
            }

            var am = AudioManager.Instance;
            if (am != null && g != null) am.PlayAt(am.knockout, g.transform.position + Vector3.up, 1f, 1.5f, 14f);
            if (g != null) VarcoSound.PlayAtDelayed("body_fall", g.transform.position, 0.7f, 0.7f, 1f, 10f);
            ActionDirector.Instance.Impact(CombatSettings.Current.shakeStab);
            FlushKillCount(); // 칼이 들어간 순간에 죽임 수를 올린다
            ActionDirector.Instance.HitStop(CombatSettings.Current.stabHitStop, CombatSettings.Current.hitStopScale);

            yield return new WaitForSeconds(0.22f);
            // 쓰러지는 몸에 겹치지 않게 반 걸음 물러난다
            Vector3 away = g != null ? transform.position - g.transform.position : -transform.forward;
            away.y = 0f;
            away = away.sqrMagnitude > 0.001f ? away.normalized : -transform.forward;
            float bt = 0f;
            while (bt < 0.25f)
            {
                bt += Time.deltaTime;
                Vector3 step = away * (1.6f * Time.deltaTime);
                if (cc != null && cc.enabled) cc.Move(step); else transform.position += step;
                yield return null;
            }
            player.ResetMotion();
            if (GameManager.GameplayActive) player.InputEnabled = prevInput; // 그사이 게임이 끝났으면 잠금 유지
            InTakedown = false;
        }

        /// <summary>공중 암살 체공 시간(초): 낙차가 클수록 길게(0.6~1.1s)</summary>
        static float AirDuration(float drop) => Mathf.Clamp(0.42f + 0.1f * drop, 0.6f, 1.1f);

        /// <summary>
        /// 등 뒤 암살(클립): 로봇의 "뛰어올라 찌르기"를 짧은 도약(58프레임)부터 재생하며 경비 등 뒤로 뛰어들어,
        /// 75프레임에 경비를 바닥으로 누르며 찌른다. 쓰러지는 모습도 그 순간에 시작.
        /// </summary>
        // ---------------- 칼끝 맞춤(2026-12-14 "빈 공간을 찌르지 않게") ----------------
        /// <summary>서서 찌르기 클립에서 찌르는 순간 칼끝이 주인공 발밑에서 앞으로 나간 거리(m). 처음 찌를 때 재고(그 전엔 NaN), 다음부터 설 자리를 이 값으로 정한다.</summary>
        static float stabReach = float.NaN;
        /// <summary>등 뒤 암살(2026-12-22 손을 당겨 붙어 찌름)에서 잰 칼끝 거리. 전투 마무리와 팔 모양이 달라 따로 기억한다</summary>
        static float stabReachBack = float.NaN;
        /// <summary>클립 그대로(팔을 뻗음) 찌를 때 칼끝이 주인공 발밑에서 앞으로 나가는 거리(m, 2026-12-22 시험 기록: 중심 사이 0.98m − 겉면 0.36 + 깊이 0.07)</summary>
        const float ClipStabReach = 0.69f;
        /// <summary>지금 하는 지상 찌르기가 「서 있는 경비를 등 뒤에서」인가(TryTakedown이 켜고 CombatFinisher가 끈다)</summary>
        bool backStabNow;

        /// <summary>from 쪽에서 본 경비 몸통 겉면 반지름(m): 앞뒤는 얇고 옆은 넓다(CombatSettings.stabTorsoRadiusFront·Side).
        /// 2026-12-14 사진 검수: 0.11/0.17은 장갑 입은 경비 겉면보다 작아, "칼끝 7cm 안"으로 맞추면 18cm 칼날이 통째로 묻히고 주먹이 허리띠에 닿았다</summary>
        static float TorsoRadius(GuardAI g, Vector3 seenFrom)
        {
            var S = CombatSettings.Current;
            seenFrom.y = 0f;
            if (seenFrom.sqrMagnitude < 1e-6f) return S.stabTorsoRadiusFront;
            Vector3 n = seenFrom.normalized;
            float fb = Vector3.Dot(n, g.transform.forward) < 0f ? S.stabTorsoRadiusBack : S.stabTorsoRadiusFront; // 등 쪽은 등판 장갑만큼 두껍다
            return Mathf.Lerp(fb, S.stabTorsoRadiusSide, Mathf.Abs(Vector3.Dot(n, g.transform.right)));
        }

        /// <summary>서서 찌르기에서 경비 중심까지 설 거리: 잰 칼끝 거리가 있으면 칼끝이 몸통 표면 안 stabDepth에 오게, 없으면 클립 기준값</summary>
        static float StandStabDistance(GuardAI g, Vector3 seenFrom, bool back = false)
        {
            float d0 = ShadowProtocolStandStabTiming.GuardDistance;
            if (back)
            {
                // 등 뒤 암살: 칼 쥔 손을 당겨 두는 만큼 붙는다. 처음(아직 재지 않았을 때)에도 어림값으로 붙어 선다 — 찌르는 순간 크게 미끄러지지 않게
                var S = CombatSettings.Current;
                // 2026-12-22 7차: 칼이 경비 옆구리로 들어가므로(손목은 골반 앞 · 옆구리 바깥) 칼끝 거리로 설 자리를 정하지 않고 정한 거리에 선다
                return Mathf.Clamp(S.backStabStandDistance, S.backStabMinDistance, d0 + 0.4f);
            }
            if (float.IsNaN(stabReach)) return d0;
            return Mathf.Clamp(stabReach + TorsoRadius(g, seenFrom) - CombatSettings.Current.stabDepth, d0 - 0.2f, d0 + 0.4f);
        }

        /// <summary>경비 몸통 중심(가슴 뼈, 높이는 y에 맞춤)</summary>
        static Vector3 TorsoCenter(GuardAI g, float y)
        {
            Vector3 c = g.Combat != null ? g.Combat.AimCenter(false) : g.transform.position;
            c.y = y;
            return c;
        }

        /// side = 경비 기준 주인공이 설 쪽(없으면 등 뒤). 전투 마무리 찌르기는 옆구리 쪽을 준다.
        System.Collections.IEnumerator GroundAssassinRoutine(GuardAI g, Vector3? side = null)
        {
            Vector3 sideDir = side ?? -g.transform.forward;
            if (hasStandStab)
            {
                // 서서 찌르기(2026-12-03): 처음부터 재생, 한 걸음 들어가며(클립 0~8) 경비 중심 0.67m 뒤로 붙고 13프레임에 찌른다
                // 2026-12-14: 한 번 찌르고 나면 잰 칼끝 거리(stabReach)로 설 자리를 정해 칼끝이 몸통 안 stabDepth에 온다(첫 번째는 찌르는 순간 맞춤)
                Vector3 at = g.transform.position + sideDir * StandStabDistance(g, sideDir, backStabNow && !side.HasValue);
                return AssassinRoutine(g, HAssassinGround, ShadowProtocolStandStabTiming.Speed, ShadowProtocolStandStabTiming.ToImpact, ShadowProtocolStandStabTiming.ToExit, at, 0f, 0f);
            }
            float s = ShadowProtocolAssassinTiming.Speed;
            float impact = ShadowProtocolAssassinTiming.ToImpact(ShadowProtocolAssassinTiming.GroundStartFrame, s);
            float exit = ShadowProtocolAssassinTiming.ToExit(ShadowProtocolAssassinTiming.GroundStartFrame, s);
            Vector3 dest = g.transform.position + sideDir * 0.55f;
            return AssassinRoutine(g, HAssassinGround, s, impact, exit, dest, 0f, ShadowProtocolAssassinTiming.ToProps(ShadowProtocolAssassinTiming.GroundStartFrame, s));
        }

        /// <summary>공중 암살 착지 자리: 경비를 fwd에서 GuardYaw만큼 돌려 눕혔을 때 가슴이 칼끝 아래 오는 곳</summary>
        static Vector3 AirDest(Vector3 guardPos, Vector3 fwd)
        {
            Vector3 gf = Quaternion.AngleAxis(ShadowProtocolAssassinTiming.GuardYaw, Vector3.up) * fwd;
            Vector3 chest = guardPos + Vector3.Cross(Vector3.up, gf) * ShadowProtocolAssassinTiming.GuardChestRight - gf * ShadowProtocolAssassinTiming.GuardChestBack;
            return chest - fwd * ShadowProtocolAssassinTiming.KnifeForward - Vector3.Cross(Vector3.up, fwd) * ShadowProtocolAssassinTiming.KnifeRight;
        }

        static readonly float[] LandingTries = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };

        /// <summary>
        /// 착지 자리가 상자·벽과 겹치지 않는 방향을 고른다. 2026-12-08 플레이 시험: Crate_E1 안에 내려앉아
        /// 조작이 돌아오는 순간 CharacterController가 0.69m 밀어냈다. 경비를 중심으로 배치를 통째로 돌리므로 칼끝-가슴 맞춤은 그대로다.
        /// </summary>
        Vector3 AirLandingDir(Vector3 guardPos, Vector3 fwd)
        {
            var cc = player.GetComponent<CharacterController>();
            if (cc == null) return fwd;
            float r = cc.radius, half = Mathf.Max(0f, cc.height * 0.5f - r);
            foreach (float a in LandingTries)
            {
                Vector3 f = Quaternion.AngleAxis(a, Vector3.up) * fwd;
                Vector3 c = AirDest(guardPos, f) + cc.center + Vector3.up * 0.05f; // 바닥에 닿지 않게 살짝 띄워 잰다
                bool free = true;
                foreach (var col in Physics.OverlapCapsule(c + Vector3.up * half, c - Vector3.up * half, r, ~0, QueryTriggerInteraction.Ignore))
                    if (!IsCharacter(col)) { free = false; break; }
                if (free) return f;
            }
            return fwd;
        }

        /// <summary>
        /// 공중 암살(클립): 도약(48프레임)부터 재생하며 높은 곳에서 포물선으로 뛰어내려 경비를 덮치고 찌른다.
        /// 체공 시간이 낙차에 따라 달라지므로 찌르는 프레임(75)이 착지 순간에 오도록 재생 배율을 맞춘다.
        /// </summary>
        System.Collections.IEnumerator AirAssassinRoutine(GuardAI g, float dur)
        {
            float clipToImpact = (ShadowProtocolAssassinTiming.ImpactFrame - ShadowProtocolAssassinTiming.AirStartFrame) / ShadowProtocolAssassinTiming.Fps;
            float s = clipToImpact / dur;
            float exit = ShadowProtocolAssassinTiming.ToExit(ShadowProtocolAssassinTiming.AirStartFrame, s);
            // 경비를 플레이어 진행 방향(fwd)에서 GuardYaw만큼 돌려 세워 머리·골반이 플레이어에게서 멀리 눕게 하고,
            // 누운 가슴이 칼끝 아래 오는 자리에 플레이어를 내린다(플레이어는 fwd를 본다).
            Vector3 fwd = g.transform.position - transform.position; fwd.y = 0f;
            fwd = AirLandingDir(g.transform.position, fwd.sqrMagnitude > 0.01f ? fwd.normalized : transform.forward);
            g.transform.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(ShadowProtocolAssassinTiming.GuardYaw, Vector3.up) * fwd, Vector3.up);
            Vector3 dest = AirDest(g.transform.position, fwd);
            if (!HasAssassinClip())
                return AssassinRoutine(g, 0, 1f, dur, dur + 0.5f, dest, 0.6f, -1f, fwd);
            return AssassinRoutine(g, HAssassinAir, s, dur, exit, dest, 0.6f, ShadowProtocolAssassinTiming.ToProps(ShadowProtocolAssassinTiming.AirStartFrame, s), fwd);
        }

        /// <summary>암살 공통: 슬로모션·클로즈업, 클립 재생, 목표 지점으로 이동(hop = 포물선 높이), 찌르는 순간 타격, 클립이 끝나면 조작 복귀.
        /// propsAt = 시작부터 칼·주먹을 켤 때까지(초, 음수면 켜지 않음). face = 바라볼 방향(없으면 경비 쪽).</summary>
        bool airShotPending; Vector3 airShotChest, airShotForward;

        System.Collections.IEnumerator AssassinRoutine(GuardAI g, int trigger, float speed, float impact, float exit, Vector3 dest, float hop, float propsAt = -1f, Vector3? face = null)
        {
            InTakedown = true; airShotPending = false;
            bool prevInput = player.InputEnabled;
            player.InputEnabled = false;
            player.MotionLocked = true;
            if (pose != null) { pose.overlaySuppressed = trigger != 0; pose.clipTakedown = trigger != 0 && trigger == HAssassinGround; } // 클립이 자세를 맡는다(없으면 절차적 팔). clipTakedown: 지상만 발 고정을 천천히 놓음
            // 2026-12-14: 서서 찌르기는 칼이 들어갈 자리(몸통, 찌르는 쪽 표면)를 화면 가운데에 두고, 찌를 때 설 자리 기준으로 측면을 잡는다
            bool standStab = trigger != 0 && trigger == HAssassinGround && hasStandStab && hop <= 0f;
            bool backStab = standStab && backStabNow; // 2026-12-22 등 뒤 암살 손맛(붙기 · 앞손 · 즉시 반응 · 피). 전투 마무리 · 공중 암살은 false
            Transform woundBone = null; Vector3 woundLocal = Vector3.zero; Vector3 backStabOut = transform.right; Vector3 flankLocal = Vector3.zero; bool haveFlank = false; // 5차: 피가 튀어나갈 옆구리 바깥 방향 / 6차: 피가 나오는 옆구리 겉(상처 뼈 기준)
            if (standStab)
            {
                Vector3 fromG = dest - g.transform.position; fromG.y = 0f;
                // 2026-12-14 사진 검수: 칼끝 높이는 옆구리(경비 발밑 + stabHeight). 자세 코드가 찌르는 순간 칼끝을 이 높이에, 칼날을 몸통 쪽으로 맞춘다
                Vector3 stabCenter = TorsoCenter(g, g.transform.position.y + CombatSettings.Current.stabHeight);
                Vector3 woundGuess = stabCenter + (fromG.sqrMagnitude > 0.001f ? fromG.normalized * TorsoRadius(g, fromG) : Vector3.zero);
                // 2026-12-21 칼 뽑기: 잠입 중(칼이 아직 칼집에 있다)이면 stabDrawTime 동안 허리 뒤 칼집에서 뽑는다. 전투 마무리는 이미 칼을 들고 있다
                bool draw = stabProps != null && !stabProps.Shown && CombatSettings.Current.stabDrawTime > 0.01f;
                if (draw) propsAt = CombatSettings.Current.stabDrawTime * Mathf.Clamp01(CombatSettings.Current.stabDrawShowAt);
                if (pose != null) pose.BeginStabAim(stabCenter, impact, draw);
                if (pose != null && backStab) pose.BeginStabGrab(g.Combat != null && g.Combat.Pose != null ? g.Combat.Pose : g.GetComponentInChildren<CharacterProceduralPose>());
                // 가까운 화면은 찌르는 순간까지 붙든다(느린 화면 속이라 실제 시간으로는 impact ÷ 배율쯤 — 예전 0.85초는 찌르기 전에 끝나 평소 화면으로 돌아갔다가 다시 잡혔다)
                var ad = ActionDirector.Instance;
                ad.CloseStab = backStab;
                ad.Takedown(player, g, true, woundGuess, dest, impact / Mathf.Max(0.1f, ad.takedownSlowScale) + 0.4f);
            }
            else if (hop > 0f && face.HasValue)
            {
                // 2026-12-21 공중 암살도 주인공 앞쪽 옆 화면: 내려앉을 자리(dest)와 칼이 꽂힐 가슴 자리를 미리 알려 처음부터 그 화면을 잡는다
                Vector3 f0 = face.Value; f0.y = 0f; f0 = f0.sqrMagnitude > 0.001f ? f0.normalized : transform.forward;
                Vector3 chest = dest + f0 * ShadowProtocolAssassinTiming.KnifeForward + Vector3.Cross(Vector3.up, f0) * ShadowProtocolAssassinTiming.KnifeRight + Vector3.up * 0.2f;
                // 2026-12-21 4차: 뛰는 동안은 발판이 화면과 주인공 사이를 막았다(통과 점검 「카메라가 벽 뒤」 25틱) → 처음엔 예전 화면, 내려온 뒤에 앞쪽 옆 화면
                // 2026-12-22: 예전 화면은 두 사람 가운데 2m 옆이라 뛰어내리는 주인공이 화면 밖이었다(컨테이너만 찍힘)
                // → 뛰는 자리 · 내려앉을 자리 · 경비가 한 화면에 드는 먼 자리를 고른다(가리는 물건 · 역광을 점수로). 못 고르면 예전 화면
                var adWide = ActionDirector.Instance;
                if (!adWide.AirShot(player, g, transform.position, dest, adWide.takedownSlowSeconds + impact + 0.4f)) adWide.Takedown(player, g, trigger != 0);
                airShotPending = true; airShotChest = chest; airShotForward = f0;
            }
            else ActionDirector.Instance.Takedown(player, g, trigger != 0);
            if (trigger != 0 && assassinAnim != null)
            {
                assassinAnim.SetFloat(HAssassinSpeed, speed);
                // 2026-12-08 동작 검수: 애니메이터의 Any State 전환(0.05초)으로 들어가면 웅크린 자세 → 선 자세(지상), 웅크림 → 도약(공중)이
                // 한두 프레임에 바뀌어 튀었다 → 상태 이름(트리거와 같음)으로 직접 크로스페이드(지상 0.2초, 공중 0.12초), 시작 지점은 같게
                if (assassinAnim.HasState(0, trigger))
                {
                    bool ground = trigger == HAssassinGround;
                    float off = ground ? (hasStandStab ? 0f : ShadowProtocolAssassinTiming.GroundStartFrame / ShadowProtocolAssassinTiming.Fps)
                                       : ShadowProtocolAssassinTiming.AirStartFrame / ShadowProtocolAssassinTiming.Fps;
                    // 끌기 27차: 깊게 웅크린 자세(골반 0.39m)에서 선 찌르기(약 1.0m)로 0.2초 만에 넘어가면 골반이 첫 프레임부터 초속 3~5m로
                    // 솟아(크로스페이드 가중치는 직선이라 속도가 계단처럼 뜀) 제압 시작 F32에 몸통 전체가 10cm/프레임² 튀었다
                    // → 웅크린 만큼 크로스페이드를 길게(최대 groundAssassinCrouchFade초). 찌르는 13프레임(0.43초) 전에 다 넘어간다.
                    float cr = hasCrouchParam ? Mathf.Clamp01(assassinAnim.GetFloat(HCrouchParam)) : 0f;
                    float fade = ground ? Mathf.Lerp(0.2f, groundAssassinCrouchFade, cr) : 0.12f;
                    // 크로스페이드 가중치는 직선이라 첫 프레임부터 골반이 초속 1.5m로 솟고, 고정된 발 위로 다리가 초당 400~600° 펴지며 튀었다(끌기 27차 F32)
                    // → 지상은 처음 assassinEaseIn초 동안 애니메이터 속도를 0.15→1로 부드럽게(SmoothStep) 올려 크로스페이드가 천천히 출발하게 한다
                    //   (시작 0.15, 찌르는 프레임이 약 0.05초 늦음). 시작 지점을 그만큼 앞당겨 메우거나 공중에도 쓰면 오히려 튐이 늘었다(공중 뼈 튐 20→46프레임, 28·29차).
                    bool ease = ground && assassinEaseIn > 0f;
                    assassinAnim.CrossFadeInFixedTime(trigger, fade, 0, off);
                    if (anim != null) anim.HoldCrouchUntil = Time.time + fade + (ease ? assassinEaseIn * 0.4f : 0f); // 서서히 출발하는 만큼 늦게 끝남
                    if (ease) { assassinEase = true; assassinAnim.speed = AssassinEaseStart; }
                }
                else assassinAnim.SetTrigger(trigger);
            }
            else if (pose != null) { pose.assassinReach = impact; pose.PlayAssassinate(g); }

            var cc = player.GetComponent<CharacterController>();
            bool ccWas = cc != null && cc.enabled;
            if (cc != null) cc.enabled = false; // 난간·상자를 넘어 내려간다
            Vector3 start = transform.position;
            Quaternion startRot = transform.rotation;
            // 지상: 목적지 높이를 바닥에 맞춘다. dest는 경비 루트(길찾기 높이, 바닥보다 4cm 위) 기준이라 플레이어가 떠 있다가
            // 끝나는 순간 한 프레임에 떨어져 다리가 튀었다(끌기 10차 F183→F184 0.08→0.04) → 출발점과 목적지 바닥 높이 차이만큼만 옮긴다
            if (hop <= 0f)
            {
                float fd = FloorY(dest, g), fs = FloorY(start, g);
                dest.y = start.y + (float.IsNaN(fd) || float.IsNaN(fs) ? 0f : fd - fs);
            }
            // 몸 돌리기: 찌르기 전 turnTime초에 걸쳐(처음·끝 부드럽게) 경비 쪽으로. 한 프레임에 돌리면 몸 전체가 튀었다(2026-12-08 4차)
            float turnTime = Mathf.Min(0.25f, impact * 0.6f);
            float t = 0f;
            while (t < impact && g != null)
            {
                t += Time.deltaTime;
                if (assassinEase && assassinAnim != null)
                {
                    float e = Mathf.Clamp01(t / assassinEaseIn);
                    assassinAnim.speed = Mathf.Lerp(AssassinEaseStart, 1f, e * e * (3f - 2f * e));
                    if (e >= 1f) { assassinAnim.speed = 1f; assassinEase = false; }
                }
                if (propsAt >= 0f && t >= propsAt) ShowStabProps(true);
                float k = Mathf.Clamp01(t / impact);
                transform.position = hop > 0f ? AirArc(start, dest, k) : Vector3.Lerp(start, dest, Mathf.SmoothStep(0f, 1f, k));
                if (airShotPending && transform.position.y - dest.y < CombatSettings.Current.stabFaceAirSwitchHeight)
                {
                    airShotPending = false;
                    var adAir = ActionDirector.Instance;
                    adAir.FaceShotNow(g, airShotChest, dest, Mathf.Max(0f, impact - t) / Mathf.Max(0.1f, adAir.takedownSlowScale) + 0.4f, CombatSettings.Current.stabFaceHeightAir, true, airShotForward);
                }
                Vector3 look = face ?? g.transform.position - transform.position; look.y = 0f;
                if (look.sqrMagnitude > 0.001f)
                {
                    float turnK = turnTime > 0.001f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / turnTime)) : 1f;
                    transform.rotation = Quaternion.Slerp(startRot, Quaternion.LookRotation(look.normalized, Vector3.up), turnK);
                }
                yield return null;
            }
            if (assassinEase && assassinAnim != null) { assassinAnim.speed = 1f; assassinEase = false; }
            transform.position = dest;
            if (propsAt >= 0f) ShowStabProps(true);

            // ---- 2026-12-14 찌르는 느낌: 칼끝을 몸에 맞춘다 ----
            // 서서 찌르기: 찌르는 순간 칼끝이 몸통 표면에서 stabDepth 안쪽에 오도록 주인공을 앞뒤(와 조금 좌우)로 옮긴다(세 프레임에 나눠, 최대 stabAlignMax).
            // 잰 칼끝 거리는 기억해 다음부터는 처음부터 맞는 자리에 선다.
            var CS = CombatSettings.Current;
            Vector3 knifeTip = Vector3.zero, bladeDir = transform.forward;
            bool haveTip = g != null && stabProps != null && stabProps.Shown && stabProps.KnifeTip(out knifeTip, out bladeDir);
            if (haveTip && standStab)
            {
                Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 rightDir = Vector3.Cross(Vector3.up, fwd);
                Vector3 reach = knifeTip - transform.position; reach.y = 0f;
                float reachF = Vector3.Dot(reach, fwd);
                if (reachF > 0.2f && reachF < 1.2f) { if (backStab) stabReachBack = reachF; else stabReach = reachF; } // 말이 되는 값만 기억
                Vector3 to = TorsoCenter(g, knifeTip.y) - knifeTip;
                if (to.magnitude < 0.7f)
                {
                    float radius = TorsoRadius(g, -fwd);
                    float gapF = Mathf.Clamp(Vector3.Dot(to, fwd) - (radius - CS.stabDepth), -CS.stabAlignMax, CS.stabAlignMax);
                    if (backStab)
                    {
                        // 몸이 겹치지 않게: 중심 사이가 backStabMinDistance보다 가까워지지는 않는다
                        Vector3 gd = g.transform.position - transform.position; gd.y = 0f;
                        gapF = Mathf.Min(gapF, Mathf.Max(0f, Vector3.Dot(gd, fwd) - CS.backStabMinDistance));
                    }
                    float lat = Vector3.Dot(to, rightDir);
                    float gapR = Mathf.Abs(lat) > 0.06f ? Mathf.Clamp(lat - Mathf.Sign(lat) * 0.06f, -0.12f, 0.12f) : 0f; // 칼끝이 몸통 가운데 6cm 안이면 그대로
                    Vector3 shift = fwd * gapF + rightDir * gapR;
                    if (backStab)
                    {
                        // 7차: 칼은 옆구리로 비스듬히 들어간다 → 칼끝이 몸통 겉(그 방향 반지름 − stabDepth) 밖일 때만, 모자란 만큼 몸통 중심 쪽으로 옮긴다(안이면 그대로)
                        Vector3 off = knifeTip - TorsoCenter(g, knifeTip.y); off.y = 0f;
                        float outside = off.magnitude - (TorsoRadius(g, off) - CS.stabDepth);
                        shift = outside > 0f && off.sqrMagnitude > 1e-6f ? Vector3.ClampMagnitude(-off.normalized * outside, CS.stabAlignMax) : Vector3.zero;
                        Vector3 gd = g.transform.position - transform.position; gd.y = 0f;
                        float room = Mathf.Max(0f, Vector3.Dot(gd, fwd) - CS.backStabMinDistance); // 몸이 겹치지 않게
                        float sf = Vector3.Dot(shift, fwd); if (sf > room) shift -= fwd * (sf - room);
                        gapF = Vector3.Dot(shift, fwd); gapR = Vector3.Dot(shift, rightDir);
                    }
                    Debug.Log($"[ShadowProtocol] 찌르기 맞춤: 칼끝 거리 {reachF:0.00}m, 칼끝→몸통 중심 앞 {Vector3.Dot(to, fwd):0.00}m 옆 {lat:0.00}m, 겉면 반지름 {radius:0.00}m, 옮김 앞 {gapF:0.00} 옆 {gapR:0.00}");
                    if (shift.magnitude > 0.015f)
                    {
                        Vector3 p0 = transform.position;
                        const float alignTime = 0.05f;
                        for (float at = 0f; at < alignTime && g != null; )
                        {
                            at += Time.unscaledDeltaTime; // 느린 화면 속이라 실제 시간으로(약 세 프레임)
                            transform.position = p0 + shift * Mathf.Clamp01(at / alignTime);
                            yield return null;
                        }
                        transform.position = p0 + shift;
                        dest = transform.position;
                        stabProps.KnifeTip(out knifeTip, out bladeDir);
                    }
                }
            }
            if (cc != null) cc.enabled = ccWas;

            var am = AudioManager.Instance;
            if (am != null && g != null) am.PlayAt(am.knockout, g.transform.position + Vector3.up, 1f, 1.5f, 14f);
            if (g != null) VarcoSound.PlayAtDelayed("body_fall", g.transform.position, 0.7f, 0.7f, 1f, 10f);
            ActionDirector.Instance.Impact(hop > 0f ? 0.7f : CS.shakeStab); // 2026-12-25 3차 2번: 공중 1.3 → 0.7
            FlushKillCount(); // 칼이 들어간 순간(칼끝 맞춤 뒤, 피와 같은 프레임)에 죽임 수를 올린다
            // 상처 자리: 칼끝(몸통 밖이면 몸통 표면으로 당김). 칼이 없으면 오른손
            Vector3 wound = Vector3.zero;
            bool haveWound = false;
            if (g != null && haveTip)
            {
                wound = knifeTip;
                if (hop <= 0f)
                {
                    Vector3 c = TorsoCenter(g, knifeTip.y), off = knifeTip - c;
                    float r = TorsoRadius(g, off);
                    if (off.magnitude > r) wound = c + off.normalized * r;
                }
                haveWound = true;
            }
            // 찌르는 순간: 긴 시간 멈춤 → 느린 화면, 가까운 화면을 상처에 붙들고, 경비는 상처를 움켜쥔다
            ActionDirector.Instance.HitStop(CS.stabHitStop, CS.hitStopScale);
            ActionDirector.Instance.SlowMo(CS.stabSlowScale, CS.stabHitStop + CS.stabSlowSeconds);
            // 2026-12-15: 전투 마무리 찌르기(E)도 탈이 보이는 앞쪽 자리를 고른다 — 예전엔 등 뒤 암살(standStab)만 골라 마무리 찌르기는 늘 어깨 뒤(뒤통수) 화면이었다
            if (haveWound && g != null) ActionDirector.Instance.HoldTakedownShot(CS.stabHitStop + CS.stabSlowSeconds + 0.35f, wound, transform.position, g.transform.position);
            else ActionDirector.Instance.HoldTakedownShot(CS.stabHitStop + CS.stabSlowSeconds + 0.35f, haveWound && hop <= 0f ? wound : (Vector3?)null);
            if (g != null) GuardCombat.Intimidate(g.transform.position, true); // 2026-12-16 위압감: 보던 동료들이 움찔 물러선다
            if (g != null && hop <= 0f)
            {
                var gPose = g.Combat != null ? g.Combat.Pose : g.GetComponentInChildren<CharacterProceduralPose>();
                if (gPose != null) gPose.Wound(haveWound ? wound : g.transform.position + Vector3.up * 1.1f, transform.forward, false, backStab);
            }
            if (g != null)
            {
                // 칼끝(로봇 오른손: 75프레임에 상대를 바닥에 누르고 찌르는 자리) 조금 위에서 작은 피 튀김(설정에서 끌 수 있음).
                // 카메라 쪽 위로 튀게 해 로봇 몸에 가리지 않게 한다.
                Transform hand = assassinAnim != null && assassinAnim.isHuman ? assassinAnim.GetBoneTransform(HumanBodyBones.RightHand) : null;
                Vector3 at = (hand != null ? hand.position : g.transform.position + Vector3.up * 1.0f) + Vector3.up * (hop > 0f ? 0.25f : 0.03f); // 공중: 바닥에 누른 자리 조금 위, 지상: 등 가슴 높이 칼끝
                if (haveWound) at = wound + Vector3.up * (hop > 0f ? 0.2f : 0.02f); // 2026-12-14: 실제 칼끝·상처 자리에서
                Vector3 toCam = Camera.main != null ? Camera.main.transform.position - at : -transform.forward;
                toCam.y = 0f;
                // 2026-12-21 가는 물줄기: 카메라 쪽으로 쏘면 조각이 점으로 보인다 → 화면을 가로지르게(카메라에서 본 옆, 주인공 몸 반대쪽) 위로 비스듬히, 칼이 들어온 쪽으로 조금 되뿜는다
                Vector3 camSide = Vector3.Cross(Vector3.up, toCam.sqrMagnitude > 0.001f ? toCam.normalized : transform.right);
                if (Vector3.Dot(camSide, -transform.forward) < 0f) camSide = -camSide; // 되뿜는 방향과 화면에서 같은 쪽으로
                Vector3 sprayDir = hop > 0f ? camSide * 0.8f + Vector3.up * 0.9f : camSide * 0.55f - transform.forward * 0.5f + Vector3.up * 0.6f;
                // 2026-12-22 5차(실행 163934 사진: 붉은 방울이 주인공 도포 가슴 앞에 떠 보임): 등 뒤 암살은 주인공 쪽(뒤)으로 되뿜지 않는다.
                // 상처(옆구리 뒤)에서 그 옆구리 바깥으로 튀어나와, 조금 경비 앞쪽 · 아래로 떨어진다. 주인공 몸에 들어온 방울은 BloodFx.AvoidBody가 지운다
                Vector3 bloodOut = transform.right;
                if (backStab)
                {
                    Vector3 gc0 = TorsoCenter(g, at.y);
                    float lat0 = Vector3.Dot(at - gc0, transform.right);
                    bloodOut = transform.right * (lat0 < -0.01f ? -1f : 1f); backStabOut = bloodOut;
                    // 10차(실행 192542 · 194706 비교): 칼 든 손이 앞 · 바깥으로 옮겨져 피 길에 들어왔다 → 손 반대쪽(경비 앞쪽)으로 더 튀게
                    sprayDir = transform.forward * CS.backStabBloodDir.x + bloodOut * CS.backStabBloodDir.y + Vector3.up * CS.backStabBloodDir.z;
                    // 2026-12-22 6차(실행 171648 사진: 피 덩이가 주인공 도포 허리 앞에 그려짐): 상처는 경비 등 = 두 몸 사이 틈이라, 거기서 나온 방울이 카메라에서 주인공 앞에 보였다
                    // → 피가 나오는 자리를 경비 옆구리 겉(가슴 중심에서 옆 반지름, 상처 높이)으로 옮긴다. 옷 얼룩은 실제 상처 자리 그대로
                    Vector3 flank = gc0 + bloodOut * (TorsoRadius(g, bloodOut) * CS.backStabBloodFlank) - transform.forward * 0.04f; flank.y = at.y;
                    // 7차(실행 173313 게임 화면: 피 덩이가 주인공 도포 허리 앞에 그려짐): 게임 카메라 → 피 자리 선이 주인공 몸(발밑 축에서 0.3m 안)을 지나면
                    // 카메라에서 주인공 몸 너머라 도포와 겹쳐 보인다 → 경비 옆구리를 따라 앞쪽(경비 배 쪽)으로 옮기고, 경비 앞쪽으로 더 뿜는다
                    var camB = Camera.main;
                    if (camB != null)
                    {
                        Vector3 cp = camB.transform.position; cp.y = flank.y;
                        Vector3 o = transform.position; o.y = flank.y;
                        Vector3 dl = flank - cp; float tl = dl.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(o - cp, dl) / dl.sqrMagnitude) : 1f;
                        if (tl < 0.97f && (cp + dl * tl - o).magnitude < 0.3f)
                        {
                            flank += transform.forward * 0.17f;
                            sprayDir = transform.forward * CS.backStabBloodFrontDir.x + bloodOut * CS.backStabBloodFrontDir.y + Vector3.up * CS.backStabBloodFrontDir.z;
                        }
                    }
                    at = flank;
                    BloodFx.AvoidBody(transform, CS.backStabBloodAvoidRadius, CS.stabHitStop + CS.stabSlowSeconds + 2.5f);
                }
                BloodFx.ClearCoat();
                BloodFx.Spray(at, sprayDir);
                // 옷 얼룩: 상처 자리에 번진다(가슴 뼈를 따라간다)
                var ga = g.GetComponentInChildren<Animator>();
                Transform gChest = ga != null && ga.isHuman ? (ga.GetBoneTransform(HumanBodyBones.Chest) ?? ga.GetBoneTransform(HumanBodyBones.Spine)) : null;
                if (haveWound && gChest != null) BloodFx.Stain(gChest, wound, hop > 0f ? Vector3.down : transform.forward, backStab ? CS.backStabStain : 0.26f);
                // 2026-12-22 등 뒤 암살: 피 조각은 게임 시간으로 움직여, 정지(배율 0.03) · 느린 화면 동안 상처에 붙어 있어 안 보였다(평가 3차 「찌르는 순간과 직후에 피가 안 보인다」)
                // → 그동안만 실제 시간으로 날게 하고, 찌르는 순간 실제 시간으로 짧게 이어 뿜는다
                if (backStab)
                {
                    if (haveWound && gChest != null) { woundBone = gChest; woundLocal = gChest.InverseTransformPoint(wound); flankLocal = gChest.InverseTransformPoint(at); haveFlank = true; }
                    BloodFx.BackStab(at, sprayDir, CS.stabHitStop + CS.stabSlowSeconds, CS.backStabSpurts, CS.backStabSpurtGap, CS.backStabFloorMark, CS.backStabFloorMarkSmall);
                }
            }

            float rest = Mathf.Max(0.2f, exit - impact);
            // 2026-12-25 Fable 2차 6번 「연출 2.5초 이내」: 덮치기(공중)는 찌른 뒤 일어나는 동작까지 게임 시간 2.62초(실제 시간은 멈춤 · 느린 화면 0.6초가 더해 약 3.1초)였다
            // → 찌른 뒤 남은 몫을 AirRestScale만큼만 기다리고 조작을 돌려준다(실제 시간 약 2.4초). 지상 암살(hop 0)은 그대로
            if (hop > 0f) rest = Mathf.Max(0.2f, rest * AirRestScale);
            if (backStab && woundBone != null)
            {
                // 칼을 뺄 때(클립 WithdrawFrame) 상처에서 한 번 더 조금 흐른다. 2026-12-27 10차: 예전 0.72(46프레임 클립의 30)는 새 클립(69프레임)에서 44(눕히는 중)였다
                const float withdraw01 = (ShadowProtocolStandStabTiming.WithdrawFrame - ShadowProtocolStandStabTiming.ImpactFrame) / (ShadowProtocolStandStabTiming.ExitFrame - ShadowProtocolStandStabTiming.ImpactFrame);
                yield return new WaitForSeconds(rest * withdraw01);
                if (woundBone != null) BloodFx.Hit(woundBone.TransformPoint(haveFlank ? flankLocal : woundLocal), backStabOut * 0.7f + transform.forward * 0.1f - Vector3.up * 0.15f); // 5차: 주인공 쪽(뒤)이 아니라 옆구리 바깥 · 아래로
                // 빠져나온 칼날에 피가 묻어 있다(칼을 집어넣을 때 지운다)
                if (stabProps != null && stabProps.Shown && stabProps.KnifeTip(out Vector3 coatTip, out Vector3 coatDir))
                    BloodFx.Coat(stabProps.transform, coatTip, coatDir, Mathf.Clamp(stabProps.BladeLength * 0.7f, 0.05f, 0.16f));
                rest *= 1f - withdraw01;
            }
            yield return new WaitForSeconds(rest);
            if (backStab) ActionDirector.Instance.CloseStab = false;
            ShowStabProps(false);
            BloodFx.ClearCoat();
            if (pose != null) { pose.overlaySuppressed = false; pose.clipTakedown = false; pose.EndStabAim(); }
            player.MotionLocked = false;
            player.ResetMotion();
            if (GameManager.GameplayActive) player.InputEnabled = prevInput;
            SetGuardAnimSpeed(g, 1f);
            InTakedown = false;
        }

        /// <summary>그 자리 바닥 높이(트리거·플레이어·경비 제외, 못 찾으면 NaN)</summary>
        float FloorY(Vector3 at, GuardAI g)
        {
            var hits = Physics.RaycastAll(at + Vector3.up * 0.6f, Vector3.down, 1.6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform) || (g != null && h.collider.transform.IsChildOf(g.transform))) continue;
                if (h.point.y > best) best = h.point.y;
            }
            return best > float.NegativeInfinity ? best : float.NaN;
        }

        static void SetGuardAnimSpeed(GuardAI g, float s)
        {
            var a = g != null ? g.GetComponentInChildren<Animator>() : null;
            if (a != null) a.speed = s;
        }

        void ShowStabProps(bool on) { if (stabProps != null) stabProps.Show(on); }

        // ---------------- 끌기 ----------------

        public bool ToggleDrag()
        {
            if (Dragging != null)
            {
                // 2026-12-25 Fable 2차 8번 「시체를 바다에 숨기면 확인 실패」: 놓는 자리(몸 · 몸 너머 0.6m) 아래 1m 안에 바닥이 없으면(부두 끝 너머) 바다에 빠뜨린다
                if (OverWater(Dragging)) StartCoroutine(SinkBody(Dragging));
                Dragging.BeingDragged = false;
                if (dragPose != null) dragPose.dragHeld = false;
                if (myPose != null) myPose.dragging = false;
                player.FaceDirection = null;
                player.FaceTurnSpeedOverride = 0f;
                dragPose = null;
                Debug.Log($"[ShadowProtocol] 기절체 내려놓음: {Dragging.name} ({Dragging.transform.position.x:0.0}, {Dragging.transform.position.z:0.0})");
                Dragging = null;
                player.SpeedMultiplier = 1f;
                player.BlockRun = false;
                return true;
            }
            UpdateTakedownTarget();
            if (DragCandidate == null) return false;
            Dragging = DragCandidate;
            Dragging.BeingDragged = true;
            dragPose = Dragging.GetComponentInChildren<CharacterProceduralPose>();
            dragAdj = 0f; dragGripDrop = 0f;
            if (myPose == null) myPose = GetComponentInChildren<CharacterProceduralPose>();
            player.SpeedMultiplier = dragSpeedMultiplier;
            player.BlockRun = true;
            return true;
        }

        /// <summary>끌던 몸 · 주인공 가까이(1.6m 안)에 부두 끝(아래 4m 안에 아무 바닥도 없음 = 바다)이 있나. 있으면 그쪽 방향을 seaDir에.
        /// 2026-12-25 시험: 끌면 몸이 주인공 뒤(육지 쪽)에 있어 「몸 · 몸 너머 0.6m」만 보면 부두 끝에서 놓아도 빠지지 않았다(빠짐 0) → 둘레를 본다. 컨테이너 위 끝은 아래에 땅이 있어 빠지지 않는다</summary>
        bool OverWater(GuardAI body) => SeaNear(body, out seaDir);
        Vector3 seaDir;
        bool SeaNear(GuardAI body, out Vector3 dir)
        {
            dir = Vector3.zero;
            if (body.transform.position.y > 1f || FindAnyObjectByType<UnityEngine.Rendering.HighDefinition.WaterSurface>() == null) return false;
            foreach (Vector3 c in new[] { body.transform.position, transform.position })
                for (int r = 1; r <= 4; r++)
                    for (int a = 0; a < 16; a++)
                    {
                        Vector3 d = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward, p = c + d * (0.4f * r);
                        bool floor = false;
                        foreach (var h in Physics.RaycastAll(p + Vector3.up * 1f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
                            if (!h.collider.isTrigger && !h.collider.transform.IsChildOf(transform) && !h.collider.transform.IsChildOf(body.transform)) { floor = true; break; }
                        if (!floor) { dir = d; return true; }
                    }
            return false;
        }

        public static int Sunk; // 시험 기록용
        /// <summary>몸을 부두 너머로 밀어 수면 아래로 1.2초에 걸쳐 가라앉힌다. 그 뒤 동료가 못 본다(GuardAI.Sunk → BodyHidden)</summary>
        System.Collections.IEnumerator SinkBody(GuardAI body)
        {
            Sunk++;
            body.Sunk = true;
            Transform t = body.transform;
            var water = FindAnyObjectByType<UnityEngine.Rendering.HighDefinition.WaterSurface>();
            float waterY = water != null ? water.transform.position.y : t.position.y - 1.5f;
            Vector3 away = seaDir.sqrMagnitude > 0.01f ? seaDir : t.position - transform.position; away.y = 0f; away = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
            // 바다 쪽 부두 끝 너머 1m까지 밀어낸 뒤 가라앉힌다
            Vector3 edge = t.position;
            for (int i = 1; i <= 10; i++) { Vector3 p = t.position + away * (0.3f * i); if (!Physics.Raycast(p + Vector3.up, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore)) { edge = p; break; } }
            Vector3 from = t.position, to = edge + away * 1.0f; to.y = waterY - 1.1f;
            VarcoSound.PlayAtDelayed("body_fall", from, 0.35f, 0.6f, 0.7f, 14f);
            for (float k = 0f; k < 1f; k += Time.deltaTime / 1.2f)
            {
                Vector3 p = Vector3.Lerp(from, to, k); p.y = Mathf.Lerp(from.y, to.y, k * k);
                t.position = p;
                yield return null;
            }
            t.position = to;
            Debug.Log($"[ShadowProtocol] 몸을 바다에 빠뜨림: {body.name} 수면 {waterY:0.00} → {to.y:0.00}");
        }

        void UpdateDrag()
        {
            if (Dragging == null) return;
            if (!Dragging.IsKnockedOut) { ToggleDrag(); return; }
            // 2026-12-08: 몸을 보고 뒷걸음으로 끌며, 두 손이 경비 옷깃(목 뿌리)을 쥔다. 경비는 골반을 바닥에 둔 채 상체를 들어 목 뿌리가 잡는 점에 온다
            // (CharacterProceduralPose.GuardDragLift·ApplyDragPose). 여기서는 잡는 점과 경비 루트 자리·방향을 정한다.
            Transform gt = Dragging.transform;
            bool info = dragPose != null && dragPose.dragInfo;
            Vector3 hipsLocal = info ? dragPose.dragHipsLocal : Vector3.zero;
            Vector3 hipsW = gt.TransformPoint(hipsLocal);
            Vector3 to = hipsW - transform.position; to.y = 0f;
            Vector3 dir = to.sqrMagnitude > 0.01f ? to.normalized : -transform.forward; // 몸은 끈에 매달린 듯 플레이어 뒤를 따라 돈다
            player.FaceDirection = dir;
            player.FaceTurnSpeedOverride = dragTurnSpeed;
            float floorY = transform.position.y;
            Vector3 hold = transform.position + dir * dragReach; hold.y = floorY + dragHoldHeight;
            float L = info ? dragPose.dragTorsoLen : 0.5f;
            float hipsH = Mathf.Max(0.05f, hipsLocal.y);
            float dy = hold.y - (floorY + hipsH);
            float horiz = Mathf.Sqrt(Mathf.Max(L * L - dy * dy, 0.04f));
            Vector3 hipsT = hold + dir * horiz; // 골반은 잡는 점에서 상체 길이만큼 더 멀리(상체가 비스듬히 들림)
            Quaternion rotT = Quaternion.LookRotation(-dir, Vector3.up); // 골반→목이 플레이어 쪽을 향하게
            if (info && dragPose.dragTorsoDirLocal.sqrMagnitude > 1e-4f)
                rotT *= Quaternion.Inverse(Quaternion.LookRotation(dragPose.dragTorsoDirLocal.normalized, Vector3.up));
            if (dragPose != null) dragAdj = Mathf.Clamp(dragAdj + Vector3.Dot(dragPose.dragNeckErr, dir) * (8f * Time.deltaTime), -0.4f, 0.4f);
            Vector3 rootT = hipsT - rotT * hipsLocal + dir * dragAdj;
            rootT.y = floorY;
            // 2026-12-27 죽은 경비 공중에 뜸: 예전엔 1m 위에서 쏜 첫 맞은 점이라 탁자 · 상자 윗면(1m 아래)을 바닥으로 잡아 끌린 몸이 그 위에 떴고,
            // 맞은 것이 주인공 · 다른 몸이면 바닥을 못 찾았다 → 주인공 바닥 0.6m 위(문턱 · 계단 한 칸은 넘고 탁자 윗면 아래)에서 쏴 인물을 뺀 가장 높은 곳
            float bestY = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(rootT + Vector3.up * 0.6f, Vector3.down, 2.1f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform.IsChildOf(gt) || hit.collider.GetComponentInParent<GuardAI>() != null) continue;
                if (hit.point.y > bestY) bestY = hit.point.y;
            }
            if (bestY > float.NegativeInfinity) rootT.y = bestY;
            // 따라오는 빠르기: 10/s는 걷는 동안(0.94m/s) 몸이 약 9cm 뒤처져 목이 잡는 점보다 11cm 낮게 끌렸다(끌기 3차) → 25/s
            float k = 1f - Mathf.Exp(-25f * Time.deltaTime);
            gt.rotation = Quaternion.Slerp(gt.rotation, rotT, k);
            gt.position = Vector3.Lerp(gt.position, rootT, k);
            if (dragPose != null) { dragPose.dragHeld = true; dragPose.dragHold = hold; }
            // 손은 경비 목 높이까지 따라 내려간다(경비 상체가 잡는 점까지 다 들리지 않은 만큼, 지난 프레임 값을 부드럽게)
            float drop = dragPose != null ? Mathf.Clamp(dragPose.dragNeckErr.y, 0f, 0.25f) : 0f;
            dragGripDrop = Mathf.Lerp(dragGripDrop, drop, 1f - Mathf.Exp(-12f * Time.deltaTime));
            if (myPose != null) { myPose.dragging = true; myPose.dragHold = hold - Vector3.up * dragGripDrop; }
        }
    }
}

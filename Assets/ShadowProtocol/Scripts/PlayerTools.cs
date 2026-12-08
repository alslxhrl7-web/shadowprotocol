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
        public int startThrowables = 1;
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
        public float dragDistance = 1.15f;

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
            if (combat.InCombat) { Aiming = false; ShowArc(false); UpdatePendingThrow(); return; }

            UpdatePickups();
            UpdatePendingThrow();
            UpdateDrag();
            UpdateTakedownTarget();

            bool userInput = !player.UseVirtualInput;
            if (userInput)
            {
                Aiming = Input.GetMouseButton(1) && kinds.Count > 0 && Dragging == null;
                if (Aiming) ComputeAim();
                if (Aiming && Input.GetMouseButtonDown(0) && AimValid) ThrowAt(AimPoint);
                else if (Input.GetKeyDown(KeyCode.G) && kinds.Count > 0 && Dragging == null)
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
                if (pendingRelease < 0f) player.FaceDirection = null;
                ShowArc(false);
            }

            // 안내 문구(우선순위: 내려놓기 > 제압 > 끌기)
            if (Dragging != null) Prompt = "[F] 내려놓기";
            else if (TakedownTarget != null) Prompt = "[E] 암살";
            else if (AirTarget != null) Prompt = "[E] 공중 암살";
            else if (DragCandidate != null) Prompt = "[F] 기절한 경비 끌기";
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
        /// <summary>높은 곳에서 덮칠 수 있는 경비(캣워크·상자 위 → 아래)</summary>
        public GuardAI AirTarget { get; private set; }

        static readonly int HAssassinGround = Animator.StringToHash("AssassinGround");
        static readonly int HAssassinAir = Animator.StringToHash("AssassinAir");
        static readonly int HAssassinSpeed = Animator.StringToHash("AssassinSpeed");
        static readonly int HAssassinStand = Animator.StringToHash("AssassinStand");
        Animator assassinAnim;
        StabProps stabProps;
        bool assassinChecked, hasAssassinClip, hasStandStab;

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
                if (m > airMaxHorizontal || m >= bestAir) continue;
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
                    if (m < 1.8f && m < bestBody) { bestBody = m; DragCandidate = g; }
                }
                else if (m < best && g.CanBeTakenDownBy(player))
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
            if (f.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
            // 판정(기절)은 바로, 쓰러지는 모습은 찌르는 순간에 맞춘다
            if (air)
            {
                // 쓰러짐 클립은 가슴이 바닥에 닿기까지 1초 → 칼 꽂는 순간(착지)에 가슴이 바닥에 오게
                // 체공이 길면 늦게 시작, 짧으면 바로 시작하고 빨리 재생(AssassinRoutine 끝에 1로 되돌림)
                float dur = AirDuration(-(g.transform.position.y - transform.position.y));
                g.FallDelay = Mathf.Max(0f, dur - ShadowProtocolAssassinTiming.GuardFallToChestDown);
                SetGuardAnimSpeed(g, Mathf.Max(1f, ShadowProtocolAssassinTiming.GuardFallToChestDown / dur));
                g.KnockOut(); StartCoroutine(AirAssassinRoutine(g, dur));
            }
            else if (HasAssassinClip())
            {
                g.FallDelay = hasStandStab ? ShadowProtocolStandStabTiming.ToImpact + 0.15f // 찔린 뒤 잠깐 붙잡혀 있다가 쓰러짐
                    : ShadowProtocolAssassinTiming.ToImpact(ShadowProtocolAssassinTiming.GroundStartFrame, ShadowProtocolAssassinTiming.Speed);
                g.KnockOut(); StartCoroutine(GroundAssassinRoutine(g));
            }
            else { g.FallDelay = TakedownDashTime + 0.06f; g.KnockOut(); StartCoroutine(TakedownRoutine(g)); }
            NoiseSystem.Emit(g.transform.position, takedownNoise, g.gameObject);
            if (GameManager.Instance != null) GameManager.Instance.RegisterKnockout();
            Debug.Log($"[ShadowProtocol] 제압: {g.name} ({g.transform.position.x:0.0}, {g.transform.position.z:0.0})");
            TakedownTarget = null;
            return true;
        }

        const float TakedownDashTime = 0.2f;
        public bool InTakedown { get; private set; }

        /// <summary>
        /// 암살 연출(어쌔신 크리드 참고): 슬로모션·측면 클로즈업 속에서 경비 등 뒤로 짧게 돌진 →
        /// 내려치는 순간 타격음·화면 흔들림, 경비가 쓰러진다. 그동안 조작은 잠근다.
        /// </summary>
        System.Collections.IEnumerator TakedownRoutine(GuardAI g)
        {
            InTakedown = true;
            bool prevInput = player.InputEnabled;
            player.InputEnabled = false;
            ActionDirector.Instance.Takedown(player, g);
            // AC3식: 돌진하며 왼손으로 입·어깨를 덮어 잡고, 붙는 순간 오른손으로 목덜미를 찌른다(손 IK)
            if (pose != null) { pose.assassinReach = TakedownDashTime; pose.PlayAssassinate(g); }

            var cc = player.GetComponent<CharacterController>();
            Vector3 start = transform.position;
            Vector3 gb = g.transform.position - g.transform.forward * 0.42f; // 경비 등 바로 뒤(손이 입·목에 닿는 거리)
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
            ActionDirector.Instance.Impact(1f);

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
        System.Collections.IEnumerator GroundAssassinRoutine(GuardAI g)
        {
            if (hasStandStab)
            {
                // 서서 찌르기(2026-12-03): 처음부터 재생, 한 걸음 들어가며(클립 0~8) 경비 중심 0.67m 뒤로 붙고 13프레임에 찌른다
                Vector3 at = g.transform.position - g.transform.forward * ShadowProtocolStandStabTiming.GuardDistance;
                return AssassinRoutine(g, HAssassinGround, ShadowProtocolStandStabTiming.Speed, ShadowProtocolStandStabTiming.ToImpact, ShadowProtocolStandStabTiming.ToExit, at, 0f, 0f);
            }
            float s = ShadowProtocolAssassinTiming.Speed;
            float impact = ShadowProtocolAssassinTiming.ToImpact(ShadowProtocolAssassinTiming.GroundStartFrame, s);
            float exit = ShadowProtocolAssassinTiming.ToExit(ShadowProtocolAssassinTiming.GroundStartFrame, s);
            Vector3 dest = g.transform.position - g.transform.forward * 0.55f;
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
        System.Collections.IEnumerator AssassinRoutine(GuardAI g, int trigger, float speed, float impact, float exit, Vector3 dest, float hop, float propsAt = -1f, Vector3? face = null)
        {
            InTakedown = true;
            bool prevInput = player.InputEnabled;
            player.InputEnabled = false;
            player.MotionLocked = true;
            if (pose != null) pose.overlaySuppressed = trigger != 0; // 클립이 자세를 맡는다(없으면 절차적 팔)
            ActionDirector.Instance.Takedown(player, g, trigger != 0);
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
                    assassinAnim.CrossFadeInFixedTime(trigger, ground ? 0.2f : 0.12f, 0, off);
                }
                else assassinAnim.SetTrigger(trigger);
            }
            else if (pose != null) { pose.assassinReach = impact; pose.PlayAssassinate(g); }

            var cc = player.GetComponent<CharacterController>();
            bool ccWas = cc != null && cc.enabled;
            if (cc != null) cc.enabled = false; // 난간·상자를 넘어 내려간다
            Vector3 start = transform.position;
            float t = 0f;
            while (t < impact && g != null)
            {
                t += Time.deltaTime;
                if (propsAt >= 0f && t >= propsAt) ShowStabProps(true);
                float k = Mathf.Clamp01(t / impact);
                transform.position = hop > 0f ? AirArc(start, dest, k) : Vector3.Lerp(start, dest, Mathf.SmoothStep(0f, 1f, k));
                Vector3 look = face ?? g.transform.position - transform.position; look.y = 0f;
                if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
                yield return null;
            }
            transform.position = dest;
            if (cc != null) cc.enabled = ccWas;
            if (propsAt >= 0f) ShowStabProps(true);

            var am = AudioManager.Instance;
            if (am != null && g != null) am.PlayAt(am.knockout, g.transform.position + Vector3.up, 1f, 1.5f, 14f);
            ActionDirector.Instance.Impact(hop > 0f ? 1.3f : 1f);
            if (g != null)
            {
                // 칼끝(로봇 오른손: 75프레임에 상대를 바닥에 누르고 찌르는 자리) 조금 위에서 작은 피 튀김(설정에서 끌 수 있음).
                // 카메라 쪽 위로 튀게 해 로봇 몸에 가리지 않게 한다.
                Transform hand = assassinAnim != null && assassinAnim.isHuman ? assassinAnim.GetBoneTransform(HumanBodyBones.RightHand) : null;
                Vector3 at = (hand != null ? hand.position : g.transform.position + Vector3.up * 1.0f) + Vector3.up * (hop > 0f ? 0.25f : 0.03f); // 공중: 바닥에 누른 자리 조금 위, 지상: 등 가슴 높이 칼끝
                Vector3 toCam = Camera.main != null ? Camera.main.transform.position - at : -transform.forward;
                toCam.y = 0f;
                BloodFx.Spray(at, toCam.normalized * 0.6f + Vector3.up);
            }

            float rest = Mathf.Max(0.2f, exit - impact);
            yield return new WaitForSeconds(rest);
            ShowStabProps(false);
            if (pose != null) pose.overlaySuppressed = false;
            player.MotionLocked = false;
            player.ResetMotion();
            if (GameManager.GameplayActive) player.InputEnabled = prevInput;
            SetGuardAnimSpeed(g, 1f);
            InTakedown = false;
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
                Dragging.BeingDragged = false;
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
            player.SpeedMultiplier = dragSpeedMultiplier;
            player.BlockRun = true;
            return true;
        }

        void UpdateDrag()
        {
            if (Dragging == null) return;
            if (!Dragging.IsKnockedOut) { ToggleDrag(); return; }
            Vector3 target = transform.position - transform.forward * dragDistance;
            Vector3 cur = Dragging.transform.position;
            Vector3 next = Vector3.Lerp(cur, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
            // 바닥 높이에 맞춘다
            if (Physics.Raycast(next + Vector3.up * 1f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                next.y = hit.point.y;
            Dragging.transform.position = next;
            Vector3 away = next - transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.01f)
                Dragging.transform.rotation = Quaternion.Slerp(Dragging.transform.rotation, Quaternion.LookRotation(-away.normalized, Vector3.up), 1f - Mathf.Exp(-4f * Time.deltaTime));
        }
    }
}

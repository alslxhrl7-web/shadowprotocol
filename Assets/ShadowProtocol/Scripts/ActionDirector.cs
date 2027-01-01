using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 액션 연출(어쌔신 크리드 참고, 2026-11-23 사용자 지시):
    /// - 들킨 순간: 짧은 슬로모션 + 카메라가 그 경비 쪽으로 돌아감 + 화면 흔들림 + 붉은 비네트·색수차 펄스
    /// - 암살(등 뒤 제압): 슬로모션 + 낮은 측면 클로즈업 + 채도 낮춘 색감 + 타격 흔들림
    /// 씬에 따로 두지 않아도 게임이 시작되면 스스로 생긴다. 일시정지·결과 화면에서는 시간 배율을 건드리지 않는다.
    /// </summary>
    public class ActionDirector : MonoBehaviour
    {
        static ActionDirector inst;
        public static ActionDirector Instance
        {
            get
            {
                if (inst == null) inst = new GameObject("ActionDirector").AddComponent<ActionDirector>();
                return inst;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Ensure();
            // 재시도 등으로 씬을 다시 불러와도 다시 생기게
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => Ensure();

        static void Ensure()
        {
            if (inst == null && Object.FindAnyObjectByType<GameManager>() != null) { var d = Instance; }
        }

        [Header("들킨 순간")]
        public float detectSlowScale = 0.3f;
        public float detectSlowSeconds = 0.45f;  // 실제 시간
        public float detectFocusSeconds = 0.8f;
        public float detectCooldown = 5f;

        [Header("암살")]
        public float takedownSlowScale = 0.35f;
        public float takedownSlowSeconds = 0.7f;

        float baseFixedDt;
        float slowScale = 1f, slowUntil;
        float lastDetect = -99f;
        /// <summary>마지막 「들킨 순간」 연출 뒤 지난 실제 시간(초). 2026-12-30: 칼 뽑기 느린 화면이 들킴 느린 화면 바로 뒤에 겹치지 않게 PlayerCombat이 읽는다</summary>
        public float SinceDetectFx => Time.unscaledTime - lastDetect;
        Volume alertVol, takedownVol;
        float alertPulse, takedownHold;
        ThirdPersonCamera cam;

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this;
            baseFixedDt = Time.fixedDeltaTime;
            alertVol = MakeVolume("ActionFX_Alert", p =>
            {
                var v = p.Add<Vignette>(true);
                v.color.value = new Color(0.45f, 0.02f, 0.02f);
                v.intensity.value = 0.48f;
                v.smoothness.value = 0.7f;
                var ca = p.Add<ChromaticAberration>(true);
                ca.intensity.value = 0.45f;
                var adj = p.Add<ColorAdjustments>(true);
                adj.contrast.value = 14f;
                adj.saturation.value = -15f;
            });
            takedownVol = MakeVolume("ActionFX_Takedown", p =>
            {
                var adj = p.Add<ColorAdjustments>(true);
                // 2026-12-22 「암살 순간 화면 가장자리가 심하게 어두워져 동작이 묻힌다」: 비네트 0.45/0.55 → 0.16/0.35, 채도 −50 → −32(어두운 창고에서 잿빛으로 뭉개졌다)
                adj.saturation.value = -32f;
                adj.contrast.value = 10f;
                var v = p.Add<Vignette>(true);
                v.color.value = Color.black;
                v.intensity.value = 0.16f;
                v.smoothness.value = 0.35f;
            });
        }

        void OnEnable() { GuardAI.StateChanged += OnGuardState; }
        void OnDisable()
        {
            GuardAI.StateChanged -= OnGuardState;
            if (inst != this) return;
            guardRealVel.Clear(); guardLastPos.Clear(); // 5차 판정 4번: 장면을 다시 불러도 앞 판 경비 속도가 남지 않게
            UpdateBodyStops(true);
            // 2026-12-24: 느린 화면 도중에 다시 시작하면 GameManager가 먼저 사라져 되돌리지 못했고, 줄어든 물리 간격이 다음 판의 기준이 됐다(다시 할수록 게임이 느려짐) → 물리 간격은 늘 되돌린다
            Time.fixedDeltaTime = baseFixedDt;
            if (GameManager.Instance != null && GameManager.Instance.Flow == GameManager.FlowState.Playing) Time.timeScale = 1f;
        }

        Volume MakeVolume(string name, System.Action<VolumeProfile> fill)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = 20f;
            v.weight = 0f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            fill(p);
            v.profile = p;
            return v;
        }

        ThirdPersonCamera Cam
        {
            get
            {
                if (cam == null && Camera.main != null) cam = Camera.main.GetComponent<ThirdPersonCamera>();
                return cam;
            }
        }

        static bool Playing => GameManager.Instance != null && GameManager.Instance.Flow == GameManager.FlowState.Playing;

        // ---------------------------------------------------------------- 공개 API

        public void SlowMo(float scale, float realSeconds)
        {
            if (!Playing) return;
            slowScale = Mathf.Min(scale, Time.unscaledTime < slowUntil ? slowScale : 1f);
            slowUntil = Mathf.Max(slowUntil, Time.unscaledTime + realSeconds);
        }

        // ---------------- 히트스톱(2026-12-14 타격감) ----------------
        // 맞는 순간 아주 짧게 시간을 거의 멈춘다. SlowMo는 들어가는 데 0.07초가 걸려 0.06초짜리 멈춤에는 못 쓴다 → 바로 넣고 바로 뺀다.
        // 끝나면 그때의 느린 화면 값(없으면 1)으로 곧장 돌아간다. 일시정지·결과 화면(Playing 아님)에서는 건드리지 않는다.
        float stopUntil, stopScale = 0.03f;
        bool stopping;

        /// <summary>맞는 순간 시간 멈춤. realSeconds = 실제 시간(초), scale = 멈춘 동안의 배율.</summary>
        /// <param name="hurt">주인공이 맞아서 거는 멈춤이면 true(PlayerCombat 맞음 한 곳만). 2026-12-30 7차 판정 1번: 값(0.07초)이 내 1 · 2타 멈춤과 같아 값으로 짐작하면, 막은 타격과 내 타격이 한 프레임에 겹칠 때 내 타격 멈춤이 몸 멈춤으로 바뀔 수 있었다</param>
        public void HitStop(float realSeconds, float scale = 0.03f, bool hurt = false)
        {
            if (!Playing || realSeconds <= 0f) return;
            // 2026-12-29 사용자 「가에서 끊기는걸 없에봐」: 경비 셋 이상에게 둘러싸여 맞을 때마다(약 1.8초마다) 세상 전체가 0.07초 서서 화면이 툭툭 끊겼다.
            // → 그때만 주인공이 맞은 멈춤(PlayerCombat 684줄)을 화면 전체가 아니라 주인공 애니메이션에만 건다(길이 · 배율 값은 그대로).
            //   내가 칠 때 · 쳐내기 · 1:1 · 1:2에서 맞을 때는 예전처럼 화면 전체를 멈춘다.
            if (hurt && TryLocalHurtStop(realSeconds, scale)) return;
            GlobalStops++;
            stopScale = Mathf.Clamp(scale, 0.001f, 1f);
            stopUntil = Mathf.Max(stopUntil, Time.unscaledTime + realSeconds);
            // 이번 프레임부터 바로(다음 Update를 기다리면 한 프레임 늦게 멈춘다). 되돌리는 것은 Update가 한다
            stopping = true;
            Time.timeScale = Mathf.Min(Time.timeScale, stopScale);
            Time.fixedDeltaTime = baseFixedDt * Time.timeScale;
        }

        // ---------------- 둘러싸였을 때 맞음 멈춤은 몸에만(2026-12-29) ----------------
        public const int SurroundCount = 3; // 이만큼 이상 곁에서 나를 상대하는 경비가 있으면 방향과 상관없이 둘러싸임
        public const float SurroundRadius = 4f; // 2026-12-29 사용자 「보통 둘러싸였다는 기준으로 해」: 6m는 멀다 → 이 거리 안의 경비만 센다
        public const float SurroundNearRadius = 2.5f; // 2026-12-30: 이 거리 안의 경보 · 수색 경비는 나를 못 봐도 센다(곁에 선 경비). 그 밖은 나를 볼 때만(지나가는 경비 빼기)
        public const float SurroundPairAngle = 120f; // 둘뿐이어도 나를 사이에 두고 이만큼(도) 넘게 벌어져 있으면(앞뒤 · 좌우로 끼임) 둘러싸임. 한쪽에 몰린 둘은 아님
        public static int LocalHurtStops, GlobalStops; // 시험 기록용
        float lastLocalHurtAt = -99f; int lastLocalHurtFrame = -1;
        readonly System.Collections.Generic.List<Vector3> dirs = new System.Collections.Generic.List<Vector3>(8);
        readonly System.Collections.Generic.List<(Animator a, float until, float s)> bodyStops = new System.Collections.Generic.List<(Animator, float, float)>();

        /// <summary>2026-12-30 판정 86점 1번: 2.5 m 안의 안 보는 경비는 곁에 서 있거나(느림) 나에게 다가올 때만 센다 — 등지고 지나가는 경비는 빼기. d = 경비 - 주인공(수평)</summary>
        // 2026-12-30 4차 기록 A3: 길찾기 속도(agent.velocity)는 몸이 막혀 제자리여도 2.4 m/s로 남아 곁에 선 경비가 「걷는 중」으로 빠졌다 → 실제로 옮겨 간 거리로 잰 속도(가볍게 고름)를 쓴다
        readonly System.Collections.Generic.Dictionary<GuardAI, Vector3> guardLastPos = new System.Collections.Generic.Dictionary<GuardAI, Vector3>();
        static readonly System.Collections.Generic.Dictionary<GuardAI, Vector3> guardRealVel = new System.Collections.Generic.Dictionary<GuardAI, Vector3>();
        void TrackGuardMotion()
        {
            float dt = Time.deltaTime;
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                Vector3 p = g.transform.position;
                if (dt > 0.0001f && guardLastPos.TryGetValue(g, out var lp))
                {
                    Vector3 v = (p - lp) / dt; v.y = 0f;
                    if (v.sqrMagnitude > 100f) v = Vector3.zero; // 순간 이동(배치 · 되살리기)은 걸음이 아니다
                    guardRealVel.TryGetValue(g, out var sv);
                    guardRealVel[g] = Vector3.Lerp(sv, v, Mathf.Clamp01(dt / 0.15f));
                }
                guardLastPos[g] = p;
            }
        }

        static bool StaysOrCloses(GuardAI g, Vector3 d)
        {
            guardRealVel.TryGetValue(g, out var v); v.y = 0f;
            if (v.sqrMagnitude < 0.6f * 0.6f) return true;
            // 2026-12-30 5차 판정 85점 1번: 「나를 향함 > 0.3」이면 곧게 지나가는 경비도 가장 가까운 점 전까지 세어졌다 → 이대로 가면 가장 가까울 때 거리(miss)가 몸 간격 + 여유(1.1 m) 안인 경비, 곧 나에게 곧장 오는 경비만 센다
            Vector3 u = v.normalized;
            if (Vector3.Dot(u, -d) <= 0f) return false; // 멀어지는 중
            float miss = Mathf.Abs(u.x * d.z - u.z * d.x);
            return miss < 0.7f; // 6차 기록: 1.0 m 옆을 곧게 지나가는 경비가 miss 1.02~1.07로 1.1 기준 안에 들어 2/8 몸 멈춤 → 곧장 오는 경비(miss ≈ 0)만 남게 0.7로 좁힘. 곁에 와서 선 경비는 멈춘 뒤 속도 기준으로 센다
        }

        bool TryLocalHurtStop(float realSeconds, float scale)
        {
            var pc = PlayerCombat.Instance;
            var S = CombatSettings.Current;
            if (pc == null || S == null) return false;
            // 이번 프레임에 맞은 것만(내가 친 1·2타도 0.07초라 값만으로는 못 가린다). 한 번 맞음에 한 번만 몸 멈춤으로 돌리고, 같은 프레임 두 번째 부름은 예전대로 화면 멈춤
            if (pc.LastHurtAt != Time.time || pc.LastHurtBy == null) return false;
            if (lastLocalHurtFrame == Time.frameCount && Mathf.Approximately(lastLocalHurtAt, pc.LastHurtAt)) return false;
            int n = 0;
            // 붙어 싸우는 경비(Engaged) + 경계 상태로 SurroundRadius 안까지 다가온 경비(아직 붙잡을 거리 전이라 Engaged가 아니다) · 찾기 상태로 곁에 선 경비(셋째 밤 시험: 2m 곁에 서서 Search로 바뀐 경비가 빠져 셋이 둘러싸도 2로 셌다)
            Vector3 pp = pc.transform.position;
            float maxGap = 0f; dirs.Clear();
            foreach (var g in GuardCombat.All)
            {
                if (g == null || g.Guard == null || g.Guard.IsKnockedOut || !g.isActiveAndEnabled) continue;
                Vector3 d = g.transform.position - pp;
                if (Mathf.Abs(d.y) > S.heightTolerance) continue; // 5차 판정 3번: 위층 통로 · 아래층 경비는 둘러싼 것이 아니다(전투 카메라 · 주인공 공격과 같은 높이 기준)
                d.y = 0f;
                if (d.sqrMagnitude > SurroundRadius * SurroundRadius) continue;
                // 2026-12-30 판정 88점 2번 「나를 상대하는 경비를 넓게 셈」: 1:1 싸움 옆을 찾아다니며 지나가는 경비도 세어 손맛이 빠질 수 있었다 → 경보 · 수색 경비는 나를 보고 있을 때만 센다
                // 2차 기록 S1r: 바로 뒤 1.85~2.4 m까지 다가와 선 수색 경비가 「안 보임」이라 빠져 셋 둘러쌈이 화면 멈춤이 됐다 → 팔 닿을 거리(SurroundNearRadius) 안이면 보든 말든 센다
                if (!(g.Engaged || ((g.Guard.State == GuardState.Alert || g.Guard.State == GuardState.Search) && (g.Guard.CanSeePlayer || (d.sqrMagnitude <= SurroundNearRadius * SurroundNearRadius && StaysOrCloses(g.Guard, d)))))) continue;
                if (d.sqrMagnitude > 0.0001f) { d.Normalize(); foreach (var o in dirs) maxGap = Mathf.Max(maxGap, Vector3.Angle(o, d)); dirs.Add(d); }
                n++;
            }
            if (n < SurroundCount && !(n >= 2 && maxGap > SurroundPairAngle)) return false; // 2026-12-30 판정 1번: 사용자 기준 「120° 넘게」 → 정확히 120°는 둘러싸임 아님
            float s = Mathf.Clamp(scale, 0.001f, 1f), until = Time.unscaledTime + realSeconds;
            if (!BodyStop(BodyAnimator(pc), s, until)) return false; // 다른 연출이 애니메이터를 쥐고 있어 몸을 못 세우면 예전대로 화면 멈춤(맞은 느낌이 0이 되지 않게)
            lastLocalHurtFrame = Time.frameCount; lastLocalHurtAt = pc.LastHurtAt;
            LocalHurtStops++;
            // 때린 경비는 세우지 않는다: 경비 휘두르기(GuardCombat · GuardBatonSwing)는 시간으로 돌아 애니메이션만 서면 0.07초 어긋난다
            return true;
        }

        static Animator BodyAnimator(Component c)
        {
            if (c == null) return null;
            var drv = c.GetComponentInChildren<CharacterAnimDriver>();
            return drv != null && drv.Animator != null ? drv.Animator : c.GetComponentInChildren<Animator>();
        }

        bool BodyStop(Animator a, float s, float until)
        {
            if (a == null) return false;
            for (int i = 0; i < bodyStops.Count; i++)
                if (bodyStops[i].a == a) { bodyStops[i] = (a, Mathf.Max(bodyStops[i].until, until), bodyStops[i].s); return true; }
            if (!Mathf.Approximately(a.speed, 1f)) return false; // 다른 연출(무너짐 늘이기 · 암살 감속 · 다 누움)이 쥔 애니메이터는 건드리지 않는다
            bodyStops.Add((a, until, s));
            a.speed = s; return true;
        }

        void UpdateBodyStops(bool force)
        {
            for (int i = bodyStops.Count - 1; i >= 0; i--)
            {
                var b = bodyStops[i];
                if (b.a == null) { bodyStops.RemoveAt(i); continue; }
                if (!force && Time.unscaledTime < b.until) continue;
                if (Mathf.Approximately(b.a.speed, b.s)) b.a.speed = 1f; // 그사이 다른 연출이 바꿨으면(0 = 다 누움 등) 그대로 둔다
                bodyStops.RemoveAt(i);
            }
        }

        /// <summary>등 뒤 제압 연출: 슬로모션·측면 클로즈업·색감. 실제 처리(기절)는 PlayerTools가 한다.
        /// wound = 칼이 들어갈 자리(있으면 그곳을 화면 가운데에 두고 더 가까이 잡는다).
        /// playerAt = 찌를 때 주인공이 설 자리(지금 자리와 다르면: 달려들어 찌르는 경우 화면을 찌르는 자리에 맞춘다).
        /// holdSeconds = 가까운 화면을 붙드는 실제 시간(0 이하면 예전 값 takedownSlowSeconds + 0.15).</summary>
        /// faceHeight = 주인공 얼굴 높이(발밑에서, 0이면 설정값 — 공중 암살은 내려앉아 찌르므로 낮게 준다). lying = 찔리는 경비가 바닥에 눕는다(서 있는 몸 가림 검사에서 뺀다).
        /// forward = 찌를 때 주인공이 보는 방향(없으면 주인공 → 경비).
        public void Takedown(PlayerController p, GuardAI g, bool sideFirst = false, Vector3? wound = null, Vector3? playerAt = null, float holdSeconds = 0f, float faceHeight = 0f, bool lying = false, Vector3? forward = null)
        {
            shotFaceHeight = faceHeight; shotLying = lying; shotForward = Vector3.zero;
            shotTarget = g; ThirdPersonCamera.ShotSubject = g; // 2026-12-28 A묶음 1번
            SlowMo(takedownSlowScale, takedownSlowSeconds);
            float hold = holdSeconds > 0f ? holdSeconds : takedownSlowSeconds + 0.15f;
            takedownHold = Mathf.Max(takedownSlowSeconds + 0.25f, hold + 0.1f);
            shotValid = false;
            var c = Cam;
            if (c == null || p == null || g == null) return;
            Vector3 pp = playerAt ?? p.transform.position;
            Vector3 mid = (pp + g.transform.position) * 0.5f + Vector3.up * 1.0f;
            Vector3 toG = g.transform.position - pp; toG.y = 0f;
            toG = toG.sqrMagnitude > 0.001f ? toG.normalized : p.transform.forward;
            if (forward.HasValue) { Vector3 f = forward.Value; f.y = 0f; if (f.sqrMagnitude > 0.001f) { toG = f.normalized; shotForward = toG; } }
            Vector3 side = Vector3.Cross(Vector3.up, toG);
            // 1) 플레이어 어깨 뒤 낮고 가깝게(방금 지나온 쪽이라 거의 비어 있음) 2) 반대 어깨 3) 측면
            var cands = new[]
            {
                mid - toG * 2.0f + side * 0.85f + Vector3.up * 0.3f,
                mid - toG * 2.0f - side * 0.85f + Vector3.up * 0.3f,
                mid + side * 2.0f - toG * 0.6f,
                mid - side * 2.0f - toG * 0.6f,
            };
            if (sideFirst) cands = new[] { cands[2], cands[3], cands[0], cands[1] }; // 클립 암살: 찌르는 동작이 보이게 측면 먼저
            Vector3 look = mid + Vector3.down * 0.15f + toG * 0.3f;
            if (wound.HasValue)
            {
                // 2026-12-14: 칼과 상처가 화면에 보이게 — 상처를 화면 가운데에 두고 주인공 쪽에서 잡는다
                // 자리는 상처 기준 그대로, 보는 곳만 탈 쪽으로 조금 옮긴다(상처만 보면 탈이 화면 위 · 옆으로 잘렸다)
                cands = StabShotCands(wound.Value, toG, side, cands);
                look = StabLook(wound.Value, pp);
                // 2026-12-15: 탈이 보이는 앞쪽 비스듬한 자리를 처음부터 잡는다(찌르는 순간 HoldTakedownShot이 실제 자리로 다시 맞춘다)
                if (TryFaceShot(wound.Value, pp, toG, g, 0, hold)) return;
            }
            foreach (var pos in cands)
            {
                if (Blocked(mid, pos - mid) || InsideSolid(pos, FallbackSolidRadius) || OtherGuardNear(pos, g, OtherGuardRadius)) continue; // 2026-12-28 A묶음 1번: 예전 자리도 벽 · 다른 경비 몸 속은 버린다
                c.CinematicShot(pos, look, hold);
                shotPos = pos; shotLook = look; shotValid = true;
                return;
            }
        }

        /// <summary>2026-12-21 공중 암살: 느린 화면은 다시 걸지 않고 화면 자리만 앞쪽 옆으로 바꾼다(주인공이 발판 아래로 내려온 뒤에 부른다).</summary>
        public void FaceShotNow(GuardAI g, Vector3 wound, Vector3 playerAt, float holdSeconds, float faceHeight, bool lying, Vector3 forward)
        {
            forward.y = 0f;
            if (Cam == null || g == null || forward.sqrMagnitude < 0.001f) return;
            shotFaceHeight = faceHeight; shotLying = lying; shotForward = forward.normalized;
            shotTarget = g; ThirdPersonCamera.ShotSubject = g;
            takedownHold = Mathf.Max(takedownHold, holdSeconds + 0.1f);
            // 7차: 먼 화면(높이 4.3m)에서 착지 화면(높이 0.9m)으로 미끄러져 가는 길이 칸막이 벽을 지났다(통과 점검: 높이 2.3m에서 Partition_S 벽 속 55틱) → 바로 넘어간다
            snapFace = shotValid && faceSide == 0;
            TryFaceShot(wound, playerAt, shotForward, g, 0, holdSeconds);
            snapFace = false;
            PickReturnYaw(playerAt, g);
        }

        bool snapFace;
        float preShotYaw; bool preShotYawSet;
        /// <summary>
        /// 2026-12-22 공중 암살 뒤 평소 화면으로 돌아올 자리: 연출 전 방향으로 돌아오면 상자가 두 사람을 가리는 일이 있었다.
        /// 연출 전 방향 → ±45° → ±90° → ±135° → 180° 순서로, 평소 카메라 자리(주인공 머리 뒤 3.2m)에서 주인공 가슴(가능하면 쓰러진 경비도)이 보이는 첫 방향을 고른다.
        /// 연출 전 방향이 괜찮으면 그대로 둔다. ThirdPersonCamera.SetAngles로 방향만 넘긴다(연출이 끝나면 그 방향의 평소 자리로 돌아온다).
        /// </summary>
        void PickReturnYaw(Vector3 dest, GuardAI g)
        {
            var c = Cam;
            if (c == null || !preShotYawSet || g == null) return;
            preShotYawSet = false;
            Vector3 chest = dest + Vector3.up * 1.0f, gpt = g.transform.position + Vector3.up * 0.4f;
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < 8; k++)
                {
                    float yaw = preShotYaw + (k == 0 ? 0f : ((k + 1) / 2) * 45f * (k % 2 == 1 ? 1f : -1f));
                    Vector3 cp = dest + Vector3.up * 1.5f + Quaternion.Euler(18f, yaw, 0f) * Vector3.back * 3.2f;
                    if (InsideSolid(cp, 0.3f) || Blocked(chest, cp - chest)) continue;
                    if (pass == 0 && Blocked(gpt, cp - gpt)) continue;
                    if (k > 0) { c.SetAngles(yaw, 18f); Debug.Log($"[ActionDirector] 공중 암살 뒤 돌아올 방향을 {yaw - preShotYaw:0}° 돌림(연출 전 방향은 가림)"); }
                    return;
                }
        }

        /// <summary>
        /// 2026-12-22 공중 암살의 뛰어내리는 동안 화면: 뛰는 자리(from) · 내려앉을 자리(dest) · 경비가 한 화면에 드는 먼 자리를 고른다.
        /// 예전 화면(두 사람 가운데에서 2m 옆)은 3m 위에서 뛰는 주인공이 화면 밖이라 컨테이너만 찍혔다.
        /// 후보: 뛰는 방향의 양옆 × (앞쪽 비스듬히 · 바로 옆 · 뒤쪽 비스듬히) × 높이 셋 × 거리 셋. 내려앉을 자리와 경비가 안 보이는 자리는 버리고,
        /// 뛰는 자리 · 궤적 가운데가 보이면 가점, 화면 앞을 덮는 물건(ScreenCover) · 역광(LightSide)은 감점해 가장 좋은 자리를 쓴다.
        /// 느린 화면 · 색감은 Takedown과 같다. 자리를 못 고르면 false(부르는 쪽이 예전 Takedown으로).
        /// </summary>
        public bool AirShot(PlayerController p, GuardAI g, Vector3 from, Vector3 dest, float holdSeconds)
        {
            var c = Cam;
            if (c == null || p == null || g == null) return false;
            Vector3 gp = g.transform.position;
            Vector3 toG = dest - from; toG.y = 0f;
            toG = toG.sqrMagnitude > 0.01f ? toG.normalized : p.transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, toG);
            Vector3 top = from + Vector3.up * 1.3f, low = gp + Vector3.up * 0.9f, land = dest + Vector3.up * 0.8f;
            Vector3 arc = Vector3.Lerp(from, dest, 0.5f); arc.y = Mathf.Lerp(from.y, dest.y, 0.125f) + 1.3f + 1.0f; // 궤적 가운데(PlayerTools.AirArc k = 0.5)의 가슴
            Vector3 center = (top + low) * 0.5f;
            var uc = c.GetComponent<Camera>();
            // 화각은 달리기 화각 넓힘이 빠진 설정값과 지금 값 가운데 좁은 쪽(연출 중에 설정값으로 돌아온다)
            float tanV = Mathf.Tan((uc != null ? Mathf.Min(uc.fieldOfView, GameSettings.Fov) : 60f) * 0.5f * Mathf.Deg2Rad), tanH = tanV * (uc != null ? Mathf.Max(1.33f, uc.aspect) : 1.78f);
            Vector3 flat = gp - from; flat.y = 0f;
            float vExt = Mathf.Abs(from.y - gp.y) + 2.8f, hExt = flat.magnitude + 1.8f;
            float need = Mathf.Clamp(Mathf.Max(vExt / (2f * tanV), hExt / (2f * tanH)) * 1.08f, 3.2f, 7.5f); // 2026-12-22: 1.25배(8.3m)도 써 봤지만 카메라와 주인공 사이에 지붕 트러스가 끼었다(통과 점검 44틱) → 1.08배로 되돌림
            float best = float.NegativeInfinity; Vector3 bestPos = Vector3.zero, bestLook = center;
            // 2026-12-22 10차: 9차에서 뛰어오른 주인공이 화면 위로 잘렸다. 채점점이 발판 위에 선 머리 · 발뿐이라 뛰어오른 꼭대기가 빠져 있었다
            // (9차 카메라로 실제 틱 위치를 투영하니 머리가 화면 세로 1.07~1.28) → PlayerTools.AirArc를 7등분한 여덟 시점의 발 · 머리를 모두 넣는다
            var body = new Vector3[18];
            body[0] = gp; body[1] = gp + Vector3.up * 1.85f;
            for (int q = 0; q < 8; q++)
            {
                float kq = q / 7f;
                Vector3 aq = Vector3.Lerp(from, dest, kq); aq.y = Mathf.Lerp(from.y, dest.y, kq * kq * kq) + 4f * kq * (1f - kq) * 1.3f;
                body[2 + q * 2] = aq; body[3 + q * 2] = aq + Vector3.up * 1.8f;
            }
            // 2026-12-22 2차: 첫 시험에서 후보 54곳이 모두 버려졌다(경비가 상자 · 컨테이너 틈에 서 있어 옆 5~7m 자리는 다 막힘)
            // → 각 다섯(35°~145°) · 높이 넷(발판 위 2.2m에서 내려다보는 자리 추가) · 거리 넷(가까운 0.6배 추가)으로 늘리고,
            //   굵은 선(반지름 0.2m + 장식 경계 상자)으로 둘 다 보이는 자리를 먼저, 없으면 가는 선으로 하나라도 보이는 자리를 쓴다
            int idx = 0;
            for (int s = 0; s < 2; s++)
                for (int a = 0; a < 5; a++)
                    for (int h = 0; h < 4; h++)
                        for (int d = 0; d < 4; d++)
                        {
                            idx++;
                            float ang = (a == 0 ? 62f : a == 1 ? 90f : a == 2 ? 118f : a == 3 ? 35f : 145f) * Mathf.Deg2Rad, dist = need * (d == 0 ? 1f : d == 1 ? 1.18f : d == 2 ? 1.36f : 0.85f);
                            Vector3 dir = toG * Mathf.Cos(ang) + side * ((s == 0 ? 1f : -1f) * Mathf.Sin(ang));
                            Vector3 pos = new Vector3(center.x, 0f, center.z) + dir * dist;
                            pos.y = h == 0 ? center.y : h == 1 ? gp.y + 1.5f : h == 2 ? from.y + 1.1f : from.y + 2.2f;
                            if (InsideSolid(pos)) continue;
                            bool landS = !Blocked(land, pos - land), lowS = !Blocked(low, pos - low);
                            float sc;
                            if (landS && lowS) sc = 6f; // 찌르는 자리와 경비가 둘 다 또렷이 보임
                            else
                            {
                                bool landT = landS || !ThinBlocked(land, pos), lowT = lowS || !ThinBlocked(low, pos);
                                if (!landT && !lowT) continue;
                                sc = (landS ? 3f : landT ? 1.5f : 0f) + (lowS ? 3f : lowT ? 1.5f : 0f) - 1f;
                            }
                            sc += (Blocked(top, pos - top) ? 0f : 2f) + (Blocked(arc, pos - arc) ? 0f : 1.5f);
                            // 2026-12-22 5차 ① 두 사람 온몸(주인공 머리 · 발, 경비 머리 · 발, 궤적 가운데)이 화면 안쪽 82% 안에 들어야 한다(넘친 만큼 크게 감점, 너무 작게 잡혀도 감점)
                            // 10차: 바라보는 점을 자리마다 전체 동작의 세로 가운데로 맞춘다(위에서 내려다보는 자리는 위쪽만 넘쳤다)
                            Vector3 look = center;
                            for (int it = 0; it < 2; it++)
                            {
                                FrameV(pos, look, tanV, out float vLo, out float vHi, body);
                                look.y += Mathf.Clamp((vLo + vHi) * 0.5f * tanV * (look - pos).magnitude, -1.5f, 1.5f);
                            }
                            float fm = FrameMax(pos, look, tanV, tanH, body);
                            if (fm <= 0.9f) sc += 10f; // 8차: 등 · 트러스 감점이 쌓이자 주인공이 잘리는 자리(넘침 1.05)가 뽑혔다 → 온몸이 드는 자리를 다른 조건보다 늘 먼저
                            sc -= Mathf.Max(0f, fm - 0.82f) * 14f + Mathf.Max(0f, 0.76f - fm) * 4f; // 7차: 온몸이 드는 안에서는 크게 잡히는 쪽을 먼저(0.5 → 0.76)
                            // 7차: 주인공 바로 옆에 천장등이 하얗게 번져 어두운 주인공이 묻혔다 → 화면에서 등이 주인공(발판 위 · 뛰어오른 꼭대기) 18° 안에 오면 감점
                            sc -= Glare(pos, from + Vector3.up * 1.0f, from + Vector3.up * 2.3f, arc) * 4f;
                            // ② 경비 몸이 상자 뒤에 숨지 않게: 무릎 · 머리도 본다(허리는 위에서 봤다). 발판 위 주인공이 트러스 뒤면 크게 감점
                            if (Blocked(gp + Vector3.up * 0.35f, pos - gp - Vector3.up * 0.35f)) sc -= 1.5f;
                            if (Blocked(gp + Vector3.up * 1.55f, pos - gp - Vector3.up * 1.55f)) sc -= 1.5f;
                            if (ThinBlocked(top, pos) || ThinBlocked(from + Vector3.up * 0.4f, pos)) sc -= 3f;
                            if (ThinBlocked(from + Vector3.up * 2.0f, pos)) sc -= 2f; // 뛰어오른 꼭대기(머리 위)와 카메라 사이의 트러스
                            if (ThinBlocked(from + Vector3.up * 2.7f, pos)) sc -= 2f;
                            for (int q = 1; q <= 3; q++) // 떨어지는 길(1/4 · 1/2 · 3/4 지점)과 카메라 사이에 트러스 · 난간이 끼면 감점(6차: 통과 점검 「주인공과 사이에 벽」 32틱)
                            {
                                float kq = q * 0.25f;
                                Vector3 aq = Vector3.Lerp(from, dest, kq); aq.y = Mathf.Lerp(from.y, dest.y, kq * kq * kq) + 1.4f + 4f * kq * (1f - kq) * 1.3f; // PlayerTools.AirArc + 머리 높이
                                if (ThinBlocked(aq, pos) || ThinBlocked(aq + Vector3.up * 0.4f, pos)) sc -= 1.5f;
                            }
                            sc -= ScreenCover(pos, look, dist, 0.95f) * 9f; // ③ 화면 앞 물건(방수포 더미): 6 → 9
                            sc += LightSide(pos, land) * 1.2f;
                            sc += (a == 0 ? 0.4f : a == 1 ? 0.2f : 0f) + (h == 0 ? 0.3f : h == 1 ? 0.1f : 0f) + (d == 0 ? 0.2f : 0f) - idx * 0.002f; // 앞쪽 비스듬히(탈이 보임) · 눈높이 · 기본 거리 먼저
                            if (sc > best) { best = sc; bestPos = pos; bestLook = look; }
                        }
            if (float.IsNegativeInfinity(best)) { Debug.Log("[ActionDirector] 공중 암살 먼 화면 자리를 못 찾음(모두 가림) → 예전 자리"); return false; }
            shotFaceHeight = 0f; shotLying = false; shotForward = Vector3.zero; faceSide = 0;
            preShotYaw = c.transform.eulerAngles.y; preShotYawSet = true; // 연출 전 평소 화면이 보던 방향(PickReturnYaw)
            SlowMo(takedownSlowScale, takedownSlowSeconds);
            takedownHold = Mathf.Max(takedownSlowSeconds + 0.25f, holdSeconds + 0.1f);
            c.CinematicShot(bestPos, bestLook, holdSeconds);
            shotPos = bestPos; shotLook = bestLook; shotValid = true;
            Debug.Log($"[ActionDirector] 공중 암살 먼 화면: 점수 {best:0.00}, 거리 {(bestPos - bestLook).magnitude:0.0}m, 높이 {bestPos.y - gp.y:0.0}m, 화면 넘침 {FrameMax(bestPos, bestLook, tanV, tanH, body):0.00}");
            return true;
        }

        Vector3 shotPos, shotLook;
        bool shotValid;
        // 2026-12-28 A묶음 1번: 찍는 경비 · 마지막 앞쪽 화면 인자(붙드는 동안 다른 경비가 화면 자리에 들어오면 다시 고른다)
        GuardAI shotTarget;
        (Vector3 wound, Vector3 feet, Vector3 toG, float seconds) faceArgs; bool faceArgsValid; float faceArgsAt, reshotAt;
        public const float FallbackSolidRadius = 0.3f, OtherGuardRadius = 0.6f, IntruderRadius = 0.7f;
        public static int Reshots; // 시험 기록용

        /// <summary>대상이 아닌 서 있는 경비의 몸(수직 기둥, 발 ~ 1.9m)이 pos에서 수평 r m 안에 있나</summary>
        static bool OtherGuardNear(Vector3 pos, GuardAI target, float r)
        {
            foreach (var g in GuardAI.All)
            {
                if (g == null || g == target || g.IsKnockedOut) continue;
                Vector3 gp = g.transform.position;
                if (pos.y < gp.y - 0.2f || pos.y > gp.y + 2.1f) continue;
                Vector3 d = pos - gp; d.y = 0f;
                if (d.sqrMagnitude < r * r) return true;
            }
            return false;
        }
        // 2026-12-21 공중 암살도 앞쪽 옆 화면: 이번 연출의 얼굴 높이 · 경비가 눕는지 · 주인공이 보는 방향(Takedown이 정하고 HoldTakedownShot이 이어 쓴다)
        float shotFaceHeight; bool shotLying; Vector3 shotForward;

        // ---------------- 2026-12-15 찌르기: 탈이 보이는 앞쪽 화면 ----------------
        // 사용자 지시 "찌르기 · 등 뒤 암살 순간에 주인공 얼굴(하회탈)이 안 보인다": 오른쪽 어깨 너머 자리는 주인공 뒤통수만 보였다.
        // 주인공 얼굴에서 정면(toG)을 stabFaceCamAngle만큼 옆으로 돌린 방향, stabFaceCamDistance 떨어진 자리(경비 옆)에 서서
        // 탈과 상처 사이를 본다 → 탈 3/4 · 칼 쥔 손 · 경비 옆구리가 한 화면. 경비 몸 · 벽 · 소품이 가리면 반대쪽, 그다음 더 옆 · 가까운 자리.
        int faceSide; // 지금 잡은 앞쪽 자리의 쪽(+1 오른쪽 / −1 왼쪽, 0 = 앞쪽 자리 아님)
        /// <summary>2026-12-22 등 뒤 암살(바짝 붙어 찌름) 중: 앞쪽 옆 화면을 backStabCamCloser만큼 당겨 잡는다. PlayerTools가 켜고 끈다</summary>
        [System.NonSerialized] public bool CloseStab;

        /// <summary>앞쪽 자리를 골라 샷을 건다. preferSide(±1)가 있으면 그쪽부터(찌르는 순간 쪽이 바뀌어 화면이 가로지르지 않게). 못 고르면 false.</summary>
        bool TryFaceShot(Vector3 wound, Vector3 playerFeet, Vector3 toG, GuardAI target, int preferSide, float seconds)
        {
            var S = CombatSettings.Current;
            var c = Cam;
            if (!S.stabFaceCam || c == null) return false;
            Vector3 face = playerFeet + Vector3.up * (shotFaceHeight > 0.01f ? shotFaceHeight : S.stabFaceHeight);
            Vector3 right = Vector3.Cross(Vector3.up, toG);
            Vector3 hand = wound - toG * 0.10f; // 2026-12-21: 드러난 칼날 가운데(상처에서 주인공 쪽 10cm) — 여기가 경비 몸에 가리면 칼이 안 보인다
            float first = preferSide != 0 ? preferSide : (S.stabFaceCamSide < 0f ? -1f : 1f);
            float ang0 = Mathf.Clamp(S.stabFaceCamAngle, 20f, 80f), d0 = Mathf.Max(S.stabFaceCamMinDistance, S.stabFaceCamDistance);
            // 2026-12-21 4차: 마주 보고 찌를 때(전투 마무리)는 45° 자리가 경비 등 너머라 찌르는 손이 경비 몸에 가렸다 → 옆(80°)부터 본다
            bool frontal = target != null && !shotLying && Vector3.Dot(target.transform.forward, toG) < -0.3f;
            float angCap = frontal ? 95f : 80f;
            if (frontal) ang0 = Mathf.Min(angCap, ang0 + Mathf.Max(0f, S.stabFaceCamFrontalExtra));
            // 기본 자리 → 반대쪽 → 더 옆(+12°)·가까운 자리(양쪽) → 더 옆(+24° · +36°)
            // 2026-12-21: 그래도 다 막히면(상자 · 선반 옆) 옆(100°) · 비스듬한 뒤(125° · 150°)까지 돌고, 마지막으로 같은 각들을 0.6m 높은 자리에서 다시 본다(상자 너머로 내려다봄)
            // 2026-12-22: ① 칼 없는 쪽(반대쪽)의 45°~69° 자리는 주인공 왼팔 · 경비 몸이 칼을 가렸다(「칼이 두 몸 사이에 가려 안 보인다」) → 반대쪽은 두 몸 사이가 보이는 바로 옆(88° · 100° · 76°)을 쓴다
            //             ② 화면 앞을 덮는 물건(ScreenCover > stabCamMaxCover)이 있는 자리는 버린다(공중 암살 착지 뒤 나무 상자가 화면 절반을 가렸다). 다 버려지면 두 번째 바퀴에서 덮는 정도를 안 본다
            //             ③ 공중 암살(shotLying)은 통과한 자리 모두에 점수를 매겨(덮는 정도 · 역광 감점) 가장 좋은 자리를 쓴다
            float bestScore = float.NegativeInfinity, bestSign = 1f; Vector3 bestPos = Vector3.zero, bestLook = Vector3.zero;
            for (int pass = 0; pass < 2 && float.IsNegativeInfinity(bestScore); pass++)
            for (int i = 0; i < 28; i++)
            {
                // 2026-12-21 3차: 칼은 오른손에 있다 — 먼저 고른 쪽(first)에서 45° · 57° · 69°를 다 본 뒤에 반대쪽으로 넘어간다(반대쪽에서는 칼 쥔 손이 두 몸에 가린다)
                int k = i % 14; bool high = i >= 14;
                int step = k < 3 ? k : k < 6 ? k - 3 : 3 + (k - 6) / 2;
                float sign = k < 3 ? first : k < 6 ? -first : (k % 2 == 0 ? first : -first);
                float ang = step < 4 ? Mathf.Min(angCap, ang0 + 12f * step) : step == 4 ? 100f : step == 5 ? 125f : 150f;
                if (!frontal && !shotLying && k >= 3 && k < 6) ang = k == 3 ? 88f : k == 4 ? 100f : 76f;
                float dist = step == 0 && !high ? d0 : Mathf.Max(S.stabFaceCamMinDistance, d0 * 0.88f);
                if (CloseStab && !shotLying) dist = Mathf.Max(S.stabFaceCamMinDistance, dist - Mathf.Max(0f, S.backStabCamCloser));
                float rad = ang * Mathf.Deg2Rad;
                Vector3 pos = face + (toG * Mathf.Cos(rad) + right * (sign * Mathf.Sin(rad))) * dist + Vector3.up * (S.stabFaceCamUp + (high ? 0.6f : 0f));
                if (BodyHides(pos, face, S.stabFaceCamBodyRadius, target, true, shotLying) || BodyHides(pos, hand, S.stabFaceCamHandRadius, target, false, shotLying)) continue; // 경비 몸
                if (InsideSolid(pos, shotLying ? 0.35f : FallbackSolidRadius) || Blocked(face, pos - face)) continue; // 벽 · 소품(착지 화면은 벽에서 0.35m 띄운다 — 7차 벽 스침). 2026-12-28 A묶음 1번: 지상 0.2 → 0.3
                if (OtherGuardNear(pos, target, OtherGuardRadius)) continue; // 2026-12-28 A묶음 1번: 다른 경비 몸 속 · 바로 앞
                if (shotLying && pass == 0 && ThinBlocked(pos, playerFeet + Vector3.up * 1.6f)) continue; // 연출 뒤 평소 화면(주인공 머리 위 둘레)으로 돌아가는 길에 벽이 있으면 안 된다
                if (pass == 0 && !shotLying && Blocked(hand, pos - hand)) continue; // 칼 쥔 손이 소품에 가림(누운 경비는 상처가 바닥 가까이라 재지 않는다. 다 막히면 두 번째 바퀴에서는 안 본다)
                Vector3 look = Vector3.Lerp(wound, face, Mathf.Clamp01(S.stabFaceCamLookToFace));
                float cover = ScreenCover(pos, look, (face - pos).magnitude, shotLying ? 0.95f : 0.7f, shotLying); // 공중 암살은 바닥 가까이라 옆에 붙은 상자도 화면을 덮는다 → 대상 거리까지, 장식 경계 상자도 센다
                bool clutter = shotLying && NearClutter(pos, 0.7f, look - pos);
                if (pass == 0 && cover > (shotLying ? 0.12f : Mathf.Max(0.02f, S.stabCamMaxCover))) continue;
                if (pass == 0 && clutter) continue; // 2026-12-22 3차: 상자 모서리에 붙은 자리(덮음 0.17로 재였지만 화면 왼쪽 40%가 상자였다)를 버린다
                float score;
                if (shotLying)
                {
                    // 2026-12-22 5차: 착지 화면은 칼 쥔 손이 보이는 옆(100° · 125°)을 먼저, 앞쪽(탈은 보이지만 이 자리에서는 역광)과 등 뒤(150°)는 감점. 역광(빛 −0.7 아래)은 실루엣이 되므로 크게 감점
                    float ls = LightSide(pos, face);
                    score = -cover * 5f + ls * 1.5f - (ls < -0.7f ? 1f : 0f) - (ang >= 149f ? 0.8f : ang >= 99f ? 0f : ang >= 79f ? 0.3f : 0.6f) - (high ? 0.1f : 0f) - i * 0.002f;
                }
                else score = -i * 0.08f - cover * 5f;
                if (shotLying && shotValid && faceSide != 0) score += 0.8f * Mathf.Clamp01(1f - (pos - shotPos).magnitude); // 이미 잡은 자리 가까이를 먼저(찌르는 순간 다시 고를 때 화면이 건너뛰지 않게)
                if (score > bestScore) { bestScore = score; bestPos = pos; bestLook = look; bestSign = sign; }
                if (!shotLying) break; // 지상: 정해 둔 순서에서 처음 통과한 자리
            }
            if (!float.IsNegativeInfinity(bestScore))
            {
                faceArgs = (wound, playerFeet, toG, seconds); faceArgsValid = true; faceArgsAt = Time.unscaledTime; // 붙드는 동안 다시 고를 때 쓴다
                if (target != null) { shotTarget = target; ThirdPersonCamera.ShotSubject = target; }
                c.CinematicShot(bestPos, bestLook, seconds, snapFace ? 0f : S.stabFaceCamMoveTime, S.stabFaceCamReturnTime);
                shotPos = bestPos; shotLook = bestLook; shotValid = true; faceSide = bestSign > 0f ? 1 : -1;
                if (CloseStab) Debug.Log($"[ActionDirector] 등 뒤 암살 화면: 쪽 {bestSign:0}, 주인공 앞에서 {Vector3.Angle(toG, Vector3.ProjectOnPlane(bestPos - face, Vector3.up)):0}°, 거리 {(bestPos - face).magnitude:0.00}m");
                if (shotLying) Debug.Log($"[ActionDirector] 공중 암살 착지 화면: 점수 {bestScore:0.00}, 쪽 {bestSign:0}, 주인공 앞에서 {Vector3.Angle(toG, Vector3.ProjectOnPlane(bestPos - face, Vector3.up)):0}°, 빛 {LightSide(bestPos, face):0.00}");
                return true;
            }
            faceSide = 0;
            Debug.Log("[ActionDirector] 찌르기 앞쪽 화면 자리를 못 찾음(모두 가림) → 예전 자리");
            return false;
        }

        /// <summary>카메라(cam) → 볼 곳(to) 선이 서 있는 경비 몸(수직 기둥, 반지름 radius)을 지나는가(위에서 본 평면 거리).
        /// toIsFar = 볼 곳이 경비 몸에서 떨어져 있다(탈): 선 전체를 본다. 아니면(칼 쥔 손: 찔리는 경비 몸에 붙어 있다) 찔리는 경비는 손 앞 0.3m를 빼고 본다.</summary>
        static bool BodyHides(Vector3 cam, Vector3 to, float radius, GuardAI target, bool toIsFar, bool targetLying = false)
        {
            Vector2 a = new Vector2(cam.x, cam.z), b = new Vector2(to.x, to.z), ab = b - a;
            float len = ab.magnitude;
            if (len < 0.05f) return false;
            foreach (var g in GuardAI.All)
            {
                if (g == null || (g.IsKnockedOut && g != target) || (targetLying && g == target)) continue; // 쓰러져 누운 경비는 낮아서 가리지 않는다(찔리는 경비는 판정이 먼저 나므로 그대로 본다)
                Vector3 gp = g.transform.position;
                if (Mathf.Abs(gp.y - to.y) > 2.2f) continue;
                Vector2 p = new Vector2(gp.x, gp.z);
                // 2026-12-21: 찔리는 경비 — 예전엔 손 앞 0.3m를 통째로 빼고 봐서, 경비 몸 너머 자리(찌르는 손이 몸에 가림)도 통과했다
                // → 선 전체를 보되 반지름을 「볼 곳(드러난 칼날)이 몸 중심에서 떨어진 거리 − 3cm」까지만 줄인다(볼 곳 자체는 몸 밖이므로)
                float rr = !toIsFar && g == target ? Mathf.Min(radius, (b - p).magnitude - 0.03f) : radius;
                float t = Mathf.Clamp(Vector2.Dot(p - a, ab / len), 0f, len);
                if ((a + ab / len * t - p).magnitude < rr) return true;
            }
            return false;
        }

        /// <summary>
        /// 찌르기 화면 자리 후보(2026-12-14 사진 검수: 옆 1.6m·뒤 0.35m 자리는 경비 몸·팔이 칼과 상처를 가렸다 — 경비가 화면 쪽에 더 가까웠다).
        /// toG = 주인공 → 경비 수평 방향, side = 주인공의 오른쪽. 모두 경비보다 주인공 쪽(−toG)에 둔다:
        /// ① 주인공 오른쪽 어깨 너머(칼 든 손이 화면 앞) ② 오른쪽 옆(주인공 쪽으로 물러난 자리) ③ 왼쪽 옆 ④ 왼쪽 어깨 너머, 그다음 예전 후보.
        /// </summary>
        static Vector3[] StabShotCands(Vector3 w, Vector3 toG, Vector3 side, Vector3[] rest)
        {
            var S = CombatSettings.Current;
            Vector3 up = Vector3.up * S.stabCamUp;
            var list = new System.Collections.Generic.List<Vector3>
            {
                w - toG * S.stabCamBack + side * S.stabCamSide + up,
                w + side * S.stabCamSideDistance - toG * 0.7f + Vector3.up * 0.12f,
                w - side * S.stabCamSideDistance - toG * 0.7f + Vector3.up * 0.12f,
                w - toG * S.stabCamBack - side * S.stabCamSide + up,
            };
            if (rest != null) list.AddRange(rest);
            return list.ToArray();
        }

        /// <summary>
        /// 찌르는 순간(2026-12-14): 가까이 잡은 화면과 색감을 realSeconds(실제 시간) 더 붙든다.
        /// 예전엔 화면이 시작부터 0.85초만 잡혀, 느린 화면 속에서 칼이 들어가는 순간쯤 이미 평소 화면으로 돌아가고 있었다.
        /// look = 실제 상처 자리(있으면 그곳을 본다).
        /// </summary>
        /// playerPos·guardPos(찌르는 순간의 실제 자리)를 주면: 잡아 둔 화면이 경비 너머 쪽이라 상처가 경비 몸에 가리면(또는 화면이 안 잡혀 있으면)
        /// 실제 자리 기준으로 주인공 쪽 자리를 다시 고른다(찌르는 순간의 화면 전환).
        public void HoldTakedownShot(float realSeconds, Vector3? look = null, Vector3? playerPos = null, Vector3? guardPos = null)
        {
            takedownHold = Mathf.Max(takedownHold, realSeconds);
            if (Cam == null) return;
            if (look.HasValue && playerPos.HasValue && guardPos.HasValue)
            {
                Vector3 w = look.Value;
                Vector3 toG = guardPos.Value - playerPos.Value; toG.y = 0f;
                if (shotForward.sqrMagnitude > 0.001f) toG = shotForward; // 공중 암살: 경비가 누워 있어 두 사람 자리로는 방향을 못 잰다
                if (toG.sqrMagnitude > 0.001f)
                {
                    toG.Normalize();
                    // 2026-12-15: 찌르는 순간의 실제 자리로 앞쪽 화면을 다시 맞춘다(같은 쪽 먼저, 가리면 반대쪽). 못 잡으면 아래 예전 자리
                    GuardAI tg = null; float bd = 0.6f * 0.6f;
                    foreach (var ga in GuardAI.All)
                    {
                        if (ga == null) continue;
                        float d2 = (ga.transform.position - guardPos.Value).sqrMagnitude;
                        if (d2 < bd) { bd = d2; tg = ga; }
                    }
                    // 2026-12-21: 찌르는 순간 새 자리를 못 골라도, 이미 앞쪽 자리를 잡고 있으면 그 자리를 지킨다(예전엔 어깨 뒤 자리로 떨어져 찌르는 손이 주인공 몸에 가렸다)
                    int sideWas = faceSide; bool had = shotValid && faceSide != 0; Vector3 posWas = shotPos;
                    if (TryFaceShot(w, playerPos.Value, toG, tg, faceSide, realSeconds)) return;
                    if (had)
                    {
                        var S = CombatSettings.Current;
                        faceSide = sideWas; shotPos = posWas; shotValid = true;
                        Vector3 face = playerPos.Value + Vector3.up * (shotFaceHeight > 0.01f ? shotFaceHeight : S.stabFaceHeight);
                        shotLook = Vector3.Lerp(w, face, Mathf.Clamp01(S.stabFaceCamLookToFace));
                        Cam.CinematicShot(shotPos, shotLook, realSeconds, S.stabFaceCamMoveTime, S.stabFaceCamReturnTime);
                        return;
                    }
                    Vector3 fromW = shotPos - w; fromW.y = 0f;
                    // 화면이 상처에서 경비 쪽(주인공 → 경비 방향)으로 넘어가 있으면 경비 몸이 가린다
                    bool hidden = !shotValid || (fromW.sqrMagnitude > 0.001f && Vector3.Dot(fromW.normalized, toG) > -0.15f);
                    if (hidden)
                    {
                        Vector3 mid = (playerPos.Value + guardPos.Value) * 0.5f + Vector3.up * 1.0f;
                        foreach (var pos in StabShotCands(w, toG, Vector3.Cross(Vector3.up, toG), null))
                        {
                            if (Blocked(mid, pos - mid) || InsideSolid(pos, FallbackSolidRadius) || OtherGuardNear(pos, tg, OtherGuardRadius)) continue; // 2026-12-28 A묶음 1번
                            shotPos = pos; shotValid = true;
                            break;
                        }
                    }
                }
            }
            if (!shotValid) return;
            if (look.HasValue) shotLook = playerPos.HasValue ? StabLook(look.Value, playerPos.Value) : look.Value;
            Cam.CinematicShot(shotPos, shotLook, realSeconds);
        }

        public void Impact(float amount) { if (Cam != null) Cam.Shake(amount); }

        /// <summary>주먹이 맞은 순간의 가까운 강조 화면(2026-12-14). 어느 타에 낼지 · 간격은 ThirdPersonCamera.PunchShot이 정한다.</summary>
        public void PunchShot(Vector3 hitPoint, bool heavy, bool knockout) { if (Playing && Cam != null) Cam.PunchShot(hitPoint, heavy, knockout); }

        /// <summary>찌르기 화면이 보는 곳: 상처에서 주인공 얼굴(탈) 쪽으로 stabCamLookToFace만큼 옮긴 자리 — 칼 쥔 손과 탈이 한 화면에 들게(2026-12-14)</summary>
        static Vector3 StabLook(Vector3 wound, Vector3 playerFeet)
        {
            return Vector3.Lerp(wound, playerFeet + Vector3.up * 1.55f, Mathf.Clamp01(CombatSettings.Current.stabCamLookToFace));
        }

        // ---------------- 2026-12-22 화면 자리 평가: 가리는 물건이 화면을 덮는 정도 · 역광 ----------------
        static bool IsChar(Component c) => c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<GuardAI>() != null;

        /// <summary>그 자리가 벽 · 상자 안(또는 20cm 안에 붙음)인가</summary>
        static bool InsideSolid(Vector3 pos, float r = 0.2f)
        {
            foreach (var col in Physics.OverlapSphere(pos, r, ~0, QueryTriggerInteraction.Ignore))
                if (!IsChar(col)) return true;
            return false;
        }

        /// <summary>
        /// 화면 앞을 덮는 정도(0~1): pos에서 look을 볼 때, 화면에 고르게 편 선 35개(가로 7 × 세로 5) 가운데
        /// 찍을 대상보다 훨씬 앞(subjectDist의 70% 안)에서 벽 · 상자에 막히는 선의 비율. 바닥(위를 보는 면)과 인물은 세지 않는다.
        /// 가운데 선 하나만 보는 Blocked는 화면 옆 절반을 덮은 상자를 못 잡았다(공중 암살 착지 뒤).
        /// </summary>
        static float ScreenCover(Vector3 pos, Vector3 look, float subjectDist, float depth = 0.7f, bool bounds = false)
        {
            Vector3 fwd = look - pos;
            if (fwd.sqrMagnitude < 1e-4f) return 0f;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 1e-4f) return 0f;
            right.Normalize();
            Vector3 up = Vector3.Cross(fwd, right);
            var cam = Camera.main;
            float tanV = Mathf.Tan((cam != null ? cam.fieldOfView : 60f) * 0.5f * Mathf.Deg2Rad), tanH = tanV * (cam != null ? Mathf.Max(1f, cam.aspect) : 1.78f);
            float len = Mathf.Max(0.4f, subjectDist * depth);
            int hit = 0, n = 0;
            for (int iy = -2; iy <= 2; iy++)
                for (int ix = -3; ix <= 3; ix++)
                {
                    n++;
                    Vector3 d = (fwd + right * (ix / 3f * 0.9f * tanH) + up * (iy / 2f * 0.9f * tanV)).normalized;
                    if (Physics.Raycast(pos, d, out RaycastHit h, len, ~0, QueryTriggerInteraction.Ignore)) { if (h.normal.y < 0.7f && !IsChar(h.collider)) hit++; continue; }
                    if (!bounds) continue;
                    var ray = new Ray(pos, d); // 충돌체 없는 장식(경계 상자)
                    foreach (var b in Occluders(pos))
                    {
                        if (b.Contains(pos) || b.SqrDistance(pos) > len * len) continue;
                        if (b.IntersectRay(ray, out float bd) && bd < len) { hit++; break; }
                    }
                }
            // 충돌체 없는 장식(팔레트 · 상자): 카메라 바로 앞(대상 거리의 40% 안)에서 보는 방향 35° 안에 경계 상자가 있으면 그만큼 더 덮은 것으로 본다
            float nearD = Mathf.Max(0.4f, subjectDist * 0.4f);
            float extra = 0f;
            foreach (var b in Occluders(pos))
            {
                if (b.SqrDistance(pos) > nearD * nearD || b.Contains(pos)) continue;
                Vector3 to = b.center - pos;
                if (Vector3.Angle(fwd, to) < 35f) extra += 0.15f;
            }
            return Mathf.Clamp01(hit / (float)n + extra);
        }

        static Light[] lightCache; static int lightCacheFrame = -1;
        /// <summary>
        /// 빛 방향(−1~+1): subject(찍을 인물) 둘레의 조명이 카메라(pos) 쪽에 있으면 +(순광 — 얼굴 · 몸이 밝게 찍힌다), 인물 뒤에 있으면 −(역광 — 검은 실루엣).
        /// 가까운 조명일수록 크게 센다(1 / (1 + 거리²)). 바로 위 조명 · 인물 전용 윤곽 빛 · 손전등 · 방향광은 세지 않는다.
        /// </summary>
        /// <summary>pos에서 볼 때 밝은 등(방향광 · 인물 테두리 빛 · 손전등 제외)이 점들 가운데 하나와 화면에서 얼마나 가까운가: 18° 밖이면 0, 겹치면 1.</summary>
        static float Glare(Vector3 pos, params Vector3[] pts)
        {
            if (lightCache == null || lightCacheFrame != Time.frameCount) { lightCache = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude); lightCacheFrame = Time.frameCount; }
            float worst = 0f;
            foreach (var l in lightCache)
            {
                if (l == null || !l.enabled || l.intensity <= 0f || l.type == LightType.Directional) continue;
                string nm = l.name;
                if (nm.Contains("Rim") || nm.Contains("Beam") || nm.Contains("Gun")) continue;
                Vector3 d = l.transform.position - pos;
                if (d.sqrMagnitude > 30f * 30f || d.sqrMagnitude < 0.01f) continue;
                foreach (var p in pts) worst = Mathf.Max(worst, 1f - Vector3.Angle(d, p - pos) / 18f);
            }
            return Mathf.Clamp01(worst);
        }

        static float LightSide(Vector3 pos, Vector3 subject)
        {
            if (lightCache == null || lightCacheFrame != Time.frameCount) { lightCache = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude); lightCacheFrame = Time.frameCount; }
            Vector3 c = pos - subject; c.y = 0f;
            if (c.sqrMagnitude < 1e-4f) return 0f;
            c.Normalize();
            float front = 0f, back = 0f;
            foreach (var l in lightCache)
            {
                if (l == null || !l.enabled || l.intensity <= 0f || l.type == LightType.Directional) continue;
                string nm = l.name;
                if (nm.Contains("Rim") || nm.Contains("Beam") || nm.Contains("Gun")) continue;
                Vector3 d = l.transform.position - subject;
                float dist = d.magnitude;
                if (dist > Mathf.Min(l.range, 14f)) continue;
                d.y = 0f;
                float h = d.magnitude;
                if (h < 0.4f) continue;
                float w = 1f / (1f + dist * dist) * Mathf.Clamp01(h / Mathf.Max(0.5f, dist) * 1.5f);
                float dot = Vector3.Dot(d / h, c);
                if (dot > 0f) front += w * dot; else back -= w * dot;
            }
            return (front - back) / (front + back + 1e-4f);
        }

        // 화면을 가릴 수 있는 장식의 경계 상자 목록: 한 프레임에 한 번만 모은다(예전엔 Blocked를 부를 때마다 씬의 모든 MeshRenderer를 훑었다 — 후보 수십 개를 평가하면 수백 번)
        static readonly System.Collections.Generic.List<Bounds> occ = new System.Collections.Generic.List<Bounds>();
        static int occFrame = -1; static Vector3 occAt;
        static System.Collections.Generic.List<Bounds> Occluders(Vector3 near)
        {
            if (occFrame == Time.frameCount && (near - occAt).sqrMagnitude < 12f * 12f) return occ;
            occ.Clear(); occFrame = Time.frameCount; occAt = near;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                var b = r.bounds;
                if (b.size.y < 0.4f || b.size.magnitude > 12f) continue; // 바닥·큰 벽 합본은 물리 검사로 충분
                if (b.SqrDistance(near) > 26f * 26f) continue;
                if (IsChar(r)) continue;
                occ.Add(b);
            }
            return occ;
        }

        /// <summary>그 자리에서 r 안에 벽 · 상자(충돌체 또는 장식 경계 상자)가 있는가. 인물은 세지 않는다.</summary>
        static bool NearClutter(Vector3 pos, float r, Vector3 view)
        {
            view.Normalize(); // 6차: 카메라 뒤 · 옆의 벽은 화면에 안 들어온다 — 보는 쪽(75° 안)에 있는 것만 센다
            // 2026-12-22 5차: 예전엔 둥근 범위 겹침으로 봐서 낮은 카메라(바닥 위 0.9m)에서는 바닥까지 잡혀 늘 참이었다 → 옆(8방향) · 비스듬히 위(4방향) 선으로만 본다
            for (int k = 0; k < 12; k++)
            {
                float a = k * (k < 8 ? 45f : 90f) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(a), k < 8 ? 0f : 0.7f, Mathf.Sin(a)).normalized;
                if (Vector3.Dot(d, view) < 0.25f) continue;
                if (Physics.Raycast(pos, d, out RaycastHit h, r, ~0, QueryTriggerInteraction.Ignore) && !IsChar(h.collider)) return true;
            }
            foreach (var b in Occluders(pos)) // 충돌체 없는 장식: 카메라보다 낮게 끝나는 것(바닥 장식)과 카메라를 품은 넉넉한 상자는 뺀다
                if (b.max.y > pos.y - 0.3f && !b.Contains(pos) && b.SqrDistance(pos) < r * r && Vector3.Dot((b.ClosestPoint(pos) - pos).normalized, view) > 0.25f) return true;
            return false;
        }

        /// <summary>pos에서 look을 볼 때 점들이 화면 어디까지 나가는가: 화면 가운데 0, 가장자리 1(넘으면 화면 밖). 카메라 뒤 · 바로 앞이면 9.</summary>
        /// <summary>점들의 화면 세로 범위(가운데 0, 위 끝 +1, 아래 끝 −1). 카메라 뒤 점은 세지 않는다.</summary>
        static void FrameV(Vector3 pos, Vector3 look, float tanV, out float lo, out float hi, Vector3[] pts)
        {
            lo = 0f; hi = 0f;
            Vector3 fwd = look - pos;
            if (fwd.sqrMagnitude < 1e-4f) return;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 1e-4f) return;
            Vector3 up = Vector3.Cross(fwd, right.normalized);
            bool any = false;
            foreach (var p in pts)
            {
                Vector3 v = p - pos; float z = Vector3.Dot(v, fwd);
                if (z < 0.3f) continue;
                float y = Vector3.Dot(v, up) / (z * tanV);
                if (!any) { lo = hi = y; any = true; } else { lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
            }
        }

        static float FrameMax(Vector3 pos, Vector3 look, float tanV, float tanH, params Vector3[] pts)
        {
            Vector3 fwd = look - pos;
            if (fwd.sqrMagnitude < 1e-4f) return 9f;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 1e-4f) return 9f;
            right.Normalize();
            Vector3 up = Vector3.Cross(fwd, right);
            float m = 0f;
            foreach (var p in pts)
            {
                Vector3 v = p - pos; float z = Vector3.Dot(v, fwd);
                if (z < 0.3f) return 9f;
                m = Mathf.Max(m, Mathf.Max(Mathf.Abs(Vector3.Dot(v, right)) / (z * tanH), Mathf.Abs(Vector3.Dot(v, up)) / (z * tanV)));
            }
            return m;
        }
        /// <summary>가는 선(반지름 없음, 충돌체만)으로 a → b가 막히는가. 인물은 세지 않는다.</summary>
        static bool ThinBlocked(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.01f) return false;
            foreach (var h in Physics.RaycastAll(a, d / len, len, ~0, QueryTriggerInteraction.Ignore))
                if (!IsChar(h.collider)) return true;
            return false;
        }

        static bool Blocked(Vector3 from, Vector3 delta)
        {
            float len = delta.magnitude;
            var hits = Physics.SphereCastAll(from, 0.2f, delta / len, len, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<PlayerController>() != null || h.collider.GetComponentInParent<GuardAI>() != null) continue;
                return true;
            }
            // 충돌체 없는 장식(팔레트·상자 등)도 화면을 가리므로 렌더러 경계로 한 번 더 본다
            var ray = new Ray(from, delta / len);
            foreach (var b in Occluders(from)) // 걸러 둔 목록(켜져 있고, 그림자 전용 아니고, 높이 0.4m 이상 · 대각선 12m 이하, 인물 아님)
            {
                if ((b.center - from).sqrMagnitude > (len + 3f) * (len + 3f)) continue;
                if (b.Contains(from)) continue; // 2026-12-21: 출발점(주인공 얼굴)이 경계 상자 안이면 그 상자로는 판단할 수 없다(비스듬한 상자 · 난간 묶음의 넉넉한 상자 — 공중 암살 자리가 늘 「모두 가림」이었다)
                if (b.IntersectRay(ray, out float dist) && dist < len) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- 들킨 순간

        void OnGuardState(GuardAI g, GuardState prev, GuardState next)
        {
            if (next != GuardState.Alert || prev == GuardState.Alert || g == null || !g.CanSeePlayer) return;
            if (!Playing || Time.unscaledTime - lastDetect < detectCooldown) return;
            // 2026-12-30 맞는 순간 멈춤 1배속 기록(S1 9.53초 · S4 10.09초): 싸우는 도중 경비가 수색 → 경보로 다시 바뀌어도 「들킨 순간」 느린 화면(0.3배 0.6초)이 걸려 전투가 끊겨 보였다
            // → 다시 찾은 것(수색에서 경보)이거나 다른 경비가 이미 경보 중이면(싸움이 이미 시작됨) 느린 화면은 건너뛴다. 처음 들킨 순간(순찰·의심 → 경보)은 그대로
            // 판정 86점 4번: 「수색에서 경보」는 싸움이 끝나고 도망친 뒤 다시 들킨 경우도 있어 뺐다 — 싸우는 중은 InCombat · 다른 경비 경보로 가린다
            bool alreadyFighting = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat;
            if (!alreadyFighting) foreach (var o in GuardAI.All) if (o != null && o != g && o.State == GuardState.Alert) { alreadyFighting = true; break; }
            // 판정 86점 2·3번: 싸우는 중이면 느린 화면뿐 아니라 카메라 끌기(Focus 0.8초) · 흔들기도 건너뛰고, 대기 시간(lastDetect)도 쓰지 않는다
            if (alreadyFighting) return;
            lastDetect = Time.unscaledTime;
            SlowMo(detectSlowScale, detectSlowSeconds);
            alertPulse = 1f;
            var c = Cam;
            if (c != null)
            {
                c.Focus(g.transform, detectFocusSeconds);
                c.Shake(0.9f);
            }
        }

        // ---------------------------------------------------------------- 매 프레임

        bool mapPaused;
        public static bool MapPaused => Instance != null && Instance.mapPaused; // 시험 기록용

        void Update()
        {
            float udt = Time.unscaledDeltaTime;
            TrackGuardMotion();
            UpdateBodyStops(!Playing); // 2026-12-29 둘러싸였을 때 맞음 멈춤(몸에만) 풀기
            // 2026-12-25 Fable 2차 버그: Tab 위에서 보기(작전 지도) 중에는 게임을 멈춘다. 끄면 바로 원래 빠르기로
            if (Playing && ThirdPersonCamera.TopDownNow) { Time.timeScale = 0f; mapPaused = true; return; }
            if (mapPaused) { mapPaused = false; Time.timeScale = 1f; Time.fixedDeltaTime = baseFixedDt; }
            if (Playing)
            {
                float target = Time.unscaledTime < slowUntil ? slowScale : 1f;
                if (Time.unscaledTime < stopUntil)
                {
                    // 히트스톱: 바로 멈춘다(느린 화면보다 더 느릴 때만)
                    stopping = true;
                    Time.timeScale = Mathf.Min(stopScale, target);
                }
                else if (stopping)
                {
                    // 히트스톱 끝: 느린 화면이 걸려 있으면 그 값으로, 아니면 바로 1로(질질 끌지 않게)
                    stopping = false;
                    Time.timeScale = target;
                }
                else
                {
                    // 들어갈 때는 빠르게, 나올 때는 부드럽게
                    float rate = target < Time.timeScale ? 14f : 3.5f;
                    Time.timeScale = Mathf.MoveTowards(Time.timeScale, target, rate * udt);
                }
                Time.fixedDeltaTime = baseFixedDt * Time.timeScale;
                if (Time.unscaledTime >= slowUntil) slowScale = 1f;
            }
            else
            {
                // 일시정지·결과 화면은 GameManager가 시간을 관리한다
                slowUntil = 0f; slowScale = 1f; stopUntil = 0f; stopping = false;
                if (Time.fixedDeltaTime != baseFixedDt && Time.timeScale >= 0.999f) Time.fixedDeltaTime = baseFixedDt;
            }

            // 화면 효과 가중치
            alertPulse = Mathf.MoveTowards(alertPulse, 0f, udt * 0.8f);
            if (alertVol != null) alertVol.weight = Mathf.SmoothStep(0f, 1f, alertPulse);
            takedownHold -= udt;
            // 2026-12-28 A묶음 1번 (303_1): 자리를 고른 뒤 다른 경비가 걸어 들어오면 다시 고른다(0.25초에 한 번). 못 고르면 ThirdPersonCamera가 그 경비를 숨긴다
            if (takedownHold > 0f && shotValid && faceArgsValid && Time.unscaledTime > reshotAt && OtherGuardNear(shotPos, shotTarget, IntruderRadius))
            {
                reshotAt = Time.unscaledTime + 0.25f;
                float left = Mathf.Max(0.2f, faceArgs.seconds - (Time.unscaledTime - faceArgsAt));
                Reshots++;
                bool ok = TryFaceShot(faceArgs.wound, faceArgs.feet, faceArgs.toG, shotTarget, faceSide, left);
                Debug.Log($"[ActionDirector] 연출 화면 자리에 다른 경비가 들어옴 → 다시 고름 {(ok ? "성공" : "실패(그 경비를 숨김)")}");
            }
            if (takedownHold <= 0f && ThirdPersonCamera.ShotSubject != null) { ThirdPersonCamera.ShotSubject = null; shotTarget = null; faceArgsValid = false; }
            if (takedownVol != null)
            {
                float want = takedownHold > 0f ? 1f : 0f;
                takedownVol.weight = Mathf.MoveTowards(takedownVol.weight, want, udt * (want > takedownVol.weight ? 8f : 2.5f));
            }
        }
    }
}

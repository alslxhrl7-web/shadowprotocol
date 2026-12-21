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
                adj.saturation.value = -50f;
                adj.contrast.value = 12f;
                var v = p.Add<Vignette>(true);
                v.color.value = Color.black;
                v.intensity.value = 0.45f;
                v.smoothness.value = 0.55f;
            });
        }

        void OnEnable() { GuardAI.StateChanged += OnGuardState; }
        void OnDisable()
        {
            GuardAI.StateChanged -= OnGuardState;
            if (inst == this && GameManager.Instance != null && GameManager.Instance.Flow == GameManager.FlowState.Playing) ResetTime();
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
        public void HitStop(float realSeconds, float scale = 0.03f)
        {
            if (!Playing || realSeconds <= 0f) return;
            stopScale = Mathf.Clamp(scale, 0.001f, 1f);
            stopUntil = Mathf.Max(stopUntil, Time.unscaledTime + realSeconds);
            // 이번 프레임부터 바로(다음 Update를 기다리면 한 프레임 늦게 멈춘다). 되돌리는 것은 Update가 한다
            stopping = true;
            Time.timeScale = Mathf.Min(Time.timeScale, stopScale);
            Time.fixedDeltaTime = baseFixedDt * Time.timeScale;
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
                if (Blocked(mid, pos - mid)) continue;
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
            takedownHold = Mathf.Max(takedownHold, holdSeconds + 0.1f);
            TryFaceShot(wound, playerAt, shotForward, g, 0, holdSeconds);
        }

        Vector3 shotPos, shotLook;
        bool shotValid;
        // 2026-12-21 공중 암살도 앞쪽 옆 화면: 이번 연출의 얼굴 높이 · 경비가 눕는지 · 주인공이 보는 방향(Takedown이 정하고 HoldTakedownShot이 이어 쓴다)
        float shotFaceHeight; bool shotLying; Vector3 shotForward;

        // ---------------- 2026-12-15 찌르기: 탈이 보이는 앞쪽 화면 ----------------
        // 사용자 지시 "찌르기 · 등 뒤 암살 순간에 주인공 얼굴(하회탈)이 안 보인다": 오른쪽 어깨 너머 자리는 주인공 뒤통수만 보였다.
        // 주인공 얼굴에서 정면(toG)을 stabFaceCamAngle만큼 옆으로 돌린 방향, stabFaceCamDistance 떨어진 자리(경비 옆)에 서서
        // 탈과 상처 사이를 본다 → 탈 3/4 · 칼 쥔 손 · 경비 옆구리가 한 화면. 경비 몸 · 벽 · 소품이 가리면 반대쪽, 그다음 더 옆 · 가까운 자리.
        int faceSide; // 지금 잡은 앞쪽 자리의 쪽(+1 오른쪽 / −1 왼쪽, 0 = 앞쪽 자리 아님)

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
            for (int i = 0; i < 28; i++)
            {
                // 2026-12-21 3차: 칼은 오른손에 있다 — 먼저 고른 쪽(first)에서 45° · 57° · 69°를 다 본 뒤에 반대쪽으로 넘어간다(반대쪽에서는 칼 쥔 손이 두 몸에 가린다)
                int k = i % 14; bool high = i >= 14;
                int step = k < 3 ? k : k < 6 ? k - 3 : 3 + (k - 6) / 2;
                float sign = k < 3 ? first : k < 6 ? -first : (k % 2 == 0 ? first : -first);
                float ang = step < 4 ? Mathf.Min(angCap, ang0 + 12f * step) : step == 4 ? 100f : step == 5 ? 125f : 150f;
                float dist = step == 0 && !high ? d0 : Mathf.Max(S.stabFaceCamMinDistance, d0 * 0.88f);
                float rad = ang * Mathf.Deg2Rad;
                Vector3 pos = face + (toG * Mathf.Cos(rad) + right * (sign * Mathf.Sin(rad))) * dist + Vector3.up * (S.stabFaceCamUp + (high ? 0.6f : 0f));
                if (BodyHides(pos, face, S.stabFaceCamBodyRadius, target, true, shotLying) || BodyHides(pos, hand, S.stabFaceCamHandRadius, target, false, shotLying)) continue; // 경비 몸
                if (Blocked(face, pos - face)) continue; // 벽 · 소품
                Vector3 look = Vector3.Lerp(wound, face, Mathf.Clamp01(S.stabFaceCamLookToFace));
                c.CinematicShot(pos, look, seconds, S.stabFaceCamMoveTime, S.stabFaceCamReturnTime);
                shotPos = pos; shotLook = look; shotValid = true; faceSide = sign > 0f ? 1 : -1;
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
                            if (Blocked(mid, pos - mid)) continue;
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
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                var b = r.bounds;
                if (b.size.y < 0.4f || b.size.magnitude > 12f) continue; // 바닥·큰 벽 합본은 위 물리 검사로 충분
                if ((b.center - from).sqrMagnitude > (len + 3f) * (len + 3f)) continue;
                if (b.Contains(from)) continue; // 2026-12-21: 출발점(주인공 얼굴)이 경계 상자 안이면 그 상자로는 판단할 수 없다(비스듬한 상자 · 난간 묶음의 넉넉한 상자 — 공중 암살 자리가 늘 「모두 가림」이었다)
                if (r.GetComponentInParent<PlayerController>() != null || r.GetComponentInParent<GuardAI>() != null) continue;
                if (b.IntersectRay(ray, out float dist) && dist < len) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- 들킨 순간

        void OnGuardState(GuardAI g, GuardState prev, GuardState next)
        {
            if (next != GuardState.Alert || prev == GuardState.Alert || g == null || !g.CanSeePlayer) return;
            if (!Playing || Time.unscaledTime - lastDetect < detectCooldown) return;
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

        void Update()
        {
            float udt = Time.unscaledDeltaTime;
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
            if (takedownVol != null)
            {
                float want = takedownHold > 0f ? 1f : 0f;
                takedownVol.weight = Mathf.MoveTowards(takedownVol.weight, want, udt * (want > takedownVol.weight ? 8f : 2.5f));
            }
        }

        void ResetTime()
        {
            Time.timeScale = 1f;
            Time.fixedDeltaTime = baseFixedDt;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 3인칭 어깨너머 카메라. 마우스 yaw/pitch(감도·Y반전·FOV는 설정), 휠 줌, SphereCast 충돌.
    /// - 최소 거리 0.8m: 뒤가 막히면 0까지 당기지 않고 카메라를 들어 올려 내려다본다. 그래도 가까우면 캐릭터를 반투명하게.
    /// - 큰 소품(CameraFadeable)은 카메라를 당기지 않고 반투명해진다.
    /// - 타이틀·브리핑에서는 기지 전체를 천천히 도는 연출 카메라.
    /// Tab/V로 TopDownCamera(전술 시점) 전환. 조준 중에는 어깨 가까이 당긴다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Camera))]
    public class ThirdPersonCamera : MonoBehaviour
    {
        public PlayerController player;
        public TopDownCamera topDown;
        public PlayerTools tools;

        [Header("Mouse (감도·반전은 GameSettings)")]
        public float minPitch = -30f;
        public float maxPitch = 70f;

        [Header("Distance (wheel)")]
        public float distance = 4f;
        public float minDistance = 1.6f;
        public float maxDistance = 7f;
        public float zoomStep = 0.8f;
        public float aimDistance = 2.4f;
        [Tooltip("벽에 막혀도 이 거리보다 가까이 오지 않는다(대신 카메라를 들어 올린다)")]
        public float minCameraDistance = 0.8f;
        public float maxRaise = 1.2f;

        [Header("Framing")]
        public float standPivotHeight = 1.6f;
        // 웅크림 9차(머리 꼭대기 1.10~1.15m)에 맞춤(2026-11-30 게임 측정, 줌 4m·pitch 15): 서기 화면 키 0.298·세로 가운데 0.372 ↔ 1.10/0.70에서 대기 0.270/0.393, 걷기 0.290/0.389
        public float crouchPivotHeight = 1.10f;
        public Vector3 shoulderOffset = new Vector3(0.45f, 0f, 0f);
        public Vector3 aimShoulderOffset = new Vector3(0.7f, 0.1f, 0f);
        public float followSharpness = 14f;

        [Header("Collision")]
        public float collisionRadius = 0.25f;
        public LayerMask collisionMask = ~0;
        public float fadePlayerDistance = 1.3f;
        public float hidePlayerDistance = 0.45f;

        [Header("FOV")]
        public float runFovBoost = 6f;
        public float topDownFov = 38f;

        [Header("Title orbit")]
        public Vector3 orbitCenter = new Vector3(-12f, 0f, 0f);
        public float orbitRadius = 34f;
        public float orbitHeight = 19f;
        public float orbitSpeed = 4f;

        public bool startTopDown;

        public bool IsTopDown { get; private set; }
        public float Yaw => yaw;
        public float Pitch => pitch;
        public float CurrentDistance => currentDist;
        public float CurrentRaise => raise;
        /// <summary>진단용(PlayTour가 카메라가 붙을 때 기록): 이번 프레임 뒤 허용 거리·위 공간·대체 자세·옆 이동·피벗 둘레 겹침</summary>
        public string DebugState => $"시야막힘 {(dbgLos ? 1 : 0)} 가운데 {losCenter:0.00} 뒤허용 {dbgAllowed:0.00} 최종 {dbgFinal:0.00} 들기 {raise:0.00}/{dbgWantRaise:0.00} 옆 {sideShift:0.00}/{dbgWantSide:0.00} 대체 {(dbgFallback ? 1 : 0)} 피벗겹침 {PivotOverlapCount()} 막은것 {dbgBlocker} 어깨-피벗 {dbgShoulder:0.00} pitch {pitch:0}";
        string dbgBlocker = "-";
        readonly Collider[] overlapBuf = new Collider[16];
        int PivotOverlapCount()
        {
            if (player == null) return 0;
            int n = Physics.OverlapSphereNonAlloc(smoothPivot, collisionRadius, overlapBuf, collisionMask, QueryTriggerInteraction.Ignore), k = 0;
            for (int i = 0; i < n; i++) if (!IsIgnored(overlapBuf[i])) k++;
            return k;
        }
        float dbgAllowed, dbgFinal, dbgWantRaise, dbgWantSide, dbgShoulder;
        bool dbgFallback;

        float yaw, pitch = 15f, targetDist, currentDist, pivotHeight, raise, orbitAngle = 200f, backLimit = 99f, sideShift;
        // 뒤·위가 모두 막혔을 때 시험해 볼 옆 위치(피벗 기준 오른쪽 +, m)
        // 2026-12-11: 0(문 한가운데)·±0.3 추가 — 금고 문틀을 나설 때 어깨 자리가 문설주에 막혀도 가운데로 빠질 길이 없었다
        static readonly float[] sideCandidates = { 1.1f, 0f, 0.3f, -0.3f, -0.6f, -1.1f };
        Vector3 smoothPivot;
        Camera cam;
        readonly List<Renderer> playerRenderers = new List<Renderer>();
        CameraFadeable playerFade;
        bool playerHidden;
        readonly Dictionary<Collider, bool> ignoreCache = new Dictionary<Collider, bool>();
        readonly RaycastHit[] hits = new RaycastHit[24];

        void Start()
        {
            cam = GetComponent<Camera>();
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (topDown == null) topDown = GetComponent<TopDownCamera>();
            if (tools == null && player != null) tools = player.GetComponent<PlayerTools>();
            if (player != null)
            {
                yaw = player.transform.eulerAngles.y;
                foreach (var r in player.GetComponentsInChildren<Renderer>())
                    if (r.enabled && !(r is LineRenderer)) playerRenderers.Add(r);
                playerFade = player.GetComponentInChildren<CameraFadeable>();
            }
            targetDist = currentDist = distance;
            pivotHeight = standPivotHeight;
            smoothPivot = Pivot();
            SetTopDown(startTopDown);
            if (cam != null) cam.fieldOfView = GameSettings.Fov;
            ApplyLayerCulling(cam);
        }

        public const string SmallDetailLayer = "SmallDetail";
        public const float SmallDetailCullDistance = 30f;

        /// <summary>작은 장식 층은 30m 넘으면 그리지 않는다(Camera.layerCullDistances는 씬에 저장되지 않아 실행 때 설정)</summary>
        public static void ApplyLayerCulling(Camera c)
        {
            if (c == null) return;
            int l = LayerMask.NameToLayer(SmallDetailLayer);
            if (l < 0) return;
            var d = new float[32];
            d[l] = SmallDetailCullDistance;
            c.layerCullDistances = d; // layerCullSpherical은 빌트인 렌더러 전용이라 HDRP에선 경고만 남겨 뺐다(2026-12-08)
        }

        public void SetAngles(float newYaw, float newPitch)
        {
            yaw = newYaw;
            pitch = Mathf.Clamp(newPitch, minPitch, maxPitch);
        }

        /// <summary>플레이 시작 시 플레이어 등 뒤로 바로 옮긴다(타이틀 연출 카메라에서 전환)</summary>
        public void SnapBehindPlayer()
        {
            if (player == null) return;
            yaw = player.transform.eulerAngles.y;
            pitch = 15f;
            pivotHeight = player.IsCrouching ? crouchPivotHeight : standPivotHeight;
            smoothPivot = Pivot();
            raise = 0f;
            sideShift = 0f;
            losCenter = 0f;
            currentDist = targetDist;
            LateUpdate();
        }

        public void SetTopDown(bool on)
        {
            IsTopDown = on;
            if (topDown != null)
            {
                topDown.enabled = on;
                if (on) topDown.Snap();
            }
            if (cam != null && on) cam.fieldOfView = topDownFov;
            if (on) ShowPlayer(true);
        }

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            if (!GameManager.GameplayActive) return;
            if (GameUI.Instance != null && GameUI.Instance.PuzzleOpen) { if (Cursor.lockState == CursorLockMode.Locked) LockCursor(false); return; }
            if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.V)) SetTopDown(!IsTopDown);
        }

        Vector3 Pivot() => player != null ? player.transform.position + Vector3.up * pivotHeight : transform.position;

        void LateUpdate()
        {
            if (player == null || cam == null) return;
            var gm = GameManager.Instance;
            if (gm != null && (gm.Flow == GameManager.FlowState.Title || gm.Flow == GameManager.FlowState.Briefing))
            {
                Orbit(Time.unscaledDeltaTime);
                return;
            }
            if (IsTopDown) return;
            if (gm != null && gm.Flow == GameManager.FlowState.Paused) return;
            Step(Time.deltaTime);
        }

        /// <summary>카메라 한 프레임 계산(테스트에서는 dt를 직접 넘겨 여러 번 호출)</summary>
        public void Step(float dt)
        {

            if (GameManager.GameplayActive && Cursor.lockState == CursorLockMode.Locked)
            {
                float sens = GameSettings.MouseSensitivity;
                float mx = Input.GetAxis("Mouse X"), my = Input.GetAxis("Mouse Y");
                if (Mathf.Abs(mx) + Mathf.Abs(my) > 0.01f) lastLookInput = Time.unscaledTime;
                yaw += mx * sens;
                pitch -= my * sens * (GameSettings.InvertY ? -1f : 1f);
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(wheel) > 0.0001f)
                    targetDist = Mathf.Clamp(targetDist - Mathf.Sign(wheel) * zoomStep, minDistance, maxDistance);
            }
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

            bool aiming = tools != null && tools.Aiming;
            float udt = Time.unscaledDeltaTime > 0f ? Mathf.Min(Time.unscaledDeltaTime, 0.1f) : dt;
            crouchBlend = Mathf.Lerp(crouchBlend, player.IsCrouching ? 1f : 0f, 1f - Mathf.Exp(-5f * dt));
            runBlend = Mathf.Lerp(runBlend, player.IsRunning ? 1f : 0f, 1f - Mathf.Exp(-3f * dt));
            UpdateFocus(udt);
            AutoSteer(dt, aiming);
            float wantPivot = player.IsCrouching ? crouchPivotHeight : standPivotHeight;
            // 낮은 천장(환기구·덕트 1.35m): 피벗 + 충돌 구가 천장에 닿으면 SphereCast가 시작부터 겹쳐 카메라가 머리까지 당겨졌다
            // (피벗 1.10 + 반지름 0.25 = 1.35, 2026-11-30 실측 거리 0 = 1인칭). 플레이어 둘레의 천장 아래로 피벗을 내린다.
            wantPivot = Mathf.Max(0.6f, Mathf.Min(wantPivot, CeilingAbovePlayer() - collisionRadius - 0.06f));
            pivotHeight = Mathf.Lerp(pivotHeight, wantPivot, 1f - Mathf.Exp(-8f * dt));
            smoothPivot = Vector3.Lerp(smoothPivot, Pivot(), 1f - Mathf.Exp(-followSharpness * dt));

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

            // 1) 피벗 → 어깨 지점(옆벽에 붙었을 때 어깨 오프셋이 벽을 뚫지 않게)
            Vector3 right = rot * Vector3.right;
            Vector3 side = rot * (aiming ? aimShoulderOffset : Vector3.Lerp(shoulderOffset, crouchShoulderOffset, crouchBlend));
            side *= 1f - losCenter; // 피벗 → 카메라 시야가 막히면 어깨 오프셋을 줄여 가운데로(아래 4) 참고)
            Vector3 shoulder = ClipOffset(smoothPivot, side);

            // 2) 어깨 → 뒤쪽. 0.8m보다 가까워지면 0으로 당기는 대신 카메라를 들어 올린다.
            Vector3 back = rot * Vector3.back;
            // 어쌔신 크리드식 구도: 웅크리면 가깝고 낮게(긴장감), 달리면 살짝 멀리(속도감)
            float stanceMul = Mathf.Lerp(1f, crouchDistanceScale, crouchBlend) * Mathf.Lerp(1f, runDistanceScale, runBlend);
            float want = aiming ? Mathf.Min(aimDistance, targetDist) : Mathf.Max(minDistance, targetDist * stanceMul);
            float allowed = CastDistance(shoulder, back, want);
            dbgBlocker = allowed < want - 0.01f && lastHit != null ? lastHit.name : "-";
            float wantRaise = 0f, wantSide = 0f;
            bool fallback = false, sided = false;
            if (allowed < minCameraDistance && want > minCameraDistance)
            {
                float upRoom = CastDistance(shoulder, Vector3.up, maxRaise);
                float bestA = allowed;
                backLimit = want;
                for (float r = 0.3f; r <= maxRaise + 0.001f; r += 0.3f)
                {
                    if (r > upRoom) break;
                    float a2 = CastDistance(shoulder + Vector3.up * r, back, want);
                    // 들어 올린 자리에서 플레이어가 보여야 한다(벽 위로 넘어가는 자리는 제외)
                    Vector3 cand = shoulder + Vector3.up * r + back * a2;
                    Vector3 toCand = cand - smoothPivot;
                    float cl = toCand.magnitude;
                    if (cl > 0.05f && CastDistance(smoothPivot, toCand / cl, cl) < cl - 0.06f) continue;
                    if (a2 > bestA + 0.05f) { bestA = a2; wantRaise = r; }
                    if (a2 >= minCameraDistance) break;
                }
                if (bestA < minCameraDistance)
                {
                    // 뒤가 높은 벽이면 머리 위에서 내려다본다(카메라–플레이어 거리는 들어 올린 높이만큼 확보)
                    wantRaise = Mathf.Min(upRoom, maxRaise);
                    backLimit = Mathf.Max(allowed, 0.05f);
                    fallback = true;
                }

                // 문틀 안에서 옆을 볼 때처럼 뒤도 위(상인방)도 막히면 카메라를 옆(문 통로 쪽)으로 비켜 세운다
                if (!aiming)
                {
                    Vector3 rc = shoulder + Vector3.up * wantRaise + back * (fallback ? backLimit : Mathf.Min(bestA, want));
                    float bestScore = (rc - smoothPivot).magnitude;
                    if (bestScore < 1.0f)
                    {
                        float baseSide0 = Vector3.Dot(side, right);
                        foreach (float s in sideCandidates)
                        {
                            Vector3 o = ClipOffset(smoothPivot, right * s);
                            float a2 = CastDistance(o, back, want);
                            Vector3 c2 = o + back * a2;
                            Vector3 toC = c2 - smoothPivot;
                            float sc = toC.magnitude;
                            if (sc < 0.05f || CastDistance(smoothPivot, toC / sc, sc) < sc - 0.06f) continue;
                            // 지금 서 있는 자리에 가까운 후보를 조금 더 선호해 좌우로 튀지 않게
                            if (Mathf.Abs(baseSide0 + sideShift - s) < 0.2f) sc += 0.2f;
                            if (sc > bestScore + 0.15f) { bestScore = sc; wantSide = s; sided = true; }
                        }
                        if (sided) { wantRaise = 0f; fallback = false; backLimit = want; }
                    }
                }
            }
            float baseSide = Vector3.Dot(side, right);
            float wantShift = sided ? wantSide - baseSide : 0f;
            // 2026-12-12: 뒤가 막혀 거리는 즉시 당겨지는데(벽 뚫지 않게) 들기·비키기는 천천히 따라가 그 사이 몇 프레임 동안
            // 화면이 헬멧에 붙거나 주인공이 사라졌다(잠입 시험 22~32회 · 플레이 시험 18~25회, 모두 모퉁이 · 문틀에서 잠깐).
            // 뒤 허용이 최소 거리보다 짧은 동안은 빠져나갈 자리로 빨리 옮긴다.
            bool blocked = allowed < minCameraDistance && want > minCameraDistance;
            sideShift = Mathf.Lerp(sideShift, wantShift, 1f - Mathf.Exp(-(blocked ? 22f : 8f) * dt));
            if (Mathf.Abs(sideShift) > 0.01f) shoulder = ClipOffset(smoothPivot, side + right * sideShift);

            raise = Mathf.Lerp(raise, wantRaise, 1f - Mathf.Exp(-(wantRaise > raise ? (blocked ? 30f : 12f) : 4f) * dt));
            // 실제 어깨 지점에서 위 공간을 다시 재서 들어 올린 높이가 상인방을 넘지 않게
            float usedRaise = raise > 0.01f ? Mathf.Min(raise, CastDistance(shoulder, Vector3.up, raise)) : 0f;
            Vector3 raisedShoulder = shoulder + Vector3.up * usedRaise;
            // 거리는 항상 실제(들어 올리는·비켜 서는 중인) 지점에서 다시 잰다: 움직이는 동안 벽을 뚫지 않는다
            float finalAllowed = Mathf.Min(CastDistance(raisedShoulder, back, want), wantRaise > 0f ? backLimit : want);
            if (finalAllowed < currentDist) currentDist = finalAllowed;
            else currentDist = Mathf.Lerp(currentDist, finalAllowed, 1f - Mathf.Exp(-5f * dt));

            Vector3 pos = raisedShoulder + back * currentDist;
            // 4) 피벗 → 카메라를 곧게 잇는 선 검사(2026-12-12 빌드 49: 피벗 → 어깨, 어깨 → 뒤 두 구간은 비어도 곧은 선이 문틀 모서리를 지나
            //    사무실 문간에서 주인공이 벽 뒤에 가려졌다). 막히면 다음 프레임부터 어깨 오프셋을 빠르게 줄이고, 이번 프레임은 막힌 자리 앞으로 당긴다
            {
                Vector3 tc = pos - smoothPivot; float tl = tc.magnitude;
                bool losBlocked = false;
                if (tl > 0.1f)
                {
                    float free = CastDistance(smoothPivot, tc / tl, tl, losRadius);
                    if (free < tl - 0.08f) { losBlocked = true; if (free > 0.3f) pos = smoothPivot + tc / tl * free; } // 피벗이 벽에 겹친 경우(0.3m 안)는 당기지 않는다(머리 속으로 들어감)
                }
                losCenter = Mathf.MoveTowards(losCenter, losBlocked ? 1f : 0f, dt * (losBlocked ? 6f : 1.2f));
                dbgLos = losBlocked;
            }
            dbgAllowed = allowed; dbgFinal = finalAllowed; dbgWantRaise = wantRaise; dbgWantSide = wantSide; dbgFallback = fallback; dbgShoulder = (shoulder - smoothPivot).magnitude;
            Quaternion finalRot = rot;
            if (raise > 0.01f)
            {
                // 들어 올린 만큼 플레이어를 내려다본다
                Vector3 look = (shoulder + rot * Vector3.forward * 2f) - pos;
                if (look.sqrMagnitude > 0.01f)
                    finalRot = Quaternion.Slerp(rot, Quaternion.LookRotation(look, Vector3.up), Mathf.Clamp01(raise / maxRaise));
            }
            if (handheld) ApplyHandheld(dt, aiming, ref pos, ref finalRot);
            ApplyShake(udt, ref finalRot);
            ApplyShot(udt, ref pos, ref finalRot);
            transform.SetPositionAndRotation(pos, finalRot);

            float fov =GameSettings.Fov + (player.IsRunning ? runFovBoost : 0f) - (aiming ? 6f : 0f);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-6f * dt));

            UpdateFades(smoothPivot, pos);

            float camToPivot = Vector3.Distance(pos, smoothPivot);
            if (playerFade != null && camToPivot < fadePlayerDistance) playerFade.SetTarget(Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(hidePlayerDistance, fadePlayerDistance, camToPivot)));
            ShowPlayer(camToPivot > hidePlayerDistance);
        }

        [Header("시점 자동 보정(2026-12-11 플레이 점검: 모퉁이·좁은 복도에서 카메라가 벽을 봄)")]
        [Tooltip("마우스를 이 시간(초) 놓은 채 움직이면 시점이 이동 방향 뒤로 천천히 돈다")]
        public float followDelay = 1.5f;
        [Tooltip("이동 방향 따라가기 최대 속도(도/초)")]
        public float followRate = 45f;
        [Tooltip("등 뒤 공간이 좁을 때 열린 쪽으로 돌리는 최대 속도(도/초)")]
        public float feelerRate = 110f;
        float lastLookInput = -99f;

        /// <summary>
        /// 카메라 더듬이와 이동 방향 따라가기. 마우스를 움직이는 동안(0.35초)은 손대지 않아 플레이어와 싸우지 않는다.
        /// ① 더듬이: 지난 프레임 뒤 허용 거리가 1.6m보다 짧으면 시점 ±40° 뒤쪽 공간을 재서 넓은 쪽으로 돌린다.
        /// ② 따라가기: 마우스를 followDelay 넘게 놓고 걸으면 이동 방향 뒤로 돈다(카메라 쪽으로 걸어올 때는 하지 않음).
        /// </summary>
        void AutoSteer(float dt, bool aiming)
        {
            if (aiming || focusTarget != null || player == null || dt <= 0f) return;
            if (Time.unscaledTime - lastLookInput < 0.35f) return;
            Vector3 v = player.PlanarVelocity;
            float spd = v.magnitude;
            if (spd < 0.3f) return;
            float moveYaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
            float off = Mathf.DeltaAngle(yaw, moveYaw);

            float tight = Mathf.InverseLerp(1.6f, 0.5f, dbgAllowed);
            if (tight > 0f)
            {
                float want = Mathf.Max(minDistance, targetDist);
                float l = CastDistance(smoothPivot, Quaternion.Euler(0f, yaw - 40f, 0f) * Vector3.back, want);
                float rr = CastDistance(smoothPivot, Quaternion.Euler(0f, yaw + 40f, 0f) * Vector3.back, want);
                float diff = rr - l;
                if (Mathf.Abs(diff) > 0.3f)
                {
                    float dir = Mathf.Sign(diff);
                    // 이동 방향과 반대로 돌리면 앞이 안 보이므로, 이동 방향 쪽이거나 어긋남이 작을 때만
                    if (dir * off >= 0f || Mathf.Abs(off) < 50f)
                        yaw += dir * feelerRate * tight * Mathf.Clamp01(Mathf.Abs(diff) / 1.5f) * dt;
                }
            }

            if (Time.unscaledTime - lastLookInput > followDelay && Mathf.Abs(off) > 12f && Mathf.Abs(off) < 135f)
            {
                float k = followRate * Mathf.Clamp01(spd / Mathf.Max(0.1f, player.walkSpeed)) * dt;
                yaw = Mathf.MoveTowardsAngle(yaw, moveYaw, k);
            }
        }

        [Header("자세별 구도(어쌔신 크리드식)")]
        [Tooltip("웅크리면 카메라 거리 배율(기본 4m → 2.8m). 화면 속 키를 서 있을 때와 비슷하게(2026-11-30 9차)")]
        public float crouchDistanceScale = 0.70f;
        [Tooltip("달리면 카메라 거리 배율")]
        public float runDistanceScale = 1.12f;
        public Vector3 crouchShoulderOffset = new Vector3(0.6f, 0f, 0f);
        float crouchBlend, runBlend;

        // ---------------- 연출(ActionDirector가 호출) ----------------
        Transform focusTarget;
        float focusUntil;
        float shake, shakeTime;
        Vector3 shotPos, shotLook;
        float shotUntil, shotWeight;

        /// <summary>잠깐 대상 쪽으로 시선을 돌린다(들킨 순간 그 경비 쪽). 이후 조작은 그대로.</summary>
        public void Focus(Transform target, float realSeconds)
        {
            focusTarget = target;
            focusUntil = Time.unscaledTime + realSeconds;
        }

        /// <summary>충격 흔들림(1 = 강한 타격)</summary>
        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }

        /// <summary>잠깐 지정한 자리에서 지정한 곳을 보는 샷(암살 측면 클로즈업)</summary>
        public void CinematicShot(Vector3 pos, Vector3 lookAt, float realSeconds)
        {
            shotPos = pos;
            shotLook = lookAt;
            shotUntil = Time.unscaledTime + realSeconds;
        }

        void UpdateFocus(float udt)
        {
            if (focusTarget == null || Time.unscaledTime > focusUntil) { focusTarget = null; return; }
            Vector3 d = focusTarget.position + Vector3.up * 1.4f - (player.transform.position + Vector3.up * pivotHeight);
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            if (flat.sqrMagnitude < 0.01f) return;
            float ty = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float k = 1f - Mathf.Exp(-7f * udt);
            yaw = Mathf.LerpAngle(yaw, ty, k);
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(12f - Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg, minPitch, 30f), k * 0.6f);
        }

        void ApplyShake(float udt, ref Quaternion rot)
        {
            if (shake <= 0.001f) { shake = 0f; return; }
            shakeTime += udt * 28f;
            float a = shake * shake * 2.2f; // 도
            float x = (Mathf.PerlinNoise(shakeTime, 1.3f) - 0.5f) * 2f * a;
            float y = (Mathf.PerlinNoise(4.1f, shakeTime) - 0.5f) * 2f * a;
            float z = (Mathf.PerlinNoise(shakeTime, 7.7f) - 0.5f) * 2f * a * 0.6f;
            rot = rot * Quaternion.Euler(x, y, z);
            shake = Mathf.MoveTowards(shake, 0f, udt * 2.2f);
        }

        void ApplyShot(float udt, ref Vector3 pos, ref Quaternion rot)
        {
            float want = Time.unscaledTime < shotUntil ? 1f : 0f;
            shotWeight = Mathf.MoveTowards(shotWeight, want, udt * (want > shotWeight ? 7f : 2.5f));
            if (shotWeight <= 0.001f) return;
            float w = Mathf.SmoothStep(0f, 1f, shotWeight);
            Vector3 look = shotLook - shotPos;
            if (look.sqrMagnitude < 0.0001f) return;
            pos = Vector3.Lerp(pos, shotPos, w);
            rot = Quaternion.Slerp(rot, Quaternion.LookRotation(look, Vector3.up), w);
        }

        [Header("핸드헬드(사실감)")]
        [Tooltip("걸음에 맞춘 미세한 상하·좌우 흔들림과 손에 든 카메라 같은 느린 떨림")]
        public bool handheld = true;
        public float swayIdleDeg = 0.15f;
        public float swayMoveDeg = 0.3f;
        public float bobWalk = 0.012f;
        public float bobRun = 0.03f;
        public float bobCrouch = 0.008f;
        float bobPhase, swayTime, moveBlend;

        void ApplyHandheld(float dt, bool aiming, ref Vector3 pos, ref Quaternion rot)
        {
            Vector3 v = player.PlanarVelocity;
            float spd = v.magnitude;
            moveBlend = Mathf.Lerp(moveBlend, Mathf.Clamp01(spd / Mathf.Max(0.1f, player.walkSpeed)), 1f - Mathf.Exp(-4f * dt));
            // 걸음 수/초: 웅크림 1.7, 걷기 1.8 → 달리기 2.8(한 걸음마다 한 번 출렁임)
            float runT = Mathf.InverseLerp(player.walkSpeed, player.runSpeed, spd);
            float steps = spd < 0.1f ? 0f : (player.IsCrouching ? 1.7f : Mathf.Lerp(1.8f, 2.8f, runT));
            bobPhase += dt * steps * Mathf.PI;
            float amp = player.IsCrouching ? bobCrouch : Mathf.Lerp(bobWalk, bobRun, runT);
            if (aiming) amp *= 0.4f;
            float bob = (Mathf.Abs(Mathf.Sin(bobPhase)) - 0.5f) * 2f * amp * moveBlend;
            float side = Mathf.Sin(bobPhase) * amp * 0.5f * moveBlend; // 왼발·오른발에 따라 좌우로

            swayTime += dt;
            float sway = Mathf.Lerp(swayIdleDeg, swayMoveDeg, moveBlend) * (player.IsRunning ? 1.6f : 1f) * (aiming ? 0.5f : 1f);
            float nx = (Mathf.PerlinNoise(swayTime * 0.35f, 0.17f) - 0.5f) * 2f * sway;
            float ny = (Mathf.PerlinNoise(3.7f, swayTime * 0.29f) - 0.5f) * 2f * sway;
            float nz = (Mathf.PerlinNoise(swayTime * 0.23f, 8.1f) - 0.5f) * sway;

            pos += rot * new Vector3(side, bob, 0f);
            rot = rot * Quaternion.Euler(nx, ny, nz);
        }

        void Orbit(float dt)
        {
            orbitAngle += orbitSpeed * dt;
            float a = orbitAngle * Mathf.Deg2Rad;
            Vector3 pos = orbitCenter + new Vector3(Mathf.Sin(a) * orbitRadius, orbitHeight, Mathf.Cos(a) * orbitRadius);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(orbitCenter + Vector3.up * 2f - pos, Vector3.up));
            cam.fieldOfView = 50f;
            ShowPlayer(true);
        }

        [Tooltip("카메라를 가리는 소품의 알파. 0.28이면 소품이 또렷한 유령처럼 남아(2026-12-11 점검) 더 낮춤")]
        public float occluderAlpha = 0.1f;

        /// <summary>카메라와 피벗 사이를 가리는 큰 소품을 반투명하게</summary>
        void UpdateFades(Vector3 pivot, Vector3 camPos)
        {
            Vector3 d = pivot - camPos;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var ray = new Ray(camPos, d / len);
            foreach (var f in CameraFadeable.All)
            {
                if (f == null || f == playerFade) continue;
                var b = f.WorldBounds;
                b.Expand(0.3f);
                if (b.Contains(camPos) || (b.IntersectRay(ray, out float hit) && hit < len - 0.2f))
                    f.SetTarget(Mathf.Min(f.fadedAlpha, occluderAlpha));
            }
        }

        /// <summary>origin에서 offset만큼 옮기되 벽에 막히면 그 앞까지만</summary>
        Vector3 ClipOffset(Vector3 origin, Vector3 offset)
        {
            float len = offset.magnitude;
            if (len < 0.001f) return origin;
            return origin + offset / len * CastDistance(origin, offset / len, len);
        }

        /// <summary>플레이어 발 기준 머리 위 천장 높이(m). 둘레 0.35m 안의 천장을 미리 잡아 들어가기 전부터 피벗이 내려가게 한다. 없으면 큰 값.</summary>
        float CeilingAbovePlayer()
        {
            const float start = 0.5f, probe = 2.5f, r = 0.35f;
            Vector3 o = player.transform.position + Vector3.up * start;
            int n = Physics.SphereCastNonAlloc(o, r, Vector3.up, hits, probe, collisionMask, QueryTriggerInteraction.Ignore);
            float best = start + probe;
            for (int i = 0; i < n; i++)
            {
                if (IsIgnored(hits[i].collider) || hits[i].distance <= 0f) continue;   // 시작부터 겹친 것(옆벽)은 천장이 아니다
                best = Mathf.Min(best, start + hits[i].distance + r);
            }
            return best;
        }

        Collider lastHit;
        float losCenter;
        bool dbgLos;
        const float losRadius = 0.06f;
        float CastDistance(Vector3 origin, Vector3 dir, float maxDist) => CastDistance(origin, dir, maxDist, collisionRadius);
        float CastDistance(Vector3 origin, Vector3 dir, float maxDist, float radius)
        {
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, hits, maxDist, collisionMask, QueryTriggerInteraction.Ignore);
            float best = maxDist;
            lastHit = null;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (IsIgnored(c)) continue;
                // 시작부터 겹친 경우(distance 0)도 당겨온다
                float dd = Mathf.Max(0f, hits[i].distance - 0.05f);
                if (dd < best) { best = dd; lastHit = c; }
            }
            return best;
        }

        bool IsIgnored(Collider c)
        {
            if (!ignoreCache.TryGetValue(c, out bool ig))
            {
                ig = c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<GuardAI>() != null ||
                     c.GetComponentInParent<ThrownObject>() != null;
                if (!ig)
                {
                    var f = c.GetComponentInParent<CameraFadeable>();
                    ig = f != null && f.cameraPassThrough;
                }
                ignoreCache[c] = ig;
            }
            return ig;
        }

        void ShowPlayer(bool show)
        {
            bool hide = !show;
            if (hide == playerHidden) return;
            playerHidden = hide;
            foreach (var r in playerRenderers) if (r != null) r.enabled = show;
        }
    }
}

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
        [Tooltip("뒤 허용 거리가 이보다 짧으면 카메라를 들어 올려 더 먼 자리를 찾아본다(m, 2026-12-21)")]
        public float raiseSeekDistance = 1.8f;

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
        /// <summary>시험용(통과 점검): 실제로 시야를 재는 피벗</summary>
        public Vector3 PivotPoint => smoothPivot;

        [Header("가까울 때 주인공 흐리기 · 구도 보장(2026-12-21)")]
        [Tooltip("카메라 ↔ 주인공 몸(발 위 0.3m ~ 피벗을 잇는 선) 거리가 이보다 가까우면 몸 전체를 고르게 흐린다")]
        public float playerFadeStart = 1.2f;
        [Tooltip("가장 가까울 때 알파")]
        public float playerFadeMinAlpha = 0.2f;
        [Tooltip("이보다 가까우면 아예 숨긴다(카메라 근평면이 몸을 잘라 반쪽만 보이는 모습 방지)")]
        public float playerHideDistance = 0.42f;
        [Tooltip("2026-12-26 Fable 4차 8번 「통로에서 뒤돌면 얼굴이 화면을 가득 채움」: 이 거리(m) 안이면 가장 흐리게(playerFadeMinAlpha)")]
        public float playerFullFadeDistance = 0.8f;
        [Tooltip("내려다보는 각도 최대(도): 마우스 pitch · 들어 올린 카메라의 고도 · 최종 화면 방향 모두")]
        public float maxLookDown = 55f;
        [Tooltip("주인공 몸 가운데가 들어와야 할 화면 가로 범위(가운데 0 기준 ±, 화면 반폭 = 1). 0.22 = 가로 0.39~0.61(몸 폭까지 가운데 1/3 안)")]
        [System.NonSerialized] public float frameHalfWidth = 0.22f;
        [Tooltip("주인공 몸 가운데가 들어와야 할 화면 세로 범위(가운데 0, 위 +1, 아래 −1). −0.72~0.12 = 화면 아래 14%~56%")]
        public float frameBottom = -0.72f, frameTop = 0.12f;
        [Tooltip("어깨 옆 거리 상한 = 카메라 거리 × 이 값(가까워져도 주인공이 화면 가운데 1/3을 벗어나지 않게)")]
        [System.NonSerialized] public float shoulderPerDistance = 0.20f;
        [Tooltip("카메라 앞을 막는 소품이 카메라에서 이 거리(m) 안이면 반투명이 아니라 완전히 숨긴다(반투명 판처럼 화면을 덮지 않게)")]
        public float occluderHideNear = 2.0f;

        [Header("좁은 통로 · 복도 구도(2026-12-21)")]
        [Tooltip("좌우 벽 사이 폭이 이보다 좁아지기 시작하면 좁은 곳 구도로 섞는다(m)")]
        public float tightWidthStart = 3.0f;
        [Tooltip("이 폭 이하면 좁은 곳 구도 100%")]
        public float tightWidthFull = 2.0f;
        [Tooltip("등 뒤 빈 길이가 이보다 짧아지기 시작하면 좁은 곳 구도로 섞는다(m)")]
        public float tightBackStart = 2.4f, tightBackFull = 1.2f;
        [Tooltip("좁은 곳 카메라 거리 상한(서기 · 웅크림 같음 — 웅크림 배율 0.7까지 곱하면 1.6m로 등에 붙었다, 2026-12-21 둘째 밤 t017)")]
        public float tightDistance = 2.3f;
        [Tooltip("좁은 곳 어깨 옆 거리(m): 벽에 붙지 않고 주인공이 가운데 오게")]
        public float tightShoulder = 0.18f;
        [Tooltip("좁은 곳에서 피벗(카메라 높이)을 이만큼 올린다(m): 머리 위로 살짝 넘겨 앞이 보이게")]
        public float tightPivotLift = 0.15f;
        [Tooltip("좁은 곳 구도로 섞이는 빠르기(1/초): 2.5면 약 1초에 걸쳐 바뀐다")]
        public float tightBlendRate = 2.5f;
        float tightBlend;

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
        const float CombatPlayerMinAlpha = 0.6f;
        // 2026-12-27 Fable 9차 5번 「카메라-주인공 0.6m 미만이면 주인공 반투명」: 전투 중에도 이 거리 안이면 이만큼 흐린다
        const float CombatCloseFade = 0.6f, CombatCloseAlpha = 0.35f;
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
                parkour = player.GetComponent<ParkourController>();
            }
            // 2026-12-25 Fable 블라인드 평가 8번 「벽 · 컨테이너 · 배를 등지면 위에서 내려다보지 말고 어깨 뒤로 당겨 붙임. 캐릭터를 화면 가운데에서 왼쪽으로 조금(어깨 너머)」
            // 씬에 저장된 값(어깨 0.45 · 웅크림 0.6 · 좁은 곳 0.18 · 들기 1.2m)을 여기서 바꾼다: 주인공이 화면 가운데에서 왼쪽으로 약 15%(4m에서 0.62m 옆),
            // 뒤가 막히면 0.35m까지만 들고 나머지는 어깨 뒤로 당긴다(예전엔 1.2m 들어 올려 머리 위에서 내려다봤다)
            shoulderOffset = new Vector3(OverShoulder, shoulderOffset.y, shoulderOffset.z);
            crouchShoulderOffset = new Vector3(Mathf.Max(crouchShoulderOffset.x, 0.7f), crouchShoulderOffset.y, crouchShoulderOffset.z);
            tightShoulder = Mathf.Max(tightShoulder, 0.3f);
            maxRaise = Mathf.Min(maxRaise, BackedRaise);
            if (topDown != null)
            {   // 9번 「Tab 작전 보기에 내 위치」: 위에서 보기 초점 범위가 x -34 ~ 10이라 첫째 밤 부두(x -52)에서는 주인공이 화면 밖이었다 → 부두 · 배까지
                topDown.focusMin = Vector2.Min(topDown.focusMin, new Vector2(-62f, -22f));
                topDown.focusMax = Vector2.Max(topDown.focusMax, new Vector2(12f, 22f));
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
            pitch = Mathf.Clamp(newPitch, minPitch, Mathf.Min(maxPitch, maxLookDown));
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
            targetDist = Mathf.Max(targetDist, distance); // 2026-12-25 Fable 3차 9번 「체크포인트 재시작 직후 뒤통수가 화면 절반」: 줄여 둔 거리를 시작 거리(distance)로
            currentDist = targetDist;
            LateUpdate();
        }

        float recenterYaw, recenterUntil = -99f, recenterVel;
        /// <summary>2026-12-26 Fable 6차 1번: 카메라를 방위 az(도) 쪽을 보는 주인공 등 뒤로 seconds 안에 돌린다(거리는 3m 이하로).</summary>
        public static void RecenterBehind(float az, float seconds = 0.3f)
        {
            var c = active;
            if (c == null || c.IsTopDown) return;
            c.recenterYaw = az; c.recenterVel = 0f;
            c.recenterUntil = Time.unscaledTime + seconds + 0.15f;
            c.targetDist = Mathf.Clamp(c.targetDist, 2.5f, 3f);
        }

        public const float OverShoulder = 0.62f, BackedRaise = 0.35f, WallShoulder = 0.3f, WallMaxLookDown = 35f;
        float wallHug;
        public float WallHug => wallHug;
        TopDownArrow topArrow;

        public void SetTopDown(bool on)
        {
            if (IsTopDown != on) ObjectiveMarker.ResetBearing(); // 2026-12-28 A묶음 4번
            IsTopDown = on;
            // 2026-12-25 Fable 9번: 위에서 보기에서 내 위치 · 방향을 큰 화살표로
            if (topArrow == null && player != null && on) topArrow = TopDownArrow.For(player.transform);
            if (topArrow != null) topArrow.gameObject.SetActive(on);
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
            if (titleFade != null && titleFade.enabled) titleFade.enabled = false;
            if (IsTopDown) { RestoreNearProps(); return; }
            // 멈춘 동안 주인공이 3m 넘게 옮겨지면(밤 사이 장면 · 체크포인트 이동) 카메라도 한 번 따라 붙인다(멈춘 화면 뒤에서 벽 속에 남지 않게)
            if (gm != null && gm.Flow == GameManager.FlowState.Paused) { if ((Pivot() - smoothPivot).sqrMagnitude > 9f) Step(0f); return; }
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
                if (combatW > 0.01f)
                {
                    // 전투 가까운 화면도 마우스로 돈다(평소 시점과 같은 방향 · 같은 양)
                    var cs = CombatSettings.Current;
                    combatOrbit = Mathf.Clamp(combatOrbit + mx * sens, -cs.combatCamOrbitMax, cs.combatCamOrbitMax);
                    combatPitch = Mathf.Clamp(combatPitch - my * sens * (GameSettings.InvertY ? -1f : 1f), -cs.combatCamPitchMax, cs.combatCamPitchMax);
                }
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(wheel) > 0.0001f)
                    targetDist = Mathf.Clamp(targetDist - Mathf.Sign(wheel) * zoomStep, minDistance, maxDistance);
            }
            if (Time.unscaledTime < recenterUntil)
            {
                // 2026-12-26 Fable 6차 1번: 발각 · 숨통 끊기 직후 0.3초 안에 주인공 등 뒤 어깨 너머(2.5~3m, 눈높이 약 1.6m)로
                float rdt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                yaw = Mathf.SmoothDampAngle(yaw, recenterYaw, ref recenterVel, 0.08f, Mathf.Infinity, rdt);
                pitch = Mathf.MoveTowards(pitch, 10f, 150f * rdt);
            }
            pitch = Mathf.Clamp(pitch, minPitch, Mathf.Min(maxPitch, maxLookDown));

            bool aiming = tools != null && tools.Aiming;
            float udt = Time.unscaledDeltaTime > 0f ? Mathf.Min(Time.unscaledDeltaTime, 0.1f) : dt;
            crouchBlend = Mathf.Lerp(crouchBlend, player.IsCrouching ? 1f : 0f, 1f - Mathf.Exp(-5f * dt));
            runBlend = Mathf.Lerp(runBlend, player.IsRunning ? 1f : 0f, 1f - Mathf.Exp(-3f * dt));
            UpdateFocus(udt);
            AutoSteer(dt, aiming);
            bool climbing = parkour != null && parkour.Busy;
            if (climbing) climbSince = Time.unscaledTime;
            bool climbRecent = climbing || Time.unscaledTime - climbSince < ClimbSettle;
            climbRecentNow = climbRecent;
            ParkourSteer(dt, aiming, climbing);
            UpdateTight(dt, aiming);
            float wantPivot = (player.IsCrouching ? crouchPivotHeight : standPivotHeight) + tightPivotLift * tightBlend;
            // 낮은 천장(환기구·덕트 1.35m): 피벗 + 충돌 구가 천장에 닿으면 SphereCast가 시작부터 겹쳐 카메라가 머리까지 당겨졌다
            // (피벗 1.10 + 반지름 0.25 = 1.35, 2026-11-30 실측 거리 0 = 1인칭). 플레이어 둘레의 천장 아래로 피벗을 내린다.
            wantPivot = Mathf.Max(0.6f, Mathf.Min(wantPivot, CeilingAbovePlayer() - collisionRadius - 0.06f));
            pivotHeight = Mathf.Lerp(pivotHeight, wantPivot, 1f - Mathf.Exp(-8f * dt));
            // 2026-12-21: 순간 이동(체크포인트 · 밤 시작)으로 3m 넘게 떨어지면 피벗을 바로 옮긴다. 따라가는 동안 피벗이 벽을 지나 카메라가 벽 속 · 벽 뒤에 있었다(사흘 밤 흐름 2틱)
            if ((Pivot() - smoothPivot).sqrMagnitude > 9f)
            {
                smoothPivot = Pivot(); raise = 0f; sideShift = 0f; losCenter = 0f;
                // 2026-12-29 사흘 밤 흐름 「카메라가 벽 속 · 벽 뒤 10틱」(둘째 밤 목표 → 복귀 지점 순간이동): 끝나고 되돌아오던 연출 화면(목표 손 화면)이 옛 자리에서 새 자리로 섞이며 벽(Wall_W_N)을 지나갔다.
                // 순간이동이면 되돌아오는 중인 연출은 끊는다(아직 붙들고 있는 연출 — 시작 얼굴 비추기 — 은 그대로)
                if (Time.unscaledTime >= shotUntil) shotWeight = 0f;
                rescueW = 0f; rescuePick = -1;
            }
            else smoothPivot = Vector3.Lerp(smoothPivot, Pivot(), 1f - Mathf.Exp(-followSharpness * dt));
            if (climbRecent) smoothPivot = DepenetratePivot(smoothPivot);

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

            // 1) 피벗 → 어깨 지점(옆벽에 붙었을 때 어깨 오프셋이 벽을 뚫지 않게)
            Vector3 right = rot * Vector3.right;
            Vector3 sideLocal = aiming ? aimShoulderOffset : Vector3.Lerp(shoulderOffset, crouchShoulderOffset, crouchBlend);
            if (!aiming)
            {
                // 좁은 곳에서는 어깨를 가운데 쪽으로, 그리고 카메라가 가까울수록 옆 거리를 줄여 주인공이 화면 가운데 1/3 안에 있게(2026-12-21 둘째 밤 t017:
                // 1.3m까지 당겨진 카메라가 0.6m 어깨 옆에 있어 주인공 등이 화면 왼쪽 1/3을 덮었다)
                sideLocal.x = Mathf.Lerp(sideLocal.x, Mathf.Min(sideLocal.x, tightShoulder), tightBlend);
                float lim = shoulderPerDistance * Mathf.Max(0.3f, currentDist);
                if (Mathf.Abs(sideLocal.x) > lim) sideLocal.x = Mathf.Sign(sideLocal.x) * lim;
                // 2026-12-25 Fable 8번 「벽 · 컨테이너 · 배를 등지면 어깨 뒤로 당겨 붙임」: 뒤가 막힌 동안은 거리 제한을 풀고 어깨 옆(WallShoulder)에 붙는다.
                // 시험(고침 8 카메라): 컨테이너를 등지면 0.19m까지 당겨지며 어깨가 0.06m로 줄어 머리 속에서 53° 내려다봤다
                if (wallHug > 0.001f) sideLocal.x = Mathf.Lerp(sideLocal.x, WallShoulder, wallHug);
            }
            Vector3 side = rot * sideLocal;
            side *= 1f - losCenter; // 피벗 → 카메라 시야가 막히면 어깨 오프셋을 줄여 가운데로(아래 4) 참고)
            Vector3 shoulder = ClipOffset(smoothPivot, side);

            // 2) 어깨 → 뒤쪽. 0.8m보다 가까워지면 0으로 당기는 대신 카메라를 들어 올린다.
            Vector3 back = rot * Vector3.back;
            // 어쌔신 크리드식 구도: 웅크리면 가깝고 낮게(긴장감), 달리면 살짝 멀리(속도감)
            float stanceMul = Mathf.Lerp(1f, crouchDistanceScale, crouchBlend) * Mathf.Lerp(1f, runDistanceScale, runBlend);
            float want = aiming ? Mathf.Min(aimDistance, targetDist) : Mathf.Max(minDistance, targetDist * stanceMul);
            if (!aiming) want = Mathf.Lerp(want, Mathf.Min(want, Mathf.Max(minCameraDistance + 0.2f, tightDistance)), tightBlend);
            float allowed = CastDistance(shoulder, back, want);
            // 2026-12-29 Fable 54점 「위가 낮은 곳에서 인물이 판에 가려 화면 밖」(parkour_11): 카메라는 pitch만큼 위로 물러나므로 머리 위가 낮으면(판 · 덕트 아래)
            // 물러나는 길이 바로 천장에 막혀 몸 0.2m 안에 붙었다(들기 · 비켜 서기 · 구조 자리도 모두 위쪽이라 못 찾음). 머리 위 공간이 LowRoof m보다 낮고 뒤가 짧으면
            // 물러나는 방향만 더 눕혀(보는 방향은 그대로 — 아래 FrameGuard가 몸을 화면에 넣는다) 천장 아래로 물러난다
            {
                float wantFlat = 0f;
                if (!aiming && pitch > 0.5f && allowed < Mathf.Min(want, raiseSeekDistance) - 0.05f && CastDistance(shoulder, Vector3.up, LowRoof) < LowRoof - 0.02f)
                {
                    float bestF = allowed;
                    foreach (float fp in flatPitches)
                    {
                        if (fp >= pitch - 0.5f) continue;
                        float a2 = CastDistance(shoulder, Quaternion.Euler(fp, yaw, 0f) * Vector3.back, want);
                        if (a2 > bestF + 0.3f) { bestF = a2; wantFlat = pitch - fp; }
                    }
                }
                flatDrop = Mathf.Lerp(flatDrop, wantFlat, 1f - Mathf.Exp(-(wantFlat > flatDrop ? 12f : 3f) * dt));
                if (flatDrop > 0.05f)
                {
                    back = Quaternion.Euler(pitch - flatDrop, yaw, 0f) * Vector3.back;
                    allowed = CastDistance(shoulder, back, want);
                }
            }
            dbgBlocker = allowed < want - 0.01f && lastHit != null ? lastHit.name : "-";
            float wantRaise = 0f, wantSide = 0f;
            bool fallback = false, sided = false;
            // 2026-12-21: 뒤 허용이 0.8m보다는 길어도 raiseSeekDistance(1.8m)보다 짧으면(낮은 상자 · 난간이 등 뒤) 들어 올려 거리를 찾아본다.
            // 둘째 밤 t017: 등 뒤 상자 Crate_W3에 1.06m까지 당겨져 주인공 등이 화면 왼쪽을 덮었다. 찾지 못하면 예전처럼 그대로 둔다.
            float raiseGoal = Mathf.Max(minCameraDistance, Mathf.Min(want, raiseSeekDistance));
            if (!aiming && allowed < raiseGoal && want > minCameraDistance || allowed < minCameraDistance && want > minCameraDistance)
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
                    if (a2 >= raiseGoal) break;
                }
                if (bestA < minCameraDistance && allowed < minCameraDistance)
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
                            // 2026-12-25 Fable 8번: 비켜 선 자리도 뒤 공간이 있어야 한다(평평한 벽을 등지면 옆으로 1.1m 밀려 주인공이 화면 밖이었다 — 시험 고침 8 카메라)
                            if (a2 < minCameraDistance) continue;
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
            wallHug = Mathf.MoveTowards(wallHug, !aiming && blocked ? 1f : 0f, dt * (blocked ? 5f : 1.5f));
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
            // 2026-12-21: 내려다보는 고도 최대 maxLookDown(55°). 뒤가 막혀 들어 올린 카메라가 거의 머리 위(60~89°)에서 내려다보며
            // 주인공이 화면 아래로 잘렸다(봇 HallQuiet t079 · t289). 고도가 넘으면 카메라를 내린다(가까워지면 아래에서 주인공을 흐린다).
            {
                Vector3 rel = pos - smoothPivot;
                float horiz = new Vector2(rel.x, rel.z).magnitude;
                float maxUp = horiz * Mathf.Tan(maxLookDown * Mathf.Deg2Rad);
                if (rel.y > maxUp + 0.01f)
                {
                    float drop = rel.y - maxUp;
                    float freeDown = CastDistance(pos, Vector3.down, drop, 0.12f);
                    Vector3 np = pos + Vector3.down * freeDown;
                    Vector3 tc = np - smoothPivot; float tl = tc.magnitude;
                    if (tl < 0.1f || CastDistance(smoothPivot, tc / tl, tl, losRadius) >= tl - 0.08f) pos = np;
                }
            }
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
                // 들어 올린 만큼 플레이어를 내려다본다. 2026-12-14 직접 플레이: 어깨 2m 앞을 보면 좁은 곳에서 높이 들린 카메라가
                // 주인공을 화면 아래 끝(머리만)으로 밀어냈다 → 피벗(가슴) 조금 앞을 본다
                Vector3 look = (smoothPivot + rot * Vector3.forward * 0.8f) - pos;
                if (look.sqrMagnitude > 0.01f)
                    finalRot = Quaternion.Slerp(rot, Quaternion.LookRotation(look, Vector3.up), Mathf.Clamp01(raise / maxRaise));
            }
            pos = DoorGapGuard(smoothPivot, pos); // 2026-12-28 A묶음 10번
            pos = CloseRescue(pos, ref finalRot, dt, aiming);
            finalRot = FrameGuard(pos, finalRot, aiming);
            if (handheld) ApplyHandheld(dt, aiming, ref pos, ref finalRot);
            ApplyCombat(udt, aiming, ref pos, ref finalRot);
            if (combatW > 0.01f && shotWeight < 0.5f && !aiming) { HeroBackOff(ref pos); finalRot = CombatFrameGuard(pos, finalRot); }
            ApplyShake(udt, ref finalRot);
            ApplyShot(udt, ref pos, ref finalRot);
            transform.SetPositionAndRotation(pos, finalRot);

            float fov =GameSettings.Fov + (player.IsRunning ? runFovBoost : 0f) - (aiming ? 6f : 0f);
            cam.fieldOfView = shotFov > 0f ? shotFov : shotFovCut ? fov : Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-6f * dt));
            shotFovCut = false;

            UpdateFades(smoothPivot, pos);
            HideNearProps(pos);
            HideBlockingGuards(pos);

            // 2026-12-21: 거리를 피벗(머리) 한 점이 아니라 몸 전체(발 위 0.3m ~ 피벗)에서 잰다 — 내려다볼 때 머리에선 멀어도 어깨 · 등에 붙어 있었다.
            // 1.2m 안이면 몸 전체를 고르게 흐리고(재질은 CameraFadeable의 깊이 선행 복사본: 안쪽 면이 비치지 않는다), 0.42m 안이면 숨긴다.
            Vector3 feetP = player.transform.position;
            float camToBody = DistanceToSegment(pos, feetP + Vector3.up * 0.3f, smoothPivot);
            // 2026-12-26 Fable 7차 2번 「좁은 복도 전투에서 주인공 등 · 뒤통수가 화면 절반」(96_1, 96_3): 전투 화면은 이제 어깨 너머 4m라 일부러 가까이 간 화면이 아니다 → 벽에 밀려 1.2m 안이면 평소처럼 흐린다
            bool staged = shotWeight >= 0.5f; // 연출 화면은 일부러 가까이 간 것이므로 흐리지 않는다
            if (playerFade != null && camToBody < playerFadeStart && !staged)
                playerFade.SetTarget(Mathf.Lerp(combatW > 0.5f ? (camToBody < CombatCloseFade ? CombatCloseAlpha : Mathf.Max(playerFadeMinAlpha, CombatPlayerMinAlpha)) : playerFadeMinAlpha, 1f, Mathf.InverseLerp(Mathf.Max(playerHideDistance, playerFullFadeDistance), playerFadeStart, camToBody))); // 8차 5번(68): 전투 중에는 주인공을 거의 투명하게 하지 않는다
            ShowPlayer(camToBody > playerHideDistance || shotWeight > 0.01f || combatW > 0.5f); // 2026-12-16 시작 얼굴 비추기: 연출 화면은 일부러 가까이 간 것
        }

        [Header("시점 자동 보정(2026-12-11 플레이 점검: 모퉁이·좁은 복도에서 카메라가 벽을 봄)")]
        [Tooltip("마우스를 이 시간(초) 놓은 채 움직이면 시점이 이동 방향 뒤로 천천히 돈다")]
        public float followDelay = 1.5f;
        [Tooltip("이동 방향 따라가기 최대 속도(도/초)")]
        public float followRate = 45f;
        [Tooltip("등 뒤 공간이 좁을 때 열린 쪽으로 돌리는 최대 속도(도/초)")]
        public float feelerRate = 35f; // 2026-12-14 직접 플레이: 110이면 부두 컨테이너 사이에서 카메라가 반 바퀴 돌아 W 방향이 뒤집혔다
        float lastLookInput = -99f;

        /// <summary>
        /// 카메라 더듬이와 이동 방향 따라가기. 마우스를 움직이는 동안(0.35초)은 손대지 않아 플레이어와 싸우지 않는다.
        /// ① 더듬이: 지난 프레임 뒤 허용 거리가 1.6m보다 짧으면 시점 ±40° 뒤쪽 공간을 재서 넓은 쪽으로 돌린다(앞쪽 50° 안으로 걸을 때만).
        /// ② 따라가기: 마우스를 followDelay 넘게 놓고 앞쪽(80° 안)으로 걸으면 이동 방향 뒤로 돈다(옆·카메라 쪽으로 걸을 때는 하지 않음).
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
                    // 앞쪽(50° 안)으로 걸을 때만. 2026-12-14 직접 플레이: 옆(D)으로 걸을 때도 "이동 방향 쪽"이라며 돌려
                    // 입력 방향이 같이 돌아 울타리 쪽으로 휘어 갔고 끝내 카메라가 주인공 얼굴 앞으로 왔다
                    if (Mathf.Abs(off) < 50f)
                        yaw += dir * feelerRate * tight * Mathf.Clamp01(Mathf.Abs(diff) / 1.5f) * dt;
                }
            }

            // 2026-12-14 직접 플레이: 마우스 없이 A·D(옆)를 누르고 있으면 카메라가 이동 방향 뒤로 초당 45° 돌아 입력 방향도 같이 돌았다
            // → 지름 4m 원을 돌며 제자리(A 8초에 몇 m). 옆으로 갈수록(cos(off) → 0) 따라가기를 줄이고 90° 넘으면 하지 않는다.
            if (Time.unscaledTime - lastLookInput > followDelay && Mathf.Abs(off) > 12f && Mathf.Abs(off) < 80f)
            {
                float k = followRate * Mathf.Cos(off * Mathf.Deg2Rad) * Mathf.Clamp01(spd / Mathf.Max(0.1f, player.walkSpeed)) * dt;
                yaw = Mathf.MoveTowardsAngle(yaw, moveYaw, k);
            }
        }

        // ---------------- 2026-12-29 Fable 54점 「오르는 동안 카메라가 머리 안 · 하늘 · 바닥만」(parkour_06 · 07, 2.0 · 2.4m) ----------------
        // 오르기 · 뛰어넘기 동안 ParkourController는 충돌체를 끄고 발 자리(골반 − 골반 높이)를 직접 옮기며 몸을 벽 쪽으로 숙인다.
        // ① 카메라 좌우 각은 그대로라, 옆 · 앞에서 보던 카메라는 인물과 벽 사이에 끼어 0.8m 안으로 붙었다 → 마우스를 놓고 있으면 오르는 방향 등 뒤로 돌린다.
        // ② 피벗(발 + 키)이 짚는 물체 모서리에 겹치면 SphereCast가 시작부터 겹쳐 거리 0 → 카메라가 머리 속으로 들어갔다 → 겹치는 동안 피벗을 등 뒤 · 위로 빼낸다.
        ParkourController parkour;
        float climbSince = -99f, flatDrop;
        /// <summary>동작이 끝난 뒤에도 피벗 빼내기를 이어 가는 시간(초): 끝 자리로 옮겨 붙는 동안 피벗이 따라가며 모서리를 지난다</summary>
        const float ClimbSettle = 0.4f;
        /// <summary>오르는 동안 등 뒤로 돌리는 빠르기(도/초)와, 이 각(도) 안이면 돌리지 않는다</summary>
        const float ClimbYawRate = 240f, ClimbYawFree = 25f;
        /// <summary>머리 위 공간이 이보다 낮으면(m) 물러나는 방향을 눕혀 본다 / 시험할 물러나는 각(도, 아래로 + )</summary>
        const float LowRoof = 0.45f;
        static readonly float[] flatPitches = { 8f, 0f, -6f };
        /// <summary>시험 기록용: 파쿠르 중 피벗을 빼낸 프레임 수</summary>
        public static int PivotPushes;

        void ParkourSteer(float dt, bool aiming, bool climbing)
        {
            if (!climbing || aiming || focusTarget != null || player == null || dt <= 0f) return;
            if (Time.unscaledTime - lastLookInput < 0.35f) return; // 마우스를 움직이는 동안은 사람에게 맡긴다
            float want = player.transform.eulerAngles.y, off = Mathf.DeltaAngle(yaw, want);
            float a = Mathf.Abs(off);
            if (a > ClimbYawFree) yaw = Mathf.MoveTowardsAngle(yaw, want, ClimbYawRate * Mathf.Clamp01((a - ClimbYawFree) / 40f + 0.25f) * dt);
            // 아래에서 올려다보면(바닥 쪽으로 물러남) 벽 아래 바닥에 막힌다 · 너무 내려다보면 머리 위에서 바닥만 보인다 → 오르는 동안은 0~30° 안으로 천천히
            float pc = Mathf.Clamp(pitch, 0f, 30f);
            if (Mathf.Abs(pc - pitch) > 0.01f) pitch = Mathf.MoveTowards(pitch, pc, 60f * dt);
        }

        Vector3 DepenetratePivot(Vector3 p)
        {
            if (!PivotOverlaps(p)) return p;
            Vector3 fwd = player.transform.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 b = -fwd, bu = (b + Vector3.up).normalized;
            for (float d = 0.08f; d <= 0.601f; d += 0.08f)
                for (int k = 0; k < 3; k++)
                {
                    Vector3 q = p + (k == 0 ? b : k == 1 ? bu : Vector3.up) * d; // 등 뒤 → 등 뒤 위 → 위 순서
                    if (!PivotOverlaps(q)) { PivotPushes++; return q; }
                }
            return p;
        }

        bool PivotOverlaps(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, collisionRadius + 0.02f, overlapBuf, collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!IsIgnored(overlapBuf[i])) return true;
            return false;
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
        /// moveSeconds: 이미 샷이 잡혀 있을 때 새 자리로 옮겨 가는 시간(실제 시간, 0이면 예전처럼 바로). returnSeconds: 끝난 뒤 원래 화면으로 돌아가는 시간(0이면 예전 값 0.4초).
        public void CinematicShot(Vector3 pos, Vector3 lookAt, float realSeconds, float moveSeconds = 0f, float returnSeconds = 0f)
        {
            shotPos = pos;
            shotLook = lookAt;
            shotUntil = Time.unscaledTime + realSeconds;
            shotMoveTime = moveSeconds;
            shotOutRate = returnSeconds > 0.01f ? 1f / returnSeconds : 2.5f;
            // 새로 잡는 샷이거나 옮겨 가는 시간이 없으면 바로 그 자리(2026-12-15: 찌르는 순간 자리를 고쳐 잡아도 화면이 튀지 않게 부드럽게 옮긴다)
            if (shotWeight <= 0.01f || moveSeconds <= 0f) { shotPosCur = pos; shotLookCur = lookAt; shotPosVel = shotLookVel = Vector3.zero; }
        }
        /// <summary>방금 잡은 샷을 섞는 시간 없이 첫 프레임부터 보이게 한다(시작 얼굴 비추기: 첫 화면에 등 뒤 시점이 비치지 않게, 2026-12-22)</summary>
        public void SnapCinematicShot() { shotWeight = 1f; }
        float shotFov; bool shotFovCut;
        /// <summary>연출 화각(도, 2026-12-24). 0이면 평소 화각으로 돌아간다 — cut이면 끊어 넘기는 화면에 맞춰 다음 카메라 계산에서 바로, 아니면 부드럽게</summary>
        public void SetShotFov(float v, bool cut) { shotFov = v; shotFovCut = cut; }
        /// <summary>샷을 지금 끝내고 returnSeconds에 걸쳐 평소 화면으로(시작 얼굴 비추기를 건너뛸 때, 2026-12-22)</summary>
        public void EndCinematicShot(float returnSeconds)
        {
            shotUntil = Time.unscaledTime;
            shotOutRate = 1f / Mathf.Max(0.02f, returnSeconds);
        }
        Vector3 shotPosCur, shotLookCur, shotPosVel, shotLookVel;
        float shotMoveTime, shotOutRate = 2.5f;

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
            shotWeight = Mathf.MoveTowards(shotWeight, want, udt * (want > shotWeight ? 7f : shotOutRate));
            if (shotWeight <= 0.001f) { shotCollide = false; return; }
            float w = Mathf.SmoothStep(0f, 1f, shotWeight);
            if (shotMoveTime > 0f && udt > 0f)
            {
                shotPosCur = Vector3.SmoothDamp(shotPosCur, shotPos, ref shotPosVel, shotMoveTime, Mathf.Infinity, udt);
                shotLookCur = Vector3.SmoothDamp(shotLookCur, shotLook, ref shotLookVel, shotMoveTime, Mathf.Infinity, udt);
            }
            else if (shotMoveTime <= 0f) { shotPosCur = shotPos; shotLookCur = shotLook; }
            Vector3 look = shotLookCur - shotPosCur;
            if (look.sqrMagnitude < 0.0001f) return;
            pos = Vector3.Lerp(pos, shotPosCur, w);
            // 2026-12-28 A묶음 1번 (12_3 「컨테이너 벽이 화면 왼쪽 절반」 · 303_1 「경비 몸 속」): 연출 자리 · 섞는 길에 충돌 검사가 없었다(이 함수가 맨 마지막이라 앞의 충돌 처리를 덮었다)
            // → 암살 연출이면 주인공 가슴에서 그 자리까지 재서 막히면 그 앞까지 당긴다(소품 cameraPassThrough도 막는다 — 평소 카메라만 지나가게 둔 것)
            if (ShotSubject != null) shotCollide = true;
            if (shotCollide && player != null)
            {
                Vector3 anchor = player.transform.position + Vector3.up * 1.2f, d = pos - anchor;
                float len = d.magnitude;
                if (len > 0.05f)
                {
                    float free = ShotCastDistance(anchor, d / len, len, ShotCollideRadius);
                    if (free < len) { pos = anchor + d / len * free; dbgShotPulled = len - free; }
                    else dbgShotPulled = 0f;
                }
            }
            rot = Quaternion.Slerp(rot, Quaternion.LookRotation(look, Vector3.up), w);
        }

        /// <summary>2026-12-28 A묶음 1번: 지금 암살 연출로 찍는 경비(ActionDirector가 넣고 붙들기가 끝나면 비운다). 연출 중 이 경비는 숨기지 않고, 다른 경비가 카메라 앞을 막으면 숨긴다</summary>
        public static GuardAI ShotSubject;
        bool shotCollide; float dbgShotPulled;
        public const float ShotCollideRadius = 0.15f;
        /// <summary>시험 기록용: 마지막 연출 화면이 벽 · 소품 때문에 당겨진 거리(m)</summary>
        public float ShotPulled => dbgShotPulled;
        float ShotCastDistance(Vector3 origin, Vector3 dir, float maxDist, float radius)
        {
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, hits, maxDist, collisionMask, QueryTriggerInteraction.Ignore);
            float best = maxDist;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<ThrownObject>() != null) continue;
                if (hits[i].distance <= 0f) continue; // 시작부터 겹친 것(가슴 둘레 벽)은 세지 않는다
                best = Mathf.Min(best, Mathf.Max(0f, hits[i].distance - 0.05f));
            }
            return best;
        }

        // ---------------- 2026-12-28 A묶음 10번 (9_4 「실내 카메라가 경비실 벽 밖 복도로」) ----------------
        // 문짝 충돌체는 지워져 있고(ShadowProtocolBgDoors) 문설주 막이는 카메라가 지나가므로, 칸막이(z 14.0~14.5) 문 틈으로는 SphereCast가 막히지 않았다
        // → 피벗과 카메라가 칸막이 양쪽에 있고, 그 선이 문 틈을 지나면 카메라를 피벗 쪽 벽 면에서 0.3m 앞까지 당긴다
        static readonly Vector2[] PartitionGaps = { new Vector2(-12.2f, -10.4f), new Vector2(-4.2f, -2.4f), new Vector2(1.8f, 3.6f) }; // NightLayout.PartitionDoors와 같은 값
        const float PartitionZ0 = 14.0f, PartitionZ1 = 14.5f, PartitionMargin = 0.3f;
        public static int DoorGapPulls; // 시험 기록용
        Vector3 DoorGapGuard(Vector3 pivot, Vector3 pos)
        {
            if (pivot.x < -16f || pivot.x > 5.5f || pos.x < -16f || pos.x > 5.5f || pivot.y > 3.5f) return pos; // 사무동 칸막이 둘레만
            bool pivotNorth = pivot.z > PartitionZ1, pivotSouth = pivot.z < PartitionZ0;
            if (!pivotNorth && !pivotSouth) return pos; // 문턱에 선 경우
            float limit = pivotNorth ? PartitionZ1 + PartitionMargin : PartitionZ0 - PartitionMargin;
            if (pivotNorth ? pos.z >= limit : pos.z <= limit) return pos;
            float dz = pos.z - pivot.z;
            if (Mathf.Abs(dz) < 1e-4f) return pos;
            // 칸막이 가운데(z 14.25)를 지나는 x가 문 틈 안일 때만(벽이면 평소 충돌 검사가 이미 막았다)
            float tMid = (14.25f - pivot.z) / dz;
            if (tMid < 0f || tMid > 1f) { /* 카메라가 칸막이 두께 안(z 14.0~14.5)에서 멈춤 */ tMid = 1f; }
            float xMid = Mathf.Lerp(pivot.x, pos.x, tMid);
            bool inGap = false;
            foreach (var g in PartitionGaps) if (xMid > g.x - 0.05f && xMid < g.y + 0.05f) { inGap = true; break; }
            if (!inGap) return pos;
            float t = Mathf.Clamp01((limit - pivot.z) / dz);
            DoorGapPulls++;
            return Vector3.Lerp(pivot, pos, t);
        }

        // ---------------- 전투 가까운 화면(2026-12-14 사용자 지시 "싸울 때는 디테일 살린 거 보이게 주인공 클로즈업해서 보여줘") ----------------
        // 전투 중인 경비가 가까이 있으면 평소 3인칭 화면 위에 「주인공 오른쪽 비스듬한 앞에서 상반신 + 상대」 화면을 섞는다(조절 값은 CombatSettings).
        // - 평소 시점(yaw · pitch · 충돌)은 밑에서 그대로 돌고, 이동 입력 기준도 그 yaw다(MoveBasis) → 화면이 돌아도 W 방향이 뒤집히지 않는다.
        // - 자리는 후보(오른쪽 → 왼쪽 → 더 옆 · 먼 자리 → 어깨 뒤) 가운데 벽 · 몸에 안 가리는 첫 자리. 쓰던 자리가 잠깐 가린 것으로는 옮기지 않고,
        //   옮길 때는 각 · 거리를 부드럽게 돌린다. 쓸 자리가 없으면 평소 화면으로 돌아간다.
        // - 시간은 모두 실제 시간(udt): 히트스톱으로 게임 시간이 멈춰도 밀고 들어간다.
        static ThirdPersonCamera active;
        /// <summary>2026-12-28 A묶음 4번: 목표 방위 글의 기준 = 3인칭 카메라 좌우 각(도). 위에서 보기 중에도 마지막 3인칭 각</summary>
        public static float? ViewYaw => active != null ? active.yaw : (float?)null;
        /// <summary>2026-12-25 Fable 2차 버그 「Tab 위에서 보기 중 게임이 멈추지 않음」: 지금 위에서 보기 중인가(ActionDirector가 시간을 멈춘다)</summary>
        public static bool TopDownNow => active != null && active.isActiveAndEnabled && active.IsTopDown;
        void OnEnable() { active = this; }
        void OnDisable() { if (active == this) active = null; }

        /// <summary>
        /// 이동 입력 기준(PlayerController · PlayerCombat 구르기). 전투 가까운 화면이 섞인 동안은 실제 카메라 방향이 아니라
        /// 마우스 시점(yaw)을 준다 — 화면이 주인공 앞쪽으로 돌아가도 누르고 있던 방향이 뒤틀리지 않는다. 평소에는 false(예전처럼 카메라 방향).
        /// </summary>
        public static bool MoveBasis(out Vector3 forward, out Vector3 right)
        {
            forward = Vector3.forward; right = Vector3.right;
            var c = active;
            if (c == null || !c.isActiveAndEnabled || c.IsTopDown || c.combatW <= 0.001f) return false;
            if (CombatSettings.Current.combatCamAngle >= 120f) return false; // 2026-12-25 2차: 어깨 너머 화면은 주인공 뒤에서 본다 → 이동 기준은 실제 화면 방향(W = 화면 앞 = 경비 쪽)
            Quaternion q = Quaternion.Euler(0f, c.yaw, 0f);
            forward = q * Vector3.forward; right = q * Vector3.right;
            return true;
        }

        /// <summary>전투 가까운 화면이 섞인 정도(0 = 평소 3인칭, 1 = 다 들어감)</summary>
        public float CombatWeight => combatW;
        /// <summary>연출 화면(암살 · 상호작용 클로즈업 등)이 반 넘게 들어와 있나(GameUI가 아래 조작 안내를 숨긴다)</summary>
        public static bool InStagedShot => active != null && active.shotWeight > 0.3f;
        /// <summary>주먹 강조 화면이 섞인 정도(0~1)</summary>
        public float PunchShotWeight => punchW;

        float combatW, combatOrbit, combatPitch, combatSqueeze = 1f, combatFacePush, combatFacePushVel;
        /// <summary>전투 화면 카메라가 들어가지 않는 주인공 정면 범위(도, 한쪽)</summary>
        const float FaceCone = 75f;
        float foeAz, foeAzVel, foeDist, foeDistVel, combatRel, combatRelVel, combatScale = 1f, combatScaleVel, combatLen, combatBadTime, combatBetterTime;
        int combatCand = -1;
        bool combatLive;
        GuardCombat combatFoe;
        Vector3 foePos, combatOff, combatLookOff;
        float foeSeen = -99f;
        float punchUntil, punchW, lastPunchShot = -99f, lastAnyHit = -99f;
        Vector3 punchPoint;
        // 자리 후보: 쪽(+ 오른쪽 / − 왼쪽), 기본 각에 더하는 각(도), 거리 배율
        static readonly float[] candSign = { 1f, -1f, 1f, -1f, 1f, -1f };
        // 2026-12-25 Fable 2차 4번: 기본 자리가 어깨 뒤(155°)가 되어, 막히면 반대 어깨 → 옆으로 좁혀 가며(−25 · −50°) 찾는다(예전 +30 · +65는 등 뒤 한가운데로 가 주인공이 상대를 가렸다)
        static readonly float[] candAdd = { 0f, 0f, -25f, -25f, -50f, -50f };
        static readonly float[] candScale = { 1f, 1f, 1f, 1f, 0.85f, 0.85f };

        /// <summary>
        /// 주먹이 맞은 순간(PlayerCombat.DealHit → ActionDirector.PunchShot). 처음 타 · 연타 마지막 타 · 쓰러뜨리는 타만,
        /// punchCamInterval 간격을 두고 탈 · 주먹 · 맞은 자리가 한 화면에 드는 더 가까운 자리로 잠깐 밀고 들어간다.
        /// </summary>
        public void PunchShot(Vector3 hitPoint, bool heavy, bool knockout)
        {
            var S = CombatSettings.Current;
            float now = Time.unscaledTime;
            bool first = now - lastAnyHit > S.punchCamFirstGap;
            lastAnyHit = now;
            if (!S.punchCam || !S.combatCam || combatW < 0.6f || !combatLive) return; // 가까운 화면이 들어와 있을 때만
            if (!(first || heavy || knockout)) return;
            if (now - lastPunchShot < S.punchCamInterval * (knockout ? 0.5f : 1f)) return;
            lastPunchShot = now;
            punchPoint = hitPoint;
            punchUntil = now + S.punchCamIn + (knockout ? S.punchCamSecondsKnockout : heavy ? S.punchCamSecondsHeavy : S.punchCamSeconds);
        }

        void ApplyCombat(float udt, bool aiming, ref Vector3 pos, ref Quaternion rot)
        {
            var S = CombatSettings.Current;
            var pc = PlayerCombat.Instance;
            bool on = S.combatCam && pc != null && pc.InCombat && !aiming && GameManager.GameplayActive;
            if (!on && combatW <= 0f) { combatLive = false; return; }

            Vector3 feet = smoothPivot - Vector3.up * pivotHeight;
            Vector3 F = feet + Vector3.up * S.combatCamLookHeight; // 주인공 가슴~목: 카메라가 도는 중심
            if (on)
            {
                // 상대: 전투 중인 가장 가까운 경비(쓰던 상대를 조금 더 붙든다)
                GuardCombat best = null; float bd = float.MaxValue;
                float range = combatLive ? S.combatCamExitRange : S.combatCamEnterRange;
                foreach (var g in GuardCombat.All)
                {
                    if (g == null || !g.Engaged || g.Guard.IsKnockedOut) continue;
                    Vector3 d = g.transform.position - feet;
                    if (Mathf.Abs(d.y) > S.heightTolerance) continue;
                    d.y = 0f;
                    float m = d.magnitude;
                    if (m > range) continue;
                    if (g == combatFoe) m -= 0.6f;
                    if (m < bd) { bd = m; best = g; }
                }
                if (best != null) { combatFoe = best; foePos = best.transform.position; foeSeen = Time.unscaledTime; }
                // 상대가 쓰러진 직후에는 그 자리를 잠깐 더 잡는다(쓰러지는 모습)
                on = best != null || (combatLive && Time.unscaledTime - foeSeen < S.combatCamLinger);
            }

            if (on)
            {
                bool fresh = combatW <= 0.02f; // 새로 들어가는 중: 부드럽게 돌릴 이전 값이 없다
                Vector3 toG = foePos - feet; toG.y = 0f;
                float gd = toG.magnitude;
                // 2026-12-26 Fable 5차 7번 「전투 시작 때 카메라가 주인공 정면으로 돌아 얼굴이 화면을 가림」: 경비 쪽이 아니라 주인공이 보는 쪽을 기준으로 —
                // 경비가 뒤 · 옆에 있어도 카메라는 늘 주인공 등 뒤 어깨 너머(주인공이 경비를 향해 돌면 따라 돈다)
                float wantAz = player.transform.eulerAngles.y;
                // 2026-12-26 Fable 8차 5번 「적이 안 보이는 채 맞음」(85, 86_1) · 「구르기 뒤 주인공이 화면 밖」(21_3, 85_2): 어깨 너머(142°) 자리는 이제 상대 쪽 기준이어도
                // 얼굴이 화면을 덮지 않는다 → 가장 가까운 상대 쪽을 기준으로(구르기로 돌아 들어가도 따라 도는 속도는 아래에서 제한)
                if (gd > 0.3f) wantAz = Mathf.Atan2(toG.x, toG.z) * Mathf.Rad2Deg;
                if (fresh)
                {
                    foeAz = wantAz; foeDist = gd; foeAzVel = foeDistVel = 0f;
                    combatOrbit = combatPitch = 0f; combatCand = -1; combatBadTime = combatBetterTime = 0f; combatSqueeze = 1f;
                }
                else
                {
                    // 구르기로 상대를 돌아 들어가면 방향이 한 번에 뒤집힌다 → 따라 도는 속도를 제한
                    foeAz = Mathf.SmoothDampAngle(foeAz, wantAz, ref foeAzVel, S.combatCamTurnTime, S.combatCamTurnMaxSpeed, udt);
                    foeDist = Mathf.SmoothDamp(foeDist, gd, ref foeDistVel, 0.25f, Mathf.Infinity, udt);
                }
                // 상대가 멀면(다가오는 중) 비스듬한 앞에서는 상대가 화면 밖으로 나간다 → 멀수록 주인공 옆 · 어깨 뒤쪽으로 돌아 둘 다 잡는다
                float angle = S.combatCamAngle + S.combatCamFarAngle * Mathf.InverseLerp(S.combatCamFarStart, S.combatCamFarEnd, foeDist);

                // 자리 고르기: 쓰던 자리가 combatCamSwitchDelay 넘게 가릴 때만 옮긴다
                float free = combatCand >= 0 ? CombatCandidate(combatCand, S, F, angle) : -1f;
                combatBadTime = free < 0f ? combatBadTime + udt : 0f;
                // 2026-12-27 1차 실행판 확인 1/47_1: 쓰던 자리가 벽에 1.2m 안까지 눌렸으면 기다리지 않고 바로 옮긴다(기다리는 0.12초 + 옮기는 0.28초 동안 카메라가 주인공 몸에 붙어 주인공이 화면 밖이었다)
                if (combatCand < 0 || combatBadTime >= S.combatCamSwitchDelay || (combatBadTime > 0f && combatLen < 1.2f))
                {
                    int pick = -1;
                    for (int i = 0; i < candSign.Length && pick < 0; i++)
                        if (i != combatCand && CombatCandidate(i, S, F, angle) >= 0f) pick = i;
                    if (pick >= 0) { combatCand = pick; combatBadTime = 0f; }
                    else if (combatCand < 0 || combatBadTime > 0.4f) { on = false; combatCand = -1; } // 쓸 자리가 없다 → 평소 화면으로
                }
                else if (combatCand >= 2)
                {
                    // 먼 자리로 밀려나 있을 때: 가까운 자리(오른쪽 · 왼쪽)가 1초 넘게 계속 비어 있으면 돌아온다
                    int back = CombatCandidate(0, S, F, angle) >= 0f ? 0 : CombatCandidate(1, S, F, angle) >= 0f ? 1 : -1;
                    combatBetterTime = back >= 0 ? combatBetterTime + udt : 0f;
                    if (back >= 0 && combatBetterTime > 1f) { combatCand = back; combatBetterTime = 0f; }
                }

                if (on)
                {
                    float wantRel = candSign[combatCand] * (angle + candAdd[combatCand]);
                    if (fresh) { combatRel = wantRel; combatScale = candScale[combatCand]; combatRelVel = combatScaleVel = 0f; }
                    else
                    {
                        combatRel = Mathf.SmoothDampAngle(combatRel, wantRel, ref combatRelVel, S.combatCamSwitchTime, Mathf.Infinity, udt);
                        combatScale = Mathf.SmoothDamp(combatScale, candScale[combatCand], ref combatScaleVel, S.combatCamSwitchTime, Mathf.Infinity, udt);
                    }
                    // 2026-12-27 1차 실행판 확인 1/47_2 「구른 뒤 정면으로 넘어감」: 상대에게서 등을 돌린 채 구르면 「상대 → 주인공 → 카메라」 어깨 너머 자리가
                    // 주인공 얼굴 앞이 됐다 → 카메라 자리가 주인공이 보는 쪽 ±FaceCone° 안이면 옆으로 밀어낸다(마우스로 크게 돌린 동안은 두고, 미는 양은 부드럽게)
                    {
                        float camAz = foeAz + combatRel + combatOrbit;
                        float rel = Mathf.DeltaAngle(player.transform.eulerAngles.y, camAz);
                        float wantPush = 0f;
                        if (Mathf.Abs(combatOrbit) < 30f && Mathf.Abs(rel) < FaceCone)
                        {
                            float side = Mathf.Abs(rel) < 10f && Mathf.Abs(combatFacePush) > 1f ? Mathf.Sign(combatFacePush) : (rel >= 0f ? 1f : -1f);
                            wantPush = side * FaceCone - rel;
                        }
                        if (fresh) { combatFacePush = wantPush; combatFacePushVel = 0f; }
                        else combatFacePush = Mathf.SmoothDamp(combatFacePush, wantPush, ref combatFacePushVel, 0.2f, Mathf.Infinity, udt);
                    }
                    Vector3 v = CombatOffset(S, foeAz + combatRel + combatOrbit + combatFacePush, combatScale);
                    float len = v.magnitude;
                    Vector3 dir = v / len;
                    // 벽은 항상 실제 자리에서 다시 잰다: 막히면 바로 당기고, 풀리면 천천히 물러난다(평소 화면과 같은 규칙)
                    float fr = CastDistance(F, dir, len);
                    combatLen = fresh || fr < combatLen ? fr : Mathf.Lerp(combatLen, fr, 1f - Mathf.Exp(-6f * udt));
                    combatOff = dir * Mathf.Max(combatLen, 0.3f);
                    float foeDir = gd > 0.15f ? Mathf.Atan2(toG.x, toG.z) * Mathf.Rad2Deg : foeAz;
                    float lookAz = Mathf.Abs(Mathf.DeltaAngle(foeAz, foeDir)) < 90f ? foeDir : foeAz; // 경비가 앞쪽이면 경비 쪽을, 뒤면 주인공 앞을 본다
                    combatLookOff = Quaternion.Euler(0f, lookAz, 0f) * Vector3.forward * (Mathf.Min(foeDist, 2.2f) * S.combatCamLookToFoe);
                }
            }
            combatLive = on;
            // 옮겨 가는 길이 벽에 눌려 얼굴 앞까지 당겨지면 그동안은 평소 화면 쪽으로 물러난다
            // 2026-12-27 1차 실행판 확인 1/47_1: 눌릴 때는 바로(초당 30) 물러나고 풀릴 때만 천천히(초당 6) 돌아온다(예전엔 둘 다 초당 6이라 0.17초 동안 몸에 붙어 있었다)
            { float sq = Mathf.InverseLerp(0.55f, 0.95f, combatLen); combatSqueeze = Mathf.MoveTowards(combatSqueeze, sq, udt * (sq < combatSqueeze ? 30f : 6f)); }

            combatW = Mathf.MoveTowards(combatW, on ? 1f : 0f, udt / Mathf.Max(0.05f, on ? S.combatCamBlendIn : S.combatCamBlendOut));
            if (combatW <= 0f) { punchW = 0f; punchUntil = 0f; combatCand = -1; return; }

            // 꺼지는 동안에도 주인공을 따라가게 자리는 주인공 기준으로 들고 있다
            Vector3 cPos = F + combatOff;
            Vector3 lookDir = F + combatLookOff - cPos;
            Quaternion cRot = lookDir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(lookDir, Vector3.up) : rot;
            // 8차 5번(21_3, 85_2): 주인공(가슴)이 화면 가장자리 밖으로 나가면 그만큼 주인공 쪽으로 돌린다
            if (cam != null)
            {
                Vector3 toHero = F - cPos;
                float hl = toHero.magnitude;
                if (hl > 0.3f)
                {
                    float halfV = cam.fieldOfView * 0.5f, halfH = Mathf.Atan(Mathf.Tan(halfV * Mathf.Deg2Rad) * cam.aspect) * Mathf.Rad2Deg;
                    float limit = Mathf.Min(halfV, halfH) * 0.7f, off = Vector3.Angle(cRot * Vector3.forward, toHero / hl);
                    if (off > limit) cRot = Quaternion.Slerp(cRot, Quaternion.LookRotation(toHero, Vector3.up), (off - limit) / off);
                }
            }

            // 주먹 강조: 탈(머리)과 맞은 자리의 가운데로, 지금 화면 방향 그대로 밀고 들어간다
            float pWant = on && Time.unscaledTime < punchUntil ? 1f : 0f;
            punchW = Mathf.MoveTowards(punchW, pWant, udt / Mathf.Max(0.01f, pWant > punchW ? S.punchCamIn : S.punchCamOut));
            if (punchW > 0.001f)
            {
                Vector3 M = Vector3.Lerp(F + Vector3.up * 0.2f, punchPoint, 0.5f);
                Vector3 pd = cPos - M;
                float pl = pd.magnitude;
                if (pl > 0.05f)
                {
                    pd /= pl;
                    float pf = Mathf.Max(0.5f, CastDistance(M, pd, Mathf.Min(S.punchCamDistance, pl), 0.12f));
                    Vector3 pp = M + pd * pf;
                    float k = Mathf.SmoothStep(0f, 1f, punchW);
                    cRot = Quaternion.Slerp(cRot, Quaternion.LookRotation(M - pp, Vector3.up), k);
                    cPos = Vector3.Lerp(cPos, pp, k);
                }
            }

            float w = Mathf.SmoothStep(0f, 1f, combatW) * combatSqueeze;
            pos = Vector3.Lerp(pos, cPos, w);
            rot = Quaternion.Slerp(rot, cRot, w);
            if (w > 0.001f && w < 0.999f)
            {
                // 섞이는 동안 지나가는 중간 자리가 벽 속이면 그 앞으로 당긴다
                Vector3 t = pos - F;
                float tl = t.magnitude;
                if (tl > 0.4f)
                {
                    float f2 = CastDistance(F, t / tl, tl, 0.15f);
                    if (f2 < tl - 0.05f && f2 > 0.3f) pos = F + t / tl * f2;
                }
            }
        }

        /// <summary>도는 중심(주인공 가슴)에서 카메라까지: 방위 az(도, 월드), 거리 배율. 마우스 위아래(combatPitch)는 높이로.</summary>
        Vector3 CombatOffset(CombatSettings S, float az, float scale)
        {
            float d = Mathf.Max(0.5f, S.combatCamDistance * scale);
            float h = Mathf.Max(0.35f - S.combatCamLookHeight, S.combatCamHeight + d * Mathf.Sin(combatPitch * Mathf.Deg2Rad)); // 바닥 밑으로는 안 간다
            return Quaternion.Euler(0f, az, 0f) * Vector3.forward * d + Vector3.up * h;
        }

        /// <summary>후보 자리 i를 쓸 수 있나: 벽까지 빈 길이(m)를 돌려준다. 벽에 너무 당겨지거나, 상대가 벽 뒤로 가리거나, 몸이 가리면 −1.</summary>
        float CombatCandidate(int i, CombatSettings S, Vector3 F, float angle)
        {
            Vector3 v = CombatOffset(S, foeAz + candSign[i] * (angle + candAdd[i]) + combatOrbit, candScale[i]);
            float len = v.magnitude;
            Vector3 dir = v / len;
            float free = CastDistance(F, dir, len);
            if (free < Mathf.Min(S.combatCamMinDistance, len - 0.05f)) return -1f;
            Vector3 c = F + dir * free;
            Vector3 chest = foePos + Vector3.up * 1.3f, tc = c - chest;
            float tl = tc.magnitude;
            if (tl > 0.2f && CastDistance(chest, tc / tl, tl, losRadius) < tl - 0.1f) return -1f; // 상대가 벽 · 기둥 뒤
            Vector3 p = player.transform.position;
            if (SegmentGapXZ(p, c, chest) < 0.3f) return -1f; // 주인공 몸이 상대를 가린다
            foreach (var g in GuardCombat.All)
            {
                if (g == null || g.Guard.IsKnockedOut) continue;
                Vector3 gp = g.transform.position;
                if (Mathf.Abs(gp.y - p.y) > 1.5f) continue;
                if (SegmentGapXZ(gp, c, F) < 0.36f) return -1f; // 경비 몸이 주인공을 가린다(카메라가 경비 몸속인 경우 포함)
            }
            return free;
        }

        /// <summary>위에서 봤을 때 점 q와 선분 a → b 사이 거리(m). b 쪽 끝 15%는 뺀다(b에 서 있는 대상 자신 · 바로 붙은 상대는 가림이 아니다).</summary>
        static float SegmentGapXZ(Vector3 q, Vector3 a, Vector3 b)
        {
            Vector2 A = new Vector2(a.x, a.z), ab = new Vector2(b.x - a.x, b.z - a.z), aq = new Vector2(q.x - a.x, q.z - a.z);
            float t = Mathf.Clamp(Vector2.Dot(aq, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude), 0f, 0.85f);
            return (ab * t - aq).magnitude;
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

        // 2026-12-16 사용자 "게임 시작 화면에 보이는 부분 신경 쓰자": 창고 지붕 위를 높이 도는 궤도는 화면 대부분이 어두운 지붕이었다.
        // 잘 꾸며진 자리(부두·배·크레인, 도시 전경, 서쪽 항구, 하늘)를 천천히 미는 장면 다섯 개를 이어 보여 준다(장면 사이 0.8초 암전, 메뉴 아래에만).
        // (from, to, 바라볼 곳 from→to, 시야각)
        static readonly (Vector3 a, Vector3 b, Vector3 la, Vector3 lb, float fov)[] TitleShots =
        {
            (new Vector3(-56.6f, 2.1f, -27f), new Vector3(-56.4f, 2.6f, -21f), new Vector3(-57.5f, 4f, 6f), new Vector3(-57f, 5f, 8f),  55f), // 부두 남쪽: 배 옆판·크레인·주인공
            (new Vector3(-50f, 17f, -34f),  new Vector3(-41f, 15f, -39f),  new Vector3(-24.3f, 0f, 1.9f),  new Vector3(-22.5f, 0f, -4.5f),  50f), // 높은 자리: 창고·야적장·도시(2026-12-16 도시 불빛이 제목 글자 뒤에 깔려 21°로 숙임 → 도시 윤곽이 제목 위로)
            (new Vector3(-57f, 2.4f, 14.5f), new Vector3(-57f, 2.3f, 8.5f),  new Vector3(-55.5f, 3f, -15f), new Vector3(-56f, 3.5f, -18f), 55f), // 부두 북쪽: 배와 컨테이너 사이
            (new Vector3(-36f, 2.2f, -1f),  new Vector3(-38.5f, 2.5f, -4f), new Vector3(-52f, 3f, -16f),  new Vector3(-54f, 4f, -13f),   55f), // 야적장: 투광등 아래 바닥·컨테이너·배 옆판(2026-12-16 서쪽 바다 장면은 화면 대부분이 검어 바꿈)
            (new Vector3(-46f, 1.7f, -6f),  new Vector3(-45f, 1.7f, -4f),  new Vector3(-10f, 22f, 22f),   new Vector3(-10f, 34f, 22f),   68f), // 하늘과 도시 불빛
        };
        public const float TitleShotSeconds = 11f, TitleFade = 0.8f;
        /// <summary>시작 화면 장면 시계(시험 도구가 직접 정할 수 있게 public)</summary>
        public float titleClock;
        UnityEngine.UI.Image titleFade;

        void Orbit(float dt)
        {
            titleClock += dt;
            float total = TitleShots.Length * TitleShotSeconds;
            float t = Mathf.Repeat(titleClock, total);
            int i = Mathf.Min((int)(t / TitleShotSeconds), TitleShots.Length - 1);
            float u = (t - i * TitleShotSeconds) / TitleShotSeconds;
            var s = TitleShots[i];
            float e = u * u * (3f - 2f * u) * 0.6f + u * 0.4f; // 처음·끝을 조금 부드럽게
            Vector3 pos = Vector3.Lerp(s.a, s.b, e);
            Vector3 look = Vector3.Lerp(s.la, s.lb, e);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            cam.fieldOfView = s.fov;
            ShowPlayer(true);

            // 장면 끝·처음 0.8초 암전(메뉴는 이 위에 그려진다)
            float tin = t - i * TitleShotSeconds, tout = TitleShotSeconds - tin;
            float black = Mathf.Clamp01(1f - Mathf.Min(tin, tout) / TitleFade);
            if (titleClock < TitleFade) black = 0f; // 처음 켤 때는 바로 보인다
            EnsureTitleFade().color = new Color(0f, 0f, 0f, black);
        }

        UnityEngine.UI.Image EnsureTitleFade()
        {
            if (titleFade != null) { titleFade.enabled = true; return titleFade; }
            var go = new GameObject("TitleFade", typeof(Canvas), typeof(UnityEngine.UI.Image));
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = -50; // GameUI(10) 아래
            titleFade = go.GetComponent<UnityEngine.UI.Image>();
            titleFade.raycastTarget = false;
            var rt = titleFade.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return titleFade;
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
                bool inside = b.Contains(camPos);
                if (inside || (b.IntersectRay(ray, out float hit) && hit < len - 0.2f))
                {
                    // 2026-12-21: 카메라 바로 앞(occluderHideNear 안)의 소품은 반투명 판처럼 화면을 덮었다(컨테이너가 화면 오른쪽 1/3에 붉은 판) → 완전히 숨긴다
                    bool near = inside || b.SqrDistance(camPos) < occluderHideNear * occluderHideNear;
                    f.SetTarget(near ? 0f : Mathf.Min(f.fadedAlpha, occluderAlpha));
                }
            }
        }

        /// <summary>
        /// 좁은 통로 · 복도 판정(2026-12-21). 피벗에서 시점 좌우로 벽까지, 등 뒤(수평)로 빈 길이를 재서 좁을수록 1.
        /// 섞인 정도는 tightBlendRate로 천천히 바뀌어 거리 · 높이 · 어깨가 튀지 않는다.
        /// </summary>
        void UpdateTight(float dt, bool aiming)
        {
            float target = 0f;
            if (!aiming && player != null)
            {
                Quaternion yr = Quaternion.Euler(0f, yaw, 0f);
                Vector3 o = smoothPivot;
                float l = CastDistance(o, yr * Vector3.left, tightWidthStart, 0.15f);
                float r = CastDistance(o, yr * Vector3.right, tightWidthStart, 0.15f);
                float width = l + r + 0.4f; // 구 반지름 · 여유 0.05씩 되돌림
                float backFree = CastDistance(o, yr * Vector3.back, tightBackStart, 0.15f) + 0.2f;
                target = Mathf.Max(Mathf.InverseLerp(tightWidthStart, tightWidthFull, width), Mathf.InverseLerp(tightBackStart, tightBackFull, backFree));
            }
            tightBlend = Mathf.Lerp(tightBlend, target, 1f - Mathf.Exp(-tightBlendRate * Mathf.Max(0f, dt)));
        }

        /// <summary>
        /// 최종 화면 방향 보정(2026-12-21): ① 주인공 몸 가운데(발 위 피벗의 62%)가 화면 가운데 1/3 · 아래쪽 범위 밖이면 그만큼만 돌려 안으로 넣고
        /// ② 내려다보는 각도를 maxLookDown 이하로. 카메라 자리는 옮기지 않으므로 벽 충돌과 무관하다. 조준 중에는 하지 않는다(조준선 우선).
        /// </summary>
        Quaternion FrameGuard(Vector3 pos, Quaternion rot, bool aiming)
        {
            Vector3 e = rot.eulerAngles;
            float p = Mathf.DeltaAngle(0f, e.x), y = e.y;
            if (!aiming && cam != null)
            {
                Vector3 feet = smoothPivot - Vector3.up * pivotHeight;
                // 2026-12-25 Fable 8번: 벽에 바짝 붙은 동안은 몸 전체 대신 머리 · 어깨를 화면에 넣는다(어깨 너머 구도)
                Vector3 body = feet + Vector3.up * Mathf.Lerp(pivotHeight * 0.62f, pivotHeight + 0.15f, wallHug);
                Vector3 lc = Quaternion.Inverse(rot) * (body - pos);
                if (lc.z > 0.25f)
                {
                    float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * Mathf.Max(0.5f, cam.aspect);
                    float nx = lc.x / (lc.z * tanH), ny = lc.y / (lc.z * tanV);
                    float cx = Mathf.Clamp(nx, -frameHalfWidth, frameHalfWidth), cy = Mathf.Clamp(ny, frameBottom, frameTop);
                    // 2026-12-25 Fable 8번: 카메라가 몸에 바짝 붙은(벽을 등진) 동안은 몸 전체를 화면에 넣으려고 고개를 꺾지 않는다(53° 내려다봄 → 어깨 너머 그대로)
                    y += (Mathf.Atan(nx * tanH) - Mathf.Atan(cx * tanH)) * Mathf.Rad2Deg;
                    p -= (Mathf.Atan(ny * tanV) - Mathf.Atan(cy * tanV)) * Mathf.Rad2Deg;
                }
            }
            p = Mathf.Min(p, Mathf.Lerp(maxLookDown, WallMaxLookDown, wallHug));
            return Quaternion.Euler(p, y, 0f);
        }

        /// <summary>
        /// 2026-12-26 Fable 6차 1번 「벽 구석 · 구르기 · 뛰어넘기에서 주인공이 화면에서 사라짐」(75, 76_1, 77_1, 22_3): 전투 화면이 자리를 덮어쓴 뒤에도
        /// 주인공 가슴이 화면 안(가로 ±0.6, 세로 −0.55~0.35)에 들게 고개만 돌린다. 몸이 카메라 옆 · 뒤면 몸 쪽을 본다.
        /// </summary>
        Quaternion CombatFrameGuard(Vector3 pos, Quaternion rot)
        {
            if (cam == null || player == null) return rot;
            Vector3 body = player.transform.position + Vector3.up * (player.IsCrouching ? 0.7f : 1.05f);
            Vector3 lc = Quaternion.Inverse(rot) * (body - pos);
            if (lc.z <= 0.25f)
            {
                Vector3 to = body - pos;
                return to.sqrMagnitude > 0.01f ? Quaternion.Slerp(rot, Quaternion.LookRotation(to, Vector3.up), 0.85f) : rot;
            }
            Vector3 e = rot.eulerAngles;
            float p = Mathf.DeltaAngle(0f, e.x), y = e.y;
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * Mathf.Max(0.5f, cam.aspect);
            float nx = lc.x / (lc.z * tanH), ny = lc.y / (lc.z * tanV);
            // 2026-12-27 Fable 9차 5번 「주인공은 화면 가운데 30% 안」(밤3/6_1 복도에서 화면 아래로 빠짐): 가로 ±0.6 · 세로 −0.55~0.35 → 가로 · 세로 ±0.3
            float cx = Mathf.Clamp(nx, -HeroFrame, HeroFrame), cy = Mathf.Clamp(ny, -HeroFrame, HeroFrame);
            y += (Mathf.Atan(nx * tanH) - Mathf.Atan(cx * tanH)) * Mathf.Rad2Deg;
            p -= (Mathf.Atan(ny * tanV) - Mathf.Atan(cy * tanV)) * Mathf.Rad2Deg;
            return Quaternion.Euler(Mathf.Clamp(p, -60f, 70f), y, e.z);
        }

        /// <summary>전투 화면에서 주인공 가슴을 둘 화면 범위(가운데 기준 ±, 1 = 화면 끝)</summary>
        public const float HeroFrame = 0.3f;
        /// <summary>시험 기록용: 전투 화면에서 주인공에게서 물려 세운 횟수</summary>
        public static int HeroBackOffs;

        /// <summary>
        /// 2026-12-27 Fable 9차 5번 「벽 등지면 주인공을 지나침」(밤1_다시/13_1) · 「구른 뒤 사라짐」(37_4): 전투 화면이 벽에 밀려 주인공 몸 0.9m 안으로 붙거나
        /// 주인공을 지나쳐 앞에 서면, 몸(가슴)에서 카메라 쪽(지나쳤으면 상대 반대쪽)으로 벽이 허락하는 만큼(최대 1.4m) 물려 세운다. 못 물리면 그대로(가까우면 아래에서 흐린다)
        /// </summary>
        void HeroBackOff(ref Vector3 pos)
        {
            if (player == null) return;
            Vector3 body = player.transform.position + Vector3.up * (player.IsCrouching ? 0.75f : 1.15f);
            Vector3 d = pos - body;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            Vector3 toFoe = foePos - player.transform.position; toFoe.y = 0f;
            bool passed = toFoe.sqrMagnitude > 0.04f && Vector3.Dot(flat, toFoe) > 0f && flat.magnitude < 1.2f; // 카메라가 주인공과 상대 사이(주인공을 지나침)
            if (d.magnitude >= 0.9f && !passed) return;
            Vector3 dir = passed || flat.sqrMagnitude < 0.01f ? -toFoe.normalized : flat.normalized;
            if (dir.sqrMagnitude < 0.01f) dir = -player.transform.forward;
            dir = (dir + Vector3.up * 0.45f).normalized;
            float free = CastDistance(body, dir, 1.4f, 0.15f);
            if (free < Mathf.Max(0.6f, passed ? 0.6f : d.magnitude + 0.1f)) return;
            pos = body + dir * free;
            HeroBackOffs++;
        }

        // ---------------- 2026-12-27 1차 실행판 확인 3/13_1 「벽을 등지면 주인공이 완전히 안 보임」(셋째 밤 (5.1, 13.4), 서쪽을 볼 때) ----------------
        // 등 뒤가 평평한 벽이면 어깨 너머 자리(WallShoulder 0.3m)가 몸에서 0.42m 안으로 붙어 주인공을 통째로 숨겼다(ShowPlayer).
        // 카메라가 몸에서 RescueStart m 안이면 피벗 둘레(등 뒤 비스듬히 · 옆 · 머리 위)에서 RescueNeed m 넘게 빈 자리를 찾아 그리로 비켜 서고,
        // 주인공 앞쪽(보는 쪽 1.5m)을 본다. 빈 자리가 없으면 예전 그대로(가까우면 흐리고 아주 가까우면 숨김).
        // 2026-12-29 Fable 54점 「달리기 옆 사진에서 카메라가 반투명한 몸 안」(photo1_11_1): 몸은 0.8m(playerFullFadeDistance) 안이면 가장 흐린데 구조는 0.75m 안에서만 시작해
        // 0.75~0.8m에서는 비켜 설 자리를 찾지 않고 가장 흐린 몸 속에 머물렀다 → 가장 흐려지기 전(0.95m)부터 찾는다
        const float RescueStart = 0.95f, RescueRadius = 1.2f, RescueNeed = 0.85f;
        // (등 뒤에서 좌우로 돈 각°, 위로 드는 정도): 앞쪽 것부터 쓴다. 마지막 셋은 머리 위 쪽(천장이 높을 때만)
        static readonly Vector2[] rescueDirs = { new Vector2(35f, 0.25f), new Vector2(-35f, 0.25f), new Vector2(60f, 0.25f), new Vector2(-60f, 0.25f), new Vector2(85f, 0.3f), new Vector2(-85f, 0.3f), new Vector2(40f, 1.5f), new Vector2(-40f, 1.5f), new Vector2(0f, 2.5f) };
        float rescueW; int rescuePick = -1; Vector3 rescueOff;
        /// <summary>시험 기록용: 벽에 붙은 카메라를 옆 · 위로 비켜 세운 프레임 수</summary>
        public static int CloseRescues;

        Vector3 CloseRescue(Vector3 pos, ref Quaternion rot, float dt, bool aiming)
        {
            if (aiming || player == null || shotWeight > 0.01f) { rescueW = 0f; rescuePick = -1; return pos; }
            Vector3 feetP = player.transform.position;
            bool need = DistanceToSegment(pos, feetP + Vector3.up * 0.3f, smoothPivot) < RescueStart;
            if (need)
            {
                int best = -1;
                for (int k = -1; k < rescueDirs.Length && best < 0; k++)
                {
                    int i = k < 0 ? rescuePick : k; // 쓰던 자리를 먼저(좌우로 튀지 않게)
                    if (i < 0 || (k >= 0 && i == rescuePick)) continue;
                    Vector3 dir = (Quaternion.Euler(0f, yaw + 180f + rescueDirs[i].x, 0f) * Vector3.forward + Vector3.up * rescueDirs[i].y).normalized;
                    float free = CastDistance(smoothPivot, dir, RescueRadius);
                    if (free < RescueNeed) continue;
                    best = i; rescueOff = dir * free;
                }
                if (best >= 0) rescuePick = best; else need = false;
            }
            rescueW = Mathf.MoveTowards(rescueW, need ? 1f : 0f, Mathf.Max(0f, dt) * (need ? 8f : 2.5f));
            if (rescueW <= 0.001f) { rescuePick = -1; return pos; }
            CloseRescues++;
            float w = Mathf.SmoothStep(0f, 1f, rescueW);
            Vector3 np = Vector3.Lerp(pos, smoothPivot + rescueOff, w);
            // 섞이는 중간 자리가 벽 속이면 피벗 쪽으로 당긴다
            Vector3 t = np - smoothPivot; float tl = t.magnitude;
            if (tl > 0.1f) { float f = CastDistance(smoothPivot, t / tl, tl, 0.12f); if (f < tl - 0.02f) np = smoothPivot + t / tl * Mathf.Max(f, 0.05f); }
            Vector3 look = smoothPivot + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 1.5f - np;
            if (look.sqrMagnitude > 0.01f) rot = Quaternion.Slerp(rot, Quaternion.LookRotation(look, Vector3.up), w);
            return np;
        }

        static float DistanceToSegment(Vector3 q, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(q - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            return Vector3.Distance(q, a + ab * t);
        }

        [Header("카메라 바로 앞 소품 숨기기(2026-12-21)")]
        [Tooltip("카메라에서 이 거리(m) 안에 콜라이더가 있는 작은 소품은 화면에서 숨긴다(그림자는 남김). 경비실 책상 램프 · 모니터가 화면 귀퉁이에 크게 걸렸다")]
        [System.NonSerialized] public float nearPropRadius = 2.0f; // 2026-12-21 진단: 경비실 책상(램프 · 모니터가 한 메시)은 카메라에서 1.84m였다(넓은 화각 귀퉁이라 크게 보임)
        [Tooltip("이보다 큰(가장 긴 변, m) 물체는 숨기지 않는다(벽 · 바닥 · 큰 구조물)")]
        public float nearPropMaxSize = 3.0f;
        readonly Collider[] nearBuf = new Collider[128]; // 사무실처럼 콜라이더가 많은 곳에서 넘치면 책상이 빠졌다
        readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> nearHidden = new Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
        readonly HashSet<Renderer> nearNow = new HashSet<Renderer>();
        readonly List<Renderer> nearTmp = new List<Renderer>();
        readonly Dictionary<Collider, Renderer[]> nearPropCache = new Dictionary<Collider, Renderer[]>();

        /// <summary>
        /// 카메라 바로 앞(nearPropRadius 안)에 걸린 작은 소품을 숨긴다. 콜라이더가 닿은 소품 묶음(콜라이더에서 위로 올라가며 전체 크기가
        /// nearPropMaxSize 이하인 가장 큰 부모)의 렌더러 가운데, 주인공 몸보다 0.4m 넘게 카메라에 가까운 것만 그림자 전용으로 바꾼다.
        /// 콜라이더 없는 장식(램프 · 모니터)도 같은 묶음이면 함께 숨는다. 카메라가 떠나면 원래대로.
        /// </summary>
        /// <summary>
        /// 2026-12-29 Fable 54점 「손이 보이지 않는 모서리를 짚음」(parkour_06_0 · 07_0 · 07_1 · 07_3, 옆 카메라에서도 상자가 사라짐): 오르는 동안 발 자리 · 가슴 높이 점이
        /// 짚는 상자 앞면에 붙거나 그 안으로 들어가, 카메라 → 가슴 선 검사가 그 상자(가장 긴 변 2.4m 이하)를 「가리는 소품」으로 숨겼다.
        /// 지금 오르는 중(끝난 뒤 ClimbSettle초 포함)이면 발 · 피벗에서 0.5m 안의 물체, 아니면 발밑에서 밟고 선 물체는 숨기지 않는다.
        /// </summary>
        bool HeldByPlayer(Collider c)
        {
            if (player == null) return false;
            Bounds b = c.bounds;
            Vector3 feetP = player.transform.position;
            if (climbRecentNow)
            {
                b.Expand(1.0f); // 둘레 0.5m
                return b.Contains(feetP + Vector3.up * 0.1f) || b.Contains(smoothPivot);
            }
            b.Expand(new Vector3(0.1f, 0.3f, 0.1f));
            return b.Contains(feetP) && feetP.y >= c.bounds.max.y - 0.15f; // 밟고 선 윗면
        }
        bool climbRecentNow;

        void HideNearProps(Vector3 camPos)
        {
            nearNow.Clear();
            // 연출 화면(상호작용 · 암살 클로즈업) · 전투 가까운 화면은 일부러 고른 자리라 숨기지 않는다(목표 사물함이 사라졌다)
            // 2026-12-26 Fable 7차 2번 「구르기 뒤 소품이 화면 가림」(28): 전투 화면(어깨 너머 4m)도 숨긴다
            if (player != null && nearPropRadius > 0f && shotWeight < 0.01f)
            {
                Vector3 feetP = player.transform.position;
                float bodyD = DistanceToSegment(camPos, feetP + Vector3.up * 0.3f, feetP + Vector3.up * Mathf.Max(0.6f, pivotHeight));
                // 2026-12-27 Fable 9차 5번 「문짝이 주인공을 가림」(완주판 96_1): 카메라 → 주인공 가슴 · 머리 선에 걸린 작은 물체(문짝 · 상자, 가장 긴 변 LosHideMaxSize 이하)는 그림자만 남긴다
                foreach (float hy in new[] { 0.9f, 1.45f })
                {
                    Vector3 tgt = feetP + Vector3.up * (player.IsCrouching ? hy * 0.65f : hy), ray = tgt - camPos;
                    float rl = ray.magnitude;
                    if (rl < 0.3f) continue;
                    int nh = Physics.RaycastNonAlloc(camPos, ray / rl, losHits, rl - 0.25f, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < nh; i++)
                    {
                        var c = losHits[i].collider;
                        if (c == null || IsIgnored(c) || c.GetComponentInParent<CameraFadeable>() != null || HeldByPlayer(c)) continue;
                        Vector3 ce = c.bounds.size;
                        if (Mathf.Max(ce.x, Mathf.Max(ce.y, ce.z)) > LosHideMaxSize) continue; // 벽 · 큰 구조물은 숨기지 않는다(카메라 충돌이 맡는다)
                        foreach (var r in NearPropRenderers(c)) if (r != null && r.enabled) { Vector3 re = r.bounds.size; if (Mathf.Max(re.x, Mathf.Max(re.y, re.z)) <= LosHideMaxSize) nearNow.Add(r); }
                    }
                }
                float limit = bodyD - 0.4f;
                if (limit > 0.05f)
                {
                    // 소품 묶음은 콜라이더(책상 몸통 상자 등)가 카메라에서 조금 떨어져 있어도 찾고(+1.0m), 숨기는 것은 렌더러가 가까운 것만
                    int n = Physics.OverlapSphereNonAlloc(camPos, Mathf.Min(nearPropRadius, limit) + 1.0f, nearBuf, collisionMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var c = nearBuf[i];
                        if (c == null || IsIgnored(c) || c.GetComponentInParent<CameraFadeable>() != null || HeldByPlayer(c)) continue;
                        var rs = NearPropRenderers(c);
                        float lim = Mathf.Min(nearPropRadius, limit);
                        foreach (var r in rs)
                            if (r != null && r.enabled && !IsSlab(r.bounds) && NearEnough(r, camPos, lim)) nearNow.Add(r);
                    }
                    // 2026-12-27 1차 실행판 확인 3/17_2 「배전반 앞에서 상자 흰 판이 카메라를 가로질러 주인공을 가림」: 배경 교체 모델(배전반 상자 · 문짝 등)은 충돌체를 지워
                    // 위 검사에 잡히지 않았다 → 충돌체 없는 작은 렌더러는 처음에 2m 칸으로 모아 두고 같은 규칙(카메라에서 가깝고 주인공보다 0.4m 넘게 앞)으로 숨긴다
                    {
                        float limC = Mathf.Min(nearPropRadius, limit);
                        EnsureLooseProps();
                        int x0 = Mathf.FloorToInt((camPos.x - limC - nearPropHysteresis) / LooseCell), x1 = Mathf.FloorToInt((camPos.x + limC + nearPropHysteresis) / LooseCell);
                        int z0 = Mathf.FloorToInt((camPos.z - limC - nearPropHysteresis) / LooseCell), z1 = Mathf.FloorToInt((camPos.z + limC + nearPropHysteresis) / LooseCell);
                        for (int gx = x0; gx <= x1; gx++)
                            for (int gz = z0; gz <= z1; gz++)
                                if (looseProps.TryGetValue(new Vector2Int(gx, gz), out var lst))
                                    foreach (var r in lst)
                                        if (r != null && r.enabled && r.gameObject.activeInHierarchy && NearEnough(r, camPos, limC)) nearNow.Add(r);
                    }
                    // 카메라 통과 소품(CameraFadeable: 책상 · 선반 · 사물함 등)은 콜라이더 검사에서 빠지므로 범위로 따로 본다(2026-12-21 경비실 책상 램프 · 모니터)
                    float limF = Mathf.Min(nearPropRadius, limit), lim2f = (limF + nearPropHysteresis) * (limF + nearPropHysteresis);
                    foreach (var f in CameraFadeable.All)
                    {
                        if (f == null || f == playerFade || f.slots == null) continue;
                        Bounds fb = f.WorldBounds;
                        if (fb.SqrDistance(camPos) >= lim2f) continue;
                        Vector3 fe = fb.size;
                        if (Mathf.Max(fe.x, Mathf.Max(fe.y, fe.z)) > nearPropMaxSize) continue; // 컨테이너처럼 큰 것은 UpdateFades의 흐리기로
                        foreach (var sl in f.slots)
                            if (sl != null && sl.renderer != null && sl.renderer.enabled && !IsSlab(sl.renderer.bounds) && NearEnough(sl.renderer, camPos, limF)) nearNow.Add(sl.renderer);
                    }
                }
            }
            if (!AttachedNotesOff) HideAttachedNotes();
            foreach (var r in nearNow)
                if (!nearHidden.ContainsKey(r)) { nearHidden[r] = r.shadowCastingMode; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; }
            if (nearHidden.Count > nearNow.Count)
            {
                nearTmp.Clear();
                foreach (var kv in nearHidden) if (!nearNow.Contains(kv.Key)) nearTmp.Add(kv.Key);
                foreach (var r in nearTmp) { if (r != null) r.shadowCastingMode = nearHidden[r]; nearHidden.Remove(r); }
            }
        }

        // 2026-12-29 셋째 밤 「갈색 판자가 경비 정강이를 뚫음」: 상자(Crate_W3)는 숨기는데 옆면에 붙은 노랑 쪽지 판(상자 자식이 아님)은
        // 남아 허공에 떠서 뒤의 경비를 가렸다 → 쪽지 뒤에 받치는 물체가 숨겨지면 쪽지도 함께 숨긴다
        readonly List<(Renderer[] host, Renderer[] note)> attachedNotes = new List<(Renderer[], Renderer[])>();
        UnityEngine.SceneManagement.Scene attachedScene;
        public static bool AttachedNotesOff; // 2026-12-29 전후 비교용
        void HideAttachedNotes()
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (sc != attachedScene)
            {
                attachedScene = sc;
                attachedNotes.Clear();
                foreach (var note in FindObjectsByType<CodeNote>(FindObjectsSortMode.None))
                {
                    // 읽는 쪽이 forward이므로 받치는 물체는 바로 뒤
                    foreach (var c in Physics.OverlapSphere(note.transform.position - note.transform.forward * 0.04f, 0.02f, ~0, QueryTriggerInteraction.Ignore))
                        attachedNotes.Add((NearPropRenderers(c), note.GetComponentsInChildren<Renderer>(true)));
                }
            }
            foreach (var a in attachedNotes)
            {
                bool hostHidden = false;
                foreach (var h in a.host) if (h != null && nearNow.Contains(h)) { hostHidden = true; break; }
                if (!hostHidden) continue;
                foreach (var r in a.note) if (r != null && r.enabled) nearNow.Add(r);
            }
        }

        // 충돌체 없는 작은 정적 렌더러(2m 칸별). 장면이 바뀌면 다시 모은다
        const float LooseCell = 2f, LooseMaxSize = 1.6f;
        readonly Dictionary<Vector2Int, List<Renderer>> looseProps = new Dictionary<Vector2Int, List<Renderer>>();
        UnityEngine.SceneManagement.Scene loosePropsScene;
        void EnsureLooseProps()
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (sc == loosePropsScene) return;
            loosePropsScene = sc;
            looseProps.Clear();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                Bounds b = r.bounds;
                Vector3 e = b.size;
                if (Mathf.Max(e.x, Mathf.Max(e.y, e.z)) > LooseMaxSize || IsSlab(b) || b.max.y < 0.15f) continue; // 큰 것 · 벽판 · 바닥 장식은 두고
                if (r.GetComponentInParent<Collider>() != null || r.GetComponentInChildren<Collider>() != null) continue; // 충돌체가 있으면 위 검사가 맡는다
                if (r.GetComponentInParent<PlayerController>() != null || r.GetComponentInParent<GuardAI>() != null || r.GetComponentInParent<CameraFadeable>() != null) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                var key = new Vector2Int(Mathf.FloorToInt(b.center.x / LooseCell), Mathf.FloorToInt(b.center.z / LooseCell));
                if (!looseProps.TryGetValue(key, out var lst)) looseProps[key] = lst = new List<Renderer>();
                lst.Add(r);
            }
        }

        const float LosHideMaxSize = 2.4f;
        readonly RaycastHit[] losHits = new RaycastHit[16];
        [Tooltip("한 번 숨긴 소품은 이만큼(m) 더 멀어져야 다시 보인다(경계에서 깜빡이지 않게)")]
        public float nearPropHysteresis = 0.3f;

        bool NearEnough(Renderer r, Vector3 camPos, float lim)
        {
            if (nearHidden.ContainsKey(r)) lim += nearPropHysteresis;
            return r.bounds.SqrDistance(camPos) < lim * lim;
        }

        /// <summary>벽 · 바닥 · 천장 판처럼 한 변이 얇고(0.25m 아래) 다른 변이 넓은(1.5m 넘음) 것은 숨기지 않는다(숨기면 구멍이 보인다)</summary>
        static bool IsSlab(Bounds b)
        {
            Vector3 e = b.size;
            float mn = Mathf.Min(e.x, Mathf.Min(e.y, e.z)), mx = Mathf.Max(e.x, Mathf.Max(e.y, e.z));
            return mn < 0.25f && mx > 1.5f;
        }

        void RestoreNearProps()
        {
            if (nearHidden.Count == 0) return;
            foreach (var kv in nearHidden) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
            nearHidden.Clear();
        }

        // 2026-12-26 Fable 6차 1번 「적이 카메라와 주인공 사이에 서면 화면을 가림」(사진 39, 83_2): 그 경비는 그림자만 남기고 숨긴다
        readonly System.Collections.Generic.Dictionary<GuardAI, Renderer[]> guardRenderers = new System.Collections.Generic.Dictionary<GuardAI, Renderer[]>();
        readonly System.Collections.Generic.Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> guardShadowModes = new System.Collections.Generic.Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
        readonly System.Collections.Generic.HashSet<GuardAI> hiddenGuards = new System.Collections.Generic.HashSet<GuardAI>();
        // 2026-12-30 「셋째 경비 손과 봉이 카메라 바로 앞을 가림」(맞는 순간 멈춤 1차 판정 새판_S1 사진 4장): 몸통 두 점만 봐서 카메라 쪽으로 뻗은 팔 · 봉은 못 잡았다
        // → 양손과 봉 끝도 본다. 카메라 HandNearCam 안이거나, 카메라에서 HandLineReach 안에서 카메라 → 보는 곳 선에 HandLineGap보다 가까우면 숨긴다
        const float HandNearCam = 0.4f, HandLineReach = 1.2f, HandLineGap = 0.2f;
        struct GuardLimbs { public Transform lh, rh; public GuardGear gear; }
        readonly System.Collections.Generic.Dictionary<GuardAI, GuardLimbs> guardLimbs = new System.Collections.Generic.Dictionary<GuardAI, GuardLimbs>();
        /// <summary>시험용: 손 · 봉 때문에 숨긴 경비 수(마지막 프레임)</summary>
        public int HiddenByLimbs { get; private set; }

        bool LimbBlocks(GuardAI g, Vector3 camPos, Vector3 target)
        {
            if (!guardLimbs.TryGetValue(g, out var L))
            {
                var an = g.GetComponentInChildren<Animator>();
                if (an != null && an.isHuman) { L.lh = an.GetBoneTransform(HumanBodyBones.LeftHand); L.rh = an.GetBoneTransform(HumanBodyBones.RightHand); }
                L.gear = g.GetComponent<GuardGear>();
                guardLimbs[g] = L;
            }
            float line = Vector3.Distance(camPos, target);
            bool Hit(Vector3 q)
            {
                float dc = Vector3.Distance(q, camPos);
                if (dc < HandNearCam) return true;
                if (dc > HandLineReach || dc > line - 0.3f) return false; // 보는 곳 가까이(상대 몸 · 맞는 자리)는 가림이 아니다
                return DistanceToSegment(q, camPos, target) < HandLineGap;
            }
            if (L.lh != null && Hit(L.lh.position)) return true;
            if (L.rh != null && Hit(L.rh.position)) return true;
            if (L.gear != null && L.gear.baton != null && L.gear.baton.activeInHierarchy && !L.gear.BatonDropped)
            {
                var bt = L.gear.baton.transform;
                Vector3 tip = bt.TransformPoint(new Vector3(0f, 0f, -0.55f)), mid = bt.TransformPoint(new Vector3(0f, 0f, -0.27f));
                if (Hit(tip) || Hit(mid)) return true;
            }
            return false;
        }
        void HideBlockingGuards(Vector3 camPos)
        {
            Vector3 chest = player.transform.position + Vector3.up * 1.2f;
            // 2026-12-28 A묶음 1번 (303_1 「숨통 끊기 0.66초 뒤 Guard_Vault 등판이 화면 절반」): 연출 중(shotWeight ≥ 0.5)에는 숨기지 않았다
            // → 암살 연출 중에는 찍는 경비(ShotSubject)만 빼고, 카메라 0.8m 안이거나 카메라 → 보는 곳 선에 걸린(보는 곳보다 0.6m 이상 앞) 경비를 숨긴다. 다른 연출(ShotSubject 없음)은 예전 그대로
            bool inShot = shotWeight >= 0.5f;
            bool allow = !inShot || ShotSubject != null;
            Vector3 target = inShot ? shotLookCur : chest;
            float camToPlayer = Vector3.Distance(camPos, target);
            int byLimbs = 0;
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                bool hide = false;
                if (allow && !g.IsKnockedOut && !(inShot && g == ShotSubject))
                {
                    Vector3 gp = g.transform.position;
                    float toCam = Vector3.Distance(gp + Vector3.up * 1.2f, camPos);
                    // 카메라 쪽에 있고(주인공보다 가깝게), 카메라 → 주인공 선에 몸통(반지름 약 0.45m)이 걸리면
                    if (toCam < camToPlayer - (inShot ? 0.6f : 0f) && toCam < 3f)
                    {
                        float gap = Mathf.Min(DistanceToSegment(gp + Vector3.up * 1.0f, camPos, target), DistanceToSegment(gp + Vector3.up * 1.6f, camPos, target));
                        bool isFoe = combatLive && (gp - foePos).sqrMagnitude < 0.25f;
                        // 2027-01-01 Fable 12차: 카메라 바로 앞에 크게 선 경비(싸우는 상대 말고)가 화면 절반을 가림 → 0.7 → 1.4m
                        hide = gap < (inShot ? 0.35f : 0.45f) || toCam < (inShot ? 0.8f : isFoe ? 0.7f : 1.4f);
                    }
                    else if (inShot && toCam < 0.8f) hide = true; // 카메라가 몸 속 · 바로 뒤
                    bool foe = combatLive && (gp - foePos).sqrMagnitude < 0.25f; // 전투 화면이 찍는 상대는 숨기지 않는다
                    if (!hide && !foe && toCam < 3f && LimbBlocks(g, camPos, target)) { hide = true; byLimbs++; }
                }
                if (hide == hiddenGuards.Contains(g)) continue;
                if (!guardRenderers.TryGetValue(g, out var rs)) { rs = g.GetComponentsInChildren<Renderer>(); guardRenderers[g] = rs; }
                foreach (var r in rs)
                {
                    if (r == null) continue;
                    if (hide) { guardShadowModes[r] = r.shadowCastingMode; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; }
                    else if (guardShadowModes.TryGetValue(r, out var m)) { r.shadowCastingMode = m; guardShadowModes.Remove(r); }
                }
                if (hide) hiddenGuards.Add(g); else hiddenGuards.Remove(g);
            }
            HiddenByLimbs = byLimbs;
        }

        void OnDestroy() { RestoreNearProps(); }

        /// <summary>콜라이더가 붙은 물체(없으면 그 부모) 아래 렌더러 가운데 하나하나가 nearPropMaxSize 이하인 것. 묶음 전체 크기로 거르면
        /// 묶음 안에 큰 렌더러가 하나만 있어도 책상 전체가 빠졌다(2026-12-21).</summary>
        Renderer[] NearPropRenderers(Collider c)
        {
            if (nearPropCache.TryGetValue(c, out var rs)) return rs;
            Transform t = c.transform;
            var all = t.GetComponentsInChildren<Renderer>();
            if (all.Length == 0 && t.parent != null) all = t.parent.GetComponentsInChildren<Renderer>();
            var keep = new List<Renderer>();
            foreach (var r in all)
            {
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                Vector3 e = r.bounds.size;
                if (Mathf.Max(e.x, Mathf.Max(e.y, e.z)) <= nearPropMaxSize) keep.Add(r);
            }
            rs = keep.ToArray();
            nearPropCache[c] = rs;
            return rs;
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

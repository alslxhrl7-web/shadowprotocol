using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// Humanoid Animator 파라미터를 캐릭터 상태에서 채운다(모델 루트, Animator 옆에 붙인다).
    /// Speed: 실제 이동 속도(m/s) — 블렌드 트리 임계값이 클립 고유 속도라 그 범위에서는 발이 미끄러지지 않는다.
    /// MoveScale: 가장 빠른 클립보다 빠를 때만 재생 속도를 올려 보폭을 맞춘다.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class CharacterAnimDriver : MonoBehaviour
    {
        public Transform mover;
        public PlayerController player;
        public GuardAI guard;
        CharacterProceduralPose pose;

        // 서서 걷기·뛰기 보폭 늘이기(2026-12-13, 언리얼 Stride Warping): 속도 비율 중 보폭 몫을 자세 보정에 넘기고, 지금 실제 보폭으로 재생 속도를 나눈다
        float StandStride(float v, float natural)
        {
            if (pose == null || !pose.standStrideWarp || natural <= 0f) { if (pose != null) pose.standStrideTarget = 1f; return 1f; }
            // 2026-12-28: 상한은 사람 보폭 쪽으로 올린 값(CharacterProceduralPose.StrideWarpMaxNow, 씬의 1.22를 1.32로)
            pose.standStrideTarget = Mathf.Clamp(Mathf.Pow(Mathf.Max(0.01f, v / natural), pose.strideWarpShare), pose.strideWarpMin, pose.StrideWarpMaxNow);
            return pose.StandStrideNow;
        }

        [Header("클립 고유 속도(m/s)")]
        public float runNatural = 3.2f;
        public float crouchWalkNatural = 1f;
        [Tooltip("플레이어 걷기 클립 고유 속도(0이면 걷기 고정 재생 안 함)")]
        public float walkNatural = 0f;
        public float maxMoveScale = 1.8f;
        [Tooltip("플레이어 Speed·MoveScale 파라미터 감쇠 시간(초)")]
        public float paramDamp = 0.08f;
        [Tooltip("기절체를 끌다 멈출 때 걷기→대기 전환 감쇠(초)")]
        public float dragStopDamp = 0.16f;
        [Tooltip("감속 중일 때 이만큼(초) 뒤의 속도로 동작을 고른다(애니메이터 1프레임 지연·감쇠를 메워 멈춘 몸에 걷기 동작이 남지 않게)")]
        public float stopLead = 0.03f;

        [Header("던지기")]
        public float throwDuration = 1.15f;
        [Tooltip("던지기 시작 후 손이 앞으로 나가는(물체를 놓는) 시점")]
        public float throwReleaseDelay = 0.6f;

        public float ThrowReleaseDelay => throwReleaseDelay;
        /// <summary>상체 레이어를 계속 켠다(전투 막기). 상체 레이어에 Block 상태(클립)가 있을 때만 효과가 있다.</summary>
        [System.NonSerialized] public bool HoldUpperLayer;
        /// <summary>이 시각(Time.time)까지 웅크림·이동 속도 값을 그대로 둔다 — 암살 크로스페이드 동안(PlayerTools)</summary>
        [System.NonSerialized] public float HoldCrouchUntil = -1f;

        // 2026-12-21 Fable 지적 "웅크림 전환이 0.13초로 툭 꺼진다": SmoothDamp(0.15)는 출발이 급해 골반이 앞 0.1초에 대부분 내려갔다
        // → 정한 시간 동안 SmoothStep(천천히 출발 · 가운데 빠름 · 천천히 멈춤)으로 Crouch 값을 옮긴다. 도중에 반대로 바뀌면 남은 거리만큼 짧게.
        // 직렬화하지 않는 까닭: 인스펙터 값은 열린 씬 주인공에 저장되어, 코드 기본값을 바꿔도 적용되지 않았다(같은 날 두 번 겪음). 조절은 여기 숫자로.
        // 웅크려 걷기 시험(골반 10→90%) 실측: 내려갈 때 0.46 → 0.16~0.20초, 0.7 → 0.20~0.26초 / 일어설 때 0.48 → 0.24~0.32초, 0.62 → 0.42~0.62초
        /// <summary>서기 → 웅크리기 전체 시간(초)</summary>
        [System.NonSerialized] public float crouchDownSec = 0.6f;
        /// <summary>웅크리기 → 서기 전체 시간(초)</summary>
        [System.NonSerialized] public float crouchUpSec = 0.64f;
        /// <summary>무릎 꿇은 대기(멈춰 웅크림)에서 일어서는 전체 시간(초) — 골반이 더 많이 오른다</summary>
        [System.NonSerialized] public float kneelRiseSec = 0.72f;
        float crouchFrom, crouchGoal = -1f, crouchT, crouchDur = 1f;
        /// <summary>애니메이터 Crouch 값(0 서기 ~ 1 웅크림). 파라미터가 없으면 -1 — CharacterProceduralPose가 같은 곡선을 쓰려고 읽는다</summary>
        public float CrouchBlend => hasCrouch ? crouch : -1f;

        static readonly int HSpeed = Animator.StringToHash("Speed");
        static readonly int HCrouch = Animator.StringToHash("Crouch");
        static readonly int HMoveScale = Animator.StringToHash("MoveScale");
        static readonly int HThrow = Animator.StringToHash("Throw");
        static readonly int HSearching = Animator.StringToHash("Searching");
        static readonly int HDown = Animator.StringToHash("Down");
        static readonly int HBlockState = Animator.StringToHash("Block"), HBlockPath = Animator.StringToHash("UpperBody.Block");

        Animator anim;
        Vector3 last;
        float speed, crouch, layerW, throwTimer, talkTimer, lastV;
        bool kneelRise; // 무릎 꿇은 대기(멈춰 웅크림)에서 일어나는 중
        PlayerTools dragTools;
        bool dragBack; // 끄는 중 마지막 이동이 뒷걸음이었음(멈춰도 걷기 클립 거꾸로 재생 유지)
        bool hasCrouch, hasThrow, hasSearch, hasDown;

        // ---- 출발·멈춤 동작(2026-12-13, 언리얼 Distance Matching): VARCO 멈춤 클립(왼발·오른발)·출발 클립의 재생 위치를
        // "남은 감속 거리 v²/2a"·"출발 뒤 간 거리"로 고른다. 몸이 0.1초 만에 서도 클립 속 발과 실제 몸 이동이 같은 거리라 디딘 발이 미끄러지지 않는다.
        static readonly int HLocoT = Animator.StringToHash("LocoT"), HStLoco = Animator.StringToHash("Locomotion"),
            HStStopL = Animator.StringToHash("StopL"), HStStopR = Animator.StringToHash("StopR"), HStStart = Animator.StringToHash("StartWalk");
        // 2026-12-13 뛰다 멈춤 · 제자리 돌기 · 걸으며 꺾기(사용자 지시). 회전은 클립의 몸 회전 곡선(Ghost7LocoTables.*Yaw)대로 캐릭터 자체를 돌린다
        // (언리얼 Turn In Place의 루트 회전 방식): 디딘 발이 몸 회전과 같이 돌아 제자리에서 비벼지지 않는다.
        static readonly int HStRunStop = Animator.StringToHash("RunStop"), HStT90R = Animator.StringToHash("Turn90R"), HStT90L = Animator.StringToHash("Turn90L"),
            HStT180L = Animator.StringToHash("Turn180L"), HStT180R = Animator.StringToHash("Turn180R"),
            HStWTL = Animator.StringToHash("WalkTurnL"), HStWTR = Animator.StringToHash("WalkTurnR");
        // 2026-12-13 Fable 검수: 회전 상태가 멈춤·출발과 같은 LocoT를 쓰면, 멈춤 끝(0.85)에서 돌기로 갈 때 LocoT = 0이 섞여 나가는 멈춤 클립까지
        // 0(걷는 자세)으로 되감아 0.12초 동안 골반 −5cm·발목 9.8 m/s 튐(v17 F487~494) → 회전 상태는 TurnT로 따로
        static readonly int HTurnT = Animator.StringToHash("TurnT");
        [Tooltip("제자리 돌기: 서 있거나 이보다 느릴 때(m/s) 입력이 이 각도(도) 넘게 옆·뒤면")]
        public float pivotMaxSpeed = 0.35f, pivotMinAngle = 60f;
        [Tooltip("제자리 돌기 재생 배율(클립은 90°에 약 1.1초, 180°에 1.3초)")]
        public float pivotPlayRate = 2f;
        [Tooltip("다 돌기 전 이 비율만큼 돌았고 입력이 있으면 걷기로 넘어간다")]
        public float pivotExitFrac = 0.85f;
        [Tooltip("걸으며 꺾기: 걷는 중 입력이 이 범위(도)만큼 옆으로 바뀌면")]
        public float walkTurnMin = 55f, walkTurnMax = 125f;
        public float walkTurnPlayRate = 1.6f;
        [Tooltip("걸으며 꺾기를 이만큼 돌면 끝내고 남은 각도는 평소 회전에 맡긴다(표 끝 0.5초는 14°를 천천히 돌아 그동안 입력이 무시됐다)")]
        public float walkTurnExitFrac = 0.88f;
        [Tooltip("걸으며 꺾기 중 입력이 처음 목표에서 이 각도(도) 넘게 벗어나면 취소")]
        public float walkTurnCancelAngle = 45f;
        [Tooltip("회전 클립 각도를 늘리고 줄이는 허용 폭(0 = 클립 회전 그대로 — 디딘 발이 가장 정확)")]
        public float turnScaleDev = 0f;
        [Tooltip("회전 부호 확인용(1 = 클립 회전 곡선 그대로)")]
        public float turnYawSign = 1f;
        bool hasTurn, hasRunStop;
        float[] turnTab, turnPX, turnPZ; float turnYaw0, turnScale, turnSign, turnTarget, turnGoalYaw, appliedT; Vector3 turnLocPrev; CharacterController turnCC;
        bool hasTurnT; int locoParam = HLocoT;
        float prevYaw; int prevYawFrame = -10; // 지난 LateUpdate 끝의 몸 방향(돌기 시작 각도 기준)
        [Header("출발·멈춤 동작(거리 맞추기)")]
        public bool locoClips = true;
        public float locoBlendIn = 0.12f;
        public float locoBlendOut = 0.25f;
        [Tooltip("이 시간(초) 이상 서 있다가 출발할 때만 출발 동작")]
        public float startAfterIdle = 0.2f;
        int locoMode, locoState; // 0 없음, 1 멈춤, 2 출발
        float[] locoTab;
        float locoT, locoLen, locoDist, idleTime;
        bool hasLoco;
        Transform lFootB, rFootB;
        public int LocoMode => locoMode;

        static float TimeAtRem(float[] rem, float d)
        {
            if (d >= rem[0]) return 0f;
            for (int k = 1; k < rem.Length; k++)
                if (rem[k] <= d)
                {
                    float a = rem[k - 1] - rem[k];
                    return (k - 1 + (a > 1e-5f ? (rem[k - 1] - d) / a : 1f)) / Ghost7LocoTables.Fps;
                }
            return (rem.Length - 1) / Ghost7LocoTables.Fps;
        }
        static float TimeAtDist(float[] tr, float x)
        {
            if (x <= tr[0]) return 0f;
            for (int k = 1; k < tr.Length; k++)
                if (tr[k] >= x)
                {
                    float a = tr[k] - tr[k - 1];
                    return (k - 1 + (a > 1e-5f ? (x - tr[k - 1]) / a : 1f)) / Ghost7LocoTables.Fps;
                }
            return (tr.Length - 1) / Ghost7LocoTables.Fps;
        }
        static int Idx(float t, int n) => Mathf.Clamp(Mathf.RoundToInt(t * Ghost7LocoTables.Fps), 0, n - 1);

        void LocoBegin(int mode, int state, float[] tab, float t, float blend = -1f)
        {
            locoMode = mode; locoState = state; locoTab = tab; locoT = t;
            locoLen = (tab.Length - 1) / Ghost7LocoTables.Fps;
            locoParam = mode >= 4 ? HTurnT : HLocoT;
            anim.SetFloat(locoParam, Mathf.Clamp01(locoT / locoLen));
            anim.CrossFadeInFixedTime(state, blend >= 0f ? blend : locoBlendIn, 0);
        }
        // 다른 동작(암살·뛰어넘기·끌기)이 애니메이터를 가져갈 때: 걷기로 되돌리는 크로스페이드 없이 손만 뗀다
        // (Fable 검수: 같은 프레임 LocoEnd가 Locomotion으로 다시 섞어 찌르기·넘기 클립을 끊을 수 있었다)
        void LocoRelease()
        {
            locoMode = 0;
            if (player != null) player.ExternalTurn = 0;
            if (pose != null) pose.clipDrivesFeet = false;
        }
        void LocoEnd(float blend)
        {
            locoMode = 0;
            if (player != null) player.ExternalTurn = 0;
            if (pose != null) pose.clipDrivesFeet = false;
            // 2026-12-22 걸음 이어 붙이기: 출발·돌기 동작에서 걷기로 갈 때 걷기 클립을 아무 데서나 틀어, 0.25초 섞이는 동안 왼발·오른발이 서로 다른
            // 걸음이 평균났다(출발 뒤 0.8~1.1초 두 발이 함께 5~10cm 뜬 채 무릎을 굽히고 종종거림) → 지금 두 발 모양에 가장 가까운 자리에서 튼다
            float len = anim.GetCurrentAnimatorStateInfo(0).length;
            if (player != null && player.HasMoveInput && !player.IsRunning && !player.IsCrouching && crouch < 0.05f && len > 0.1f && WalkPhase(out float n))
                anim.CrossFade(HStLoco, blend / len, 0, n);
            else anim.CrossFadeInFixedTime(HStLoco, blend, 0);
        }

        // 걷기 클립(ghost7@Walk, 137프레임)의 프레임마다 (오른발 − 왼발) 앞뒤 거리와 높이 차 ÷ 다리 길이 × 100. Blender로 잰 값
        static readonly sbyte[] WalkSag = { -61, -52, -43, -35, -25, -15, -5, 7, 19, 32, 44, 54, 60, 62, 62, 60, 56, 49, 41, 33, 24, 15, 5, -5, -16, -28, -40, -51, -61, -66, -69, -70, -70, -67, -62, -55, -47, -39, -31, -22, -12, -2, 9, 21, 34, 46, 55, 61, 63, 62, 59, 54, 46, 38, 28, 17, 6, -5, -18, -31, -43, -55, -64, -69, -71, -71, -68, -62, -54, -46, -37, -27, -18, -7, 4, 17, 30, 42, 53, 60, 63, 64, 63, 62, 57, 50, 41, 33, 25, 17, 8, -1, -11, -22, -32, -41, -49, -55, -59, -62, -62, -60, -55, -49, -41, -33, -25, -16, -7, 3, 13, 24, 34, 44, 53, 61, 65, 64, 58, 50, 42, 33, 24, 15, 6, -4, -14, -25, -35, -44, -50, -55, -58, -61, -65, -68, -67 };
        static readonly sbyte[] WalkLift = { 16, 18, 20, 20, 19, 17, 13, 9, 5, 2, 0, 0, -1, -3, -6, -8, -11, -15, -17, -19, -19, -18, -16, -13, -9, -6, -3, -3, -3, -3, -1, 2, 5, 8, 11, 15, 18, 19, 20, 19, 16, 13, 9, 5, 2, 0, 0, -1, -3, -5, -8, -11, -15, -17, -19, -18, -16, -12, -9, -5, -2, -2, -2, 0, 3, 7, 10, 14, 17, 19, 20, 19, 17, 14, 10, 6, 3, 0, 1, 0, -2, -5, -8, -10, -12, -14, -16, -17, -17, -16, -14, -11, -8, -6, -4, -2, -1, 1, 2, 4, 6, 7, 8, 11, 13, 15, 15, 15, 13, 10, 7, 4, 2, 0, -2, -3, -5, -7, -9, -11, -12, -14, -14, -13, -12, -9, -7, -5, -4, -3, -2, -1, 0, 2, 4, 9, 13 };
        float legLen, sagNow, sagVel, liftNow; bool sagOk;
        void TrackFeet(float dt)
        {
            if (lFootB == null || rFootB == null || mover == null) return;
            if (legLen <= 0f)
            {
                Transform u = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), k = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                if (u == null || k == null) return;
                legLen = Mathf.Max(0.1f, (k.position - u.position).magnitude + (lFootB.position - k.position).magnitude);
            }
            Vector3 d = rFootB.position - lFootB.position;
            float s = Vector3.Dot(d, mover.forward) / legLen;
            sagVel = sagOk ? Mathf.Lerp(sagVel, (s - sagNow) / dt, 0.6f) : 0f;
            sagNow = s; liftNow = d.y / legLen; sagOk = true;
        }
        /// <summary>지금 보이는 두 발 모양·움직임에 가장 가까운 걷기 클립 자리(0~1)</summary>
        bool WalkPhase(out float n)
        {
            n = 0f;
            if (!sagOk || walkNatural <= 0f) return false;
            float best = float.MaxValue; int N = WalkSag.Length;
            float rate = Mathf.Clamp(player.PlanarVelocity.magnitude / walkNatural, 0.8f, 1.6f); // 지금 걷기 재생 빠르기쯤
            for (int i = 1; i < N - 1; i++)
            {
                float ds = sagNow - WalkSag[i] * 0.01f, dl = liftNow - WalkLift[i] * 0.01f;
                float dv = sagVel - (WalkSag[i + 1] - WalkSag[i - 1]) * 0.01f * 15f * rate; // 30fps 표: 두 칸 차이 ÷ (2/30초)
                float cost = ds * ds + 3f * dl * dl + 0.02f * dv * dv;
                if (cost < best) { best = cost; n = (i + 0.5f) / (N - 1); }
            }
            return true;
        }
        /// <summary>웅크려 이동 입력 중 방향을 바꾸느라 잠깐(0.35초 안) 멈춘 것 — 멈춤(무릎 꿇은 대기) 동작으로 가지 않는다</summary>
        float slowT; bool moving;

        float StopDist(float v)
        {
            float a = Mathf.Max(0.1f, player.brakeDecel), ar = Mathf.Max(0.1f, player.runBrakeDecel), vb = player.walkSpeed * 1.1f;
            return v <= vb ? v * v / (2f * a) : (v * v - vb * vb) / (2f * ar) + vb * vb / (2f * a);
        }
        static float TabAt(float[] tab, float t)
        {
            float x = Mathf.Clamp(t * Ghost7LocoTables.Fps, 0f, tab.Length - 1);
            int i = Mathf.Min((int)x, tab.Length - 2);
            return Mathf.Lerp(tab[i], tab[i + 1], x - i);
        }
        void TurnBegin(int mode, int state, float[] tab, float sign, float angle, float yawRef, float[] px = null, float[] pz = null)
        {
            // 시작 각도는 지난 프레임 몸 방향 기준: 이번 프레임 PlayerController가 이미 560°/s로 11° 돌려 두어 목표각이 줄고 몸이 한 번 꺾였다(Fable 검수 v17 F486→487)
            mover.rotation = Quaternion.Euler(0f, yawRef, 0f);
            turnTab = tab; turnSign = sign; turnYaw0 = yawRef; turnGoalYaw = yawRef + angle;
            turnPX = px; turnPZ = pz;
            turnLocPrev = px != null ? new Vector3(sign * TabAt(px, 0f), 0f, TabAt(pz, 0f)) : Vector3.zero;
            float end = Mathf.Abs(tab[tab.Length - 1]);
            // 클립 회전을 많이 늘리면 늘린 만큼 디딘 발이 몸과 같이 돌아 쓸린다(v12: 135°를 90° 클립 1.43배로 → 디딘 발 초속 0.3~0.8 m)
            // → turnScaleDev(기본 0 = 클립 그대로, v13: 0.85배여도 디딘 발 초속 0.15~0.2 m). 목표 각도에 거의 닿으면 걷기로 넘기고, 남은 각도는 걸음을 떼며 돈다
            turnScale = Mathf.Clamp(Mathf.Abs(angle) / Mathf.Max(1f, end), 1f - turnScaleDev, 1f + turnScaleDev);
            turnTarget = Mathf.Abs(angle);
            appliedT = 0f;
            LocoBegin(mode, state, tab, 0f);
            player.ExternalTurn = mode == 4 ? 1 : 2;
        }
        float TurnProgress(float t) => turnScale * Mathf.Abs(TabAt(turnTab, t)) / Mathf.Max(1f, turnTarget);

        /// <summary>회전 동작 들어가기(제자리 돌기 · 걸으며 꺾기). 들어가면 true</summary>
        bool TryTurn(float v)
        {
            Vector3 md = player.MoveDir; md.y = 0f;
            float yawRef = prevYawFrame == Time.frameCount - 1 ? prevYaw : mover.eulerAngles.y;
            float ang = md.sqrMagnitude > 0.01f ? Vector3.SignedAngle(Quaternion.Euler(0f, yawRef, 0f) * Vector3.forward, md, Vector3.up) : 0f;
            // 암살 접근(가상 입력, SilentMove) 중엔 돌지 않는다: 서서 돌기(이동 0)가 먼저 걸려 0.7초 안에 다가가지 못했다(Fable 검수)
            bool free = hasTurnT && player.HasMoveInput && md.sqrMagnitude > 0.01f && !player.FaceDirection.HasValue && !player.SilentMove;
            // 2026-12-28 A묶음 11번 (3_4 · 3_5 「달림인데 선 자세로 미끄러짐」): 달리기 키를 누른 채 반대로 꺾으면 서서 도는 클립(ExternalTurn, 목표 속도 0)에 들어가
            // 도는 동안 몸은 달리기 가속으로 미끄러졌다 → 달리기 키를 누르고 있으면 제자리 돌기를 하지 않는다(몸 회전으로 돈다)
            bool pivotOk = !player.RunHeld;
            if (hasTurn && free && pivotOk && v < pivotMaxSpeed && Mathf.Abs(ang) > pivotMinAngle)
            {
                // 제자리 돌기: 120°까지는 90° 클립(왼쪽은 오른쪽 클립 거울), 그 넘게는 180° 클립. 각도 차이는 회전 배율로 맞춘다
                if (Mathf.Abs(ang) <= 120f)
                { if (ang > 0f) TurnBegin(4, HStT90R, Ghost7LocoTables.Turn90RYaw, 1f, ang, yawRef, Ghost7LocoTables.Turn90RPX, Ghost7LocoTables.Turn90RPZ); else TurnBegin(4, HStT90L, Ghost7LocoTables.Turn90RYaw, -1f, ang, yawRef, Ghost7LocoTables.Turn90RPX, Ghost7LocoTables.Turn90RPZ); }
                else if (ang > 0f) TurnBegin(4, HStT180R, Ghost7LocoTables.Turn180RYaw, 1f, ang, yawRef, Ghost7LocoTables.Turn180RPX, Ghost7LocoTables.Turn180RPZ);
                else TurnBegin(4, HStT180L, Ghost7LocoTables.Turn180LYaw, 1f, ang, yawRef, Ghost7LocoTables.Turn180LPX, Ghost7LocoTables.Turn180LPZ);
                return true;
            }
            if (hasTurn && free && !player.IsRunning && v > 1.0f && Mathf.Abs(ang) >= walkTurnMin && Mathf.Abs(ang) <= walkTurnMax)
            {
                if (ang > 0f) TurnBegin(5, HStWTR, Ghost7LocoTables.WalkTurnRYaw, 1f, ang, yawRef);
                else TurnBegin(5, HStWTL, Ghost7LocoTables.WalkTurnLYaw, 1f, ang, yawRef);
                return true;
            }
            return false;
        }

        // 2026-12-28 A묶음 11번 진단: 「달림」(IsRunning · RunHeld)인데 이동 상태가 Locomotion이 아니거나 Speed 값이 1 미만인 채 0.2초 넘게 가면 Player.log에 한 줄(2초에 한 번)
        float runMismatchT, runDiagNext;
        public static int RunPoseMismatches; // 시험 기록용
        void RunPoseDiag(float v, float dt, float crouchW)
        {
            if (player == null || anim == null || guard != null) return;
            var st = anim.GetCurrentAnimatorStateInfo(0);
            bool runWanted = (player.IsRunning || (player.RunHeld && player.HasMoveInput)) && crouchW < 0.05f;
            bool bad = runWanted && (st.shortNameHash != HStLoco || anim.GetFloat(HSpeed) < 1f);
            runMismatchT = bad ? runMismatchT + dt : 0f;
            if (runMismatchT > 0.2f && Time.unscaledTime > runDiagNext)
            {
                runDiagNext = Time.unscaledTime + 2f; RunPoseMismatches++;
                Vector3 p = player.transform.position;
                Debug.Log($"[CharacterAnimDriver] 달림 자세 어긋남: 상태 {(st.shortNameHash == HStLoco ? "Locomotion" : st.shortNameHash.ToString())}, 이동 모드 {locoMode}, Speed 값 {anim.GetFloat(HSpeed):0.00}, 몸 속도 {v:0.00} m/s, IsRunning {player.IsRunning}, RunHeld {player.RunHeld}, 붙듦 {(Time.time < HoldCrouchUntil)}, 위치 ({p.x:0.0}, {p.z:0.0}) — {runMismatchT:0.00}초째");
            }
        }

        void UpdateLoco(float v, float dt)
        {
            if (!hasLoco || !locoClips) { if (player.ExternalTurn != 0 && locoMode == 0) player.ExternalTurn = 0; if (!locoClips && locoMode != 0) LocoEnd(0.15f); return; }
            var cur = anim.GetCurrentAnimatorStateInfo(0);
            bool trans = anim.IsInTransition(0);
            // 섞는 동안(앞 자세 → 돌기 클립)은 발 고정이 디딘 발을 붙들고, 다 섞인 뒤 클립 발에 맡긴다
            // (v15: 멈춤 클립의 벌린 자세에서 선 자세로 0.12초에 섞이며 두 발이 바닥에서 초속 1.6~4 m로 미끄러졌다)
            if (pose != null) pose.clipDrivesFeet = locoMode == 4 && !anim.IsInTransition(0);
            bool hardBlock = player.MotionLocked || Time.time < HoldCrouchUntil || (dragTools != null && dragTools.Dragging != null);
            bool block = hardBlock || crouch > 0.05f || player.IsCrouching;
            // 암살·파쿠르 등 다른 상태로 넘어갔으면 손을 뗀다
            if (locoMode != 0 && !trans && cur.shortNameHash != locoState) { locoMode = 0; player.ExternalTurn = 0; }
            if (v < 0.05f && !player.HasMoveInput) idleTime += dt; else if (v > 0.3f) idleTime = 0f;
            if (locoMode == 0)
            {
                if (block) return;
                bool toLoco = trans ? anim.GetNextAnimatorStateInfo(0).shortNameHash == HStLoco : cur.shortNameHash == HStLoco;
                if (toLoco && TryTurn(v)) return;
                if (trans || cur.shortNameHash != HStLoco) return;
                if (hasRunStop && !player.HasMoveInput && v >= player.walkSpeed * 1.25f)
                {
                    // 뛰다 멈춤 클립은 왼발·오른발 판이 하나뿐이라 들린 발이 다를 수 있다(v17 F447 발끝 20 m/s 한 프레임) → 0.2초에 걸쳐 섞는다
                    LocoBegin(1, HStRunStop, Ghost7LocoTables.RunStopRem, TimeAtRem(Ghost7LocoTables.RunStopRem, StopDist(v)), 0.2f);
                    return;
                }
                if (!player.HasMoveInput && !player.IsRunning && v > 0.8f && v < player.walkSpeed * 1.25f)
                {
                    float d = StopDist(v);
                    float tL = TimeAtRem(Ghost7LocoTables.StopLRem, d), tR = TimeAtRem(Ghost7LocoTables.StopRRem, d);
                    bool useL = true;
                    if (lFootB != null && rFootB != null)
                    {
                        // 지금 들려 있는 발이 같은 쪽인 클립을 고른다(언리얼의 왼발·오른발 멈춤 고르기)
                        bool leftHigh = lFootB.position.y > rFootB.position.y;
                        bool mL = Ghost7LocoTables.StopLLeftHigh[Idx(tL, Ghost7LocoTables.StopLRem.Length)] == leftHigh;
                        bool mR = Ghost7LocoTables.StopRLeftHigh[Idx(tR, Ghost7LocoTables.StopRRem.Length)] == leftHigh;
                        useL = mL || !mR;
                    }
                    if (useL) LocoBegin(1, HStStopL, Ghost7LocoTables.StopLRem, tL);
                    else LocoBegin(1, HStStopR, Ghost7LocoTables.StopRRem, tR);
                }
                else if (player.HasMoveInput && idleTime > startAfterIdle && v < 0.4f && !player.IsRunning)
                {
                    locoDist = 0f;
                    LocoBegin(2, HStStart, Ghost7LocoTables.StartDist, 0f);
                }
                return;
            }
            if (pose != null) pose.standStrideTarget = 1f;
            if (locoMode >= 4)
            {
                // 회전: 애니메이터가 방금 그린 재생 위치(appliedT)의 클립 몸 회전만큼 캐릭터를 돌린다
                if (hardBlock) { LocoRelease(); return; }
                if (block || player.FaceDirection.HasValue) { LocoEnd(0.15f); return; }
                mover.rotation = Quaternion.Euler(0f, turnYaw0 + turnYawSign * turnScale * turnSign * TabAt(turnTab, appliedT), 0f);
                if (locoMode == 4 && turnPX != null)
                {
                    // 몸 무게 옮기기(클립 몸 이동)도 그대로 — 버리면 그만큼 디딘 발이 쓸렸다(v14: 디딘 발 초속 0.12~0.3 m = 클립 몸 이동 속도)
                    // 프레임 사이 차이만 더한다(절대 위치로 맞추면 돌기 중 밀려남·자리 옮김이 있을 때 원래 자리로 끌려갔다)
                    var loc = new Vector3(turnSign * TabAt(turnPX, appliedT), 0f, TabAt(turnPZ, appliedT));
                    Vector3 d = Quaternion.Euler(0f, turnYaw0, 0f) * (loc - turnLocPrev); d.y = 0f;
                    turnLocPrev = loc;
                    if (turnCC == null) turnCC = player.GetComponent<CharacterController>();
                    if (turnCC != null && turnCC.enabled) turnCC.Move(d); else mover.position += d;
                }
                if (locoMode == 4)
                {
                    if (player.HasMoveInput && TurnProgress(appliedT) >= pivotExitFrac) { LocoEnd(0.2f); return; }
                    // 입력을 짧게 눌렀다 떼면 목표 각도에서 멈춘다(클립 끝까지 가면 61° 요청에 95°, 121° 요청에 184°까지 과회전)
                    if (!player.HasMoveInput && TurnProgress(appliedT) >= 1f) { LocoEnd(locoBlendOut); return; }
                    locoT += dt * pivotPlayRate;
                }
                else
                {
                    if (!player.HasMoveInput || player.IsRunning) { LocoEnd(0.15f); return; }
                    Vector3 md5 = player.MoveDir; md5.y = 0f;
                    if (md5.sqrMagnitude > 0.01f && Mathf.Abs(Mathf.DeltaAngle(turnGoalYaw, Mathf.Atan2(md5.x, md5.z) * Mathf.Rad2Deg)) > walkTurnCancelAngle) { LocoEnd(0.15f); return; }
                    if (TurnProgress(appliedT) >= walkTurnExitFrac) { LocoEnd(0.2f); return; }
                    locoT += dt * walkTurnPlayRate;
                }
                if (appliedT >= locoLen - 0.02f) { LocoEnd(locoMode == 4 ? locoBlendOut : 0.2f); return; }
                locoT = Mathf.Min(locoT, locoLen);
                appliedT = locoT;
                anim.SetFloat(locoParam, Mathf.Clamp01(locoT / locoLen));
                return;
            }
            if (locoMode == 1)
            {
                if (!block && player.HasMoveInput && TryTurn(v)) return;
                if (hardBlock) { LocoRelease(); return; }
                if (block || player.HasMoveInput) { LocoEnd(0.15f); return; }
                if (v > 0.02f) locoT = Mathf.Max(locoT, TimeAtRem(locoTab, StopDist(v)));
                else locoT += dt; // 선 뒤에는 클립의 마무리(무게 옮기기)를 제 속도로
                if (locoT >= locoLen - 0.02f) { LocoEnd(locoBlendOut); return; }
            }
            else
            {
                if (!block && TryTurn(v)) return;
                if (hardBlock) { LocoRelease(); return; }
                if (block || !player.HasMoveInput || player.IsRunning) { LocoEnd(0.15f); return; }
                locoDist += v * dt;
                locoT = Mathf.Max(locoT, TimeAtDist(locoTab, locoDist));
                if (locoT >= locoLen - 0.05f) { LocoEnd(locoBlendOut); return; }
            }
            anim.SetFloat(HLocoT, Mathf.Clamp01(locoT / locoLen));
        }

        public Animator Animator => anim;
        public float Speed => speed;

        /// <summary>걸음이 아닌 이동(전투에서 밀려남)은 속도에 넣지 않는다 — 밀려나며 앞으로 걷는 동작이 나왔다(2026-12-07)</summary>
        public void IgnoreMove(Vector3 d) => last += d;

        void Awake()
        {
            anim = GetComponent<Animator>();
            anim.applyRootMotion = false;
        }

        void Start()
        {
            if (mover == null) mover = transform.parent != null ? transform.parent : transform;
            if (player == null) player = GetComponentInParent<PlayerController>();
            if (guard == null) guard = GetComponentInParent<GuardAI>();
            pose = GetComponent<CharacterProceduralPose>();
            last = mover.position;
            if (anim.runtimeAnimatorController != null)
            {
                foreach (var p in anim.parameters)
                {
                    if (p.nameHash == HCrouch) hasCrouch = true;
                    else if (p.nameHash == HThrow) hasThrow = true;
                    else if (p.nameHash == HSearching) hasSearch = true;
                    else if (p.nameHash == HDown) hasDown = true;
                    else if (p.nameHash == HLocoT) hasLoco = true;
                    else if (p.nameHash == HTurnT) hasTurnT = true;
                }
                hasLoco &= anim.HasState(0, HStStopL) && anim.HasState(0, HStStopR) && anim.HasState(0, HStStart) && anim.HasState(0, HStLoco);
                hasRunStop = hasLoco && anim.HasState(0, HStRunStop) && Ghost7LocoTables.RunStopRem != null;
                hasTurn = hasLoco && player != null && anim.HasState(0, HStT90R) && anim.HasState(0, HStT90L) && anim.HasState(0, HStT180L) && anim.HasState(0, HStT180R)
                    && anim.HasState(0, HStWTL) && anim.HasState(0, HStWTR);
                if (anim.isHuman) { lFootB = anim.GetBoneTransform(HumanBodyBones.LeftFoot); rFootB = anim.GetBoneTransform(HumanBodyBones.RightFoot); }
            }
        }

        // 2026-11-30: Update → LateUpdate. Update에서 재면 NavMeshAgent(스크립트 Update 뒤에 이동)의 "지난 프레임 이동량"을
        // "이번 프레임 dt"로 나눠, dt가 0.012↔0.016로만 흔들려도 Speed가 ±4%, 한 프레임 끊기면(dt 0.13) 1.9→0.2로 떨어져
        // 걷기·대기가 섞이며 발이 미끄러졌다. LateUpdate는 에이전트·CharacterController 이동이 모두 끝난 뒤라 같은 프레임의
        // 이동량과 dt가 짝이 맞는다(애니메이터는 다음 프레임에 반영 — 일정한 1프레임 지연).
        void LateUpdate()
        {
            if (anim.runtimeAnimatorController == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 d = mover.position - last;
            last = mover.position;
            d.y = 0f;
            float inst = d.magnitude / dt;
            if (inst > 15f) inst = speed; // 순간이동(체크포인트 등)은 무시
            speed = Mathf.Lerp(speed, inst, 1f - Mathf.Exp(-10f * dt));
            if (speed < 0.05f) speed = 0f;

            bool down = guard != null && guard.ShowDown;
            if (down) speed = 0f;

            float top = runNatural;
            if (player != null && hasCrouch)
            {
                // 2026-12-03: 지수 방식은 첫 프레임에 가장 크게 움직여(18%) 웅크림을 풀 때 골반이 한 프레임 9cm 튀었다
                // → 처음엔 천천히 출발해 가속했다 멈추는 SmoothDamp(전체 시간은 비슷, 한 프레임 최대 약 3cm)
                // 끌기 27차: 암살이 시작되면 입력이 꺼져 웅크림이 풀리는데, 크로스페이드(웅크림 → 선 찌르기) 동안 나가는 쪽 웅크림까지 풀리면
                // 골반이 두 겹으로 솟았다(제압 시작 F32~F33 초속 5~10m) → 크로스페이드가 끝날 때까지는 붙잡는다(그 뒤엔 이동 상태 가중치가 0이라 안 보임)
                if (Time.time < HoldCrouchUntil) crouchGoal = -1f; // 풀리면 지금 값에서 새로 출발
                else
                {
                    // 2026-12-11 웅크려 걷기 시험: 경비 옆에 멈춰 웅크린 자세(무릎 꿇은 대기, 골반 0.42 m)에서 바로 달리면 꿇기에서 빠지는 것과
                    // 웅크림 풀기가 겹쳐 0.24초 만에 골반이 0.57 m 솟았다(최대 프레임당 11 cm = 초속 5.5 m). 꿇은 대기에서 일어날 때만 0.26초로 천천히.
                    // 걷다가 일어나기(골반 0.71 → 1.0 m)는 그대로 0.15초.
                    // 2026-12-13 사용자 지시 "웅크림 지우고 걷기 · 뛰기 · 앉기 · 앉아서 걷기": Crouch 값 0 = 서기(대기 · 걷기 · 뛰기),
                    // 1 = 앉기(멈추면 VARCO 무릎 꿇기, 움직이면 VARCO 앉아 걷기).
                    float cTarget = player.IsCrouching ? 1f : 0f;
                    if (cTarget > crouch - 0.05f) kneelRise = false;
                    else if (!kneelRise && crouch > 0.95f && anim.GetFloat(HSpeed) < 0.3f) kneelRise = true;
                    // (예전: SmoothDamp 0.15초, 꿇은 대기에서 일어날 때 0.26초 — 2026-12-21 시간 정한 SmoothStep으로 바꿈)
                    if (cTarget != crouchGoal)
                    {
                        float full = cTarget > crouch ? crouchDownSec : (kneelRise ? kneelRiseSec : crouchUpSec);
                        crouchFrom = crouch; crouchGoal = cTarget; crouchT = 0f;
                        crouchDur = Mathf.Max(0.05f, full * Mathf.Max(0.4f, Mathf.Abs(cTarget - crouch)));
                    }
                    crouchT += dt;
                    crouch = Mathf.Lerp(crouchFrom, crouchGoal, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(crouchT / crouchDur)));
                }
                anim.SetFloat(HCrouch, crouch);
                top = Mathf.Lerp(runNatural, crouchWalkNatural, Mathf.Clamp01(crouch));
            }
            float animSpeed = speed;
            float scale = speed > top ? Mathf.Min(speed / top, maxMoveScale) : 1f;
            // 플레이어(2026-12-03, GHOST-7 로봇 클립): 게임 속도가 클립 고유 속도보다 느릴 때(웅크림 1.2 vs 1.61, 달리기 5.0 vs 5.87)
            // 블렌드 트리가 대기·걷기 클립을 섞으면 보폭이 줄고 동작이 흐려진다 → 그 클립만 재생하고 재생 속도를 낮춰 보폭을 맞춘다.
            if (player != null)
            {
                TrackFeet(dt);
                // 2026-12-03 사람처럼 조작 시험(ShadowProtocolHumanProbe) 결과로 다시 짬:
                // - 속도는 위치 변화를 부드럽게 한 값 대신 플레이어가 아는 실제 이동 속도(지연 없음) — 출발·정지 때 대기/걷기 동작이 남던 문제
                // - 걸을 땐 걷기 클립만, 달릴 땐 달리기 클립만 재생하고 보폭은 재생 속도로 맞춘다 — 둘을 섞는 구간(1.4~5.9 m/s)에서
                //   다리 자세가 평균나 발이 바닥을 15cm 파고들고, 섞기를 켜고 끄는 순간 골반이 16~18cm 튀었다
                float v = player.PlanarVelocity.magnitude;
                // 2026-12-07: 대기로 넘어가는 것이 몸이 거의 선 뒤(웅크림 0.5 m/s 미만, 그 뒤 0.03초면 정지)에야 시작해
                // 멈춘 몸에 걷기 가중치 0.64~0.85가 1~2프레임 남았다 → 감속 중이면 stopLead초 뒤 속도로 고른다
                float vNow = v;
                if (v < lastV) v = Mathf.Max(0f, v - (lastV - v) / dt * stopLead);
                lastV = vNow;
                animSpeed = v;
                scale = 1f;
                // 2026-12-22 「경비 가까이서 고정을 풀고 일어설 때만 0.16초」: 경비 탓이 아니라 그 시험 단계만 남쪽 → 북쪽으로 뒤돌며 일어서기 때문이었다.
                // 속도가 0을 지나는 0.1초 동안 멈춤으로 보고 무릎 꿇은 대기를 섞어 골반이 0.71 → 0.62m로 꺼졌다가 0.12초 만에 0.83m로 솟았다
                // → 이동 키를 누르고 있으면 잠깐 느려져도 걷기 동작을 이어 간다(벽에 막혀 오래 서 있으면 예전대로 멈춤)
                slowT = vNow >= 0.6f ? 0f : player.MotionLocked ? 1f : slowT + dt; // 슬라이딩이 벽에 막혀 끝난 것은 뒤돌기가 아니다
                bool turning = crouch > 0.02f && player.HasMoveInput && slowT < 0.35f && (moving || vNow >= 0.6f);
                moving = turning || vNow >= 0.6f;
                if (crouch > 0.5f)
                {
                    // 보폭을 줄인 만큼(CharacterProceduralPose.CrouchStrideNow) 걸음을 빠르게 — 발이 미끄러지지 않게(2026-12-08)
                    float stride = pose != null ? pose.CrouchStrideNow : 1f;
                    if (pose != null) pose.standStrideTarget = 1f; // 앉아 걷기는 따로(CrouchStrideNow)
                    if (v > crouchWalkNatural * 0.35f || turning) { animSpeed = crouchWalkNatural; scale = Mathf.Clamp(v / (crouchWalkNatural * stride), 0.55f, maxMoveScale); }
                }
                else if (player.IsRunning && (moving || !player.MotionLocked)) // 슬라이딩이 벽에 막혀 멈춘 동안에는 제자리 달리기를 하지 않는다
                {
                    if (pose != null) pose.standStrideTarget = 1f; // 촬영 동작의 보폭 그대로
                    animSpeed = runNatural; scale = Mathf.Clamp(v / runNatural, 0.55f, maxMoveScale);
                }
                else if (walkNatural > 0f && (v > walkNatural * 0.35f || turning))
                { animSpeed = walkNatural; scale = Mathf.Clamp(v / (walkNatural * StandStride(v, walkNatural)), 0.55f, maxMoveScale); }
                else if (pose != null) pose.standStrideTarget = 1f;
                // 기절체 끌기(2026-12-08): 몸 쪽을 보고 뒷걸음 — 걷기 클립을 거꾸로 재생(MoveScale 음수)해 발이 몸 이동과 같은 쪽으로 딛게
                if (dragTools == null) dragTools = player.GetComponent<PlayerTools>();
                // 멈출 때도 방향을 유지한다: 속도가 줄어 걷기 분기에서 빠지면 scale이 +1로 돌아가 걷기 동작이 섞여 있는 동안
                // 재생 방향이 2프레임 만에 뒤집혀 다리가 튀었다(끌기 9차 멈춤 F276 허벅지 18°/프레임) → 끄는 동안 마지막으로 뒤로 걸었으면 음수 유지
                if (dragTools != null && dragTools.Dragging != null)
                {
                    if (v > 0.1f) dragBack = Vector3.Dot(player.PlanarVelocity, player.transform.forward) < 0f;
                    if (dragBack) scale = -scale;
                }
                else dragBack = false;
                // 클립이 바뀌는 순간만 부드럽게(0.08초). 단 멈춤(대기) 쪽으로 내려갈 때는 0.03초:
                // 몸은 제동 16 m/s²로 0.1초 만에 서는데 0.08초 감쇠면 선 뒤 2~3프레임 걷기 동작이 남았다(2026-12-04, 발은 발 고정 IK가 붙든다)
                float curSpeed = anim.GetFloat(HSpeed);
                bool toIdle = animSpeed < curSpeed - 0.05f && v < Mathf.Max(walkNatural, crouchWalkNatural) * 0.35f;
                // 웅크려 멈추면 대기 = 한쪽 무릎 꿇기(골반 19cm 내려감)라 빠르면 골반이 프레임당 8cm 떨어졌다 → 0.12초로 천천히 꿇는다
                // (0.12는 멈춘 뒤 웅크려 걷기 동작이 3~4프레임 남아 0.07로 절충)
                float dmp = toIdle ? (crouch > 0.5f ? 0.07f : 0.03f) : paramDamp;
                // 끄는 중(뒷걸음 0.94 m/s)에는 멈춤도 평소 감쇠로: 0.03초면 걷기→대기가 1~2프레임에 바뀌어 놓인 발이 클립을 따라 초속 5m로 움직였다(끌기 11차 멈춤)
                // 2026-12-08: 0.08초여도 멈추는 순간 클립 발이 방향을 뒤집으며 초속 3m로 움직여(끌기 F375 정강이 8.4cm/프레임², 클립 자체 5.6) → dragStopDamp초
                if (toIdle && dragTools != null && dragTools.Dragging != null) dmp = dragStopDamp;
                // 암살 크로스페이드 동안은 나가는 이동 상태를 그대로 둔다(끌기 27차: 끌려가는 몸 이동으로 Speed가 0→0.3 오르며 웅크려 걷기가 섞여 골반이 더 솟음)
                // 2026-12-28 A묶음 11번 (나): 암살 뒤 붙드는 동안에도 몸이 걷기보다 빠르게(1 m/s 넘게) 움직이면 값은 갱신한다(서기 값으로 굳은 채 미끄러지지 않게)
                if (Time.time >= HoldCrouchUntil || v > 1f)
                {
                    anim.SetFloat(HSpeed, animSpeed, dmp, dt);
                    anim.SetFloat(HMoveScale, scale, dmp, dt);
                }
                UpdateLoco(vNow, dt);
                prevYaw = mover.eulerAngles.y; prevYawFrame = Time.frameCount;
                RunPoseDiag(v, dt, crouch);
            }
            else
            {
                anim.SetFloat(HSpeed, animSpeed);
                anim.SetFloat(HMoveScale, scale);
            }

            if (guard != null)
            {
                if (hasSearch) anim.SetBool(HSearching, guard.IsLookingAround && !down);
                if (hasDown) anim.SetBool(HDown, down);
            }

            // 상체 레이어(1번): 플레이어 던지기 / 경비 무전
            if (anim.layerCount > 1)
            {
                throwTimer -= dt;
                talkTimer -= dt;
                // 2026-12-16 사용자 "적이 뛰어올 때 손도 고쳐놔": 경보 무전(Talk) 손짓이 빠르기와 상관없이 0.85로 덮여, 달려오는 내내
                // 한 팔을 앞으로 내밀고 손바닥을 펴 설명하는 손짓이었다(경비 달리기 사진). 걷는 빠르기를 넘으면 손짓을 뺀다(달리며 말은 하되 팔은 달리기대로)
                float talkW = 0.85f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, 2.4f, speed)));
                float target = (throwTimer > 0f || (talkTimer > 0f && !down)) ? (throwTimer > 0f ? 1f : talkW) : 0f;
                if (HoldUpperLayer && (anim.HasState(1, HBlockState) || anim.HasState(1, HBlockPath))) target = 1f;
                layerW = Mathf.MoveTowards(layerW, target, dt * 5f);
                anim.SetLayerWeight(1, layerW);
            }
        }

        public void PlayThrow()
        {
            if (anim.runtimeAnimatorController == null || !hasThrow) return;
            anim.SetTrigger(HThrow);
            throwTimer = throwDuration;
            layerW = Mathf.Max(layerW, 0.6f);
        }

        public void Talk(float seconds)
        {
            talkTimer = Mathf.Max(talkTimer, seconds);
        }
    }
}

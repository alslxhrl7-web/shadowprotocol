namespace ShadowProtocol
{
    /// <summary>
    /// 암살 클립(GHOST-7 VARCO "jump_stab_land", 30fps 152프레임, 2026-12-03 실측):
    /// 0~15 서 있음, 15~45 도움닫기, 48 도약, 55~60 공중 정점, 70 착지, 75 목표를 바닥으로 누르며 찌름(골반 최저·오른손 바닥 높이),
    /// 80~130 찌른 채 웅크려 유지, 135~150 일어섬.
    /// 등 뒤 암살 = 58프레임(짧은 도약)부터, 공중 암살 = 48프레임(도약)부터, 112프레임에서 이동 동작으로 넘어감.
    /// </summary>
    public static class ShadowProtocolAssassinTiming
    {
        public const float Fps = 30f;
        public const float ClipFrames = 152f;
        public const float GroundStartFrame = 58f;
        public const float AirStartFrame = 48f;
        public const float ImpactFrame = 75f;
        public const float ExitFrame = 112f;
        /// <summary>기본 재생 배율(원본은 붙잡고 있는 시간이 길어 1.3배)</summary>
        public const float Speed = 1.3f;
        public const float GroundStart = GroundStartFrame / ClipFrames;
        public const float AirStart = AirStartFrame / ClipFrames;
        public const float Exit = ExitFrame / ClipFrames;
        /// <summary>시작 프레임에서 찌르는 순간까지(초, 배율 s)</summary>
        public static float ToImpact(float startFrame, float s) => (ImpactFrame - startFrame) / Fps / s;
        /// <summary>시작 프레임에서 이동 동작으로 넘어가기까지(초, 배율 s)</summary>
        public static float ToExit(float startFrame, float s) => (ExitFrame - startFrame) / Fps / s;

        // 2026-12-04: 칼·주먹을 이보다 일찍 켜면 Blender 27·38프레임에 허벅지를 뚫는다(refine_ai_parts.md 소켓 표, Blender 39 = 클립 38)
        public const float PropsFrame = 38f;
        /// <summary>시작 프레임에서 칼·주먹을 켤 때까지(초, 배율 s). 이미 지났으면 0</summary>
        public static float ToProps(float startFrame, float s) => UnityEngine.Mathf.Max(0f, (PropsFrame - startFrame) / Fps / s);

        // 공중 암살 맞춤(2026-12-04). 경비 쓰러짐 heavyguard_v2·supervisor_v2@HitFall(30fps, 첫 키부터, Blender 5.2 실측, Spine2):
        // 0~18 비틀거림, 18~30 무너짐, 30 가슴이 바닥 0.3m, 40~ 누운 채 0.2m. 골반은 수평으로 안 움직이고
        // 몸은 경비 오른쪽 뒤로 눕는다(가슴 오른쪽 0.39/0.31·뒤 0.19/0.17 heavy/supervisor, 머리 오른쪽 0.63). 다리는 왼쪽 앞.
        /// <summary>쓰러짐 시작 → 가슴이 바닥에 닿기까지(초)</summary>
        public const float GuardFallToChestDown = 1.0f;
        /// <summary>누운 경비 가슴의 수평 위치(경비 기준 m, 두 경비 평균)</summary>
        public const float GuardChestRight = 0.35f, GuardChestBack = 0.18f;
        /// <summary>칼끝(칼 메시 최저 꼭짓점), 플레이어 transform 기준 앞·오른쪽(m). ghost7@JumpStab 9차-2, Unity 공중 암살 시험 F190 실측(2026-12-04): 앞 0.248, 오른쪽 −0.265, 높이 0.159.
        /// Blender의 "골반에서 앞 0.5·오른쪽 0.06"과 다른 것은 이 자세에서 골반이 Unity 루트(transform)에서 수평으로 어긋나 있기 때문(Humanoid 루트는 무게중심 기준).</summary>
        public const float KnifeForward = 0.25f, KnifeRight = -0.265f;
        /// <summary>공중 암살 때 경비가 볼 방향 = 플레이어 진행 방향을 왼쪽으로 70° 돌린 쪽(도).
        /// 누운 몸(Unity 실측 F190, 경비 기준 골반→가슴 오른쪽 0.39·뒤 0.18, 골반→머리 오른쪽 0.63·뒤 0.19)과 위 칼끝으로 계산하면
        /// 플레이어에게서 머리 0.53m(앞쪽), 골반 0.55m(왼쪽), 다리는 왼쪽 뒤로 더 멀리. 0°(등 보이기)는 머리 0.24m로 무릎 밑에 겹쳤다.</summary>
        public const float GuardYaw = -70f;
    }

    /// <summary>
    /// 등 뒤 암살 클립(GHOST-7 "StandStab", 2026-12-03 Blender 제작 ArtSource/.../anim_stand_stab/make_stand_stab.py, 30fps 46프레임):
    /// 0 준비 자세, 8 한 걸음 들어가며 왼손으로 경비 어깨·입을 잡고 오른손을 뒤로 당김, 13 등 가슴 높이로 찌름,
    /// 13~30 찌른 채 누름, 36 놓고 물러남, 46 준비 자세. 경비 중심은 로봇 앞 0.67m(원본 0.37 × 1.804).
    /// 2026-12-27 10차(사용자 "암살 할때 검하고 모션둘다 별로", make_stand_stab10.py, 69프레임): 꼿꼿이 선 채 팔만 뻗던 동작을 다시 잡음.
    /// 0 준비(무릎 굽힘) · 6 왼발 내딛기 · 11 디딤, 앞손이 입을 덮음 · 15 당기며 골반을 낮추고 허리를 오른쪽으로 감음 · 18 허리 · 어깨를 돌려 찌름
    /// · 18~30 찌른 채 멈춤 · 30~35 손목을 비틀어 뺌(WithdrawFrame) · 40~50 무너지는 몸을 따라 무릎을 깊이 굽혀 받쳐 눕힘 · 54 일어서며 나감.
    /// ExitFrame/ClipFrames = 54/69 = 36/46 — 애니메이터 컨트롤러의 exitTime(0.7826)을 다시 만들지 않아도 맞는다.
    /// 되돌리기: 이 세 값을 46 / 13 / 36으로, WithdrawFrame을 30으로, 클립은 암살동작_고치기전_2026-12-27/ghost7@StandStab.fbx(메타 lastFrame 46).
    /// </summary>
    public static class ShadowProtocolStandStabTiming
    {
        public const float Fps = 30f;
        public const float ClipFrames = 69f;
        public const float ImpactFrame = 18f;
        public const float ExitFrame = 54f;
        /// <summary>칼을 비틀어 빼는 프레임(상처에서 피가 한 번 더 흐르는 순간 · 칼날에 피가 묻는 순간)</summary>
        public const float WithdrawFrame = 34f;
        public const float Speed = 1f;
        /// <summary>찌르는 순간 경비 중심까지 거리(m)</summary>
        public const float GuardDistance = 0.67f;
        public const float Exit = ExitFrame / ClipFrames;
        public static float ToImpact => ImpactFrame / Fps / Speed;
        public static float ToExit => ExitFrame / Fps / Speed;
    }

    /// <summary>
    /// Mixamo 파쿠르 클립에서 실제로 쓰는 구간. 애니메이터 빌더(전환 offset·exitTime, 정규화)와 ParkourController(초)가 같이 쓴다.
    /// 2026-11-23 실측(ShadowProtocolMixamoBake, 골반 높이·전진 거리 곡선):
    /// - Vault Over Box 3.53s: 0~0.3 도움닫기, 0.77 골반 최고 1.45m(상자 위), 1.5 착지, 1.6 이후 멈춰 웅크림(2.7s 골반 0.50m)
    ///   → 0.30~1.65s 사용(전진 2.16m)
    /// - Running Slide 1.53s: 0.3s 골반 0.24m까지 내려가 미끄러짐, 1.5s 다시 달리기 높이(0.90m), 전진 6.2m(처음 약 5.2 m/s)
    ///   → 0.05~1.45s 사용
    /// </summary>
    public static class ShadowProtocolParkourTiming
    {
        public const float VaultClipLength = 3.533f;
        public const float VaultStartSec = 0.30f;
        public const float VaultEndSec = 1.65f;
        public const float VaultStart = VaultStartSec / VaultClipLength;
        public const float VaultEnd = VaultEndSec / VaultClipLength;
        /// <summary>뛰어넘기 재생 배율 하한·상한(도움닫기 속도/3 m/s를 이 범위로). 2026-12-08: 0.9~1.25 → 1.1~1.4(1.35초 구간이 0.96~1.23초).
        /// 구간(VaultStartSec/EndSec)은 그대로 둔다 — 바꾸면 애니메이터 전환(offset·exitTime)을 빌더로 다시 만들어야 하고,
        /// 1.65초 전에 끊으면 착지 자세(1.5초) 도중에 이동 동작으로 넘어간다.</summary>
        public const float VaultRateMin = 1.1f, VaultRateMax = 1.4f;

        public const float SlideClipLength = 1.533f;
        public const float SlideStartSec = 0.05f;
        public const float SlideEndSec = 1.45f;
        public const float SlideStart = SlideStartSec / SlideClipLength;
        public const float SlideEnd = SlideEndSec / SlideClipLength;

        /// <summary>클립의 상자 높이 추정(골반 최고 1.45m − 서 있을 때 0.84m ≈ 0.6m 들림 → 상자 약 1.0m). 이보다 높은 장애물은 몸을 더 들어 올린다.</summary>
        public const float VaultClipObstacleHeight = 1.0f;
    }
}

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
    }

    /// <summary>
    /// 등 뒤 암살 클립(GHOST-7 "StandStab", 2026-12-03 Blender 제작 ArtSource/.../anim_stand_stab/make_stand_stab.py, 30fps 46프레임):
    /// 0 준비 자세, 8 한 걸음 들어가며 왼손으로 경비 어깨·입을 잡고 오른손을 뒤로 당김, 13 등 가슴 높이로 찌름,
    /// 13~30 찌른 채 누름, 36 놓고 물러남, 46 준비 자세. 경비 중심은 로봇 앞 0.67m(원본 0.37 × 1.804).
    /// </summary>
    public static class ShadowProtocolStandStabTiming
    {
        public const float Fps = 30f;
        public const float ClipFrames = 46f;
        public const float ImpactFrame = 13f;
        public const float ExitFrame = 36f;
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

        public const float SlideClipLength = 1.533f;
        public const float SlideStartSec = 0.05f;
        public const float SlideEndSec = 1.45f;
        public const float SlideStart = SlideStartSec / SlideClipLength;
        public const float SlideEnd = SlideEndSec / SlideClipLength;

        /// <summary>클립의 상자 높이 추정(골반 최고 1.45m − 서 있을 때 0.84m ≈ 0.6m 들림 → 상자 약 1.0m). 이보다 높은 장애물은 몸을 더 들어 올린다.</summary>
        public const float VaultClipObstacleHeight = 1.0f;
    }
}

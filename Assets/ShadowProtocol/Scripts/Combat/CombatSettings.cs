using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 근접전 수치를 한곳에 모은다(2026-12-07, 발각 → 전투 전환).
    /// Resources/CombatSettings.asset이 있으면 그 값을, 없으면 아래 기본값을 쓴다(메뉴 Create/ShadowProtocol/Combat Settings로 만들 수 있음).
    /// 방향: 들켜서 싸우는 것이 잠입보다 안전한 선택이 되지 않게(경비 2명이면 확실히 위험, 점수 벌칙 큼).
    /// </summary>
    [CreateAssetMenu(menuName = "ShadowProtocol/Combat Settings", fileName = "CombatSettings")]
    public class CombatSettings : ScriptableObject
    {
        static CombatSettings current;
        public static CombatSettings Current
        {
            get
            {
                if (current == null) current = Resources.Load<CombatSettings>("CombatSettings");
                if (current == null) { current = CreateInstance<CombatSettings>(); current.hideFlags = HideFlags.DontSave; }
                return current;
            }
        }

        [Header("플레이어 체력")]
        public float playerHealth = 100f;
        [Tooltip("전투가 끝나고 마지막으로 맞은 뒤 이 시간(초)이 지나면 체력이 차오른다")]
        public float regenDelay = 9f; // 2026-12-26 Fable 8차 2번 「전투가 끝나고 8~10초 뒤, 초당 2~3, 최대 60」: 마지막으로 맞은 때 · 전투가 끝난 때 중 늦은 쪽에서 잰다(PlayerCombat) // 2026-12-25 Fable 평가 「5초 달리기로 전투 이탈 + 체력 금방 참」: 6초 · 초당 15 → 8초 · 초당 5(가득 차기까지 20초). 쫓는 경비가 있으면 안 찬다(PlayerCombat)
        public float regenPerSecond = 2.5f; [Tooltip("자동 회복은 이 체력까지만")] public float regenMax = 60f; // 2026-12-26 Fable 7차 4번 「전투 이탈 5초 뒤 초당 3」: 8초 · 초당 5 → 5초 · 초당 3

        [Header("플레이어 공격(칼 연속 3타)")]
        [Tooltip("1·2·3타 피해. 경비 체력 200이면 3연타(100)를 두 번 넣어야 쓰러진다")]
        public float[] comboDamage = { 25f, 25f, 50f };
        public float attackRange = 1.8f;
        [Tooltip("앞쪽 부채꼴 각도(도)")]
        public float attackArc = 110f;
        [Tooltip("타별: 누른 뒤 타격 판정까지(초). 3타는 무겁게")]
        public float[] comboHitTime = { 0.27f, 0.30f, 0.30f }; // 2026-12-25 Fable 2차 1번 「베기 동작 0.35~0.45초」: 3타 0.40 → 0.30, 2타 0.33 → 0.30
        [Tooltip("타별: 공격 클립(가져올 때 자른 구간 기준)에서 칼끝이 가장 빠른 프레임(30fps). 재생 배율 = 프레임/30 / comboHitTime")]
        public float[] comboImpactFrame = { 12f, 13f, 15f };
        [Tooltip("타별: 한 타 전체 시간(초) ≈ 클립 길이/재생 배율(20·16·33프레임). 1·2타 클립 끝은 다음 타의 시작 자세라 바로 이어진다")]
        public float[] comboDuration = { 0.42f, 0.37f, 0.45f }; // 2026-12-25 Fable 2차 1번: 3타 0.85 → 0.45초(그동안 누른 좌클릭이 버려졌다) // 1타 19/30÷1.48=0.43, 2타 15/30÷1.31=0.38 바로 앞에서 다음 타(끝 자세 = 다음 시작 자세)
        [Tooltip("막지 못하고 맞은 뒤 공격할 수 없는 시간(초): 피격 동작이 보이게")]
        public float hitStun = 0.3f; // 2026-12-15 쉬움 조정: 0.4 → 0.3
        [Tooltip("한 타가 끝난 뒤 다음 타를 이어 갈 수 있는 시간(초)")]
        public float comboWindow = 0.4f;
        [Tooltip("3타(마지막 타) 뒤 다시 공격할 수 없는 시간(초): 경비가 반격할 틈")]
        public float comboEndRecover = 0.15f; // 2026-12-25 Fable 2차 「베기 9번에 변화 없음」 실측: 0.8초 동안 누른 좌클릭이 버려져 9번 중 3~5번만 나갔다 → 0.15초, 그동안 누른 것은 미뤄 둔다(PlayerCombat attackBuffer)
        [Tooltip("공격할 수 없을 때(3타 끝 · 회복 중) 누른 좌클릭을 이 시간(초) 기억했다가 되는 순간 낸다")]
        public float attackBuffer = 0.4f;
        [Tooltip("타별: 타격 전까지 앞으로 내딛는 거리(m). 클립의 골반 전진과 같게(루트 동작을 안 쓰므로 다르면 발이 미끄러진다)")]
        public float[] comboLunge = { 0.63f, 0.22f, 0.77f };
        [Tooltip("칼이 닿는 순간 상대를 이 거리까지 밀어낸다(m). 다음 타를 내딛을 간격")]
        public float attackStopDistance = 1.15f;
        [Tooltip("칼이 닿기 전 내딛는 동안 이보다 붙으면 상대를 그만큼 민다(m). 0.8m면 내딛은 앞발이 상대 다리 사이로 들어갔다")]
        public float attackContactDistance = 1.0f;
        [Tooltip("밀려나는 속도(1/초): 남은 거리의 이 비율씩 줄어든다. 20이면 약 0.15초에 다 밀린다")]
        public float shoveRate = 20f;
        [Tooltip("공격·막기 때 이 거리 안의 경비 쪽으로 몸을 돌린다(전투 중인 경비 우선, m)")]
        public float lockOnRange = 4f;
        [Tooltip("공격이 닿는 높이 차(m)")]
        public float heightTolerance = 1.2f;

        [Header("회피(구르기)")]
        public float dodgeDistance = 3.2f;
        public float dodgeDuration = 0.55f;
        [Tooltip("구르기 시작부터 피해를 받지 않는 시간(초)")]
        public float dodgeInvulnerable = 0.3f; // 2026-12-28 Fable 10차 블라인드 「구르기 → 3번 베기 되풀이」: 0.5 → 0.3(예고 신호를 보고 굴러야 피한다) // 2026-12-15: 0.4 → 0.5(구르기 0.55초 거의 전부)
        public float dodgeCooldown = 0.3f; // 2026-12-28 Fable 10차: 0.15 → 0.3 // 2026-12-15: 0.25 → 0.15
        [Tooltip("구르기가 끝난 뒤 베기를 시작하지 못하는 시간(초). 그동안 누른 좌클릭은 미뤄 뒀다가 낸다")]
        public float dodgeAttackLock = 0.2f; // 2026-12-28 Fable 10차: 새 값(예전 0 — 구르자마자 베었다)
        [Tooltip("구르기 게이지: 한 번 구를 때 쓰는 몫(0~1) / 초당 회복 / 마지막 구르기 뒤 회복이 시작되기까지(초). 모자라면 무적 없이 구른다(강공격 예고 중에는 모자라도 무적 구르기)")]
        public float dodgeStaminaCost = 0.4f, dodgeStaminaRegen = 0.2f, dodgeStaminaRegenDelay = 0.6f; // 2026-12-28 Fable 10차: 새 값
        [Tooltip("구르는 동안 바닥에 붙이는 아래 속도(m/s)")]
        public float dodgeGroundStick = 2f;

        [Header("막기·반격")]
        [Tooltip("앞에서 오는 공격을 막으면 피해 배율")]
        public float blockDamageScale = 0.15f; // 2026-12-15: 0.25 → 0.15
        [Tooltip("막을 수 있는 앞쪽 각도(도, 한쪽)")]
        public float blockAngle = 100f; // 2026-12-15: 75 → 100(옆에서 오는 주먹도 막힌다)
        [Tooltip("막기를 누른 직후 이 시간(초) 안에 맞으면 반격: 피해 없음, 경비가 크게 비틀거린다")]
        public float parryWindow = 0.35f; // 2026-12-25 Fable 2차 3번 확정 수치: 곤봉 경비 쳐내기 판정 = 타격 직전 0.35초 안에 우클릭(누르는 순간)
        [Tooltip("곤봉 경비가 내려치기 이 시간(초) 전에 머리 위가 번쩍이고 소리가 난다(쳐내기 신호)")]
        public float parrySignalLead = 0.6f;
        [Tooltip("곤봉이 없는 경비: 신호(초 전) / 판정 창(초)")]
        public float parrySignalLeadOther = 0.4f, parryWindowOther = 0.25f;
        [Tooltip("판정 창보다 일찍 우클릭하면 이 시간(초) 동안 쳐내기가 안 된다(연타 방지)")]
        public float parryEarlyLock = 0.4f;
        [Tooltip("쳐내기 성공: 그 뒤 느린 화면 배율 / 길이(초, 실제 시간). 멈춤은 hitStopParry")]
        public float parrySlowScale = 0.35f, parrySlowSeconds = 0.3f; // 2026-12-27 Fable 9차 3번 「쳐내기 성공이 분명하게」: 0.5배 0.15초 → 0.35배 0.3초
        [Tooltip("막기를 누른 채 이만큼 맞으면 막기가 깨져 blockBreakSeconds초 무방비(막기 · 공격 불가)")]
        public int blockBreakHits = 3;
        public float blockBreakSeconds = 1.0f;
        [Tooltip("반격이 빗나간 막기 뒤 이 시간(초) 동안은 다시 눌러도 반격이 안 된다(우클릭 연타 방지)")]
        public float parryWhiffPenalty = 0.35f; // 2026-12-15: 0.5 → 0.35
        public float parryStagger = 2.0f; // 2026-12-25 Fable 2차 3번 확정 수치: 쳐내면(또는 베기 3대) 2.0초 비틀 + 「[E] 숨통 끊기」
        public float blockMoveScale = 0.45f;

        // ---------------- 2026-12-15 사용자 지시 "맨손 전투가 너무 어렵다"(경비 1명에게 5초 만에 쓰러짐, 자동 시험 체력 100 → 4) ----------------
        [Header("피격 뒤 무적")]
        [Tooltip("맞은(막은 것 포함) 뒤 이 시간(초) 동안은 다시 맞지 않는다: 연타로 몰아 맞아 죽지 않게. 0이면 끔")]
        public float hurtInvulnerable = 0.8f;
        [Tooltip("2026-12-26 Fable 4차 1번: 경비 한 방(봉 · 총) 피해 상한(체력에 대한 비율)")]
        public float maxHitFraction = 0.2f;
        [Tooltip("2026-12-26 Fable 4차 1번: 여러 경비(봉 · 총 섞여도)가 피해를 주는 차례 사이 최소 간격(초)")]
        public float anyHitGap = 1.0f; // 2026-12-26 Fable 8차 1번: 1.3 → 1.0 // 2026-12-26 Fable 5차 1번: 0.9 → 1.3(봉 · 총 섞인 2명에게 12.5초 만에 쓰러졌다)

        [Header("화면 흔들림")]
        public float shakeHit = 0.55f, shakeKill = 1f, shakeHurt = 0.5f, shakeParry = 0.6f;

        // ---------------- 2026-12-14 사용자 지시 "주먹을 쥐고 때리는 느낌 / 칼로 찌르는 느낌" ----------------
        [Header("타격감: 맞는 순간 시간 멈춤(초, 실제 시간)")]
        [Tooltip("주먹이 닿는 순간 화면을 멈추는 시간: 1·2타 / 3타(무거운 타) / 기절시킨 마지막 타")]
        public float hitStopLight = 0.07f, hitStopHeavy = 0.08f, hitStopKnockout = 0.08f; // 2026-12-25 Fable 2차 1번 「맞는 순간 0.06~0.08초 멈춤」: 0.08/0.1/0.1 → 0.07/0.08/0.08 // 2026-12-25 Fable 5번 「맞을 때 0.06~0.1초 멈춤」: 3타 0.12 → 0.1, 쓰러뜨리는 타 0.16 → 0.1(그 뒤 느린 화면은 그대로) // 2026-12-16 칼 베기: 0.06/0.09/0.14 → 살을 가르는 멈칫을 조금 길게
        [Tooltip("주인공이 맞았을 때 / 반격(막기 직후) 성공 때 멈추는 시간")]
        public float hitStopHurt = 0.07f, hitStopParry = 0.12f; // 2026-12-25 2차 확정 수치: 쳐내기 성공 멈춤 0.08 → 0.12 // 2026-12-25 Fable 5번 「맞을 때 0.06~0.1초 멈춤」: 주인공이 맞을 때 0.05 → 0.07
        [Tooltip("멈춘 동안의 시간 배율(0에 가까울수록 완전히 멈춤)")]
        public float hitStopScale = 0.03f;
        [Tooltip("기절시킨 마지막 타 뒤 느린 화면: 배율 / 길이(초, 실제 시간)")]
        public float knockoutSlowScale = 0.3f, knockoutSlowSeconds = 0.3f;

        [Header("타격감: 주먹 동작(주인공)")]
        [Tooltip("주먹은 칼보다 짧다: 내딛는 동안 상대와 유지하는 거리 / 맞은 뒤 밀어내는 거리(m). 칼일 때 값은 attackContactDistance·attackStopDistance")]
        public float punchContactDistance = 0.86f, punchStopDistance = 1.02f;
        [Tooltip("타별 겨냥 부위: 0 = 얼굴(턱), 1 = 몸통(명치)")]
        public int[] punchTarget = { 0, 1, 1 }; // 2026-12-15: 3타 머리→몸통(머리 3타는 손목이 겨냥점에서 0.39~0.58m 떨어져 매번 헛쳐 피해가 절반만 들어갔다)
        [Tooltip("타격 시각의 이 비율부터 주먹이 겨냥점으로 뻗기 시작한다(0~1). 그 전은 클립의 준비 동작")]
        public float punchReachStart = 0.45f;
        [Tooltip("맞힌 뒤 주먹을 거두는 시간(초)")]
        public float punchRetract = 0.16f;
        [Tooltip("타별: 허리·어깨가 주먹 쪽으로 도는 각(도) / 체중을 앞으로 싣는 골반 이동(m) / 상체 숙임(도)")]
        public float[] punchTwist = { 16f, 12f, 26f };
        public float[] punchWeightShift = { 0.07f, 0.05f, 0.12f };
        public float[] punchLean = { 5f, 9f, 10f };
        [Tooltip("손목 뼈가 멈추는 자리: 겨냥점(뼈 중심)에서 주인공 쪽으로 떨어진 거리(m), 얼굴 / 몸통. 몸 두께 + 주먹 길이(약 9cm) — 줄이면 주먹이 살 속으로 들어가고 늘리면 덜 닿는다")]
        public float punchSurfaceHead = 0.19f, punchSurfaceBody = 0.22f;

        // 2026-12-14 사진 검수: 1·3타 클립(칼 휘두르기)이 골반을 0.81m까지 낮추고 깊게 내딛어 주먹이 허리띠 높이에 닿았다 → 공격 중에는 세워서 친다
        [Header("타격감: 서서 치기(공격 클립의 낮은 파고들기를 세운다)")]
        [Tooltip("타별: 세우는 정도(0 = 클립 그대로, 1 = 다 세움). 2타를 0으로 두면 1타 뒤 골반이 푹 꺼졌다 올라온다")]
        public float[] punchUpright = { 1f, 1f, 1f };
        [Tooltip("공격 중 엉덩관절 최소 높이 = 낮은 쪽 발목 높이 + 다리 길이 × 이 값(0.90이면 선 자세보다 약 8cm 낮음)")]
        public float punchHipHeight01 = 0.90f;
        [Tooltip("세웠을 때 다리가 닿는 범위(다리 길이 × 이 값): 이보다 먼 발은 골반 쪽으로 당겨 모은다")]
        public float punchLegReach01 = 0.97f;
        [Tooltip("타별: 공격 중 상체(허리→목)가 수직에서 기울 수 있는 최대 각(도). 2타(명치)는 클립의 옆 기울임(14~25°)이 모양이라 넉넉히 둔다")]
        public float[] punchMaxTilt = { 10f, 30f, 10f };
        [Tooltip("세우기가 들어가는 / 빠지는 시간(초)")]
        public float punchStanceIn = 0.1f, punchStanceOut = 0.25f;
        [Tooltip("얼굴 겨냥점: 경비 머리 뼈에서 아래로 내린 거리(m) = 턱")]
        public float punchChinBelowHead = 0.05f;
        [Tooltip("팔이 겨냥점에 못 닿을 때 골반을 겨냥점 쪽으로 더 싣는 최대 거리(m)")]
        public float punchReachShiftMax = 0.2f;
        // 2026-12-14 사진 검수 2차: 팔이 처진 채 맞은 것으로 처리된 타(F1017) → 타격 시각에 팔을 다 뻗게 한 뒤 다음 프레임에 손목이 겨냥점에 왔는지 보고 맞힌다
        [Tooltip("손목이 겨냥점에서 이 거리(m) 안에 와야 맞은 것으로 친다. 0이면 확인하지 않는다(예전처럼 시각만으로 판정)")]
        public float punchHitTolerance = 0f; // 2026-12-25 Fable 2차 실측: 칼 베기에서 손목이 겨냥점 0.28~0.31m(칼날 길이 안)인데 헛친 것으로 처리됐다 → 끔(시각 · 거리 · 각도로 판정)

        [Header("타격감: 맞은 쪽 반응")]
        [Tooltip("경비가 맞아 머리·상체가 젖혀지는 각(도): 1·2타 / 3타 / 기절시킨 타")]
        public float guardKickLight = 9f, guardKickHeavy = 12f, guardKickKnockout = 15f; // 2026-12-21 「한 걸음 넘게 떨어져 있는데 뒤로 크게 젖혀진다」: 26/38/46 → 9/12/15(15° 안). 대신 한 발 물러선다(아래)
        [Tooltip("맞은 경비가 물러서는 거리(m): 1·2타 / 3타(무거운 타). 0이면 안 물러섬")]
        public float guardHitStep = 0.22f, guardHitStepHeavy = 0.45f;
        [Tooltip("물러서는 빠르기(1/초): 7이면 약 0.35초에 걸쳐 한 발 물러선다(밀려나는 shoveRate 20보다 느리게 — 미끄러지지 않고 딛는 것으로 보이게)")]
        public float guardHitStepRate = 7f;
        [Tooltip("맞은 경비 상체(허리→목)가 수직에서 기울 수 있는 최대 각(도): 피격 클립 + 젖혀짐을 합쳐 이 안으로 세운다")]
        public float guardHitLeanMax = 15f;
        [Tooltip("위 상한이 들고 빠지는 시간(초): 싸움에 들어갈 때 / 쓰러질 때")]
        public float guardHitLeanFade = 0.25f;
        [Tooltip("주인공이 맞아 움찔하는 각(도) / 막았을 때")]
        public float playerKick = 9f, playerKickBlocked = 5f; // 2026-12-22: 16/6 → 9/5(피격 클립이 이미 상체를 젖힌다 — 더하면 허리가 뒤로 꺾여 보였다)
        [Tooltip("맞은 주인공 상체(허리→목)가 뒤로 기울 수 있는 최대 각(도) / 목(목→머리)이 뒤로 기울 수 있는 최대 각. 피격 클립 + 젖혀짐을 합쳐 이 안으로 세운다")]
        public float playerHitLeanMax = 13f, playerHitNeckMax = 10f; // 목 값은 「맞기 전 고개보다 더 젖혀질 수 있는 각」(2026-12-22 3차)
        [Tooltip("전투 대기(칼을 들고 공격 · 막기를 하지 않을 때) 손 자리(목 뼈 기준 m, x 오른쪽 · y 위 · z 앞): 칼 든 오른손은 허리 앞, 왼손은 그보다 조금 높이 앞으로")]
        public Vector3 readyRightHand = new Vector3(0.17f, -0.40f, 0.30f), readyLeftHand = new Vector3(-0.15f, -0.29f, 0.34f);
        [Tooltip("전투 대기: 상체 숙임(도) / 칼날을 앞으로 겨누느라 손목이 돌 수 있는 최대 각(도)")]
        public float readyLean = 5f, readyBladeMax = 70f;
        [Tooltip("젖혀진 뒤 돌아오는 시간(초)")]
        public float kickRecover = 0.42f; // 2026-12-16: 0.32 → 0.42(빨리 돌아오면 가볍게 보인다)

        [Header("마무리 찌르기(칼 = 죽임, 전투 중 E)")]
        [Tooltip("경비 체력이 이 비율 이하이거나 비틀거리는 중이면 E로 찌를 수 있다")]
        public float finisherHealth01 = 0.15f; // 2026-12-26 Fable 8차 1번: 0.4 → 0.15(베기 5~6번 뒤 무너져야 E. 0.4면 3번째 베기 뒤 바로 E가 됐다)
        [Tooltip("숨통 끊기 · 찌르기 연출 중 받는 피해 비율(예전에는 무적)")]
        public float finisherDamageScale = 0.5f;
        [Tooltip("찌를 수 있는 거리(m)와 앞쪽 각도(도, 한쪽)")]
        public float finisherRange = 2.0f, finisherAngle = 75f; // 2026-12-25 2차 확정 수치: E 처형 거리 2.2 → 2.0m
        [Tooltip("2026-12-26 Fable 5차 2번: 쳐내거나 베어 무너진 경비에게는 이 거리(m)·각도(도)까지 E 숨통 끊기가 닿는다(밀려난 뒤 늦게 눌러도)")]
        public float finisherRangeBroken = 2.8f, finisherAngleBroken = 150f;
        [Tooltip("칼끝이 몸통 표면에서 안으로 들어가는 깊이(m)")]
        public float stabDepth = 0.07f;
        [Tooltip("찌르는 순간 칼끝을 몸에 맞추려고 주인공을 옮길 수 있는 최대 거리(m)")]
        public float stabAlignMax = 0.3f;
        [Tooltip("찌르는 순간: 멈추는 시간(초) / 그 뒤 느린 화면 배율·길이(초, 실제 시간)")]
        public float stabHitStop = 0.10f, /* 2026-12-25 Fable 3차 2번 「찌르는 순간 0.08~0.12초 멈춤」: 0.16 → 0.10 */ stabSlowScale = 0.22f, stabSlowSeconds = 0.55f;
        [Tooltip("찌르는 순간 화면 흔들림")]
        public float shakeStab = 0.6f; // 2026-12-25 Fable 3차 2번 「작은 화면 흔들림」: 1.1(약 2.7°) → 0.6(약 0.8°)
        [Tooltip("찔린 경비가 상처를 움켜쥐는 시간(초)")]
        public float woundClutchSeconds = 0.9f;

        // ---------------- 2026-12-22 등 뒤 암살 손맛(평가 3차: 「두 사람 사이가 뜨고, 앞손이 허공에 있고, 경비가 늦게 무너지고, 피가 안 보인다」) ----------------
        // 등 뒤 E 암살에만 쓴다(전투 마무리 찌르기 · 공중 암살은 그대로). 에셋에 저장하지 않는다(코드 값이 곧 쓰는 값).
        /// <summary>찌르는 순간 칼 쥔 손을 몸 쪽으로 당겨 두는 거리(m): 그만큼 주인공이 경비 등에 붙는다(칼끝 자리는 그대로)</summary>
        [System.NonSerialized] public float backStabArmPull = 0.38f; // 2차: 0.34는 중심 사이 0.67~0.71m로 앞손이 14~35cm 모자랐다
        /// <summary>등 뒤 암살에서 두 사람 중심 사이 최소 거리(m) — 이보다 붙으면 몸이 겹친다</summary>
        [System.NonSerialized] public float backStabMinDistance = 0.58f;
        /// <summary>앞손이 잡는 자리: 경비 왼 어깨 관절에서 목 쪽으로 간 비율 / 관절 위로(m) / 경비 앞쪽으로(m, 손목 기준 — 손가락이 어깨 앞을 덮는다)</summary>
        [System.NonSerialized] public float backStabGrabToNeck = 0.14f, backStabGrabUp = 0.105f, backStabGrabForward = -0.01f; // 2차 사진: 0.185는 손이 헬멧 귀 높이까지 올라갔다(경비 자세가 들어간 뒤의 뼈 기준) → 어깨 장갑 위
        /// <summary>앞손이 당길 때 경비 상체가 뒤로 젖혀지는 각(도) / 칼이 들어간 순간 더 젖혀지는 각(도)</summary>
        [System.NonSerialized] public float backStabPullArch = 7f, backStabWoundArch = 20f; // 2026-12-25 2차 7번: 26 · 34로 올려도 시험에서 가슴 젖힘이 최대 6~8°로 같아 원래 값으로 둔다
        /// <summary>찔린 반응(실제 시간): 굳어 등이 휜 채 버티는 시간(초) / 그 뒤 앞으로 꺾이는 각(도, 무너짐의 접힘에 더해진다) / 굳는 순간 골반이 앞으로 밀리는 거리(m)</summary>
        [System.NonSerialized] public float backStabArchHold = 0.40f, /* 2026-12-25 Fable 2차 7번 「입 막힘 → 뒤로 젖힘 → 무릎부터 무너짐」: 0.22 → 0.40(젖힘이 보이게) */ backStabFoldAfter = 20f, backStabArchHips = 0.11f; // 4차 사진(163934): 반장이 고개만 젖혀 하늘을 봤다 → 골반 · 가슴이 더 밀리고 더 빨리 · 크게 앞으로 꺾인다(0.28/9/0.05)
        /// <summary>찔린 경비 손가락: 갈퀴처럼 굽은 손을 편 손 쪽으로 섞는 비율(0 = 그대로, 1 = 완전히 편 손)</summary>
        [System.NonSerialized] public float backStabRelaxFingers = 0.6f;
        /// <summary>칼이 들어간 순간 움찔: 실제 시간 이 초 안에 무릎이 꺾이기 시작(무너짐 진행의 이 비율까지)</summary>
        [System.NonSerialized] public float backStabFlinchTime = 0.12f, backStabFlinchKnee = 0.2f;
        /// <summary>정지 · 느린 화면으로 잃은 시간 가운데 경비 무너짐에 돌려주는 비율 / 최대(초)</summary>
        [System.NonSerialized] public float backStabCatchUp = 0.42f, backStabCatchUpMax = 0.26f;
        /// <summary>피: 찌르는 순간 실제 시간으로 이어 뿜는 횟수 / 간격(초) / 옷 얼룩 지름(m)</summary>
        [System.NonSerialized] public int backStabSpurts = 4; // 4차 사진: 6번은 방울이 주인공 도포 앞에 많이 떴다
        /// <summary>헬멧 없는 경비(반장): 앞손이 입 · 턱을 덮는다 — 손목 자리 = 머리 뼈에서 앞으로 / 위로 / 경비 왼쪽으로(m). 손가락이 입을 가로질러 오른쪽으로 감긴다</summary>
        [System.NonSerialized] public float backStabFaceForward = 0.115f, backStabFaceUp = 0.03f, backStabFaceSide = 0.085f; // 2026-12-22 모델 치수(반장: 얼굴 앞면이 머리 뼈 앞 15~16cm, 반폭 8~9cm, 입 = 뼈 위 3~5cm)로 다시 잡음
        /// <summary>바닥에 남는 핏자국(메시 웅덩이 — 투사 자국은 사진 · 화면에 잘 안 보였다): 상처 아래 지름(m) / 튄 쪽 작은 것 지름(m). 0이면 안 만든다</summary>
        [System.NonSerialized] public float backStabFloorMark = 0.3f, backStabFloorMarkSmall = 0.17f;
        /// <summary>등 뒤 암살 화면: 두 사람이 붙어 있으니 앞쪽 옆 화면을 이만큼(m) 당겨 잡는다(붙기 전 거리에서는 옆 상자에 걸려 등 뒤 자리로 밀렸다)</summary>
        [System.NonSerialized] public float backStabCamCloser = 0.3f;
        [System.NonSerialized] public float backStabSpurtGap = 0.035f, backStabStain = 0.34f;
        // ---- 2026-12-22 5차(실행 163934 사진: 칼 든 오른팔이 어깨 높이에서 몸 뒤로 수평으로 뻗음) ----
        /// <summary>찌르는 순간 칼끝 자리(주인공 발밑 기준): 앞으로(m) / 오른쪽으로(m). 손목은 이 칼끝에서 거꾸로 구해 팔꿈치를 몸 옆 아래로 접는다
        /// (예전: 클립 손목에서 backStabArmPull만큼 뒤로 당긴 자리 → 어깨 바로 앞이라 팔꿈치가 뒤 · 수평으로 튀었다. 시험 로그 칼끝 거리 0.29~0.33m)</summary>
        [System.NonSerialized] public float backStabTipReach = 0.33f, backStabTipSide = 0.10f;
        /// <summary>칼 쥔 팔꿈치 방향(어깨 기준, 정규화 전): 아래 / 뒤 / 바깥</summary>
        [System.NonSerialized] public float backStabElbowDown = 0.92f, backStabElbowBack = 0.18f, backStabElbowOut = 0.05f; // 7차: 0.75/0.55/0.3은 팔꿈치가 뒤 · 바깥으로 꺾여 「허리에 손 얹은」 자세였다(실행 173313, 위팔이 아래에서 뒤로 55~58°) // 6차: 0.85/0.4/0.38은 위팔이 수평 아래 24°(팔꿈치가 어깨보다 11cm 낮을 뿐)로 옆 · 뒤로 들렸다
        /// <summary>등 뒤 암살 칼날을 위로 세우는 각(도): 칼끝 자리는 그대로, 손목이 그만큼 낮아져 어깨↔손목이 길어지고 팔이 덜 접힌다(옆구리를 아래에서 올려 찌름)
        /// (실행 171648: 칼날 수평이면 손목이 발밑 기준 앞 0.00m · 어깨 바로 아래 가까이라 팔이 크게 접혀 들렸다)</summary>
        [System.NonSerialized] public float backStabBladeUp = 15f; // 7차: 28 → 15(손목을 골반 앞에 두니 덜 세워도 팔이 펴진다)
        /// <summary>7차(실행 173313 「손목이 주인공 자기 허리 옆, 칼이 경비 몸에 들어가는 것이 안 보인다」): 칼 쥔 손목 자리(발밑 기준) 앞(m) / 오른쪽(m).
        /// 두 몸 사이 틈(경비 등까지 0.27m)에는 손이 들어갈 자리가 없다 → 손목은 주인공 골반 앞 · 경비 오른 옆구리 바깥에 두고, 칼날을 경비 몸통 중심 쪽으로 꺾어 옆구리(콩팥 자리)로 찌른다.
        /// 칼끝 자리는 손목 + 칼(손목→칼끝 약 0.31m)로 정해진다(예전 backStabTipReach · TipSide는 쓰지 않는다)</summary>
        [System.NonSerialized] public float backStabWristFwd = 0.2f, backStabWristSide = 0.3f;
        /// <summary>등 뒤 암살 8차: 칼 든 오른 위팔이 아래에서 앞 · 바깥으로 기운 각(도)</summary>
        [System.NonSerialized] public float backStabUpperArmFwd = 4f, backStabUpperArmOut = 8f;
        /// <summary>
        /// 등 뒤 암살 10차(2026-12-27 「팔만 뻗어 힘을 실어 찌르는 느낌이 없다」): 칼 쥔 손목이 정한 자리로 천천히 미끄러지기만 했다
        /// → 찌르기 전에 위팔을 뒤로 backStabCockArmBack°, 손목을 뒤로 backStabCockBack(m) 당겨 감았다가(찌르는 순간까지 시간의 backStabCockAt01 사이)
        /// 마지막 몫에 내지른다(찌르는 순간 0 — 칼끝 자리 · 찌르기 맞춤은 예전 그대로). 0이면 예전 그대로
        /// </summary>
        [System.NonSerialized] public float backStabCockBack = 0.16f, backStabCockArmBack = 28f;
        [System.NonSerialized] public Vector4 backStabCockAt01 = new Vector4(0.40f, 0.72f, 0.80f, 0.98f); // 감기 시작 · 다 감음 · 내지르기 시작 · 다 내지름(찌르는 순간까지 시간 비율)
        /// <summary>시험 기록용(8차): 경비 입 자리 = 머리 뼈에서 경비 수평 앞 · 아래(m). 동작에는 쓰지 않는다</summary>
        [System.NonSerialized] public float backStabMouthFwd = 0.12f, backStabMouthDown = 0.03f; // 옛 측정 기준. 반장 모델 실측으로는 입이 아니라 턱 밑 목이다(10차)
        /// <summary>10차: 반장의 진짜 입 자리 — 머리 뼈에서 얼굴 앞 · 얼굴 위(m, 머리 회전을 따라감). supervisor_v2_final.fbx 실측: 얼굴 앞면이 뼈 앞 14.4~15.1cm(뼈 위 3~4cm), 턱 끝은 뼈 높이</summary>
        [System.NonSerialized] public float backStabLipFwd = 0.148f, backStabLipUp = 0.037f;
        /// <summary>10차: 손바닥 가운데(뼈 기준)를 입 앞으로 띄우는 거리 · 경비 왼쪽으로 비키는 거리(m). 장갑 두께 절반만큼 띄워 파고들지 않게</summary>
        [System.NonSerialized] public float backStabPalmOff = 0.02f, backStabPalmLeft = 0.015f;
        /// <summary>10차: 입을 덮은 손이 경비를 따라가도록 상체를 트는 · 숙이는 최대 각(도). 모자란 만큼만 쓴다</summary>
        [System.NonSerialized] public float backStabReachYaw = 30f, backStabReachLean = 16f; // 11차: 숙임 44 → 16(머리가 경비 어깨뼈 높이까지 내려갔다). 모자란 몫은 아래 골반 이동
        /// <summary>반장 입 막기: 손이 닿게 골반을 경비 쪽(앞) · 손 높이 쪽(위아래)으로 옮기는 최대(m)</summary>
        [System.NonSerialized] public float backStabReachHipFwd = 0.10f, backStabReachHipUp = 0.08f;
        /// <summary>반장 입 막기: 손바닥 가운데를 입보다 아래(얼굴 기준, m)로 — 눈은 보이고 턱이 감싸이게. 엄지를 손가락 쪽으로 눕히는 각(도)</summary>
        [System.NonSerialized] public float backStabPalmDown = 0.025f, backStabThumbFold = 40f;
        /// <summary>등 뒤 암살 칼날이 주인공 앞 방향에서 경비 몸통 중심 쪽으로 꺾일 수 있는 최대 각(도). 전투 마무리는 stabBladeInwardMax(8°) 그대로</summary>
        [System.NonSerialized] public float backStabBladeInward = 42f;
        /// <summary>등 뒤 암살에서 설 자리: 경비 중심까지(m). 칼이 옆구리로 들어가므로 칼끝 거리로 설 자리를 정하지 않는다(정하면 0.74m로 벌어진다)</summary>
        [System.NonSerialized] public float backStabStandDistance = 0.68f; // 2026-12-26 Fable 5차 6번 「주인공 얼굴이 경비 등판 조끼에 파묻힘」: 0.63 → 0.68
        /// <summary>2026-12-26 Fable 5차 6번: 앞손으로 입을 막는 동안 주인공 고개를 오른쪽(칼 든 쪽, 앞손 반대)으로 기울이는 각 · 뒤로 젖히는 각(도) — 얼굴이 경비 등에 묻히지 않고 어깨 옆으로 비킨다</summary>
        [System.NonSerialized] public float backStabHeroHeadRoll = 18f, backStabHeroHeadBack = 8f;
        /// <summary>찔린 경비 반대쪽 손: 나를 막은 팔뚝(손목에서 팔꿈치 쪽으로 이 비율)을 잡는다. 높이는 경비 가슴 ~ 턱(머리 뼈 − 0.12m) 사이, 경비 가슴 중심보다 앞(+m)</summary>
        [System.NonSerialized] public float backStabGuardGrabAlongArm = 0.35f, backStabGuardGrabFront = 0.06f;
        /// <summary>피가 튀어나오는 자리: 상처(등)에서 경비 옆구리 겉(가슴 중심에서 옆 반지름 × 이 값)으로 옮긴다 — 두 몸 사이 틈에서 나오면 카메라에서 주인공 도포 앞에 그려졌다</summary>
        [System.NonSerialized] public float backStabBloodFlank = 0.95f;
        /// <summary>등 뒤 암살 10차: 피가 튀는 방향(경비 앞쪽 · 옆구리 바깥 · 위). 팔꿈치 고침으로 칼 든 손이 앞 8cm · 바깥 7cm로 옮겨져 예전 방향(앞 0.25 · 바깥 0.75)이 손 앞을 지났다</summary>
        [System.NonSerialized] public Vector3 backStabBloodDir = new Vector3(0.7f, 0.5f, 0.3f);
        /// <summary>카메라에서 주인공 몸에 겹쳐 앞쪽 옆구리에서 나올 때의 방향(앞 · 바깥 · 위): 위로 뿜으면 입 막는 왼 아래팔에, 앞으로만 뿜어도 그 팔에 가까워진다 → 옆 · 앞으로 낮게</summary>
        [System.NonSerialized] public Vector3 backStabBloodFrontDir = new Vector3(0.7f, 0.7f, 0.05f);
        /// <summary>찔린 경비 손가락: 마디마다 굽힘을 이 비율만 남긴다(0 = 곧게 편 손, 1 = 대기 동작 그대로). 기준 자세 섞기(backStabRelaxFingers)는 반장 모델에 안 먹었다</summary>
        [System.NonSerialized] public float backStabFingerKeepBend = 0.3f;
        /// <summary>입을 막혀 당겨질 때 고개 젖힘 배율(예전 1.7 — 반장이 하늘을 봤다) / 찔린 순간 고개가 젖혀지는 몫(상체 휨에 대한 비율, 예전 0.5)</summary>
        [System.NonSerialized] public float backStabFaceHeadTilt = 0.6f, backStabHeadArch = 0.2f;
        /// <summary>피 방울이 주인공 몸(발밑 기준 원기둥: 반지름 m)에 닿으면 사라진다 — 도포 앞에 떠 보이지 않게</summary>
        [System.NonSerialized] public float backStabBloodAvoidRadius = 0.3f;

        // 2026-12-14 사진 검수: 칼날이 경비 몸속에 통째로 묻혀 안 보였고, 마무리 찌르기 시작이 낮았고, 화면이 경비 등 뒤였다
        [Header("찌르기: 칼끝 자리·자세(등 뒤 E 암살·전투 마무리 공통, 서서 찌르기)")]
        [Tooltip("칼끝 높이: 경비 발밑에서(m). 옆구리 = 갈비 아래~콩팥 높이")]
        public float stabHeight = 1.08f;
        [Tooltip("칼끝 높이를 맞추려고 손을 위아래로 옮길 수 있는 최대 거리(m). 0이면 클립 그대로")]
        public float stabHeightMaxShift = 0.18f;
        [Tooltip("칼날을 찌르는 방향(경비 몸통 쪽 수평)으로 돌리는 최대 각(도). 0이면 클립 손목 그대로")]
        public float stabBladeAlignMax = 30f;
        // 2026-12-14 사진 검수 2차: 찌르는 순간 칼날 각 44°(전투 마무리)·48°(등 뒤 암살). 칼 소품 축은 맞았다(모델 실측: 곧은 칼 31cm, 잰 축과 6° 차이).
        // 손목만 30° 돌려서는 모자랐고(그 뒤 손목 가동 범위 보정이 일부 되돌림), 목표가 「손목 → 몸통 중심」이라 손이 옆에 있으면 목표 자체가 앞 방향에서 벗어났다
        // → 손목이 못 채운 나머지는 칼 소품을 손아귀(손잡이 쥔 자리)를 축으로 돌려 채우고, 목표 방향은 주인공 앞 방향에서 stabBladeInwardMax 안으로 둔다.
        [Tooltip("손목으로 못 채운 나머지를 칼 소품을 손아귀에서 돌려 채우는 최대 각(도). 0이면 소품은 손에 붙은 그대로")]
        public float stabBladeGripMax = 60f;
        [Tooltip("칼날 목표 방향이 주인공 앞 방향에서 경비 몸통 중심 쪽으로 꺾일 수 있는 최대 각(도)")]
        public float stabBladeInwardMax = 8f;
        [Tooltip("칼날 방향 맞추기를 시작하는 시점(찌르는 순간까지 시간의 비율, 0~0.4). 0.45 지점에 다 들어간다 — 준비 동작에서 칼끝이 바닥을 보며 처지지 않게")]
        public float stabBladeLead01 = 0.12f;
        [Tooltip("경비 몸통 겉면 반지름(m): 앞뒤에서 볼 때 / 옆에서 볼 때. 장갑 포함. 작게 잡으면 칼날이 통째로 묻혀 안 보인다")]
        public float stabTorsoRadiusFront = 0.17f, stabTorsoRadiusSide = 0.23f;
        [Tooltip("등 쪽 겉면 반지름(m): 가슴 뼈에서 등판 장갑 겉까지. 2026-12-21 사진: 0.17로는 칼 쥔 주먹이 등판에 닿고 날이 통째로 묻혔다")]
        public float stabTorsoRadiusBack = 0.36f; // 0.31은 날이 덜 드러났고 0.40은 칼끝이 겉면에 겨우 닿았다(옆 사진으로 맞춤)
        [Tooltip("찌르는 순간 주인공 상체(허리→목)가 기울 수 있는 최대 각(도). 클립은 약 17°")]
        public float stabMaxTilt = 12f;
        [Tooltip("전투 중 찌르기로 넘어갈 때 서 있는 자세 보정을 빼는 시간(초)")]
        public float stabStanceOut = 0.45f;
        [Tooltip("칼날 경사면(날 쪽)에만 넣는 옅은 빛과 색. 2026-12-27부터 노출에 상관없는 화면 밝기(0~1, 0이면 끔)다: 9니트는 밤 장면 노출에서 흰색 한계의 몇 배라 날이 흰 막대로 날아갔다")]
        public float knifeGlow = 0.12f; // 2026-12-21: 6 → 9(니트) → 2026-12-27: 0.12(노출 무시, 발광 마스크로 날 쪽만)
        public Color knifeGlowColor = new Color(0.75f, 0.85f, 1f);
        // 2026-12-21 「칼이 안 보인다」: 칼날이 17.9cm · 금속 1.0(어두운 창고에서는 비칠 것이 없어 검게 보임)이었다
        [Tooltip("드러난 칼날 길이(m, 손잡이 뺀 날). 모델 날이 이보다 짧으면 손아귀를 축으로 칼 소품을 키운다(18cm 이상). 0이면 모델 그대로")]
        public float knifeBladeLength = 0.21f;
        [Tooltip("칼 모델 전체 길이에서 날이 차지하는 비율(모델 실측: 날 17.9cm / 전체 31.4cm)")]
        public float knifeBladeShare = 0.66f; // 2026-12-27 새 단검 실측: 날 24.8cm / 전체 37.7cm
        [Tooltip("칼날 재질: 바탕색(밝은 강철) / 금속 정도(1이면 주변이 어두울 때 검게 보인다) / 매끄러움")]
        public Color knifeSteelColor = Color.white; // 2026-12-27: 색은 질감(ghost7_knife_BaseColor)이 정한다. 여기는 곱하는 색
        public float knifeSteelMetallic = 1f, knifeSteelSmoothness = 0.7f; // 마스크 질감이 있으면 질감 값이 쓰인다(날 0.45~0.80)
        [Tooltip("손잡이를 감아쥔 손가락 안으로 당겨 넣는 최대 거리(m). 모델은 손잡이가 손바닥을 비스듬히 지나 손가락 마디에서 3~6cm 떨어져 있었다. 0이면 모델 그대로")]
        public float knifeGripFitMax = 0.05f;
        [Tooltip("당긴 뒤 손잡이 축과 손가락 마디(검지 · 중지 · 약지 가운데 마디의 가운데) 사이에 남길 거리(m) = 손잡이 반지름쯤")]
        public float knifeGripFitGap = 0.012f;
        [Tooltip("등 뒤 암살(잠입 중): 칼집에서 칼을 뽑는 동작 시간(초, 게임 시간). 손이 허리 뒤 칼집으로 갔다가 칼을 쥐고 나온다. 0이면 칼이 바로 손에 나타난다")]
        public float stabDrawTime = 0.3f;
        [Tooltip("뽑는 동작 가운데 칼이 손에 나타나는 시점(0~1)")]
        public float stabDrawShowAt = 0.45f;

        [Header("찌르기: 가까운 화면(칼·상처가 보이는 쪽)")]
        [Tooltip("주인공 오른쪽 어깨 너머 자리: 상처에서 뒤로 / 오른쪽으로 / 위로(m)")]
        // 2026-12-14 사용자 지시 "디테일 살린 거 보이게": 뒤 1.15 · 옆 0.95 · 위 0.35는 주인공(상처에서 약 0.47m 뒤에 선다)보다 0.7m 뒤라 탈이 안 보이고 뒤통수만 보였다
        // → 주인공 옆으로 당겨(뒤 0.75 · 옆 1.15) 탈 옆얼굴과 칼 쥔 손이 같이 보이게. 더 앞으로(뒤 0.35) 가면 경비 팔이 상처를 가렸던 자리다(같은 날 사진 검수)
        public float stabCamBack = 0.75f, stabCamSide = 1.15f, stabCamUp = 0.42f;
        [Tooltip("두 사람 옆에서 잡는 자리: 상처에서 옆으로 떨어진 거리(m)")]
        public float stabCamSideDistance = 1.6f;
        [Tooltip("찌르기 화면이 보는 곳: 0 = 상처, 1 = 주인공 얼굴(탈). 사이 값이면 그만큼 탈 쪽으로 옮겨 칼 쥔 손과 탈이 한 화면에 든다")]
        [Range(0f, 1f)] public float stabCamLookToFace = 0.25f;

        // 2026-12-15 사용자 지시 "찌르기 · 등 뒤 암살 순간에 주인공 얼굴(하회탈)이 안 보인다": 어깨 너머 자리(위 stabCamBack · Side)는 뒤통수만 보였다
        // → 주인공 얼굴 앞쪽 비스듬한 자리(경비 옆)에서 탈 3/4 · 칼 쥔 손 · 경비 옆구리를 한 화면에. 위 어깨 너머 · 옆 자리는 앞쪽 자리가 다 막혔을 때만 쓴다
        [Header("찌르기: 탈이 보이는 앞쪽 화면")]
        [Tooltip("끄면 예전 어깨 너머 화면")]
        public bool stabFaceCam = true;
        [Tooltip("카메라가 서는 방향: 주인공 정면(주인공 → 경비 방향)에서 옆으로 돈 각(도). 30~60. 작으면 탈이 정면에 가깝지만 경비 몸이 가린다")]
        public float stabFaceCamAngle = 45f; // 2026-12-21: 50 → 45(앞쪽 옆 45°)
        [Tooltip("주인공 얼굴에서 카메라까지 수평 거리(m). 1.2~1.8")]
        public float stabFaceCamDistance = 2.2f; // 2026-12-21: 1.45 → 2.2(칼 · 손 · 상대 몸이 한 화면에)
        [Tooltip("벽에 막혀 당길 때 이보다 가까운 자리는 쓰지 않는다(m)")]
        public float stabFaceCamMinDistance = 1.5f; // 2026-12-21: 1.2 → 1.5
        [Tooltip("카메라 높이: 주인공 얼굴 높이에서(m). 음수면 조금 아래에서 올려다봐 칼 쥔 손이 화면 가운데에 가깝다")]
        public float stabFaceCamUp = -0.12f;
        [Tooltip("주인공 얼굴 높이: 발밑에서(m)")]
        public float stabFaceHeight = 1.55f;
        [Tooltip("보는 곳: 0 = 상처, 1 = 주인공 얼굴. 0.5면 탈과 칼 쥔 손의 가운데")]
        [Range(0f, 1f)] public float stabFaceCamLookToFace = 0.5f;
        [Tooltip("먼저 설 쪽: +1 = 주인공 오른쪽 앞(칼 든 손 쪽), −1 = 왼쪽 앞. 가리면 반대쪽으로")]
        public float stabFaceCamSide = 1f;
        [Tooltip("카메라 → 탈 / 카메라 → 칼 쥔 손 선이 경비 몸 중심에서 이 거리(m) 안을 지나면 가린 것으로 본다")]
        public float stabFaceCamBodyRadius = 0.34f, stabFaceCamHandRadius = 0.34f; // 2026-12-22: 손 0.27 → 0.34(45° 자리는 경비 어깨 · 팔이 칼 쥔 손을 가렸다 — 57°부터 통과)
        [Tooltip("찌르기 화면: 화면 앞을 덮는 물건(상자 · 벽)이 화면에서 차지해도 되는 비율(0~1). 넘는 자리는 버린다")]
        public float stabCamMaxCover = 0.12f; // 2026-12-21: 손 0.24 → 0.27(드러난 칼날 가운데 기준). 2026-12-28 A묶음 1번 (12_3 「컨테이너 벽이 화면 왼쪽 절반」): 화면을 가린 비율 한도 0.2 → 0.12
        [Tooltip("공중 암살(내려앉아 찌름) 때 주인공 얼굴 높이: 발밑에서(m)")]
        public float stabFaceHeightAir = 1.0f;
        [Tooltip("마주 보고 찌를 때(전투 마무리) 화면 각에 더하는 값(도). 45°면 경비 등 너머라 찌르는 손이 경비 몸에 가린다 → 옆(80° 안팎)에서 잡는다")]
        public float stabFaceCamFrontalExtra = 35f;
        [Tooltip("공중 암살: 주인공이 내려앉을 자리보다 이 높이(m) 아래로 내려온 뒤에 앞쪽 옆 화면으로 바꾼다(뛰는 동안은 발판이 사이를 막는다)")]
        public float stabFaceAirSwitchHeight = 1.3f;
        [Tooltip("찌르는 순간 자리를 고쳐 잡을 때 옮겨 가는 시간(초, 실제 시간) / 끝난 뒤 원래 화면으로 돌아가는 시간(초, 실제 시간)")]
        public float stabFaceCamMoveTime = 0.12f, stabFaceCamReturnTime = 0.45f; // 2026-12-25 Fable 3차 9번 「연출 전 각도로 0.5초 안에 복귀」: 0.6 → 0.45

        // ---------------- 2026-12-14 사용자 지시 "싸울 때는 디테일 살린 거 보이게 주인공 클로즈업해서 보여줘" ----------------
        [Header("전투 가까운 화면(주인공 상반신 + 상대 경비)")]
        [Tooltip("끄면 전투 중에도 평소 3인칭 화면 그대로")]
        public bool combatCam = true;
        [Tooltip("카메라 ↔ 주인공 거리(m). 1.6~2.2")]
        public float combatCamDistance = 4.2f; // 2026-12-26 Fable 7차 2번 「주인공 등이 화면 절반」: 3.75 → 4.2 // 2026-12-25 Fable 2차 4번 「옆 근접 시점 대신 주인공 뒤 어깨 너머 3.5~4m」: 1.9 → 3.75
        [Tooltip("벽에 막혀 당겨질 때 이 거리(m)보다 가까워지는 자리는 쓰지 않는다(다른 쪽 어깨·먼 자리로)")]
        public float combatCamMinDistance = 2.6f; // 2026-12-26 Fable 7차 2번: 2.2 → 2.6(좁은 곳에서 등에 붙기 전에 다른 자리로) // 2026-12-25 2차: 1.25 → 2.2(어깨 너머 자리가 벽에 막혀 얼굴 앞까지 당겨지면 다른 자리로)
        [Tooltip("카메라가 서는 방향: 주인공 → 경비 방향에서 오른쪽으로 돈 각(도). 0 = 경비 등 뒤(주인공 정면), 55 = 비스듬한 앞(탈이 3/4), 90 = 옆, 120 = 주인공 어깨 뒤")]
        public float combatCamAngle = 142f; // 2026-12-26 Fable 7차 2번 「어깨 옆 30~40°」: 155(뒤에서 25°) → 142(38°) // 2026-12-25 Fable 2차 4번: 55(비스듬한 앞) → 155(주인공 오른 어깨 뒤에서 경비 쪽을 본다)
        [Tooltip("상대가 멀 때 더하는 각(도): 거리 combatCamFarStart → combatCamFarEnd(m) 사이에서 0 → 이 값. 멀리서 다가오는 상대가 화면 밖으로 나가지 않게 주인공 옆 · 어깨 뒤쪽으로 돈다")]
        public float combatCamFarAngle = 0f; // 2026-12-25 2차: 어깨 뒤에서 이미 둘 다 보인다 → 50 → 0
        public float combatCamFarStart = 1.2f, combatCamFarEnd = 2.6f;
        [Tooltip("화면이 보는 높이: 주인공 발밑에서(m, 가슴~목)")]
        public float combatCamLookHeight = 1.3f; // 2026-12-25 2차: 1.38 → 1.3
        [Tooltip("카메라 높이: 보는 높이에서 위로(m)")]
        public float combatCamHeight = 0.9f; // 2026-12-25 2차: 어깨 너머 3.75m에서 조금 내려다본다(0.14 → 0.9, 약 14°)
        [Tooltip("보는 곳을 주인공에서 경비 쪽으로 옮기는 비율(0 = 주인공만, 0.5 = 둘 가운데). 옆 거리 조절: 클수록 주인공이 화면 가장자리로 간다")]
        [Range(0f, 0.6f)] public float combatCamLookToFoe = 0.4f; // 2026-12-26 Fable 7차 2번: 주인공을 화면 1/3 쪽으로 0.3 → 0.4 // 2026-12-25 2차 「주인공이 화면 가운데」: 0.4 → 0.3
        [Tooltip("다가가는 시간 / 원래 3인칭으로 돌아가는 시간(초, 실제 시간)")]
        public float combatCamBlendIn = 0.4f, combatCamBlendOut = 0.55f;
        [Tooltip("전투 중인 경비가 이 거리(m) 안에 오면 가까운 화면으로 / 이보다 멀어지면 평소 화면으로")]
        public float combatCamEnterRange = 6f, combatCamExitRange = 8f; // 2026-12-26 Fable 8차 5번 「적이 안 보이는 채 맞음」(85, 86_1: 권총 경비 5m · 평소 화면): 3.4/4.6 → 6/8
        [Tooltip("상대가 쓰러진 뒤 가까운 화면을 붙드는 시간(초, 실제 시간): 쓰러지는 모습이 보이게")]
        public float combatCamLinger = 0.9f;
        [Tooltip("가려서 반대쪽 어깨 · 먼 자리로 옮길 때 걸리는 시간(초)과, 가린 채 이 시간(초)이 지나야 옮긴다(잠깐 가린 것에 튀지 않게)")]
        public float combatCamSwitchTime = 0.28f, combatCamSwitchDelay = 0.12f;
        [Tooltip("상대 방향이 바뀔 때(구르기로 돌아 들어감 등) 카메라가 따라 도는 시간(초)과 최대 속도(도/초)")]
        public float combatCamTurnTime = 0.3f, combatCamTurnMaxSpeed = 220f;
        [Tooltip("전투 중 마우스로 카메라를 돌릴 수 있는 범위(도): 좌우(한쪽) / 위아래(한쪽)")]
        public float combatCamOrbitMax = 150f, combatCamPitchMax = 25f;

        [Header("전투 가까운 화면: 주먹이 맞는 순간 강조")]
        [Tooltip("끄면 맞는 순간에도 밀고 들어가지 않는다")]
        public bool punchCam = false; // 2026-12-26 Fable 7차 2번 「주인공 등 · 뒤통수가 화면 절반」: 맞는 순간 1.15m까지 붙는 강조 화면이 주인공 등을 화면 가득 채웠다 → 끔(멈춤 · 흔들림 · 불꽃은 그대로)
        [Tooltip("강조 화면 거리(m): 탈과 맞은 자리의 가운데에서. 1.0~1.3")]
        public float punchCamDistance = 1.15f;
        [Tooltip("강조 화면을 붙드는 시간(초, 실제 시간): 처음 타 / 연타 마지막 타 / 쓰러뜨리는 타")]
        public float punchCamSeconds = 0.22f, punchCamSecondsHeavy = 0.3f, punchCamSecondsKnockout = 0.4f;
        [Tooltip("밀고 들어가는 시간 / 돌아오는 시간(초, 실제 시간)")]
        public float punchCamIn = 0.07f, punchCamOut = 0.22f;
        [Tooltip("강조 화면 사이 최소 간격(초, 실제 시간). 쓰러뜨리는 타는 이 절반만 지나면 나온다")]
        public float punchCamInterval = 0.8f;
        [Tooltip("이 시간(초) 넘게 안 때리다 때리면 「처음 타」로 친다")]
        public float punchCamFirstGap = 2f;

        [Header("경비")]
        public float guardHealth = 200f; // 150이면 선공 연타 한 번 반에 끝나 반격을 한 번밖에 안 받았다(2026-12-07 검수)
        public float guardDamage = 20f; // 2026-12-15: 32 → 18(네 대에 쓰러짐 → 여섯 대). 2026-12-25 Fable 5번 「주인공은 약 5번 버팀」: 18 → 20(체력 100 / 20 = 다섯 대)
        [Tooltip("2026-12-25 Fable 5번: 이만큼 베이면 크게 비틀거리며 「[E] 숨통 끊기」가 뜬다 — 일반 경비 / 방호복(heavyguard) 경비")]
        public int breakHitsNormal = 3, breakHitsArmored = 5;
        [Tooltip("2026-12-25 Fable 2차 2번 · 확정 수치 「베기만으로도 곤봉 경비 3대에 비틀 → E」: 이만큼 베이면 parryStagger초 비틀거리며 [E] 숨통 끊기, 그동안 한 대 더 베면 기절 — 일반 / 방호복")]
        public int hitsToKnockoutNormal = 5, hitsToKnockoutArmored = 6; // 2026-12-26 Fable 8차 1번 「베기 4번 → E 반복으로 5명을 20초에」: 3/4 → 5/6
        [Tooltip("2026-12-25 Fable 2차 1번: 한 대 맞을 때마다 비틀거리는 시간(초, 예고 중이어도 끊김) / 밀려나는 거리(m, 한 걸음)")]
        public float hitStagger = 0.4f, guardHitPush = 0.5f;
        [Tooltip("그때 비틀거리는(숨통을 끊을 수 있는) 시간(초)")]
        public float breakStagger = 2.5f;
        public float guardAttackRange = 1.6f;
        [Tooltip("추격 중 이 거리 안에 들면 근접전에 들어간다(m). 멈출 거리를 남겨 둔다")]
        public float guardEngageDistance = 2.6f;
        [Tooltip("이 거리 배율 안이면 멈춰 선다(공격 거리 × 값)")]
        public float guardHoldRangeScale = 0.85f;
        [Tooltip("타격 순간 닿는 거리 배율(공격 거리 × 값)과 각도(도)")]
        public float guardHitReachScale = 1.05f; // 2026-12-15: 1.15 → 1.05(예고를 보고 물러서면 빗나간다)
        public float guardHitAngle = 50f; // 2026-12-15: 60 → 50
        public float guardTurnRate = 10f;
        [Tooltip("예고 동작 시간(초): 머리 위 !!가 깜박이는 동안 막기·회피할 수 있다. 예고 중에는 맞아도 끊기지 않는다")]
        public float guardWindup = 0.65f;
        [Tooltip("경비 공격 클립에서 주먹이 닿는 프레임(30fps). 클립 재생 배율을 이 프레임이 guardWindup에 오게 맞춘다")]
        public float guardImpactFrame = 14f;
        public float guardRecover = 0.6f;
        [Tooltip("2026-12-25 Fable 3차 6번: 전투에 들어간 뒤 무기를 뽑는 틈(초) — 이 시간 전에는 공격 예고에 들어가지 않는다")]
        public float guardDrawTime = 2.5f; // 2026-12-26 Fable 5차 1번 「발각 뒤 너무 빨리 죽음」: 1.0 → 2.5
        [Tooltip("2026-12-26 Fable 5차: 주인공이 먼저 베어 들어올 때의 반격(guardCounterAfterHits)은 전투에 들어간 뒤 이 시간(초)부터 — 무기 뽑는 틈(guardDrawTime)보다 짧게(선공 연타에 반격 없이 끝나지 않게)")]
        public float guardCounterDrawTime = 1.0f;
        [Tooltip("2026-12-25 Fable 3차: 휘두르지 못한 채 이만큼 맞으면 끊기지 않는 반격을 휘두른다(연타로 반격 없이 끝나지 않게)")]
        public int guardCounterAfterHits = 2;
        [Tooltip("전투 시작 뒤 첫 공격까지(초)")]
        public float guardFirstAttackDelay = 0.9f; // 2026-12-15: 0.3 → 0.9(붙자마자 맞지 않게. 첫 타격까지 0.9 + guardWindup)
        [Tooltip("같은 경비가 다시 공격하기까지 최소 간격(초)")]
        public float guardAttackInterval = 1.5f; // 2026-12-25 Fable 2차 5번 「경비 공격 간격 1.5초 이상」: 1.3 → 1.5
        [Tooltip("비틀거림이 끝난 뒤 다시 공격하기까지(초, 짧게)")]
        public float guardAttackIntervalAfterStagger = 0.6f; // 2026-12-15: 0.25 → 0.6
        [Tooltip("동시에 예고 동작에 들어가는 경비 수(2명 이상이면 위험)")]
        public int maxSimultaneousAttackers = 1;
        [Tooltip("한 경비의 공격이 끝난 뒤 다른 경비가 예고에 들어가기까지(초): 여럿이어도 한 명씩")]
        public float attackerHandoffDelay = 0.55f; // 2026-12-26 Fable 8차 1번 「2명 이상이면 공격 간격 0.8~1.2초로 번갈아」: 1.3 → 0.55(타격 사이 0.55 + 예고 0.65 = 1.2초) // 2026-12-15: 0.3 → 0.9(두 명이어도 타격 사이 최소 0.9 + guardWindup). 2026-12-26 Fable 5차 1번: 0.9 → 1.3
        [Tooltip("전투 중인 경비가 이 수 이상이면 「떼」: 동시에 예고하는 수와 교대 간격이 아래 값으로 바뀐다(3명 이상이면 도망치는 게 맞게)")]
        public int crowdFrom = 3;
        public int crowdSimultaneousAttackers = 1; // 2026-12-25 Fable 2차 5번 「공격 간격 1.5초 이상」: 3명 이상도 한 명씩(2 → 1), 교대 0.3 → 0.9초(타격 사이 0.9 + 예고 0.65)
        public float crowdHandoffDelay = 0.55f; // 2026-12-26 Fable 8차 1번: 2.0 → 0.55(3명 이상도 1.2초 간격, 「3명에게 정면으로 맞서면 10초 안에 체력 30 이하」) // 2026-12-26 Fable 5차 1번: 3명 이상이면 타격 사이 0.9 + 0.65 → 2.0 + 0.65초(시험: 1.5는 3명에게 12.4초 만에 쓰러짐)
        [Tooltip("버티는 힘: 쌓인 피해가 이만큼 넘어야 비틀거린다(예고 중에는 안 비틀거림). 60이면 3연타의 3타에서 비틀거린다. 공격을 시작하면 0으로")]
        public float guardPoise = 60f;
        [Tooltip("비틀거릴 만큼은 아닌 한 대에 움찔하는 동안 공격하지 않는 시간(초)")]
        public float guardFlinch = 0.55f; // 2026-12-15: 0.35 → 0.55(연타 사이 0.4초보다 길어, 때리는 동안은 경비가 예고에 못 들어간다)
        [Tooltip("비틀거리는 시간(초)")]
        public float guardStagger = 0.6f;
        [Tooltip("전투가 시작되면 이 반경(m) 안에서 보이는 경비가 합류한다(2026-12-28부터 GuardPursuit.MaxPursuers 인원 안에서만, 나머지는 자리에서 경계)")]
        public float joinRadius = 12f;
        [Tooltip("칼 부딪히는 소리: 이 반경(m) 안의 경비는 벽 너머라도 그쪽을 의심해 살피러 온다(경보는 눈으로 봐야)")]
        public float hitNoiseJoinRadius = 8f; // 2026-12-28 Fable 10차 블라인드 85_1 「6명이 한꺼번에 옴」: 18 → 8, 합류(경보) → 의심만
        [Tooltip("이 거리(m)보다 멀어지면 전투에서 빠져 일반 추격으로 돌아간다")]
        public float disengageDistance = 6f;
        [Tooltip("전투 중인 경비가 없어진 뒤 이 시간(초)이 지나야 전투 상태가 꺼진다(배너 깜박임 방지)")]
        public float combatExitDelay = 3f; // 2026-12-25 Fable 평가 「5초 달리기로 전투 이탈」: 1.5 → 3초, 그리고 나를 쫓으며 본(4초 안) 경비가 25m 안에 있으면 전투가 안 끝난다(PlayerCombat)
        [Tooltip("이 반경(m) 안에서 경보 상태로 나를 4초 안에 본 경비가 있으면 전투 상태가 이어진다")]
        public float combatHuntRadius = 25f, combatHuntSeen = 4f;

        [Header("애니메이션(빌더·표시)")]
        [Tooltip("새 클립 상태에서 이동 동작으로 돌아가는 정규화 시각")]
        public float clipExit = 0.9f;
        [Tooltip("연타끼리, 경비 공격(가드 자세로 시작)으로 들어가는 섞기 시간(초)")]
        public float comboBlend = 0.12f, guardAttackBlend = 0.18f;
        [Tooltip("연타 클립에서 이동 동작으로 돌아가는 정규화 시각: 다음 타가 클립 끝에 들어오므로 그 전에 대기 자세가 끼지 않게 늦게")]
        public float comboExit = 0.99f;
        [Tooltip("대체 공격 StandStab에서 돌아가는 정규화 시각")]
        public float fallbackAttackExit = 0.6f;
        [Tooltip("경비 대체 공격(Talk) 재생 배율·돌아가는 시각")]
        public float guardFallbackAttackSpeed = 1.5f, guardFallbackAttackExit = 0.5f;
        [Tooltip("경비 대체 피격(HitFall 앞부분, 0~18프레임 비틀거림)에서 돌아가는 시각")]
        public float guardFallbackHitExit = 0.2f;
        [Tooltip("머리 위 !! 깜박임 속도와 크기 배율")]
        public float windupBlinkSpeed = 30f, windupLabelScale = 1.15f;

        [Header("점수")]
        [Tooltip("전투로 쓰러뜨린 경비 한 명당 감점(암살 기절은 4)")]
        public float scorePerCombatKnockout = 15f;
        [Tooltip("전투에서 받은 피해 10당 감점")]
        public float scorePerDamage10 = 2f;
    }
}

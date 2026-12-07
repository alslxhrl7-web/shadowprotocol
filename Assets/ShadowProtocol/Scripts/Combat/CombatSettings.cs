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
        public float regenDelay = 6f;
        public float regenPerSecond = 15f;

        [Header("플레이어 공격(칼 연속 3타)")]
        [Tooltip("1·2·3타 피해. 경비 체력 200이면 3연타(100)를 두 번 넣어야 쓰러진다")]
        public float[] comboDamage = { 25f, 25f, 50f };
        public float attackRange = 1.8f;
        [Tooltip("앞쪽 부채꼴 각도(도)")]
        public float attackArc = 110f;
        [Tooltip("타별: 누른 뒤 타격 판정까지(초). 3타는 무겁게")]
        public float[] comboHitTime = { 0.27f, 0.33f, 0.40f };
        [Tooltip("타별: 공격 클립(가져올 때 자른 구간 기준)에서 칼끝이 가장 빠른 프레임(30fps). 재생 배율 = 프레임/30 / comboHitTime")]
        public float[] comboImpactFrame = { 12f, 13f, 15f };
        [Tooltip("타별: 한 타 전체 시간(초) ≈ 클립 길이/재생 배율(20·16·33프레임). 1·2타 클립 끝은 다음 타의 시작 자세라 바로 이어진다")]
        public float[] comboDuration = { 0.42f, 0.37f, 0.85f }; // 1타 19/30÷1.48=0.43, 2타 15/30÷1.31=0.38 바로 앞에서 다음 타(끝 자세 = 다음 시작 자세)
        [Tooltip("막지 못하고 맞은 뒤 공격할 수 없는 시간(초): 피격 동작이 보이게")]
        public float hitStun = 0.4f;
        [Tooltip("한 타가 끝난 뒤 다음 타를 이어 갈 수 있는 시간(초)")]
        public float comboWindow = 0.4f;
        [Tooltip("3타(마지막 타) 뒤 다시 공격할 수 없는 시간(초): 경비가 반격할 틈")]
        public float comboEndRecover = 0.8f;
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
        public float dodgeInvulnerable = 0.4f;
        public float dodgeCooldown = 0.25f;
        [Tooltip("구르는 동안 바닥에 붙이는 아래 속도(m/s)")]
        public float dodgeGroundStick = 2f;

        [Header("막기·반격")]
        [Tooltip("앞에서 오는 공격을 막으면 피해 배율")]
        public float blockDamageScale = 0.25f;
        [Tooltip("막을 수 있는 앞쪽 각도(도, 한쪽)")]
        public float blockAngle = 75f;
        [Tooltip("막기를 누른 직후 이 시간(초) 안에 맞으면 반격: 피해 없음, 경비가 크게 비틀거린다")]
        public float parryWindow = 0.2f;
        [Tooltip("반격이 빗나간 막기 뒤 이 시간(초) 동안은 다시 눌러도 반격이 안 된다(우클릭 연타 방지)")]
        public float parryWhiffPenalty = 0.5f;
        public float parryStagger = 1.5f;
        public float blockMoveScale = 0.45f;

        [Header("화면 흔들림")]
        public float shakeHit = 0.4f, shakeKill = 1f, shakeHurt = 0.5f, shakeParry = 0.6f;

        [Header("경비")]
        public float guardHealth = 200f; // 150이면 선공 연타 한 번 반에 끝나 반격을 한 번밖에 안 받았다(2026-12-07 검수)
        public float guardDamage = 32f;
        public float guardAttackRange = 1.6f;
        [Tooltip("추격 중 이 거리 안에 들면 근접전에 들어간다(m). 멈출 거리를 남겨 둔다")]
        public float guardEngageDistance = 2.6f;
        [Tooltip("이 거리 배율 안이면 멈춰 선다(공격 거리 × 값)")]
        public float guardHoldRangeScale = 0.85f;
        [Tooltip("타격 순간 닿는 거리 배율(공격 거리 × 값)과 각도(도)")]
        public float guardHitReachScale = 1.15f;
        public float guardHitAngle = 60f;
        public float guardTurnRate = 10f;
        [Tooltip("예고 동작 시간(초): 머리 위 !!가 깜박이는 동안 막기·회피할 수 있다. 예고 중에는 맞아도 끊기지 않는다")]
        public float guardWindup = 0.65f;
        [Tooltip("경비 공격 클립에서 주먹이 닿는 프레임(30fps). 클립 재생 배율을 이 프레임이 guardWindup에 오게 맞춘다")]
        public float guardImpactFrame = 14f;
        public float guardRecover = 0.6f;
        [Tooltip("전투 시작 뒤 첫 공격까지(초)")]
        public float guardFirstAttackDelay = 0.3f;
        [Tooltip("같은 경비가 다시 공격하기까지 최소 간격(초)")]
        public float guardAttackInterval = 0.9f;
        [Tooltip("비틀거림이 끝난 뒤 다시 공격하기까지(초, 짧게)")]
        public float guardAttackIntervalAfterStagger = 0.25f;
        [Tooltip("동시에 예고 동작에 들어가는 경비 수(2명 이상이면 위험)")]
        public int maxSimultaneousAttackers = 1;
        [Tooltip("한 경비의 공격이 끝난 뒤 다른 경비가 예고에 들어가기까지(초): 여럿이어도 한 명씩")]
        public float attackerHandoffDelay = 0.3f;
        [Tooltip("버티는 힘: 쌓인 피해가 이만큼 넘어야 비틀거린다(예고 중에는 안 비틀거림). 60이면 3연타의 3타에서 비틀거린다. 공격을 시작하면 0으로")]
        public float guardPoise = 60f;
        [Tooltip("비틀거릴 만큼은 아닌 한 대에 움찔하는 동안 공격하지 않는 시간(초)")]
        public float guardFlinch = 0.35f;
        [Tooltip("비틀거리는 시간(초)")]
        public float guardStagger = 0.6f;
        [Tooltip("전투가 시작되면 이 반경(m) 안에서 보이는 경비가 합류한다")]
        public float joinRadius = 12f;
        [Tooltip("칼 부딪히는 소리: 이 반경(m) 안의 경비는 벽 너머라도 합류한다")]
        public float hitNoiseJoinRadius = 18f;
        [Tooltip("이 거리(m)보다 멀어지면 전투에서 빠져 일반 추격으로 돌아간다")]
        public float disengageDistance = 6f;
        [Tooltip("전투 중인 경비가 없어진 뒤 이 시간(초)이 지나야 전투 상태가 꺼진다(배너 깜박임 방지)")]
        public float combatExitDelay = 1.5f;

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

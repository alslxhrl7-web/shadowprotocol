using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 목표 지점. 플레이어가 닿으면 성공. 빛나는 큐브를 돌리고 깜빡인다.
    /// </summary>
    public class GoalZone : PuzzleInteractable
    {
        public Transform visual;
        public Light glow;
        public PlayerController player;
        public float spinSpeed = 60f;
        public float bobHeight = 0.15f;
        public float reachRadius = 1.1f;
        [Tooltip("2026-12-28 A묶음 8번 (290_1 「[E] 없이 저절로 회수」): 꺼 두면 [E]로만 회수한다. 켜면 예전처럼 닿기만 해도 회수")]
        public bool autoReach;

        public override bool Available => enabled && GameManager.Instance != null && !GameManager.Instance.HasData && GameManager.GameplayActive;
        public override string PromptText => "[E] 사고 원본 기록 회수";
        public override bool NeedsSight => true;
        public override void Interact(PlayerTools tools) { if (Available) Reach(); }

        Vector3 visualBase;
        float glowBase;

        void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            radius = reachRadius; // [E] 닿는 거리 = 예전 회수 반경 1.1. 받침 앞 정면(코어에서 0.65~0.82, 빔4 판정 0.82~1.38 안쪽)에서 닿고, 빔4 바깥(≥ 1.38)에서는 안 닿는다
            if (visual != null) visualBase = visual.localPosition;
            if (glow != null) glowBase = glow.intensity;
        }

        void Update()
        {
            float t = Time.time;
            // 데이터를 확보하면 홀로그램과 발광을 끈다
            bool taken = GameManager.Instance != null && GameManager.Instance.HasData;
            if (visual != null && visual.gameObject.activeSelf == taken) visual.gameObject.SetActive(!taken);
            if (glow != null) glow.enabled = !taken;
            if (taken) return;
            if (visual != null)
            {
                visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
                visual.localPosition = visualBase + Vector3.up * Mathf.Sin(t * 2f) * bobHeight;
            }
            if (glow != null) glow.intensity = glowBase * (1f + 0.3f * Mathf.Sin(t * 3f));

            // 트리거 이벤트가 누락돼도 동작하도록 거리 판정도 함께 한다.
            if (autoReach && player != null && GameManager.GameplayActive)
            {
                Vector3 d = player.transform.position - transform.position;
                d.y = 0f;
                if (d.magnitude <= reachRadius) Reach();
            }
        }

        /// <summary>밤별 진행: 마지막 밤이 아니면 금고 목표를 끈다(꺼진 컴포넌트도 OnTriggerEnter를 받으므로 따로 막는다)</summary>
        public void SetActiveGoal(bool on)
        {
            enabled = on;
            if (visual != null) visual.gameObject.SetActive(on);
            if (glow != null) glow.enabled = on;
        }

        void OnTriggerEnter(Collider other)
        {
            if (autoReach && enabled && GameManager.GameplayActive && other.GetComponentInParent<PlayerController>() != null) Reach();
        }

        void Reach()
        {
            if (GameManager.Instance != null) GameManager.Instance.PlayerReachedGoal();
        }
    }
}

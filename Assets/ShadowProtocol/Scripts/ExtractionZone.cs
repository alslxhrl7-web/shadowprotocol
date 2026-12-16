using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 탈출 지점. 데이터를 확보한 뒤(탈출 단계) 플레이어가 들어오면 임무 성공.
    /// 탈출 단계가 되면 표시등이 켜지고 깜빡인다.
    /// </summary>
    public class ExtractionZone : MonoBehaviour
    {
        public PlayerController player;
        public float radius = 2f;
        public Light beacon;
        public Renderer marker;

        float beaconBase;

        void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (beacon != null) { beaconBase = beacon.intensity; beacon.enabled = false; }
            if (marker != null) marker.enabled = false;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            bool active = gm != null && gm.Phase == GameManager.MissionPhase.Extract;
            if (beacon != null)
            {
                beacon.enabled = active && !gm.ChoiceOpen; // 2026-12-16: 선택 창 위로 초록 빛이 번져 보였다 — 표시와 함께 끈다
                if (beacon.enabled) beacon.intensity = beaconBase * (0.7f + 0.3f * Mathf.Sin(Time.time * 4f));
            }
            // 2026-12-16: 도착해 결말 선택 창이 뜨면 바닥 초록 표시를 걷는다 — 사진기 바로 앞에서 큰 초록 삼각형으로 보여 선택 창을 가렸다
            if (marker != null) marker.enabled = active && !gm.ChoiceOpen;
            if (!active || player == null || !GameManager.GameplayActive) return;
            Vector3 d = player.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude <= radius)
            {
                gm.PlayerExtracted();
                if (gm.ChoiceOpen) { if (marker != null) marker.enabled = false; if (beacon != null) beacon.enabled = false; } // 창이 뜬 그 프레임부터 걷는다(위 줄은 이번 프레임 앞에서 이미 지나갔다)
            }
        }
    }
}

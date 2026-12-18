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

        // 2026-12-17 점검: 형광 녹색 정사각 판이 디버그 표시처럼 보였고, 녹색 빛이 주인공까지 물들였다
        // → 판 메시를 바닥 테두리 고리로 바꾸고(목표 표시도 이 표시를 복제해 쓴다) 빛을 절반으로
        void Awake()
        {
            if (marker != null)
            {
                var mf = marker.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = RingMesh();
            }
            if (beacon != null) beacon.intensity *= 0.5f;
        }

        static Mesh ring;
        /// <summary>판의 로컬 단위(가로 1 × 1, 높이 1) 안에 들어가는 고리: 바깥 반지름 0.5, 폭 0.045(3.2m 판이면 약 14cm 선)</summary>
        static Mesh RingMesh()
        {
            if (ring != null) return ring;
            const int n = 64; const float ro = 0.5f, ri = 0.455f, y = 0.5f;
            var v = new Vector3[n * 2]; var t = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n, c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[i * 2] = new Vector3(c * ro, y, s * ro); v[i * 2 + 1] = new Vector3(c * ri, y, s * ri);
                int j = (i + 1) % n, k = i * 6;
                t[k] = i * 2; t[k + 1] = i * 2 + 1; t[k + 2] = j * 2;
                t[k + 3] = j * 2; t[k + 4] = i * 2 + 1; t[k + 5] = j * 2 + 1;
            }
            ring = new Mesh { name = "GoalRing", vertices = v, triangles = t };
            ring.RecalculateNormals();
            // 감는 방향이 아래를 향하면 뒤집는다(위에서 보여야 한다)
            if (ring.normals[0].y < 0f) { for (int k = 0; k < t.Length; k += 3) { int x = t[k + 1]; t[k + 1] = t[k + 2]; t[k + 2] = x; } ring.triangles = t; ring.RecalculateNormals(); }
            ring.RecalculateBounds();
            return ring;
        }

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

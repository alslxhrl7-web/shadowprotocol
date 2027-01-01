using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 서버실 보안문. 잠겨 있으면 플레이어를 막는다(키패드로 연다). 경비는 출입증이 있어 가까이 오면 자동으로 열린다
    /// (경비는 NavMesh로 다니므로 문 콜라이더는 NavMesh에 굽지 않는다).
    /// </summary>
    public class SecurityDoor : MonoBehaviour
    {
        public Transform panel;
        public Vector3 openOffset = new Vector3(1.9f, 0f, 0f);
        public Collider blocker;
        public Renderer lamp;
        public bool locked = true;
        public float guardOpenRadius = 2.6f;

        /// <summary>지휘가 경비를 안쪽으로 보낼 때: 잠겨 있어도 경비는 지나간다</summary>
        public bool guardOverride;
        UnityEngine.AI.NavMeshObstacle obstacle;
        Vector3 closedPos;
        float open;
        MaterialPropertyBlock mpb;

        public bool IsOpen => open > 0.9f;

        /// <summary>2026-12-28 A묶음 3번 (293 「덕트로 들어온 뒤 안쪽에서 나갈 수단이 없음」): 방 안쪽에서 문짝 InsideOpenRadius m 안으로 오면 비상 손잡이로 열린다</summary>
        public const float InsideOpenRadius = 1.6f;
        public static int InsideOpens; // 시험 기록용
        PlayerController player;
        Vector3 roomPoint; bool hasRoom;

        void Start()
        {
            if (panel != null) closedPos = panel.localPosition;
            mpb = new MaterialPropertyBlock();
            // 잠긴 문은 경비의 경로에서도 막힌 것으로 취급(NavMesh 깎기). 플레이어가 열면 경비도 지나다닌다.
            if (panel != null)
            {
                obstacle = gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
                obstacle.center = closedPos;
                obstacle.size = panel.localScale;
                obstacle.carving = true;
            }
            player = FindAnyObjectByType<PlayerController>();
            var gz = FindAnyObjectByType<GoalZone>(FindObjectsInactive.Include); // 보안문 안쪽 = 금고가 있는 쪽
            if (gz != null) { roomPoint = gz.transform.position; hasRoom = true; }
            if (CheckpointData.Opened.Contains(name)) { locked = false; open = 1f; } // 열린 채로 시작(닫힌 데서 열리면 문턱에 선 주인공을 민다)
            UpdateLamp();
        }

        public void Unlock()
        {
            locked = false;
            UpdateLamp();
        }

        void UpdateLamp()
        {
            if (lamp == null) return;
            Color c = locked ? new Color(1f, 0.2f, 0.15f) : new Color(0.3f, 1f, 0.45f);
            lamp.GetPropertyBlock(mpb);
            SPRender.SetColor(mpb, lamp.sharedMaterial, c);
            SPRender.SetEmission(mpb, lamp.sharedMaterial, c * 2f);
            lamp.SetPropertyBlock(mpb);
        }

        /// <summary>주인공이 방 안쪽(금고 쪽)에서 문짝 가까이 있나: 문짝의 얇은 축을 법선으로 보고, 금고 쪽 부호로 안팎을 가른다</summary>
        bool PlayerInsideNear()
        {
            if (player == null || panel == null || !hasRoom) return false;
            Vector3 c = panel.parent != null ? panel.parent.TransformPoint(closedPos) : panel.position;
            bool thinX = panel.localScale.x < panel.localScale.z;
            Vector3 nrm = thinX ? panel.right : panel.forward, wide = thinX ? panel.forward : panel.right;
            nrm.y = 0f; wide.y = 0f;
            if (nrm.sqrMagnitude < 1e-4f || wide.sqrMagnitude < 1e-4f) return false;
            nrm.Normalize(); wide.Normalize();
            if (Vector3.Dot(roomPoint - c, nrm) < 0f) nrm = -nrm;
            Vector3 d = player.transform.position - c; d.y = 0f;
            float depth = Vector3.Dot(d, nrm);
            if (depth < 0.1f) return false;
            float half = 0.5f * (thinX ? panel.localScale.z : panel.localScale.x);
            float side = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, wide)) - half);
            return depth * depth + side * side <= InsideOpenRadius * InsideOpenRadius;
        }

        void Update()
        {
            if (locked && GameManager.GameplayActive && PlayerInsideNear())
            {
                Unlock();
                InsideOpens++;
                if (CheckpointData.Has) CheckpointData.Opened.Add(name); // 이미 저장한 체크포인트에서 다시 시작해도 열린 채로
                if (GameManager.Instance != null) GameManager.Instance.ShowBanner("안쪽 비상 손잡이로 보안문을 열었다", 2.5f);
                Debug.Log($"[ShadowProtocol] 보안문 안쪽에서 열림: {name} (주인공 {player.transform.position.x:0.0}, {player.transform.position.z:0.0})");
            }
            bool want = !locked;
            if (!want && guardOverride)
            {
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut) continue;
                    Vector3 d = g.transform.position - transform.position;
                    d.y = 0f;
                    if (d.magnitude < guardOpenRadius) { want = true; break; }
                }
            }
            open = Mathf.MoveTowards(open, want ? 1f : 0f, Time.deltaTime * 2.2f);
            if (panel != null) panel.localPosition = closedPos + openOffset * open;
            if (blocker != null) blocker.enabled = open < 0.85f;
            if (obstacle != null) obstacle.enabled = locked && !guardOverride;
        }
    }
}

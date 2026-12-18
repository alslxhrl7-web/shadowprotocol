using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 빌드에서 씬을 불러올 때 NavMeshAgent(네이티브 컴포넌트)가 NavMeshSurface.OnEnable(AddData)보다 먼저
    /// 활성화되면 "Failed to create agent because there is no valid NavMesh"가 나고 경비가 멈춘다.
    /// 그래서 경비의 NavMeshAgent는 꺼진 채로 씬에 저장하고, Start에서 이 도우미로 NavMesh 등록을 보장한 뒤 켠다.
    /// </summary>
    public static class NavBootstrap
    {
        static int checkedFrame = -1;
        static bool ready;

        /// <summary>NavMesh가 등록돼 있는지 확인하고, 없으면 씬의 NavMeshSurface 데이터를 등록(데이터가 없으면 굽기)한다.</summary>
        public static bool EnsureNavMesh()
        {
            if (checkedFrame == Time.frameCount) return ready;
            checkedFrame = Time.frameCount;
            int before = NavMesh.CalculateTriangulation().vertices.Length;
            if (before > 0) { ready = true; CarveMissing(); return true; }

            int added = 0, baked = 0;
            foreach (var s in NavMeshSurface.activeSurfaces)
            {
                if (s == null) continue;
                if (s.navMeshData == null) { s.BuildNavMesh(); baked++; }
                else { s.RemoveData(); s.AddData(); added++; }
            }
            int after = NavMesh.CalculateTriangulation().vertices.Length;
            ready = after > 0;
            if (ready) CarveMissing();
            Debug.Log($"[ShadowProtocol] NavMesh 보정: 시작 시 정점 {before} → 등록 {added}개·재굽기 {baked}개 후 정점 {after}");
            return ready;
        }

        static UnityEngine.SceneManagement.Scene carvedScene;
        /// <summary>
        /// 2026-12-17 통과 점검: 길찾기 판을 구운 뒤 놓인 물건(부두 컨테이너 등) 밑에도 판이 깔려 있어 경비가 컨테이너를 뚫고 걸었다.
        /// 씬마다 한 번, 바닥에 놓인 컨테이너 · 상자 크기 물건(높이 0.9~4m, 바닥 넓이 40㎡ 이하) 중 속에 판이 깔린 것에 길 막기(carve)를 붙인다.
        /// 건물 같은 큰 덩어리 · 트리거 · 사람 · 물리 물건은 건드리지 않는다.
        /// </summary>
        static void CarveMissing()
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); // 다시 불러오면 다른 씬 값이 된다
            if (carvedScene == sc) return;
            carvedScene = sc;
            int added = 0; var names = new System.Text.StringBuilder();
            foreach (var bc in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
            {
                if (bc == null || !bc.enabled || bc.isTrigger || !bc.gameObject.activeInHierarchy) continue;
                if (bc.attachedRigidbody != null && !bc.attachedRigidbody.isKinematic) continue;
                if (bc.GetComponent<NavMeshObstacle>() != null || bc.GetComponentInParent<GuardAI>() != null || bc.GetComponentInParent<PlayerController>() != null) continue;
                var b = bc.bounds;
                if (b.size.y < 0.9f || b.size.y > 4f || b.size.x * b.size.z > 40f || b.size.x < 0.4f || b.size.z < 0.4f) continue;
                // 바닥에 놓였고(밑면이 판 높이 근처), 속(가운데)에 판이 깔렸나
                Vector3 c = new Vector3(b.center.x, b.min.y, b.center.z);
                if (!NavMesh.SamplePosition(c, out var hit, 0.35f, NavMesh.AllAreas)) continue;
                Vector3 hp = hit.position;
                if (hp.x < b.min.x + 0.1f || hp.x > b.max.x - 0.1f || hp.z < b.min.z + 0.1f || hp.z > b.max.z - 0.1f) continue;
                var ob = bc.gameObject.AddComponent<NavMeshObstacle>();
                ob.shape = NavMeshObstacleShape.Box; ob.center = bc.center; ob.size = bc.size;
                ob.carving = true; ob.carveOnlyStationary = true;
                added++; if (names.Length < 1500) names.Append(bc.name).Append(", ");
            }
            if (added > 0) Debug.Log($"[ShadowProtocol] 길 막기 보정: 판이 속에 깔린 물건 {added}개에 carve를 붙임 — {names}");
        }

        /// <summary>에이전트를 가장 가까운 NavMesh 위에 놓고 켠다. 성공하면 true.</summary>
        public static bool EnableAgent(NavMeshAgent agent)
        {
            if (agent == null) return false;
            if (agent.enabled && agent.isOnNavMesh) return true;
            if (!EnsureNavMesh()) return false;
            var t = agent.transform;
            if (NavMesh.SamplePosition(t.position, out NavMeshHit hit, 2f, NavMesh.AllAreas)) t.position = hit.position;
            agent.enabled = true;
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(t.position, out hit, 5f, NavMesh.AllAreas)) agent.Warp(hit.position);
            return agent.isOnNavMesh;
        }
    }
}

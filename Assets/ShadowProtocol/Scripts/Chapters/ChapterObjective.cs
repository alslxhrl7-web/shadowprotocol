using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol.Chapters
{
    /// <summary>첫째·둘째 밤 목표 지점: 초록 표시 안에 1.5초 머물면 완료 → 탈출 단계(부두로 복귀)</summary>
    public class ChapterObjective : MonoBehaviour
    {
        public const float Radius = 1.4f;
        public const float HoldSeconds = 1.5f;
        string label;
        float held;
        GameObject marker, beacon;
        PlayerController player;

        public static GameObject Spawn(Vector3 hint, string label)
        {
            Vector3 p = hint;
            if (NavMesh.SamplePosition(hint, out var hit, 6f, NavMesh.AllAreas)) p = hit.position;
            var go = new GameObject("ChapterObjective");
            go.transform.position = p;
            var o = go.AddComponent<ChapterObjective>();
            o.label = label;
            // 탈출 지점과 같은 초록 표시·빛을 복제해 쓴다(새 재질·새 조명 설정을 만들지 않는다)
            var ez = FindAnyObjectByType<ExtractionZone>();
            if (ez != null)
            {
                if (ez.marker != null) o.marker = Clone(ez.marker.gameObject, ez.transform, go.transform, p);
                if (ez.beacon != null) o.beacon = Clone(ez.beacon.gameObject, ez.transform, go.transform, p);
            }
            Debug.Log($"[Chapter] 목표 지점 {p} ({label})");
            return go;
        }

        static GameObject Clone(GameObject src, Transform zone, Transform parent, Vector3 at)
        {
            if (src.transform == zone) return null; // 표시가 탈출 구역 자체면 복제하지 않는다
            var c = Instantiate(src, parent);
            foreach (var z in c.GetComponentsInChildren<ExtractionZone>(true)) Destroy(z);
            c.transform.position = at + (src.transform.position - zone.position);
            c.SetActive(true);
            foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            foreach (var l in c.GetComponentsInChildren<Light>(true)) l.enabled = true;
            return c;
        }

        void Start() { player = FindAnyObjectByType<PlayerController>(); }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || player == null) return;
            if (gm.Phase != GameManager.MissionPhase.Infiltrate) { Destroy(gameObject); return; }
            if (!GameManager.GameplayActive) return;
            Vector3 d = player.transform.position - transform.position; d.y = 0f;
            if (d.magnitude <= Radius && Mathf.Abs(player.transform.position.y - transform.position.y) < 1.6f)
            {
                held += Time.deltaTime;
                gm.ShowBanner(label + $" {Mathf.Min(100, Mathf.RoundToInt(held / HoldSeconds * 100f))}%", 0.3f);
                if (held >= HoldSeconds) gm.ChapterGoalReached(ChapterRunner.GoalBanner);
            }
            else held = Mathf.Max(0f, held - Time.deltaTime * 2f);
        }
    }
}

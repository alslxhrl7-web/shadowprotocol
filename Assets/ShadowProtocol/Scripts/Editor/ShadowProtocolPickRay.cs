using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 사진 속 한 점에 무엇이 있는지 찾기(2026-12-21): Captures/cmd/pickray.txt "x y z 보는점x y z 화각 너비 높이 픽셀x 픽셀y"
    /// 카메라 자리에서 그 픽셀로 광선을 쏴 바운드가 걸리는 그리기를 가까운 순으로 Captures/pickray_out.txt 에 남긴다. 씬은 바꾸지 않는다.
    /// </summary>
    public static class ShadowProtocolPickRay
    {
        [MenuItem("ShadowProtocol/Pick Ray")]
        public static void Run()
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            var f = File.ReadAllText(Path.Combine(root, "Captures", "cmd", "pickray.txt")).Split(new[] { ' ', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray();
            var go = new GameObject("PickRayCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.transform.position = new Vector3(f[0], f[1], f[2]);
            cam.transform.LookAt(new Vector3(f[3], f[4], f[5]));
            cam.fieldOfView = f[6]; cam.aspect = f[7] / f[8];
            var ray = cam.ViewportPointToRay(new Vector3(f[9] / f[7], 1f - f[10] / f[8], 0f));
            Object.DestroyImmediate(go);
            var hits = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                .Select(r => (r, ok: r.bounds.IntersectRay(ray, out float d), d: r.bounds.IntersectRay(ray, out float d2) ? d2 : 0f))
                .Where(x => x.ok && x.d < 80f).OrderBy(x => x.d).Take(15)
                .Select(x => $"{x.d:0.0}m {P(x.r.transform)} 크기 {x.r.bounds.size.ToString("F2")} 재질 {string.Join(",", x.r.sharedMaterials.Where(m => m != null).Select(m => m.name))}");
            string phys = Physics.Raycast(ray, out RaycastHit h, 80f) ? $"충돌체: {h.distance:0.0}m {P(h.transform)} 점 {h.point.ToString("F2")}" : "충돌체 없음";
            Vector3 at = Physics.Raycast(ray, out RaycastHit h2, 80f) ? h2.point : ray.origin + ray.direction * 10f;
            var near = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                .Where(r => r.bounds.SqrDistance(at) < 2.5f * 2.5f && r.bounds.size.magnitude < 6f)
                .Select(r => $"가까움 {Mathf.Sqrt(r.bounds.SqrDistance(at)):0.00}m {P(r.transform)} 가운데 {r.bounds.center.ToString("F2")} 크기 {r.bounds.size.ToString("F2")} 재질 {string.Join(",", r.sharedMaterials.Where(m => m != null).Select(m => m.name))}");
            File.WriteAllText(Path.Combine(root, "Captures", "pickray_out.txt"), $"광선 {ray.origin} → {ray.direction}\n{phys}\n" + string.Join("\n", hits) + "\n" + string.Join("\n", near));
            Debug.Log("[광선 찾기] 끝");
        }

        static string P(Transform t) => t.parent == null ? t.name : P(t.parent) + "/" + t.name;
    }
}

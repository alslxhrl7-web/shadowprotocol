using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>씬 구조 조사용(2026-12-11): 지정한 범위 안의 물체 경로·위치·크기를 글로 뽑는다. 씬은 바꾸지 않는다.</summary>
    public static class ShadowProtocolSceneDump
    {
        static string Path(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            sb.AppendLine("== 루트");
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                sb.AppendLine($"{go.name}  자식 {go.transform.childCount}  {go.transform.position}");
            sb.AppendLine("== 서쪽 울타리 근처(x -42~-39)와 시작 지점 근처");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                var p = t.position;
                bool fence = p.x > -42f && p.x < -39f && Mathf.Abs(p.z) < 22f;
                bool start = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(-35.5f, 0f, -15f)) < 3.5f;
                bool west = p.x < -42f && p.x > -75f && Mathf.Abs(p.z) < 45f;
                if (!fence && !start && !west) continue;
                var r = t.GetComponent<Renderer>(); var c = t.GetComponent<Collider>();
                string comps = ""; foreach (var k in t.GetComponents<Component>()) if (k != null && !(k is Transform)) comps += k.GetType().Name + ",";
                sb.AppendLine($"{(fence ? "울" : start ? "시" : "서")} {Path(t)} pos {p:F2} scale {t.lossyScale:F2} {(r != null ? "bounds " + r.bounds.center.ToString("F1") + r.bounds.size.ToString("F1") : "")} [{comps}]");
            }
            sb.AppendLine("== 주요 묶음의 자식");
            foreach (var n in new[] { "Environment", "Level", "ScenePolish", "Decor", "Checkpoints", "Level/Walls", "Level/Floors" })
            {
                var go = GameObject.Find(n);
                if (go == null) continue;
                foreach (Transform t in go.transform)
                {
                    var rs = t.GetComponentsInChildren<Renderer>(true);
                    var bb = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero);
                    foreach (var r in rs) bb.Encapsulate(r.bounds);
                    sb.AppendLine($"  {n}/{t.name} 자식 {t.childCount} 렌더러 {rs.Length} 범위 {bb.min:F1}~{bb.max:F1} 충돌체 {t.GetComponentsInChildren<Collider>(true).Length}");
                }
            }
            sb.AppendLine("== 울타리 묶음 중 서쪽 선에 걸친 것");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                if (r.bounds.min.x < -40f && r.bounds.max.x > -40.9f && r.bounds.size.x < 3f && r.bounds.center.y < 4f && !Path(r.transform).StartsWith("Player"))
                    sb.AppendLine($"  {Path(r.transform)} 범위 {r.bounds.min:F1}~{r.bounds.max:F1} 메시 {(r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null ? r.GetComponent<MeshFilter>().sharedMesh.name : "")} 켜짐 {r.enabled}");
            sb.AppendLine("== 이름으로 찾기");
            foreach (var n in new[] { "Bound_W", "OutdoorGround", "StartPad", "ExtractionZone", "Extraction", "Player", "FarBuildings", "Fence", "Level", "Environment" })
            {
                var go = GameObject.Find(n);
                sb.AppendLine(go == null ? n + " 없음" : $"{n}: {Path(go.transform)} pos {go.transform.position:F2} scale {go.transform.lossyScale:F2} 자식 {go.transform.childCount}");
            }
            var hd = GraphicsSettings.defaultRenderPipeline as HDRenderPipelineAsset;
            if (hd != null) sb.AppendLine($"== HDRP supportWater {hd.currentPlatformRenderPipelineSettings.supportWater} ssr {hd.currentPlatformRenderPipelineSettings.supportSSR} 자산 {AssetDatabase.GetAssetPath(hd)}");
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include))
                sb.AppendLine($"볼륨 {Path(v.transform)} global {v.isGlobal} prio {v.priority} profile {(v.sharedProfile != null ? AssetDatabase.GetAssetPath(v.sharedProfile) : "없음")}");
            var cf = AssetDatabase.LoadAssetAtPath<GameObject>(ShadowProtocolSceneBuilder.ContainerFinalPath);
            if (cf != null)
                foreach (var r in cf.GetComponentsInChildren<Renderer>(true))
                    sb.AppendLine($"컨테이너 {r.name} bounds {r.bounds.size:F2} mats {string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m != null ? AssetDatabase.GetAssetPath(m) : "null"))}");
            foreach (var g in Object.FindObjectsByType<GuardAI>(FindObjectsInactive.Include)) sb.AppendLine($"경비 {g.name} {g.transform.position:F1}");
            System.IO.File.WriteAllText("Captures/scene_dump.txt", sb.ToString());
            Debug.Log("[ShadowProtocol] 씬 조사 기록: Captures/scene_dump.txt");
        }
    }
}

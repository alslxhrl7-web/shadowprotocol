using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>2026-12-15: 씬에서 켜져 있는 렌더러 중 Unity 기본 도형(Cube/Cylinder/Sphere/Capsule/Plane/Quad) 메시를 쓰는 것을
    /// 경로 두 단계 묶음별로 세어 Captures/census/placeholders.txt에 적는다(임시 모형 교체 목록용). 씬은 바꾸지 않는다.</summary>
    public static class ShadowProtocolPlaceholderCensus
    {
        static readonly HashSet<string> Prim = new HashSet<string> { "Cube", "Cylinder", "Sphere", "Capsule", "Plane", "Quad" };

        [MenuItem("ShadowProtocol/점검/임시 도형 목록")]
        public static void Run()
        {
            var groups = new Dictionary<string, (int n, float vol, Bounds b, List<string> ex)>();
            int total = 0, all = 0;
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                all++;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                string mn = mf.sharedMesh.name;
                bool prim = Prim.Contains(mn) || (mn.StartsWith("Prim") && mn.Length < 16);
                if (!prim) continue;
                total++;
                string path = Path2(mr.transform);
                var b = mr.bounds;
                float vol = b.size.x * b.size.y * b.size.z;
                if (!groups.TryGetValue(path, out var g)) g = (0, 0f, b, new List<string>());
                g.n++; g.vol += vol; g.b.Encapsulate(b);
                if (g.ex.Count < 6) g.ex.Add($"{mr.name}[{mn}] {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}");
                groups[path] = g;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"켜진 메시 렌더러 {all}개 중 기본 도형 {total}개, 묶음 {groups.Count}개 (부피 큰 순)");
            foreach (var kv in groups.OrderByDescending(k => k.Value.vol))
            {
                var g = kv.Value;
                sb.AppendLine($"{kv.Key}\t{g.n}개\t부피 {g.vol:0}\t중심 ({g.b.center.x:0},{g.b.center.y:0},{g.b.center.z:0}) 크기 ({g.b.size.x:0},{g.b.size.y:0},{g.b.size.z:0})\t예: {string.Join(" / ", g.ex)}");
            }
            Directory.CreateDirectory("Captures/census");
            File.WriteAllText("Captures/census/placeholders.txt", sb.ToString());
            Debug.Log($"[임시 도형 목록] 기본 도형 {total}개 / 묶음 {groups.Count}개 → Captures/census/placeholders.txt");
        }

        static string Path2(Transform t)
        {
            var parts = new List<string>();
            for (var p = t.parent; p != null; p = p.parent) parts.Insert(0, p.name);
            return parts.Count == 0 ? "(최상위)" : string.Join("/", parts.Take(3));
        }
    }
}
// 2026-12-15 20:55: 어셈블리 다시 불러오기 실패 뒤 다시 컴파일을 일으키려고 한 줄 덧붙임

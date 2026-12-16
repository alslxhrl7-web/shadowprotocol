using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-16 시작 화면 점검: 켜져 있는 큰 물체(가장 긴 변 4m 이상) 중 삼각형이 적은(면 하나에 삼각형 몇 개뿐인 상자 수준) 것을
    /// 경로·메시·재질과 함께 Captures/census/lowpoly.txt에 적는다. 씬은 바꾸지 않는다.
    /// </summary>
    public static class ShadowProtocolLowPolyCensus
    {
        [MenuItem("ShadowProtocol/점검/큰 상자 모형 목록")]
        public static void Run()
        {
            var rows = new List<(float size, string line)>();
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var b = mr.bounds;
                float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (big < 4f) continue;
                var m = mf.sharedMesh;
                int tris = m.isReadable ? m.triangles.Length / 3 : (int)m.GetIndexCount(0) / 3;
                for (int s = 1; s < m.subMeshCount; s++) tris += (int)m.GetIndexCount(s) / 3;
                float area = 2f * (b.size.x * b.size.y + b.size.y * b.size.z + b.size.x * b.size.z);
                float density = tris / Mathf.Max(area, 1f); // 겉넓이 1m²당 삼각형
                if (tris > 400 && density > 0.5f) continue;
                string mats = string.Join(",", mr.sharedMaterials.Where(x => x != null).Select(x => x.name).Distinct().Take(3));
                rows.Add((big, $"{Path(mr.transform)}\t삼각형 {tris}\t크기 {b.size.x:0}x{b.size.y:0}x{b.size.z:0}\t중심 ({b.center.x:0},{b.center.y:0},{b.center.z:0})\t메시 {m.name}\t재질 {mats}"));
            }
            var sb = new StringBuilder();
            sb.AppendLine($"큰 물체 중 삼각형이 적은 것 {rows.Count}개 (큰 순)");
            foreach (var r in rows.OrderByDescending(r => r.size)) sb.AppendLine(r.line);
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Captures", "census");
            Directory.CreateDirectory(dir);
            File.WriteAllText(System.IO.Path.Combine(dir, "lowpoly.txt"), sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[점검] 큰 상자 모형 {rows.Count}개 → Captures/census/lowpoly.txt");
        }

        static string Path(Transform t)
        {
            var parts = new List<string>();
            for (var p = t; p != null; p = p.parent) parts.Insert(0, p.name);
            return string.Join("/", parts);
        }
    }
}

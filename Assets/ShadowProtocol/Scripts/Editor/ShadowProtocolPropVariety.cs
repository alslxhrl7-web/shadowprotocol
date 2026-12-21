using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 상자 더미 섞기(2026-12-21 게임 전체 검사: 홀 파란 상자 더미가 같은 딱지 · 같은 방향으로 한 화면에 14개 넘게 되풀이).
    /// 원래 prop_bins 모델(팔레트 + 상자 12개 = 3줄 × 2열 × 2층)에서 상자를 하나씩 떼어 제자리에서 90도 단위로 돌리고
    /// 조금씩 밀고, 파랑 · 회색 · 초록 칠을 섞은 더미 세 가지를 Resources/PropVariety에 저장한다.
    /// 씬은 건드리지 않는다. 실행 때 PropVariety가 더미마다 하나를 고른다. 여러 번 돌려도 같다(우연값 고정).
    /// </summary>
    public static class ShadowProtocolPropVariety
    {
        const string Src = "Assets/ShadowProtocol/Models/Props/Prop_Bins.fbx", Mats = "Assets/ShadowProtocol/Models/PropVariety/", Res = "Assets/ShadowProtocol/Resources/PropVariety/";

        [MenuItem("ShadowProtocol/Prop Variety")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory(Res);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var baseMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ShadowProtocol/Models/Props/Materials/Prop_Bins.mat");
            var mats = new[] { baseMat, Recolor(baseMat, "bins_grey"), Recolor(baseMat, "bins_green") };
            var mesh = AssetDatabase.LoadAllAssetsAtPath(Src).OfType<Mesh>().First(m => m.name == "prop_bins");

            var v = mesh.vertices; var n = mesh.normals; var t = mesh.tangents; var uv = mesh.uv; var tri = mesh.triangles;
            // 같은 자리 꼭짓점을 하나로 묶어(이음매에서 꼭짓점이 갈라져 있다) 붙은 조각끼리 모은다
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var k = Vector3Int.RoundToInt(v[i] * 2000f);
                if (weld.TryGetValue(k, out int j)) Join(i, j); else weld[k] = i;
            }
            for (int i = 0; i < tri.Length; i += 3) { Join(tri[i], tri[i + 1]); Join(tri[i], tri[i + 2]); }

            // 조각 → 상자 칸(열 · 줄 · 층). 상자가 아닌 것(팔레트)은 -1
            var compBox = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++) { int c = Find(i); if (compBox.TryGetValue(c, out var b)) { b.Encapsulate(v[i]); compBox[c] = b; } else compBox[c] = new Bounds(v[i], Vector3.zero); }
            var cell = new Dictionary<int, int>(); var cellCenter = new Dictionary<int, Vector3>();
            foreach (var kv in compBox)
            {
                var b = kv.Value; bool bin = b.size.x > 0.4f && b.size.x < 0.5f && b.size.y > 0.4f && b.size.y < 0.5f && b.min.z > 0.1f;
                if (!bin) { cell[kv.Key] = -1; continue; }
                int cx = Mathf.RoundToInt(b.center.x / 0.484f), cy = Mathf.RoundToInt(b.center.y / 0.477f), cz = b.center.z < 0.55f ? 0 : 1;
                int id = (cx + 2) * 100 + (cy + 2) * 10 + cz; cell[kv.Key] = id;
                if (b.size.z > 0.3f) cellCenter[id] = b.center; // 몸통 가운데를 돌리는 축으로
            }
            Debug.Log($"[상자 섞기] 조각 {compBox.Count}개, 상자 칸 {cellCenter.Count}개");

            var recipes = new[] { ("Bins_A", 11, new[] { .62f, .30f, .08f }), ("Bins_B", 23, new[] { .30f, .55f, .15f }), ("Bins_C", 37, new[] { .40f, .25f, .35f }) };
            foreach (var (name, seed, w) in recipes)
            {
                var rng = new System.Random(seed);
                var rot = new Dictionary<int, Quaternion>(); var off = new Dictionary<int, Vector3>(); var pick = new Dictionary<int, int>();
                foreach (var id in cellCenter.Keys.OrderBy(x => x))
                {
                    float yaw = 90f * rng.Next(4) + (float)(rng.NextDouble() * 6.0 - 3.0);
                    rot[id] = Quaternion.AngleAxis(yaw, Vector3.forward); // 모델 안에서 위 = +Z
                    off[id] = new Vector3((float)(rng.NextDouble() - .5) * 0.024f, (float)(rng.NextDouble() - .5) * 0.024f, 0f);
                    double r = rng.NextDouble(); pick[id] = r < w[0] ? 0 : r < w[0] + w[1] ? 1 : 2;
                }
                var nv = new Vector3[v.Length]; var nn = new Vector3[v.Length]; var nt = new Vector4[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    int id = cell[Find(i)];
                    if (id < 0 || !cellCenter.ContainsKey(id)) { nv[i] = v[i]; nn[i] = n[i]; nt[i] = t[i]; continue; }
                    var c = cellCenter[id]; var q = rot[id]; var p = new Vector3(c.x, c.y, 0f);
                    nv[i] = p + q * (v[i] - p) + off[id]; nn[i] = q * n[i]; var tt = q * (Vector3)t[i]; nt[i] = new Vector4(tt.x, tt.y, tt.z, t[i].w);
                }
                var subs = new List<int>[3] { new List<int>(), new List<int>(), new List<int>() };
                for (int i = 0; i < tri.Length; i += 3)
                {
                    int id = cell[Find(tri[i])]; int s = id < 0 || !pick.ContainsKey(id) ? 0 : pick[id];
                    subs[s].Add(tri[i]); subs[s].Add(tri[i + 1]); subs[s].Add(tri[i + 2]);
                }
                string path = Res + name + ".asset";
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (m == null) { m = new Mesh(); AssetDatabase.CreateAsset(m, path); }
                m.Clear(); m.name = name; m.vertices = nv; m.normals = nn; m.tangents = nt; m.uv = uv; m.subMeshCount = 3;
                for (int s = 0; s < 3; s++) m.SetTriangles(subs[s], s);
                m.RecalculateBounds(); EditorUtility.SetDirty(m);
                Debug.Log($"[상자 섞기] {name}: 파랑 {pick.Values.Count(x => x == 0)} · 회색 {pick.Values.Count(x => x == 1)} · 초록 {pick.Values.Count(x => x == 2)}, 범위 {m.bounds.size}");
            }
            // 실행 때 쓰는 재질 목록(순서 = 덩어리 번호)
            var set = AssetDatabase.LoadAssetAtPath<PropVarietySet>(Res + "BinsSet.asset");
            if (set == null) { set = ScriptableObject.CreateInstance<PropVarietySet>(); AssetDatabase.CreateAsset(set, Res + "BinsSet.asset"); }
            set.meshes = recipes.Select(r => AssetDatabase.LoadAssetAtPath<Mesh>(Res + r.Item1 + ".asset")).ToArray();
            set.materials = mats; EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
        }

        // ---------------- 선반 화물 (2026-12-21 재검사 16번: G07 선반에 같은 포장 화물 6~9개) ----------------
        const string ShelfSrc = "Assets/ShadowProtocol/Models/Props/Prop_Shelf.fbx";

        static int[] Components(Vector3[] v, int[] tri, out int count)
        {
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 2000f); if (weld.TryGetValue(k, out int j)) Join(i, j); else weld[k] = i; }
            for (int i = 0; i < tri.Length; i += 3) { Join(tri[i], tri[i + 1]); Join(tri[i], tri[i + 2]); }
            var ids = new Dictionary<int, int>(); var o = new int[v.Length];
            for (int i = 0; i < v.Length; i++) { int r = Find(i); if (!ids.TryGetValue(r, out int c)) ids[r] = c = ids.Count; o[i] = c; }
            count = ids.Count; return o;
        }

        [MenuItem("ShadowProtocol/Prop Variety Shelf Probe")]
        public static void ProbeShelf()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(ShelfSrc).OfType<Mesh>())
            {
                var v = mesh.vertices; var tri = mesh.triangles;
                var comp = Components(v, tri, out int n);
                var bb = new Bounds[n]; var has = new bool[n]; var tc = new int[n];
                for (int i = 0; i < v.Length; i++) { int c = comp[i]; if (!has[c]) { bb[c] = new Bounds(v[i], Vector3.zero); has[c] = true; } else bb[c].Encapsulate(v[i]); }
                for (int i = 0; i < tri.Length; i += 3) tc[comp[tri[i]]]++;
                sb.AppendLine($"메시 {mesh.name}: 꼭짓점 {v.Length}, 삼각형 {tri.Length / 3}, 서브메시 {mesh.subMeshCount}, 범위 {mesh.bounds.center} 크기 {mesh.bounds.size}, 조각 {n}");
                var groups = Enumerable.Range(0, n).GroupBy(c => $"{bb[c].size.x:0.00}x{bb[c].size.y:0.00}x{bb[c].size.z:0.00}").OrderByDescending(g => g.Count());
                foreach (var g in groups.Take(30)) sb.AppendLine($"  크기 {g.Key} × {g.Count()}개, 삼각형 {tc[g.First()]}, 예: 가운데 {bb[g.First()].center}");
            }
            File.WriteAllText("Captures/shelf_probe.txt", sb.ToString());
            Debug.Log("[선반 조사] Captures/shelf_probe.txt");
        }

        [MenuItem("ShadowProtocol/Prop Variety Shelf")]
        public static void BuildShelf()
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory(Res);
            var baseMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ShadowProtocol/Models/Props/Materials/Prop_Shelf.mat");
            var mats = new[] { baseMat, Tint(baseMat, "shelf_kraft", new Color(1f, 0.84f, 0.62f)), Tint(baseMat, "shelf_wrapgrey", new Color(0.66f, 0.70f, 0.76f)) };
            var mesh = AssetDatabase.LoadAllAssetsAtPath(ShelfSrc).OfType<Mesh>().First(m => m.name == "prop_shelf");
            var v = mesh.vertices; var n = mesh.normals; var t = mesh.tangents; var uv = mesh.uv; var tri = mesh.triangles;
            var comp = Components(v, tri, out int nc);
            var bb = new Bounds[nc]; var has = new bool[nc];
            for (int i = 0; i < v.Length; i++) { int c = comp[i]; if (!has[c]) { bb[c] = new Bounds(v[i], Vector3.zero); has[c] = true; } else bb[c].Encapsulate(v[i]); }
            // 화물 = 가로 · 세로 0.6m 넘고 높이 0.4~1.1m인 덩어리(기둥 · 보 · 선반판 · 팔레트는 얇아서 빠진다). 모델 안에서 위 = +Z
            var cargo = Enumerable.Range(0, nc).Where(c => bb[c].size.x > 0.6f && bb[c].size.y > 0.6f && bb[c].size.z > 0.4f && bb[c].size.z < 1.1f).ToList();
            Debug.Log($"[선반 섞기] 조각 {nc}개 가운데 화물 {cargo.Count}개");
            // 2026-12-21(검사 3차 16번: 가까운 선반 한 채에 같은 줄무늬 포장이 같은 방향으로 7개) → 원래색 비율을 낮추고 높이도 섞는다
            var recipes = new[] { ("Shelf_A", 8, new[] { .30f, .38f, .32f }, 0.10f), ("Shelf_B", 17, new[] { .25f, .35f, .40f }, 0.16f), ("Shelf_C", 29, new[] { .33f, .34f, .33f }, 0.10f) };
            foreach (var (name, seed, w, empty) in recipes)
            {
                var rng = new System.Random(seed);
                var rot = new Dictionary<int, Quaternion>(); var off = new Dictionary<int, Vector3>(); var pick = new Dictionary<int, int>(); var drop = new HashSet<int>(); var squash = new Dictionary<int, float>();
                foreach (var c in cargo)
                {
                    bool square = Mathf.Abs(bb[c].size.x - bb[c].size.y) < 0.12f;
                    float yaw = (square ? 90f * rng.Next(4) : 180f * rng.Next(2)) + (float)(rng.NextDouble() * 5.0 - 2.5);
                    rot[c] = Quaternion.AngleAxis(yaw, Vector3.forward);
                    off[c] = new Vector3((float)(rng.NextDouble() - .5) * 0.05f, (float)(rng.NextDouble() - .5) * 0.04f, 0f);
                    double r = rng.NextDouble(); pick[c] = r < w[0] ? 0 : r < w[0] + w[1] ? 1 : 2;
                    if (rng.NextDouble() < empty) drop.Add(c);
                    double h = rng.NextDouble(); squash[c] = h < 0.5 ? 1f : h < 0.78 ? 0.78f : 0.6f; // 화물 높이: 원래 · 낮게 · 더 낮게(바닥은 그대로)
                }
                var nv = new Vector3[v.Length]; var nn = new Vector3[v.Length]; var nt = new Vector4[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    int c = comp[i];
                    if (!rot.ContainsKey(c)) { nv[i] = v[i]; nn[i] = n[i]; nt[i] = t[i]; continue; }
                    var p = new Vector3(bb[c].center.x, bb[c].center.y, 0f); var q = rot[c];
                    nv[i] = p + q * (v[i] - p) + off[c]; float z0 = bb[c].min.z; nv[i].z = z0 + (nv[i].z - z0) * squash[c]; nn[i] = q * n[i]; var tt = q * (Vector3)t[i]; nt[i] = new Vector4(tt.x, tt.y, tt.z, t[i].w);
                }
                var subs = new List<int>[3] { new List<int>(), new List<int>(), new List<int>() };
                for (int i = 0; i < tri.Length; i += 3)
                {
                    int c = comp[tri[i]]; if (drop.Contains(c)) continue;
                    int k = pick.TryGetValue(c, out int pk) ? pk : 0;
                    subs[k].Add(tri[i]); subs[k].Add(tri[i + 1]); subs[k].Add(tri[i + 2]);
                }
                string path = Res + name + ".asset";
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (m == null) { m = new Mesh(); AssetDatabase.CreateAsset(m, path); }
                m.Clear(); m.name = name; m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; m.vertices = nv; m.normals = nn; m.tangents = nt; m.uv = uv; m.subMeshCount = 3;
                for (int k = 0; k < 3; k++) m.SetTriangles(subs[k], k);
                m.RecalculateBounds(); EditorUtility.SetDirty(m);
                Debug.Log($"[선반 섞기] {name}: 원래색 {pick.Values.Count(x => x == 0)} · 갈색 {pick.Values.Count(x => x == 1)} · 회색 포장 {pick.Values.Count(x => x == 2)}, 빈 칸 {drop.Count}, 낮춤 {squash.Values.Count(x => x < 1f)}");
            }
            var set = AssetDatabase.LoadAssetAtPath<PropVarietySet>(Res + "ShelfSet.asset");
            if (set == null) { set = ScriptableObject.CreateInstance<PropVarietySet>(); AssetDatabase.CreateAsset(set, Res + "ShelfSet.asset"); }
            set.meshes = recipes.Select(r => AssetDatabase.LoadAssetAtPath<Mesh>(Res + r.Item1 + ".asset")).ToArray();
            set.materials = mats; EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
        }

        static Material Tint(Material src, string name, Color tint)
        {
            string p = Mats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, p); }
            else m.CopyPropertiesFromMaterial(src);
            var c = src.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a));
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
            return m;
        }

        static Material Recolor(Material src, string tex)
        {
            string p = Mats + tex + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, p); }
            else m.CopyPropertiesFromMaterial(src);
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Mats + tex + ".png"));
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
            return m;
        }
    }
}

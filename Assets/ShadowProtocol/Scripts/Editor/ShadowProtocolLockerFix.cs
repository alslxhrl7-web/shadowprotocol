using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-13 사용자 사진(경비실 사물함): 셋째 문 가운데(높이 0.55~1.3m)에 VARCO 생성 메시의 주름이 튀어나와(최대 2.6cm, 법선 15~50° 기울어짐)
    /// 어두운 방에서 소용돌이 같은 반사가 생겼다. FBX를 다시 내보내면 축 · 크기 · 재질 이름이 바뀔 수 있어, 원본 메시를 복사해 그 부분만 문 평면으로 펴고
    /// 법선을 문 정면으로 맞춘 사본(SP2_lockers_fixed.asset)을 만들어 씬의 사물함(MeshFilter · MeshCollider)에 바꿔 끼운다. 원본 FBX는 그대로.
    /// 질감 쪽 같은 자리의 찌그러짐 무늬(노멀 · 색)와 광택은 lockers_normal.png · base_color.png · SP2_lockers.mat에서 따로 고쳤다.
    /// </summary>
    public static class ShadowProtocolLockerFix
    {
        const string FbxPath = "Assets/ShadowProtocol/Models/SP2/SP2_lockers.fbx";
        const string OutPath = "Assets/ShadowProtocol/Models/SP2/SP2_lockers_fixed.asset";
        const string ScenePath = "Assets/Scenes/ShadowProtocol_Demo.unity";

        [MenuItem("ShadowProtocol/Fix Locker Dent")]
        public static void FixDent()
        {
            Mesh src = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(FbxPath)) if (o is Mesh m) { src = m; break; }
            if (src == null) { Debug.LogError("[LockerFix] 원본 메시 없음"); return; }
            var v = src.vertices; var n = src.normals;
            var b = src.bounds;
            // 축 찾기: 가장 긴 축 = 높이(1.85m), 가장 짧은 축 = 깊이(0.59m), 나머지 = 폭(1.61m)
            Vector3 ext = b.size;
            int hA = 0, dA = 0;
            for (int i = 1; i < 3; i++) { if (ext[i] > ext[hA]) hA = i; if (ext[i] < ext[dA]) dA = i; }
            int wA = 3 - hA - dA;
            float hMin = b.min[hA], hMax = b.max[hA];
            float hScale = (hMax - hMin) / 1.847f; // 블렌더에서 잰 높이 1.847m 기준 배율(단위가 달라도 맞게)
            // 앞면(문 쪽) = 깊이 방향으로 정점이 더 많은 쪽
            float dMid = b.center[dA];
            int front = 0, back = 0;
            foreach (var p in v) { if (p[dA] < dMid - 0.2f * hScale) front--; else if (p[dA] > dMid + 0.2f * hScale) back++; }
            float fs = -front > back ? -1f : 1f; // 앞면 쪽 부호
            // 문 평면 깊이: 앞면 정점 깊이의 최빈값
            var hist = new Dictionary<int, int>();
            foreach (var p in v) { float d = p[dA] * fs; if (d > 0.2f * hScale) { int k = Mathf.RoundToInt(d / (0.0005f * hScale)); hist[k] = hist.TryGetValue(k, out int c) ? c + 1 : 1; } }
            int best = 0, bc = 0; foreach (var kv in hist) if (kv.Value > bc) { bc = kv.Value; best = kv.Key; }
            float plane = best * 0.0005f * hScale;
            // 폭 부호: 주름 쪽 = 문 평면 위 정점 법선이 5~60° 기울어진 것이 많은 쪽(높이 0.8~1.2m, 폭 0.15~0.4m).
            // 처음엔 "평면보다 1.2cm 넘게 튀어나온 정점"으로 골랐는데 옆 문 자물쇠(3.5cm)를 잡아 반대쪽을 폈다(Unity가 FBX를 좌우 뒤집어 가져옴).
            System.Func<Vector3, float> H = p => (p[hA] - hMin) / hScale;
            Vector3 frontN = Vector3.zero; frontN[dA] = fs;
            int pos = 0, neg = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i];
                float h = H(p), d = p[dA] * fs, w = p[wA] / hScale;
                if (h < 0.8f || h > 1.2f || Mathf.Abs(d - plane) > 0.003f * hScale) continue;
                float ang = Vector3.Angle(n[i], frontN);
                if (ang < 5f || ang > 60f) continue;
                if (w > 0.15f && w < 0.4f) pos++; else if (w < -0.15f && w > -0.4f) neg++;
            }
            float ws = pos >= neg ? 1f : -1f;

            var dst = Object.Instantiate(src);
            dst.name = "SP2_lockers_fixed";
            var nv = dst.vertices; var nn = dst.normals;
            int moved = 0, turned = 0;
            for (int i = 0; i < nv.Length; i++)
            {
                var p = nv[i];
                float h = H(p), d = p[dA] * fs, w = p[wA] * ws / hScale;
                if (d < 0.2f * hScale || w < 0.10f || w > 0.385f || h < 0.55f || h > 1.35f) continue;
                if (d - plane > 0.03f * hScale) continue; // 자물쇠 · 손잡이(3.5cm 넘게 튀어나옴)는 그대로
                if (Mathf.Abs(d - plane) > 0.0005f * hScale) { p[dA] = plane * fs; nv[i] = p; moved++; }
                if (Vector3.Angle(nn[i], frontN) > 0.5f) { nn[i] = frontN; turned++; }
            }
            dst.vertices = nv; dst.normals = nn;
            // 진단: 앞면(평면 ±3mm) 정점의 법선 기울기 최대값 격자(폭 16칸 × 높이 18칸, 고친 뒤)
            var sb = new System.Text.StringBuilder("[LockerFix] 고친 뒤 앞면 법선 기울기(°) 격자, 위가 높은 쪽\n");
            var grid = new float[16, 18];
            for (int i = 0; i < nv.Length; i++)
            {
                var p = nv[i]; float d = p[dA] * fs;
                if (Mathf.Abs(d - plane) > 0.003f * hScale) continue;
                int ix = Mathf.Clamp((int)((p[wA] * ws / hScale + 0.81f) / 1.62f * 16f), 0, 15), iz = Mathf.Clamp((int)(H(p) / 1.85f * 18f), 0, 17);
                grid[ix, iz] = Mathf.Max(grid[ix, iz], Vector3.Angle(nn[i], frontN));
            }
            for (int iz = 17; iz >= 0; iz--) { sb.Append($"h{iz,2} "); for (int ix = 0; ix < 16; ix++) sb.Append($"{grid[ix, iz],4:0}"); sb.Append('\n'); }
            Debug.Log(sb.ToString());
            dst.RecalculateBounds();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(OutPath);
            if (existing != null) { EditorUtility.CopySerialized(dst, existing); existing.name = "SP2_lockers_fixed"; EditorUtility.SetDirty(existing); } // GUID 유지(씬 연결이 끊기지 않게)
            else AssetDatabase.CreateAsset(dst, OutPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LockerFix] 축 높이{hA} 깊이{dA} 폭{wA} 앞면 부호 {fs} 폭 부호 {ws}(주름 +{pos}/-{neg}) 문 평면 {plane:0.0000} · 정점 편 {moved} · 법선 맞춤 {turned} → {OutPath}");

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var fixedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(OutPath);
            int mf = 0, mc = 0;
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
                if (f.sharedMesh == src || (f.sharedMesh == null && InLockers(f.transform))) { Undo.RecordObject(f, "locker fix"); f.sharedMesh = fixedMesh; PrefabUtility.RecordPrefabInstancePropertyModifications(f); mf++; }
            foreach (var c in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include))
                if (c.sharedMesh == src || (c.sharedMesh == null && InLockers(c.transform))) { Undo.RecordObject(c, "locker fix"); c.sharedMesh = fixedMesh; PrefabUtility.RecordPrefabInstancePropertyModifications(c); mc++; }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[LockerFix] 씬 사물함 바꿔 끼움: MeshFilter {mf} · MeshCollider {mc}");
        }

        static bool InLockers(Transform t) { for (; t != null; t = t.parent) if (t.name.StartsWith("Lockers_")) return true; return false; }
    }
}

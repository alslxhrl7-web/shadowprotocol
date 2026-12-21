using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 검사 "판단 보류" 확인 도구(2026-12-21).
    /// ① Overlap: 두 인물의 스킨 메시를 지금 자세로 구워, 한쪽 꼭짓점이 다른 몸 안으로 얼마나 들어갔는지 잰다
    ///    (다른 몸의 가장 가까운 꼭짓점 법선 반대쪽이면 "안"). 위 · 네 옆에서 가까이 찍은 사진도 남긴다.
    /// ② East Wall 메뉴: 배경 사진 09_east_side의 파란 얼룩 자리로 광선을 쏴 맞은 물체 · 재질 · 근처 빛을 적는다.
    /// 결과: Captures/hold_probe/
    /// </summary>
    public static class ShadowProtocolHoldProbe
    {
        public static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "hold_probe");

        static List<(Vector3 p, Vector3 n)> Bake(Transform root)
        {
            var list = new List<(Vector3, Vector3)>();
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!s.enabled || !s.gameObject.activeInHierarchy || s.sharedMesh == null) continue;
                var m = new Mesh(); s.BakeMesh(m, true);
                var v = m.vertices; var n = m.normals; var M = Matrix4x4.TRS(s.transform.position, s.transform.rotation, Vector3.one); // 굽힐 때 크기를 이미 넣었다
                for (int i = 0; i < v.Length; i++) list.Add((M.MultiplyPoint3x4(v[i]), M.MultiplyVector(n.Length > i ? n[i] : Vector3.up).normalized));
                Object.DestroyImmediate(m);
            }
            return list;
        }

        /// <summary>a 몸의 꼭짓점이 b 몸 안으로 들어간 정도(cm)와 개수. 가까운 b 꼭짓점 하나를 기준으로 본 근사값</summary>
        public static string Overlap(string label, Transform a, Transform b)
        {
            if (a == null || b == null) return $"{label}: 인물 없음";
            var A = Bake(a); var B = Bake(b);
            if (A.Count == 0 || B.Count == 0) return $"{label}: 스킨 메시 없음 ({A.Count}/{B.Count})";
            const float cell = 0.03f;
            var grid = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < B.Count; i++)
            {
                var k = Vector3Int.FloorToInt(B[i].p / cell);
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(i);
            }
            int inside = 0, touch = 0; float deep = 0f, minD = 9f; Vector3 deepAt = Vector3.zero;
            foreach (var (p, _) in A)
            {
                var k0 = Vector3Int.FloorToInt(p / cell); float best = 9f; int bi = -1;
                for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) for (int z = -2; z <= 2; z++)
                    if (grid.TryGetValue(k0 + new Vector3Int(x, y, z), out var l))
                        foreach (var j in l) { float d = (B[j].p - p).sqrMagnitude; if (d < best) { best = d; bi = j; } }
                if (bi < 0) continue;
                float dist = Mathf.Sqrt(best); minD = Mathf.Min(minD, dist);
                float side = Vector3.Dot(p - B[bi].p, B[bi].n); // 음수 = b 겉면 안쪽
                if (side < -0.005f) { inside++; if (-side > deep) { deep = -side; deepAt = p; } }
                else if (dist < 0.01f) touch++;
            }
            // 검증: 격자를 쓰지 않고 꼭짓점을 솎아 직접 잰 가장 가까운 거리, 굽힌 몸 가운데와 뿌리 자리 차이(좌표가 맞는지)
            float brute = 9f; Vector3 ba = Vector3.zero, bb = Vector3.zero;
            for (int i = 0; i < A.Count; i += 7) for (int j = 0; j < B.Count; j += 7) { float d = (A[i].p - B[j].p).sqrMagnitude; if (d < brute) { brute = d; ba = A[i].p; bb = B[j].p; } }
            brute = Mathf.Sqrt(brute);
            Vector3 ca = Vector3.zero; foreach (var x in A) ca += x.p; ca /= A.Count;
            Vector3 cb = Vector3.zero; foreach (var x in B) cb += x.p; cb /= B.Count;
            string check = $" | 검증: 솎아 잰 가장 가까움 {brute * 100f:0.0}cm({NearBone(a, ba)}↔{NearBone(b, bb)}, 높이 {ba.y - a.position.y:0.00}m), 몸 가운데-뿌리 {(new Vector2(ca.x - a.position.x, ca.z - a.position.z)).magnitude:0.00}m/{(new Vector2(cb.x - b.position.x, cb.z - b.position.z)).magnitude:0.00}m";
            string where = inside > 0 ? $", 가장 깊은 곳 {deepAt.x:0.00},{deepAt.y:0.00},{deepAt.z:0.00}(높이 {deepAt.y - a.position.y:0.00}m) — {NearBone(a, deepAt)} / {NearBone(b, deepAt)}" : "";
            return $"{label}: {a.name} 꼭짓점 {A.Count}개 중 {b.name} 안 {inside}개, 최대 {deep * 100f:0.0}cm, 1cm 안 닿음 {touch}개, 가장 가까움 {minD * 100f:0.0}cm{where}{check}";
        }

        static string NearBone(Transform root, Vector3 p)
        {
            var bones = root.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(s => s.bones ?? new Transform[0]).Where(t => t != null).Distinct();
            var best = bones.OrderBy(t => (t.position - p).sqrMagnitude).FirstOrDefault();
            return best != null ? best.name : "?";
        }

        /// <summary>두 몸 사이 가운데를 위에서 1장, 둘레 낮은 높이에서 4장 찍는다(UI · 후처리 그대로, 시험용 임시 카메라)</summary>
        public static string Shots(string name, Vector3 center, float dist = 1.6f, float h = 0.6f)
        {
            Directory.CreateDirectory(Dir);
            var go = new GameObject("HoldProbeCam");
            var cam = go.AddComponent<Camera>(); cam.fieldOfView = 45f; cam.nearClipPlane = 0.03f;
            var main = Camera.main;
            if (main != null) { var hd = main.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>(); if (hd != null) { var h2 = go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>(); hd.CopyTo(h2); } }
            const int W = 1000, H = 1000;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var views = new (string, Vector3)[] { ("top", Vector3.up * 2.2f + Vector3.forward * 0.01f),
                ("n", new Vector3(0, h, dist)), ("e", new Vector3(dist, h, 0)), ("s", new Vector3(0, h, -dist)), ("w", new Vector3(-dist, h, 0)) };
            var sb = new StringBuilder();
            foreach (var (v, off) in views)
            {
                go.transform.position = center + off; go.transform.LookAt(center);
                for (int k = 0; k < 3; k++) cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
                var p = Path.Combine(Dir, $"{name}_{v}.jpg"); File.WriteAllBytes(p, tex.EncodeToJPG(90)); sb.Append(Path.GetFileName(p) + " ");
            }
            cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            return sb.ToString();
        }

        public static void Log(string line)
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(Path.Combine(Dir, "report.txt"), System.DateTime.Now.ToString("HH:mm:ss ") + line + "\n");
            Debug.Log("[판단 보류 확인] " + line);
        }

        // 배경 사진 09_east_side: 자리 (18,1.7,-16) → (0,3,10), 세로 시야 60, 1280×720. 파란 얼룩 가운데 ≈ (100, 270)
        [MenuItem("ShadowProtocol/Probe/East Wall")]
        public static void EastWall()
        {
            var go = new GameObject("RayCam"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 60f; cam.aspect = 16f / 9f;
            go.transform.position = new Vector3(18f, 1.7f, -16f); go.transform.LookAt(new Vector3(0f, 3f, 10f));
            foreach (var px in new[] { new Vector2(100, 270), new Vector2(30, 220), new Vector2(190, 320), new Vector2(150, 230) })
            {
                var ray = cam.ViewportPointToRay(new Vector3(px.x / 1280f, 1f - px.y / 720f, 0f));
                string hit = Physics.Raycast(ray, out var h, 200f) ? $"충돌체 {PathOf(h.collider.transform)} 거리 {h.distance:0.0} 자리 {h.point.x:0.0},{h.point.y:0.0},{h.point.z:0.0}" : "충돌체 없음";
                var rends = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                    .Where(r => r.enabled && r.bounds.IntersectRay(ray, out _))
                    .Select(r => { r.bounds.IntersectRay(ray, out float d); return (r, d); }).OrderBy(x => x.d).Take(4)
                    .Select(x => $"{PathOf(x.r.transform)}[{string.Join(",", x.r.sharedMaterials.Where(m => m).Select(m => m.name))}] {x.d:0.0}m");
                Log($"광선 {px}: {hit} | 겹치는 그리기 {string.Join(" ; ", rends)}");
                if (px == new Vector2(100, 270) && Physics.Raycast(ray, out var hh, 200f))
                {
                    foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled && l.type != LightType.Directional && (l.transform.position - hh.point).magnitude < 12f).OrderBy(l => (l.transform.position - hh.point).magnitude))
                        Log($"  가까운 빛 {PathOf(l.transform)} {l.type} 색 {l.color} 세기 {l.intensity:0.#} 범위 {l.range:0.#} 거리 {(l.transform.position - hh.point).magnitude:0.0}m");
                    foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && r.bounds.SqrDistance(hh.point) < 64f && r.sharedMaterials.Any(m => m && m.HasProperty("_EmissiveColor") && m.GetColor("_EmissiveColor").maxColorComponent > 0.05f)))
                        Log($"  가까운 빛나는 물건 {PathOf(r.transform)} [{string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name + " " + (m.HasProperty("_EmissiveColor") ? m.GetColor("_EmissiveColor").ToString() : "")))}]");
                }
            }
            // 같은 자리에서 천창 달빛 줄기를 켠 채 · 공기 산란만 끈 채 · 끈 채로 찍어 비교한다(씬 값은 바로 되돌린다)
            Directory.CreateDirectory(Dir);
            cam.targetTexture = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            var shafts = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => PathOf(l.transform).Contains("MoonShafts")).ToArray();
            void Shot(string n)
            {
                for (int k = 0; k < 6; k++) cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = cam.targetTexture;
                var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply(); RenderTexture.active = prev;
                File.WriteAllBytes(System.IO.Path.Combine(Dir, n), t.EncodeToJPG(92)); Object.DestroyImmediate(t);
            }
            Shot("east_shafts_on.jpg");
            var vols = shafts.Select(l => l.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>()).ToArray();
            var oldVol = vols.Select(h => h ? h.volumetricDimmer : 0f).ToArray();
            foreach (var h in vols) if (h) h.volumetricDimmer = 0f;
            Shot("east_shafts_novolume.jpg");
            for (int i = 0; i < vols.Length; i++) if (vols[i]) vols[i].volumetricDimmer = oldVol[i];
            foreach (var l in shafts) l.enabled = false;
            Shot("east_shafts_off.jpg");
            foreach (var l in shafts) l.enabled = true;
            Log($"달빛 줄기 {shafts.Length}개 켬 · 산란 끔 · 끔 사진 3장(east_shafts_*.jpg), 산란 세기 {string.Join(",", oldVol.Select(v => v.ToString("0.#")))}");
            var rt0 = cam.targetTexture; cam.targetTexture = null; Object.DestroyImmediate(rt0);
            Object.DestroyImmediate(go);
        }

        static string PathOf(Transform t) { var s = t.name; while (t.parent != null && s.Length < 90) { t = t.parent; s = t.name + "/" + s; } return s; }
    }
}

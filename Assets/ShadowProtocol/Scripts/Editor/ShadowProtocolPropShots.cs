using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 소품·힌트 사진(2026-12-14 사용자 "소품이나 힌트얻는거 보면 지금 대충만든게임 … 신경좀써").
    /// 플레이 중 장면의 퍼즐·힌트 물건(PuzzleInteractable, 던질 물건, 목표)과 큰 소품(SP2_·Prop_·Harbor 메시)을
    /// 가장 트인 수평 방향에서 눈높이로 한 장씩 찍어 Captures/props/에 저장한다. 같은 메시 소품은 하나만.
    /// </summary>
    public static class ShadowProtocolPropShots
    {
        public static string Run(int size = 640)
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "props");
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
            var targets = new List<(string name, Bounds b)>();
            var front = new Dictionary<string, Vector3>(); // 판 모양 퍼즐 물건: 앞면(+Z) 방향에서 찍는다
            foreach (var p in Object.FindObjectsByType<PuzzleInteractable>()) { string nm = "hint_" + p.GetType().Name + "_" + p.name; targets.Add((nm, BoundsOf(p.gameObject))); front[nm] = p.transform.forward; }
            foreach (var p in Object.FindObjectsByType<ThrowablePickup>().Take(3)) targets.Add(("pick_" + p.name, BoundsOf(p.gameObject)));
            foreach (var p in Object.FindObjectsByType<GoalZone>()) targets.Add(("goal_" + p.name, BoundsOf(p.gameObject)));
            // 2026-12-14 Blender로 바꾼 배경 소품(Model·LadderModel 자식)
            foreach (var t in Object.FindObjectsByType<Transform>())
                if ((t.name == "Model" || t.name == "LadderModel") && t.parent != null && t.GetComponentInParent<PuzzleInteractable>() == null)
                {
                    string nm = "model_" + t.parent.name + (t.name == "LadderModel" ? "_Ladder" : "");
                    targets.Add((nm, BoundsOf(t.gameObject)));
                    if (t.parent.name == "ArgosScreen") front[nm] = t.forward; // 벽 화면: 정면에서
                }
            var seenMesh = new HashSet<string>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>())
            {
                var m = mf.sharedMesh; if (m == null) continue;
                string n = m.name;
                if (!(n.StartsWith("SP2_") || n.StartsWith("Prop_") || n.ToLower().Contains("harbor") || n.ToLower().Contains("pier"))) continue;
                if (!seenMesh.Add(n)) continue;
                var r = mf.GetComponent<Renderer>(); if (r == null || !r.enabled) continue;
                targets.Add(("prop_" + n, r.bounds));
            }
            var go = new GameObject("PropShotCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 45f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
            var rt = new RenderTexture(size, size * 3 / 4, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            var sb = new System.Text.StringBuilder();
            int i = 0;
            foreach (var (name, b) in targets)
            {
                float rad = Mathf.Clamp(b.extents.magnitude, 0.15f, 6f);
                float dist = Mathf.Clamp(rad / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.25f, 0.8f, 14f);
                Vector3 aim = b.center;
                float eye = Mathf.Max(aim.y, b.min.y + 1.0f);
                // 가장 트인 방향(8방향, 벽에 막히지 않은 거리)
                Vector3 best = Vector3.forward; float bestClear = -1f;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 d = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                    Vector3 from = new Vector3(aim.x, eye, aim.z) + d * (rad * 0.6f + 0.05f);
                    float clear = Physics.Raycast(from, d, out var hit, dist + 1f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : dist + 1f;
                    if (clear > bestClear) { bestClear = clear; best = d; }
                }
                float use = Mathf.Min(dist, bestClear + rad * 0.6f - 0.1f);
                go.transform.position = new Vector3(aim.x, eye + 0.25f, aim.z) + best * Mathf.Max(0.6f, use);
                if (front.TryGetValue(name, out var fw)) // 판 모양: 앞면 정면에서 조금 위
                {
                    fw.y = 0f; fw.Normalize();
                    float fd = Mathf.Clamp(rad * 2.6f, 0.55f, 3f);
                    go.transform.position = aim + fw * fd + Vector3.up * fd * 0.12f;
                    use = fd;
                }
                go.transform.LookAt(aim);
                for (int w = 0; w < 3; w++) cam.Render(); // 노출 맞추기
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                string safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
                File.WriteAllBytes(Path.Combine(dir, $"{i:00}_{safe}.png"), tex.EncodeToPNG());
                sb.AppendLine($"{i:00} {name} 위치 {aim} 크기 {b.size} 거리 {use:0.0}");
                i++;
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            File.WriteAllText(Path.Combine(dir, "list.txt"), sb.ToString());
            return $"소품 사진 {i}장\n" + sb;
        }

        static Bounds BoundsOf(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.one * 0.4f);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
    }
}

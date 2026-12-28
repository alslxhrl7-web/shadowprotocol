using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>경비 양손을 사람 손 모델로 바꾸는 도구(Tools/PistolGrip/human_*.py). Dump = 지금 몸의 손 · 팔뚝 자료 내기</summary>
    public static class ShadowProtocolGuardHands
    {
        static string F(float x) => x.ToString("F6", CultureInfo.InvariantCulture);
        static string Short(string s) => s.Substring(s.LastIndexOf(':') + 1);

        [MenuItem("ShadowProtocol/Guard Hand Dump")]
        public static void Dump()
        {
            foreach (var name in new[] { "heavyguard_v2", "supervisor_v2" })
            {
                var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ShadowProtocol/Models/CharactersFinal/{name}_final.fbx");
                var sb = new StringBuilder("{");
                foreach (var smr in fbx.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = smr.sharedMesh; var bn = System.Array.ConvertAll(smr.bones, b => Short(b.name)); if (System.Array.IndexOf(bn, "LeftHand") < 0) continue;
                    var bp = m.bindposes; var vs = m.vertices; var ns = m.normals; var uv = m.uv; var w = m.boneWeights; float sc = smr.transform.lossyScale.x;
                    sb.Append($"\"mesh\":\"{m.name}\",\"verts\":{vs.Length},\"tris\":{m.triangles.Length / 3},\"scale\":{F(sc)},\"boneNames\":[\"{string.Join("\",\"", bn)}\"]");
                    foreach (var side in new[] { "Left", "Right" })
                    {
                        int ih = System.Array.IndexOf(bn, side + "Hand"); Matrix4x4 hb = bp[ih].inverse; var fr = Matrix4x4.TRS(hb.GetColumn(3), hb.rotation, Vector3.one / sc).inverse; // 메시 → 손 뼈 기준 m
                        sb.Append($",\"{side}\":{{\"bones\":{{"); bool first = true;
                        for (int i = 0; i < bn.Length; i++)
                        {
                            if (!bn[i].StartsWith(side + "Hand") && bn[i] != side + "ForeArm") continue;
                            var B = bp[i].inverse; Vector3 p = fr.MultiplyPoint3x4(B.GetColumn(3)); var q = Quaternion.Inverse(hb.rotation) * B.rotation;
                            sb.Append($"{(first ? "" : ",")}\"{bn[i]}\":[{F(p.x)},{F(p.y)},{F(p.z)},{F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)}]"); first = false;
                        }
                        var ix = new List<int>(); var map = new Dictionary<int, int>(); var P = new List<string>(); var W = new List<string>();
                        for (int i = 0; i < vs.Length; i++)
                        {
                            Vector3 p = fr.MultiplyPoint3x4(vs[i]); if (p.magnitude > 0.36f) continue; Vector3 n = (Quaternion.Inverse(hb.rotation) * ns[i]).normalized;
                            map[i] = ix.Count; ix.Add(i); P.Add($"[{F(p.x)},{F(p.y)},{F(p.z)},{F(n.x)},{F(n.y)},{F(n.z)},{F(uv[i].x)},{F(uv[i].y)}]"); var b = w[i];
                            W.Add($"[{b.boneIndex0},{F(b.weight0)},{b.boneIndex1},{F(b.weight1)},{b.boneIndex2},{F(b.weight2)},{b.boneIndex3},{F(b.weight3)}]");
                        }
                        var T = new List<string>();
                        for (int s = 0; s < m.subMeshCount; s++) { var t = m.GetTriangles(s); for (int i = 0; i < t.Length; i += 3) if (map.ContainsKey(t[i]) && map.ContainsKey(t[i + 1]) && map.ContainsKey(t[i + 2])) T.Add($"[{map[t[i]]},{map[t[i + 1]]},{map[t[i + 2]]},{s},{i}]"); }
                        sb.Append($"}},\"idx\":[{string.Join(",", ix)}],\"v\":[{string.Join(",", P)}],\"w\":[{string.Join(",", W)}],\"t\":[{string.Join(",", T)}]}}");
                        Debug.Log($"[손] {name} {side}: 정점 {ix.Count}, 삼각형 {T.Count}, 메시 배율 {sc}");
                    }
                }
                System.IO.File.WriteAllText($"Tools/PistolGrip/body_{name}.json", sb.Append("}").ToString());
            }
        }

        // ---------------- 새 손 붙이기 ----------------
        // human_fit.py(모양 · 가중치) · final.py(총 쥔 모양 보정)가 낸 양손 자료. 자리는 손 뼈 기준 m
        [System.Serializable] class Side { public float[] v, n, uv, bw, dv, dn, joints, ax, mid1; public int[] f, bi, cut; public float t0; }
        [System.Serializable] class Data { public Side Left, Right; }
        const string HandDir = "Assets/ShadowProtocol/Models/CharactersFinal/Hands/", Res = "Assets/ShadowProtocol/Resources/GuardGear/";
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        static Vector3 V(float[] a, int i) => new Vector3(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);

        /// <summary>몸 메시의 옛 손을 잘라 내고 새 손을 붙인 Resources/GuardGear/SP_Hand_메시이름.asset과 손 재질을 만든다. 원본 FBX는 그대로</summary>
        public static void Build()
        {
            Skin("skin", "SP_HandSkin_supervisor_v2"); Skin("glove", "SP_HandSkin_heavyguard_v2");
            foreach (var n in new[] { "heavyguard_v2", "supervisor_v2" }) Mesh(n);
        }

        static void Skin(string kind, string name)
        {
            foreach (var k in new[] { "color", "normal", "mask" })
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(HandDir + $"SP_Hand_{kind}_{k}.png"); if (ti == null) { Debug.LogError("[손] 텍스처 없음: " + kind + k); return; }
                ti.textureType = k == "normal" ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = k == "color"; ti.alphaSource = k == "mask" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None; ti.anisoLevel = 8; ti.maxTextureSize = 2048; ti.SaveAndReimport();
            }
            string p = Res + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(HandDir + $"SP_Hand_{kind}_color.png")); m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(HandDir + $"SP_Hand_{kind}_normal.png")); m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(HandDir + $"SP_Hand_{kind}_mask.png"));
            m.SetFloat("_NormalScale", 1.6f); m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 0f); m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f); m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
        }

        /// <summary>중무장 왼쪽 허리의 녹은 듯한 주머니 둘과 뿔을 새 주머니(kit.py) 속으로 밀어 넣어 감춘다. 치수는 kit.py의 pouch()와 같다(Blender 좌표)</summary>
        static void TuckPouches(List<Vector3> P, List<BoneWeight> W, int hips, Transform root, Transform mesh)
        {
            var M = root.worldToLocalMatrix * mesh.localToWorldMatrix; var I = M.inverse; int k = 0;
            for (int i = 0; i < P.Count; i++)
            {
                Vector3 q = M.MultiplyPoint3x4(P[i]); float x = -q.x, y = -q.z, z = q.y; bool hit = false, low = false;
                foreach (var (cx, cy, nx, ny, hw, z0, z1) in new[] { (0.2165f, -0.0580f, 0.8796f, -0.4758f, 0.0790f, 1.030f, 1.206f), (0.2120f, 0.1080f, 0.9326f, 0.3610f, 0.0660f, 1.078f, 1.222f) })
                {
                    float tx = -ny, ty = nx, u = (x - cx) * tx + (y - cy) * ty, d = (x - cx) * nx + (y - cy) * ny; bool horn = z > z1 - 0.012f && z < 1.31f && x > 0.1855f && y > -0.085f && y < 0.02f;
                    if (Mathf.Abs(u) > hw + 0.008f || d < -0.060f || z < z0 - 0.025f || (z > z1 + 0.004f && !horn)) continue; low = z < z1 + 0.004f;
                    u = Mathf.Clamp(u, -hw + 0.014f, hw - 0.014f); d = Mathf.Min(d, -0.014f); z = Mathf.Clamp(z, z0 + 0.014f, z1 - 0.016f); x = cx + tx * u + nx * d; y = cy + ty * u + ny * d; hit = true;
                }
                if (hit) { P[i] = I.MultiplyPoint3x4(new Vector3(-x, z, -y)); if (hips >= 0 && low) W[i] = new BoneWeight { boneIndex0 = hips, weight0 = 1f }; k++; /* 허벅지를 따라 주머니 밖으로 나오지 않게 새 주머니처럼 골반에 */ }
            }
            Debug.Log($"[권총] 옛 주머니 정점 {k}개를 새 주머니 속으로(골반 뼈 {hips})");
        }

        /// <summary>감독관형 소매 천이 팔꿈치를 굽힐 때 소맷단(kit.py)과 똑같이 움직이게 한다. 살은 그대로(몸 그림의 색으로 가른다)</summary>
        static void SmoothSleeve(List<Vector3> P, List<Vector2> U, List<BoneWeight> W, string[] bn, Transform root, Transform mesh)
        {
            var M = root.worldToLocalMatrix * mesh.localToWorldMatrix; int k = 0;
            for (int i = 0; i < P.Count; i++)
            {
                Vector3 q = M.MultiplyPoint3x4(P[i]); float x = Mathf.Abs(q.x); if (x < 0.35f || x > 0.50f || q.y < 1.2f) continue;
                string sd = q.x < 0f ? "Left" : "Right"; float f = GuardGear.SleeveBend(x); k++;
                W[i] = new BoneWeight { boneIndex0 = System.Array.IndexOf(bn, sd + "Arm"), weight0 = 1f - f, boneIndex1 = System.Array.IndexOf(bn, sd + "ForeArm"), weight1 = f };
            }
            Debug.Log($"[권총] 팔꿈치 정점 {k}개를 고르게 굽게");
        }

        /// <summary>감독관형 몸 정점을 새 조끼 · 벨트 · 무전기(kit.py) 밑으로 넣고 옷 면을 고른다. wear.py가 낸 표: 옛 자리 · 새 자리 · 법선(Blender 좌표) · 골반 고정</summary>
        static void MoveWear(string table, List<Vector3> P, List<Vector3> N, List<BoneWeight> W, int hips, Transform[] bones, Transform root, Transform mesh)
        {
            var M = root.worldToLocalMatrix * mesh.localToWorldMatrix; var I = M.inverse; var map = new Dictionary<Vector3Int, List<float[]>>(); const float C = 0.001f; int rows = 0, k = 0; var used = new HashSet<float[]>(); var at = new List<(int, float[])>();
            Vector3Int Key(Vector3 v) => new Vector3Int(Mathf.FloorToInt(v.x / C), Mathf.FloorToInt(v.y / C), Mathf.FloorToInt(v.z / C));
            foreach (var l in System.IO.File.ReadAllLines(table))
            {
                var f = System.Array.ConvertAll(l.Split(' '), x => float.Parse(x, CultureInfo.InvariantCulture)); var key = Key(new Vector3(-f[0], f[2], -f[1])); rows++;
                if (!map.TryGetValue(key, out var L)) map[key] = L = new List<float[]>(); L.Add(f);
            }
            for (int i = 0; i < P.Count; i++)
            {
                Vector3 q = M.MultiplyPoint3x4(P[i]); var c = Key(q); float[] best = null; float bd = 2.5e-7f; // 0.5mm
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                    if (map.TryGetValue(c + new Vector3Int(x, y, z), out var L)) foreach (var f in L) { float d = (new Vector3(-f[0], f[2], -f[1]) - q).sqrMagnitude; if (d < bd) { bd = d; best = f; } }
                if (best == null) continue; used.Add(best); k++;
                P[i] = I.MultiplyPoint3x4(new Vector3(-best[3], best[5], -best[4])); N[i] = I.MultiplyVector(new Vector3(-best[6], best[8], -best[7])).normalized;
                at.Add((i, best));
            }
            // 조끼 밑 살의 뼈 비율을 둘레 5cm 평균으로 고른다(옛 무전기 · 주머니 정점은 빼고). 조끼도 이 값을 따라가므로 서로 뚫지 않는다
            var gear = new HashSet<int>(); foreach (var (i, f) in at) if (f[10] > 0.5f) gear.Add(i); const float R = 0.025f; var cell = new Dictionary<Vector3Int, List<int>>(); var old = W.ToArray(); var pos = new Vector3[P.Count];
            Vector3Int Cell(Vector3 v) => new Vector3Int(Mathf.FloorToInt(v.x / R), Mathf.FloorToInt(v.y / R), Mathf.FloorToInt(v.z / R));
            for (int i = 0; i < P.Count; i++) { pos[i] = M.MultiplyPoint3x4(P[i]); if (gear.Contains(i)) continue; var c = Cell(pos[i]); if (!cell.TryGetValue(c, out var L)) cell[c] = L = new List<int>(); L.Add(i); }
            var sum = new Dictionary<int, float>(); var top = new List<int>();
            foreach (var (i, f) in at)
            {
                if (f[9] <= 0.01f) continue; sum.Clear(); var c = Cell(pos[i]); int r = f[10] > 0.5f ? 3 : 2;
                for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++) if (cell.TryGetValue(c + new Vector3Int(x, y, z), out var L)) foreach (int j in L) GuardGear.AddWeight(sum, old[j], Mathf.Exp(-(pos[j] - pos[i]).sqrMagnitude / (0.030f * 0.030f)));
                if (sum.Count == 0) { if (hips >= 0) W[i] = new BoneWeight { boneIndex0 = hips, weight0 = 1f }; continue; }
                GuardGear.NoArms(sum, bones, pos[i].y); float t = 0f; foreach (var v in sum.Values) t += v; foreach (int k2 in new List<int>(sum.Keys)) sum[k2] *= f[9] / t; if (f[9] < 1f) GuardGear.AddWeight(sum, old[i], 1f - f[9]); W[i] = GuardGear.TopWeights(sum, top);
            }
            Debug.Log($"[권총] 옷 다듬기: 표 {rows}줄 중 {used.Count}줄 맞음, 정점 {k}개 옮김");
        }

        static void Mesh(string name)
        {
            string json = "Tools/PistolGrip/hand_" + name + ".json"; if (!System.IO.File.Exists(json)) { Debug.LogError("[손] 자료 없음: " + json); return; }
            var D = JsonUtility.FromJson<Data>(System.IO.File.ReadAllText(json)); var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ShadowProtocol/Models/CharactersFinal/{name}_final.fbx");
            foreach (var smr in fbx.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var src = smr.sharedMesh; var bn = System.Array.ConvertAll(smr.bones, b => Short(b.name)); if (System.Array.IndexOf(bn, "LeftHand") < 0) continue;
                var bp = src.bindposes; var P = new List<Vector3>(src.vertices); var N = new List<Vector3>(src.normals); var T = new List<Vector4>(src.tangents); var U = new List<Vector2>(src.uv); var W = new List<BoneWeight>(src.boneWeights);
                var tris = new List<int>[src.subMeshCount]; for (int s = 0; s < tris.Length; s++) tris[s] = new List<int>(src.GetTriangles(s)); int cut = 0, clip = 0, n0 = P.Count; if (name.StartsWith("heavy")) { MoveWear("Tools/PistolGrip/heavy_move.txt", P, N, W, System.Array.IndexOf(bn, "Hips"), smr.bones, fbx.transform, smr.transform); TuckPouches(P, W, System.Array.IndexOf(bn, "Hips"), fbx.transform, smr.transform); } else { MoveWear("Tools/PistolGrip/wear_move.txt", P, N, W, System.Array.IndexOf(bn, "Hips"), smr.bones, fbx.transform, smr.transform); SmoothSleeve(P, U, W, bn, fbx.transform, smr.transform); }
                var hand = new List<int>(); var DV = new Dictionary<int, Vector3>(); var DN = new Dictionary<int, Vector3>(); int rightAt = 0; // 이 번호부터 오른손(받침 손 보정은 따로)
                foreach (var (side, S) in new[] { ("Left", D.Left), ("Right", D.Right) })
                {
                    int ih = System.Array.IndexOf(bn, side + "Hand"); Matrix4x4 hb = src.bindposes[ih].inverse; Vector3 hp = hb.GetColumn(3), mid = src.bindposes[System.Array.IndexOf(bn, side + "HandMiddle1")].inverse.GetColumn(3);
                    float sc = (mid - hp).magnitude / V(S.mid1, 0).magnitude; var M = Matrix4x4.TRS(hp, hb.rotation, Vector3.one * sc); if (Vector3.Distance(M.MultiplyPoint3x4(V(S.mid1, 0)), mid) > 0.002f * sc) { Debug.LogError($"[손] {name} {side}: 자료와 뼈가 안 맞음"); return; }
                    // 옛 손 삼각형 지우기: 잘리는 선에 걸친 것은 선까지만 남긴다
                    Vector3 ax = (hb.rotation * V(S.ax, 0)).normalized; float lim = S.t0 * sc; System.Func<int, float> h = i => Vector3.Dot(P[i] - hp, ax) - lim;
                    for (int c = 0; c < S.cut.Length; c += 3)
                    {
                        var L = tris[S.cut[c]]; int o = S.cut[c + 1], flag = S.cut[c + 2]; int a = L[o], b = L[o + 1], d = L[o + 2]; L[o] = L[o + 1] = L[o + 2] = 0; cut++; if (flag < 0) continue;
                        var poly = new List<int>(); var v3 = new[] { a, b, d };
                        for (int k = 0; k < 3; k++)
                        {
                            int i0 = v3[k], i1 = v3[(k + 1) % 3]; float h0 = h(i0), h1 = h(i1); if (h0 <= 0f) poly.Add(i0);
                            if ((h0 <= 0f) == (h1 <= 0f)) continue;
                            float u = h0 / (h0 - h1); P.Add(Vector3.Lerp(P[i0], P[i1], u)); N.Add(Vector3.Lerp(N[i0], N[i1], u).normalized); T.Add(T[i0]); U.Add(Vector2.Lerp(U[i0], U[i1], u)); W.Add(u < 0.5f ? W[i0] : W[i1]); poly.Add(P.Count - 1);
                        }
                        for (int k = 2; k < poly.Count; k++) { L.Add(poly[0]); L.Add(poly[k - 1]); L.Add(poly[k]); clip++; }
                    }
                    // 새 손 정점
                    int at = P.Count; if (side == "Right") rightAt = at; int nv = S.v.Length / 3; var tm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; var tp = new Vector3[nv]; var tn = new Vector3[nv]; var tu = new Vector2[nv];
                    for (int i = 0; i < nv; i++) { tp[i] = M.MultiplyPoint3x4(V(S.v, i)); tn[i] = (hb.rotation * V(S.n, i)).normalized; tu[i] = new Vector2(S.uv[i * 2], S.uv[i * 2 + 1]); }
                    var f = (int[])S.f.Clone(); Vector3 g = Vector3.Cross(tp[f[1]] - tp[f[0]], tp[f[2]] - tp[f[0]]); if (Vector3.Dot(g, tn[f[0]]) < 0f) for (int i = 0; i < f.Length; i += 3) (f[i + 1], f[i + 2]) = (f[i + 2], f[i + 1]);
                    tm.vertices = tp; tm.normals = tn; tm.uv = tu; tm.triangles = f; tm.RecalculateTangents();
                    P.AddRange(tp); N.AddRange(tn); U.AddRange(tu); T.AddRange(tm.tangents); Object.DestroyImmediate(tm); foreach (int i in f) hand.Add(at + i);
                    for (int i = 0; i < nv; i++)
                    {
                        W.Add(new BoneWeight { boneIndex0 = S.bi[i * 4], weight0 = S.bw[i * 4], boneIndex1 = S.bi[i * 4 + 1], weight1 = S.bw[i * 4 + 1], boneIndex2 = S.bi[i * 4 + 2], weight2 = S.bw[i * 4 + 2], boneIndex3 = S.bi[i * 4 + 3], weight3 = S.bw[i * 4 + 3] });
                        DV[at + i] = M.MultiplyVector(V(S.dv, i)); DN[at + i] = hb.rotation * V(S.dn, i);
                    }
                    // 손가락 뼈의 바인드 자리를 새 마디로(회전은 그대로). 게임에서 GuardHands가 뼈도 이 자리로 옮긴다
                    for (int j = 0; j < 5; j++) for (int k = 0; k < 3; k++) { int q = System.Array.IndexOf(bn, $"{side}Hand{Fingers[j]}{k + 1}"); var B = src.bindposes[q].inverse; bp[q] = Matrix4x4.TRS(M.MultiplyPoint3x4(V(S.joints, j * 3 + k)), B.rotation, B.lossyScale).inverse; }
                }
                string path = Res + "SP_Hand_" + src.name + ".asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(path); var R = old != null ? old : new Mesh();
                R.Clear(); R.ClearBlendShapes(); R.name = "SP_Hand_" + src.name; R.indexFormat = P.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                R.SetVertices(P); R.SetNormals(N); R.SetTangents(T); R.SetUVs(0, U); R.boneWeights = W.ToArray(); R.bindposes = bp; R.subMeshCount = tris.Length + 1;
                for (int s = 0; s < tris.Length; s++) { var L = new List<int>(); for (int i = 0; i < tris[s].Count; i += 3) if (tris[s][i] != tris[s][i + 1]) { L.Add(tris[s][i]); L.Add(tris[s][i + 1]); L.Add(tris[s][i + 2]); } R.SetTriangles(L, s); }
                R.SetTriangles(hand, tris.Length); 
                foreach (bool right in new[] { false, true })
                {
                    var dv = new Vector3[P.Count]; var dn = new Vector3[P.Count]; foreach (var kv in DV) if (kv.Key >= rightAt == right) dv[kv.Key] = kv.Value; foreach (var kv in DN) if (kv.Key >= rightAt == right) dn[kv.Key] = kv.Value;
                    R.AddBlendShapeFrame(right ? "PistolSupport" : "PistolGrip", 100f, dv, dn, null);
                }
                R.bounds = src.bounds; if (old == null) AssetDatabase.CreateAsset(R, path); else EditorUtility.SetDirty(R);
                ShadowProtocolHeroFingerprint.SaveGuard(name, src, R); // 2026-12-27: 실행판 전 검사가 이 지문과 지금 경비 fbx 몸을 비교한다
                Debug.Log($"[권총] 손 메시 {R.name}: 지운 삼각형 {cut}, 잘라 남긴 것 {clip}, 새 손 삼각형 {hand.Count / 3}, 정점 {n0} → {P.Count}");
            }
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 주인공(ghost7) 양손을 사람 손 모델(장갑)로 바꾸는 도구(2026-12-26, 사용자 "손가락 물리 해부학적으로 보고 고친뒤에").
    /// 원인: ghost7.fbx의 손은 생성 모델 그대로라 오른손은 중지 · 약지가 없고(엄지 · 검지 · 새끼만 뿔처럼), 손가락 마디 뼈가
    /// 0.6cm 간격으로 몰려 있어(오른손 중지 둘째–셋째 마디) 어떤 자세 값을 줘도 갈퀴 · 갈고리로 보였다.
    /// 경비 손 바꾸기(ShadowProtocolGuardHands)와 같은 방식: 원본 FBX는 그대로 두고, 옛 손을 잘라 새 손을 붙인 메시를
    /// Resources/HeroHands/SP_Hand_ghost7_body.asset으로 굽는다. 게임에서는 HeroHands가 바꿔 끼운다.
    /// 순서: 메뉴 Hero Hand Dump → Tools/HeroHands/hero_fit.py → 메뉴 Hero Hand Build. ghost7.fbx가 바뀌면 셋 다 다시.
    /// </summary>
    public static class ShadowProtocolHeroHands
    {
        const string Fbx = "Assets/ShadowProtocol/Models/Ghost7/ghost7.fbx", Tool = "Tools/HeroHands/", Res = "Assets/ShadowProtocol/Resources/HeroHands/", Tex = "Assets/ShadowProtocol/Models/Ghost7/Hands/";
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        static string F(float x) => x.ToString("F6", CultureInfo.InvariantCulture);
        static string Short(string s) => s.Substring(s.LastIndexOf(':') + 1);
        static Vector3 V(float[] a, int i) => new Vector3(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);

        static SkinnedMeshRenderer Body(GameObject fbx)
        {
            foreach (var smr in fbx.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh != null && System.Array.Exists(smr.bones, b => b != null && Short(b.name) == "LeftHandIndex1")) return smr;
            return null;
        }

        [MenuItem("ShadowProtocol/Hero Hand Dump")]
        public static void Dump()
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx); var smr = fbx != null ? Body(fbx) : null;
            if (smr == null) { Debug.LogError("[주인공 손] 몸 메시 없음"); return; }
            var sb = new StringBuilder("{");
            var m = smr.sharedMesh; var bn = System.Array.ConvertAll(smr.bones, b => Short(b.name));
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
                Debug.Log($"[주인공 손] {side}: 정점 {ix.Count}, 삼각형 {T.Count}, 메시 배율 {sc}, 블렌드셰이프 {m.blendShapeCount}, 재질 칸 {m.subMeshCount}");
            }
            System.IO.Directory.CreateDirectory(Tool);
            System.IO.File.WriteAllText(Tool + "body_ghost7.json", sb.Append("}").ToString());
            ShadowProtocolHeroFingerprint.SaveDump(m); // 2026-12-27: hero_fit.py 입력이 어느 몸에서 나왔는지
        }

        // hero_fit.py가 낸 양손 자료. 자리는 손 뼈 기준 m
        [System.Serializable] class Side { public float[] v, n, uv, bw, joints, ax, mid1; public int[] f, bi, cut; public float t0; }
        [System.Serializable] class Data { public Side Left, Right; public int srcVerts; }

        [MenuItem("ShadowProtocol/Hero Hand Build")]
        public static void Build()
        {
            if (Application.isPlaying) return;
            string json = Tool + "hand_ghost7.json"; if (!System.IO.File.Exists(json)) { Debug.LogError("[주인공 손] 자료 없음: " + json); return; }
            System.IO.Directory.CreateDirectory(Res);
            Material mat = Skin();
            var D = JsonUtility.FromJson<Data>(System.IO.File.ReadAllText(json)); var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx); var smr = Body(fbx);
            var src = smr.sharedMesh; var bn = System.Array.ConvertAll(smr.bones, b => Short(b.name));
            if (D.srcVerts != src.vertexCount) { Debug.LogError($"[주인공 손] 자료(정점 {D.srcVerts})와 지금 몸 메시(정점 {src.vertexCount})가 다름 — Hero Hand Dump부터 다시"); return; }
            // 2026-12-27: 정점 수가 같아도 위치 · 웨이트 · 셰이프 키가 바뀌었으면 멈춘다. hero_fit.py 결과가 Dump보다 오래됐어도 멈춘다
            string dumpWhy = ShadowProtocolHeroFingerprint.CheckDump(src); if (dumpWhy != null) { Debug.LogError("[주인공 손] " + dumpWhy); return; }
            string bodyJson = Tool + "body_ghost7.json";
            if (System.IO.File.Exists(bodyJson) && System.IO.File.GetLastWriteTime(json) < System.IO.File.GetLastWriteTime(bodyJson)) { Debug.LogError($"[주인공 손] {json}이 {bodyJson}보다 오래됨 — Tools/HeroHands/hero_fit.py를 다시 돌린 뒤 Hero Hand Build"); return; }
            var bp = src.bindposes; var P = new List<Vector3>(src.vertices); var N = new List<Vector3>(src.normals); var T = new List<Vector4>(src.tangents); var U = new List<Vector2>(src.uv); var W = new List<BoneWeight>(src.boneWeights);
            if (T.Count != P.Count) { T.Clear(); for (int i = 0; i < P.Count; i++) T.Add(new Vector4(1, 0, 0, 1)); }
            var tris = new List<int>[src.subMeshCount]; for (int s = 0; s < tris.Length; s++) tris[s] = new List<int>(src.GetTriangles(s)); int cut = 0, clip = 0, n0 = P.Count;
            var from = new List<int>(); for (int i = 0; i < n0; i++) from.Add(i); // 블렌드셰이프를 옮길 때: 새 정점이 어느 옛 정점에서 왔나(−1 = 새 손)
            var hand = new List<int>();
            foreach (var (side, S) in new[] { ("Left", D.Left), ("Right", D.Right) })
            {
                int ih = System.Array.IndexOf(bn, side + "Hand"); Matrix4x4 hb = src.bindposes[ih].inverse; Vector3 hp = hb.GetColumn(3), mid = src.bindposes[System.Array.IndexOf(bn, side + "HandMiddle1")].inverse.GetColumn(3);
                float sc = (mid - hp).magnitude / V(S.mid1, 0).magnitude; var M = Matrix4x4.TRS(hp, hb.rotation, Vector3.one * sc); if (Vector3.Distance(M.MultiplyPoint3x4(V(S.mid1, 0)), mid) > 0.002f * sc) { Debug.LogError($"[주인공 손] {side}: 자료와 뼈가 안 맞음"); return; }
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
                        float u = h0 / (h0 - h1); P.Add(Vector3.Lerp(P[i0], P[i1], u)); N.Add(Vector3.Lerp(N[i0], N[i1], u).normalized); T.Add(T[i0]); U.Add(Vector2.Lerp(U[i0], U[i1], u)); W.Add(u < 0.5f ? W[i0] : W[i1]); from.Add(u < 0.5f ? from[i0] : from[i1]); poly.Add(P.Count - 1);
                    }
                    for (int k = 2; k < poly.Count; k++) { L.Add(poly[0]); L.Add(poly[k - 1]); L.Add(poly[k]); clip++; }
                }
                // 새 손 정점
                int at = P.Count; int nv = S.v.Length / 3; var tm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; var tp = new Vector3[nv]; var tn = new Vector3[nv]; var tu = new Vector2[nv];
                for (int i = 0; i < nv; i++) { tp[i] = M.MultiplyPoint3x4(V(S.v, i)); tn[i] = (hb.rotation * V(S.n, i)).normalized; tu[i] = new Vector2(S.uv[i * 2], S.uv[i * 2 + 1]); }
                var f = (int[])S.f.Clone(); Vector3 g = Vector3.zero; float gs = 0f; for (int i = 0; i < f.Length; i += 3) { g = Vector3.Cross(tp[f[i + 1]] - tp[f[i]], tp[f[i + 2]] - tp[f[i]]); gs += Vector3.Dot(g, tn[f[i]]); }
                if (gs < 0f) for (int i = 0; i < f.Length; i += 3) (f[i + 1], f[i + 2]) = (f[i + 2], f[i + 1]);
                tm.vertices = tp; tm.normals = tn; tm.uv = tu; tm.triangles = f; tm.RecalculateTangents();
                P.AddRange(tp); N.AddRange(tn); U.AddRange(tu); T.AddRange(tm.tangents); Object.DestroyImmediate(tm); foreach (int i in f) hand.Add(at + i);
                for (int i = 0; i < nv; i++)
                {
                    W.Add(new BoneWeight { boneIndex0 = S.bi[i * 4], weight0 = S.bw[i * 4], boneIndex1 = S.bi[i * 4 + 1], weight1 = S.bw[i * 4 + 1], boneIndex2 = S.bi[i * 4 + 2], weight2 = S.bw[i * 4 + 2], boneIndex3 = S.bi[i * 4 + 3], weight3 = S.bw[i * 4 + 3] });
                    from.Add(-1);
                }
                // 손가락 뼈의 바인드 자리를 새 마디로(회전은 그대로). 게임에서 HeroHands가 뼈도 이 자리로 옮긴다
                // 배율은 손 뼈와 같은 고른 값으로: 옛 손가락 바인드에는 고르지 않은 배율(찌그러짐)이 있어, 그대로 두면 게임의 뼈(배율 1)와 어긋나 약지 · 새끼가 옆으로 벌어졌다
                float hs = Mathf.Pow(Mathf.Abs(hb.determinant), 1f / 3f); var skew = new System.Text.StringBuilder();
                for (int j = 0; j < 5; j++) for (int k = 0; k < 3; k++) { int q = System.Array.IndexOf(bn, $"{side}Hand{Fingers[j]}{k + 1}"); var B = src.bindposes[q].inverse; Vector3 bs = B.lossyScale; if (Mathf.Abs(bs.x - bs.y) + Mathf.Abs(bs.y - bs.z) > 0.002f) skew.Append($" {bn[q]} {bs.x:0.00}/{bs.y:0.00}/{bs.z:0.00}"); bp[q] = Matrix4x4.TRS(M.MultiplyPoint3x4(V(S.joints, j * 4 + k)), Quaternion.Normalize(B.rotation), Vector3.one * hs).inverse; }
                if (skew.Length > 0) Debug.Log($"[주인공 손] {side}: 옛 바인드 배율이 고르지 않던 마디(고른 배율 {hs:0.000}로 바로잡음):{skew}");
            }
            string path = Res + "SP_Hand_" + src.name + ".asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(path); var R = old != null ? old : new Mesh();
            R.Clear(); R.ClearBlendShapes(); R.name = "SP_Hand_" + src.name; R.indexFormat = P.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            R.SetVertices(P); R.SetNormals(N); R.SetTangents(T); R.SetUVs(0, U); R.boneWeights = W.ToArray(); R.bindposes = bp; R.subMeshCount = tris.Length + 1;
            for (int s = 0; s < tris.Length; s++) { var L = new List<int>(); for (int i = 0; i < tris[s].Count; i += 3) if (tris[s][i] != tris[s][i + 1]) { L.Add(tris[s][i]); L.Add(tris[s][i + 1]); L.Add(tris[s][i + 2]); } R.SetTriangles(L, s); }
            R.SetTriangles(hand, tris.Length);
            // 원본의 블렌드셰이프는 그대로 옮긴다(새 손 정점은 0)
            var dv0 = new Vector3[n0]; var dn0 = new Vector3[n0]; var dt0 = new Vector3[n0];
            for (int s = 0; s < src.blendShapeCount; s++)
                for (int fr = 0; fr < src.GetBlendShapeFrameCount(s); fr++)
                {
                    src.GetBlendShapeFrameVertices(s, fr, dv0, dn0, dt0); var dv = new Vector3[P.Count]; var dn = new Vector3[P.Count]; var dt = new Vector3[P.Count];
                    for (int i = 0; i < P.Count; i++) if (from[i] >= 0) { dv[i] = dv0[from[i]]; dn[i] = dn0[from[i]]; dt[i] = dt0[from[i]]; }
                    R.AddBlendShapeFrame(src.GetBlendShapeName(s), src.GetBlendShapeFrameWeight(s, fr), dv, dn, dt);
                }
            R.bounds = src.bounds; if (old == null) AssetDatabase.CreateAsset(R, path); else EditorUtility.SetDirty(R);
            AssetDatabase.SaveAssets();
            ShadowProtocolHeroFingerprint.SaveBake(src, R); // 2026-12-27: 실행판 전 검사가 이 지문과 지금 ghost7.fbx 몸을 비교한다
            Debug.Log($"[주인공 손] 손 메시 {R.name}: 지운 삼각형 {cut}, 잘라 남긴 것 {clip}, 새 손 삼각형 {hand.Count / 3}, 정점 {n0} → {P.Count}, 블렌드셰이프 {R.blendShapeCount}, 재질 {(mat != null ? mat.name : "없음")}");
        }

        static Material Skin()
        {
            foreach (var k in new[] { "color", "normal", "mask", "emis" })
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(Tex + $"SP_HeroGlove_{k}.png"); if (ti == null) { if (k == "emis") continue; Debug.LogError("[주인공 손] 텍스처 없음: " + k); return null; }
                ti.textureType = k == "normal" ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = k == "color" || k == "emis"; ti.alphaSource = k == "mask" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None; ti.anisoLevel = 8; ti.maxTextureSize = 2048; ti.SaveAndReimport();
            }
            string p = Res + "SP_HandSkin_ghost7.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "SP_HeroGlove_color.png")); m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "SP_HeroGlove_normal.png")); m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "SP_HeroGlove_mask.png"));
            m.SetFloat("_NormalScale", 1.4f); m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 0f); m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f); m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            var em = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "SP_HeroGlove_emis.png");
            if (em != null) { m.SetTexture("_EmissiveColorMap", em); m.EnableKeyword("_EMISSIVE_COLOR_MAP"); m.SetColor("_EmissiveColor", Color.white * 6f); m.SetColor("_EmissiveColorLDR", Color.white); m.SetFloat("_EmissiveIntensity", 6f); m.SetFloat("_UseEmissiveIntensity", 1f); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
            return m;
        }
    }
}

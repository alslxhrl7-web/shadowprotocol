using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 실내 다듬기(2026-12-11, 사용자 "실내 소품 다듬기"): ScenePolish 묶음 안에 덧붙인다(다시 실행하면 지워지고 새로 생김).
    /// - 사무동(복도·경비실·사무실·창고) 벽 안쪽 면: 창고 홀과 같은 검은 골판이라 철창처럼 보였다 → 도장 강판 아랫단 + 걸레받이 + 띠 + 도장 벽으로 덮는다.
    ///   칸막이 위(3.0 m)와 천장(3.5 m) 사이 틈, 문 위 머리벽, 벽 끝(문 옆 단면)도 막는다.
    /// - 문: 방 문 3곳에 문틀과 활짝 열린 양개문(방 쪽 벽에 붙임), 홀·야드 쪽 문에는 문틀만.
    /// - 바닥: 복도·경비실·사무실에 비닐 타일(데칼, 1.2 m 반복).
    /// - 소품: Blender 묶음(ArtSource/Interior/make_interior_props.py → Models/Interior/interior_props.fbx)을 이름으로 꺼내 쓴다.
    ///   바닥 소품은 벽에 붙여(벽에서 0.45 m 안) 경비 NavMesh(에이전트 반경 0.5 m) 동선을 막지 않는다. NavMesh는 다시 굽지 않는다.
    /// - 종이·포스터·화이트보드 등 텍스처: Tools/gen_interior_textures.py(Noto Sans KR, OFL).
    /// </summary>
    public static partial class ShadowProtocolScenePolishInterior
    {
        const string FbxPath = "Assets/ShadowProtocol/Models/Interior/interior_props.fbx";
        const string TexDir = "Assets/ShadowProtocol/Textures/Interior/";
        const string MeshAsset = ShadowProtocolScenePolish.MatFolder + "/InteriorMeshes.asset";
        static readonly Rect Annex = Rect.MinMaxRect(-15.55f, 11.95f, 5.55f, 20.05f); // 서버실(x 5.5~) 제외
        const float CeilY = 3.5f;

        struct Src { public Mesh mesh; public string[] mats; public Vector3 pos; public Quaternion rot; public Vector3 scale; }
        static Dictionary<string, Src> src;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static Quaternion axisFix = Quaternion.identity;
        static List<Transform> walls;
        static Mesh meshContainer;
        static int meshCount, propCount;

        public static void Build(Transform root)
        {
            mats.Clear(); meshContainer = null; meshCount = 0; propCount = 0;
            Physics.SyncTransforms();
            ImportSettings();
            if (!LoadSource()) return;
            var wg = GameObject.Find("Level/Walls");
            if (wg == null) { Debug.LogWarning("[ShadowProtocol] Level/Walls 없음"); return; }
            walls = new List<Transform>();
            foreach (Transform t in wg.transform)
                if (t.name.StartsWith("Wall_") || t.name.StartsWith("Partition_") || t.name.StartsWith("Lintel_")) walls.Add(t);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(MeshAsset) != null) AssetDatabase.DeleteAsset(MeshAsset);

            var g = ShadowProtocolScenePolish.Group(root, "Interior");
            int lined = BuildLining(ShadowProtocolScenePolish.Group(g, "WallLining"));
            BuildDoors(ShadowProtocolScenePolish.Group(g, "Doors"));
            BuildFloors(ShadowProtocolScenePolish.Group(g, "Floors"));
            BuildProps(ShadowProtocolScenePolish.Group(g, "Props"));
            BuildServerRoom2(ShadowProtocolScenePolish.Group(g, "ServerRoom2"));   // 2026-12-11 2판: 아르고스 화면·랙 불빛·통풍 바닥판
            BuildHall2(ShadowProtocolScenePolish.Group(g, "Hall2"));               // 2026-12-11 2판: 매다는 구역 표지·벽 배관·랙 불빛
            BuildGhostVisionMaterials();                                           // 2026-12-11: 고스트 비전(Q) 겹쳐 그리기 재질 → Resources
            AssetDatabase.SaveAssets();
            Debug.Log($"[ShadowProtocol] 실내 다듬기: 벽 면 {lined}개 마감, 생성 메시 {meshCount}개, 소품 {propCount}개");
        }

        // ================================================================ 가져오기·재질
        static void ImportSettings()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                string f = System.IO.Path.GetFileNameWithoutExtension(path);
                bool tile = f.StartsWith("wall_") || f.StartsWith("vinyl") || f.StartsWith("ramp_");
                bool normal = f.EndsWith("_n");
                bool changed = false;
                var wrap = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (imp.wrapMode != wrap) { imp.wrapMode = wrap; changed = true; }
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (imp.textureType != type) { imp.textureType = type; changed = true; }
                if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; changed = true; }
                if (imp.anisoLevel < 4) { imp.anisoLevel = 4; changed = true; }
                if (changed) imp.SaveAndReimport();
            }
            var mi = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (mi != null && (mi.addCollider || mi.importNormals != ModelImporterNormals.Import))
            {
                mi.addCollider = false;
                mi.importNormals = ModelImporterNormals.Import; // Bevel(harden normals)의 사용자 법선
                mi.SaveAndReimport();
            }
        }

        static Texture2D T(string f) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + f + ".png");

        static bool LoadSource()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null) { Debug.LogWarning("[ShadowProtocol] 실내 소품 FBX 없음: " + FbxPath); return false; }
            src = new Dictionary<string, Src>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                var t = mf.transform;
                Matrix4x4 m = model.transform.worldToLocalMatrix * t.localToWorldMatrix;
                src[t.name] = new Src
                {
                    mesh = mf.sharedMesh,
                    mats = mr.sharedMaterials.Select(x => x != null ? x.name : "").ToArray(),
                    pos = m.GetColumn(3), rot = m.rotation, scale = m.lossyScale,
                };
            }
            if (!src.TryGetValue("AxisProbe", out var probe)) { Debug.LogWarning("[ShadowProtocol] AxisProbe 없음"); return false; }
            Vector3 c = probe.pos + probe.rot * Vector3.Scale(probe.scale, probe.mesh.bounds.center);
            var f = new Vector3(c.x, 0f, c.z).normalized;
            axisFix = Quaternion.Inverse(Quaternion.LookRotation(f, Vector3.up)); // 모델 앞(블렌더 -Y) → +Z
            Debug.Log($"[ShadowProtocol] 실내 소품 {src.Count}종, 축 확인 상자 중심 {c} → 앞 방향 {f}");
            return true;
        }

        static Material Mat(string name)
        {
            if (mats.TryGetValue(name, out var cached)) return cached;
            Material m;
            switch (name)
            {
                case "Red": m = Lit(name, new Color(0.42f, 0.025f, 0.02f), 0f, 0.62f); break;
                case "Rubber": m = Lit(name, new Color(0.018f, 0.018f, 0.018f), 0f, 0.3f); break;
                case "Chrome": m = Lit(name, new Color(0.78f, 0.78f, 0.78f), 1f, 0.86f); break;
                case "Steel": m = Lit(name, new Color(0.42f, 0.43f, 0.45f), 1f, 0.48f); break;
                case "Aluminium": m = Lit(name, new Color(0.65f, 0.66f, 0.67f), 1f, 0.6f); break;
                case "WhitePlastic": m = Lit(name, new Color(0.68f, 0.68f, 0.65f), 0f, 0.45f); break;
                case "GreyPlastic": m = Lit(name, new Color(0.19f, 0.2f, 0.21f), 0f, 0.38f); break;
                case "DarkPlastic": m = Lit(name, new Color(0.032f, 0.032f, 0.036f), 0f, 0.42f); break;
                case "PaintGrey": m = Lit(name, new Color(0.28f, 0.30f, 0.31f), 0.35f, 0.42f); break;
                case "PaintBeige": m = Lit(name, new Color(0.50f, 0.48f, 0.42f), 0.2f, 0.36f); break;
                case "DoorPaint": m = Lit(name, new Color(0.13f, 0.18f, 0.22f), 0.15f, 0.42f); break;
                case "FramePaint": m = Lit(name, new Color(0.07f, 0.075f, 0.08f), 0.4f, 0.42f); break;
                case "Wood": m = Lit(name, new Color(0.28f, 0.17f, 0.09f), 0f, 0.38f); break;
                case "Cardboard": m = Lit(name, new Color(0.38f, 0.27f, 0.16f), 0f, 0.12f); break;
                case "LabelWhite": m = Lit(name, new Color(0.78f, 0.78f, 0.75f), 0f, 0.22f); break;
                case "CableBlue": m = Lit(name, new Color(0.04f, 0.13f, 0.45f), 0f, 0.4f); break;
                case "CableYellow": m = Lit(name, new Color(0.6f, 0.45f, 0.04f), 0f, 0.4f); break;
                case "CableGrey": m = Lit(name, new Color(0.22f, 0.22f, 0.22f), 0f, 0.4f); break;
                case "CableRed": m = Lit(name, new Color(0.45f, 0.04f, 0.03f), 0f, 0.4f); break;
                case "ClockFace": m = Tex(name, "clock_face", 0.3f); break;
                case "WhiteboardFace": m = Tex(name, "whiteboard", 0.78f); break;
                case "CorkFace": m = Tex(name, "corkboard", 0.08f); break;
                case "Glass": m = Transparent(name, new Color(0.75f, 0.85f, 0.9f, 0.12f), 0.95f); break;
                case "BlueWater": m = Transparent(name, new Color(0.32f, 0.58f, 0.85f, 0.5f), 0.92f); break;
                case "LedGreen":
                    m = Lit(name, new Color(0.1f, 0.9f, 0.2f), 0f, 0.6f);
                    HDMaterial.SetUseEmissiveIntensity(m, true);
                    HDMaterial.SetEmissiveColor(m, new Color(0.2f, 1f, 0.3f));
                    HDMaterial.SetEmissiveIntensity(m, 60f, EmissiveIntensityUnit.Nits);
                    HDMaterial.ValidateMaterial(m);
                    break;
                default: m = Lit(name, new Color(0.4f, 0.4f, 0.4f), 0f, 0.4f); break;
            }
            mats[name] = m;
            return m;
        }

        static Material Lit(string name, Color c, float metal, float smooth) => ShadowProtocolScenePolish.LitMat("Int_" + name, c, metal, smooth);

        static Material Tex(string name, string tex, float smooth, Texture2D normal = null)
        {
            var m = Lit(name, Color.white, 0f, smooth);
            m.SetTexture("_BaseColorMap", T(tex));
            if (normal != null) { m.SetTexture("_NormalMap", normal); m.SetFloat("_NormalScale", 0.6f); } // 1판은 뿜칠 벽처럼 우툴두툴했다
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static Material Transparent(string name, Color c, float smooth)
        {
            var m = Lit(name, c, 0f, smooth);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_EnableFogOnTransparent", 1f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        // ================================================================ 소품 꺼내기
        /// <summary>facing: +Z가 소품 앞(방 쪽)을 향하는 회전. scale은 소품 좌표(앞 = +Z, 위 = +Y)에서.</summary>
        static GameObject Spawn(Transform parent, string name, Vector3 pos, Quaternion facing, bool collider = false, Vector3? scale = null)
        {
            if (!src.TryGetValue(name, out var s)) { Debug.LogWarning("[ShadowProtocol] 소품 없음: " + name); return null; }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, facing);
            if (scale.HasValue) go.transform.localScale = scale.Value;
            var c = new GameObject("Mesh");
            c.transform.SetParent(go.transform, false);
            c.transform.localPosition = axisFix * s.pos;
            c.transform.localRotation = axisFix * s.rot;
            c.transform.localScale = s.scale;
            c.AddComponent<MeshFilter>().sharedMesh = s.mesh;
            var mr = c.AddComponent<MeshRenderer>();
            mr.sharedMaterials = s.mats.Select(Mat).ToArray();
            if (collider)
            {
                var b = mr.bounds;
                var bc = go.AddComponent<BoxCollider>();
                bc.center = go.transform.InverseTransformPoint(b.center);
                var sz = go.transform.InverseTransformVector(b.size);
                bc.size = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
            }
            propCount++;
            return go;
        }

        /// <summary>소품 모델 좌표에서 '오른쪽'(블렌더 +X, 문짝 경첩 → 손잡이 방향)이 소품 회전 뒤 어느 쪽인지</summary>
        static Vector3 ModelRight()
        {
            var s = src["DoorLeaf"];
            Vector3 c = axisFix * (s.pos + s.rot * Vector3.Scale(s.scale, s.mesh.bounds.center));
            return new Vector3(Mathf.Sign(c.x), 0f, 0f);
        }

        static float LiningOffset(float y) => y < 0.1f ? 0.02f : y < 1.09f ? 0.014f : 0.01f;

        static bool Hit(Vector3 from, Vector3 dir, out RaycastHit hit, float max = 3f)
        {
            if (Physics.Raycast(from, dir, out hit, max, ~0, QueryTriggerInteraction.Ignore)) return true;
            Debug.LogWarning($"[ShadowProtocol] 실내: 벽을 못 찾음 {from} → {dir}");
            return false;
        }

        /// <summary>벽 소품: from에서 dir로 쏜 광선이 맞은 벽 면에 뒷면을 붙인다(원점 높이 = from.y)</summary>
        static GameObject OnWall(Transform g, string name, Vector3 from, Vector3 dir, bool collider = false)
        {
            if (!Hit(from, dir, out var h)) return null;
            var n = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
            return Spawn(g, name, h.point + n * LiningOffset(from.y), Quaternion.LookRotation(n), collider);
        }

        /// <summary>바닥 소품을 벽에 붙여 세운다(뒷면 = 벽)</summary>
        static GameObject AgainstWall(Transform g, string name, Vector3 from, Vector3 dir, bool collider = true, float extra = 0f)
        {
            if (!Hit(new Vector3(from.x, 0.5f, from.z), dir, out var h)) return null;
            var n = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
            var p = h.point + n * (0.02f + extra);
            p.y = 0f;
            return Spawn(g, name, p, Quaternion.LookRotation(n), collider);
        }

        static GameObject Paper(Transform g, string name, Material m, Vector3 from, Vector3 dir, Vector2 size)
        {
            if (!Hit(from, dir, out var h)) return null;
            var n = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(g, false);
            q.transform.SetPositionAndRotation(h.point + n * (LiningOffset(from.y) + 0.004f), Quaternion.LookRotation(-n));
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            propCount++;
            return q;
        }

        /// <summary>소품 앞면에 붙는 작은 표지(광선 없이 소품 위치에서 계산)</summary>
        static void Sticker(Transform g, string name, Material m, GameObject host, float up, float front, Vector2 size)
        {
            if (host == null) return;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(g, false);
            var f = host.transform.forward;
            q.transform.SetPositionAndRotation(host.transform.position + Vector3.up * up + f * front, Quaternion.LookRotation(-f));
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            propCount++;
        }

        // ================================================================ 벽 마감
        static bool InAnnex(Vector3 p) => Annex.Contains(new Vector2(p.x, p.z));

        static bool InsideWall(Vector3 p, Transform except)
        {
            foreach (var w in walls)
            {
                if (w == except) continue;
                var b = new Bounds(w.position, w.lossyScale);
                b.Expand(0.02f);
                if (b.Contains(p)) return true;
            }
            return false;
        }

        static Material plaster, panel, trim;

        static int BuildLining(Transform g)
        {
            plaster = Tex("Plaster", "wall_plaster", 0.18f, T("wall_plaster_n"));
            panel = Tex("WallPanel", "wall_panel", 0.42f);
            panel.SetFloat("_Metallic", 0.25f); HDMaterial.ValidateMaterial(panel);
            trim = Mat("FramePaint");
            int faces = 0;
            foreach (var w in walls)
            {
                Vector3 c = w.position, S = w.lossyScale;
                bool alongX = S.x >= S.z;
                float L = alongX ? S.x : S.z, Th = alongX ? S.z : S.x;
                float y0 = c.y - S.y * 0.5f, y1 = Mathf.Min(c.y + S.y * 0.5f, CeilY);
                if (y1 - y0 < 0.05f) continue;
                bool any = false;
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 n = alongX ? new Vector3(0, 0, s) : new Vector3(s, 0, 0);
                    // 사무동과 서버실·홀에 걸친 긴 벽: 면을 사무동 범위로 잘라 판단·마감
                    float ca = alongX ? c.x : c.z;
                    float lo = Mathf.Max(ca - L * 0.5f, alongX ? Annex.xMin : Annex.yMin), hi = Mathf.Min(ca + L * 0.5f, alongX ? Annex.xMax : Annex.yMax);
                    if (hi - lo < 0.05f) continue;
                    float mid = (lo + hi) * 0.5f;
                    Vector3 fc = (alongX ? new Vector3(mid, c.y, c.z) : new Vector3(c.x, c.y, mid)) + n * (Th * 0.5f);
                    Vector3 probe = fc + n * 0.3f;
                    probe.y = Mathf.Clamp(1.2f, y0 + 0.05f, y1 - 0.05f);
                    if (!InAnnex(probe) || InsideWall(probe, w)) continue;
                    fc.y = 0f;
                    LineFace(g, w.name, fc, n, hi - lo, y0, y1);
                    faces++; any = true;
                }
                if (!any) continue;
                // 문 위 머리벽 아랫면
                if (y0 > 1f) Piece(g, w.name + "_Soffit", plaster, new Vector3(c.x, y0 - 0.005f, c.z), alongX ? Vector3.forward : Vector3.right, L, 0.01f, Th + 0.02f, 2f, 2f);
                // 칸막이 위 ~ 천장 틈 막기
                if (c.y + S.y * 0.5f < CeilY - 0.05f)
                {
                    float top = c.y + S.y * 0.5f;
                    Piece(g, w.name + "_Bulkhead", plaster, new Vector3(c.x, (top + CeilY) * 0.5f, c.z), alongX ? Vector3.forward : Vector3.right, L, CeilY - top, Th + 0.02f, 2f, 2f);
                }
                // 벽 끝 단면(문 옆): 다른 벽에 닿지 않으면 문틀 색 덮개
                foreach (int e in new[] { -1, 1 })
                {
                    Vector3 a = alongX ? new Vector3(e, 0, 0) : new Vector3(0, 0, e);
                    Vector3 ec = c + a * (L * 0.5f);
                    Vector3 probe = ec + a * 0.05f; probe.y = Mathf.Clamp(1.2f, y0 + 0.05f, y1 - 0.05f);
                    if (InsideWall(probe, w)) continue;
                    var nrm = alongX ? Vector3.forward : Vector3.right;
                    Piece(g, w.name + "_EndCap", trim, new Vector3(ec.x + a.x * 0.006f, (y0 + y1) * 0.5f, ec.z + a.z * 0.006f), a, Th + 0.03f, y1 - y0, 0.012f, 1f, 1f, true);
                }
            }
            return faces;
        }

        /// <summary>벽 면 하나: 걸레받이 + 도장 강판 아랫단 + 띠 + 도장 벽(또는 머리벽이면 도장 벽만)</summary>
        static void LineFace(Transform g, string wname, Vector3 fc, Vector3 n, float L, float y0, float y1)
        {
            if (y0 < 0.2f)
            {
                PieceOut(g, wname + "_Base", trim, fc, n, L, 0f, 0.1f, 0.02f, 1f, 1f);
                PieceOut(g, wname + "_Panel", panel, fc, n, L, 0f, Mathf.Min(1.05f, y1), 0.013f, 2f, 1.05f);
                if (y1 > 1.1f)
                {
                    PieceOut(g, wname + "_Rail", trim, fc, n, L, 1.045f, 1.085f, 0.024f, 1f, 1f);
                    PieceOut(g, wname + "_Plaster", plaster, fc, n, L, 1.085f, y1, 0.009f, 2f, 2f);
                }
            }
            else PieceOut(g, wname + "_Plaster", plaster, fc, n, L, y0, y1, 0.009f, 2f, 2f);
        }

        static void PieceOut(Transform g, string name, Material m, Vector3 fc, Vector3 n, float L, float ya, float yb, float depth, float tu, float tv)
        {
            var c = fc + n * (depth * 0.5f);
            c.y = (ya + yb) * 0.5f;
            Piece(g, name, m, c, n, L + 0.0f, yb - ya, depth, tu, tv);
        }

        /// <summary>상자 하나(로컬 z = n): 크기 (L, H, D). 세로 면의 v는 세계 높이/tv(아랫단 때가 바닥 쪽에 오게).</summary>
        static void Piece(Transform g, string name, Material m, Vector3 center, Vector3 n, float L, float H, float D, float tu, float tv, bool noShadow = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(g, false);
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(n, Vector3.up));
            go.AddComponent<MeshFilter>().sharedMesh = MetricBox(new Vector3(L, H, D), tu, tv, center.y);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            if (noShadow) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>생성 메시를 에셋 하나(InteriorMeshes.asset)에 모아 저장</summary>
        static void Keep(Mesh m)
        {
            if (meshContainer == null) { meshContainer = m; AssetDatabase.CreateAsset(m, MeshAsset); }
            else AssetDatabase.AddObjectToAsset(m, meshContainer);
            meshCount++;
        }

        static Mesh MetricBox(Vector3 size, float tu, float tv, float yBase)
        {
            var v = new List<Vector3>(); var nn = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 N, Vector3 B)
            {
                Vector3 A = Vector3.Cross(B, -N);
                float ha = Mathf.Abs(Vector3.Dot(h, A)), hb = Mathf.Abs(Vector3.Dot(h, B)), hn = Mathf.Abs(Vector3.Dot(h, N));
                Vector3 c = N * hn;
                int i0 = v.Count;
                Vector3[] p = { c - A * ha - B * hb, c - A * ha + B * hb, c + A * ha + B * hb, c + A * ha - B * hb };
                bool vertical = Mathf.Abs(B.y) > 0.5f;
                foreach (var q in p)
                {
                    v.Add(q); nn.Add(N);
                    float vv = vertical ? (q.y + yBase) / tv : Vector3.Dot(q, B) / tu;
                    uv.Add(new Vector2(Vector3.Dot(q, A) / tu, vv));
                }
                tri.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
            }
            Face(Vector3.forward, Vector3.up); Face(Vector3.back, Vector3.up);
            Face(Vector3.right, Vector3.up); Face(Vector3.left, Vector3.up);
            Face(Vector3.up, Vector3.forward); Face(Vector3.down, Vector3.forward);
            var m = new Mesh { name = "Lining_" + meshCount };
            m.SetVertices(v); m.SetNormals(nn); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            Keep(m);
            return m;
        }

        // ================================================================ 문
        struct Door { public float a, b; public float z; public bool alongX; public float thick; public float height; public bool leaves; public Vector3 roomSide; }

        static void BuildDoors(Transform g)
        {
            var doors = new[]
            {
                new Door { a = -12.2f, b = -10.4f, z = 14.25f, alongX = true, thick = 0.5f, height = 2.3f, leaves = true, roomSide = Vector3.forward },   // 경비실
                new Door { a = -4.2f, b = -2.4f, z = 14.25f, alongX = true, thick = 0.5f, height = 2.3f, leaves = true, roomSide = Vector3.forward },     // 사무실
                new Door { a = 1.8f, b = 3.6f, z = 14.25f, alongX = true, thick = 0.5f, height = 2.3f, leaves = true, roomSide = Vector3.forward },       // 창고
                new Door { a = -6.2f, b = -4.4f, z = 11.5f, alongX = true, thick = 1f, height = 2.4f, leaves = false, roomSide = Vector3.forward },       // 홀 → 복도
                new Door { a = 12f, b = 13.8f, z = -15.5f, alongX = false, thick = 1f, height = 2.4f, leaves = false, roomSide = Vector3.right },        // 야드 → 복도(서쪽)
            };
            var right = ModelRight();
            foreach (var d in doors)
            {
                Vector3 along = d.alongX ? Vector3.right : Vector3.forward;
                Vector3 Pt(float t, float off) => d.alongX ? new Vector3(t, 0f, d.z + off) : new Vector3(d.z + off, 0f, t);
                // 칸막이 문(문 위가 비어 있음): 2.3 m 위로 머리벽
                if (d.leaves)
                {
                    float mid = (d.a + d.b) * 0.5f;
                    Piece(g, "DoorHeader", plaster, Pt(mid, 0f) + Vector3.up * ((d.height + CeilY) * 0.5f), d.roomSide, d.b - d.a, CeilY - d.height, d.thick + 0.02f, 2f, 2f);
                    // 문 윗면 문틀 색 덮개(머리벽 아랫면)
                    Piece(g, "DoorHeadJamb", trim, Pt(mid, 0f) + Vector3.up * (d.height - 0.006f), d.roomSide, d.b - d.a, 0.012f, d.thick + 0.03f, 1f, 1f, true);
                }
                // 문틀(양쪽 면): 세로 2개 + 가로 1개
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 n = d.roomSide * side;
                    float off = side * (d.thick * 0.5f + 0.004f);
                    var face = Quaternion.LookRotation(n, Vector3.up);
                    Spawn(g, "FrameBar", Pt(d.a - 0.0375f, off), face, false, new Vector3(1f, d.height, 1f));
                    Spawn(g, "FrameBar", Pt(d.b + 0.0375f, off), face, false, new Vector3(1f, d.height, 1f));
                    var top = Spawn(g, "FrameBar", Pt(d.a - 0.075f, off) + Vector3.up * d.height, Quaternion.LookRotation(n, d.alongX ? Vector3.right : Vector3.forward), false, new Vector3(1f, d.b - d.a + 0.15f, 1f));
                    if (top != null)
                    {
                        // 회전으로 '위'가 문 방향이 됐다: 원점(막대 아래 끝)이 a 쪽에서 시작하도록 up = along
                        top.transform.rotation = Quaternion.LookRotation(n, along);
                        top.transform.position = Pt(d.a - 0.075f, off) + Vector3.up * (d.height + 0.0375f);
                    }
                }
                if (!d.leaves) continue;
                // 활짝 열린 양개문: 방 쪽 면에 납작하게(경첩 a는 -along, 경첩 b는 +along 쪽으로 펼침)
                foreach (int e in new[] { -1, 1 })
                {
                    float hinge = e < 0 ? d.a : d.b;
                    Vector3 dir = along * e;
                    Vector3 n = d.roomSide;
                    Quaternion rot = Quaternion.LookRotation(n);
                    if (Vector3.Dot(rot * right, dir) < 0f) rot = Quaternion.LookRotation(-n);
                    var p = Pt(hinge, d.thick * 0.5f + 0.075f) + dir * 0.02f;
                    // 충돌체 없음(2026-12-11 플레이 확인): 문짝은 벽에 붙어 있어 막을 게 없고, 충돌체가 있으면 3인칭 카메라가 걸려 0.45 m까지 당겨졌다
                    Spawn(g, "DoorLeaf", p, rot, false);
                }
            }
        }

        // ================================================================ 바닥(비닐 타일 데칼)
        static void BuildFloors(Transform g)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(ShadowProtocolScenePolish.MatFolder + "/Int_VinylDecal.mat");
            if (m == null) { m = new Material(Shader.Find("HDRP/Decal")); AssetDatabase.CreateAsset(m, ShadowProtocolScenePolish.MatFolder + "/Int_VinylDecal.mat"); }
            m.shader = Shader.Find("HDRP/Decal");
            m.SetTexture("_BaseColorMap", T("vinyl_tile"));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_DecalBlend", 1f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            foreach (var r in new[] { Rect.MinMaxRect(-15f, 12f, 5f, 14.03f), Rect.MinMaxRect(-15f, 14.47f, -7.25f, 19.5f), Rect.MinMaxRect(-6.75f, 14.47f, 0.25f, 19.5f) })
            {
                var go = new GameObject("VinylFloor");
                go.transform.SetParent(g, false);
                go.transform.SetPositionAndRotation(new Vector3(r.center.x, 0f, r.center.y), Quaternion.Euler(90f, 0f, 0f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = m;
                dp.size = new Vector3(r.width, r.height, 0.24f);
                dp.pivot = Vector3.zero;
                dp.uvScale = new Vector2(r.width / 1.2f, r.height / 1.2f);
                dp.drawDistance = 45f;
            }
        }

        // ================================================================ 소품
        static void BuildProps(Transform g)
        {
            var mSafety = Tex("PosterSafety", "poster_safety", 0.25f);
            var mArgos = Tex("PosterArgos", "poster_argos", 0.35f);
            var mEvac = Tex("PosterEvac", "poster_evac", 0.3f);
            var mExt = Tex("SignExtinguisher", "sign_extinguisher", 0.3f);
            var mHv = Tex("SignHighVoltage", "sign_highvoltage", 0.3f);
            var mCctv = Tex("SignCctv", "sign_cctv", 0.3f);
            Vector3 N = Vector3.forward, S = Vector3.back, E = Vector3.right, W = Vector3.left;

            // ---- 사무 복도(남쪽 벽 면 z 12, 북쪽 칸막이 면 z 14)
            var cg = ShadowProtocolScenePolish.Group(g, "Corridor");
            Paper(cg, "Poster_Evac", mEvac, new Vector3(-9.3f, 1.55f, 12.6f), S, new Vector2(0.45f, 0.64f));
            Paper(cg, "Poster_Safety", mSafety, new Vector3(-0.6f, 1.55f, 12.6f), S, new Vector2(0.45f, 0.64f));
            Paper(cg, "Poster_Argos", mArgos, new Vector3(-13.4f, 1.6f, 12.6f), S, new Vector2(0.5f, 0.71f));
            foreach (var (x, from, dir) in new[] { (-7.9f, 12.6f, S), (0.9f, 13.6f, N) })
            {
                OnWall(cg, "Extinguisher", new Vector3(x, 0.55f, from), dir);
                Paper(cg, "Sign_Extinguisher", mExt, new Vector3(x, 1.35f, from), dir, new Vector2(0.12f, 0.24f));
            }
            AgainstWall(cg, "WaterCooler", new Vector3(-2.0f, 0f, 12.6f), S);
            Spawn(cg, "TrashBin", new Vector3(-10.2f, 0f, 12.24f), Quaternion.identity, true);
            var ep = OnWall(cg, "ElecPanel", new Vector3(4.1f, 0.95f, 12.6f), S, true);
            Sticker(cg, "Sign_HV", mHv, ep, 0.62f, 0.178f, new Vector2(0.13f, 0.13f));
            Paper(cg, "Sign_CCTV", mCctv, new Vector3(4.2f, 2.15f, 12.6f), S, new Vector2(0.32f, 0.18f));
            foreach (float x in new[] { -12.45f, -4.45f, 1.55f }) OnWall(cg, "LightSwitch", new Vector3(x, 1.2f, 13.6f), N);
            OnWall(cg, "LightSwitch", new Vector3(-6.45f, 1.2f, 12.6f), S);
            foreach (var (x, z, dir) in new[] { (-11.3f, 12.6f, S), (-2.9f, 12.6f, S), (-8.2f, 13.6f, N), (-1.0f, 13.6f, N) })
                OnWall(cg, "Outlet", new Vector3(x, 0.32f, z), dir);
            for (float x = -14.5f; x <= 4.51f; x += 1f)
                Spawn(cg, "CableTray", new Vector3(x, 2.9f, 13.72f), Quaternion.identity);

            // ---- 경비실(x -15~-7.25, z 14.5~19.5)
            var gg = ShadowProtocolScenePolish.Group(g, "GuardRoom");
            OnWall(gg, "Corkboard", new Vector3(-7.9f, 1.5f, 17.0f), E);
            OnWall(gg, "WallClock", new Vector3(-13.3f, 2.3f, 18.9f), N); // 책상 위 벽등을 피해 서쪽으로
            var fc1 = AgainstWall(gg, "FilingCabinet", new Vector3(-7.9f, 0f, 15.3f), E);
            if (fc1 != null)
            {
                Spawn(gg, "ArchiveBox", fc1.transform.position + Vector3.up * 1.32f + fc1.transform.forward * -0.22f, fc1.transform.rotation * Quaternion.Euler(0, 4, 0));
                Spawn(gg, "ArchiveBox", fc1.transform.position + Vector3.up * 1.57f + fc1.transform.forward * -0.21f, fc1.transform.rotation * Quaternion.Euler(0, -7, 0));
            }
            Spawn(gg, "TrashBin", new Vector3(-9.2f, 0f, 19.27f), Quaternion.identity, true);
            Paper(gg, "Poster_Argos", mArgos, new Vector3(-8.6f, 1.6f, 15.1f), S, new Vector2(0.5f, 0.71f));
            OnWall(gg, "LightSwitch", new Vector3(-9.35f, 1.2f, 15.1f), S); // 열린 문짝(-10.4~-9.5) 너머
            OnWall(gg, "Outlet", new Vector3(-12.2f, 0.32f, 18.9f), N);

            // ---- 사무실(x -6.75~0.25)
            var og = ShadowProtocolScenePolish.Group(g, "Office");
            OnWall(og, "Whiteboard", new Vector3(-6.1f, 1.45f, 16.9f), W);
            // 서쪽 구석(-6.4~-5.2, z 18.2~19.4)은 낮은 엄폐 상자 Crate_O1 자리 → 서류함은 북쪽 벽 동쪽 끝
            var c1 = AgainstWall(og, "FilingCabinet", new Vector3(-1.12f, 0f, 18.9f), N);
            var c2 = AgainstWall(og, "FilingCabinet", new Vector3(-0.63f, 0f, 18.9f), N);
            if (c1 != null) Spawn(og, "Printer", c1.transform.position + Vector3.up * 1.32f + c1.transform.forward * -0.01f, c1.transform.rotation);
            if (c2 != null)
            {
                Spawn(og, "ArchiveBox", c2.transform.position + Vector3.up * 1.32f + c2.transform.forward * -0.2f, c2.transform.rotation * Quaternion.Euler(0, 90, 0));
                Spawn(og, "ArchiveBox", c2.transform.position + Vector3.up * 1.57f + c2.transform.forward * -0.22f, c2.transform.rotation * Quaternion.Euler(0, 84, 0));
            }
            Paper(og, "Poster_Safety", mSafety, new Vector3(ShadowProtocolPuzzleProps.PosterMovedX, 1.55f, 15.1f), S, new Vector2(0.45f, 0.64f)); // 2026-12-14 자리(-0.9)에 화이트보드 쪽지
            Spawn(og, "TrashBin", new Vector3(-4.6f, 0f, 19.27f), Quaternion.identity, true);
            OnWall(og, "LightSwitch", new Vector3(-1.36f, 1.2f, 15.1f), S);
            OnWall(og, "Outlet", new Vector3(-4.8f, 0.32f, 18.9f), N);

            // ---- 창고(x 0.75~5)
            var sg = ShadowProtocolScenePolish.Group(g, "Storage");
            OnWall(sg, "LightSwitch", new Vector3(4.65f, 1.2f, 15.1f), S);
            for (int i = 0; i < 3; i++)
                for (int k = 0; k < 3 - i; k++)
                    Spawn(sg, "ArchiveBox", new Vector3(1.15f + k * 0.35f, i * 0.25f, 18.0f + (i % 2) * 0.03f), Quaternion.Euler(0, 90 + (k * 37 % 9) - 4, 0));

            // ---- 서버실(x 5.5~16, z 12~20): 소화 가스통·에어컨·분전반·랙 위 케이블 트레이
            var vg = ShadowProtocolScenePolish.Group(g, "ServerRoom");
            // 1판은 z 12.75~13.55에 세워 서버실 옆문(x 5.5, z 12~13.8) 입구를 막았다(2026-12-11 플레이 확인) → 서쪽 벽 북쪽 끝(아르고스 화면·에어컨 아래 피함)
            foreach (float z in new[] { 17.05f, 17.45f, 17.85f }) AgainstWall(vg, "GasCylinder", new Vector3(7.0f, 0f, z), W);
            OnWall(vg, "ACUnit", new Vector3(7.0f, 2.55f, 16.6f), W);
            var sp = OnWall(vg, "ElecPanel", new Vector3(12.0f, 0.95f, 19.0f), N, true);
            Sticker(vg, "Sign_HV", mHv, sp, 0.62f, 0.178f, new Vector2(0.13f, 0.13f));
            for (float x = 6.8f; x <= 10.81f; x += 1f)
                Spawn(vg, "CableTray", new Vector3(x, 2.9f, 18.95f), Quaternion.identity);

            // ---- 메인 홀: 소화기·안전 포스터·분전반
            var hg = ShadowProtocolScenePolish.Group(g, "Hall");
            foreach (var (p, dir) in new[] { (new Vector3(-14.9f, 0.55f, -4.6f), W), (new Vector3(14.9f, 0.55f, 0.5f), E) })
            {
                OnWall(hg, "Extinguisher", p, dir);
                Paper(hg, "Sign_Extinguisher", mExt, p + Vector3.up * 0.8f, dir, new Vector2(0.15f, 0.3f));
            }
            Paper(hg, "Poster_Safety", mSafety, new Vector3(-14.9f, 1.75f, -6.6f), W, new Vector2(0.6f, 0.85f));
            var hp = OnWall(hg, "ElecPanel", new Vector3(14.9f, 0.95f, -6f), E, true);
            Sticker(hg, "Sign_HV", mHv, hp, 0.62f, 0.178f, new Vector2(0.13f, 0.13f));
        }
    }
}

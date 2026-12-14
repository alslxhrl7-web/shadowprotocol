using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 다듬기 2판(2026-12-11, 사용자 "배경 품질 올리기"): ScenePolish 묶음 안에 덧붙인다(다시 실행하면 함께 지워지고 새로 생김).
    /// - 달: SkyMoon 판(가산·안개 끔). 카메라 그리기 거리 100 → 340m(먼 탑이 잘려 하늘에 삼각형으로 보였다).
    /// - 바닥 데칼(HDRP Decal Projector): 기름·때·금·타이어 자국, 차선, 하역문 빗금, 홀 구역 글자, 시작 지점 「하역장 2」 표시(짙은 사각 매트 대신).
    /// - 벽: 외벽 창고 번호 「07」(데칼), 회사 간판, 비상구·서버실 표지(발광 판). 벽 면은 레이캐스트로 찾는다(레벨 치수가 바뀌어도 붙는다).
    /// - 서버실 목표: 돌던 초록 큐브 대신 유리 진열장 속 봉인 보관함·기록 카드(이야기 5판, 3·4판은 레시피 통·카드 — 모양은 같고 텍스처만 바뀜). GoalZone.visual을 레시피로 바꿔 회수하면 레시피만 사라진다.
    /// 텍스처: Tools/gen_polish_decals.py(Noto Sans KR, OFL)가 만든 Textures/Polish/Decals/*.png.
    /// </summary>
    public static class ShadowProtocolScenePolishProps
    {
        const string DecalTex = ShadowProtocolScenePolish.TexFolder + "/Decals/";
        static System.Random rnd;
        static float R() => (float)rnd.NextDouble();

        public static void Build(Transform root)
        {
            rnd = new System.Random(1211);
            Physics.SyncTransforms();
            ImportTextures();
            var props = ShadowProtocolScenePolish.Group(root, "Props2");

            // ---- 그리기 거리
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                if (cam.CompareTag("MainCamera")) cam.farClipPlane = 340f;

            BuildMoon(props);
            BuildFloorDecals(props);
            BuildWallSigns(props);
            BuildVaultCase();
            ShadowProtocolPierProps.ApplyInterior(false); // 2026-12-14 진열장·환풍기·아르고스 화면 → Blender 모델(이미 들어간 것은 건너뜀)
        }

        static void ImportTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { DecalTex.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                bool changed = imp.wrapMode != TextureWrapMode.Clamp || !imp.alphaIsTransparency;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = true;
                imp.sRGBTexture = true;
                bool sky = path.EndsWith("moon.png") || path.EndsWith("stars_atlas.png");
                // 달무리가 압축(BC1)에서 계단처럼 깨졌다 → 하늘용은 무압축
                var want = sky ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                if (imp.textureCompression != want) { imp.textureCompression = want; changed = true; }
                if (changed) imp.SaveAndReimport();
            }
        }

        static Texture2D Tex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(DecalTex + file);

        // ---------------------------------------------------------------- 달
        static void BuildMoon(Transform parent)
        {
            string path = ShadowProtocolScenePolish.MatFolder + "/MoonBillboard.mat";
            var sh = Shader.Find("HDRP/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            var tex = Tex("moon.png");
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f); // 가산
            m.SetFloat("_EnableFogOnTransparent", 0f);
            m.SetTexture("_UnlitColorMap", tex);
            m.SetColor("_UnlitColor", Color.white);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, 40f, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", tex);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);

            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "SkyMoon";
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.AddComponent<SkyMoon>();
            BuildStars(parent);
        }

        static void BuildStars(Transform parent)
        {
            string path = ShadowProtocolScenePolish.MatFolder + "/StarDome.mat";
            var sh = Shader.Find("HDRP/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            var tex = Tex("stars_atlas.png");
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f);
            m.SetFloat("_EnableFogOnTransparent", 0f);
            m.SetTexture("_UnlitColorMap", tex);
            m.SetColor("_UnlitColor", Color.white);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, 16f, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", tex);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);

            // 반구 위 별 2,200개: 고도 8° 위, 달 주변 12° 안은 비움. 밝기 단계 4% / 12% / 30% / 54%
            const float Rad = 290f;
            var r = new System.Random(4242);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Vector3 moon = ShadowProtocolScenePolish.MoonDir;
            int count = 0;
            while (count < 2200)
            {
                float u1 = (float)r.NextDouble(), u2 = (float)r.NextDouble();
                float sy = Mathf.Lerp(0.14f, 1f, u1);
                float ph = u2 * Mathf.PI * 2f, cy = Mathf.Sqrt(1f - sy * sy);
                var d = new Vector3(Mathf.Sin(ph) * cy, sy, Mathf.Cos(ph) * cy);
                if (Vector3.Angle(d, moon) < 12f) continue;
                double q = r.NextDouble();
                int tier = q < 0.04 ? 0 : q < 0.16 ? 1 : q < 0.46 ? 2 : 3;
                if (sy < 0.3f && tier < 3) tier++; // 지평선 가까이는 빛공해로 한 단계 어둡게
                int cell = tier + (r.NextDouble() < 0.3 ? 4 : 0);
                float ang = new[] { 0.36f, 0.28f, 0.22f, 0.18f }[tier] * Mathf.Deg2Rad;
                float half = Rad * Mathf.Tan(ang);
                var right = Vector3.Cross(Vector3.up, d).normalized;
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                var up = Vector3.Cross(d, right);
                var c = d * Rad;
                int b = v.Count;
                v.Add(c - right * half - up * half); v.Add(c + right * half - up * half); v.Add(c + right * half + up * half); v.Add(c - right * half + up * half);
                float u0 = cell / 8f, uw = 1f / 8f;
                uv.Add(new Vector2(u0, 0)); uv.Add(new Vector2(u0 + uw, 0)); uv.Add(new Vector2(u0 + uw, 1)); uv.Add(new Vector2(u0, 1));
                tri.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3, b, b + 2, b + 1, b, b + 3, b + 2 }); // 양면(방향 실수 방지)
                count++;
            }
            var mesh = new Mesh { name = "StarDome", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string mp = ShadowProtocolScenePolish.MatFolder + "/StarDome.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(mp) != null) AssetDatabase.DeleteAsset(mp);
            AssetDatabase.CreateAsset(mesh, mp);
            var go = new GameObject("StarDome");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.AddComponent<SkyDome>();
        }

        // ---------------------------------------------------------------- 데칼
        static readonly Dictionary<string, Material> decalMats = new Dictionary<string, Material>();

        static Material DecalMat(string file, Color tint)
        {
            string key = file + tint;
            if (decalMats.TryGetValue(key, out var cached) && cached != null) return cached;
            string name = "Decal_" + System.IO.Path.GetFileNameWithoutExtension(file) + (tint == Color.white ? "" : "_t" + Mathf.RoundToInt(tint.a * 100));
            string path = ShadowProtocolScenePolish.MatFolder + "/" + name + ".mat";
            var sh = Shader.Find("HDRP/Decal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetTexture("_BaseColorMap", Tex(file));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectMetal", 0f);
            m.SetFloat("_AffectAO", 0f);
            m.SetFloat("_AffectSmoothness", 0f);
            m.SetFloat("_DecalBlend", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            decalMats[key] = m;
            return m;
        }

        static DecalProjector Decal(Transform parent, Material m, Vector3 pos, Quaternion rot, Vector2 size, float depth = 0.25f, float drawDistance = 55f)
        {
            var go = new GameObject("Decal_" + m.name.Replace("Decal_", ""));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var dp = go.AddComponent<DecalProjector>();
            dp.material = m;
            dp.size = new Vector3(size.x, size.y, depth);
            dp.pivot = Vector3.zero;
            dp.drawDistance = drawDistance;
            dp.fadeScale = 0.85f;
            return dp;
        }

        static Quaternion Floor(float yaw) => Quaternion.Euler(90f, yaw, 0f); // 아래로 투영, 글자 위쪽 = yaw 방향

        static void Scatter(Transform g, string file, int n, Rect area, float sMin, float sMax, float alpha, float dist = 40f)
        {
            var m = DecalMat(file, new Color(1f, 1f, 1f, alpha));
            for (int i = 0; i < n; i++)
            {
                float s = Mathf.Lerp(sMin, sMax, R());
                var p = new Vector3(Mathf.Lerp(area.xMin, area.xMax, R()), 0f, Mathf.Lerp(area.yMin, area.yMax, R()));
                // 칠한 표시(시작 지점 글자·하역문 빗금) 위에는 얼룩을 뿌리지 않는다 — 글자가 지워져 보였다
                bool onMark = false;
                foreach (var k in keepClear) if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(k.x, k.z)) < k.y + s * 0.5f) onMark = true;
                if (onMark) { i--; continue; }
                Decal(g, m, p, Floor(R() * 360f), new Vector2(s, s * Mathf.Lerp(0.7f, 1.3f, R())), 0.2f, dist);
            }
        }

        // (x, 반지름, z): 얼룩을 피할 칠한 표시 자리
        static readonly List<Vector3> keepClear = new List<Vector3>();

        static void BuildFloorDecals(Transform parent)
        {
            keepClear.Clear();
            var g = ShadowProtocolScenePolish.Group(parent, "FloorDecals");
            // 시작·탈출 지점: 짙은 사각 매트 대신 칠한 하역장 표시
            var pad = GameObject.Find("StartPad");
            if (pad != null) { var pr = pad.GetComponent<Renderer>(); if (pr != null) pr.enabled = false; }
            Vector3 start = new Vector3(-35.5f, 0f, -15f);
            if (pad != null) start = new Vector3(pad.transform.position.x, 0f, pad.transform.position.z);
            Decal(g, DecalMat("decal_bay.png", Color.white), start, Floor(30f), new Vector2(3.6f, 3.6f), 0.2f, 70f);
            keepClear.Add(new Vector3(start.x, 2.6f, start.z));
            keepClear.Add(new Vector3(-17.7f, 2.8f, -1f));

            // 야드(아스팔트)
            Decal(g, DecalMat("decal_hatch.png", Color.white), new Vector3(-17.7f, 0f, -1f), Floor(0f), new Vector2(2.6f, 5f), 0.2f, 70f);
            var tire = DecalMat("decal_tire.png", Color.white);
            Decal(g, tire, new Vector3(-22f, 0f, -2f), Floor(80f), new Vector2(9f, 2.2f), 0.2f, 60f);
            Decal(g, tire, new Vector3(-27.5f, 0f, 7f), Floor(104f), new Vector2(10f, 2.2f), 0.2f, 60f);
            Decal(g, tire, new Vector3(-30f, 0f, -8.5f), Floor(62f), new Vector2(8f, 2.2f), 0.2f, 60f);
            var lane = DecalMat("decal_line_white.png", Color.white);
            for (float z = -11f; z <= 13f; z += 4f)
                Decal(g, lane, new Vector3(-24.5f, 0f, z), Floor(0f), new Vector2(0.14f, 2.2f), 0.2f, 60f);
            var yl = DecalMat("decal_line_yellow.png", Color.white);
            Decal(g, yl, new Vector3(-19.2f, 0f, 3.5f), Floor(0f), new Vector2(0.14f, 26f), 0.2f, 70f); // 건물 앞 안전선
            var yard = new Rect(-38.5f, -18.5f, 19f, 37f);
            Scatter(g, "decal_oil_0.png", 5, yard, 0.8f, 2.2f, 1f);
            Scatter(g, "decal_oil_1.png", 4, yard, 0.8f, 2.0f, 1f);
            Scatter(g, "decal_grime.png", 7, yard, 3f, 6.5f, 1f, 55f);
            Scatter(g, "decal_crack.png", 6, yard, 1.4f, 3f, 1f);

            // 메인 홀(콘크리트)
            Decal(g, DecalMat("decal_zone_a.png", Color.white), new Vector3(-6.5f, 0f, 6.8f), Floor(90f), new Vector2(1.8f, 1.8f));
            Decal(g, DecalMat("decal_zone_b.png", Color.white), new Vector3(3.2f, 0f, -3.6f), Floor(90f), new Vector2(1.8f, 1.8f));
            Decal(g, DecalMat("decal_zone_c.png", Color.white), new Vector3(13.6f, 0f, 4f), Floor(90f), new Vector2(1.8f, 1.8f));
            Decal(g, yl, new Vector3(-8.2f, 0f, 2.2f), Floor(0f), new Vector2(0.12f, 7.6f));
            Decal(g, yl, new Vector3(-4.8f, 0f, -1f), Floor(0f), new Vector2(0.12f, 7.6f));
            Decal(g, yl, new Vector3(9f, 0f, 9.4f), Floor(90f), new Vector2(0.12f, 12f));
            var hall = new Rect(-14.5f, -10.5f, 29f, 21f);
            Scatter(g, "decal_oil_2.png", 5, hall, 0.6f, 1.6f, 0.85f);
            Scatter(g, "decal_grime.png", 6, hall, 2.5f, 5f, 0.8f);
            Scatter(g, "decal_crack.png", 4, hall, 1.2f, 2.4f, 0.8f);
            // 사무동·서버실
            Scatter(g, "decal_grime.png", 4, new Rect(-15f, 12.5f, 29f, 7f), 2f, 3.5f, 0.6f);
            Debug.Log($"[ShadowProtocol] 바닥 데칼 {g.childCount}개");
        }

        // ---------------------------------------------------------------- 벽 표지
        static Material SignMat(string name, string file, float nits)
        {
            var m = ShadowProtocolScenePolish.LitMat(name, Color.white, 0f, 0.45f);
            var t = Tex(file);
            m.SetTexture("_BaseColorMap", t);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", t);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static bool WallHit(Vector3 from, Vector3 dir, float maxDist, out RaycastHit hit)
        {
            if (Physics.Raycast(from, dir, out hit, maxDist, ~0, QueryTriggerInteraction.Ignore)) return true;
            Debug.LogWarning($"[ShadowProtocol] 벽을 못 찾음: {from} → {dir}");
            return false;
        }

        static void Plate(Transform g, string name, Material m, RaycastHit hit, Vector2 size)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(g, false);
            q.transform.SetPositionAndRotation(hit.point + hit.normal * 0.025f, Quaternion.LookRotation(-hit.normal, Vector3.up));
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            // 판 뒤 얇은 틀
            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(frame.GetComponent<Collider>());
            frame.name = name + "_Frame";
            frame.transform.SetParent(g, false);
            frame.transform.SetPositionAndRotation(hit.point + hit.normal * 0.012f, q.transform.rotation);
            frame.transform.localScale = new Vector3(size.x + 0.06f, size.y + 0.06f, 0.024f);
            frame.GetComponent<MeshRenderer>().sharedMaterial = ShadowProtocolScenePolish.LitMat("SignFrame", new Color(0.05f, 0.05f, 0.055f), 0.6f, 0.4f);
        }

        static void BuildWallSigns(Transform parent)
        {
            var g = ShadowProtocolScenePolish.Group(parent, "WallSigns");
            // 홀 서쪽 외벽(야드 쪽): 창고 번호 07 + 회사 간판
            if (WallHit(new Vector3(-30f, 3.3f, -8f), Vector3.right, 20f, out var h07))
                Decal(g, DecalMat("decal_number07.png", Color.white), h07.point, Quaternion.LookRotation(-h07.normal, Vector3.up), new Vector2(4.4f, 4.4f), 0.6f, 90f);
            if (WallHit(new Vector3(-30f, 4.7f, -5.2f), Vector3.right, 20f, out var hv))
                Plate(g, "Sign_Velos", SignMat("SignVelos", "sign_velos.png", 9f), hv, new Vector2(3.4f, 1.06f));
            // 홀 안 하역문 위 비상구
            if (WallHit(new Vector3(-8f, 4.9f, -1f), Vector3.left, 9f, out var he))
                Plate(g, "Sign_Exit_Loading", SignMat("SignExit", "sign_exit.png", 22f), he, new Vector2(0.6f, 0.225f));
            // 서버실 정문 옆(홀 쪽)
            if (WallHit(new Vector3(8.2f, 2.3f, 6f), Vector3.forward, 9f, out var hs))
                Plate(g, "Sign_Server", SignMat("SignServer", "sign_server.png", 6f), hs, new Vector2(0.9f, 0.375f));
            // 사무동 복도 끝 비상구(서쪽 문 쪽을 향해)
            if (WallHit(new Vector3(-10f, 2.9f, 14.5f), Vector3.left, 8f, out var ho))
                Plate(g, "Sign_Exit_Office", SignMat("SignExit", "sign_exit.png", 22f), ho, new Vector2(0.5f, 0.19f));
            Debug.Log($"[ShadowProtocol] 벽 표지 {g.childCount}개");
        }

        // ---------------------------------------------------------------- 서버실 레시피 진열장
        static void BuildVaultCase()
        {
            var goal = GameObject.Find("Goal_DataCore");
            if (goal == null) { Debug.LogWarning("[ShadowProtocol] Goal_DataCore 없음"); return; }
            var old = goal.transform.Find("VaultCase");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var oldCrown = goal.transform.Find("Crown_Haewol");
            if (oldCrown != null) Object.DestroyImmediate(oldCrown.gameObject);
            var gz = goal.GetComponent<GoalZone>();
            var core = goal.transform.Find("Core");
            if (core != null) core.gameObject.SetActive(false);
            // 목표 자리의 데이터 코어 단말기(초록 반투명으로 보이던 큰 물체)는 이야기 2판부터 진열장으로 바뀐다
            var term = goal.transform.Find("Terminal");
            if (term != null) term.gameObject.SetActive(false);
            var root = new GameObject("VaultCase").transform;
            root.SetParent(goal.transform, false);
            // 명판(로컬 -Z)이 레이저 격자 입구 쪽(코어에서 (-0.72, -0.694) 방향)을 보게 돌린다.
            // 축 정렬(1판)이면 마지막 레이저 칸(코어에서 0.75 m)이 받침 모서리(0.57 m)+몸 반경에 막혀 서지 못하고 빔이 다시 켜져 경보가 울렸다(2026-12-11 잠입 플레이).
            root.rotation = Quaternion.LookRotation(-new Vector3(-0.72f, 0f, -0.694f).normalized, Vector3.up);

            var steel = ShadowProtocolScenePolish.LitMat("CaseSteel", new Color(0.05f, 0.055f, 0.06f), 0.8f, 0.55f);
            var velvet = ShadowProtocolScenePolish.LitMat("CaseVelvet", new Color(0.018f, 0.024f, 0.06f), 0f, 0.15f); // 짙은 남색: 금빛이 드러나게
            // 이야기 3판: 빨간 양철 소스통 + 손글씨 레시피 카드(텍스처는 Tools/gen_interior_textures.py)
            var tin = ShadowProtocolScenePolish.LitMat("RecipeTin", new Color(0.62f, 0.07f, 0.04f), 0.55f, 0.62f);
            var tinRim = ShadowProtocolScenePolish.LitMat("RecipeTinRim", new Color(0.78f, 0.74f, 0.66f), 1f, 0.7f);
            var paperBack = ShadowProtocolScenePolish.LitMat("RecipePaper", new Color(0.86f, 0.8f, 0.64f), 0f, 0.2f);
            var chili = ShadowProtocolScenePolish.LitMat("RecipeChili", new Color(0.55f, 0.04f, 0.02f), 0f, 0.75f);
            var cardMat = InteriorSign("RecipeCard", "recipe_card.png", 0.15f); // 1.2는 진열장 위 조명과 겹쳐 하얗게 날아갔다
            var tinLabel = InteriorSign("RecipeTinLabel", "recipe_tin_label.png", 0.25f);
            // 미색 종이(반사율 약 0.85)가 위 조명을 향해 젖혀져 있어 주변보다 몇 배 밝게 하얗게 보였다 → 바탕 색 배율로 낮춘다
            cardMat.SetColor("_BaseColor", new Color(0.58f, 0.55f, 0.5f));
            HDMaterial.ValidateMaterial(cardMat);
            // 1판(매끈함 0.97)은 레이저가 화면 공간 반사로 번져 깨진 유리 조각처럼 보였다 → 0.88, 투명 SSR 끔
            var glass = ShadowProtocolScenePolish.LitMat("CaseGlass", new Color(0.8f, 0.9f, 1f, 0.07f), 0f, 0.88f);
            glass.SetFloat("_ReceivesSSRTransparent", 0f);
            glass.SetFloat("_SurfaceType", 1f);
            glass.SetFloat("_BlendMode", 0f);
            glass.SetFloat("_EnableFogOnTransparent", 1f);
            HDMaterial.ValidateMaterial(glass);

            // 받침(충돌체 있음 — 진열품을 뚫고 들어가지 않게)
            var plinth = Part(root, "Plinth", PrimitiveType.Cube, new Vector3(0f, 0.625f, 0f), new Vector3(0.8f, 0.85f, 0.8f), steel, true);
            // 충돌체는 0.6 m 폭(보이는 받침보다 10 cm씩 안쪽): 몸 반경 0.35 m로 마지막 레이저 칸(0.75 m)에 서면 몸 표면이 받침 면에 닿는다
            var pbc = plinth.GetComponent<BoxCollider>();
            if (pbc != null) pbc.size = new Vector3(0.75f, 1f, 0.75f);
            Part(root, "PlinthTrim", PrimitiveType.Cube, new Vector3(0f, 1.06f, 0f), new Vector3(0.84f, 0.03f, 0.84f), steel, false);
            Part(root, "Cushion", PrimitiveType.Cube, new Vector3(0f, 1.095f, 0f), new Vector3(0.42f, 0.04f, 0.42f), velvet, false);
            var gl = Part(root, "Glass", PrimitiveType.Cube, new Vector3(0f, 1.33f, 0f), new Vector3(0.64f, 0.5f, 0.64f), glass, false);
            gl.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            // 유리 모서리 틀
            foreach (float sx in new[] { -0.32f, 0.32f })
                foreach (float sz in new[] { -0.32f, 0.32f })
                    Part(root, "GlassPost", PrimitiveType.Cube, new Vector3(sx, 1.33f, sz), new Vector3(0.02f, 0.5f, 0.02f), steel, false);
            Part(root, "GlassTop", PrimitiveType.Cube, new Vector3(0f, 1.585f, 0f), new Vector3(0.66f, 0.012f, 0.66f), steel, false);
            // 이름표(문 쪽 = -Z)
            var plate = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.name = "CaseLabel";
            plate.transform.SetParent(root, false);
            plate.transform.localPosition = new Vector3(0f, 0.82f, -0.402f);
            plate.transform.localScale = new Vector3(0.42f, 0.13f, 1f);
            plate.GetComponent<MeshRenderer>().sharedMaterial = SignMat("SignCase", "sign_case.png", 4f);

            // 레시피(회수하면 사라지는 GoalZone.visual): 진열대 위에서 천천히 돈다
            var oldRecipe = goal.transform.Find("Recipe_Mother");
            if (oldRecipe != null) Object.DestroyImmediate(oldRecipe.gameObject);
            var crown = new GameObject("Recipe_Mother").transform;
            crown.SetParent(goal.transform, false);
            crown.localPosition = new Vector3(0f, 1.115f, 0f);
            Part(crown, "TinBody", PrimitiveType.Cube, new Vector3(0f, 0.045f, 0f), new Vector3(0.22f, 0.09f, 0.14f), tin, false);
            Part(crown, "TinRim", PrimitiveType.Cube, new Vector3(0f, 0.092f, 0f), new Vector3(0.226f, 0.008f, 0.146f), tinRim, false);
            // 열린 뚜껑: 뒤쪽 모서리에 세워 살짝 젖힘
            var lid = Part(crown, "TinLid", PrimitiveType.Cube, new Vector3(0f, 0.165f, 0.078f), new Vector3(0.226f, 0.15f, 0.01f), tin, false);
            lid.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            var label = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(label.GetComponent<Collider>());
            label.name = "TinLabel";
            label.transform.SetParent(crown, false);
            label.transform.localPosition = new Vector3(0f, 0.045f, -0.0712f);
            label.transform.localScale = new Vector3(0.2f, 0.075f, 1f);
            label.GetComponent<MeshRenderer>().sharedMaterial = tinLabel;
            // 레시피 카드: 통에 꽂혀 뒤로 15° 젖힘(앞면 = 로컬 -Z 쪽 쿼드, 뒤는 종이 판)
            var cardRoot = new GameObject("RecipeCard").transform;
            cardRoot.SetParent(crown, false);
            cardRoot.localPosition = new Vector3(0f, 0.16f, 0.005f);
            cardRoot.localRotation = Quaternion.Euler(15f, 0f, 0f);
            Part(cardRoot, "CardBack", PrimitiveType.Cube, new Vector3(0f, 0f, 0.0018f), new Vector3(0.204f, 0.137f, 0.003f), paperBack, false);
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(face.GetComponent<Collider>());
            face.name = "CardFace";
            face.transform.SetParent(cardRoot, false);
            face.transform.localScale = new Vector3(0.2f, 0.1333f, 1f);
            face.GetComponent<MeshRenderer>().sharedMaterial = cardMat;
            // 말린 고추 두 개(쿠션 위)
            var c1 = Part(crown, "Chili", PrimitiveType.Capsule, new Vector3(0.14f, 0.012f, -0.09f), new Vector3(0.022f, 0.045f, 0.022f), chili, false);
            c1.transform.localRotation = Quaternion.Euler(0f, 35f, 90f);
            var c2 = Part(crown, "Chili", PrimitiveType.Capsule, new Vector3(-0.15f, 0.012f, -0.07f), new Vector3(0.02f, 0.04f, 0.02f), chili, false);
            c2.transform.localRotation = Quaternion.Euler(0f, -50f, 90f);
            if (gz != null)
            {
                Undo.RecordObject(gz, "Recipe visual");
                gz.visual = crown;
                gz.spinSpeed = 10f;
                gz.bobHeight = 0f;
                // 진열장 천장 안쪽 조명: 레시피를 위에서 따뜻하게 비춘다(레이저의 붉은 빛보다 밝게)
                if (gz.glow != null)
                {
                    // 종이 카드는 금관(금속)보다 빛을 많이 되돌려 2.5에서는 하얗게 날아갔다 → 0.6, 앞쪽에서 비스듬히
                    gz.glow.color = new Color(1f, 0.93f, 0.82f);
                    gz.glow.intensity = 0.6f;
                    gz.glow.transform.localPosition = new Vector3(0f, 1.56f, -0.27f);
                    EditorUtility.SetDirty(gz.glow);
                }
                EditorUtility.SetDirty(gz);
            }
            Debug.Log("[ShadowProtocol] 서버실 목표: 레시피 진열장");
        }

        static GameObject Part(Transform parent, string name, PrimitiveType t, Vector3 lp, Vector3 ls, Material m, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(t);
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            go.transform.localScale = ls;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>실내 텍스처(Textures/Interior) 판 재질: 글이 어둠 속에서도 읽히게 약하게 발광</summary>
        static Material InteriorSign(string name, string file, float nits)
        {
            var m = ShadowProtocolScenePolish.LitMat(name, Color.white, 0f, 0.35f);
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ShadowProtocol/Textures/Interior/" + file);
            if (t == null) Debug.LogWarning("[ShadowProtocol] 텍스처 없음: " + file);
            m.SetTexture("_BaseColorMap", t);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", t);
            HDMaterial.ValidateMaterial(m);
            return m;
        }
    }
}

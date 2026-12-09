using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 그래픽 다듬기 2026-12-09(사용자 "어쌔신 크리드 그래픽 수준", "밤이라는 것만 보이면 되고 실내와 실외 구별 잘되게").
    /// 레벨을 다시 만들지 않고 씬에 'ScenePolish' 묶음을 덧붙인다(다시 실행하면 지우고 새로 만든다).
    /// - 실외: 별·은하수·달이 있는 밤하늘 HDRI(직접 생성), 달이 보이는 방향에서 오는 달빛, 먼 건물 창 불빛·고층 실루엣
    /// - 실내: 홀 골함석 천장 + 철골 보 + 천창 3줄(천창으로 달빛 줄기), 실내에만 먼지 안개, 사무동 격자 천장·형광등 패널
    /// 천장은 아래쪽 한 면만 그린다 → 카메라가 천장 위로 올라가거나 내려다보기 모드에서는 보이지 않아 시야를 막지 않는다.
    /// 그림자는 양면(TwoSided)이라 천창 밖 조명은 천창으로만 들어온다. 충돌체는 없다(카메라·게임 판정과 무관).
    /// 실행: Unity -batchmode -quit -executeMethod ShadowProtocol.EditorTools.ShadowProtocolScenePolish.ApplyBatch
    /// </summary>
    public static class ShadowProtocolScenePolish
    {
        public const string TexFolder = "Assets/ShadowProtocol/Textures/Polish";
        public const string MatFolder = "Assets/ShadowProtocol/Materials/Polish";
        public const string SkyPath = TexFolder + "/NightSky.exr";

        // 달: 시작 방향(북동, 주인공이 처음 보는 쪽) 하늘 28도. 달빛도 여기서 온다 → 주인공이 달을 등진 실루엣
        public const float MoonYaw = 30f, MoonElevation = 28f, MoonRadiusDeg = 1.6f;
        public static Vector3 MoonDir
        {
            get
            {
                float y = MoonYaw * Mathf.Deg2Rad, e = MoonElevation * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(y) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(y) * Mathf.Cos(e));
            }
        }

        // 홀(높이 6m)·사무동(3.5m) 범위(ShadowProtocolLevelLayout과 같은 값)
        const float HallX0 = -16f, HallX1 = 16f, HallZ0 = -12f, HallZ1 = 11.5f, HallY = 6f;
        const float AnnexZ0 = 11.5f, AnnexZ1 = 20f, AnnexY = 3.5f;
        // 천창: 트러스(z -6, 5.5)를 피한 세 줄
        static readonly float[] SkylightZ = { -9f, -0.4f, 8.6f };
        const float SkylightHalfW = 0.8f, SkylightX0 = -13f, SkylightX1 = 13f;

        public static void ApplyBatch()
        {
            MakeSkyTexture();
            EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            Apply();
            ShadowProtocolHDRP.ApplyToOpenSceneMenu(); // 새 조명 물리 단위 변환 + 볼륨(HDRI 하늘) + 저장
        }

        [MenuItem("ShadowProtocol/Graphics Polish (밤하늘·천장·천창)")]
        public static void ApplyMenu()
        {
            MakeSkyTexture();
            Apply();
            ShadowProtocolHDRP.ApplyToOpenSceneMenu();
        }

        static void Apply()
        {
            EnsureFolder(TexFolder);
            EnsureFolder(MatFolder);
            var old = GameObject.Find("ScenePolish");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("ScenePolish").transform;

            // 달빛 방향
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (l.type == LightType.Directional) l.transform.rotation = Quaternion.LookRotation(-MoonDir, Vector3.up);

            var steel = LitMat("PolishSteel", new Color(0.06f, 0.065f, 0.07f), 0.85f, 0.42f);
            BuildHallCeiling(root, steel);
            BuildAnnexCeiling(root);
            BuildSkyline(root);
            int n = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Length;
            Debug.Log($"[ShadowProtocol] 그래픽 다듬기: 천장·천창·달빛 줄기·실내 안개·사무동 천장·먼 건물 창불 적용 (렌더러 {n}개)");
        }

        // ---------------------------------------------------------------- 홀 천장·천창
        static void BuildHallCeiling(Transform root, Material steel)
        {
            var g = Group(root, "HallCeiling");
            // 골함석 아랫면: 벽 재질을 어둡게
            Material wallMat = null;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                if (r.name == "Wall_S") { wallMat = r.sharedMaterial; break; }
            var ceilMat = wallMat != null ? new Material(wallMat) : LitMat("HallCeilingBase", new Color(0.2f, 0.2f, 0.22f), 0.5f, 0.3f);
            if (ceilMat.HasProperty("_BaseColor")) ceilMat.SetColor("_BaseColor", ceilMat.GetColor("_BaseColor") * 0.5f);
            ceilMat = SaveMat(ceilMat, "HallCeiling");

            // 천창 줄을 뺀 직사각형들
            var rects = new List<Rect>();
            float z = HallZ0;
            foreach (float sz in SkylightZ)
            {
                rects.Add(Rect.MinMaxRect(HallX0, z, HallX1, sz - SkylightHalfW));
                rects.Add(Rect.MinMaxRect(HallX0, sz - SkylightHalfW, SkylightX0, sz + SkylightHalfW));
                rects.Add(Rect.MinMaxRect(SkylightX1, sz - SkylightHalfW, HallX1, sz + SkylightHalfW));
                z = sz + SkylightHalfW;
            }
            rects.Add(Rect.MinMaxRect(HallX0, z, HallX1, HallZ1));
            CeilingMesh(g, "Ceiling", rects, HallY, ceilMat, 3f);

            // 철골 보: x 방향 4m 간격, z를 가로지른다(천창 위를 지나며 빛줄기에 그림자 줄무늬)
            for (float x = -12f; x <= 12.01f; x += 4f)
                Beam(g, "Purlin", new Vector3(x, HallY - 0.2f, (HallZ0 + HallZ1) * 0.5f), new Vector3(0.22f, 0.36f, HallZ1 - HallZ0), steel);
            // 천창 테두리와 창살(1.5m)
            foreach (float sz in SkylightZ)
            {
                foreach (float e in new[] { -SkylightHalfW, SkylightHalfW })
                    Beam(g, "SkylightRail", new Vector3(0f, HallY - 0.05f, sz + e), new Vector3(SkylightX1 - SkylightX0, 0.12f, 0.1f), steel);
                for (float x = SkylightX0; x <= SkylightX1 + 0.01f; x += 1.3f)
                    Beam(g, "SkylightMullion", new Vector3(x, HallY - 0.03f, sz), new Vector3(0.06f, 0.08f, SkylightHalfW * 2f), steel);
            }

            // 천창 달빛: 천창 바로 아래에서 달 반대 방향으로 쏘는 상자형(평행광) 조명. 단면 = 천창 모양(긴 직사각형)이라
            // 실내 안개 속에 천창 그대로의 빛줄기가 생기고, 바깥 하늘에는 빛이 새지 않는다. 철골 보·창살이 줄무늬 그림자를 만든다.
            var shafts = Group(root, "MoonShafts");
            Vector3 f = -MoonDir;
            Vector3 up = Vector3.Cross(f, Vector3.right).normalized; // 로컬 x(너비)가 월드 x를 따르게
            foreach (float sz in SkylightZ)
            {
                var go = new GameObject("Shaft");
                go.transform.SetParent(shafts, false);
                go.transform.position = new Vector3((SkylightX0 + SkylightX1) * 0.5f, HallY - 0.08f, sz);
                go.transform.rotation = Quaternion.LookRotation(f, up);
                var l = go.AddComponent<Light>();
                l.type = LightType.Box;
                l.color = ShadowProtocolHDRP.MoonColor;
                l.range = 30f;
                l.shadows = LightShadows.Soft;
                var hd = go.AddComponent<HDAdditionalLightData>();
                HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd);
                hd.shapeWidth = (SkylightX1 - SkylightX0) * Mathf.Sqrt(1f - f.x * f.x);
                hd.shapeHeight = SkylightHalfW * 2f * Mathf.Sqrt(1f - f.z * f.z) + 0.2f;
            }

            // 실내 먼지 안개(바깥은 맑은 밤공기, 안은 빛줄기가 보이는 탁한 공기)
            var fogGO = new GameObject("IndoorDustFog");
            fogGO.transform.SetParent(root, false);
            fogGO.transform.position = new Vector3((HallX0 + HallX1) * 0.5f, HallY * 0.5f, (HallZ0 + HallZ1) * 0.5f);
            var fog = fogGO.AddComponent<LocalVolumetricFog>();
            fog.parameters.size = new Vector3(HallX1 - HallX0 - 0.6f, HallY, HallZ1 - HallZ0 - 0.6f);
            fog.parameters.meanFreePath = 48f;
            fog.parameters.albedo = new Color(0.86f, 0.83f, 0.78f);
            fog.parameters.positiveFade = new Vector3(0.05f, 0.1f, 0.05f);
            fog.parameters.negativeFade = new Vector3(0.05f, 0.02f, 0.05f);
        }

        // ---------------------------------------------------------------- 사무동 천장
        static void BuildAnnexCeiling(Transform root)
        {
            var g = Group(root, "AnnexCeiling");
            var tile = TileTexture();
            var tileMat = LitMat("AnnexCeilingTile", new Color(0.62f, 0.63f, 0.62f), 0f, 0.12f);
            tileMat.SetTexture("_BaseColorMap", tile);
            HDMaterial.ValidateMaterial(tileMat);
            CeilingMesh(g, "Ceiling", new List<Rect> { Rect.MinMaxRect(HallX0, AnnexZ0, HallX1, AnnexZ1) }, AnnexY, tileMat, 1.2f);

            // 형광등 패널 + 아래로 비추는 조명(그림자 없음). 서버실은 어둡고 차갑게 비워 둔다.
            var panelMat = LitMat("AnnexLightPanel", new Color(0.9f, 0.92f, 0.95f), 0f, 0.6f);
            HDMaterial.SetUseEmissiveIntensity(panelMat, true);
            HDMaterial.SetEmissiveColor(panelMat, new Color(0.92f, 0.96f, 1f));
            HDMaterial.SetEmissiveIntensity(panelMat, 650f, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(panelMat);
            var lights = Group(root, "CeilingPanels");
            var spots = new[] { new Vector2(-11f, 17.1f), new Vector2(-3.3f, 17.1f), new Vector2(3f, 17.1f), new Vector2(-12f, 12.9f), new Vector2(-5.5f, 12.9f), new Vector2(0.5f, 12.9f) };
            foreach (var s in spots)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.name = "LightPanel";
                q.transform.SetParent(g, false);
                q.transform.position = new Vector3(s.x, AnnexY - 0.02f, s.y);
                q.transform.localScale = new Vector3(1.2f, 0.03f, 0.6f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = panelMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                var lg = new GameObject("PanelLight");
                lg.transform.SetParent(lights, false);
                lg.transform.position = new Vector3(s.x, AnnexY - 0.08f, s.y);
                lg.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(0.92f, 0.96f, 1f);
                l.range = 6f;
                l.spotAngle = 140f;
                l.shadows = LightShadows.None;
            }
        }

        // ---------------------------------------------------------------- 먼 건물 창 불빛·고층 실루엣
        static void BuildSkyline(Transform root)
        {
            var g = Group(root, "Skyline");
            var win = WindowTexture(out var winBase);
            var mat = LitMat("FarWindows", Color.white, 0.2f, 0.55f);
            mat.SetTexture("_BaseColorMap", winBase);
            HDMaterial.SetUseEmissiveIntensity(mat, true);
            HDMaterial.SetEmissiveColor(mat, Color.white);
            HDMaterial.SetEmissiveIntensity(mat, 14f, EmissiveIntensityUnit.Nits);
            mat.SetTexture("_EmissiveColorMap", win);
            mat.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(mat);

            // 기존 먼 건물에 레벨 쪽 면마다 창 면을 붙인다
            var far = GameObject.Find("FarBuildings");
            var boxes = new List<(Vector3 c, Vector3 s)>();
            if (far != null) foreach (Transform t in far.transform) boxes.Add((t.position, t.lossyScale));
            // 더 먼 고층 링(안개 너머로 창불만 아른거린다)
            var rnd = new System.Random(7);
            var tower = LitMat("FarTower", new Color(0.03f, 0.035f, 0.045f), 0.1f, 0.3f);
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2f + (float)rnd.NextDouble() * 0.25f;
                float rad = 105f + (float)rnd.NextDouble() * 45f;
                float h = 18f + (float)rnd.NextDouble() * 42f;
                var s = new Vector3(14f + (float)rnd.NextDouble() * 16f, h, 14f + (float)rnd.NextDouble() * 16f);
                var c = new Vector3(Mathf.Sin(a) * rad, h * 0.5f, Mathf.Cos(a) * rad);
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(b.GetComponent<Collider>());
                b.name = "FarTower";
                b.transform.SetParent(g, false);
                b.transform.position = c;
                b.transform.localScale = s;
                var br = b.GetComponent<MeshRenderer>();
                br.sharedMaterial = tower;
                br.shadowCastingMode = ShadowCastingMode.Off;
                boxes.Add((c, s));
                if (h > 40f) // 항공 장애등
                {
                    var red = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Object.DestroyImmediate(red.GetComponent<Collider>());
                    red.name = "AviationLight";
                    red.transform.SetParent(g, false);
                    red.transform.position = c + Vector3.up * (h * 0.5f + 0.4f);
                    red.transform.localScale = Vector3.one * 0.8f;
                    var rm = LitMat("AviationRed", new Color(0.3f, 0.02f, 0.02f), 0f, 0.5f);
                    HDMaterial.SetUseEmissiveIntensity(rm, true);
                    HDMaterial.SetEmissiveColor(rm, new Color(1f, 0.08f, 0.05f));
                    HDMaterial.SetEmissiveIntensity(rm, 400f, EmissiveIntensityUnit.Nits);
                    HDMaterial.ValidateMaterial(rm);
                    var rr = red.GetComponent<MeshRenderer>();
                    rr.sharedMaterial = rm;
                    rr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            foreach (var (c, s) in boxes)
            {
                var faces = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
                foreach (var n in faces)
                {
                    if (Vector3.Dot(n, -new Vector3(c.x, 0f, c.z)) <= 0f) continue;
                    float w = Mathf.Abs(n.x) > 0.5f ? s.z : s.x;
                    var q = new GameObject("Windows");
                    q.transform.SetParent(g, false);
                    q.transform.position = c + Vector3.Scale(n, s * 0.5f) + n * 0.03f;
                    q.transform.rotation = Quaternion.LookRotation(-n, Vector3.up);
                    var mf = q.AddComponent<MeshFilter>();
                    mf.sharedMesh = FacadeQuad(w * 0.92f, s.y * 0.9f);
                    var mr = q.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        // ---------------------------------------------------------------- 밤하늘 HDRI
        /// <summary>별(밝기 지수 분포·색온도 차이), 은하수, 지평선 빛공해, 달(원반·바다 무늬·주변 달무리)을 위경도 EXR로 만든다.
        /// 바탕 그라디언트는 이전 GradientSky 값과 같아 주변광(앰비언트)은 거의 그대로다.</summary>
        public static void MakeSkyTexture()
        {
            EnsureFolder(TexFolder);
            const int W = 4096, H = 2048;
            var px = new Color[W * H];
            Color top = new Color(0.006f, 0.009f, 0.020f), mid = new Color(0.068f, 0.058f, 0.054f), bot = new Color(0.010f, 0.010f, 0.012f);
            Vector3 band = new Vector3(0.35f, 0.55f, 0.76f).normalized;
            Vector3 moon = MoonDir;
            float moonR = MoonRadiusDeg * Mathf.Deg2Rad;
            for (int y = 0; y < H; y++)
            {
                float el = (0.5f - (y + 0.5f) / H) * Mathf.PI;
                float sy = Mathf.Sin(el), cy = Mathf.Cos(el);
                for (int x = 0; x < W; x++)
                {
                    float ph = ((x + 0.5f) / W - 0.5f) * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(ph) * cy, sy, Mathf.Cos(ph) * cy);
                    Color c = sy >= 0f ? Color.Lerp(mid, top, Mathf.Clamp01(sy * 2.2f)) : Color.Lerp(mid, bot, Mathf.Clamp01(-sy * 2.2f));
                    if (sy > 0f)
                    {
                        float bd = Vector3.Dot(d, band);
                        float mw = Mathf.Exp(-(bd * bd) / (0.17f * 0.17f));
                        float nz = Mathf.PerlinNoise(ph * 3.1f + 10f, el * 6.3f + 5f) * 0.7f + Mathf.PerlinNoise(ph * 9f, el * 17f) * 0.3f;
                        float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sy - 0.05f) / 0.35f));
                        c += new Color(0.55f, 0.6f, 0.75f) * (0.0075f * mw * nz * nz * fade);
                    }
                    // 달
                    float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, moon), -1f, 1f));
                    if (ang < 0.5f)
                    {
                        float halo = 0.05f * Mathf.Exp(-Mathf.Pow(ang / (4f * Mathf.Deg2Rad), 2f)) + 0.012f * Mathf.Exp(-Mathf.Pow(ang / (16f * Mathf.Deg2Rad), 2f));
                        c += new Color(0.72f, 0.8f, 1f) * halo;
                        if (ang < moonR * 1.02f)
                        {
                            float r = ang / moonR;
                            float limb = Mathf.Sqrt(Mathf.Max(0f, 1f - r * r));
                            float maria = 0.72f + 0.28f * Mathf.PerlinNoise(d.x * 260f + 3f, d.y * 260f + d.z * 130f);
                            float edge = Mathf.Clamp01((1.02f - r) / 0.04f);
                            c += new Color(0.9f, 0.93f, 1f) * (3.2f * (0.55f + 0.45f * limb) * maria * edge);
                        }
                    }
                    px[y * W + x] = c;
                }
            }
            // 별: 위쪽 반구, 지평선 근처는 빛공해로 흐려진다
            var rnd = new System.Random(20261209);
            for (int i = 0; i < 9000; i++)
            {
                float u = (float)rnd.NextDouble();
                float v = (float)rnd.NextDouble();
                float sinEl = v; // 반구에서 고르게
                float el = Mathf.Asin(sinEl);
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sinEl - 0.04f) / 0.3f));
                double rr = rnd.NextDouble();
                float b = (0.015f + 2.2f * (float)System.Math.Pow(rr, 9.0)) * fade;
                if (b < 0.004f) continue;
                float t = (float)rnd.NextDouble();
                Color sc = t < 0.25f ? new Color(0.75f, 0.85f, 1f) : t < 0.8f ? new Color(1f, 0.98f, 0.95f) : new Color(1f, 0.85f, 0.65f);
                float fx = u * W, fy = (0.5f - el / Mathf.PI) * H;
                float sig = 0.55f + 0.5f * Mathf.Clamp01(b);
                int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                for (int oy = -2; oy <= 2; oy++)
                    for (int ox = -2; ox <= 2; ox++)
                    {
                        int xx = (x0 + ox + W) % W, yy = y0 + oy;
                        if (yy < 0 || yy >= H) continue;
                        float dx = xx + 0.5f - fx, dy = yy + 0.5f - fy;
                        if (dx > W / 2) dx -= W; else if (dx < -W / 2) dx += W;
                        float wgt = Mathf.Exp(-(dx * dx + dy * dy) / (2f * sig * sig));
                        px[yy * W + xx] += sc * (b * wgt);
                    }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true);
            tex.SetPixels(px);
            tex.Apply();
            System.IO.File.WriteAllBytes(SkyPath, tex.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat | Texture2D.EXRFlags.CompressZIP));
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(SkyPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(SkyPath);
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            imp.sRGBTexture = false;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            Debug.Log("[ShadowProtocol] 밤하늘 HDRI 생성: " + SkyPath);
        }

        // ---------------------------------------------------------------- 텍스처
        static Texture2D TileTexture()
        {
            string path = TexFolder + "/CeilingTile.png";
            const int S = 256;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var rnd = new System.Random(3);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    bool grid = x < 6 || y < 6;
                    float n = 0.93f + 0.07f * Mathf.PerlinNoise(x * 0.11f, y * 0.11f) - (float)rnd.NextDouble() * 0.04f;
                    float v = grid ? 0.42f : n;
                    t.SetPixel(x, y, new Color(v, v, v * 0.98f, 1f));
                }
            t.Apply();
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>16×16칸 창(한 칸 3.2m×3.2m, 층마다 가로로 긴 창). 28%만 켜져 있고 색온도·밝기가 제각각. 발광 맵과 바탕(어두운 유리) 맵</summary>
        static Texture2D WindowTexture(out Texture2D baseMap)
        {
            string path = TexFolder + "/FarWindows_Emissive.png", bpath = TexFolder + "/FarWindows_Base.png";
            const int S = 1024, N = 16, C = S / N;
            var e = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var b = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var rnd = new System.Random(11);
            var lit = new Color[N, N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    double p = rnd.NextDouble();
                    if (p < 0.22)
                    {
                        float k = 0.35f + 0.65f * (float)rnd.NextDouble();
                        Color col = rnd.NextDouble() < 0.7 ? new Color(1f, 0.78f, 0.5f) : new Color(0.7f, 0.85f, 1f);
                        lit[i, j] = col * k;
                    }
                    else lit[i, j] = Color.black;
                }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int i = x / C, j = y / C, lx = x % C, ly = y % C;
                    bool glass = lx > C * 0.2f && lx < C * 0.8f && ly > C * 0.3f && ly < C * 0.72f;
                    e.SetPixel(x, y, glass ? lit[i, j] : Color.black);
                    float bb = glass ? 0.05f : 0.09f;
                    b.SetPixel(x, y, new Color(bb, bb, bb * 1.1f, 1f));
                }
            e.Apply(); b.Apply();
            System.IO.File.WriteAllBytes(path, e.EncodeToPNG());
            System.IO.File.WriteAllBytes(bpath, b.EncodeToPNG());
            Object.DestroyImmediate(e); Object.DestroyImmediate(b);
            AssetDatabase.ImportAsset(path); AssetDatabase.ImportAsset(bpath);
            baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(bpath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------- 도우미
        /// <summary>아래를 향한 한 면 천장(UV는 월드 좌표/uvScale m). 그림자는 양면.</summary>
        static void CeilingMesh(Transform parent, string name, List<Rect> rects, float y, Material m, float uvScale)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            foreach (var r in rects)
            {
                if (r.width <= 0.01f || r.height <= 0.01f) continue;
                int i = v.Count;
                v.Add(new Vector3(r.xMin, y, r.yMin)); v.Add(new Vector3(r.xMax, y, r.yMin)); v.Add(new Vector3(r.xMax, y, r.yMax)); v.Add(new Vector3(r.xMin, y, r.yMax));
                foreach (var p in v.GetRange(i, 4)) uv.Add(new Vector2(p.x / uvScale, p.z / uvScale));
                tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); // 법선 아래(cross(b-a,c-a).y < 0)
            }
            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            if (mesh.normals.Length > 0 && mesh.normals[0].y > 0f) { tri.Reverse(); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.TwoSided;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        static Mesh FacadeQuad(float w, float h)
        {
            var m = new Mesh { name = "Facade" };
            m.vertices = new[] { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0) };
            float u = w / 51.2f, vv = h / 51.2f; // 텍스처 한 장 = 16칸 × 3.2m
            m.uv = new[] { new Vector2(0, 0), new Vector2(u, 0), new Vector2(u, vv), new Vector2(0, vv) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 }; // -z(LookRotation(-n)의 뒤) 쪽에서 보이게 → 아래에서 확인 후 뒤집음
            m.RecalculateNormals();
            if (m.normals[0].z > 0f) { m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; m.RecalculateNormals(); }
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        static void Beam(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(b.GetComponent<Collider>());
            b.name = name;
            b.transform.SetParent(parent, false);
            b.transform.position = pos;
            b.transform.localScale = size;
            var r = b.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.On;
            GameObjectUtility.SetStaticEditorFlags(b, StaticEditorFlags.BatchingStatic);
        }

        static Material LitMat(string name, Color c, float metallic, float smooth)
        {
            string path = $"{MatFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material SaveMat(Material src, string name)
        {
            string path = $"{MatFolder}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(src, path);
            HDMaterial.ValidateMaterial(src);
            return src;
        }

        static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}

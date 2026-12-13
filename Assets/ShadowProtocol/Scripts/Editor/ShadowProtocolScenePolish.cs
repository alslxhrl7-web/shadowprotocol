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
            ShadowProtocolSceneBuilder.PierPrepare(); // 2026-12-11: 바다 자리에 선 먼 건물을 치운다
            ShadowProtocolScenePolishHarbor.Build(root); // 2026-12-13: 상자 실루엣(BuildSkyline) → Blender 항구 건물·먼 도시 고층
            ShadowProtocolScenePolishProps.Build(root); // 2026-12-11: 달·데칼·표지·레시피 진열장·그리기 거리
            ShadowProtocolScenePolishInterior.Build(root); // 2026-12-11: 사무동 벽 마감·문·비닐 바닥·실내 소품
            ShadowProtocolScenePolishRamps.Build(root); // 2026-12-11 플레이 점검: 회색 상자 경사로 → 미끄럼 방지 철판
            ShadowProtocolSceneBuilder.BuildPier(root); // 2026-12-11: 서쪽 부두(바다·화물선·크레인) + 시작·탈출 지점 이동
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
        // ---------------------------------------------------------------- 먼 도시·항구(2026-12-11 2판)
        // 1판: 탑 16개가 민짜 상자였고 반지름 105~150m라 카메라 그리기 거리(100m)에 비스듬히 잘려 하늘에 "삼각형"이 떠 보였다.
        // 2판: 그리기 거리 340m(Apply), 탑은 층 후퇴·옥상 설비·물탱크·안테나·꼭대기 조명 띠, 북서쪽 항구에 컨테이너 크레인 3기.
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
            var tower = LitMat("FarTower", new Color(0.03f, 0.035f, 0.045f), 0.1f, 0.3f);
            var roof = LitMat("FarRoof", new Color(0.045f, 0.047f, 0.05f), 0.3f, 0.35f);
            var red = EmisMat("AviationRed", new Color(1f, 0.08f, 0.05f), 400f);
            var crownMat = EmisMat("FarCrown", new Color(0.75f, 0.88f, 1f), 40f);
            var rnd = new System.Random(7);
            float R() => (float)rnd.NextDouble();

            // 기존 먼 창고(낮은 건물)에 창 면 + 옥상 난간·설비
            var far = GameObject.Find("FarBuildings");
            var boxes = new List<(Vector3 c, Vector3 s)>();
            if (far != null)
                foreach (Transform t in far.transform)
                {
                    boxes.Add((t.position, t.lossyScale));
                    Vector3 c = t.position, s = t.lossyScale;
                    float top = c.y + s.y * 0.5f;
                    int n = 2 + rnd.Next(3);
                    for (int k = 0; k < n; k++)
                    {
                        var u = new Vector3(1.2f + R() * 2.5f, 0.8f + R() * 1.6f, 1.2f + R() * 2.5f);
                        Block(g, "RoofUnit", new Vector3(c.x + (R() - 0.5f) * s.x * 0.7f, top + u.y * 0.5f, c.z + (R() - 0.5f) * s.z * 0.7f), u, roof);
                    }
                    Block(g, "Parapet", new Vector3(c.x, top + 0.35f, c.z), new Vector3(s.x + 0.3f, 0.7f, s.z + 0.3f), tower);
                }

            // 고층 고리
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f + R() * 0.22f;
                float deg = a * Mathf.Rad2Deg;
                if (deg > 285f && deg < 335f) continue; // 북서쪽은 항구(크레인)
                float rad = 105f + R() * 45f;
                float h = 18f + R() * 52f;
                var fp = new Vector2(14f + R() * 16f, 14f + R() * 16f);
                var c = new Vector3(Mathf.Sin(a) * rad, 0f, Mathf.Cos(a) * rad);
                bool setback = h > 32f && R() < 0.65f;
                float h0 = setback ? h * (0.55f + R() * 0.15f) : h;
                var s0 = new Vector3(fp.x, h0, fp.y);
                Block(g, "FarTower", c + Vector3.up * h0 * 0.5f, s0, tower);
                boxes.Add((c + Vector3.up * h0 * 0.5f, s0));
                float top = h0;
                Vector2 topFp = fp;
                if (setback)
                {
                    topFp = fp * (0.55f + R() * 0.2f);
                    float h1 = h - h0;
                    var s1 = new Vector3(topFp.x, h1, topFp.y);
                    Block(g, "FarTowerUpper", c + Vector3.up * (h0 + h1 * 0.5f), s1, tower);
                    boxes.Add((c + Vector3.up * (h0 + h1 * 0.5f), s1));
                    top = h;
                }
                // 옥상 설비(냉각탑·물탱크)
                int units = 1 + rnd.Next(3);
                for (int k = 0; k < units; k++)
                {
                    var u = new Vector3(1.5f + R() * 3f, 1.2f + R() * 2.5f, 1.5f + R() * 3f);
                    Block(g, "RoofUnit", new Vector3(c.x + (R() - 0.5f) * topFp.x * 0.6f, top + u.y * 0.5f, c.z + (R() - 0.5f) * topFp.y * 0.6f), u, roof);
                }
                if (R() < 0.4f)
                {
                    var tank = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.DestroyImmediate(tank.GetComponent<Collider>());
                    tank.name = "WaterTank"; tank.transform.SetParent(g, false);
                    tank.transform.position = new Vector3(c.x + topFp.x * 0.25f, top + 2.2f, c.z - topFp.y * 0.2f);
                    tank.transform.localScale = new Vector3(3f, 1.6f, 3f);
                    SetupFar(tank, roof);
                }
                // 안테나 + 장애등
                if (h > 45f || R() < 0.3f)
                {
                    float ah = 5f + R() * 9f;
                    Block(g, "Antenna", new Vector3(c.x, top + ah * 0.5f, c.z), new Vector3(0.3f, ah, 0.3f), roof);
                    Beacon(g, red, new Vector3(c.x, top + ah + 0.3f, c.z), 0.9f);
                }
                else if (h > 40f) Beacon(g, red, new Vector3(c.x, top + 0.4f, c.z), 0.8f);
                // 꼭대기 조명 띠(몇 채만)
                if (h > 38f && R() < 0.35f)
                {
                    float y = top - 0.8f;
                    Block(g, "CrownN", new Vector3(c.x, y, c.z + topFp.y * 0.5f + 0.05f), new Vector3(topFp.x, 0.35f, 0.1f), crownMat);
                    Block(g, "CrownS", new Vector3(c.x, y, c.z - topFp.y * 0.5f - 0.05f), new Vector3(topFp.x, 0.35f, 0.1f), crownMat);
                    Block(g, "CrownE", new Vector3(c.x + topFp.x * 0.5f + 0.05f, y, c.z), new Vector3(0.1f, 0.35f, topFp.y), crownMat);
                    Block(g, "CrownW", new Vector3(c.x - topFp.x * 0.5f - 0.05f, y, c.z), new Vector3(0.1f, 0.35f, topFp.y), crownMat);
                }
            }

            // 항구 컨테이너 크레인 3기(북서쪽, 붐은 바다 쪽 = 바깥)
            var crane = LitMat("FarCrane", new Color(0.05f, 0.045f, 0.04f), 0.4f, 0.35f);
            var work = EmisMat("CraneWork", new Color(1f, 0.85f, 0.6f), 120f);
            for (int i = 0; i < 3; i++)
            {
                float a = (293f + i * 15f) * Mathf.Deg2Rad;
                float rad = 98f + i * 4f;
                var c = new Vector3(Mathf.Sin(a) * rad, 0f, Mathf.Cos(a) * rad);
                var outward = new Vector3(c.x, 0f, c.z).normalized;
                var side = Vector3.Cross(Vector3.up, outward);
                var q = Quaternion.LookRotation(outward, Vector3.up);
                float H = 34f + i * 3f;
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                    {
                        var leg = Block(g, "CraneLeg", c + side * sx * 7f + outward * sz * 6f + Vector3.up * H * 0.5f, new Vector3(1.1f, H, 1.1f), crane);
                        leg.transform.rotation = q;
                    }
                var beamA = Block(g, "CraneTie", c + Vector3.up * (H - 0.6f), new Vector3(15f, 1.2f, 13f), crane); beamA.transform.rotation = q;
                var boom = Block(g, "CraneBoom", c + outward * 16f + Vector3.up * (H + 1.5f), new Vector3(2.2f, 2.2f, 62f), crane); boom.transform.rotation = q;
                var apex = Block(g, "CraneApex", c - outward * 2f + Vector3.up * (H + 7f), new Vector3(1.4f, 12f, 1.4f), crane); apex.transform.rotation = q;
                var cab = Block(g, "CraneCab", c + outward * 4f + Vector3.up * (H - 2.5f), new Vector3(3f, 2.5f, 3f), work); cab.transform.rotation = q;
                Beacon(g, red, c - outward * 2f + Vector3.up * (H + 13.4f), 1.1f);
                Beacon(g, red, c + outward * 46.5f + Vector3.up * (H + 1.5f), 1.0f);
            }

            // 레벨 쪽을 보는 면마다 창 면(같은 무늬가 반복되지 않게 UV를 건물마다 밀어 둔다)
            int fi = 0;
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
                    fi++;
                    mf.sharedMesh = FacadeQuad(w * 0.92f, s.y * 0.9f, new Vector2((fi * 0.37f) % 1f, (fi * 0.61f) % 1f));
                    var mr = q.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        internal static GameObject Block(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(b.GetComponent<Collider>());
            b.name = name;
            b.transform.SetParent(parent, false);
            b.transform.position = pos;
            b.transform.localScale = size;
            SetupFar(b, m);
            return b;
        }

        static void SetupFar(GameObject go, Material m)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        static void Beacon(Transform parent, Material m, Vector3 pos, float size)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(s.GetComponent<Collider>());
            s.name = "AviationLight";
            s.transform.SetParent(parent, false);
            s.transform.position = pos;
            s.transform.localScale = Vector3.one * size;
            SetupFar(s, m);
        }

        internal static Material EmisMat(string name, Color c, float nits)
        {
            var m = LitMat(name, c * 0.3f, 0f, 0.5f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, c);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        // ---------------------------------------------------------------- 밤하늘 HDRI(2026-12-11 2판)
        /// <summary>짙은 남색 그라디언트 + 지평선 도시 불빛, 은하수, 달빛 받은 구름층(평면 투영 fbm), 별 7000개.
        /// 달은 HDRI에 그리지 않는다(큐브맵 방위가 어긋나 화면에 없었다) → SkyMoon 판이 달빛 방향에 그린다.
        /// 1판 값(천정 0.006, 별 0.015)은 실내 기준 노출에서 거의 검게 나왔다 → 천정 약 2.5배, 별 약 10배.</summary>
        public static void MakeSkyTexture()
        {
            EnsureFolder(TexFolder);
            const int W = 4096, H = 2048;
            var px = new Color[W * H];
            var dens = new float[W * H];
            Color top = new Color(0.010f, 0.016f, 0.042f), hor = new Color(0.045f, 0.055f, 0.090f), bot = new Color(0.012f, 0.012f, 0.016f);
            Color city = new Color(0.060f, 0.042f, 0.026f);
            Vector3 band = new Vector3(0.35f, 0.55f, 0.76f).normalized;
            for (int y = 0; y < H; y++)
            {
                float el = (0.5f - (y + 0.5f) / H) * Mathf.PI;
                float sy = Mathf.Sin(el), cy = Mathf.Cos(el);
                for (int x = 0; x < W; x++)
                {
                    float ph = ((x + 0.5f) / W - 0.5f) * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(ph) * cy, sy, Mathf.Cos(ph) * cy);
                    Color c;
                    if (sy >= 0f)
                    {
                        c = Color.Lerp(hor, top, Mathf.Pow(Mathf.Clamp01(sy * 1.6f), 0.6f));
                        c += city * Mathf.Exp(-sy / 0.07f);
                        float bd = Vector3.Dot(d, band);
                        float mw = Mathf.Exp(-(bd * bd) / (0.17f * 0.17f));
                        float nz = Mathf.PerlinNoise(ph * 3.1f + 10f, el * 6.3f + 5f) * 0.7f + Mathf.PerlinNoise(ph * 9f, el * 17f) * 0.3f;
                        float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sy - 0.05f) / 0.35f));
                        c += new Color(0.55f, 0.6f, 0.75f) * (0.04f * mw * nz * nz * fade);
                        // 구름: 높이 일정한 평면에 투영한 fbm. 가장자리(얇은 곳)가 달빛에 은빛으로 밝다
                        if (sy > 0.012f)
                        {
                            float k = 1f / (sy + 0.06f);
                            float u = d.x * k * 0.55f + 37f, v = d.z * k * 0.55f + 11f;
                            float n = 0f, amp = 0.5f, fr = 1f;
                            for (int o = 0; o < 5; o++) { n += Mathf.PerlinNoise(u * fr, v * fr) * amp; amp *= 0.5f; fr *= 2.03f; }
                            float den = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((n - 0.45f) / 0.22f));
                            den *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sy - 0.012f) / 0.06f));
                            // 구름은 지평선 쪽 엷은 띠(별 판과 겹치지 않게 높은 하늘은 거의 맑게)
                            den *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sy - 0.18f) / 0.3f)) * 0.85f;
                            float thin = den * (1f - den) * 4f;
                            Color cc = new Color(0.050f, 0.058f, 0.078f) + new Color(0.12f, 0.13f, 0.16f) * thin + city * 1.2f * Mathf.Exp(-sy / 0.12f);
                            c = Color.Lerp(c, cc, den * 0.92f);
                            dens[y * W + x] = den;
                        }
                    }
                    else c = Color.Lerp(hor * 0.6f, bot, Mathf.Clamp01(-sy * 3f));
                    px[y * W + x] = c;
                }
            }
            // 별: 위쪽 반구, 지평선 근처는 빛공해로 흐려지고 구름에 가린다
            var rnd = new System.Random(20261209);
            for (int i = 0; i < 7000; i++)
            {
                float u = (float)rnd.NextDouble();
                float v = (float)rnd.NextDouble();
                float sinEl = v;
                float el = Mathf.Asin(sinEl);
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sinEl - 0.05f) / 0.3f));
                double rr = rnd.NextDouble();
                float b = (0.12f + 5f * (float)System.Math.Pow(rr, 9.0)) * fade;
                float t = (float)rnd.NextDouble();
                if (b < 0.03f) continue;
                Color sc = t < 0.25f ? new Color(0.75f, 0.85f, 1f) : t < 0.8f ? new Color(1f, 0.98f, 0.95f) : new Color(1f, 0.85f, 0.65f);
                float fx = u * W, fy = (0.5f - el / Mathf.PI) * H;
                int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                if (y0 >= 0 && y0 < H) b *= 1f - dens[y0 * W + ((x0 % W) + W) % W];
                float sig = 0.7f + 0.5f * Mathf.Clamp01(b);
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
            Debug.Log("[ShadowProtocol] 밤하늘 HDRI 생성(2판: 구름·밝은 별, 달은 SkyMoon): " + SkyPath);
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
        internal static readonly Color FacadeGlow = new Color(0.17f, 0.18f, 0.21f), UnlitGlass = new Color(0.08f, 0.09f, 0.11f);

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
                    // 2026-12-12: 창틀 · 꺼진 창도 아주 약하게 빛나게(FacadeGlow · UnlitGlass). 건물 몸이 하늘보다 어두워
                    // 불 켜진 창만 허공에 뜬 네모로 보였다(결말 화면). 창 면 전체가 희미한 건물 벽으로 읽힌다
                    e.SetPixel(x, y, glass ? (lit[i, j].maxColorComponent > 0f ? lit[i, j] : UnlitGlass) : FacadeGlow);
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

        static Mesh FacadeQuad(float w, float h, Vector2 off = default)
        {
            var m = new Mesh { name = "Facade" };
            m.vertices = new[] { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0) };
            float u = w / 51.2f, vv = h / 51.2f; // 텍스처 한 장 = 16칸 × 3.2m
            // 2판: 건물마다 칸 단위(1/16)로 밀어 같은 무늬 반복을 피한다
            off = new Vector2(Mathf.Round(off.x * 16f) / 16f, Mathf.Round(off.y * 16f) / 16f);
            m.uv = new[] { off + new Vector2(0, 0), off + new Vector2(u, 0), off + new Vector2(u, vv), off + new Vector2(0, vv) };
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

        internal static Material LitMat(string name, Color c, float metallic, float smooth)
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

        internal static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}

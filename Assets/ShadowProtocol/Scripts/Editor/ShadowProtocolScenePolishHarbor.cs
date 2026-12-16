using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 항구 배경(2026-12-13, 사용자 "배경에 보이는 도형도 건물형태로 뽑아서 항구느낌이 살게 만들어").
    /// 레벨 둘레의 민짜 상자(FarBuildings)와 상자 고층 고리(Skyline)를 Blender에서 만든 항구 건물 19종(harbor_buildings.fbx)으로 바꾼다:
    /// 건너편 안벽의 컨테이너 크레인·야적장·RTG·창고·사일로, 레벨 둘레의 창고·작업동·톱니 지붕 공장·탱크 단지·항만 사무동, 방파제 등대, 먼 도시 고층.
    /// 재질 HB_* 는 Materials/Harbor 에 HDRP Lit 로 만들고 FBX 가져오기에서 이름으로 이어 붙인다(창 면 HB_Window 는 기존 FarWindows).
    /// 충돌체 없음, NavMesh 굽기 제외. ScenePolish.Apply 가 부른다(다시 돌려도 같은 결과).
    /// </summary>
    public static class ShadowProtocolScenePolishHarbor
    {
        public const string FbxPath = "Assets/ShadowProtocol/Models/Harbor/harbor_buildings.fbx";
        const string MatDir = "Assets/ShadowProtocol/Materials/Harbor";
        const string WindowMatPath = ShadowProtocolScenePolish.MatFolder + "/FarWindows.mat";

        // 이름, 선형 기본색, 금속, 매끈함
        static readonly (string n, float r, float g, float b, float metal, float smooth)[] LitDefs =
        {
            ("HB_Concrete", .35f, .35f, .34f, 0f, .25f), ("HB_SidingBlue", .18f, .26f, .36f, .5f, .35f), ("HB_SidingGrey", .32f, .33f, .34f, .5f, .35f),
            ("HB_SidingTeal", .16f, .30f, .30f, .5f, .35f), ("HB_SidingRust", .35f, .20f, .12f, .45f, .3f), ("HB_Roof", .12f, .12f, .13f, .3f, .3f),
            ("HB_Steel", .15f, .15f, .16f, .7f, .4f), ("HB_Door", .25f, .26f, .27f, .5f, .35f), ("HB_Hazard", .60f, .50f, .05f, .2f, .35f),
            ("HB_Crane", .35f, .06f, .04f, .4f, .35f), ("HB_CraneWhite", .60f, .60f, .60f, .4f, .35f), ("HB_RtgYellow", .55f, .42f, .08f, .4f, .35f),
            ("HB_Silo", .55f, .55f, .52f, .3f, .3f), ("HB_Tank", .60f, .60f, .60f, .4f, .4f), ("HB_TowerBody", .08f, .09f, .10f, .2f, .5f),
            ("HB_LhRed", .60f, .05f, .04f, 0f, .4f), ("HB_LhWhite", .80f, .80f, .80f, 0f, .4f), ("HB_GlassDim", .10f, .15f, .20f, .1f, .85f),
            ("HB_Wood", .40f, .28f, .15f, 0f, .2f),
            ("HB_CtRed", .45f, .08f, .05f, .5f, .3f), ("HB_CtBlue", .08f, .15f, .40f, .5f, .3f), ("HB_CtGreen", .10f, .30f, .15f, .5f, .3f),
            ("HB_CtGrey", .40f, .40f, .40f, .5f, .3f), ("HB_CtOchre", .55f, .38f, .10f, .5f, .3f), ("HB_CtWhite", .70f, .70f, .70f, .5f, .3f),
            ("HB_CtNavy", .06f, .08f, .20f, .5f, .3f),
        };
        // 이름, 발광색, 밝기(nits)
        static readonly (string n, float r, float g, float b, float nits)[] EmisDefs =
        {
            ("HB_LampWarm", 1f, .75f, .45f, 300f), ("HB_LampCool", .7f, .85f, 1f, 300f), ("HB_LampAmber", 1f, .55f, .1f, 200f),
            ("HB_LampBeacon", 1f, .95f, .8f, 1500f), ("HB_Red", 1f, .1f, .05f, 400f), ("HB_GlassLit", .75f, .85f, 1f, 30f),
            ("HB_SignBlue", .2f, .5f, 1f, 40f),
        };

        /// <summary>배치: 모델 이름, 위치, 회전(도). 회전 0일 때 문(정면)은 +Z, 컨테이너 크레인의 바다 쪽(붐)은 -X 를 본다. y 는 땅 높이.
        /// 레벨 울타리: 서 x -40.4(부두는 x -60 까지), 북 z 22, 남 z -20.4, 동 x 19. 물길 x -100.4 ~ -60.4, z -98 ~ 102.</summary>
        internal static readonly (string m, float x, float y, float z, float yaw)[] Layout =
        {
            // 건너편 안벽(땅 높이 0.7): 붐 올린 컨테이너 크레인 3기(바다 쪽 다리 x -105), 야적장(크레인 뒷다리 x -135 뒤), RTG, 조명탑, 창고·사무동·사일로
            ("HB_STSCraneUp", -120f, .7f, -48f, 180f), ("HB_STSCraneUp", -120f, .7f, 6f, 180f), ("HB_STSCraneUp", -120f, .7f, 62f, 180f),
            ("HB_ContainerBlockA", -150f, .7f, -72f, 90f), ("HB_ContainerBlockA", -150f, .7f, -24f, 90f), ("HB_ContainerBlockB", -150f, .7f, 24f, 90f),
            ("HB_ContainerBlockA", -150f, .7f, 74f, 90f), ("HB_RTG", -150f, .7f, -24f, 0f), ("HB_RTG", -150f, .7f, 74f, 0f),
            ("HB_LightMast", -128f, .7f, -96f, 0f), ("HB_LightMast", -128f, .7f, 34f, 0f), ("HB_LightMast", -172f, .7f, 0f, 0f),
            ("HB_WarehouseLong", -175f, .7f, 40f, 90f), ("HB_PortOffice", -177f, .7f, -62f, 90f), ("HB_Silo", -172f, .7f, 116f, 90f),
            ("HB_Lighthouse", -80f, -1.2f, 94f, 0f),
            // 북쪽(울타리 z 22 너머, x -60 서쪽은 물)
            ("HB_ShedSmall", -28f, 0f, 37f, 180f), ("HB_Workshop", 8f, 0f, 41f, 180f), ("HB_WarehouseLong", 6f, 0f, 70f, 180f),
            ("HB_WarehouseSaw", -44.5f, 0f, 74f, 90f), ("HB_TankFarm", 76f, 0f, 82f, 180f), ("HB_Silo", 34f, 0f, 112f, 180f),
            ("HB_LightMast", -16f, 0f, 52f, 0f), ("HB_LightMast", 46f, 0f, 48f, 0f),
            // 남쪽(z -20.4 너머)
            ("HB_ShedSmallB", -8f, 0f, -36f, 0f), ("HB_WarehouseLongB", -22f, 0f, -64f, 0f), ("HB_WarehouseLong", 56f, 0f, -80f, 0f),
            ("HB_ContainerBlockB", 20f, 0f, -50f, 0f), ("HB_RTG", 20f, 0f, -50f, 90f), ("HB_PortOffice", 8f, 0f, -110f, 0f),
            ("HB_LightMast", -44f, 0f, -44f, 0f), ("HB_LightMast", 40f, 0f, -36f, 0f),
            // 동쪽(울타리 x 19 너머)
            ("HB_ShedSmall", 37f, 0f, 2f, -90f), ("HB_Workshop", 40f, 0f, -22f, -90f), ("HB_WarehouseSaw", 74f, 0f, 8f, -90f),
            ("HB_WarehouseLongB", 80f, 0f, -40f, -90f), ("HB_LightMast", 56f, 0f, -14f, 0f),
        };

        /// <summary>레벨 바깥 땅(기존 OutdoorGround 140m 정사각형과 건너편 땅 밖은 비어 있었다): 중심 x,z, 크기 x,z, 윗면 높이</summary>
        static readonly (float x, float z, float sx, float sz, float top)[] Grounds =
        {
            (129.8f, 195f, 380.4f, 250f, -0.07f),   // 북: x -60.4 ~ 320, z 70 ~ 320
            (129.8f, -195f, 380.4f, 250f, -0.07f),  // 남
            (190f, 0f, 260f, 140f, -0.07f),         // 동: x 60 ~ 320, z -70 ~ 70
            (-250.75f, 0f, 297.5f, 640f, 0.66f),    // 건너편 서쪽: x -399.5 ~ -101.5
            (-80.95f, 211f, 40.9f, 218f, -0.07f),   // 물길 북쪽 끝 너머: x -101.4 ~ -60.5, z 102 ~ 320
            (-80.95f, -209f, 40.9f, 222f, -0.07f),  // 물길 남쪽 끝 너머: z -320 ~ -98
        };

        /// <summary>먼 도시 고층(반지름 190~260m, 서쪽 건너편 항구 쪽은 비움)</summary>
        internal static readonly (string m, float deg, float rad, float yaw)[] City =
        {
            ("HB_TowerA", 8f, 215f, 10f), ("HB_TowerC", 26f, 245f, 35f), ("HB_TowerB", 44f, 200f, 60f), ("HB_TowerA", 63f, 235f, 15f),
            ("HB_TowerC", 84f, 255f, 80f), ("HB_TowerB", 101f, 210f, 5f), ("HB_TowerA", 122f, 240f, 40f), ("HB_TowerC", 141f, 220f, 70f),
            ("HB_TowerB", 160f, 250f, 25f), ("HB_TowerA", 182f, 205f, 55f), ("HB_TowerC", 203f, 238f, 0f), ("HB_TowerB", 222f, 215f, 30f),
            ("HB_TowerA", 336f, 232f, 20f), ("HB_TowerB", 350f, 200f, 65f),
            ("HB_TowerC", 262f, 270f, 0f), ("HB_TowerB", 282f, 255f, 45f),
        };

        const float ShadowRange = 70f; // 이 거리 안 건물만 그림자를 드리운다

        // ---------------------------------------------------------------- 진입점
        internal static void Build(Transform root)
        {
            var model = PrepareModel(out string why);
            var far = GameObject.Find("FarBuildings");
            if (model == null) { Debug.LogWarning("[ShadowProtocol] 항구 건물 모델 없음: " + why); return; }
            if (far != null) far.SetActive(false); // 상자 실루엣은 항구 건물로 대신한다

            var g = ShadowProtocolScenePolish.Group(root, "Harbor");
            var mod = g.gameObject.AddComponent<NavMeshModifier>();
            mod.ignoreFromBuild = true;
            // 바깥 땅과 물길 양 끝 안벽(물이 허공에서 끝나 보이지 않게). 그림자를 드리우지 않는다(지하 공간 빛을 막지 않게)
            var ground = Lit("HB_Ground", new Color(.045f, .045f, .048f).gamma, 0f, .3f);
            foreach (var q in Grounds)
                Slab(g, "HarborGround", new Vector3(q.x, q.top - 0.1f, q.z), new Vector3(q.sx, 0.2f, q.sz), ground);
            var wall = AssetDatabase.LoadAssetAtPath<Material>(ShadowProtocolScenePolish.MatFolder + "/PierFarBank.mat");
            if (wall == null) wall = ground;
            Slab(g, "BasinEnd", new Vector3(-80.4f, -4.6f, 102.5f), new Vector3(41f, 9.1f, 1f), wall);
            Slab(g, "BasinEnd", new Vector3(-80.4f, -4.6f, -98.5f), new Vector3(41f, 9.1f, 1f), wall);
            Slab(g, "ChannelWallE", new Vector3(-60.15f, -4.6f, 77f), new Vector3(0.5f, 9.1f, 50f), wall);   // 부두 안벽(z -48 ~ 52) 북쪽
            Slab(g, "ChannelWallE", new Vector3(-60.15f, -4.6f, -73f), new Vector3(0.5f, 9.1f, 50f), wall);  // 남쪽

            int n = 0;
            foreach (var p in Layout)
            {
                if (Place(g, model, p.m, new Vector3(p.x, p.y, p.z), p.yaw) == null) continue;
                n++;
                // 레벨 가까운 조명탑은 실제로 땅을 비춘다(나트륨등 빛, 그림자 없음) → 둘레 창고 벽이 검은 윤곽으로만 남지 않게
                if (p.m == "HB_LightMast" && new Vector2(p.x, p.z).magnitude < ShadowRange)
                    MastLight(g, new Vector3(p.x, p.y + 29.2f, p.z));
            }
            foreach (var c in City)
            {
                float a = c.deg * Mathf.Deg2Rad;
                if (Place(g, model, c.m, new Vector3(Mathf.Sin(a) * c.rad, 0f, Mathf.Cos(a) * c.rad), c.yaw) != null) n++;
            }
            Debug.Log($"[ShadowProtocol] 항구 배경: 건물 {n}채");
        }

        static void MastLight(Transform parent, Vector3 pos)
        {
            var go = new GameObject("MastFlood");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            var l = go.AddComponent<Light>();
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) { hd = go.AddComponent<HDAdditionalLightData>(); HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd); }
            l.type = LightType.Spot;
            l.spotAngle = 115f;
            l.innerSpotAngle = 40f;
            l.range = 62f;
            l.color = new Color(1f, 0.8f, 0.58f);
            l.useColorTemperature = false;
            l.lightUnit = LightUnit.Candela;
            l.intensity = 7000f;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.shadows = LightShadows.None;
            hd.affectsVolumetric = true;
            hd.volumetricDimmer = 0.35f;
        }

        static void Slab(Transform parent, string name, Vector3 c, Vector3 size, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(b.GetComponent<Collider>());
            b.name = name;
            b.transform.SetParent(parent, false);
            b.transform.position = c;
            b.transform.localScale = size;
            var r = b.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(b, StaticEditorFlags.BatchingStatic);
        }

        static GameObject Place(Transform parent, GameObject model, string name, Vector3 pos, float yaw)
        {
            var src = model.transform.Find(name);
            if (src == null) { Debug.LogWarning("[ShadowProtocol] 항구 모델에 없음: " + name); return null; }
            var smf = src.GetComponent<MeshFilter>();
            var smr = src.GetComponent<MeshRenderer>();
            if (smf == null || smr == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * src.rotation;
            go.transform.localScale = src.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = smf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = smr.sharedMaterials;
            bool near = new Vector2(pos.x, pos.z).magnitude < ShadowRange;
            mr.shadowCastingMode = near ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.006f, new Renderer[] { mr }) });
            lod.RecalculateBounds();
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        // ---------------------------------------------------------------- 재질·가져오기
        static GameObject PrepareModel(out string why)
        {
            why = "";
            if (!File.Exists(FbxPath)) { why = FbxPath + " 없음"; return null; }
            ShadowProtocolScenePolish.EnsureFolder(MatDir);
            var mats = new Dictionary<string, Material>();
            foreach (var d in LitDefs) mats[d.n] = Lit(d.n, new Color(d.r, d.g, d.b).gamma, d.metal, d.smooth);
            foreach (var d in EmisDefs) mats[d.n] = Emis(d.n, new Color(d.r, d.g, d.b), d.nits);
            mats["HB_Window"] = WindowMat();
            var kit = KitMat();
            if (kit != null) mats[KitMatName] = kit;
            AssetDatabase.SaveAssets();

            var imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (imp == null) { why = "ModelImporter 없음"; return null; }
            imp.animationType = ModelImporterAnimationType.None;
            imp.importAnimation = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.addCollider = false;
            imp.isReadable = false;
            imp.importNormals = ModelImporterNormals.Import;
            imp.generateSecondaryUV = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var kv in mats)
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            imp.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null) why = "가져오기 실패";
            return model;
        }

        /// <summary>창 면 재질. 기존 FarWindows 는 벽 바탕까지 빛나(FacadeGlow) 밤 노출에서 흰 종이 상자로 보였다 →
        /// 벽은 어두운 콘크리트, 유리는 검게, 켜진 창(약 35%, 층째 꺼진 줄도 있음)만 빛난다. 한 장 = 51.2m = 3.2m 칸 16×16(FBX UV 규칙 그대로).</summary>
        static Material WindowMat()
        {
            const string texDir = "Assets/ShadowProtocol/Textures/Harbor";
            ShadowProtocolScenePolish.EnsureFolder(texDir);
            string basePath = texDir + "/HB_WindowBase.png", emisPath = texDir + "/HB_WindowEmis.png";
            if (!File.Exists(basePath) || !File.Exists(emisPath))
            {
                const int S = 1024, C = 16, P = S / C;
                var bpx = new Color32[S * S];
                var epx = new Color32[S * S];
                var rnd = new System.Random(1213);
                var wall = new Color(.10f, .10f, .105f).gamma;
                var glass = new Color(.025f, .03f, .038f).gamma;
                var frame = new Color(.05f, .05f, .055f).gamma;
                for (int cy = 0; cy < C; cy++)
                {
                    bool floorOff = rnd.NextDouble() < 0.22;
                    for (int cx = 0; cx < C; cx++)
                    {
                        Color e = Color.black;
                        double r = rnd.NextDouble();
                        if (!floorOff && r < 0.36)
                        {
                            double k = rnd.NextDouble();
                            float v = 0.55f + (float)rnd.NextDouble() * 0.45f;
                            e = k < 0.55 ? new Color(1f, .74f, .45f) * v : k < 0.85 ? new Color(.78f, .87f, 1f) * v : new Color(1f, .95f, .85f) * v;
                        }
                        else if (r < 0.46) e = new Color(.25f, .3f, .4f) * 0.35f; // TV·대기등처럼 흐린 창
                        for (int y = 0; y < P; y++)
                            for (int x = 0; x < P; x++)
                            {
                                bool win = x >= P * 0.16f && x < P * 0.84f && y >= P * 0.24f && y < P * 0.80f;
                                bool mull = win && Mathf.Abs(x - P * 0.5f) < 1.2f;
                                int i = (cy * P + y) * S + cx * P + x;
                                bpx[i] = win ? (mull ? frame : glass) : wall;
                                epx[i] = win && !mull ? (Color32)e.gamma : new Color32(0, 0, 0, 255);
                            }
                    }
                }
                WritePng(basePath, bpx, S);
                WritePng(emisPath, epx, S);
            }
            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
            var emisTex = AssetDatabase.LoadAssetAtPath<Texture2D>(emisPath);
            var m = Lit("HB_Window", Color.white, 0.1f, 0.7f);
            m.SetTexture("_BaseColorMap", baseTex);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, 9f, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", emisTex);
            m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------------------------------------------------------------- 2026-12-16 다시 만든 건물 키트(HB_Kit 한 재질 + 아틀라스)
        // 사용자 지적 "단색 상자" → 창고·작업동·사무동·사일로·탱크·조명탑·RTG·컨테이너 13종을 골판·셔터·하역장·계단·간판·녹·물때를 갖춘 키트로 교체.
        // 텍스처: Models/Harbor/Textures/HB_Kit_{BaseColor,Mask,Normal,Emis}.png(4096², UV0) + HB_Detail.png(골함석 detail map, UV1 = 2m 한 장).
        // 발광 지도 값 = 선형 밝기 × 300 nits(등 1.0, 켜진 창 ≈ 0.04 → 12 nits, 간판 ≈ 0.15).
        public const string KitMatName = "HB_Kit";
        const string KitTexDir = "Assets/ShadowProtocol/Models/Harbor/Textures";
        public const string MenuRebuild = "ShadowProtocol/배경 교체/항만 건물";
        const float KitEmisNits = 300f;

        static Texture2D KitTex(string file, bool srgb, bool normal, bool repeat)
        {
            string path = KitTexDir + "/" + file;
            if (!File.Exists(path)) return null;
            if (AssetImporter.GetAtPath(path) == null) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                bool dirty = false;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; dirty = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
                if (ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
                if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
                var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (ti.wrapMode != wrap) { ti.wrapMode = wrap; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material KitMat()
        {
            var baseTex = KitTex("HB_Kit_BaseColor.png", true, false, false);
            var maskTex = KitTex("HB_Kit_Mask.png", false, false, false);
            var nrmTex = KitTex("HB_Kit_Normal.png", false, true, false);
            var emisTex = KitTex("HB_Kit_Emis.png", true, false, false);
            var detTex = KitTex("HB_Detail.png", false, false, true);
            if (baseTex == null) { Debug.LogWarning("[ShadowProtocol] 항만 건물 텍스처 없음: " + KitTexDir); return null; }
            var m = Lit(KitMatName, Color.white, 0f, 1f);
            m.SetTexture("_BaseColorMap", baseTex);
            m.SetTexture("_MaskMap", maskTex);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetTexture("_NormalMap", nrmTex);
            m.SetFloat("_NormalMapSpace", 0f);
            m.SetFloat("_NormalScale", 1f);
            // 골함석 detail(UV1, 마스크 B 채널이 1인 곳만)
            m.SetTexture("_DetailMap", detTex);
            m.SetTextureScale("_DetailMap", Vector2.one);
            m.SetFloat("_UVDetail", 1f);
            m.SetVector("_UVDetailsMappingMask", new Vector4(0f, 1f, 0f, 0f));
            m.SetFloat("_DetailAlbedoScale", 1f);
            m.SetFloat("_DetailNormalScale", 1f);
            m.SetFloat("_DetailSmoothnessScale", 1f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, KitEmisNits, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", emisTex);
            m.SetFloat("_DoubleSidedEnable", 0f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        [MenuItem(MenuRebuild)]
        public static void RebuildMenu()
        {
            string s = RefreshInScene();
            Debug.Log("[ShadowProtocol] " + s);
            try { Directory.CreateDirectory("Captures/cmd"); File.AppendAllText("Captures/cmd/harbor_log.txt", $"{DateTime.Now:HH:mm:ss} {s}\n"); }
            catch (IOException) { }
        }

        /// <summary>FBX·재질을 다시 가져오고, 씬에 놓인 ScenePolish/Harbor/HB_* 의 메시·재질만 새 것으로 바꾼다.
        /// 위치·켜짐/꺼짐(원경 메뉴가 끈 HB_Tower*·HB_STSCraneUp)·빛은 그대로. 여러 번 돌려도 같은 결과. 씬 저장은 하지 않는다(조정자가 저장).</summary>
        public static string RefreshInScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "항만 건물: 플레이 중에는 돌리지 않는다";
            var model = PrepareModel(out string why);
            if (model == null) return "항만 건물: 모델 없음 — " + why;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            Transform harbor = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "ScenePolish") { harbor = go.transform.Find("Harbor"); break; }
            if (harbor == null) return "항만 건물: 재질·FBX 는 갱신, 씬에 ScenePolish/Harbor 없음(ScenePolish 적용 필요)";
            int n = 0, miss = 0;
            foreach (Transform t in harbor)
            {
                if (!t.name.StartsWith("HB_")) continue;
                var src = model.transform.Find(t.name);
                var mf = t.GetComponent<MeshFilter>();
                var mr = t.GetComponent<MeshRenderer>();
                if (src == null || mf == null || mr == null) { miss++; continue; }
                var smf = src.GetComponent<MeshFilter>();
                var smr = src.GetComponent<MeshRenderer>();
                if (smf == null || smr == null) { miss++; continue; }
                if (mf.sharedMesh != smf.sharedMesh) mf.sharedMesh = smf.sharedMesh;
                mr.sharedMaterials = smr.sharedMaterials;
                var lod = t.GetComponent<LODGroup>();
                if (lod != null) lod.RecalculateBounds();
                n++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            return $"항만 건물: {n}채 메시·재질 갱신(모델에 없음 {miss}), 위치·켜짐 상태 유지, 씬 저장 안 함";
        }

        static void WritePng(string path, Color32[] px, int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, true);
            t.SetPixels32(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.sRGBTexture = true;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 8;
                ti.filterMode = FilterMode.Trilinear;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
        }

        static Material Lit(string name, Color c, float metallic, float smooth)
        {
            string path = $"{MatDir}/{name}.mat";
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

        static Material Emis(string name, Color c, float nits)
        {
            var m = Lit(name, c * 0.3f, 0f, 0.5f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, c);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------------------------------------------------------------- 열린 씬에 바로 적용(명령 통로)
        internal static string ApplyToOpenScene()
        {
            var rootGo = GameObject.Find("ScenePolish");
            if (rootGo == null) return "ScenePolish 묶음 없음";
            var root = rootGo.transform;
            foreach (var n in new[] { "Skyline", "Harbor" })
            {
                var old = root.Find(n);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            Build(root);
            var h = root.Find("Harbor");
            EditorSceneManager.MarkSceneDirty(rootGo.scene);
            EditorSceneManager.SaveScene(rootGo.scene);
            return h != null ? $"항구 배경 {h.childCount}채, Skyline 지움, FarBuildings 끔, 씬 저장" : "항구 배경 실패(모델 없음)";
        }
    }

    /// <summary>
    /// 항구 작업용 명령 통로(2026-12-13). 다른 세션이 쓰는 Captures/cmd/command.txt 와 겹치지 않게 따로 둔다.
    /// Captures/cmd/harbor.txt 에 한 줄 → 기록 harbor_log.txt, 끝 표시 harbor_done.txt(시각).
    ///   info              씬 상태(먼 건물·땅·경계·카메라) 덤프 → Captures/harbor/info.txt
    ///   shots 꼬리표 [보기,보기]  정해 둔 시점들을 편집 모드에서 그려 Captures/harbor/꼬리표_보기.png 로 저장
    ///   propcheck 꼬리표    소품 렌더러 경계를 Captures/harbor/props_꼬리표.txt 에 적는다(교체 전후 비교)
    ///   harbor            항구 배경을 열린 씬에 적용하고 저장
    ///   lockers           씬 사물함 메시를 SP2_lockers_fixed.asset → SP2_lockers.fbx 메시로 바꾸고 저장
    ///   refresh           바뀐 파일 다시 가져오기
    /// 플레이 중·컴파일 중·다른 세션의 플레이 시험이나 명령이 남아 있으면 기다린다.
    /// </summary>
    [InitializeOnLoad]
    public static class ShadowProtocolHarborCommand
    {
        const string Dir = "Captures/cmd";
        const string ShotDir = "Captures/harbor";
        static double next;

        static ShadowProtocolHarborCommand()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            if (job != null) { next = EditorApplication.timeSinceStartup + 0.4; StepShots(); return; }
            next = EditorApplication.timeSinceStartup + 1.0;
            if (Application.isBatchMode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (SessionState.GetInt("SP_PT_Idx", -1) >= 0) return;
            if (File.Exists(Path.Combine(Dir, "command.txt"))) return; // 다른 세션 명령 먼저
            string path = Path.Combine(Dir, "harbor.txt");
            if (!File.Exists(path)) return;
            string line;
            try { line = File.ReadAllText(path).Trim(); File.Delete(path); }
            catch (IOException) { return; }
            Log("받음: " + line);
            try { Run(line); }
            catch (Exception e) { Log("실패: " + e.Message); Debug.LogException(e); }
            if (job == null) File.WriteAllText(Path.Combine(Dir, "harbor_done.txt"), DateTime.Now.ToString("HH:mm:ss"));
        }

        static void Run(string line)
        {
            var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0) return;
            string cmd = p[0].ToLowerInvariant();
            Directory.CreateDirectory(ShotDir);
            switch (cmd)
            {
                case "refresh":
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    Log("가져오기 끝");
                    break;
                case "info": Log(Info()); break;
                case "shots": Log(Shots(p.Length > 1 ? p[1] : "shot", p.Length > 2 ? p[2] : "")); break;
                case "propcheck": Log(PropCheck(p.Length > 1 ? p[1] : "now")); break;
                case "harbor": Log(ShadowProtocolScenePolishHarbor.ApplyToOpenScene()); break;
                case "lockers": Log(SwapLockers()); break;
                case "puzzleprops": Log(ShadowProtocolPuzzleProps.Apply(true)); break;
                case "pierprops": Log(ShadowProtocolPierProps.Apply(true)); break;
                case "vaultprops": Log(ShadowProtocolPierProps.ApplyInterior(true)); break;
                case "fanopen": // fanopen on|off: 편집기에서 카세트를 연 모습으로(사진용, 저장 안 함)
                {
                    var fan = Object.FindObjectsByType<DuctFan>(FindObjectsInactive.Include).FirstOrDefault();
                    bool on = p.Length < 2 || p[1] != "off";
                    if (fan != null && fan.door != null) fan.door.localRotation = Quaternion.Euler(0f, on ? fan.doorOpenAngle : 0f, 0f);
                    Log(fan != null && fan.door != null ? $"카세트 {(on ? "열림" : "닫힘")}" : "카세트 없음");
                    break;
                }
                case "vaultredo": Log(ShadowProtocolPierProps.ApplyInterior(true, true)); break;
                case "navcheck": Log(NavCheck(p)); break;
                case "near": // near x y z r: 그 점 반경 안 렌더러 목록(경로·경계)
                    {
                        var c = new Vector3(float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3])); float rr = p.Length > 4 ? float.Parse(p[4]) : 1.5f;
                        var sbn = new StringBuilder();
                        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                        {
                            if (!r.enabled || r.bounds.SqrDistance(c) > rr * rr) continue;
                            string path = r.name; for (var t = r.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                            sbn.AppendLine($"   {path} 중심{F(r.bounds.center)} 크기{F(r.bounds.size)}");
                        }
                        Log("근처 렌더러\n" + sbn);
                    }
                    break;
                case "gatecol":
                    Log(ShadowProtocolSceneBuilder.EnsureGateHeaderCollider());
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                    UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
                    break;
                case "cols": // cols x y z r: 그 점 반경 안 충돌체 목록(층·트리거)
                    {
                        var c = new Vector3(float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3])); float rr = p.Length > 4 ? float.Parse(p[4]) : 1.5f;
                        var sbn = new StringBuilder();
                        foreach (var co in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
                        {
                            if (!co.enabled || co.bounds.SqrDistance(c) > rr * rr) continue;
                            string path = co.name; for (var t = co.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                            sbn.AppendLine($"   {path} [{co.GetType().Name} 층{LayerMask.LayerToName(co.gameObject.layer)}{(co.isTrigger ? " 트리거" : "")}] 중심{F(co.bounds.center)} 크기{F(co.bounds.size)}");
                        }
                        Log("근처 충돌체\n" + sbn);
                    }
                    break;
                default: Log("모르는 명령"); break;
            }
        }

        static void Log(string msg)
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(Path.Combine(Dir, "harbor_log.txt"), $"{DateTime.Now:HH:mm:ss} {msg}\n");
        }

        static string F(Vector3 v) => $"({v.x:0.##},{v.y:0.##},{v.z:0.##})";

        // ---------------------------------------------------------------- info
        static string Info()
        {
            var sb = new StringBuilder();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            sb.AppendLine($"씬 {scene.path} dirty={scene.isDirty}");
            foreach (var n in new[] { "FarBuildings", "ScenePolish", "Level", "Environment" })
            {
                var go = GameObject.Find(n);
                sb.AppendLine($"[{n}] " + (go == null ? "없음" : $"active={go.activeSelf} 자식 {go.transform.childCount}"));
                if (go == null) continue;
                foreach (Transform t in go.transform)
                    sb.AppendLine($"   {t.name} pos{F(t.position)} scale{F(t.lossyScale)} 자식{t.childCount}");
            }
            // 큰 렌더러(땅·물 등)
            sb.AppendLine("[큰 렌더러 > 30m]");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                var b = r.bounds;
                if (Mathf.Max(b.size.x, b.size.z) < 30f) continue;
                sb.AppendLine($"   {PathOf(r.transform)} 중심{F(b.center)} 크기{F(b.size)}");
            }
            sb.AppendLine("[경계 Bound_*]");
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
                if (c.name.StartsWith("Bound_")) sb.AppendLine($"   {c.name} 중심{F(c.bounds.center)} 크기{F(c.bounds.size)}");
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                sb.AppendLine($"[카메라] {PathOf(cam.transform)} tag={cam.tag} far={cam.farClipPlane} fov={cam.fieldOfView}");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ShadowProtocolScenePolishHarbor.FbxPath);
            if (model != null)
            {
                sb.AppendLine("[항구 모델]");
                foreach (Transform t in model.transform)
                {
                    var mf = t.GetComponent<MeshFilter>(); var mr = t.GetComponent<MeshRenderer>();
                    var mb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds();
                    sb.AppendLine($"   {t.name} rot{F(t.localEulerAngles)} scale{F(t.localScale)} 메시중심{F(mb.center)} 크기{F(mb.size)} 재질 " +
                        (mr == null ? "-" : string.Join(",", mr.sharedMaterials.Select(m => m == null ? "null" : m.name))));
                }
            }
            File.WriteAllText(Path.Combine(ShotDir, "info.txt"), sb.ToString());
            return "info → Captures/harbor/info.txt";
        }

        static string PathOf(Transform t)
        {
            string s = t.name;
            for (t = t.parent; t != null; t = t.parent) s = t.name + "/" + s;
            return s;
        }

        // ---------------------------------------------------------------- 소품 경계
        static readonly string[] PropFbx =
        {
            "SP2/SP2_camera", "SP2/SP2_desk", "SP2/SP2_drums", "SP2/SP2_forklift", "SP2/SP2_laser", "SP2/SP2_lockers", "SP2/SP2_pallets",
            "SP2/SP2_server", "SP2/SP2_tarp", "Props/Prop_Bins", "Props/Prop_Crate", "Props/Prop_DataCore", "Props/Prop_Shelf", "Props/Prop_Wall",
        };

        static string PropCheck(string tag)
        {
            var meshes = new Dictionary<Mesh, string>();
            foreach (var f in PropFbx)
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath($"Assets/ShadowProtocol/Models/{f}.fbx"))
                    if (a is Mesh m) meshes[m] = f;
            var fixedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/ShadowProtocol/Models/SP2/SP2_lockers_fixed.asset");
            if (fixedMesh != null) meshes[fixedMesh] = "SP2/SP2_lockers_fixed";
            var sb = new StringBuilder();
            var count = new Dictionary<string, int>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            {
                if (mf.sharedMesh == null || !meshes.TryGetValue(mf.sharedMesh, out var f)) continue;
                count[f] = count.TryGetValue(f, out var c) ? c + 1 : 1;
                var r = mf.GetComponent<Renderer>();
                var b = r != null ? r.bounds : new Bounds();
                sb.AppendLine($"{f}\t{PathOf(mf.transform)}\t중심{F(b.center)}\t크기{F(b.size)}\t메시크기{F(mf.sharedMesh.bounds.size)}\t정점{mf.sharedMesh.vertexCount}");
            }
            File.WriteAllText(Path.Combine(ShotDir, $"props_{tag}.txt"), sb.ToString());
            return "propcheck: " + string.Join(", ", count.Select(kv => $"{kv.Key} {kv.Value}"));
        }

        /// <summary>navcheck x0 z0 x1 z1: 두 점 사이 NavMesh 경로(봇 경로 점검용)</summary>
        static string NavCheck(string[] p)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var a = new Vector3(float.Parse(p[1], inv), 0f, float.Parse(p[2], inv));
            var b = new Vector3(float.Parse(p[3], inv), 0f, float.Parse(p[4], inv));
            string S(Vector3 v) { bool ok = UnityEngine.AI.NavMesh.SamplePosition(v, out var h, 2f, UnityEngine.AI.NavMesh.AllAreas); return ok ? F(h.position) + $" 거리{Vector3.Distance(v, h.position):0.00}" : "NavMesh 없음"; }
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.SamplePosition(a, out var ha, 2f, UnityEngine.AI.NavMesh.AllAreas);
            UnityEngine.AI.NavMesh.SamplePosition(b, out var hb, 2f, UnityEngine.AI.NavMesh.AllAreas);
            UnityEngine.AI.NavMesh.CalculatePath(ha.position, hb.position, UnityEngine.AI.NavMesh.AllAreas, path);
            var sb = new StringBuilder($"navcheck A{S(a)} B{S(b)} 경로 {path.status} 꼭짓점 {path.corners.Length}:");
            foreach (var c in path.corners) sb.Append(" " + F(c));
            var ez = Object.FindAnyObjectByType<ExtractionZone>();
            if (ez != null) sb.Append($" | 탈출구역 {F(ez.transform.position)} 활성 {ez.isActiveAndEnabled}");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 사물함 메시 되돌리기
        static string SwapLockers()
        {
            var fixedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/ShadowProtocol/Models/SP2/SP2_lockers_fixed.asset");
            var fbxMesh = AssetDatabase.LoadAllAssetsAtPath("Assets/ShadowProtocol/Models/SP2/SP2_lockers.fbx").OfType<Mesh>().FirstOrDefault();
            if (fixedMesh == null || fbxMesh == null) return "사물함 메시 없음";
            int mf = 0, mc = 0;
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
                if (f.sharedMesh == fixedMesh) { f.sharedMesh = fbxMesh; PrefabUtility.RecordPrefabInstancePropertyModifications(f); mf++; }
            foreach (var c in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include))
                if (c.sharedMesh == fixedMesh) { c.sharedMesh = fbxMesh; PrefabUtility.RecordPrefabInstancePropertyModifications(c); mc++; }
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"사물함 메시 교체: MeshFilter {mf}, MeshCollider {mc}, 씬 저장";
        }

        // ---------------------------------------------------------------- 편집 모드 화면 찍기
        static readonly (string n, Vector3 pos, Vector3 look, float fov)[] Views =
        {
            ("pier_west", new Vector3(-58.5f, 1.8f, -17f), new Vector3(-130f, 14f, -4f), 60f),
            // 2026-12-14 실내 소품 가까이(진열장 속 사고 기록물, 창고 쪽에서 본 환풍기 — fanopen으로 연 상태)
            ("vault_rec_e", new Vector3(13.85f, 1.5f, 17.55f), new Vector3(13.2f, 1.18f, 17.4f), 38f),
            ("vault_rec_s", new Vector3(13.3f, 1.5f, 16.75f), new Vector3(13.2f, 1.18f, 17.4f), 38f),
            ("duct_wh", new Vector3(3.2f, 1.35f, 17.5f), new Vector3(5.0f, 0.6f, 18.6f), 55f),
            ("pier_nw", new Vector3(-54f, 1.8f, -6f), new Vector3(-95f, 16f, 90f), 60f),
            ("pier_sw", new Vector3(-58.5f, 1.8f, -18f), new Vector3(-110f, 10f, -90f), 60f),
            ("yard_north", new Vector3(-30f, 1.8f, -14f), new Vector3(-10f, 10f, 70f), 60f),
            ("yard_south", new Vector3(-30f, 1.8f, 14f), new Vector3(-5f, 8f, -70f), 60f),
            ("yard_east", new Vector3(-36f, 1.8f, 0f), new Vector3(60f, 10f, -10f), 60f),
            ("aerial_s", new Vector3(-10f, 70f, -130f), new Vector3(-30f, 0f, 10f), 60f),
            ("aerial_e", new Vector3(110f, 60f, 30f), new Vector3(-50f, 0f, 0f), 60f),
            ("hall_props", new Vector3(0f, 1.8f, -8f), new Vector3(-12f, 0.6f, 6f), 60f),
            ("lockers_a", new Vector3(4.2f, 1.55f, 7.4f), new Vector3(1.8f, 0.9f, 8.5f), 55f),
            ("lockers_b", new Vector3(-0.6f, 1.55f, 9.6f), new Vector3(1.8f, 0.9f, 8.5f), 55f),
            ("drums", new Vector3(-11.6f, 1.5f, 3.2f), new Vector3(-14.4f, 0.5f, 5.5f), 55f),
            ("pallets", new Vector3(-30.2f, 1.5f, 7.0f), new Vector3(-32.5f, 0.45f, 9f), 55f),
            ("forklift", new Vector3(-34.2f, 1.9f, 1.4f), new Vector3(-37.5f, 0.9f, 4f), 55f),
            ("tarp", new Vector3(-24.4f, 1.5f, -11.6f), new Vector3(-26.5f, 0.5f, -13.5f), 55f),
        };

        // 2026-12-13 17:26: 한 편집기 프레임 안에서 HDRP 를 수십 번 그렸더니 D3D12 임시 메모리가 1GB 를 넘어
        // 장치 오류(8007000e)로 편집기가 꺼졌다 → 0.4초에 한 번만 그리고(그 사이 편집기 프레임이 돈다), 시점마다 4번 그린 뒤 저장한다.
        class ShotJob
        {
            public string tag;
            public List<int> views = new List<int>();
            public int vi, frame;
            public GameObject go;
            public Camera cam;
            public RenderTexture rt;
        }
        static ShotJob job;
        const int ShotW = 1600, ShotH = 900, FramesPerView = 4;

        static string Shots(string tag, string only)
        {
            if (job != null) return "이미 찍는 중";
            var want = new HashSet<string>(only.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            job = new ShotJob { tag = tag };
            for (int i = 0; i < Views.Length; i++)
                if (want.Count == 0 || want.Contains(Views[i].n)) job.views.Add(i);
            return $"shots {tag}: {job.views.Count}장 찍기 시작";
        }

        /// <summary>찍는 중이면 한 번 그리고 true. 끝나면 정리하고 harbor_done.txt 를 쓴다.</summary>
        static bool StepShots()
        {
            if (job == null) return false;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                Log($"shots {job.tag}: 중단(플레이·컴파일)");
                EndShots();
                return true;
            }
            try
            {
                if (job.go == null)
                {
                    Camera main = null;
                    foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                        if (c.CompareTag("MainCamera")) { main = c; break; }
                    job.go = new GameObject("HarborShotCam") { hideFlags = HideFlags.DontSave };
                    job.cam = job.go.AddComponent<Camera>();
                    if (main != null)
                    {
                        job.cam.CopyFrom(main);
                        var hd0 = main.GetComponent<HDAdditionalCameraData>();
                        if (hd0 != null)
                        {
                            var hd1 = job.go.GetComponent<HDAdditionalCameraData>();
                            if (hd1 == null) hd1 = job.go.AddComponent<HDAdditionalCameraData>();
                            hd0.CopyTo(hd1);
                        }
                    }
                    job.cam.enabled = false;
                    job.cam.nearClipPlane = 0.1f;
                    job.cam.farClipPlane = main != null ? main.farClipPlane : 340f;
                    job.rt = new RenderTexture(ShotW, ShotH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    job.cam.targetTexture = job.rt;
                }
                if (job.vi >= job.views.Count) { Log($"shots {job.tag}: {job.views.Count}장 → {ShotDir}"); EndShots(); return true; }
                var v = Views[job.views[job.vi]];
                job.go.transform.position = v.pos;
                job.go.transform.rotation = Quaternion.LookRotation(v.look - v.pos, Vector3.up);
                job.cam.fieldOfView = v.fov;
                job.cam.Render();
                job.frame++;
                if (job.frame >= FramesPerView)
                {
                    var tex = new Texture2D(ShotW, ShotH, TextureFormat.RGB24, false);
                    var prev = RenderTexture.active; RenderTexture.active = job.rt;
                    tex.ReadPixels(new Rect(0, 0, ShotW, ShotH), 0, 0); tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(ShotDir, $"{job.tag}_{v.n}.png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    job.frame = 0;
                    job.vi++;
                }
            }
            catch (Exception e)
            {
                Log("shots 실패: " + e.Message);
                Debug.LogException(e);
                EndShots();
            }
            return true;
        }

        static void EndShots()
        {
            if (job == null) return;
            if (job.cam != null) job.cam.targetTexture = null;
            if (job.go != null) Object.DestroyImmediate(job.go);
            if (job.rt != null) Object.DestroyImmediate(job.rt);
            job = null;
            File.WriteAllText(Path.Combine(Dir, "harbor_done.txt"), DateTime.Now.ToString("HH:mm:ss"));
        }
    }
}

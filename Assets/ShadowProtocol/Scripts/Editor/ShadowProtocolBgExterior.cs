using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    /// 배경 교체 — 바깥 건물(2026-12-15, 사용자 "모든 배경에 대충 만든 것 고치고 제대로 된 건물로 만들어").
    /// Blender로 만든 모델(Assets/ShadowProtocol/Art/Buildings/Exterior/*.fbx, 작업 파일 ArtSource/buildings_20261215/exterior)을 열린 씬에 놓는다.
    ///   WH7_Roof / WH7_AnnexRoof : 7번 창고 홀·사무동 지붕(난간벽·채광창 턱·공조기·물탱크). 채광창 자리는 뚫려 있고 그림자를 드리우지 않는다(실내 빛 그대로).
    ///   WH7_WallKit              : 외벽 부품(굽도리, 하역 셔터, 문틀·차양, 간판 틀·등, 홈통, 환기 갤러리, 분전함, 실외기, 사다리, 창).
    ///   WH7_Apron                : 하역문 앞 콘크리트 포장(두께 1cm).
    ///   BX_Drain ×3              : 배수구(옛 Drain·Grate 상자는 끈다).
    ///   BX_WallLamp ×5           : 사무동 벽등(옛 WallLamp 상자는 끄고, 빛나는 면 재질은 옛 것 그대로).
    ///   FB_* 8종 11채            : 먼 도시 건물(창 불빛). 옛 FarBuildings 상자 4개는 이미 꺼져 있고 그대로 둔다.
    /// 충돌체는 하나도 만들지 않고 기존 충돌체도 건드리지 않는다(걷기·엄폐·내비·카메라 충돌 그대로). 새 물체는 모두 씬 뿌리의 "BgExterior" 아래.
    /// 되돌리기 메뉴는 BgExterior 를 지우고 끈 옛 도형을 다시 켠다. 여러 번 돌려도 결과가 같다.
    /// </summary>
    public static class ShadowProtocolBgExterior
    {
        const string MenuApply = "ShadowProtocol/배경 교체/바깥 건물";
        const string MenuRevert = "ShadowProtocol/배경 교체/바깥 건물 되돌리기";
        const string Dir = "Assets/ShadowProtocol/Art/Buildings/Exterior";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string NearFbx = Dir + "/BX_Warehouse7.fbx";
        const string FarFbx = Dir + "/BX_FarBuildings.fbx";
        const string RootName = "BgExterior";
        const string LogPath = "Captures/buildings_20261215/exterior/apply_log.txt";

        // 이름, 질감(없으면 ""), 색(sRGB), 금속, 매끈함 — 질감이 있으면 금속·매끈함은 마스크 지도가 정한다
        static readonly (string n, string tex, float r, float g, float b, float metal, float smooth)[] LitDefs =
        {
            ("BX_SidingDark", "BX_Siding", .42f, .47f, .52f, 0f, 0f), ("BX_SidingPale", "BX_Siding", .86f, .87f, .85f, 0f, 0f),
            ("BX_Roof", "BX_Roof", .50f, .52f, .55f, 0f, 0f), ("BX_RoofGreen", "BX_Concrete", .30f, .52f, .36f, 0f, 0f),
            ("BX_Concrete", "BX_Concrete", .80f, .80f, .78f, 0f, 0f), ("BX_ConcreteDark", "BX_Concrete", .42f, .42f, .42f, 0f, 0f),
            ("BX_SteelDark", "BX_Steel", .20f, .22f, .25f, 0f, 0f), ("BX_SteelGalv", "BX_Steel", .68f, .70f, .72f, 0f, 0f),
            ("BX_SteelRed", "BX_Steel", .62f, .10f, .08f, 0f, 0f), ("BX_SteelWhite", "BX_Steel", .88f, .88f, .85f, 0f, 0f),
            ("BX_Tank", "BX_Steel", .92f, .80f, .42f, 0f, 0f), ("BX_Shutter", "BX_Shutter", .62f, .66f, .70f, 0f, 0f),
            ("BX_Hazard", "BX_Hazard", 1f, 1f, 1f, 0f, 0f),
            ("BX_Black", "", .02f, .02f, .022f, 0f, .15f), ("BX_GlassDark", "", .03f, .04f, .05f, .1f, .88f),
            ("BX_FarBody", "BX_Concrete", .34f, .34f, .35f, 0f, 0f), ("BX_FarRoof", "BX_Concrete", .22f, .22f, .23f, 0f, 0f),
            ("BX_FarTrim", "BX_Steel", .22f, .23f, .25f, 0f, 0f),
        };
        // 이름, 발광색, 밝기(nits) — 항구 배경(HB_*)과 같은 눈금: 등 300, 간판 30~40, 창 9
        static readonly (string n, float r, float g, float b, float nits)[] EmisDefs =
        {
            ("BX_LampWarm", 1f, .72f, .42f, 160f), ("BX_LampCool", .82f, .90f, 1f, 160f), ("BX_Red", 1f, .08f, .04f, 400f),
            ("BX_KeepEmissive", 1f, .92f, .78f, 200f),
            ("BX_FarLitCool", .75f, .86f, 1f, 40f), ("BX_FarLitWarm", 1f, .70f, .40f, 40f), ("BX_FarSign", .30f, .55f, 1f, 30f),
        };
        // 질감 발광 재질: 이름, 기본색 지도, 발광 지도, nits
        static readonly (string n, string baseTex, string emisTex, string mask, float nits)[] EmisTexDefs =
        {
            ("BX_WindowLit", "BX_WindowLit_BaseColor", "BX_WindowLit_Emis", "", 22f),
            ("BX_FacadeA", "BX_FacadeA_BaseColor", "BX_FacadeA_Emis", "BX_FacadeA_Mask", 9f),
            ("BX_FacadeB", "BX_FacadeB_BaseColor", "BX_FacadeB_Emis", "BX_FacadeB_Mask", 9f),
        };

        /// <summary>먼 건물 배치: 모델, x, z, 회전(도). 회전 0일 때 앞면(현관·발코니)은 +Z. 항구 배경(HB_*) 건물과 물길(x &lt; -60)을 피해 동·남·북쪽 80~180m.</summary>
        static readonly (string m, float x, float z, float yaw)[] FarLayout =
        {
            ("FB_OfficeA", 118f, 34f, -90f), ("FB_AptSlab", 150f, -78f, -70f), ("FB_AptTower", 104f, -128f, 20f),
            ("FB_ParkingDeck", 128f, 96f, -90f), ("FB_ColdStore", 64f, 150f, 180f), ("FB_OfficeStep", -6f, 150f, 180f),
            ("FB_Motel", 30f, -152f, 0f), ("FB_Customs", -40f, -128f, 0f),
            ("FB_OfficeA", 170f, -10f, -100f), ("FB_AptTower", 165f, 60f, -80f), ("FB_Motel", -34f, 118f, 170f),
        };

        [MenuItem(MenuApply)]
        public static void ApplyMenu() => WriteLog(Apply(true));

        [MenuItem(MenuRevert)]
        public static void RevertMenu() => WriteLog(Revert(true));

        public static string Apply(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "바깥 건물: 플레이 중에는 돌리지 않는다";
            var log = new List<string>();
            var near = PrepareModel(NearFbx, out string why1);
            var far = PrepareModel(FarFbx, out string why2);
            if (near == null) return "바깥 건물: 모델 없음 — " + why1;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

            // 다시 돌릴 때: 옛 결과를 지우고 새로 놓는다(끈 옛 도형은 꺼진 채 그대로 다시 처리)
            var old = FindRoot();
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var rootGo = new GameObject(RootName);
            var root = rootGo.transform;
            var mod = rootGo.AddComponent<NavMeshModifier>();
            mod.ignoreFromBuild = true; // 내비 굽기에서 뺀다(충돌체도 없음)

            // ---------- 7번 창고 ----------
            var wh = Group(root, "Warehouse7");
            int tris = 0;
            foreach (var (name, shadow) in new[] { ("WH7_WallKit", true), ("WH7_Roof", false), ("WH7_AnnexRoof", false), ("WH7_Apron", false) })
            {
                var go = Place(wh, near, name, Vector3.zero, Quaternion.identity, shadow);
                if (go == null) { log.Add(name + " 없음"); continue; }
                tris += Tris(go);
            }
            log.Add($"창고 외관 4개(삼각형 {tris})");
            // 문·등에 약한 실제 빛(그림자 없음, 좁은 범위): 빛나는 등갓만 있고 벽이 어두우면 가짜로 보인다
            var lights = Group(root, "Lights");
            var cool = new Color(.82f, .90f, 1f);
            SmallSpot(lights, "DoorPackLight", new Vector3(-16.36f, 4.30f, 1.95f), cool, 45f, 6.5f);
            SmallSpot(lights, "WallPackLight", new Vector3(-16.36f, 4.30f, -11.2f), cool, 35f, 6f);
            SmallSpot(lights, "CanopyLight", new Vector3(-16.36f, 2.56f, 12.9f), cool, 22f, 4.5f);

            // ---------- 간판 틀 ----------
            var frame = FindByPath("ScenePolish/Props2/WallSigns/Sign_Velos_Frame");
            if (frame != null) { if (frame.activeSelf) frame.SetActive(false); log.Add("간판 틀 상자 끔"); }
            else log.Add("간판 틀 상자 못 찾음(새 틀만 놓음)");

            // ---------- 배수구 ----------
            var parking = FindByPath("Environment/ParkingLines");
            if (parking != null)
            {
                var dg = Group(root, "Drains");
                int nd = 0, off = 0;
                foreach (Transform c in parking.transform)
                {
                    if (c.name == "Drain")
                    {
                        var p = c.position;
                        var dgo = Place(dg, near, "BX_Drain", new Vector3(p.x, 0f, p.z), Quaternion.identity, false);
                        if (dgo != null) dgo.layer = c.gameObject.layer; // SmallDetail(멀면 카메라가 안 그리는 층) 그대로
                        nd++;
                    }
                    if ((c.name == "Drain" || c.name == "Grate") && c.gameObject.activeSelf) { c.gameObject.SetActive(false); off++; }
                }
                log.Add($"배수구 {nd}개(옛 상자 {off}개 끔)");
            }
            else log.Add("Environment/ParkingLines 못 찾음");

            // ---------- 사무동 벽등 ----------
            var annex = FindByPath("Environment/AnnexLights");
            if (annex != null)
            {
                var lg = Group(root, "AnnexWallLamps");
                int nl = 0;
                foreach (Transform c in annex.transform)
                {
                    if (c.name != "WallLamp") continue;
                    var p = c.position;
                    // 옛 상자는 벽에 붙어 있다: z 12.07(홀 북벽, 벽이 -Z 쪽) / z 19.43(사무동 북벽, 벽이 +Z 쪽). 모델은 벽이 +Z
                    var rot = p.z < 16f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                    var go = Place(lg, near, "BX_WallLamp", p, rot, false);
                    if (go == null) continue;
                    go.layer = c.gameObject.layer;
                    var oldMr = c.GetComponent<MeshRenderer>();
                    if (oldMr != null && oldMr.sharedMaterial != null)
                    {
                        var mr = go.GetComponent<MeshRenderer>();
                        var mats = mr.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].name == "BX_KeepEmissive") mats[i] = oldMr.sharedMaterial;
                        mr.sharedMaterials = mats;
                    }
                    if (c.gameObject.activeSelf) c.gameObject.SetActive(false);
                    nl++;
                }
                log.Add($"사무동 벽등 {nl}개");
            }
            else log.Add("Environment/AnnexLights 못 찾음");

            // ---------- 먼 건물 ----------
            if (far != null)
            {
                var fg = Group(root, "FarBuildings2");
                int nf = 0, ft = 0;
                foreach (var p in FarLayout)
                {
                    var go = Place(fg, far, p.m, new Vector3(p.x, 0f, p.z), Quaternion.Euler(0f, p.yaw, 0f), false);
                    if (go == null) { log.Add(p.m + " 없음"); continue; }
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(0.006f, new Renderer[] { go.GetComponent<MeshRenderer>() }) });
                    lod.RecalculateBounds();
                    nf++; ft += Tris(go);
                }
                log.Add($"먼 건물 {nf}채(삼각형 {ft})");
            }
            else log.Add("먼 건물 모델 없음 — " + why2);

            if (save)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return "바깥 건물 교체: " + string.Join(", ", log) + (save ? ", 씬 저장" : "");
        }

        public static string Revert(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "바깥 건물 되돌리기: 플레이 중에는 돌리지 않는다";
            int on = 0;
            var root = FindRoot();
            bool had = root != null;
            if (had) Object.DestroyImmediate(root.gameObject);
            var frame = FindByPath("ScenePolish/Props2/WallSigns/Sign_Velos_Frame");
            if (frame != null && !frame.activeSelf) { frame.SetActive(true); on++; }
            var parking = FindByPath("Environment/ParkingLines");
            if (parking != null)
                foreach (Transform c in parking.transform)
                    if ((c.name == "Drain" || c.name == "Grate") && !c.gameObject.activeSelf) { c.gameObject.SetActive(true); on++; }
            var annex = FindByPath("Environment/AnnexLights");
            if (annex != null)
                foreach (Transform c in annex.transform)
                    if (c.name == "WallLamp" && !c.gameObject.activeSelf) { c.gameObject.SetActive(true); on++; }
            if (save)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return $"바깥 건물 되돌리기: {(had ? "BgExterior 지움" : "BgExterior 없음")}, 옛 도형 {on}개 다시 켬" + (save ? ", 씬 저장" : "");
        }

        // ---------------------------------------------------------------- 씬 도우미
        static Transform FindRoot()
        {
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (go.name == RootName) return go.transform;
            return null;
        }

        /// <summary>뿌리부터 이름 길로 찾는다(꺼진 물체도). GameObject.Find 는 꺼진 것을 못 찾는다</summary>
        static GameObject FindByPath(string path)
        {
            var parts = path.Split('/');
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (go.name != parts[0]) continue;
                var t = go.transform;
                for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
                if (t != null) return t.gameObject;
            }
            return null;
        }

        static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static int Tris(GameObject go)
        {
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return 0;
            int n = 0;
            for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) n += (int)(mf.sharedMesh.GetIndexCount(i) / 3);
            return n;
        }

        /// <summary>FBX 안의 물체 하나를 씬에 놓는다(메시·재질만 복사, 충돌체 없음)</summary>
        static GameObject Place(Transform parent, GameObject model, string name, Vector3 pos, Quaternion rot, bool shadow)
        {
            var src = model.name == name ? model.transform : model.transform.Find(name);
            if (src == null) { Debug.LogWarning("[ShadowProtocol] 바깥 건물 모델에 없음: " + name); return null; }
            var smf = src.GetComponent<MeshFilter>();
            var smr = src.GetComponent<MeshRenderer>();
            if (smf == null || smr == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot * src.localRotation;
            go.transform.localScale = src.localScale;
            go.AddComponent<MeshFilter>().sharedMesh = smf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = smr.sharedMaterials;
            mr.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        static void SmallSpot(Transform parent, string name, Vector3 pos, Color c, float candela, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            var l = go.AddComponent<Light>();
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) { hd = go.AddComponent<HDAdditionalLightData>(); HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd); }
            l.type = LightType.Spot;
            l.spotAngle = 140f;
            l.innerSpotAngle = 50f;
            l.range = range;
            l.color = c;
            l.useColorTemperature = false;
            l.lightUnit = LightUnit.Candela;
            l.intensity = candela;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.shadows = LightShadows.None;
            hd.affectsVolumetric = true;
            hd.volumetricDimmer = 0.2f;
        }

        // ---------------------------------------------------------------- 재질·가져오기
        static GameObject PrepareModel(string fbx, out string why)
        {
            why = "";
            if (!File.Exists(fbx)) { why = fbx + " 없음"; return null; }
            if (AssetImporter.GetAtPath(fbx) == null) AssetDatabase.Refresh();
            var mats = Materials();
            var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
            if (imp == null) { why = "ModelImporter 없음: " + fbx; return null; }
            imp.animationType = ModelImporterAnimationType.None;
            imp.importAnimation = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.addCollider = false;
            imp.isReadable = false;
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.generateSecondaryUV = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var kv in mats)
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            imp.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) why = "가져오기 실패: " + fbx;
            return model;
        }

        static Dictionary<string, Material> cache;

        static Dictionary<string, Material> Materials()
        {
            if (cache != null && cache.Values.All(m => m != null)) return cache;
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
            var d = new Dictionary<string, Material>();
            foreach (var q in LitDefs)
            {
                var m = Lit(q.n, new Color(q.r, q.g, q.b).linear, q.metal, q.smooth);
                if (q.tex != "") SetMaps(m, q.tex + "_BaseColor", q.tex + "_Normal", q.tex + "_Mask");
                Finish(m); d[q.n] = m;
            }
            foreach (var q in EmisDefs)
            {
                var c = new Color(q.r, q.g, q.b);
                var m = Lit(q.n, c * 0.3f, 0f, 0.5f);
                HDMaterial.SetUseEmissiveIntensity(m, true);
                HDMaterial.SetEmissiveColor(m, c);
                HDMaterial.SetEmissiveIntensity(m, q.nits, EmissiveIntensityUnit.Nits);
                Finish(m); d[q.n] = m;
            }
            foreach (var q in EmisTexDefs)
            {
                var m = Lit(q.n, Color.white, 0.05f, 0.6f);
                SetMaps(m, q.baseTex, "", q.mask);
                m.SetTexture("_EmissiveColorMap", Tex(q.emisTex, false, true));
                HDMaterial.SetUseEmissiveIntensity(m, true);
                HDMaterial.SetEmissiveColor(m, Color.white);
                HDMaterial.SetEmissiveIntensity(m, q.nits, EmissiveIntensityUnit.Nits);
                Finish(m); d[q.n] = m;
            }
            AssetDatabase.SaveAssets();
            cache = d;
            return d;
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
            return m;
        }

        static void SetMaps(Material m, string baseTex, string normalTex, string maskTex)
        {
            if (baseTex != "") m.SetTexture("_BaseColorMap", Tex(baseTex, false, true));
            if (normalTex != "") { m.SetTexture("_NormalMap", Tex(normalTex, true, false)); m.SetFloat("_NormalScale", 1f); }
            if (maskTex != "")
            {
                m.SetTexture("_MaskMap", Tex(maskTex, false, false));
                m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
                m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
                m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            }
        }

        static void Finish(Material m)
        {
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
        }

        static Texture2D Tex(string name, bool normal, bool srgb)
        {
            string path = $"{TexDir}/{name}.png";
            if (!File.Exists(path)) { Debug.LogWarning("[ShadowProtocol] 바깥 건물 텍스처 없음: " + path); return null; }
            if (AssetImporter.GetAtPath(path) == null) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                bool dirty = false;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; dirty = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
                if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
                if (ti.alphaIsTransparency) { ti.alphaIsTransparency = false; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void WriteLog(string msg)
        {
            Debug.Log("[ShadowProtocol] " + msg);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                File.AppendAllText(LogPath, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + "\n");
            }
            catch (System.Exception e) { Debug.LogWarning("[ShadowProtocol] 바깥 건물 기록 실패: " + e.Message); }
        }
    }
}

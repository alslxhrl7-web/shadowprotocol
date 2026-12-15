using System.Collections.Generic;
using System.IO;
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
    /// 배경 교체 — 원경(도시·항만), 2026-12-15. 사용자 "임시로 된 것들 치우고 제대로 된 건물·불빛·공장… 실제 장소처럼".
    /// 모델: Assets/ShadowProtocol/Art/Buildings/Skyline/SK_Skyline.fbx (작업 파일 ArtSource/skyline_20261215, Blender 직접 모델링)
    ///   도시 11종: 유리 오피스 타워·계단식 오피스·판상형 아파트 2·탑상형 아파트·호텔·오래된 상가(네온 십자가)·중층 오피스·오피스텔·냉장 물류센터·모텔
    ///   항만 8종: 컨테이너 크레인(붐 내림/올림)·정박한 컨테이너선·톱니 지붕 공장·굴뚝 2·저장 탱크 무리·방파제 등대
    /// 재질 3개(아틀라스): SK_City(외벽·창 불빛), SK_Sign(가상 간판·LED), SK_Lamp(항공 장애등·투광등).
    /// 끄는 것(렌더러만 끔, 지우지 않음): 옛 먼 건물 BgExterior/FarBuildings2/FB_*, 상자형 고층 ScenePolish/Harbor/HB_Tower*, 붐 올린 옛 크레인 HB_STSCraneUp.
    /// 충돌체 없음, 내비 굽기 제외. 새 물체는 씬 뿌리 "BgSkyline" 아래. 여러 번 돌려도 같은 결과. 플레이 중에는 아무것도 안 한다.
    /// </summary>
    public static class ShadowProtocolBgSkyline
    {
        const string MenuApply = "ShadowProtocol/배경 교체/원경(도시·항만)";
        const string MenuRevert = "ShadowProtocol/배경 교체/원경 되돌리기";
        const string Dir = "Assets/ShadowProtocol/Art/Buildings/Skyline";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string Fbx = Dir + "/SK_Skyline.fbx";
        const string RootName = "BgSkyline";
        const string LogPath = "Captures/bg_skyline/apply_log.txt";

        // 재질: 이름, 아틀라스 접두어, 발광 nits — 기존 눈금(창 9~22, 간판 30~40, 등 300~400)에 맞춤
        static readonly (string n, string tex, float nits)[] MatDefs =
        {
            ("SK_City", "SK_City", 14f), ("SK_Sign", "SK_Sign", 34f), ("SK_Lamp", "SK_Lamp", 400f),
        };

        /// <summary>배치: 모델, x, y, z, 회전(도). 건물 앞(+Z)·크레인 붐(+X)·뱃머리(+Z). 무대(x -60..16, z -20..21)에서 110~280m, 기존 항구 건물(HB_*)과 겹치지 않게.</summary>
        static readonly (string m, float x, float y, float z, float yaw)[] Layout =
        {
            // 북쪽 시가지
            ("SK_AptSlab", -40f, 0f, 150f, 180f), ("SK_AptSlabB", 38f, 0f, 168f, 172f), ("SK_AptTower", -6f, 0f, 212f, 12f),
            ("SK_GlassTower", 88f, 0f, 222f, 200f), ("SK_OldShops", 8f, 0f, 130f, 180f), ("SK_Motel", -14f, 0f, 131f, 180f),
            ("SK_Officetel", -80f, 0f, 182f, 160f), ("SK_Hotel", 122f, 0f, 150f, 225f),
            // 동쪽
            ("SK_SteppedOffice", 168f, 0f, 36f, -90f), ("SK_MidOffice", 138f, 0f, -28f, -95f), ("SK_GlassTower", 205f, 0f, -80f, -110f),
            ("SK_AptTower", 182f, 0f, 108f, -50f), ("SK_Officetel", 140f, 0f, 86f, -75f), ("SK_ColdStore", 150f, 0f, -122f, -60f),
            // 남쪽
            ("SK_AptSlab", -30f, 0f, -160f, 0f), ("SK_AptSlabB", 42f, 0f, -174f, 8f), ("SK_Hotel", 100f, 0f, -152f, -25f),
            ("SK_OldShops", -6f, 0f, -134f, 0f), ("SK_Motel", 16f, 0f, -136f, 0f), ("SK_AptTower", -80f, 0f, -205f, 25f),
            ("SK_SteppedOffice", 70f, 0f, -230f, 10f), ("SK_MidOffice", -64f, 0f, -142f, 15f),
            // 뒤쪽 층(250~300m): 도시가 끝없이 이어져 보이게. 같은 종류는 방향을 달리 돌린다
            ("SK_Officetel", 30f, 0f, 262f, 10f), ("SK_MidOffice", -50f, 0f, 255f, 170f), ("SK_AptSlabB", 150f, 0f, 232f, 205f),
            ("SK_SteppedOffice", -100f, 0f, 258f, 150f), ("SK_Hotel", 62f, 0f, 282f, 0f),
            ("SK_AptSlab", 240f, 0f, 20f, -90f), ("SK_Officetel", 228f, 0f, 150f, -120f), ("SK_MidOffice", 228f, 0f, -140f, -70f),
            ("SK_Officetel", 140f, 0f, -215f, -30f), ("SK_AptSlab", -10f, 0f, -262f, 0f), ("SK_GlassTower", -150f, 0f, -245f, 20f),
            // 가운데 거리(120~140m) 저층 가게·모텔 줄
            ("SK_OldShops", 120f, 0f, 40f, -90f), ("SK_Motel", 118f, 0f, 62f, -95f),
            // 서쪽 건너편 공업지대(땅 높이 0.66)
            ("SK_Factory", -238f, .66f, -10f, 90f), ("SK_ChimneyA", -205f, .66f, -80f, 0f), ("SK_ChimneyB", -262f, .66f, 62f, 0f),
            ("SK_TankFarm", -230f, .66f, 122f, 0f), ("SK_TankFarm", -212f, .66f, -150f, 30f),
            // 건너편 안벽: 크레인(바다 쪽 다리 x -104), 정박한 컨테이너선(물 높이 -1.7), 물길 남쪽 끝 등대
            ("SK_CraneDown", -104f, .66f, -80f, 0f), ("SK_CraneDown", -104f, .66f, -54f, 0f), ("SK_CraneDown", -104f, .66f, -28f, 0f),
            ("SK_CraneUp", -104f, .66f, 56f, 0f),
            ("SK_Ship", -90f, -1.7f, -52f, 0f), ("SK_Lighthouse", -94f, -.07f, -104f, 0f),
        };

        static readonly HashSet<string> ShadowCasters = new HashSet<string> { "SK_Ship", "SK_CraneDown", "SK_CraneUp", "SK_Lighthouse" };

        [MenuItem(MenuApply)]
        public static void ApplyMenu() => WriteLog(Apply(true));

        [MenuItem(MenuRevert)]
        public static void RevertMenu() => WriteLog(Revert(true));

        public static string Apply(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "원경: 플레이 중에는 돌리지 않는다";
            var model = PrepareModel(out string why);
            if (model == null) return "원경: 모델 없음 — " + why;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var old = FindRoot();
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var rootGo = new GameObject(RootName);
            var root = rootGo.transform;
            rootGo.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            var log = new List<string>();
            int n = 0, tris = 0;
            var city = Group(root, "City"); var port = Group(root, "Port");
            foreach (var p in Layout)
            {
                bool isPort = p.m.StartsWith("SK_Crane") || p.m == "SK_Ship" || p.m == "SK_Lighthouse" || p.m == "SK_Factory" ||
                              p.m.StartsWith("SK_Chimney") || p.m == "SK_TankFarm";
                var go = Place(isPort ? port : city, model, p.m, new Vector3(p.x, p.y, p.z), Quaternion.Euler(0f, p.yaw, 0f), ShadowCasters.Contains(p.m));
                if (go == null) { log.Add(p.m + " 없음"); continue; }
                n++; tris += Tris(go);
                // 일하는 크레인: 트롤리 아래 투광(배 갑판을 실제로 비춤, 그림자 없음)
                if (p.m == "SK_CraneDown")
                    Spot(go.transform, "CraneFlood", new Vector3(14f, 42.5f, 0f), new Color(.92f, .94f, 1f), 9000f, 60f, 80f);
            }
            log.Add($"원경 {n}개(삼각형 {tris})");

            // 옛 임시 원경 끄기(렌더러만)
            int off = 0;
            off += SetRenderers("BgExterior/FarBuildings2", c => c.StartsWith("FB_"), false);
            off += SetRenderers("ScenePolish/Harbor", c => c.StartsWith("HB_Tower") || c == "HB_STSCraneUp", false);
            log.Add($"옛 원경 렌더러 {off}개 끔");

            if (save)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return "원경 교체: " + string.Join(", ", log) + (save ? ", 씬 저장" : "");
        }

        public static string Revert(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "원경 되돌리기: 플레이 중에는 돌리지 않는다";
            var root = FindRoot();
            bool had = root != null;
            if (had) Object.DestroyImmediate(root.gameObject);
            int on = SetRenderers("BgExterior/FarBuildings2", c => c.StartsWith("FB_"), true)
                   + SetRenderers("ScenePolish/Harbor", c => c.StartsWith("HB_Tower") || c == "HB_STSCraneUp", true);
            if (save)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return $"원경 되돌리기: {(had ? "BgSkyline 지움" : "BgSkyline 없음")}, 옛 렌더러 {on}개 다시 켬" + (save ? ", 씬 저장" : "");
        }

        // ---------------------------------------------------------------- 씬 도우미
        static Transform FindRoot()
        {
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (go.name == RootName) return go.transform;
            return null;
        }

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

        /// <summary>부모 아래 이름이 맞는 자식들의 렌더러를 켜거나 끈다. 바뀐 개수</summary>
        static int SetRenderers(string parentPath, System.Func<string, bool> match, bool enabled)
        {
            var parent = FindByPath(parentPath);
            if (parent == null) return 0;
            int k = 0;
            foreach (Transform c in parent.transform)
            {
                if (!match(c.name)) continue;
                foreach (var r in c.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled != enabled) { r.enabled = enabled; k++; }
            }
            return k;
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

        static GameObject Place(Transform parent, GameObject model, string name, Vector3 pos, Quaternion rot, bool shadow)
        {
            var src = model.transform.Find(name);
            if (src == null) { Debug.LogWarning("[ShadowProtocol] 원경 모델에 없음: " + name); return null; }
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
            mr.receiveShadows = shadow;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        static void Spot(Transform parent, string name, Vector3 local, Color c, float candela, float range, float angle)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            var l = go.AddComponent<Light>();
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) { hd = go.AddComponent<HDAdditionalLightData>(); HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd); }
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * .5f;
            l.range = range;
            l.color = c;
            l.useColorTemperature = false;
            l.lightUnit = LightUnit.Candela;
            l.intensity = candela;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.shadows = LightShadows.None;
            hd.affectsVolumetric = true;
            hd.volumetricDimmer = 0.3f;
        }

        // ---------------------------------------------------------------- 재질·가져오기
        static GameObject PrepareModel(out string why)
        {
            why = "";
            if (!File.Exists(Fbx)) { why = Fbx + " 없음"; return null; }
            if (AssetImporter.GetAtPath(Fbx) == null) AssetDatabase.Refresh();
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
            var mats = new Dictionary<string, Material>();
            foreach (var d in MatDefs) mats[d.n] = Mat(d.n, d.tex, d.nits);
            AssetDatabase.SaveAssets();
            var imp = AssetImporter.GetAtPath(Fbx) as ModelImporter;
            if (imp == null) { why = "ModelImporter 없음"; return null; }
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
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            if (model == null) why = "가져오기 실패";
            return model;
        }

        static Material Mat(string name, string tex, float nits)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", Tex(tex + "_BaseColor", true));
            m.SetTexture("_MaskMap", Tex(tex + "_Mask", false));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetTexture("_EmissiveColorMap", Tex(tex + "_Emis", true));
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D Tex(string name, bool srgb)
        {
            string path = $"{TexDir}/{name}.png";
            if (!File.Exists(path)) { Debug.LogWarning("[ShadowProtocol] 원경 텍스처 없음: " + path); return null; }
            if (AssetImporter.GetAtPath(path) == null) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                bool dirty = false;
                if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
                if (ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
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
            catch (System.Exception e) { Debug.LogWarning("[ShadowProtocol] 원경 기록 실패: " + e.Message); }
        }
    }
}

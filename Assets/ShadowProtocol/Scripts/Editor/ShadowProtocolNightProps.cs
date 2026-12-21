using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 첫째·둘째 밤 목표 소품(2026-12-20): Tools/NightProps(그림 textures.py, 모델 build.py) → 재질 · 프리팹(Resources/NightProps).
    /// 씬은 건드리지 않는다. ChapterObjective가 실행 때 놓는다. 여러 번 돌려도 같다.
    /// </summary>
    public static class ShadowProtocolNightProps
    {
        const string Dir = "Assets/ShadowProtocol/Models/NightProps/", Res = "Assets/ShadowProtocol/Resources/NightProps/", Src = "Tools/NightProps/tex/";

        [MenuItem("ShadowProtocol/Night Props")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory(Res);
            foreach (var n in new[] { "NP_Sheet", "NP_PlateLog", "NP_PlateKey", "NP_TagOffice", "NP_TagOther", "NP_Steel_color", "NP_Steel_mask", "NP_Steel_normal" }) File.Copy(Src + n + ".png", Dir + n + ".png", true);
            File.Copy(Src + "photo_log.png", Dir + "NP_Screen.png", true); File.Copy(Src + "photo_log.png", Res + "NP_Photo_Log.png", true); File.Copy(Src + "photo_key.png", Res + "NP_Photo_Key.png", true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Tex(Dir + "NP_Steel_mask.png", false, false); Tex(Dir + "NP_Steel_normal.png", false, true);
            foreach (var n in new[] { "NP_Photo_Log", "NP_Photo_Key" })
            { var ti = (TextureImporter)AssetImporter.GetAtPath(Res + n + ".png"); ti.npotScale = TextureImporterNPOTScale.None; ti.mipmapEnabled = false; ti.SaveAndReimport(); }
            var steel = Mat("Steel", new Color(.30f, .35f, .32f), 0f, .5f); // 2026-12-21: 얼룩 · 녹 색 텍스처는 콘크리트처럼 읽혔다(검사 3차 15번) → 도장 철판 한 색
            steel.SetTexture("_MaskMap", T("NP_Steel_mask")); steel.SetTexture("_NormalMap", T("NP_Steel_normal")); steel.SetFloat("_MetallicRemapMin", 0f); steel.SetFloat("_MetallicRemapMax", 0f); steel.SetFloat("_SmoothnessRemapMin", 0f); steel.SetFloat("_SmoothnessRemapMax", 1f);
            HDMaterial.ValidateMaterial(steel);
            var m = new Dictionary<string, Material>
            {
                ["Steel"] = steel, ["Inner"] = Mat("Inner", new Color(.20f, .21f, .20f), 0f, .3f), ["Sheet"] = Mat("Sheet", Color.white, 0f, .12f, "NP_Sheet"),
                ["PlateLog"] = Mat("PlateLog", Color.white, 0f, .35f, "NP_PlateLog"), ["PlateKey"] = Mat("PlateKey", Color.white, 0f, .35f, "NP_PlateKey"),
                ["TagOffice"] = Mat("TagOffice", Color.white, 0f, .3f, "NP_TagOffice"), ["TagOther"] = Mat("TagOther", Color.white, 0f, .3f, "NP_TagOther"),
                ["Clip"] = Mat("Clip", new Color(.62f, .62f, .60f), 1f, .62f), ["Brass"] = Mat("Brass", new Color(.72f, .58f, .32f), 1f, .6f), ["Board"] = Mat("Board", new Color(.36f, .26f, .18f), 0f, .25f),
                ["Red"] = Mat("Red", new Color(.6f, .08f, .06f), 0f, .5f), ["Black"] = Mat("Black", new Color(.07f, .07f, .075f), 0f, .45f), ["Clay"] = Mat("Clay", new Color(.45f, .38f, .31f), 0f, .1f),
                ["Tin"] = Mat("Tin", new Color(.55f, .55f, .53f), 1f, .6f), ["Glass"] = Mat("Glass", new Color(.03f, .04f, .06f), 0f, .92f), ["Lamp"] = Mat("Lamp", new Color(.9f, .85f, .75f), 0f, .4f),
            };
            var lamp = m["Lamp"]; lamp.SetColor("_EmissiveColor", new Color(1f, .80f, .52f) * 60f); lamp.SetFloat("_EmissiveExposureWeight", 1f); HDMaterial.ValidateMaterial(lamp); EditorUtility.SetDirty(lamp);
            var scr = Mat("Screen", new Color(.1f, .1f, .1f), 0f, .6f, "NP_Screen"); scr.SetTexture("_EmissiveColorMap", T("NP_Screen")); scr.SetColor("_EmissiveColor", Color.white * .55f); scr.SetFloat("_EmissiveExposureWeight", 1f); HDMaterial.ValidateMaterial(scr); EditorUtility.SetDirty(scr); m["Screen"] = scr; // 사진기 뒤 화면
            Prefab("NP_LogBoard", m, new Vector3(0f, .27f, .075f), new Vector3(0f, -.10f, .02f), new Vector3(0f, .372f, .115f));
            Prefab("NP_KeyBox", m, new Vector3(0f, .17f, .065f), new Vector3(0f, -.06f, .01f), new Vector3(0f, .238f, .08f));
            Prefab("NP_HeldCam", m, null, default); Prefab("NP_HeldTin", m, null, default);
            AssetDatabase.SaveAssets();
            Debug.Log("[밤 소품] 프리팹 4개 저장");
        }

        static Texture2D T(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + n + ".png");
        static void Tex(string p, bool srgb, bool normal) { var ti = (TextureImporter)AssetImporter.GetAtPath(p); ti.sRGBTexture = srgb; ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.anisoLevel = 8; ti.SaveAndReimport(); }

        static Material Mat(string n, Color c, float metal, float smooth, string tex = null)
        {
            string p = Dir + "NP_" + n + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth); m.enableInstancing = true;
            m.SetTexture("_BaseColorMap", tex == null ? null : T(tex));
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }

        static void Prefab(string name, Dictionary<string, Material> mats, Vector3? lampAt, Vector3 lampTo, Vector3 plate = default)
        {
            string fbx = Dir + name + ".fbx"; var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None; mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.CalculateMikk; mi.importCameras = mi.importLights = false;
            foreach (var id in new List<AssetImporter.SourceAssetIdentifier>(mi.GetExternalObjectMap().Keys)) mi.RemoveRemap(id);
            foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            mi.SaveAndReimport();
            var root = new GameObject(name); var inst = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform); inst.name = "Mesh";
            if (lampAt.HasValue)
            {   // 함 안 작은 등: 기록지 · 열쇠만 비춘다(그림자 없음, 3m 안)
                var go = new GameObject("BoxLamp"); go.transform.SetParent(root.transform, false); go.transform.localPosition = lampAt.Value; go.transform.localRotation = Quaternion.LookRotation(lampTo - lampAt.Value, Vector3.forward);
                var l = go.AddComponent<Light>(); var hd = go.GetComponent<HDAdditionalLightData>(); if (hd == null) { hd = go.AddComponent<HDAdditionalLightData>(); HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd); }
                // 이름판 읽는 등(판만 좁게)
                var pg = new GameObject("PlateLamp"); pg.transform.SetParent(root.transform, false); Vector3 pa = plate + new Vector3(0f, .16f, .30f); pg.transform.localPosition = pa; pg.transform.localRotation = Quaternion.LookRotation(plate - pa);
                var pl = pg.AddComponent<Light>(); var ph = pg.GetComponent<HDAdditionalLightData>(); if (ph == null) { ph = pg.AddComponent<HDAdditionalLightData>(); HDAdditionalLightData.InitDefaultHDAdditionalLightData(ph); }
                pl.type = LightType.Spot; pl.spotAngle = 74f; pl.innerSpotAngle = 30f; pl.range = .8f; pl.color = new Color(1f, .86f, .66f); pl.useColorTemperature = false; pl.lightUnit = LightUnit.Candela; pl.intensity = .55f; pl.shadows = LightShadows.None; ph.affectsVolumetric = false;
                l.type = LightType.Spot; l.spotAngle = 130f; l.innerSpotAngle = 60f; l.range = 3f; l.color = new Color(1f, .84f, .62f); l.useColorTemperature = false; l.lightUnit = LightUnit.Candela; l.intensity = 2.2f; l.shadows = LightShadows.None; hd.affectsVolumetric = false;
            }
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>()) { var b = r.bounds; Debug.Log($"[밤 소품] {name}/{r.name} 가운데 {b.center.ToString("F3")} 크기 {b.size.ToString("F3")} 재질 {string.Join(",", System.Array.ConvertAll(r.sharedMaterials, x => x.name))}"); }
            PrefabUtility.SaveAsPrefabAsset(root, Res + name + ".prefab"); Object.DestroyImmediate(root);
        }
    }
}

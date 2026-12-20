using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>경비 권총 · 권총집 모델(Tools/PistolGrip/pistol_build.py · holster.py)의 재질 · 프리팹을 만든다. 여러 번 돌려도 같은 결과</summary>
    public static class ShadowProtocolPistolAssets
    {
        const string Dir = "Assets/ShadowProtocol/Models/Weapons/GuardPistol/";
        const string Prefab = "Assets/ShadowProtocol/Resources/GuardGear/";

        [MenuItem("ShadowProtocol/Guard Pistol Assets")]
        public static void Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[권총] 플레이 중에는 안 만든다"); return; }
            foreach (var n in new[] { "Grip", "Polymer", "Steel", "Weave", "Slide", "Pouch" })
            {
                var a = (TextureImporter)AssetImporter.GetAtPath(Dir + $"SP_GuardPistol_{n}_normal.png"); a.textureType = TextureImporterType.NormalMap; a.anisoLevel = 8; a.SaveAndReimport();
                var b = (TextureImporter)AssetImporter.GetAtPath(Dir + $"SP_GuardPistol_{n}_mask.png"); b.sRGBTexture = false; b.alphaSource = TextureImporterAlphaSource.FromInput; b.anisoLevel = 8; b.SaveAndReimport();
            }
            var mats = new Dictionary<string, Material>
            {
                ["SteelSlide"] = Mat("SteelSlide", new Color(0.250f, 0.256f, 0.270f), 0.80f, 0.50f, "Steel", 1f),
                ["SteelBarrel"] = Mat("SteelBarrel", new Color(0.200f, 0.203f, 0.210f), 0.75f, 0.50f, "Steel", 1f),
                ["Polymer"] = Mat("Polymer", new Color(0.021f, 0.021f, 0.020f), 0f, 0.14f, "Polymer", 1f),
                ["PolymerIn"] = Mat("PolymerIn", new Color(0.004f, 0.004f, 0.004f), 1f, 0f, null, 0f), // 방아쇠울 안쪽: 금속 1 · 검정 = 반사도 없음
                ["PolymerGrip"] = Mat("PolymerGrip", new Color(0.044f, 0.044f, 0.043f), 0f, 0.25f, "Grip", 1f),
                ["SteelEdge"] = Mat("SteelEdge", new Color(0.420f, 0.418f, 0.410f), 0.30f, 0.35f, "Steel", 1f), // 닳은 모서리
                ["Holster"] = Mat("Holster", new Color(0.016f, 0.016f, 0.017f), 0f, 0.34f, "Polymer", 1f), // 권총집 성형 수지: 총보다 검고 조금 매끈
                ["Nylon"] = Mat("Nylon", new Color(0.118f, 0.120f, 0.122f), 0f, 0.16f, "Weave", 1.1f), // 주머니 천
                ["Strap"] = Mat("Strap", new Color(0.130f, 0.131f, 0.134f), 0f, 0.22f, "Weave", 0.6f), // 띠
                ["CuffNavy"] = Mat("CuffNavy", new Color(0.032f, 0.056f, 0.135f), 0f, 0.30f, "Weave", 0.35f), // 소맷단: 소매 그림의 평균색
                ["VestOrange"] = Mat("VestOrange", new Color(0.800f, 0.285f, 0.022f), 0f, 0.24f, "Weave", 0.22f), // 조끼 천
                ["VestSilver"] = Mat("VestSilver", new Color(0.520f, 0.545f, 0.580f), 0f, 0.46f, "Weave", 0.25f), // 반사띠
                ["VestTrim"] = Mat("VestTrim", new Color(0.018f, 0.018f, 0.020f), 0f, 0.26f, "Weave", 0.5f), // 테두리
                ["SightWhite"] = Mat("SightWhite", new Color(0.42f, 0.42f, 0.40f), 0f, 0.4f, null, 0f),
            };
            // 슬라이드: 실제 모서리 자리에 닳음 · 긁힘을 그린 전용 그림(textures.py). 금속 · 매끈함은 그림 값을 그대로 쓴다
            var st = mats["SlideTop"] = Mat("SlideTop", Color.white, 1f, 0.56f, "Slide", 1f); st.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "SP_GuardPistol_Slide_color.png")); st.SetFloat("_MetallicRemapMin", 0f); st.SetFloat("_SmoothnessRemapMax", 1f); HDMaterial.ValidateMaterial(st);
            var pc = mats["PouchCloth"] = Mat("PouchCloth", Color.white, 0f, 0.2f, "Pouch", 1f); pc.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "SP_GuardPistol_Pouch_color.png")); pc.SetFloat("_SmoothnessRemapMax", 1f); HDMaterial.ValidateMaterial(pc); // 중무장 주머니
            // 반사띠: 그늘에서 누런 천장등 반사만 받아 누런 조각으로 보이지 않게 옅은 회색을 깐다(노출과 무관)
            var vs = mats["VestSilver"]; vs.SetColor("_EmissiveColor", new Color(0.030f, 0.045f, 0.075f)); vs.SetFloat("_EmissiveExposureWeight", 0f); HDMaterial.ValidateMaterial(vs); EditorUtility.SetDirty(vs);
            AssetDatabase.DeleteAsset(Dir + "SP_GuardPistol_Bore.mat"); // 예전 재질
            SavePrefab("SP_GuardPistol.fbx", "SP_GuardPistol", mats);
            SavePrefab("SP_PistolHolster.fbx", "SP_GuardHolster", mats);
            SavePrefab("SP_HolsterLeg.fbx", "SP_GuardHolsterLeg", mats);
            SavePrefab("SP_GuardKit_Heavy.fbx", "SP_GuardKit_Heavy", mats); SavePrefab("SP_GuardKit_Super.fbx", "SP_GuardKit_Super", mats);
            BodyCloth(); ShadowProtocolGuardHands.Build();
            AssetDatabase.SaveAssets();
        }

        /// <summary>FBX에 재질을 잇고 Resources/GuardGear/이름.prefab으로 저장. _LOD0 · _LOD1 메시가 있으면 LODGroup 전환 거리를 정한다</summary>
        static void SavePrefab(string fbx, string name, Dictionary<string, Material> mats)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(Dir + fbx);
            mi.isReadable = fbx == "SP_HolsterLeg.fbx" || fbx.StartsWith("SP_GuardKit"); // GuardGear가 실행 때 몸에 맞춰 스킨 메시로 만든다
            mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None; mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.CalculateMikk; mi.importCameras = mi.importLights = false;
            foreach (var id in new List<AssetImporter.SourceAssetIdentifier>(mi.GetExternalObjectMap().Keys)) mi.RemoveRemap(id);
            foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            mi.SaveAndReimport();
            var root = new GameObject(name); var inst = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Dir + fbx), root.transform); inst.name = "Mesh";
            var lg = inst.GetComponentInChildren<LODGroup>();
            if (lg != null)
            {   // 화면 높이의 5% 아래(약 5m 밖)는 간단한 메시, 0.4% 아래는 안 그림
                var l = lg.GetLODs(); l[0].screenRelativeTransitionHeight = 0.05f; l[l.Length - 1].screenRelativeTransitionHeight = 0.004f; lg.SetLODs(l); lg.RecalculateBounds();
            }
            PrefabUtility.SaveAsPrefabAsset(root, Prefab + name + ".prefab");
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
            {
                var bn = r.bounds; var m = r.GetComponent<MeshFilter>().sharedMesh;
                Debug.Log($"[권총] {name}/{r.name}: 범위 min {bn.min.ToString("F4")} max {bn.max.ToString("F4")}, 삼각형 {m.triangles.Length / 3}, LOD {lg != null}, 재질 {string.Join(",", System.Array.ConvertAll(r.sharedMaterials, x => x != null ? x.name : "없음"))}");
            }
            Object.DestroyImmediate(root);
        }

        /// <summary>경비 옷감에 천 짜임(5cm 한 장)을 얹는다. 자리는 마스크 그림의 파랑(heavy_wear.py · wear_paint.py)</summary>
        static void BodyCloth()
        {
            string p = Dir + "SP_GuardPistol_Weave_detail.png"; AssetDatabase.ImportAsset(p); var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            if (ti.sRGBTexture) { ti.sRGBTexture = false; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.anisoLevel = 8; ti.SaveAndReimport(); }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            foreach (var (n, tile) in new[] { ("heavyguard_v2", 48f), ("supervisor_v2", 42f) })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/ShadowProtocol/Models/CharactersFinal/Materials/{n}.mat"); if (m == null) { Debug.LogError("[권총] 몸 재질 없음: " + n); continue; }
                m.SetTexture("_DetailMap", t); m.SetTextureScale("_DetailMap", Vector2.one * tile); m.SetFloat("_LinkDetailsWithBase", 0f); m.SetFloat("_DetailAlbedoScale", 0.55f); m.SetFloat("_DetailNormalScale", 1f); m.SetFloat("_DetailSmoothnessScale", 0.5f);
                HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); Debug.Log($"[권총] 옷감 짜임: {n}, 디테일 켜짐 {m.IsKeywordEnabled("_DETAIL_MAP")}, 마스크 {(m.GetTexture("_MaskMap") != null ? m.GetTexture("_MaskMap").name : "없음")}");
            }
        }

        static Material Mat(string n, Color c, float metal, float smooth, string tex, float normal)
        {
            string p = Dir + "SP_GuardPistol_" + n + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth); m.enableInstancing = true;
            m.SetTexture("_NormalMap", tex == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + $"SP_GuardPistol_{tex}_normal.png")); m.SetFloat("_NormalScale", normal);
            m.SetTexture("_MaskMap", tex == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + $"SP_GuardPistol_{tex}_mask.png"));
            // 마스크 그림이 있으면 _Metallic · _Smoothness는 무시된다 → 리맵으로 값을 맞춘다(매끈함은 그림의 평균이 smooth가 되게, 얼룩은 남긴다)
            float mean = tex == "Grip" ? 0.28f : tex == "Polymer" ? 0.36f : tex == "Weave" ? 0.30f : 0.56f;
            m.SetFloat("_MetallicRemapMin", metal); m.SetFloat("_MetallicRemapMax", metal); m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", Mathf.Clamp01(smooth / mean));
            // 가는 모서리 반사가 화소보다 얇아 점선처럼 끊기지 않게(13차 검사)
            m.SetFloat("_EnableGeometricSpecularAA", 1f); m.SetFloat("_SpecularAAScreenSpaceVariance", 0.35f); m.SetFloat("_SpecularAAThreshold", 0.45f);
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }
    }
}

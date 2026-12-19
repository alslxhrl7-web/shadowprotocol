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
            foreach (var n in new[] { "Grip", "Polymer", "Steel" })
            {
                var a = (TextureImporter)AssetImporter.GetAtPath(Dir + $"SP_GuardPistol_{n}_normal.png"); a.textureType = TextureImporterType.NormalMap; a.anisoLevel = 8; a.SaveAndReimport();
                var b = (TextureImporter)AssetImporter.GetAtPath(Dir + $"SP_GuardPistol_{n}_mask.png"); b.sRGBTexture = false; b.alphaSource = TextureImporterAlphaSource.FromInput; b.anisoLevel = 8; b.SaveAndReimport();
            }
            var mats = new Dictionary<string, Material>
            {
                ["SteelSlide"] = Mat("SteelSlide", new Color(0.40f, 0.405f, 0.42f), 1f, 0.56f, "Steel", 1f),
                ["SteelBarrel"] = Mat("SteelBarrel", new Color(0.56f, 0.56f, 0.57f), 1f, 0.6f, "Steel", 1f),
                ["Polymer"] = Mat("Polymer", new Color(0.085f, 0.085f, 0.088f), 0f, 0.36f, "Polymer", 1f),
                ["PolymerGrip"] = Mat("PolymerGrip", new Color(0.08f, 0.08f, 0.083f), 0f, 0.3f, "Grip", 1f),
                ["SightWhite"] = Mat("SightWhite", new Color(0.8f, 0.8f, 0.77f), 0f, 0.4f, null, 0f),
            };
            AssetDatabase.DeleteAsset(Dir + "SP_GuardPistol_SteelEdge.mat"); AssetDatabase.DeleteAsset(Dir + "SP_GuardPistol_Bore.mat"); // 예전 재질
            SavePrefab("SP_GuardPistol.fbx", "SP_GuardPistol", mats);
            SavePrefab("SP_PistolHolster.fbx", "SP_GuardHolster", mats);
            AssetDatabase.SaveAssets();
        }

        /// <summary>FBX에 재질을 잇고 Resources/GuardGear/이름.prefab으로 저장. _LOD0 · _LOD1 메시가 있으면 LODGroup 전환 거리를 정한다</summary>
        static void SavePrefab(string fbx, string name, Dictionary<string, Material> mats)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(Dir + fbx);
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

        static Material Mat(string n, Color c, float metal, float smooth, string tex, float normal)
        {
            string p = Dir + "SP_GuardPistol_" + n + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth); m.enableInstancing = true;
            m.SetTexture("_NormalMap", tex == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + $"SP_GuardPistol_{tex}_normal.png")); m.SetFloat("_NormalScale", normal);
            m.SetTexture("_MaskMap", tex == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + $"SP_GuardPistol_{tex}_mask.png"));
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f); m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            // 가는 모서리 반사가 화소보다 얇아 점선처럼 끊기지 않게(13차 검사)
            m.SetFloat("_EnableGeometricSpecularAA", 1f); m.SetFloat("_SpecularAAScreenSpaceVariance", 0.15f); m.SetFloat("_SpecularAAThreshold", 0.2f);
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }
    }
}

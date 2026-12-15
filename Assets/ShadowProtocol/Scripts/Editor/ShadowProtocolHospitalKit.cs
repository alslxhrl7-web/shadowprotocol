using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 결말 장면 병원 복도 키트(2026-12-15). 기본 상자로 짓던 복도(EndingCinematics.BuildHospital)를 모델 한 벌로 바꾸기 위한 프리팹을 만든다.
    ///   모델: Assets/ShadowProtocol/Art/Ending/Hospital/HospitalKit.fbx (만드는 곳: ArtSource/hospital_20261215/build_hospital.py)
    ///         병실 문 · 중환자실 문짝 · 3인 대기 의자는 생성 모델(ArtSource/hospital_20261215/varco/*.glb)을 치수 · 평면 · 삼각형 수를 다듬어 넣은 것
    ///   텍스처: Art/Ending/Hospital/Textures/Hosp_*_{BaseColor,Normal,Mask}.png (gen_textures.py, 글자 포함 코드 생성)
    ///   결과: Assets/ShadowProtocol/Resources/Ending/HospitalKit.prefab — 결말 코드가 Resources.Load("Ending/HospitalKit")로 불러 복도 뿌리 아래 원점에 놓는다.
    /// - FBX는 복도 로컬 좌표(z 0 = 입구, 24 = 중환자실 문)로 지어져 원점 · 회전 0 · 크기 1이면 제자리다. 축 확인 상자(AxisProbe)가 어긋나면 프리팹을 만들지 않는다.
    /// - 씬은 건드리지 않는다(미리보기 씬에서 조립해 프리팹만 저장). 여러 번 돌려도 같다.
    /// - 코드가 찾는 이름: LampLens_0~4(형광등 관 — 코드가 깜박임용 재질로 바꾼다), IcuGlow_L/R(중환자실 문 창 불빛), Shell(그림자를 드리우는 뼈대).
    /// - 프리팹이 없으면 결말 코드는 예전 도형으로 짓는다.
    /// 메뉴: ShadowProtocol/배경 교체/병원 키트
    /// </summary>
    public static class ShadowProtocolHospitalKit
    {
        const string Dir = "Assets/ShadowProtocol/Art/Ending/Hospital";
        const string FbxPath = Dir + "/HospitalKit.fbx";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string ResDir = "Assets/ShadowProtocol/Resources/Ending";
        public const string PrefabPath = ResDir + "/HospitalKit.prefab";

        static readonly string[] Textured =
        {
            "WallPaint", "Wainscot", "Floor", "FloorBorder", "Ceiling", "DoorHPL", "Steel", "DoorICU", "FramePaint",
            "White", "Red", "Dark", "Rail", "Vinyl", "Signs", "WardDoor", "IcuDoor", "Bench",
        };

        [MenuItem("ShadowProtocol/배경 교체/병원 키트")]
        static void MenuBuild() { Debug.Log("[병원 키트] " + Build()); }

        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 중에는 실행하지 않는다";
            AssetDatabase.Refresh();
            if (AssetImporter.GetAtPath(FbxPath) is ModelImporter mi)
            {
                if (mi.materialName != ModelImporterMaterialName.BasedOnMaterialName || mi.isReadable || mi.importCameras || mi.importLights)
                {
                    mi.materialName = ModelImporterMaterialName.BasedOnMaterialName;
                    mi.isReadable = false; mi.importCameras = false; mi.importLights = false;
                    mi.SaveAndReimport();
                }
                else AssetDatabase.ImportAsset(FbxPath);
            }
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (fbx == null) return FbxPath + " 없음 — 만든 것 없음";
            EnsureFolder(MatDir); EnsureFolder(ResDir);

            // 재질
            var mats = new Dictionary<string, Material>();
            foreach (string n in Textured)
            {
                var m = TexMat("Hosp_" + n);
                if (m != null) mats["Hosp_" + n] = m;
            }
            mats["Hosp_SignsLit"] = LitSign("Hosp_SignsLit", 150f);
            mats["Hosp_GlassDark"] = Flat("Hosp_GlassDark", new Color(0.02f, 0.025f, 0.03f), 0.9f, 0f);
            mats["Hosp_USE_Lamp"] = Emis("Hosp_USE_Lamp", new Color(0.9f, 0.97f, 1f), 900f);
            mats["Hosp_USE_LampDead"] = Emis("Hosp_USE_LampDead", new Color(0.9f, 0.97f, 1f), 12f);
            mats["Hosp_USE_IcuGlow"] = Emis("Hosp_USE_IcuGlow", new Color(0.8f, 1f, 0.9f), 520f);
            mats["Hosp_USE_IcuGlowLow"] = Emis("Hosp_USE_IcuGlowLow", new Color(0.8f, 1f, 0.9f), 140f);
            mats["Hosp_USE_WardGlow"] = Emis("Hosp_USE_WardGlow", new Color(1f, 0.8f, 0.5f), 10f);
            mats["Hosp_USE_RedLamp"] = Emis("Hosp_USE_RedLamp", new Color(1f, 0.08f, 0.05f), 60f);
            AssetDatabase.SaveAssets();

            // 미리보기 씬에서 조립(열린 씬은 건드리지 않는다)
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, scene);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "HospitalKit";
                inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                inst.transform.localScale = Vector3.one;

                // 축 확인: 물체 원점 (1,2,3), 메시 중심 (1.05, 2.1, 3.15)
                var probe = FindDeep(inst.transform, "AxisProbe");
                var pr = probe != null ? probe.GetComponent<Renderer>() : null;
                bool axisOk = pr != null && (probe.position - new Vector3(1f, 2f, 3f)).magnitude < 0.01f
                              && (pr.bounds.center - new Vector3(1.05f, 2.1f, 3.15f)).magnitude < 0.01f;
                if (!axisOk)
                {
                    string got = pr != null ? $"원점 {probe.position:0.000} 중심 {pr.bounds.center:0.000}" : "AxisProbe 없음";
                    return "축이 어긋남(" + got + ") — 프리팹을 만들지 않음";
                }
                Object.DestroyImmediate(probe.gameObject);

                int tris = 0, missing = 0;
                var miss = new HashSet<string>();
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var src = r.sharedMaterials;
                    var dst = new Material[src.Length];
                    for (int i = 0; i < src.Length; i++)
                    {
                        string n = src[i] != null ? src[i].name : "";
                        if (mats.TryGetValue(n, out var m) && m != null) dst[i] = m;
                        else { dst[i] = src[i]; missing++; miss.Add(n); }
                    }
                    r.sharedMaterials = dst;
                    bool shell = r.name == "Shell";
                    r.shadowCastingMode = shell ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                        for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++) tris += (int)(mf.sharedMesh.GetIndexCount(sm) / 3);
                }
                foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (string need in new[] { "Shell", "LampLens_0", "LampLens_4", "IcuGlow_L", "IcuGlow_R" })
                    if (FindDeep(inst.transform, need) == null) return "모델에 " + need + " 가 없다 — 프리팹을 만들지 않음";

                var saved = PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath, out bool ok);
                if (!ok || saved == null) return "프리팹 저장 실패: " + PrefabPath;
                AssetDatabase.SaveAssets();
                string warn = missing > 0 ? $" · 재질 못 찾음 {missing}칸({string.Join(", ", miss)})" : "";
                return $"프리팹 저장 {PrefabPath} · 물체 {inst.transform.childCount}개 · 삼각형 {tris}{warn}";
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var f = FindDeep(t.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>Hosp_이름 → Textures/Hosp_이름_{BaseColor,Normal,Mask}.png 로 HDRP/Lit 재질. 텍스처가 없으면 null</summary>
        static Material TexMat(string name)
        {
            string bc = $"{TexDir}/{name}_BaseColor.png", nm = $"{TexDir}/{name}_Normal.png", mk = $"{TexDir}/{name}_Mask.png";
            var tb = AssetDatabase.LoadAssetAtPath<Texture2D>(bc);
            if (tb == null) return null;
            SetImporter(bc, false, true);
            SetImporter(nm, true, false);
            SetImporter(mk, false, false);
            var m = LoadOrCreate(name);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", tb);
            m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nm));
            m.SetFloat("_NormalScale", 1f);
            m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(mk));
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetImporter(string path, bool normal, bool srgb)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.anisoLevel < 8) { ti.anisoLevel = 8; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        static Material LoadOrCreate(string name)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            return m;
        }

        static Material Flat(string name, Color c, float smooth, float metal)
        {
            var m = LoadOrCreate(name);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>빛나는 면(nits). 결말 코드의 Emis와 같은 밝기 기준</summary>
        static Material Emis(string name, Color c, float nits)
        {
            var m = LoadOrCreate(name);
            m.SetColor("_BaseColor", new Color(c.r * 0.08f, c.g * 0.08f, c.b * 0.08f));
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.6f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, c);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>불 들어오는 글자 표지(「중환자실 ICU」 · 비상구): 같은 그림을 바탕색과 발광 그림으로 쓴다</summary>
        static Material LitSign(string name, float nits)
        {
            string bc = $"{TexDir}/{name}_BaseColor.png";
            var tb = AssetDatabase.LoadAssetAtPath<Texture2D>(bc);
            if (tb == null) return null;
            SetImporter(bc, false, true);
            var m = LoadOrCreate(name);
            m.SetColor("_BaseColor", new Color(0.25f, 0.25f, 0.25f));
            m.SetTexture("_BaseColorMap", tb);
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.5f);
            m.SetTexture("_EmissiveColorMap", tb);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}

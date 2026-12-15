using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 교체 — 결말 구급차(2026-12-15). 「창고 앞 구급차」 장면의 119 구급차 · 이동식 들것 · 시신 가방 모델의 가져오기 설정과 재질을 맞춘다.
    /// 모델: Assets/ShadowProtocol/Resources/Ending/Vehicles/{Ambulance,Stretcher}.fbx (원본: ArtSource/ending_vehicles_20261215/build_vehicles.py)
    /// 텍스처: 같은 폴더 Textures/Amb_*.png, 재질: Materials/Amb_*.mat(HDRP/Lit) — FBX 안의 같은 이름 재질에 연결한다.
    /// 충돌체는 만들지 않는다(결말 카메라 자리 검사가 Physics를 쓴다). 경광등 렌즈(Amb_Lens*)는 런타임이 깜빡이는 재질로 바꿔 끼운다.
    /// 불러오기는 런타임의 EndingCinematics.BuildAmbulance(Resources.Load "Ending/Vehicles/…"). 씬은 건드리지 않는다.
    /// 메뉴: ShadowProtocol/배경 교체/결말 구급차 · 결말 구급차 되돌리기
    /// </summary>
    public static class ShadowProtocolEndingVehicles
    {
        public const string Dir = "Assets/ShadowProtocol/Resources/Ending/Vehicles";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        static readonly string[] Models = { "Ambulance", "Stretcher" };

        enum Kind { Opaque, Decal, Emissive, EmissiveMap }
        struct Spec
        {
            public string name; public Color color; public float smooth, metal; public string tex; public Kind kind; public Color emis; public float nits;
            public Spec(string n, Color c, float s, float m = 0f, string t = null, Kind k = Kind.Opaque, Color e = default(Color), float nt = 0f)
            { name = n; color = c; smooth = s; metal = m; tex = t; kind = k; emis = e; nits = nt; }
        }
        // 색은 sRGB. 무광 위주, 금속성은 차체에만 약하게(Blender 미리보기 값과 같다)
        static readonly Spec[] Specs =
        {
            new Spec("Amb_Body", Color.white, 0.55f, 0.15f, "Amb_Body_BaseColor"),
            new Spec("Amb_BodyPlain", new Color(0.76f, 0.76f, 0.74f), 0.55f, 0.15f),
            new Spec("Amb_Trim", new Color(0.045f, 0.045f, 0.05f), 0.30f),
            new Spec("Amb_Under", new Color(0.02f, 0.02f, 0.022f), 0.20f),
            new Spec("Amb_Rubber", new Color(0.028f, 0.028f, 0.028f), 0.18f),
            new Spec("Amb_Glass", new Color(0.012f, 0.016f, 0.02f), 0.95f),
            new Spec("Amb_GlassFrosted", new Color(0.22f, 0.24f, 0.26f), 0.70f),
            new Spec("Amb_Wheel", new Color(0.52f, 0.53f, 0.54f), 0.50f),
            new Spec("Amb_Steel", new Color(0.50f, 0.51f, 0.53f), 0.55f),
            new Spec("Amb_Checker", Color.white, 0.55f, 0f, "Amb_Checker"),
            new Spec("Amb_Decal", Color.white, 0.45f, 0f, "Amb_Decal", Kind.Decal),
            new Spec("Amb_RedStripe", new Color(0.70f, 0.06f, 0.08f), 0.45f),
            new Spec("Amb_Headlight", new Color(0.72f, 0.74f, 0.76f), 0.92f, 0f, null, Kind.Emissive, new Color(1f, 0.92f, 0.78f), 6f),
            new Spec("Amb_TailLight", new Color(0.40f, 0.03f, 0.03f), 0.88f, 0f, null, Kind.Emissive, new Color(1f, 0.05f, 0.03f), 10f),
            new Spec("Amb_Amber", new Color(0.70f, 0.36f, 0.05f), 0.88f),
            new Spec("Amb_LensRoofRed", new Color(0.45f, 0.05f, 0.05f), 0.90f),
            new Spec("Amb_LensRoofBlue", new Color(0.05f, 0.10f, 0.45f), 0.90f),
            new Spec("Amb_LensRearRed", new Color(0.45f, 0.05f, 0.05f), 0.90f),
            new Spec("Amb_LensRearBlue", new Color(0.05f, 0.10f, 0.45f), 0.90f),
            new Spec("Amb_Interior", new Color(0.70f, 0.71f, 0.70f), 0.40f),
            new Spec("Amb_Floor", new Color(0.20f, 0.23f, 0.25f), 0.35f),
            new Spec("Amb_Cabinet", new Color(0.80f, 0.80f, 0.78f), 0.45f),
            new Spec("Amb_CabinetGlass", new Color(0.30f, 0.33f, 0.36f), 0.85f),
            new Spec("Amb_Seat", new Color(0.07f, 0.11f, 0.20f), 0.50f),
            new Spec("Amb_Orange", new Color(0.80f, 0.30f, 0.06f), 0.35f),
            new Spec("Amb_O2", new Color(0.85f, 0.86f, 0.86f), 0.50f),
            new Spec("Amb_O2Green", new Color(0.10f, 0.40f, 0.18f), 0.50f),
            new Spec("Amb_Screen", new Color(0.02f, 0.02f, 0.02f), 0.90f, 0f, "Amb_Screen", Kind.EmissiveMap, Color.white, 30f),
            new Spec("Amb_LED", new Color(0.90f, 0.90f, 0.86f), 0.70f, 0f, null, Kind.Emissive, new Color(1f, 0.95f, 0.85f), 20f),
            new Spec("Amb_Alu", new Color(0.62f, 0.63f, 0.64f), 0.50f),
            new Spec("Amb_Mattress", new Color(0.06f, 0.08f, 0.13f), 0.45f),
            new Spec("Amb_Strap", new Color(0.72f, 0.26f, 0.06f), 0.25f),
            new Spec("Amb_BodyBag", new Color(0.018f, 0.018f, 0.02f), 0.62f),
            new Spec("Amb_Zipper", new Color(0.10f, 0.10f, 0.11f), 0.50f),
            new Spec("Amb_Webbing", new Color(0.05f, 0.05f, 0.055f), 0.20f),
            new Spec("Amb_Tag", new Color(0.78f, 0.76f, 0.70f), 0.15f),
        };

        [MenuItem("ShadowProtocol/배경 교체/결말 구급차")]
        static void MenuApply() { Debug.Log("[배경 교체·결말 구급차] " + Apply()); }

        [MenuItem("ShadowProtocol/배경 교체/결말 구급차 되돌리기")]
        static void MenuRevert()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.Log("[배경 교체·결말 구급차] 플레이 중에는 하지 않음"); return; }
            // 모델 · 재질만 지운다(텍스처 · 원본 스크립트는 남는다). 모델이 없으면 결말 코드가 옛 상자 구급차로 돌아간다.
            foreach (var m in Models) AssetDatabase.DeleteAsset($"{Dir}/{m}.fbx");
            AssetDatabase.DeleteAsset(MatDir);
            AssetDatabase.Refresh();
            Debug.Log("[배경 교체·결말 구급차] 되돌림: 모델 · 재질을 지웠다(다시 쓰려면 build_vehicles.py를 돌린 뒤 메뉴 「결말 구급차」)");
        }

        /// <summary>텍스처 · 재질 · 가져오기 설정을 맞추고 점검 결과를 글로 돌려준다(여러 번 불러도 같다)</summary>
        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 중에는 하지 않음";
            var log = new StringBuilder();
            if (!AssetDatabase.IsValidFolder(Dir)) return "폴더 없음: " + Dir;
            AssetDatabase.Refresh();
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return "HDRP/Lit 셰이더를 찾지 못함";

            var mats = new System.Collections.Generic.Dictionary<string, Material>();
            foreach (var sp in Specs) mats[sp.name] = BuildMaterial(sp, sh, log);

            int ok = 0;
            foreach (var model in Models)
            {
                string fbx = $"{Dir}/{model}.fbx";
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (imp == null) { log.AppendLine($"  {model}: FBX 없음({fbx})"); continue; }
                imp.globalScale = 1f; imp.useFileScale = true;
                imp.importCameras = false; imp.importLights = false; imp.importVisibility = false;
                imp.importBlendShapes = false; imp.importAnimation = false;
                imp.animationType = ModelImporterAnimationType.None; // 뼈대 없는 일반 메시
                imp.addCollider = false;                               // 카메라 자리 검사(Physics)에 걸리지 않게
                imp.isReadable = false;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                foreach (var kv in mats)
                    if (kv.Value != null) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                imp.SaveAndReimport();
                if (Check(model, fbx, log)) ok++;
            }
            AssetDatabase.SaveAssets();
            return $"모델 {ok}/{Models.Length}개 정상\n{log}";
        }

        static bool Check(string model, string fbx, StringBuilder log)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (go == null) { log.AppendLine($"  {model}: 불러오기 실패"); return false; }
            long tris = 0; int unmapped = 0; var names = new StringBuilder();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                for (int k = 0; k < mf.sharedMesh.subMeshCount; k++) tris += mf.sharedMesh.GetIndexCount(k) / 3;
                names.Append(mf.name).Append(' ');
                var r = mf.GetComponent<Renderer>();
                if (r != null) foreach (var m in r.sharedMaterials)
                        if (m == null || AssetDatabase.GetAssetPath(m) == fbx) unmapped++;
            }
            int cols = go.GetComponentsInChildren<Collider>(true).Length;
            var b = new Bounds(); bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            bool good = unmapped == 0 && cols == 0;
            log.AppendLine($"  {model}: 삼각형 {tris} · 물체 {names}· 크기 {b.size.x:F2}×{b.size.y:F2}×{b.size.z:F2} m(z {b.min.z:F2}~{b.max.z:F2}) · 연결 안 된 재질 {unmapped} · 충돌체 {cols}" + (good ? "" : "  ← 확인 필요"));
            return good;
        }

        static Material BuildMaterial(Spec sp, Shader sh, StringBuilder log)
        {
            Texture2D tex = null;
            if (sp.tex != null)
            {
                string tp = $"{TexDir}/{sp.tex}.png";
                SetImporter(tp, sp.kind == Kind.Decal, sp.name == "Amb_Checker");
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                if (tex == null) log.AppendLine($"  {sp.name}: 텍스처 없음({tp})");
            }
            string path = $"{MatDir}/{sp.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", sp.color);
            m.SetTexture("_BaseColorMap", sp.kind == Kind.EmissiveMap ? null : tex);
            m.SetTexture("_NormalMap", null);
            m.SetTexture("_MaskMap", null);
            m.SetFloat("_Metallic", sp.metal);
            m.SetFloat("_Smoothness", sp.smooth);
            bool clip = sp.kind == Kind.Decal;
            m.SetFloat("_SurfaceType", 0f);
            m.SetFloat("_AlphaCutoffEnable", clip ? 1f : 0f);
            m.SetFloat("_AlphaCutoff", 0.5f);
            m.SetFloat("_AlphaCutoffShadow", 0.5f);
            m.SetFloat("_DoubleSidedEnable", 0f);
            if (sp.kind == Kind.Emissive || sp.kind == Kind.EmissiveMap)
            {
                m.SetFloat("_UseEmissiveIntensity", 0f);
                m.SetColor("_EmissiveColor", sp.emis.linear * sp.nits);
                m.SetTexture("_EmissiveColorMap", sp.kind == Kind.EmissiveMap ? tex : null);
                m.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            else
            {
                m.SetColor("_EmissiveColor", Color.black);
                m.SetTexture("_EmissiveColorMap", null);
            }
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetImporter(string path, bool alpha, bool repeat)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool changed = false;
            if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; changed = true; }
            if (!ti.sRGBTexture) { ti.sRGBTexture = true; changed = true; }
            if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; changed = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
            if (ti.mipMapsPreserveCoverage != alpha) { ti.mipMapsPreserveCoverage = alpha; changed = true; }
            if (alpha && Mathf.Abs(ti.alphaTestReferenceValue - 0.5f) > 1e-4f) { ti.alphaTestReferenceValue = 0.5f; changed = true; }
            if (ti.alphaIsTransparency != alpha) { ti.alphaIsTransparency = alpha; changed = true; }
            var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (ti.wrapMode != wrap) { ti.wrapMode = wrap; changed = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
    }
}

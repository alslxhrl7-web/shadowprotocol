using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 교체 — 부두 구역(2026-12-15). 아직 Unity 기본 도형이던 안벽·갓돌·계류주·방현재·건너편 안벽·보안등·물길 벽·바깥 땅을
    /// 형태가 있는 모델(Assets/ShadowProtocol/Art/Buildings/Pier/PierBg.fbx, 작업 파일 ArtSource/buildings_20261215/pier)로 바꾼다.
    /// - 옛 도형은 지우지 않고 끈다(충돌체가 달린 것은 렌더러만 끈다). 대상 도형에는 충돌체가 없어 걷기·엄폐·내비가 그대로다.
    /// - 새 모델은 최상위 "BgPier" 아래에 세계 좌표 그대로 놓는다(모델 좌표 = 장면 코드 좌표). 충돌체 없음, 내비 굽기에서 제외.
    /// - 화물선·크레인·철문·오토바이·사다리(어제 모델)와 울타리 모듈(이미 철망 모델)은 건드리지 않는다.
    /// 여러 번 돌려도 같다. ScenePolish 를 다시 지어 도형이 되살아나면 이 메뉴를 다시 돌린다.
    /// </summary>
    public static class ShadowProtocolBgPier
    {
        const string Dir = "Assets/ShadowProtocol/Art/Buildings/Pier";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string Fbx = Dir + "/PierBg.fbx";
        const string RootName = "BgPier";

        // 그룹(자식 이름으로 찾는다) → 끌 도형 이름
        static readonly string[] FloorOld = { "QuayWall", "QuayCoping", "Bollard", "Fender", "FenderChain" };
        static readonly string[] WaterOld = { "FarBankWall", "FarBankGround", "BankPole", "BankLamp" };
        static readonly string[] HarborOld = { "HarborGround", "BasinEnd", "ChannelWallE" };

        [MenuItem("ShadowProtocol/배경 교체/부두")]
        public static void ApplyMenu() => Debug.Log("[ShadowProtocol] " + Apply(true));

        [MenuItem("ShadowProtocol/배경 교체/부두 되돌리기")]
        public static void RevertMenu() => Debug.Log("[ShadowProtocol] " + Revert(true));

        public static string Apply(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "부두 배경 교체: 플레이 중에는 하지 않음";
            AssetDatabase.Refresh();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            if (prefab == null) return "부두 배경 교체: " + Fbx + " 없음(가져오기 전이면 편집기 창을 한 번 눌러 새로 고친 뒤 다시)";

            Transform floor = FindGroup("Floor", "QuayWall"), water = FindGroup("Water", "FarBankWall"), harbor = FindGroup("Harbor", "HarborGround");
            var log = new List<string>();
            if (floor == null) log.Add("Pier/Floor 없음"); if (water == null) log.Add("Pier/Water 없음"); if (harbor == null) log.Add("Harbor 없음");
            // 옛 자리 검사: 모델은 장면 코드 좌표로 만들었다. 누가 옮겼으면 알린다
            Check(floor, "QuayWall", new Vector3(-60.35f, -1.8f, 2f), log);
            Check(water, "FarBankWall", new Vector3(-101.2f, -0.7f, 2f), log);

            // ---------- 새 모델 ----------
            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(RootName);
            var mod = root.AddComponent<NavMeshModifier>();
            mod.ignoreFromBuild = true; // 렌더 메시로 굽는 설정이어도 길찾기에 들어가지 않게
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Model";
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            Material wall = TexMat("PierBg_QuayWall", "Pier_QuayWall", Color.white);
            Material wallFar = TexMat("PierBg_QuayWallFar", "Pier_QuayWall", new Color(0.62f, 0.62f, 0.64f)); // 건너편은 어둡게(옛 색이 거의 검정)
            Material trim = TexMat("PierBg_Trim", "Pier_Trim", Color.white);
            Material ground = TexMat("PierBg_Ground", "Pier_Ground", Color.white);
            Material groundFar = TexMat("PierBg_GroundFar", "Pier_Ground", new Color(0.5f, 0.5f, 0.52f));
            Material lens = OldMat(water, "BankLamp") ?? Emis("PierBg_BankLamp", new Color(1f, 0.72f, 0.42f), 900f);

            int tris = 0; var unk = new List<string>();
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool far = r.name.StartsWith("FarBank");
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string nm = mats[i] != null ? mats[i].name : "";
                    if (nm == "Pier_QuayWall") mats[i] = far ? wallFar : wall;
                    else if (nm == "Pier_Trim") mats[i] = trim;
                    else if (nm == "Pier_Ground") mats[i] = far ? groundFar : ground;
                    else if (nm == "Pier_BankLampEmis") mats[i] = lens;
                    else if (!unk.Contains(nm)) unk.Add(nm);
                }
                r.sharedMaterials = mats;
                // 옛 도형은 모두 그림자를 드리우지 않았다. 발 닿는 곳의 계류주·갓돌만 그림자를 켠다(바닥에 붙어 보이게)
                r.shadowCastingMode = r.name == "Quay_Bollards" || r.name == "Quay_Coping" ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)mf.sharedMesh.GetIndexCount(s) / 3;
            }
            log.Add($"모델 {go.GetComponentsInChildren<MeshRenderer>(true).Length}개(삼각형 {tris})" + (unk.Count > 0 ? ", 모르는 재질 " + string.Join("/", unk) : ""));

            // ---------- 옛 도형 끄기 ----------
            log.Add("옛 도형 끔: 안벽·갓돌·계류주·방현재 " + Hide(floor, FloorOld) + ", 건너편 " + Hide(water, WaterOld) + ", 항구 땅·벽 " + Hide(harbor, HarborOld));

            if (save) Save();
            return "부두 배경 교체: " + string.Join(", ", log) + (save ? ", 씬 저장" : "");
        }

        public static string Revert(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "부두 배경 되돌리기: 플레이 중에는 하지 않음";
            var root = GameObject.Find(RootName);
            if (root != null) Object.DestroyImmediate(root);
            int n = Show(FindGroup("Floor", "QuayWall"), FloorOld) + Show(FindGroup("Water", "FarBankWall"), WaterOld) + Show(FindGroup("Harbor", "HarborGround"), HarborOld);
            if (save) Save();
            return $"부두 배경 되돌리기: 새 모델 {(root != null ? "지움" : "없었음")}, 옛 도형 {n}개 다시 켬" + (save ? ", 씬 저장" : "");
        }

        static void Save()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>이름이 name 이고 바로 아래에 child 가 있는 그룹(꺼진 것 포함)</summary>
        static Transform FindGroup(string name, string child)
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t.name != name) continue;
                foreach (Transform c in t) if (c.name == child) return t;
            }
            return null;
        }

        static void Check(Transform group, string child, Vector3 expect, List<string> log)
        {
            if (group == null) return;
            foreach (Transform c in group)
                if (c.name == child)
                {
                    if ((c.position - expect).magnitude > 0.05f) log.Add($"주의: {child} 자리가 {c.position:0.00} (모델은 {expect:0.00} 기준)");
                    return;
                }
        }

        static bool IsOld(Transform c, string[] names)
        {
            foreach (var n in names) if (c.name == n) return true;
            return false;
        }

        /// <summary>바로 아래 자식 중 이름이 맞는 도형을 끈다. 충돌체가 있으면 물체는 두고 렌더러만 끈다</summary>
        static int Hide(Transform group, string[] names)
        {
            if (group == null) return 0;
            int n = 0;
            foreach (Transform c in group)
            {
                if (!IsOld(c, names)) continue;
                if (c.GetComponentInChildren<Collider>(true) != null)
                {
                    foreach (var r in c.GetComponentsInChildren<Renderer>(true)) if (r.enabled) { r.enabled = false; n++; }
                }
                else if (c.gameObject.activeSelf) { c.gameObject.SetActive(false); n++; }
            }
            return n;
        }

        static int Show(Transform group, string[] names)
        {
            if (group == null) return 0;
            int n = 0;
            foreach (Transform c in group)
            {
                if (!IsOld(c, names)) continue;
                bool ch = false;
                if (!c.gameObject.activeSelf) { c.gameObject.SetActive(true); ch = true; }
                foreach (var r in c.GetComponentsInChildren<Renderer>(true)) if (!r.enabled) { r.enabled = true; ch = true; }
                if (ch) n++;
            }
            return n;
        }

        static Material OldMat(Transform group, string child)
        {
            if (group == null) return null;
            foreach (Transform c in group)
                if (c.name == child) { var r = c.GetComponent<Renderer>(); if (r != null && r.sharedMaterial != null) return r.sharedMaterial; }
            return null;
        }

        static void EnsureMatDir()
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
        }

        /// <summary>Textures/&lt;tex&gt;_{BaseColor,Normal,Mask}.png → HDRP/Lit 재질(마스크: R 금속성, G AO, A 매끈함)</summary>
        static Material TexMat(string name, string tex, Color tint)
        {
            EnsureMatDir();
            string bc = $"{TexDir}/{tex}_BaseColor.png", nm = $"{TexDir}/{tex}_Normal.png", mk = $"{TexDir}/{tex}_Mask.png";
            SetImporter(bc, false, true);
            SetImporter(nm, true, false);
            SetImporter(mk, false, false);
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(bc));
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

        static Material Emis(string name, Color c, float nits)
        {
            EnsureMatDir();
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", c * 0.6f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, c);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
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
            if (ti.anisoLevel < 8) { ti.anisoLevel = 8; dirty = true; } // 땅·안벽은 비스듬히 본다
            if (dirty) ti.SaveAndReimport();
        }
    }
}

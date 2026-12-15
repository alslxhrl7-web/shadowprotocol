using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 교체 — 실내 구역(2026-12-15). Unity 기본 도형으로 세웠던 실내 구조물을 Blender 모델 한 벌로 바꾼다.
    ///   모델: Assets/ShadowProtocol/Art/Buildings/Interior/BgInterior.fbx (만드는 곳: ArtSource/buildings_20261215/interior/build_interior.py)
    ///   텍스처: Art/Buildings/Interior/Textures/BgInt_*_{BaseColor,Normal,Mask}.png (gen_textures.py, 코드 생성)
    /// - FBX는 씬 월드 좌표로 지어져 원점·회전 0·크기 1로 놓으면 제자리에 온다. 축 확인 상자(AxisProbe)가 어긋나면 아무것도 바꾸지 않고 그만둔다.
    /// - 옛 도형은 지우지 않는다. 충돌체·스크립트가 없는 것은 SetActive(false), 충돌체가 있는 것(경사로·발판·문짝)은 렌더러만 끈다.
    ///   새 모델에는 충돌체가 없다 → 걷는 바닥·벽·엄폐·NavMesh·카메라 충돌은 그대로.
    /// - 보안문: 문짝 모델은 옛 Panel의 자식(Panel이 움직이면 같이 움직임), 경고등 렌즈는 SecurityDoor.lamp로 다시 연결(재질은 옛 DoorLamp 그대로).
    /// - 여러 번 돌려도 같다(먼저 옛 모델을 지우고 다시 놓는다). 되돌리기 메뉴가 모델을 지우고 옛 도형을 다시 켠다.
    /// 메뉴: ShadowProtocol/배경 교체/실내 , ShadowProtocol/배경 교체/실내 되돌리기
    /// </summary>
    public static class ShadowProtocolBgInterior
    {
        const string Dir = "Assets/ShadowProtocol/Art/Buildings/Interior";
        const string FbxPath = Dir + "/BgInterior.fbx";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string RootName = "BgInterior";
        const string LeafName = "BgLeafModel";
        const string LensName = "BgLampLens";
        const string CaseGlassName = "BgInt_CaseGlass";

        static readonly string[] Doors = { "Front", "Side" };

        [MenuItem("ShadowProtocol/배경 교체/실내")]
        static void MenuApply() { Debug.Log("[배경 교체·실내] " + Apply(true)); }

        [MenuItem("ShadowProtocol/배경 교체/실내 되돌리기")]
        static void MenuRevert() { Debug.Log("[배경 교체·실내] " + Revert(true)); }

        // ------------------------------------------------------------------ 적용
        public static string Apply(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 중에는 실행하지 않는다";
            var log = new List<string>();
            AssetDatabase.Refresh();
            // 재질 이름은 FBX의 재질 이름 그대로(기본값은 텍스처 이름을 따라가 BgInt_*_BaseColor가 된다)
            if (AssetImporter.GetAtPath(FbxPath) is ModelImporter mi)
            {
                if (mi.materialName != ModelImporterMaterialName.BasedOnMaterialName || mi.isReadable)
                {
                    mi.materialName = ModelImporterMaterialName.BasedOnMaterialName;
                    mi.isReadable = false;
                    mi.SaveAndReimport();
                }
                else AssetDatabase.ImportAsset(FbxPath);
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (prefab == null) return FbxPath + " 없음 — 바꾼 것 없음";
            if (FindPath("Level/Walls") == null || FindPath("ScenePolish") == null) return "씬에 Level/Walls · ScenePolish가 없다(데모 씬이 아님) — 바꾼 것 없음";

            int removed = RemoveModels();
            if (removed > 0) log.Add($"옛 모델 {removed}개 지우고 다시 놓음");

            var root = new GameObject(RootName).transform;
            root.SetParent(FindPath("ScenePolish"), false);
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            inst.transform.localScale = Vector3.one;

            // 축 확인: 물체 원점 (1,2,3), 메시 중심 (1.05, 2.1, 3.15)
            var probe = FindDeep(inst.transform, "AxisProbe");
            var pr = probe != null ? probe.GetComponent<Renderer>() : null;
            bool axisOk = pr != null && (probe.position - new Vector3(1f, 2f, 3f)).magnitude < 0.01f
                          && (pr.bounds.center - new Vector3(1.05f, 2.1f, 3.15f)).magnitude < 0.01f
                          && (root.lossyScale - Vector3.one).magnitude < 0.001f;
            if (!axisOk)
            {
                string got = pr != null ? $"원점 {probe.position:0.000} 중심 {pr.bounds.center:0.000}" : "AxisProbe 없음";
                Object.DestroyImmediate(root.gameObject);
                return "FBX 축·크기가 씬과 맞지 않는다(" + got + ", 기대: 원점 (1,2,3) 중심 (1.05,2.10,3.15)) — 바꾼 것 없음";
            }
            Object.DestroyImmediate(probe.gameObject);
            foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            // FBX 뿌리(빈 물체)를 없애고 부품을 BgInterior 바로 아래로
            var parts = new List<Transform>();
            foreach (Transform c in inst.transform) parts.Add(c);
            foreach (var c in parts) c.SetParent(root, true);
            if (inst.transform.childCount == 0 && inst.GetComponent<Renderer>() == null) Object.DestroyImmediate(inst);

            // ---------- 재질
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
            var panelMat = OldMat("ScenePolish/AnnexCeiling", "LightPanel");
            var workMat = OldMat("Environment/AnnexLights", "WallLamp");
            var doorLampMat = OldMat("Puzzles/SecurityDoor_Front", "Lamp");
            var cache = new Dictionary<string, Material>();
            var unknown = new List<string>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string nm = mats[i] != null ? mats[i].name : "";
                    if (nm.EndsWith("_BaseColor")) nm = nm.Substring(0, nm.Length - "_BaseColor".Length);
                    if (!cache.TryGetValue(nm, out var m))
                    {
                        if (nm == "BgInt_USE_AnnexLightPanel") m = panelMat != null ? panelMat : Emis("BgInt_LightPanel", new Color(0.92f, 0.96f, 1f), 650f);
                        else if (nm == "BgInt_USE_WorkLight") m = workMat != null ? workMat : Emis("BgInt_WorkLight", new Color(1f, 0.86f, 0.62f), 900f);
                        else if (nm == "BgInt_USE_DoorLamp") m = doorLampMat != null ? doorLampMat : Emis("BgInt_DoorLamp", new Color(1f, 0.2f, 0.15f), 400f);
                        else if (nm == "BgInt_Glass") m = SkylightGlass();
                        else if (nm.StartsWith("BgInt_")) m = TexMat(nm);
                        if (m == null) { if (!unknown.Contains(nm)) unknown.Add(nm); m = mats[i]; }
                        cache[nm] = m;
                    }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
            if (unknown.Count > 0) log.Add("모르는 재질 " + string.Join("/", unknown));

            // ---------- 부품별 설정(그림자·정적)
            int tris = 0;
            foreach (Transform p in root)
            {
                var r = p.GetComponent<MeshRenderer>();
                var mf = p.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                    for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++) tris += (int)mf.sharedMesh.GetIndexCount(sm) / 3;
                if (r == null) continue;
                bool emissive = p.name.Contains("Lens") || p.name.Contains("Diffuser");
                bool noShadow = emissive || p.name == "HallSkylightGlass" || p.name == "ServerRoomWalls" || p.name == "AnnexFixtures";
                r.shadowCastingMode = noShadow ? ShadowCastingMode.Off : ShadowCastingMode.On;
                bool moving = p.name.StartsWith("SecDoorLeaf") || p.name.StartsWith("SecDoorLampLens");
                GameObjectUtility.SetStaticEditorFlags(p.gameObject, moving || emissive ? 0 : StaticEditorFlags.BatchingStatic);
            }
            log.Add($"모델 부품 {root.childCount}개, 삼각형 {tris}");

            // ---------- 보안문: 문짝은 옛 Panel 자식으로, 경고등 렌즈는 SecurityDoor.lamp로
            foreach (var d in Doors)
            {
                var door = FindPath("Puzzles/SecurityDoor_" + d);
                var leaf = root.Find("SecDoorLeaf_" + d);
                var lens = root.Find("SecDoorLampLens_" + d);
                var sd = door != null ? door.GetComponent<SecurityDoor>() : null;
                var panel = sd != null && sd.panel != null ? sd.panel : (door != null ? door.Find("Panel") : null);
                if (door == null || panel == null || leaf == null)
                {
                    log.Add($"보안문 {d}: 문 또는 모델 없음 — 건너뜀");
                    if (leaf != null) Object.DestroyImmediate(leaf.gameObject);
                    if (lens != null) Object.DestroyImmediate(lens.gameObject);
                    continue;
                }
                float off = (leaf.position - panel.position).magnitude;
                // Panel은 크기가 (너비, 높이, 두께)인 상자다. 월드 크기·회전을 지킨 채 자식으로 넣으면 로컬 크기가 그 역수가 된다(Panel은 회전이 없어 찌그러지지 않는다)
                leaf.SetParent(panel, true);
                leaf.position = panel.position;
                leaf.name = LeafName;
                var prend = panel.GetComponent<MeshRenderer>();
                if (prend != null) prend.enabled = false;
                var oldLamp = door.Find("Lamp");
                var oldLampR = oldLamp != null ? oldLamp.GetComponent<Renderer>() : null;
                if (lens != null)
                {
                    lens.SetParent(door, true);
                    lens.name = LensName;
                    var lr = lens.GetComponent<Renderer>();
                    if (sd != null && lr != null)
                    {
                        if (oldLampR != null) { lr.sharedMaterial = oldLampR.sharedMaterial; oldLampR.enabled = false; }
                        sd.lamp = lr;
                        EditorUtility.SetDirty(sd);
                    }
                }
                // 옆문은 -z로 열리면 문짝이 홀 북쪽 벽(z 11~12)을 지나 홀 안으로 0.75 m 튀어나온다 → +z(서버실 서쪽 벽 속)로 연다. 문틀 모델도 그쪽에 틈이 있다
                if (d == "Side" && sd != null && sd.openOffset.z < 0f && Mathf.Abs(sd.openOffset.x) < 0.01f)
                {
                    sd.openOffset = new Vector3(0f, sd.openOffset.y, -sd.openOffset.z);
                    EditorUtility.SetDirty(sd);
                    log.Add("옆문 여는 방향 -z → +z(홀 쪽으로 튀어나오던 것)");
                }
                log.Add($"보안문 {d}(문짝 자리 차 {off:0.000}m)");
            }

            // ---------- 옛 도형 끄기
            int offGo = 0, offR = 0;
            offGo += SetChildren("ScenePolish/HallCeiling", false, "Purlin", "SkylightRail", "SkylightMullion");
            offGo += SetChildren("ScenePolish/AnnexCeiling", false, "LightPanel");
            offGo += SetChildren("Environment/AnnexLights", false, "WallLamp");
            offGo += SetChildren("ScenePolish/Interior/Hall2", false, "Pipe", "PipeBracket");
            foreach (var z in new[] { "A", "B", "C" }) offGo += SetChildren("ScenePolish/Interior/Hall2/ZoneSign_" + z, false, "Frame", "Chain");
            offGo += SetChildren("Level/Catwalk", false, "Support");
            offGo += SetChildren("ScenePolish/Ramps", false, "Ramp_W_Stringer", "Ramp_W_Cleat", "Ramp_E_Stringer", "Ramp_E_Cleat");
            offR += SetRenderers("Level/Catwalk", false, "Deck_W", "Deck_E", "Ramp_W", "Ramp_E");
            log.Add($"옛 도형 {offGo}개 끔 + 렌더러만 {offR + Doors.Length * 2}개 끔(충돌체 유지)");

            // ---------- 진열장 유리: 조명·레이저가 유리에 날카로운 흰 줄로 맺히던 것 → 반사를 약하게 한 사본 재질
            var glassR = CaseGlassRenderer();
            if (glassR != null && glassR.sharedMaterial != null && glassR.sharedMaterial.name != CaseGlassName)
            {
                glassR.sharedMaterial = CaseGlass(glassR.sharedMaterial);
                log.Add("진열장 유리 반사 약하게(사본 재질)");
            }
            // 옛 이야기 소품(양철통·고추)이 다시 켜져 있으면 끈다(지금 보이는 것은 12-14의 기록 보관물 RecipeModel)
            var recipe = FindPath("Goal_DataCore/Recipe_Mother");
            if (recipe != null && recipe.Find("RecipeModel") != null)
            {
                int n = 0;
                foreach (var r in recipe.GetComponentsInChildren<Renderer>(true))
                    if (!r.transform.IsChildOf(recipe.Find("RecipeModel")) && r.enabled) { r.enabled = false; n++; }
                if (n > 0) log.Add($"옛 레시피 소품 렌더러 {n}개 끔");
            }

            AssetDatabase.SaveAssets();
            if (save) SaveScene();
            return "실내 교체: " + string.Join(", ", log) + (save ? ", 씬 저장" : "");
        }

        // ------------------------------------------------------------------ 되돌리기
        public static string Revert(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 중에는 실행하지 않는다";
            int removed = RemoveModels();
            int on = 0;
            on += SetChildren("ScenePolish/HallCeiling", true, "Purlin", "SkylightRail", "SkylightMullion");
            on += SetChildren("ScenePolish/AnnexCeiling", true, "LightPanel");
            on += SetChildren("Environment/AnnexLights", true, "WallLamp");
            on += SetChildren("ScenePolish/Interior/Hall2", true, "Pipe", "PipeBracket");
            foreach (var z in new[] { "A", "B", "C" }) on += SetChildren("ScenePolish/Interior/Hall2/ZoneSign_" + z, true, "Frame", "Chain");
            on += SetChildren("Level/Catwalk", true, "Support");
            on += SetChildren("ScenePolish/Ramps", true, "Ramp_W_Stringer", "Ramp_W_Cleat", "Ramp_E_Stringer", "Ramp_E_Cleat");
            on += SetRenderers("Level/Catwalk", true, "Deck_W", "Deck_E", "Ramp_W", "Ramp_E");
            foreach (var d in Doors)
            {
                var door = FindPath("Puzzles/SecurityDoor_" + d);
                if (door == null) continue;
                var sd = door.GetComponent<SecurityDoor>();
                var panel = sd != null && sd.panel != null ? sd.panel : door.Find("Panel");
                var pr = panel != null ? panel.GetComponent<MeshRenderer>() : null;
                if (pr != null && !pr.enabled) { pr.enabled = true; on++; }
                if (d == "Side" && sd != null && sd.openOffset.z > 0f && Mathf.Abs(sd.openOffset.x) < 0.01f)
                {
                    sd.openOffset = new Vector3(0f, sd.openOffset.y, -sd.openOffset.z);
                    EditorUtility.SetDirty(sd);
                }
                var oldLamp = door.Find("Lamp");
                var lr = oldLamp != null ? oldLamp.GetComponent<Renderer>() : null;
                if (lr != null)
                {
                    if (!lr.enabled) { lr.enabled = true; on++; }
                    if (sd != null && sd.lamp != lr) { sd.lamp = lr; EditorUtility.SetDirty(sd); }
                }
            }
            var glassR = CaseGlassRenderer();
            if (glassR != null && glassR.sharedMaterial != null && glassR.sharedMaterial.name == CaseGlassName)
            {
                var orig = AssetDatabase.LoadAssetAtPath<Material>("Assets/ShadowProtocol/Materials/Polish/CaseGlass.mat");
                if (orig == null)
                    foreach (var g in AssetDatabase.FindAssets("CaseGlass t:Material"))
                    {
                        var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                        if (m != null && m.name == "CaseGlass") { orig = m; break; }
                    }
                if (orig != null) glassR.sharedMaterial = orig;
            }
            if (save) SaveScene();
            return $"실내 되돌리기: 모델 {removed}개 지움, 옛 도형 {on}개 다시 켬" + (save ? ", 씬 저장" : "");
        }

        /// <summary>새 모델(뿌리·문짝·렌즈)을 지운다. 경고등 연결은 옛 Lamp로 돌린다</summary>
        static int RemoveModels()
        {
            int n = 0;
            foreach (var d in Doors)
            {
                var door = FindPath("Puzzles/SecurityDoor_" + d);
                if (door == null) continue;
                var sd = door.GetComponent<SecurityDoor>();
                var oldLamp = door.Find("Lamp");
                var oldLampR = oldLamp != null ? oldLamp.GetComponent<Renderer>() : null;
                var kill = new List<GameObject>();
                foreach (var t in door.GetComponentsInChildren<Transform>(true))
                    if (t.name == LeafName || t.name == LensName) kill.Add(t.gameObject);
                foreach (var g in kill)
                {
                    if (g == null) continue;
                    var r = g.GetComponent<Renderer>();
                    if (sd != null && r != null && sd.lamp == r) { sd.lamp = oldLampR; EditorUtility.SetDirty(sd); }
                    Object.DestroyImmediate(g); n++;
                }
            }
            var roots = new List<GameObject>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name == RootName && t.parent != null && t.parent.name == "ScenePolish") roots.Add(t.gameObject);
            foreach (var g in roots) { Object.DestroyImmediate(g); n++; }
            return n;
        }

        // ------------------------------------------------------------------ 도우미
        static void SaveScene()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>뿌리부터의 경로로 찾는다(꺼진 물체 포함)</summary>
        static Transform FindPath(string path)
        {
            int k = path.IndexOf('/');
            string head = k < 0 ? path : path.Substring(0, k);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            foreach (var g in scene.GetRootGameObjects())
            {
                if (g.name != head) continue;
                if (k < 0) return g.transform;
                var t = g.transform.Find(path.Substring(k + 1));
                if (t != null) return t;
            }
            return null;
        }

        static Transform FindDeep(Transform t, string name)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
            return null;
        }

        /// <summary>parent의 바로 아래 자식 가운데 이름이 names인 것을 켜거나 끈다. 바뀐 수</summary>
        static int SetChildren(string parentPath, bool on, params string[] names)
        {
            var p = FindPath(parentPath);
            if (p == null) return 0;
            int n = 0;
            foreach (Transform c in p)
            {
                if (System.Array.IndexOf(names, c.name) < 0) continue;
                if (c.gameObject.activeSelf != on) { c.gameObject.SetActive(on); n++; }
            }
            return n;
        }

        /// <summary>충돌체가 있는 옛 도형: 물체는 두고 MeshRenderer만 켜거나 끈다</summary>
        static int SetRenderers(string parentPath, bool on, params string[] names)
        {
            var p = FindPath(parentPath);
            if (p == null) return 0;
            int n = 0;
            foreach (Transform c in p)
            {
                if (System.Array.IndexOf(names, c.name) < 0) continue;
                var r = c.GetComponent<MeshRenderer>();
                if (r != null && r.enabled != on) { r.enabled = on; n++; }
            }
            return n;
        }

        static Material OldMat(string parentPath, string child)
        {
            var p = FindPath(parentPath);
            if (p == null) return null;
            foreach (Transform c in p)
            {
                if (c.name != child) continue;
                var r = c.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null) return r.sharedMaterial;
            }
            return null;
        }

        static Renderer CaseGlassRenderer()
        {
            var t = FindPath("Goal_DataCore/VaultCase/Model/Glass");
            return t != null ? t.GetComponent<Renderer>() : null;
        }

        /// <summary>BgInt_이름 → Textures/BgInt_이름_{BaseColor,Normal,Mask}.png 로 HDRP/Lit 재질. 텍스처가 없으면 null</summary>
        static Material TexMat(string name)
        {
            string bc = $"{TexDir}/{name}_BaseColor.png", nm = $"{TexDir}/{name}_Normal.png", mk = $"{TexDir}/{name}_Mask.png";
            var tb = AssetDatabase.LoadAssetAtPath<Texture2D>(bc);
            if (tb == null) return null;
            SetImporter(bc, false, true);
            SetImporter(nm, true, false);
            SetImporter(mk, false, false);
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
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
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        static Material Emis(string name, Color c, float nits)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", c * 0.6f);
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.6f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, c);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>천창 유리: 옅은 푸른 투명판(먼지 낀 유리). 화면 공간 반사 끔, 안개 받음</summary>
        static Material SkylightGlass()
        {
            string path = $"{MatDir}/BgInt_Glass.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", new Color(0.55f, 0.68f, 0.78f, 0.10f));
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.8f);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_ReceivesSSRTransparent", 0f);
            m.SetFloat("_EnableFogOnTransparent", 1f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>진열장 유리 사본: 반사색 재질 유형으로 바꿔 반사를 2% 아래로(조명이 흰 줄로 맺히지 않게), 매끈함도 조금 낮춘다</summary>
        static Material CaseGlass(Material src)
        {
            string path = $"{MatDir}/{CaseGlassName}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            else m.CopyPropertiesFromMaterial(src);
            m.name = CaseGlassName;
            m.SetFloat("_MaterialID", 4f);                                   // 4 = Specular Color
            m.SetColor("_SpecularColor", new Color(0.012f, 0.013f, 0.015f, 1f));
            m.SetFloat("_EnergyConservingSpecularColor", 1f);
            m.SetFloat("_Smoothness", 0.7f);
            m.SetFloat("_ReceivesSSRTransparent", 0f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 교체 — 문(2026-12-15). 게임 안 문을 Blender 모델 한 벌로 바꾼다.
    ///   모델: Assets/ShadowProtocol/Art/Buildings/Doors/BgDoors.fbx (만드는 곳: ArtSource/doors_20261215/build_doors.py)
    ///   텍스처: Art/Buildings/Doors/Textures/BgDoor_*_{BaseColor,Normal,Mask}.png (gen_door_textures.py, 코드 생성)
    /// 부품
    ///   Door_Guard · Door_Office · Door_Storage : 홀 칸막이(z 14.25) 양문 3쌍 — 문틀 + 방 쪽 벽에 활짝 열어 붙인 문짝 2장 + 복도 쪽 방 이름판
    ///   Door_HallCorridor : 홀 → 사무동 복도 방화문(Lintel_OfficeDoor 자리) — 문틀 + 홀 쪽 벽에 붙인 문짝 2장
    ///   Door_AnnexWest    : 사무동 서문(Lintel_OfficeWestDoor 자리) — 문틀 + 바깥벽에 붙인 문짝 2장(큰 것 + 작은 것)
    ///   SecLeafAddon_Front/_Side : 보안문 문짝에 붙는 것(표지·손잡이 둘레판·매달림 쇠) → SecurityDoor.panel의 자식(같이 움직임)
    ///   SecDoorExtras     : 보안문 고정 부품(위 레일 덮개, 바닥 길잡이 롤러, 서버실 안 퇴실 단추·비상 열림 상자)
    ///   LoadingDoorKit    : 하역문 안쪽 모서리 보호 앵글 · 조작함 · 표지(셔터 자체는 바깥 작업 것)
    /// - FBX는 씬 월드 좌표로 지어져 원점·회전 0·크기 1로 놓으면 제자리에 온다. 축 확인 상자(AxisProbe)가 어긋나면 아무것도 바꾸지 않고 그만둔다.
    /// - 옛 문(ScenePolish/Interior/Doors의 DoorLeaf · FrameBar · DoorHeadJamb)은 지우지 않고 렌더러만 끈다(문 위 머리벽 DoorHeader는 그대로).
    ///   새 모델에는 충돌체가 없다 → 지나다니는 길·NavMesh·카메라 충돌은 그대로. 실내·바깥 작업의 모델(BgInterior, BgExterior)은 건드리지 않는다.
    /// - 여러 번 돌려도 같다(먼저 옛 모델을 지우고 다시 놓는다). 되돌리기 메뉴가 모델을 지우고 옛 문 렌더러를 다시 켠다.
    /// 메뉴: ShadowProtocol/배경 교체/문 , ShadowProtocol/배경 교체/문 되돌리기
    /// </summary>
    public static class ShadowProtocolBgDoors
    {
        const string Dir = "Assets/ShadowProtocol/Art/Buildings/Doors";
        const string FbxPath = Dir + "/BgDoors.fbx";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string RootName = "BgDoors";
        const string AddonName = "BgDoorLeafAddon";
        const string OldDoorsPath = "ScenePolish/Interior/Doors";

        static readonly string[] SecDoors = { "Front", "Side" };

        [MenuItem("ShadowProtocol/배경 교체/문")]
        static void MenuApply() { Debug.Log("[배경 교체·문] " + Apply(true)); }

        [MenuItem("ShadowProtocol/배경 교체/문 되돌리기")]
        static void MenuRevert() { Debug.Log("[배경 교체·문] " + Revert(true)); }

        // ------------------------------------------------------------------ 적용
        public static string Apply(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 중에는 실행하지 않는다";
            var log = new List<string>();
            AssetDatabase.Refresh();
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
            var polish = FindPath("ScenePolish");
            if (FindPath("Level/Walls") == null || polish == null) return "씬에 Level/Walls · ScenePolish가 없다(데모 씬이 아님) — 바꾼 것 없음";

            int removed = RemoveModels();
            if (removed > 0) log.Add($"옛 모델 {removed}개 지우고 다시 놓음");

            var root = new GameObject(RootName).transform;
            root.SetParent(polish, false);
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
            var parts = new List<Transform>();
            foreach (Transform c in inst.transform) parts.Add(c);
            foreach (var c in parts) c.SetParent(root, true);
            if (inst.transform.childCount == 0 && inst.GetComponent<Renderer>() == null) Object.DestroyImmediate(inst);

            // ---------- 재질
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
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
                        if (nm.StartsWith("BgDoor_")) m = TexMat(nm, nm == "BgDoor_Glass");
                        if (m == null) { if (!unknown.Contains(nm)) unknown.Add(nm); m = mats[i]; }
                        cache[nm] = m;
                    }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
            if (unknown.Count > 0) log.Add("모르는 재질 " + string.Join("/", unknown));

            // ---------- 부품별 설정 + 삼각형 수
            var triLog = new List<string>();
            int total = 0;
            foreach (Transform p in root)
            {
                var r = p.GetComponent<MeshRenderer>();
                var mf = p.GetComponent<MeshFilter>();
                int tris = 0;
                if (mf != null && mf.sharedMesh != null)
                    for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++) tris += (int)mf.sharedMesh.GetIndexCount(sm) / 3;
                total += tris;
                triLog.Add($"{p.name} {tris}");
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.On;
                bool moving = p.name.StartsWith("SecLeafAddon");
                GameObjectUtility.SetStaticEditorFlags(p.gameObject, moving ? 0 : StaticEditorFlags.BatchingStatic);
            }
            log.Add($"부품 {root.childCount}개 삼각형 {total}({string.Join(", ", triLog)})");

            // ---------- 보안문: 덧붙임 부품을 움직이는 문짝(panel)의 자식으로
            foreach (var d in SecDoors)
            {
                var door = FindPath("Puzzles/SecurityDoor_" + d);
                var addon = root.Find("SecLeafAddon_" + d);
                var sd = door != null ? door.GetComponent<SecurityDoor>() : null;
                var panel = sd != null && sd.panel != null ? sd.panel : (door != null ? door.Find("Panel") : null);
                if (addon == null) { log.Add($"보안문 {d}: 덧붙임 모델 없음"); continue; }
                if (door == null || panel == null)
                {
                    log.Add($"보안문 {d}: 문 없음 — 덧붙임 건너뜀");
                    Object.DestroyImmediate(addon.gameObject);
                    continue;
                }
                float off = (addon.position - panel.position).magnitude;
                // Panel은 크기가 (너비, 높이, 두께)인 상자다. 월드 크기·회전을 지킨 채 자식으로 넣는다(Panel은 회전이 없어 찌그러지지 않는다)
                addon.SetParent(panel, true);
                addon.position = panel.position;
                addon.name = AddonName;
                log.Add($"보안문 {d} 덧붙임(자리 차 {off:0.000}m)");
            }

            // ---------- 옛 문 렌더러 끄기(문 위 머리벽 DoorHeader는 둔다)
            int offR = SetOldDoorRenderers(false);
            log.Add($"옛 문 렌더러 {offR}개 끔");

            AssetDatabase.SaveAssets();
            if (save) SaveScene();
            return "문 교체: " + string.Join(", ", log) + (save ? ", 씬 저장" : "");
        }

        // ------------------------------------------------------------------ 되돌리기
        public static string Revert(bool save)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 중에는 실행하지 않는다";
            int removed = RemoveModels();
            int on = SetOldDoorRenderers(true);
            if (save) SaveScene();
            return $"문 되돌리기: 모델 {removed}개 지움, 옛 문 렌더러 {on}개 다시 켬" + (save ? ", 씬 저장" : "");
        }

        /// <summary>새 모델(뿌리, 보안문 덧붙임)을 지운다</summary>
        static int RemoveModels()
        {
            int n = 0;
            foreach (var d in SecDoors)
            {
                var door = FindPath("Puzzles/SecurityDoor_" + d);
                if (door == null) continue;
                var kill = new List<GameObject>();
                foreach (var t in door.GetComponentsInChildren<Transform>(true))
                    if (t.name == AddonName) kill.Add(t.gameObject);
                foreach (var g in kill) { if (g != null) { Object.DestroyImmediate(g); n++; } }
            }
            var roots = new List<GameObject>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name == RootName && t.parent != null && t.parent.name == "ScenePolish") roots.Add(t.gameObject);
            foreach (var g in roots) { Object.DestroyImmediate(g); n++; }
            return n;
        }

        /// <summary>옛 문 물체(DoorLeaf · FrameBar · DoorHeadJamb)의 렌더러를 켜거나 끈다. 바뀐 수. 충돌체·물체는 그대로</summary>
        static int SetOldDoorRenderers(bool on)
        {
            var p = FindPath(OldDoorsPath);
            if (p == null) return 0;
            int n = 0;
            foreach (Transform c in p)
            {
                if (c.name != "DoorLeaf" && c.name != "FrameBar" && c.name != "DoorHeadJamb") continue;
                foreach (var r in c.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.enabled != on) { r.enabled = on; EditorUtility.SetDirty(r); n++; }
            }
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

        /// <summary>BgDoor_이름 → Textures/BgDoor_이름_{BaseColor,Normal,Mask}.png 로 HDRP/Lit 재질(Normal·Mask는 없으면 뺀다). BaseColor가 없으면 null.
        /// glass: 망입 유리 — BaseColor 알파(유리 0.2, 철선 0.95)로 섞는 투명 재질</summary>
        static Material TexMat(string name, bool glass)
        {
            string bc = $"{TexDir}/{name}_BaseColor.png", nm = $"{TexDir}/{name}_Normal.png", mk = $"{TexDir}/{name}_Mask.png";
            var tb = AssetDatabase.LoadAssetAtPath<Texture2D>(bc);
            if (tb == null) return null;
            SetImporter(bc, false, true, glass);
            SetImporter(nm, true, false, false);
            SetImporter(mk, false, false, false);
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", tb);
            var tn = AssetDatabase.LoadAssetAtPath<Texture2D>(nm);
            var tm = AssetDatabase.LoadAssetAtPath<Texture2D>(mk);
            m.SetTexture("_NormalMap", tn);
            m.SetFloat("_NormalScale", 1f);
            m.SetTexture("_MaskMap", tm);
            if (tm == null) { m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.4f); }
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            if (glass)
            {
                m.SetFloat("_SurfaceType", 1f);
                m.SetFloat("_BlendMode", 0f);
                m.SetFloat("_ReceivesSSRTransparent", 0f);
                m.SetFloat("_EnableFogOnTransparent", 1f);
                m.SetFloat("_DoubleSidedEnable", 0f);
            }
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetImporter(string path, bool normal, bool srgb, bool alphaIsTransparency)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (alphaIsTransparency && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 부두·배경 소품 모델 교체(2026-12-14): Unity 기본 도형 수십 개로 쌓았던 물건을 Blender 모델
    /// (Assets/ShadowProtocol/Models/Props2/*.fbx, 작업 파일 ArtSource/props_20261214)로 바꾼다.
    /// - 옛 도형은 렌더러만 끄고 충돌체는 남긴다(걷기·엄폐·내비가 그대로).
    /// - 모델 원점 = 코드가 만든 그룹 원점(에이전트가 ScenePier.cs 좌표에 맞춰 만듦).
    /// - 텍스처 3장(BaseColor·Normal·Mask)으로 HDRP/Lit 재질, 발광 부품(전조등·후미등)은 기존 발광 재질을 옮긴다.
    /// 여러 번 불러도 같다. 씬 빌더(Pier)와 harbor.txt "pierprops" 명령이 부른다.
    /// </summary>
    public static class ShadowProtocolPierProps
    {
        const string ModelDir = "Assets/ShadowProtocol/Models/Props2";
        const string MatDir = "Assets/ShadowProtocol/Models/Props2/Materials";

        public static string Apply(bool save)
        {
            var log = new List<string>();
            Transform pier = null;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name == "Pier" && t.Find("Bike") != null) { pier = t; break; }
            if (pier == null) return "부두 그룹(Pier/Bike) 없음";

            // ---------- 오토바이 ----------
            var bikeGroup = pier.Find("Bike");
            var bike = bikeGroup.Find("MotherBike");
            if (bike != null && bike.Find("Model") == null)
            {
                var headMat = MatOf(bike, "Headlight");
                var tailMat = MatOf(bike, "TailLight");
                var m = Place(bike, "MotherBike", log);
                if (m != null)
                {
                    var body = TexMat("MotherBike", "MotherBike");
                    foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.name == "HeadLamp" && headMat != null) { r.sharedMaterial = headMat; r.shadowCastingMode = ShadowCastingMode.Off; }
                        else if (r.name == "TailLamp" && tailMat != null) { r.sharedMaterial = tailMat; r.shadowCastingMode = ShadowCastingMode.Off; }
                        else r.sharedMaterial = body;
                    }
                    int off = HideOld(bike, m);
                    // 옆 받침이 왼쪽(-X)이라 왼쪽으로 기울여야 받침 발이 바닥에 닿는다(옛 코드 Z -9는 반대쪽)
                    bike.rotation = Quaternion.Euler(0f, 8f, 9f);
                    log.Add($"오토바이(옛 도형 {off}개 숨김)");
                }
            }
            // ---------- 안벽 사다리 ----------
            if (bikeGroup.Find("LadderModel") == null)
            {
                var m = Place(bikeGroup, "PierLadder", log, "LadderModel");
                if (m != null)
                {
                    var mat = TexMat("PierLadder", "PierLadder");
                    foreach (var r in m.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
                    int off = 0;
                    foreach (Transform c in bikeGroup)
                        if (c.name == "LadderRail" || c.name == "LadderRung") { var r = c.GetComponent<Renderer>(); if (r != null && r.enabled) { r.enabled = false; off++; } }
                    log.Add($"사다리(옛 도형 {off}개 숨김)");
                }
            }
            // ---------- 야드–부두 철문 ----------
            var gate = pier.Find("Gate");
            if (gate != null && gate.Find("Model") == null)
            {
                var m = Place(gate, "Gate", log);
                if (m != null)
                {
                    var steel = TexMat("Gate", "Gate");
                    var sign = TexMat("Gate", "GateSign");
                    foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                        r.sharedMaterial = r.name == "GateSign" ? sign : steel;
                    int off = HideOld(gate, m);
                    log.Add($"철문(옛 도형 {off}개 숨김)");
                }
            }

            // ---------- 화물선 ----------
            var ship = pier.Find("Ship");
            if (ship != null && ship.Find("Model") == null)
            {
                var m = Place(ship, "Ship", log);
                if (m != null)
                {
                    var map = new Dictionary<string, Material>
                    {
                        ["Ship_Hull"] = TexMat("Ship", "Ship_Hull"),
                        ["Ship_Trim"] = TexMat("Ship", "Ship_Trim"),
                        ["Ship_Container"] = TexMat("Ship", "Ship_Container"),
                        ["Ship_WindowLit"] = Emis("Props2_ShipWindowLit", new Color(1f, 0.82f, 0.6f), 60f),
                        ["Ship_WindowDark"] = Glass("Props2_ShipWindowDark", new Color(0.02f, 0.025f, 0.03f)),
                        ["Ship_BridgeGlass"] = Emis("Props2_ShipBridgeGlass", new Color(0.35f, 0.55f, 0.6f), 6f),
                        ["Ship_Lamp"] = Emis("Props2_ShipLamp", new Color(1f, 0.9f, 0.72f), 900f),
                        ["Ship_NavWhite"] = Emis("Props2_NavWhite", new Color(1f, 0.97f, 0.9f), 1500f),
                        ["Ship_NavRed"] = Emis("Props2_NavRed", new Color(1f, 0.05f, 0.03f), 1500f),
                        ["Ship_NavGreen"] = Emis("Props2_NavGreen", new Color(0.05f, 1f, 0.3f), 1500f),
                    };
                    var unk = AssignByName(m, map);
                    int off = HideOld(ship, m);
                    log.Add($"화물선(옛 도형 {off}개 숨김, 몸통 중심 {CenterOf(m, "Ship_Body")}" + (unk.Count > 0 ? ", 모르는 재질 " + string.Join("/", unk) : "") + ")");
                }
            }
            // ---------- 부두 크레인 ----------
            var crane = pier.Find("Crane");
            if (crane != null && crane.Find("Model") == null)
            {
                var m = Place(crane, "Crane", log);
                if (m != null)
                {
                    var map = new Dictionary<string, Material>
                    {
                        ["Crane_Trim"] = TexMat("Crane", "Crane_Trim"),
                        ["Crane_WarnLight"] = Emis("Props2_CraneWarn", new Color(1f, 0.08f, 0.04f), 2500f),
                        ["Crane_CabGlass"] = Emis("Props2_CraneCabGlass", new Color(0.9f, 0.85f, 0.7f), 25f),
                        ["Crane_Flood"] = Emis("Props2_CraneFlood", new Color(1f, 0.93f, 0.8f), 3000f),
                    };
                    var unk = AssignByName(m, map);
                    // 매달린 컨테이너(실제 소품)는 모델에 없어 그대로 둔다
                    int off = HideOld(crane, m, "HangingContainer");
                    log.Add($"크레인(옛 도형 {off}개 숨김, 몸통 중심 {CenterOf(m, "Crane_Body")}" + (unk.Count > 0 ? ", 모르는 재질 " + string.Join("/", unk) : "") + ")");
                }
            }

            if (save)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return "부두 소품 교체: " + (log.Count > 0 ? string.Join(", ", log) : "이미 끝남") + $" / Pier 원점 {pier.position}" + (save ? ", 씬 저장" : "");
        }

        /// <summary>
        /// 실내 소품(2026-12-14): 목표 진열장(Goal_DataCore/VaultCase + Recipe_Mother), 덕트 환풍기(DuctFan), 아르고스 벽 화면(ArgosScreen).
        /// - 기록 보관물은 진열장이 아니라 목표 물체 자식(Recipe_Mother — 옛 판 이름 그대로, FBX 물체 이름과 같다)이라 그 아래에 넣는다. 유리는 기존 투명 재질을 쓴다.
        /// - 환풍기 날개는 코드가 돌리는 옛 Blades 아래에 넣는다(회전축 로컬 X 그대로).
        /// - 화면은 모델 원점 = 옛 Bezel 자리·방향. 숫자·상태가 바뀌는 코드 화면 쿼드는 그대로 두고 모델의 Screen 면은 끈다.
        /// </summary>
        public static string ApplyInterior(bool save, bool redo = false)
        {
            var log = new List<string>();
            if (redo) log.Add($"다시 넣기(옛 모델 {RemoveInterior()}개 지움)");
            // ---------- 목표 진열장 ----------
            var goal = GameObject.Find("Goal_DataCore");
            var vc = goal != null ? goal.transform.Find("VaultCase") : null;
            if (vc != null && vc.Find("Model") == null)
            {
                var glassMat = MatOf(vc, "Glass");
                var m = Place(vc, "VaultCase", log);
                if (m != null)
                {
                    var body = TexMat("VaultCase", "VaultCase", "_HDRPMask");
                    foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++)
                            mats[i] = mats[i] != null && mats[i].name.Contains("Glass") && !mats[i].name.Contains("Frame") && glassMat != null ? glassMat : body;
                        r.sharedMaterials = mats;
                    }
                    // 기록 보관물: 목표 물체의 Recipe_Mother 아래로(코드와 같은 자리·방향)
                    var recipe = m.Find("Recipe_Mother");
                    var oldRecipe = goal.transform.Find("Recipe_Mother");
                    int offR = 0;
                    if (recipe != null && oldRecipe != null)
                    {
                        foreach (var r in oldRecipe.GetComponentsInChildren<Renderer>(true)) if (r.enabled) { r.enabled = false; offR++; }
                        recipe.SetParent(oldRecipe, false);
                        recipe.localPosition = Vector3.zero; recipe.localRotation = Quaternion.identity; recipe.localScale = Vector3.one;
                        recipe.name = "RecipeModel";
                    }
                    // 기록 카트리지 상태등(2026-12-14 사고 원본 기록판): 진열장 조명이 0.3이라 초록 점이 보이게 발광
                    var led = FindDeep(m, "RecordLed") ?? (recipe != null ? FindDeep(recipe, "RecordLed") : null);
                    if (led != null)
                    {
                        if (recipe != null && led.parent != recipe) { led.SetParent(recipe, false); led.localPosition = Vector3.zero; led.localRotation = Quaternion.identity; }
                        var lr = led.GetComponent<Renderer>(); if (lr != null) lr.sharedMaterial = EmisTex("Props2_RecordLed", body, 30f);
                    }
                    int off = HideOld(vc, m, "CaseLabel");
                    log.Add($"진열장(옛 도형 {off}+{offR}개 숨김)");
                }
            }
            // 진열장 천장 조명: 텍스처 종이·양철은 옛 발광 카드보다 빛을 많이 되돌려 0.6에서 하얗게 날아갔다(2026-12-14 게임 사진)
            var gzone = goal != null ? goal.GetComponent<GoalZone>() : null;
            if (gzone != null && gzone.glow != null && Mathf.Abs(gzone.glow.intensity - 0.3f) > 0.01f) { gzone.glow.intensity = 0.3f; EditorUtility.SetDirty(gzone.glow); log.Add("진열장 조명 →0.3(0.6 하얗게 날아감, 0.15 너무 어두움)"); }
            // ---------- 덕트 환풍기 ----------
            var fanGo = GameObject.Find("DuctFan");
            if (fanGo != null && fanGo.transform.Find("Model") == null)
            {
                var ft = fanGo.transform;
                var m = Place(ft, "DuctFan", log);
                if (m != null)
                {
                    var mat = TexMat("DuctFan", "DuctFan", "_HDRPMask");
                    foreach (var r in m.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
                    var oldBlades = ft.Find("Blades");
                    var nb = FindDeep(m, "Blades");
                    // 정비용 카세트(원점 = 경첩 세로축): 멈추면 DuctFan.door가 창고 쪽으로 연다. 날개 회전축(옛 Blades)도 카세트에 붙여 같이 열린다
                    var cas = FindDeep(m, "Cassette");
                    var fan = fanGo.GetComponent<DuctFan>();
                    if (cas != null && fan != null)
                    {
                        cas.SetParent(ft, true);
                        if (oldBlades != null) oldBlades.SetParent(cas, true);
                        fan.door = cas; EditorUtility.SetDirty(fan);
                        log.Add("환풍기 카세트 연결");
                    }
                    if (oldBlades != null && nb != null)
                    {
                        nb.SetParent(oldBlades, false);
                        nb.localPosition = Vector3.zero; nb.localRotation = Quaternion.identity; nb.localScale = Vector3.one;
                        nb.name = "BladesModel";
                    }
                    int off = 0;
                    foreach (var r in ft.GetComponentsInChildren<Renderer>(true))
                    {
                        var rt = r.transform;
                        bool keep = rt.IsChildOf(m) || (nb != null && rt.IsChildOf(nb))
                            || (cas != null && rt.IsChildOf(cas) && (oldBlades == null || !rt.IsChildOf(oldBlades))); // 옛 날개 도형은 카세트에 붙었어도 끈다
                        if (!keep && r.enabled) { r.enabled = false; off++; }
                    }
                    log.Add($"환풍기(옛 도형 {off}개 숨김)");
                }
            }
            // ---------- 아르고스 벽 화면 ----------
            var argos = Object.FindObjectsByType<ArgosScreen>(FindObjectsInactive.Include).FirstOrDefault();
            var bezel = argos != null ? argos.transform.Find("Bezel") : null;
            if (bezel != null && argos.transform.Find("Model") == null)
            {
                var m = Place(argos.transform, "ArgosScreen", log);
                if (m != null)
                {
                    m.SetPositionAndRotation(bezel.position, bezel.rotation);
                    var mat = TexMat("ArgosScreen", "ArgosScreen", "_HDRPMask");
                    foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.name == "Screen") { r.enabled = false; continue; }
                        r.sharedMaterial = r.name == "StatusLeds" ? EmisTex("Props2_ArgosStatusLeds", mat, 20f) : mat;
                    }
                    var br = bezel.GetComponent<Renderer>(); if (br != null) br.enabled = false;
                    log.Add("아르고스 화면(테두리 교체)");
                }
            }
            if (save)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return "실내 소품 교체: " + (log.Count > 0 ? string.Join(", ", log) : "이미 끝남") + (save ? ", 씬 저장" : "");
        }

        static Transform FindDeep(Transform t, string name)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
            return null;
        }

        /// <summary>실내 소품 모델을 지운다(FBX를 고친 뒤 다시 넣기). 옛 도형 렌더러는 다시 넣을 때 또 끈다</summary>
        static int RemoveInterior()
        {
            var kill = new List<GameObject>();
            var goal = GameObject.Find("Goal_DataCore");
            if (goal != null)
            {
                var vc = goal.transform.Find("VaultCase"); if (vc != null && vc.Find("Model") != null) kill.Add(vc.Find("Model").gameObject);
                var rm = goal.transform.Find("Recipe_Mother/RecipeModel"); if (rm != null) kill.Add(rm.gameObject);
            }
            var fanGo = GameObject.Find("DuctFan");
            if (fanGo != null)
            {
                var ft = fanGo.transform;
                var cas = ft.Find("Cassette");
                var blades = FindDeep(ft, "Blades");
                if (blades != null && blades.parent != ft) blades.SetParent(ft, true); // 카세트에서 떼어 원래 자리로
                if (blades != null) { blades.localRotation = Quaternion.identity; var bm = blades.Find("BladesModel"); if (bm != null) kill.Add(bm.gameObject); }
                if (cas != null) kill.Add(cas.gameObject);
                if (ft.Find("Model") != null) kill.Add(ft.Find("Model").gameObject);
            }
            var argos = Object.FindObjectsByType<ArgosScreen>(FindObjectsInactive.Include).FirstOrDefault();
            if (argos != null && argos.transform.Find("Model") != null) kill.Add(argos.transform.Find("Model").gameObject);
            foreach (var g in kill) Object.DestroyImmediate(g);
            return kill.Count;
        }

        /// <summary>그룹 아래 옛 도형 렌더러를 끈다(새 모델 아래와 keep 이름이 든 것은 제외). 충돌체는 남긴다</summary>
        static int HideOld(Transform group, Transform model, string keep = null)
        {
            int n = 0;
            foreach (var r in group.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(model)) continue;
                if (keep != null) { bool k = false; for (var t = r.transform; t != null && t != group; t = t.parent) if (t.name.Contains(keep)) { k = true; break; } if (k) continue; }
                if (r is ParticleSystemRenderer) continue;
                if (r.enabled) { r.enabled = false; n++; }
            }
            return n;
        }

        /// <summary>모델에 들어 있는 재질 이름(FBX에서 가져온 이름)으로 칸마다 재질을 바꾼다. 짝이 없는 이름을 돌려준다</summary>
        static List<string> AssignByName(Transform model, Dictionary<string, Material> map)
        {
            var unk = new List<string>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string nm = mats[i] != null ? mats[i].name.Replace(" (Instance)", "") : "";
                    if (map.TryGetValue(nm, out var mm)) mats[i] = mm; else if (!unk.Contains(nm)) unk.Add(nm);
                }
                r.sharedMaterials = mats;
                if (r.name == "Windows" || r.name.Contains("Lights") || r.name == "CabWindows") r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return unk;
        }

        static string CenterOf(Transform model, string child)
        {
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) if (r.name == child) return r.bounds.center.ToString("0.0");
            return "?";
        }

        /// <summary>몸통 텍스처 재질을 복사해 기본색 지도를 그대로 발광 지도로(아틀라스 안 색이 다른 작은 등들)</summary>
        static Material EmisTex(string name, Material src, float nits)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
            m.SetTexture("_EmissiveColorMap", src.GetTexture("_BaseColorMap"));
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Emis(string name, Color c, float nits)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(ModelDir, "Materials");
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
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Glass(string name, Color c)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(ModelDir, "Materials");
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", 0.2f); m.SetFloat("_Smoothness", 0.92f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Place(Transform parent, string file, List<string> log, string name = "Model")
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{file}.fbx");
            if (prefab == null) { log.Add(file + ".fbx 없음"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            return go.transform;
        }

        static Material MatOf(Transform t, string child)
        {
            var c = t.Find(child);
            var r = c != null ? c.GetComponent<Renderer>() : null;
            return r != null ? r.sharedMaterial : null;
        }

        /// <summary>Textures/&lt;폴더&gt;/&lt;이름&gt;_{BaseColor,Normal,Mask}.png → HDRP/Lit 재질 Materials/Props2_&lt;이름&gt;.mat</summary>
        internal static Material TexMat(string folder, string prefix, string mask = "_Mask")
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(ModelDir, "Materials");
            string td = $"{ModelDir}/Textures/{folder}/{prefix}";
            string bc = td + "_BaseColor.png", nm = td + "_Normal.png", mk = td + mask + ".png";
            SetImporter(nm, true);
            SetImporter(mk, false);
            string path = $"{MatDir}/Props2_{prefix}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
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

        static void SetImporter(string path, bool normal)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
    }
}

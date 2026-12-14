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
    /// 퍼즐 소품 모델 교체(2026-12-14): 키패드·배전반·코드 쪽지가 Unity 기본 상자였던 것을
    /// Blender 모델(Assets/ShadowProtocol/Models/Puzzle/*.fbx, 작업 파일 ArtSource/puzzle_props_20261214)로 바꾼다.
    /// - 몸통은 새 텍스처 재질(PP_*), 화면·색 버튼·램프·색 띠는 기존 장면 재질을 그대로 옮겨 퍼즐 코드가 바꾸는 색이 살아 있게 한다.
    /// - KeypadPanel.screen, BreakerPanel.lamp를 새 모델 부품으로 다시 잇고, CodeNote.marker(떠 있던 공)는 지운다.
    /// - 쪽지 숫자 글자(TextMesh)는 종이의 빈칸 자리로 옮긴다.
    /// 여러 번 불러도 같다(이미 "Model" 자식이 있으면 건너뜀). 씬 빌더(BuildPuzzles)와 harbor.txt "puzzleprops" 명령이 부른다.
    /// </summary>
    public static class ShadowProtocolPuzzleProps
    {
        const string ModelDir = "Assets/ShadowProtocol/Models/Puzzle";
        const string MatDir = "Assets/ShadowProtocol/Models/Puzzle/Materials";

        /// <summary>화이트보드 자리: 옛 (-4.8, 1.6, 14.52)는 180° 열린 사무실 문짝(x -5.12~-4.21)과 겹쳐 4분의 3이 가려졌다 → 문짝과 서쪽 칸막이(x -6.75) 사이</summary>
        // 2026-12-14: 처음 자리(-4.8)는 180° 열린 서쪽 문짝에 4분의 3이 가렸고, 서쪽(-6.05)은 복도 감독관(-1, 13.1, 서쪽을 봄)의 시선이
        // 양문 틈(x -4.2~-2.4)으로 들어와 봇이 읽지 못하고 숨기만 되풀이했다(봇 HallQuiet 단계 23에서 시간 초과) → 동쪽 문짝 오른쪽 빈 벽(시선이 벽에 막힘).
        // 그 자리의 안전 포스터는 서쪽 빈 벽으로 옮긴다(PosterMovedX)
        public static readonly Vector3 WhiteboardPos = new Vector3(-0.66f, 1.6f, 14.52f); // 서쪽 끝이 전등 스위치(x -1.36)에 닿지 않게
        public const float PosterMovedX = -6.05f;

        public static string Apply(bool save)
        {
            int k = 0, b = 0, n = 0;
            var miss = new List<string>();
            foreach (var note in Object.FindObjectsByType<CodeNote>(FindObjectsInactive.Include))
                if (note.color == 2 && Mathf.Abs(note.transform.position.x - WhiteboardPos.x) > 0.01f) { note.transform.position = WhiteboardPos; EditorUtility.SetDirty(note.transform); miss.Add("화이트보드 x→" + WhiteboardPos.x); }
                    foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                        if (t.name == "Poster_Safety" && (t.position - WhiteboardPos).sqrMagnitude < 0.8f * 0.8f)
                        { var pp = t.position; pp.x = PosterMovedX; t.position = pp; EditorUtility.SetDirty(t); miss.Add("안전 포스터 → 서쪽 벽"); }
            foreach (var kp in Object.FindObjectsByType<KeypadPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (Keypad(kp, miss)) k++;
            foreach (var bp in Object.FindObjectsByType<BreakerPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (Breaker(bp, miss)) b++;
            foreach (var note in Object.FindObjectsByType<CodeNote>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (Note(note, miss)) n++;
            if (save)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return $"퍼즐 소품 교체: 키패드 {k}, 배전반 {b}, 쪽지 {n}" + (miss.Count > 0 ? " / 빠짐: " + string.Join(", ", miss.Distinct()) : "") + (save ? ", 씬 저장" : "");
        }

        // ---------------------------------------------------------------- 키패드
        static bool Keypad(KeypadPanel kp, List<string> miss)
        {
            var t = kp.transform;
            if (t.Find("Model") != null) return false;
            var screenMat = MatOf(t, "Screen");
            var colorMats = new Material[4];
            for (int i = 0; i < 4; i++) colorMats[i] = MatOf(t, "Color" + i);
            var model = Place(t, "puzzle_keypad", miss);
            if (model == null) return false;
            var body = TexMat("puzzle_keypad", "PP_Keypad_Body", 0f, 1f);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                string on = r.gameObject.name;
                if (on == "Screen") { r.sharedMaterial = screenMat; r.shadowCastingMode = ShadowCastingMode.Off; kp.screen = r; }
                else if (on.StartsWith("Color") && int.TryParse(on.Substring(5), out int ci) && ci >= 0 && ci < 4) { r.sharedMaterial = colorMats[ci]; r.shadowCastingMode = ShadowCastingMode.Off; }
                else r.sharedMaterial = body;
            }
            Kill(t, "Body", "Screen", "Color0", "Color1", "Color2", "Color3");
            EditorUtility.SetDirty(kp);
            return true;
        }

        // ---------------------------------------------------------------- 배전반
        static bool Breaker(BreakerPanel bp, List<string> miss)
        {
            var t = bp.transform;
            if (t.Find("Model") != null) return false;
            var lampMat = MatOf(t, "Lamp");
            var model = Place(t, "puzzle_breaker", miss);
            if (model == null) return false;
            var cab = TexMat("puzzle_breaker", "PP_Breaker", 0f, 1f);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name == "Lamp") { r.sharedMaterial = lampMat; r.shadowCastingMode = ShadowCastingMode.Off; bp.lamp = r; }
                else r.sharedMaterial = cab;
            }
            var kill = new List<string> { "Cabinet", "Lamp" };
            for (int i = 0; i < 9; i++) kill.Add("Switch" + i);
            Kill(t, kill.ToArray());
            EditorUtility.SetDirty(bp);
            return true;
        }

        // ---------------------------------------------------------------- 쪽지
        static bool Note(CodeNote note, List<string> miss)
        {
            var t = note.transform;
            if (t.Find("Model") != null) return false;
            bool board = t.Find("Whiteboard") != null;
            // 빨강·파랑 = 메모지, 초록 = 화이트보드, 노랑(하역 반장 메모, 상자에 붙음) = 클립보드
            string file = board ? "puzzle_whiteboard" : note.color == 3 ? "puzzle_note_clipboard" : "puzzle_note_paper";
            string matName = board ? "PP_Whiteboard" : note.color == 3 ? "PP_Clipboard" : "PP_NotePaper";
            var tagMat = MatOf(t, "ColorTag");
            var model = Place(t, file, miss);
            if (model == null) return false;
            var paper = TexMat(file, matName, 0f, 1f);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name == "ColorTag") { r.sharedMaterial = tagMat; r.shadowCastingMode = ShadowCastingMode.Off; }
                else r.sharedMaterial = paper;
            }
            // 숫자 글자: 종이에 그려 둔 빈칸 한가운데로(Blender 실측: 메모지 (0,-0.03) 면 z≈0.002, 클립보드 (0,-0.03) z≈0.006, 화이트보드 (0,-0.02) z≈0.009)
            if (note.display != null)
            {
                float z = board ? 0.014f : note.color == 3 ? 0.009f : 0.0045f;
                note.display.transform.localPosition = new Vector3(0f, board ? -0.02f : -0.03f, z);
                EditorUtility.SetDirty(note.display.transform);
            }
            if (note.marker != null) { Object.DestroyImmediate(note.marker.gameObject); note.marker = null; }
            Kill(t, "Paper", "Whiteboard", "ColorTag", "Marker");
            EditorUtility.SetDirty(note);
            return true;
        }

        // ---------------------------------------------------------------- 도움 함수
        static Transform Place(Transform parent, string file, List<string> miss)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{file}.fbx");
            if (prefab == null) { miss.Add(file + ".fbx"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Model";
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

        static void Kill(Transform t, params string[] names)
        {
            foreach (var nm in names)
            {
                var c = t.Find(nm);
                if (c != null) Object.DestroyImmediate(c.gameObject);
            }
        }

        /// <summary>모델별 텍스처 3장(BaseColor·Normal·Mask)으로 HDRP/Lit 재질을 만든다. 마스크 A = 매끈함, R = 금속성</summary>
        static Material TexMat(string model, string name, float smoothMin, float smoothMax)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(ModelDir, "Materials");
            string td = $"{ModelDir}/Textures/{model}/{model}";
            string bc = td + "_BaseColor.png", nm = td + "_Normal.png", mk = td + "_Mask.png";
            SetImporter(nm, normal: true);
            SetImporter(mk, normal: false, srgb: false);
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(bc));
            var nTex = AssetDatabase.LoadAssetAtPath<Texture2D>(nm);
            m.SetTexture("_NormalMap", nTex);
            m.SetFloat("_NormalScale", 1f);
            var mTex = AssetDatabase.LoadAssetAtPath<Texture2D>(mk);
            m.SetTexture("_MaskMap", mTex);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", smoothMin); m.SetFloat("_SmoothnessRemapMax", smoothMax);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetImporter(string path, bool normal, bool srgb = true)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
    }
}

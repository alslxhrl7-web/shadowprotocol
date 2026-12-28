using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 띄워 둔 편집기 창에 밖에서 명령을 넘기는 통로(2026-12-13 사용자 "껏다켰다하면서 체크하지말고 띄워놓은창으로 계속 체크해").
    /// Captures/cmd/command.txt 에 한 줄을 쓰면 편집기가 1초 안에 읽고 지운 뒤 실행한다. 처리 기록은 Captures/cmd/log.txt.
    ///   refresh                 바뀐 파일(스크립트·FBX)을 다시 가져온다(창이 뒤에 있어도)
    ///   playtest 이름,이름       플레이 시험을 이 창에서 돌린다(끝나도 편집기는 그대로). 끝나면 Captures/cmd/done.txt
    ///   anim                    애니메이터 컨트롤러를 다시 만든다(ShadowProtocolAnimBuilder.BuildControllers)
    ///   build                   Windows 플레이어를 이 창에서 빌드한다(ShadowProtocolBuild.BuildWindows). 끝나면 Captures/cmd/done.txt
    ///   set 형식이름 필드 값      열린 씬의 그 형식 부품 전부에서 직렬화 값(실수·정수·참거짓)을 바꾸고 씬을 저장한다.
    ///                           씬 파일을 바깥에서 고치면 "바깥에서 바뀜" 확인 창이 떠 편집기가 멈추므로 값은 이 명령으로만 바꾼다
    /// 편집기가 컴파일·가져오기 중이거나 플레이 중이면 끝날 때까지 기다렸다가 읽는다.
    /// </summary>
    [InitializeOnLoad]
    public static class ShadowProtocolCommandFile
    {
        const string Dir = "Captures/cmd";
        static double next;

        static ShadowProtocolCommandFile()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            // 2026-12-15: 플레이 중 다른 작업이 .cs를 바꾸면 그 자리에서 다시 컴파일돼 결말 시험이 끊겼다.
            // 플레이가 끝난 뒤 컴파일하도록(1 = Recompile After Finished Playing).
            if (!Application.isBatchMode) EditorPrefs.SetInt("ScriptCompilationDuringPlay", 1);
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 1.0;
            if (Application.isBatchMode) return;
            // 2026-12-15: 멈춘 시험을 밖에서 끝내는 길(플레이 중에도 받음). Captures/cmd/stop.txt
            string stopPath = Path.Combine(Dir, "stop.txt");
            if (File.Exists(stopPath))
            {
                try { File.Delete(stopPath); } catch (IOException) { return; }
                SessionState.SetInt("SP_PT_Idx", -1); ShadowProtocolPlaytest.WalkFast(false);
                if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                Log("받음: stop (플레이·시험 멈춤)");
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (SessionState.GetInt("SP_PT_Idx", -1) >= 0) return; // 플레이 시험이 아직 도는 중
            string path = Path.Combine(Dir, "command.txt");
            if (!File.Exists(path)) return;
            string line;
            try { line = File.ReadAllText(path).Trim(); File.Delete(path); }
            catch (IOException) { return; } // 아직 쓰는 중
            Log("받음: " + line);
            try { Run(line); }
            catch (Exception e) { Log("실패: " + e.Message); Debug.LogException(e); }
        }

        static void Run(string line)
        {
            int sp = line.IndexOf(' ');
            string cmd = (sp < 0 ? line : line.Substring(0, sp)).ToLowerInvariant();
            string arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (cmd)
            {
                case "refresh":
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    Log("가져오기 끝");
                    break;
                case "reload": // 스크립트만 다시 불러오기(2026-12-22 메모리가 새는 양을 재려고)
                    Log("다시 불러오기");
                    EditorUtility.RequestScriptReload();
                    break;
                case "objs": // 살아 있는 물체 목록(메모리 누수 찾기)
                    Log("물체 목록 " + arg + ": " + ShadowProtocolMemDiag.Dump(arg));
                    break;
                case "playreload": // playreload 1/0: 플레이할 때 스크립트를 다시 불러올지(0이면 메모리가 덜 샌다)
                    EditorSettings.enterPlayModeOptionsEnabled = true;
                    EditorSettings.enterPlayModeOptions = arg == "0" ? EnterPlayModeOptions.DisableDomainReload : EnterPlayModeOptions.None;
                    AssetDatabase.SaveAssets();
                    Log("플레이 때 다시 불러오기: " + EditorSettings.enterPlayModeOptions);
                    break;
                case "playtest":
                    if (File.Exists(Path.Combine(Dir, "done.txt"))) File.Delete(Path.Combine(Dir, "done.txt"));
                    ShadowProtocolPlaytest.RunInEditor(arg);
                    Log("플레이 시험 시작: " + arg);
                    break;
                case "build":
                    if (File.Exists(Path.Combine(Dir, "done.txt"))) File.Delete(Path.Combine(Dir, "done.txt"));
                    ShadowProtocolBuild.BuildWindows();
                    Log("빌드 끝");
                    Done();
                    break;
                case "set":
                    SetField(arg);
                    break;
                case "move": // move 경로 x y z yaw: 씬 물체 옮기고 씬 저장(2026-12-14 직접 플레이에서 찾은 막힌 골목)
                    MoveObject(arg);
                    break;
                case "ghost7":
                    Log(ShadowProtocolGhost7.Import().Replace("\n", " | "));
                    break;
                case "locotables":
                    Log(ShadowProtocolLocoTables.Generate());
                    break;
                case "anim":
                    ShadowProtocolAnimBuilder.BuildControllers();
                    Log("애니메이터 다시 만듦");
                    break;
                case "shipdetail":
                    Log(ShadowProtocolSceneBuilder.ApplySternFaces());
                    break;
                case "info": // info 이름,이름: 씬 물체의 위치 · 콜라이더 · 렌더러 · 레이어(2026-12-17 통과 점검: 보이지 않는 콜라이더 찾기)
                    foreach (var nm in arg.Split(','))
                        foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
                        {
                            if (go.name != nm.Trim() || !go.scene.IsValid()) continue;
                            var sb = new System.Text.StringBuilder($"{go.name} 경로 {(go.transform.parent != null ? go.transform.parent.name : "-")} 켜짐 {go.activeInHierarchy} 레이어 {LayerMask.LayerToName(go.layer)} 위치 {go.transform.position} 크기 {go.transform.lossyScale}");
                            foreach (var c in go.GetComponents<Collider>()) sb.Append($" | 콜라이더 {c.GetType().Name} 켜짐 {c.enabled} 트리거 {c.isTrigger} 범위 {c.bounds.center}±{c.bounds.extents}");
                            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) sb.Append($" | 렌더러 {r.name} 켜짐 {r.enabled && r.gameObject.activeInHierarchy} 범위 {r.bounds.center}±{r.bounds.extents}");
                            Log(sb.ToString());
                        }
                    break;
                case "scan":
                    Log(ScanPlain());
                    break;
                case "playermodel":
                    Log(ShadowProtocolSceneBuilder.RefreshPlayerModelInOpenScene());
                    break;
                case "humanplay": // humanplay start [밤] / stop: 사람처럼 플레이(ShadowProtocolHumanPlay.cs, 조작은 Captures/humanplay/in.txt)
                    HumanPlay.Command(arg);
                    break;
                case "menu": // menu 메뉴/경로: 편집기 메뉴 실행(2026-12-15 배경 교체 작업자의 메뉴를 돌리려고)
                    Log(EditorApplication.ExecuteMenuItem(arg) ? "메뉴 실행: " + arg : "메뉴 없음: " + arg);
                    break;
                default:
                    Log("모르는 명령");
                    break;
            }
        }

        // 2026-12-13 그래픽 점검: 무늬 없는 밝은 큰 면(텍스처 없는 재질, 기본색 밝기 0.3 넘음, 한 변 3m 넘음)을 찾는다
        static string ScanPlain()
        {
            var sb = new System.Text.StringBuilder(); int n = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled) continue;
                var b = r.bounds; if (Mathf.Max(b.size.x, b.size.y, b.size.z) < 3f) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    bool tex = m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null || m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null;
                    Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.gray;
                    float lum = c.r * .3f + c.g * .59f + c.b * .11f;
                    if (tex || lum < 0.3f) continue;
                    var t = r.transform; string path = t.name; while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
                    sb.Append($"{path} [{m.name} {lum:F2}] c({b.center.x:F0},{b.center.y:F0},{b.center.z:F0}) s({b.size.x:F1},{b.size.y:F1},{b.size.z:F1}) | ");
                    n++; break;
                }
            }
            return $"무늬 없는 밝은 큰 면 {n}개: " + sb;
        }

        static void MoveObject(string arg)
        {
            var p = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 5) { Log("move 형식: move 경로 x y z yaw"); return; }
            var go = GameObject.Find(p[0]);
            if (go == null) { Log("없음: " + p[0]); return; }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 before = go.transform.position;
            Undo.RecordObject(go.transform, "move");
            go.transform.SetPositionAndRotation(new Vector3(float.Parse(p[1], inv), float.Parse(p[2], inv), float.Parse(p[3], inv)), Quaternion.Euler(0f, float.Parse(p[4], inv), 0f));
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            Log($"move {p[0]}: {before} → {go.transform.position}, 씬 저장");
        }

        static void SetField(string arg)
        {
            var p = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 3) { Log("set 형식: set 형식이름 필드 값"); return; }
            int n = 0;
            foreach (var c in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (c == null || c.GetType().Name != p[0]) continue;
                var so = new SerializedObject(c); var sp = so.FindProperty(p[1]);
                if (sp == null) { Log("필드 없음: " + p[1]); return; }
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                switch (sp.propertyType)
                {
                    case SerializedPropertyType.Float: sp.floatValue = float.Parse(p[2], inv); break;
                    case SerializedPropertyType.Integer: sp.intValue = int.Parse(p[2], inv); break;
                    case SerializedPropertyType.Boolean: sp.boolValue = p[2] == "1" || p[2].ToLowerInvariant() == "true"; break;
                    default: Log("지원하지 않는 형식: " + sp.propertyType); return;
                }
                so.ApplyModifiedProperties(); n++;
            }
            if (n > 0) UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            Log($"set {p[0]}.{p[1]} = {p[2]} → {n}곳, 씬 저장");
        }

        public static void Done()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "done.txt"), DateTime.Now.ToString("HH:mm:ss"));
            Log("플레이 시험 끝");
        }

        public static void Log(string msg)
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(Path.Combine(Dir, "log.txt"), $"{DateTime.Now:HH:mm:ss} {msg}\n");
        }
    }
}

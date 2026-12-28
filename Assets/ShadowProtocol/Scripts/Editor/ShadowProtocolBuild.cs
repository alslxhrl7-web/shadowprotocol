using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>메뉴 ShadowProtocol/Build Windows → Builds/Windows/GHOST-7.exe (2026-12-11 게임 이름 「GHOST-7 : 7번 창고」로 바꿈 — 프로젝트·네임스페이스 이름은 그대로)</summary>
    public static class ShadowProtocolBuild
    {
        public const string OutputPath = "Builds/Windows/GHOST-7.exe";

        /// <summary>렌더 단계별 GPU 시간 측정용 개발 빌드(Builds/WindowsDev, 정식 빌드와 분리). HDRP ProfilingSampler는 ENABLE_PROFILER(개발 빌드)에서만 시간을 잰다.
        /// 실행: GHOST-7.exe -autotest -autotest-seconds 5 -autotest-passes</summary>
        [MenuItem("ShadowProtocol/Build Windows (Dev 측정용)")]
        public static void BuildWindowsDev() => Build("Builds/WindowsDev/GHOST-7.exe", BuildOptions.Development);

        [MenuItem("ShadowProtocol/Build Windows")]
        public static void BuildWindows() => Build(OutputPath, BuildOptions.None);

        static void Build(string path, BuildOptions buildOptions)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[ShadowProtocol] 플레이 모드에서는 빌드할 수 없습니다.");
                return;
            }
            PlayerSettings.productName = "GHOST-7"; // 창 제목. 저장 위치(persistentDataPath·PlayerPrefs)도 이 이름을 따른다
            PlayerSettings.enableFrameTimingStats = true; // AutoTest가 FrameTimingManager로 GPU 프레임 시간을 잰다(HDRP 부하 확인)
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ShadowProtocolSceneBuilder.ScenePath },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = buildOptions
            };
            // 2026-12-27: 구운 주인공 손 메시가 지금 ghost7.fbx 몸에서 나왔는지 먼저 본다(아니면 게임에 옛 몸이 나온다). 이전 빌드를 지우기 전에 멈춘다
            if (!ShadowProtocolHeroFingerprint.Gate(out string handWhy)) { Debug.LogError("[ShadowProtocol] Windows 빌드 멈춤: " + handWhy); return; }
            // 사용자 지시(2026-12-11): 빌드를 만들 때마다 그 이전 빌드는 지운다 → 출력 폴더를 통째로 비우고 새로 만든다(옛 이름 파일이 남지 않게)
            string outDir = System.IO.Path.GetDirectoryName(path);
            try
            {
                if (System.IO.Directory.Exists(outDir)) { System.IO.Directory.Delete(outDir, true); Debug.Log($"[ShadowProtocol] 이전 빌드 지움: {outDir}"); }
            }
            catch (System.Exception e) { Debug.LogWarning($"[ShadowProtocol] 이전 빌드를 다 지우지 못함(실행 중인 게임이 있는지 확인): {e.Message}"); }
            BuildReport report;
            ShadowProtocolHeroFingerprint.CheckedThisBuild = true;
            try { report = BuildPipeline.BuildPlayer(opts); }
            finally { ShadowProtocolHeroFingerprint.CheckedThisBuild = false; }
            var s = report.summary;
            string line = $"[ShadowProtocol] Windows 빌드 {s.result}: {s.outputPath}  크기 {s.totalSize / (1024f * 1024f):0.0}MB  오류 {s.totalErrors}  경고 {s.totalWarnings}  시간 {s.totalTime.TotalSeconds:0}s";
            if (s.result == BuildResult.Succeeded && (buildOptions & BuildOptions.Development) == 0)
                line += $"  디버그 경로 지움 {StripPdbPaths(path)}개";
            if (s.result == BuildResult.Succeeded) Debug.Log(line);
            else Debug.LogError(line);
        }

        /// <summary>
        /// 2026-12-11 보안 점검: 관리 DLL(Assembly-CSharp 등)의 디버그 디렉터리(CodeView "RSDS")에 컴파일한 PC의 PDB 절대 경로가
        /// 들어가(C:\Users\(Windows 사용자 이름)\...\Library\Bee\...\Assembly-CSharp.pdb) 배포한 게임에서 사용자 이름이 드러났다.
        /// 정식 빌드 뒤 그 경로를 파일 이름만 남기고 같은 길이로 0을 채운다(구조·크기는 그대로, 관리 DLL은 이 경로를 검사하지 않음).
        /// </summary>
        static int StripPdbPaths(string exePath)
        {
            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(exePath));
            string managed = System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(exePath) + "_Data", "Managed");
            if (!System.IO.Directory.Exists(managed)) return 0;
            int changed = 0;
            foreach (var file in System.IO.Directory.GetFiles(managed, "*.dll"))
            {
                byte[] b = System.IO.File.ReadAllBytes(file);
                bool dirty = false;
                for (int i = 0; i + 24 < b.Length; i++)
                {
                    if (b[i] != (byte)'R' || b[i + 1] != (byte)'S' || b[i + 2] != (byte)'D' || b[i + 3] != (byte)'S') continue;
                    int start = i + 24, end = start; // RSDS + GUID 16 + age 4 뒤가 0으로 끝나는 경로
                    while (end < b.Length && b[end] != 0 && end - start < 1024) end++;
                    if (end >= b.Length || end - start < 5) continue;
                    string pth = System.Text.Encoding.UTF8.GetString(b, start, end - start);
                    if (!pth.EndsWith(".pdb", System.StringComparison.OrdinalIgnoreCase)) continue;
                    int cut = System.Math.Max(pth.LastIndexOf('\\'), pth.LastIndexOf('/'));
                    if (cut < 0) continue;
                    byte[] name = System.Text.Encoding.UTF8.GetBytes(pth.Substring(cut + 1));
                    for (int k = start; k < end; k++) b[k] = 0;
                    System.Array.Copy(name, 0, b, start, name.Length);
                    dirty = true;
                }
                if (dirty) { System.IO.File.WriteAllBytes(file, b); changed++; }
            }
            return changed;
        }
    }
}

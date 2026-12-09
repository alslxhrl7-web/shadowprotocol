using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>메뉴 ShadowProtocol/Build Windows → Builds/Windows/ShadowProtocol.exe</summary>
    public static class ShadowProtocolBuild
    {
        public const string OutputPath = "Builds/Windows/ShadowProtocol.exe";

        /// <summary>렌더 단계별 GPU 시간 측정용 개발 빌드(Builds/WindowsDev, 정식 빌드와 분리). HDRP ProfilingSampler는 ENABLE_PROFILER(개발 빌드)에서만 시간을 잰다.
        /// 실행: ShadowProtocol.exe -autotest -autotest-seconds 5 -autotest-passes</summary>
        [MenuItem("ShadowProtocol/Build Windows (Dev 측정용)")]
        public static void BuildWindowsDev() => Build("Builds/WindowsDev/ShadowProtocol.exe", BuildOptions.Development);

        [MenuItem("ShadowProtocol/Build Windows")]
        public static void BuildWindows() => Build(OutputPath, BuildOptions.None);

        static void Build(string path, BuildOptions buildOptions)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[ShadowProtocol] 플레이 모드에서는 빌드할 수 없습니다.");
                return;
            }
            PlayerSettings.productName = "ShadowProtocol";
            PlayerSettings.enableFrameTimingStats = true; // AutoTest가 FrameTimingManager로 GPU 프레임 시간을 잰다(HDRP 부하 확인)
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ShadowProtocolSceneBuilder.ScenePath },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = buildOptions
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            string line = $"[ShadowProtocol] Windows 빌드 {s.result}: {s.outputPath}  크기 {s.totalSize / (1024f * 1024f):0.0}MB  오류 {s.totalErrors}  경고 {s.totalWarnings}  시간 {s.totalTime.TotalSeconds:0}s";
            if (s.result == BuildResult.Succeeded) Debug.Log(line);
            else Debug.LogError(line);
        }
    }
}

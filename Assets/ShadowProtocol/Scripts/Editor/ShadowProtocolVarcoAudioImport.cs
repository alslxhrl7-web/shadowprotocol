using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// Resources/VarcoAudio 아래 소리의 가져오기 설정(2026-12-11).
    /// 음악(music_*)은 길어서 스트리밍, 환경음 · 반복음(amb_*, alarm_*, bike_idle, laser_hum, drag_body)은 압축한 채 메모리에,
    /// 나머지 짧은 효과음은 풀어서 메모리에 둔다. 3D로 트는 효과음은 모노로 합친다.
    /// </summary>
    public class ShadowProtocolVarcoAudioImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.Contains("/Resources/VarcoAudio/")) return;
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            var imp = (AudioImporter)assetImporter;
            var s = imp.defaultSampleSettings;
            bool music = name.StartsWith("music_");
            bool loop = name.StartsWith("amb_") || name.StartsWith("alarm_") || name.StartsWith("bike_idle") || name.StartsWith("laser_hum") || name.StartsWith("drag_body");
            bool twoD = music || name.StartsWith("amb_") || name.StartsWith("alarm_") || name.StartsWith("ui_") || name.StartsWith("achievement")
                        || name.StartsWith("ghost_vision") || name.StartsWith("keypad_press") || name.StartsWith("paper_take") || name.StartsWith("bike_leave");
            imp.forceToMono = !twoD;
            imp.loadInBackground = music;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = music ? 0.55f : 0.7f;
            s.loadType = music ? AudioClipLoadType.Streaming : (loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad);
            s.preloadAudioData = !music;
            imp.defaultSampleSettings = s;
        }
    }
}

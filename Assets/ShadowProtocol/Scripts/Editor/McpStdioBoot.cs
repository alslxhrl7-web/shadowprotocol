using System.IO;
using System.Text;
using UnityEditor;

namespace ShadowProtocol.EditorTools
{
    /// <summary>MCP for Unity를 stdio 방식으로 연결한다(Claude 쪽 서버가 stdio). 편집기 전용, 실행판에는 들어가지 않는다.
    /// 서버(파이썬)가 상태 파일을 cp949로 읽어 한글 경로에서 실패하므로, 같은 내용을 한글 없이(\uXXXX) 한 벌 더 써 둔다</summary>
    [InitializeOnLoad]
    static class McpStdioBoot
    {
        static double nextMirror;
        const string MirrorName = "unity-mcp-status-sp7ascii.json";

        static McpStdioBoot()
        {
            if (UnityEngine.Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                try { MCPForUnity.Editor.McpCiBoot.StartStdioForCi(); }
                catch (System.Exception e) { UnityEngine.Debug.LogWarning("[McpStdioBoot] " + e.Message); }
            };
            EditorApplication.update += Mirror;
        }

        static void Mirror()
        {
            if (EditorApplication.timeSinceStartup < nextMirror) return;
            nextMirror = EditorApplication.timeSinceStartup + 2.0;
            try
            {
                string dir = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".unity-mcp");
                if (!Directory.Exists(dir)) return;
                string me = UnityEngine.Application.dataPath.Replace('\\', '/');
                foreach (var f in Directory.GetFiles(dir, "unity-mcp-status-*.json"))
                {
                    if (Path.GetFileName(f) == MirrorName) continue;
                    string text = File.ReadAllText(f, Encoding.UTF8);
                    if (!text.Contains(me)) continue; // 이 프로젝트의 상태 파일만
                    var sb = new StringBuilder(text.Length + 32);
                    foreach (char c in text)
                        if (c < 128) sb.Append(c); else sb.Append("\\u").Append(((int)c).ToString("x4"));
                    string dst = Path.Combine(dir, MirrorName), tmp = dst + ".tmp";
                    File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(tmp, dst);
                    break;
                }
            }
            catch { /* 다음 차례에 다시 */ }
        }
    }
}

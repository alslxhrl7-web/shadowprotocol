using System.IO;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 편집기 플레이 중 0.5초마다 주인공 위치·방향, 카메라 방향, 자세를 Captures/cmd/where.txt 한 줄로 덮어쓴다(편집기 전용).
    /// 2026-12-14 직접 플레이(WASD)에서 작은 지도만으로는 위치·카메라 방향을 알기 어려워 길을 잃었다.
    /// </summary>
    [InitializeOnLoad]
    public static class ShadowProtocolWhereLog
    {
        const string PathOut = "Captures/cmd/where.txt";
        static double next;

        static ShadowProtocolWhereLog()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 0.5;
            var pc = Object.FindAnyObjectByType<PlayerController>();
            if (pc == null) return;
            var cam = Camera.main;
            Vector3 p = pc.transform.position;
            var cc = pc.GetComponent<CharacterController>();
            string line = $"t {Time.time:0.0} 위치 ({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) 몸 {pc.transform.eulerAngles.y:0} " +
                          $"카메라 {(cam != null ? cam.transform.eulerAngles.y.ToString("0") : "-")} 속도 {pc.PlanarVelocity.magnitude:0.00} " +
                          $"땅 {(cc != null && cc.isGrounded ? 1 : 0)}";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOut));
                File.WriteAllText(PathOut, line + "\n");
                File.AppendAllText("Captures/cmd/where_log.txt", line + "\n");
            }
            catch (IOException) { }
        }
    }
}

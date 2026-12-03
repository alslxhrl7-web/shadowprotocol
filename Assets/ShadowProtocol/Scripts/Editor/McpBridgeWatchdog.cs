using System;
using System.Net.Sockets;
using MCPForUnity.Editor.Services;
using MCPForUnity.Editor.Services.Transport;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// MCP for Unity 연결 감시(2026-12-03). 원인: MCP 서버(localhost:8080)는 먼저 켜진 Unity 에디터가 띄우는데,
    /// 그 에디터를 닫으면 서버가 같이 꺼진다. 그사이 이 에디터가 스크립트를 다시 컴파일(도메인 리로드)하면
    /// 플러그인의 "리로드 뒤 재개"가 실패하고, 그 뒤로는 창에서 연결 버튼을 누를 때까지 다시 붙지 않는다.
    /// → 20초마다: 에디터가 끊겨 있고 서버 포트가 열려 있으면 연결 버튼과 같은 함수(TransportManager.StartAsync)를 부른다.
    /// 끄기: 메뉴 ShadowProtocol/MCP 자동 재연결 (체크 해제).
    /// </summary>
    [InitializeOnLoad]
    static class McpBridgeWatchdog
    {
        const string PrefKey = "ShadowProtocol.McpBridgeWatchdog.Enabled";
        const string MenuPath = "ShadowProtocol/MCP 자동 재연결";
        const int Port = 8080;
        const double Interval = 20.0;
        static double next;
        static bool busy;

        static McpBridgeWatchdog()
        {
            if (Application.isBatchMode) return;
            next = EditorApplication.timeSinceStartup + 3.0; // 리로드 직후 잠깐 기다렸다가
            EditorApplication.update += Tick;
        }

        static bool Enabled => EditorPrefs.GetBool(PrefKey, true);

        [MenuItem(MenuPath)]
        static void Toggle() => EditorPrefs.SetBool(PrefKey, !Enabled);

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate() { Menu.SetChecked(MenuPath, Enabled); return true; }

        static async void Tick()
        {
            if (busy || EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + Interval;
            if (!Enabled || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            busy = true;
            try
            {
                var tm = MCPServiceLocator.TransportManager;
                if (tm == null || tm.IsRunning(TransportMode.Http)) return;
                if (!PortOpen(Port)) return;
                bool ok = await tm.StartAsync(TransportMode.Http);
                Debug.Log(ok
                    ? $"[ShadowProtocol] MCP 연결 감시: 끊겨 있던 에디터를 localhost:{Port} 서버에 다시 연결했습니다."
                    : $"[ShadowProtocol] MCP 연결 감시: 다시 연결 실패({tm.GetState(TransportMode.Http)?.Error}). {Interval:0}초 뒤 다시 시도.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ShadowProtocol] MCP 연결 감시 오류: " + e.Message);
            }
            finally
            {
                busy = false;
            }
        }

        static bool PortOpen(int port)
        {
            try
            {
                using (var c = new TcpClient())
                {
                    var t = c.ConnectAsync("127.0.0.1", port);
                    return t.Wait(300) && c.Connected;
                }
            }
            catch { return false; }
        }
    }
}

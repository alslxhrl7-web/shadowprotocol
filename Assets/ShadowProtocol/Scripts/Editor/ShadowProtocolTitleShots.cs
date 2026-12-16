using System.IO;
using System.Reflection;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 시작 화면 사진(2026-12-16): 타이틀 화면의 궤도 카메라가 한 바퀴 도는 동안 보이는 것을 메뉴째 12장 찍는다(Captures/title/).
    /// 편집기 창이 뒤에 있으면 게임 시간이 거의 흐르지 않으므로 궤도 각을 직접 30°씩 돌리고 몇 프레임 넘긴 뒤 찍는다.
    /// </summary>
    public static class ShadowProtocolTitleShots
    {
        public static string Report = "";
        static int shot, frames;
        static string dir;
        const int Shots = 10, SettleFrames = 24;

        public static void Begin()
        {
            Report = ""; shot = 0; frames = 0;
            dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "title");
            Directory.CreateDirectory(dir);
        }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            if (!UnityEditor.EditorApplication.isPaused) UnityEditor.EditorApplication.isPaused = true;
            UnityEditor.EditorApplication.Step();
            var cam = Object.FindAnyObjectByType<ThirdPersonCamera>();
            var gm = GameManager.Instance;
            if (cam == null || gm == null) { Report += "카메라·게임 관리자 없음\n"; return false; }
            if (shot == 0 && frames == 0) Report += $"흐름 {gm.Flow}\n";
            if (gm.Flow != GameManager.FlowState.Title) { Report += $"타이틀 화면이 아님({gm.Flow})\n"; return false; }

            // 장면 다섯 개 × 두 순간(25%·80%)
            int scene = shot / 2; float u = shot % 2 == 0 ? 0.25f : 0.8f;
            float ang = scene * ThirdPersonCamera.TitleShotSeconds + u * ThirdPersonCamera.TitleShotSeconds;
            cam.titleClock = ang;
            frames++;
            if (frames < SettleFrames) return true;
            string file = Path.Combine(dir, $"title_{shot:00}_s{scene}_{(int)(u * 100):00}.png");
            ShadowProtocolNoteShot.Grab(file);
            Report += $"찍음 {Path.GetFileName(file)} 카메라 {cam.transform.position}\n";
            shot++; frames = 0;
            return shot < Shots;
        }
    }
}

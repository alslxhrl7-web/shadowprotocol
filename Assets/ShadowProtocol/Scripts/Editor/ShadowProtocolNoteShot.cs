using System.IO;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 쪽지 카드 확인 사진(2026-12-14): 플레이 중 쪽지를 읽고 화면 전체(UI 포함)를 찍는다 → Captures/note_card_*.png
    /// 1) 파랑 쪽지 읽기 → 0.9초 뒤(카드가 들어온 뒤) 찍기  2) 같은 쪽지 다시 읽기(조각 수 그대로인지) → 찍기  3) 카드가 사라진 뒤 찍기
    /// </summary>
    public static class ShadowProtocolNoteShot
    {
        static float t0; static int stage; static bool unpaused; public static string Report = "";
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures");

        /// <summary>
        /// 화면(UI 포함)을 직접 그려 저장한다. 편집기가 뒤에 있으면 게임 창이 그려지지 않아 ScreenCapture가 플레이 중에 처리되지 않았다
        /// → 게임 카메라를 1920×1080 렌더 텍스처로 그리고, 화면 덮개(Overlay) 캔버스를 그동안만 그 카메라용(ScreenSpaceCamera)으로 바꿔 함께 그린다.
        /// </summary>
        public static void Grab(string file, int scale = 1) // scale 2 = 두 배 크기(가까이 찍은 사진의 계단 줄이기: 게임의 시간 누적 계단 제거는 이 사진에 안 걸린다)
        {
            var cam = Camera.main;
            if (cam == null) { Report += "카메라 없음\n"; return; }
            int W = 1920 * scale, H = 1080 * scale;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var changed = new System.Collections.Generic.List<Canvas>();
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && c.isActiveAndEnabled) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; changed.Add(c); }
            var prevT = cam.targetTexture;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            for (int k = 0; k < 3; k++) cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = prevT;
            foreach (var c in changed) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
            File.WriteAllBytes(Path.Combine(Dir, file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt);
        }

        static int pauseFrames;
        public static void Begin() { t0 = -1f; stage = 0; Report = ""; unpaused = false; }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            // 편집기 창이 뒤에 있으면 게임 루프가 거의 돌지 않는다 → 다른 시험 도구(HumanProbe)처럼 일시정지해 두고 한 프레임씩 직접 넘긴다
            if (!UnityEditor.EditorApplication.isPaused) UnityEditor.EditorApplication.isPaused = true;
            UnityEditor.EditorApplication.Step();
            var gm = GameManager.Instance;
            if (gm != null && stage < 8 && gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return true; } // 8단계는 일부러 일시정지
            if (t0 < 0f) { t0 = Time.time; return true; }
            float e = Time.time - t0; // 게임 시간(편집기가 뒤에 있으면 프레임이 느려 실제 시간으로 재면 UI가 바뀌기 전에 찍혔다)
            CodeNote Note(int c) { foreach (var n in Object.FindObjectsByType<CodeNote>()) if (n.color == c) return n; return null; }
            if (stage == 0 && e > 2f) { stage = 1; var n = Note(1); if (n != null) n.Read(); Report += "파랑 읽음\n"; }
            else if (stage == 1 && e > 2.9f) { stage = 2; Grab("note_card_1.png"); }
            else if (stage == 2 && e > 5.0f) { stage = 3; var n = Note(3); if (n != null) n.Read(); Report += "노랑 읽음\n"; }
            else if (stage == 3 && e > 5.9f) { stage = 4; Grab("note_card_2.png"); }
            else if (stage == 4 && e > 7.0f) { stage = 5; var n = Note(1); if (n != null) n.Read(); Report += "파랑 다시 읽음 조각 " + PuzzleState.NotesRead.Count + "\n"; }
            else if (stage == 5 && e > 7.9f) { stage = 6; Grab("note_card_3.png"); }
            else if (stage == 6 && e > 14f) { stage = 7; Grab("note_card_4_gone.png"); }
            else if (stage == 7 && e > 15f) { stage = 8; pauseFrames = 0; gm.Pause(); Report += "일시정지(Esc 메뉴) 띄움\n"; }
            else if (stage == 8 && ++pauseFrames > 8) // 일시정지 중엔 게임 시간이 멈추므로 프레임으로 센다
            {
                Grab("pause_menu.png"); Report += "흐름 " + gm.Flow + "\n"; gm.Resume();
                Report += "사진 5장 Captures/note_card_*.png, pause_menu.png\n"; UnityEditor.EditorApplication.isPaused = false; return false;
            }
            return true;
        }
    }
}

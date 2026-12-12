using System.IO;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-12 웅크려 걷기 확인 영상(사용자 "영상으로 웅크려 걷는 거 보여줘"). Playtest "웅크려 영상" 시험이 쓴다.
    /// 사람처럼 조작 시험(ShadowProtocolHumanProbe.RunCrouch)을 1/30초씩 정확히 진행하며(Time.captureFramerate = 30 → 영상이 1배속)
    /// 주인공 앞옆 3/4에서 따라가는 카메라로 매 프레임 Captures/crouch_video/f_00000.jpg를 남긴다. mp4로 묶는 일은 밖에서 ffmpeg로.
    /// </summary>
    public static class ShadowProtocolCrouchVideo
    {
        public static bool Done { get; private set; }
        static Camera cam;
        static RenderTexture rt;
        static Texture2D tex;
        static string dir;
        static int frames, maxFrames;
        static float yawS, yawV;
        static bool hasYaw;
        const int W = 1280, H = 720;

        public static void Begin(float seconds = 24f)
        {
            Done = false; frames = 0; hasYaw = false;
            maxFrames = Mathf.RoundToInt(seconds * 30f);
            Time.captureFramerate = 30;
            dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "crouch_video");
            if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "f_*.jpg")) File.Delete(f);
            Directory.CreateDirectory(dir);
            var go = new GameObject("CrouchVideoCam");
            cam = go.AddComponent<Camera>();
            cam.fieldOfView = 38f; cam.nearClipPlane = 0.05f;
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.enabled = false;
            tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            ShadowProtocolHumanProbe.BeforeStep = Capture;
        }

        static void Capture()
        {
            if (Done || cam == null) return;
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return;
            Transform t = player.transform;
            // 몸 방향을 부드럽게 따라가 앞옆 115°(왼쪽 앞)에서 본다: 다리 굽힘과 무릎 방향이 함께 보이는 각도
            float yaw = t.eulerAngles.y;
            if (!hasYaw) { yawS = yaw; hasYaw = true; }
            yawS = Mathf.SmoothDampAngle(yawS, yaw, ref yawV, 0.6f, Mathf.Infinity, 1f / 30f);
            Vector3 aim = t.position + Vector3.up * 0.7f;
            cam.transform.position = aim + Quaternion.Euler(0f, yawS - 115f, 0f) * Vector3.forward * 3.4f + Vector3.up * 0.45f;
            cam.transform.LookAt(aim);
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(dir, $"f_{frames:00000}.jpg"), tex.EncodeToJPG(92));
            if (++frames >= maxFrames) Done = true;
        }

        public static string Stop()
        {
            ShadowProtocolHumanProbe.BeforeStep = null;
            Time.captureFramerate = 0;
            if (cam != null) Object.DestroyImmediate(cam.gameObject);
            if (rt != null) Object.DestroyImmediate(rt);
            if (tex != null) Object.DestroyImmediate(tex);
            Done = true;
            return $"[웅크려 영상] {frames}프레임(30fps, {frames / 30f:0.0}초) → {dir}";
        }
    }
}

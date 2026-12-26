using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 시험 사진(봇 · 결말 · 쪽지)을 게임 화면과 같게 찍는다(2026-12-21).
    /// 예전에는 찍는 동안만 화면 글 캔버스를 카메라 안(ScreenSpaceCamera)으로 옮겨 함께 그렸다. 그러면 장면의 번짐 빛(bloom) ·
    /// 밝기 보정이 글자에도 덮여, 실제 게임(글은 맨 위에 그대로)과 달리 결말 뉴스 띠의 글자가 지워져 보였다.
    /// 이제 장면을 먼저 찍고, 화면 글만 후처리를 끈 임시 카메라로 검은 바탕 · 흰 바탕에 한 번씩 그려
    /// 두 결과의 차이로 투명도를 구한 뒤 장면 위에 얹는다.
    /// </summary>
    public static class UiShot
    {
        const int TempLayer = 31;
        /// <summary>시험이 평소 화면을 가볍게 그리는 동안에도 사진은 제대로 그리게 한다(찍기 직전 true, 찍은 뒤 false)</summary>
        public static System.Action<Camera, bool> Prep;

        public static Texture2D Capture(Camera cam, int w, int h, int renders = 2)
        {
            Prep?.Invoke(cam, true); var scene = Render(cam, w, h, renders); Prep?.Invoke(cam, false);
            var canvases = new List<Canvas>();
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && c.isActiveAndEnabled) canvases.Add(c);
            if (canvases.Count == 0) return scene;

            var go = new GameObject("UiShotCam");
            go.transform.position = new Vector3(0f, -5000f, 0f);
            var uc = go.AddComponent<Camera>();
            uc.enabled = false; uc.cullingMask = 1 << TempLayer; uc.nearClipPlane = 0.1f; uc.farClipPlane = 10f;
            uc.fieldOfView = cam.fieldOfView; uc.aspect = w / (float)h;
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hd.volumeLayerMask = 0;
            hd.customRenderingSettings = true;
            foreach (var f in new[] { FrameSettingsField.Postprocess, FrameSettingsField.ShadowMaps, FrameSettingsField.Volumetrics, FrameSettingsField.AtmosphericScattering })
            {
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
            }

            var layers = new List<(Transform, int)>();
            foreach (var c in canvases)
            {
                foreach (var t in c.GetComponentsInChildren<Transform>(true)) { layers.Add((t, t.gameObject.layer)); t.gameObject.layer = TempLayer; }
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = uc; c.planeDistance = 1f;
            }
            Canvas.ForceUpdateCanvases();
            Texture2D black = null, white = null;
            try
            {
                hd.backgroundColorHDR = Color.black; black = Render(uc, w, h, renders);
                hd.backgroundColorHDR = Color.white; white = Render(uc, w, h, renders);
            }
            finally
            {
                foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
                foreach (var (t, l) in layers) if (t != null) t.gameObject.layer = l;
                Object.DestroyImmediate(go);
            }

            var s = scene.GetPixels32(); var b = black.GetPixels32(); var wh = white.GetPixels32();
            for (int i = 0; i < s.Length; i++)
            {
                // 검은 바탕 = 글색 × a, 흰 바탕 = 글색 × a + (1 − a) → a = 1 − (흰 − 검), 결과 = 장면 × (1 − a) + 검은 바탕 값
                int inv = ((wh[i].r - b[i].r) + (wh[i].g - b[i].g) + (wh[i].b - b[i].b)) / 3;
                inv = Mathf.Clamp(inv, 0, 255);
                s[i] = new Color32((byte)Mathf.Min(255, b[i].r + s[i].r * inv / 255), (byte)Mathf.Min(255, b[i].g + s[i].g * inv / 255), (byte)Mathf.Min(255, b[i].b + s[i].b * inv / 255), 255);
            }
            scene.SetPixels32(s); scene.Apply();
            Object.DestroyImmediate(black); Object.DestroyImmediate(white);
            return scene;
        }

        static Texture2D Render(Camera cam, int w, int h, int renders)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevT = cam.targetTexture; cam.targetTexture = rt;
            for (int k = 0; k < renders; k++) cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = prevT;
            Object.DestroyImmediate(rt);
            return tex;
        }
    }
}

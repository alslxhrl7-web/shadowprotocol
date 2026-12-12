using System.IO;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 플레이 중(탐침으로 멈춘 상태) 플레이어를 앞·옆·뒤에서 임시 카메라로 찍어 Captures/에 저장한다(자세 확인용).
    /// 사용: ShadowProtocolPoseShot.Take("p22_walk") → Captures/p22_walk_front.png, _side.png, _back.png
    /// </summary>
    public static class ShadowProtocolPoseShot
    {
        public static string Take(string name, float dist = 2.6f, int size = 512, float aimH = 0.95f)
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return "플레이어 없음";
            Transform t = player.transform;
            Vector3 aim = t.position + Vector3.up * aimH;
            var go = new GameObject("PoseShotCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.05f;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures");
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            string res = "";
            foreach (var (view, offset) in new[] { ("front", t.forward), ("side", t.right), ("back", -t.forward) })
            {
                go.transform.position = aim + offset * dist + Vector3.up * 0.15f;
                go.transform.LookAt(aim);
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                string p = Path.Combine(dir, $"{name}_{view}.png");
                File.WriteAllBytes(p, tex.EncodeToPNG());
                res += p + "\n";
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            return res;
        }
    }
}

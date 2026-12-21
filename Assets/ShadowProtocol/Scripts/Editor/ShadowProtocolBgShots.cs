using System.Globalization;
using System.IO;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 사진(2026-12-15 배경 교체 확인용): Captures/cmd/bgshots.txt 의 줄마다
    /// "이름 x y z 보는점x 보는점y 보는점z [화각]" 자리에서 게임 조명 그대로 한 장씩 찍어 Captures/bgshots/ 에 남긴다.
    /// 줄이 없으면 기본 자리(야드 · 지붕 · 부두 · 홀 · 서버실 · 사무동)를 쓴다.
    /// </summary>
    public static class ShadowProtocolBgShots
    {
        static readonly string[] Defaults =
        {
            "yard_door -30 1.7 -7 -16 2.4 -1 55",
            "yard_wide -46 4 -22 -16 4 0 60",
            "aerial -48 30 -38 0 0 4 55",
            "pier_quay -56.5 1.7 -8 -60 0.3 10 55",
            "pier_farbank -57 2.2 6 -101 0.5 14 55",
            "hall_roof -10 1.7 -9 4 6 6 65",
            "hall_catwalk -5 1.7 -3 -13 3 -10 60",
            "hall_doors -3.3 1.6 8.5 -3.3 1.3 14.25 60",
            "server_door 7.5 1.6 6 10 1.3 11.5 55",
            "server_room 7 1.7 13.5 14 1.2 18.5 65",
            "annex_corr -12 1.6 17 4 1.5 17 60",
        };

        public static string Run(int w = 1280, int h = 720, bool noGI = false)
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(root, "Captures", noGI ? "bgshots_nogi" : "bgshots"); // 2026-12-16 noGI: 화면 간접광(SSGI)만 끈 비교
            Directory.CreateDirectory(dir);
            // 2026-12-21: 18장을 한 번에 찍으면 2분 넘게 편집기가 바빠 감시 장치가 멈춤으로 보고 껐다 → cmd/bgshots_part.txt "시작 끝"이 있으면 그 범위만(앞 사진은 지우지 않음)
            int from = 0, to = int.MaxValue;
            string partFile = Path.Combine(root, "Captures", "cmd", "bgshots_part.txt");
            if (File.Exists(partFile)) { var pp = File.ReadAllText(partFile).Split(new[] { ' ', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries); from = int.Parse(pp[0]); to = int.Parse(pp[1]); }
            if (from == 0) foreach (var f in Directory.GetFiles(dir, "*.jpg")) File.Delete(f);
            string list = Path.Combine(root, "Captures", "cmd", "bgshots.txt");
            string[] lines = File.Exists(list) ? File.ReadAllLines(list) : Defaults;
            if (lines.Length == 0) lines = Defaults;

            GameObject vgo = null;
            if (noGI)
            {
                vgo = new GameObject("NoSSGI_Bg");
                var vol = vgo.AddComponent<UnityEngine.Rendering.Volume>(); vol.isGlobal = true; vol.priority = 1000f;
                var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                prof.Add<UnityEngine.Rendering.HighDefinition.GlobalIllumination>(true).enable.Override(false);
                vol.sharedProfile = prof;
            }
            var go = new GameObject("BgShotCam");
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var sb = new System.Text.StringBuilder();
            int n = 0, valid = 0;
            foreach (var raw in lines)
            {
                var p = raw.Trim().Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 7 || p[0].StartsWith("#")) continue;
                int vi = valid++; if (vi < from || vi >= to) continue; n = vi;
                float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                go.transform.position = new Vector3(F(1), F(2), F(3));
                go.transform.LookAt(new Vector3(F(4), F(5), F(6)));
                cam.fieldOfView = p.Length > 7 ? F(7) : 55f;
                for (int k = 0; k < 6; k++) cam.Render(); // 노출 맞추기
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, $"{n:00}_{p[0]}.jpg"), tex.EncodeToJPG(88));
                sb.AppendLine($"{n:00} {p[0]} 자리 {go.transform.position} 보는 곳 ({p[4]}, {p[5]}, {p[6]})");
                n++;
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            if (vgo != null) Object.DestroyImmediate(vgo);
            File.WriteAllText(Path.Combine(dir, "list.txt"), sb.ToString());
            if (File.Exists(Path.Combine(root, "Captures", "cmd", "pickray.txt"))) { try { ShadowProtocolPickRay.Run(); } catch (System.Exception e) { sb.AppendLine("광선 찾기 실패: " + e.Message); } } // 2026-12-21 실행 중 생긴 물체까지 찾기
            return $"배경 사진 {n}장(Captures/bgshots/)\n" + sb;
        }
    }
}

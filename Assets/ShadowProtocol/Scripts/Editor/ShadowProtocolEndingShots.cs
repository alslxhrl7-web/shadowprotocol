using System.IO;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 결말 장면 사진(2026-12-15): 결말 4종(유령 · 피의 밤 × 마더 · 공개)을 차례로 재생하며 약 2.5초마다 사진을 남긴다 → Captures/endings/
    ///   <이름>_<번호>_c<컷>_t<초>.jpg     게임 카메라 화면만(ShadowProtocolCombatShots 방식, 1280×720)
    ///   <이름>_<번호>_c<컷>_t<초>_ui.jpg  검은 띠 · 자막 · 뉴스 띠까지(ShadowProtocolNoteShot.Grab 방식, 1920×1080)
    /// 컷 · 자막 기록은 Captures/endings/log.txt 와 플레이 시험 보고서에 남는다.
    /// 돌리는 법: 띄워 둔 편집기에서 Captures/cmd/command.txt 에 「playtest 결말 장면 사진」 한 줄.
    /// 편집기 창이 뒤에 있어도 돌도록 일시정지해 두고 한 프레임씩 넘긴다(쪽지 카드 사진과 같은 방식).
    /// </summary>
    public static class ShadowProtocolEndingShots
    {
        struct Variant { public string name; public int ending, kills, kos; }
        // 죽인 수 · 기절시킨 수를 달리해 바뀌는 줄(뉴스 「경비 N명 피살」, 아르고스 「기절 M명」, 들것 개수)을 함께 본다
        static readonly Variant[] Variants =
        {
            new Variant { name = "1_ghost_mother", ending = 1, kills = 0, kos = 2 },
            new Variant { name = "2_ghost_public", ending = 2, kills = 0, kos = 0 },
            new Variant { name = "3_blood_mother", ending = 1, kills = 1, kos = 1 },
            new Variant { name = "4_blood_public", ending = 2, kills = 4, kos = 0 },
        };

        public static float Interval = 2.5f;
        public static string Report = "";
        static int vi, shots, total, warm;
        static float nextAt;
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "endings");

        public static void Begin()
        {
            vi = -1; shots = 0; total = 0; warm = 0; Report = ""; probedVariant = -1;
            Directory.CreateDirectory(Dir);
            foreach (var f in Directory.GetFiles(Dir, "*.jpg")) File.Delete(f);
            File.WriteAllText(Path.Combine(Dir, "log.txt"), "");
        }

        /// <summary>플레이 시험의 「도는 중」 판정: 아직 할 일이 남았으면 true</summary>
        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            EditorApplication.Step();
            var gm = GameManager.Instance;
            if (gm == null) return true;
            if (gm.Flow != GameManager.FlowState.Playing && !EndingCinematics.Playing) { gm.StartMission(); return true; }
            if (++warm < 20) return true; // 플레이 시작 직후 화면이 자리 잡을 때까지

            if (!EndingCinematics.Playing)
            {
                if (vi >= 0) CloseVariant();
                vi++;
                if (vi >= Variants.Length)
                {
                    Report += $"사진 모두 {total}장 → Captures/endings/\n";
                    EditorApplication.isPaused = false;
                    return false;
                }
                var v = Variants[vi];
                KillLedger.Reset();
                for (int i = 0; i < v.kills; i++) KillLedger.Kill();
                for (int i = 0; i < v.kos; i++) KillLedger.KnockOut();
                shots = 0; nextAt = 1.5f;
                if (!EndingCinematics.Play(v.ending, null, true)) Report += $"{v.name}: 재생 실패(카메라 없음?)\n";
                return true;
            }

            // 화면이 어두운 순간(컷 사이 검은 막)은 건너뛴다. 제목 컷은 검은 바탕에 글이라 그대로 찍는다
            bool title = EndingCinematics.CutName == "제목";
            // 2026-12-21 판단 보류 확인: 병원 긴 의자에 앉은 가족 둘이 서로 겹치는지 재고, 위 · 네 옆에서 찍는다(결말마다 한 번)
            if (EndingCinematics.CutName.StartsWith("병원 복도(문") && probedVariant != vi && EndingCinematics.FadeAlpha < 0.35f)
            {
                probedVariant = vi;
                var fa = GameObject.Find("Person0"); var fb = GameObject.Find("Person1");
                ShadowProtocolHoldProbe.Log(ShadowProtocolHoldProbe.Overlap(Variants[vi].name + " 가족", fa ? fa.transform : null, fb ? fb.transform : null));
                ShadowProtocolHoldProbe.Log(ShadowProtocolHoldProbe.Overlap(Variants[vi].name + " 가족 반대로", fb ? fb.transform : null, fa ? fa.transform : null));
                if (fa && fb) ShadowProtocolHoldProbe.Log(Variants[vi].name + " 사진: " + ShadowProtocolHoldProbe.Shots("bench_" + Variants[vi].name, (fa.transform.position + fb.transform.position) * 0.5f + Vector3.up * 0.6f, 1.8f, 0.2f));
            }
            if (EndingCinematics.Clock >= nextAt && (title || EndingCinematics.FadeAlpha < 0.35f))
            {
                string stem = $"{Variants[vi].name}_{shots:00}_c{EndingCinematics.CutIndex}_t{EndingCinematics.Clock:00.0}";
                if (!title) { ShootCamera(Path.Combine(Dir, stem + ".jpg")); total++; }
                ShootWithUi(Path.Combine(Dir, stem + "_ui.jpg")); total++;
                shots++;
                nextAt = EndingCinematics.Clock + Interval;
            }
            return true;
        }

        static void CloseVariant()
        {
            var v = Variants[vi];
            string block = $"===== {v.name} (선택 {v.ending}, 죽임 {v.kills}, 기절 {v.kos}) — 사진 {shots}번 =====\n{EndingCinematics.Log}\n";
            File.AppendAllText(Path.Combine(Dir, "log.txt"), block);
            Report += block;
        }

        /// <summary>게임 카메라 화면만(UI 없음)</summary>
        static int probedVariant = -1;

        static void ShootCamera(string path)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Save(cam, path, 1280, 720, 1);
        }

        /// <summary>화면 덮개(검은 띠 · 자막 · 뉴스 띠)까지: 덮개 캔버스를 찍는 동안만 카메라용으로 바꿔 함께 그린다</summary>
        static void ShootWithUi(string path)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var tex = ShadowProtocol.UiShot.Capture(cam, 1920, 1080, 3); // 화면 글은 후처리 없이 얹는다(게임 화면과 같게, 2026-12-21)
            File.WriteAllBytes(path, tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex);
        }

        static void Save(Camera cam, string path, int w, int h, int renders)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevT = cam.targetTexture;
            cam.targetTexture = rt;
            for (int k = 0; k < renders; k++) cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = prevT;
            File.WriteAllBytes(path, tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
        }
    }
}

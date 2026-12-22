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
        static int vi, shots, total, warm, cutSeen;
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
                shots = 0; nextAt = 1.5f; cutSeen = 0;
                PutHeroAtBike(gm);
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
            if (EndingCinematics.CutIndex != cutSeen) { cutSeen = EndingCinematics.CutIndex; nextAt = EndingCinematics.Clock + 1.3f; } // 2초짜리 가까운 컷도 빠지지 않게(2026-12-22)
            if (EndingCinematics.Clock >= nextAt && (title || EndingCinematics.FadeAlpha < 0.35f))
            {
                HandShots(Variants[vi].name);
                string stem = $"{Variants[vi].name}_{shots:00}_c{EndingCinematics.CutIndex}_t{EndingCinematics.Clock:00.0}";
                if (!title) { ShootCamera(Path.Combine(Dir, stem + ".jpg")); total++; }
                ShootWithUi(Path.Combine(Dir, stem + "_ui.jpg")); total++;
                shots++;
                nextAt = EndingCinematics.Clock + Interval;
            }
            return true;
        }

        /// <summary>물건 쥔 손 컷(기록 봉투 · 들것)은 다른 각도에서도 찍고 손목 둘레를 잰다(2026-12-22, Captures/hands/)</summary>
        static void HandShots(string variant)
        {
            string cut = EndingCinematics.CutName;
            if (cut == "기록을 든 손")
            {
                var h = Object.FindAnyObjectByType<EndingHeroPose>(); if (h == null) return;
                Vector3 k = h.Knuckle, f = h.Forward, r = Vector3.Cross(Vector3.up, f);
                ShadowProtocolHumanProbe.HandShot(variant + "_rec_side", k + r * 0.5f + f * 0.05f + Vector3.up * 0.08f, k); ShadowProtocolHumanProbe.HandShot(variant + "_rec_top", k - f * 0.05f + r * 0.12f + Vector3.up * 0.55f, k);
                ShadowProtocolHumanProbe.HandShot(variant + "_rec_low", k - r * 0.3f + f * 0.4f - Vector3.up * 0.25f, k);
                Report += $"{variant} 기록 든 손: {ShadowProtocolHumanProbe.ArmGirth(h.transform)}\n";
            }
            else if (cut == "들것을 쥔 손")
            {
                // 화면 가운데에서 가장 가까운 사람의 오른손
                Transform hand = null; float best = 9f; var cam = Camera.main.transform;
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    if (t.name.EndsWith("RightHand") && Vector3.Dot(t.position - cam.position, cam.forward) > 0f && (t.position - cam.position).magnitude < best) { best = (t.position - cam.position).magnitude; hand = t; }
                if (hand == null) return;
                Transform root = hand; while (root.parent != null && root.GetComponentInChildren<SkinnedMeshRenderer>() == null) root = root.parent;
                Vector3 k = hand.position, f = root.forward; f.y = 0f; f.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, f);
                ShadowProtocolHumanProbe.HandShot(variant + "_str_side", k + r * 0.55f - Vector3.up * 0.03f, k + f * 0.05f); ShadowProtocolHumanProbe.HandShot(variant + "_str_front", k + f * 0.6f + r * 0.1f + Vector3.up * 0.25f, k - r * 0.1f, 40f);
                Report += $"{variant} 들것 쥔 손: {ShadowProtocolHumanProbe.ArmGirth(root)}\n";
            }
        }

        /// <summary>
        /// 결말은 주인공이 오토바이 옆에 닿아야 나온다 → 사진에서도 그 자리에 세운다(2026-12-22, 전에는 시작 자리에 있어 첫 컷에 주인공이 없을 때가 있었다).
        /// 사진 판은 놀이가 끝나지 않은 채라 경비가 쫓아와 때린다 → 경비를 멈춰 둔다.
        /// </summary>
        static void PutHeroAtBike(GameManager gm)
        {
            foreach (var g in Object.FindObjectsByType<GuardAI>(FindObjectsSortMode.None)) g.enabled = false;
            if (gm.player == null) return;
            var cc = gm.player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            gm.player.transform.position = new Vector3(-56.5f, 0.02f, -13f);
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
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
            var tex = CaptureSharp(cam);
            File.WriteAllBytes(path, tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex);
        }

        /// <summary>
        /// 1920×1080 사진에 맞는 크기로 글자를 다시 새긴 뒤 찍는다(2026-12-22). 화면 글은 게임 창 크기(최소화된 편집기는 905×408)로 새겨 둔 글자를 늘려 찍어서
        /// 사진에서만 흐릿했다 → 찍는 동안 캔버스 배율을 1로 두고 글자를 다시 만든다.
        /// </summary>
        public static Texture2D CaptureSharp(Camera cam)
        {
            var on = new System.Collections.Generic.List<UnityEngine.UI.CanvasScaler>();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                var s = c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay ? c.GetComponent<UnityEngine.UI.CanvasScaler>() : null;
                if (s == null || !s.enabled) continue;
                s.enabled = false; c.scaleFactor = 1f; on.Add(s);
                foreach (var g in c.GetComponentsInChildren<UnityEngine.UI.Text>()) g.SetAllDirty();
            }
            var tex = ShadowProtocol.UiShot.Capture(cam, 1920, 1080, 3); // 화면 글은 후처리 없이 얹는다(게임 화면과 같게, 2026-12-21)
            foreach (var s in on)
            {
                s.enabled = true;
                foreach (var g in s.GetComponentsInChildren<UnityEngine.UI.Text>()) g.SetAllDirty();
            }
            return tex;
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

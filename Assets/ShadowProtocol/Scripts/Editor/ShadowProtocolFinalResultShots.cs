using System.IO;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 화면 안내 사진 시험(2026-12-22) → Captures/final_result/ (1920×1080, 화면 글자까지)
    ///   「마지막 밤 결과 사진」: 셋째 밤을 시작해 쪽지 4장을 읽고(목표 칸 세 줄 + 코드 조각 줄 + 쪽지 카드) 한 장 → 목표 달성 · 탈출 · 결말 선택 창 한 장 →
    ///   결말 2(모두에게)를 고른 뒤 결말 장면은 게임의 건너뛰기(SkipNow)로 넘기고 결과 화면(최고 기록 · 도전 과제 NEW가 뜬 가장 긴 글) 한 장.
    ///   「첫째 밤 얼굴 사진」: 첫째 밤 갈래(탈 얼굴 → 야드 전경 → 등 뒤)를 실제 카메라로 약 0.27초마다 찍는다.
    /// 저장된 최고 기록 · 도전 과제 · 결말 기록(PlayerPrefs)은 시험 뒤 원래대로 되돌린다(End). 남은 값이 있으면(시험이 중간에 죽었을 때) 다음 시작에서 먼저 되돌린다.
    /// 진행 기록(ghost7_campaign.json)은 시험용 파일로 바꿔서 돌려 건드리지 않는다.
    /// </summary>
    public static class ShadowProtocolFinalResultShots
    {
        public static string Report = "";
        static readonly string[] Keys = { "sp.ach", "sp.best.time", "sp.best.grade", "sp.endings", "sp.tones" };
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "final_result");
        static string BackupFile => Path.Combine(Dir, "prefs_backup.txt");
        static string TestSave => Path.Combine(Dir, "test_campaign.json");

        static int stage, frames, stageFrames, shots, guard;
        static float stageT0;
        static bool prefsSaved;
        static bool face, shortMode;
        static string Pre => shortMode ? "s" : "";

        // ---------------- 저장값 보관 · 되돌리기 ----------------
        static void BackupPrefs()
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(BackupFile)) RestorePrefs(); // 지난 시험이 중간에 죽어 남긴 것부터 되돌린다
            var sb = new System.Text.StringBuilder();
            foreach (var k in Keys)
            {
                if (!PlayerPrefs.HasKey(k)) { sb.AppendLine(k + "\t-"); continue; }
                // 값 종류를 모르므로 키 이름으로 구분(최고 기록만 float)
                if (k == "sp.best.time") sb.AppendLine(k + "\tf\t" + PlayerPrefs.GetFloat(k).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                else sb.AppendLine(k + "\ti\t" + PlayerPrefs.GetInt(k));
            }
            File.WriteAllText(BackupFile, sb.ToString());
            prefsSaved = true;
        }

        static void RestorePrefs()
        {
            if (!File.Exists(BackupFile)) return;
            foreach (var line in File.ReadAllLines(BackupFile))
            {
                var p = line.Split('\t');
                if (p.Length < 2) continue;
                if (p[1] == "-") PlayerPrefs.DeleteKey(p[0]);
                else if (p[1] == "f") PlayerPrefs.SetFloat(p[0], float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture));
                else PlayerPrefs.SetInt(p[0], int.Parse(p[2]));
            }
            PlayerPrefs.Save();
            File.Delete(BackupFile);
            prefsSaved = false;
        }

        // 시험이 중간에 끊겨도(편집기 재시작 · 플레이 강제 종료) 남은 저장값을 되돌린다: 편집기가 켜질 때와 플레이 모드를 벗어날 때 백업 파일이 남아 있으면 복원
        [InitializeOnLoadMethod]
        static void HookRestore()
        {
            EditorApplication.playModeStateChanged += st =>
            {
                if ((st == PlayModeStateChange.ExitingPlayMode || st == PlayModeStateChange.EnteredEditMode) && File.Exists(BackupFile)) { RestorePrefs(); if (File.Exists(TestSave)) File.Delete(TestSave); }
            };
            if (!EditorApplication.isPlayingOrWillChangePlaymode && File.Exists(BackupFile)) { RestorePrefs(); if (File.Exists(TestSave)) File.Delete(TestSave); }
        }

        static void CommonBegin(bool isFace, bool isShort = false)
        {
            face = isFace; shortMode = isShort; stage = 0; frames = 0; stageFrames = 0; shots = 0; guard = 0; Report = "";
            Directory.CreateDirectory(Dir);
            foreach (var f in Directory.GetFiles(Dir, isFace ? "face_*.jpg" : isShort ? "s0*.jpg" : "0*.jpg")) File.Delete(f);
            BackupPrefs();
            // 도전 과제 · 최고 기록이 전부 새로 달성된 것처럼 뜨게(가장 긴 글)
            if (isShort)
            {   // 짧은 글: 과제를 다 달성해 둔 기록 · 더 빠른 기록 · 최고 등급 → NEW · 갱신 줄 없음
                PlayerPrefs.SetInt("sp.ach", 511); PlayerPrefs.SetFloat("sp.best.time", 0.5f); PlayerPrefs.SetInt("sp.best.grade", 3);
                PlayerPrefs.SetInt("sp.endings", 6); PlayerPrefs.SetInt("sp.tones", 3);
            }
            else
            {
                PlayerPrefs.SetInt("sp.ach", 0); PlayerPrefs.SetFloat("sp.best.time", 99999f); PlayerPrefs.SetInt("sp.best.grade", -1);
                PlayerPrefs.SetInt("sp.endings", 0); PlayerPrefs.SetInt("sp.tones", 0);
            }
            if (File.Exists(TestSave)) File.Delete(TestSave);
            Chapters.ChapterRunner.UseTestSave(TestSave);
            KillLedger.Reset();
            Time.captureDeltaTime = 1f / 30f; // 프레임을 한 장씩 넘겨도 게임 시간이 고르게 흐르게
        }

        public static void BeginFinal() { CommonBegin(false); }
        public static void BeginFinalShort() { CommonBegin(false, true); }
        public static void BeginFace()
        {
            CommonBegin(true);
            Chapters.ChapterRunner.Data.next = 1;
            Chapters.ChapterRunner.PlayNight(Chapters.ChapterId.Night1Yard); // 첫째 밤 갈래: 이어지는 작전 + 밤 배치
        }

        /// <summary>시험이 끝났든 중간에 죽었든 보고를 만들기 전에 부른다: 저장값 · 진행 기록 · 시간 · 정적 값을 원래대로</summary>
        public static string End()
        {
            Time.captureDeltaTime = 0f;
            RestorePrefs();
            if (File.Exists(TestSave)) File.Delete(TestSave);
            if (File.Exists(TestSave + ".bak")) File.Delete(TestSave + ".bak");
            Chapters.ChapterRunner.UseTestSave(TestSave); // 기본 값(마지막 밤 · 메뉴 아님)으로 돌리고 저장 위치는 시험 파일에 둔다(사용자 저장을 안 건드림)
            KillLedger.Reset();
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;
            Report += prefsSaved ? "" : "저장된 최고 기록 · 도전 과제 · 결말 기록: 되돌림 완료\n";
            return Report;
        }

        static bool Tick(out GameManager gm)
        {
            gm = null;
            if (!Application.isPlaying) return false;
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            EditorApplication.Step();
            frames++; stageFrames++;
            gm = GameManager.Instance;
            return gm != null;
        }

        static void Next() { stage++; stageFrames = 0; stageT0 = Time.time; }
        static bool Waited(float seconds) => Time.time - stageT0 >= seconds;

        static void Shoot(string name)
        {
            var cam = Camera.main;
            if (cam == null) { Report += "카메라 없음: " + name + "\n"; return; }
            var tex = ShadowProtocolEndingShots.CaptureSharp(cam);
            File.WriteAllBytes(Path.Combine(Dir, name), tex.EncodeToJPG(90));
            Object.DestroyImmediate(tex);
            Report += "사진 " + name + "\n";
            shots++;
        }

        static void HideGuards(GameManager gm)
        {
            foreach (var g in Object.FindObjectsByType<GuardAI>(FindObjectsSortMode.None)) g.enabled = false; // 시험 판은 놀이가 안 끝난 채라 경비가 쫓아와 때린다
        }

        static void PutHeroAtBike(GameManager gm)
        {
            if (gm.player == null) return;
            var cc = gm.player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            gm.player.transform.position = new Vector3(-56.5f, 0.02f, -13f);
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>플레이 시험의 「도는 중」 판정: 아직 할 일이 남았으면 true</summary>
        public static bool StepFinal()
        {
            if (!Tick(out var gm)) return Application.isPlaying;
            if (frames > 6000) { Report += $"시간 초과(단계 {stage}) — 중단\n"; return false; }
            switch (stage)
            {
                case 0: // 셋째 밤 시작
                    if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return true; }
                    if (stageFrames < 25) return true;
                    HideGuards(gm);
                    Report += $"셋째 밤 시작(마지막 밤={Chapters.ChapterRunner.IsFinal}, 해상도 {Screen.width}x{Screen.height})\n";
                    Next(); return true;
                case 1: // 시작 설명 상자(프롤로그 카드)가 아직 떠 있는 3초 지점
                    if (!Waited(3.0f)) return true;
                    Shoot(Pre + "00a_start_3s.jpg"); Next(); return true;
                case 2: // 카드 6.5초 + 사라짐 0.8초가 지난 뒤
                    if (!Waited(5.6f)) return true;
                    Shoot(Pre + "00b_start_8s.jpg"); Next(); return true;
                case 3: // 실제 플레이에서 한꺼번에 뜰 수 있는 최악: 첫 무전(7.5초부터) + 쪽지 카드 + 코드 조각 줄
                    if (!Waited(1.5f)) return true;
                    foreach (var n in Object.FindObjectsByType<CodeNote>(FindObjectsSortMode.None)) n.Read(); // 쪽지 넷 → 목표 칸에 「코드 조각」 줄 + 쪽지 카드
                    Next(); return true;
                case 4: // 목표 칸 세 줄 + 코드 조각 + 쪽지 카드
                    if (!Waited(1.0f)) return true;
                    Shoot(Pre + "01_hud_objective_note.jpg");
                    Next(); return true;
                case 5:
                    gm.PlayerReachedGoal();
                    Next(); return true;
                case 6:
                    if (stageFrames < 10) return true;
                    gm.PlayerExtracted();
                    Report += $"탈출 → 결말 선택 창 열림={gm.ChoiceOpen}\n";
                    Next(); return true;
                case 7:
                    if (!Waited(0.8f)) return true;
                    Shoot(Pre + "02_ending_choice.jpg");
                    if (!shortMode) { KillLedger.Kill(); KillLedger.KnockOut(); } // 긴 글: 죽인 수가 있어야 결과 문구가 가장 길다(피의 밤). 짧은 글: 유령
                    PutHeroAtBike(gm);
                    gm.ChooseEnding(2);
                    Next(); return true;
                case 8: // 결말 장면이 돌기 시작하면 게임의 건너뛰기로 넘긴다
                    if (EndingCinematics.Playing && EndingCinematics.Clock > 0.5f) { EndingCinematics.SkipNow(); Report += "결말 장면 건너뜀(SkipNow)\n"; Next(); return true; }
                    if (stageFrames > 300) { Report += "결말 장면이 안 시작됨\n"; Next(); }
                    return true;
                case 9: // 결과 화면
                    if (gm.Flow != GameManager.FlowState.Result) { if (stageFrames > 600) { Report += "결과 화면이 안 뜸\n"; return false; } return true; }
                    if (!Waited(3.0f) || EndingCinematics.Playing || EndingCinematics.FadeAlpha > 0.02f) { if (stageFrames <= 900) return true; Report += "화면이 다 밝아지지 않음(그대로 촬영)\n"; } // 결말 장면의 어두워짐 · 검은 띠가 다 걷힌 뒤에 찍는다
                    Shoot(Pre + (shortMode ? "03_result_short.jpg" : "03_result_best_challenges.jpg"));
                    Report += $"결과: 최고 기록 갱신={Challenges.NewBestTime} 등급 갱신={Challenges.NewBestGrade} 새 과제={Challenges.Count(Challenges.NewMask)}개 / 사진 {shots}장 → Captures/final_result/\n";
                    Next(); return false;
            }
            return false;
        }

        /// <summary>첫째 밤 시작 얼굴 비추기(탈 얼굴 → 야드 전경 → 등 뒤) 연속 사진</summary>
        public static bool StepFace()
        {
            if (!Tick(out var gm)) return Application.isPlaying;
            if (frames > 3000) { Report += $"시간 초과(단계 {stage}) — 중단\n"; return false; }
            switch (stage)
            {
                case 0:
                    if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return true; }
                    if (stageFrames < 6 || StoryDirector.Instance == null) return true;
                    Report += $"첫째 밤 시작(밤={Chapters.ChapterRunner.Active}, 메뉴={Chapters.ChapterRunner.FromMenu})\n";
                    HideGuards(gm);
                    StoryDirector.Instance.PlayFaceIntro(); // 시험 판 건너뛰기를 무시하고 돈다
                    Next(); return true;
                case 1:
                    if (stageFrames == 1 || stageFrames % 8 == 0 || !StoryDirector.IntroPlaying && stageFrames % 4 == 0)
                    {
                        Shoot($"face_{shots:00}_t{Time.time - stageT0:0.0}.jpg");
                    }
                    // 연출이 끝난 뒤에도 등 뒤 시점 몇 장
                    if (!StoryDirector.IntroPlaying && stageFrames > 12) { guard++; if (guard > 4) { Report += $"얼굴 연출 끝 {Time.time - stageT0:0.0}초 → 사진 {shots}장 → Captures/final_result/face_*.jpg\n"; return false; } }
                    if (stageFrames > 400) { Report += "연출이 끝나지 않음\n"; return false; }
                    return true;
            }
            return false;
        }
    }
}

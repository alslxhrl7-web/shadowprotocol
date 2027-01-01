using System.IO;
using System.Text;
using ShadowProtocol.Chapters;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 시험 「사흘 밤 흐름」(2026-12-16): 타이틀 → 밤 고르기 → 새 작전(첫째 밤) → 경비 하나 죽이고 하나 기절 → 목표 → 부두 복귀 → 결과
    /// → 다음 밤(둘째 밤) 브리핑 → 시작: 용역 경비 · 경계 단계 · 아르고스 무전 확인. 단계마다 Captures/nights/ 사진.
    /// 저장은 시험용 파일(Captures/nights/test_campaign.json)에만 쓴다.
    /// </summary>
    public static class ShadowProtocolNightProbe
    {
        static int stage, wait;
        static double t0;
        static readonly StringBuilder rep = new StringBuilder();
        public static string Report => rep.ToString();
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "nights");

        public static void Begin()
        {
            stage = 0; wait = 0; act = 0; rep.Clear(); seen.Clear(); screenShotTaken = false;
            Directory.CreateDirectory(Dir);
            string save = Path.Combine(Dir, "test_campaign.json");
            foreach (var f in new[] { save, save + ".bak" }) if (File.Exists(f)) File.Delete(f);
            ChapterRunner.UseTestSave(save);
        }

        static void Shot(string name) { ShadowProtocolNoteShot.Grab(Path.Combine("nights", name)); rep.AppendLine("사진 " + name); }
        /// <summary>실제 게임처럼 화면 덮개(Overlay) UI를 3D 위에 따로 그린 Game 창 그대로 찍는다(Shot은 UI를 카메라 앞 판으로 바꿔 3D와 함께 찍어서, 가까운 물체·불빛 번짐이 UI 위에 얹힌다)</summary>
        static void ShotScreen(string name) { ScreenCapture.CaptureScreenshot(Path.Combine(Dir, name), 2); rep.AppendLine("화면 사진 " + name); }
        static bool screenShotTaken;
        static bool interludeJumped;
        static void Log(string s) { rep.AppendLine(s); Debug.Log("[NightProbe] " + s); }

        static void ShotFrom(string name, Vector3 camPos, Vector3 look)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation;
            cam.transform.position = camPos; cam.transform.LookAt(look);
            Shot(name);
            cam.transform.SetPositionAndRotation(p0, r0);
        }

        /// <summary>걸어온 사람처럼 목표물을 보고 선다</summary>
        static void Face(float yaw) { var pl = Object.FindAnyObjectByType<PlayerController>(); if (pl != null) pl.transform.rotation = Quaternion.Euler(0f, yaw, 0f); var tc = Object.FindAnyObjectByType<ThirdPersonCamera>(); if (tc != null) tc.SetAngles(yaw, 12f); }

        static void Teleport(Vector3 p)
        {
            var pl = Object.FindAnyObjectByType<PlayerController>();
            if (pl == null) return;
            var cc = pl.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            pl.transform.position = p + Vector3.up * 0.05f;
            if (cc != null) cc.enabled = true;
        }

        static readonly System.Collections.Generic.Dictionary<string, Vector4> seen = new System.Collections.Generic.Dictionary<string, Vector4>();
        // 2026-12-20: 목표는 소품 앞에서 E. 소품 · 하는 모습 · 카드를 차례로 찍는다
        static int act;
        /// <summary>시작 자리에 35초 가만히 있는다: 가끔만 들켜서(마지막 밤 13번 중 3번, 첫째 밤 1번) 경비별 의심 최대 · 가장 가까운 거리를 남긴다</summary>
        static float watch0;
        static bool Watch(string night)
        {
            var gm = GameManager.Instance; var pl = Object.FindAnyObjectByType<PlayerController>();
            if (seen.Count == 0) watch0 = Time.time;
            foreach (var g in GuardAI.All)
            {
                float dg = Vector3.Distance(g.transform.position, pl.transform.position);
                if (!seen.TryGetValue(g.name, out var q)) q = new Vector4(0f, 999f, 1f, 0f);
                if (q.x <= 0.02f && (g.Suspicion > 0.02f || g.State != GuardState.Patrol)) Log($"처음 의심: {g.name} 시작 {EditorApplication.timeSinceStartup - t0:0.0}초 뒤, 자리 {g.transform.position}, 거리 {dg:0.0}m, 상태 {g.State}");
                seen[g.name] = new Vector4(Mathf.Max(q.x, g.State == GuardState.Alert ? 1f : g.Suspicion), Mathf.Min(q.y, dg), 1f, g.viewDistance);
            }
            if (Time.time - watch0 < 35f && !GameManager.IsOver) return false;
            var sb = new StringBuilder(); foreach (var kv in seen) sb.Append($" {kv.Key} 의심 {kv.Value.x:0.00} 최단 {kv.Value.y:0.0}m(시야 {kv.Value.w:0.0})");
            Log($"{night} 시작 자리 35초: 발각 {gm.Detections}{(gm.Detections > 0 ? " ← 실패: 시작하자마자 들킴" : "")},{sb}"); seen.Clear();
            return true;
        }

        static void PropShot(string pre, Vector3 front)
        {
            var o = Object.FindAnyObjectByType<ChapterObjective>(); if (o == null) return;
            foreach (Transform t in o.transform) { Vector3 side = Vector3.Cross(Vector3.up, front); ShotFrom(pre + "a_prop.png", t.position + front * 1.0f + side * 0.30f, t.position); ShotFrom(pre + "a_prop_far.png", t.position + front * 2.6f + side * 1.2f + Vector3.up * 0.25f, t.position - Vector3.up * 0.2f); }
        }

        static bool Objective(string pre, Vector3 front, float shotAt)
        {
            var o = Object.FindAnyObjectByType<ChapterObjective>(); var pl = Object.FindAnyObjectByType<PlayerController>();
            if (o == null || pl == null) return false;
            Transform prop = null; foreach (Transform t in o.transform) prop = t;
            Vector3 at = prop != null ? prop.position : o.transform.position + Vector3.up * 1.4f;
            if (act == 0 && Elapsed(1.2))
            {
                foreach (var g in new System.Collections.Generic.List<GuardAI>(GuardAI.All)) { g.enabled = false; var ag = g.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null && ag.isOnNavMesh) ag.isStopped = true; } // 사진 찍는 동안 경비를 세운다(걸어서 깨는 것은 「첫째 · 둘째 밤 걸어서」가 본다)
                Log($"{pre}: 안내 「{pl.GetComponent<PlayerTools>().Prompt}」, 소품까지 {Vector3.Distance(pl.transform.position, at):0.00}m"); ShotScreen(pre + "as_prompt_screen.png"); act = 1; return true;
            }
            if (act == 1 && Elapsed(1.8)) { o.Interact(pl.GetComponent<PlayerTools>()); act = 2; return true; }
            if (act == 2 && o.Busy && o.Progress > shotAt)
            {
                ShotScreen(pre + "bs_act_screen.png");
                Vector3 side = Vector3.Cross(Vector3.up, front), c = pl.transform.position + Vector3.up * 1.35f - front * 0.1f;
                Vector3 h = pl.transform.position + Vector3.up * 1.4f - front * 0.4f; ShotFrom(pre + "b_act_side.png", h - side * 1.0f + front * 0.15f + Vector3.up * 0.1f, h); ShotFrom(pre + "b_act_left.png", h + side * 0.42f + front * 0.45f + Vector3.up * 0.25f, h); ShotFrom(pre + "b_act_front.png", h + side * 0.12f + front * 0.12f + Vector3.up * 0.55f, h); ShotFrom(pre + "b_act_back.png", c + front * 1.0f - side * 1.1f + Vector3.up * 0.35f, h); act = 3; return true;
            }
            return true;
        }

        static int f0;
        // 편집기가 뒤에 있으면 게임 프레임이 느리게 돈다 → 실제 시간과 게임 프레임 수(초당 30프레임으로 셈) 둘 다 채워야 넘어간다
        static bool Elapsed(double sec) => EditorApplication.timeSinceStartup - t0 > sec && Time.frameCount - f0 >= Mathf.Max(6, (int)(sec * 30));
        static void Next() { stage++; wait = 0; t0 = EditorApplication.timeSinceStartup; f0 = Time.frameCount; ShadowProtocolClipAudit.Phase = "사흘 밤 단계 " + stage; }

        /// <summary>true = 아직 진행 중</summary>
        public static bool Step()
        {
            var gm = GameManager.Instance;
            var ui = Object.FindAnyObjectByType<GameUI>();
            if (gm == null) return true;
            if (++wait < 8) return true; // 단계 사이 몇 번 갱신을 기다려 화면이 그려지게
            switch (stage)
            {
                case 0: // 타이틀로
                    if (gm.Flow != GameManager.FlowState.Title) { gm.QuitToTitle(); wait = 0; return true; }
                    Next(); return true;
                case 1:
                    if (!Elapsed(2)) return true;
                    Shot("01_title.png");
                    ui?.OpenNightSelect(); Next(); return true;
                case 2:
                    if (!Elapsed(1)) return true;
                    Shot("02_night_select.png");
                    ChapterRunner.NewCampaign();
                    gm.OpenBriefing(); Next(); return true;
                case 3:
                    if (!Elapsed(1.5)) return true;
                    if (act == 0) { act = 1; ShotScreen("03s_briefing_night1_screen.png"); t0 = EditorApplication.timeSinceStartup; f0 = Time.frameCount; return true; }
                    act = 0; Shot("03_briefing_night1.png");
                    Log($"브리핑 밤 {(int)ChapterRunner.Active}, 목표 문구: {gm.CurrentObjective}");
                    gm.StartMission(); Next(); return true;
                case 4:
                    if (!Elapsed(0.6)) return true;
                    Shot("04_title_card.png"); Next(); return true;
                case 5:
                    if (!Elapsed(4)) return true;
                    if (!Watch("첫째 밤")) return true;
                    Shot("04b_night1_start.png");
                    ShotFrom("04c_night1_shutter.png", new Vector3(-23f, 1.9f, -2.5f), new Vector3(-15.4f, 1.6f, -1f));
                    // 경비 하나 죽이고 하나 기절(실제 처치와 같게 장부에도 센다)
                    foreach (var g in GuardAI.All)
                    {
                        if (g.gameObject.name == "Guard_Yard") { g.Kill(); KillLedger.Kill(); }
                        if (g.gameObject.name == "Guard_West") { g.KnockOut(); KillLedger.KnockOut(); }
                    }
                    Log($"첫째 밤 시작: 금고 목표 꺼짐 {!Object.FindAnyObjectByType<GoalZone>()?.enabled}, 목표 지점 {ChapterRunner.ObjectivePos}");
                    act = 0; PropShot("05", Vector3.forward);
                    Teleport(ChapterRunner.ObjectivePos); Face(180f);
                    Next(); return true;
                case 6:
                    if (gm.Phase != GameManager.MissionPhase.Extract)
                    {
                        Objective("05", Vector3.forward, 0.5f);
                        if (Elapsed(60)) { Log("실패: 목표 지점에서 60초 안에 완료 안 됨"); return false; }
                        if (GameManager.IsOver) { Log("실패: 목표 전에 판이 끝남 " + gm.LostReason); return false; }
                        return true;
                    }
                    if (act < 9) { act = 9; t0 = EditorApplication.timeSinceStartup; f0 = Time.frameCount; return true; }
                    if (act == 9) { if (!Elapsed(0.2)) return true; act = 10; ShotScreen("05s_goal_done_screen.png"); t0 = EditorApplication.timeSinceStartup; f0 = Time.frameCount; return true; } // 카드가 들어올 틈
                    if (!Elapsed(0.3)) return true;
                    act = 0;
                    Log($"목표 완료 → 복귀 단계, 목표 문구: {gm.CurrentObjective}");
                    Shot("05_goal_done.png");
                    var ez = Object.FindAnyObjectByType<ExtractionZone>();
                    Teleport(ez.transform.position);
                    Next(); return true;
                case 7:
                    if (gm.Flow != GameManager.FlowState.Result)
                    {
                        if (Elapsed(60)) { Log($"실패: 복귀 뒤 결과 화면 안 뜸(선택 창 {gm.ChoiceOpen})"); return false; }
                        return true;
                    }
                    if (!Elapsed(1.5)) return true;
                    Shot("06_result_night1.png");
                    var d = ChapterRunner.Data;
                    Log($"첫째 밤 결과: 이김 {gm.CurrentResult}, 결말 선택 {gm.Ending}, 다음 밤 {d.next}, 죽임 {d.kills[1]} 기절 {d.knockouts[1]}, 명단 {d.roster.Count}건, 저장 파일 {File.Exists(ChapterRunner.SavePath)}");
                    ChapterRunner.GoToNextNight(); Next(); return true;
                case 8:
                    if (gm.Flow != GameManager.FlowState.Briefing) { if (Elapsed(30)) { Log("실패: 다음 밤 브리핑 안 열림 " + gm.Flow); return false; } return true; }
                    if (!Elapsed(2.5)) return true;
                    if (Interlude.IsShowing && !interludeJumped) { Interlude.JumpForTest("기록판 사진"); interludeJumped = true; t0 = EditorApplication.timeSinceStartup - 1.5; return true; } // 첫째 밤 사진이 이어지는 줄을 찍는다
                    if (Interlude.IsShowing) { interludeJumped = false; Shot("06b_interlude_after_night1.png"); Log("밤 사이 장면(첫째 밤 뒤): " + Interlude.DebugState); Interlude.SkipForTest(); return true; }
                    if (!Elapsed(4)) return true;
                    if (!screenShotTaken) { Shot("07_briefing_night2.png"); ShotScreen("07s_briefing_night2_screen.png"); screenShotTaken = true; f0 = Time.frameCount; t0 = EditorApplication.timeSinceStartup - 3; return true; }
                    if (!Elapsed(4)) return true; // 화면 사진이 파일로 써질 틈
                    screenShotTaken = false;
                    Log($"둘째 밤 브리핑: 밤 {(int)ChapterRunner.Active}, 목표 문구: {gm.CurrentObjective}");
                    gm.StartMission(); Next(); return true;
                case 9:
                    if (!Watch("둘째 밤")) return true;
                    var sb = new StringBuilder();
                    foreach (var g in GuardAI.All) sb.Append($"{g.gameObject.name}={g.callSign}(시야 {g.viewDistance:0.0}) ");
                    Log($"둘째 밤 경비: {sb} 경계 단계 {GuardRoster.AlertLevel}, 시작 35초 뒤 발각 {gm.Detections}{(gm.Detections > 0 ? " ← 실패: 시작하자마자 들킴" : "")}");
                    Shot("08_night2_radio.png");
                    // 용역 경비 사진: 사진기를 Guard_West(첫째 밤에 기절 → 용역) 앞으로
                    foreach (var g in GuardAI.All)
                        if (g.gameObject.name == "Guard_West")
                        {
                            var cam = Camera.main;
                            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
                            if (tpc != null) tpc.enabled = false;
                            cam.transform.position = g.transform.position + g.transform.forward * 2.6f + Vector3.up * 1.6f;
                            cam.transform.LookAt(g.transform.position + Vector3.up * 1.2f);
                        }
                    Next(); return true;
                case 10:
                    if (!Elapsed(0.5)) return true;
                    foreach (var g in GuardAI.All)
                        if (g.gameObject.name == "Guard_West")
                        {
                            var cam = Camera.main; // 찍기 직전에 같은 호출 안에서 옮긴다(사진기 스크립트가 덮어쓰기 전에)
                            cam.transform.position = g.transform.position + g.transform.forward * 2.6f + Vector3.up * 1.6f;
                            cam.transform.LookAt(g.transform.position + Vector3.up * 1.2f);
                        }
                    Shot("09_contract_guard.png");
                    ShotFrom("09b_night2_annex_shutter.png", new Vector3(-21.5f, 1.8f, 11f), new Vector3(-15.4f, 1.3f, 12.9f));
                    PropShot("09c", Vector3.right); { var tp = Object.FindAnyObjectByType<ThirdPersonCamera>(FindObjectsInactive.Include); if (tp != null) tp.enabled = true; } // 경비 사진 때 끈 사진기를 되살린다
                    Teleport(ChapterRunner.ObjectivePos); Face(270f);
                    Next(); return true;
                case 11:
                    if (gm.Phase != GameManager.MissionPhase.Extract) { Objective("09c", Vector3.right, 0.5f); if (Elapsed(60)) { Log("실패: 둘째 밤 목표 60초 안에 완료 안 됨"); return false; } return true; }
                    if (act < 9) { act = 9; t0 = EditorApplication.timeSinceStartup; f0 = Time.frameCount; return true; }
                    if (act == 9 && Elapsed(0.2)) { act = 10; Shot("09d_goal_done.png"); ShotScreen("09ds_goal_done_screen.png"); t0 = EditorApplication.timeSinceStartup; f0 = Time.frameCount; return true; }
                    if (act == 10) { if (EditorApplication.timeSinceStartup - t0 < 1) return true; gm.Pause(); act = 105; t0 = EditorApplication.timeSinceStartup; return true; }
                    if (act == 105) { if (EditorApplication.timeSinceStartup - t0 < 1) return true; ShotScreen("09e_pause_screen.png"); act = 11; t0 = EditorApplication.timeSinceStartup; return true; }
                    if (act == 11) { if (EditorApplication.timeSinceStartup - t0 < 1) return true; gm.Resume(); act = 12; return true; }
                    if (act < 12) return true;
                    act = 0;
                    Log($"둘째 밤 목표 완료, 복귀 문구: {gm.CurrentObjective}");
                    Teleport(Object.FindAnyObjectByType<ExtractionZone>().transform.position);
                    Next(); return true;
                case 12:
                    if (gm.Flow != GameManager.FlowState.Result) { if (Elapsed(60)) { Log("실패: 둘째 밤 결과 화면 안 뜸"); return false; } return true; }
                    if (!Elapsed(1.5)) return true;
                    if (!screenShotTaken) { Shot("10_result_night2.png"); ShotScreen("10s_result_night2_screen.png"); screenShotTaken = true; f0 = Time.frameCount; t0 = EditorApplication.timeSinceStartup - 1.5; return true; }
                    if (!Elapsed(2.5)) return true; // 화면 사진이 파일로 써질 틈
                    screenShotTaken = false;
                    Log($"둘째 밤 결과: 다음 밤 {ChapterRunner.Data.next}");
                    ChapterRunner.GoToNextNight(); Next(); return true;
                case 13:
                    if (gm.Flow != GameManager.FlowState.Briefing) { if (Elapsed(30)) { Log("실패: 마지막 밤 브리핑 안 열림"); return false; } return true; }
                    if (!Elapsed(2.5)) return true;
                    if (Interlude.IsShowing) { Shot("10b_interlude_after_night2.png"); Log("밤 사이 장면(둘째 밤 뒤): " + Interlude.DebugState); Interlude.SkipForTest(); return true; }
                    if (!Elapsed(4)) return true;
                    gm.StartMission(); Next(); return true;
                case 14:
                    if (!Watch("마지막 밤")) return true;
                    var pl = Object.FindAnyObjectByType<PlayerController>();
                    Log($"마지막 밤 시작 위치 {pl.transform.position}, 목표 문구: {gm.CurrentObjective}, 금고 목표 켜짐 {Object.FindAnyObjectByType<GoalZone>()?.enabled}, 시작 35초 뒤 발각 {gm.Detections}{(gm.Detections > 0 ? " ← 실패: 시작하자마자 들킴" : "")}");
                    Shot("11_night3_start.png");
                    return false;
            }
            return false;
        }
    }
}

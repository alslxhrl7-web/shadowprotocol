using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 플레이 시험 묶음(2026-12-08): 봇 3경로 · 사람처럼 조작 · 뛰어넘기 · 경사로 · 전투 3종 · 지상/공중 암살을
    /// 시험마다 플레이 모드를 새로 열어 차례로 돌리고, 결과와 콘솔 오류·경고를 Captures/playtest_report.txt에 모은다.
    /// 메뉴 ShadowProtocol/Test/Run Playtest Suite, 또는 명령줄
    /// Unity.exe -projectPath . -executeMethod ShadowProtocol.EditorTools.ShadowProtocolPlaytest.RunAll -playtest-exit
    /// (-playtest-exit면 끝나고 에디터를 닫는다. -playtest-only <글자,글자>면 이름에 그 글자가 든 시험만, -playtest-audit면 MotionAuditRecorder로 관절·튐·사진을 Captures/motion_audit에 남긴다. 플레이 모드 진입 때 도메인이 다시 올라오므로 진행 상태는 SessionState에 둔다)
    /// </summary>
    [InitializeOnLoad]
    public static class ShadowProtocolPlaytest
    {
        const string KIdx = "SP_PT_Idx", KPhase = "SP_PT_Phase", KOut = "SP_PT_Out", KErr = "SP_PT_Err", KExit = "SP_PT_Exit", KOnly = "SP_PT_Only", KAudit = "SP_PT_Audit", KReady = "SP_PT_Ready";
        /// <summary>처음 플레이 모드에 들어가기 전 기다리는 시간(초) — 아래 RunAll 주석</summary>
        const float StartQuiet = 15f;
        const string ReportPath = "Captures/playtest_report.txt";
        const double CaseTimeout = 900; // 실제 시간(초)

        struct Case { public string name; public Action start; public Func<bool> running; public Func<string> report; }

        static readonly Case[] Cases =
        {
            Bot("봇 HallQuiet(도구 없이 정면)", () => ShadowProtocolBotRoutes.HallQuiet()),
            Bot("봇 OfficeTools(사무동·도구)", () => ShadowProtocolBotRoutes.OfficeTools()),
            Bot("봇 CatwalkProbe(캣워크 적응 2회)", () => ShadowProtocolBotRoutes.CatwalkProbe(2)),
            Probe("사람처럼 조작 19단계", () => ShadowProtocolHumanProbe.Run(), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("뛰어넘기·슬라이드", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.Parkour(), new Vector3(-32.5f, 0.1f, 6f), 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("제자리 뛰어넘기", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.StandVault(), ShadowProtocolHumanProbe.StandVaultStart, 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("난간 넘어 내려가기", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.RailDrop(), ShadowProtocolHumanProbe.RailDropStart, 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("웅크려 영상", () => { ShadowProtocolCrouchVideo.Begin(24f); ShadowProtocolHumanProbe.RunCrouch(); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => ShadowProtocolCrouchVideo.Stop()),
            // 2026-12-13 사용자 "모두보정해서 동작에서의 어색함이없게": 서서 걷기·뛰기·꺾기 팔 모양을 눈으로 보려고 19단계를 영상으로
            Probe("사람처럼 영상", () => { ShadowProtocolCrouchVideo.Begin(22f); ShadowProtocolHumanProbe.Run(); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => ShadowProtocolCrouchVideo.Stop()),
            Probe("웅크려 다리 보정 끔(비교)", () => { CharacterProceduralPose.LegShapeOff = true; ShadowProtocolHumanProbe.LegShotPrefix = "legoff"; ShadowProtocolHumanProbe.RunCrouch(); }, () => ShadowProtocolHumanProbe.Running, () => { CharacterProceduralPose.LegShapeOff = false; ShadowProtocolHumanProbe.LegShotPrefix = "leg"; return ShadowProtocolHumanProbe.Report; }),
            Probe("웅크려 걷기(자동 잠행 포함)", () => ShadowProtocolHumanProbe.RunCrouch(), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            // 2026-12-13 하회탈 다듬기 확인: 서 있는 주인공 얼굴을 가까이(앞·옆·뒤)와 상반신으로 찍는다
            Probe("하회탈 얼굴 사진", () =>
            {
                float t0 = -1f; int shot = 0;
                ShadowProtocolHumanProbe.BeforeStep = () =>
                {
                    if (t0 < 0f) t0 = Time.time;
                    float e = Time.time - t0;
                    if (shot == 0 && e > 0.6f) { shot = 1; ShadowProtocolPoseShot.Take("hahoe_face", 0.75f, 900, 1.63f); ShadowProtocolPoseShot.Take("hahoe_bust", 1.8f, 900, 1.35f); }
                };
                ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.LockerSit(), ShadowProtocolHumanProbe.LockerStart, 270f);
            }, () => ShadowProtocolHumanProbe.Running, () => { ShadowProtocolHumanProbe.BeforeStep = null; return "얼굴 사진 찍음"; }),
            Probe("사물함 앞 웅크림·앉기", () =>
            {
                float t0 = -1f; int shot = 0;
                ShadowProtocolHumanProbe.BeforeStep = () =>
                {
                    if (t0 < 0f) t0 = Time.time;
                    float e = Time.time - t0;
                    if (shot == 0 && e > 2.6f) { shot = 1; ShadowProtocolPoseShot.Take("locker_crouch", 2.4f, 800, 0.7f); }
                    if (shot == 1 && e > 5.4f) { shot = 2; ShadowProtocolPoseShot.Take("locker_sit", 2.4f, 800, 0.7f); }
                    // 진단(2026-12-13): 셋째 문 초승달 그림자가 반사인지 질감인지 — 광택 끔 / 노멀 맵 뺌 사진
                    if (shot == 2 && e > 5.6f)
                    {
                        shot = 3;
                        var lk = GameObject.Find("Lockers_GuardRoom");
                        if (lk != null)
                        {
                            var rs = lk.GetComponentsInChildren<Renderer>();
                            foreach (var r in rs) foreach (var m in r.materials) { m.SetFloat("_SmoothnessRemapMax", 0f); m.SetFloat("_Smoothness", 0f); }
                            ShadowProtocolPoseShot.Take("locker_diag_nogloss", 2.4f, 800, 0.7f);
                            foreach (var r in rs) foreach (var m in r.materials) { m.SetTexture("_NormalMap", null); m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_NORMALMAP_TANGENT_SPACE"); }
                            ShadowProtocolPoseShot.Take("locker_diag_nonormal", 2.4f, 800, 0.7f);
                            foreach (var r in rs) foreach (var m in r.materials) { m.SetTexture("_BaseColorMap", null); m.SetTexture("_MaskMap", null); }
                            ShadowProtocolPoseShot.Take("locker_diag_plain", 2.4f, 800, 0.7f);
                        }
                    }
                };
                ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.LockerSit(), ShadowProtocolHumanProbe.LockerStart, 270f);
            }, () => ShadowProtocolHumanProbe.Running, () => { ShadowProtocolHumanProbe.BeforeStep = null; return ShadowProtocolHumanProbe.Report; }),
            Probe("경사로", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.Ramp(), ShadowProtocolHumanProbe.RampStart, 180f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("전투 기본", () => ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.Basic), () => ShadowProtocolCombatProbe.Running, () => ShadowProtocolCombatProbe.Report),
            Probe("전투 선공", () => ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.Aggressive), () => ShadowProtocolCombatProbe.Running, () => ShadowProtocolCombatProbe.Report),
            Probe("전투 경비 2명", () => ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.TwoGuards), () => ShadowProtocolCombatProbe.Running, () => ShadowProtocolCombatProbe.Report),
            Probe("지상 암살", () => ShadowProtocolAssassinProbe.Ground("Guard_West"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("지상 암살(2.2m 뒤)", () => ShadowProtocolAssassinProbe.GroundFar("Guard_West"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("기절체 끌기", () => ShadowProtocolAssassinProbe.GroundDrag("Guard_West"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("공중 암살", () => ShadowProtocolAssassinProbe.Air("Guard_Center", new Vector3(4f, 3.25f, -9.9f), new Vector3(4f, 0.08f, -6.8f)), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
        };

        static Case Bot(string name, Func<System.Collections.Generic.List<ShadowProtocolBot.Step>> route) => new Case
        {
            name = name,
            start = () => { ShadowProtocolBot.FramesPerTick = 8; ShadowProtocolBot.Run(name, route()); },
            running = () => ShadowProtocolBot.Running,
            report = () => ShadowProtocolBot.Log.ToString(),
        };
        static Case Probe(string name, Action start, Func<bool> running, Func<string> report) => new Case { name = name, start = start, running = running, report = report };

        static double phaseStart;
        static MotionAuditRecorder recorder;
        // 적 NPC 동작 검수(2026-12-08): 전투·암살 시험의 상대 경비도 같은 기록기로 잰다
        static readonly System.Collections.Generic.List<MotionAuditRecorder> guardRecorders = new System.Collections.Generic.List<MotionAuditRecorder>();
        static string[] AuditGuards(string caseName) =>
            caseName.StartsWith("전투") ? new[] { "Guard_Yard" } :
            caseName.StartsWith("지상 암살") ? new[] { "Guard_West" } :
            caseName.StartsWith("공중 암살") ? new[] { "Guard_Center" } :
            caseName.StartsWith("기절체 끌기") ? new[] { "Guard_West" } : new string[0];
        static int settleFrames;

        static ShadowProtocolPlaytest()
        {
            if (SessionState.GetInt(KIdx, -1) < 0) return;
            Application.logMessageReceived += OnLog;
            EditorApplication.update += Tick;
        }

        [MenuItem("ShadowProtocol/Test/Run Playtest Suite")]
        /// <summary>띄워 둔 편집기에서 돌리기(ShadowProtocolCommandFile "playtest 이름,이름"). 끝나도 편집기를 닫지 않는다</summary>
        public static void RunInEditor(string only)
        {
            RunAll();
            SessionState.SetBool(KExit, false);
            SessionState.SetString(KOnly, only ?? "");
            SessionState.SetFloat(KReady, (float)EditorApplication.timeSinceStartup + 1f); // 이미 떠 있는 창이라 색인 대기 불필요
        }

        public static void RunAll()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ShadowProtocolSceneBuilder.ScenePath)
                EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath);
            SessionState.SetInt(KIdx, 0);
            SessionState.SetString(KPhase, "enter");
            SessionState.SetString(KOut, $"ShadowProtocol 플레이 시험 {DateTime.Now:yyyy-MM-dd HH:mm}\n");
            SessionState.SetString(KErr, "");
            var args = Environment.GetCommandLineArgs();
            SessionState.SetBool(KExit, Array.IndexOf(args, "-playtest-exit") >= 0);
            int o = Array.IndexOf(args, "-playtest-only");
            SessionState.SetString(KOnly, o >= 0 && o + 1 < args.Length ? args[o + 1] : "");
            SessionState.SetBool(KAudit, Array.IndexOf(args, "-playtest-audit") >= 0);
            // 2026-12-09: Unity를 띄운 직후엔 별도 가져오기 프로세스(AssetImportWorker)가 검색 색인(Unity Search)을 만드는데,
            // 그 사이 플레이 모드에 들어가 스크립트를 다시 불러오면 "Begin MonoManager ReloadAssembly"에서 둘이 막혀 1시간 멈췄다.
            // 이 가져오기는 isCompiling·isUpdating에 잡히지 않으므로 처음 한 번은 StartQuiet초 기다린다.
            SessionState.SetFloat(KReady, (float)EditorApplication.timeSinceStartup + StartQuiet);
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log || msg.StartsWith("[ShadowProtocol]")) return;
            string line = $"  [{type}] {msg.Split('\n')[0]}" + (type == LogType.Exception || type == LogType.Error ? $"\n      {stack.Split('\n')[0]}" : "");
            string cur = SessionState.GetString(KErr, "");
            if (cur.Length < 20000 && !cur.Contains(line)) SessionState.SetString(KErr, cur + line + "\n");
        }

        static void Tick()
        {
            int idx = SessionState.GetInt(KIdx, -1);
            if (idx < 0) { EditorApplication.update -= Tick; return; }
            string phase = SessionState.GetString(KPhase, "enter");
            if (idx >= Cases.Length) { Finish(); return; }
            var c = Cases[idx];
            switch (phase)
            {
                case "enter":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
                    string only = SessionState.GetString(KOnly, "");
                    if (only.Length > 0 && Array.FindIndex(only.Split(','), w => c.name.Contains(w.Trim())) < 0) { SessionState.SetInt(KIdx, idx + 1); return; }
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                    if (EditorApplication.timeSinceStartup < SessionState.GetFloat(KReady, 0f)) return; // 처음 한 번 검색 색인 가져오기가 끝나길 기다림
                    SessionState.SetString(KErr, "");
                    SessionState.SetString(KPhase, "settle");
                    settleFrames = 0;
                    EditorApplication.isPaused = false;
                    EditorApplication.isPlaying = true;
                    break;
                case "settle": // 플레이 모드 진입 뒤 몇 프레임 기다려 씬 초기화가 끝나게 한다
                    if (!EditorApplication.isPlaying) return;
                    if (++settleFrames < 30) return;
                    phaseStart = EditorApplication.timeSinceStartup;
                    SessionState.SetString(KPhase, "run");
                    if (SessionState.GetBool(KAudit, false))
                    {
                        string cn = c.name.Split('(')[0].Trim().Replace(' ', '_');
                        recorder = MotionAuditRecorder.Attach(cn, "Captures/motion_audit");
                        guardRecorders.Clear();
                        foreach (var gn in AuditGuards(c.name)) { var gr = MotionAuditRecorder.AttachGuard(cn, "Captures/motion_audit", gn); if (gr != null) guardRecorders.Add(gr); }
                    }
                    try { c.start(); }
                    catch (Exception e) { Append(c.name, "시작 실패: " + e); Next(idx); }
                    break;
                case "run":
                    if (phaseStart == 0) phaseStart = EditorApplication.timeSinceStartup;
                    bool timedOut = EditorApplication.timeSinceStartup - phaseStart > CaseTimeout;
                    if (EditorApplication.isPlaying && c.running() && !timedOut) return;
                    string rep = "";
                    try { rep = c.report(); } catch (Exception e) { rep = "보고 읽기 실패: " + e.Message; }
                    if (recorder != null) { rep += "\n" + recorder.Flush(); recorder = null; }
                    foreach (var gr in guardRecorders) if (gr != null) rep += "\n[적 " + gr.gameObject.name + "] " + gr.Flush();
                    guardRecorders.Clear();
                    Append(c.name, (timedOut ? $"[실제 시간 {CaseTimeout:0}초 초과로 중단]\n" : "") + (!EditorApplication.isPlaying ? "[플레이 모드가 먼저 끝남]\n" : "") + rep);
                    Next(idx);
                    break;
            }
        }

        static void Append(string name, string body)
        {
            string err = SessionState.GetString(KErr, "");
            string block = $"\n===== {name} =====\n{body.TrimEnd()}\n--- 콘솔 오류·경고 ---\n{(err.Length > 0 ? err : "  없음\n")}";
            SessionState.SetString(KOut, SessionState.GetString(KOut, "") + block);
            Debug.Log("[ShadowProtocol] 플레이 시험 끝: " + name);
        }

        static void Next(int idx)
        {
            SessionState.SetInt(KIdx, idx + 1);
            SessionState.SetString(KPhase, "enter");
            phaseStart = 0;
            EditorApplication.isPlaying = false;
        }

        static void Finish()
        {
            if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
            Directory.CreateDirectory("Captures");
            File.WriteAllText(ReportPath, SessionState.GetString(KOut, ""));
            Debug.Log("[ShadowProtocol] 플레이 시험 보고서: " + Path.GetFullPath(ReportPath));
            bool exit = SessionState.GetBool(KExit, false);
            SessionState.EraseInt(KIdx);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (exit) EditorApplication.Exit(0);
            else ShadowProtocolCommandFile.Done();
        }
    }
}

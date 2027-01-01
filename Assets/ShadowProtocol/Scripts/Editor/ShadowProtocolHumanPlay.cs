using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using ShadowProtocol.Chapters;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 「사람처럼 플레이」(2026-12-26 사용자 "게임 창 조작 승인하게 하지 말고 유니티로 직접 시험해").
    /// 실행판을 화면 조작으로 움직이는 대신, 띄워 둔 편집기 안에서 파일만 읽고 써서 실제 판처럼 플레이한다.
    ///   시작: Captures/cmd/command.txt 에 "humanplay start 1" (또는 Captures/humanplay/cmd.txt, 또는 HumanPlay.Start(1))
    ///   조작: Captures/humanplay/in.txt 에 "#번호 명령; 명령; ..." 한 줄 → 결과 out/번호.jpg · out/번호.txt, ready.txt = 끝낸 번호
    ///   끝:   Captures/humanplay/cmd.txt 에 "stop" (플레이 중에도 읽음) 또는 in.txt 묶음에 "stop"
    /// 실행판 코드는 바꾸지 않는다: 기존 가상 입력(PlayerController · PlayerCombat)과 공개 함수(TryTakedown · ToggleDrag · Whistle · ForceVision · SetTopDown)만 부른다.
    /// 저장은 사용자 진짜 저장(persistentDataPath, 실행판과 같은 곳)을 덮지 않게 Captures/humanplay/save.json으로 돌린다. 흐름(타이틀 → 작전 시작 → 브리핑 → 작전 개시)은 메뉴와 같다.
    /// unityMCP execute_code에서도: ShadowProtocol.EditorTools.HumanPlay.Start(1) / Submit("move 0 1 1.5; shot") / Stop() / Status()
    /// </summary>
    [InitializeOnLoad]
    public static class HumanPlay
    {
        public const string Dir = "Captures/humanplay";
        static string OutDir => Path.Combine(Dir, "out");
        const string KOn = "sp.humanplay.on", KNight = "sp.humanplay.night", KSetup = "sp.humanplay.setup", KOrigPlay = "sp.humanplay.origPlayBehavior", KLast = "sp.humanplay.last";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        // 조작 문법 · 밤 시작 흐름 · 결과 글은 실행판 장치(Scripts/HumanPlayRuntime.cs)와 같은 코드(2026-12-27)
        static readonly HumanPlayCore core = new HumanPlayCore(Dir)
        {
            RealTime = () => EditorApplication.timeSinceStartup,
            IsPaused = () => EditorApplication.isPaused,
            ShotsPending = () => pendingShots.Count > 0,
            RequestShot = RequestShot,
            OnStop = () => Stop(),
        };

        static HumanPlay()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        public static bool On => SessionState.GetBool(KOn, false);

        // ---------------- 시작 · 끝 ----------------

        /// <summary>그 밤을 메뉴처럼 처음부터(새 작전 기준) 시작한다. 이미 플레이 중이면 그 판을 타이틀로 돌려 다시 시작</summary>
        public static string Start(int night, bool tutorial = false)
        {
            SessionState.SetBool("sp.humanplay.tutorial", tutorial); // 2027-01-01: 「start 1 tutorial」 표시가 편집기에서 빠지던 것
            night = Mathf.Clamp(night, 1, 3);
            Directory.CreateDirectory(OutDir);
            SessionState.SetBool(KOn, true);
            SessionState.SetInt(KNight, night);
            SessionState.SetInt(KSetup, 0);
            // 새 판: 지난 결과 · 남은 조작 줄을 비우고 번호를 0부터(첫 묶음은 #1)
            foreach (var f in Directory.GetFiles(OutDir)) { try { File.Delete(f); } catch (IOException) { } }
            foreach (var f in new[] { "in.txt", "ready.txt" }) { var fp = Path.Combine(Dir, f); if (File.Exists(fp)) File.Delete(fp); }
            File.WriteAllText(Path.Combine(Dir, "ready.txt"), "0");
            SessionState.SetInt(KLast, 0); core.lastQueued = 0;
            core.queue.Clear(); core.cur = null; ResetInputsState();
            WriteStatus("시작 중: 밤 " + night);
            if (EditorApplication.isPlaying) { var gm = GameManager.Instance; if (gm != null) gm.QuitToTitle(); return "플레이 중 → 타이틀로 돌려 밤 " + night + " 시작"; }
            PlayUnfocused();
            ShadowProtocolCommandFile.Log("사람플레이: " + FixGameView());
            EditorApplication.isPlaying = true;
            return "플레이 시작(포커스 없이) → 밤 " + night;
        }

        public static string Stop()
        {
            SessionState.SetBool(KOn, false);
            Cleanup();
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            WriteStatus("멈춤");
            return "플레이 끝";
        }

        /// <summary>묶음 하나를 바로 넣는다(번호는 자동). execute_code용. 결과 번호를 돌려준다</summary>
        public static int Submit(string batch)
        {
            int id = Math.Max(SessionState.GetInt(KLast, 0), core.lastQueued) + 1;
            core.Enqueue(id, batch);
            return id;
        }

        public static string Status() => File.Exists(Path.Combine(Dir, "status.txt")) ? File.ReadAllText(Path.Combine(Dir, "status.txt")) : "-";

        static void OnPlayMode(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.ExitingPlayMode && On) { Cleanup(); }
            if (s == PlayModeStateChange.EnteredEditMode) { if (On) { SessionState.SetBool(KOn, false); WriteStatus("플레이 모드 끝남"); } RestorePlayBehavior(); RestoreGameView(); }
        }

        static void Cleanup()
        {
            ResetInputsState();
            var p = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (p != null) { p.UseVirtualInput = false; p.VirtualMove = Vector2.zero; p.VirtualRun = p.VirtualCrouch = p.VirtualSit = false; }
            var pc = PlayerCombat.Instance; if (pc != null) pc.VirtualBlock = false;
            StealthSkills.ForceVision = false;
            ParkourController.AutoVaultForVirtualInput = false;
            // 저장 위치를 원래대로(도메인을 다시 부르지 않는 플레이 설정이면 정적 값이 남아 사용자 플레이가 시험 저장을 쓰게 된다)
            try
            {
                var t = typeof(ChapterRunner);
                t.GetField("savePathOverride", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
                t.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
            }
            catch (Exception e) { Debug.Log("[사람플레이] 저장 위치 되돌리기 실패: " + e.Message); }
            RestorePlayBehavior();
        }

        // ---------------- 플레이 방식(포커스 없이) ----------------

        // ---------------- Game 창 해상도(플레이 동안만 1280×720 고정, 끝나면 원래대로) ----------------
        const string KOrigSize = "sp.humanplay.origSize";
        static object GameViewGroup(out Type gvsType)
        {
            gvsType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameViewSizes");
            var inst = typeof(ScriptableSingleton<>).MakeGenericType(gvsType).GetProperty("instance").GetValue(null);
            var cur = gvsType.GetProperty("currentGroupType", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(inst);
            return gvsType.GetMethod("GetGroup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(inst, new[] { cur });
        }

        static bool SetGameViewIndex(int idx)
        {
            var gvType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var prop = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var cb = gvType.GetMethod("SizeSelectionCallback", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            bool any = false;
            foreach (var v in Resources.FindObjectsOfTypeAll(gvType))
            {
                if (cb != null) cb.Invoke(v, new object[] { idx, null });
                else prop.SetValue(v, idx);
                any = true;
            }
            return any;
        }

        static string FixGameView()
        {
            try
            {
                var group = GameViewGroup(out _);
                var gt = group.GetType();
                int count = (int)gt.GetMethod("GetTotalCount").Invoke(group, null);
                int found = -1;
                for (int i = 0; i < count; i++)
                {
                    var sz = gt.GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
                    var st = sz.GetType();
                    if ((int)st.GetProperty("width").GetValue(sz) == 1280 && (int)st.GetProperty("height").GetValue(sz) == 720 && st.GetProperty("sizeType").GetValue(sz).ToString() == "FixedResolution") { found = i; break; }
                }
                if (found < 0)
                {
                    var sizeType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameViewSize");
                    var enumType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameViewSizeType");
                    var nsz = Activator.CreateInstance(sizeType, Enum.Parse(enumType, "FixedResolution"), 1280, 720, "사람플레이 1280x720");
                    gt.GetMethod("AddCustomSize").Invoke(group, new[] { nsz });
                    found = count;
                }
                var gvType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
                var prop = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                foreach (var v in Resources.FindObjectsOfTypeAll(gvType)) { if (SessionState.GetInt(KOrigSize, -1) < 0) SessionState.SetInt(KOrigSize, (int)prop.GetValue(v)); break; }
                return SetGameViewIndex(found) ? "Game 창 1280×720 고정" : "Game 창 없음";
            }
            catch (Exception e) { return "Game 창 해상도 못 바꿈: " + (e.InnerException ?? e).Message; }
        }

        static void RestoreGameView()
        {
            int orig = SessionState.GetInt(KOrigSize, -1); if (orig < 0) return;
            try { SetGameViewIndex(orig); } catch (Exception e) { Debug.Log("[사람플레이] Game 창 해상도 되돌리기 실패: " + e.Message); }
            SessionState.EraseInt(KOrigSize);
        }

        static void PlayUnfocused()
        {
            try
            {
                var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
                var prop = t?.GetProperty("enterPlayModeBehavior", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop == null) return;
                object val = Enum.Parse(prop.PropertyType, "PlayUnfocused");
                foreach (var v in Resources.FindObjectsOfTypeAll(t))
                {
                    if (SessionState.GetInt(KOrigPlay, -1) < 0) SessionState.SetInt(KOrigPlay, Convert.ToInt32(prop.GetValue(v)));
                    prop.SetValue(v, val);
                }
            }
            catch (Exception e) { Debug.Log("[사람플레이] 포커스 없이 플레이 실패: " + e.Message); }
        }

        static void RestorePlayBehavior()
        {
            int orig = SessionState.GetInt(KOrigPlay, -1); if (orig < 0) return;
            try
            {
                var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
                var prop = t?.GetProperty("enterPlayModeBehavior", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null) foreach (var v in Resources.FindObjectsOfTypeAll(t)) prop.SetValue(v, Enum.ToObject(prop.PropertyType, orig));
            }
            catch { }
            SessionState.EraseInt(KOrigPlay);
        }

        // ---------------- 매 편집기 갱신 ----------------

        static double nextPoll;
        static void Tick()
        {
            if (Application.isBatchMode) return;
            if (EditorApplication.timeSinceStartup >= nextPoll)
            {
                nextPoll = EditorApplication.timeSinceStartup + 0.1;
                PollCmd();
                if (On && EditorApplication.isPlaying) core.PollIn(SessionState.GetInt(KLast, 0));
            }
            if (!On || !EditorApplication.isPlaying) return;
            try
            {
                if (SessionState.GetInt(KSetup, 0) < 3) { Setup(); return; }
                Hold();
                core.Run();
                PendingShots();
            }
            catch (Exception e) { Debug.LogException(e); WriteStatus("오류: " + e.Message); if (core.cur != null) { core.cur.log.AppendLine("오류: " + e.Message); core.FinishBatch(); } }
        }

        /// <summary>Captures/humanplay/cmd.txt: start [밤] / stop (플레이 중에도 읽는다)</summary>
        static void PollCmd()
        {
            string path = Path.Combine(Dir, "cmd.txt");
            if (!File.Exists(path)) return;
            string line;
            try { line = File.ReadAllText(path).Trim(); File.Delete(path); } catch (IOException) { return; }
            ShadowProtocolCommandFile.Log("사람플레이 받음: " + line);
            Command(line);
        }

        /// <summary>"start 1" · "stop" (명령 통로 humanplay 뒤 글자)</summary>
        public static string Command(string arg)
        {
            var p = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string c = p.Length > 0 ? p[0].ToLowerInvariant() : "";
            string r;
            if (c == "start") r = Start(p.Length > 1 && int.TryParse(p[1], out int n) ? n : 1, Array.IndexOf(p, "tutorial") >= 0);
            else if (c == "stop") r = Stop();
            else r = "humanplay 형식: start [밤] / stop";
            ShadowProtocolCommandFile.Log("사람플레이: " + r);
            return r;
        }

        // ---------------- 밤 시작(메뉴와 같은 흐름, 공용 HumanPlayCore.SetupStep) ----------------

        static void Setup()
        {
            int stage = SessionState.GetInt(KSetup, 0);
            int night = SessionState.GetInt(KNight, 1);
            core.Tutorial = SessionState.GetBool("sp.humanplay.tutorial", false);
            int next = core.SetupStep(stage, night, Path.GetFullPath(Path.Combine(Dir, "save.json")));
            if (next == stage) return;
            if (next == 3)
            {
                ShadowProtocolPlaytest.WalkFast(false); // 1배속 · 수직 동기 그대로
                SessionState.SetInt(KSetup, 3);
                ShadowProtocolCommandFile.Log($"사람플레이: 밤 {night} 작전 개시, 가상 입력 켬");
                // 시작 사진 0번
                RequestShot(0, "0", "작전 개시", true);
                return;
            }
            SessionState.SetInt(KSetup, next);
        }

        // ---------------- 묶음 실행(공용 HumanPlayCore.Run) ----------------

        static bool holding;

        static void ResetInputsState()
        {
            core.ResetInputs(); holding = false;
            pendingShots.Clear();
        }

        static void Hold()
        {
            if (!holding) return;
            if (core.queue.Count > 0 || core.cur != null) { holding = false; EditorApplication.isPaused = false; core.AfterHold(); }
        }

        // ---------------- 사진 · 결과 ----------------

        class Shot { public int batch; public string name; public string log; public bool final; public string png; public int frame; public double real; public bool hold; public double received; }
        static readonly List<Shot> pendingShots = new List<Shot>();

        static void RequestShot(int batch, string name, string log, bool final)
        {
            Directory.CreateDirectory(OutDir);
            string png = Path.GetFullPath(Path.Combine(OutDir, name + ".png"));
            if (File.Exists(png)) File.Delete(png);
            ScreenCapture.CaptureScreenshot(png, 1); // Game 창 그대로(화면 덮개 UI 포함) — 프레임 끝에 쓴다
            var s = new Shot { batch = batch, name = name, log = log, final = final, png = png, frame = Time.frameCount, real = EditorApplication.timeSinceStartup };
            if (final && core.cur != null) { s.hold = core.cur.hold; s.received = core.cur.receivedReal; }
            // 글은 지금 상태로(사진과 같은 프레임)
            File.WriteAllText(Path.Combine(OutDir, name + ".txt"), HumanPlayCore.StateText(name, log), new UTF8Encoding(false));
            pendingShots.Add(s);
        }

        static void PendingShots()
        {
            for (int i = pendingShots.Count - 1; i >= 0; i--)
            {
                var s = pendingShots[i];
                bool have = File.Exists(s.png) && new FileInfo(s.png).Length > 0;
                bool late = EditorApplication.timeSinceStartup - s.real > 6.0;
                if (!have && !late) { if (EditorApplication.isPaused) EditorApplication.Step(); continue; }
                string jpg = Path.Combine(OutDir, s.name + ".jpg");
                string note = "";
                if (have)
                {
                    try { note = ToJpg(s.png, jpg); File.Delete(s.png); }
                    catch (IOException) { if (!late) continue; note = "사진 변환 실패"; }
                }
                else note = "사진 없음(Game 창이 그리지 않음)";
                if (note.Length > 0) File.AppendAllText(Path.Combine(OutDir, s.name + ".txt"), note + "\n", new UTF8Encoding(false));
                pendingShots.RemoveAt(i);
                if (s.final)
                {
                    if (s.received > 0) File.AppendAllText(Path.Combine(OutDir, s.name + ".txt"), $"처리 시간(받음 → 결과): {EditorApplication.timeSinceStartup - s.received:0.0}초\n", new UTF8Encoding(false));
                    SessionState.SetInt(KLast, Math.Max(SessionState.GetInt(KLast, 0), s.batch));
                    File.WriteAllText(Path.Combine(Dir, "ready.txt"), s.batch.ToString(Inv));
                    WriteStatus($"묶음 {s.batch} 끝 — 다음 묶음 기다림" + (s.hold ? " (시간 멈춤)" : " (게임은 계속 흐름)"));
                    if (s.hold) { holding = true; EditorApplication.isPaused = true; }
                }
            }
        }

        static string ToJpg(string png, string jpg)
        {
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(png));
            string note = HumanPlayCore.SaveJpg(src, jpg);
            UnityEngine.Object.DestroyImmediate(src);
            return note;
        }

        // ---------------- 기타 ----------------

        static int ReadReady()
        {
            try { string r = Path.Combine(Dir, "ready.txt"); return File.Exists(r) && int.TryParse(File.ReadAllText(r).Trim(), out int n) ? n : 0; } catch { return 0; }
        }

        static void WriteStatus(string s) => core.WriteStatus(s);
    }
}

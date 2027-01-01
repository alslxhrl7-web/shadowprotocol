using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using ShadowProtocol.Chapters;

namespace ShadowProtocol
{
    /// <summary>
    /// 「사람처럼 플레이」 공용 부분(2026-12-27). 편집기 장치(Editor/ShadowProtocolHumanPlay.cs)와 실행판 장치(HumanPlayRuntime)가 같은 코드를 쓴다:
    /// 조작 문법(in.txt 한 줄 묶음) 해석 · 실행, 밤 시작 흐름(타이틀 → 작전 시작/이어 하기 → 브리핑 → 작전 개시), 결과 글, 단추 누르기, 사진 1280×720 줄이기.
    /// 쓰는 쪽은 실제 시각 · 일시정지 · 사진 찍기 · 끝내기만 채운다.
    /// </summary>
    public sealed class HumanPlayCore
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public readonly string Dir;
        public string OutDir => Path.Combine(Dir, "out");
        public HumanPlayCore(string dir) { Dir = dir; }
        /// <summary>2026-12-27 10차: 「start N tutorial」이면 true — 첫째 밤 기본 조작 연습을 돈다. 기본은 건너뛰고 바로 본편(예전 시험 그대로)</summary>
        public bool Tutorial;

        // ---------------- 쓰는 쪽이 채우는 것 ----------------
        public Func<double> RealTime;                       // 실제 시각(초): 편집기 timeSinceStartup · 실행판 realtimeSinceStartup
        public Func<bool> IsPaused = () => false;           // 편집기 일시정지(hold) 동안 카메라 돌리기를 멈춘다
        public Func<bool> ShotsPending = () => false;       // 찍는 중인 사진이 있으면 다음 명령을 기다린다
        public Action<int, string, string, bool> RequestShot; // (묶음 번호, 사진 이름, 명령 기록, 묶음 끝 사진)
        public Action OnStop;                               // 묶음 안 stop

        // ---------------- 밤 시작(메뉴와 같은 흐름) ----------------

        double setupAt;
        /// <summary>단계 0 타이틀 기다림 → 1 브리핑(사람이 읽는 1.5초) → 2 작전 개시 뒤 플레이 기다림 → 3 가상 입력 켬. 새 단계를 돌려준다</summary>
        public int SetupStep(int stage, int night, string savePath)
        {
            var gm = GameManager.Instance;
            if (gm == null || GameUI.Instance == null) return stage;
            double now = RealTime();
            if (stage == 0)
            {
                if (gm.Flow != GameManager.FlowState.Title)
                {
                    // 앞 판의 정적 상태(Session.Started)로 타이틀을 건너뛰었으면 타이틀로 돌린다
                    if (now > setupAt) { setupAt = now + 3; gm.QuitToTitle(); }
                    return 0;
                }
                foreach (var f in new[] { savePath, savePath + ".bak", savePath + ".tmp" }) if (File.Exists(f)) File.Delete(f);
                ChapterRunner.UseTestSave(savePath);
                TutorialStage.AutoSkip = !Tutorial;
                if (night == 1) ChapterRunner.NewCampaign(); // 타이틀 「작전 시작」과 같다
                else
                {
                    // 새 작전 기준으로 그 밤까지 왔다고 치고 「이어 하기」(앞 밤의 명단 · 배운 것은 비움, 밤 사이 장면은 본 것으로)
                    ChapterRunner.Data.next = night; ChapterRunner.Data.interludeSeen = night - 1;
                    ChapterRunner.ContinueCampaign();
                }
                if (!OpeningCinematic.Wanted) OpeningCinematic.Disarm(); // 2026-12-27: 사람플레이는 오프닝 없이 바로(실행 옵션 -opening · -opening-shots를 줬을 때만 재생)
                gm.OpenBriefing();
                setupAt = now + 1.5; // 사람이 브리핑을 읽고 누르는 시간
                WriteStatus("브리핑: 밤 " + night);
                return 1;
            }
            if (stage == 1)
            {
                if (now < setupAt || OpeningCinematic.Playing) return 1; // 오프닝을 켠 판은 장면이 끝난 뒤에 누른다
                if (!ClickButton("작전 개시")) gm.StartMission();
                return 2;
            }
            if (stage == 2)
            {
                if (gm.Flow != GameManager.FlowState.Playing) return 2;
                var p = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                if (p == null) return 2;
                Time.timeScale = 1f;
                p.UseVirtualInput = true; p.VirtualMoveIsWorld = false;
                p.VirtualMove = Vector2.zero; p.VirtualRun = p.VirtualCrouch = p.VirtualSit = false;
                ParkourController.AutoVaultForVirtualInput = true; // 실제 판처럼 달리면 낮은 장애물을 저절로 넘는다
                WriteStatus($"플레이 중: 밤 {night} (묶음 받을 준비)");
                return 3;
            }
            return stage;
        }

        // ---------------- 묶음 받기 ----------------

        public class Batch { public int id; public List<string> cmds = new List<string>(); public int idx; public StringBuilder log = new StringBuilder(); public double receivedReal; public int shotN; public bool hold; }
        public readonly Queue<Batch> queue = new Queue<Batch>();
        public Batch cur;
        public int lastQueued;
        static readonly Regex Head = new Regex(@"^\s*#(\d+)\s*(.*)$");

        /// <summary>in.txt에서 아직 받지 않은 번호(lastDone · 이미 받은 번호보다 큰 것)를 줄에 넣는다</summary>
        public void PollIn(int lastDone)
        {
            string path = Path.Combine(Dir, "in.txt");
            if (!File.Exists(path)) return;
            string text;
            try { text = File.ReadAllText(path); } catch (IOException) { return; }
            foreach (var raw in text.Split('\n'))
            {
                var m = Head.Match(raw.Trim());
                if (!m.Success) continue;
                int id = int.Parse(m.Groups[1].Value, Inv);
                if (id <= lastDone || id <= lastQueued) continue; // 이미 받은 번호
                Enqueue(id, m.Groups[2].Value);
            }
        }

        public void Enqueue(int id, string body)
        {
            var b = new Batch { id = id, receivedReal = RealTime() };
            foreach (var c in body.Split(';')) { var s = c.Trim(); if (s.Length > 0) b.cmds.Add(s); }
            queue.Enqueue(b); lastQueued = id;
        }

        // ---------------- 묶음 실행 ----------------

        // 지금 걸려 있는 시간 명령
        float waitUntil = -1f; int waitFrame = -1;
        float moveUntil = -1f, blockUntil = -1f, visionUntil = -1f, topDownUntil = -1f;
        bool lookActive; float lookT, lookDur; float lookYaw0, lookPitch0, lookDYaw, lookDPitch;

        public void ResetInputs()
        {
            waitUntil = -1f; waitFrame = -1; moveUntil = blockUntil = visionUntil = topDownUntil = -1f; lookActive = false;
        }

        /// <summary>시간을 멈췄다(hold) 풀었을 때: 두 프레임 뒤에 실행(멈춰 있던 동안 실제 시각이 다음 프레임에 한꺼번에 건너뛰므로)</summary>
        public void AfterHold() { waitUntil = -1f; waitFrame = Time.frameCount + 2; }

        public void Run()
        {
            var p = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (p == null) return;
            if (!p.UseVirtualInput) { p.UseVirtualInput = true; } // 체크포인트 · 다시 시작으로 씬이 다시 불렸을 때
            UpdateHeld(p);
            if (cur == null)
            {
                if (queue.Count == 0) return;
                cur = queue.Dequeue();
                WriteStatus($"묶음 {cur.id} 실행 중");
            }
            // 한 갱신에 시간이 들지 않는 명령은 이어서, 시간이 드는 명령은 끝날 때까지 기다린다
            for (int guard = 0; guard < 32; guard++)
            {
                if (Now < waitUntil || Time.frameCount < waitFrame || lookActive || ShotsPending()) return;
                if (cur == null) return; // 2026-12-26 Fable 7차 11번: 앞 명령(stop · 플레이 끝)이 묶음을 비우면 다음 반복에서 cur.idx를 읽어 NullReference가 났다
                if (cur.idx >= cur.cmds.Count) { FinishBatch(); return; }
                string c = cur.cmds[cur.idx++];
                try { Exec(c, p); }
                catch (Exception e) { cur.log.AppendLine($"[{c}] 실패: {e.Message}"); }
            }
        }

        static float F(string[] a, int i, float d) => a.Length > i && float.TryParse(a[i], NumberStyles.Float, Inv, out float v) ? v : d;
        /// <summary>대기 · 누르고 있기는 실제 시간으로 잰다(위에서 보기 · 일시정지에서 게임 시간이 멈춰도 사람 손은 흐른다). 편집기 일시정지(hold)에서는 이것도 멈춘다</summary>
        static float Now => Time.unscaledTime;
        void After(float seconds, int frames = 1) { waitUntil = Now + seconds; waitFrame = Time.frameCount + frames; }

        void Exec(string c, PlayerController p)
        {
            var a = c.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string k = a[0].ToLowerInvariant();
            var gm = GameManager.Instance;
            var pc = PlayerCombat.Instance;
            var tools = p.GetComponent<PlayerTools>();
            var tpc = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCamera>();
            cur.log.AppendLine($"{Time.time:0.00} {c}");
            switch (k)
            {
                case "move": // move x y [초]: 카메라 기준(x 오른쪽, y 앞). 초가 없으면 다음 move까지 계속 누르고 있음
                    p.VirtualMove = new Vector2(F(a, 1, 0f), F(a, 2, 0f));
                    if (a.Length > 3) { float s = F(a, 3, 0f); moveUntil = Now + s; After(s); }
                    else moveUntil = -1f;
                    break;
                case "run":
                    p.VirtualRun = a.Length < 2 || a[1] != "off";
                    if (p.VirtualRun) p.VirtualCrouch = p.VirtualSit = false; // 실제 판도 Shift를 누르면 앉기가 풀린다
                    break;
                case "crouch": // crouch [toggle|on|off]
                    {
                        string m = a.Length > 1 ? a[1] : "toggle";
                        bool v = m == "on" ? true : m == "off" ? false : !(p.VirtualCrouch || p.VirtualSit);
                        p.VirtualCrouch = v; p.VirtualSit = false; if (v) p.VirtualRun = false;
                        After(0f, 2);
                    }
                    break;
                case "look": // look 좌우° 위아래°: 0.25초에 걸쳐(사람 마우스처럼, 위아래는 +가 위)
                    if (tpc != null)
                    {
                        lookYaw0 = tpc.Yaw; lookPitch0 = tpc.Pitch; lookDYaw = F(a, 1, 0f); lookDPitch = -F(a, 2, 0f);
                        lookDur = Mathf.Clamp(0.12f + Mathf.Abs(lookDYaw) / 600f, 0.2f, 0.35f); lookT = 0f; lookActive = true;
                    }
                    break;
                case "wait":
                    After(F(a, 1, 0.5f));
                    break;
                case "attack":
                    if (pc != null) pc.VirtualAttack = true;
                    After(0.12f, 2); // 사람이 연달아 누르는 간격
                    break;
                case "block": // block 초 / block on / block off
                    if (pc == null) break;
                    if (a.Length > 1 && a[1] == "on") { pc.VirtualBlock = true; blockUntil = -1f; }
                    else if (a.Length > 1 && a[1] == "off") { pc.VirtualBlock = false; blockUntil = -1f; }
                    else { float s = F(a, 1, 0.5f); pc.VirtualBlock = true; blockUntil = Now + s; After(s); }
                    break;
                case "dodge": // Space: 전투 중엔 구르기, 밖에서는 뛰어넘기(실제 판과 같다)
                    // 2026-12-29 C1: 전투 밖 Space는 파쿠르에만 쓴다(예전엔 구르기 입력도 함께 넣어 남아 있다가 첫 피격 순간 굴렀다. PlayerCombat도 쓰이지 않은 누름을 지운다)
                    if (pc != null && pc.InCombat) pc.VirtualDodge = true;
                    else { var pk = p.GetComponent<ParkourController>(); if (pk != null) pk.TryAction(); }
                    After(0.1f, 2);
                    break;
                case "e": // E: 숨통 끊기(전투) · 암살/덮치기 · 퍼즐 물건
                    if (pc != null) pc.VirtualFinisher = true;
                    if (tools != null && p.InputEnabled && !tools.TryTakedown() && tools.Dragging == null)
                    {
                        var pi = PuzzleInteractable.Nearest(p.transform.position);
                        if (pi != null) pi.Interact(tools);
                    }
                    After(0.1f, 2);
                    break;
                case "f":
                    if (tools != null && p.InputEnabled) cur.log.AppendLine("  끌기 " + (tools.ToggleDrag() ? "바뀜" : "안 됨"));
                    After(0.05f, 2);
                    break;
                case "q": // q 초: 고스트 비전 누르고 있기 / q on · q off: 누른 채로 다른 명령(사진 등)
                    if (a.Length > 1 && a[1] == "on") { StealthSkills.ForceVision = true; visionUntil = -1f; After(0.3f, 2); }
                    else if (a.Length > 1 && a[1] == "off") { StealthSkills.ForceVision = false; visionUntil = -1f; }
                    else { float s = F(a, 1, 1f); StealthSkills.ForceVision = true; visionUntil = Now + s; After(s); }
                    break;
                case "z":
                    {
                        var ss = StealthSkills.Instance;
                        bool ok = ss != null && GameManager.GameplayActive && p.InputEnabled && ss.Whistle();
                        cur.log.AppendLine("  휘파람 " + (ok ? "불었음" : "안 됨(재사용 대기 · 조작 불가)"));
                        After(0.05f, 2);
                    }
                    break;
                case "tab": // tab 초: 위에서 보기 켜고 그 시간 뒤 끔(초 없으면 켜고 끄기만)
                    if (tpc != null && GameManager.GameplayActive)
                    {
                        ToggleTopDown(tpc);
                        if (a.Length > 1) { float s = F(a, 1, 1.5f); topDownUntil = Now + s; After(s); }
                        else After(0.05f, 2);
                    }
                    break;
                case "shot":
                    RequestShot(cur.id, cur.id + "_" + (++cur.shotN), "묶음 중 사진", false);
                    break;
                case "pause":
                    if (gm != null) gm.Pause();
                    After(0f, 2);
                    break;
                case "resume":
                    if (gm != null) gm.Resume();
                    After(0f, 2);
                    break;
                case "menu": // menu 단추이름(일부 글자도 됨)
                    {
                        string name = c.Substring(c.IndexOf(' ') + 1).Trim().Trim('「', '」', '"');
                        bool ok = ClickButton(name);
                        cur.log.AppendLine("  단추 " + name + (ok ? " 누름" : " 못 찾음: " + VisibleButtons()));
                        After(0.3f, 3);
                    }
                    break;
                case "goto": // goto x z [몸 방향°]: 2026-12-27 재현용 — 주인공을 그 자리 바닥으로 옮기고 카메라를 등 뒤로(문제 자리를 바로 시험)
                    {
                        float gx = F(a, 1, p.transform.position.x), gz = F(a, 2, p.transform.position.z);
                        Vector3 to = new Vector3(gx, p.transform.position.y + 0.5f, gz);
                        if (Physics.Raycast(new Vector3(gx, p.transform.position.y + 3f, gz), Vector3.down, out var gh, 8f, ~0, QueryTriggerInteraction.Ignore)) to.y = gh.point.y + 0.02f;
                        var cc = p.GetComponent<CharacterController>();
                        if (cc != null) cc.enabled = false;
                        p.transform.position = to;
                        if (a.Length > 3) p.transform.rotation = Quaternion.Euler(0f, F(a, 3, 0f), 0f);
                        if (cc != null) cc.enabled = true;
                        if (tpc != null) tpc.SnapBehindPlayer();
                        cur.log.AppendLine(System.FormattableString.Invariant($"  옮김 ({to.x:0.00}, {to.y:0.00}, {to.z:0.00})"));
                        After(0.3f, 3);
                    }
                    break;
                case "hold": // 묶음이 끝나면 다음 묶음까지 시간을 멈춘다(편집기만)
                    cur.hold = true;
                    break;
                case "stop":
                    cur.log.AppendLine("  플레이 끝");
                    File.WriteAllText(Path.Combine(OutDir, cur.id + ".txt"), StateText(cur.id.ToString(), cur.log.ToString()), new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(Dir, "ready.txt"), cur.id.ToString(Inv));
                    cur = null;
                    OnStop();
                    break;
                default:
                    cur.log.AppendLine("  모르는 명령: " + k);
                    break;
            }
        }

        void UpdateHeld(PlayerController p)
        {
            float t = Now;
            if (moveUntil > 0f && t >= moveUntil) { p.VirtualMove = Vector2.zero; moveUntil = -1f; }
            var pc = PlayerCombat.Instance;
            if (blockUntil > 0f && t >= blockUntil) { if (pc != null) pc.VirtualBlock = false; blockUntil = -1f; }
            if (visionUntil > 0f && t >= visionUntil) { StealthSkills.ForceVision = false; visionUntil = -1f; }
            var tpc = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCamera>();
            if (topDownUntil > 0f && t >= topDownUntil) { if (tpc != null && tpc.IsTopDown) ToggleTopDown(tpc); topDownUntil = -1f; }
            if (lookActive && tpc != null)
            {
                lookT += Time.unscaledDeltaTime > 0f ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;
                if (IsPaused()) return;
                float u = Mathf.Clamp01(lookT / lookDur); u = u * u * (3f - 2f * u);
                tpc.SetAngles(lookYaw0 + lookDYaw * u, lookPitch0 + lookDPitch * u);
                MarkLook(tpc);
                if (lookT >= lookDur) lookActive = false;
            }
        }

        static FieldInfo fLastLook, fMissionWait, fMissionAge;
        static void MarkLook(ThirdPersonCamera tpc)
        {
            // 마우스를 움직인 것처럼(카메라 저절로 돌아가기가 바로 끼어들지 않게)
            if (fLastLook == null) fLastLook = typeof(ThirdPersonCamera).GetField("lastLookInput", BindingFlags.Instance | BindingFlags.NonPublic);
            fLastLook?.SetValue(tpc, Time.unscaledTime);
        }

        static void ToggleTopDown(ThirdPersonCamera tpc)
        {
            tpc.SetTopDown(!tpc.IsTopDown);
            // GameUI가 Tab을 받았을 때처럼 「이번 밤 할 일」 카드를 다시 띄운다
            var ui = GameUI.Instance; if (ui == null) return;
            if (fMissionWait == null) fMissionWait = typeof(GameUI).GetField("missionWait", BindingFlags.Instance | BindingFlags.NonPublic);
            if (fMissionAge == null) fMissionAge = typeof(GameUI).GetField("missionAge", BindingFlags.Instance | BindingFlags.NonPublic);
            fMissionWait?.SetValue(ui, -1f);
            fMissionAge?.SetValue(ui, tpc.IsTopDown ? 0f : -1f);
        }

        public void FinishBatch()
        {
            if (cur == null) return;
            var b = cur;
            RequestShot(b.id, b.id.ToString(), b.log.ToString(), true);
            cur = null;
        }

        // ---------------- 사진 · 결과 글 ----------------

        /// <summary>찍은 화면을 1280×720 jpg로 쓴다. 화면비가 16:9가 아니면 자르지 않고(HUD가 잘리지 않게) 검은 띠를 둘러 맞춘다. 크기가 달랐으면 메모를 돌려준다</summary>
        public static string SaveJpg(Texture2D src, string jpg)
        {
            int w = src.width, h = src.height;
            const int W = 1280, H = 720;
            var rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            float aspect = (float)w / h, want = (float)W / H;
            int dw = W, dh = H;
            if (aspect > want) dh = Mathf.RoundToInt(W / aspect); else if (aspect < want) dw = Mathf.RoundToInt(H * aspect);
            var prev = RenderTexture.active;
            RenderTexture.active = rt; GL.Clear(true, true, Color.black);
            Graphics.SetRenderTarget(rt);
            GL.PushMatrix(); GL.LoadPixelMatrix(0, W, H, 0);
            Graphics.DrawTexture(new Rect((W - dw) / 2, (H - dh) / 2, dw, dh), src);
            GL.PopMatrix();
            var dst = new Texture2D(W, H, TextureFormat.RGB24, false);
            dst.ReadPixels(new Rect(0, 0, W, H), 0, 0); dst.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(jpg, dst.EncodeToJPG(88));
            UnityEngine.Object.DestroyImmediate(dst);
            return w == W && h == H ? "" : $"원래 화면 {w}×{h} → 1280×720\n";
        }

        static readonly Regex Tags = new Regex("<[^>]+>");
        public static string StateText(string name, string log)
        {
            var sb = new StringBuilder();
            var gm = GameManager.Instance;
            var p = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var pc = PlayerCombat.Instance;
            var tpc = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCamera>();
            sb.AppendLine($"사진 {name}.jpg  시각 {DateTime.Now:HH:mm:ss}  게임 시간 {Time.time:0.0}s  작전 경과 {(gm != null ? gm.Elapsed : 0f):0.0}s  밤 {(int)ChapterRunner.Active}");
            if (gm != null) sb.AppendLine($"흐름 {gm.Flow}  결과 {gm.CurrentResult}  단계 {gm.Phase}  발각 {gm.Detections}회");
            if (pc != null) sb.AppendLine($"체력 {pc.Health:0}/{CombatSettings.Current.playerHealth:0} ({pc.Health01 * 100f:0}%)  전투 {(pc.InCombat ? "예" : "아니오")}  막기 {(pc.VirtualBlock ? "누름" : "-")}");
            if (p != null)
            {
                sb.AppendLine($"위치 ({p.transform.position.x:0.0}, {p.transform.position.y:0.0}, {p.transform.position.z:0.0})  몸 방향 {p.transform.eulerAngles.y:0}°  카메라 좌우 {(tpc != null ? tpc.Yaw : 0f):0}° 위아래 {(tpc != null ? tpc.Pitch : 0f):0}°{(tpc != null && tpc.IsTopDown ? " (위에서 보기)" : "")}");
                sb.AppendLine($"자세 {(p.IsCrouching ? "앉음" : p.IsRunning ? "달림" : p.IsMoving ? "걸음" : "섬")}  노출 배율 {p.VisibilityExposure:0.00}  소음 반경 {p.CurrentNoiseRadius:0.0}m  누르는 방향 ({p.VirtualMove.x:0.0},{p.VirtualMove.y:0.0})");
                // 2026-12-27 1차 실행판 확인 3번 진단: 1초 안에 옆에서 막은 충돌체
                if (Time.time - p.LastBlockTime < 1f) sb.AppendLine(System.FormattableString.Invariant($"막은 것 {p.LastBlockName}  닿은 점 ({p.LastBlockPoint.x:0.00}, {p.LastBlockPoint.y:0.00}, {p.LastBlockPoint.z:0.00})  면 방향 ({p.LastBlockNormal.x:0.00}, {p.LastBlockNormal.z:0.00})  {Time.time - p.LastBlockTime:0.00}초 전"));
            }
            sb.AppendLine($"쓰러뜨림 {KillLedger.Knockouts}  죽임 {KillLedger.Kills}");
            // 탐지
            GuardAI top = null; int alert = 0, awake = 0;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.IsDead) continue;
                awake++; if (g.State == GuardState.Alert) alert++;
                if (top == null || g.Suspicion > top.Suspicion) top = g;
            }
            if (top != null && p != null) sb.AppendLine($"탐지 최고 {top.Suspicion * 100f:0}% — {top.gameObject.name} ({top.State}, {Vector3.Distance(top.transform.position, p.transform.position):0.0}m)  깨어 있는 경비 {awake}  경계 중 {alert}");
            if (p != null) sb.AppendLine("가까운 경비(30m 안, 방향은 카메라 기준 · 오른쪽 +): " + NearGuards(p, tpc));
            var tools = p != null ? p.GetComponent<PlayerTools>() : null;
            if (tools != null)
            {
                sb.AppendLine($"안내 {(string.IsNullOrEmpty(tools.Prompt) ? "-" : Tags.Replace(tools.Prompt, ""))}  암살 대상 {(tools.TakedownTarget != null ? tools.TakedownTarget.name : "-")}  끌기 {(tools.Dragging != null ? tools.Dragging.name : tools.DragCandidate != null ? "가능: " + tools.DragCandidate.name : "-")}");
            }
            if (pc != null && pc.FinisherTarget != null) sb.AppendLine("숨통 끊기 대상: " + pc.FinisherTarget.name);
            if (gm != null) sb.AppendLine($"목표 {gm.CurrentObjective}" + (gm.Banner != null ? "  알림 " + Tags.Replace(gm.Banner, "") : ""));
            sb.AppendLine("화면 글자: " + ScreenText());
            if (!string.IsNullOrEmpty(log)) { sb.AppendLine("--- 실행한 명령 ---"); sb.Append(log); }
            return sb.ToString();
        }

        /// <summary>가까운 경비: 이름 거리 방향(카메라가 보는 쪽 기준 각도, look에 그대로 넣으면 그쪽을 본다) 상태 탐지 · 나에게 등을 보이는지</summary>
        static string NearGuards(PlayerController p, ThirdPersonCamera tpc)
        {
            var list = new List<KeyValuePair<float, string>>();
            float camYaw = tpc != null ? tpc.Yaw : p.transform.eulerAngles.y;
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                Vector3 d = g.transform.position - p.transform.position; d.y = 0f;
                float dist = d.magnitude; if (dist > 30f) continue;
                float bearing = Mathf.DeltaAngle(camYaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                // 경비가 보는 쪽과 나를 향한 쪽의 각: 120° 넘으면 등을 보임
                Vector3 gf = g.transform.forward; gf.y = 0f;
                float face = Vector3.Angle(gf, -d);
                string facing = face > 120f ? "등 보임" : face < 60f ? "이쪽 봄" : "옆 보임";
                string st = g.IsDead ? "죽음" : g.IsKnockedOut ? "쓰러짐" : $"{g.State} {g.Suspicion * 100f:0}% {facing}";
                list.Add(new KeyValuePair<float, string>(dist, $"{g.gameObject.name} {dist:0.0}m {bearing:+0;-0}° {st}"));
            }
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            if (list.Count == 0) return "없음";
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count && i < 6; i++) sb.Append(i > 0 ? " | " : "").Append(list[i].Value);
            return sb.ToString();
        }

        /// <summary>화면에 지금 보이는 UI 글자(투명 · 꺼진 것 제외, 위에서 아래 차례)</summary>
        static string ScreenText()
        {
            var items = new List<KeyValuePair<float, string>>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Exclude))
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.color.a < 0.05f || t.canvasRenderer.GetAlpha() < 0.05f) continue;
                float a = 1f;
                foreach (var g in t.GetComponentsInParent<CanvasGroup>()) { a *= g.alpha; if (g.ignoreParentGroups) break; }
                if (a < 0.05f) continue;
                string s = Tags.Replace(t.text, "").Replace("\n", " / ").Trim();
                if (s.Length == 0) continue;
                Vector3 sp = t.rectTransform.position;
                items.Add(new KeyValuePair<float, string>(-sp.y * 10000f + sp.x, s));
            }
            items.Sort((x, y) => x.Key.CompareTo(y.Key));
            var sb = new StringBuilder();
            foreach (var kv in items) sb.Append("[").Append(kv.Value).Append("] ");
            return sb.ToString();
        }

        // ---------------- 단추 ----------------

        static bool ButtonVisible(UnityEngine.UI.Button b)
        {
            if (b == null || !b.isActiveAndEnabled || !b.interactable) return false;
            foreach (var g in b.GetComponentsInParent<CanvasGroup>()) { if (g.alpha < 0.05f || !g.interactable) return false; if (g.ignoreParentGroups) break; }
            return true;
        }

        static string Label(UnityEngine.UI.Button b) { var t = b.GetComponentInChildren<UnityEngine.UI.Text>(); return t != null ? Tags.Replace(t.text, "").Trim() : b.name; }

        public static bool ClickButton(string name)
        {
            UnityEngine.UI.Button hit = null;
            foreach (var b in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude))
            {
                if (!ButtonVisible(b)) continue;
                string l = Label(b);
                if (l == name) { hit = b; break; }
                if (hit == null && l.Replace(" ", "").Contains(name.Replace(" ", ""))) hit = b;
            }
            if (hit == null) return false;
            hit.onClick.Invoke();
            return true;
        }

        static string VisibleButtons()
        {
            var sb = new StringBuilder();
            foreach (var b in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude)) if (ButtonVisible(b)) sb.Append("「").Append(Label(b)).Append("」");
            return sb.Length > 0 ? sb.ToString() : "(보이는 단추 없음)";
        }

        public void WriteStatus(string s)
        {
            try { Directory.CreateDirectory(Dir); File.WriteAllText(Path.Combine(Dir, "status.txt"), $"{DateTime.Now:HH:mm:ss} {s}\n", new UTF8Encoding(false)); } catch { }
        }
    }

    /// <summary>
    /// 실행판에서 「사람처럼 플레이」(2026-12-27 사용자 "렉 있는 편집기 말고 실행판 하나를 만들어 거기서 렉 없이 하라").
    /// 실행 옵션으로만 켜진다: GHOST-7.exe -humanplay "폴더" [-night 1]. 옵션이 없으면 아무것도 만들지도 읽지도 않는다(일반 플레이 · 제출판에 영향 없음).
    /// 편집기 장치와 같은 조작 문법 · 같은 결과 파일(in.txt, out/번호.jpg · .txt, ready.txt, status.txt, cmd.txt). 화면에 글자 · 표시를 더하지 않는다.
    /// 저장은 그 폴더의 save.json. 묶음 안 stop 또는 cmd.txt의 stop이면 결과를 쓰고 게임을 끝낸다.
    /// </summary>
    public sealed class HumanPlayRuntime : MonoBehaviour
    {
        HumanPlayCore core;
        int stage, night = 1, lastDone, shooting;
        float nextPoll;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            string dir = null; int n = 1;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-humanplay" && !args[i + 1].StartsWith("-")) dir = args[i + 1];
                if (args[i] == "-night") int.TryParse(args[i + 1], out n);
            }
            if (dir == null) return;
            var go = new GameObject("HumanPlayRuntime");
            DontDestroyOnLoad(go);
            var hp = go.AddComponent<HumanPlayRuntime>();
            hp.Begin(Path.GetFullPath(dir), n);
            hp.core.Tutorial = Array.IndexOf(args, "-tutorial") >= 0; // 2026-12-27 10차: 실행 인자 -tutorial이면 첫째 밤 기본 조작 연습을 돈다(기본은 건너뜀)
        }

        /// <summary>그 밤을 새 작전 기준으로 처음부터. 지난 결과 · 남은 조작 줄을 비우고 번호를 0부터(첫 묶음은 #1)</summary>
        void Begin(string dir, int n)
        {
            if (core == null)
            {
                core = new HumanPlayCore(dir)
                {
                    RealTime = () => Time.realtimeSinceStartupAsDouble,
                    ShotsPending = () => shooting > 0,
                    RequestShot = RequestShot,
                    OnStop = Quit,
                };
                Application.runInBackground = true; // 창을 내려 둬도(초점 없이) 게임이 흐르게
            }
            night = Mathf.Clamp(n, 1, 3);
            Directory.CreateDirectory(core.OutDir);
            foreach (var f in Directory.GetFiles(core.OutDir)) { try { File.Delete(f); } catch (IOException) { } }
            string inTxt = Path.Combine(core.Dir, "in.txt"); if (File.Exists(inTxt)) File.Delete(inTxt);
            File.WriteAllText(Path.Combine(core.Dir, "ready.txt"), "0");
            lastDone = 0; core.lastQueued = 0; core.queue.Clear(); core.cur = null; core.ResetInputs();
            stage = 0;
            core.WriteStatus("시작 중: 밤 " + night);
        }

        void Update()
        {
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + 0.1f;
                if (PollCmd()) return;
                core.PollIn(lastDone);
            }
            try
            {
                if (stage < 3)
                {
                    stage = core.SetupStep(stage, night, Path.Combine(core.Dir, "save.json"));
                    if (stage == 3) RequestShot(0, "0", "작전 개시", true); // 시작 사진 0번
                    return;
                }
                core.Run();
            }
            catch (Exception e) { Debug.LogException(e); core.WriteStatus("오류: " + e.Message); if (core.cur != null) { core.cur.log.AppendLine("오류: " + e.Message); core.FinishBatch(); } }
        }

        /// <summary>cmd.txt: start [밤] / stop (플레이 중에도 읽는다). 끝내면 true</summary>
        bool PollCmd()
        {
            string path = Path.Combine(core.Dir, "cmd.txt");
            if (!File.Exists(path)) return false;
            string line;
            try { line = File.ReadAllText(path).Trim(); File.Delete(path); } catch (IOException) { return false; }
            var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string c = p.Length > 0 ? p[0].ToLowerInvariant() : "";
            if (c == "stop") { Quit(); return true; }
            if (c == "start") { Begin(core.Dir, p.Length > 1 && int.TryParse(p[1], out int n) ? n : 1); core.Tutorial = Array.IndexOf(p, "tutorial") >= 0; }
            else core.WriteStatus("cmd.txt 형식: start [밤] [tutorial] / stop");
            return false;
        }

        void Quit()
        {
            core.WriteStatus("멈춤(게임 끝냄)");
            enabled = false;
            Application.Quit();
        }

        // ---------------- 사진 ----------------

        void RequestShot(int batch, string name, string log, bool final)
        {
            Directory.CreateDirectory(core.OutDir);
            bool hold = false; double received = 0;
            if (final && core.cur != null) { hold = core.cur.hold; received = core.cur.receivedReal; }
            // 글은 지금 상태로(사진과 같은 프레임)
            File.WriteAllText(Path.Combine(core.OutDir, name + ".txt"), HumanPlayCore.StateText(name, log), new UTF8Encoding(false));
            shooting++;
            StartCoroutine(Capture(batch, name, final, hold, received));
        }

        IEnumerator Capture(int batch, string name, bool final, bool hold, double received)
        {
            yield return new WaitForEndOfFrame(); // 화면 덮개 UI까지 그린 뒤
            string txt = Path.Combine(core.OutDir, name + ".txt");
            string note;
            Texture2D tex = null;
            try { tex = ScreenCapture.CaptureScreenshotAsTexture(); note = HumanPlayCore.SaveJpg(tex, Path.Combine(core.OutDir, name + ".jpg")); }
            catch (Exception e) { note = "사진 실패: " + e.Message + "\n"; }
            if (tex != null) Destroy(tex);
            if (hold) note += "hold: 실행판에서는 시간을 멈추지 않음\n";
            if (final && received > 0) note += $"처리 시간(받음 → 결과): {Time.realtimeSinceStartupAsDouble - received:0.0}초\n";
            if (note.Length > 0) File.AppendAllText(txt, note, new UTF8Encoding(false));
            shooting--;
            if (!final) yield break;
            lastDone = Math.Max(lastDone, batch);
            File.WriteAllText(Path.Combine(core.Dir, "ready.txt"), batch.ToString(HumanPlayCore.Inv));
            core.WriteStatus($"묶음 {batch} 끝 — 다음 묶음 기다림 (게임은 계속 흐름)");
        }
    }
}

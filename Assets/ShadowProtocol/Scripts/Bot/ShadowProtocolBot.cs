using System;
using System.Collections.Generic;
using System.Text;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 플레이 테스트 봇(에디터 전용). 플레이 모드를 일시정지한 채 한 프레임씩 진행(EditorApplication.Step)하며
    /// 가상 입력으로 플레이어를 움직인다. 이동 전에 경비 순찰을 NavMesh 경로로 앞질러 예측해 시야(각도·거리·밝기·가림)에
    /// 걸리지 않을 때만 출발하고, 아니면 기다리거나 직전 안전 지점으로 물러난다.
    /// 퍼즐은 정답 API로 풀되 키패드는 UI 흐름(숫자 버튼 → 입력)을 그대로 거친다.
    /// 2026-12-11: 빌드 게임에서도 돌도록 Scripts/Bot으로 옮겼다(네임스페이스는 기존 참조 때문에 그대로).
    /// 에디터는 Run()이 EditorApplication.Step으로 진행하고, 빌드(-autotest-stealth)는 RuntimeDriven을 켜고 매 프레임 RuntimeFrame()을 부른다.
    /// </summary>
    public static class ShadowProtocolBot
    {
        public class Step
        {
            public string name;
            public Func<bool> tick;   // true면 다음 단계
            public Action enter;
            public Vector3? target;   // 이동 단계의 목표(실패 뒤 체크포인트에서 이어 갈 단계를 고를 때 쓴다)
        }

        // ================= 사람 대역(2026-12-12) =================
        // 사용자 "사람이 플레이할 때의 실패하는 것도 넣어서 100% 성공으로 보지 말고".
        // 원래 봇은 경비 순찰을 9초 앞까지 정확히 계산하고, 안전해진 그 프레임에 출발하고, 정답 암호를 바로 넣었다(사람보다 훨씬 유리).
        // Human을 켜면: 앞을 4초까지만 내다보고, 출발 · 레이저 통과에 반응 지연(0.25~0.7초 · 0.15~0.5초)이 있고,
        // 가끔 웅크리는 걸 잊고 서서 걷고(5%), 쪽지를 못 보고 지나치고(10%), 키패드에 오타를 낸다(첫 입력의 20%).
        // 모두 정해진 seed의 난수라 같은 seed면 같은 실수를 한다.
        public static bool Human;
        public static int Mistakes;
        static System.Random rng = new System.Random(1);
        public static void SetHuman(bool on, int seed) { Human = on; rng = new System.Random(seed); Mistakes = 0; }

        // ---------------- 전술(2026-12-12): 플레이어처럼 휘파람 · 제압을 쓴다 ----------------
        /// <summary>이동 단계에서 휘파람 · 등 뒤 제압을 쓰는가(사람 대역 · 정답 봇 둘 다)</summary>
        public static bool Tactics = true;
        public static int Takedowns, Whistles, TakedownMisses;
        static GuardAI stalkG;
        static float stalkStart, lastWhistle = -99f, blockedSince = -1f, reactAt = -1f;
        static GuardAI reactG;
        static string blockedBy;
        static GuardAI dragG;
        static float dragT0;
        static Vector3 dragTo;
        public static int BodiesHidden;

        /// <summary>경비가 horizon초 안에 p 쪽으로 돌아서는가(순찰 끝 · 막다른 방에서 되돌아옴). 사람도 순찰 리듬을 보고 판단한다</summary>
        static bool WillTurn(GuardAI g, Vector3 p, float horizon)
        {
            for (float tt = 0.25f; tt <= horizon; tt += 0.25f)
            {
                Predict(g, tt, out Vector3 gp, out Vector3 gf, out float ex, out bool host);
                Vector3 d = p - gp; d.y = 0f;
                if (d.magnitude < 0.6f) continue;
                if (Vector3.Angle(gf, d) < 115f) return true;
            }
            return false;
        }

        /// <summary>등 뒤 제압 · 휘파람. 이번 프레임 입력을 맡았으면 true. blocker: 길을 막은 경비 이름(없으면 null)</summary>
        static bool TacticsTick(Vector3 p, string blocker)
        {
            if (!Tactics || tools == null) return false;
            if (tools.InTakedown) { Hold(true); return true; }
            // 0) 쓰러진 몸 끌어다 숨기기
            if (dragG != null)
            {
                if (tools.Dragging == null)
                {
                    if (Now - dragT0 > 5f) { Log.AppendLine($"    t={Now:0.0} 몸을 잡지 못함({dragG.name})"); dragG = null; return false; }
                    tools.ToggleDrag(); Hold(true); return true;
                }
                Vector3 dd0 = dragTo - p; dd0.y = 0f;
                if (dd0.magnitude > 0.5f && Now - dragT0 < 25f)
                {
                    var dp = NavPath(p, dragTo);
                    Vector3 nx = dragTo;
                    for (int i = 1; i < dp.Count; i++) { Vector3 q = dp[i] - p; q.y = 0f; if (q.magnitude > 0.3f || i == dp.Count - 1) { nx = dp[i]; break; } }
                    Drive(nx, true, false);
                    return true;
                }
                tools.ToggleDrag(); BodiesHidden++;
                Log.AppendLine($"    t={Now:0.0} 몸을 숨김: {dragG.name} → {dragTo.x:0.0},{dragTo.z:0.0}");
                dragG = null; Hold(true); return true;
            }
            // 1) 따라붙는 중
            if (stalkG != null)
            {
                var g = stalkG;
                if (g.IsKnockedOut) { stalkG = null; return false; }
                if (g.State == GuardState.Alert || g.CanSeePlayer || Now - stalkStart > 9f)
                {
                    Log.AppendLine($"    t={Now:0.0} 제압 포기({g.name}: " + (g.CanSeePlayer ? "돌아봄" : g.State == GuardState.Alert ? "경보" : "9초 못 붙음") + ")");
                    stalkG = null; return false;
                }
                if (!g.CanBeTakenDownBy(player) && WillTurn(g, p, 0.75f))
                {
                    Log.AppendLine($"    t={Now:0.0} 제압 포기({g.name}: 곧 돌아섬)");
                    stalkG = null; return false;
                }
                if (g.CanBeTakenDownBy(player))
                {
                    Hold(true);
                    // 사람: 너무 일찍 누르거나 늦게 눌러 한 번 놓친다(다음 프레임 다시)
                    if (Human && Chance(0.12f)) { TakedownMisses++; Mistake($"제압 버튼을 늦게 누름({g.name})"); stalkStart -= 0f; return true; }
                    if (tools.TryTakedown())
                    {
                        Takedowns++; Log.AppendLine($"    t={Now:0.0} 제압: {g.name} ({g.transform.position.x:0.0},{g.transform.position.z:0.0})"); stalkG = null;
                        // 쓰러진 몸을 가까운 숨을 곳(방 안 · 그늘)으로 끌어다 둔다 — 순찰 중인 동료가 보면 경보
                        float bd = 12f; bool found = false;
                        foreach (var h in HidePoints)
                        {
                            var hp2 = NavPath(g.transform.position, h.p);
                            float len = 0f; for (int i = 0; i + 1 < hp2.Count; i++) len += Vector3.Distance(hp2[i], hp2[i + 1]);
                            if (len < bd) { bd = len; dragTo = h.p; found = true; }
                        }
                        if (found) { dragG = g; dragT0 = Now; }
                        else Log.AppendLine($"    t={Now:0.0} 12m 안에 숨길 곳 없음 — 몸을 그대로 둠");
                    }
                    return true;
                }
                Vector3 behind = g.transform.position - g.transform.forward * 1.0f;
                bool far = Vector3.Distance(p, g.transform.position) > 4.2f;
                var path = NavPath(p, behind);
                Vector3 next = behind;
                for (int i = 1; i < path.Count; i++)
                {
                    Vector3 dd = path[i] - p; dd.y = 0f;
                    if (dd.magnitude > 0.3f || i == path.Count - 1) { next = path[i]; break; }
                }
                Drive(next, !far, false);
                return true;
            }
            // 2) 등을 보인 가까운 경비 → 뒤로 붙는다(다른 경비가 그쪽을 보고 있으면 안 함)
            GuardAI best = null; float bestD = 7.5f;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State == GuardState.Alert || g.CanSeePlayer) continue;
                Vector3 d = p - g.transform.position; d.y = 0f;
                float m = d.magnitude;
                if (m > bestD || Mathf.Abs(p.y - g.transform.position.y) > 0.8f) continue;
                if (Vector3.Angle(g.transform.forward, d) < 125f) continue;
                var path = NavPath(p, g.transform.position);
                float len = 0f; for (int i = 0; i + 1 < path.Count; i++) len += Vector3.Distance(path[i], path[i + 1]);
                if (len > m * 1.4f + 1f) continue; // 벽 너머
                if (WillTurn(g, p, 1.5f)) continue; // 막 돌아서려는 경비만 거른다(다가가는 시간 전체로 보면 순찰 끝 회전 때문에 기회가 0번이 됐다, 빌드 44)
                // 다른 경비가 경계 중(의심 · 수색 · 경보)이면 근처에서는 하지 않고, 4초 안에 제압 자리(서서 찌름)나 지금 자리를 볼 수 있으면 하지 않는다
                // (빌드 47: 홀에서 정문 경비를 제압하자 수색 중이던 동쪽 경비가 바로 봄)
                bool others = false;
                foreach (var o in GuardAI.All)
                {
                    if (o == null || o == g || o.IsKnockedOut) continue;
                    if (o.State != GuardState.Patrol && Vector3.Distance(o.transform.position, g.transform.position) < 18f) { others = true; break; }
                    // 2026-12-16: 쓰러진 몸은 끌어 숨기기까지 10초 가까이 그 자리에 남는다. 4초만 보던 때 정문 경비를 제압하고 2.2초 뒤
                    // 홀 동쪽 경비가 몸을 발견 → 전원 수색 → 잡힘. 몸 자리는 9초, 내 자리는 4초까지 내다본다(사람도 "저 경비가 지나가면" 기다린다)
                    for (float tt = 0f; tt <= 9f && !others; tt += 1f)
                    {
                        Predict(o, tt, out Vector3 op, out Vector3 of, out float ex, out bool host);
                        if (Visible(o, op, of, ex, host, g.transform.position, false) || (tt <= 4f && Visible(o, op, of, ex, host, p, true))) others = true;
                    }
                    if (others) break;
                }
                if (others) continue;
                best = g; bestD = m;
            }
            if (best != null)
            {
                // 사람: "지금이다"를 알아차리기까지 0.3~0.8초
                if (Human)
                {
                    if (reactG != best) { reactG = best; reactAt = Now + R(0.3f, 0.8f); }
                    if (Now < reactAt) return false;
                }
                stalkG = best; stalkStart = Now; reactG = null;
                Log.AppendLine($"    t={Now:0.0} 제압 노림: {best.name} {bestD:0.0}m 등 뒤");
                return TacticsTick(p, blocker);
            }
            // 3) 같은 경비에 8초 넘게 막힘 → 휘파람으로 끌어낸다(숨기는 이동 단계가 알아서 한다)
            if (blocker == null) { blockedSince = -1f; blockedBy = null; return false; }
            if (blockedBy != blocker) { blockedBy = blocker; blockedSince = Now; }
            float wait = Human ? 12f : 8f; // 사람은 좀 더 망설인다
            var sk = StealthSkills.Instance;
            if (sk != null && Now - blockedSince > wait && Now - lastWhistle > 10f && sk.WhistleReady >= 1f)
            {
                var g = GameObject.Find("Guards/" + blocker)?.GetComponent<GuardAI>();
                if (g != null && !g.IsKnockedOut && g.State != GuardState.Alert && !g.CanSeePlayer
                    && Vector3.Distance(g.transform.position, p) <= sk.whistleRadius)
                {
                    if (sk.Whistle()) { Whistles++; lastWhistle = Now; blockedSince = Now; Log.AppendLine($"    t={Now:0.0} 휘파람 → {g.name} {Vector3.Distance(g.transform.position, p):0.0}m"); }
                }
            }
            return false;
        }
        internal static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static bool Chance(float p) => rng.NextDouble() < p;
        static void Mistake(string what) { Mistakes++; Log.AppendLine($"    t={Now:0.0} 실수: {what}"); }

        /// <summary>숨을 곳(방 안 · 그늘 모퉁이). 경로가 정한다. 위험할 때 가까운 순서로 "가는 길과 도착해서 4초"가 안전한 곳을 고른다</summary>
        public static readonly List<(string name, Vector3 p)> HidePoints = new List<(string, Vector3)>();

        static float hideAgain; // 숨을 곳이 없을 때 다시 찾아볼 때(매번 다 찾으면 편집기가 1프레임에 1초씩 걸렸다)
        static bool FindHide(Vector3 p, out Vector3 best, out string name)
        {
            best = p; name = null;
            if (Now < hideAgain && hideAgain - Now < 1f) return false;
            var cands = new List<(string name, Vector3 p, float d)>();
            foreach (var h in HidePoints)
            {
                Vector3 d = h.p - p; d.y = 0f;
                float m = d.magnitude;
                if (m > 0.8f && m < 16f) cands.Add((h.name, h.p, m));
            }
            cands.Add(("직전 자리", lastSafe, Vector3.Distance(p, lastSafe)));
            cands.Add(("한 칸 전 자리", prevSafe, Vector3.Distance(p, prevSafe)));
            cands.Sort((a, b) => a.d.CompareTo(b.d));
            float spd = player.crouchSpeed;
            foreach (var c in cands)
            {
                if (c.d < 0.5f) continue;
                var path = NavPath(p, c.p);
                // 경비 길찾기(반지름 0.5)가 깎은 좁은 틈(사무실 문 안 구석)은 마지막 점을 실제 숨을 자리로(Move와 같은 방식)
                if (path.Count > 0) path[path.Count - 1] = new Vector3(c.p.x, path[path.Count - 1].y, c.p.z);
                float len = 0f; for (int i = 0; i + 1 < path.Count; i++) len += Vector3.Distance(path[i], path[i + 1]);
                if (len > 20f) continue;
                if (PathSafe(path, true, spd, 4f, out _)) { best = c.p; name = c.name; return true; }
            }
            hideAgain = Now + 0.9f;
            return false;
        }

        /// <summary>실패 뒤(체크포인트 재시작) idx 단계부터 다시 진행</summary>
        public static void ResumeAt(int idx)
        {
            StepIndex = Mathf.Clamp(idx, 0, Steps.Count);
            entered = false;
            stalkG = null; reactG = null; dragG = null; blockedSince = -1f; blockedBy = null; // 재시작하면 경비가 새로 만들어진다
            Running = true;
            safeInit = false;
            waitAccum = 0f;
            player = null;
            legCache.Clear();
            Status = "running";
            Log.AppendLine($"[봇] 단계 {StepIndex}({(StepIndex < Steps.Count ? Steps[StepIndex].name : "끝")})부터 다시");
        }

        /// <summary>지금 자리에서 이어 갈 단계: failIdx 이하의 이동 단계 중 목표가 가장 가까운 것</summary>
        public static int NearestStep(Vector3 p, int failIdx)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i <= Mathf.Min(failIdx, Steps.Count - 1); i++)
            {
                var tg = Steps[i].target;
                if (!tg.HasValue) continue;
                Vector3 d = tg.Value - p; d.y *= 2f;
                float sq = d.sqrMagnitude;
                if (sq <= bd) { bd = sq; best = i; }
            }
            return best;
        }

        public static bool Running { get; private set; }
        public static string Status = "";
        public static readonly StringBuilder Log = new StringBuilder();
        public static int StepIndex;
        public static List<Step> Steps = new List<Step>();
        public static string RouteName = "";
        public static int FramesPerTick = 2;
        /// <summary>켜면 Run()이 에디터 진행을 걸지 않는다. 호출자가 매 프레임 RuntimeFrame()을 부른다(빌드 게임)</summary>
        public static bool RuntimeDriven;

        public static void RuntimeFrame()
        {
            if (!Running) return;
            try { Frame(); }
            catch (Exception e) { Stop("exception: " + e.Message); Debug.LogException(e); }
        }

        static PlayerController player;
        static PlayerTools tools;
        static bool entered;
        static float stepStart;
        static Vector3 lastSafe;
        // 한 칸 전 안전 지점: 지금 선 자리(lastSafe)가 곧 위험해지면 여기로 물러난다(웅크림 속도 1.05로 느려진 뒤 경비 순찰 끝점에서 기다리다 들킨 문제)
        static Vector3 prevSafe;
        static float waitAccum;
        static bool safeInit;

        internal static float Now => Time.time;

        public static void Run(string name, List<Step> steps)
        {
            RouteName = name;
            lastShot = -999f;
            Steps = steps;
            StepIndex = 0;
            entered = false;
            Running = true;
            waitAccum = 0f;
            safeInit = false;
            Status = "running";
            Log.Clear();
            Log.AppendLine($"[봇] 경로 {name} 시작 (단계 {steps.Count})");
            GuardAI.StateChanged -= OnGuardState;
            GuardAI.StateChanged += OnGuardState;
            GuardDirector.Radio -= OnRadio;
            GuardDirector.Radio += OnRadio;
#if UNITY_EDITOR
            if (RuntimeDriven) return;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
            SteppedRenderFix();
#endif
        }

        /// <summary>
        /// 에디터를 멈춘 채 EditorApplication.Step()으로 진행하면 HDRP 디퍼드에서 스킨 메시(인물)의 Object 모션 벡터가
        /// 이전 프레임 스킨과 어긋나 몸이 반투명 유령처럼 보인다(실시간 플레이·빌드에서는 생기지 않음, 2026-11-24 확인).
        /// 봇·측정 중에만 플레이 모드 인스턴스의 인물 모션 벡터를 Camera로 바꾼다(씬 파일은 그대로).
        /// </summary>
        public static void SteppedRenderFix()
        {
#if UNITY_EDITOR
            if (!EditorApplication.isPlaying) return;
            foreach (var r in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include))
                r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
#endif
        }

        static void OnGuardState(GuardAI g, GuardState prev, GuardState next)
        {
            if (!Running || player == null) return;
            Vector3 p = player.transform.position, q = g.transform.position;
            Log.AppendLine($"    t={Now:0.0} [{g.name}] {prev}→{next} 경비({q.x:0.0},{q.z:0.0}) 플레이어({p.x:0.0},{p.z:0.0}) 보임={g.CanSeePlayer} 자세={(player.IsCrouching ? "웅크림" : "서있음")}");
        }

        static void OnRadio(string text, float sec)
        {
            if (Running) Log.AppendLine($"    t={Now:0.0} 자막: {text}");
        }

        /// <summary>2026-12-16: 봇 화면 사진(메뉴·자막 포함, Captures/botshots/봇이름/). 시험 뒤 사람이 직접 보고 문제를 찾는다</summary>
        static float lastShot = -999f;
        public static bool ShotsOn = true;
        static void Shot(string tag)
        {
            if (!ShotsOn) return;
            try
            {
                var cam = Camera.main;
                if (cam == null) return;
                string safe = (RouteName ?? "bot").Split('(')[0].Trim().Replace(' ', '_');
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Captures", "botshots", safe);
                System.IO.Directory.CreateDirectory(dir);
                const int W = 1600, H = 900;
                var tex = ShadowProtocol.UiShot.Capture(cam, W, H, 2); // 화면 글은 후처리 없이 얹는다(게임 화면과 같게)
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"{tag}.jpg"), tex.EncodeToJPG(85));
                UnityEngine.Object.DestroyImmediate(tex);
            }
            catch (Exception e) { Log.AppendLine("  사진 실패: " + e.Message); }
        }

        public static void Stop(string why)
        {
            Running = false;
            Status = why;
            Log.AppendLine($"[봇] 종료: {why}  (t={Now:0.0}, 단계 {StepIndex}/{Steps.Count})");
            Shot("end");
#if UNITY_EDITOR
            EditorApplication.update -= Tick;
#endif
            if (player != null) { player.VirtualMove = Vector2.zero; player.VirtualRun = false; }
        }

#if UNITY_EDITOR
        static void Tick()
        {
            if (!Running) { EditorApplication.update -= Tick; return; }
            if (!EditorApplication.isPlaying) { Stop("play mode ended"); return; }
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            for (int f = 0; f < FramesPerTick && Running; f++)
            {
                try { Frame(); }
                catch (Exception e) { Stop("exception: " + e.Message); Debug.LogException(e); return; }
                EditorApplication.Step();
            }
        }
#endif

        static void Frame()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (player == null || !player) { player = UnityEngine.Object.FindAnyObjectByType<PlayerController>(); tools = player != null ? player.GetComponent<PlayerTools>() : null; }
            if (player == null) return;
            if (!safeInit) { lastSafe = prevSafe = player.transform.position; safeInit = true; }
            player.UseVirtualInput = true;
            player.VirtualMoveIsWorld = true;
            if (gm.Flow == GameManager.FlowState.Title || gm.Flow == GameManager.FlowState.Briefing) { gm.StartMission(); return; }
            // 2026-12-16: 탈출 지점에 들어서면 결말 선택 창이 열리고 조작이 잠긴다. 예전 봇은 창을 몰라 "도착"을 기다리다 시간 초과로 끝났다.
            // 사람이 [1]/[2]를 누르듯 고른다(봇 이름에 Office가 있으면 2 = 모두에게 공개, 아니면 1 = 마더에게)
            if (gm.ChoiceOpen && gm.CurrentResult == GameManager.Result.Playing)
            {
                int pick = RouteName != null && RouteName.Contains("Office") ? 2 : 1;
                Log.AppendLine($"  t={Now:0.0} ({gm.Elapsed:0.0}) 결말 선택 창 → [{pick}] 누름");
                Shot("choice");
                gm.ChooseEnding(pick);
                return;
            }
            if (gm.CurrentResult != GameManager.Result.Playing && !(StepIndex < Steps.Count && Steps[StepIndex].name.StartsWith("restart")))
            {
                Stop(gm.CurrentResult == GameManager.Result.Won ? $"WON t={gm.Elapsed:0.0}s det={gm.Detections} ko={gm.Knockouts}" : $"LOST by {gm.CaughtBy} t={gm.Elapsed:0.0}s");
                return;
            }
            if (StepIndex >= Steps.Count) { Stop("steps done (result " + gm.CurrentResult + ")"); return; }
            if (Now - lastShot >= 15f) { lastShot = Now; Shot("t" + Mathf.RoundToInt(Now).ToString("000")); }
            var s = Steps[StepIndex];
            if (!entered)
            {
                entered = true;
                stepStart = Now;
                s.enter?.Invoke();
            }
            if (s.tick())
            {
                Log.AppendLine($"  t={Now:0.0} ({gm.Elapsed:0.0}) ✓ {s.name}" + (waitAccum > 0.05f ? $" (대기 {waitAccum:0.0}s)" : ""));
                waitAccum = 0f;
                StepIndex++;
                entered = false;
            }
            else if (Now - stepStart > 150f) Stop("timeout at " + s.name);
        }

        // ================= 예측 =================

        static readonly Dictionary<GuardAI, (Transform[] pts, List<Vector3>[] legs)> legCache = new Dictionary<GuardAI, (Transform[], List<Vector3>[])>();
        static readonly NavMeshPath scratch = new NavMeshPath();

        static List<Vector3> NavPath(Vector3 a, Vector3 b)
        {
            var list = new List<Vector3>();
            if (NavMesh.SamplePosition(a, out NavMeshHit ha, 1.5f, NavMesh.AllAreas) && NavMesh.SamplePosition(b, out NavMeshHit hb, 1.5f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, scratch) && scratch.status != NavMeshPathStatus.PathInvalid)
                list.AddRange(scratch.corners);
            // 울타리 문(부두 ↔ 야드)은 길찾기 판이 끊겨 있다(2026-12-23 잼: x -41.0 ~ -39.3). 사람은 걸어서 지나가므로 문 양쪽 점으로 이어 붙인다
            if (list.Count > 0 && scratch.status == NavMeshPathStatus.PathPartial && (a.x < -40.4f) != (b.x < -40.4f))
            {
                Vector3 yard = new Vector3(-39.2f, 0f, -4.4f), pier = new Vector3(-41.3f, 0f, -4.4f);
                // 이미 문틈에 서 있으면 가까운 쪽 점은 거치지 않는다(2026-12-24: 물러나다 문틈에서 두 점 사이를 오가며 14초 서 있다가 들켰다)
                bool inGate = a.x > -41.7f && a.x < -38.8f && Mathf.Abs(a.z + 4.4f) < 1f;
                list = inGate ? new List<Vector3> { a } : NavPath(a, a.x > b.x ? yard : pier); list.AddRange(NavPath(a.x > b.x ? pier : yard, b));
            }
            if (list.Count == 0) { list.Add(a); list.Add(b); }
            return list;
        }

        static List<Vector3>[] Legs(GuardAI g)
        {
            if (legCache.TryGetValue(g, out var c) && c.pts == g.patrolPoints) return c.legs;
            var pts = g.patrolPoints;
            var legs = new List<Vector3>[pts.Length];
            for (int i = 0; i < pts.Length; i++) legs[i] = NavPath(pts[i].position, pts[(i + 1) % pts.Length].position);
            legCache[g] = (pts, legs);
            return legs;
        }

        /// <summary>경비 g의 t초 뒤 위치·시선·추가 각도(둘러보기)</summary>
        public static void Predict(GuardAI g, float t, out Vector3 pos, out Vector3 fwd, out float extra, out bool hostile)
        {
            pos = g.transform.position; fwd = g.transform.forward; extra = 10f; hostile = false;
            if (g.State == GuardState.Alert) { hostile = true; extra = 180f; return; }
            if (g.State == GuardState.Suspicious || g.State == GuardState.Search)
            {
                // 소리·목격 지점으로 간 뒤 두리번거린다
                float tt = 0f;
                var to = NavPath(pos, g.LastKnownPosition);
                if (Walk(to, g.State == GuardState.Search ? g.searchSpeed : g.suspiciousSpeed, ref tt, t, ref pos, ref fwd)) { extra = 30f; return; }
                if (g.State == GuardState.Suspicious)
                {
                    // 두리번거린 뒤(의심 게이지가 다 내려가면) 가장 가까운 순찰 지점으로 돌아간다
                    float look = Mathf.Max(0.3f, g.Suspicion / Mathf.Max(0.05f, g.suspicionDecayRate));
                    if (tt + look < t && g.patrolPoints != null && g.patrolPoints.Length > 0)
                    {
                        tt += look;
                        Transform nearest = g.patrolPoints[0];
                        foreach (var pp in g.patrolPoints) if ((pp.position - pos).sqrMagnitude < (nearest.position - pos).sqrMagnitude) nearest = pp;
                        var back = NavPath(pos, nearest.position);
                        Walk(back, g.patrolSpeed, ref tt, t, ref pos, ref fwd);
                        extra = 45f;
                        return;
                    }
                }
                extra = g.State == GuardState.Search ? 180f : 100f;
                hostile = g.State == GuardState.Search;
                return;
            }
            if (g.patrolPoints == null || g.patrolPoints.Length == 0) return;
            if (g.stationary) { fwd = Quaternion.Euler(0f, g.patrolPoints[0].eulerAngles.y, 0f) * Vector3.forward; extra = g.scanAngle + 8f; return; }
            var agent = g.GetComponent<NavMeshAgent>();
            var legs = Legs(g);
            int idx = g.PatrolIndex;
            float time = 0f;
            float waitFull(int i) => g.waitAtPoint * g.WaitScaleAt(i);
            // 1) 현재 목적지까지
            var first = new List<Vector3> { pos };
            bool enRoute = agent != null && agent.hasPath && agent.remainingDistance > 0.4f;
            if (enRoute) first.AddRange(agent.path.corners);
            else
            {
                // 기다림이 끝나 목적지를 막 바꾼 프레임(경로 계산 중)에는 agent에 경로가 없다 → 새 목적지까지 걸어간다고 본다
                // (2026-12-03: 이 한 프레임을 "제자리 대기"로 잘못 예측해 사무동 감독관 앞으로 출발했다)
                Vector3 dest = g.patrolPoints[idx].position;
                Vector3 flat = dest - pos; flat.y = 0f;
                if (flat.magnitude > 0.4f) { first = NavPath(pos, dest); enRoute = true; }
            }
            if (Walk(first, g.patrolSpeed, ref time, t, ref pos, ref fwd)) { extra = 12f + WalkSweep; return; }
            float w = Mathf.Max(0f, waitFull(idx) - (enRoute ? 0f : g.WaitTimer));
            if (time + w >= t) { extra = 42f; return; }
            time += w;
            for (int k = 0; k < 12; k++)
            {
                var leg = legs[idx];
                idx = (idx + 1) % legs.Length;
                if (Walk(leg, g.patrolSpeed, ref time, t, ref pos, ref fwd)) { extra = 12f + WalkSweep; return; }
                w = waitFull(idx);
                if (time + w >= t) { extra = 42f; return; }
                time += w;
            }
        }

        /// <summary>Walk가 '돌아서는 중'에서 멈췄으면 그 시선 훑기 반각(도), 아니면 0</summary>
        static float WalkSweep;

        static bool Walk(List<Vector3> pts, float speed, ref float time, float t, ref Vector3 pos, ref Vector3 fwd)
        {
            WalkSweep = 0f;
            // GuardLocomotion: 출발·정지 가속(약 0.55s 손해)과 모퉁이에서 먼저 돌아서는 시간(250°/s)을 더한다
            bool started = false;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                float len = Vector3.Distance(a, b);
                if (len < 0.01f) continue;
                float dur = len / Mathf.Max(0.1f, speed);
                Vector3 d = (b - a); d.y = 0f;
                if (d.sqrMagnitude > 0.0001f)
                {
                    float turn = Vector3.Angle(fwd, d);
                    float pause = (turn > 20f ? turn / 250f : 0f) + (started ? 0f : 0.55f);
                    started = true;
                    if (time + pause >= t)
                    {
                        // 돌아서는 중: 시선이 옛 방향→새 방향을 훑는다 → 가운데를 보고 회전량 절반만큼 넓게
                        pos = a;
                        fwd = Vector3.Slerp(fwd, d.normalized, 0.5f).normalized;
                        WalkSweep = turn * 0.5f;
                        return true;
                    }
                    fwd = d.normalized;
                    time += pause;
                }
                if (time + dur >= t) { pos = Vector3.Lerp(a, b, (t - time) / dur); return true; }
                time += dur;
                pos = b;
            }
            return false;
        }

        static bool LosClear(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            var hits = Physics.RaycastAll(from, d / len, len, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                var c = h.collider;
                if (c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<ThrownObject>() != null) continue;
                // 2026-12-29 1순위 진행막힘: 게임(GuardAI.LineOfSight)은 2026-12-27부터 철망 · 경계벽(SeeThrough) 너머를 시야 50%로 본다.
                // 봇은 철망을 벽처럼 막힘으로 봐서 울타리 문 북쪽(-42, 1.4)을 안전하다고 12초 기다리다 철망 너머 5.2m 야드 순찰 경비에게 들켰다 → 게임과 같이 지나 본다
                if (GuardAI.SeeThrough(c)) continue;
                return false;
            }
            return true;
        }

        public static bool Visible(GuardAI g, Vector3 gpos, Vector3 gfwd, float extra, bool hostile, Vector3 p, bool crouch)
        {
            Vector3 eye = gpos + Vector3.up * g.eyeHeight;
            Vector3 tgt = p + Vector3.up * (crouch ? 0.6f : 1.0f);
            Vector3 flat = tgt - eye; flat.y = 0f;
            float dist = flat.magnitude;
            float up = tgt.y - eye.y;
            // GuardAI.EvaluateSight와 같은 위아래 제한(2026-12-12): 머리 위 높은 곳은 올려다보는 각이 한계를 넘으면 안 보인다
            if (up > 1.2f && Mathf.Atan2(up, Mathf.Max(dist, 0.01f)) * Mathf.Rad2Deg > (hostile ? 60f : g.lookUpLimit) - 3f) return false;
            if (dist < 2.3f && Mathf.Abs(up) < 1.5f) return true;
            float light = Mathf.Lerp(g.darkRangeFactor, g.brightRangeFactor, Mathf.Clamp01(LightZone.BrightnessAt(tgt)));
            float range = g.viewDistance * (hostile ? 1.3f : 1f) * (crouch ? 0.6f : 1f) * light + 1.5f;
            if (dist > range) return false;
            if (Vector3.Angle(gfwd, flat) > g.viewAngle * 0.5f + extra + 8f) return false;
            if (LosClear(eye, tgt)) return true;
            if (!crouch && LosClear(eye, p + Vector3.up * 1.55f)) return true;
            return false;
        }

        /// <summary>경로를 따라 이동(그리고 끝에서 머무는) 동안 들키지 않는가</summary>
        // 플레이어 지연 여유(초). 1.5로 두면 너무 조심스러워 HallQuiet 동쪽에서 앞뒤로 후퇴만 하다 들켰다 → 기본 0(시험용으로만 올린다)
        public static float LagSlack = 0f;

        public static bool PathSafe(List<Vector3> path, bool crouch, float speed, float extraHold, out string who) => PathSafe(path, crouch, speed, extraHold, false, out who);

        /// <summary>standAtEnd: 도착 뒤 머무는 동안은 서 있다(키패드·배전반 조작 — 퍼즐은 서서만 조작)</summary>
        public static bool PathSafe(List<Vector3> path, bool crouch, float speed, float extraHold, bool standAtEnd, out string who)
        {
            who = null;
            float total = 0f;
            for (int i = 0; i + 1 < path.Count; i++) total += Vector3.Distance(path[i], path[i + 1]);
            float legT = total / speed;
            float horizon = Mathf.Min(legT, Human ? 4f : 9f) + extraHold; // 사람은 4초 앞까지만 어림한다
            // 실제 플레이어는 출발 가속·모퉁이 감속 때문에 예측보다 최대 LagSlack초 늦는다(2026-12-03: 사무동 복도에서 1.5초 늦어 감독관과 마주침).
            // 그래서 t초에 플레이어가 "예측 위치"와 "LagSlack초 늦은 위치" 사이 어디에 있어도 들키지 않아야 안전하다.
            // 시간 범위는 늘리지 않는다(늘리면 제자리 대기 검사가 안전한 자리를 위험으로 보고 경비 쪽으로 후퇴했다)
            for (float t = 0f; t <= horizon; t += 0.25f)
            {
                float tEnd = t, tLag = Mathf.Max(0f, t - LagSlack);
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut) continue;
                    Predict(g, t, out Vector3 gp, out Vector3 gf, out float ex, out bool hostile);
                    for (float tp = tLag; tp <= tEnd + 0.001f; tp += 0.5f)
                    {
                        Vector3 p = PointAt(path, Mathf.Min(tp, legT) * speed);
                        bool c = crouch && !(standAtEnd && tp > legT);
                        if (Visible(g, gp, gf, ex, hostile, p, c)) { who = $"{g.name}@{t:0.0}s 경비예측({gp.x:0.0},{gp.z:0.0} 향{Mathf.Atan2(gf.x, gf.z) * Mathf.Rad2Deg:0}° 폭{ex:0}) 나({p.x:0.0},{p.z:0.0})"; return false; }
                    }
                }
            }
            return true;
        }

        static Vector3 PointAt(List<Vector3> path, float d)
        {
            for (int i = 0; i + 1 < path.Count; i++)
            {
                float len = Vector3.Distance(path[i], path[i + 1]);
                if (d <= len) return Vector3.Lerp(path[i], path[i + 1], len > 0 ? d / len : 0f);
                d -= len;
            }
            return path[path.Count - 1];
        }

        // ================= 단계 =================

        static void Drive(Vector3 target, bool crouch, bool run)
        {
            Vector3 d = target - player.transform.position;
            d.y = 0f;
            player.VirtualCrouch = crouch;
            player.VirtualRun = run && !crouch;
            // 사람처럼 목표 40cm 안에서는 입력을 줄여 감속(플레이어 관성 때문에 정확한 지점에 서려면 필요)
            float mag = Mathf.Clamp(d.magnitude / 0.4f, 0.25f, 1f);
            player.VirtualMove = d.sqrMagnitude > 0.0001f ? new Vector2(d.x, d.z).normalized * mag : Vector2.zero;
        }

        /// <summary>숨을 자리 · 물러날 자리까지 길찾기를 따라 웅크려 간다(곧장 밀면 벽에 걸려 선 채로 들켰다)</summary>
        static void Sneak(Vector3 to)
        {
            Vector3 p = player.transform.position;
            var path = NavPath(p, to);
            int i = 1;
            while (i < path.Count - 1 && new Vector2(path[i].x - p.x, path[i].z - p.z).sqrMagnitude < 0.09f) i++;
            Drive(i < path.Count - 1 ? path[i] : to, true, false);
        }

        internal static void HoldStill(bool crouch) => Hold(crouch);

        static void Hold(bool crouch)
        {
            player.VirtualMove = Vector2.zero;
            player.VirtualCrouch = crouch;
            player.VirtualRun = false;
        }

        /// <summary>안전할 때 출발해 목표까지 이동(nav: NavMesh 경로, 아니면 직선)</summary>
        public static Step Move(Vector3 target, bool crouch = true, bool nav = true, float hold = 2.5f, bool check = true, string label = null, bool standAfter = false)
        {
            List<Vector3> path = null;
            int corner = 0;
            bool committed = false;
            bool retreating = false;
            Vector3 retreatTo = Vector3.zero;
            float lastCheck = -1f;
            float commitAt = -1f, goTime = 0f, blockedT = 0f;
            bool standSlip = false;
            Vector3 lastP = Vector3.zero;
            return new Step
            {
                name = label ?? $"move {target.x:0.0},{target.z:0.0}" + (crouch ? " (웅크림)" : ""),
                target = target,
                enter = () => { path = null; committed = false; retreating = false; corner = 0; commitAt = -1f; standSlip = false; blockedT = 0f; lastP = player != null ? player.transform.position : Vector3.zero; },
                tick = () =>
                {
                    Vector3 p = player.transform.position;
                    float speed = crouch ? player.crouchSpeed : player.walkSpeed;
                    if (check && (stalkG != null || dragG != null || (tools != null && tools.InTakedown)) && TacticsTick(p, null)) { committed = false; path = null; return false; }
                    if (!committed && commitAt >= 0f)
                    {
                        // 사람: "지금이다"라고 본 뒤 손이 움직이기까지(그 사이 경비는 계속 걷는다)
                        if (Now < commitAt) { Hold(crouch); waitAccum += Time.deltaTime; return false; }
                        committed = true; corner = 1; commitAt = -1f; goTime = Now;
                        if (Human && crouch && check && Chance(0.05f)) { standSlip = true; Mistake($"웅크리는 걸 잊고 서서 걸음({target.x:0.0},{target.z:0.0})"); }
                    }
                    if (!committed)
                    {
                        if (Now - lastCheck < (Human ? 0.25f : 0.1f))
                        {
                            // 후퇴 중에는 검사 사이에도 계속 이동(플레이어 관성 때문에 한 프레임씩 입력하면 출발하지 못한다)
                            if (retreating && Vector3.Distance(p, retreatTo) > 0.3f) { Sneak(retreatTo); return false; }
                            Hold(crouch); waitAccum += Time.deltaTime; return false;
                        }
                        lastCheck = Now;
                        path = nav ? NavPath(p, target) : new List<Vector3> { p, target };
                        if (path.Count > 0) path[path.Count - 1] = new Vector3(target.x, path[path.Count - 1].y, target.z);
                        string who = null;
                        bool safe = !check || PathSafe(path, crouch, speed, hold, standAfter, out who);
                        if (safe)
                        {
                            blockedSince = -1f; blockedBy = null;
                            if (Human && check) { commitAt = Now + R(0.25f, 0.7f); Hold(crouch); return false; }
                            committed = true;
                            corner = 1;
                            goTime = Now;
                        }
                        else
                        {
                            // 플레이어처럼: 등 보인 경비는 뒤에서 제압, 같은 경비에 오래 막히면 휘파람
                            if (TacticsTick(p, who != null ? who.Split('@')[0] : null)) { retreating = false; return false; }
                            // 지금 자리도 곧 위험하면 직전 안전 지점(지금 그 자리면 한 칸 전 지점)으로 물러난다
                            var here = new List<Vector3> { p, p };
                            Vector3 back = Vector3.Distance(p, lastSafe) > 0.5f ? lastSafe : prevSafe;
                            if (!retreating && !PathSafe(here, true, speed, 4f, out string w2))
                            {
                                // 2026-12-12: 직전 자리도 같은 외길(사무동 복도 · A 구역 통로)이면 거기서 마주쳤다 → 사람처럼 옆 방 · 그늘로 숨는다
                                if (FindHide(p, out Vector3 hide, out string hname))
                                {
                                    retreating = true;
                                    retreatTo = hide;
                                    Log.AppendLine($"    t={Now:0.0} 숨기({w2}) → {hname} {hide.x:0.0},{hide.z:0.0}");
                                }
                                else if (Vector3.Distance(p, back) > 0.5f && PathSafe(new List<Vector3> { back, back }, true, speed, 4f, out _)) // 물러날 자리도 위험하면 가지 않는다(빌드 51: 옆문 안 ↔ 복도 사이를 오감)
                                {
                                    retreating = true;
                                    retreatTo = back;
                                    Log.AppendLine($"    t={Now:0.0} 후퇴({w2}) → {back.x:0.0},{back.z:0.0}");
                                }
                            }
                            if (retreating)
                            {
                                if (Vector3.Distance(p, retreatTo) > 0.3f) { Sneak(retreatTo); return false; }
                                retreating = false;
                            }
                            Hold(crouch);
                            waitAccum += Time.deltaTime;
                            return false;
                        }
                    }
                    if (corner >= path.Count) { Hold(crouch); prevSafe = lastSafe; lastSafe = p; return true; }
                    // 걷는 중에도 다시 본다(2026-12-12 빌드 51: 제압을 포기한 먼 자리에서 긴 길로 출발해 9초 앞 예측이 빗나가 사무동 복도 입구에서 감독관과 마주침).
                    // 남은 길이 위험해졌고 지금 자리는 3초 안전하면 멈춘다. 지금 자리도 위험하면 그대로 간다(멈추는 게 더 나쁘다)
                    if (check && Now - lastCheck > (Human ? 0.6f : 0.4f) && Now - goTime > 0.5f)
                    {
                        lastCheck = Now;
                        // 앞으로 2.5초 걸을 구간만 본다(빌드 52: 6초 뒤 위험으로 캣워크 위에서 멈췄다 섰다를 150초 반복)
                        var rest = new List<Vector3> { p };
                        float budget = speed * 2.5f; Vector3 prevPt = p;
                        for (int i = corner; i < path.Count && budget > 0f; i++)
                        {
                            float seg = Vector3.Distance(prevPt, path[i]);
                            if (seg >= budget) { rest.Add(Vector3.Lerp(prevPt, path[i], budget / Mathf.Max(seg, 0.001f))); budget = 0f; break; }
                            rest.Add(path[i]); budget -= seg; prevPt = path[i];
                        }
                        bool nearEnd = budget > 0f;
                        if (!PathSafe(rest, crouch, speed, nearEnd ? hold : 0f, standAfter && nearEnd, out string wr))
                        {
                            // 트인 자리에 그대로 서지 않는다(감독 세션 시험 빌드 53: 사무동 복도 한가운데 웅크려 멈췄다가 4m 앞에서 들킴).
                            // 가까운 숨을 곳 → 6초 안전한 직전 자리 → (둘 다 없으면) 지금 자리가 6초 안전할 때만 멈춤 → 아니면 그대로 간다
                            Vector3 back = Vector3.Distance(p, lastSafe) > 0.5f ? lastSafe : prevSafe;
                            if (FindHide(p, out Vector3 hide2, out string hn2))
                            {
                                Log.AppendLine($"    t={Now:0.0} 걷다 숨기({wr}) → {hn2} {hide2.x:0.0},{hide2.z:0.0}");
                                committed = false; path = null; retreating = true; retreatTo = hide2; Sneak(hide2); return false;
                            }
                            if (Vector3.Distance(p, back) > 0.5f && PathSafe(new List<Vector3> { p, back }, true, speed, 6f, out _))
                            {
                                Log.AppendLine($"    t={Now:0.0} 걷다 물러남({wr}) → {back.x:0.0},{back.z:0.0}");
                                committed = false; path = null; retreating = true; retreatTo = back; Sneak(back); return false;
                            }
                            if (PathSafe(new List<Vector3> { p, p }, true, speed, 6f, out _))
                            {
                                Log.AppendLine($"    t={Now:0.0} 걷다 멈춤({wr}) at {p.x:0.0},{p.z:0.0}");
                                committed = false; path = null; Hold(true); return false;
                            }
                        }
                    }
                    // 마지막 0.6m 안에서 1초 넘게 못 나아가면(책상 · 선반에 막힘) 그 자리를 도착으로 본다
                    Vector3 toEnd = target - p; toEnd.y = 0f;
                    float stepMv = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(lastP.x, 0f, lastP.z));
                    lastP = p;
                    blockedT = (toEnd.magnitude < 0.6f && stepMv < 0.004f) ? blockedT + Time.deltaTime : 0f;
                    if (blockedT > 1f) { Log.AppendLine($"    t={Now:0.0} 목표 {toEnd.magnitude:0.00}m 앞에서 막혀 거기 섬"); Hold(crouch); prevSafe = lastSafe; lastSafe = p; return true; }
                    Vector3 c = path[corner];
                    Vector3 d = c - p; d.y = 0f;
                    if (d.magnitude < (corner == path.Count - 1 ? 0.2f : 0.35f)) { corner++; return false; }
                    Drive(c, crouch && !(standSlip && Now - goTime < 1.6f), false);
                    return false;
                }
            };
        }

        public static Step Do(string name, Action a) => new Step { name = name, tick = () => { a(); return true; } };

        public static Step WaitUntil(string name, Func<bool> cond, bool crouch = true) => new Step
        {
            name = name,
            tick = () => { Hold(crouch); if (cond()) return true; waitAccum += Time.deltaTime; return false; }
        };

        /// <summary>일부러 들킨다(2026-12-24 "확인 못한 것도 확인"): 서 있다가 누가 쫓아오면 flee를 따라 뛰어 달아나 웅크리고, 모두 순찰로 돌아가 6초 지날 때까지 숨어 있는다. flee가 없으면 달아나지 않는다</summary>
        public static Step GetSeen(params Vector3[] flee)
        {
            int i = 0; bool ran = false; float calm = 0f, at = 0f;
            return new Step
            {
                name = "일부러 들킴",
                enter = () => { i = 0; ran = false; calm = 0f; },
                tick = () =>
                {
                    bool alert = false, busy = false; string where = "";
                    foreach (var g in GuardAI.All)
                        if (g != null && !g.IsKnockedOut) { alert |= g.State == GuardState.Alert; busy |= g.State != GuardState.Patrol; where += $" {g.name}({g.transform.position.x:0.0},{g.transform.position.z:0.0})"; }
                    if (!ran) { if (!alert) { Hold(false); return false; } ran = true; at = Now; Shot("seen"); }
                    Vector3 p = player.transform.position;
                    if (i < flee.Length)
                    {
                        if (new Vector2(flee[i].x - p.x, flee[i].z - p.z).sqrMagnitude < 0.2f) { Shot("flee" + i++); return false; }
                        var path = NavPath(p, flee[i]); int k = 1;
                        while (k < path.Count - 1 && new Vector2(path[k].x - p.x, path[k].z - p.z).sqrMagnitude < 0.12f) k++;
                        Drive(path[k], false, true); return false;
                    }
                    Hold(true); calm = busy ? 0f : calm + Time.deltaTime;
                    if (calm < 6f) return false;
                    Shot("calm"); Log.AppendLine($"    t={Now:0.0} 들킨 뒤 {Now - at:0}초 만에 모두 순찰로 돌아감, 경비 자리{where}");
                    return true;
                }
            };
        }

        public static Step WaitSeconds(float s, bool crouch = true)
        {
            float until = 0f;
            return new Step { name = $"wait {s:0.0}s", enter = () => until = Now + s, tick = () => { Hold(crouch); return Now >= until; } };
        }

        /// <summary>
        /// 키패드: UI를 열고 숫자 버튼을 하나씩 누른 뒤 입력.
        /// 2026-12-12: 정답을 API로 얻지 않는다 — 지금까지 읽은 쪽지(PuzzleState.NotesRead)의 숫자만 쓰고,
        /// 모르는 칸은 키패드의 힌트 버튼(+20초 · 소음)으로 하나씩 연다. 사람 대역은 첫 입력에 오타를 낼 수 있다(오답 = 경고음 · 소음).
        /// </summary>
        public static Step Keypad(string name)
        {
            int phase = 0, typed = 0, tries = 0; float next = 0f; KeypadPanel k = null; string code = null;
            return new Step
            {
                name = "keypad " + name,
                enter = () => { phase = 0; tries = 0; k = GameObject.Find("Puzzles/" + name)?.GetComponent<KeypadPanel>(); },
                tick = () =>
                {
                    Hold(false);
                    if (k == null) throw new Exception("keypad not found " + name);
                    if (k.Solved && phase < 6) phase = 6;
                    if (Now < next) return false;
                    next = Now + (Human ? R(0.2f, 0.45f) : 0.25f);
                    if (phase < 6 && Time.time < k.LockedUntil) return false; // 3번 틀려 잠김
                    if (phase == 0) { k.Interact(tools); phase = 1; return false; }
                    if (phase == 1)
                    {
                        if (GameUI.Instance != null && !GameUI.Instance.PuzzleOpen) { phase = 0; return false; }
                        for (int slot = 0; slot < 4 && k.HintsLeft > 0; slot++) // 2026-12-26 8차: 힌트는 두 번까지. 다 쓰면 남은 칸은 시험 대역이 쪽지를 본 것으로 친다(기록에 남김)
                        {
                            int c = PuzzleState.ColorAt(slot);
                            if (PuzzleState.NotesRead.Contains(c)) continue;
                            string h = k.Hint();
                            Log.AppendLine($"    t={Now:0.0} 힌트 버튼(+20초 · 소음): {PuzzleState.ColorNames[c]} 칸 → {h}");
                            next = Now + 1f;
                            return false; // 한 번에 하나씩
                        }
                        for (int slot = 0; slot < 4; slot++) if (!PuzzleState.NotesRead.Contains(PuzzleState.ColorAt(slot))) { Log.AppendLine($"    t={Now:0.0} 힌트 한도 — 모르는 칸 {PuzzleState.ColorNames[PuzzleState.ColorAt(slot)]}은 쪽지를 본 것으로 침(시험 대역)"); break; }
                        var sb = new StringBuilder();
                        for (int slot = 0; slot < 4; slot++) sb.Append(PuzzleState.DigitOf(PuzzleState.ColorAt(slot)));
                        code = sb.ToString();
                        if (Human && tries == 0 && Chance(0.2f))
                        {
                            int at = rng.Next(4);
                            char wrong = (char)('0' + ((code[at] - '0' + 1 + rng.Next(8)) % 10));
                            code = code.Substring(0, at) + wrong + code.Substring(at + 1);
                            Mistake($"키패드 오타({at + 1}번째 칸)");
                        }
                        typed = 0; phase = 2; return false;
                    }
                    if (phase == 2)
                    {
                        if (typed < 4) { GameUI.Instance.KeypadDigit(code[typed] - '0'); typed++; return false; }
                        GameUI.Instance.KeypadSubmit(); tries++; phase = 3; return false;
                    }
                    if (phase == 3)
                    {
                        if (k.Solved) { phase = 6; return false; }
                        Log.AppendLine($"    t={Now:0.0} 키패드 오답({tries}번째) — 다시 입력");
                        next = Now + (Human ? R(1f, 2f) : 0.5f);
                        phase = 1;
                        return false;
                    }
                    var door = k.doors[0];
                    return door.IsOpen;
                }
            };
        }

        /// <summary>
        /// 쪽지 읽기(2026-12-12 "키패드 암호도 얻는 구간"): 쪽지 앞에 서서 E — 플레이어처럼 손 닿는 거리 안에서 가장 가까운 물건을 조작한다.
        /// 사람 대역은 10% 확률로 쪽지를 못 보고 지나친다(그 칸은 키패드에서 힌트로 연다).
        /// </summary>
        public static Step ReadNote(int color)
        {
            CodeNote n = null; float until = 0f; bool skip = false;
            return new Step
            {
                name = "note " + PuzzleState.ColorNames[color],
                enter = () =>
                {
                    n = null;
                    foreach (var c in UnityEngine.Object.FindObjectsByType<CodeNote>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (c.color == color) n = c;
                    until = Now + (Human ? R(0.6f, 1.4f) : 0.6f);
                    skip = Human && Chance(0.1f);
                    if (skip && n != null && !n.IsRead) Mistake($"{n.place}를 못 보고 지나침");
                },
                tick = () =>
                {
                    Hold(false);
                    if (n == null) { Log.AppendLine($"    쪽지 없음: {PuzzleState.ColorNames[color]}"); return true; }
                    if (n.IsRead || skip) return true;
                    if (Now < until) return false;
                    var pi = PuzzleInteractable.Nearest(player.transform.position);
                    if (pi == n) { n.Interact(tools); Log.AppendLine($"    t={Now:0.0} 쪽지 읽음: {n.place}"); return true; }
                    Log.AppendLine($"    t={Now:0.0} 쪽지에 손이 안 닿음: {n.place} (가장 가까운 것 {(pi != null ? pi.name : "없음")})");
                    return true;
                }
            };
        }

        /// <summary>쪽지 앞에 설 자리(글씨가 보이는 쪽 1.1m — 0.85m는 경비실 CCTV 책상에 막혀 끼였다. 손 닿는 거리 1.4m)</summary>
        public static Vector3 NoteStand(int color)
        {
            foreach (var c in UnityEngine.Object.FindObjectsByType<CodeNote>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.color == color)
                {
                    Vector3 p = c.transform.position + c.transform.forward * 1.1f; p.y = 0f;
                    // 정면 1.1m가 걸을 수 없는 곳일 때만 가장 가까운 걸을 수 있는 곳으로(그것도 읽는 거리 안일 때만).
                    // 2026-12-14: 늘 옮겼더니 빨강(CCTV 메모) 서는 자리가 1.5m 밖으로 밀려 「손이 안 닿음」
                    if (!UnityEngine.AI.NavMesh.SamplePosition(p, out _, 0.25f, UnityEngine.AI.NavMesh.AllAreas)
                        && UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 1.2f, UnityEngine.AI.NavMesh.AllAreas))
                    {
                        Vector3 q = hit.position; q.y = 0f; Vector3 n = c.transform.position; n.y = 0f;
                        if ((q - n).magnitude < c.radius - 0.15f) p = q;
                    }
                    return p;
                }
            return Vector3.zero;
        }

        /// <summary>배전반: UI를 열고 정답 스위치를 차례로 누른다</summary>
        public static Step Breaker()
        {
            int i = 0; float next = 0f; BreakerPanel b = null; int[] sol = null;
            return new Step
            {
                name = "breaker",
                enter = () => { b = UnityEngine.Object.FindAnyObjectByType<BreakerPanel>(); i = -1; },
                tick = () =>
                {
                    Hold(false);
                    if (b.Solved) return true;
                    if (Now < next) return false;
                    next = Now + 0.3f;
                    if (i < 0) { b.Interact(tools); sol = b.SolutionCells(); i = 0; return false; }
                    if (i < sol.Length) b.Press(sol[i++]);
                    return b.Solved;
                }
            };
        }

        /// <summary>레이저 격자 통과: 빔 k가 꺼진 박자에 다음 칸으로(들어갈 때 0→3, 나올 때 3→0)</summary>
        public static readonly float[] LaserMids = { 4.4f, 3.1f, 2.3f, 1.5f, 0.72f };
        public static readonly Vector3 LaserLaneDir = new Vector3(-0.694f, 0f, 0.72f).normalized;
        public const float LaserLaneSide = 0f; // 받침 앞 정면으로(옆으로 비키지 않는다)
        /// <summary>레이저 길 위 한 점(코어에서 법선 거리 off, 받침 옆으로 비킨 줄)</summary>
        public static Vector3 LaserLane(float off) => LaserGrid.Core + LaserLaneDir * LaserLaneSide + LaserGrid.Normal * off;

        public static List<Step> Laser(bool inward)
        {
            var steps = new List<Step>();
            LaserGrid grid = null;
            // 2026-12-28 A묶음 2번 + 감독 결정: 빔 LaserGrid.Offsets {3.5, 2.7, 1.9, 1.1} · 판정 0.28 → 빔 사이 칸 가운데 {3.1, 2.3, 1.5}, 마지막은 받침 앞 정면 0.72(안전 띠 0.65~0.82)
            Vector3 core = LaserGrid.Core + LaserLaneDir * LaserLaneSide;
            Vector3 n = LaserGrid.Normal;
            float[] mids = LaserMids;
            for (int j = 0; j < 4; j++)
            {
                int beam = inward ? j : 3 - j;
                Vector3 from = core + n * (inward ? mids[j] : mids[4 - j]);
                Vector3 to = core + n * (inward ? mids[j + 1] : mids[3 - j]);
                bool going = false;
                float goAt = -1f;
                bool coreExit = !inward && j == 0; // 2026-12-30: 코어 앞에서 돌아 나오는 첫 칸만 — 몸을 돌리고 감속까지 하면 빔 4번을 지나는 데 1.3초 걸려 꺼짐 1.1초 안에 못 지났다
                steps.Add(new Step
                {
                    name = $"laser beam {beam + 1} " + (inward ? "in" : "out"),
                    target = from,
                    enter = () => { going = false; goAt = -1f; grid = UnityEngine.Object.FindAnyObjectByType<LaserGrid>(); },
                    tick = () =>
                    {
                        var p = player.transform.position;
                        if (!going)
                        {
                            if (Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(from.x, 0, from.z)) > 0.06f) { Drive(from, false, false); return false; } // 2026-12-29 셋째 밤 4/4 경보: 0.15 m 빗나간 채 서면 빔(판정 0.28, 칸 가운데에서 0.38~0.4 m)에 닿았다 — 안전 띠는 가운데 ±0.07~0.12 m
                            Hold(false);
                            if (coreExit) { Vector3 f = to - from; f.y = 0f; if (f.sqrMagnitude > 0.0001f) player.transform.rotation = Quaternion.LookRotation(f); } // 사람도 기다리는 동안 나갈 쪽을 본다
                            if (goAt >= 0f)
                            {
                                if (Now < goAt) return false; // 사람: 빔이 꺼진 걸 보고 반응하기까지
                                // 사람은 늦었다 싶으면 한 바퀴 더 기다린다(가끔은 그냥 들어가는 실수). 2026-12-12 빌드 49: 남은 시간을 안 보고 들어가 거의 매번 닿았다
                                if (grid.OffBeam != beam || grid.TimeToNextStep < (coreExit ? 0.8f : 0.7f))
                                {
                                    if (!Chance(0.2f)) { goAt = -1f; Log.AppendLine($"    t={Now:0.0} 레이저 {beam + 1}번: 늦어서 다음 차례 기다림"); return false; }
                                    Mistake($"레이저 {beam + 1}번에 늦게 들어감(남은 {grid.TimeToNextStep:0.00}초)");
                                }
                                going = true;
                            }
                            else if (grid.OffBeam == beam && grid.TimeToNextStep > (coreExit ? 0.95f : 0.55f)) // 2026-12-30: 코어 앞에서 돌아 나오면 빔을 지나는 데 1.2초 걸려 0.55초 남기고 들어가면 스쳤다(꺼짐 1.1초)
                            {
                                if (Human) { goAt = Now + R(0.1f, 0.35f); return false; } // 박자음을 세며 준비하므로 반응이 짧다
                                going = true;
                            }
                            else { waitAccum += Time.deltaTime; return false; }
                        }
                        Vector3 d = to - p; d.y = 0f;
                        if (d.magnitude < 0.05f) { Hold(false); return true; } // 2026-12-29: 0.12에서 멈추면 받침 앞 칸(안전 띠 0.65~0.82)을 벗어나 빔 4번 가장자리에 선다
                        Drive(coreExit && d.magnitude > 0.3f ? to + d.normalized * 0.5f : to, false, false); // 빔을 지날 때까지 감속하지 않는다
                        return false;
                    }
                });
            }
            return steps;
        }

        public static Step ThrowAt(Vector3 target)
        {
            float t0 = 0f;
            return new Step
            {
                name = $"throw → {target.x:0.0},{target.z:0.0}",
                enter = () => { t0 = Now; if (!tools.ThrowAt(target)) Log.AppendLine("    던질 물건 없음"); },
                tick = () => { Hold(true); return Now - t0 > 1.8f; }
            };
        }

        public static Step Takedown(string guardName)
        {
            GuardAI g = null;
            return new Step
            {
                name = "takedown " + guardName,
                enter = () => g = GameObject.Find("Guards/" + guardName)?.GetComponent<GuardAI>(),
                tick = () =>
                {
                    if (g == null || g.IsKnockedOut) return true;
                    if (g.CanBeTakenDownBy(player)) { Hold(true); return tools.TryTakedown(); }
                    Vector3 behind = g.transform.position - g.transform.forward * 1.0f;
                    // 멀 때는 걸어서 따라붙고(발소리 3m), 가까워지면 웅크려 소리 없이
                    bool far = Vector3.Distance(player.transform.position, g.transform.position) > 4.2f;
                    // 벽을 돌아가도록 NavMesh 경로의 다음 모통이를 따라간다
                    var path = NavPath(player.transform.position, behind);
                    Vector3 next = behind;
                    for (int i = 1; i < path.Count; i++)
                    {
                        Vector3 dd = path[i] - player.transform.position; dd.y = 0f;
                        if (dd.magnitude > 0.3f || i == path.Count - 1) { next = path[i]; break; }
                    }
                    Drive(next, !far, false);
                    return false;
                }
            };
        }

        public static Step Drag(bool start)
        {
            float t0 = 0f;
            // 잡기는 기절체가 다 쓰러진 뒤에만 된다(GuardAI.Settled) — 될 때까지 최대 4초 기다린다
            return new Step
            {
                name = start ? "drag start" : "drag drop",
                enter = () => { t0 = Time.time; },
                tick = () =>
                {
                    if (tools.InTakedown) return false;
                    if (start && tools.Dragging != null) return true;
                    if (!start && tools.Dragging == null) return true;
                    bool ok = tools.ToggleDrag();
                    return ok || !start || Time.time - t0 > 4f;
                }
            };
        }

        public static Step Restart(bool fromCheckpoint)
        {
            int phase = 0; GameManager old = null;
            return new Step
            {
                name = "restart" + (fromCheckpoint ? " (checkpoint)" : " (beginning)"),
                enter = () => { phase = 0; },
                tick = () =>
                {
                    var gm = GameManager.Instance;
                    if (phase == 0)
                    {
                        old = gm;
                        if (fromCheckpoint) gm.Restart(); else gm.RestartFromBeginning();
                        phase = 1;
                        player = null;
                        legCache.Clear();
                        return false;
                    }
                    if (gm == null || gm == old || Time.timeSinceLevelLoad < 0.1f) return false;
                    player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                    tools = player.GetComponent<PlayerTools>();
                    lastSafe = prevSafe = player.transform.position;
                    return true;
                }
            };
        }

        public static void ResetSafe() { if (player != null) lastSafe = prevSafe = player.transform.position; }
    }
}

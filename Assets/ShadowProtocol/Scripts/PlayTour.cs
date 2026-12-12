using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 사람 플레이 대역(-autotest-play, 2026-12-11 사용자 "직접 사람이 플레이하는 시점으로 직접 플레이해서 문제점 확인하고 고쳐놔").
    /// 실제 3인칭 카메라를 마우스처럼 돌리고(초당 최대 200°) 카메라 기준 WASD 입력(가상 입력)으로 걷는다. 경로는 NavMesh로 잇는다.
    /// 경비는 주인공을 못 보게 한다(GuardAI.IgnorePlayer) — 잠입 판정이 아니라 사람이 보는 화면·조작 문제를 찾는 용도.
    /// 기록: 끼임, 카메라가 물체 속, 카메라가 주인공에 바짝 붙음, 벽에 주인공이 가려짐, 바닥 아래로 빠짐, 프레임 끊김.
    /// 결과: 캡처 폴더에 tour_*.png(3초마다), look_*.png(멈춰 둘러본 곳), issue_*.png(문제 순간), tour_report.txt.
    /// </summary>
    public static class PlayTour
    {
        class WP
        {
            public Vector3 p; public string label; public bool crouch, run; public float lookYaw = float.NaN, hold; public string keypad;
        }

        static readonly List<string> issues = new List<string>();
        static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        static readonly Dictionary<string, Vector3> lastIssuePos = new Dictionary<string, Vector3>();
        static int shot, issueShots, skipHitch;
        static string dir;
        static string where = "";

        static WP W(float x, float z, string label = null, float y = 0f, bool crouch = false, bool run = false, float look = float.NaN, float hold = 0f, string keypad = null)
            => new WP { p = new Vector3(x, y, z), label = label, crouch = crouch, run = run, lookYaw = look, hold = hold, keypad = keypad };

        static List<WP> Route()
        {
            return new List<WP>
            {
                // 야드 → 정면 하역문(달리기)
                W(-56.5f, -13f, "부두 시작", look: 0f, hold: 2.5f), W(-52f, -10.5f, "부두(화물선 쪽)", look: -70f, hold: 2f), W(-46.6f, -11.4f, run: true), W(-46.2f, -4.4f),
                W(-41.6f, -4.4f, "서쪽 출입문", look: 90f, hold: 1.5f), W(-38.6f, -4.4f, "야드 서쪽", run: true), W(-31f, -0.4f, run: true), W(-24f, -0.8f), W(-17.5f, -1f, "하역문 앞"),
                W(-13.6f, -0.6f, "홀 입구", look: 90f, hold: 2f),
                // 홀 서쪽 경사로 → 캣워크
                W(-13f, -2.5f, "경사로 아래"), W(-13f, -9.2f, "경사로 위", y: 3.2f), W(-5f, -10.1f, "캣워크", y: 3.2f, look: 10f, hold: 2f),
                W(-13f, -9.2f, y: 3.2f), W(-13f, -2.5f, "경사로 내려옴"),
                // 홀 A 구역 통로 → 사무동 문
                W(-6.5f, -4.5f, "A 구역 통로", look: 0f, hold: 1.5f), W(-6.5f, 5f), W(-5.3f, 9.5f, "사무동 문 앞", look: 0f, hold: 1f),
                W(-5.3f, 12.7f, "사무 복도", crouch: true, look: -90f, hold: 1.5f),
                // 경비실
                W(-11.3f, 13.1f, crouch: true), W(-11.3f, 15.6f, "경비실", look: 90f, hold: 2f), W(-13.2f, 17.6f, "경비실 안쪽", look: 0f, hold: 1.5f), W(-11.3f, 13.1f, "경비실 나옴"),
                // 사무실
                W(-3.3f, 13.1f), W(-3.3f, 15.8f, "사무실", look: -90f, hold: 2f), W(-1.5f, 18f, "사무실 안쪽", look: 0f, hold: 1.5f), W(-3.3f, 13.1f, "사무실 나옴"),
                // 창고
                W(2.7f, 13.1f), W(2.7f, 15.6f, "창고", look: 0f, hold: 1.5f), W(2.7f, 13.1f, "창고 나옴"),
                // 옆문 키패드 → 서버실(레이저 바깥만)
                W(4.4f, 12.75f, "옆문 키패드", look: 90f, hold: 1f, keypad: "Keypad_Side"),
                W(6.9f, 12.9f, "서버실 문"), W(8.3f, 14.6f, "서버실(아르고스 화면)", look: -90f, hold: 2.5f), W(8.3f, 14.6f, "서버실(레시피 쪽)", look: 45f, hold: 2f),
                W(6.9f, 12.9f, "서버실 나옴"), W(4.2f, 12.9f),
                // 복도 서쪽 문 → 야드 → 시작 지점
                W(-14.4f, 12.9f, "복도 서쪽 끝", look: -90f, hold: 1f), W(-17.5f, 12.9f, "야드 북쪽"), W(-22.6f, 8.3f), W(-26.8f, 11f), W(-30.5f, 10.2f, run: true),
                W(-38.2f, 8f, run: true), W(-38.6f, -4.4f, run: true), W(-41.6f, -4.4f, "서쪽 출입문"), W(-46.2f, -4.4f), W(-46.6f, -11.4f, run: true),
                W(-56.5f, -13f, "시작 지점(부두)", look: -20f, hold: 2f),
            };
        }

        public static IEnumerator Run(PlayerController player, string captureDir)
        {
            dir = captureDir;
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            GuardAI.IgnorePlayer = true;
            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            var cc = player.GetComponent<CharacterController>();
            var playerCols = new HashSet<Collider>(player.GetComponentsInChildren<Collider>());
            player.InputEnabled = true;
            player.UseVirtualInput = true;
            player.VirtualMoveIsWorld = false;
            float camYaw = tpc != null ? tpc.Yaw : player.transform.eulerAngles.y;
            float pitch = 14f;
            float t0 = Time.time, nextShot = 0f, stuckT = 0f, total = 0f;
            Vector3 lastPos = player.transform.position;
            float walked = 0f;
            var frameMs = new List<float>();
            var route = Route();
            Debug.Log($"[PlayTour] 시작: 지점 {route.Count}곳, 시작 위치 {player.transform.position}");
            yield return new WaitForSeconds(1.5f);

            for (int wi = 0; wi < route.Count; wi++)
            {
                var wp = route[wi];
                if (!string.IsNullOrEmpty(wp.label)) where = wp.label;
                player.VirtualCrouch = wp.crouch;
                player.VirtualRun = wp.run;
                var corners = Corners(player.transform.position, wp.p);
                int ci = 0;
                float segT = 0f;
                while (ci < corners.Count)
                {
                    float dt = Time.deltaTime;
                    segT += dt; total += dt;
                    frameMs.Add(Time.unscaledDeltaTime * 1000f);
                    if (skipHitch > 0) skipHitch--; // 화면 저장 직후 프레임은 저장 비용이라 뺀다
                    else if (Time.unscaledDeltaTime > 0.1f && Time.time - t0 > 3f) Issue("프레임 끊김", player.transform.position, $"{Time.unscaledDeltaTime * 1000f:0}ms");
                    Vector3 pos = player.transform.position;
                    Vector3 d = corners[ci] - pos; d.y = 0f;
                    float reach = ci == corners.Count - 1 ? 0.3f : 0.45f;
                    if (d.magnitude < reach) { ci++; continue; }
                    // 마우스처럼: 가야 할 방향으로 카메라를 돌린다(멀리 꺾이면 걸음을 줄인다)
                    float want = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    if (tpc != null) camYaw = tpc.Yaw; // 마우스처럼 지금 시점에 더한다(카메라 자동 보정이 반영되게)
                    camYaw = Mathf.MoveTowardsAngle(camYaw, want, 200f * dt);
                    if (tpc != null) tpc.SetAngles(camYaw, pitch);
                    float camY = Camera.main != null ? Camera.main.transform.eulerAngles.y : camYaw;
                    Vector3 local = Quaternion.Euler(0f, -camY, 0f) * d.normalized;
                    float off = Mathf.Abs(Mathf.DeltaAngle(camY, want));
                    float mag = off > 70f ? 0.35f : 1f;
                    player.VirtualMove = new Vector2(local.x, local.z) * mag;

                    // 끼임: 입력이 있는데 0.25 m/s 미만으로 1초
                    float moved = Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(lastPos.x, 0f, lastPos.z));
                    walked += moved;
                    float speed = moved / Mathf.Max(1e-4f, dt);
                    stuckT = speed < 0.25f ? stuckT + dt : 0f;
                    lastPos = pos;
                    if (stuckT > 1f && stuckT - dt <= 1f) Issue("끼임", pos, $"목표 {corners[ci]:F1}");
                    if (stuckT > 1f && stuckT < 2.5f)
                    {
                        // 사람처럼 옆으로 비비기
                        var side = Quaternion.Euler(0f, -camY, 0f) * Vector3.Cross(Vector3.up, d.normalized);
                        player.VirtualMove = new Vector2(local.x + side.x, local.z + side.z).normalized;
                    }
                    if (stuckT > 4f || segT > 60f)
                    {
                        Issue("끼임(순간이동)", pos, $"{corners[ci]:F1}로 옮김");
                        Warp(player, cc, corners[ci]);
                        stuckT = 0f; segT = 0f; ci++;
                        continue;
                    }
                    if (pos.y < corners[ci].y - 1.5f && pos.y < -0.5f) { Issue("바닥 아래로 빠짐", pos, ""); Warp(player, cc, corners[ci]); }

                    CheckCamera(player, playerCols);
                    if (Time.time - t0 > nextShot) { nextShot = Time.time - t0 + 3f; Shot("tour"); }
                    yield return null;
                }
                player.VirtualMove = Vector2.zero;

                if (wp.keypad != null)
                {
                    KeypadPanel k = null;
                    foreach (var kp in Object.FindObjectsByType<KeypadPanel>(FindObjectsInactive.Exclude)) if (kp.name == wp.keypad) k = kp;
                    if (k == null) Issue("키패드 없음", player.transform.position, wp.keypad);
                    else
                    {
                        // 서서 조작(웅크림 풀기)
                        player.VirtualCrouch = false;
                        yield return new WaitForSeconds(0.4f);
                        bool ok = k.Submit(PuzzleState.Code);
                        Debug.Log($"[PlayTour] {wp.keypad} 입력 → {(ok ? "열림" : "실패")}");
                        if (!ok) Issue("키패드 실패", player.transform.position, wp.keypad);
                        yield return new WaitForSeconds(1.5f);
                    }
                }
                if (wp.hold > 0f)
                {
                    float look = float.IsNaN(wp.lookYaw) ? camYaw : wp.lookYaw;
                    float h = 0f;
                    bool took = false;
                    while (h < wp.hold)
                    {
                        h += Time.deltaTime;
                        camYaw = Mathf.MoveTowardsAngle(camYaw, look, 150f * Time.deltaTime);
                        if (tpc != null) tpc.SetAngles(camYaw, pitch);
                        CheckCamera(player, playerCols);
                        if (!took && Mathf.Abs(Mathf.DeltaAngle(camYaw, look)) < 1f && h > 0.8f) { took = true; Shot("look", wp.label); }
                        yield return null;
                    }
                    if (!took) Shot("look", wp.label);
                }
            }

            player.VirtualMove = Vector2.zero;
            GuardAI.IgnorePlayer = false;
            frameMs.Sort();
            float p95 = frameMs.Count > 0 ? frameMs[Mathf.Min(frameMs.Count - 1, (int)(frameMs.Count * 0.95f))] : 0f;
            float avg = 0f; foreach (var f in frameMs) avg += f; avg /= Mathf.Max(1, frameMs.Count);
            var sb = new StringBuilder();
            sb.AppendLine($"[PlayTour] 끝: {total:0}초, 걸은 거리 {walked:0}m, 프레임 평균 {avg:0.0}ms(느린 5% {p95:0.0}ms), 문제 {issues.Count}건");
            foreach (var kv in counts) sb.AppendLine($"  {kv.Key}: {kv.Value}회");
            if (wallBy.Count > 0) { var wl = new List<KeyValuePair<string, int>>(wallBy); wl.Sort((x, y) => y.Value.CompareTo(x.Value)); var wsb = new StringBuilder("    가린 벽: "); for (int wi = 0; wi < Mathf.Min(6, wl.Count); wi++) wsb.Append($"{wl[wi].Key} {wl[wi].Value} "); sb.AppendLine(wsb.ToString()); }
            foreach (var s in issues) sb.AppendLine("  - " + s);
            Debug.Log(sb.ToString());
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "tour_report.txt"), sb.ToString());
        }

        /// <summary>
        /// 잠입 플레이(-autotest-stealth [hall|office]): 경비가 정상으로 감시하는 상태에서 검증된 잠입 봇(ShadowProtocolBot) 경로를 그대로 돈다.
        /// 봇은 월드 방향 입력을 쓰고, 카메라는 사람처럼 이동 방향을 따라 돌린다(초당 120°). 발각·끼임·카메라 문제·끊김을 기록하고
        /// 탈출하면 결말 선택 창(실제 화면)을 찍은 뒤 결말 2를 고르고 결과 화면을 찍는다.
        /// </summary>
        public static IEnumerator Stealth(PlayerController player, string captureDir, string route)
        {
            dir = captureDir;
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            GuardAI.IgnorePlayer = false;
            var gm = GameManager.Instance;
            var steps = route == "office" ? ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.OfficeTools()
                      : route == "code" ? ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.CodeRoute()
                      : ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.HallQuiet();
            ShadowProtocol.EditorTools.ShadowProtocolBot.RuntimeDriven = true;
            ShadowProtocol.EditorTools.ShadowProtocolBot.Run(route, steps);
            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            var playerCols = new HashSet<Collider>(player.GetComponentsInChildren<Collider>());
            float camYaw = tpc != null ? tpc.Yaw : player.transform.eulerAngles.y;
            float t0 = Time.time, nextShot = 0f, stuckT = 0f, nextVision = 20f, visionShotAt = 0f;
            Vector3 last = player.transform.position;
            int lastDet = gm != null ? gm.Detections : 0;
            var frameMs = new List<float>();
            // 2026-12-12 사용자 "무조건 1배속에 플레이어 눈높이": 배속(timeScale)과 화면이 주인공 3인칭 카메라였는지 매 프레임 센다
            float scaleSum = 0f, scaleMax = 0f; int scaleFrames = 0, eyeFrames = 0, playFrames = 0;
            // 사람 대역: 실패(붙잡힘 · 막힘)하면 사람처럼 체크포인트에서 다시 한다(최대 3번 더)
            bool human = ShadowProtocol.EditorTools.ShadowProtocolBot.Human;
            int maxAttempts = human ? 4 : 1, attempt = 1;
            var attempts = new List<string>();
            Debug.Log($"[PlayTour] 잠입 플레이 시작: 경로 {route}, 단계 {steps.Count}, {(human ? "사람 대역" : "정답 봇")}");
            while (true)
            {
            while (ShadowProtocol.EditorTools.ShadowProtocolBot.Running)
            {
                if (GameManager.GameplayActive)
                {
                    playFrames++;
                    scaleSum += Time.timeScale; scaleFrames++; scaleMax = Mathf.Max(scaleMax, Time.timeScale);
                    if (tpc != null && tpc.enabled && !tpc.IsTopDown && Camera.main != null && Camera.main.transform == tpc.transform) eyeFrames++;
                }
                if (gm != null && gm.ChoiceOpen) { ShadowProtocol.EditorTools.ShadowProtocolBot.Stop($"탈출 → 결말 선택 창 t={gm.Elapsed:0.0}s 발각 {gm.Detections} 기절 {gm.Knockouts}"); break; }
                ShadowProtocol.EditorTools.ShadowProtocolBot.RuntimeFrame();
                float dt = Time.deltaTime;
                int si = ShadowProtocol.EditorTools.ShadowProtocolBot.StepIndex;
                if (si < steps.Count) where = steps[si].name;
                frameMs.Add(Time.unscaledDeltaTime * 1000f);
                if (skipHitch > 0) skipHitch--;
                else if (Time.unscaledDeltaTime > 0.1f && Time.time - t0 > 3f) Issue("프레임 끊김", player.transform.position, $"{Time.unscaledDeltaTime * 1000f:0}ms");
                Vector3 pos = player.transform.position;
                Vector3 mv = pos - last; mv.y = 0f;
                float speed = mv.magnitude / Mathf.Max(1e-4f, dt);
                last = pos;
                if (speed > 0.4f)
                {
                    float heading = Mathf.Atan2(mv.x, mv.z) * Mathf.Rad2Deg;
                    if (tpc != null) camYaw = tpc.Yaw; // 마우스처럼 지금 시점에 더한다(카메라 자동 보정이 반영되게)
                    camYaw = Mathf.MoveTowardsAngle(camYaw, heading, 120f * dt);
                }
                if (tpc != null && gm != null && GameManager.GameplayActive) tpc.SetAngles(camYaw, 14f);
                // 봇이 일부러 기다리는 때(입력 0)는 끼임이 아니다
                stuckT = (player.VirtualMove.sqrMagnitude > 0.09f && speed < 0.25f) ? stuckT + dt : 0f;
                if (stuckT > 1.5f && stuckT - dt <= 1.5f) Issue("끼임", pos, "");
                if (gm != null && gm.Detections != lastDet) { lastDet = gm.Detections; Issue("발각", pos, $"누적 {gm.Detections}"); }
                if (GameManager.GameplayActive) CheckCamera(player, playerCols);
                if (Time.time - t0 > nextShot) { nextShot = Time.time - t0 + 4f; Shot("stealth"); }
                // 고스트 비전 화면(35초마다 0.9초 켜고 한 장)
                if (Time.time - t0 > nextVision) { nextVision += 35f; StealthSkills.ForceVision = true; visionShotAt = Time.time + 0.9f; }
                if (StealthSkills.ForceVision && Time.time > visionShotAt) { Shot("vision"); StealthSkills.ForceVision = false; }
                yield return null;
            }
            StealthSkills.ForceVision = false;
            string st = ShadowProtocol.EditorTools.ShadowProtocolBot.Status;
            bool failed = st.StartsWith("LOST") || st.StartsWith("timeout");
            string kind = st.StartsWith("LOST") ? "붙잡힘" : st.StartsWith("timeout") ? "막힘(150초 못 나아감 — 들킨 뒤 봇이 빠져나갈 길을 못 찾는 봇 한계일 수 있음)" : st.StartsWith("WON") || st.StartsWith("탈출") ? "성공" : "기타";
            attempts.Add($"{attempt}회차 [{kind}]: {st} (단계 {ShadowProtocol.EditorTools.ShadowProtocolBot.StepIndex}/{steps.Count})");
            if (!failed || attempt >= maxAttempts) break;
            // 실패 화면을 한 장 남기고, 사람처럼 R(체크포인트에서 다시)
            Issue("실패", player != null ? player.transform.position : Vector3.zero, st);
            yield return new WaitForSeconds(2.5f);
            Shot("fail", $"실패_{attempt}");
            int failIdx = ShadowProtocol.EditorTools.ShadowProtocolBot.StepIndex;
            Vector3 failPos = player != null ? player.transform.position : Vector3.zero;
            string failName = failIdx < steps.Count ? steps[failIdx].name : "";
            var oldGm = GameManager.Instance;
            if (oldGm != null) oldGm.Restart();
            float wait = 0f;
            while ((GameManager.Instance == null || GameManager.Instance == oldGm || Time.timeSinceLevelLoad < 1f) && wait < 20f) { wait += Time.unscaledDeltaTime; yield return null; }
            gm = GameManager.Instance;
            if (gm != null && gm.Flow != GameManager.FlowState.Playing) gm.StartMission();
            yield return new WaitForSeconds(0.5f);
            player = gm != null ? gm.player : Object.FindAnyObjectByType<PlayerController>();
            if (player == null) { attempts.Add("다시 하기 실패: 주인공을 못 찾음"); break; }
            tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            playerCols = new HashSet<Collider>(player.GetComponentsInChildren<Collider>());
            last = player.transform.position;
            camYaw = tpc != null ? tpc.Yaw : player.transform.eulerAngles.y;
            lastDet = gm != null ? gm.Detections : 0;
            attempt++;
            // 사람처럼 길 바꾸기: 홀을 건너다(캣워크 · 남쪽 바닥) 잡혔으면 다음엔 다른 길(적응형 지휘가 그 자리로 순찰을 옮긴다)
            if (route != "office" && route != "code"
                && (failName.Contains("catwalk") || failName.Contains("ramp") || (failPos.z < -7f && failPos.x > -12.5f && failPos.x < 14f)))
            {
                ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.HallFloor = !ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.HallFloor;
                steps = ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.HallQuiet();
                ShadowProtocol.EditorTools.ShadowProtocolBot.Steps = steps;
                // 건너기 앞 단계들은 두 길이 같으므로 failIdx는 그대로 쓴다
                attempts.Add($"  → 길 바꿈: 홀을 {(ShadowProtocol.EditorTools.ShadowProtocolBotRoutes.HallFloor ? "남쪽 바닥" : "캣워크")}으로");
            }
            int resume = ShadowProtocol.EditorTools.ShadowProtocolBot.NearestStep(player.transform.position, failIdx);
            Debug.Log($"[PlayTour] {attempt}회차: 체크포인트({player.transform.position:F1})에서 다시, 단계 {resume}부터");
            ShadowProtocol.EditorTools.ShadowProtocolBot.ResumeAt(resume);
            }
            player.VirtualMove = Vector2.zero;
            string status = ShadowProtocol.EditorTools.ShadowProtocolBot.Status;
            if (gm != null && gm.ChoiceOpen)
            {
                where = "결말 선택";
                yield return new WaitForSeconds(2.5f);
                Shot("ending", "결말_선택");
                yield return new WaitForSeconds(1.5f);
                gm.ChooseEnding(2);
                yield return new WaitForSeconds(2f);
                Shot("ending", "결과_1");
                yield return new WaitForSeconds(5f);
                Shot("ending", "결과_2");
                status += $" → 결말 {gm.Ending}, 결과 {gm.CurrentResult}";
            }
            else
            {
                yield return new WaitForSeconds(2f);
                Shot("ending", "결과");
            }
            frameMs.Sort();
            float p95 = frameMs.Count > 0 ? frameMs[Mathf.Min(frameMs.Count - 1, (int)(frameMs.Count * 0.95f))] : 0f;
            float avg = 0f; foreach (var f in frameMs) avg += f; avg /= Mathf.Max(1, frameMs.Count);
            var sb = new StringBuilder();
            sb.AppendLine($"[PlayTour] 잠입 플레이 끝: {status}");
            sb.AppendLine($"  방식: {(human ? "사람 대역(실수 " + ShadowProtocol.EditorTools.ShadowProtocolBot.Mistakes + "번)" : "정답 봇")} · 휘파람 {ShadowProtocol.EditorTools.ShadowProtocolBot.Whistles}번 · 제압 {ShadowProtocol.EditorTools.ShadowProtocolBot.Takedowns}번(놓침 {ShadowProtocol.EditorTools.ShadowProtocolBot.TakedownMisses}, 몸 숨김 {ShadowProtocol.EditorTools.ShadowProtocolBot.BodiesHidden}), 시도 {attempt}번" + (attempt > 1 ? $"(실패 {attempt - 1}번)" : ""));
            foreach (var a in attempts) sb.AppendLine("    " + a);
            sb.AppendLine($"  배속: 평균 {(scaleFrames > 0 ? scaleSum / scaleFrames : 0f):0.000} 최대 {scaleMax:0.00} / 주인공 3인칭 카메라 화면 {(playFrames > 0 ? 100f * eyeFrames / playFrames : 0f):0.0}%");
            sb.AppendLine($"  암호 조각: 알아낸 칸 {PuzzleState.NotesRead.Count}/4(쪽지 · 힌트 합계, 어느 쪽인지는 아래 봇 기록)");
            sb.AppendLine($"  {Time.time - t0:0}초, 프레임 평균 {avg:0.0}ms(느린 5% {p95:0.0}ms), 문제 {issues.Count}건");
            foreach (var kv in counts) sb.AppendLine($"  {kv.Key}: {kv.Value}회");
            if (wallBy.Count > 0) { var wl = new List<KeyValuePair<string, int>>(wallBy); wl.Sort((x, y) => y.Value.CompareTo(x.Value)); var wsb = new StringBuilder("    가린 벽: "); for (int wi = 0; wi < Mathf.Min(6, wl.Count); wi++) wsb.Append($"{wl[wi].Key} {wl[wi].Value} "); sb.AppendLine(wsb.ToString()); }
            foreach (var s in issues) sb.AppendLine("  - " + s);
            sb.AppendLine(ShadowProtocol.EditorTools.ShadowProtocolBot.Log.ToString());
            Debug.Log(sb.ToString());
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "stealth_report.txt"), sb.ToString());
        }

        /// <summary>
        /// 잠입 기술 시험(-autotest-skills, 2026-12-11): 자동 잠행 자세(경비 근접 → 낮춤, 멀어짐 → 섬), 고스트 비전 화면, 휘파람 유인 반응을 확인한다.
        /// </summary>
        public static IEnumerator Skills(PlayerController player, string captureDir)
        {
            dir = captureDir;
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            var cc = player.GetComponent<CharacterController>();
            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            void Log(string l) { sb.AppendLine("  " + l); Debug.Log("[PlayTour] 기술 시험: " + l); }
            yield return new WaitForSeconds(2.5f);
            where = "야드 시작";
            Log($"시작 자세: 웅크림={player.IsCrouching} 자동={player.AutoCrouching}");
            StealthSkills.ForceVision = true; yield return new WaitForSeconds(1.2f);
            Shot("skills", "고스트비전_야드"); yield return null;
            StealthSkills.ForceVision = false; yield return new WaitForSeconds(0.8f);

            // 홀에서 순찰 중인 경비 하나를 고른다(홀 가운데에서 가장 가까운)
            GuardAI target = null; float best = 1e9f;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.stationary || g.State != GuardState.Patrol) continue;
                Vector3 gp = g.transform.position;
                if (Mathf.Abs(gp.x) > 15f || Mathf.Abs(gp.z) > 11f || gp.y > 1f) continue;
                float d = gp.sqrMagnitude;
                if (d < best) { best = d; target = g; }
            }
            if (target == null) { Log("홀 순찰 경비 없음 — 시험 중단"); Finish(sb); yield break; }
            Log($"대상 경비: {target.callSign} ({target.transform.position.x:0.0}, {target.transform.position.z:0.0})");

            // 1) 자동 잠행: 경비 6.5 m 뒤에 두고 입력 없이 기다린다(시야는 잠시 끈다)
            GuardAI.IgnorePlayer = true;
            Vector3 back = target.transform.position - target.transform.forward * 6.5f;
            if (UnityEngine.AI.NavMesh.SamplePosition(back, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) back = hit.position;
            player.UseVirtualInput = false;
            Warp(player, cc, back);
            where = "홀 경비 근접";
            Vector3 toG = target.transform.position - back; toG.y = 0f;
            if (tpc != null) tpc.SetAngles(Mathf.Atan2(toG.x, toG.z) * Mathf.Rad2Deg, 12f);
            yield return new WaitForSeconds(1.5f);
            float dG = Vector3.Distance(player.transform.position, target.transform.position);
            Log($"경비 {dG:0.0}m: 웅크림={player.IsCrouching} 자동={player.AutoCrouching} (기대: 둘 다 True)");
            if (!player.AutoCrouching) Issue("자동 잠행 안 켜짐", player.transform.position, $"{dG:0.0}m");
            Shot("skills", "자동잠행_경비근접"); yield return null;
            StealthSkills.ForceVision = true; yield return new WaitForSeconds(1.2f);
            Shot("skills", "고스트비전_홀"); yield return null;
            StealthSkills.ForceVision = false; yield return new WaitForSeconds(0.6f);

            // 2) 휘파람: 경비가 소리 난 곳으로 오는지(불기 직전 경비 5.5 m 뒤로 다시 선다 — 순찰로 멀어졌을 수 있다)
            back = target.transform.position - target.transform.forward * 5.5f;
            if (UnityEngine.AI.NavMesh.SamplePosition(back, out hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) back = hit.position;
            Warp(player, cc, back);
            toG = target.transform.position - back; toG.y = 0f;
            yield return null;
            GuardAI.IgnorePlayer = false;
            var st0 = target.State; float d0 = Vector3.Distance(player.transform.position, target.transform.position);
            bool ok = StealthSkills.Instance != null && StealthSkills.Instance.Whistle();
            Vector3 whistlePos = player.transform.position;
            // 소리 난 자리에서 옆 3 m로 비켜 숨는다(경비는 소리 난 자리로 간다)
            Vector3 side = whistlePos + Vector3.Cross(Vector3.up, toG.normalized) * 3f;
            if (UnityEngine.AI.NavMesh.SamplePosition(side, out hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) Warp(player, cc, hit.position);
            yield return new WaitForSeconds(0.6f);
            var st1 = target.State;
            yield return new WaitForSeconds(3.4f);
            float d1 = Vector3.Distance(whistlePos, target.transform.position);
            where = "휘파람 반응";
            Log($"휘파람 {(ok ? "불었음" : "실패")}: {target.callSign} {st0}→{st1}→{target.State}, 소리 자리까지 {d0:0.0}m → {d1:0.0}m (기대: 의심 상태로 다가옴)");
            if (!ok || (st1 == GuardState.Patrol && target.State == GuardState.Patrol)) Issue("휘파람에 반응 없음", whistlePos, target.callSign);
            Vector3 toG2 = target.transform.position - player.transform.position; toG2.y = 0f;
            if (tpc != null) tpc.SetAngles(Mathf.Atan2(toG2.x, toG2.z) * Mathf.Rad2Deg, 12f);
            yield return new WaitForSeconds(0.3f);
            Shot("skills", "휘파람_경비가옴"); yield return null;

            // 3) 멀어지면 다시 선다 + 서서 걷기
            GuardAI.IgnorePlayer = true;
            Warp(player, cc, new Vector3(-37.8f, 0f, -6f));
            where = "야드 혼자";
            yield return new WaitForSeconds(2.6f);
            Log($"경비 멀리: 웅크림={player.IsCrouching} 자동={player.AutoCrouching} (기대: 둘 다 False)");
            if (player.IsCrouching) Issue("멀어져도 서지 않음", player.transform.position, "");
            player.UseVirtualInput = true; player.VirtualMoveIsWorld = true; player.VirtualCrouch = false; player.VirtualMove = new Vector2(0f, 1f);
            if (tpc != null) tpc.SetAngles(-30f, 10f);
            yield return new WaitForSeconds(1.6f);
            Shot("skills", "혼자일때_서서걷기"); yield return new WaitForSeconds(0.6f);
            player.VirtualMove = Vector2.zero; player.UseVirtualInput = false;

            GuardAI.IgnorePlayer = false;
            Finish(sb);
        }

        /// <summary>
        /// 전투 시험(2026-12-11, 해부학 지킴이 실전 확인 — Fable 5.2 검증이 "전투 동작이 시험에서 한 번도 재생되지 않았다"고 짚음):
        /// 홀 경비 앞에 서서 전투에 들어가 가상 입력으로 공격 연타·구르기를 섞어 30초 싸운다. 재생된 동작 이름과
        /// 지킴이가 잡은 항목을 combat_report.txt에 남긴다. 주인공 체력이 떨어지면 끝낸다.
        /// </summary>
        public static IEnumerator Combat(PlayerController player, string captureDir)
        {
            dir = captureDir;
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            var cc = player.GetComponent<CharacterController>();
            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            var pcb = player.GetComponent<PlayerCombat>();
            var pan = player.GetComponentInChildren<Animator>();
            yield return new WaitForSeconds(2.5f);
            GuardAI target = null; float best = 1e9f;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.stationary) continue;
                Vector3 gp = g.transform.position;
                if (Mathf.Abs(gp.x) > 15f || Mathf.Abs(gp.z) > 11f || gp.y > 1f) continue;
                float d = gp.sqrMagnitude;
                if (d < best) { best = d; target = g; }
            }
            if (target == null || pcb == null) { sb.AppendLine("  홀 경비 또는 전투 컴포넌트 없음"); goto done; }
            {
                Vector3 front = target.transform.position + target.transform.forward * 2.2f;
                if (NavMesh.SamplePosition(front, out var hit, 2f, NavMesh.AllAreas)) front = hit.position;
                Warp(player, cc, front);
                where = "전투";
                target.JoinCombat(player.transform.position);
                var played = new Dictionary<string, int>();
                float t0 = Time.time, nextAtk = 0f, nextDodge = 4f, nextShot = 1f, sample = 0f;
                int shots = 0, blockSamples = 0;
                float lastHp = pcb.Health;
                var hitTimes = new List<string>();
                player.UseVirtualInput = true; player.VirtualMoveIsWorld = true; player.VirtualMove = Vector2.zero;
                while (Time.time - t0 < 30f && pcb.Health > 0f)
                {
                    float t = Time.time - t0;
                    Vector3 to = target.transform.position - player.transform.position; to.y = 0f;
                    if (tpc != null && to.sqrMagnitude > 0.01f) tpc.SetAngles(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + 35f, 10f);
                    // 너무 멀어지면 다가간다
                    player.VirtualMove = to.magnitude > 2.4f ? new Vector2(to.normalized.x, to.normalized.z) : Vector2.zero;
                    // 2026-12-11 Fable 2차: 공격만 연타하면 7초 만에 쓰러져 막기·받아치기가 한 번도 재생되지 않았다
                    // → 3m 안 경비가 내려치려고 준비(WindingUp)하면 막는다(사람 플레이처럼). 막는 동안은 공격하지 않는다.
                    bool threat = false;
                    foreach (var gc in GuardCombat.All)
                        if (gc != null && gc.WindingUp && (gc.transform.position - player.transform.position).sqrMagnitude < 9f) { threat = true; break; }
                    pcb.VirtualBlock = threat;
                    if (threat) blockSamples++;
                    if (pcb.Health < lastHp - 0.01f) { hitTimes.Add($"{t:0.0}s(-{lastHp - pcb.Health:0})"); }
                    lastHp = pcb.Health;
                    if (t >= nextDodge) { pcb.VirtualDodge = true; nextDodge = t + 4f; player.VirtualMove = new Vector2(-to.normalized.z, to.normalized.x); }
                    else if (!threat && t >= nextAtk) { pcb.VirtualAttack = true; nextAtk = t + 0.25f; }
                    if (t >= sample && pan != null)
                    {
                        sample = t + 0.1f;
                        foreach (var ci in pan.GetCurrentAnimatorClipInfo(0))
                            if (ci.clip != null && ci.weight > 0.5f) played[ci.clip.name] = played.TryGetValue(ci.clip.name, out var c) ? c + 1 : 1;
                    }
                    if (t >= nextShot && shots < 8) { nextShot = t + 3.5f; shots++; Shot("combat", $"전투_{shots:00}"); }
                    // 경비가 기절·이탈했으면 다시 붙인다
                    if (target.IsKnockedOut)
                    {
                        GuardAI next = null; float nb = 1e9f;
                        foreach (var g in GuardAI.All)
                            if (g != null && !g.IsKnockedOut && !g.stationary) { float d = (g.transform.position - player.transform.position).sqrMagnitude; if (d < nb) { nb = d; next = g; } }
                        if (next == null) break;
                        target = next;
                        Vector3 f2 = target.transform.position + target.transform.forward * 2.2f;
                        if (NavMesh.SamplePosition(f2, out var h2, 2f, NavMesh.AllAreas)) f2 = h2.position;
                        Warp(player, cc, f2);
                        target.JoinCombat(player.transform.position);
                    }
                    yield return null;
                }
                player.VirtualMove = Vector2.zero; player.UseVirtualInput = false; pcb.VirtualBlock = false;
                sb.AppendLine($"  싸운 시간 {Time.time - t0:0.0}초, 주인공 체력 {pcb.Health:0}, 막은 프레임 {blockSamples}");
                sb.AppendLine("  맞은 시각: " + (hitTimes.Count > 0 ? string.Join(", ", hitTimes) : "없음"));
                sb.AppendLine("  재생된 주인공 동작(0.1초 표본 수): " + string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.OrderByDescending(played, x => x.Value), x => $"{x.Key} {x.Value}")));
            }
            done:
            sb.AppendLine("  " + AnatomyLimiter.Report().Replace("\n", "\n  "));
            sb.Insert(0, "[PlayTour] 전투 시험 끝\n");
            Debug.Log(sb.ToString());
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "combat_report.txt"), sb.ToString());
        }

        static void Finish(StringBuilder sb)
        {
            sb.Insert(0, $"[PlayTour] 잠입 기술 시험 끝: 문제 {issues.Count}건\n");
            foreach (var s in issues) sb.AppendLine("  - " + s);
            Debug.Log(sb.ToString());
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "skills_report.txt"), sb.ToString());
        }

        static List<Vector3> Corners(Vector3 from, Vector3 to)
        {
            var list = new List<Vector3>();
            var path = new NavMeshPath();
            if (NavMesh.SamplePosition(from, out var a, 1.5f, NavMesh.AllAreas) && NavMesh.SamplePosition(to, out var b, 1.5f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                for (int i = 1; i < path.corners.Length; i++) list.Add(path.corners[i]);
            }
            if (list.Count == 0) list.Add(to);
            return list;
        }

        static void Warp(PlayerController player, CharacterController cc, Vector3 p)
        {
            if (cc != null) cc.enabled = false;
            player.transform.position = p + Vector3.up * 0.05f;
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
        }

        static readonly Collider[] overlap = new Collider[16];
        static readonly Dictionary<string, int> wallBy = new Dictionary<string, int>();

        static void CheckCamera(PlayerController player, HashSet<Collider> playerCols)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 c = cam.transform.position;
            Vector3 head = player.transform.position + Vector3.up * (player.IsCrouching ? 1.0f : 1.5f);
            float dist = Vector3.Distance(c, head);
            if (dist < 0.9f) { var tpc = cam.GetComponent<ThirdPersonCamera>(); Issue("카메라가 주인공에 바짝 붙음", player.transform.position, $"{dist:0.00}m" + (tpc != null ? " [" + tpc.DebugState + "]" : "")); }
            int n = Physics.OverlapSphereNonAlloc(c, 0.06f, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (playerCols.Contains(overlap[i])) continue;
                var fade = overlap[i].GetComponentInParent<CameraFadeable>();
                if (fade != null && fade.cameraPassThrough) continue;
                Issue("카메라가 물체 속", player.transform.position, overlap[i].name);
                break;
            }
            if (Physics.Linecast(c, head, out var hit, ~0, QueryTriggerInteraction.Ignore) && !playerCols.Contains(hit.collider)
                && hit.collider.GetComponentInParent<CameraFadeable>() == null)
            {
                // 2026-12-12: 경비 몸이 카메라와 주인공 사이를 지나가는 것은 벽 문제가 아니다(따로 센다). 벽은 물체 이름별 횟수도 남긴다
                if (hit.collider.GetComponentInParent<GuardAI>() != null) Issue("경비가 카메라 앞을 지나감", player.transform.position, hit.collider.name);
                else
                {
                    wallBy.TryGetValue(hit.collider.name, out int wc); wallBy[hit.collider.name] = wc + 1;
                    Issue("벽에 주인공이 가려짐", player.transform.position, hit.collider.name);
                }
            }
        }

        static void Issue(string kind, Vector3 pos, string detail)
        {
            counts.TryGetValue(kind, out int c);
            counts[kind] = c + 1;
            // 같은 종류는 2 m 이상 떨어진 곳만 새로 기록
            if (lastIssuePos.TryGetValue(kind, out var lp) && Vector3.Distance(lp, pos) < 2f) return;
            lastIssuePos[kind] = pos;
            string line = $"{kind} @ {where} ({pos.x:0.0}, {pos.y:0.0}, {pos.z:0.0}) {detail}";
            issues.Add(line);
            Debug.Log("[PlayTour] " + line);
            if (issueShots < 40) { issueShots++; Shot("issue", kind); }
        }

        static void Shot(string kind, string label = null)
        {
            if (string.IsNullOrEmpty(dir)) return;
            shot++;
            string name = $"{kind}_{shot:000}_{(label ?? where).Replace(' ', '_').Replace('(', '_').Replace(')', '_')}.png";
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name), 1);
            skipHitch = 3;
        }
    }
}

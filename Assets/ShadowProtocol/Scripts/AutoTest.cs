using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 실행 인자 -autotest: 타이틀을 건너뛰고 임무를 시작해 30초 동안 경비 이동 거리를 재고 로그에 남긴 뒤 종료한다.
    /// (-autotest-seconds N 으로 시간 변경). 빌드 exe에서 NavMesh·경비 이동을 사람 없이 확인하는 용도.
    /// </summary>
    public class AutoTest : MonoBehaviour
    {
        static bool created;
        float seconds = 30f;
        int navErrors, errors, exceptions;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (created || !HasArg("-autotest")) return;
            created = true;
            var go = new GameObject("AutoTest");
            DontDestroyOnLoad(go);
            go.AddComponent<AutoTest>();
        }

        static bool HasArg(string a)
        {
            foreach (var s in System.Environment.GetCommandLineArgs()) if (s == a) return true;
            return false;
        }

        static string ArgValue(string a)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == a) return args[i + 1];
            return null;
        }

        static float Avg(List<float> l) { if (l.Count == 0) return 0f; float s = 0f; foreach (var v in l) s += v; return s / l.Count; }
        static float Pct(List<float> l, float q) { if (l.Count == 0) return 0f; var c = new List<float>(l); c.Sort(); return c[Mathf.Clamp(Mathf.RoundToInt(q * (c.Count - 1)), 0, c.Count - 1)]; }

        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }

        void OnLog(string msg, string stack, LogType type)
        {
            if (msg.Contains("NavMesh") && (type == LogType.Error || type == LogType.Warning || msg.Contains("Failed to create agent"))) navErrors++;
            if (type == LogType.Error || type == LogType.Assert) errors++;
            if (type == LogType.Exception) exceptions++;
        }

        IEnumerator Start()
        {
            // 창이 포커스를 잃어도 멈추지 않게(플레이어 설정 runInBackground=false라 자동 검증이 배경에서 멈췄다)
            Application.runInBackground = true;
            var v = ArgValue("-autotest-seconds");
            if (v != null && float.TryParse(v, out float f) && f > 1f) seconds = f;
            Debug.Log($"[AutoTest] 시작: {seconds:0}초 동안 경비 이동 거리 측정");
            // 시험은 무조건 1배속(2026-12-12 사용자 지시). 배속을 바꾸는 시험 옵션은 두지 않는다
            Time.timeScale = 1f;
            yield return null;
            yield return null;
            var gm = GameManager.Instance;
            if (gm != null && gm.Flow != GameManager.FlowState.Playing) gm.StartMission();
            // 사람 플레이 대역(2026-12-11): 측정 대신 실제 카메라·입력으로 한 바퀴 돈다
            if (HasArg("-autotest-skills") && gm != null && gm.player != null)
            {
                yield return PlayTour.Skills(gm.player, ArgValue("-autotest-shots"));
                yield return new WaitForSeconds(1f);
                Application.Quit();
                yield break;
            }
            if (HasArg("-autotest-combat") && gm != null && gm.player != null)
            {
                yield return PlayTour.Combat(gm.player, ArgValue("-autotest-shots"));
                yield return new WaitForSeconds(1f);
                Application.Quit();
                yield break;
            }
            if (HasArg("-autotest-stealth") && gm != null && gm.player != null)
            {
                // -autotest-human <seed>: 사람 대역(반응 지연 · 실수 · 실패 뒤 다시 하기). 없으면 정답 봇
                var hs = ArgValue("-autotest-human");
                ShadowProtocol.EditorTools.ShadowProtocolBot.SetHuman(hs != null && int.TryParse(hs, out int seed), hs != null && int.TryParse(hs, out int seed2) ? seed2 : 0);
                yield return PlayTour.Stealth(gm.player, ArgValue("-autotest-shots"), ArgValue("-autotest-stealth") ?? "hall");
                yield return new WaitForSeconds(1f);
                Application.Quit();
                yield break;
            }
            // 2026-12-12 화면 겹침 · 그래픽 설정 확인
            if (HasArg("-autotest-ui") && gm != null && gm.player != null)
            {
                yield return UiShots(gm, ArgValue("-autotest-shots"), ArgValue("-autotest-ui") ?? "fail");
                yield return new WaitForSeconds(1f);
                Application.Quit();
                yield break;
            }
            if (HasArg("-autotest-gfx") && gm != null && gm.player != null)
            {
                yield return GfxTiers(gm.player);
                yield return new WaitForSeconds(1f);
                Application.Quit();
                yield break;
            }
            if (HasArg("-autotest-play") && gm != null && gm.player != null)
            {
                yield return PlayTour.Run(gm.player, ArgValue("-autotest-shots"));
                yield return new WaitForSeconds(1f);
                Application.Quit();
                yield break;
            }
            // 측정 중 플레이어가 붙잡혀 경비가 멈추지 않도록 플레이어를 경비 시야 밖(시작 지점 아래)으로 숨긴다
            var player = gm != null ? gm.player : null;
            var shownRenderers = new List<Renderer>();
            // 카메라는 제자리에 둔다(2026-12-12). 주인공을 따라 바닥 아래 50m로 내려가면 부두에서는 바다 밑에서 위를 보는 화면이 되고,
            // 그 상태로 30초를 돌리던 고정 시점 시험만 그래픽 장치 멈춤(887a0006)으로 세 번 죽었다(빌드 34 · 35 · 37, 다른 시험 방식은 0번).
            var hideCam = FindAnyObjectByType<ThirdPersonCamera>();
            if (hideCam != null) hideCam.enabled = false;
            if (player != null)
            {
                player.InputEnabled = false;
                player.enabled = false;
                var cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.transform.position += Vector3.down * 50f;
                foreach (var r in player.GetComponentsInChildren<Renderer>()) { if (r.enabled) shownRenderers.Add(r); r.enabled = false; }
            }

            var guards = new List<GuardAI>(GuardAI.All);
            var dist = new float[guards.Count];
            var last = new Vector3[guards.Count];
            for (int i = 0; i < guards.Count; i++) last[i] = guards[i].transform.position;
            int onNav = 0;
            foreach (var g in guards) { var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) onNav++; }

            // 프레임 시간(GPU·CPU, ms): 처음 3초(셰이더 준비·노출 적응)는 빼고 모은다. vSync는 측정 동안 끈다.
            int oldVSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            var gpuMs = new List<float>(); var cpuMs = new List<float>(); var frameMs = new List<float>();
            var timings = new FrameTiming[1];
            float t = 0f;
            while (t < seconds)
            {
                yield return null;
                t += Time.deltaTime;
                FrameTimingManager.CaptureFrameTimings();
                if (t > 3f)
                {
                    frameMs.Add(Time.unscaledDeltaTime * 1000f);
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                    {
                        if (timings[0].gpuFrameTime > 0) gpuMs.Add((float)timings[0].gpuFrameTime);
                        if (timings[0].cpuMainThreadFrameTime > 0) cpuMs.Add((float)timings[0].cpuMainThreadFrameTime);
                    }
                }
                for (int i = 0; i < guards.Count; i++)
                {
                    if (guards[i] == null) continue;
                    var p = guards[i].transform.position;
                    dist[i] += Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(last[i].x, 0f, last[i].z));
                    last[i] = p;
                }
            }

            var sb = new StringBuilder();
            float total = 0f; int moved = 0, patrollers = 0;
            foreach (var g in guards) if (g != null && !g.stationary) patrollers++;
            for (int i = 0; i < guards.Count; i++)
            {
                total += dist[i];
                bool post = guards[i] != null && guards[i].stationary;
                if (dist[i] > 1f && !post) moved++;
                sb.Append($" {(guards[i] != null ? guards[i].name : "?")}={dist[i]:0.0}m{(post ? "(고정 초소)" : "")}");
            }
            QualitySettings.vSyncCount = oldVSync;
            if (hideCam != null) hideCam.enabled = true;
            Debug.Log($"[AutoTest] 프레임 시간(주인공을 숨기고 카메라는 시작 자리에 둔 화면 — 실제 게임 화면은 아래 시점별 값, {Screen.width}×{Screen.height}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}): " +
                      $"GPU 평균 {Avg(gpuMs):0.00}ms 95% {Pct(gpuMs, 0.95f):0.00}ms (표본 {gpuMs.Count}) / CPU 주 스레드 평균 {Avg(cpuMs):0.00}ms 95% {Pct(cpuMs, 0.95f):0.00}ms / " +
                      $"프레임 평균 {Avg(frameMs):0.00}ms = {1000f / Mathf.Max(0.01f, Avg(frameMs)):0} fps, 95% {Pct(frameMs, 0.95f):0.00}ms");
            int tris = NavMesh.CalculateTriangulation().indices.Length / 3;
            Debug.Log($"[AutoTest] {seconds:0}초 경비 이동 거리:{sb}");
            Debug.Log($"[AutoTest] 결과: 경비 {guards.Count}명 중 NavMesh 위 {onNav}명, 순찰 경비 {patrollers}명 중 1m 이상 이동 {moved}명, 합계 {total:0.0}m, NavMesh 삼각형 {tris}, NavMesh 오류 {navErrors}, 오류 {errors}, 예외 {exceptions} → {(moved == patrollers && onNav == guards.Count && guards.Count > 0 && navErrors == 0 && exceptions == 0 ? "PASS" : "FAIL")}");
            string shotDir = ArgValue("-autotest-shots");
            if (!string.IsNullOrEmpty(shotDir) && player != null) yield return Shots(player, shownRenderers, shotDir);
            if (HasArg("-autotest-perf") && player != null) yield return Perf(player, shownRenderers);
            if (HasArg("-autotest-passes") && player != null) yield return Passes(player, shownRenderers);
            if (HasArg("-autotest-play") && player != null) yield return PlayLike(player, shownRenderers, oldVSync);
            yield return null;
            Application.Quit();
        }

        // 화면 비교용 고정 시점 6곳(p7 캡처와 같은 플레이어 위치·카메라 각도): x, y, z, 몸 방향, 카메라 yaw, pitch
        static readonly float[][] Views =
        {
            new[] { -35.5f, 0.05f, -15f, 25f, 25f, 12f },   // 01 하역장 야드
            new[] { -10.5f, 0.05f, 0.2f, 95f, 95f, 12f },   // 02 중앙 홀
            new[] { -4f, 3.25f, -9.9f, 60f, 55f, 28f },     // 03 캣워크
            new[] { -10.5f, 0.05f, 13.2f, 90f, 88f, 14f },  // 04 사무 복도
            new[] { 9.4f, 0.05f, 13.6f, 45f, 45f, 18f },    // 05 서버실 레이저
            new[] { 11.5f, 0.05f, 10.1f, 0f, -20f, 12f },   // 06 키패드 퍼즐
            new[] { -35.5f, 0.05f, -15f, 25f, 30f, -22f },  // 07 하늘(달·별 확인용, 올려다봄)
            new[] { -10.5f, 0.05f, 13.2f, 90f, 0f, 0f },    // 08 주인공 정면 근접(사무 복도 조명 아래)
            new[] { -10.5f, 0.05f, 0.2f, 95f, 0f, 0f },     // 09 주인공 뒤 3/4 근접(중앙 홀)
            new[] { 11.7f, 0.05f, 15.2f, 34f, 34f, 16f },   // 12 서버실 기록 진열장(2026-12-11, 6판 이름으로 2026-12-15)
            new[] { -27f, 0.05f, -10f, 85f, 80f, 6f },      // 13 야드에서 본 홀 외벽(창고 번호·간판)
            new[] { -3.3f, 0.05f, 14.9f, 10f, 10f, 14f },   // 14 사무실 안(문에서 북쪽)
            new[] { -11.3f, 0.05f, 14.9f, -15f, -15f, 14f },// 15 경비실 안
            new[] { 13.8f, 0.05f, 13.0f, -50f, -50f, 12f }, // 16 서버실 랙 쪽
            new[] { 3.5f, 0.05f, 13.1f, -90f, -90f, 10f },  // 17 사무 복도 서쪽을 봄
            new[] { -1.6f, 0.05f, 16.4f, -100f, -100f, 8f },// 18 사무실 서쪽 벽(화이트보드·서류함)
            new[] { -12.4f, 0.05f, 16.6f, 95f, 95f, 8f },   // 19 경비실 동쪽 벽(게시판)
            new[] { 8.4f, 0.05f, 13.9f, -75f, -80f, 6f },   // 20 서버실 서쪽 벽 아르고스 화면(2026-12-11 2판)
            new[] { -6.5f, 0.05f, -4.5f, 0f, 0f, 4f },      // 21 홀 A 구역 통로(매다는 표지)
            new[] { -56.5f, 0.05f, -13f, 0f, 0f, 6f },      // 22 부두 시작 지점(북쪽: 화물선·크레인)
            new[] { -50f, 0.05f, -1.5f, -75f, -72f, 2f },   // 23 부두에서 본 화물선 옆면
            new[] { -57.5f, 0.05f, -9f, 215f, 212f, 8f },   // 24 부두 남서쪽 바다·건너편 불빛
            new[] { -47.5f, 0.05f, -4.4f, 90f, 90f, 6f },   // 25 서쪽 출입문 너머 야드
            new[] { -54f, 0.05f, -15f, -120f, -130f, 10f }, // 26 마더의 오토바이
        };
        static readonly string[] ViewNames = { "01_loading_yard", "02_main_hall", "03_catwalk", "04_office_corridor", "05_server_room_laser", "06_puzzle_keypad", "07_sky_moon", "08_player_front", "09_player_back34", "12_vault_record", "13_yard_wall", "14_office_room", "15_guard_room", "16_server_racks", "17_corridor_west", "18_office_west", "19_guard_east", "20_argos_screen", "21_hall_zone_a", "22_pier_start", "23_pier_ship", "24_pier_water", "25_pier_gate", "26_pier_bike" };

        // 2026-12-09 성능 분해: 1080p 게임 시점 GPU 32~53ms(초당 19~31프레임). 어떤 효과가 비싼지 카메라 프레임 설정으로 하나씩 끄고 잰다.
        static readonly (string name, UnityEngine.Rendering.HighDefinition.FrameSettingsField[] off)[] PerfConfigs =
        {
            ("기본", new UnityEngine.Rendering.HighDefinition.FrameSettingsField[0]),
            ("SSGI끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSGI }),
            ("SSR끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSR, UnityEngine.Rendering.HighDefinition.FrameSettingsField.TransparentSSR }),
            ("볼륨안개끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics }),
            ("SSAO끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSAO }),
            ("접촉그림자끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.ContactShadows }),
            ("그림자맵끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.ShadowMaps }),
            ("반사프로브끔", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.ReflectionProbe }),
        };

        static void SetFrameOff(Camera cam, UnityEngine.Rendering.HighDefinition.FrameSettingsField[] off)
        {
            var hd = cam != null ? cam.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>() : null;
            if (hd == null) return;
            hd.customRenderingSettings = true;
            var all = new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSGI, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSR, UnityEngine.Rendering.HighDefinition.FrameSettingsField.TransparentSSR,
                UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSAO, UnityEngine.Rendering.HighDefinition.FrameSettingsField.ContactShadows,
                UnityEngine.Rendering.HighDefinition.FrameSettingsField.ShadowMaps, UnityEngine.Rendering.HighDefinition.FrameSettingsField.ReflectionProbe };
            foreach (var f in all)
            {
                bool isOff = System.Array.IndexOf(off, f) >= 0;
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = isOff;
                hd.renderingPathCustomFrameSettings.SetEnabled(f, !isOff);
            }
        }

        static IEnumerator WaitReal(float sec) { for (float t = 0f; t < sec; t += Time.unscaledDeltaTime) yield return null; }

        static IEnumerator Snap(string dir, string name)
        {
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, name + ".png"), 1);
            yield return null; yield return null;
            yield return new WaitForEndOfFrame();
        }

        void PlaceAt(PlayerController player, int view)
        {
            var v = Views[view];
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(0f, v[3], 0f));
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            if (tpc != null) { tpc.SetAngles(v[4], v[5]); tpc.SnapBehindPlayer(); }
        }

        /// <summary>
        /// -autotest-ui fail|win (2026-12-12): HUD를 가득 채운 화면(목표 + 코드 조각 줄 · 무전 · 도움말 · 체력 칸 · 화면 밖 경비 표시)과
        /// 설정 창 · 실패 결과(fail) 또는 결말 선택 · 성공 결과(win)를 찍고, HUD 칸끼리 겹침 · 경비 표시 72방향 겹침을 숫자로 남긴다.
        /// 해상도는 실행 옵션(-screen-width/-screen-height)으로 바꿔 돌린다.
        /// </summary>
        IEnumerator UiShots(GameManager gm, string dir, string mode)
        {
            if (string.IsNullOrEmpty(dir)) yield break;
            System.IO.Directory.CreateDirectory(dir);
            var player = gm.player;
            var ui = GameUI.Instance;
            string res = $"{Screen.width}x{Screen.height}";
            yield return WaitReal(2f);
            PlaceAt(player, 1);
            // 경비는 제자리에서 의심만(다가와 붙잡지 않게)
            var guards = new List<GuardAI>(GuardAI.All);
            foreach (var g in guards) if (g != null) { var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) a.isStopped = true; }
            for (int i = 0; i < guards.Count && i < 4; i++) if (guards[i] != null) guards[i].Investigate(guards[i].transform.position);
            PuzzleState.NotesRead.Add(0); PuzzleState.NotesRead.Add(1); PuzzleState.NotesRead.Add(2);
            GameUI.TestShowHealth = true;
            if (ui != null) ui.ShowStoryCard("", "", 0f); // 시작 이야기 카드가 떠 있으면 도움말이 미뤄진다
            if (ui != null) ui.ShowTutorial("<b>고스트 비전</b> — Q를 누르고 있으면 벽 너머 경비 · 목표 · 쪽지가 보인다.\n경비가 9m 안에 오면 저절로 몸을 낮춘다.", 30f);
            GuardDirector.Say("<color=#FFD24D>사무동 감독관</color>  부두 앞 분식집, 새벽에도 불 켜져 있더라. 형 자리 아직 비워 둔대.", 30f);
            yield return WaitReal(1.6f);
            string rep = ui != null ? ui.HudOverlapReport() : "UI 없음";
            int sweepBad = -1;
            if (ui != null) sweepBad = ui.IndicatorOverlapSweep(out _);
            int shown = 0;
            foreach (var t in FindObjectsByType<RectTransform>(FindObjectsSortMode.None)) if (t.name == "Indicator" && t.gameObject.activeInHierarchy) shown++;
            Debug.Log($"[AutoTest] UI {res} HUD: {rep} / 경비 표시 72방향 중 HUD와 겹침 {sweepBad} / 지금 뜬 경비 표시 {shown}개");
            yield return Snap(dir, $"ui_{res}_01_hud");

            gm.BriefingForCapture(true); // 2026-12-13: 줄인 작전 브리핑 확인
            yield return WaitReal(0.6f);
            yield return Snap(dir, $"ui_{res}_00_briefing");
            gm.BriefingForCapture(false);
            yield return WaitReal(0.3f);

            gm.Pause();
            if (ui != null) ui.OpenSettings();
            yield return WaitReal(0.6f);
            yield return Snap(dir, $"ui_{res}_02_settings");
            GraphicsOptions.SetTier(0, false);
            if (ui != null) ui.OpenSettings();
            yield return WaitReal(0.4f);
            yield return Snap(dir, $"ui_{res}_03_settings_low");
            GraphicsOptions.SetTier(GraphicsOptions.High, false);
            if (ui != null) ui.CloseSettings();
            gm.Resume();
            GameUI.TestShowHealth = false;
            yield return WaitReal(0.5f);

            if (mode == "win")
            {
                gm.PlayerReachedGoal();
                PlaceAt(player, System.Array.IndexOf(ViewNames, "22_pier_start"));
                yield return WaitReal(2.5f);
                gm.OpenChoiceForCapture();
                GuardDirector.Say(StoryDirector.Mother + "기록은 무사하지? 이제 이걸 어디로 보낼래?", 10f);
                yield return WaitReal(1.5f);
                yield return Snap(dir, $"ui_{res}_05_choice");
                gm.ChooseEnding(2);
                yield return WaitReal(gm.resultDelay + 1.5f);
                yield return Snap(dir, $"ui_{res}_06_win");
                Debug.Log($"[AutoTest] UI {res} 성공 화면: 결과 {gm.CurrentResult}, 등급 {gm.Grade}");
            }
            else
            {
                GuardAI by = null;
                foreach (var g in GuardAI.All) if (g != null) { by = g; break; }
                gm.PlayerCaught(by);
                yield return WaitReal(gm.resultDelay + 1.5f);
                yield return Snap(dir, $"ui_{res}_04_fail");
                Debug.Log($"[AutoTest] UI {res} 실패 화면: 결과 {gm.CurrentResult}, 등급 문자 \"{gm.Grade}\"(실패면 등급 칸 숨김)");
            }
        }

        /// <summary>
        /// -autotest-gfx (2026-12-12): 그래픽 품질 4단계(높음 → 최저)마다 시점 7곳(홀 · 사무동 · 서버실 · 부두 바다 포함)의
        /// GPU · 프레임 시간을 잰다(수직 동기화 끔, 1.6초 기다린 뒤 1.2초 평균). 무거운 효과가 실제로 꺼졌는지도 카메라 설정 · 물 상태로 남긴다.
        /// </summary>
        IEnumerator GfxTiers(PlayerController player)
        {
            foreach (var g in new List<GuardAI>(GuardAI.All)) if (g != null) { g.enabled = false; var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) a.isStopped = true; }
            var canvases = new List<Canvas>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) if (c.enabled && c.isRootCanvas) canvases.Add(c);
            foreach (var c in canvases) c.enabled = false;
            string[] views = { "01_loading_yard", "02_main_hall", "04_office_corridor", "05_server_room_laser", "16_server_racks", "22_pier_start", "24_pier_water" };
            var timings = new FrameTiming[1];
            var sb = new StringBuilder();
            var sumGpu = new float[GraphicsOptions.High + 1]; var sumFr = new float[GraphicsOptions.High + 1];
            for (int tier = GraphicsOptions.High; tier >= 0; tier--)
            {
                GraphicsOptions.SetTier(tier, false);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                var hd = Camera.main != null ? Camera.main.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>() : null;
                string fs = "";
                if (hd != null)
                {
                    var probe = new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSR, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSAO, UnityEngine.Rendering.HighDefinition.FrameSettingsField.Water };
                    foreach (var f in probe)
                    {
                        bool on = !hd.customRenderingSettings || !hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] || hd.renderingPathCustomFrameSettings.IsEnabled(f);
                        fs += $" {f}={(on ? "켬" : "끔")}";
                    }
                }
                int waterOn = 0, waterAll = 0;
                foreach (var w in FindObjectsByType<UnityEngine.Rendering.HighDefinition.WaterSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { waterAll++; if (w.enabled) waterOn++; }
                var fb = GameObject.Find("WaterFallback(저사양)");
                sb.Append(System.Environment.NewLine + $"[AutoTest] 품질 {GraphicsOptions.TierNames[tier]}: QualitySettings {QualitySettings.names[QualitySettings.GetQualityLevel()]}, 텍스처 제한 {QualitySettings.globalTextureMipmapLimit}, 카메라{fs}, HDRP 물 {waterOn}/{waterAll}, 대체 평면 {(fb != null && fb.activeInHierarchy ? "있음" : "없음")} →");
                foreach (var vn in views)
                {
                    int vi = System.Array.IndexOf(ViewNames, vn);
                    if (vi < 0) continue;
                    PlaceAt(player, vi);
                    var gpu = new List<float>(); var fr = new List<float>();
                    float t = 0f;
                    while (t < 2.8f)
                    {
                        yield return null;
                        t += Time.unscaledDeltaTime;
                        FrameTimingManager.CaptureFrameTimings();
                        if (t > 1.6f) { fr.Add(Time.unscaledDeltaTime * 1000f); if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) gpu.Add((float)timings[0].gpuFrameTime); }
                    }
                    sb.Append($" {vn}={Avg(gpu):0.0}/{Avg(fr):0.0}");
                    sumGpu[tier] += Avg(gpu); sumFr[tier] += Avg(fr);
                }
                sb.Append($"  평균 GPU {sumGpu[tier] / views.Length:0.0}ms, 프레임 {sumFr[tier] / views.Length:0.0}ms = {1000f * views.Length / Mathf.Max(0.01f, sumFr[tier]):0} fps");
            }
            GraphicsOptions.SetTier(GraphicsOptions.High, false);
            foreach (var c in canvases) if (c != null) c.enabled = true;
            Debug.Log($"[AutoTest] 그래픽 품질별 시간({Screen.width}×{Screen.height}, {SystemInfo.graphicsDeviceName}, 시점별 GPU ms/프레임 ms){sb}");
        }

        /// <summary>-autotest-perf: 6시점 × 효과 끄기 조합마다 GPU 시간(1.4초 기다린 뒤 0.8초 평균)</summary>
        IEnumerator Perf(PlayerController player, List<Renderer> shown, int unused = 0)
        {
            foreach (var g in new List<GuardAI>(GuardAI.All)) if (g != null) { g.enabled = false; var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) a.isStopped = true; }
            foreach (var r in shown) if (r != null) r.enabled = true;
            var cc = player.GetComponent<CharacterController>();
            player.enabled = true;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            var cam = Camera.main;
            var canvases = new List<Canvas>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) if (c.enabled && c.isRootCanvas) canvases.Add(c);
            foreach (var c in canvases) c.enabled = false;
            QualitySettings.vSyncCount = 0;
            var timings = new FrameTiming[1];
            var sb = new StringBuilder();
            for (int i = 0; i < 5; i++)
            {
                var v = Views[i];
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(0f, v[3], 0f));
                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;
                if (tpc != null) { tpc.SetAngles(v[4], v[5]); tpc.SnapBehindPlayer(); }
                sb.Append(System.Environment.NewLine + $"[AutoTest] 성능 {ViewNames[i]}:");
                foreach (var cfg in PerfConfigs)
                {
                    SetFrameOff(cam, cfg.off);
                    var gpu = new List<float>(); var fr = new List<float>(); var rt = new List<float>();
                    float t = 0f;
                    while (t < 2.2f)
                    {
                        yield return null;
                        t += Time.unscaledDeltaTime;
                        FrameTimingManager.CaptureFrameTimings();
                        if (t > 1.4f && FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) { gpu.Add((float)timings[0].gpuFrameTime); fr.Add(Time.unscaledDeltaTime * 1000f); rt.Add((float)timings[0].cpuRenderThreadFrameTime); }
                    }
                    sb.Append($" {cfg.name}={Avg(gpu):0.0}/{Avg(fr):0.0}/{Avg(rt):0.0}");
                }
                SetFrameOff(cam, PerfConfigs[0].off);
                // 그림자를 종류별로: 달빛(방향광)만 끔 / 스포트만 끔 / 인물(스킨 메시)만 끔.
                // 2026-12-09 원인 찾기 기록: 인물 그림자만 꺼도 약 20ms가 줄어 CPU 스키닝이 원인으로 드러났다(GPU 스키닝으로 48 → 19ms).
                string[] modeNames = { "달빛그림자끔", "스포트그림자끔", "인물그림자끔" };
                for (int mode = 0; mode < modeNames.Length; mode++)
                {
                    var changed = new List<Light>();
                    var rOff = new List<Renderer>();
                    if (mode == 2)
                        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                            if (r is SkinnedMeshRenderer && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rOff.Add(r); }
                    if (mode < 2)
                        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                            if (l.shadows != LightShadows.None && (l.type == LightType.Directional) == (mode == 0)) { changed.Add(l); l.shadows = LightShadows.None; }
                    var gpu = new List<float>(); var fr = new List<float>(); var rt = new List<float>();
                    float t = 0f;
                    while (t < 2.2f)
                    {
                        yield return null;
                        t += Time.unscaledDeltaTime;
                        FrameTimingManager.CaptureFrameTimings();
                        if (t > 1.4f && FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) { gpu.Add((float)timings[0].gpuFrameTime); fr.Add(Time.unscaledDeltaTime * 1000f); rt.Add((float)timings[0].cpuRenderThreadFrameTime); }
                    }
                    foreach (var l in changed) l.shadows = LightShadows.Soft;
                    foreach (var r in rOff) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    sb.Append($" {modeNames[mode]}={Avg(gpu):0.0}/{Avg(fr):0.0}/{Avg(rt):0.0}");
                }
            }
            foreach (var c in canvases) if (c != null) c.enabled = true;
            Debug.Log($"[AutoTest] 효과별 시간(ms, GPU/프레임/렌더 스레드, {Screen.width}×{Screen.height}){sb}");
        }

        /// <summary>-autotest-play: 실제 플레이와 같은 조건(HUD 켜짐, 경비 순찰, 품질 단계의 vSync)으로 8초씩 프레임 시간을 잰다.
        /// vSync 켬/끔 두 번. 앞 측정들은 HUD를 끄고 vSync를 끈 GPU 순수 비용이다.</summary>
        IEnumerator PlayLike(PlayerController player, List<Renderer> shown, int qualityVSync)
        {
            foreach (var g in new List<GuardAI>(GuardAI.All)) if (g != null) { g.enabled = true; var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) a.isStopped = false; }
            foreach (var r in shown) if (r != null) r.enabled = true;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) if (c.isRootCanvas) c.enabled = true;
            var cc = player.GetComponent<CharacterController>();
            player.enabled = true;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            var v = Views[1];
            if (cc != null) cc.enabled = false;
            player.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(0f, v[3], 0f));
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
            if (tpc != null) { tpc.SetAngles(v[4], v[5]); tpc.SnapBehindPlayer(); }
            var timings = new FrameTiming[1];
            var sb = new StringBuilder();
            foreach (int vs in new[] { qualityVSync, 0 })
            {
                QualitySettings.vSyncCount = vs;
                var fr = new List<float>(); var gpu = new List<float>(); var cpu = new List<float>();
                float t = 0f;
                while (t < 8f)
                {
                    yield return null;
                    t += Time.unscaledDeltaTime;
                    FrameTimingManager.CaptureFrameTimings();
                    if (t < 2f) continue;
                    fr.Add(Time.unscaledDeltaTime * 1000f);
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0) { if (timings[0].gpuFrameTime > 0) gpu.Add((float)timings[0].gpuFrameTime); cpu.Add((float)timings[0].cpuMainThreadFrameTime); }
                }
                sb.Append($" [vSync {vs}] 프레임 {Avg(fr):0.0}ms = {1000f / Mathf.Max(0.01f, Avg(fr)):0}fps (느린 5% {Pct(fr, 0.95f):0.0}ms) GPU {Avg(gpu):0.0}ms CPU 주 스레드 {Avg(cpu):0.0}ms;");
            }
            QualitySettings.vSyncCount = qualityVSync;
            Debug.Log($"[AutoTest] 실제 플레이 조건(02_main_hall, HUD·경비 켬, 화면 {Screen.currentResolution.refreshRateRatio.value:0}Hz, 품질 {QualitySettings.names[QualitySettings.GetQualityLevel()]}, 전체화면 {Screen.fullScreenMode}):{sb}");
        }

        /// <summary>-autotest-passes(개발 빌드 전용): HDRP 내부 측정기(HDProfileId 전체)를 켜고 5시점마다 렌더 단계별 GPU 시간(1초 평균) 상위 30개를 남긴다.
        /// 단계가 겹쳐(바깥 단계가 안쪽을 포함) 합계는 프레임 시간보다 크다.</summary>
        IEnumerator Passes(PlayerController player, List<Renderer> shown)
        {
            var idType = System.Type.GetType("UnityEngine.Rendering.HighDefinition.HDProfileId, Unity.RenderPipelines.HighDefinition.Runtime");
            if (idType == null) { Debug.LogWarning("[AutoTest] HDProfileId 형식을 찾지 못함"); yield break; }
            System.Reflection.MethodInfo getM = null;
            foreach (var m in typeof(UnityEngine.Rendering.ProfilingSampler).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                if (m.Name == "Get" && m.IsGenericMethodDefinition) { getM = m.MakeGenericMethod(idType); break; }
            var samplers = new List<(string name, UnityEngine.Rendering.ProfilingSampler s)>();
            foreach (var v in System.Enum.GetValues(idType))
            {
                var smp = getM.Invoke(null, new[] { v }) as UnityEngine.Rendering.ProfilingSampler;
                if (smp == null) continue;
                smp.enableRecording = true;
                samplers.Add((v.ToString(), smp));
            }
            foreach (var g in new List<GuardAI>(GuardAI.All)) if (g != null) { g.enabled = false; var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) a.isStopped = true; }
            foreach (var r in shown) if (r != null) r.enabled = true;
            var cc = player.GetComponent<CharacterController>();
            player.enabled = true;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            var canvases = new List<Canvas>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) if (c.enabled && c.isRootCanvas) canvases.Add(c);
            foreach (var c in canvases) c.enabled = false;
            QualitySettings.vSyncCount = 0;
            var timings = new FrameTiming[1];
            var sb = new StringBuilder();
            for (int i = 0; i < 5; i++)
            {
                var v = Views[i];
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(0f, v[3], 0f));
                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;
                if (tpc != null) { tpc.SetAngles(v[4], v[5]); tpc.SnapBehindPlayer(); }
                var sum = new float[samplers.Count];
                var cpu = new float[samplers.Count];
                var gpuF = new List<float>();
                int frames = 0;
                float t = 0f;
                while (t < 2.5f)
                {
                    yield return null;
                    t += Time.unscaledDeltaTime;
                    FrameTimingManager.CaptureFrameTimings();
                    if (t < 1.5f) continue;
                    frames++;
                    for (int k = 0; k < samplers.Count; k++) { sum[k] += samplers[k].s.gpuElapsedTime; cpu[k] += samplers[k].s.cpuElapsedTime; }
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) gpuF.Add((float)timings[0].gpuFrameTime);
                }
                var idx = new List<int>();
                for (int k = 0; k < samplers.Count; k++) if (sum[k] > 0f) idx.Add(k);
                idx.Sort((x, y) => sum[y].CompareTo(sum[x]));
                sb.Append(System.Environment.NewLine + $"[AutoTest] 단계별 {ViewNames[i]} (프레임 GPU {Avg(gpuF):0.00}ms, {frames}프레임 평균, GPU ms / CPU ms):");
                for (int n = 0; n < Mathf.Min(30, idx.Count); n++)
                    sb.Append(System.Environment.NewLine + $"    {sum[idx[n]] / Mathf.Max(1, frames),6:0.00}  {cpu[idx[n]] / Mathf.Max(1, frames),6:0.00}  {samplers[idx[n]].name}");
            }
            foreach (var c in canvases) if (c != null) c.enabled = true;
            Debug.Log($"[AutoTest] 렌더 단계별 GPU 시간({Screen.width}×{Screen.height}, 측정기 {samplers.Count}개){sb}");
        }

        /// <summary>-autotest-shots &lt;폴더&gt;: 실제 실행 화면(실시간, HUD 숨김 — 키패드만 UI 포함)을 시점마다 3.5초 뒤 찍고 그 시점 GPU 시간을 잰다.
        /// 경비는 멈춰 둔다(촬영 중 발각 연출 방지).</summary>
        /// <summary>이야기 연출 촬영(2026-12-11): 10 금고 반전 카드 + 무전, 11 결말 선택 창</summary>
        IEnumerator StoryShots(PlayerController player, string dir)
        {
            var v = Views[1];
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(0f, v[3], 0f));
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            if (tpc != null) { tpc.SetAngles(v[4], v[5]); tpc.SnapBehindPlayer(); }
            StoryDirector.ShowRevealCard(30f);
            GuardDirector.Say(StoryDirector.Mother + "그 한 줄이 40년이야. 구기지 말고 들고 와.", 30f);
            for (float t = 0f; t < 2f; t += Time.unscaledDeltaTime) yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "hdrp_10_story.png"), 1);
            yield return null; yield return null; yield return new WaitForEndOfFrame();
            if (GameUI.Instance != null) GameUI.Instance.ShowStoryCard("", "", 0f);
            var gm = GameManager.Instance;
            if (gm != null) gm.OpenChoiceForCapture();
            for (float t = 0f; t < 1.5f; t += Time.unscaledDeltaTime) yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "hdrp_11_choice.png"), 1);
            yield return null; yield return null; yield return new WaitForEndOfFrame();
        }

        /// <summary>
        /// 주인공 시선 확인(2026-12-12): 홀에 세우고 정면 가까이에서 두 장 — 볼 대상 없음 / 앞쪽 왼편 4.5m에 경비.
        /// 정면 사진(08)은 경비 AI를 꺼 두어 고개를 돌릴 대상이 없어 시선이 한 번도 찍히지 않았다.
        /// </summary>
        /// <summary>2026-12-12 레벨 손질 확인: 홀 서쪽 상자의 노랑 쪽지 · 사무동 문 앞 새 상자(Crate_W4). 주인공을 쪽지 앞에 세우고 3인칭 눈높이 뒤에서 찍는다</summary>
        IEnumerator LevelShots(PlayerController player, ThirdPersonCamera tpc, string dir, StringBuilder line)
        {
            var cc = player.GetComponent<CharacterController>();
            var shots = new[]
            {
                (name: "29_yellow_note", stand: new Vector3(-11.5f, 0.05f, 6.5f), yaw: 0f, cam: new Vector3(-10.6f, 1.75f, 4.4f), look: new Vector3(-11.5f, 1.0f, 7.8f)),
                (name: "30_crate_w4", stand: new Vector3(-8.4f, 0.05f, 8.9f), yaw: 90f, cam: new Vector3(-6.0f, 1.8f, 5.2f), look: new Vector3(-7.8f, 0.7f, 8.0f)),
                // 2026-12-12 사무실 문 안 숨을 자리: 31 = 감독관 순찰점 눈높이(주인공이 안 보여야 함), 32 = 복도에서 주인공 눈높이로 본 가림막
                (name: "31_office_hide_from_supervisor", stand: new Vector3(-5.85f, 0.05f, 14.92f), yaw: 90f, cam: new Vector3(-1.0f, 1.6f, 13.1f), look: new Vector3(-5.4f, 0.9f, 15.2f)),
                (name: "32_office_cover_eye", stand: new Vector3(-5.85f, 0.05f, 14.92f), yaw: 90f, cam: new Vector3(-3.4f, 1.55f, 13.2f), look: new Vector3(-5.5f, 0.7f, 15.4f)),
            };
            if (tpc != null) tpc.enabled = false;
            foreach (var s in shots)
            {
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(s.stand, Quaternion.Euler(0f, s.yaw, 0f));
                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;
                float t = 0f;
                while (t < 1.5f)
                {
                    if (Camera.main != null) Camera.main.transform.SetPositionAndRotation(s.cam, Quaternion.LookRotation(s.look - s.cam));
                    yield return null;
                    t += Time.unscaledDeltaTime;
                }
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "hdrp_" + s.name + ".png"), 1);
                yield return null; yield return null;
                yield return new WaitForEndOfFrame();
                line.Append($" {s.name}");
            }
            if (tpc != null) tpc.enabled = true;
        }

        IEnumerator LookShots(PlayerController player, ThirdPersonCamera tpc, string dir, StringBuilder line)
        {
            var pose = player.GetComponentInChildren<CharacterProceduralPose>();
            GuardAI guard = null;
            foreach (var g in FindObjectsByType<GuardAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (g != null && !g.IsKnockedOut) { guard = g; break; }
            var cc = player.GetComponent<CharacterController>();
            // 부두 시작 지점(탁 트인 안벽). 홀 가운데(-10.5, 0.2)는 카메라가 선반 속에 들어갔다(2026-12-12 빌드 40)
            Vector3 c0 = new Vector3(-56.5f, 0.05f, -13f);
            if (cc != null) cc.enabled = false;
            player.transform.SetPositionAndRotation(c0, Quaternion.Euler(0f, 20f, 0f));
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
            if (tpc != null) tpc.enabled = false;
            var pt = player.transform; Vector3 f = pt.forward, r = pt.right;
            Vector3 camPos = c0 + f * 2.3f + Vector3.up * 1.45f + r * 0.25f;
            Vector3 guardPos = c0 + Quaternion.Euler(0f, -45f, 0f) * f * 4.5f;
            if (guard != null)
            {
                var ag = guard.GetComponent<NavMeshAgent>();
                if (NavMesh.SamplePosition(guardPos, out var hit, 2f, NavMesh.AllAreas)) guardPos = hit.position;
                if (ag != null && ag.isOnNavMesh) ag.Warp(guardPos); else guard.transform.position = guardPos;
                guard.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(c0 - guardPos, Vector3.up));
            }
            var target = new GameObject("AutoTest_LookTarget").transform;
            target.position = guardPos;
            for (int k = 0; k < 2; k++)
            {
                CharacterProceduralPose.LookTargetOverride = k == 1 ? target : null;
                // 1장: 경비를 감춰 둔다(대상 없음)
                if (guard != null) guard.gameObject.SetActive(k == 1);
                float t = 0f;
                while (t < 2.5f)
                {
                    if (Camera.main != null) Camera.main.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(c0 + Vector3.up * 1.25f - r * 0.4f - camPos));
                    yield return null;
                    t += Time.unscaledDeltaTime;
                }
                string name = k == 0 ? "27_look_none" : "28_look_guard";
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "hdrp_" + name + ".png"), 1);
                yield return null; yield return null;
                yield return new WaitForEndOfFrame();
                Debug.Log($"[AutoTest] 시선 {name}: 고개 {(pose != null ? pose.LookYaw : float.NaN):0.0}° (목표 {(k == 1 ? "왼쪽 45° 경비" : "없음")}, 경비 {(guard != null ? guard.name : "없음")})");
                line.Append($" {name}");
            }
            CharacterProceduralPose.LookTargetOverride = null;
            if (guard != null) guard.gameObject.SetActive(true);
            Destroy(target.gameObject);
            if (tpc != null) tpc.enabled = true;
        }

        IEnumerator Shots(PlayerController player, List<Renderer> shown, string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            // 끄면 All에서 빠지므로 복사본으로 순회
            foreach (var g in new List<GuardAI>(GuardAI.All)) if (g != null) { g.enabled = false; var a = g.GetComponent<NavMeshAgent>(); if (a != null && a.isOnNavMesh) a.isStopped = true; }
            foreach (var r in shown) if (r != null) r.enabled = true;
            var cc = player.GetComponent<CharacterController>();
            player.enabled = true;
            var tpc = FindAnyObjectByType<ThirdPersonCamera>();
            var canvases = new List<Canvas>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) if (c.enabled && c.isRootCanvas) canvases.Add(c);
            QualitySettings.vSyncCount = 0;
            var timings = new FrameTiming[1];
            var line = new StringBuilder();
            for (int i = 0; i < Views.Length; i++)
            {
                var v = Views[i];
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(0f, v[3], 0f));
                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;
                if (tpc != null) { tpc.SetAngles(v[4], v[5]); tpc.SnapBehindPlayer(); }
                bool keypad = i == 5;
                foreach (var c in canvases) if (c != null) c.enabled = keypad;
                // 07 하늘: 3인칭 카메라는 정렬 때 각도를 되돌리므로 잠시 끄고 직접 올려다본다
                bool skyShot = ViewNames[i].StartsWith("07");
                // 08·09 주인공 근접: 카메라를 몸 기준 자리에 직접 둔다(몸 품질 확인용)
                bool closeShot = ViewNames[i].StartsWith("08") || ViewNames[i].StartsWith("09");
                if (tpc != null) tpc.enabled = !skyShot && !closeShot;
                if (skyShot && Camera.main != null) Camera.main.transform.rotation = Quaternion.Euler(v[5], v[4], 0f);
                if (closeShot && Camera.main != null)
                {
                    var pt = player.transform; Vector3 f = pt.forward, r = pt.right, c0 = pt.position;
                    Vector3 camPos = ViewNames[i].StartsWith("08") ? c0 + f * 2.1f + Vector3.up * 1.3f + r * 0.35f : c0 - f * 1.7f + r * 1.2f + Vector3.up * 1.55f;
                    Camera.main.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(c0 + Vector3.up * 1.0f - camPos));
                }
                var gpu = new List<float>();
                float t = 0f;
                bool opened = false;
                while (t < 3.5f)
                {
                    yield return null;
                    t += Time.unscaledDeltaTime;
                    if (keypad && !opened && t > 0.5f)
                    {
                        opened = true;
                        var go = GameObject.Find("Puzzles/Keypad_Front");
                        var k = go != null ? go.GetComponent<KeypadPanel>() : null;
                        if (k != null && GameUI.Instance != null) { k.Interact(player.GetComponent<PlayerTools>()); GameUI.Instance.KeypadDigit(4); GameUI.Instance.KeypadDigit(7); }
                    }
                    FrameTimingManager.CaptureFrameTimings();
                    if (t > 2f && FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) gpu.Add((float)timings[0].gpuFrameTime);
                }
                string file = System.IO.Path.Combine(dir, "hdrp_" + ViewNames[i] + ".png");
                ScreenCapture.CaptureScreenshot(file, 1);
                yield return null;
                yield return null;
                yield return new WaitForEndOfFrame();
                if (keypad && GameUI.Instance != null) GameUI.Instance.ClosePuzzle();
                if (tpc != null) tpc.enabled = true;
                line.Append($" {ViewNames[i]}={Avg(gpu):0.00}ms");
            }
            foreach (var c in canvases) if (c != null) c.enabled = true;
            if (HasArg("-autotest-story")) yield return StoryShots(player, dir);
            yield return LookShots(player, tpc, dir, line);
            yield return LevelShots(player, tpc, dir, line);
            Debug.Log($"[AutoTest] 시점별 GPU 시간({Screen.width}×{Screen.height}):{line} → 캡처 {dir}");
        }
    }
}

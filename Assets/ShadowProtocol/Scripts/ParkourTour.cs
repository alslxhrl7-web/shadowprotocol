using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 파쿠르 시험(2026-12-28). 실행 옵션으로만 켜진다(일반 플레이 · 제출판에는 아무것도 만들지 않는다):
    ///   GHOST-7.exe -parkour-tour "폴더" [-night 1]   → 높이별 시험 코스(공중 60m 시험장)를 1배속 · 걷기/달리기 가상 입력으로 돌고, 안내가 뜨면 0.25초 뒤 Space(TryAction)
    ///   GHOST-7.exe -parkour-scan "폴더" [-night N]   → 그 밤 맵 전체를 0.5m 격자 · 8방향으로 재서 새로 오를 수 있게 된 곳(경계 근처 · 높이 1.5m 넘는 윗면 · 벽 위)을 적는다
    /// 둘 다 주면 맵 훑기 → 시험 코스 순서. 결과: 폴더/parkour_tour.txt · parkour_scan.txt · parkour_scan.csv · shots/*.png, 진행은 status.txt(시각 포함).
    /// </summary>
    public sealed class ParkourTour : MonoBehaviour
    {
        string dir; bool doTour, doScan; int night = 1;
        HumanPlayCore core;
        int stage;
        readonly StringBuilder log = new StringBuilder();
        PlayerController player; ParkourController pk;
        static readonly Vector3 Origin = new Vector3(0f, 60f, -150f);
        Material mat;
        Camera sideCam; RenderTexture sideRT;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            string tour = null, scan = null; int n = 1;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-parkour-tour" && !args[i + 1].StartsWith("-")) tour = args[i + 1];
                if (args[i] == "-parkour-scan" && !args[i + 1].StartsWith("-")) scan = args[i + 1];
                if (args[i] == "-night") int.TryParse(args[i + 1], out n);
            }
            if (tour == null && scan == null) return;
            var go = new GameObject("ParkourTour");
            DontDestroyOnLoad(go);
            var t = go.AddComponent<ParkourTour>();
            t.dir = Path.GetFullPath(tour ?? scan); t.doTour = tour != null; t.doScan = scan != null; t.night = Mathf.Clamp(n, 1, 3);
            Directory.CreateDirectory(Path.Combine(t.dir, "shots"));
            t.core = new HumanPlayCore(t.dir) { RealTime = () => Time.realtimeSinceStartupAsDouble };
            Application.runInBackground = true;
            t.core.WriteStatus("시작 중");
        }

        void Update()
        {
            if (stage >= 3) return;
            stage = core.SetupStep(stage, night, Path.Combine(dir, "save.json"));
            if (stage == 3) StartCoroutine(Run());
        }

        void Status(string s) { core.WriteStatus(s); L("[상태] " + s); }
        void L(string s)
        {
            string line = $"{DateTime.Now:HH:mm:ss.f} {s}";
            log.AppendLine(line);
            try { File.WriteAllText(Path.Combine(dir, "parkour_tour.txt"), log.ToString(), new UTF8Encoding(false)); } catch { }
        }

        IEnumerator Run()
        {
            player = FindAnyObjectByType<PlayerController>();
            pk = player != null ? player.GetComponent<ParkourController>() : null;
            if (pk == null) { Status("주인공 없음 — 끝"); Application.Quit(); yield break; }
            Time.timeScale = 1f;
            ParkourController.AutoVaultForVirtualInput = true;
            L("밤 " + night + ", 1배속. 동작 시간 표(키 1.75m 기준 계산):\n" + ParkourController.TimingTable());
            // 몸 치수를 재도록 잠깐 서 있는다
            player.VirtualMove = Vector2.zero;
            yield return new WaitForSecondsRealtime(1.5f);
            var ikc = player.GetComponentInChildren<ParkourBodyIK>();
            L(ikc != null && ikc.Measured ? $"몸 치수: 골반 {ikc.hipH:0.000} 발목 {ikc.ankleH:0.000} 다리 {ikc.legLen:0.000} 팔 {ikc.armLen:0.000} 손 닿는 높이 {ikc.gripReach:0.000} → 짚고 오르기 최대 {pk.MantleMaxEff:0.00} · 매달리기 최대 {pk.HangMaxEff:0.00}" : "몸 치수: 아직 못 잼(기본값 키 1.75m)");
            if (doScan) yield return Scan();
            if (doTour) yield return Tour();
            Status("끝");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        // ================================================================ 시험 코스

        struct Station
        {
            public string name; public float h; public string expect; public ParkourMove move; public string failHas; public bool run, drop;
            public Action<Vector3, Vector3, Vector3> build; // (시작 자리, 앞, 오른쪽)
        }

        GameObject Block(string name, Vector3 center, Vector3 size, Quaternion rot, bool visible = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetPositionAndRotation(center, rot);
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (mat != null) r.sharedMaterial = mat;
            r.enabled = visible;
            return go;
        }

        sealed class Mover : MonoBehaviour
        {
            public Vector3 a, axis; Rigidbody rb;
            void Start() { rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate; }
            void FixedUpdate() { rb.MovePosition(a + axis * (Mathf.Sin(Time.time * 0.8f) * 0.4f)); }
        }

        void BuildCourse(List<Station> st)
        {
            var wall = GameObject.Find("Wall_S");
            var wr = wall != null ? wall.GetComponentInChildren<Renderer>() : null;
            if (wr != null) mat = wr.sharedMaterial;

            void Box(Vector3 s, Vector3 f, Vector3 r, float h, float depth, float width = 1.6f, string n = "PK_Box") => Block(n, s + f * (2.0f + depth * 0.5f) + Vector3.up * (h * 0.5f), new Vector3(width, h, depth), Quaternion.LookRotation(f));
            st.Add(new Station { name = "상자 0.6m(깊이 1.5)", h = 0.6f, move = ParkourMove.StepUp, expect = "올라서기, 끝에 윗면 위", build = (s, f, r) => Box(s, f, r, 0.6f, 1.5f) });
            st.Add(new Station { name = "상자 1.0m(깊이 1.5) 걷기", h = 1.0f, move = ParkourMove.Mantle, expect = "짚고 오르기, 윗면 위", build = (s, f, r) => Box(s, f, r, 1.0f, 1.5f) });
            st.Add(new Station { name = "얇은 담 1.0m(두께 0.2)", h = 1.0f, move = ParkourMove.Vault, expect = "뛰어넘기, 담 너머", build = (s, f, r) => Box(s, f, r, 1.0f, 0.2f, 2.4f) });
            st.Add(new Station { name = "상자 1.0m(깊이 1.5) 달리기", h = 1.0f, move = ParkourMove.Vault, run = true, expect = "저절로 뛰어넘기(달리기), 상자 너머", build = (s, f, r) => Box(s, f, r, 1.0f, 1.5f) });
            st.Add(new Station { name = "상자 1.5m", h = 1.5f, move = ParkourMove.Mantle, expect = "짚고 오르기, 윗면 위", build = (s, f, r) => Box(s, f, r, 1.5f, 1.5f) });
            st.Add(new Station { name = "벽 2.0m(깊이 1.5)", h = 2.0f, move = ParkourMove.Mantle, expect = "짚고 오르기(작게 뛰어 짚기), 윗면 위", build = (s, f, r) => Box(s, f, r, 2.0f, 1.5f) });
            st.Add(new Station { name = "벽 2.4m(깊이 1.5)", h = 2.4f, move = ParkourMove.Hang, expect = "뛰어 매달려 오르기, 윗면 위", build = (s, f, r) => Box(s, f, r, 2.4f, 1.5f) });
            st.Add(new Station { name = "벽 3.0m", h = 3.0f, move = ParkourMove.None, failHas = "너무 높다", expect = "시도 안 함, 「너무 높다」", build = (s, f, r) => Box(s, f, r, 3.0f, 1.5f) });
            st.Add(new Station
            {
                name = "경사 윗면 1.2m(30°)", h = 1.2f, move = ParkourMove.None, failHas = "기울", expect = "시도 안 함, 「윗면이 기울었다」",
                build = (s, f, r) => { Box(s, f, r, 1.2f, 1.5f); Block("PK_Slope", s + f * (2.0f + 0.75f) + Vector3.up * (1.2f + 0.43f), new Vector3(1.6f, 0.06f, 1.7f), Quaternion.LookRotation(f) * Quaternion.Euler(-30f, 0f, 0f)); }
            });
            st.Add(new Station
            {
                name = "낮은 천장(상자 1.2m, 위 0.8m)", h = 1.2f, move = ParkourMove.None, failHas = "낮다", expect = "시도 안 함, 「위가 낮다」",
                build = (s, f, r) => { Box(s, f, r, 1.2f, 1.5f); Block("PK_Ceil", s + f * (2.0f + 0.9f) + Vector3.up * (1.2f + 0.8f + 0.1f), new Vector3(1.6f, 0.2f, 1.6f), Quaternion.LookRotation(f)); }
            });
            st.Add(new Station
            {
                name = "웅크릴 공간(상자 1.2m, 위 1.25m)", h = 1.2f, move = ParkourMove.Mantle, expect = "짚고 오르기 → 웅크린 채 끝",
                build = (s, f, r) => { Box(s, f, r, 1.2f, 1.5f); Block("PK_Ceil2", s + f * (2.0f + 0.95f) + Vector3.up * (1.2f + 1.25f + 0.1f), new Vector3(1.6f, 0.2f, 1.5f), Quaternion.LookRotation(f)); }
            });
            st.Add(new Station
            {
                name = "움직이는 상자 1.0m", h = 1.0f, move = ParkourMove.None, failHas = "움직이는", expect = "시도 안 함, 「움직이는 물체」",
                build = (s, f, r) => { var b = Block("PK_Moving", s + f * 2.75f + Vector3.up * 0.5f, new Vector3(1.6f, 1.0f, 1.5f), Quaternion.LookRotation(f)); var m = b.AddComponent<Mover>(); m.a = b.transform.position; m.axis = r; }
            });
            st.Add(new Station { name = "얇은 담 2.4m(두께 0.1)", h = 2.4f, move = ParkourMove.None, failHas = "올라설", expect = "시도 안 함, 「올라설 자리가 없다」", build = (s, f, r) => Box(s, f, r, 2.4f, 0.1f, 2.4f) });
            st.Add(new Station
            {
                name = "보이지 않는 막이 2.4m", h = 2.4f, move = ParkourMove.None, failHas = "오를 수 없는", expect = "시도 안 함(경계벽처럼 보이지 않는 충돌체)",
                build = (s, f, r) => Block("Bound_Test", s + f * 2.75f + Vector3.up * 1.2f, new Vector3(1.6f, 2.4f, 1.5f), Quaternion.LookRotation(f), false)
            });
            foreach (float dh in new[] { 2.0f, 3.0f, 4.0f })
            {
                float hh = dh;
                st.Add(new Station
                {
                    name = $"턱 {hh:0.0}m 위에서 내려가기", h = hh, drop = true, move = hh <= 3.5f ? ParkourMove.DropDown : ParkourMove.None, failHas = hh <= 3.5f ? null : "너무 높다",
                    expect = hh <= 3.5f ? "웅크려 짚고 내려가기, 아래 바닥" : "시도 안 함, 「너무 높다」",
                    build = (s, f, r) => { } // 바닥은 아래 자리 바닥 만들기에서(턱 = 시작 0.6m 앞 가장자리, 그 앞은 h 아래 바닥)
                });
            }
            for (int i = 0; i < st.Count; i++)
            {
                Vector3 s = StationStart(i, st[i]), f = Vector3.forward, r = Vector3.right;
                // 자리 바닥(폭 6m): 보통 자리는 뒤 6m ~ 앞 12m 판(윗면 = 시험장 높이).
                // 내려가기 자리는 턱(시작 뒤 5.4m ~ 앞 0.6m, 높이 h, 꽉 찬 덩어리) + 그 앞 h 아래 바닥(앞 0.6m ~ 8m)
                if (st[i].drop)
                {
                    float hh = st[i].h;
                    Block("PK_Ledge", s + f * (-2.4f) + Vector3.down * (hh * 0.5f), new Vector3(6f, hh, 6f), Quaternion.identity);
                    Block("PK_LowFloor", s + f * 4.3f + Vector3.down * (hh + 0.25f), new Vector3(6f, 0.5f, 7.4f), Quaternion.identity);
                }
                else Block("PK_FloorLane", s + f * 3f + Vector3.down * 0.25f, new Vector3(6f, 0.5f, 18f), Quaternion.identity);
                st[i].build(s, f, r);
                var lg = new GameObject("PK_Light" + i);
                lg.transform.position = s + f * 1.5f + Vector3.up * 4f + r * 1.5f;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 9f; l.shadows = LightShadows.None;
                if (lg.GetComponent<HDAdditionalLightData>() == null) lg.AddComponent<HDAdditionalLightData>();
                l.lightUnit = UnityEngine.Rendering.LightUnit.Candela; l.intensity = 260f; l.color = new Color(1f, 0.92f, 0.82f);
            }
            Physics.SyncTransforms();
        }

        /// <summary>시험 자리 시작점(발 자리, 시험장 높이). 자리마다 6m 옆으로</summary>
        static Vector3 StationStart(int i, Station s) => Origin + Vector3.right * (i * 6f - 40f);

        IEnumerator Tour()
        {
            var st = new List<Station>();
            BuildCourse(st);
            sideRT = new RenderTexture(960, 540, 24);
            var cg = new GameObject("PK_SideCam"); sideCam = cg.AddComponent<Camera>(); sideCam.enabled = false; sideCam.targetTexture = sideRT; sideCam.fieldOfView = 50f;
            Status($"시험 코스 {st.Count}곳 시작");
            var table = new StringBuilder("\n자리 | 기대 | 실제 동작 | 안내 | 동작 기록 | 판정\n");
            int pass = 0;
            for (int i = 0; i < st.Count; i++)
            {
                var s = st[i];
                Status($"시험 {i + 1}/{st.Count}: {s.name}");
                string got = "", prompt = "", stats = "";
                bool ok = false;
                yield return RunStation(i, s, r => { got = r.got; prompt = r.prompt; stats = r.stats; ok = r.ok; });
                if (ok) pass++;
                table.AppendLine($"{s.name} | {s.expect} | {got} | {prompt} | {stats} | {(ok ? "맞음" : "다름")}");
                L($"[{i + 1}] {s.name}: 기대 {s.expect} / 실제 {got} / 안내 「{prompt}」 / {stats} → {(ok ? "맞음" : "다름")}");
            }
            L($"시험 코스 결과 {pass}/{st.Count} 맞음" + table);
            player.VirtualMove = Vector2.zero; player.VirtualRun = false;
        }

        struct Result { public string got, prompt, stats; public bool ok; }

        IEnumerator RunStation(int i, Station s, Action<Result> done)
        {
            var res = new Result();
            Vector3 start = StationStart(i, s);
            if (s.run) start -= Vector3.forward * 4f;
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false; player.transform.SetPositionAndRotation(start + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.forward)); cc.enabled = true;
            Physics.SyncTransforms();
            player.VirtualMoveIsWorld = true; player.VirtualMove = Vector2.zero; player.VirtualRun = false;
            yield return new WaitForSecondsRealtime(0.8f);
            int climbs0 = pk.ClimbCount;
            float t0 = Time.realtimeSinceStartup, promptAt = -1f, stuck = 0f, busyAt = -1f, busyEnd = -1f;
            bool pressed = false, startedAction = false;
            int shot = 0;
            var shotTimes = new[] { 0.3f, 0.7f, 1.2f, 1.8f, 2.4f };
            // 내려가기 자리는 가장자리 0.6m 앞에 서서 본다(걸어가면 4m 자리에서 그냥 떨어진다)
            player.VirtualMove = s.drop ? Vector2.zero : new Vector2(0f, 1f); player.VirtualRun = s.run;
            while (Time.realtimeSinceStartup - t0 < 14f)
            {
                float now = Time.realtimeSinceStartup;
                if (pk.Busy)
                {
                    if (busyAt < 0f) { busyAt = now; startedAction = true; }
                    while (shot < shotTimes.Length && now - busyAt >= shotTimes[shot]) { yield return Shot($"{i + 1:00}_{shot}", s, start); shot++; }
                }
                else if (startedAction) { busyEnd = now; break; }
                if (!startedAction)
                {
                    string p = pk.Prompt;
                    if (!string.IsNullOrEmpty(p) && promptAt < 0f) { promptAt = now; res.prompt = Strip(p); }
                    // 사람처럼: 안내를 보고 0.25초 뒤 Space(달리기 자리는 저절로 넘는지 본다)
                    if (!s.run && promptAt > 0f && !pressed && now - promptAt >= 0.25f && p != null && p.StartsWith("[Space]"))
                    { pressed = true; player.VirtualMove = Vector2.zero; pk.TryAction(); }
                    if (player.PlanarVelocity.magnitude < 0.2f && player.VirtualMove.sqrMagnitude > 0.1f) stuck += Time.deltaTime; else stuck = 0f;
                    if (stuck > 1.0f && !pressed)
                    {
                        pressed = true; bool did = pk.TryAction();
                        yield return null; yield return null;
                        res.prompt = Strip(pk.Prompt ?? "") + (did ? "" : $" / Space 결과: 시도 안 함({FailNow()})");
                        if (!did) break;
                    }
                    if (s.drop && !pressed && now - t0 > 1.5f) { pressed = true; bool did = pk.TryAction(); if (!did) { res.prompt += $" / Space 결과: 시도 안 함({FailNow()})"; break; } }
                }
                yield return null;
            }
            player.VirtualMove = Vector2.zero; player.VirtualRun = false;
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot($"{i + 1:00}_end", s, start);
            Vector3 fin = player.transform.position;
            bool climbed = pk.ClimbCount > climbs0;
            ParkourMove m = startedAction ? pk.LastMove : ParkourMove.None;
            res.got = startedAction ? ParkourController.MoveName(m) + $"(실제 {busyEnd - busyAt:0.00}s)" : "시도 안 함";
            res.stats = (climbed ? pk.LastClimbStats : startedAction ? "뛰어넘기(기존 동작)" : "") + $" · 끝 발 높이 {fin.y - Origin.y:+0.00;-0.00}m 앞 {fin.z - start.z:0.00}m";
            bool moveOk = m == s.move;
            if (s.move == ParkourMove.None) moveOk = !startedAction && (s.failHas == null || (res.prompt ?? "").Contains(s.failHas));
            else if (s.move == ParkourMove.DropDown) moveOk &= fin.y < Origin.y - s.h + 0.15f;
            else if (s.move != ParkourMove.Vault) moveOk &= Mathf.Abs(fin.y - (Origin.y + s.h)) < 0.12f;
            res.ok = moveOk;
            done(res);
        }

        string FailNow() => string.IsNullOrEmpty(pk.LastFail) ? "까닭 없음" : pk.LastFail;

        static string Strip(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]+>", "");

        /// <summary>사진 두 장: 게임 화면(뒤 카메라) · 옆 카메라(자리 오른쪽 3.2m에서 모서리를 본다)</summary>
        IEnumerator Shot(string name, Station s, Vector3 start)
        {
            string d = Path.Combine(dir, "shots");
            ScreenCapture.CaptureScreenshot(Path.Combine(d, name + "_game.png"));
            yield return new WaitForEndOfFrame();
            if (sideCam != null)
            {
                Vector3 look = start + Vector3.forward * (s.drop ? 0.2f : 1.9f) + Vector3.up * (s.drop ? -s.h * 0.4f : Mathf.Max(0.9f, s.h * 0.75f));
                sideCam.transform.position = look + Vector3.right * 3.2f + Vector3.up * 0.4f;
                sideCam.transform.LookAt(look);
                try
                {
                    var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = sideRT };
                    if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(sideCam, req)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(sideCam, req);
                    else sideCam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = sideRT;
                    var tex = new Texture2D(sideRT.width, sideRT.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, sideRT.width, sideRT.height), 0, 0); tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(d, name + "_side.png"), tex.EncodeToPNG());
                    Destroy(tex);
                }
                catch (Exception e) { L("옆 사진 실패: " + e.Message); }
            }
        }

        // ================================================================ 맵 훑기

        IEnumerator Scan()
        {
            Status("맵 훑기 시작(0.5m 격자 · 8방향)");
            var bounds = new List<Bounds>();
            foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
                if (c.enabled && !c.isTrigger && (c.name.StartsWith("Bound_") || c.name.StartsWith("QuayBound"))) bounds.Add(c.bounds);
            var csv = new StringBuilder("동작,물체,윗면x,윗면y,윗면z,높이,깊이,웅크림,선자리x,선자리z,경계까지m,메모\n");
            var groups = new Dictionary<string, (int n, Vector3 at, float h, ParkourMove m, float bd, string note)>();
            int probes = 0, perFrame = 0;
            var hits = new RaycastHit[12];
            for (float x = -62f; x <= 18f; x += 0.5f)
            {
                for (float z = -22f; z <= 22f; z += 0.5f)
                {
                    int n = Physics.RaycastNonAlloc(new Vector3(x, 12f, z), Vector3.down, hits, 20f, ~0, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < n; k++)
                    {
                        var g = hits[k];
                        if (g.normal.y < 0.8f || g.collider.transform.IsChildOf(player.transform)) continue;
                        Vector3 p = g.point;
                        // 서 있을 수 있는 자리만(캡슐이 비어 있어야)
                        if (Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.45f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        for (int a = 0; a < 8; a++)
                        {
                            Vector3 f = Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward;
                            probes++;
                            if (!pk.ProbeLedge(p, f, out var L)) continue;
                            if (L.move != ParkourMove.StepUp && L.move != ParkourMove.Mantle && L.move != ParkourMove.Hang && L.move != ParkourMove.DropDown) continue;
                            Vector3 top = L.move == ParkourMove.DropDown ? L.stand : L.edge;
                            float bd = 99f;
                            foreach (var b in bounds) { Vector3 cp = b.ClosestPoint(L.stand); cp.y = L.stand.y; bd = Mathf.Min(bd, Vector3.Distance(cp, L.stand)); }
                            string cn = L.col != null ? PathOf(L.col.transform) : "?";
                            string note = "";
                            if (L.move != ParkourMove.DropDown && L.height >= 1.5f) note += "경비 높이 판정 1.5m 밖(붙잡기 · 즉시 발견 · 곁눈 안 됨); ";
                            if (bd < 2.0f) note += "경계벽 2m 안; ";
                            if (cn.Contains("Wall_") || cn.Contains("Partition") || cn.Contains("Lintel") || cn.Contains("Shutter") || cn.Contains("Fence") || cn.Contains("Gate")) note += "벽 · 문 위; ";
                            if (L.move == ParkourMove.DropDown && L.stand.y < -0.3f) note += "바닥보다 낮은 곳으로; ";
                            csv.AppendLine($"{ParkourController.MoveName(L.move)},{cn.Replace(',', ' ')},{top.x:0.0},{top.y:0.00},{top.z:0.0},{L.height:0.00},{L.depth:0.00},{(L.crouchEnd ? 1 : 0)},{L.stand.x:0.0},{L.stand.z:0.0},{bd:0.0},{note}");
                            string key = ParkourController.MoveName(L.move) + " | " + cn;
                            if (groups.TryGetValue(key, out var gv)) groups[key] = (gv.n + 1, gv.at, Mathf.Max(gv.h, L.height), gv.m, Mathf.Min(gv.bd, bd), gv.note.Length >= note.Length ? gv.note : note);
                            else groups[key] = (1, top, L.height, L.move, bd, note);
                        }
                        if (++perFrame >= 60) { perFrame = 0; yield return null; }
                    }
                }
                Status($"맵 훑기 x={x:0.0} (재기 {probes}번, 찾은 무리 {groups.Count})");
            }
            var sb = new StringBuilder($"밤 {night} 맵 훑기: 재기 {probes}번, 오를 수 있는 물체 무리 {groups.Count}\n동작 | 물체 | 자리 수 | 예시 자리 | 최고 높이 | 경계까지 | 메모\n");
            var list = new List<KeyValuePair<string, (int n, Vector3 at, float h, ParkourMove m, float bd, string note)>>(groups);
            list.Sort((p, q) => (q.Value.note.Length > 0 ? 1 : 0).CompareTo(p.Value.note.Length > 0 ? 1 : 0) != 0 ? (q.Value.note.Length > 0 ? 1 : 0).CompareTo(p.Value.note.Length > 0 ? 1 : 0) : q.Value.h.CompareTo(p.Value.h));
            foreach (var kv in list)
                sb.AppendLine($"{kv.Key} | {kv.Value.n} | ({kv.Value.at.x:0.0},{kv.Value.at.y:0.00},{kv.Value.at.z:0.0}) | {kv.Value.h:0.00} | {kv.Value.bd:0.0} | {kv.Value.note}");
            File.WriteAllText(System.IO.Path.Combine(dir, $"parkour_scan_n{night}.txt"), sb.ToString(), new UTF8Encoding(false));
            File.WriteAllText(System.IO.Path.Combine(dir, $"parkour_scan_n{night}.csv"), csv.ToString(), new UTF8Encoding(false));
            L($"맵 훑기 끝: 재기 {probes}번, 무리 {groups.Count} → parkour_scan_n{night}.txt");
        }

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ShadowProtocol.Chapters;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 상황 확인(2026-12-24 "확인 못한 것도 확인"): 주인공을 자리로 옮겨 들키게 하고 숨긴 뒤, 경비가 실제로 어디로 가는지 게임 안에서 잰다.
    /// 봇처럼 편집기를 멈춘 채 한 걸음씩 돌린다(다시 시작해 씬이 열리는 동안만 풀어 준다)
    /// </summary>
    public static class ShadowProtocolLayoutProbe
    {
        static IEnumerator<float> it; static float until; static StringBuilder log = new StringBuilder(); static bool loading; static PlayerController pl; static RenderTexture rt;
        public static bool Running, Fight; public static string Report => log.ToString();
        static GameManager Gm => GameManager.Instance;
        static void L(string s) => log.AppendLine(FormattableString.Invariant($"  {Time.timeSinceLevelLoad:0.0}초 {s}"));
        static void OnRadio(string t, float s) { if (Running) L("자막: " + t); }

        public static void Begin(IEnumerable<float> s)
        {
            log = new StringBuilder(); it = s.GetEnumerator(); until = 0f; loading = true; Running = true; Fight = false;
            ShadowProtocolBot.FramesPerTick = 8; GuardDirector.Radio -= OnRadio; GuardDirector.Radio += OnRadio;
        }

        public static bool Tick()
        {
            if (!Running) return false;
            if (Camera.main != null && Camera.main.targetTexture == null) { if (rt == null) rt = new RenderTexture(96, 54, 24); Camera.main.targetTexture = rt; ShadowProtocolPlaytest.WalkFast(true); }
            for (int f = 0; f < 8 && Running; f++)
            {
                if (Time.time >= until || loading)
                    try { if (it.MoveNext()) until = Time.time + it.Current; else Running = false; }
                    catch (Exception e) { log.AppendLine("예외: " + e); Running = false; }
                if (loading) { if (EditorApplication.isPaused) EditorApplication.isPaused = false; return Running; }
                if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
                EditorApplication.Step();
            }
            if (!Running) { EditorApplication.isPaused = false; if (Camera.main != null) Camera.main.targetTexture = null; ShadowProtocolPlaytest.WalkFast(false); }
            return Running;
        }

        // ---------------- 도구 ----------------

        static GuardAI G(string n) { foreach (var g in GuardAI.All) if (g != null && g.name == n) return g; return null; }
        static string At(GuardAI g) => g == null ? "없음" : FormattableString.Invariant($"{g.name}({g.transform.position.x:0.0},{g.transform.position.y:0.0},{g.transform.position.z:0.0}) {g.State}{(g.IsKnockedOut ? " 기절" : "")}");
        static void Put(float x, float z, bool crouch)
        {
            var cc = pl.GetComponent<CharacterController>(); cc.enabled = false; pl.transform.position = new Vector3(x, 0.05f, z); cc.enabled = true;
            pl.UseVirtualInput = true; pl.VirtualMoveIsWorld = true; pl.VirtualMove = Vector2.zero; pl.VirtualRun = false; pl.VirtualCrouch = crouch;
        }

        static IEnumerable<float> Loaded(GameManager old)
        {
            loading = true;
            while (Gm == null || Gm == old) yield return 0f;
            while (Gm.Flow == GameManager.FlowState.Title || Gm.Flow == GameManager.FlowState.Briefing) { Gm.StartMission(); yield return 0f; }
            loading = false; yield return 1.2f;
            pl = UnityEngine.Object.FindAnyObjectByType<PlayerController>(); pl.UseVirtualInput = true;
            if (!Fight) { foreach (var b in UnityEngine.Object.FindObjectsByType<CharacterProceduralPose>()) b.enabled = false; foreach (var b in UnityEngine.Object.FindObjectsByType<AnatomyLimiter>()) b.enabled = false; } // 자세 보정은 겉모습뿐이라 싸움이 없는 상황에서는 끄고 빨리 돌린다
        }

        static IEnumerable<float> Night(int n, string title, Action before = null)
        {
            log.AppendLine($"\n■ {title}");
            ChapterRunner.UseTestSave(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "nights", "probe_campaign.json"));
            PlayerBehaviorLog.Reset(); before?.Invoke();
            ChapterRunner.Data.next = n; ChapterRunner.Data.interludeSeen = n - 1; ChapterRunner.PlayNight((ChapterId)n);
            loading = true; while (Gm == null) yield return 0f;
            var old = Gm; if (old.Flow != GameManager.FlowState.Title) old.QuitToTitle(); else old = null;
            foreach (var x in Loaded(old)) yield return x;
        }

        static IEnumerable<float> Again(string title, bool beginning)
        {
            log.AppendLine($"  -- {title}"); var old = Gm; loading = true;
            if (beginning) old.RestartFromBeginning(); else old.Restart();
            foreach (var x in Loaded(old)) yield return x;
        }

        static IEnumerable<float> Seen(float max)
        {
            float t0 = Time.time;
            while (Time.time - t0 < max)
            {
                foreach (var g in GuardAI.All) if (g != null && g.State == GuardState.Alert) { L($"들킴({Time.time - t0:0.0}초 만에): {At(g)}"); yield break; }
                yield return 0.04f;
            }
            L($"{max:0}초 동안 안 들킴");
        }

        static IEnumerable<float> Watch(float sec, float every, params string[] names)
        {
            float t0 = Time.time;
            while (Time.time - t0 < sec) { string s = ""; foreach (var n in names) s += " " + At(G(n)); L(s.Trim()); yield return every; }
        }

        /// <summary>그동안 경비가 실제로 간 범위와 걸은 거리(첫 0.5초는 씬에 놓인 옛 자리라 뺀다)</summary>
        static IEnumerable<float> Range(float sec)
        {
            yield return 0.5f; var a = new Dictionary<GuardAI, float[]>(); float t0 = Time.time;
            while (Time.time - t0 < sec)
            {
                foreach (var g in GuardAI.All)
                {
                    if (g == null) continue; var p = g.transform.position;
                    if (!a.TryGetValue(g, out var v)) a[g] = v = new[] { p.x, p.x, p.z, p.z, 0f, p.x, p.z };
                    v[0] = Mathf.Min(v[0], p.x); v[1] = Mathf.Max(v[1], p.x); v[2] = Mathf.Min(v[2], p.z); v[3] = Mathf.Max(v[3], p.z);
                    v[4] += new Vector2(p.x - v[5], p.z - v[6]).magnitude; v[5] = p.x; v[6] = p.z;
                }
                yield return 0.24f;
            }
            foreach (var kv in a) { var v = kv.Value; L($"{kv.Key.name} [{kv.Key.callSign}] 시야 {kv.Key.viewDistance:0.0} x {v[0]:0.0}~{v[1]:0.0} z {v[2]:0.0}~{v[3]:0.0} 걸은 거리 {v[4]:0}m {kv.Key.State}"); }
        }

        /// <summary>가만히 서서(웅크려) 몇 초 만에 의심 · 경보가 되는지</summary>
        static IEnumerable<float> Still(float sec, bool crouch)
        {
            pl.VirtualCrouch = crouch; pl.VirtualMove = Vector2.zero; float t0 = Time.time, sus = -1f;
            while (Time.time - t0 < sec)
            {
                foreach (var g in GuardAI.All)
                {
                    if (g == null) continue;
                    if (sus < 0f && g.Suspicion >= 0.25f) { sus = Time.time - t0; L($"의심 {sus:0.0}초: {At(g)}"); }
                    if (g.State == GuardState.Alert) { L($"경보 {Time.time - t0:0.0}초: {At(g)}"); yield break; }
                }
                yield return 0.04f;
            }
            L($"{sec:0}초 동안 경보 없음{(sus < 0f ? ", 의심도 없음" : "")}");
        }

        static string Learned() => $"쓴 길 [{string.Join(", ", new List<string>(Pairs()))}], 옮긴 길 [{string.Join(", ", PlayerBehaviorLog.Applied)}]";
        static IEnumerable<string> Pairs() { foreach (var kv in PlayerBehaviorLog.RouteUses) yield return kv.Key + " " + kv.Value; }
        static string Post(string n) { var g = G(n); string s = ""; if (g != null && g.patrolPoints != null) foreach (var p in g.patrolPoints) if (p != null) s += FormattableString.Invariant($"({p.position.x:0.0},{p.position.z:0.0})"); return n + " 순찰점 " + s; }

        // ---------------- 상황 ----------------

        /// <summary>마지막 밤 홀 남쪽 · 동쪽에서 들켰다가 숨으면 부두 경비가 어디로 가는가 + 다시 시작했을 때</summary>
        public static IEnumerable<float> Vault()
        {
            foreach (var spot in new[] { new Vector2(4.5f, -10.3f), new Vector2(8f, -5f) })
            {
                foreach (var x in Night(3, $"마지막 밤 홀 ({spot.x},{spot.y})에서 들킴 → 서버실 안에 숨음")) yield return x;
                Put(spot.x, spot.y, false); foreach (var x in Seen(70f)) yield return x;
                Put(8.8f, 13.6f, true); foreach (var x in Watch(80f, 8f, "Guard_Vault", "Guard_Yard")) yield return x;
                L(Learned()); L(Post("Guard_Vault")); L(Post("Guard_Yard"));
                foreach (var x in Again("처음부터 다시", true)) yield return x;
                foreach (var x in Watch(12f, 4f, "Guard_Vault", "Guard_Yard")) yield return x;
            }
        }

        /// <summary>둘째 밤에 하역문을 두 번 지난 기록이 남은 채 마지막 밤을 시작하면 / 기록이 없으면</summary>
        public static IEnumerable<float> Carry()
        {
            foreach (var x in Night(3, "둘째 밤 기록 없이 마지막 밤 시작")) yield return x;
            foreach (var x in Range(60f)) yield return x;
            foreach (var x in Night(3, "둘째 밤에 하역문을 두 번 지난 기록이 남은 채 마지막 밤 시작", () => PlayerBehaviorLog.RouteUses["Front"] = 2)) yield return x;
            L(Learned()); foreach (var x in Range(60f)) yield return x;
        }

        /// <summary>서버실 체크포인트에서 다시 시작하면 나갈 수 있는가</summary>
        public static IEnumerable<float> Room()
        {
            foreach (var x in Night(3, "마지막 밤: 옆문을 열고 배전반을 내린 뒤 서버실 체크포인트에서 다시 시작")) yield return x;
            SecurityDoor side = null; foreach (var d in UnityEngine.Object.FindObjectsByType<SecurityDoor>()) if (side == null || (d.transform.position - new Vector3(5.5f, 0f, 12.9f)).sqrMagnitude < (side.transform.position - new Vector3(5.5f, 0f, 12.9f)).sqrMagnitude) side = d;
            Put(7f, 15.3f, true); yield return 1f; Doors("아무것도 안 연 때"); Lamps();
            side.Unlock(); foreach (var b in UnityEngine.Object.FindObjectsByType<BreakerPanel>()) foreach (int c in b.SolutionCells()) b.Press(c);
            yield return 1.5f; Doors("옆문을 열고 배전반을 내린 뒤"); Lamps(); Gm.SaveCheckpoint(3, "서버실");
            foreach (var x in Again("체크포인트에서 다시", false)) yield return x;
            yield return 1.5f; L($"주인공 자리 {pl.transform.position}"); Doors("다시 시작한 뒤"); Lamps(); Reach();
            foreach (var x in Again("처음부터 다시", true)) yield return x;
            yield return 1f; Doors("처음부터 다시 시작한 뒤(모두 잠겨 있어야 한다)"); Lamps();
        }
        static void Lamps() { foreach (var b in UnityEngine.Object.FindObjectsByType<BreakerPanel>()) { int on = 0; foreach (var l in b.lightsOff) if (l != null && l.enabled) on++; L($"배전반 내림={b.Solved} 켜진 조명 {on}/{b.lightsOff.Length}"); } }
        static void Doors(string when)
        {
            string s = when + ":"; foreach (var d in UnityEngine.Object.FindObjectsByType<SecurityDoor>()) s += FormattableString.Invariant($" 문({d.transform.position.x:0.0},{d.transform.position.z:0.0}) 잠김={d.locked} 열림={d.IsOpen}");
            foreach (var f in UnityEngine.Object.FindObjectsByType<DuctFan>()) s += $" 환풍기 돎={f.Running}"; L(s);
        }
        /// <summary>서버실 안에서 사람이 설 수 있는 자리마다 손이 닿는 장치(키패드 · 배전반)가 있는지 센다</summary>
        static void Reach()
        {
            int free = 0; var hit = new Dictionary<string, List<string>>();
            for (float px = 5.9f; px <= 13.2f; px += 0.1f)
                for (float pz = 11.7f; pz <= 19.2f; pz += 0.1f)
                {
                    var p = new Vector3(px, 0.05f, pz);
                    if (Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(p, out _, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    free++;
                    foreach (var q in PuzzleInteractable.All)
                    {
                        if (q == null || !q.Available || !q.InRange(p)) continue;
                        if (!hit.TryGetValue(q.name, out var l)) hit[q.name] = l = new List<string>(); l.Add(FormattableString.Invariant($"({px:0.0},{pz:0.0})"));
                    }
                }
            L($"서버실 안 설 수 있는 자리 {free}칸(10cm)"); foreach (var kv in hit) L($"  손 닿는 장치 {kv.Key}: {kv.Value.Count}칸, 예 {string.Join(" ", kv.Value.GetRange(0, Mathf.Min(4, kv.Value.Count)))}");
        }

        /// <summary>옮겨 선 경비가 체크포인트 코앞인가(덕트 출구 · 환기구 안쪽)</summary>
        public static IEnumerable<float> Posts() => Learnt((3, "Duct", 3, 6.6f, 18.4f, true),
            (2, "Vent", 1, -14.6f, -7.9f, true), (2, "Vent", 1, -14.5f, -1f, false), (2, "Vent", 1, -13.5f, 2f, false), (2, "Vent", 1, -8.4f, 6.6f, false), (2, "Vent", 1, -5f, -4f, false));
        /// <summary>하역문을 배운 뒤 마지막 밤 홀에서 다시 시작(검사가 계산으로 고른 두 자리)</summary>
        public static IEnumerable<float> Front() => Learnt((3, "Front", 1, -5.7f, 6.4f, false), (3, "Front", 1, -3.1f, 3.5f, false));
        static IEnumerable<float> Learnt(params (int, string, int, float, float, bool)[] list)
        {
            // 두 밤의 체크포인트 구역 안 여러 자리: 배운 초소(덕트 = 서버실 안, 환기구 = 홀 서쪽 구석)가 걸린 채 다시 시작해 15초 서 있는다
            foreach (var (night, route, key, x0, z0, crouch) in list)
            {
                foreach (var x in Night(night, $"{night}밤 ({x0},{z0}) 체크포인트, {route}를 배운 뒤, {(crouch ? "웅크려" : "서서")}")) yield return x;
                Put(x0, z0, true); yield return 0.3f; PlayerBehaviorLog.Applied.Add(route); PlayerBehaviorLog.RouteUses[route] = 2; Gm.SaveCheckpoint(key, "시험");
                foreach (var x in Again("체크포인트에서 다시", false)) yield return x;
                L(Learned()); L(Post(route == "Duct" ? "Guard_Door" : route == "Front" ? "Guard_Center" : "Guard_West") + $", 다시 시작한 자리 ({pl.transform.position.x:0.0},{pl.transform.position.z:0.0})"); foreach (var x in Still(15f, crouch)) yield return x;
            }
        }
        /// <summary>체크포인트가 저장될 만한 자리(계산으로 고른 나쁜 자리 포함)에서 다시 시작해 8초 동안 서 있기</summary>
        public static IEnumerable<float> Spots()
        {
            foreach (var (night, spots) in new[] {
                (2, new[] { (-5f, -4f), (-4.2f, -9f), (-8.6f, -6f), (-10.1f, -3.2f), (-4.8f, 3.2f), (-8.4f, 6.5f), (-13.5f, 2f), (3.2f, 16.2f), (1.8f, 18f), (-6.5f, 12.5f), (-1f, 13.1f) }),
                (3, new[] { (3.2f, 16.8f), (1.8f, 18.5f), (-6.5f, 12.5f), (-1f, 13.1f), (-9f, 0f), (-5f, 5f), (-9.9f, 6.9f) }) })
            {
                foreach (var x in Night(night, $"{night}밤: 저장될 만한 자리에서 다시 시작해 서 있기")) yield return x;
                foreach (var (x0, z0) in spots)
                {
                    Put(x0, z0, true); yield return 0.3f; Gm.SaveCheckpoint(z0 > 10f ? 2 : 1, "시험");
                    foreach (var x in Again(FormattableString.Invariant($"({x0:0.0},{z0:0.0})에서 다시"), false)) yield return x;
                    foreach (var x in Still(8f, false)) yield return x;
                }
            }
        }
        /// <summary>들킨 순간(느린 화면) 다시 시작해도 물리 간격이 그대로인가: 바로 두 번, 일시정지 화면에서 한 번</summary>
        public static IEnumerable<float> Slow()
        {
            foreach (var x in Night(3, "들킨 순간 다시 시작하기 세 번")) yield return x;
            for (int i = 0; i < 3; i++)
            {
                L($"물리 간격 {Time.fixedDeltaTime:0.0000}초"); Put(8f, -5f, false); foreach (var x in Seen(40f)) yield return x;
                L($"들킨 순간 화면 배율 {Time.timeScale:0.00}, 물리 간격 {Time.fixedDeltaTime:0.0000}초"); if (i == 2) Gm.Pause();
                foreach (var x in Again(i == 2 ? "일시정지 화면에서 다시" : "바로 다시", true)) yield return x;
            }
            L($"물리 간격 {Time.fixedDeltaTime:0.0000}초");
        }

        /// <summary>첫째 밤 울타리 문을 사이에 두면 경비가 무엇을 하는가 + 부두 경비가 쓰러지면 누가 확인하러 오는가</summary>
        public static IEnumerable<float> Fence()
        {
            Fight = true;
            foreach (var x in Night(1, "첫째 밤 울타리 문: 붙었다가 문 건너로 물러남(다른 두 명은 미리 기절)")) yield return x;
            Put(-52f, 14f, true); foreach (var n in new[] { "Guard_West", "Guard_Yard" }) { G(n).KnockOut(); G(n).BodyDiscovered = true; }
            Put(-38.6f, -4.4f, false); foreach (var x in Seen(60f)) yield return x;
            Put(-41.1f, -4.6f, false); foreach (var x in Duel(6f)) yield return x;
            Put(-43f, -3.6f, false); foreach (var x in Duel(24f)) yield return x;
            Put(-42f, 1.4f, true); L("문 옆 벽 뒤에 숨음"); foreach (var x in Watch(26f, 2f, "Guard_Center")) yield return x;
            foreach (var x in Night(1, "첫째 밤: 부두 경비를 기절시키고 시작 자리에서 기다림")) yield return x;
            G("Guard_West").KnockOut(); L("기절: " + At(G("Guard_West"))); foreach (var x in Watch(70f, 7f, "Guard_Center", "Guard_Yard")) yield return x;
            L($"쓰러진 경비 발견됨 = {G("Guard_West").BodyDiscovered}");
            foreach (var x in Night(3, "마지막 밤: 부두 경비를 기절시키고 시작 자리에서 기다림")) yield return x;
            G("Guard_Yard").KnockOut(); L("기절: " + At(G("Guard_Yard"))); foreach (var x in Watch(70f, 7f, "Guard_Vault")) yield return x;
            L($"쓰러진 경비 발견됨 = {G("Guard_Yard").BodyDiscovered}");
        }
        static IEnumerable<float> Duel(float sec)
        {
            float t0 = Time.time; var pc = pl.GetComponent<PlayerCombat>();
            while (Time.time - t0 < sec)
            {
                string s = FormattableString.Invariant($"체력 {(pc != null ? pc.Health : -1f):0} 총 {GuardPistol.Shots}발 봉 {GuardCombat.BatonHits}대 주인공({pl.transform.position.x:0.0},{pl.transform.position.z:0.0})");
                foreach (var g in GuardAI.All) if (g != null && g.State != GuardState.Patrol && !g.IsKnockedOut) { var c = g.GetComponent<GuardCombat>(); s += $" {At(g)} 보임={g.CanSeePlayer} 붙음={(c != null && c.Engaged)}"; }
                L(s); yield return 2f;
            }
        }

        /// <summary>앞 밤에 쓰러진 경비 자리에 용역이 서고, 새 순찰을 그대로 도는가</summary>
        public static IEnumerable<float> Roster()
        {
            void Set(params (string id, int fate, int night)[] r) { foreach (var x in r) ChapterRunner.Data.roster.Add(new GuardFateRecord { id = x.id, fate = x.fate, night = x.night }); }
            foreach (var x in Night(2, "첫째 밤 야드 경비 죽임 · 서쪽 경비 기절 → 둘째 밤", () => Set(("Guard_Yard", 2, 1), ("Guard_West", 1, 1)))) yield return x;
            L("경계 단계 " + GuardRoster.AlertLevel); foreach (var x in Range(50f)) yield return x;
            foreach (var x in Night(3, "앞 두 밤에 세 명 쓰러짐 → 마지막 밤", () => Set(("Guard_Yard", 2, 1), ("Guard_West", 1, 1), ("Guard_Office", 1, 2)))) yield return x;
            L("경계 단계 " + GuardRoster.AlertLevel); foreach (var x in Range(50f)) yield return x;
        }

        /// <summary>다시 시작 · 다음 밤 뒤에도 이야기 · 기술 장치가 남아 있는가(대사 · 휘파람 · 수색조 · 결말 선택), 퍼즐 모양과 쓰러뜨린 수가 맞는가</summary>
        public static IEnumerable<float> Left()
        {
            foreach (var x in FromTitle(3, "타이틀에서 마지막 밤을 골라 시작")) yield return x;
            foreach (var x in Alive("첫 시작")) yield return x;
            foreach (var x in Again("처음부터 다시", true)) yield return x;
            foreach (var x in Alive("처음부터 다시")) yield return x;
            Put(7f, 15.3f, true); G("Guard_West").KnockOut(); KillLedger.KnockOut(); yield return 1.2f; Down("경비 한 명을 기절시킴"); Gm.SaveCheckpoint(1, "홀");
            foreach (var x in Again("체크포인트에서 다시", false)) yield return x;
            Down("다시 시작한 뒤"); foreach (var x in Alive("체크포인트에서 다시")) yield return x;
            foreach (var x in Loot("기록을 꺼냄")) yield return x;
            Gm.PlayerExtracted(); L($"탈출 지점 도착: 결말 선택 창 = {(Gm.ChoiceOpen ? "열림" : "안 열림")}, 판 결과 = {Gm.CurrentResult}"); yield return 1f;

            foreach (var x in FromTitle(2, "둘째 밤(첫째 밤에 야드 경비가 죽은 저장): 같은 자리의 용역을 또 쓰러뜨리고 다음 밤으로", () => ChapterRunner.Data.roster.Add(new GuardFateRecord { id = "Guard_Yard", fate = 2, night = 1 }))) yield return x;
            Put(-9f, 14.5f, true); G("Guard_Yard").KnockOut(); yield return 1.2f; Gm.ChapterGoalReached("시험"); Gm.PlayerExtracted();
            loading = true; while (Gm.Flow != GameManager.FlowState.Result) yield return 0f;
            string s = ""; foreach (var r in ChapterRunner.Data.roster) s += $" [{r.id} {r.night}밤 {(r.fate == 2 ? "죽음" : "기절")}]"; L("명단:" + s);
            var old = Gm; ChapterRunner.GoToNextNight(); while (Gm == null || Gm == old || Gm.Flow != GameManager.FlowState.Briefing) yield return 0f;
            for (int i = 0; i < 5 && !Interlude.IsShowing; i++) yield return 0f;
            L("다음 밤 브리핑: 밤 사이 장면 = " + (Interlude.IsShowing ? "나옴" : "안 나옴")); Interlude.SkipForTest();
            foreach (var x in Loaded(null)) yield return x;
            foreach (var x in Alive("다음 밤으로 넘어간 뒤")) yield return x;
        }
        /// <summary>기록을 꺼낸 뒤 「탈출 중」 저장이 되기 전에 쓰러져 되돌아왔다가 다시 꺼내면 공개 카드 · 대사 · 수색조가 또 나오는가</summary>
        public static IEnumerable<float> Twice()
        {
            foreach (var x in Night(3, "마지막 밤: 기록을 꺼내고 쓰러진 뒤 다시 꺼내기")) yield return x;
            Put(7f, 15.3f, true); Gm.SaveCheckpoint(1, "홀"); foreach (int k in new[] { 2, 3, 101, 102, 103 }) CheckpointData.SavedKeys.Add(k);
            foreach (var x in Loot("기록을 꺼냄")) yield return x;
            foreach (var x in Again("체크포인트에서 다시", false)) yield return x;
            foreach (var x in Loot("기록을 다시 꺼냄")) yield return x;
        }
        static IEnumerable<float> FromTitle(int n, string title, Action before = null)
        {   // 사람처럼: 타이틀이 다 열린 다음에 밤을 고른다(퍼즐 씨앗이 그때 새로 만들어진다)
            log.AppendLine($"\n■ {title}"); ChapterRunner.UseTestSave(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "nights", "probe_campaign.json"));
            loading = true; while (Gm == null) yield return 0f;
            var old = Gm; if (old.Flow != GameManager.FlowState.Title) { old.QuitToTitle(); while (Gm == null || Gm == old) yield return 0f; }
            yield return 0f; yield return 0f; before?.Invoke();
            ChapterRunner.Data.next = n; ChapterRunner.Data.interludeSeen = n - 1; ChapterRunner.PlayNight((ChapterId)n); Gm.OpenBriefing(); yield return 0f;
            foreach (var x in Loaded(null)) yield return x;
        }
        static IEnumerable<float> Alive(string when)
        {
            var lg = UnityEngine.Object.FindAnyObjectByType<LaserGrid>(); string b = ""; foreach (var p in UnityEngine.Object.FindObjectsByType<BreakerPanel>()) b += string.Join("", p.SolutionCells());
            L($"{when}: 이야기 장치 {(StoryDirector.Instance != null ? "있음" : "★없음")} · 기술 장치 {(StealthSkills.Instance != null ? "있음" : "★없음")} · 레이저 순서 {(lg != null ? lg.OrderText : "-")} · 배전반 정답 {b} · 보안 코드 {PuzzleState.Code}");
            var g = G("Guard_Office"); Vector3 behind = g.transform.position - g.transform.forward * 2.2f; Put(behind.x, behind.z, true); yield return 0.2f;
            bool blew = StealthSkills.Instance != null && StealthSkills.Instance.Whistle(); yield return 0.8f; L($"휘파람 {(blew ? "붊" : "★안 불림")} → {At(g)}");
            Put(7f, 15.3f, true); yield return 9f;
        }
        static IEnumerable<float> Loot(string when) { Put(7f, 15.3f, true); L(when); Gm.PlayerReachedGoal(); yield return 15f; }
        static void Down(string when) { int n = 0; foreach (var g in GuardAI.All) if (g != null && g.IsKnockedOut) n++; L($"{when}: 실제로 쓰러져 있는 경비 {n}명, 장부 죽임 {KillLedger.Kills} · 기절 {KillLedger.Knockouts}, 판 기록 {Gm.Knockouts}"); }

        // ---------------- 2026-12-25 Fable 블라인드 평가 고치기: 조사 ----------------
        static string F(Vector3 p) => FormattableString.Invariant($"({p.x:0.0},{p.y:0.0},{p.z:0.0})");

        // ---------------- 2026-12-25 Fable 블라인드 평가 고치기: 확인 시험 ----------------
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        static int Alerts() { int n = 0; foreach (var o in GuardAI.All) if (o != null && !o.IsKnockedOut && o.State == GuardState.Alert) n++; return n; }
        static string Head(GuardAI g) { var tm = g != null ? g.GetComponentInChildren<TextMesh>() : null; return tm != null ? tm.text : "-"; }
        static int ActiveIndicators() { int n = 0; foreach (var r in UnityEngine.Object.FindObjectsByType<RectTransform>()) if (r.name == "Indicator" && r.gameObject.activeInHierarchy) n++; return n; }
        static ThirdPersonCamera Tc() => Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : null;

        /// <summary>길찾기 경로를 따라 가상 입력으로 걷는다. stop()이 참이면 멈춘다</summary>
        static IEnumerable<float> WalkTo(Vector3 to, bool crouch, float max, Func<bool> stop = null)
        {
            pl.VirtualCrouch = crouch; pl.VirtualRun = false; pl.VirtualMoveIsWorld = true;
            var path = new UnityEngine.AI.NavMeshPath(); float t0 = Time.time, re = 0f; Vector3[] c = null; int k = 1;
            if (UnityEngine.AI.NavMesh.SamplePosition(to, out var th, 2f, UnityEngine.AI.NavMesh.AllAreas)) to = th.position;
            while (Time.time - t0 < max)
            {
                if (stop != null && stop()) break;
                if (Time.time >= re)
                {
                    re = Time.time + 0.5f;
                    if (UnityEngine.AI.NavMesh.SamplePosition(pl.transform.position, out var a, 2f, UnityEngine.AI.NavMesh.AllAreas) && UnityEngine.AI.NavMesh.CalculatePath(a.position, to, UnityEngine.AI.NavMesh.AllAreas, path) && path.corners.Length >= 2) { c = path.corners; k = 1; }
                }
                Vector3 aim = c != null && k < c.Length ? c[k] : to;
                Vector3 d = Flat(aim - pl.transform.position);
                if (d.magnitude < 0.35f)
                {
                    if (c != null && k < c.Length - 1) { k++; continue; }
                    break;
                }
                pl.VirtualMove = new Vector2(d.x, d.z).normalized;
                yield return 0.05f;
            }
            pl.VirtualMove = Vector2.zero;
        }

        /// <summary>1번: 첫째 밤 시작 자리에서 등 돌린 초소 경비 뒤로 앉아 걸어가 2.8m에서 E</summary>
        public static IEnumerable<float> FixFirstKill()
        {
            foreach (var x in Night(1, "1번 첫 암살: 시작 자리에서 등 돌린 초소 경비 뒤로 앉아 걸어가 2.5~2.75m에서 E")) yield return x;
            yield return 1f;
            var g = G("Guard_Vault"); if (g == null) { L("★ 초소 경비 없음"); yield break; }
            Vector3 s = pl.transform.position;
            L($"초소 경비 {At(g)} [{g.callSign}] 방향 {g.transform.eulerAngles.y:0} 초소 {g.stationary} 시작 자리 {F(s)}에서 {Flat(g.transform.position - s).magnitude:0.0}m, 경비 정면과 시작 자리 쪽 사이 {Vector3.Angle(g.transform.forward, Flat(s - g.transform.position)):0}도(100도 넘으면 등 뒤)");
            var tools = pl.GetComponent<PlayerTools>();
            Vector3 behind = g.transform.position - Flat(g.transform.forward).normalized * 2.4f;
            float firstMark = -1f; string firstHead = ""; bool alerted = false; float t0 = Time.time;
            foreach (var x in WalkTo(behind, true, 40f, () =>
            {
                if (tools.TakedownTarget == g && firstMark < 0f) { firstMark = Flat(pl.transform.position - g.transform.position).magnitude; firstHead = Head(g); }
                if (tools.TakedownTarget == g && Flat(pl.transform.position - g.transform.position).magnitude < 2.75f) return true; // 2.5~3m에서 E
                if (Alerts() > 0) { alerted = true; return true; }
                return false;
            })) yield return x;
            yield return 0.2f;
            float dist = Flat(pl.transform.position - g.transform.position).magnitude;
            L($"뒤에 섬({Time.time - t0:0.0}초 걸음): 거리 {dist:0.00}m, 암살 대상 {(tools.TakedownTarget == g ? "이 경비" : tools.TakedownTarget != null ? tools.TakedownTarget.name : "없음")}, 처음 [E]가 뜬 거리 {firstMark:0.00}m(그때 머리 위 「{firstHead}」), 지금 머리 위 「{Head(g)}」, 화면 안내 「{tools.Prompt}」, 들킴 {alerted}, 의심 {g.Suspicion:0.00}, 경비 정면과 나 사이 {Vector3.Angle(g.transform.forward, Flat(pl.transform.position - g.transform.position)):0}도");
            bool ok = tools.TryTakedown();
            yield return 3f;
            L($"E 누름: 시작 {ok}, 3초 뒤 경비 죽음 {g.IsDead}, 주인공-경비 {Flat(pl.transform.position - g.transform.position).magnitude:0.00}m, 경보 경비 {Alerts()}명");
        }

        /// <summary>2번: 앉아 걷기 실측(조사 시험과 같은 자리) + 3번: 정면 d m에서 0→100% 시간, 화면 밖 경비 방향 표시</summary>
        public static IEnumerable<float> FixDetect()
        {
            foreach (float d in new[] { 2f, 3.5f, 5f, 7f })
            {
                foreach (var x in Night(1, $"3번 발각 전 경고: 초소 경비 정면 {d}m에 서기(카메라는 경비 반대쪽을 봄 → 경비는 화면 밖)")) yield return x;
                yield return 1f;
                var g = G("Guard_Vault"); if (g == null) { L("★ 초소 경비 없음"); yield break; }
                Vector3 p = g.transform.position + Flat(g.transform.forward).normalized * d;
                Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(Flat(p - g.transform.position));
                var tc = Tc(); if (tc != null) { tc.SetAngles(Quaternion.LookRotation(Flat(p - g.transform.position)).eulerAngles.y, 12f); tc.SnapBehindPlayer(); }
                float a = Time.time, seen = -1f, ind = -1f, full = -1f, s25 = -1f;
                while (Time.time - a < 8f)
                {
                    float t = Time.time - a;
                    if (seen < 0f && g.CanSeePlayer) seen = t;
                    if (ind < 0f && ActiveIndicators() > 0) ind = t;
                    if (s25 < 0f && g.Suspicion >= 0.25f) s25 = t;
                    if (g.State == GuardState.Alert) { full = t; break; }
                    yield return 0.02f;
                }
                L(FormattableString.Invariant($"정면 {d}m: 처음 봄 {seen:0.00}초, 화면 가장자리 표시 {ind:0.00}초, 의심 25% {s25:0.00}초, 경보(100%) {full:0.00}초 → 봄부터 100%까지 {(full >= 0f && seen >= 0f ? full - seen : -1f):0.00}초 (3m 밖 목표 ≥ 1.5초)"));
            }
        }

        /// <summary>4번: 같은 밤에 두 번 쓰러져 다시 해도 배운 것(순찰 강화 · 경로 감시)이 쌓이지 않는가 + 첫째 밤에서 넘어가는 것은 한 가지까지</summary>
        public static IEnumerable<float> FixLearn()
        {
            string State()
            {
                float heat = 0f; foreach (var kv in PlayerBehaviorLog.Heat) heat += kv.Value;
                int boosted = 0; foreach (var g in GuardAI.All) if (g != null && g.pointWaitScale != null) boosted++;
                return FormattableString.Invariant($"머문 시간 합 {heat:0}초, 경로 감시 {PlayerBehaviorLog.Applied.Count}곳, 순찰 강화 경비 {boosted}명, 배운 것 기록 {PlayerBehaviorLog.History.Count}줄, 시도 {PlayerBehaviorLog.Attempts}, 상한 {(PlayerBehaviorLog.LearnCap == int.MaxValue ? "없음" : PlayerBehaviorLog.LearnCap.ToString())}");
            }
            void Soak() { foreach (var g in GuardAI.All) if (g != null && g.patrolPoints != null) foreach (var p in g.patrolPoints) if (p != null) { var c = PlayerBehaviorLog.Cell(p.position); PlayerBehaviorLog.Heat.TryGetValue(c, out float h); PlayerBehaviorLog.Heat[c] = h + 30f; } }
            foreach (var x in Night(1, "4번: 첫째 밤 시작 → 경비 순찰점마다 30초 머문 것처럼 기록 → 붙잡힘 → 다시(두 번)")) yield return x;
            yield return 1f; L("첫 시작: " + State());
            for (int i = 1; i <= 2; i++)
            {
                Soak(); L($"{i}번째 판 끝 직전: " + State());
                Gm.PlayerCaught(G("Guard_West")); yield return 0.5f;
                foreach (var x in Again($"{i}번째 실패 뒤 다시", false)) yield return x;
                yield return 1.2f; L($"{i}번째 다시 시작 뒤: " + State());
            }
            L("-- 첫째 밤을 깨고 다음 밤으로 넘긴 것으로(CarryToNextNight(1)) 한 뒤, 순찰점마다 머문 기록을 넣고 순찰 강화를 다시 건다");
            Soak(); PlayerBehaviorLog.CarryToNextNight(1);
            foreach (var g in GuardAI.All) if (g != null) g.pointWaitScale = null;
            GuardDirector.Instance.ApplyHeatWeights(); L("상한 1: " + State());
            PlayerBehaviorLog.LearnCap = int.MaxValue; foreach (var g in GuardAI.All) if (g != null) g.pointWaitScale = null;
            GuardDirector.Instance.ApplyHeatWeights(); L("(비교) 상한 없음: " + State());
        }

        /// <summary>5 · 6 · 7번: 일반 · 방호복 경비를 몇 번 베면 비틀거리며 숨통 끊기가 뜨는가, 베기 내딛기 거리, 주인공이 몇 대 버티는가, 쓰러짐 동작 뒤 결과 화면까지</summary>
        public static IEnumerable<float> FixCombat()
        {
            Fight = true;
            foreach (var x in Night(1, "5 · 6번 전투: 경비 앞 2.9m에서 좌클릭을 거듭 눌러 비틀거릴 때까지")) yield return x;
            yield return 1f;
            var pc = PlayerCombat.Instance; var tools = pl.GetComponent<PlayerTools>(); var S = CombatSettings.Current;
            L($"설정: 주인공 체력 {S.playerHealth:0} / 경비 한 대 {S.guardDamage:0} → {Mathf.CeilToInt(S.playerHealth / S.guardDamage)}대, 비틀거림까지 일반 {S.breakHitsNormal} · 방호복 {S.breakHitsArmored}번, 타격 멈춤 {S.hitStopLight:0.00}/{S.hitStopHeavy:0.00}/{S.hitStopKnockout:0.00}초, 화면 흔들림 {S.shakeHit:0.00}");
            var picks = new List<GuardAI>(); GuardAI armored = null, normal = null;
            foreach (var g in GuardAI.All) { if (g == null || g.Combat == null) continue; if (g.Combat.Armored && armored == null && g.name != "Guard_Vault") armored = g; if (!g.Combat.Armored && normal == null) normal = g; }
            if (normal != null) picks.Add(normal); if (armored != null) picks.Add(armored);
            foreach (var g in picks)
            {
                Vector3 gp = g.transform.position, f = Flat(g.transform.forward).normalized;
                Vector3 p = gp + f * 2.9f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f);
                g.JoinCombat(pl.transform.position); yield return 0.05f;
                int presses = 0, breakAt = -1; float firstLunge = -1f, d0 = Flat(g.transform.position - pl.transform.position).magnitude, d1 = -1f;
                string row = "";
                while (presses < 9 && !g.IsKnockedOut)
                {
                    pc.VirtualAttack = true; presses++;
                    yield return 0.5f;
                    if (presses == 1) { firstLunge = pc.LastLunge; d1 = Flat(g.transform.position - pl.transform.position).magnitude; }
                    row += $" {presses}타:자세 {g.Combat.BreakHits}/{g.Combat.HitsToBreak} 체력 {g.Combat.Health:0}{(g.Combat.Broken ? " 비틀" : "")}";
                    if (g.Combat.Broken) { breakAt = presses; break; }
                }
                yield return 0.1f;
                L(FormattableString.Invariant($"{g.name} 방호복 {g.Combat.Armored}: 처음 거리 {d0:0.00}m → 1타 뒤 {d1:0.00}m(내딛기 {firstLunge:0.00}m), 비틀거림 {breakAt}타째, 숨통 끊기 대상 {(pc.FinisherTarget == g.Combat)}, 머리 위 「{Head(g)}」, 화면 안내 「{tools.Prompt}」 |{row}"));
                pc.VirtualFinisher = true; yield return 3f;
                L($"  E(숨통 끊기) 뒤: 죽음 {g.IsDead}, 주인공 체력 {pc.Health:0}");
                yield return 2f;
            }
            foreach (var x in Night(1, "5 · 7번: 주인공이 가만히 맞기만 하면 몇 대에 쓰러지고, 쓰러짐 동작 뒤 몇 초에 결과 화면인가")) yield return x;
            yield return 1f;
            pc = PlayerCombat.Instance;
            var gg = G("Guard_Center") ?? G("Guard_West");
            { Vector3 gp = gg.transform.position, f = Flat(gg.transform.forward).normalized; Vector3 p = gp + f * 1.4f; Put(p.x, p.z, false); }
            gg.JoinCombat(pl.transform.position);
            float t1 = Time.time; int lastHits = 0; string hits = "";
            while (pc.Health > 0f && Time.time - t1 < 40f) { if (pc.HitsTaken != lastHits) { lastHits = pc.HitsTaken; hits += $" {lastHits}대:{pc.Health:0}"; } yield return 0.05f; }
            if (pc.HitsTaken != lastHits) hits += $" {pc.HitsTaken}대:{pc.Health:0}";
            L($"맞은 기록:{hits} → 쓰러질 때까지 {pc.HitsTaken}대, 실패 사유 「{Gm.LostReason}」");
            var an = pl.GetComponentInChildren<Animator>(); var hips = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
            float lostReal = Gm.LostAt; string hy = "";
            float r0 = Time.realtimeSinceStartup;
            for (int i = 0; i < 6; i++) { yield return 0.5f; hy += FormattableString.Invariant($" {0.5f * (i + 1):0.0}초:{(hips != null ? hips.position.y - pl.transform.position.y : -1f):0.00}m{(Gm.Flow == GameManager.FlowState.Result ? "(결과)" : "")}"); }
            L($"쓰러짐: 클립 사용 {PlayerFall.LastUsedClip}, 동작 {PlayerFall.LastDuration:0.00}초 → 결과 화면까지 {Gm.FallSeconds + 1f:0.00}초(설정), 골반 높이(발 기준):{hy}, 결과 화면 버튼 「{ResultButton()}」");
            Fight = false;
        }
        /// <summary>2026-12-25 Fable 2차 「먼저 확인」: 사람 속도(0.3 · 0.4 · 0.5초 간격) 좌클릭 9번 — 베기가 시작됐나, 버려졌나, 닿을 경비가 없었나, 헛쳤나, 맞았나</summary>
        public static IEnumerable<float> FixSlash()
        {
            Fight = true;
            foreach (float gap in new[] { 0.3f, 0.4f, 0.5f })
            {
                foreach (var x in Night(1, $"베기 실측: 일반 경비 앞 2.0m, 좌클릭 {gap:0.0}초 간격 9번(경비도 반격)")) yield return x;
                yield return 1f;
                var pc = PlayerCombat.Instance; GuardAI g = null;
                foreach (var o in GuardAI.All) if (o != null && o.Combat != null && !o.Combat.Armored && o.name != "Guard_Vault") { g = o; break; }
                if (g == null) { L("★ 일반 경비 없음"); continue; }
                Vector3 gp = g.transform.position, f = Flat(g.transform.forward).normalized, p = gp + f * 2.0f;
                Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f);
                g.JoinCombat(pl.transform.position); yield return 0.3f;
                int p0 = pc.Presses, s0 = pc.Started, i0 = pc.Ignored, n0 = pc.NoTarget, w0 = pc.Whiffs, l0 = pc.Landed; float h0 = g.Combat.Health; string row = ""; float t0 = Time.time;
                for (int k = 1; k <= 9 && !g.IsKnockedOut; k++)
                {
                    int s1 = pc.Started, i1 = pc.Ignored, n1 = pc.NoTarget, w1 = pc.Whiffs, l1 = pc.Landed;
                    pc.VirtualAttack = true; yield return gap;
                    string what = pc.Landed > l1 ? "맞음" : pc.Whiffs > w1 ? FormattableString.Invariant($"헛침(손목 {pc.LastPunchGap:0.00}m)") : pc.NoTarget > n1 ? "대상없음(" + pc.LastMissInfo + ")" : pc.Ignored > i1 ? "버려짐" : pc.Started > s1 ? "시작(판정 전)" : "?";
                    row += FormattableString.Invariant($"\n      {k}번 {Time.time - t0:0.00}초: {what}, 타 {pc.ComboIndex + 1}, 거리 {Flat(g.transform.position - pl.transform.position).magnitude:0.00}m, 경비 체력 {g.Combat.Health:0}, 자세 {g.Combat.BreakHits}/{g.Combat.HitsToBreak}{(g.Combat.Broken ? " 무너짐" : "")}{(g.IsKnockedOut ? " 쓰러짐" : "")}, 주인공 체력 {pc.Health:0}");
                }
                yield return 1f;
                L($"{gap:0.0}초 간격: 누름 {pc.Presses - p0}, 베기 시작 {pc.Started - s0}, 버려짐 {pc.Ignored - i0}, 대상 없음 {pc.NoTarget - n0}, 헛침 {pc.Whiffs - w0}, 맞음 {pc.Landed - l0}, 경비 체력 {h0:0} → {g.Combat.Health:0}, 쓰러짐 {g.IsKnockedOut}{row}");
            }
            Fight = false;
        }

        static GuardAI Normal() { foreach (var o in GuardAI.All) if (o != null && o.Combat != null && !o.Combat.Armored && o.name != "Guard_Vault") return o; return null; }
        static string CamInfo(GuardAI g)
        {
            var cam = Camera.main; if (cam == null || g == null) return "카메라 없음";
            Vector3 head = pl.transform.position + Vector3.up * 1.4f, vp = cam.WorldToViewportPoint(head), gv = cam.WorldToViewportPoint(g.transform.position + Vector3.up * 1.4f);
            Vector3 toG = Flat(g.transform.position - pl.transform.position).normalized, toC = Flat(cam.transform.position - pl.transform.position);
            float behind = Vector3.Angle(toG, toC.normalized); // 180 = 주인공 바로 뒤
            return FormattableString.Invariant($"카메라-주인공 {Vector3.Distance(cam.transform.position, head):0.00}m(수평 {toC.magnitude:0.00}m) 높이 {cam.transform.position.y - pl.transform.position.y:0.00}m, 경비 쪽에서 돈 각 {behind:0}°(180 = 바로 뒤), 주인공 화면 ({vp.x:0.00},{vp.y:0.00}), 경비 화면 ({gv.x:0.00},{gv.y:0.00}) 앞 {gv.z > 0f}, 전투 화면 섞임 {Tc().CombatWeight:0.00}");
        }

        /// <summary>2026-12-25 Fable 2차 1 · 2 · 3 · 4 · 5번 확인: 쳐내기(제때 · 일찍 · 막기만), 처형 길이 · 무적, 두 명 공격 간격, 카메라</summary>
        public static IEnumerable<float> FixCombat2()
        {
            Fight = true; var S = CombatSettings.Current;
            // ---- 쳐내기 제때 ----
            foreach (var x in Night(1, "쳐내기 제때: 예고 동작의 타격 0.25초 전에 우클릭 → 비틀 · E 처형(처형 중 무적)")) yield return x;
            yield return 1f;
            var pc = PlayerCombat.Instance; var tools = pl.GetComponent<PlayerTools>(); var g = Normal();
            L(FormattableString.Invariant($"설정: 신호 {S.parrySignalLead:0.00}초 전, 판정 창 {S.parryWindow:0.00}초, 성공 멈춤 {S.hitStopParry:0.00} + {S.parrySlowScale:0.0}배속 {S.parrySlowSeconds:0.00}초, 비틀 {S.parryStagger:0.0}초, 처형 거리 {S.finisherRange:0.0}m, 일찍 누름 잠김 {S.parryEarlyLock:0.0}초, 막기만 {S.blockBreakHits}대 → {S.blockBreakSeconds:0.0}초 무방비, 경비 공격 간격 {S.guardAttackInterval:0.0}"));
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.3f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            g.JoinCombat(pl.transform.position);
            float t0 = Time.time, sig = -1f, wstart = -1f; int fl0 = SlashFx.Flashes;
            while (Time.time - t0 < 8f && !(g.Combat.WindingUp && g.Combat.WindupLeft <= 0.25f)) { if (wstart < 0f && g.Combat.WindingUp) wstart = Time.time; if (sig < 0f && g.Combat.ParrySignal) sig = Time.time; yield return 0.01f; }
            float leftAt = g.Combat.WindupLeft; int hits0 = pc.HitsTaken; float hp0 = pc.Health;
            pc.VirtualBlock = true; yield return 0.05f; pc.VirtualBlock = false;
            float st0 = Time.time, stag = 0f; bool fin = false; float finD = -1f;
            while (Time.time - st0 < 3f) { if (g.Combat.Staggered) stag = Time.time - st0; if (pc.FinisherTarget == g.Combat && !fin) { fin = true; finD = Flat(g.transform.position - pl.transform.position).magnitude; } yield return 0.02f; if (!g.Combat.Staggered && stag > 0f) break; }
            L(FormattableString.Invariant($"제때: 예고 시작→신호 {(sig - wstart):0.00}초(타격 {S.guardWindup - (sig - wstart):0.00}초 전), 번쩍 {SlashFx.Flashes - fl0}번, 누른 때 타격까지 {leftAt:0.00}초, 쳐냄 {GuardCombat.ParryCount}번, 비틀 {stag:0.00}초, 그동안 E 대상 {fin}(거리 {finD:0.00}m), 맞음 {pc.HitsTaken - hits0}, 체력 {hp0:0} → {pc.Health:0}"));
            // 처형: 다시 쳐내고 바로 E, 길이 · 그동안 맞는지
            t0 = Time.time; while (Time.time - t0 < 8f && !(g.Combat.WindingUp && g.Combat.WindupLeft <= 0.25f)) yield return 0.01f;
            pc.VirtualBlock = true; yield return 0.05f; pc.VirtualBlock = false; yield return 0.15f;
            { var g2 = Normal() == g ? null : Normal(); }
            float e0 = Time.time, eEnd = -1f; float hpE = pc.Health; pc.VirtualFinisher = true; yield return 0.05f; bool started = tools.InTakedown;
            while (Time.time - e0 < 4f) { if (!tools.InTakedown) { eEnd = Time.time - e0; break; } yield return 0.02f; }
            L(FormattableString.Invariant($"E 처형: 시작 {started}, 길이 {eEnd:0.00}초(게임 시간, 느린 화면 포함), 경비 죽음 {g.IsDead}, 그동안 체력 {hpE:0} → {pc.Health:0}"));

            // ---- 일찍 누름 ----
            foreach (var x in Night(1, "쳐내기 일찍: 타격 0.5초 전에 우클릭 → 0.2초 뒤(판정 창 안) 다시 우클릭")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance; g = Normal();
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.3f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            g.JoinCombat(pl.transform.position); int pc0 = GuardCombat.ParryCount;
            t0 = Time.time; while (Time.time - t0 < 8f && !(g.Combat.WindingUp && g.Combat.WindupLeft <= 0.5f)) yield return 0.01f;
            pc.VirtualBlock = true; yield return 0.04f; pc.VirtualBlock = false; yield return 0.16f;
            float l2 = g.Combat.WindupLeft; pc.VirtualBlock = true; yield return 0.04f; pc.VirtualBlock = false; yield return 0.5f;
            L(FormattableString.Invariant($"일찍: 일찍 누름 기록 {pc.EarlyParries}, 두 번째 누름 때 타격까지 {l2:0.00}초, 쳐냄 {GuardCombat.ParryCount - pc0}번(0이어야), 맞음 {pc.HitsTaken}"));
            // ---- 막기만 ----
            foreach (var x in Night(1, "막기만 누르고 있기: 3대째 막기가 깨지는가")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance; g = Normal();
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.3f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            pc.VirtualBlock = true; yield return 0.1f; g.JoinCombat(pl.transform.position);
            t0 = Time.time; string bh = ""; int hb = 0;
            while (Time.time - t0 < 14f && pc.BlockBreaks == 0) { if (pc.HitsTaken != hb) { hb = pc.HitsTaken; bh += FormattableString.Invariant($" {Time.time - t0:0.0}초:{hb}대 체력{pc.Health:0}"); } pc.VirtualBlock = true; yield return 0.02f; }
            float bb = Time.time; bool brokenSeen = pc.BlockBroken, blockingWhile = pc.Blocking; yield return 0.5f; bool stillBroken = pc.BlockBroken; yield return 0.6f;
            pc.VirtualBlock = false;
            L(FormattableString.Invariant($"막기만:{bh} → 깨짐 {pc.BlockBreaks}번, 깨진 순간 무방비 {brokenSeen}(막기 {blockingWhile}), 0.5초 뒤 {stillBroken}, 1.1초 뒤 {pc.BlockBroken}"));

            // ---- 베기 3대 → 비틀 → E / 4대 ----
            foreach (var x in Night(1, "베기만: 0.4초 간격으로 눌러 3대째 비틀거림 · [E], 비틀 중 한 대 더면 기절")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance; g = Normal();
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.8f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            g.JoinCombat(pl.transform.position); yield return 0.2f;
            string row = ""; int l0 = pc.Landed, sp0 = SlashFx.SparkBursts; float sb0 = g.Combat.SteppedBack; int trail = 0;
            for (int k = 1; k <= 6 && !g.IsKnockedOut; k++)
            {
                int ll = pc.Landed; float sbk = g.Combat.SteppedBack; pc.VirtualAttack = true;
                float a = Time.time, stg = 0f; while (Time.time - a < 0.4f) { if (SlashFx.TrailOn) trail = Mathf.Max(trail, SlashFx.TrailPoints); if (g.Combat.Staggered) stg += 0.01f; yield return 0.01f; }
                row += FormattableString.Invariant($" {k}번:{(pc.Landed > ll ? "맞음" : "-")} 밀림 {g.Combat.SteppedBack - sbk:0.00}m 비틀 {(g.Combat.Staggered ? "중" : "-")} 체력 {g.Combat.Health01 * 100f:0}%{(g.Combat.Broken ? " [E]" : "")}{(pc.FinisherTarget == g.Combat ? "대상" : "")}{(g.IsKnockedOut ? " 기절" : "")}");
            }
            L($"베기:{row} | 맞음 {pc.Landed - l0}, 불꽃 {SlashFx.SparkBursts - sp0}번, 칼 궤적 점 최대 {trail}, 밀린 합 {g.Combat.SteppedBack - sb0:0.00}m, 머리 위 「{Head(g)}」");

            // ---- 두 명 · 카메라 · 구르기 ----
            foreach (var x in Night(1, "경비 두 명: 가만히 맞으며 타격 시각 · 누가 쳤나, 카메라 자리, 구르기 뒤 화면")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance;
            GuardAI a1 = G("Guard_Center") ?? Normal(), a2 = null; foreach (var o in GuardAI.All) if (o != null && o != a1 && o.Combat != null && o.name != "Guard_Vault") { a2 = o; break; }
            Vector3 c0 = a1.transform.position + Flat(a1.transform.forward).normalized * 1.4f; Put(c0.x, c0.z, false);
            { var cc = a2.GetComponent<UnityEngine.AI.NavMeshAgent>(); Vector3 q = c0 + Vector3.right * 1.4f; if (cc != null) cc.Warp(q); else a2.transform.position = q; }
            a1.JoinCombat(pl.transform.position); a2.JoinCombat(pl.transform.position);
            yield return 1.5f; L("서서 1.5초: " + CamInfo(a1));
            t0 = Time.time; string hr = ""; int hc = pc.HitsTaken; float last = -1f, minGap = 99f;
            while (Time.time - t0 < 9f && pc.Health > 0f) { if (pc.HitsTaken != hc) { hc = pc.HitsTaken; float now = Time.time - t0; if (last >= 0f) minGap = Mathf.Min(minGap, now - last); last = now; var s = GuardCombat.LastStriker; hr += FormattableString.Invariant($" {now:0.00}초:{(s != null ? s.name : "?")}"); } yield return 0.02f; }
            L(FormattableString.Invariant($"맞은 시각:{hr} → 가장 짧은 간격 {minGap:0.00}초, 체력 {pc.Health:0}"));
            if (pc.Health > 0f)
            {
                pl.VirtualMoveIsWorld = true; pl.VirtualMove = new Vector2(1f, 0f); pc.VirtualDodge = true; yield return 0.1f; pl.VirtualMove = Vector2.zero; yield return 0.7f;
                L("구르기 0.8초 뒤: " + CamInfo(a1));
            }
            Fight = false;
        }

        static object Priv(object o, string f) { var fi = o?.GetType().GetField(f, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance); return fi?.GetValue(o); }
        static string StatusLine() { var t = Priv(GameUI.Instance, "statusText") as UnityEngine.UI.Text; return t != null ? System.Text.RegularExpressions.Regex.Replace(t.text, "<[^>]+>", "").Replace("\n", " / ") : "?"; }
        static float HeadY(Component c) { var a = c.GetComponentInChildren<Animator>(); var h = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null; return h != null ? h.position.y - c.transform.position.y : -1f; }
        static string Vp(Vector3 w) { var v = Camera.main.WorldToViewportPoint(w); return FormattableString.Invariant($"({v.x:0.00},{v.y:0.00}{(v.z < 0f ? " 뒤" : "")})"); }

        /// <summary>2026-12-25 Fable 2차 나머지: 막기 깨짐 · 구르기 화면 · 암살 상태 글 · 키 · 시체 글 · 숨긴 몸 · Tab 멈춤 · 소음 원 · 속도 · 엄폐물 · 안내 글 자리 · 목표 표시 · 피</summary>
        public static IEnumerable<float> FixRest()
        {
            Fight = true; var S = CombatSettings.Current;
            // ---- 막기만(맞은 종류 기록) ----
            foreach (var x in Night(1, "막기만 다시: 맞을 때마다 종류(막음/못 막음 · 누가) 기록")) yield return x;
            yield return 1f; var pc = PlayerCombat.Instance; var g = Normal();
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.3f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            pc.VirtualBlock = true; yield return 0.1f; g.JoinCombat(pl.transform.position);
            float t0 = Time.time; string bh = ""; int hb = pc.HitsTaken;
            while (Time.time - t0 < 14f && pc.BlockBreaks == 0) { if (pc.HitsTaken != hb) { hb = pc.HitsTaken; bh += FormattableString.Invariant($" {Time.time - t0:0.0}초:{hb}대 체력{pc.Health:0} {pc.LastHitKind}"); } pc.VirtualBlock = true; yield return 0.02f; }
            if (pc.HitsTaken != hb) bh += FormattableString.Invariant($" {Time.time - t0:0.0}초:{pc.HitsTaken}대 체력{pc.Health:0} {pc.LastHitKind}(이 타에 깨짐)");
            bool brokenSeen = pc.BlockBroken; yield return 0.5f; bool still = pc.BlockBroken; yield return 0.6f; pc.VirtualBlock = false;
            L(FormattableString.Invariant($"막기만(설정 {S.blockBreakHits}대):{bh} → 깨짐 {pc.BlockBreaks}번, 깨진 순간 무방비 {brokenSeen}, 0.5초 뒤 {still}, 1.1초 뒤 {pc.BlockBroken}"));

            // ---- 구르기 뒤 화면 ----
            foreach (var x in Night(1, "구르기 뒤 화면: 경비 한 명과 싸우다 옆으로 구르기(맞기 전)")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance; g = Normal();
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 2.2f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            g.JoinCombat(pl.transform.position); yield return 1.2f;
            L("구르기 전: " + CamInfo(g) + $", 주인공 체력 {pc.Health:0}");
            foreach (var dir in new[] { new Vector2(1f, 0f), new Vector2(-1f, 0f) })
            {
                Vector3 side = Vector3.Cross(Vector3.up, Flat(g.transform.position - pl.transform.position).normalized) * dir.x;
                pl.VirtualMove = new Vector2(side.x, side.z); pc.VirtualDodge = true; yield return 0.1f; pl.VirtualMove = Vector2.zero;
                yield return 0.3f; L("  구르기 0.4초 뒤: " + CamInfo(g));
                yield return 0.5f; L("  구르기 0.9초 뒤: " + CamInfo(g) + $", 주인공 체력 {pc.Health:0}");
                yield return 0.8f;
            }

            // ---- 암살: 상태 글 · 카메라 · 키 · 시체 발견 글 ----
            foreach (var x in Night(1, "암살 중 상태 글 · E 직후 주인공이 화면에 보이나 · 키 비율 · 동료가 시체를 보면 남는 글")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance; var tools = pl.GetComponent<PlayerTools>();
            var v = G("Guard_Vault");
            L(FormattableString.Invariant($"키(발 → 머리뼈): 주인공 {HeadY(pl):0.00}m, {v.name} {HeadY(v):0.00}m → {HeadY(pl) / Mathf.Max(0.01f, HeadY(v)) * 100f:0}%"));
            { Vector3 b = -Flat(v.transform.forward).normalized, p = v.transform.position + b * 1.1f; Put(p.x, p.z, true); pl.transform.rotation = Quaternion.LookRotation(-b); }
            if (Tc() != null) { Tc().SetAngles(pl.transform.eulerAngles.y, 12f); Tc().SnapBehindPlayer(); }
            yield return 0.6f;
            L($"암살 전 안내 「{tools.Prompt}」, 상태 「{StatusLine()}」");
            var van = v.GetComponentInChildren<Animator>(); Transform vh = van.GetBoneTransform(HumanBodyBones.Hips), vc = van.GetBoneTransform(HumanBodyBones.UpperChest) ?? van.GetBoneTransform(HumanBodyBones.Chest);
            float hip0 = vh.position.y - v.transform.position.y; string victim = "";
            bool ok = tools.TryTakedown(); float e0 = Time.time; float r0 = Time.realtimeSinceStartup; string rows = "";
            for (int k = 0; k < 14; k++)
            {
                for (int q = 0; q < 5; q++) { yield return k == 0 ? 0.02f : 0.05f; float back = Vector3.SignedAngle(Vector3.up, vc.position - vh.position, Vector3.Cross(Vector3.up, Flat(v.transform.forward).normalized)); victim += FormattableString.Invariant($" {Time.time - e0:0.00}s 골반 {vh.position.y - v.transform.position.y:0.00}/{hip0:0.00} 젖힘 {-back:0}°;"); }
                rows += FormattableString.Invariant($"\n      {Time.time - e0:0.00}초: 암살 중 {tools.InTakedown}, 상태 「{StatusLine()}」, 소음 {pl.CurrentNoiseRadius:0.0}m, 주인공 가슴 화면 {Vp(pl.transform.position + Vector3.up * 1.1f)}, 경비 화면 {Vp(v.transform.position + Vector3.up * 1.1f)}");
                if (!tools.InTakedown && k > 1) break;
            }
            L($"암살 시작 {ok}, 길이 {Time.time - e0:0.00}초 안쪽, 경비 죽음 {v.IsDead}{rows}");
            L("경비 반응(골반 높이 · 가슴 젖힘): " + victim);
            // 시체를 다른 경비에게 보이게 한다
            var w = G("Guard_West") ?? G("Guard_Center"); int h0 = PlayerBehaviorLog.History.Count;
            { var ag = w.GetComponent<UnityEngine.AI.NavMeshAgent>(); Vector3 q = v.transform.position + new Vector3(3f, 0f, 0f); if (ag != null) ag.Warp(q); w.transform.rotation = Quaternion.LookRotation(Flat(v.transform.position - q)); }
            Put(-52f, 14f, true); yield return 4f;
            string hist = ""; for (int i = h0; i < PlayerBehaviorLog.History.Count; i++) hist += " | " + PlayerBehaviorLog.History[i];
            L($"시체 발견 뒤 기록(실패 화면 「경비가 배운 것」에 나오는 줄):{hist}");

            // ---- 덮치기 표시 ----
            foreach (var x in Night(1, "배 현문 꼭대기: 아래 경비에게 「[E] 덮치기」가 뜨나, 오르는 길 표시")) yield return x;
            yield return 1f; tools = pl.GetComponent<PlayerTools>();
            { var cc = pl.GetComponent<CharacterController>(); cc.enabled = false; pl.transform.position = NightLayout.GangwayTop + new Vector3(-0.75f, 0.05f, -2.5f); cc.enabled = true; pl.transform.rotation = Quaternion.Euler(0f, 110f, 0f); }
            yield return 1.0f;
            L(FormattableString.Invariant($"현문 위 주인공 {F(pl.transform.position)}: 공중 대상 {(tools.AirTarget != null ? tools.AirTarget.name : "없음")}, 안내 「{tools.Prompt}」"));
            { var gv = G("Guard_Vault"); if (gv != null) L(FormattableString.Invariant($"  부두 초소 경비 {F(gv.transform.position)}, 수평 {Flat(gv.transform.position - pl.transform.position).magnitude:0.00}m, 높이 차 {pl.transform.position.y - gv.transform.position.y:0.00}m")); }
            bool airOk = tools.AirTarget != null && tools.TryTakedown(); float ea = Time.time; while (airOk && Time.time - ea < 5f && tools.InTakedown) yield return 0.05f;
            int lines = 0, lamps = 0; foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>()) { if (t.name == "GangwayGuideLine") lines++; if (t.name.StartsWith("GangwayLamp")) lamps++; }
            L(FormattableString.Invariant($"현문 위: 덮치기 시작 {airOk}, 걸린 시간 {Time.time - ea:0.00}초, 경비 죽음 {(G("Guard_Vault") != null && G("Guard_Vault").IsDead)}, 주인공 착지 {F(pl.transform.position)}, 길 표시 띠 {lines} · 등 {lamps}"));

            // ---- 숨긴 몸: 컨테이너 그늘 ----
            foreach (var x in Night(1, "숨긴 몸: 컨테이너 그늘에 두면 60초 무전 확인이 실패하는가")) yield return x;
            yield return 1f; tools = pl.GetComponent<PlayerTools>(); v = G("Guard_Vault");
            { Vector3 b = -Flat(v.transform.forward).normalized, p = v.transform.position + b * 1.1f; Put(p.x, p.z, true); pl.transform.rotation = Quaternion.LookRotation(-b); }
            yield return 0.4f; tools.TryTakedown(); yield return 3f;
            { var ag = v.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null) ag.enabled = false; v.transform.position = new Vector3(-51f, 0.05f, 2.4f); }
            Put(-52f, 14f, true); yield return 1f;
            int cf0 = GuardDirector.CheckFailed, det0 = Gm.Detections; float kt = Time.time;
            L(FormattableString.Invariant($"몸 자리 {F(v.transform.position)} 밝기 {LightZone.BrightnessAt(v.transform.position + Vector3.up * 0.3f):0.00}(기준 {GuardAI.HideBrightness}), 숨김 {v.BodyHidden}, 무전 확인 지연 {GuardDirector.Instance.koCheckDelay:0}초"));
            bool any = false; while (Time.time - kt < 95f) { if (GuardDirector.CheckFailed > cf0 || v.BodyDiscovered) { any = true; break; } yield return 1f; }
            L(FormattableString.Invariant($"  {Time.time - kt:0}초: 확인 실패 {GuardDirector.CheckFailed - cf0}, 발견됨 {v.BodyDiscovered}, 발각 {Gm.Detections - det0}, 결과 {any}"));

            // ---- 숨긴 몸: 바다 ----
            foreach (var x in Night(1, "숨긴 몸: 끌어서 부두 끝 너머에 놓으면 바다에 빠지는가")) yield return x;
            yield return 1f; tools = pl.GetComponent<PlayerTools>(); v = G("Guard_Vault");
            { Vector3 b = -Flat(v.transform.forward).normalized, p = v.transform.position + b * 1.1f; Put(p.x, p.z, true); pl.transform.rotation = Quaternion.LookRotation(-b); }
            yield return 0.4f; tools.TryTakedown(); yield return 3f;
            // 몸과 주인공을 남쪽 부두 끝(x −60, z −8) 가까이로 옮겨 잡은 뒤 놓는다(끌고 가는 길은 시험하지 않는다)
            { var ag = v.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null) ag.enabled = false; v.transform.position = new Vector3(-58.6f, 0.02f, -8f); }
            Put(-57.6f, -8f, false); pl.transform.rotation = Quaternion.Euler(0f, 270f, 0f); yield return 0.5f;
            bool grab = tools.ToggleDrag(); int sunk0 = PlayerTools.Sunk;
            pl.VirtualMove = new Vector2(-1f, 0f); float dt0 = Time.time;
            while (Time.time - dt0 < 3f && pl.transform.position.x > -59.2f) yield return 0.05f;
            pl.VirtualMove = Vector2.zero; yield return 0.3f;
            Vector3 bodyAt = v.transform.position; tools.ToggleDrag(); yield return 2f;
            L(FormattableString.Invariant($"끌기 잡음 {grab}, 놓은 자리 주인공 {F(pl.transform.position)} 몸 {F(bodyAt)} → 빠짐 {PlayerTools.Sunk - sunk0}, 몸 높이 {v.transform.position.y:0.00}, 숨김 {v.BodyHidden}"));

            // ---- Tab 멈춤 ----
            foreach (var x in Night(1, "Tab 위에서 보기: 게임 시간이 멈추는가, 끄면 다시 가는가")) yield return x;
            yield return 1f; var gw = G("Guard_West"); Vector3 gp0 = gw.transform.position; float tt = Time.time;
            Tc().SetTopDown(true);
            for (int k = 0; k < 40; k++) yield return 0f;
            L(FormattableString.Invariant($"위에서 보기 켬 40프레임: 위에서 보기 {Tc().IsTopDown}, 시간 배율 {Time.timeScale:0.00}, 멈춤 표시 {ActionDirector.MapPaused}, 게임 시간 흐름 {Time.time - tt:0.00}초, 경비 움직임 {Vector3.Distance(gp0, gw.transform.position):0.00}m"));
            Tc().SetTopDown(false); gp0 = gw.transform.position; tt = Time.time;
            yield return 2f;
            L(FormattableString.Invariant($"끈 뒤 2초: 시간 배율 {Time.timeScale:0.00}, 경비 움직임 {Vector3.Distance(gp0, gw.transform.position):0.00}m"));

            // ---- 소음 원 ----
            foreach (var x in Night(1, "소음 원: 주인공 발소리 3m 원이 경비 몸에 닿으면 듣는가(등 뒤 3.2m · 3.6m)")) yield return x;
            yield return 1f; v = G("Guard_Vault");
            foreach (float d in new[] { 3.6f, 3.2f })
            {
                var st0 = v.State; int hs0 = GuardAI.HeardSteps;
                Vector3 b = -Flat(v.transform.forward).normalized, p = v.transform.position + b * d; Put(p.x, p.z, false); yield return 0.3f;
                NoiseSystem.Emit(pl.transform.position, 3f, pl.gameObject); yield return 0.5f;
                L(FormattableString.Invariant($"  등 뒤 {d:0.0}m에서 3m 발소리: 들음 {GuardAI.HeardSteps - hs0}, 상태 {st0} → {v.State}, 의심 {v.Suspicion:0.00}"));
            }

            // ---- 속도 · 엄폐물 · 안내 글 자리 ----
            foreach (var x in Night(1, "속도: 순찰 속도 상한 · 앉아 걷기 실측, 출입문 엄폐물, 안내 글 자리, Shift 상태 글")) yield return x;
            yield return 1f; string sp = "";
            foreach (var o in GuardAI.All) if (o != null) sp += FormattableString.Invariant($" {o.name} {o.patrolSpeed:0.00}");
            L("순찰 속도 설정:" + sp);
            Put(-55f, 12f, true); pl.transform.rotation = Quaternion.Euler(0f, 180f, 0f); yield return 0.5f;
            Vector3 c0 = pl.transform.position; pl.VirtualMove = new Vector2(0f, -1f); yield return 1f; Vector3 c1 = pl.transform.position; yield return 2f; Vector3 c2 = pl.transform.position; pl.VirtualMove = Vector2.zero;
            float cs = Flat(c2 - c1).magnitude / 2f;
            L(FormattableString.Invariant($"앉아 걷기 실측 {cs:0.00}m/s(설정 {pl.crouchSpeed:0.00}) → 순찰 상한 {GuardAI.PatrolSpeedMax:0.00}의 {cs / GuardAI.PatrolSpeedMax * 100f:0}%"));
            Put(-55f, 12f, false); pl.VirtualRun = true; pl.VirtualMove = new Vector2(0f, -1f); yield return 0.8f;
            L($"Shift + 이동 중 상태 「{StatusLine()}」, 달리기 {pl.IsRunning}"); pl.VirtualRun = false; pl.VirtualMove = Vector2.zero; yield return 0.5f;
            string cov = ""; foreach (var go in UnityEngine.Object.FindObjectsByType<Transform>()) if (go.name.EndsWith("_GateCover")) { var r = go.GetComponentInChildren<Renderer>(); cov += FormattableString.Invariant($" {F(go.position)} 높이 {(r != null ? r.bounds.size.y : -1f):0.00}m 넓이 {(r != null ? r.bounds.size.x : -1f):0.0}×{(r != null ? r.bounds.size.z : -1f):0.0}"); }
            L($"출입문 엄폐물 {NightLayout.CoverPlaced}개(누적):{cov}");
            { var pt = Priv(GameUI.Instance, "promptText") as UnityEngine.UI.Text; var gl = Priv(GameUI.Instance, "gaugeLabel") as UnityEngine.UI.Text; if (pt != null) L(FormattableString.Invariant($"안내 글 자리: 기준 {pt.rectTransform.anchorMin} 위치 {pt.rectTransform.anchoredPosition} 크기 {pt.fontSize}, 탐지 글 위치 {(gl != null ? gl.rectTransform.anchoredPosition : Vector2.zero)}")); }
            // 경비 순찰 30초: 엄폐물에 막혀 멈추지 않나
            var gc = G("Guard_Center"); var gw2 = G("Guard_West"); Vector3 a0 = gc.transform.position, b0 = gw2.transform.position; float moved1 = 0f, moved2 = 0f;
            for (int k = 0; k < 30; k++) { Vector3 a = gc.transform.position, b = gw2.transform.position; yield return 1f; moved1 += Flat(gc.transform.position - a).magnitude; moved2 += Flat(gw2.transform.position - b).magnitude; }
            L(FormattableString.Invariant($"30초 순찰 이동: Guard_Center {moved1:0.0}m, Guard_West {moved2:0.0}m"));

            // ---- 전투 중 목표 표시 · 피 ----
            foreach (var x in Night(1, "전투 중 목표 표시 숨김 · 베면 바닥 얼룩과 옷 얼룩이 생기나")) yield return x;
            yield return 1f; pc = PlayerCombat.Instance; g = Normal();
            var mg = Priv(GameUI.Instance, "goalMarkerGroup") as CanvasGroup; float mBefore = mg != null ? mg.alpha : -1f;
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.8f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            g.JoinCombat(pl.transform.position); yield return 0.6f;
            int fs0 = BloodFx.FloorStains, cl0 = BloodFx.ClothStains;
            for (int k = 0; k < 3 && !g.IsKnockedOut; k++) { pc.VirtualAttack = true; yield return 0.4f; }
            yield return 1.5f;
            L(FormattableString.Invariant($"목표 표시 투명도: 전투 전 {mBefore:0.00} → 전투 중 {(mg != null ? mg.alpha : -1f):0.00}(전투 {pc.InCombat}), 바닥 얼룩 +{BloodFx.FloorStains - fs0}, 옷 얼룩 +{BloodFx.ClothStains - cl0}"));
            Fight = false;
        }

        static float Twist(Transform a, Transform b) { if (a == null || b == null) return -1f; return Vector3.Angle(Vector3.ProjectOnPlane(a.forward, b.up), b.forward); }
        /// <summary>2026-12-25 Fable 2차 버그 「쓰러질 때 주인공 얼굴 · 팔이 뒤틀림」: 쓰러지는 동안 목(머리 대 가슴) · 팔꿈치 · 위팔 비틀림, 켜져 있는 뼈 손대는 장치</summary>
        public static IEnumerable<float> FixFall()
        {
            Fight = true;
            foreach (var x in Night(1, "주인공 쓰러짐: 0.1초마다 목 비틀림 · 팔꿈치 · 위팔 비틀림")) yield return x;
            yield return 1f; var pc = PlayerCombat.Instance; var g = Normal();
            { Vector3 f = Flat(g.transform.forward).normalized, p = g.transform.position + f * 1.4f; Put(p.x, p.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); }
            var an = pl.GetComponentInChildren<Animator>();
            Transform B(HumanBodyBones b) => an.GetBoneTransform(b);
            string Row()
            {
                Transform head = B(HumanBodyBones.Head), chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest), ua = B(HumanBodyBones.RightUpperArm), la = B(HumanBodyBones.RightLowerArm), hd = B(HumanBodyBones.RightHand), ual = B(HumanBodyBones.LeftUpperArm), lal = B(HumanBodyBones.LeftLowerArm), hdl = B(HumanBodyBones.LeftHand);
                float elR = Vector3.Angle(ua.position - la.position, hd.position - la.position), elL = Vector3.Angle(ual.position - lal.position, hdl.position - lal.position);
                Quaternion relH = Quaternion.Inverse(chest.rotation) * head.rotation; Vector3 e = relH.eulerAngles;
                return FormattableString.Invariant($"목(가슴 기준 머리 각 x{Mathf.DeltaAngle(0, e.x):0} y{Mathf.DeltaAngle(0, e.y):0} z{Mathf.DeltaAngle(0, e.z):0}) 팔꿈치 오른 {elR:0}° 왼 {elL:0}°, 아래팔 비틀림 오른 {Twist(la, ua):0}° 왼 {Twist(lal, ual):0}°, 골반 높이 {B(HumanBodyBones.Hips).position.y - pl.transform.position.y:0.00}");
            }
            L("서 있을 때: " + Row());
            g.JoinCombat(pl.transform.position);
            float t0 = Time.time; while (pc.Health > 0f && Time.time - t0 < 40f) yield return 0.02f;
            string on = ""; foreach (var b in pl.GetComponentsInChildren<Behaviour>()) if (b.isActiveAndEnabled && b.GetType().Namespace == "ShadowProtocol") on += " " + b.GetType().Name;
            L("쓰러짐 시작 때 켜진 장치:" + on);
            for (int k = 0; k < 18; k++) { yield return 0.1f; L(FormattableString.Invariant($"  {0.1f * (k + 1):0.0}초: ") + Row()); }
            Fight = false;
        }

        static string ResultButton() { foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>()) if (t.isActiveAndEnabled && t.text.Contains("체크포인트")) return t.text; return "없음"; }

        /// <summary>8번: 벽 · 컨테이너 · 배를 등졌을 때와 빈 곳에서 카메라 높이 · 내려다보는 각 · 주인공 화면 자리</summary>
        public static IEnumerable<float> FixCamera()
        {
            foreach (var x in Night(1, "8번 카메라: 빈 곳 · 컨테이너 · 벽 · 배를 등졌을 때")) yield return x;
            yield return 1f;
            var tc = Tc(); var cam = Camera.main;
            foreach (var (name, px, pz, yaw) in new[] { ("빈 부두", -55.5f, 12.5f, 180f), ("북쪽 컨테이너 벽 등짐", -50.8f, 17.2f, 180f), ("가운데 컨테이너 더미 등짐(동쪽)", -49.2f, 9f, 270f), ("배 쪽 부두 끝 등짐(서쪽)", -59.4f, -4f, 90f), ("남쪽 컨테이너 등짐", -47.7f, -17.3f, 0f) })
            {
                Put(px, pz, false); pl.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                if (tc != null) { tc.SetAngles(yaw, 12f); tc.SnapBehindPlayer(); }
                yield return 1.6f;
                Vector3 chest = pl.transform.position + Vector3.up * 1.2f, vp = cam.WorldToViewportPoint(chest);
                Vector3 rel = cam.transform.position - (pl.transform.position + Vector3.up * 1.6f);
                float down = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
                Vector3 hv = cam.WorldToViewportPoint(pl.transform.position + Vector3.up * 1.62f);
                Vector3 side = Quaternion.Inverse(cam.transform.rotation) * (cam.transform.position - (pl.transform.position + Vector3.up * 1.4f));
                L(FormattableString.Invariant($"{name} {F(pl.transform.position)}: 카메라 들림 {tc.CurrentRaise:0.00}m, 거리 {tc.CurrentDistance:0.00}m, 머리보다 {rel.y:0.00}m 위, 어깨 옆 {side.x:0.00}m, 벽 붙기 {tc.WallHug:0.00}, 내려다보는 각 {down:0}도, 주인공 가슴 화면 x {vp.x:0.00} y {vp.y:0.00} 깊이 {vp.z:0.00}, 머리 화면 x {hv.x:0.00} y {hv.y:0.00}(0.5 = 가운데, 작을수록 왼쪽)"));
            }
        }

        /// <summary>9번: 목표 표시가 길의 다음 모퉁이를 가리키는가 + Tab 위에서 보기의 내 화살표 · 화면 안 자리</summary>
        public static IEnumerable<float> FixGuide()
        {
            foreach (var x in Night(1, "9번 길 안내 · 위에서 보기")) yield return x;
            yield return 1.5f;
            var ui = GameUI.Instance;
            L($"시작 자리 {F(pl.transform.position)}: {ui.PathDebug}");
            foreach (var (px, pz) in new[] { (-55f, 6f), (-50f, -8f), (-44f, -4.4f), (-36f, -4f) })
            {
                Put(px, pz, true); yield return 0.8f;
                L($"자리 ({px},{pz}): {ui.PathDebug}");
            }
            // 막다른 구석(-49,5.8)을 열었는가: 컨테이너 9 · 11 모양 · 충돌체가 함께 옮겨졌는지, 구석 서쪽에서 틈을 지나 동쪽 빈 바닥까지 걸어 지나가는지(길찾기 없이 곧게)
            foreach (var n in new[] { "PierContainer_9", "PierContainer_11" })
            {
                var go = GameObject.Find(n); if (go == null) { L(n + " 없음"); continue; }
                var r = go.GetComponentInChildren<Renderer>(); var c = go.GetComponentInChildren<Collider>();
                L(FormattableString.Invariant($"{n}: 모양 z {(r != null ? r.bounds.min.z : 0f):0.00}~{(r != null ? r.bounds.max.z : 0f):0.00}, 충돌체 z {(c != null ? c.bounds.min.z : 0f):0.00}~{(c != null ? c.bounds.max.z : 0f):0.00}, 정적 묶음 {(r != null && r.isPartOfStaticBatch)}"));
            }
            Put(-50.5f, 6.3f, false); yield return 0.3f;
            pl.VirtualMoveIsWorld = true;
            foreach (var (tx, tz) in new[] { (-48.4f, 6.2f), (-47.6f, 6.2f), (-46.5f, 4.2f) })
            {
                float t0 = Time.time;
                while (Time.time - t0 < 3f) { Vector3 d = Flat(new Vector3(tx, 0f, tz) - pl.transform.position); if (d.magnitude < 0.25f) break; pl.VirtualMove = new Vector2(d.x, d.z).normalized; yield return 0.05f; }
                pl.VirtualMove = Vector2.zero;
                L(FormattableString.Invariant($"구석 지나기 → ({tx},{tz}): 도착 {F(pl.transform.position)} 남은 {Flat(new Vector3(tx, 0f, tz) - pl.transform.position).magnitude:0.00}m"));
            }
            Put(-52f, 14f, false); yield return 0.5f;
            var tc = Tc(); tc.SetTopDown(true); yield return 1.2f;
            var cam = Camera.main; Vector3 vp = cam.WorldToViewportPoint(pl.transform.position);
            GameObject arrow = null; foreach (var t in UnityEngine.Object.FindObjectsByType<TopDownArrow>(FindObjectsInactive.Include, FindObjectsSortMode.None)) arrow = t.gameObject;
            L(FormattableString.Invariant($"위에서 보기: 주인공 화면 자리 ({vp.x:0.00},{vp.y:0.00},{vp.z:0.0}) 화면 안 {(vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f)}, 큰 화살표 {(arrow != null && arrow.activeInHierarchy ? "보임" : "없음")}"));
            tc.SetTopDown(false); yield return 0.5f;
            L($"위에서 보기 끈 뒤 화살표 {(arrow != null && arrow.activeInHierarchy ? "★보임" : "숨음")}");
        }

        /// <summary>10번: 현문 사다리를 올라가 위에서 초소 경비에게 공중 암살 + 첫째 밤 체크포인트 저장</summary>
        public static IEnumerable<float> FixGangway()
        {
            foreach (var x in Night(1, "10번 높은 곳 덮치기: 현문 사다리를 앉아 올라가 아래 초소 경비에게 E")) yield return x;
            yield return 1f;
            var g = G("Guard_Vault"); var tools = pl.GetComponent<PlayerTools>();
            Vector3 a = NightLayout.GangwayBottom, b = NightLayout.GangwayTop, dir = Flat(b - a).normalized;
            Put(a.x + 0.2f - dir.x * 1.2f, a.z - dir.z * 1.2f, true); yield return 0.4f;
            pl.VirtualMoveIsWorld = true; pl.VirtualMove = new Vector2(dir.x, dir.z);
            float t0 = Time.time, top = 0f; string row = ""; bool target = false; float atY = -1f;
            while (Time.time - t0 < 9f)
            {
                yield return 0.25f;
                top = Mathf.Max(top, pl.transform.position.y);
                if ((int)((Time.time - t0) * 4f) % 4 == 0) row += FormattableString.Invariant($" {Time.time - t0:0.0}초:{F(pl.transform.position)}{(tools.AirTarget == g ? "*" : "")}");
                if (!target && tools.AirTarget == g && pl.transform.position.y > 2.2f) { target = true; atY = pl.transform.position.y; break; }
            }
            pl.VirtualMove = Vector2.zero; yield return 0.2f;
            L(FormattableString.Invariant($"올라감: 가장 높이 {top:0.00}m, 공중 암살 대상 잡힘 {target}(높이 {atY:0.00}m), 머리 위 「{Head(g)}」, 화면 안내 「{tools.Prompt}」, 경보 {Alerts()}명 | 걸음{row}"));
            if (target) { bool ok = tools.TryTakedown(); yield return 3f; L($"E: 시작 {ok}, 3초 뒤 경비 죽음 {g.IsDead}, 주인공 높이 {pl.transform.position.y:0.00}m"); }
            // 꼭대기까지
            Put(a.x + 0.2f - dir.x * 1.2f, a.z - dir.z * 1.2f, false); yield return 0.3f;
            pl.VirtualMove = new Vector2(dir.x, dir.z); t0 = Time.time; top = 0f;
            while (Time.time - t0 < 9f) { yield return 0.25f; top = Mathf.Max(top, pl.transform.position.y); }
            pl.VirtualMove = Vector2.zero;
            L(FormattableString.Invariant($"걸어서 꼭대기까지: 가장 높이 {top:0.00}m(갑판 6.6m), 지금 {F(pl.transform.position)}"));
            // 체크포인트: 울타리 출입문 안쪽에 서기
            foreach (var x in Night(1, "10번 중간 저장: 울타리 출입문 안쪽에 서면 저장 → 붙잡힘 → 결과 화면 버튼")) yield return x;
            yield return 1f;
            Put(-36.5f, -4.4f, true); float c0 = Time.time; while (!CheckpointData.Has && Time.time - c0 < 15f) yield return 0.2f;
            L($"저장: {CheckpointData.Has} 「{CheckpointData.Label}」 {(CheckpointData.Has ? F(CheckpointData.Position) : "")} ({Time.time - c0:0.0}초)");
            Gm.PlayerCaught(G("Guard_West")); float r = Time.time; while (Gm.Flow != GameManager.FlowState.Result && Time.time - r < 6f) yield return 0.1f;
            yield return 0.3f; L($"결과 화면 버튼 「{ResultButton()}」");
            foreach (var x in Again("체크포인트에서 재시작", false)) yield return x;
            yield return 1f; L($"다시 시작 자리 {F(pl.transform.position)}");
        }

        /// <summary>그 밖 버그: 휘파람 범위 표시 · 들은 경비, 권총 경비가 4m 앞에서 다가오는가, 달려서 전투 이탈 · 체력 회복</summary>
        /// <summary>2026-12-25 Fable 3차: 3번 수색 시간 · 짝, 4번 밝은 정면 시야, 5번 체크포인트 재시작 뒤 못 봄, 버그(체크포인트 기록 · 쓰러진 경비 잡담 · 상태 글 · 안내 자리)</summary>
        public static IEnumerable<float> FixThree()
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            object UiField(string n) { var ui = UnityEngine.Object.FindAnyObjectByType<GameUI>(); return ui == null ? null : typeof(GameUI).GetField(n, flags)?.GetValue(ui); }
            string UiText(string n) => (UiField(n) as UnityEngine.UI.Text)?.text ?? "(없음)";
            // ---- 4번: 밝은 곳 정면 7m · 10m, 앉아서 ----
            foreach (var x in Night(1, "4번 시야: 밝은 곳(밝기 0.95 이상) 경비 정면 7m · 10m에 앉아 있기")) yield return x;
            yield return 1f;
            foreach (float d in new[] { 7f, 10f })
            {
                GuardAI pick = null; Vector3 at = Vector3.zero;
                // 경비 정면이 밝은 자리를 고른다. 없으면 밝은 구역(LightZone ≥ 기준) 안으로 경비 한 명을 옮겨 그 앞에서 잰다
                var zones = UnityEngine.Object.FindObjectsByType<LightZone>(FindObjectsSortMode.None);
                var mover = G("Guard_Yard") ?? G("Guard_West");
                if (mover != null)
                    foreach (var z in zones)
                    {
                        if (z.brightness < GuardAI.BrightFrontLight) continue;
                        Vector3 c = z.transform.position; Vector3 fw = Vector3.forward;
                        bool done = false;
                        for (int k = 0; k < 8 && !done; k++)
                        {
                            fw = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                            Vector3 gp = c - fw * d * 0.5f, pp = c + fw * d * 0.5f;
                            if (!UnityEngine.AI.NavMesh.SamplePosition(gp, out var h1, 0.5f, UnityEngine.AI.NavMesh.AllAreas) || !UnityEngine.AI.NavMesh.SamplePosition(pp, out var h2, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                            if (LightZone.BrightnessAt(h2.position + Vector3.up * 0.7f) < GuardAI.BrightFrontLight) continue;
                            if (Mathf.Abs(Flat(h2.position - h1.position).magnitude - d) > 0.6f) continue;
                            var ag = mover.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null && ag.enabled) ag.Warp(h1.position); else mover.transform.position = h1.position;
                            mover.transform.rotation = Quaternion.LookRotation(Flat(h2.position - h1.position));
                            Physics.SyncTransforms();
                            if (!mover.HasLineOfSight(mover.EyePosition, h2.position + Vector3.up * 0.8f)) continue;
                            pick = mover; at = h2.position; done = true;
                        }
                        if (done) { L($"4번: {mover.name}을 밝은 구역 {z.name}(밝기 {z.brightness:0.00})으로 옮겨 잼"); break; }
                    }
                if (pick == null)
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut) continue;
                    Vector3 q = g.transform.position + Flat(g.transform.forward).normalized * d;
                    if (LightZone.BrightnessAt(q + Vector3.up * 0.7f) < GuardAI.BrightFrontLight) continue;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(q, out var nh, 0.4f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    if (!g.HasLineOfSight(g.EyePosition, nh.position + Vector3.up * 0.8f)) continue;
                    pick = g; at = nh.position; break;
                }
                if (pick == null)
                {
                    float bestB = 0f; string bestN = "-";
                    foreach (var g in GuardAI.All) { if (g == null) continue; float bb = LightZone.BrightnessAt(g.transform.position + Flat(g.transform.forward).normalized * d + Vector3.up * 0.7f); if (bb > bestB) { bestB = bb; bestN = g.name; } }
                    L(FormattableString.Invariant($"★ 정면 {d}m 밝은 자리(≥{GuardAI.BrightFrontLight:0.00})를 가진 경비 없음 — 가장 밝은 정면 {bestN} {bestB:0.00}")); continue;
                }
                var others = new List<GuardAI>(GuardAI.All); foreach (var g in others) if (g != null && g != pick) g.enabled = false; // 다른 경비는 멈춰 둔다(이 경비만 잰다)
                var agent = pick.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
                Put(at.x, at.z, true); yield return 0.3f;
                float a = Time.time, seen = -1f, full = -1f;
                while (Time.time - a < 6f)
                {
                    if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
                    pick.transform.rotation = Quaternion.LookRotation(Flat(pl.transform.position - pick.transform.position));
                    if (seen < 0f && pick.CanSeePlayer) seen = Time.time - a;
                    if (pick.Suspicion >= 0.999f || pick.State == GuardState.Alert) { full = Time.time - a; break; }
                    yield return 0.02f;
                }
                L(FormattableString.Invariant($"4번 {pick.name} 정면 {d}m 앉음(앉기 {pl.IsCrouching}, 밝기 {pl.Brightness:0.00}): 처음 봄 {seen:0.00}초, 의심 100% {full:0.00}초 → 봄부터 {(full >= 0f && seen >= 0f ? full - seen : -1f):0.00}초 (목표 1~2초, 3m 밖 하한 1.6초), 마지막 의심 {pick.Suspicion * 100f:0}%"));
                foreach (var g in others) if (g != null) g.enabled = true;
                foreach (var x in Again("다시(4번 다음 거리)", true)) yield return x;
                yield return 1f;
            }

            // ---- 3번: 시체 발견 뒤 수색 시간과 짝 ----
            L("-- 3번 수색: Guard_West를 쓰러뜨리고 가장 가까운 경비가 발견(주인공은 무시)");
            GuardAI.IgnorePlayer = true;
            var body = G("Guard_West") ?? G("Guard_Yard");
            GuardAI finder = null; float bd = float.MaxValue;
            foreach (var g in GuardAI.All) { if (g == null || g == body) continue; float d2 = (g.transform.position - body.transform.position).sqrMagnitude; if (d2 < bd) { bd = d2; finder = g; } }
            body.KnockOut(); yield return 1.6f;
            typeof(GuardAI).GetMethod("DiscoverBody", flags).Invoke(finder, new object[] { body });
            float t0 = Time.time, endFinder = -1f, nextLog = 0f;
            while (Time.time - t0 < 50f)
            {
                int searching = 0; float near = 0f; var who = new List<string>();
                foreach (var g in GuardAI.All) if (g != null && !g.IsKnockedOut && g.State == GuardState.Search) { searching++; who.Add($"{g.name} {Vector3.Distance(g.transform.position, body.transform.position):0.0}m 남은 {g.SearchTimeLeft:0}초 의심 {g.Suspicion * 100f:0}%"); if (Vector3.Distance(g.transform.position, body.transform.position) < 9f) near++; }
                if (endFinder < 0f && finder.State != GuardState.Search) endFinder = Time.time - t0;
                if (Time.time - t0 >= nextLog) { nextLog += 5f; L(FormattableString.Invariant($"3번 {Time.time - t0:0}초: 수색 중 {searching}명(시체 9m 안 {near:0}명) — {string.Join(" / ", who)}")); }
                if (endFinder >= 0f && searching == 0) break;
                yield return 0.02f;
            }
            L(FormattableString.Invariant($"3번 결과: 발견한 경비 {finder.name} 수색 {(endFinder < 0f ? 50f : endFinder):0.0}초 뒤 순찰 복귀(목표 30~45초)"));
            GuardAI.IgnorePlayer = false;

            // ---- 버그: 쓰러진 경비의 잡담 ----
            var talker = G("Guard_Vault");
            if (talker != null)
            {
                string cs = string.IsNullOrEmpty(talker.callSign) ? talker.name : talker.callSign;
                GuardDirector.Say("무전 시험 앞줄", 3f);
                GuardDirector.Say($"<color=#FFD24D>{cs}</color>  (시험) 쓰러진 뒤에 나오면 안 되는 잡담", 4f);
                talker.KnockOut(); yield return 0.2f;
                bool shown = false; float tt = Time.time;
                while (Time.time - tt < 5f) { if (UiText("radioText").Contains("(시험) 쓰러진 뒤")) shown = true; yield return 0.05f; }
                L($"버그 잡담: {cs} 쓰러진 뒤 그 경비 잡담 자막 {(shown ? "나옴(문제)" : "안 나옴")}");
            }

            // ---- 버그: 전투 중 상태 글 · 안내 자리 ----
            var fg = G("Guard_Yard");
            if (fg != null && !fg.IsKnockedOut)
            {
                Vector3 q = fg.transform.position + Flat(fg.transform.forward).normalized * 2.2f;
                Put(q.x, q.z, true); yield return 0.2f;
                fg.JoinCombat(pl.transform.position); yield return 1.5f;
                L($"버그 상태 글(앉은 채 전투): 「{UiText("statusText")}」 전투 {(PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat)}");
            }
            var prt = (UiField("promptText") as UnityEngine.UI.Text)?.rectTransform; var brt = UiField("bannerRt") as RectTransform;
            if (prt != null && brt != null)
                L(FormattableString.Invariant($"버그 안내 자리: 안내 글 위끝 {prt.anchoredPosition.y + prt.sizeDelta.y * (1f - prt.pivot.y):0} 아래끝 {prt.anchoredPosition.y - prt.sizeDelta.y * prt.pivot.y:0}, 배너 위끝 {brt.anchoredPosition.y + brt.sizeDelta.y * (1f - brt.pivot.y):0} 아래끝 {brt.anchoredPosition.y - brt.sizeDelta.y * brt.pivot.y:0} (겹침 {(prt.anchoredPosition.y + prt.sizeDelta.y * (1f - prt.pivot.y) > brt.anchoredPosition.y - brt.sizeDelta.y * brt.pivot.y ? "있음" : "없음")}), 세로 넘침 {(UiField("promptText") as UnityEngine.UI.Text).verticalOverflow}"));

            // ---- 5번 · 버그: 체크포인트 재시작 ----
            foreach (var x in Night(1, "5번: 경비 정면 4m에서 체크포인트 저장(죽인 2 · 기절 1 기록) → 붙잡힘 → 체크포인트에서 다시")) yield return x;
            yield return 1f;
            var cg = G("Guard_Vault");
            Vector3 cp = cg.transform.position + Flat(cg.transform.forward).normalized * 4f;
            if (UnityEngine.AI.NavMesh.SamplePosition(cp, out var cnh, 1f, UnityEngine.AI.NavMesh.AllAreas)) cp = cnh.position;
            GuardAI.IgnorePlayer = true; Put(cp.x, cp.z, false); pl.transform.rotation = Quaternion.LookRotation(Flat(cg.transform.position - cp)); yield return 0.3f;
            KillLedger.Kill(); KillLedger.Kill(); KillLedger.KnockOut();
            Gm.SaveCheckpoint(9901, "시험 자리"); GuardAI.IgnorePlayer = false; yield return 0.3f;
            Gm.PlayerCaught(cg); yield return 0.5f;
            foreach (var x in Again("체크포인트에서 다시", false)) yield return x;
            float r0 = Time.time, firstSeen = -1f; var cg2 = G("Guard_Vault");
            L(FormattableString.Invariant($"재시작: 체크포인트 {Gm.StartedFromCheckpoint}, 주인공-경비 {Vector3.Distance(pl.transform.position, cg2.transform.position):0.0}m, 결과 화면 기록 죽인 {KillLedger.ShownKills} · 기절 {KillLedger.ShownKnockouts}(이번 시도 {KillLedger.Kills} · {KillLedger.Knockouts}), 못 봄 남은 {GuardAI.BlindUntil - Time.time:0.0}초"));
            var tc2 = Tc(); if (tc2 != null && Camera.main != null) L(FormattableString.Invariant($"재시작 카메라: 머리까지 {Vector3.Distance(Camera.main.transform.position, pl.transform.position + Vector3.up * 1.6f):0.00}m (설정 거리 {tc2.distance:0.0})"));
            while (Time.time - r0 < 8f) { if (firstSeen < 0f && GuardAI.All.Exists(g => g != null && g.CanSeePlayer)) firstSeen = Time.time - r0; yield return 0.02f; }
            L(FormattableString.Invariant($"5번 결과: 재시작 뒤 처음 보인 때 {firstSeen:0.00}초 (목표 5초 넘어서, -1이면 8초 동안 안 보임)"));
            CheckpointData.Clear(); KillLedger.Reset();
        }

        // ================= 2026-12-26 Fable 4차 고침 확인 =================
        static void Warp(GuardAI g, Vector3 p)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(p, out var h, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) p = h.position;
            var ag = g.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null && ag.enabled && ag.isOnNavMesh) ag.Warp(p); else g.transform.position = p;
        }
        static Vector3 OnNav(Vector3 p) => UnityEngine.AI.NavMesh.SamplePosition(p, out var h, 1.5f, UnityEngine.AI.NavMesh.AllAreas) ? h.position : p;
        static GuardAI PistolGuard(GuardAI not = null) { foreach (var g in GuardAI.All) if (g != null && g != not && !g.IsKnockedOut && g.GetComponent<GuardPistol>() != null) return g; return null; }

        public static IEnumerable<float> FixFour()
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            GameUI Ui() => UnityEngine.Object.FindAnyObjectByType<GameUI>();
            object UiField(string n) { var ui = Ui(); return ui == null ? null : typeof(GameUI).GetField(n, flags)?.GetValue(ui); }
            string UiText(string n) => (UiField(n) as UnityEngine.UI.Text)?.text ?? "(없음)";

            // ---- 1번: 경비 2명(봉 1 + 권총 1)에게 가만히 맞기 ----
            Fight = true;
            foreach (var x in Night(1, "1번 피해: 봉 경비 1명(1.4m) + 권총 경비 1명(7m)이 동시에 공격, 주인공은 가만히 맞음(최대 15초)")) yield return x;
            Fight = true; yield return 1f;
            {
                var pc = PlayerCombat.Instance;
                var gun = PistolGuard(); GuardAI mel = null;
                foreach (var g in GuardAI.All) if (g != null && g != gun && !g.IsKnockedOut && g.GetComponent<GuardPistol>() == null) { mel = g; break; }
                if (mel == null) foreach (var g in GuardAI.All) if (g != null && g != gun) { mel = g; break; }
                var all1 = new List<GuardAI>(GuardAI.All); foreach (var g in all1) if (g != null && g != gun && g != mel) g.enabled = false;
                Vector3 c = mel.transform.position, f = Flat(mel.transform.forward).normalized;
                Vector3 pp = OnNav(c + f * 1.4f); Put(pp.x, pp.z, false); pl.transform.rotation = Quaternion.LookRotation(-f);
                if (gun != null) Warp(gun, pp + Vector3.Cross(Vector3.up, f) * 7f);
                yield return 0.2f;
                mel.JoinCombat(pl.transform.position); if (gun != null) gun.JoinCombat(pl.transform.position);
                float t0 = Time.time, last = pc.Health; string row = "";
                while (Time.time - t0 < 15f && pc.Health > 0f)
                {
                    if (pc.Health < last - 0.01f) { row += FormattableString.Invariant($" {Time.time - t0:0.00}초 {pc.LastHitKind} → {pc.Health:0}"); last = pc.Health; }
                    yield return 0.02f;
                }
                L(FormattableString.Invariant($"1번 결과: 봉 {mel.name}, 권총 {(gun != null ? gun.name : "없음")}, 맞은 {pc.HitsTaken}번, 가장 짧은 맞은 간격 {pc.MinHitGap:0.00}초(목표 ≥0.8), 한 방 최대 {pc.MaxHitDamage:0}(목표 ≤20), 남은 체력 {pc.Health:0}, 걸린 시간 {Time.time - t0:0.0}초"));
                L("1번 맞은 기록:" + row);
                foreach (var g in all1) if (g != null) g.enabled = true;
            }
            Fight = false;

            // ---- 2번: 발각 단계 ----
            foreach (float d in new[] { 4.5f, 7f })
            {
                foreach (var x in Night(1, $"2번 발각: 경비 정면 {d}m에 앉아 있기(다른 경비 멈춤)")) yield return x;
                yield return 1f;
                var g = G("Guard_Vault") ?? G("Guard_Yard");
                var others = new List<GuardAI>(GuardAI.All); foreach (var o in others) if (o != null && o != g) o.enabled = false;
                var agent = g.GetComponent<UnityEngine.AI.NavMeshAgent>();
                Vector3 at = OnNav(g.transform.position + Flat(g.transform.forward).normalized * d);
                Put(at.x, at.z, true); yield return 0.3f;
                float a = Time.time, seen = -1f, susp = -1f, warn = -1f, edge = -1f, full = -1f; var ui = Ui();
                while (Time.time - a < 14f)
                {
                    if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
                    g.transform.rotation = Quaternion.LookRotation(Flat(pl.transform.position - g.transform.position));
                    float now = Time.time - a;
                    if (seen < 0f && g.CanSeePlayer) seen = now;
                    if (susp < 0f && g.State == GuardState.Suspicious) susp = now;
                    if (warn < 0f && g.SpotWarning) warn = now;
                    if (edge < 0f && ui != null && ui.SpotEdgeOn) edge = now;
                    if (g.State == GuardState.Alert) { full = now; break; }
                    yield return 0.02f;
                }
                L(FormattableString.Invariant($"2번 {d}m: 처음 봄 {seen:0.00}초, 「?」 {susp:0.00}초, 테두리 경고(경비) {warn:0.00}초 · 화면 {edge:0.00}초, 경보 {full:0.00}초 → 「?」 머문 {(full >= 0f && susp >= 0f ? full - susp : -1f):0.00}초(목표 ≥2), 경고 뒤 경보까지 {(full >= 0f && warn >= 0f ? full - warn : -1f):0.00}초(목표 ≥0.5), 0→100% {(full >= 0f && seen >= 0f ? full - seen : -1f):0.00}초, 밝기 {pl.Brightness:0.00}"));
                foreach (var o in others) if (o != null) o.enabled = true;
            }

            // ---- 3번: 휘파람 ----
            foreach (int mode in new[] { 0, 1 })
            {
                foreach (var x in Night(1, mode == 0 ? "3번 휘파람 ①: 초소 경비 등 뒤 6m에서 불고 바로 12m 물러나 숨음" : "3번 휘파람 ②: 등 뒤 6m에서 불고 그 자리에 앉아 있음")) yield return x;
                yield return 1f;
                var g = G("Guard_Vault") ?? G("Guard_Yard");
                var others = new List<GuardAI>(GuardAI.All); foreach (var o in others) if (o != null && o != g) o.enabled = false;
                Vector3 back = -Flat(g.transform.forward).normalized;
                Vector3 p = OnNav(g.transform.position + back * 6f); Put(p.x, p.z, true); pl.transform.rotation = Quaternion.LookRotation(-back); yield return 0.5f;
                bool blew = StealthSkills.Instance != null && StealthSkills.Instance.Whistle();
                if (mode == 0) { Vector3 q = OnNav(p + back * 12f); Put(q.x, q.z, true); }
                float t0 = Time.time, maxS = 0f, firstSee = -1f, alert = -1f, lookStart = -1f, lookEnd = -1f; string states = "";
                GuardState prev = g.State;
                while (Time.time - t0 < 16f)
                {
                    float now = Time.time - t0;
                    maxS = Mathf.Max(maxS, g.Suspicion);
                    if (firstSee < 0f && g.CanSeePlayer) firstSee = now;
                    if (lookStart < 0f && g.IsLookingAround && g.State == GuardState.Suspicious) lookStart = now;
                    if (lookStart >= 0f && lookEnd < 0f && g.State == GuardState.Patrol) lookEnd = now;
                    if (g.State != prev) { states += FormattableString.Invariant($" {now:0.0}초 {g.State}"); prev = g.State; }
                    if (g.State == GuardState.Alert) { alert = now; break; }
                    if (mode == 0 && lookEnd >= 0f) break;
                    yield return 0.05f;
                }
                L(FormattableString.Invariant($"3번 {(mode == 0 ? "①" : "②")}: 불림 {blew}, 들은 경비 {StealthSkills.LastWhistleHeard}명, 의심 최대 {maxS * 100f:0}%, 상태 변화:{states}, 처음 봄 {firstSee:0.0}초, 경보 {alert:0.0}초(봄→경보 {(alert >= 0f && firstSee >= 0f ? alert - firstSee : -1f):0.0}초, 목표 ≥2), 둘러보기 {lookStart:0.0}~{lookEnd:0.0}초({(lookEnd >= 0f && lookStart >= 0f ? lookEnd - lookStart : -1f):0.0}초, 목표 3~4)"));
                foreach (var o in others) if (o != null) o.enabled = true;
            }

            // ---- 4번 · 7번: 무너진 경비에게 베기 중 E → 숨통 끊기로 통일, 쓰러진 뒤 막대 ----
            Fight = true;
            foreach (var x in Night(1, "4·7번: 경비를 3대 베어 무너뜨린 뒤 베기를 휘두르는 중에 E")) yield return x;
            Fight = true; yield return 1f;
            {
                var pc = PlayerCombat.Instance;
                var g = G("Guard_Yard") ?? G("Guard_West");
                var all4 = new List<GuardAI>(GuardAI.All); foreach (var o in all4) if (o != null && o != g) o.enabled = false;
                Vector3 f = Flat(g.transform.forward).normalized; Vector3 pp = OnNav(g.transform.position + f * 1.3f);
                Put(pp.x, pp.z, false); pl.transform.rotation = Quaternion.LookRotation(-f); yield return 0.2f;
                g.JoinCombat(pl.transform.position); yield return 1.2f;
                for (int i = 0; i < g.Combat.HitsToKnockout && !g.Combat.Broken; i++) { g.Combat.TakeHit(40f); yield return 0.5f; } // 8차: 무너지는 횟수 3 → 5(방호복 6)
                L($"무너짐 {g.Combat.Broken}, 숨통 끊기 가능 {g.Combat.Finishable}, 대상 {(pc.FinisherTarget != null ? pc.FinisherTarget.name : "없음")}");
                int k0 = KillLedger.Kills, ko0 = KillLedger.Knockouts;
                pl.transform.rotation = Quaternion.LookRotation(Flat(g.transform.position - pl.transform.position));
                pc.VirtualAttack = true; yield return 0.06f;
                bool swinging = pc.Attacking; pc.VirtualFinisher = true; yield return 3.5f;
                L($"7번 결과: E 누를 때 베는 중 {swinging}, 베기 → 숨통 끊기로 바꿈 {pc.FinisherRedirects}번, 죽인 +{KillLedger.Kills - k0} · 기절 +{KillLedger.Knockouts - ko0}, 경비 죽음 {g.IsDead} 쓰러짐 {g.IsKnockedOut}");
                var ind = g.GetComponent<GuardStatusIndicator>() ?? g.GetComponentInChildren<GuardStatusIndicator>();
                string bars = "";
                if (ind != null) foreach (var t in ind.GetComponentsInChildren<Transform>(true)) if (t.name == "PostureBar" || t.name == "HealthBack" || t.name.Contains("Bar")) bars += $" {t.name}:{(t.gameObject.activeInHierarchy ? "보임" : "숨김")}";
                L("4번 결과: 쓰러진 경비 머리 위 막대 —" + (bars.Length > 0 ? bars : " (막대 없음)"));
                foreach (var o in all4) if (o != null) o.enabled = true;
            }
            Fight = false;

            // ---- 6번: 기록판 근처 안내 ----
            foreach (var x in Night(1, "6번 기록판: 7m 떨어져 서서 안내 글 · 빛 강조, 뒤돌아 화살표 방향")) yield return x;
            yield return 1f;
            {
                var obj = UnityEngine.Object.FindAnyObjectByType<ChapterObjective>();
                GuardAI.IgnorePlayer = true;
                if (obj == null) L("목표 없음");
                else
                {
                    Vector3 o = obj.transform.position; Vector3 best = o; bool got = false;
                    for (int k = 0; k < 16 && !got; k++)
                    {
                        Vector3 q = o + Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward * 7f;
                        if (UnityEngine.AI.NavMesh.SamplePosition(q, out var h, 0.6f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(Flat(h.position - o).magnitude - 7f) < 1f) { best = h.position; got = true; }
                    }
                    Put(best.x, best.z, false); pl.transform.rotation = Quaternion.LookRotation(Flat(o - best)); var tc = Tc(); if (tc != null) tc.SnapBehindPlayer(); yield return 1.2f;
                    var ui = Ui();
                    L($"6번 앞: 거리 {Flat(o - pl.transform.position).magnitude:0.0}m, 바로 근처 {ui.GoalClose}, 빛 강조 렌더러 {StealthSkills.GoalGlowCount}개(자리 {(StealthSkills.GoalGlowAt.HasValue ? "있음" : "없음")}), 목표 칸 「{UiText("objectiveText").Replace("\n", " / ")}」");
                    pl.transform.rotation = Quaternion.LookRotation(Flat(pl.transform.position - o)); if (tc != null) tc.SnapBehindPlayer(); yield return 1.0f;
                    var arrow = UiField("goalArrowRt") as RectTransform; var cam = Camera.main;
                    Vector3 to = Flat(o - cam.transform.position); Vector3 cf = Flat(cam.transform.forward).normalized, cr = Flat(cam.transform.right).normalized;
                    float want = Mathf.Atan2(Vector3.Dot(to, cf), Vector3.Dot(to, cr)) * Mathf.Rad2Deg - 90f;
                    L(FormattableString.Invariant($"6번 뒤돌아: 화살표 보임 {(arrow != null && arrow.gameObject.activeInHierarchy)}, 화살표 각 {(arrow != null ? arrow.localEulerAngles.z : -1f):0}° / 실제 목표 방향 {Mathf.Repeat(want, 360f):0}° (0 = 위 · 앞, 180 = 아래 · 뒤), 목표 칸 「{UiText("objectiveText").Replace("\n", " / ")}」"));
                }
                GuardAI.IgnorePlayer = false;
            }

            // ---- 9번: 권총 경비 10m · 경보 중 혼잣말 ----
            foreach (var x in Night(1, "9번: 경보 상태 권총 경비 10m 앞에 서 있기 15초 · 경보 중 혼잣말 자막")) yield return x;
            yield return 1f;
            {
                var gun = PistolGuard();
                if (gun == null) L("권총 경비 없음");
                else
                {
                    var all9 = new List<GuardAI>(GuardAI.All); foreach (var o in all9) if (o != null && o != gun) o.enabled = false;
                    var pc = PlayerCombat.Instance;
                    Vector3 p = OnNav(gun.transform.position + Flat(gun.transform.forward).normalized * 10f); Put(p.x, p.z, false);
                    gun.JoinCombat(pl.transform.position); yield return 0.6f;
                    GuardDirector.Say("<color=#9FB4C8>시험 경비</color>  <i>(혼잣말)</i> 시험용 혼잣말 한 줄", 4f); yield return 0.8f;
                    bool shown = UiText("radioText").Contains("시험용 혼잣말");
                    float t0 = Time.time, first = Flat(gun.transform.position - pl.transform.position).magnitude, minD = first; string row = "";
                    while (Time.time - t0 < 15f) { yield return 1f; if (pc != null) typeof(PlayerCombat).GetProperty("Health").GetSetMethod(true)?.Invoke(pc, new object[] { 100f }); float dd = Flat(gun.transform.position - pl.transform.position).magnitude; minD = Mathf.Min(minD, dd); row += FormattableString.Invariant($" {Time.time - t0:0}:{dd:0.0}{(gun.GetComponent<GuardPistol>().IsDrawn ? "총" : "")}{(gun.Combat.Engaged ? "근접" : "")}"); }
                    L(FormattableString.Invariant($"9번 결과: {gun.name} 처음 {first:0.0}m → 15초 안 가장 가까이 {minD:0.0}m (목표 10초 안에 다가옴) |{row}"));
                    L($"9번 혼잣말: 경보 중 혼잣말 자막 {(shown ? "나옴(문제)" : "안 나옴")}, 경보 {GuardAI.AnyAlerted}");
                    foreach (var o in all9) if (o != null) o.enabled = true;
                }
            }

            // ---- 10번: 실패 화면 문구 · 같은 체크포인트 3번 쓰러짐 ----
            foreach (var x in Night(1, "10번: 엄폐물 문구 · 같은 체크포인트에서 3번 쓰러지면 배운 것 하나 줄이기", () => PlayerBehaviorLog.Applied.Add("Catwalk"))) yield return x;
            yield return 1f;
            {
                var gd = GuardDirector.Instance; var sg = G("Guard_Yard") ?? G("Guard_Vault");
                PlayerBehaviorLog.CoverSeconds["Container_Y3"] = 7f; PlayerBehaviorLog.CoverHidePos["Container_Y3"] = sg.transform.position;
                if (gd != null) gd.PreferredSearchPoint(sg.transform.position, sg);
                string lastH = PlayerBehaviorLog.History.Count > 0 ? PlayerBehaviorLog.History[PlayerBehaviorLog.History.Count - 1] : "(없음)";
                L($"10번 문구: 「{lastH}」 — 내부 이름 {(lastH.Contains("Container_") ? "보임(문제)" : "없음")}");
                L($"10번 시작: 배운 것 {string.Join(",", PlayerBehaviorLog.Applied)}");
                var cg = G("Guard_Vault") ?? sg;
                GuardAI.IgnorePlayer = true; Gm.SaveCheckpoint(9902, "시험 자리 4차"); GuardAI.IgnorePlayer = false; yield return 0.3f;
                for (int i = 1; i <= 3; i++)
                {
                    Gm.PlayerCaught(cg); yield return 0.5f;
                    foreach (var x in Again($"체크포인트에서 다시 {i}번째", false)) yield return x;
                    L($"  다시 {i}번째: 같은 체크포인트 재시작 {CheckpointData.Retries}번, 배운 것 [{string.Join(",", PlayerBehaviorLog.Applied)}], 잊은 것 {GuardDirector.ForgotRoute ?? "없음"}");
                    cg = G("Guard_Vault") ?? G("Guard_Yard");
                }
                CheckpointData.Clear(); KillLedger.Reset(); GuardDirector.ForgotRoute = null;
            }
            L("고침4 끝");
        }

        // ---------------- 2026-12-26 Fable 5차 수정 확인 ----------------
        static void Shot5(string name)
        {
            var cam = Camera.main; if (cam == null) return;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "fix5"); Directory.CreateDirectory(dir);
            var tex = UiShot.Capture(cam, 1280, 720, 2);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            L("사진 Captures/fix5/" + name + ".png");
        }

        public static IEnumerable<float> FixFive()
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            GameUI Ui() => UnityEngine.Object.FindAnyObjectByType<GameUI>();
            object UiField(string n) { var ui = Ui(); return ui == null ? null : typeof(GameUI).GetField(n, flags)?.GetValue(ui); }
            string UiText(string n) => (UiField(n) as UnityEngine.UI.Text)?.text ?? "(없음)";
            Vector3 gate = new Vector3(-36.5f, 0f, -4.4f), board = new Vector3(-29f, 0f, -4.5f);

            // ---- 1번: 근접 경비 3명 · 1명에게 가만히 맞기(사망까지) ----
            foreach (int n in new[] { 3, 1 })
            {
                Fight = true;
                foreach (var x in Night(1, $"1번 피해: 출입문 안쪽에서 경비 {n}명에게 둘러싸여 가만히 맞음(최대 45초)")) yield return x;
                Fight = true; yield return 1f;
                var pc = PlayerCombat.Instance;
                var mel = new List<GuardAI>();
                foreach (var nm in new[] { "Guard_Center", "Guard_West", "Guard_Yard", "Guard_Door" }) { var g = G(nm); if (g != null && !g.IsKnockedOut && mel.Count < n) mel.Add(g); }
                foreach (var g in GuardAI.All) if (g != null && !g.IsKnockedOut && !mel.Contains(g) && mel.Count < n) mel.Add(g);
                var all1 = new List<GuardAI>(GuardAI.All); foreach (var g in all1) if (g != null && !mel.Contains(g)) g.enabled = false;
                Vector3 c = OnNav(gate); Put(c.x, c.z, false);
                for (int i = 0; i < mel.Count; i++) Warp(mel[i], OnNav(c + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 1.4f));
                yield return 0.2f;
                foreach (var g in mel) g.JoinCombat(pl.transform.position);
                float t0 = Time.time, last = pc.Health, first = -1f; string row = "";
                while (Time.time - t0 < 45f && pc.Health > 0f)
                {
                    if (pc.Health < last - 0.01f) { if (first < 0f) first = Time.time - t0; row += FormattableString.Invariant($" {Time.time - t0:0.00}초 {pc.LastHitKind} → {pc.Health:0}"); last = pc.Health; }
                    yield return 0.02f;
                }
                string names = ""; foreach (var g in mel) names += $" {g.name}";
                L(FormattableString.Invariant($"1번 결과 {n}명[{names.Trim()}]: 첫 맞음 {first:0.00}초(목표 ≥2.5), 맞은 {pc.HitsTaken}번, 가장 짧은 간격 {pc.MinHitGap:0.00}초, 남은 체력 {pc.Health:0}, {(pc.Health <= 0f ? "쓰러질 때까지" : "끝까지 버틴")} {Time.time - t0:0.0}초"));
                L("1번 맞은 기록:" + row);
                foreach (var g in all1) if (g != null) g.enabled = true;
                Fight = false;
            }

            // ---- 2번: 쳐낸 뒤 1.6초 늦게 E(옆에 다른 경비) · 화면 막대 ----
            Fight = true;
            foreach (var x in Night(1, "2번: 쳐낸 뒤 1.6초 늦게 E — 옆에 다른 경비 1명")) yield return x;
            Fight = true; yield return 1f;
            {
                var pc = PlayerCombat.Instance;
                GuardAI g = G("Guard_Center"), g2 = G("Guard_West");
                var all2 = new List<GuardAI>(GuardAI.All); foreach (var o in all2) if (o != null && o != g && o != g2) o.enabled = false;
                Vector3 c = OnNav(gate); Put(c.x, c.z, false);
                Warp(g, OnNav(c + Vector3.forward * 1.3f)); if (g2 != null) Warp(g2, OnNav(c + Vector3.right * 1.5f));
                pl.transform.rotation = Quaternion.LookRotation(Vector3.forward); var tc = Tc(); if (tc != null) tc.SnapBehindPlayer();
                yield return 0.2f;
                g.JoinCombat(pl.transform.position); if (g2 != null) g2.JoinCombat(pl.transform.position);
                yield return 3.0f;
                int h0 = pc.HitsTaken, k0 = KillLedger.Kills;
                g.Combat.Parried();
                yield return 0.3f;
                bool barOn = (UiField("finBar") as GameObject)?.activeInHierarchy ?? false;
                Shot5("2_finisher_bar");
                yield return 1.3f;
                var fill = UiField("finFillRt") as RectTransform;
                L(FormattableString.Invariant($"2번 1.6초째: 무너짐 {g.Combat.Broken}, 숨통 끊기 가능 {g.Combat.Finishable}, 대상 {(pc.FinisherTarget != null ? pc.FinisherTarget.name : "없음")}, 거리 {Flat(g.transform.position - pl.transform.position).magnitude:0.00}m, 막대 0.3초째 보임 {barOn} · 1.6초째 길이 {(fill != null ? fill.sizeDelta.x : -1f):0}/260"));
                int hE = pc.HitsTaken - h0;
                pc.VirtualFinisher = true; yield return 0.8f;
                L($"2번 결과: 죽인 +{KillLedger.Kills - k0}, 경비 죽음 {g.IsDead}, 쳐낸 뒤 E 누를 때까지(1.6초) 맞은 {hE}번(목표 0), 숨통 끊기 연출 0.8초 동안 맞은 {pc.HitsTaken - h0 - hE}번");
                foreach (var o in all2) if (o != null) o.enabled = true;
            }
            Fight = false;

            // ---- 3번: 시체 발견 뒤 수색 ----
            foreach (var x in Night(1, "3번: 시체 발견 → 수색 시간 · 수색점이 시체 자리에서 가려진 곳인지(30초 지켜봄)")) yield return x;
            yield return 1f;
            {
                GuardAI.IgnorePlayer = true;
                var body = G("Guard_West"); var finder = G("Guard_Center");
                Warp(finder, OnNav(body.transform.position + Vector3.right * 3f));
                body.KnockOut(); yield return 0.5f;
                typeof(GuardAI).GetMethod("DiscoverBody", flags).Invoke(finder, new object[] { body });
                yield return 0.2f;
                string all = ""; foreach (var o in GuardAI.All) if (o != null && o.State == GuardState.Search) all += FormattableString.Invariant($" {o.name}:{o.SearchTimeLeft:0}초");
                L($"3번 시작: 수색 중 경비 남은 시간{all}, 경보 표시 {GuardDirector.Instance.AlarmActive}");
                var agent = finder.GetComponent<UnityEngine.AI.NavMeshAgent>();
                Vector3 from = body.transform.position + Vector3.up * 1.2f; var dests = new List<Vector3>(); int hidden = 0;
                float t0 = Time.time;
                while (Time.time - t0 < 30f)
                {
                    Vector3 d = agent.destination;
                    if (dests.Count == 0 || Flat(d - dests[dests.Count - 1]).magnitude > 0.5f) { dests.Add(d); if (Physics.Linecast(from, d + Vector3.up, finder.sightMask, QueryTriggerInteraction.Ignore)) hidden++; }
                    yield return 0.5f;
                }
                L(FormattableString.Invariant($"3번 30초 뒤: {finder.name} {finder.State} 남은 {finder.SearchTimeLeft:0}초(목표 ≥55), 들른 자리 {dests.Count}곳 중 시체 자리에서 가려진 곳 {hidden}곳, 시체에서 가장 먼 자리 {MaxDist(dests, body.transform.position):0.0}m, 경보 표시 {GuardDirector.Instance.AlarmActive}"));
                GuardAI.IgnorePlayer = false;
            }

            // ---- 4번: 수색 중 시야(경우마다 새로 불러와 앞 경우의 경보가 남지 않게) ----
            foreach (bool search in new[] { true, false })
                foreach (float ang in new[] { 55f, 0f })
                    {
                        foreach (var x in Night(1, $"4번: 경비 {(search ? "수색" : "순찰")} 중, 정면에서 {ang:0}° 5m에 서 있기")) yield return x;
                        yield return 1f;
                        var g = G("Guard_Yard") ?? G("Guard_Center");
                        var others = new List<GuardAI>(GuardAI.All); foreach (var o in others) if (o != null && o != g) o.enabled = false;
                        var agent = g.GetComponent<UnityEngine.AI.NavMeshAgent>();
                        Quaternion face = Quaternion.LookRotation(Flat(g.transform.forward).normalized);
                        GuardAI.IgnorePlayer = true; Put(-52f, 14f, false); yield return 0.3f;
                        if (search) g.ReceiveAlarm(g.transform.position, 30f);
                        Vector3 at = OnNav(g.transform.position + Quaternion.Euler(0f, ang, 0f) * (face * Vector3.forward) * 5f);
                        string view0 = FormattableString.Invariant($"{g.State} {g.EffectiveViewDistance:0.0}m · {g.EffectiveViewAngle:0}°"); string seenState = "-";
                        Put(at.x, at.z, false); GuardAI.IgnorePlayer = false;
                        float a = Time.time, seen = -1f;
                        while (Time.time - a < 1.5f)
                        {
                            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
                            g.transform.rotation = face;
                            if (seen < 0f && g.CanSeePlayer) { seen = Time.time - a; seenState = g.State.ToString(); }
                            yield return 0.02f;
                        }
                        L(FormattableString.Invariant($"4번 {(search ? "수색" : "순찰")} {ang:0}°: 상태 {g.State}, 처음 봄 {seen:0.00}초(-1 = 못 봄, 그때 상태 {seenState}), 시야(처음) {view0}, 밝기 {pl.Brightness:0.00}"));
                        foreach (var o in others) if (o != null) o.enabled = true;
                    }

            // ---- 5번: 이동 속도 실측 · 10번 시작 자리 걸림 ----
            foreach (var x in Night(1, "5번: 이동 속도 실측(시작 자리 → 출입문 쪽, 2차 시험에서 8m 막힘 없던 길)")) yield return x;
            yield return 1f;
            {
                GuardAI.IgnorePlayer = true;
                L($"설정: 걷기 {pl.walkSpeed:0.00} 가속 {pl.walkAccel:0} · 앉아 걷기 {pl.crouchSpeed:0.00} 가속 {pl.crouchAccel:0}");
                string[] names = { "걷기 계속 3초", "앉아 걷기 계속 3초", "걷기 0.3초 누름 · 0.2초 뗌 ×6", "앉아 걷기 0.3초 누름 · 0.2초 뗌 ×6", "서서 옆(90°)으로 걷기 출발 2초", "서서 뒤(180°)로 걷기 출발 2초" };
                for (int k = 0; k < names.Length; k++)
                {
                    bool crouch = k == 1 || k == 3;
                    Put(-52f, 14f, crouch);
                    Vector3 lane = Flat(new Vector3(-46f, 0f, -4.4f) - pl.transform.position).normalized;
                    Vector2 dir = new Vector2(lane.x, lane.z);
                    pl.transform.rotation = Quaternion.LookRotation(k == 4 ? Vector3.Cross(Vector3.up, lane) : k == 5 ? -lane : lane);
                    pl.ResetMotion(); yield return 0.8f;
                    Vector3 p0 = pl.transform.position; float t0 = Time.time, vmax = 0f, firstMove = -1f;
                    if (k == 2 || k == 3)
                        for (int r = 0; r < 6; r++)
                        {
                            pl.VirtualMove = dir; float a = Time.time; while (Time.time - a < 0.3f) { vmax = Mathf.Max(vmax, pl.PlanarVelocity.magnitude); yield return 0.02f; }
                            pl.VirtualMove = Vector2.zero; a = Time.time; while (Time.time - a < 0.2f) yield return 0.02f;
                        }
                    else
                    {
                        float dur = k < 2 ? 3f : 2f; pl.VirtualMove = dir;
                        while (Time.time - t0 < dur) { float v = pl.PlanarVelocity.magnitude; vmax = Mathf.Max(vmax, v); if (firstMove < 0f && Flat(pl.transform.position - p0).magnitude > 0.1f) firstMove = Time.time - t0; yield return 0.02f; }
                    }
                    float T = Time.time - t0; pl.VirtualMove = Vector2.zero;
                    L(FormattableString.Invariant($"5번 {names[k]}: {Flat(pl.transform.position - p0).magnitude:0.00}m / {T:0.00}초 = 평균 {Flat(pl.transform.position - p0).magnitude / T:0.00}m/s, 최고 {vmax:0.00}m/s, 처음 10cm 움직인 때 {firstMove:0.00}초"));
                    yield return 0.5f;
                }
                // 10번: 시작 자리에서 출입문 쪽으로 8초 걷기 — 0.5초마다 나아간 거리
                Put(-52f, 14f, false); pl.transform.rotation = Quaternion.Euler(0f, 180f, 0f); pl.ResetMotion(); yield return 0.8f;
                Vector3 to = Flat(new Vector3(-46f, 0f, -4.4f) - pl.transform.position).normalized;
                pl.VirtualMove = new Vector2(to.x, to.z);
                string row = ""; Vector3 prev = pl.transform.position; int stuck = 0;
                for (int i = 0; i < 16; i++) { yield return 0.5f; float d = Flat(pl.transform.position - prev).magnitude; if (d < 0.25f) stuck++; row += FormattableString.Invariant($" {d:0.0}"); prev = pl.transform.position; }
                pl.VirtualMove = Vector2.zero;
                L($"10번 시작 자리 → 출입문 쪽 8초: 0.5초마다 나아간 m{row} — 막힌 칸 {stuck}개, 끝 자리 {F(pl.transform.position)}");
                GuardAI.IgnorePlayer = false;
            }

            // ---- 7번 · 8번 · 10번: 뒤에서 덤빈 경비 — 카메라 · 머리 위 표시 사진 · 뒤 경고 ----
            Fight = true;
            foreach (var x in Night(1, "7·8·10번: 경비가 뒤 2m에서 전투 시작 → 카메라 자리, 머리 위 표시, 뒤 경고")) yield return x;
            Fight = true; yield return 1f;
            {
                var g = G("Guard_Center") ?? G("Guard_Yard");
                var all7 = new List<GuardAI>(GuardAI.All); foreach (var o in all7) if (o != null && o != g) o.enabled = false;
                Vector3 c = OnNav(gate); Put(c.x, c.z, false); pl.transform.rotation = Quaternion.LookRotation(Vector3.right);
                var tc = Tc(); if (tc != null) tc.SnapBehindPlayer();
                Warp(g, OnNav(c - Vector3.right * 6f)); yield return 0.3f;
                g.JoinCombat(pl.transform.position); yield return 0.4f;
                L($"10번 뒤 경고(경비 뒤 6m, 경보): 「{UiText("behindWarn")}」");
                Warp(g, OnNav(c - Vector3.right * 2f)); yield return 0.1f;
                var cam = Camera.main; string row = "";
                for (int i = 0; i < 6; i++)
                {
                    yield return 0.5f;
                    Vector3 back = Flat(cam.transform.position - pl.transform.position).normalized, fw = Flat(pl.transform.forward).normalized;
                    row += FormattableString.Invariant($" {0.5f * (i + 1):0.0}초:카메라-주인공앞 {Vector3.Angle(-back, fw):0}°");
                    if (i == 1) Shot5("7_cam_engage");
                }
                L("7번 카메라(0° = 주인공 등 뒤에서 주인공 앞쪽을 봄, 90° 넘으면 얼굴 쪽):" + row);
                // 8번: 경비 정면 4m에서 머리 위 표시(전투)
                pl.transform.rotation = Quaternion.LookRotation(Flat(g.transform.position - pl.transform.position)); if (tc != null) tc.SnapBehindPlayer(); yield return 0.8f;
                Shot5("8_indicator_fight");
                foreach (var o in all7) if (o != null) o.enabled = true;
            }
            Fight = false;

            // ---- 9번: 출입문 안쪽 경비 대기점과 길목 거리 ----
            foreach (var x in Night(1, "9번: 출입문 → 기록판 길(z -4.4)과 경비 순찰점 거리")) yield return x;
            yield return 1f;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.patrolPoints == null) continue;
                float best = 99f; string pts = "";
                foreach (var p in g.patrolPoints) if (p != null) { best = Mathf.Min(best, SegDist(Flat(p.position), Flat(gate), Flat(board))); pts += F(p.position); }
                if (best < 12f) L(FormattableString.Invariant($"9번 {g.name} [{g.callSign}] 순찰점{pts} — 길까지 가장 가까운 순찰점 {best:0.0}m"));
            }
            L("고침5 끝");
        }

        static float MaxDist(List<Vector3> ps, Vector3 c) { float m = 0f; foreach (var p in ps) m = Mathf.Max(m, Flat(p - c).magnitude); return m; }
        static float SegDist(Vector3 p, Vector3 a, Vector3 b) { Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); return (p - (a + ab * t)).magnitude; }

        public static IEnumerable<float> FixMisc()
        {
            foreach (var d in new[] { 7f, 20f })
            {
                foreach (var x in Night(1, $"휘파람: 초소 경비 등 뒤 {d}m에서")) yield return x;
                yield return 1f;
                var g = G("Guard_Vault"); Vector3 p = g.transform.position - Flat(g.transform.forward).normalized * d;
                Put(p.x, p.z, true); yield return 0.5f;
                bool blew = StealthSkills.Instance != null && StealthSkills.Instance.Whistle(); yield return 0.3f;
                int rings = UnityEngine.Object.FindObjectsByType<WhistleRing>().Length;
                L($"{d}m: 불림 {blew}, 바닥 범위 고리 {rings}개, 들은 경비 {StealthSkills.LastWhistleHeard}명, 안내 「{Gm.Banner}」"); yield return 2.5f;
                L($"  3초 뒤 초소 경비 {At(g)}");
            }
            foreach (var x in Night(1, "권총 경비: 경보 상태로 6m에서 겨누다 내가 4.2m에 멈춰 서면 다가오는가")) yield return x;
            yield return 1f;
            GuardAI gun = null; foreach (var g in GuardAI.All) if (g != null && g.GetComponent<GuardPistol>() != null && g.name != "Guard_Vault") { gun = g; break; }
            if (gun == null) L("권총 경비 없음");
            else
            {
                Vector3 f = Flat(gun.transform.forward).normalized, p = gun.transform.position + f * 6f;
                Put(p.x, p.z, false); gun.JoinCombat(pl.transform.position); yield return 2.5f;
                L($"6m: {At(gun)} 권총 뽑음 {gun.GetComponent<GuardPistol>().IsDrawn} 거리 {Flat(gun.transform.position - pl.transform.position).magnitude:0.0}m");
                Vector3 q = gun.transform.position + Flat(pl.transform.position - gun.transform.position).normalized * 4.2f; Put(q.x, q.z, false);
                string row = ""; float t0 = Time.time; float minD = 99f;
                while (Time.time - t0 < 10f) { yield return 1f; float dd = Flat(gun.transform.position - pl.transform.position).magnitude; minD = Mathf.Min(minD, dd); row += FormattableString.Invariant($" {Time.time - t0:0}초:{dd:0.0}m{(gun.GetComponent<GuardPistol>().IsDrawn ? "총" : "")}{(gun.Combat.Engaged ? "근접" : "")}"); }
                L($"4.2m에 선 뒤 10초: 가장 가까이 {minD:0.0}m |{row}");
            }
            foreach (var x in Night(1, "전투 이탈: 경비와 싸우다 5초 달려 도망 → 전투 상태 · 체력 회복")) yield return x;
            yield return 1f;
            var pc = PlayerCombat.Instance; var gw = G("Guard_West");
            { Vector3 f = Flat(gw.transform.forward).normalized, p = gw.transform.position + f * 1.6f; Put(p.x, p.z, false); }
            gw.JoinCombat(pl.transform.position); float h0 = Time.time; while (pc.HitsTaken < 1 && Time.time - h0 < 12f) yield return 0.1f;
            L($"한 대 맞음: 체력 {pc.Health:0}, 전투 {pc.InCombat}");
            Vector3 away = Flat(pl.transform.position - gw.transform.position).normalized;
            pl.VirtualMoveIsWorld = true; pl.VirtualRun = true; pl.VirtualMove = new Vector2(away.x, away.z);
            string rr = ""; float r0 = Time.time;
            while (Time.time - r0 < 5f) { yield return 1f; rr += FormattableString.Invariant($" {Time.time - r0:0}초:전투 {pc.InCombat} {Flat(gw.transform.position - pl.transform.position).magnitude:0.0}m {gw.State}"); }
            pl.VirtualRun = false; pl.VirtualMove = Vector2.zero;
            L($"5초 달림:{rr}");
            float hp = pc.Health; yield return 10f;
            L($"멈추고 10초 뒤: 전투 {pc.InCombat}, 체력 {hp:0} → {pc.Health:0}, 경비 {At(gw)}");
        }

        /// <summary>첫째 밤 시작 자리 둘레 통행 지도(# 막힘, . 빈 바닥, ~ 바닥 없음, S 시작), 경비 목록 · 모델, 앉아 걷기 · 걷기 · 순찰 실측 속도</summary>
        public static IEnumerable<float> Survey()
        {
            foreach (var x in Night(1, "조사: 첫째 밤 첫 시작")) yield return x;
            yield return 1.5f;
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                var an = g.GetComponentInChildren<Animator>();
                string pts = ""; if (g.patrolPoints != null) foreach (var p in g.patrolPoints) if (p != null) pts += F(p.position);
                L($"{g.name} [{g.callSign}] 자리 {F(g.transform.position)} 방향 {g.transform.eulerAngles.y:0} 모델 {(an != null && an.avatar != null ? an.avatar.name : "-")} 방호복 {(g.Combat != null && g.Combat.Armored)} 순찰 {g.patrolSpeed:0.00} 시야 {g.viewDistance:0.0} 초소 {g.stationary} 순찰점 {pts}");
            }
            L($"주인공 자리 {F(pl.transform.position)} 방향 {pl.transform.eulerAngles.y:0} 앉아 걷기 설정 {pl.crouchSpeed:0.00} 걷기 {pl.walkSpeed:0.00}");
            var sb = new StringBuilder();
            for (float z = 19f; z >= -6f; z -= 0.5f)
            {
                sb.Append(FormattableString.Invariant($"{z,6:0.0} "));
                for (float xx = -62f; xx <= -38f; xx += 0.5f)
                {
                    Vector3 f = new Vector3(xx, 0.05f, z);
                    char ch;
                    if (Mathf.Abs(xx - (-52f)) < 0.26f && Mathf.Abs(z - 14f) < 0.26f) ch = 'S';
                    else if (!Physics.Raycast(f + Vector3.up * 1.0f, Vector3.down, out var gh, 2.2f, ~0, QueryTriggerInteraction.Ignore)) ch = '~';
                    else
                    {
                        bool blocked = false;
                        foreach (var c in Physics.OverlapCapsule(f + Vector3.up * 0.5f, f + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                            if (c.GetComponentInParent<GuardAI>() == null && c.GetComponentInParent<PlayerController>() == null) { blocked = true; break; }
                        ch = blocked ? '#' : '.';
                    }
                    sb.Append(ch);
                }
                sb.AppendLine();
            }
            log.AppendLine("  통행 지도 x -62 → -38 (0.5m 칸), 위 = 북쪽 z 19:"); log.Append(sb);
            // 이름에 Container가 든 충돌체 범위
            foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>())
            {
                var b = c.bounds; if (b.center.x > -38f || b.center.x < -64f || b.center.z < -6f || b.center.z > 20f || c.isTrigger) continue;
                string n = c.transform.root.name + "/" + c.name; Transform t = c.transform; while (t != null && !t.name.StartsWith("Pier")) t = t.parent; if (t != null) n = t.name + "/" + c.name;
                if (b.size.x * b.size.z < 0.8f) continue;
                L($"충돌체 {n} x {b.min.x:0.00}~{b.max.x:0.00} z {b.min.z:0.00}~{b.max.z:0.00} y {b.min.y:0.00}~{b.max.y:0.00}");
            }
            // 속도 실측: 야드 빈 곳에서 남쪽으로 4초(1초 뒤부터 잰다)
            foreach (var (name, crouch) in new[] { ("앉아 걷기", true), ("걷기", false) })
            {
                // 2026-12-25: 야드 (-28,12)에서 남쪽 길은 z 7.4에서 막혀(앉기 · 걷기 둘 다 7.4에서 멈춤) 값이 틀렸다 → 부두 z 1 곧은 빈 길(x -58 → -42, 통행 지도 모두 빈 칸)에서 동쪽으로. 재는 동안 경비는 주인공을 못 본다
                GuardAI.IgnorePlayer = true;
                Put(-58f, 1f, crouch); yield return 0.6f;
                pl.VirtualMoveIsWorld = true; pl.VirtualMove = new Vector2(1f, 0f); yield return 1.0f;
                Vector3 a = pl.transform.position; float t0 = Time.time; yield return 3.0f;
                Vector3 b = pl.transform.position; float sp = new Vector2(b.x - a.x, b.z - a.z).magnitude / Mathf.Max(0.01f, Time.time - t0);
                pl.VirtualMove = Vector2.zero; GuardAI.IgnorePlayer = false;
                L(FormattableString.Invariant($"{name} 실측 {sp:0.00} m/s ({F(a)} → {F(b)}, {Time.time - t0:0.00}초) 앉음={pl.IsCrouching}"));
            }
            // 순찰 실측: 걷는 동안 평균 속도
            var sum = new Dictionary<GuardAI, float[]>();
            float s0 = Time.time;
            while (Time.time - s0 < 12f)
            {
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut || g.State != GuardState.Patrol) continue;
                    var ag = g.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag == null || !ag.enabled) continue;
                    float v = new Vector2(ag.velocity.x, ag.velocity.z).magnitude; if (v < 0.3f) continue;
                    if (!sum.TryGetValue(g, out var a2)) sum[g] = a2 = new float[2];
                    a2[0] += v; a2[1] += 1f;
                }
                yield return 0.2f;
            }
            foreach (var kv in sum) L(FormattableString.Invariant($"순찰 실측 {kv.Key.name}: 평균 {kv.Value[0] / kv.Value[1]:0.00} m/s ({kv.Value[1]:0}번 잼, 설정 {kv.Key.patrolSpeed:0.00})"));
        }

        /// <summary>2026-12-25 사용자 「처음에 어디로 가는건지 구체적으로 미션이 안보여」: 세 밤 첫 시작에서 작전 카드 · 목표 칸 · 화면 속 목표 표시(앞 · 뒤로 돌아 화면 밖 화살표)를 찍는다</summary>
        public static IEnumerable<float> Mission()
        {
            string Cam() { var c = Camera.main; GameObject m = GameObject.Find("GoalMarker"); var rt = m != null ? m.GetComponent<RectTransform>() : null; var cg = m != null ? m.GetComponent<CanvasGroup>() : null; return c == null ? "카메라 없음" : FormattableString.Invariant($"[카메라 {c.name} ({c.transform.position.x:0.0},{c.transform.position.y:0.0},{c.transform.position.z:0.0}) 방향 {c.transform.eulerAngles.y:0} · 화면 {Screen.width}x{Screen.height} · 표시 {(rt != null ? rt.anchoredPosition.ToString() : "없음")} 투명도 {(cg != null ? cg.alpha : -1f):0.00} · {(GameUI.Instance != null ? GameUI.Instance.GoalDebug : "")}]"); }
            string Objective() { string r = Cam() + " "; foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>()) if (t.isActiveAndEnabled && (t.text.Contains("목표") || t.text.Contains("m"))) r += "「" + t.text.Replace("\n", " / ") + "」 "; return r; }
            SessionState.SetBool("sp.playtest.running", false); // 실제 게임처럼 얼굴 장면 · 밤 제목을 보여 준다
            for (int n = 1; n <= 3; n++)
            {
                foreach (var x in Night(n, $"{n}번째 밤 첫 시작: 작전 카드와 목표 표시")) yield return x;
                float a = Time.time; while (StoryDirector.IntroPlaying && Time.time - a < 14f) yield return 0.1f;
                a = Time.time; while (TitleCard.Showing && Time.time - a < 8f) yield return 0.1f;
                L($"시작 장면 · 밤 제목 끝, 자리 ({pl.transform.position.x:0.0},{pl.transform.position.z:0.0})");
                yield return 0.8f; ShadowProtocolNoteShot.Grab($"mission/n{n}_1_card.png"); L($"카드 때 화면 글: {Objective()}");
                yield return 4.5f; ShadowProtocolNoteShot.Grab($"mission/n{n}_2_after.png"); L($"카드 뒤 화면 글: {Objective()}");
                pl.transform.rotation = Quaternion.Euler(0f, pl.transform.eulerAngles.y + 180f, 0f); { var tc = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : null; if (tc != null) tc.SnapBehindPlayer(); } yield return 1.8f;
                ShadowProtocolNoteShot.Grab($"mission/n{n}_3_back.png"); L($"뒤로 돈 뒤 화면 글: {Objective()}");
            }
            SessionState.SetBool("sp.playtest.running", true);
        }

        /// <summary>시작 얼굴 장면은 그 밤 첫 시도에만 나오는가 + 쪽지 카드가 떠 있는 동안 「살펴보기」 안내가 숨는가(사진 2장)</summary>
        public static IEnumerable<float> Intro()
        {
            IEnumerable<float> Face(string when)
            {
                bool seen = false; float a = Time.time; while (Time.time - a < 2f) { seen |= StoryDirector.IntroPlaying; yield return 0.05f; }
                L($"{when}: 얼굴 장면 {(seen ? "나옴" : "안 나옴")}, 시도 {PlayerBehaviorLog.Attempts}");
                a = Time.time; while (StoryDirector.IntroPlaying && Time.time - a < 12f) yield return 0.1f; L($"조작 {(pl.InputEnabled ? "됨" : "막힘")}");
            }
            string Words(string w = "살펴보기") { string r = ""; foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>()) if (t.isActiveAndEnabled && t.text.Contains(w)) r += t.text; return r == "" ? "없음" : "「" + r + "」"; }
            SessionState.SetBool("sp.playtest.running", false); // 시험 중이면 얼굴 장면을 건너뛰므로 실제 게임처럼 잠깐 끈다(이 시험은 판을 끝내지 않아 기록이 남지 않는다)
            foreach (var x in Night(3, "마지막 밤: 시작 얼굴 장면과 쪽지 카드")) yield return x;
            foreach (var x in Face("첫 시작")) yield return x;
            foreach (var x in Again("처음부터 다시", true)) yield return x;
            L($"밤 제목 {(TitleCard.Showing ? "떠 있음" : "없음")}, 화면의 휘파람 안내 = {Words("휘파람")}"); ShadowProtocolNoteShot.Grab("nights/title_restart.png");
            foreach (var x in Face("처음부터 다시")) yield return x;
            yield return 3f; L($"밤 제목 {(TitleCard.Showing ? "떠 있음" : "없음")}, 화면의 휘파람 안내 = {Words("휘파람")}");
            Put(7f, 15.3f, true); yield return 0.3f; Gm.SaveCheckpoint(3, "서버실");
            foreach (var x in Again("체크포인트에서 다시", false)) yield return x;
            foreach (var x in Face("체크포인트에서 다시")) yield return x;
            SessionState.SetBool("sp.playtest.running", true);
            CodeNote note = null; foreach (var n in UnityEngine.Object.FindObjectsByType<CodeNote>())
                for (int i = 0; i < 24 && note == null; i++)
                {
                    Vector3 p = n.transform.position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (0.8f + 0.3f * (i / 8)); p.y = 0.05f;
                    if (UnityEngine.AI.NavMesh.SamplePosition(p, out var h, 0.25f, UnityEngine.AI.NavMesh.AllAreas) && h.position.y < 0.3f && PuzzleInteractable.Nearest(h.position) == n) { Put(h.position.x, h.position.z, true); note = n; }
                }
            yield return 0.6f; L($"쪽지 {note?.place} 앞 ({pl.transform.position.x:0.0},{pl.transform.position.z:0.0}): 화면의 살펴보기 글 = {Words()}"); ShadowProtocolNoteShot.Grab("nights/card_before.png");
            note?.Read(); yield return 0.9f; L($"쪽지 카드가 떠 있는 동안: 화면의 살펴보기 글 = {Words()}, 손 닿는 안내 = 「{pl.GetComponent<PlayerTools>().Prompt}」"); ShadowProtocolNoteShot.Grab("nights/card_after.png");
            yield return 8f; L($"9초 뒤: 화면의 살펴보기 글 = {Words()}");
        }

        /// <summary>낮은 통로(덕트 · 홀 환기구, 천장 1.35m) 안에서 앉기를 풀면 천장 속으로 일어서는가 + 배전반 앞에 E 안내가 뜨는가</summary>
        public static IEnumerable<float> Low()
        {
            string Body() => FormattableString.Invariant($"앉음={pl.IsCrouching} 키 {pl.CurrentHeight:0.0}m 자리 ({pl.transform.position.x:0.00},{pl.transform.position.y:0.00},{pl.transform.position.z:0.00})");
            foreach (var x in Night(3, "마지막 밤: 배전반 안내와 낮은 통로에서 앉기 풀기")) yield return x;
            Put(4.1f, 16.3f, true); yield return 0.5f; L($"배전반 앞 화면 안내 = 「{pl.GetComponent<PlayerTools>().Prompt}」");
            foreach (var b in UnityEngine.Object.FindObjectsByType<BreakerPanel>()) foreach (int c in b.SolutionCells()) b.Press(c);
            yield return 3f;
            foreach (var (name, x0, z0) in new[] { ("덕트", 5.5f, 18.6f), ("홀 환기구", -15.5f, -7.9f) })
            {
                Put(x0, z0, true); yield return 0.6f; L($"{name} 안에 웅크림: {Body()}");
                pl.VirtualCrouch = false; yield return 1f; L($"{name} 안에서 앉기를 풀고 1초 뒤: {Body()}");
                pl.VirtualMove = Vector2.right; yield return 1.5f; pl.VirtualMove = Vector2.zero; L($"{name}에서 동쪽으로 1.5초 걸은 뒤: {Body()}");
            }
        }

        /// <summary>벽 바로 앞에서 슬라이딩: 막혀 멈춘 뒤에 달리기 동작이 얼마나 남는지(1/60초씩)</summary>
        public static IEnumerable<float> Slide()
        {
            foreach (var x in Night(1, "첫째 밤: 벽 바로 앞에서 슬라이딩")) yield return x;
            var an = pl.GetComponentInChildren<Animator>(); Vector3 wall = Vector3.zero, way = Vector3.zero;
            foreach (var (px, pz) in new[] { (-52f, 14f), (-45f, -12f), (-36f, -6f), (-10f, -3f), (0f, 0f) })
                for (int a = 0; a < 360 && way == Vector3.zero; a += 90)
                {
                    Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward, o = new Vector3(px, 0f, pz); float lo = 99f, hi = 0f;
                    foreach (float h in new[] { 0.4f, 1.2f, 1.8f, 2.4f }) { float r = Physics.SphereCast(o + Vector3.up * h, 0.3f, d, out var hit, 14f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance + 0.3f : 50f; lo = Mathf.Min(lo, r); hi = Mathf.Max(hi, r); }
                    if (lo > 4.5f && hi < 14f && hi - lo < 0.15f) { way = d; wall = o + d * lo; }
                }
            L(FormattableString.Invariant($"벽 자리 ({wall.x:0.0},{wall.z:0.0}) 방향 ({way.x:0},{way.z:0})")); if (way == Vector3.zero) yield break;
            Time.captureDeltaTime = 1f / 60f;
            foreach (float gap in new[] { 1.25f, 1.75f, 3.5f })
            {
                Vector3 from = wall - way * 4.3f; Put(from.x, from.z, false); pl.transform.rotation = Quaternion.LookRotation(way); yield return 0.5f;
                pl.VirtualMove = new Vector2(way.x, way.z); pl.VirtualRun = true; float left = 9f, t = 0f, still = 0f, end = 0f; string row = "";
                for (int i = 0; i < 180 && left > gap; i++) { yield return 0f; left = Vector3.Dot(wall - pl.transform.position, way); }
                bool ok = pl.GetComponent<ParkourController>().TryAction(); pl.VirtualMove = Vector2.zero; pl.VirtualRun = false;
                while (t < 1.2f)
                {
                    yield return 0f; t += Time.deltaTime; float v = pl.PlanarVelocity.magnitude, s = an.GetFloat("Speed");
                    if (v < 0.6f && end == 0f) end = t; if (v < 0.6f && s > 2.5f) still += Time.deltaTime;
                    if ((int)(t * 60f) % 4 == 0) row += FormattableString.Invariant($" {t:0.00}:{v:0.0}/{s:0.0}{(pl.MotionLocked ? "" : "끝")}");
                }
                L(FormattableString.Invariant($"벽 {left:0.00}m 앞에서 슬라이딩(시작됨 {ok}): {end:0.00}초에 멈춤, 멈춘 채 달리기 동작 {still:0.00}초 | 시각:몸 속도/동작 속도{row}"));
            }
            Time.captureDeltaTime = 0f;
        }

        /// <summary>첫째 밤에 들키고 둘째 밤을 깨끗이 끝내면 마지막 밤 경계는</summary>
        public static IEnumerable<float> Level()
        {
            foreach (var (a, b) in new[] { (0, 0), (1, 1), (1, 0), (0, 1) })
            {
                foreach (var x in Night(3, $"첫째 밤 발각 {a}, 둘째 밤 발각 {b} → 마지막 밤", () => { ChapterRunner.Data.detections[1] = a; ChapterRunner.Data.detections[2] = b; })) yield return x;
                string s = ""; foreach (var g in GuardAI.All) if (g != null) s += FormattableString.Invariant($" {g.name}={g.callSign} 시야 {g.viewDistance:0.0}"); L(s.Trim()); yield return 6f;
            }
        }
    }
}

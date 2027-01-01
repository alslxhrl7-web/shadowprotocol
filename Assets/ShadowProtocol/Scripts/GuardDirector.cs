using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 적응형 경비 지휘(Director).
    /// - 플레이어 행동 기록: 위치 히트맵, 엄폐물 사용 시간, 경로(환기구/덕트/캣워크/정면/사무동) 사용 횟수 — 재시도·체크포인트에도 유지.
    /// - 재시도/체크포인트 시작 시와 한 판 안의 경보 후: 자주 쓰는 경로 출구에 감시 배치(한 번에 1명, 동시에 최대 2명 변경 → 5개 경로 중 최소 3개는 열림),
    ///   히트맵이 높은 순찰 지점의 대기 시간 증가, 수색 시 자주 숨던 엄폐물 우선.
    /// - 경보 시 무전으로 마지막 목격 위치 공유, 기절한 경비는 일정 시간 후 동료가 확인, 기절체 발견 시 경보.
    /// - 무전 자막(Radio 이벤트)으로 플레이어에게 알린다.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class GuardDirector : MonoBehaviour
    {
        public static GuardDirector Instance { get; private set; }
        /// <summary>(자막, 표시 시간)</summary>
        public static event Action<string, float> Radio;

        [Serializable]
        public class Adaptation
        {
            public string routeId;
            public string routeLabel;
            public GuardAI guard;
            public Transform[] route;
            public bool post = true;
            public float scanAngle = 45f;
            [Tooltip("자막에 쓰는 동작 설명")]
            public string action = "감시하기 시작했다";
            [Tooltip("0이면 기본 useThreshold")]
            public int threshold;
        }

        public PlayerController player;
        public RouteMarker[] routes;
        [Tooltip("엄폐물(이름으로 기록)")]
        public Transform[] covers;
        public Adaptation[] adaptations;

        [Header("규칙")]
        [Tooltip("이 횟수 이상 쓴 경로에 감시를 붙인다")]
        public int useThreshold = 2;
        [Tooltip("동시에 바뀌어 있는 경비 수 상한(경로 5개 중 최소 3개는 항상 열려 있다)")]
        public int maxAdapted = 2;
        public float koCheckDelay = 60f;
        public const float KoCheckMin = 60f;
        public float alarmRadius = 30f;
        public float alarmDuration = 18f;
        public float heatWaitScale = 2f;

        public float AlarmUntil { get; private set; }
        public bool AlarmActive => Time.time < AlarmUntil;
        public IReadOnlyCollection<string> UsedThisAttempt => usedThisAttempt;

        readonly HashSet<string> usedThisAttempt = new HashSet<string>();
        readonly List<GuardAI> pendingChecks = new List<GuardAI>();
        readonly Dictionary<string, float> coverClaims = new Dictionary<string, float>();
        readonly HashSet<string> loggedCoverSearch = new HashSet<string>();
        readonly Dictionary<GuardAI, string> adaptedGuards = new Dictionary<GuardAI, string>();
        Bounds[] coverBounds;
        float heatTimer, coverTimer, calmTimer;
        bool alertEpisode, inRunAdapted;
        Vector3 alertPos;

        void Awake()
        {
            Instance = this;
            koCheckDelay = Mathf.Max(koCheckDelay, KoCheckMin); // 2026-12-25 Fable 2차 8번 「첫 암살 뒤 숨길 시간: 무전 확인 60초 이상」(씬 저장값 25초를 덮는다)
            GuardAI.KnockedOutEvent += OnKnockedOut;
            GuardAI.BodyFound += OnBodyFound;
            GuardAI.StateChanged += OnStateChanged;
            GameManager.PlayBegan += OnPlayBegan;
            if (covers != null)
            {
                coverBounds = new Bounds[covers.Length];
                for (int i = 0; i < covers.Length; i++) coverBounds[i] = BoundsOf(covers[i]);
            }
        }

        void OnDestroy()
        {
            GuardAI.KnockedOutEvent -= OnKnockedOut;
            GuardAI.BodyFound -= OnBodyFound;
            GuardAI.StateChanged -= OnStateChanged;
            GameManager.PlayBegan -= OnPlayBegan;
            if (Instance == this) Instance = null;
        }

        static Bounds BoundsOf(Transform t)
        {
            if (t == null) return new Bounds();
            var cols = t.GetComponentsInChildren<Collider>();
            if (cols.Length > 0)
            {
                var b = cols[0].bounds;
                for (int i = 1; i < cols.Length; i++) b.Encapsulate(cols[i].bounds);
                return b;
            }
            return new Bounds(t.position, Vector3.one);
        }

        public static void Say(string text, float seconds = 4f)
        {
            Radio?.Invoke(text, seconds);
            Debug.Log("[Director] 자막: " + text);
        }

        static void Log(string line)
        {
            PlayerBehaviorLog.History.Add($"#{PlayerBehaviorLog.Attempts} {line}");
            Debug.Log("[Director] " + line);
        }

        Adaptation Find(string id)
        {
            if (adaptations == null) return null;
            foreach (var a in adaptations) if (a != null && a.routeId == id) return a;
            return null;
        }

        string LabelOf(string id)
        {
            if (routes != null) foreach (var r in routes) if (r != null && r.routeId == id) return r.label;
            var a = Find(id);
            return a != null ? a.routeLabel : id;
        }

        // ---------------- 시도 시작(재시도·체크포인트 포함) ----------------

        /// <summary>동시에 바꿀 수 있는 경비 수: 설정값과 「넘어온 배운 것」 상한(첫째 밤에서 넘어오면 1) 중 작은 것</summary>
        int MaxAdapted => Mathf.Min(maxAdapted, PlayerBehaviorLog.LearnCap);

        /// <summary>시험 기록용: 세 번 쓰러져 잊은 감시 경로 이름(없으면 null)</summary>
        public static string ForgotRoute;
        void OnPlayBegan()
        {
            // 2026-12-25 Fable 블라인드 평가 4번: 다시 할 때 실패한 판에서 배운 것을 쌓지 않는다(밤 첫 시도 때 기록으로 되돌림). 메뉴에서 고른 판(실제 게임)만
            if (Chapters.ChapterRunner.FromMenu)
            {
                if (!PlayerBehaviorLog.NightSnapshot) PlayerBehaviorLog.TakeNightSnapshot();
                else { PlayerBehaviorLog.RestoreNightSnapshot(); Debug.Log($"[Director] 다시 시작: 배운 것을 밤 시작 때로 되돌림(감시 {PlayerBehaviorLog.Applied.Count}곳)"); }
            }
            // 2026-12-26 Fable 4차 10번: 같은 체크포인트에서 세 번 쓰러지면(세 번째 다시 시작) 배운 것 하나를 잊는다
            var gmi = GameManager.Instance;
            if (gmi != null && gmi.StartedFromCheckpoint && CheckpointData.Retries > 0 && CheckpointData.Retries % 3 == 0)
            {
                string label = null;
                string forgot = PlayerBehaviorLog.ForgetOne();
                if (forgot != null) label = LabelOf(forgot);
                ForgotRoute = label;
                if (label != null) { Log($"세 번 쓰러짐: 경비가 {Josa.Eul(label)} 감시하던 것을 풀었다"); Say($"경비가 배운 것 하나를 잊었다: {label} 감시 해제", 4.5f); }
            }
            usedThisAttempt.Clear();
            inRunAdapted = false;
            adaptedGuards.Clear();
            // 체크포인트가 경로 표시 영역 안이면 그 경로를 다시 쓴 것으로 세지 않는다
            if (player != null && routes != null)
                foreach (var r in routes)
                    if (r != null && r.Contains(player.transform.position + Vector3.up * 0.5f)) usedThisAttempt.Add(r.routeId);

            PlayerBehaviorLog.Applied.RemoveAll(id => { var a = Find(id); return a != null && Chapters.NightLayout.Keeps(a.guard); }); // 밤 배치가 자리를 정한 경비는 「감시 중」이라고 알리지 않는다
            // 1) 새 적응 후보: 기준 이상 쓴 경로 중 가장 많이 쓴 곳(한 번에 1명만 바꾼다)
            string best = null;
            int bestUses = 0;
            foreach (var kv in PlayerBehaviorLog.RouteUses)
            {
                if (PlayerBehaviorLog.Applied.Contains(kv.Key)) continue;
                var a = Find(kv.Key);
                if (a == null || a.guard == null || Held(a) || PlayerBehaviorLog.Applied.Exists(id => Find(id)?.guard == a.guard)) continue; // 이미 다른 길을 맡은 경비를 고르면 아무도 못 옮긴다
                if (kv.Value < (a.threshold > 0 ? a.threshold : useThreshold)) continue;
                if (kv.Value > bestUses) { best = kv.Key; bestUses = kv.Value; }
            }
            if (best != null && PlayerBehaviorLog.Applied.Count >= MaxAdapted)
            {
                // 상한: 이미 2명이 바뀌어 있으면 덜 쓰는 경로의 감시를 풀고 옮긴다
                string least = null;
                int leastUses = int.MaxValue;
                foreach (var id in PlayerBehaviorLog.Applied)
                {
                    int u = PlayerBehaviorLog.Uses(id);
                    if (u < leastUses) { least = id; leastUses = u; }
                }
                if (least != null && bestUses > leastUses)
                {
                    PlayerBehaviorLog.Applied.Remove(least);
                    Log($"감시 해제: {LabelOf(least)} (덜 쓰는 경로) → 원래 순찰로 복귀");
                }
                else best = null;
            }

            // 2) 지난 시도에서 정한 배치를 다시 적용
            foreach (var id in PlayerBehaviorLog.Applied)
            {
                var a = Find(id);
                if (!Held(a)) Apply(a, true);
            }

            // 3) 새 적응 적용
            if (best != null)
            {
                var a = Find(best);
                if (PlayerBehaviorLog.Applied.Count < MaxAdapted && !adaptedGuards.ContainsKey(a.guard))
                {
                    PlayerBehaviorLog.Applied.Add(best);
                    Apply(a, true);
                    Log($"재시도 적응: '{a.routeLabel}' 사용 {bestUses}회 → {a.guard.callSign} 배치 변경");
                    Say($"[무전] 지휘: 침입자가 {Josa.Eul(a.routeLabel)} 자주 쓴다. {a.guard.callSign}, 그쪽을 맡아라.", 4f);
                    Say($"경비가 {Josa.Eul(a.routeLabel)} {a.action}", 5f);
                }
            }
            else if (PlayerBehaviorLog.Applied.Count > 0)
            {
                var labels = new List<string>();
                foreach (var id in PlayerBehaviorLog.Applied) if (!Held(Find(id))) labels.Add(LabelOf(id));
                if (labels.Count > 0) Say("경비 배치 유지: " + string.Join(", ", labels) + " 감시 중", 4f);
            }

            // 4) 히트맵: 자주 머물러 곳 근처 순찰 지점에서 더 오래 머문다(바뀌지 않은 경비만)
            if (!Chapters.ChapterRunner.FromMenu) ApplyHeatWeights(); // 밤을 고른 판은 순찰이 정해진 뒤에(ChapterRunner)
        }

        public bool IsAdapted(GuardAI g) => adaptedGuards.ContainsKey(g);

        /// <summary>이번 시도에는 맡기지 않는 자리: 밤 배치가 정한 경비, 그리고 다시 시작하는 자리 코앞(체크포인트를 저장할 때와 같은 6m). 2026-12-24: 덕트 초소가 서버실 체크포인트 바로 앞이라 다시 시작할 때마다 1초 만에 들켰다</summary>
        static bool Held(Adaptation a) => a != null && (Chapters.NightLayout.Keeps(a.guard) || (CheckpointData.Has && Vector3.Distance(a.route[0].position, CheckpointData.Position) < 6f));

        void Apply(Adaptation a, bool warp)
        {
            if (a == null || a.guard == null || a.route == null || a.route.Length == 0) return;
            if (adaptedGuards.ContainsKey(a.guard)) return;
            adaptedGuards[a.guard] = a.routeId;
            var route = a.route;
            if (warp && !a.post) // 다시 시작하는 자리를 가장 늦게 보는 점부터(밤 배치와 같은 규칙)
            {
                int first = Chapters.NightLayout.SafestStart(a.guard, Array.ConvertAll(a.route, p => p.position));
                route = new Transform[a.route.Length];
                for (int i = 0; i < route.Length; i++) route[i] = a.route[(first + i) % route.Length];
            }
            a.guard.SetPatrolRoute(route, a.post, a.scanAngle);
            // 목적지가 잠긴 보안문 안쪽(서버실)이면 경비는 출입증으로 문을 지나간다
            if (a.route[0].position.x > 5.5f && a.route[0].position.z > 11.5f)
                foreach (var d in FindObjectsByType<SecurityDoor>()) d.guardOverride = true;
            if (warp)
            {
                var agent = a.guard.GetComponent<NavMeshAgent>();
                if (agent != null && agent.isOnNavMesh) agent.Warp(route[0].position);
                else a.guard.transform.position = route[0].position;
                a.guard.transform.rotation = Quaternion.Euler(0f, route[0].eulerAngles.y, 0f);
            }
            var drv = a.guard.GetComponentInChildren<CharacterAnimDriver>();
            if (drv != null) drv.Talk(2.5f);
        }

        public void ApplyHeatWeights()
        {
            if (PlayerBehaviorLog.Heat.Count == 0) return;
            // 2026-12-25 Fable 4번: 상한(LearnCap)이 있으면 경로 감시와 합쳐 그 수까지만, 머문 시간이 긴 경비부터
            int room = PlayerBehaviorLog.LearnCap == int.MaxValue ? int.MaxValue : Mathf.Max(0, PlayerBehaviorLog.LearnCap - adaptedGuards.Count);
            var order = new List<GuardAI>();
            foreach (var g in GuardAI.All) if (g != null && g.patrolPoints != null) order.Add(g);
            if (room != int.MaxValue) order.Sort((x, y) => MaxHeat(y).CompareTo(MaxHeat(x)));
            foreach (var g in order)
            {
                if (g == null || g.stationary || adaptedGuards.ContainsKey(g) || g.patrolPoints == null || g.patrolPoints.Length < 2) continue;
                if (room <= 0) break;
                int bestI = -1;
                float bestHeat = 0f;
                for (int i = 0; i < g.patrolPoints.Length; i++)
                {
                    if (g.patrolPoints[i] == null) continue;
                    float h = HeatNear(g.patrolPoints[i].position, 6f);
                    if (h > bestHeat) { bestHeat = h; bestI = i; }
                }
                if (bestI < 0 || bestHeat < 8f) continue;
                var scale = new float[g.patrolPoints.Length];
                for (int i = 0; i < scale.Length; i++) scale[i] = g.designWaitScale != null && i < g.designWaitScale.Length ? g.designWaitScale[i] : 1f;
                scale[bestI] = Mathf.Max(scale[bestI], heatWaitScale);
                g.pointWaitScale = scale;
                if (room != int.MaxValue) room--;
                Log($"순찰 강화: {g.callSign} → {ZoneName(g.patrolPoints[bestI].position)} 지점 대기 {heatWaitScale:0.#}배 (침입자가 머문 시간 {bestHeat:0}초)");
            }
        }

        static float MaxHeat(GuardAI g)
        {
            float m = 0f;
            if (g.patrolPoints != null) foreach (var p in g.patrolPoints) if (p != null) m = Mathf.Max(m, HeatNear(p.position, 6f));
            return m;
        }

        static float HeatNear(Vector3 p, float radius)
        {
            float sum = 0f;
            foreach (var kv in PlayerBehaviorLog.Heat)
            {
                Vector3 c = PlayerBehaviorLog.CellCenter(kv.Key);
                c.y = p.y;
                if ((c - p).sqrMagnitude <= radius * radius) sum += kv.Value;
            }
            return sum;
        }

        // ---------------- 매 프레임 기록 ----------------

        void Update()
        {
            if (!GameManager.GameplayActive || player == null) return;
            if (TutorialStage.Active) return; // 2026-12-27 10차: 기본 조작 연습 동안은 경로 · 머문 곳 · 경보를 배우지 않는다
            float dt = Time.deltaTime;
            Vector3 pos = player.transform.position;

            if (routes != null && !Chapters.NightLayout.Closed) // 첫째 밤: 닫힌 셔터 앞에 선 것은 길을 쓴 것이 아니다
            {
                Vector3 probe = pos + Vector3.up * 0.5f;
                foreach (var r in routes)
                {
                    if (r == null || usedThisAttempt.Contains(r.routeId) || !r.Contains(probe)) continue;
                    usedThisAttempt.Add(r.routeId);
                    PlayerBehaviorLog.RouteUses[r.routeId] = PlayerBehaviorLog.Uses(r.routeId) + 1;
                    Log($"경로 사용: {r.label} (누적 {PlayerBehaviorLog.Uses(r.routeId)}회)");
                }
            }

            heatTimer += dt;
            if (heatTimer >= 0.5f)
            {
                var cell = PlayerBehaviorLog.Cell(pos);
                PlayerBehaviorLog.Heat.TryGetValue(cell, out float h);
                PlayerBehaviorLog.Heat[cell] = h + heatTimer;
                heatTimer = 0f;
            }

            coverTimer += dt;
            if (coverTimer >= 0.25f)
            {
                if (player.IsCrouching && covers != null && coverBounds != null)
                {
                    for (int i = 0; i < covers.Length; i++)
                    {
                        if (covers[i] == null) continue;
                        var b = coverBounds[i];
                        b.Expand(new Vector3(2.2f, 0f, 2.2f));
                        Vector3 q = pos;
                        q.y = b.center.y;
                        if (!b.Contains(q)) continue;
                        string n = covers[i].name;
                        PlayerBehaviorLog.CoverSeconds.TryGetValue(n, out float s);
                        PlayerBehaviorLog.CoverSeconds[n] = s + coverTimer;
                        PlayerBehaviorLog.CoverHidePos[n] = pos;
                        break;
                    }
                }
                coverTimer = 0f;
            }

            // 기절한 경비 무전 확인
            for (int i = pendingChecks.Count - 1; i >= 0; i--)
            {
                var ko = pendingChecks[i];
                if (ko == null || ko.BodyDiscovered) { pendingChecks.RemoveAt(i); continue; }
                if (Time.time < ko.KnockedOutTime + koCheckDelay) continue;
                pendingChecks.RemoveAt(i);
                DispatchCheck(ko);
            }

            // 경보가 끝나면(아무도 추격 중이 아니면) 그 위치에서 가까운 경로를 보강
            bool anyAlert = false;
            foreach (var g in GuardAI.All) if (!g.IsKnockedOut && g.State == GuardState.Alert) { anyAlert = true; break; }
            if (alertEpisode)
            {
                if (anyAlert) calmTimer = 0f;
                else
                {
                    calmTimer += dt;
                    if (calmTimer > 3f)
                    {
                        alertEpisode = false;
                        AdaptAfterAlert(alertPos);
                    }
                }
            }
        }

        void OnStateChanged(GuardAI g, GuardState prev, GuardState next)
        {
            if (TutorialStage.Active) return;
            if (next == GuardState.Alert && GameManager.GameplayActive)
            {
                alertEpisode = true;
                alertPos = g.LastKnownPosition;
                calmTimer = 0f;
            }
        }

        void AdaptAfterAlert(Vector3 where)
        {
            if (inRunAdapted || routes == null) return;
            RouteMarker nearest = null;
            float best = 18f;
            foreach (var r in routes)
            {
                if (r == null || PlayerBehaviorLog.Applied.Contains(r.routeId)) continue;
                float d = Vector3.Distance(new Vector3(where.x, r.transform.position.y, where.z), r.transform.position);
                // 이번 판에 쓴 경로를 우선
                if (usedThisAttempt.Contains(r.routeId)) d *= 0.6f;
                if (d < best) { best = d; nearest = r; }
            }
            if (nearest == null) return;
            var a = Find(nearest.routeId);
            if (a == null || a.guard == null || a.guard.IsKnockedOut || adaptedGuards.ContainsKey(a.guard) || Chapters.NightLayout.Keeps(a.guard)) return; // 밤 배치가 막고 있는 길이면 그대로(먼 길로 옮기면 무전이 거짓말이 된다)
            if (PlayerBehaviorLog.Applied.Count >= MaxAdapted) return;
            inRunAdapted = true;
            PlayerBehaviorLog.Applied.Add(a.routeId);
            Apply(a, false);
            Log($"경보 후 적응: 경보 위치({ZoneName(where)}) 근처 '{a.routeLabel}' → {a.guard.callSign} 배치 변경");
            Say($"[무전] 지휘: 침입자가 {a.routeLabel} 쪽으로 움직였다. {a.guard.callSign}, 그쪽을 막아라.", 4f);
            Say($"경비가 {Josa.Eul(a.routeLabel)} {a.action}", 5f);
        }

        // ---------------- 무전·기절·경보 ----------------

        public void OnAlertShared(GuardAI from, Vector3 pos, int heard)
        {
            if (TutorialStage.Active) return; // 연습 상대의 무전은 없다
            Say($"[무전] {from.callSign}: 침입자 발견! {ZoneName(pos)}. 마지막 위치 공유" + (heard > 0 ? $" ({heard}명 수신)" : ""), 3.5f);
            var drv = from.GetComponentInChildren<CharacterAnimDriver>();
            if (drv != null) drv.Talk(2f);
        }

        void OnKnockedOut(GuardAI g)
        {
            if (TutorialStage.Active) return; // 연습 상대의 무전 확인은 하지 않는다
            if (!pendingChecks.Contains(g)) pendingChecks.Add(g);
            Log($"{(g.IsDead ? "죽음" : "기절")}: {g.callSign}, {ZoneName(g.transform.position)}에서 — {koCheckDelay:0}초 뒤 무전 확인 예정");
        }

        void DispatchCheck(GuardAI ko)
        {
            GuardAI best = null;
            float bestD = float.MaxValue;
            foreach (var g in GuardAI.All)
            {
                if (g == ko || g.IsKnockedOut || g.State == GuardState.Alert) continue;
                float d = Vector3.Distance(g.transform.position, ko.KnockedOutPosition);
                if (g.State != GuardState.Patrol) d += 15f;
                if (g.stationary) d += 14f; // 초소 경비는 자리를 잘 비우지 않는다
                if (d < bestD) { bestD = d; best = g; }
            }
            if (best == null) return;
            best.Investigate(ko.KnockedOutPosition);
            var drv = best.GetComponentInChildren<CharacterAnimDriver>();
            if (drv != null) drv.Talk(3f);
            Say($"[무전] {best.callSign}: {ko.callSign}, 응답하라… 응답이 없다. 확인하러 간다.", 4f);
            if (ko.BodyHidden) StartCoroutine(CheckFails(best, ko)); // 2026-12-25 2차 8번: 숨긴 몸이면 가 봐도 못 찾는다
            Log($"무전 확인: {ko.callSign} 응답 없음 → {Josa.I(best.callSign)} {ZoneName(ko.KnockedOutPosition)} 확인");
        }

        /// <summary>숨긴 몸을 확인하러 간 경비: 그 자리에 닿거나 20초가 지나도 못 찾으면 「이상 없음」(확인 실패)</summary>
        System.Collections.IEnumerator CheckFails(GuardAI checker, GuardAI body)
        {
            float t0 = Time.time;
            while (Time.time - t0 < 20f && checker != null && !checker.IsKnockedOut && !body.BodyDiscovered && Vector3.Distance(checker.transform.position, body.KnockedOutPosition) > 2.5f) yield return new WaitForSeconds(0.5f);
            if (checker == null || checker.IsKnockedOut || body.BodyDiscovered || !body.BodyHidden) yield break;
            yield return new WaitForSeconds(2f);
            if (body.BodyDiscovered) yield break;
            CheckFailed++;
            Say($"[무전] {checker.callSign}: {body.callSign} 자리엔 아무도 없다. 자리 비운 모양이다. 이상 없음.", 4f);
            Log($"무전 확인 실패: {Josa.I(checker.callSign)} 숨긴 {Josa.Eul(body.callSign)} 못 찾음");
        }
        public static int CheckFailed; // 시험 기록용

        void OnBodyFound(GuardAI finder, GuardAI body)
        {
            if (TutorialStage.Active) return;
            AlarmUntil = Time.time + Mathf.Max(alarmDuration, GuardAI.BodySearchSeconds); // 2026-12-26 Fable 5차 3번: 「경보 발령」 표시도 수색이 이어지는 동안
            int n = 0;
            // 2026-12-25 Fable 3차 3번 「마지막 위치 주변을 둘씩 뒤지기」: 경보 반경 안 경비는 모두 40초 이상 수색, 반경 안에 아무도 없으면 가장 가까운 경비(40m 안) 한 명이 짝으로 온다
            GuardAI partner = null; float best = 40f * 40f;
            foreach (var g in GuardAI.All)
            {
                if (g == finder || g == body || g.IsKnockedOut) continue;
                float d2 = (g.transform.position - body.transform.position).sqrMagnitude;
                if (d2 > alarmRadius * alarmRadius) { if (d2 < best && g.State != GuardState.Alert) { best = d2; partner = g; } continue; }
                g.ReceiveAlarm(body.transform.position, GuardAI.BodySearchSeconds);
                n++;
            }
            if (n == 0 && partner != null) { partner.ReceiveAlarm(body.transform.position, GuardAI.BodySearchSeconds); n++; }
            var drv = finder.GetComponentInChildren<CharacterAnimDriver>();
            if (drv != null) drv.Talk(3f);
            Say($"[무전] {finder.callSign}: {Josa.I(body.callSign)} {(body.IsDead ? "죽어 있다" : "쓰러져 있다")}! 경보 발령, 전원 수색!", 4.5f);
            Log($"{(body.IsDead ? "시체 발견" : "기절한 경비 발견")}: {Josa.I(finder.callSign)} {body.callSign} 발견 → 경보, {n}명 수색 합류");
            var am = AudioManager.Instance;
            if (am != null) am.PlayAt(am.guardAlert, finder.transform.position + Vector3.up * 2f, 1f, 2f, 40f);
        }

        /// <summary>수색 시작 지점: 마지막 목격 위치 근처에서 플레이어가 자주 숨던 엄폐물</summary>
        public Vector3? PreferredSearchPoint(Vector3 lastKnown, GuardAI guard)
        {
            string best = null;
            float bestSec = 2f;
            foreach (var kv in PlayerBehaviorLog.CoverSeconds)
            {
                if (kv.Value < bestSec) continue;
                if (!PlayerBehaviorLog.CoverHidePos.TryGetValue(kv.Key, out Vector3 hp)) continue;
                if (Vector3.Distance(hp, lastKnown) > 15f) continue;
                if (coverClaims.TryGetValue(kv.Key, out float until) && Time.time < until) continue;
                best = kv.Key;
                bestSec = kv.Value;
            }
            if (best == null) return null;
            Vector3 p = PlayerBehaviorLog.CoverHidePos[best];
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) return null;
            coverClaims[best] = Time.time + 12f;
            if (loggedCoverSearch.Add(best))
                Log($"수색: {Josa.I(guard.callSign)} 네가 자주 숨던 {CoverLabel(best, p)} 뒤부터 확인({PlayerBehaviorLog.CoverSeconds[best]:0}초 숨어 있던 곳)"); // 2026-12-26 Fable 4차 10번: 내부 이름(Container_Y3) 대신 사람 말로
            return hit.position;
        }

        /// <summary>퍼즐 사용 기록(시도당 1회). 자주 쓰는 퍼즐 장치는 경비 순찰 지점으로 추가된다.</summary>
        public void RecordPuzzleUse(string id, string label)
        {
            if (string.IsNullOrEmpty(id) || usedThisAttempt.Contains(id)) return;
            usedThisAttempt.Add(id);
            PlayerBehaviorLog.RouteUses[id] = PlayerBehaviorLog.Uses(id) + 1;
            Log($"퍼즐 사용: {label} (누적 {PlayerBehaviorLog.Uses(id)}회)");
        }

        /// <summary>연습에서 울린 경보를 지운다</summary>
        public void TutorialClearAlarm() { AlarmUntil = 0f; alertEpisode = false; calmTimer = 0f; }

        /// <summary>보안 장치 경보(레이저 등): 사이렌 + 무전 자막</summary>
        public void RaiseAlarm(Vector3 pos, string radio)
        {
            AlarmUntil = Mathf.Max(AlarmUntil, Time.time + alarmDuration); // 2026-12-26 Fable 6차 7번: 이어진 경보가 시체 경보(90초)를 줄이지 않게
            Say(radio, 4f);
            Log($"보안 경보: {ZoneName(pos)}");
            alertEpisode = true;
            alertPos = pos;
            calmTimer = 0f;
        }

        /// <summary>엄폐물 내부 이름(Container_Y3 등)을 화면에 쓸 말로: 「야드 북쪽 컨테이너」</summary>
        static string CoverLabel(string n, Vector3 at)
        {
            string k = n ?? "";
            string kind = k.StartsWith("Container") ? "컨테이너" : k.Contains("Crate") || k.Contains("Box") ? "상자" : k.Contains("Pallet") ? "팔레트"
                : k.Contains("Shelf") || k.Contains("Rack") ? "선반" : k.Contains("Desk") ? "책상" : k.Contains("Forklift") ? "지게차" : k.Contains("Barrel") || k.Contains("Drum") ? "드럼통" : "엄폐물";
            return ZoneName(at) + " " + kind;
        }

        public static string ZoneName(Vector3 p)
        {
            if (p.y > 2.4f && OnCatwalk(p)) return "캣워크";
            if (p.x < -15.5f) return p.z < 0f ? "야드 남쪽" : "야드 북쪽";
            if (p.z > 11.5f) return p.x > 5.5f ? "서버실" : "사무동";
            return p.x < 0f ? "메인 홀 서쪽" : "메인 홀 동쪽";
        }

        static readonly List<Bounds> catwalkBounds = new List<Bounds>();
        static UnityEngine.SceneManagement.Scene catwalkScene;
        static bool catwalkFound;

        /// <summary>
        /// 2026-12-29 B2 「야드 컨테이너(2.59m) 위에서 들키면 무전이 『캣워크』」: 높이(2.4m)만 보지 않고, 씬 Level/Catwalk 충돌체(데크 · 경사로 · 난간,
        /// 데크 y 3.2 · x −14~15 · z −11~−9.2) 가까이(수평 0.6m 안, 윗면 + 2.3m 안)일 때만 캣워크로 친다. 컨테이너 · 선반 위는 아래 구역 이름(야드 남쪽 등).
        /// Level/Catwalk가 없는 씬에서는 캣워크로 치지 않는다. 씬이 바뀌면 다시 찾는다
        /// </summary>
        static bool OnCatwalk(Vector3 p)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!catwalkFound || sc != catwalkScene)
            {
                catwalkScene = sc; catwalkFound = true;
                catwalkBounds.Clear();
                var cw = GameObject.Find("Level/Catwalk");
                if (cw != null)
                    foreach (var c in cw.GetComponentsInChildren<Collider>(true))
                        if (c != null && !c.isTrigger) catwalkBounds.Add(c.bounds);
            }
            for (int i = 0; i < catwalkBounds.Count; i++)
            {
                Bounds b = catwalkBounds[i];
                if (p.x > b.min.x - 0.6f && p.x < b.max.x + 0.6f && p.z > b.min.z - 0.6f && p.z < b.max.z + 0.6f
                    && p.y > b.min.y - 0.3f && p.y < b.max.y + 2.3f) return true;
            }
            return false;
        }
    }
}

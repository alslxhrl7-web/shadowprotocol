using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 서버실 데이터 코어 앞 레이저 격자: 빔 4줄이 정해진 순서(판마다 무작위, 예 1-3-2-4)로 한 줄씩 꺼진다(한 박자 1초, 박자음).
    /// 꺼진 줄만 지날 수 있고, 켜진 빔에 닿으면 경보(근처 경비 수색 + 발각 1회).
    /// </summary>
    public class LaserGrid : MonoBehaviour
    {
        [System.Serializable]
        public class Beam
        {
            public Vector3 a, b;
            public Renderer[] visuals;
            public Light glow;
        }

        public Beam[] beams;
        public float stepSeconds = 1.1f;
        public float hitRadius = 0.32f;
        public float alarmRadius = 30f;
        [Tooltip("판마다 첫 접촉 몇 번은 경고만(2026-12-12: 1.1초 틈에 사람 반응 0.2~0.5초 — 한 번 스치면 경비 전원이 막다른 금고로 와 그 판이 끝났다)")]
        public int warnings = 1;
        public int Warnings { get; private set; }
        public PlayerController player;
        public int[] order = { 0, 2, 1, 3 };

        public int Step { get; private set; }
        public int Trips { get; private set; }
        public const float BlinkLead = 0.6f, BlinkRate = 8f;
        float timer, cooldown;
        int lastStep = -1;
        /// <summary>2026-12-28 A묶음 2번 (287_4 「경고 뒤 같은 자리에서 3.3초 만에 경보」): 경고받은 빔은 그 빔에서 벗어날 때까지 다시 재지 않는다</summary>
        int warnedBeam = -1;
        public const float WarnReleaseExtra = 0.08f; // 2026-12-30: 12-28 빔 간격 0.8 m(반 0.4)로 좁힌 뒤 0.28+0.15=0.43이면 스친 다음 칸 한가운데에 서도 「빔 위에 머묾」으로 세어 2초 뒤 경보가 났다(셋째 밤 봇 2/4) → 풀림 0.36 m
        /// <summary>2026-12-28 감독 결정: 경고받은 빔 판정 안(hitRadius + WarnReleaseExtra)에 그 빔이 켜진 동안 이만큼(초) 넘게 머물면 경보. 꺼져 있던 시간은 세지 않는다</summary>
        public const float WarnDwellLimit = 2f;
        float warnDwell;
        /// <summary>시험 기록용: 경고 뒤 켜진 빔 위에 머문 시간(초)</summary>
        public float WarnDwell => warnDwell;

        /// <summary>코어에서 법선 방향 빔 거리(씬 굽기 값 {3.9, 3.0, 2.1, 1.2} → 실행할 때 옮김). 덕트 출구 (6.2, 18.9)가 빔1(3.9)에서 0.1 m라 나오자마자 스쳤다(285_1)</summary>
        // 2026-12-28 감독 결정 「금고 받침 앞에 서면 [E]」: 받침 충돌체 반폭 0.3 + 몸 0.35 → 정면으로 붙어 선 몸 중심은 코어에서 0.65 m.
        // 빔4 1.1 · 판정 0.28이면 빔4 판정 0.82~1.38 → 받침 앞 안전 띠 0.65~0.82. 빔 사이 칸은 모두 0.24(= 0.8 − 2×0.28), 덕트 출구 (6.2, 18.9)(4.0 m)에서 빔1 판정선(3.78)까지 0.22.
        // 회수 반경 1.1 < 빔4 바깥 판정선 1.38이라 빔4를 피해 회수하는 지름길은 없다
        public static readonly float[] Offsets = { 3.5f, 2.7f, 1.9f, 1.1f };
        public const float HitRadius = 0.28f; // 씬 값 0.32 → 실행할 때 바꾼다(빔 막대 굵기 0.018 m라 몸 중심 0.28 m 안이면 몸이 빔에 닿는다)
        public static readonly Vector3 Core = new Vector3(13.2f, 0f, 17.4f);
        public static readonly Vector3 Normal = new Vector3(-0.72f, 0f, -0.694f).normalized;
        static readonly Vector3 Along = new Vector3(-0.694f, 0f, 0.72f).normalized;
        static readonly Vector2 ClipMin = new Vector2(5.6f, 12.1f), ClipMax = new Vector2(15.4f, 19.4f); // Editor/ShadowProtocolScenePuzzles.cs의 ClipLine 상자와 같은 값

        void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            Relayout();
            Apply();
        }

        /// <summary>씬을 다시 굽지 않고 빔(판정 선 · 보이는 막대 · 양끝 발사기)을 Offsets 자리로 옮긴다</summary>
        void Relayout()
        {
            if (beams == null) return;
            hitRadius = HitRadius;
            var emitters = new System.Collections.Generic.List<Transform>();
            foreach (Transform c in transform) if (c.name.StartsWith("Emitter")) emitters.Add(c);
            for (int i = 0; i < beams.Length && i < Offsets.Length; i++)
            {
                var bm = beams[i];
                ClipLine(Core + Normal * Offsets[i], Along, out Vector3 a, out Vector3 b);
                Vector3 oa = bm.a, ob = bm.b;
                bm.a = a; bm.b = b;
                if (bm.visuals != null)
                    foreach (var r in bm.visuals)
                    {
                        if (r == null) continue;
                        var t = r.transform;
                        float h = t.position.y;
                        Vector3 pa = a + Vector3.up * h, pb = b + Vector3.up * h;
                        t.position = (pa + pb) * 0.5f;
                        t.rotation = Quaternion.LookRotation(pb - pa);
                        Vector3 s = t.localScale; s.z = Vector3.Distance(pa, pb); t.localScale = s;
                    }
                // 발사기: 옛 끝점에 가장 가까운 것을 새 끝점으로
                foreach (var e in emitters)
                {
                    if (e.name != $"Emitter{i + 1}") continue;
                    Vector3 ep = e.position; ep.y = 0f;
                    bool nearA = (ep - oa).sqrMagnitude <= (ep - ob).sqrMagnitude;
                    Vector3 to = (nearA ? b - a : a - b);
                    e.position = new Vector3((nearA ? a : b).x, e.position.y, (nearA ? a : b).z);
                    e.rotation = Quaternion.Euler(0f, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0f);
                }
                if (bm.glow != null) { Vector3 g = bm.glow.transform.position; Vector3 m = (a + b) * 0.5f; bm.glow.transform.position = new Vector3(m.x, g.y, m.z); }
            }
            Debug.Log($"[ShadowProtocol] 레이저 빔 자리 옮김: 코어에서 {string.Join(", ", Offsets)} m (덕트 출구 (6.2, 18.9)에서 빔1까지 {Distance(0, new Vector3(6.2f, 0f, 18.9f)):0.00} m)");
        }

        static void ClipLine(Vector3 p, Vector3 d, out Vector3 a, out Vector3 b)
        {
            float t0 = float.NegativeInfinity, t1 = float.PositiveInfinity;
            void Slab(float pv, float dv, float lo, float hi)
            {
                if (Mathf.Abs(dv) < 1e-6f) return;
                float ta = (lo - pv) / dv, tb = (hi - pv) / dv;
                if (ta > tb) { float t = ta; ta = tb; tb = t; }
                t0 = Mathf.Max(t0, ta); t1 = Mathf.Min(t1, tb);
            }
            Slab(p.x, d.x, ClipMin.x, ClipMax.x);
            Slab(p.z, d.z, ClipMin.y, ClipMax.y);
            a = p + d * t0; b = p + d * t1;
            a.y = b.y = 0f;
        }

        // 타이틀에서 밤을 고르면 씨앗이 새로 만들어지므로, 씬이 열릴 때가 아니라 플레이가 시작될 때 섞는다(외운 순서가 첫 다시 시작 때 바뀌었다)
        void OnEnable() => GameManager.PlayBegan += Shuffle;
        void OnDisable() => GameManager.PlayBegan -= Shuffle;

        /// <summary>판마다 꺼지는 순서를 섞는다</summary>
        void Shuffle()
        {
            var rng = new System.Random(PuzzleState.Seed ^ 0x1A5E);
            for (int i = order.Length - 1; i > 0; i--) { int j = rng.Next(0, i + 1); int t = order[i]; order[i] = order[j]; order[j] = t; }
            Apply();
        }

        /// <summary>지금 꺼져 있는 빔</summary>
        public int OffBeam => order[Step % order.Length];
        public bool IsOn(int beam) => beam != OffBeam;
        /// <summary>t초 뒤에 꺼져 있을 빔(봇의 타이밍 계산용)</summary>
        public int OffBeamAfter(float t) => order[(Step + Mathf.FloorToInt((timer + t) / stepSeconds)) % order.Length];
        public float TimeToNextStep => stepSeconds - timer;
        public string OrderText
        {
            get { var s = ""; for (int i = 0; i < order.Length; i++) s += (i > 0 ? "-" : "") + (order[i] + 1); return s; }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!GameManager.GameplayActive) return;
            timer += dt;
            if (timer >= stepSeconds)
            {
                timer -= stepSeconds;
                Step++;
            }
            if (Step != lastStep) Apply();
            // 2026-12-27 Fable 9차 7번 「레이저 박자가 눈에 안 보임」(완주판 185): 다음에 꺼질 줄이 꺼지기 BlinkLead초 전부터 깜빡인다
            {
                int next = order[(Step + 1) % order.Length];
                bool blinking = TimeToNextStep <= BlinkLead && next != OffBeam;
                bool show = !blinking || Mathf.Repeat(Time.time * BlinkRate, 1f) < 0.5f;
                if (beams[next].visuals != null) foreach (var r in beams[next].visuals) if (r != null && r.enabled != show) r.enabled = show;
                if (beams[next].glow != null && beams[next].glow.enabled != show) beams[next].glow.enabled = show;
            }

            // 경고받은 빔: 벗어나면 다시 재고, 켜진 동안 그 위에 WarnDwellLimit초 넘게 머물면 경보(쿨다운과 상관없이 경고 순간부터 센다)
            if (warnedBeam >= 0 && player != null && warnedBeam < beams.Length)
            {
                Vector3 wp = player.transform.position;
                if (DistanceXZ(wp, beams[warnedBeam].a, beams[warnedBeam].b) > hitRadius + WarnReleaseExtra) { warnedBeam = -1; warnDwell = 0f; } // 빔 밖으로 나왔다
                else if (IsOn(warnedBeam))
                {
                    warnDwell += dt;
                    if (warnDwell > WarnDwellLimit)
                    {
                        int wb = warnedBeam; warnedBeam = -1; warnDwell = 0f;
                        Debug.Log($"[ShadowProtocol] 레이저 {wb + 1}번: 경고 뒤 켜진 빔 위에 {WarnDwellLimit:0}초 넘게 머묾 → 경보");
                        cooldown = 0f;
                        Trip(wb, wp);
                        return;
                    }
                }
            }

            cooldown -= dt;
            if (player == null || cooldown > 0f) return;
            Vector3 p = player.transform.position;
            for (int i = 0; i < beams.Length; i++)
            {
                if (i == warnedBeam) continue; // 위에서 따로 잰다
                if (!IsOn(i)) continue;
                if (DistanceXZ(p, beams[i].a, beams[i].b) > hitRadius) continue;
                Trip(i, p);
                break;
            }
        }

        void Apply()
        {
            lastStep = Step;
            for (int i = 0; i < beams.Length; i++)
            {
                bool on = IsOn(i);
                if (beams[i].visuals != null) foreach (var r in beams[i].visuals) if (r != null) r.enabled = on;
                if (beams[i].glow != null) beams[i].glow.enabled = on;
            }
            var am = AudioManager.Instance;
            if (am != null && player != null && Vector3.Distance(player.transform.position, transform.position) < 14f)
                am.PlayAt(am.uiClick, transform.position, 0.5f, 1f, 9f, 0.55f + 0.15f * OffBeam);
        }

        static float DistanceXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 P = new Vector2(p.x, p.z), A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z);
            Vector2 ab = B - A;
            float t = Mathf.Clamp01(Vector2.Dot(P - A, ab) / ab.sqrMagnitude);
            return Vector2.Distance(P, A + ab * t);
        }

        /// <summary>점에서 빔까지 거리(봇용)</summary>
        public float Distance(int beam, Vector3 p) => DistanceXZ(p, beams[beam].a, beams[beam].b);

        void Trip(int beam, Vector3 p)
        {
            if (Warnings < warnings)
            {
                Warnings++;
                cooldown = 1.5f;
                warnedBeam = beam; warnDwell = 0f;
                var a0 = AudioManager.Instance;
                if (a0 != null) a0.PlayAt(a0.uiClick, p + Vector3.up, 1f, 1f, 12f, 1.9f);
                if (GameUI.Instance != null) GameUI.Instance.ShowTutorial("<b>센서 경고</b> — 빔을 스쳤다. <color=#FF6060>2초 안에 빔 밖으로</color> 나와라 — 켜진 빔 위에 머물거나 한 번 더 닿으면 경보. 꺼진 줄만 지나라", 4f);
                Debug.Log($"[ShadowProtocol] 레이저 {beam + 1}번 스침 → 경고만({Warnings}/{warnings})");
                return;
            }
            cooldown = 4f;
            Trips++;
            var am = AudioManager.Instance;
            if (am != null) { am.PlayAt(am.guardAlert, p + Vector3.up, 1f, 2f, 40f, 1.2f); }
            if (GameManager.Instance != null) GameManager.Instance.RegisterDetection("레이저 경보");
            int n = 0;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                if (Vector3.Distance(g.transform.position, p) > alarmRadius) continue;
                g.ReceiveAlarm(p);
                n++;
            }
            // 2026-12-27 Fable 9차 7번 「경비가 없을 때 '경비 0명 출동'」(187_1)
            if (GuardDirector.Instance != null) GuardDirector.Instance.RaiseAlarm(p, n > 0 ? $"[무전] 보안 시스템: 서버실 레이저 감지! 경비 {n}명 출동" : "[무전] 보안 시스템: 서버실 레이저 감지! (응답하는 경비 없음 — 경보는 기록됨)");
            Debug.Log($"[ShadowProtocol] 레이저 {beam + 1}번에 닿음 → 경보 ({n}명 수색)");
        }
    }
}

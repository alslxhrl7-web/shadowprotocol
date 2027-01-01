using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비병 머리 위 상태 표시: 색 구슬(평온한 순찰에서는 숨김), ?/! 글자, 의심 게이지 막대.
    /// </summary>
    public class GuardStatusIndicator : MonoBehaviour
    {
        public GuardAI guard;
        public TextMesh label;
        public Renderer orb;
        public Transform bar;
        public Renderer barRenderer;
        public float barWidth = 1f;

        [Header("쓰러진 몸 아래 피 웅덩이(지름 m, 무작위 범위)")]
        public Vector2 deadPoolSize = new Vector2(0.9f, 1.3f);   // 칼로 죽음
        public Vector2 knockoutPoolSize = new Vector2(0.3f, 0.4f); // 주먹 기절(입·코에서 흐른 정도)
        public float poolSideShift = 0.3f;                         // 칼로 죽음: 웅덩이 중심을 몸 옆(카메라 반대쪽)으로 옮기는 거리(m)
        public float poolGrowTime = 3.5f;                         // 0에서 다 번질 때까지(초)
        public float poolHipHeight = 0.45f;                        // 골반이 발밑에서 이 높이 안으로 내려와야 「누웠다」고 본다(m)
        public float poolStillSpeed = 0.2f;                        // 골반 속도가 이 값(m/s) 아래면 「멈췄다」고 본다
        public float poolStillTime = 0.3f;                         // 낮고 멈춘 상태가 이 시간(초) 이어져야 웅덩이를 만든다(쓰러지다 잠깐 멈춘 순간을 거른다)
        public float poolMaxWait = 1f;                             // 다 누운 때(Settled)에서 이만큼 더 지나도 안 멈추면 그냥 만든다(초)
        bool smallPoolDone, bigPoolDone;
        Vector3 lastHip; bool hipSeen;
        float stillFor;

        Transform hips, chest, head;
        bool bonesLooked;
        Camera cam;
        static PlayerTools tools;
        Material orbMat;
        Material barMat;
        Vector3 labelBaseScale = Vector3.one;
        const float LabelBright = 0.75f; /* 2027-01-01: 0.45는 붉은 컨테이너 앞에서 빨간 「!」가 묻혔다 */ // 2026-12-26 Fable 6차 4번: 0.6 → 0.45(밝기 낮춤)

        void Start()
        {
            if (guard == null) guard = GetComponent<GuardAI>();
            cam = Camera.main;
            if (orb != null) orbMat = orb.material;
            if (barRenderer != null) barMat = barRenderer.material;
            if (label != null) labelBaseScale = label.transform.localScale;
        }

        void LateUpdate()
        {
            if (guard == null) return;
            if (cam == null) cam = Camera.main;
            RestoreStack();

            // 2027-01-01: 결과 · 브리핑 · 멈춤 창 뒤로 경비 머리 위 막대 · 「!」가 비쳤다 → 플레이 중이 아니면 모두 숨긴다
            if (GameManager.Instance != null && GameManager.Instance.Flow != GameManager.FlowState.Playing)
            {
                if (label != null) label.text = "";
                SyncOutline();
                HideBar();
                if (orb != null) orb.enabled = false;
                if (bar != null) bar.gameObject.SetActive(false);
                if (postureBar != null) postureBar.gameObject.SetActive(false);
                if (barBack != null) barBack.gameObject.SetActive(false);
                return;
            }

            if (guard.IsKnockedOut)
            {
                // 쓰러진 경비(기절·죽음): 머리 위 표시는 아무것도 띄우지 않는다.
                // 2026-12-14 사용자 지시 "zzz표현도 없애 그냥 피좀 나와서 19받는걸로": Zz·회색 구슬을 없애고 몸 아래 피 웅덩이로 보인다.
                if (label != null) label.text = "";
                SyncOutline();
                HideBar();
                if (orb != null) orb.enabled = false;
                if (bar != null) bar.gameObject.SetActive(false);
                // 2026-12-26 Fable 4차 4번 「숨통 끊기 뒤 분홍 막대 · 검은 빈 막대가 허공에 남음」: 자세 막대 · 체력 바탕도 숨긴다
                if (postureBar != null) postureBar.gameObject.SetActive(false);
                if (barBack != null) barBack.gameObject.SetActive(false);
                UpdateBloodPool();
                return;
            }

            GuardState s = guard.State;
            bool fight = guard.Combat != null && guard.Combat.Engaged; // 전투 중이면 막대 = 체력
            Color c = GuardAI.ColorFor(s);
            if (s == GuardState.Patrol && guard.Suspicion > 0.01f)
                c = Color.Lerp(c, GuardAI.ColorFor(GuardState.Suspicious), guard.Suspicion * 2f);

            if (label != null)
            {
                string text;
                switch (s)
                {
                    case GuardState.Suspicious: text = "?"; break;
                    case GuardState.Search: text = "?"; break; // 2027-01-01: 표시는 글자 하나, 단계는 색(의심 노랑 · 수색 주황 · 경보 빨강)
                    case GuardState.Alert: text = "!"; break;
                    default: text = guard.Suspicion > 0.02f ? "?" : ""; break;
                }
                // 전투 예고 동작: 빠르게 깜박이는 !! (막기·구르기 신호)
                bool windup = fight && guard.Combat.WindingUp;
                var cs = CombatSettings.Current;
                // 2026-12-25 Fable 2차 3번: 예고 처음엔 「!」, 내려치기 0.4초 전부터 크고 노랗게 번쩍이는 「!!」(이때 우클릭 = 쳐내기)
                bool signal = windup && guard.Combat.ParrySignal;
                // 2026-12-27 1차 실행판 확인 1/28_6 · 2/3_5 「예고 !!가 흰빛 · 크림색」: 쳐내기 신호가 노랑 ↔ 흰색으로 깜박여 밤 노출에서 크림색으로 보였고 강공격 「!!!」와 헷갈렸다
                // → 쳐내기 「!!」는 진한 노랑(흰색 섞지 않음), 강공격 「!!!」는 진한 빨강 ↔ 조금 밝은 빨강(분홍 · 흰빛 없이)
                if (windup) { text = "!"; c = signal ? new Color(1f, 0.76f, 0.02f) : new Color(1f, 0.5f, 0.3f); }
                // 2026-12-27 Fable 9차 3번: 강공격 예고는 빨간 「!!!」(막기 · 쳐내기 안 됨 → 구르기)
                bool heavySig = windup && guard.Combat.HeavySignal;
                if (heavySig) { text = "!"; c = Color.Lerp(new Color(1f, 0.04f, 0.02f), new Color(1f, 0.22f, 0.12f), 0.5f + 0.5f * Mathf.Sin(Time.time * cs.windupBlinkSpeed)); signal = true; }
                // 2026-12-13 사용자 지시: 등 뒤에 들어서면 바로 머리 위에 암살 키를 띄운다(화면 아래 안내와 함께)
                if (tools == null) tools = FindAnyObjectByType<PlayerTools>();
                bool mark = !fight && tools != null && (tools.TakedownTarget == guard || (tools.TakedownTarget == null && tools.AirTarget == guard));
                // 2026-12-25 Fable 블라인드 평가 1번: 머리 위에 무엇을 하는 키인지까지 「[E] 암살」. 5번: 자세가 무너진 경비 머리 위에 「[E] 숨통 끊기」
                // 2026-12-25 Fable 3차 버그 「[E] 암살 · [E] 숨통 끊기가 두 벌로 나옴(하나만)」: 글은 화면 위 큰 안내(PlayerTools.Prompt) 하나만 — 머리 위는 노란 ▼ 표시만
                if (mark) { text = "▼"; c = new Color(1f, 0.92f, 0.5f); }
                bool finish = fight && PlayerCombat.Instance != null && PlayerCombat.Instance.FinisherTarget == guard.Combat;
                if (finish) { text = "▼"; c = new Color(1f, 0.42f, 0.36f); mark = true; }
                // 2026-12-29 사용자 「느낌표는 잠깐 나타났다가 사라지는 걸로」: 단계 「?」 · 「!」는 단계가 올라간 순간만 잠깐(싸움 예고 · 암살 표시는 그대로)
                float flash = MarkFlash(s);
                bool stateMark = !windup && !mark && text.Length > 0;
                markFade = stateMark ? Mathf.Clamp01(flash / MarkFadeSeconds) : 1f;
                if (stateMark && flash <= 0f) text = "";
                SetLabelFont(text);
                label.text = text;
                parryMark = signal && !heavySig; signalMark = signal;
                // 2026-12-26 Fable 5차 8번 「막대 위 원뿔 도형이 무엇인지 모름」: 밤 화면 노출에서 빛나지 않는 글자가 번져 「!」가 원뿔처럼 뭉개졌다 → 밝기를 낮춰 모양이 남게
                // 2026-12-29 Fable 3차 「! 대비 1.9:1」: 빨강 예고 · 경보는 같은 빨강 계열에서 초록 · 파랑만 낮춰 진하게
                float deep = text.Length > 0 && text[0] == '!' && (heavySig || !signal) ? 0.45f : 1f;
                label.color = new Color(c.r * LabelBright, c.g * LabelBright * deep, c.b * LabelBright * deep, 1f);
                // 2027-01-01 사용자 「적당한 크기」: 글자 높이를 화면 픽셀로 정한다(SizeMark). 여기 값은 강조 배율만
                markEmph = mark ? 1f + 0.08f * Mathf.Sin(Time.time * 9f) : signal ? 1.2f : windup ? 1.1f : s == GuardState.Alert ? 1f + 0.08f * Mathf.Sin(Time.time * 12f) : 0.9f + 0.2f * guard.Suspicion;
                label.transform.localScale = labelBaseScale;
                if (cam != null) label.transform.rotation = cam.transform.rotation;
            }

            // 2027-01-01: 「!」 뒤 동그라미(구슬)가 바탕처럼 보였다 → 늘 끈다
            if (orb != null) orb.enabled = false;
            LayoutBar(fight, s);
            SizeMark();
            PlaceLabel();
            ApplyStack();
            AvoidCards();
            HideUnderCards();
            FadeMarks();
            if (label != null && markFade < 1f) { var lc = label.color; lc.a *= markFade; label.color = lc; }
            SyncOutline();
            DrawBar(c);
        }

        // ── 단계 표시 잠깐 보이기 ──
        const float MarkShowSeconds = 1.25f, MarkFadeSeconds = 0.25f; // 실제 초: 1초 또렷 + 0.25초 옅어짐
        int markLevel; float markLeft, markFade = 1f; bool markOn;
        /// <summary>단계가 올라가면(없음 → 의심 → 수색 → 경보) 남은 시간을 다시 채운다. 내려갈 때는 띄우지 않는다. 남은 초를 돌려준다</summary>
        float MarkFlash(GuardState s)
        {
            int level = s == GuardState.Alert ? 3 : s == GuardState.Search ? 2 : s == GuardState.Suspicious ? 1
                : guard.Suspicion > (markLevel > 0 ? 0.005f : 0.02f) ? 1 : 0; // 경계값에서 떨려 다시 뜨지 않게
            if (level > markLevel)
            {
                markLeft = MarkShowSeconds; markOn = true;
                Debug.Log($"[Mark] 켜짐 {guard.name} {(level == 3 ? "!" : "?")} 단계 {level} t={Time.unscaledTime:0.00}");
            }
            else
            {
                if (level == 0) markLeft = 0f;
                else if (Time.timeScale > 0f) markLeft -= Time.unscaledDeltaTime; // 멈춘 동안은 줄지 않는다
                if (markOn && markLeft <= 0f) { markOn = false; Debug.Log($"[Mark] 꺼짐 {guard.name} t={Time.unscaledTime:0.00}"); }
            }
            markLevel = level;
            return markLeft;
        }

        // ── 2027-01-01 사용자 「체력바도 너무 촌스러우니까」: 굵은 초록 막대 · 검은 상자를 없애고, 한 대에 한 칸인 얇은 막대(상아색 · 빈 칸은 어두운 반투명 · 마지막 한 칸만 옅은 붉은색) ──
        const float HurtShow = 3f, CellBright = 0.62f; // 다친 뒤 보이는 시간(초) · 밤 노출에서 번지지 않는 밝기
        float lastHealth = 1f, hurtUntil, markEmph = 1f; bool hpShown, susShown, parryMark, signalMark;
        /// <summary>시험 기록용: 체력 칸 수 / 찬 칸</summary>
        [System.NonSerialized] public int HpCells, HpFilled;

        /// <summary>막대 자리(bar 트랜스폼은 자리 계산에만 쓴다)를 화면 픽셀 크기로 맞춘다</summary>
        void LayoutBar(bool fight, GuardState s)
        {
            if (bar == null || cam == null) return;
            if (barRenderer != null) barRenderer.enabled = false;
            var gc = guard.Combat;
            float h01 = gc != null ? gc.Health01 : 1f;
            if (h01 < lastHealth - 0.001f) hurtUntil = Time.time + HurtShow;
            lastHealth = h01;
            hpShown = gc != null && (fight || Time.time < hurtUntil);
            susShown = !hpShown && guard.Suspicion > 0.01f && s != GuardState.Alert;
            bar.gameObject.SetActive(hpShown || susShown);
            if (!hpShown && !susShown) return;
            bar.rotation = cam.transform.rotation;
            float k = cam.pixelHeight / 720f, ppm = Ppm(bar.position);
            // 2027-01-01 「가까이서 막대가 「- - - -」 흰 점선처럼 보임」: 체력은 56~100px · 두께 7~9px(720p), 전체를 두른 옅은 테두리 · 어두운 바탕 하나
            float w = (hpShown ? Mathf.Clamp(0.7f * ppm, 56f * k, 100f * k) : Mathf.Clamp(0.55f * ppm, 46f * k, 76f * k)) / ppm;
            float h = (hpShown ? Mathf.Clamp(0.06f * ppm, 7f * k, 9f * k) : 3f * k) / ppm;
            Vector3 up = bar.parent != null ? bar.parent.lossyScale : Vector3.one;
            bar.localScale = new Vector3(w / up.x, h / up.y, 0.01f);
        }

        /// <summary>「!」 · 「?」 글자 높이: 0.30m를 화면에 비춘 크기, 720p에서 20~34픽셀(강조는 1.2배까지)</summary>
        void SizeMark()
        {
            if (cam == null || !LabelBox(out Rect m) || m.height < 1f) return;
            float k = cam.pixelHeight / 720f;
            float want = Mathf.Clamp(0.30f * Ppm(label.transform.position), 20f * k, 34f * k) * markEmph;
            label.transform.localScale *= want / (m.height * 0.72f);
        }

        Mesh barMesh; Transform barDraw; Material barDrawMat;
        static readonly System.Collections.Generic.List<Vector3> bv = new System.Collections.Generic.List<Vector3>();
        static readonly System.Collections.Generic.List<Color> bc = new System.Collections.Generic.List<Color>();
        static readonly System.Collections.Generic.List<int> bt = new System.Collections.Generic.List<int>();
        void HideBar() { if (barDraw != null) barDraw.gameObject.SetActive(false); }
        void DrawBar(Color state)
        {
            Rect r = default;
            bool on = (hpShown || susShown) && BarBox(out r) && (barRenderer == null || !barRenderer.forceRenderingOff);
            if (!on || label == null || label.font == null) { HideBar(); return; }
            if (barDraw == null)
            {
                var go = new GameObject("StatusCells") { layer = label.gameObject.layer };
                go.transform.SetParent(transform, false);
                barMesh = new Mesh { name = "StatusCells" }; barMesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = barMesh;
                barDrawMat = new Material(label.font.material.shader) { name = "StatusCells", mainTexture = Texture2D.whiteTexture, renderQueue = 2997 };
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = barDrawMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                barDraw = go.transform;
            }
            barDraw.gameObject.SetActive(true);
            float k = cam.pixelHeight / 720f, a = MarkAlpha;
            float depth = Mathf.Max(0.06f, Vector3.Dot(bar.position - cam.transform.position, cam.transform.forward));
            bv.Clear(); bc.Clear(); bt.Clear();
            void Quad(float x0, float y0, float x1, float y1, Color col)
            {
                int n = bv.Count;
                bv.Add(barDraw.InverseTransformPoint(cam.ScreenToWorldPoint(new Vector3(x0, y0, depth))));
                bv.Add(barDraw.InverseTransformPoint(cam.ScreenToWorldPoint(new Vector3(x0, y1, depth))));
                bv.Add(barDraw.InverseTransformPoint(cam.ScreenToWorldPoint(new Vector3(x1, y1, depth))));
                bv.Add(barDraw.InverseTransformPoint(cam.ScreenToWorldPoint(new Vector3(x1, y0, depth))));
                col.a *= a; for (int i = 0; i < 4; i++) bc.Add(col);
                bt.Add(n); bt.Add(n + 1); bt.Add(n + 2); bt.Add(n); bt.Add(n + 2); bt.Add(n + 3);
            }
            var shade = new Color(0f, 0f, 0f, 0.4f); var empty = new Color(0.04f, 0.05f, 0.06f, 0.6f);
            if (hpShown)
            {
                var gc = guard.Combat;
                int cells = gc.HitsToKnockout, filled = Mathf.Clamp(Mathf.RoundToInt(gc.Health01 * cells), 0, cells);
                HpCells = cells; HpFilled = filled;
                float gap = 2f * k, cw = (r.width - gap * (cells - 1)) / cells;
                Color full = filled == 1 && cells > 1 ? new Color(0.80f, 0.30f, 0.25f) : new Color(0.94f, 0.91f, 0.82f);
                full *= CellBright; full.a = 0.95f;
                Color rim = new Color(0.94f, 0.91f, 0.82f) * CellBright; rim.a = 0.45f;
                Quad(r.xMin - 3f * k, r.yMin - 3f * k, r.xMax + 3f * k, r.yMax + 3f * k, rim);
                Quad(r.xMin - 2f * k, r.yMin - 2f * k, r.xMax + 2f * k, r.yMax + 2f * k, new Color(0.02f, 0.025f, 0.03f, 0.92f));
                for (int i = 0; i < cells; i++)
                {
                    float x = r.xMin + i * (cw + gap);
                    Quad(x, r.yMin, x + cw, r.yMax, i < filled ? full : empty);
                }
                float post = gc.Posture01; // 쳐낸 뒤 비틀거리는 남은 시간(숨통 끊을 틈)
                if (post > 0.001f)
                {
                    Color pc = new Color(0.86f, 0.66f, 0.30f) * CellBright; pc.a = 0.9f;
                    Quad(r.xMin, r.yMin - 5f * k, r.xMin + r.width * post, r.yMin - 3f * k, pc);
                }
            }
            else
            {
                Color fill = state * 0.6f; fill.a = 0.9f;
                Quad(r.xMin - k, r.yMin - k, r.xMax + k, r.yMax + k, shade);
                Quad(r.xMin, r.yMin, r.xMax, r.yMax, empty);
                Quad(r.xMin, r.yMin, r.xMin + r.width * Mathf.Clamp01(guard.Suspicion), r.yMax, fill);
            }
            barMesh.Clear(); barMesh.SetVertices(bv); barMesh.SetColors(bc); barMesh.SetUVs(0, new Vector2[bv.Count]); barMesh.SetTriangles(bt, 0);
        }
        void OnDestroy() { if (barMesh != null) Destroy(barMesh); if (barDrawMat != null) Destroy(barDrawMat); }

        // 2026-12-29 「경비 둘이 붙으면 머리 위 체력 막대가 포개짐」: 화면에서 겹치면 나중에 등록된 쪽이 위·아래·옆으로 조금 비킨다
        static readonly System.Collections.Generic.List<GuardStatusIndicator> Shown = new System.Collections.Generic.List<GuardStatusIndicator>();
        Vector3 barHome; bool homeSet;
        // 2026-12-29 「막대가 벽 쪽 높은 곳에 떠 어느 경비 것인지 모름」: 발밑 고정 높이(2.42m) 대신 머리뼈 바로 위에 붙인다
        Transform anchorHead; bool anchorLooked;
        const float BarAboveHead = 0.40f, HeadTop = 0.23f, MaxStackUp = 0.10f, MaxStackDown = 0.10f; // m. 겹쳐 올려도 머리 꼭대기 위 0.3m 안
        const float MaxStackSide = 0.5f; // 옆으로는 막대 너비의 이 비율까지(머리가 막대 아래에 남게)
        /// <summary>시험 기록용: 겹침 때문에 올린 높이(m, - 는 내림) · 옆 · 카드 때문에 옮긴 거리(720p 픽셀)</summary>
        [System.NonSerialized] public float StackLift, StackSide;
        [System.NonSerialized] public Vector2 CardPush;
        void OnEnable() { if (!Shown.Contains(this)) Shown.Add(this); }
        void OnDisable() { Shown.Remove(this); }

        void RestoreStack()
        {
            if (bar == null) return;
            if (!homeSet) { homeSet = true; barHome = bar.localPosition; }
            if (!anchorLooked)
            {
                anchorLooked = true;
                var an = guard.GetComponentInChildren<Animator>();
                if (an != null && an.isHuman) anchorHead = an.GetBoneTransform(HumanBodyBones.Head);
            }
            bar.localPosition = barHome;
            if (anchorHead != null && !headMeasured) MeasureHead();
            if (anchorHead != null)
            {
                // 2026-12-29 「1.5m 근접에서 막대가 머리 위로 100픽셀 떠 있음」: 머리 꼭대기 위 36픽셀(720p)보다 높이 띄우지 않는다
                // 2026-12-29 Opus 판정 「근접에서 막대와 머리 사이 59px」: 막대 아래 끝을 보이는 머리 꼭대기 위 16픽셀(720p)에, 멀리서는 0.17m 안
                float above = BarAboveHead - HeadTop;
                if (cam != null) above = Mathf.Min(above, (BarGap + BarHalf) * cam.pixelHeight / 720f / Ppm(anchorHead.position));
                bar.position = anchorHead.position + Vector3.up * (headTop + above);
            }
            Vector3 at = bar.localPosition;
            if (label != null) label.transform.localPosition = at;
            if (orb != null) orb.transform.localPosition = at; // 막대가 없을 때만 보이므로 막대 자리
            StackLift = 0f; StackSide = 0f; CardPush = Vector2.zero;
            Mask(label != null ? label.GetComponent<Renderer>() : null, false);
            MaskBars(false);
        }

        const float BarGap = 12f, BarHalf = 4.5f; // 720p 픽셀: 머리와 막대 사이, 막대 반 높이
        float headTop = HeadUp; bool headMeasured; // 머리뼈에서 보이는 머리 꼭대기까지(m)
        void MeasureHead()
        {
            headMeasured = true;
            Vector3 h = anchorHead.position;
            float top = float.MinValue;
            var baked = new Mesh();
            foreach (var sm in guard.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!sm.enabled || sm.sharedMesh == null) continue;
                sm.BakeMesh(baked, false);
                var m = Matrix4x4.TRS(sm.transform.position, sm.transform.rotation, Vector3.one);
                foreach (var v in baked.vertices)
                {
                    Vector3 w = m.MultiplyPoint3x4(v);
                    if (w.y > top && w.y < h.y + 0.45f && (w.x - h.x) * (w.x - h.x) + (w.z - h.z) * (w.z - h.z) < 0.04f) top = w.y;
                }
            }
            Destroy(baked);
            foreach (var mr in guard.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mr.enabled || mr.GetComponent<TextMesh>() != null || mr.GetComponent<MeshFilter>() == null) continue;
                var t = mr.transform;
                if (t == bar || t == barBack || t == postureBar || (orb != null && t == orb.transform) || !t.IsChildOf(anchorHead)) continue; // 머리에 붙은 모자 · 헬멧만
                top = Mathf.Max(top, Mathf.Min(mr.bounds.max.y, h.y + 0.45f));
            }
            if (top > float.MinValue) headTop = Mathf.Clamp(top - h.y, -0.3f, 0.35f);
        }

        float Ppm(Vector3 at) // 그 깊이에서 1m = 화면 몇 픽셀
        {
            float depth = Mathf.Max(0.05f, Vector3.Dot(at - cam.transform.position, cam.transform.forward));
            return cam.pixelHeight / (2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
        }

        /// <summary>체력 · 자세 막대(검은 바탕 포함)가 화면에서 차지하는 칸(픽셀). 안 보이면 false</summary>
        bool BarBox(out Rect r)
        {
            r = default;
            if (cam == null || bar == null || !bar.gameObject.activeInHierarchy) return false;
            Vector3 c = cam.WorldToScreenPoint(bar.position);
            if (c.z <= 0.05f) return false;
            float ppm = Ppm(bar.position);
            bool back = barBack != null && barBack.gameObject.activeSelf;
            float w = back ? barBack.lossyScale.x : bar.lossyScale.x;
            float up = (back ? Mathf.Max(barBack.lossyScale.y, bar.lossyScale.y) : bar.lossyScale.y) * 0.5f, down = up;
            if (postureBar != null && postureBar.gameObject.activeSelf)
                down = Mathf.Max(down, Vector3.Distance(postureBar.position, bar.position) + postureBar.lossyScale.y * 0.5f);
            r = new Rect(c.x - w * 0.5f * ppm, c.y - down * ppm, w * ppm, (up + down) * ppm);
            return true;
        }

        /// <summary>「!」 글자 모양이 화면에서 차지하는 칸(픽셀)</summary>
        bool LabelBox(out Rect r)
        {
            r = default;
            if (cam == null || label == null || string.IsNullOrEmpty(label.text)) return false;
            var mr = label.GetComponent<Renderer>();
            if (mr == null) return false;
            Bounds b = mr.localBounds;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = cam.WorldToScreenPoint(label.transform.TransformPoint(b.center + new Vector3((i & 1) == 0 ? -b.extents.x : b.extents.x, (i & 2) == 0 ? -b.extents.y : b.extents.y, 0f)));
                if (p.z <= 0.05f) return false;
                x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
            }
            r = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        void MoveMarks(float dxPx, float dyPx)
        {
            Vector3 d = (cam.transform.right * dxPx + cam.transform.up * dyPx) / Ppm(bar.position);
            bar.position += d;
            if (label != null) label.transform.position += d;
            if (orb != null) orb.transform.position += d;
            if (barBack != null) barBack.position += d;
            if (postureBar != null) postureBar.position += d;
        }

        static readonly System.Collections.Generic.List<Rect> hard = new System.Collections.Generic.List<Rect>(), soft = new System.Collections.Generic.List<Rect>();
        static readonly System.Collections.Generic.List<float> tryX = new System.Collections.Generic.List<float>(), tryY = new System.Collections.Generic.List<float>();
        float OwnHeadRoom(Rect mine) => anchorHead == null ? float.MaxValue : Mathf.Max(0f, mine.yMin - cam.WorldToScreenPoint(anchorHead.position + Vector3.up * headTop).y - 2f * cam.pixelHeight / 720f);
        /// <summary>경비 한 명의 표시 묶음(위 「!」 · 아래 막대)</summary>
        bool Bundle(out Rect r)
        {
            bool hasBar = BarBox(out r);
            if (LabelBox(out Rect m)) r = hasBar ? Rect.MinMaxRect(Mathf.Min(r.xMin, m.xMin), Mathf.Min(r.yMin, m.yMin), Mathf.Max(r.xMax, m.xMax), Mathf.Max(r.yMax, m.yMax)) : m;
            else if (!hasBar) return false;
            return true;
        }
        void ApplyStack()
        {
            if (cam == null || bar == null || !Bundle(out Rect mine)) return;
            float s = cam.pixelHeight / 720f, gapY = 4f * s, gapX = 14f * s; // 옆 경비의 「!」와 붙으면 「!!」로 읽혔다
            float ppm = Ppm(bar.position);
            hard.Clear(); soft.Clear();
            int mineAt = Shown.IndexOf(this);
            float myDepth = cam.WorldToScreenPoint(bar.position).z;
            for (int i = 0; i < Shown.Count; i++) // 가까운 경비가 제자리(비슷한 거리면 먼저 등록된 쪽 — 깜박이지 않게)
            {
                var o = Shown[i];
                if (o == this || o.cam == null || o.bar == null || o.guard == null || o.guard.IsKnockedOut) continue;
                float od = cam.WorldToScreenPoint(o.bar.position).z;
                bool first = od < myDepth - 0.4f || (Mathf.Abs(od - myDepth) <= 0.4f && i < mineAt);
                if (first && od > 0f && o.Bundle(out Rect other)) hard.Add(Rect.MinMaxRect(other.xMin - gapX, other.yMin - gapY, other.xMax + gapX, other.yMax + gapY));
            }
            foreach (var o in Shown) // 뒤 경비 몸도 되도록 덮지 않는다
                if (o != this && o.BodyBox(out Rect body, out float d) && d > myDepth + 0.3f) soft.Add(body);
            if (hard.Count == 0 && soft.Count == 0) return;
            float upMax = 44f * s, downMax = Mathf.Min(MaxStackDown * ppm, OwnHeadRoom(mine)), sideMax = 54f * s;
            tryX.Clear(); tryY.Clear(); tryX.Add(0f); tryY.Add(0f); tryY.Add(upMax); tryY.Add(-downMax); tryX.Add(sideMax); tryX.Add(-sideMax);
            foreach (var list in new[] { hard, soft })
                foreach (var r in list)
                {
                    float up = r.yMax - mine.yMin + 0.5f, dn = r.yMin - mine.yMax - 0.5f, rt = r.xMax - mine.xMin + 0.5f, lf = r.xMin - mine.xMax - 0.5f;
                    if (up > 0f && up <= upMax) tryY.Add(up);
                    if (dn < 0f && -dn <= downMax) tryY.Add(dn);
                    if (rt > 0f && rt <= sideMax) tryX.Add(rt);
                    if (lf < 0f && -lf <= sideMax) tryX.Add(lf);
                }
            float bestX = 0f, bestY = 0f, best = float.MaxValue;
            foreach (float dx in tryX)
                foreach (float dy in tryY)
                {
                    Rect now = mine; now.x += dx; now.y += dy;
                    float cost = Mathf.Abs(dx) + Mathf.Abs(dy) * 1.5f;
                    foreach (var r in hard) if (now.Overlaps(r)) cost += 100000f + Mathf.Max(0f, Mathf.Min(now.yMax, r.yMax) - Mathf.Max(now.yMin, r.yMin)) * 100f;
                    foreach (var r in soft) if (now.Overlaps(r)) cost += 1000f;
                    if (cost < best) { best = cost; bestX = dx; bestY = dy; }
                }
            if (bestX == 0f && bestY == 0f) return;
            StackSide = bestX / s; StackLift = bestY / ppm;
            MoveMarks(bestX, bestY);
        }

        // 2026-12-29 「반투명 이야기 카드 뒤로 ! 와 막대가 비침」: 카드(이야기 · 할 일)에 걸린 막대는 카드 밖으로 살짝 밀고, 못 밀면 막대 가운데가 카드 안일 때만 숨긴다
        static readonly Rect[] cards = new Rect[2];
        void AvoidCards()
        {
            if (!BarBox(out Rect mine)) return;
            int n = GameUI.CardViewRects(cards);
            float s = cam.pixelHeight / 720f;
            for (int i = 0; i < n; i++)
            {
                var v = cards[i];
                var card = new Rect(v.x * cam.pixelWidth, v.y * cam.pixelHeight, v.width * cam.pixelWidth, v.height * cam.pixelHeight);
                if (!BarBox(out mine)) continue;
                if (LabelBox(out Rect mk))
                {
                    var both = Rect.MinMaxRect(Mathf.Min(mine.xMin, mk.xMin), mine.yMin, Mathf.Max(mine.xMax, mk.xMax), Mathf.Max(mine.yMax, mk.yMax + 3f * s));
                    if (!both.Overlaps(card)) continue;
                    if (TryPush(both, mine, card, s)) continue;
                }
                if (mine.Overlaps(card)) TryPush(mine, mine, card, s);
            }
        }
        bool TryPush(Rect box, Rect mine, Rect card, float s) // box를 카드 밖으로. 막대(mine)는 머리 위에 남아야 한다
        {
            // 아래로: 머리 꼭대기보다 위에 남을 때만
            float dy = card.yMin - 2f * s - box.yMax;
            bool downOk = anchorHead != null && mine.yMin + dy >= cam.WorldToScreenPoint(anchorHead.position + Vector3.up * HeadTop).y + 2f * s;
            // 옆으로: 머리가 막대 아래에 남을 때만
            float right = card.xMax + 2f * s - box.xMin, left = card.xMin - 2f * s - box.xMax;
            float dx = Mathf.Abs(right) < Mathf.Abs(left) ? right : left;
            bool sideOk = Mathf.Abs(dx) <= Mathf.Min(MaxStackSide * mine.width, 54f * cam.pixelHeight / 720f);
            Vector2 d;
            if (downOk && (!sideOk || -dy <= Mathf.Abs(dx))) d = new Vector2(0f, dy);
            else if (sideOk) d = new Vector2(dx, 0f);
            else return false;
            MoveMarks(d.x, d.y);
            CardPush += d / s;
            return true;
        }

        /// <summary>「!」 · 「!!」의 아래 끝을 막대(없으면 구슬) 위 끝에서 3픽셀(720p 기준) 위에 둔다. 거리에 상관없이 화면에서 같은 틈</summary>
        void PlaceLabel()
        {
            if (cam == null || bar == null || label == null) return;
            if (!LabelBox(out Rect mark)) return;
            float top;
            if (BarBox(out Rect mine)) top = mine.yMax;
            else
            {
                Vector3 c = cam.WorldToScreenPoint(bar.position);
                if (c.z <= 0.05f) return;
                top = c.y + (orb != null && orb.enabled ? orb.transform.lossyScale.y * 0.5f * Ppm(bar.position) : 0f);
            }
            float s = cam.pixelHeight / 720f;
            label.transform.position += cam.transform.up * ((top + 3f * s - (mark.yMin + 0.16f * mark.height)) / Ppm(label.transform.position)); // 글자 줄 아래 빈칸만큼 내려 붙인다
            // 그 자리가 카드 밑이면 「!」를 막대 오른쪽(안 되면 왼쪽) 끝 옆, 카드 아래 끝 밑으로 내려 보이게 한다
            if (!BarBox(out mine) || !LabelBox(out mark)) return;
            int n = GameUI.CardViewRects(cards);
            for (int i = 0; i < n; i++)
            {
                var v = cards[i];
                var card = new Rect(v.x * cam.pixelWidth, v.y * cam.pixelHeight, v.width * cam.pixelWidth, v.height * cam.pixelHeight);
                if (!card.Contains(mark.center)) continue;
                float dy = card.yMin - 2f * s - mark.yMax;
                float x = mine.xMax + 4f * s + mark.width * 0.5f;
                if (card.Contains(new Vector2(x, mark.center.y + dy))) x = mine.xMin - 4f * s - mark.width * 0.5f;
                label.transform.position += (cam.transform.right * (x - mark.center.x) + cam.transform.up * dy) / Ppm(label.transform.position);
                return;
            }
        }

        /// <summary>카드 밑에 가운데가 들어간 막대 · 글자만 그리지 않는다</summary>
        void HideUnderCards()
        {
            if (cam == null) return;
            int n = GameUI.CardViewRects(cards);
            bool barIn = false, markIn = false;
            Vector3 b = bar != null ? cam.WorldToViewportPoint(bar.position) : Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                if (bar != null && b.z > 0f && cards[i].Contains(new Vector2(b.x, b.y))) barIn = true;
                if (LabelBox(out Rect mark) && cards[i].Contains(new Vector2(mark.center.x / cam.pixelWidth, mark.center.y / cam.pixelHeight))) markIn = true;
            }
            Mask(label != null ? label.GetComponent<Renderer>() : null, markIn);
            MaskBars(barIn);
        }
        void MaskBars(bool hide)
        {
            Mask(orb, hide); Mask(barRenderer, hide);
            Mask(barBack != null ? barBack.GetComponent<Renderer>() : null, hide);
            Mask(postureBar != null ? postureBar.GetComponent<Renderer>() : null, hide);
        }
        static void Mask(Renderer r, bool hide) { if (r != null) r.forceRenderingOff = hide; }

        // ── 옅게: 아주 가까운 표시, 뒤 경비 몸을 덮는 표시 ──
        const float NearFadeFrom = 2.5f, NearFadeTo = 1.5f, NearAlpha = 0.45f, CoverAlpha = 0.6f, BehindMarkAlpha = 0.35f;
        /// <summary>시험 기록용: 이번 프레임 표시 진하기(1 = 그대로)</summary>
        [System.NonSerialized] public float MarkAlpha = 1f;

        /// <summary>경비 몸이 화면에서 차지하는 칸(발~머리 꼭대기, 폭 0.55m)과 머리 깊이</summary>
        bool BodyBox(out Rect r, out float depth)
        {
            r = default; depth = 0f;
            if (cam == null || anchorHead == null || guard == null || guard.IsKnockedOut) return false;
            Vector3 head = cam.WorldToScreenPoint(anchorHead.position + Vector3.up * HeadTop), foot = cam.WorldToScreenPoint(guard.transform.position);
            if (head.z <= 0.3f || foot.z <= 0.3f) return false;
            depth = head.z;
            float half = 0.275f * Ppm(anchorHead.position);
            r = Rect.MinMaxRect(Mathf.Min(head.x, foot.x) - half, Mathf.Min(head.y, foot.y), Mathf.Max(head.x, foot.x) + half, Mathf.Max(head.y, foot.y));
            return true;
        }

        static Rect Grow(Rect r, float g) => Rect.MinMaxRect(r.xMin - g, r.yMin - g, r.xMax + g, r.yMax + g);
        const float BundleGap = 8f, HeadHalf = 0.14f, HeadUp = 0.135f; // 세모와 표시 사이(720p 픽셀), 머리 반지름(m)

        /// <summary>머리가 화면에서 차지하는 칸(픽셀)과 깊이</summary>
        bool HeadBox(out Rect r, out float depth)
        {
            r = default; depth = 0f;
            if (cam == null || anchorHead == null || guard == null || guard.IsKnockedOut) return false;
            Vector3 p = cam.WorldToScreenPoint(anchorHead.position + Vector3.up * (headTop - 0.13f));
            if (p.z <= 0.3f) return false;
            depth = p.z;
            float half = HeadHalf * Ppm(anchorHead.position);
            r = new Rect(p.x - half, p.y - half, half * 2f, half * 2f);
            return true;
        }

        /// <summary>화면 비율 칸(0~1, 왼쪽 아래 0)이 어느 경비의 머리 · 막대 · 글자에 걸리는가(맞은 방향 세모가 피한다)</summary>
        public static bool Blocks(Rect view)
        {
            foreach (var o in Shown)
            {
                if (o.cam == null) continue;
                var r = new Rect(view.x * o.cam.pixelWidth, view.y * o.cam.pixelHeight, view.width * o.cam.pixelWidth, view.height * o.cam.pixelHeight);
                r = Grow(r, BundleGap * o.cam.pixelHeight / 720f);
                if (o.HeadBox(out Rect h, out _) && h.Overlaps(r)) return true;
                if (o.BarBox(out Rect b) && b.Overlaps(r)) return true;
                if (o.LabelBox(out Rect m) && !o.label.GetComponent<Renderer>().forceRenderingOff && m.Overlaps(r)) return true;
            }
            return false;
        }

        // 2026-12-29 Fable 3차 「밝은 철판 · 갈색 벽 앞에서 !! · ! 가 안 읽힘(대비 1.5~1.9:1)」: 글자 둘레 어두운 테두리 2px + 「!」 · 「?」 획 굵게
        static readonly Vector2[] Ring = { new Vector2(2f, 0f), new Vector2(-2f, 0f), new Vector2(0f, 2f), new Vector2(0f, -2f), new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f), new Vector2(1.5f, -1.5f), new Vector2(-1.5f, -1.5f) };
        const float EdgeScale = 1f; // 2027-01-01 「바탕 없이」: 얇은 테두리(1.6px)만
        const float Thick = 1.1f; // 굵게: 같은 색 사본을 좌우로(720p 픽셀)
        TextMesh[] copies; Material ringMat; Font ringFont;
        void SyncOutline()
        {
            if (label == null || cam == null) return;
            var mr = label.GetComponent<MeshRenderer>();
            if (mr == null) return;
            bool on = !string.IsNullOrEmpty(label.text) && !mr.forceRenderingOff;
            if (copies == null)
            {
                if (!on) return;
                copies = new TextMesh[Ring.Length + 2];
                for (int i = 0; i < copies.Length; i++)
                {
                    var go = new GameObject(i < Ring.Length ? "LabelRing" : "LabelThick") { layer = label.gameObject.layer };
                    go.transform.SetParent(label.transform, false);
                    copies[i] = go.AddComponent<TextMesh>();
                }
            }
            bool thick = on && (label.text[0] == '!' || label.text[0] == '?');
            if (on && (ringMat == null || ringFont != label.font))
            {
                if (ringMat != null) Destroy(ringMat);
                ringFont = label.font;
                ringMat = new Material(mr.sharedMaterial) { name = "StatusLabelRing", renderQueue = 2998 };
            }
            float px = cam.pixelHeight / 720f / Ppm(label.transform.position);
            for (int i = 0; i < copies.Length; i++)
            {
                var t = copies[i]; bool edge = i < Ring.Length;
                bool show = edge ? on : thick;
                t.gameObject.SetActive(show);
                if (!show) continue;
                t.font = label.font; t.fontSize = label.fontSize; t.characterSize = label.characterSize; t.fontStyle = label.fontStyle;
                t.anchor = label.anchor; t.alignment = label.alignment; t.lineSpacing = label.lineSpacing; t.text = label.text;
                Vector2 o = edge ? Ring[i] + new Vector2(thick ? Mathf.Sign(Ring[i].x) * (Ring[i].x != 0f ? Thick : 0f) : 0f, 0f) : new Vector2(i == Ring.Length ? Thick : -Thick, 0f);
                bool parry = parryMark;
                if (edge) o *= EdgeScale;
                t.transform.position = label.transform.position + (cam.transform.right * o.x + cam.transform.up * o.y) * px;
                t.transform.rotation = label.transform.rotation;
                t.color = edge ? (parry ? new Color(42f / 255f, 34f / 255f, 0f, 1f) : new Color(0.01f, 0.006f, 0.006f, label.color.a)) : label.color;
                var r = t.GetComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.sharedMaterial = edge ? ringMat : mr.sharedMaterial;
            }
            if (ringMat != null && on) ringMat.mainTexture = mr.sharedMaterial.mainTexture;
        }

        float Covered(Rect mine) // 내 표시 칸 가운데 뒤 경비 몸을 덮는 비율(가장 큰 것)
        {
            float depth = cam.WorldToScreenPoint(bar.position).z, worst = 0f;
            foreach (var o in Shown)
            {
                if (o == this || !o.BodyBox(out Rect body, out float d) || d <= depth + 0.3f) continue;
                float w = Mathf.Min(mine.xMax, body.xMax) - Mathf.Max(mine.xMin, body.xMin), h = Mathf.Min(mine.yMax, body.yMax) - Mathf.Max(mine.yMin, body.yMin);
                if (w > 0f && h > 0f) worst = Mathf.Max(worst, w * h / Mathf.Max(1f, mine.width * mine.height));
            }
            return worst;
        }

        void FadeMarks()
        {
            if (cam == null || bar == null) return;
            float depth = Vector3.Dot(bar.position - cam.transform.position, cam.transform.forward);
            float near = Mathf.Lerp(NearAlpha, 1f, Mathf.InverseLerp(NearFadeTo, NearFadeFrom, depth));
            float cover = 0f;
            bool hasBar = BarBox(out Rect barRect), hasMark = LabelBox(out Rect mark);
            if (hasBar) cover = Covered(barRect);
            if (hasMark) cover = Mathf.Max(cover, Covered(mark));
            MarkAlpha = Mathf.Min(near, Mathf.Lerp(1f, CoverAlpha, cover / 0.4f));
            // 앞 경비 표시에 겹친 뒤 경비 표시는 더 옅게(앞의 것이 읽히게)
            foreach (var o in Shown)
            {
                if (o == this || o.cam == null || o.bar == null || cam.WorldToScreenPoint(o.bar.position).z > depth - 0.3f) continue;
                bool hit = false;
                if (o.LabelBox(out Rect om)) hit |= (hasMark && mark.Overlaps(om)) || (hasBar && barRect.Overlaps(om));
                if (o.BarBox(out Rect ob)) hit |= (hasMark && mark.Overlaps(ob)) || (hasBar && barRect.Overlaps(ob));
                if (hit) MarkAlpha = Mathf.Min(MarkAlpha, BehindMarkAlpha);
            }
            // 쳐내기 · 구르기 신호 「!」는 옅게 하지 않는다
            if (label != null) { var c = label.color; c.a = signalMark ? 1f : Mathf.Max(MarkAlpha, MarkAlpha > BehindMarkAlpha ? 0.9f : 0f); label.color = c; }
            Alpha(barRenderer, MarkAlpha);
            if (barBack != null) Alpha(barBack.GetComponent<Renderer>(), MarkAlpha);
            if (postureBar != null) Alpha(postureBar.GetComponent<Renderer>(), MarkAlpha);
        }
        static void Alpha(Renderer r, float a)
        {
            if (r == null) return;
            var m = r.sharedMaterial;
            if (m == null || !m.HasProperty(SPRender.ColorId)) return;
            var c = m.color; c.a = a; m.color = c;
        }

        // 한글 안내(「[E] 암살」 등)는 원래 글꼴(LegacyRuntime, 한글 없음)로 안 보일 수 있다 → 한글이 든 글일 때만 OS 한글 글꼴로

        // 한글 안내(「[E] 암살」 등)는 원래 글꼴(LegacyRuntime, 한글 없음)로 안 보일 수 있다 → 한글이 든 글일 때만 OS 한글 글꼴로
        static Font koFont; Font baseFont; Material baseMat; bool koOn;
        void SetLabelFont(string text)
        {
            bool ko = false;
            foreach (char ch in text) if ((ch >= 0xAC00 && ch <= 0xD7A3) || ch == 0x25BC) { ko = true; break; } // ▼(3차)도 OS 글꼴로
            if (ko == koOn) return;
            var mr = label.GetComponent<MeshRenderer>();
            if (baseFont == null) { baseFont = label.font; baseMat = mr != null ? mr.sharedMaterial : null; }
            if (ko && koFont == null)
            {
                try { koFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "NanumGothic" }, 96); } catch { koFont = null; }
                if (koFont == null) return;
            }
            koOn = ko;
            label.font = ko ? koFont : baseFont;
            if (mr != null) mr.sharedMaterial = ko ? koFont.material : baseMat;
        }

        Transform barBack, postureBar; // 2027-01-01: 새 막대는 DrawBar가 그린다(아래 둘은 쓰지 않는 자리)

        /// <summary>몸이 바닥에 누워 「멈춘」 뒤 그 몸 아래에 웅덩이를 한 번 만든다.
        /// KnockedOutTime + FallDelay는 쓰러지기 「시작」하는 때다(칼 암살은 그때 아직 서 있고, 눕기까지 1초쯤 더 걸리며 그동안 몸이 옮겨진다).
        /// 그래서 골반이 발밑에서 poolHipHeight 안으로 내려오고, 속도가 poolStillSpeed 아래인 상태가 poolStillTime 동안 이어질 때까지 기다린다
        /// (2026-12-15: 예전에는 한 프레임만 느려져도 만들어서, 몸이 그 뒤 0.8m 더 옮겨져 웅덩이가 선 자리에 남았다).
        /// 다 누운 때(Settled)에서 poolMaxWait가 더 지나면 조건 없이 만든다.
        /// 칼 죽음 = 골반과 가슴 사이(상체) 아래에 큰 웅덩이, 주먹 기절 = 머리 아래에 작은 웅덩이(입·코에서 흐른 피. 골반 아래면 몸에 다 가려진다).
        /// 기절한 뒤 찔려 죽으면 그 자리에 큰 웅덩이를 하나 더 만든다.
        /// 끌어 옮겨도 새로 만들지 않는다(웅덩이는 원래 자리에 남는다). 「피 표현」이 꺼져 있으면 BloodFx가 아무것도 만들지 않는다.</summary>
        void UpdateBloodPool()
        {
            if (Time.time < guard.KnockedOutTime + guard.FallDelay) return;
            bool dead = guard.IsDead;
            if (!dead) return; // 2026-12-26 Fable 7차 8번 「기절한 경비 밑 피 웅덩이(32_3) 없앰」: 기절은 피를 흘리지 않는다
            if (dead ? bigPoolDone : smallPoolDone) return;

            if (!bonesLooked)
            {
                bonesLooked = true;
                var an = guard.GetComponentInChildren<Animator>();
                if (an != null && an.isHuman)
                {
                    hips = an.GetBoneTransform(HumanBodyBones.Hips);
                    chest = an.GetBoneTransform(HumanBodyBones.Chest);
                    if (chest == null) chest = an.GetBoneTransform(HumanBodyBones.Spine);
                    head = an.GetBoneTransform(HumanBodyBones.Head);
                }
            }

            bool timeout = Time.time >= guard.KnockedOutTime + guard.FallDelay + GuardAI.SettleTime + poolMaxWait;
            if (hips == null)
            {
                if (!guard.Settled) return; // 뼈가 없으면 다 누운 때까지 기다린다
            }
            else if (!timeout)
            {
                Vector3 hp = hips.position;
                float speed = hipSeen ? (hp - lastHip).magnitude / Mathf.Max(Time.deltaTime, 0.0001f) : float.MaxValue;
                lastHip = hp; hipSeen = true;
                bool still = hp.y - guard.transform.position.y <= poolHipHeight && speed <= poolStillSpeed;
                stillFor = still ? stillFor + Time.deltaTime : 0f;
                if (stillFor < poolStillTime) return; // 아직 쓰러지는 중이거나 방금 멈췄다
            }

            Vector3 at;
            if (hips == null) at = guard.transform.position + Vector3.up * 0.2f;
            else if (dead)
            {
                at = chest != null ? Vector3.Lerp(hips.position, chest.position, 0.5f) : hips.position;
                // 2026-12-15: 몸 한가운데 아래면 몸통이 웅덩이를 거의 다 가린다 → 몸 옆(카메라 반대쪽: 몸 너머 화면 가운데)으로 흘러나오게 중심을 옮긴다. 카메라 쪽은 화면 아래로 잘렸다
                Vector3 axis = (head != null ? head.position : (chest != null ? chest.position : at)) - hips.position;
                axis.y = 0f;
                if (axis.sqrMagnitude > 0.01f)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, axis.normalized);
                    var cam = Camera.main;
                    if (cam != null && Vector3.Dot(cam.transform.position - at, side) > 0f) side = -side;
                    at += side * poolSideShift;
                }
            }
            else at = head != null ? head.position : hips.position;
            Vector2 r = dead ? deadPoolSize : knockoutPoolSize;
            BloodFx.Pool(at, Random.Range(r.x, r.y), dead ? poolGrowTime : poolGrowTime * 0.8f, hips);
            // 바닥을 못 찾았거나 피 표현이 꺼져 있어도 다시 시도하지 않는다(매 프레임 레이캐스트 방지). 이유는 BloodFx가 로그에 남긴다
            smallPoolDone = true;
            if (dead) bigPoolDone = true;
            stillFor = 0f; hipSeen = false; // 기절 뒤 찔려 죽는 경우를 위해 다시 잰다
        }
    }
}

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
        const float LabelBright = 0.45f; // 2026-12-26 Fable 6차 4번: 0.6 → 0.45(밝기 낮춤)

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

            if (guard.IsKnockedOut)
            {
                // 쓰러진 경비(기절·죽음): 머리 위 표시는 아무것도 띄우지 않는다.
                // 2026-12-14 사용자 지시 "zzz표현도 없애 그냥 피좀 나와서 19받는걸로": Zz·회색 구슬을 없애고 몸 아래 피 웅덩이로 보인다.
                if (label != null) label.text = "";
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
                    case GuardState.Search: text = "??"; break;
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
                if (windup) { text = signal ? "!!" : "!"; c = signal ? Color.Lerp(new Color(1f, 0.78f, 0.05f), new Color(1f, 0.92f, 0.2f), 0.5f + 0.5f * Mathf.Sin(Time.time * cs.windupBlinkSpeed)) : new Color(1f, 0.5f, 0.3f); }
                // 2026-12-27 Fable 9차 3번: 강공격 예고는 빨간 「!!!」(막기 · 쳐내기 안 됨 → 구르기)
                bool heavySig = windup && guard.Combat.HeavySignal;
                if (heavySig) { text = "!!!"; c = Color.Lerp(new Color(1f, 0.04f, 0.02f), new Color(1f, 0.22f, 0.12f), 0.5f + 0.5f * Mathf.Sin(Time.time * cs.windupBlinkSpeed)); signal = true; }
                // 2026-12-13 사용자 지시: 등 뒤에 들어서면 바로 머리 위에 암살 키를 띄운다(화면 아래 안내와 함께)
                if (tools == null) tools = FindAnyObjectByType<PlayerTools>();
                bool mark = !fight && tools != null && (tools.TakedownTarget == guard || (tools.TakedownTarget == null && tools.AirTarget == guard));
                // 2026-12-25 Fable 블라인드 평가 1번: 머리 위에 무엇을 하는 키인지까지 「[E] 암살」. 5번: 자세가 무너진 경비 머리 위에 「[E] 숨통 끊기」
                // 2026-12-25 Fable 3차 버그 「[E] 암살 · [E] 숨통 끊기가 두 벌로 나옴(하나만)」: 글은 화면 위 큰 안내(PlayerTools.Prompt) 하나만 — 머리 위는 노란 ▼ 표시만
                if (mark) { text = "▼"; c = new Color(1f, 0.92f, 0.5f); }
                bool finish = fight && PlayerCombat.Instance != null && PlayerCombat.Instance.FinisherTarget == guard.Combat;
                if (finish) { text = "▼"; c = new Color(1f, 0.42f, 0.36f); mark = true; }
                SetLabelFont(text);
                label.text = text;
                // 2026-12-26 Fable 5차 8번 「막대 위 원뿔 도형이 무엇인지 모름」: 밤 화면 노출에서 빛나지 않는 글자가 번져 「!」가 원뿔처럼 뭉개졌다 → 밝기를 낮춰 모양이 남게
                label.color = new Color(c.r * LabelBright, c.g * LabelBright, c.b * LabelBright, 1f);
                float pulse = mark ? 1.15f + 0.1f * Mathf.Sin(Time.time * 9f) : signal ? 1.7f : windup ? cs.windupLabelScale :s == GuardState.Alert ? 1f + 0.15f * Mathf.Sin(Time.time * 12f) : 1f;
                float grow = fight || mark ? 1f : 0.8f + 0.5f * guard.Suspicion; // 전투 중엔 의심 배율을 빼서 !!가 화면을 가리지 않게
                label.transform.localScale = labelBaseScale * grow * pulse;
                if (cam != null) label.transform.rotation = cam.transform.rotation;
            }

            if (orb != null)
            {
                // 평온한 순찰에서는 구슬을 숨긴다(늘 떠 있는 빛 구슬은 시제품처럼 보였다 — 2026-12-11 플레이 점검).
                // 의심·수색·경보·전투일 때만 작게 띄워 상태 변화를 알린다.
                bool calm = s == GuardState.Patrol && guard.Suspicion <= 0.02f && !fight;
                orb.enabled = !calm;
                orb.transform.localScale = Vector3.one * 0.11f;
            }
            if (orbMat != null)
            {
                SPRender.SetColor(orbMat, c);
                SPRender.SetEmission(orbMat, Color.black); // 2026-12-26 Fable 5차 8번 「막대가 빛 번짐으로 뭉개짐 → 번짐 끄기」: 0.6 → 0(바탕색만)
            }

            UpdatePostureBar(fight);
            if (bar != null)
            {
                // 2026-12-25 Fable 2차 2번 「체력 막대를 눈에 띄게」: 전투 중에는 1.4배 길고 1.8배 두껍게, 검은 바탕 위 빨강(남은 대 수만큼)
                if (barBaseScale.x <= 0f) barBaseScale = bar.localScale;
                float wide = fight ? 1.4f : 1f;
                float w = Mathf.Max(0.001f, (fight ? guard.Combat.Health01 : guard.Suspicion) * barWidth * wide);
                Vector3 sc = barBaseScale;
                bar.localScale = new Vector3(w, sc.y * (fight ? 1.8f : 1f), sc.z);
                UpdateBarBack(fight, sc);
                if (fight) c = Color.Lerp(new Color(1f, 0.2f, 0.15f), new Color(0.35f, 1f, 0.4f), guard.Combat.Health01);
                if (cam != null) bar.rotation = cam.transform.rotation;
                bar.gameObject.SetActive(fight || (guard.Suspicion > 0.01f && s != GuardState.Alert));
                if (barMat != null)
                {
                    SPRender.SetColor(barMat, c * BarBright); // 2026-12-26 Fable 6차 4번 「밝기 낮춤」
                    SPRender.SetEmission(barMat, Color.black); // 2026-12-26 Fable 5차 8번: 발광 끔(색은 바탕색으로 그대로 보인다)
                }
            }
            ApplyScreenCap();
        }

        /// <summary>
        /// 2026-12-26 Fable 6차 4번 「머리 위 막대 · !/? 가 가까이서 화면 1/3을 덮음」(39, 65_2, 69): 표시 전체(가장 넓은 전투 막대 기준)가
        /// 화면 너비의 MaxScreenWidth를 넘지 않게 카메라 거리에 맞춰 줄인다(멀리서는 그대로).
        /// </summary>
        public const float MaxScreenWidth = 0.12f, BarBright = 0.7f;
        void ApplyScreenCap()
        {
            if (cam == null || bar == null) return;
            float depth = Mathf.Max(0.05f, Vector3.Dot(bar.position - cam.transform.position, cam.transform.forward));
            float viewW = 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * Mathf.Max(0.5f, cam.aspect);
            float k = Mathf.Min(1f, MaxScreenWidth * viewW / (barWidth * 1.4f + 0.06f));
            if (k >= 0.999f) return;
            Vector3 kk = new Vector3(k, k, 1f);
            bar.localScale = Vector3.Scale(bar.localScale, kk);
            if (barBack != null) barBack.localScale = Vector3.Scale(barBack.localScale, kk);
            if (postureBar != null)
            {
                postureBar.localScale = Vector3.Scale(postureBar.localScale, kk);
                postureBar.localPosition = bar.localPosition + Vector3.down * (0.16f * k);
            }
            if (label != null) label.transform.localScale *= k;
            if (orb != null) orb.transform.localScale *= k;
        }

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

        Vector3 barBaseScale; Transform barBack;
        /// <summary>전투 중 체력 막대 뒤 검은 바탕(전체 길이)</summary>
        void UpdateBarBack(bool fight, Vector3 sc)
        {
            if (barBack == null)
            {
                barBack = Instantiate(bar.gameObject, bar.parent).transform;
                barBack.name = "HealthBack";
                var r = barBack.GetComponent<Renderer>();
                if (r != null) { var m = r.material; SPRender.SetColor(m, new Color(0.03f, 0.03f, 0.03f)); SPRender.SetEmission(m, Color.black); }
            }
            barBack.gameObject.SetActive(fight);
            if (!fight) return;
            barBack.localScale = new Vector3(barWidth * 1.4f + 0.06f, sc.y * 1.8f + 0.04f, sc.z);
            barBack.localPosition = bar.localPosition;
            if (cam != null) { barBack.rotation = cam.transform.rotation; barBack.position = bar.position + cam.transform.forward * 0.01f; }
        }

        // 2026-12-25 Fable 5번 「경비 머리 위 체력/자세 게이지」: 전투 중 체력 막대 아래에 자세 막대(베인 수 / 무너질 때까지, 무너지면 꽉 차서 깜박임)
        Transform postureBar; Material postureMat;
        void UpdatePostureBar(bool fight)
        {
            if (bar == null) return;
            if (postureBar == null)
            {
                postureBar = Instantiate(bar.gameObject, bar.parent).transform;
                postureBar.name = "PostureBar";
                postureBar.localPosition = bar.localPosition + Vector3.down * 0.12f;
                var pr = postureBar.GetComponent<Renderer>();
                if (pr != null) postureMat = pr.material;
            }
            var gc = guard.Combat;
            bool on = fight && gc != null;
            postureBar.gameObject.SetActive(on);
            if (!on) return;
            float k = gc.Posture01;
            Vector3 sc = barBaseScale.x > 0f ? barBaseScale : bar.localScale;
            postureBar.gameObject.SetActive(k > 0.001f); // 2026-12-25 2차: 쳐낸 뒤 비틀거리는 동안만(남은 시간)
            postureBar.localScale = new Vector3(Mathf.Max(0.001f, k * barWidth * 1.4f), sc.y * 1.2f, sc.z);
            postureBar.localPosition = bar.localPosition + Vector3.down * 0.16f;
            if (cam != null) postureBar.rotation = cam.transform.rotation;
            Color pc = gc.Broken ? Color.Lerp(new Color(1f, 0.42f, 0.36f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 14f)) : new Color(1f, 0.78f, 0.25f);
            if (postureMat != null) { SPRender.SetColor(postureMat, pc); SPRender.SetEmission(postureMat, Color.black); } // 5차 8번: 발광 끔
        }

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

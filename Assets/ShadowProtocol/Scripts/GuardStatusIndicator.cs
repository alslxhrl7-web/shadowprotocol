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
                if (windup) { text = "!!"; c = Color.Lerp(c, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * cs.windupBlinkSpeed)); }
                // 2026-12-13 사용자 지시: 등 뒤에 들어서면 바로 머리 위에 암살 키를 띄운다(화면 아래 안내와 함께)
                if (tools == null) tools = FindAnyObjectByType<PlayerTools>();
                bool mark = !fight && tools != null && (tools.TakedownTarget == guard || (tools.TakedownTarget == null && tools.AirTarget == guard));
                if (mark) { text = "[E]"; c = new Color(1f, 0.92f, 0.5f); }
                label.text = text;
                label.color = c;
                float pulse = mark ? 1.15f + 0.1f * Mathf.Sin(Time.time * 9f) : windup ? cs.windupLabelScale :s == GuardState.Alert ? 1f + 0.15f * Mathf.Sin(Time.time * 12f) : 1f;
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
                SPRender.SetEmission(orbMat, c * 1.5f);
            }

            if (bar != null)
            {
                float w = Mathf.Max(0.001f, (fight ? guard.Combat.Health01 : guard.Suspicion) * barWidth);
                Vector3 sc = bar.localScale;
                bar.localScale = new Vector3(w, sc.y, sc.z);
                if (cam != null) bar.rotation = cam.transform.rotation;
                bar.gameObject.SetActive(fight || (guard.Suspicion > 0.01f && s != GuardState.Alert));
                if (barMat != null)
                {
                    SPRender.SetColor(barMat, c);
                    SPRender.SetEmission(barMat, c);
                }
            }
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

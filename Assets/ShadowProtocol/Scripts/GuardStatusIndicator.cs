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

        Transform hips;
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

            if (guard.IsKnockedOut && Time.time < guard.KnockedOutTime + guard.FallDelay + 1.2f)
            {
                // 암살 연출: 타격 순간과 그 뒤 잠시(찌른 채 누르고 있는 동안)는 표시를 숨긴다
                if (label != null) label.text = "";
                if (orb != null) orb.enabled = false;
                if (bar != null) bar.gameObject.SetActive(false);
                return;
            }
            if (guard.IsKnockedOut)
            {
                // 기절: 회색 구슬 + Zz
                Color ko = new Color(0.55f, 0.58f, 0.65f);
                if (label != null)
                {
                    label.text = "Zz";
                    label.color = ko;
                    label.transform.localScale = labelBaseScale * 0.6f;
                    // 쓰러진 몸(골반) 바로 위에 표시
                    if (hips == null) { var an = guard.GetComponentInChildren<Animator>(); if (an != null && an.isHuman) hips = an.GetBoneTransform(HumanBodyBones.Hips); }
                    label.transform.position = (hips != null ? hips.position : guard.transform.position) + Vector3.up * 0.75f;
                    if (cam != null) label.transform.rotation = cam.transform.rotation;
                }
                if (orb != null) orb.enabled = false;
                if (orbMat != null) { SPRender.SetColor(orbMat, ko); SPRender.SetEmission(orbMat, ko * 0.3f); }
                if (bar != null) bar.gameObject.SetActive(false);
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
    }
}

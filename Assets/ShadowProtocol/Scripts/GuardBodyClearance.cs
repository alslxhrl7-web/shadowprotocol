using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-30 「경비 머리가 주인공 어깨 · 가슴 속으로 파고듦」(맞는 순간 멈춤 1차 판정 사진 새판_S1_맞은뒤0.121s): 경비 공격 동작은 허리를 크게 숙여
    /// 중심 사이 1.27~1.34m에서도 머리가 주인공 몸통 안으로 들어갔다(공격 시작 거리 1.6은 그대로 둔다).
    /// 애니메이션 · 손 · 발 손질이 다 끝난 뒤, 경비 몸(머리 · 가슴 · 골반 · 무릎)과 주인공 몸(머리 · 가슴 · 허리 · 골반 · 다리)을 공으로 보고
    /// 겹친 만큼 경비 모델(애니메이터가 붙은 자식)만 수평으로 뒤로 물린다. 경비 자리(길찾기 · 공격 거리 · 맞음 판정 거리)는 그대로다.
    /// 겹치면 바로 물리고, 풀리면 ReleaseSpeed로 천천히 제자리로 돌아온다.
    /// </summary>
    [DefaultExecutionOrder(990)]
    public class GuardBodyClearance : MonoBehaviour
    {
        const float MaxPush = 0.55f, ReleaseSpeed = 0.6f, Margin = 0.05f, Near = 2.2f;
        static readonly HumanBodyBones[] GuardParts = { HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg };
        static readonly float[] GuardRadius = { 0.13f, 0.2f, 0.17f, 0.09f, 0.09f };
        static readonly HumanBodyBones[] HeroParts = { HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Spine, HumanBodyBones.Hips, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg };
        static readonly float[] HeroRadius = { 0.13f, 0.24f, 0.25f, 0.26f, 0.15f, 0.15f, 0.11f, 0.11f }; // 도포 자락 두께 포함(2027-01-01: 옆구리 · 골반 키움)
        const float ThighRadius = 0.12f; // 2027-01-01: 무릎을 들 때 허벅지 가운데(골반~무릎 뼈 사이)가 옆구리에 묻혀 두 점 더 잰다
        Transform lUp, rUp;

        Transform model; Vector3 applied; bool ok; // applied = 지난번에 모델 localPosition에 더한 값(다른 손질의 += 높이 바꾸기를 지우지 않게 차이만 더한다)
        readonly Transform[] g = new Transform[5];
        static Transform[] hero; static Animator heroAnim;
        Vector3 offset; // 지금 물린 거리(월드, 수평)

        /// <summary>지금 경비 모델을 뒤로 물린 거리(m). 시험 기록용</summary>
        public float PushNow => offset.magnitude;

        void Start()
        {
            var a = GetComponentInChildren<Animator>();
            if (a == null || !a.isHuman || a.transform == transform) { enabled = false; return; } // 애니메이터가 뿌리에 있으면 옮길 모델이 없다
            model = a.transform;
            for (int i = 0; i < GuardParts.Length; i++) g[i] = a.GetBoneTransform(GuardParts[i]);
            lUp = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg); rUp = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            ok = g[0] != null && g[1] != null;
        }

        static bool HeroBones()
        {
            var pc = PlayerCombat.Instance;
            if (pc == null) return false;
            if (heroAnim == null || !heroAnim.isActiveAndEnabled || heroAnim.GetComponentInParent<PlayerCombat>() != pc)
            {
                heroAnim = null; hero = null;
                foreach (var an in pc.GetComponentsInChildren<Animator>()) if (an.isHuman) { heroAnim = an; break; }
                if (heroAnim == null) return false;
                hero = new Transform[HeroParts.Length];
                for (int i = 0; i < HeroParts.Length; i++) hero[i] = heroAnim.GetBoneTransform(HeroParts[i]);
            }
            return hero != null;
        }

        void LateUpdate()
        {
            if (!ok || model == null) return;
            Vector3 want = Vector3.zero;
            var pc = PlayerCombat.Instance;
            if (pc != null && HeroBones())
            {
                Vector3 d0 = pc.transform.position - transform.position; d0.y = 0f;
                if (d0.sqrMagnitude < Near * Near)
                {
                    // 경비 쪽 → 주인공 반대 방향(수평)으로 물린다. 뼈 자리는 지금 물린 만큼을 빼서 잰다
                    Vector3 away = d0.sqrMagnitude > 1e-4f ? -d0.normalized : -transform.forward;
                    float need = 0f;
                    for (int i = 0; i < g.Length + 2; i++)
                    {
                        Vector3 p; float gr;
                        if (i < g.Length) { if (g[i] == null) continue; p = g[i].position - offset; gr = GuardRadius[i]; }
                        else
                        {
                            Transform up = i == g.Length ? lUp : rUp, knee = i == g.Length ? g[3] : g[4];
                            if (up == null || knee == null) continue;
                            p = (up.position + knee.position) * 0.5f - offset; gr = ThighRadius;
                        }
                        for (int j = 0; j < hero.Length; j++)
                        {
                            if (hero[j] == null) continue;
                            Vector3 q = hero[j].position;
                            float r = gr + HeroRadius[j] + Margin;
                            float dy = p.y - q.y;
                            if (Mathf.Abs(dy) >= r) continue;
                            float rh = Mathf.Sqrt(r * r - dy * dy); // 이 높이에서 수평으로 떨어져야 할 거리
                            Vector3 h = p - q; h.y = 0f;
                            float along = Vector3.Dot(h, away); // 물리는 방향 성분
                            float side2 = h.sqrMagnitude - along * along;
                            if (side2 >= rh * rh) continue;
                            float push = Mathf.Sqrt(rh * rh - side2) - along; // away로 이만큼 가면 겹침이 풀린다
                            if (push > need) need = push;
                        }
                    }
                    if (need > 0f) want = away * Mathf.Min(need, MaxPush);
                }
            }
            // 겹치면 바로, 풀리면 천천히
            if (want.sqrMagnitude >= offset.sqrMagnitude - 1e-6f) offset = want;
            else offset = Vector3.MoveTowards(offset, want, ReleaseSpeed * Time.deltaTime);
            Vector3 local = model.parent != null ? model.parent.InverseTransformVector(offset) : offset;
            if ((local - applied).sqrMagnitude > 1e-10f) { model.localPosition += local - applied; applied = local; }
        }

        void OnDisable() { if (model != null) model.localPosition -= applied; applied = Vector3.zero; offset = Vector3.zero; }
    }
}

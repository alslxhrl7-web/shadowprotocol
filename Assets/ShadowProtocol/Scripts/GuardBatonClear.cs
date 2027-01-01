using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-30 「경비 봉이 상자 옆면을 뚫음」(맞는 순간 멈춤 1차 판정 사진 새판_S2_맞은뒤0.132s · 0.353s): 봉을 든 채 서 있는 경비의 봉 끝이 옆 상자 안으로 들어갔다.
    /// 휘두르기 · 몸 물리기까지 끝난 뒤(실행 순서 995) 손잡이 → 봉 끝 선을 쏴서, 인물이 아닌 물체(상자 · 벽 · 기둥)에 닿으면
    /// 봉이 그 표면을 따라 비켜나도록 손목을 돌린다(MaxBend도 안, 프레임마다 부드럽게). 휘두르는 손 자리 · 맞음 판정은 그대로다.
    /// </summary>
    [DefaultExecutionOrder(995)]
    public class GuardBatonClear : MonoBehaviour
    {
        const float MaxBend = 45f, InSpeed = 600f, OutSpeed = 180f, Radius = 0.05f, Skin = 0.05f; // 2026-12-30 감독 「화면에선 여전히 닿아 보임 → 봉 굵기 이상(3~5cm) 여유」: 봉 반지름 약 1.5cm + 3.5cm

        GuardGear gear; GuardAI guard; Transform hand;
        Vector3 gripL = new Vector3(0f, 0f, 0.05f), tipL = new Vector3(0f, 0f, -0.55f); bool measured;
        Quaternion bend = Quaternion.identity; float bendDeg; // 지금 손목에 더한 회전(월드)

        /// <summary>지금 봉을 비켜 돌린 각(도). 시험 기록용</summary>
        public float BendNow => bendDeg;

        void Start()
        {
            gear = GetComponent<GuardGear>(); guard = GetComponent<GuardAI>();
            var a = GetComponentInChildren<Animator>();
            if (gear == null || a == null || !a.isHuman) { enabled = false; return; }
            hand = a.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) enabled = false;
        }

        void Measure()
        {
            measured = true;
            var bt = gear.baton.transform;
            float zMin = float.MaxValue, zMax = float.MinValue;
            foreach (var mf in gear.baton.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 l = bt.InverseTransformPoint(mf.transform.TransformPoint(c));
                    if (l.z < zMin) zMin = l.z; if (l.z > zMax) zMax = l.z;
                }
            }
            if (zMin < zMax) { tipL = new Vector3(0f, 0f, zMin); gripL = new Vector3(0f, 0f, Mathf.Min(zMax, 0.05f)); }
        }

        static bool IsChar(Collider c) => c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null;
        static readonly Collider[] cols = new Collider[16];

        /// <summary>2027-01-01 2판: 봉(손잡이 a → 끝 b, 반지름 Radius = 봉 굵기 + 여유)이 인물 아닌 물체와 겹치는가, 겹치면 빠져나올 쪽(수평 법선 어림).
        /// 1판은 손잡이에서 쏜 광선이 이미 물체 속에서 시작하면 그 맞음을 버려, 휘두를 때 · 서자마자 상자 속에 든 봉을 못 잡았다(고침2_S2: 0cm 36프레임)</summary>
        static bool Overlaps(Vector3 a, Vector3 b, out Vector3 away)
        {
            away = Vector3.zero; bool any = false;
            int n = Physics.OverlapCapsuleNonAlloc(a, b, Radius, cols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = cols[i];
                if (c == null || IsChar(c)) continue;
                any = true;
                Vector3 p = b; Vector3 q;
                bool convexOk = !(c is MeshCollider mc) || mc.convex;
                if (convexOk) { q = c.ClosestPoint(p); if ((p - q).sqrMagnitude < 1e-8f) q = c.bounds.center; }
                else q = c.bounds.center;
                Vector3 v = p - q; v.y = 0f;
                if (v.sqrMagnitude < 1e-6f) { v = b - c.bounds.center; v.y = 0f; }
                away += v.normalized;
            }
            if (any && away.sqrMagnitude < 1e-6f) away = Vector3.up;
            away.Normalize();
            return any;
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0f || gear.baton == null || gear.BatonDropped || !gear.baton.activeInHierarchy || (guard != null && guard.IsKnockedOut)) { bendDeg = 0f; bend = Quaternion.identity; return; }
            if (!measured) Measure();
            var bt = gear.baton.transform;
            Vector3 grip = bt.TransformPoint(gripL), tip = bt.TransformPoint(tipL);
            Vector3 d = tip - grip; float len = d.magnitude;
            if (len < 0.1f) return;
            d /= len;
            Vector3 piv = hand.position; // 실제로 도는 중심(손목 뼈). 검사도 이 점을 중심으로 돌린 봉으로 한다
            Vector3 tipX = grip + d * (len + Skin);
            // 원하는 회전: 겹치면 빠져나올 쪽으로 5도씩 늘려 처음으로 비는 각(위 · 옆 두 축 중 먼저 비는 쪽)
            Quaternion want = Quaternion.identity; float wantDeg = 0f;
            if (Overlaps(grip, tipX, out Vector3 away))
            {
                Vector3 ax1 = Vector3.Cross(d, away); if (ax1.sqrMagnitude < 1e-6f) ax1 = Vector3.Cross(d, Vector3.up); ax1.Normalize();
                Vector3 ax2 = Vector3.Cross(d, Vector3.up); if (ax2.sqrMagnitude < 1e-6f) ax2 = ax1; ax2.Normalize(); // 봉 끝을 위로 드는 쪽
                if (Vector3.Dot(Vector3.Cross(ax2, d), Vector3.up) < 0f) ax2 = -ax2;
                bool found = false;
                for (float a = 5f; a <= MaxBend + 0.01f && !found; a += 5f)
                    foreach (var ax in new[] { ax1, ax2 })
                    {
                        Quaternion q = Quaternion.AngleAxis(a, ax);
                        Vector3 g2 = piv + q * (grip - piv), t2 = g2 + (q * d) * (len + Skin);
                        want = q; wantDeg = a;
                        if (!Overlaps(g2, t2, out _)) { found = true; break; }
                    }
            }
            // 들어갈 때는 빠르게, 풀 때는 천천히
            float rate = (wantDeg > bendDeg ? InSpeed : OutSpeed) * Time.deltaTime;
            float t = Mathf.Abs(wantDeg - bendDeg) < 1e-3f ? 1f : Mathf.Clamp01(rate / Mathf.Max(1e-3f, Quaternion.Angle(bend, want)));
            bend = Quaternion.Slerp(bend, want, t);
            bendDeg = Quaternion.Angle(Quaternion.identity, bend);
            if (bendDeg < 0.05f) return;
            // 손목 뼈만 돌린다(손 자리를 옮기면 손목이 아래팔에서 떨어져 보인다. 손잡이는 손바닥 안이라 몇 cm만 움직인다)
            hand.rotation = bend * hand.rotation;
        }
    }
}

using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 고정 각도로 플레이어를 부드럽게 따라가는 3인칭 탑다운 카메라.
    /// </summary>
    public class TopDownCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset = new Vector3(0f, 14.5f, -8.5f);
        public float followSharpness = 6f;
        public float lookHeight = 0.5f;

        [Header("Focus clamp (맵 밖이 덜 보이게)")]
        public bool clampFocus = true;
        public Vector2 focusMin = new Vector2(-10.5f, -7f);
        public Vector2 focusMax = new Vector2(10.5f, 7f);

        Vector3 Focus()
        {
            Vector3 p = target.position;
            if (clampFocus)
            {
                p.x = Mathf.Clamp(p.x, focusMin.x, focusMax.x);
                p.z = Mathf.Clamp(p.z, focusMin.y, focusMax.y);
            }
            return p;
        }

        void Start()
        {
            Snap();
        }

        public void Snap()
        {
            if (target == null) return;
            transform.position = Focus() + offset;
            transform.rotation = Quaternion.LookRotation(-offset + Vector3.up * lookHeight, Vector3.up);
        }

        // ---------------- 2026-12-26 Fable 7차 6번 「실내에서 작전 보기를 켜면 지붕 · 천창만 보임」(64_2) ----------------
        // 켤 때 주인공 위에 천장이 있으면(위로 RoofProbe m 안에 막힘) 주인공 발밑보다 RoofAbove m 넘게 높은 곳에서 시작하는 물체를
        // RoofRadius m 안에서 「그림자만」으로 바꿔 숨긴다(빛 · 그림자는 그대로). 끄면 되돌린다. 인물 · 목표 표시는 건드리지 않는다.
        const float RoofProbe = 12f, RoofAbove = 2.3f, RoofRadius = 45f;
        readonly System.Collections.Generic.List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode mode)> hiddenRoofs = new System.Collections.Generic.List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>();
        readonly System.Collections.Generic.List<Renderer> disabledRoofs = new System.Collections.Generic.List<Renderer>();
        float roofRecheck;
        /// <summary>시험 기록용: 지금 숨긴 지붕 렌더러 수</summary>
        public int HiddenRoofCount => hiddenRoofs.Count + disabledRoofs.Count;

        void OnEnable() { HideRoofs(); }
        void OnDisable() { RestoreRoofs(); }

        void HideRoofs()
        {
            RestoreRoofs();
            if (target == null) return;
            Vector3 feet = target.position;
            // 2026-12-27 Fable 9차 8번 「실내 Tab 위에서 보기가 지붕만 보임」(완주판 92_2): 주인공이 천창(충돌체 없는 유리) 바로 밑이면 위로 쏜 한 줄이 빠져나가 바깥으로 봤다
            // → 주인공 자리와 둘레 2m 네 곳 중 하나라도 위가 막히면 실내
            bool indoor = false;
            foreach (var o in new[] { Vector3.zero, new Vector3(2f, 0f, 0f), new Vector3(-2f, 0f, 0f), new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, -2f) })
                if (Physics.Raycast(feet + o + Vector3.up * 1.9f, Vector3.up, RoofProbe, ~0, QueryTriggerInteraction.Ignore)) { indoor = true; break; }
            var all = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            // 2026-12-27 1차 실행판 확인 3/32_1 「사무실 (-6.4, 15.0)에서 위에서 보기가 검은 지붕만」: 사무동 천장 판(AnnexCeiling) · 지붕(WH7_AnnexRoof)에 충돌체가 없어
            // 위로 쏜 다섯 줄이 모두 빠져나가 「바깥」으로 판정했다 → 충돌체가 없어도 머리 위(2.3~12m)를 넓은 판(가로 · 세로 3m 넘음, 두께 2m 아래)이 덮으면 실내
            if (!indoor)
                foreach (var r in all)
                {
                    if (r == null || !r.enabled) continue;
                    Bounds b = r.bounds;
                    if (b.min.y < feet.y + RoofAbove || b.min.y > feet.y + RoofProbe || b.size.y > 2f || b.size.x < 3f || b.size.z < 3f) continue;
                    if (feet.x < b.min.x || feet.x > b.max.x || feet.z < b.min.z || feet.z > b.max.z) continue;
                    if (r.GetComponentInParent<GuardAI>() != null || r.GetComponentInParent<PlayerController>() != null) continue;
                    indoor = true; break;
                }
            if (!indoor) return; // 바깥: 숨길 것 없음
            foreach (var r in all)
            {
                if (r == null || !r.enabled || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                Bounds b = r.bounds;
                if (b.min.y < feet.y + RoofAbove) continue;
                Vector3 c = b.ClosestPoint(feet); c.y = feet.y;
                if ((c - feet).sqrMagnitude > RoofRadius * RoofRadius) continue;
                if (r.GetComponentInParent<GuardAI>() != null || r.GetComponentInParent<PlayerController>() != null) continue;
                // 2026-12-27: 원래 그림자를 안 드리우던 것(지붕 WH7_Roof · 천장 판 등)을 「그림자만」으로 바꾸면 실내에 없던 그림자가 생겨 오히려 어두워진다 → 그런 것은 꺼 둔다
                if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) { disabledRoofs.Add(r); r.enabled = false; continue; }
                hiddenRoofs.Add((r, r.shadowCastingMode));
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        void RestoreRoofs()
        {
            foreach (var (r, mode) in hiddenRoofs) if (r != null) r.shadowCastingMode = mode;
            hiddenRoofs.Clear();
            foreach (var r in disabledRoofs) if (r != null) r.enabled = true;
            disabledRoofs.Clear();
        }

        void LateUpdate()
        {
            if (target == null) return;
            // 위에서 보는 동안 바깥 → 실내로 걸어 들어가면 지붕을 그때 숨긴다(1초마다 확인, 이미 숨겼으면 그대로)
            roofRecheck -= Time.unscaledDeltaTime;
            if (roofRecheck <= 0f) { roofRecheck = 1f; if (HiddenRoofCount == 0) HideRoofs(); }
            Vector3 desired = Focus() + offset;
            float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desired, t);
            transform.rotation = Quaternion.LookRotation(-offset + Vector3.up * lookHeight, Vector3.up);
        }
    }
}

using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 후드 흔들림(2026-12-11): 머리 회전·몸 가속에 늦게 따라오는 천을 블렌드셰이프 4개(HoodSwayL/R/F/B, 최대 1.4cm)로 낸다.
    /// 셰이프는 Blender finalize.py가 머리·얼굴판과 틈이 있는 챙·뒷자락에만 만든다(몸통에 붙은 아랫단은 움직이지 않아 어깨를 뚫지 않는다).
    /// 2차 스프링(감쇠비 0.35, 3.2Hz) — 고개를 휙 돌리면 자락이 반대로 쏠렸다가 한두 번 출렁이고 멈춘다.
    /// </summary>
    [DefaultExecutionOrder(1000)] // 절차 자세(CharacterProceduralPose)가 머리를 고친 뒤
    public class HoodSway : MonoBehaviour
    {
        [Tooltip("이 각속도(도/초)에서 좌우 쏠림 최대")] public float yawRateFull = 260f;
        [Tooltip("이 각속도(도/초)에서 앞뒤 쏠림 최대(숙임·젖힘)")] public float pitchRateFull = 220f;
        [Tooltip("이 가속도(m/s²)에서 앞뒤 쏠림 최대(출발·정지)")] public float accelFull = 14f;
        public float frequency = 3.2f;
        [Range(0.05f, 1f)] public float damping = 0.35f;
        [Range(0f, 1f)] public float strength = 1f;

        SkinnedMeshRenderer[] smrs;
        int[,] idx; // [renderer, L/R/F/B]
        Transform head;
        Quaternion prevHead;
        Vector3 prevPos, prevVel;
        Vector2 x, v;          // 쏠림(좌우 +오른쪽, 앞뒤 +뒤) · 속도
        Vector3 wSmooth;       // 거른 각속도(몸 기준, 도/초)
        Vector3 aSmooth;       // 거른 가속도(몸 기준)
        bool primed;

        void Start()
        {
            var all = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var list = new System.Collections.Generic.List<SkinnedMeshRenderer>();
            foreach (var r in all) if (r.sharedMesh != null && r.sharedMesh.GetBlendShapeIndex("HoodSwayL") >= 0) list.Add(r);
            smrs = list.ToArray();
            idx = new int[smrs.Length, 4];
            string[] names = { "HoodSwayL", "HoodSwayR", "HoodSwayF", "HoodSwayB" };
            for (int i = 0; i < smrs.Length; i++)
                for (int k = 0; k < 4; k++) idx[i, k] = smrs[i].sharedMesh.GetBlendShapeIndex(names[k]);
            var an = GetComponentInChildren<Animator>();
            if (an != null && an.isHuman) head = an.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) head = FindDeep(transform, "Head");
            if (smrs.Length == 0 || head == null) enabled = false;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var r = FindDeep(c, n); if (r != null) return r; }
            return null;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 1e-5f) return;
            Quaternion hr = head.rotation;
            Vector3 pos = transform.position;
            if (!primed) { prevHead = hr; prevPos = pos; prevVel = Vector3.zero; primed = true; return; }
            dt = Mathf.Min(dt, 0.05f); // 끊김 뒤 튐 방지

            // 머리 각속도(월드 → 몸 기준: x 숙임+, y 오른쪽 돌림+)
            (hr * Quaternion.Inverse(prevHead)).ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            Vector3 w = float.IsInfinity(axis.x) || float.IsNaN(axis.x) ? Vector3.zero : axis * (ang / dt);
            w = Quaternion.Inverse(transform.rotation) * w;
            Vector3 vel = (pos - prevPos) / dt;
            Vector3 acc = Quaternion.Inverse(transform.rotation) * ((vel - prevVel) / dt);
            prevHead = hr; prevPos = pos; prevVel = vel;
            float kf = 1f - Mathf.Exp(-dt / 0.05f); // 절차 자세의 미세 떨림이 천을 계속 흔들지 않게 거른다
            wSmooth = Vector3.Lerp(wSmooth, w, kf);
            aSmooth = Vector3.Lerp(aSmooth, acc, kf);

            // 목표 쏠림: 오른쪽으로 돌면 자락은 뒤처져 오른쪽(머리 기준)에 남고, 숙이거나 앞으로 출발하면 뒤로 남는다
            Vector2 target = new Vector2(
                Mathf.Clamp(wSmooth.y / yawRateFull, -1f, 1f),
                Mathf.Clamp(wSmooth.x / pitchRateFull + aSmooth.z / accelFull, -1f, 1f));
            float om = 2f * Mathf.PI * frequency;
            v += (om * om * (target - x) - 2f * damping * om * v) * dt;
            x += v * dt;
            x = Vector2.ClampMagnitude(x, 1.2f);

            float s = 100f * strength;
            float L = Mathf.Max(0f, -x.x) * s, R = Mathf.Max(0f, x.x) * s, F = Mathf.Max(0f, -x.y) * s, B = Mathf.Max(0f, x.y) * s;
            for (int i = 0; i < smrs.Length; i++)
            {
                var r = smrs[i];
                if (r == null || !r.isVisible) continue;
                r.SetBlendShapeWeight(idx[i, 0], L); r.SetBlendShapeWeight(idx[i, 1], R);
                r.SetBlendShapeWeight(idx[i, 2], F); r.SetBlendShapeWeight(idx[i, 3], B);
            }
        }
    }
}

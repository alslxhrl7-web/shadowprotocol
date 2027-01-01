using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 후드 흔들림(2026-12-11): 머리 회전·몸 가속에 늦게 따라오는 천을 블렌드셰이프 4개(HoodSwayL/R/F/B, 최대 1.4cm)로 낸다.
    /// 셰이프는 Blender finalize.py가 머리·얼굴판과 틈이 있는 챙·뒷자락에만 만든다(몸통에 붙은 아랫단은 움직이지 않아 어깨를 뚫지 않는다).
    /// 2차 스프링(감쇠비 0.35, 3.2Hz) — 고개를 휙 돌리면 자락이 반대로 쏠렸다가 한두 번 출렁이고 멈춘다.
    /// 2026-12-21 도포 자락: 모델에 RobeSwayL/R/F/B 셰이프(아랫단 최대 3cm, Blender robe_hole_fix_1221.py)가 있으면 몸의 가속·속도·돌기에 늦게 따라오게 약하게 흔든다.
    /// 하회탈 모델에는 후드 셰이프가 없어 자락만 움직인다. 세기는 robeStrength(0이면 끔).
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
        [Header("도포 자락")]
        [Tooltip("자락 흔들림 세기(1 = 아랫단 3cm). 0이면 끔")] [Range(0f, 1f)] public float robeStrength = 0.6f;
        [Tooltip("이 가속도(m/s²)에서 자락 쏠림 최대")] public float robeAccelFull = 10f;
        [Tooltip("이 속도(m/s)로 가면 자락이 뒤로 절반 쏠림(달릴 때 뒤로 날림)")] public float robeSpeedHalf = 6f;
        [Tooltip("이 각속도(도/초)로 몸이 돌면 자락 좌우 쏠림 최대")] public float robeYawFull = 300f;
        public float robeFrequency = 2.2f;
        [Range(0.05f, 1f)] public float robeDamping = 0.4f;

        SkinnedMeshRenderer[] smrs;
        int[,] idx; // [renderer, L/R/F/B]
        SkinnedMeshRenderer[] robeSmrs;
        int[,] robeIdx;
        // 2026-12-28 감독 결정: 도포 앉기 교정 셰이프 RobeSit(모델에 있을 때만). 값 = CharacterAnimDriver.CrouchBlend(0 서기 ~ 1 앉기) × 100을 SmoothDamp로 따라간다
        [Tooltip("앉기 교정 셰이프가 앉기 값을 따라가는 시간(초)")] public float robeSitSmooth = 0.15f;
        SkinnedMeshRenderer[] sitSmrs; int[] sitIdx;
        CharacterAnimDriver sitDriver; bool sitHero;
        float sitW, sitVel;
        /// <summary>시험 기록용: 주인공 도포 RobeSit 지금 값(0~100). 셰이프가 없으면 -1</summary>
        public static float HeroRobeSit { get; private set; } = -1f;
        Vector2 rx, rv;        // 자락 쏠림(좌우 +오른쪽, 앞뒤 +뒤) · 속도
        Quaternion prevBody;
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
            var rl = new System.Collections.Generic.List<SkinnedMeshRenderer>();
            foreach (var r in all) if (r.sharedMesh != null && r.sharedMesh.GetBlendShapeIndex("RobeSwayL") >= 0) rl.Add(r);
            robeSmrs = rl.ToArray();
            robeIdx = new int[robeSmrs.Length, 4];
            string[] rnames = { "RobeSwayL", "RobeSwayR", "RobeSwayF", "RobeSwayB" };
            for (int i = 0; i < robeSmrs.Length; i++)
                for (int k = 0; k < 4; k++) robeIdx[i, k] = robeSmrs[i].sharedMesh.GetBlendShapeIndex(rnames[k]);
            var sl = new System.Collections.Generic.List<SkinnedMeshRenderer>(); var si = new System.Collections.Generic.List<int>();
            foreach (var r in all) { int k = r.sharedMesh != null ? r.sharedMesh.GetBlendShapeIndex("RobeSit") : -1; if (k >= 0) { sl.Add(r); si.Add(k); } }
            sitSmrs = sl.ToArray(); sitIdx = si.ToArray();
            sitDriver = GetComponentInParent<CharacterAnimDriver>(); if (sitDriver == null) sitDriver = GetComponentInChildren<CharacterAnimDriver>();
            sitHero = GetComponentInParent<PlayerController>() != null;
            if (sitDriver == null) sitSmrs = new SkinnedMeshRenderer[0];
            if (sitHero) HeroRobeSit = sitSmrs.Length > 0 ? 0f : -1f;
            if (head == null) smrs = new SkinnedMeshRenderer[0];
            if (smrs.Length == 0 && robeSmrs.Length == 0 && sitSmrs.Length == 0) enabled = false;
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
            Quaternion hr = head != null ? head.rotation : transform.rotation;
            Quaternion br = transform.rotation;
            Vector3 pos = transform.position;
            if (!primed) { prevHead = hr; prevBody = br; prevPos = pos; prevVel = Vector3.zero; primed = true; return; }
            dt = Mathf.Min(dt, 0.05f); // 끊김 뒤 튐 방지

            // 머리 각속도(월드 → 몸 기준: x 숙임+, y 오른쪽 돌림+)
            (hr * Quaternion.Inverse(prevHead)).ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            Vector3 w = float.IsInfinity(axis.x) || float.IsNaN(axis.x) ? Vector3.zero : axis * (ang / dt);
            w = Quaternion.Inverse(transform.rotation) * w;
            Vector3 vel = (pos - prevPos) / dt;
            Vector3 acc = Quaternion.Inverse(transform.rotation) * ((vel - prevVel) / dt);
            float bodyYaw = Mathf.DeltaAngle(prevBody.eulerAngles.y, br.eulerAngles.y) / dt; // 오른쪽으로 돌면 +
            Vector3 localVel = Quaternion.Inverse(transform.rotation) * vel;
            if (vel.sqrMagnitude > 30f * 30f) { vel = prevVel; acc = Vector3.zero; localVel = Vector3.zero; bodyYaw = 0f; } // 순간 이동(장면 전환·되돌리기)은 무시
            prevHead = hr; prevBody = br; prevPos = pos; prevVel = vel;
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

            // 도포 자락: 오른쪽으로 가속·회전하면 왼쪽에 남고, 앞으로 가속하거나 달리면 뒤로 남는다
            if (robeSmrs.Length > 0)
            {
                Vector2 rt = new Vector2(
                    Mathf.Clamp(-aSmooth.x / robeAccelFull - bodyYaw / robeYawFull, -1f, 1f),
                    Mathf.Clamp(aSmooth.z / robeAccelFull + 0.5f * localVel.z / Mathf.Max(0.1f, robeSpeedHalf), -1f, 1f));
                float ro = 2f * Mathf.PI * robeFrequency;
                rv += (ro * ro * (rt - rx) - 2f * robeDamping * ro * rv) * dt;
                rx += rv * dt;
                rx = Vector2.ClampMagnitude(rx, 1.2f);
                float rs = 100f * robeStrength;
                float rL = Mathf.Max(0f, -rx.x) * rs, rR = Mathf.Max(0f, rx.x) * rs, rF = Mathf.Max(0f, -rx.y) * rs, rB = Mathf.Max(0f, rx.y) * rs;
                for (int i = 0; i < robeSmrs.Length; i++)
                {
                    var r = robeSmrs[i];
                    if (r == null || !r.isVisible) continue;
                    r.SetBlendShapeWeight(robeIdx[i, 0], rL); r.SetBlendShapeWeight(robeIdx[i, 1], rR);
                    r.SetBlendShapeWeight(robeIdx[i, 2], rF); r.SetBlendShapeWeight(robeIdx[i, 3], rB);
                }
            }

            // 도포 앉기 교정: 앉기 값이 없으면(-1) 서기로 본다
            if (sitSmrs.Length > 0)
            {
                float want = 100f * Mathf.Clamp01(sitDriver.CrouchBlend);
                sitW = Mathf.Clamp(Mathf.SmoothDamp(sitW, want, ref sitVel, Mathf.Max(0.01f, robeSitSmooth), Mathf.Infinity, dt), 0f, 100f);
                for (int i = 0; i < sitSmrs.Length; i++) if (sitSmrs[i] != null) sitSmrs[i].SetBlendShapeWeight(sitIdx[i], sitW);
                if (sitHero) HeroRobeSit = sitW;
            }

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

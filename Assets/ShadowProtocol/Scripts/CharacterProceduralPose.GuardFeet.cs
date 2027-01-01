using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 발 끌림 방지(2026-12-16, 사용자 "다리 끌리는 것도 다시 잘 살펴봐").
    /// 측정(플레이 시험 「경비 발 끌림」, 경비 6명 순찰 30초 + 추격 8초): 걸은 1m당 바닥에 붙은 발이 평균 20cm 쓸렸다(2cm 넘는 끌림 496건).
    ///  - 추격(2 m/s): 내려오는 발이 디디기 전 10프레임 동안 발목이 디딘 높이 그대로 초속 2.6~3.8m로 앞으로 쓸려 들어오고, 발끝은 바닥 아래 3cm까지 묻혔다.
    ///  - 순찰 출발: 발끝이 1~2cm 높이로 0.4초 동안 바닥을 긁으며 앞으로 나갔다(초속 1.5~3.7m).
    /// 원인: 발 고정·바닥 맞춤(FeetPass)은 주인공 전용이라(player == null이면 바로 돌아감) 경비는 클립 발 궤적 그대로였다.
    /// 여기서 하는 일(경비가 서 있거나 걷거나 뛸 때만, 쓰러짐·암살 클립 제외):
    ///  ① 발끝이 수평으로 빨리 움직이면(흔드는 발) 디딘 발끝 높이 + guardSwingClear만큼 띄운다(초속 0.25→0.6m에서 0→다).
    ///  ② 발끝이 디딘 높이보다 낮으면(바닥에 묻힘) 그만큼 올린다.
    ///  올림은 다리 IK(발 회전은 그대로)로 하고, 내릴 땐 guardLiftDropSpeed로 천천히(디딤 순간 발이 툭 떨어지지 않게). 디딘 발(느린 발)은 그대로다.
    /// </summary>
    public partial class CharacterProceduralPose
    {
        [Header("경비 발 끌림 방지(2026-12-16)")]
        public bool guardFeetClear = true;
        [Tooltip("흔드는 발끝을 디딘 높이에서 띄울 높이(m)")]
        public float guardSwingClear = 0.04f;
        [Tooltip("올린 발을 내리는 최대 속도(m/s)")]
        public float guardLiftDropSpeed = 1.0f;
        /// <summary>시험용: 끄고 비교</summary>
        public static bool GuardFeetOff;
        /// <summary>시험용: 붙잡기 이력(놓는 높이 2.5cm)을 끄고 예전(1.2cm)으로 비교</summary>
        public static bool PinHysteresisOff;

        class GFoot { public Transform up, low, foot, toe; public Vector3 prevToe; public bool hasPrev; public float lift; public float baseH = 0.025f; public bool calibrated; public float wantY = float.NaN; public float dbgSwing, dbgV, dbgH; public int dbgFrame, dbgPath; public bool pinned; public Vector3 pin, relOff, prevToeW; public bool hasW; public float vWorld; }
        GFoot gfL, gfR;

        void GuardFeetClearPass(float dt)
        {
            if (!guardFeetClear || GuardFeetOff || guard == null || player != null || mover == null || dt <= 1e-5f) return;
            if (guard.IsKnockedOut || guard.ShowDown) { if (gfL != null) { gfL.hasPrev = false; gfR.hasPrev = false; gfL.lift = gfR.lift = 0f; } return; }
            if (lUpperLeg == null || lLowerLeg == null || lFoot == null || rUpperLeg == null || rLowerLeg == null || rFoot == null) return;
            if (gfL == null)
            {
                gfL = new GFoot { up = lUpperLeg, low = lLowerLeg, foot = lFoot, toe = lToe != null ? lToe : lFoot };
                gfR = new GFoot { up = rUpperLeg, low = rLowerLeg, foot = rFoot, toe = rToe != null ? rToe : rFoot };
            }
            // 다리 IK의 무릎 경첩 축(거의 곧은 다리일 때만 씀): 경비는 주인공 바인드 기준값이 없어 몸 오른쪽 축으로 둔다
            lKneeAxisLocal = Quaternion.Inverse(lUpperLeg.rotation) * mover.right;
            rKneeAxisLocal = Quaternion.Inverse(rUpperLeg.rotation) * mover.right;
            float g = mover.position.y;
            bool still = speed < 0.05f;
            foreach (var f in new[] { gfL, gfR })
            {
                Vector3 toeP = f.toe.position;
                float h = toeP.y - g;
                // 디딘 발끝 높이: 멈춰 서 있을 때의 발끝 높이(처음 한 번은 바로, 그 뒤엔 천천히 따라감)
                if (still && h > -0.05f && h < 0.08f)
                {
                    f.baseH = f.calibrated ? Mathf.MoveTowards(f.baseH, h, 0.05f * dt) : h;
                    f.calibrated = true;
                }
                float v = 0f;
                if (f.hasPrev) { Vector3 d = toeP - f.prevToe; d.y = 0f; v = d.magnitude / dt; }
                // 몸 이동(GuardLocomotion, 순서 50)이 끝난 뒤 잰 지난 프레임 실제 발 속도도 본다: 자세 보정 시점 속도는 착지 직전 0.14m/s인데 화면에선 1.9m/s였다(반장 F1560)
                v = Mathf.Max(v, f.vWorld);
                f.prevToe = toeP; f.hasPrev = true;
                // 수평으로 움직이는 발은 바닥에서 떼어야 한다: 0.15~0.35m/s에서 다 든다(예전 0.25~0.6은 반장이 멈추며 발끝을 0.4m/s로 끄는 클립에서 반만 들어 1.5~2cm로 긁었다)
                float swing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.35f, v));
                float need = Mathf.Max(0f, Mathf.Max(f.baseH + guardSwingClear * swing - h, f.baseH - h));
                f.lift = need > f.lift ? need : Mathf.MoveTowards(f.lift, need, guardLiftDropSpeed * dt);
                f.wantY = float.NaN; f.dbgSwing = swing; f.dbgV = v; f.dbgH = h; f.dbgFrame = Time.frameCount; f.dbgPath = gfPathNow;
                if (f.lift < 0.0005f) continue;
                Quaternion r = f.foot.rotation;
                LegIK(f.up, f.low, f.foot, f.foot.position + Vector3.up * f.lift, 1f);
                f.foot.rotation = r;
                f.wantY = f.toe.position.y;
            }
            gfLeftUpAfter = lUpperLeg.localRotation; gfRightUpAfter = rUpperLeg.localRotation; gfHasAfter = true;
        }

        /// <summary>해부학 지킴이(실행 순서 900)가 고친 뒤: 지킴이가 고관절·무릎을 사람 한계로 되돌리며 들어 올린 발을 클립 높이로 다시 내렸다
        /// (경비 발 끌림 남은 7~9건이 모두 흔드는 발이 한 프레임만 클립 높이 0.3~1.6cm로 떨어진 것). 이 프레임에 들기로 정한 발끝 높이를 다시 지킨다.</summary>
        void GuardFeetAfterAnatomy()
        {
            if (gfL == null || guard == null || player != null) return;
            foreach (var f in new[] { gfL, gfR })
            {
                if (float.IsNaN(f.wantY)) continue;
                float dy = f.wantY - f.toe.position.y;
                if (dy <= 0.001f) continue;
                Quaternion r = f.foot.rotation;
                LegIK(f.up, f.low, f.foot, f.foot.position + Vector3.up * dy, 1f);
                f.foot.rotation = r;
            }
            GuardFootPin();
            gfLeftUpAfter = lUpperLeg.localRotation; gfRightUpAfter = rUpperLeg.localRotation;
        }

        [Tooltip("경비 디딘 발끝을 월드 자리에 붙잡을 때 최대 보정 거리(m, 넘으면 그 자리에서 다시 붙잡음)")]
        public float guardPinMax = 0.08f;
        /// <summary>
        /// 2026-12-16 경비 디딘 발 붙잡기: 경비 몸은 GuardLocomotion(실행 순서 50)이 자세 보정(0) 뒤에 옮기고 돌린다. 클립 보폭·회전이 몸 이동과 어긋나면
        /// 바닥에 닿은 발끝이 한 프레임에 2~4cm 쓸렸다(경비 발 끌림 남은 9건: 자세 보정 시점 클립 발끝 속도 0.09m/s인데 화면에선 1.8m/s).
        /// 몸 이동이 끝난 뒤(해부학 지킴이 900 뒤) 바닥에 닿은 발끝의 월드 자리를 닿은 순간 기억해 두고, 닿아 있는 동안 발목을 옮겨(다리 IK) 그 자리에 둔다.
        /// 뗄 때는 남은 차이를 0.08초에 걸쳐 풀어 한 프레임에 튀지 않게 한다.
        /// </summary>
        int gfPinFrame = -10;
        void GuardFootPin()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-5f);
            bool fresh = Time.frameCount - gfPinFrame > 1; // 한동안 안 보였으면(지킴이가 안 돎) 옛 자리를 쓰지 않는다
            gfPinFrame = Time.frameCount;
            if (fresh || guard.IsKnockedOut || guard.ShowDown) { foreach (var f in new[] { gfL, gfR }) { f.pinned = false; f.relOff = Vector3.zero; } if (!fresh) return; }
            float g = mover.position.y;
            foreach (var f in new[] { gfL, gfR })
            {
                Vector3 toe = f.toe.position;
                if (f.hasW && !fresh) { Vector3 dw = toe - f.prevToeW; dw.y = 0f; f.vWorld = dw.magnitude / dt; } else f.vWorld = 0f;
                f.prevToeW = toe; f.hasW = true;
                float h = toe.y - g;
                // 붙잡기는 1.2cm 안에서 시작하고, 이미 붙잡은 발은 2.5cm 뜰 때까지 놓지 않는다(2026-12-16 반장 왼발: 발끝 떼는 순간 1.2cm에서 풀려
                // 1~2cm 높이로 0.55m/s 쓸렸다 — F1015·1065·1115, 2.2~2.3cm). 들어 올리기가 다 든 뒤 공중에서 풀리므로 바닥 끌림이 없다
                bool contact = h < f.baseH + (f.pinned && !PinHysteresisOff ? 0.025f : 0.012f);
                Vector3 d = Vector3.zero;
                if (contact)
                {
                    if (!f.pinned) { f.pinned = true; f.pin = toe - f.relOff; }   // 풀리던 차이가 남아 있으면 그만큼 이어서
                    d = f.pin - toe; d.y = 0f;
                    // 너무 멀어지면(멈추며 클립 발이 미끄러짐·제자리 돌기) 최대 거리를 지킨 채 따라간다. 예전엔 그 자리에서 다시 붙잡아 한 프레임에 8cm 튀었다
                    if (d.magnitude > guardPinMax) { d = d.normalized * guardPinMax; f.pin = toe + d; }
                    f.relOff = -d;
                }
                else
                {
                    if (f.pinned) { f.pinned = false; }
                    f.relOff = Vector3.MoveTowards(f.relOff, Vector3.zero, Mathf.Max(f.relOff.magnitude, 0.01f) * dt / 0.08f);
                    d = -f.relOff;
                }
                if (d.sqrMagnitude < 1e-8f) continue;
                Quaternion r = f.foot.rotation;
                LegIK(f.up, f.low, f.foot, f.foot.position + d, 1f);
                f.foot.rotation = r;
            }
        }

        // 화면 밖(자세 보정을 건너뜀)이어도 애니메이터가 이번 프레임 다리를 새로 썼으면 발 들기만 한다.
        // 측정: 보정이 걸려 있던 발이 한두 프레임씩 클립 높이로 떨어졌다(경비 발 끌림 남은 8건, 모두 1프레임) — 렌더러 보임 판정과
        // 애니메이터 갱신이 한 프레임 어긋난 프레임. 애니메이터가 안 쓴 프레임(뼈가 지난번 보정 그대로)에 다시 들면 들기가 쌓이므로 건너뛴다.
        Quaternion gfLeftUpAfter, gfRightUpAfter; bool gfHasAfter;
        int gfPathNow; // 진단: 0 = 보이는 경로, 1 = 화면 밖 경로
        /// <summary>시험용: 발 k(0 왼, 1 오른)의 이번 프레임 들기 상태 "돌았나 경로 들기 흔듦 속도 클립높이"</summary>
        public string GuardFootDbg(int k)
        {
            var f = k == 0 ? gfL : gfR;
            if (f == null) return "-";
            return $"{(f.dbgFrame == Time.frameCount ? 1 : 0)} {f.dbgPath} {f.lift:0.000} {f.dbgSwing:0.00} {f.dbgV:0.00} {f.dbgH:0.000} {(CulledAnimator() ? 1 : 0)}";
        }
        void GuardFeetWhenCulled(float dt)
        {
            if (guard == null || lUpperLeg == null || rUpperLeg == null) return;
            if (gfHasAfter && lUpperLeg.localRotation == gfLeftUpAfter && rUpperLeg.localRotation == gfRightUpAfter) return;
            gfPathNow = 1; GuardFeetClearPass(dt); gfPathNow = 0;
        }
    

        // ---------------- 2026-12-28 경비 발 방향(사용자 "발이 일자로 걷는게 아니라 옆으로 돌아서", 감독 "경비도 사람 걸음") ----------------
        // 고치기 전 기록(실행판 17:35, scratchpad/gait/before1 · arm/loco1, 디딘 발만): 경비 서기 발끝 바깥 27~41° · 무릎도 25~40° 바깥(고관절째 돌아감),
        // 걷기 발끝 21~24° · 무릎 5°(무릎 아래가 돌아감), 달리기 발끝 25~29°. 사람 기준 걷기 5~7°(Seber 1981 · Perry 「Gait Analysis」), 서기 약 10°.
        // 주인공과 같은 FootIn으로 넘는 몫의 0.8을 돌린다: 무릎도 바깥이면 그 몫은 고관절에서, 나머지는 정강이 축에서(발목 자리는 그대로).
        // 싸움 자세(GuardCombat.Engaged)는 사람도 뒷발을 벌리는 자세라 끈다. 쓰러짐 · 끌려감 · 암살 중에도 끈다.
        float guardFootW;
        static PlayerTools gfTools; static float gfToolsSeek = -10f;
        void GuardFootProgression(float dt)
        {
            if (guard == null || player != null || mover == null || lUpperLeg == null || rUpperLeg == null || lLowerLeg == null || rLowerLeg == null || lFoot == null || rFoot == null) return;
            if (!guardFootFwdOk)
            {
                guardFootFwdOk = true;
                lFootFwdLocal = Quaternion.Inverse(lFoot.rotation) * (lToe != null ? (lToe.position - lFoot.position).normalized : mover.forward);
                rFootFwdLocal = Quaternion.Inverse(rFoot.rotation) * (rToe != null ? (rToe.position - rFoot.position).normalized : mover.forward);
            }
            if (gfTools == null && Time.time - gfToolsSeek > 2f) { gfToolsSeek = Time.time; gfTools = FindAnyObjectByType<PlayerTools>(); }
            bool takedownNear = gfTools != null && gfTools.InTakedown && (gfTools.transform.position - mover.position).sqrMagnitude < 2.5f * 2.5f;
            bool fight = guardCombat != null && guardCombat.Engaged;
            bool ok = !guard.IsKnockedOut && !dragHeld && !fight && !takedownNear;
            guardFootW = Mathf.MoveTowards(guardFootW, ok ? 1f : 0f, dt / 0.25f);
            if (guardFootW < 0.001f) return;
            float w = Mathf.SmoothStep(0f, 1f, guardFootW);
            Vector3 f = mover.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) return;
            f.Normalize();
            float target = Mathf.Lerp(FootOutStand, FootOutWalk, Mathf.InverseLerp(0.2f, 1.0f, speed));
            FootIn(lUpperLeg, lLowerLeg, lFoot, lFootFwdLocal, f, -1f, target, w);
            FootIn(rUpperLeg, rLowerLeg, rFoot, rFootFwdLocal, f, 1f, target, w);
        }
        bool guardFootFwdOk;
    }
}

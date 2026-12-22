using System;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 물건을 쥔 팔 하나(2026-12-22, 평가 "손목이 사탕 포장처럼 꼬여 가늘어진다").
    /// 원인: 손을 돌린 각을 「손의 옛 세계 방향」과 비교해 아래팔에 절반만 넘겼다 → 뼈대 원래 자세에서 보면 손목 한 곳에 얼마가 몰리는지 알 수 없었다.
    ///  - Solve: 어깨부터 비틀림 없는 사슬(휘기만)을 세우고, 손이 아래팔 축으로 돈 각을 위팔 30% · 팔꿈치 35% · 손목 35%로 나눈다(손 자리 · 방향은 그대로).
    ///  - Follow: 손가락 마디 끝이 차례로 물건 겉을 따라가는 길 위에 오게 굽힌다(길은 겉면에서 손가락 반지름만큼 띄운다).
    /// 자세 값은 편집기 밖에서 실제 메시로 맞췄다(둘레가 원래의 0.81배 아래로 줄지 않음).
    /// </summary>
    public class GripHand
    {
        const float UpperShare = 0.30f, LowerShare = 0.65f; // 손이 돈 각 중 위팔 · 아래팔이 도는 몫(나머지는 손목)

        public readonly Transform shoulder, up, low, hand;
        public readonly Transform[][] chain = new Transform[5][]; // 검지 · 중지 · 약지 · 새끼 · 엄지, 마디 셋
        public readonly float side;                               // 오른손 1, 왼손 −1
        public readonly bool valid;
        readonly Quaternion upRest, lowRest, handRest;            // 부모 뼈 기준 원래 회전
        readonly Quaternion[] fingerRest = new Quaternion[15];
        readonly Vector3[] tip = new Vector3[5];                  // 끝마디 뼈 기준 손가락 끝
        readonly Transform[] all = new Transform[18];
        readonly Quaternion[] saved = new Quaternion[18];
        /// <summary>마지막으로 푼 손: 아래팔 축으로 돈 각, 손목 꺾임(도), 뿌리 자리 어긋남(m)</summary>
        public float Twist { get; private set; }
        public float Wrist { get; private set; }
        public float Miss { get; private set; }

        /// <summary>bone(뼈대 안 이름: "Shoulder", "Arm", "ForeArm", "Hand", "HandIndex1" …)과 원래 자세의 회전(모두 같은 좌표계)을 받는다. tips = 끝마디 뼈에서 손가락 끝까지(m)</summary>
        /// <summary>못 쓰는 까닭(valid가 거짓일 때)</summary>
        public string Fail { get; private set; } = "팔 뼈 없음";

        public GripHand(bool left, Func<string, Transform> bone, Func<Transform, Quaternion?> rest, float[] tips)
        {
            side = left ? -1f : 1f;
            shoulder = bone("Shoulder"); up = bone("Arm"); low = bone("ForeArm"); hand = bone("Hand");
            if (shoulder == null || up == null || low == null || hand == null) return;
            Quaternion? rs = rest(shoulder), ru = rest(up), rl = rest(low), rh = rest(hand);
            if (rs == null || ru == null || rl == null || rh == null) return;
            upRest = Quaternion.Inverse(rs.Value) * ru.Value; lowRest = Quaternion.Inverse(ru.Value) * rl.Value; handRest = Quaternion.Inverse(rl.Value) * rh.Value;
            string[] n = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
            all[0] = up; all[1] = low; all[2] = hand;
            for (int i = 0; i < 5; i++)
            {
                chain[i] = new Transform[3]; Quaternion pr = rh.Value;
                for (int j = 0; j < 3; j++)
                {
                    string part = "Hand" + n[i] + (j + 1); var b = chain[i][j] = bone(part); if (b == null) { Fail = part + " 뼈 없음"; return; }
                    var r = rest(b); if (r == null) { Fail = part + " 원래 자세 없음"; return; }
                    fingerRest[i * 3 + j] = Quaternion.Inverse(pr) * r.Value;
                    if (j == 2) tip[i] = Quaternion.Inverse(fingerRest[i * 3 + 2]) * (chain[i][2].localPosition.normalized * tips[i]);
                    pr = r.Value; all[3 + i * 3 + j] = b;
                }
            }
            valid = true;
        }

        /// <summary>사람 뼈대(Humanoid)용: 원래 자세는 스킨 메시의 바인드 행렬에서 읽는다</summary>
        public static GripHand FromHumanoid(Animator an, bool left, float[] tips)
        {
            if (an == null || !an.isHuman) return null;
            SkinnedMeshRenderer skin = null; Transform[] bones = null;
            Transform h = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            foreach (var s in an.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (s.sharedMesh == null) continue; var b = s.bones; int i = Array.IndexOf(b, h);
                if (i < 0 || (skin != null && s.sharedMesh.vertexCount < skin.sharedMesh.vertexCount)) continue;
                skin = s; bones = b;
            }
            if (skin == null) return null;
            var bp = skin.sharedMesh.bindposes; SkeletonBone[] skel = null;
            // 살이 안 붙은 끝마디(주인공 왼손 약지)는 사람 뼈대 연결에서도, 메시의 뼈 목록에서도 빠진다 → 이름으로 찾고, 원래 각도는 부모 것에 이어 붙인다
            Transform Bone(string name)
            {
                var t = an.GetBoneTransform(Human(left, name)); if (t != null) return t;
                string full = (left ? "Left" : "Right") + name;
                foreach (var c in h.GetComponentsInChildren<Transform>(true)) if (c.name.EndsWith(full)) return c;
                return null;
            }
            Quaternion? Rest(Transform t)
            {
                int i = Array.IndexOf(bones, t);
                if (i >= 0 && i < bp.Length)
                {
                    Matrix4x4 m = bp[i].inverse; Vector3 f = m.GetColumn(2), u = m.GetColumn(1);
                    return f.sqrMagnitude > 1e-12f && u.sqrMagnitude > 1e-12f ? Quaternion.LookRotation(f, u) : (Quaternion?)null;
                }
                if (t == null || t == h || !t.IsChildOf(h)) return null;
                Quaternion? pr = Rest(t.parent); if (pr == null) return null;
                if (skel == null) skel = an.avatar.humanDescription.skeleton ?? new SkeletonBone[0];
                int k = Array.FindIndex(skel, x => x.name == t.name);
                return pr.Value * (k < 0 ? Quaternion.identity : skel[k].rotation);
            }
            var g = new GripHand(left, Bone, Rest, tips);
            if (!g.valid) Debug.LogWarning($"[쥔 손] {an.name} {(left ? "왼" : "오른")}손: {g.Fail}");
            return g.valid ? g : null;
        }

        static HumanBodyBones Human(bool left, string n)
        {
            switch (n)
            {
                case "Shoulder": return left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder;
                case "Arm": return left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
                case "ForeArm": return left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
                case "Hand": return left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
            }
            int j = n[n.Length - 1] - '1';
            var first = n.StartsWith("HandThumb") ? (left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal)
                : n.StartsWith("HandIndex") ? (left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal)
                : n.StartsWith("HandMiddle") ? (left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal)
                : n.StartsWith("HandRing") ? (left ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal)
                : (left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            return first + j;
        }

        /// <summary>주인공(ghost7) 손끝 길이: 끝마디 뼈에서 메시 끝까지(m, 검지 · 중지 · 약지 · 새끼 · 엄지)</summary>
        public static readonly float[] HeroTipsR = { 0.043f, 0.019f, 0.029f, 0.041f, 0.069f }, HeroTipsL = { 0.043f, 0.027f, 0.020f, 0.014f, 0.060f };

        /// <summary>손가락 뿌리 가운데(검지 · 새끼)</summary>
        public Vector3 Knuckle => (chain[0][0].position + chain[3][0].position) * 0.5f;
        public Vector3 FingerDir => (Knuckle - hand.position).normalized;
        public Vector3 PalmDir => (Vector3.Cross(chain[3][0].position - chain[0][0].position, FingerDir) * side).normalized;

        // ---- 지금 자세 적어 두기 · 섞기(동작에서 쥔 자세로 들어가고 나올 때) ----
        public void Save() { for (int i = 0; i < 18; i++) saved[i] = all[i].localRotation; }
        /// <summary>Save 때 자세에서 지금 자세로 e(0~1)만큼만</summary>
        public void Blend(float e) { if (e < 0.999f) for (int i = 0; i < 18; i++) all[i].localRotation = Quaternion.Slerp(saved[i], all[i].localRotation, e); }

        /// <summary>손가락 뿌리 가운데를 knuckle에, 손가락 방향 f · 손바닥이 보는 쪽 n이 되게 팔 전체를 원래 자세에서 새로 세운다. 손가락은 편 자세로 되돌린다</summary>
        public void Solve(Vector3 knuckle, Vector3 f, Vector3 n, Vector3 pole)
        {
            f.Normalize(); n = Vector3.ProjectOnPlane(n, f).normalized;
            OpenFingers();
            Vector3 goal = knuckle - f * (Knuckle - hand.position).magnitude;
            for (int it = 0; it < 3; it++)
            {
                up.rotation = shoulder.rotation * upRest; low.rotation = up.rotation * lowRest; hand.rotation = low.rotation * handRest;
                Vector3 g = up.position + Vector3.ClampMagnitude(goal - up.position, ((low.position - up.position).magnitude + (hand.position - low.position).magnitude) * 0.97f);
                CharacterProceduralPose.TwoBoneIK(up, low, hand, g, pole, 1f);
                hand.rotation = Quaternion.LookRotation(f, n) * Quaternion.Inverse(Quaternion.LookRotation(FingerDir, PalmDir)) * hand.rotation;
                Settle(1f);
                goal += knuckle - Knuckle;
            }
            Miss = (knuckle - Knuckle).magnitude;
        }

        /// <summary>손목을 wrist에 두고 손이 f 방향 · 손바닥이 n 쪽을 보게 한다(손가락은 그대로). 힘없이 끌려가는 팔에 쓴다</summary>
        public void Reach(Vector3 wrist, Vector3 pole, Vector3 f, Vector3 n)
        {
            up.rotation = shoulder.rotation * upRest; low.rotation = up.rotation * lowRest; hand.rotation = low.rotation * handRest;
            Vector3 g = up.position + Vector3.ClampMagnitude(wrist - up.position, Length * 0.985f);
            CharacterProceduralPose.TwoBoneIK(up, low, hand, g, pole, 1f);
            f.Normalize(); n = Vector3.ProjectOnPlane(n, f).normalized;
            hand.rotation = Quaternion.LookRotation(f, n) * Quaternion.Inverse(Quaternion.LookRotation(FingerDir, PalmDir)) * hand.rotation;
            Settle(1f);
        }
        /// <summary>어깨 → 팔꿈치 → 손목 길이(m)</summary>
        public float Length => (low.position - up.position).magnitude + (hand.position - low.position).magnitude;

        /// <summary>지금 팔(자리 · 손 방향은 그대로)의 비틀림을 어깨 · 팔꿈치 · 손목에 나눈다. k(0~1)만큼만</summary>
        public void Settle(float k)
        {
            Quaternion u0 = up.rotation, l0 = low.rotation, h0 = hand.rotation;
            Vector3 a = (low.position - up.position).normalized, f = (hand.position - low.position).normalized;
            // 비틀림 없는 사슬: 부모 뼈 기준 원래 자세에서 지금 방향으로 휘기만 한다
            Quaternion u = shoulder.rotation * upRest; u = Quaternion.FromToRotation(u * low.localPosition, a) * u;
            Quaternion l = u * lowRest; l = Quaternion.FromToRotation(l * hand.localPosition, f) * l;
            Quaternion d = h0 * Quaternion.Inverse(l * handRest);
            float t = Mathf.DeltaAngle(0f, 2f * Mathf.Rad2Deg * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), f), d.w));
            Twist = t;
            up.rotation = Quaternion.Slerp(u0, Quaternion.AngleAxis(t * UpperShare, a) * u, k);
            low.rotation = Quaternion.Slerp(l0, Quaternion.AngleAxis(t * LowerShare, f) * l, k);
            hand.rotation = h0;
            Wrist = Vector3.Angle(f, FingerDir);
        }

        public void OpenFingers() { for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) chain[i][j].localRotation = fingerRest[i * 3 + j]; }

        public Vector3 Tip(int finger) => chain[finger][2].position + chain[finger][2].rotation * tip[finger];

        /// <summary>손가락(0~3, 4 = 엄지)의 마디 끝이 차례로 길 위에 오게 돌린다. 길은 손가락 뿌리에서 이어진다</summary>
        public void Follow(int finger, params Vector3[] path)
        {
            const int Steps = 12;
            var ch = chain[finger]; Vector3 root = ch[0].position; int k = 0, last = path.Length * Steps;
            Vector3 At(int i) { int s = Mathf.Min(i / Steps, path.Length - 1); return Vector3.Lerp(s == 0 ? root : path[s - 1], path[s], (i - s * Steps) / (float)Steps); }
            for (int j = 0; j < 3; j++)
            {
                Vector3 p = ch[j].position, e = j < 2 ? ch[j + 1].position : Tip(finger); float len = (e - p).magnitude;
                while (k < last && (At(k) - p).magnitude < len) k++;
                Vector3 to = At(k) - p; if (to.sqrMagnitude < 1e-8f) continue;
                ch[j].rotation = Quaternion.FromToRotation(e - p, to) * ch[j].rotation;
            }
        }
    }

    /// <summary>
    /// 기절체 끌기(2026-12-22 다시): 두 손목을 위에서 감아쥐고 몸을 뒤로 실어 당긴다.
    /// 처음엔 옷깃 · 어깨끈을 잡았는데 끈은 메시에 새겨진 무늬라 손가락이 들어갈 틈이 없어 주먹이 어깨에 얹힌 모습이 됐고,
    /// 겨드랑이는 어깨 아래 13cm까지 막혀 있어 손을 넣으려면 주인공이 경비 가슴에 닿게 엎드려야 했다. 손목은 네 손가락과 엄지로 실제로 감긴다.
    /// 두 몸의 자세(0) · 해부학 지킴이(900) · 쓰러진 팔 내려놓기(GuardBatonSwing.RestArms, 965) 뒤에 돈다.
    /// 945에서 돌 때는 RestArms가 「바닥에서 18cm 넘게 뜬 손」으로 보고 당겨 올린 두 팔을 매 프레임 골반 옆에 도로 내려놓았다(2026-12-22).
    /// </summary>
    [DefaultExecutionOrder(967)]
    public class DragGrip : MonoBehaviour
    {
        // 두 손이 있을 자리(주인공 발 기준 m): 옆 · 높이 · 앞. 경비 손목이 여기로 온다
        // 2026-12-22 3차: 손 자리를 발 기준 높이(0.66m)로 두니 주인공이 손을 내리려고 깊이 쪼그려 앉았다(키 1.45m 어깨에 팔 0.51m)
        // → 두 어깨 가운데에서 옆으로 HoldSide, 앞 · 아래 ReachDown° 방향으로 팔을 다 편(ReachK × 팔 길이) 곳. 경비 상체가 그 높이에 맞춰 들린다
        const float HoldSide = 0.155f, ReachDown = 52f, ReachK = 1.0f, GuardArmUp = 55f, RingBack = 0.020f;
        const float Phi = 95f, Beta = 80f;   // 손바닥이 닿는 자리(바깥 0° → 위 90°), 손가락이 팔을 비스듬히 가로지르는 각
        // 5차(2026-12-22): 손가락이 팔 길이 쪽으로 누워(56°) 둘레를 74~96°만 감았다 → 거의 가로(80°)로 감고, 손바닥을 위 · 안쪽(95°)으로 옮겨 손끝이 팔 아래로 돌아 나오게
        const float WrapIn = 16f;            // 네 손가락 길이 뿌리 높이에서 팔 겉면까지 내려앉는 둘레 각(4차 40° → 첫 마디부터 붙게, 엄지는 40° 그대로)
        const float Shrug = 22f;             // 팔이 당겨지며 어깨가 머리 쪽으로 딸려 올라가는 각
        /// <summary>손목 굵기에 맞춘 값(m, 5차: 둘레를 손목 마디에서 2.0cm 팔꿈치 쪽 — 경비 팔이 가늘어지는 곳. 진압 경비 메시 반지름 중앙 5.6 · 최대 5.9cm, 반장 3.7 · 4.1cm): 반지름, 손바닥 두께, 손가락 살(검지 · 중지 · 약지 · 새끼), 엄지 살(오른 · 왼) — 모델 메시에서 잰 것</summary>
        class Fit { public float r, palm; public float[] finger, thumb; }
        static readonly Fit Heavy = new Fit { r = 0.058f, palm = 0.010f, finger = new[] { -0.002f, -0.003f, 0.003f, 0.013f }, thumb = new[] { 0.018f, 0.012f } },
            Slim = new Fit { r = 0.041f, palm = 0.014f, finger = new[] { 0.011f, 0.003f, 0.008f, 0.014f }, thumb = new[] { 0.026f, 0.018f } };

        GripHand R, L, bR, bL, gR, gL; Fit fit; PlayerTools tools; GuardAI body; CharacterProceduralPose bodyPose; float w;
        readonly Vector3[] path = new Vector3[18], thumbPath = new Vector3[15];
        /// <summary>시험용: 두 손이 맞춘 자리에서 벗어난 거리 · 손목 꺾임</summary>
        public string Info { get; private set; } = "";
        // 시험용(2026-12-22 4차): 이 프레임 쥐기를 마친 순간의 경비 손목 · 주인공 손가락 뿌리. 시험 도구가 사진 찍을 때 다시 재서, 그 사이 누가 뼈를 옮겼는지 본다
        Vector3 doneWristR, doneWristL, doneKnR, doneKnL;

        /// <summary>시험용: 손마다 경비 손목 마디 ↔ 주인공 손바닥 가운데(cm), 손바닥이 팔 겉면에서 뜬 거리, 손가락 끝이 팔 둘레를 감은 각 · 겉면 거리, 쥐기 뒤 뼈가 움직인 거리</summary>
        public string Measure()
        {
            if (gR == null || gL == null) return "쥘 팔 없음";
            return One("오른", R, gR, doneWristR, doneKnR) + " | " + One("왼", L, gL, doneWristL, doneKnL);
        }
        string One(string nm, GripHand h, GripHand b, Vector3 w0, Vector3 k0)
        {
            Vector3 a = (b.hand.position - b.low.position).normalized, c = b.hand.position;
            Vector3 palm = Vector3.Lerp(h.hand.position, h.Knuckle, 0.55f);
            Vector3 Rad(Vector3 p) => Vector3.ProjectOnPlane(p - c, a);
            Vector3 p0 = Rad(palm); float rr = fit != null ? fit.r : 0.05f;
            var sb = new System.Text.StringBuilder();
            sb.Append($"{nm}: 손목마디↔손바닥가운데 {Vector3.Distance(palm, c) * 100f:0.0}cm(팔 축에서 {p0.magnitude * 100f:0.0}, 겉면에서 {(p0.magnitude - rr) * 100f:0.0}, 축 방향 {Vector3.Dot(palm - c, a) * 100f:0.0}) 손끝 각/겉면cm");
            for (int i = 0; i < 5; i++)
            {
                Vector3 t = Rad(h.Tip(i)); float ang = Vector3.SignedAngle(p0, t, a);
                sb.Append($" {"검중약새엄"[i]}{ang:0}/{(t.magnitude - rr) * 100f:0.0}");
            }
            sb.Append($" · 쥔 뒤 움직임 경비 {(b.hand.position - w0).magnitude * 100f:0.0}cm 주인공 {(h.Knuckle - k0).magnitude * 100f:0.0}cm");
            return sb.ToString();
        }

        void Awake()
        {
            var an = GetComponentInChildren<Animator>(); tools = GetComponent<PlayerTools>();
            R = GripHand.FromHumanoid(an, false, GripHand.HeroTipsR); L = GripHand.FromHumanoid(an, true, GripHand.HeroTipsL);
            if (R == null || L == null || tools == null) { Debug.LogWarning("[끌기 손] 손 뼈대를 못 읽음"); enabled = false; }
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return; // 일시정지: 뼈가 새로 쓰이지 않아 어깨 들기가 쌓인다
            GuardAI g = tools.Dragging;
            if (g != null && g != body)
            {
                body = g; bodyPose = g.GetComponentInChildren<CharacterProceduralPose>(); var an = g.GetComponentInChildren<Animator>();
                bR = GripHand.FromHumanoid(an, false, GripHand.HeroTipsR); bL = GripHand.FromHumanoid(an, true, GripHand.HeroTipsL);
                fit = an != null && an.avatar != null && an.avatar.name.Contains("supervisor") ? Slim : Heavy;
            }
            w = Mathf.MoveTowards(w, g != null ? 1f : 0f, Time.deltaTime / 0.4f);
            if (w <= 0f) { body = null; return; }
            if (body == null || bR == null || bL == null) return;
            float e = Mathf.SmoothStep(0f, 1f, w);
            Vector3 f = transform.forward, r = transform.right, u = Vector3.up;
            // 누운 몸의 오른팔이 내 오른쪽인가(엎드린 몸이면 반대)
            bool same = Vector3.Dot(bR.up.position - bL.up.position, r) >= 0f;
            GripHand gr = same ? bR : bL, gl = same ? bL : bR; gR = gr; gL = gl;
            gr.Save(); gl.Save(); Quaternion sr = gr.shoulder.rotation, sl = gl.shoulder.rotation;
            LiftShoulder(gr, r, f, 1f, e); LiftShoulder(gl, r, f, -1f, e);
            Vector3 tr = ArmOut(R, 1f, f, r, u), tl = ArmOut(L, -1f, f, r, u);
            // 경비 목 높이: 그 손에 경비 팔이 GuardArmUp° 올라가 닿는 어깨 높이 + 4cm(모델 팔 길이로 — 반장은 팔이 짧아 상체가 더 들린다)
            if (bodyPose != null)
            {
                float want = Mathf.Clamp((tr.y + tl.y) * 0.5f - body.transform.position.y - 0.97f * (gr.Length + gl.Length) * 0.5f * Mathf.Sin(GuardArmUp * Mathf.Deg2Rad) + 0.04f, 0.30f, 0.55f);
                bodyPose.dragNeckHeight = Mathf.MoveTowards(bodyPose.dragNeckHeight, want, 0.6f * Time.deltaTime);
            }
            // 두 팔이 거의 펴지게 몸을 당겨 놓을 거리: 끄는 쪽(앞) 성분만 PlayerTools에 알린다
            if (g != null && bodyPose != null && e > 0.9f)
                bodyPose.DragPull((Need(gr, tr, f, u) + Need(gl, tl, f, u)) * 0.5f, f, Time.deltaTime);
            Pull(gr, tr, r, u, e, 1f); Pull(gl, tl, r, u, e, -1f);
            Hold(R, gr, 1f, r, u, e); Hold(L, gl, -1f, r, u, e);
            doneWristR = gr.hand.position; doneWristL = gl.hand.position; doneKnR = R.Knuckle; doneKnL = L.Knuckle;
            Info = $"어긋남 오른 {R.Miss * 100f:0.0}cm 왼 {L.Miss * 100f:0.0}cm · 손목 꺾임 {R.Wrist:0}°/{L.Wrist:0}° · 돈 각 {R.Twist:0}°/{L.Twist:0}° · 경비 팔 폄 {(gr.hand.position - gr.up.position).magnitude / gr.Length:0.00}/{(gl.hand.position - gl.up.position).magnitude / gl.Length:0.00}";
            if (e < 0.999f && g == null) { gr.shoulder.rotation = Quaternion.Slerp(sr, gr.shoulder.rotation, e); gl.shoulder.rotation = Quaternion.Slerp(sl, gl.shoulder.rotation, e); }
        }

        /// <summary>주인공 어깨(위팔 뿌리)에서 앞 · 아래로 팔을 다 편 손목 자리(두 손 사이 2 × HoldSide)</summary>
        Vector3 ArmOut(GripHand h, float side, Vector3 f, Vector3 r, Vector3 u)
        {
            Vector3 mid = (R.up.position + L.up.position) * 0.5f, b = mid + r * (HoldSide * side), q = b - h.up.position;
            Vector3 d = f * Mathf.Cos(ReachDown * Mathf.Deg2Rad) - u * Mathf.Sin(ReachDown * Mathf.Deg2Rad);
            float len = h.Length * ReachK, k = Vector3.Dot(q, d), t = -k + Mathf.Sqrt(Mathf.Max(k * k - (q.sqrMagnitude - len * len), 0f));
            return b + d * t;
        }

        static void LiftShoulder(GripHand h, Vector3 r, Vector3 f, float side, float e)
        {
            h.shoulder.rotation = Quaternion.AngleAxis(-Shrug * e, r) * Quaternion.AngleAxis(side * Shrug * 0.6f * e, f) * h.shoulder.rotation;
        }

        /// <summary>팔이 거의 펴지려면 몸이 앞으로(주인공에게서 멀리) 더 가야 할 거리</summary>
        static float Need(GripHand h, Vector3 wrist, Vector3 f, Vector3 u)
        {
            Vector3 d = h.up.position - wrist; float z = Vector3.Dot(d, f), off = Vector3.ProjectOnPlane(d, f).magnitude, len = h.Length * 0.975f;
            return Mathf.Sqrt(Mathf.Max(len * len - off * off, 0.01f)) - z;
        }

        /// <summary>경비 팔: 손목이 주인공 손 자리로 당겨져 올라가고 손은 힘없이 처진다</summary>
        static void Pull(GripHand h, Vector3 wrist, Vector3 r, Vector3 u, float e, float side)
        {
            Vector3 pole = h.up.position + r * (0.5f * side) - u * 0.3f;
            h.Reach(wrist, pole, (wrist - h.up.position).normalized - u * 0.55f, -r * side);
            h.Blend(e);
        }

        /// <summary>경비 손목을 위에서 덮어 네 손가락은 안쪽으로, 엄지는 바깥쪽으로 돌려 감는다</summary>
        void Hold(GripHand h, GripHand b, float side, Vector3 r, Vector3 up, float e)
        {
            // 3차 시험: 손가락 뿌리를 손목 마디에 두니 손바닥이 경비 손등 쪽에 얹혀 손목이 손 안에 안 보였다 → 둘레를 팔꿈치 쪽으로 옮겨 손바닥 가운데가 손목 마디 위에 오게
            Vector3 a = (b.hand.position - b.low.position).normalized, c = b.hand.position - a * RingBack;
            Vector3 o = Vector3.ProjectOnPlane(r * side, a).normalized, t = Vector3.Cross(a, o); if (Vector3.Dot(t, up) < 0f) t = -t;
            Vector3 On(float deg, float rad, float along) => c + (o * Mathf.Cos(deg * Mathf.Deg2Rad) + t * Mathf.Sin(deg * Mathf.Deg2Rad)) * rad - a * along; // 0° = 바깥, 90° = 위, along = 팔꿈치 쪽
            Vector3 n = c - On(Phi, 1f, 0f), across = On(Phi + 90f, 1f, 0f) - c; // 손바닥이 보는 쪽, 손목을 가로질러 안쪽으로 도는 쪽
            float cb = Mathf.Cos(Beta * Mathf.Deg2Rad), sb = Mathf.Sin(Beta * Mathf.Deg2Rad);
            h.Save();
            h.Solve(On(Phi, fit.r + fit.palm, 0f), -a * cb + across * sb, n, h.up.position + r * (0.6f * side) - up * 0.3f - transform.forward * 0.15f);
            for (int i = 0; i < 5; i++)
            {
                bool th = i == 4; Vector3 q = h.chain[i][0].position - c; float along = -Vector3.Dot(q, a), y = Vector3.Dot(q, t), x = Vector3.Dot(q, o);
                float a0 = Mathf.Atan2(y, x) * Mathf.Rad2Deg, r0 = Mathf.Sqrt(x * x + y * y), rr = fit.r + (th ? fit.thumb[side > 0f ? 0 : 1] : fit.finger[i]); var pts = th ? thumbPath : path;
                for (int k = 0; k < pts.Length; k++)
                {
                    float d = 12f * (k + 1);
                    pts[k] = On(a0 + (th ? -d : d), Mathf.Max(rr, Mathf.LerpUnclamped(r0, rr, d / (th ? 40f : WrapIn))), along + (th ? 0.012f : 0.012f * fit.r / 0.05f) * d / 90f);
                }
                h.Follow(i, pts);
            }
            h.Blend(e);
        }
    }
}

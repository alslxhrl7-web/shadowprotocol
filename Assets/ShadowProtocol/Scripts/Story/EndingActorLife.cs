using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 결말 인물의 "살아 있는 움직임"(2026-12-15 불쾌한 골짜기 줄이기).
    ///  · 숨쉬기 · 고개 미세 흔들림: 완전히 멈춘 사람 모양은 마네킹 · 시체처럼 느껴진다.
    ///  · 눈 깜빡임: 사람은 1분에 15~20번(2~6초마다 불규칙하게) 0.1~0.2초 동안 눈을 감는다. 안 깜빡이는 눈은 노려보는 것처럼 보인다.
    ///  · 시선: 가까운 사람의 얼굴을 바라보고, 눈동자가 아주 작게 튄다(미세 도약 운동). 허공을 보는 고정된 눈은 "죽은 눈"이 된다.
    /// 결말 코드(EndingCinematics.Actor)가 정한 자세 위에 작은 회전을 덧입힌다(LateUpdate).
    /// 그 프레임에 자세가 다시 잡히지 않았으면 지난번에 덧입힌 회전을 먼저 걷어 내서 쌓이지 않게 한다.
    /// Init은 자세를 잡기 전(바인드 자세, 얼굴이 root.forward를 볼 때) 불러야 눈의 정면 방향을 바르게 잰다.
    /// </summary>
    public class EndingActorLife : MonoBehaviour
    {
        static readonly List<EndingActorLife> all = new List<EndingActorLife>();

        Transform spine, neck, head, root, eyeL, eyeR;
        Quaternion dSpine = Quaternion.identity, dNeck = Quaternion.identity, dHead = Quaternion.identity;
        Quaternion lastSpine, lastNeck, lastHead;
        Quaternion eyeRestL, eyeRestR;          // 머리에 대한 눈알 뼈의 기준 회전(로컬)
        Vector3 eyeFwdL, eyeFwdR;               // 눈알 뼈 로컬 공간에서의 정면 방향
        SkinnedMeshRenderer face; int blinkIdx = -1;
        float seed, breathHz, nextBlink, blinkStart = -1f, nextSaccade;
        bool doubleBlink, applied;
        int blinks; float maxEyeTurn;   // 확인용: 깜빡인 횟수 · 눈이 돌아간 가장 큰 각도
        Vector2 saccade;
        System.Random rng;

        public void Init(Transform actorRoot, int index)
        {
            root = actorRoot;
            spine = Find("Spine1") ?? Find("Spine");
            neck = Find("Neck");
            head = Find("Head");
            eyeL = Find("LeftEye");
            eyeR = Find("RightEye");
            seed = 13.7f * (index + 1);
            breathHz = 0.22f + 0.03f * (index % 3); // 1분에 13~16번(쉬는 어른의 보통 호흡)
            rng = new System.Random(index * 7919 + 17);
            if (eyeL != null) { eyeRestL = eyeL.localRotation; eyeFwdL = Quaternion.Inverse(eyeL.rotation) * root.forward; }
            if (eyeR != null) { eyeRestR = eyeR.localRotation; eyeFwdR = Quaternion.Inverse(eyeR.rotation) * root.forward; }
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                int i = smr.sharedMesh.GetBlendShapeIndex("Blink");
                if (i >= 0) { face = smr; blinkIdx = i; break; }
            }
            nextBlink = Time.time + 0.5f + (float)rng.NextDouble() * 2.5f;
            all.Add(this);
            Debug.Log($"[결말 인물 움직임] {name}: 눈알 뼈 {(eyeL != null ? 1 : 0) + (eyeR != null ? 1 : 0)}개 · 눈 감기 {(blinkIdx >= 0 ? "있음" : "없음")}");
        }

        void OnDestroy()
        {
            all.Remove(this);
            if (root != null) Debug.Log($"[결말 인물 움직임] {name}: 깜빡임 {blinks}번 · 눈 돌아간 최대 {maxEyeTurn:0.0}°");
        }

        Transform Find(string bone)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                int c = n.LastIndexOf(':');
                if (c >= 0) n = n.Substring(c + 1);
                if (n == bone) return t;
            }
            return null;
        }

        static void Undo(Transform b, Quaternion last, Quaternion d)
        {
            // 자세가 다시 잡히지 않아 지난 값이 그대로면 덧입힌 만큼 되돌린다
            if (b != null && Quaternion.Angle(b.rotation, last) < 0.01f) b.rotation = Quaternion.Inverse(d) * b.rotation;
        }

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        void LateUpdate()
        {
            if (root == null) return;
            if (applied)
            {
                // 자식부터 되돌린다(부모를 먼저 돌리면 자식의 월드 회전이 바뀌어 비교가 어긋난다)
                Undo(head, lastHead, dHead);
                Undo(neck, lastNeck, dNeck);
                Undo(spine, lastSpine, dSpine);
            }
            float t = Time.time;
            float breath = Mathf.Sin(t * breathHz * 2f * Mathf.PI + seed);
            // 느린 흔들림: 서로 다른 두 주기를 섞어 기계처럼 되풀이되지 않게
            float swayYaw = (Mathf.PerlinNoise(seed, t * 0.18f) - 0.5f) * 2.4f;
            float swayPitch = (Mathf.PerlinNoise(seed + 5f, t * 0.23f) - 0.5f) * 1.6f + breath * 0.25f;
            float swayRoll = (Mathf.PerlinNoise(seed + 9f, t * 0.15f) - 0.5f) * 1.2f;

            dSpine = Quaternion.AngleAxis(-breath * 0.7f, root.right);
            dNeck = Quaternion.AngleAxis(swayYaw * 0.4f, root.up);
            dHead = Quaternion.AngleAxis(swayYaw * 0.6f, root.up) * Quaternion.AngleAxis(swayPitch, root.right) * Quaternion.AngleAxis(swayRoll, root.forward);

            if (spine != null) { spine.rotation = dSpine * spine.rotation; lastSpine = spine.rotation; }
            if (neck != null) { neck.rotation = dNeck * neck.rotation; lastNeck = neck.rotation; }
            if (head != null) { head.rotation = dHead * head.rotation; lastHead = head.rotation; }
            applied = true;

            Gaze(t);
            Blink(t);
        }

        /// <summary>가장 가까운 다른 사람의 얼굴(4m 안, 머리 정면 ±70°)을 본다. 없으면 머리가 보는 쪽 먼 곳. 눈은 머리 정면에서 25°까지만 돈다</summary>
        void Gaze(float t)
        {
            if (eyeL == null && eyeR == null) return;
            if (eyeL != null) eyeL.localRotation = eyeRestL;   // 매 프레임 기준으로 되돌린 뒤 돌린다(쌓이지 않게)
            if (eyeR != null) eyeR.localRotation = eyeRestR;
            Transform any = eyeL != null ? eyeL : eyeR;
            Vector3 fwdNow = any.rotation * (eyeL != null ? eyeFwdL : eyeFwdR);
            Vector3 eyeMid = eyeL != null && eyeR != null ? (eyeL.position + eyeR.position) * 0.5f : any.position;

            Vector3 target = eyeMid + fwdNow * 10f;
            float best = 4f;
            foreach (var o in all)
            {
                if (o == this || o.head == null) continue;
                Vector3 other = o.head.position + o.root.up * 0.08f;
                Vector3 to = other - eyeMid;
                float d = to.magnitude;
                if (d < best && Vector3.Angle(fwdNow, to) < 70f) { best = d; target = other; }
            }
            // 미세 도약: 0.4~1.6초마다 눈동자가 0.3~0.8° 튄다
            if (t >= nextSaccade) { saccade = new Vector2(Rand(-0.8f, 0.8f), Rand(-0.5f, 0.5f)); nextSaccade = t + Rand(0.4f, 1.6f); }
            Aim(eyeL, eyeFwdL, target);
            Aim(eyeR, eyeFwdR, target);
        }

        void Aim(Transform eye, Vector3 fwdLocal, Vector3 target)
        {
            if (eye == null) return;
            Vector3 cur = eye.rotation * fwdLocal;
            Vector3 want = (target - eye.position).normalized;
            want = Vector3.RotateTowards(cur, want, 25f * Mathf.Deg2Rad, 0f);   // 눈은 25°까지만
            Quaternion q = Quaternion.FromToRotation(cur, want);
            q = Quaternion.AngleAxis(saccade.x, root.up) * Quaternion.AngleAxis(saccade.y, root.right) * q;
            maxEyeTurn = Mathf.Max(maxEyeTurn, Quaternion.Angle(Quaternion.identity, q));
            eye.rotation = q * eye.rotation;
        }

        /// <summary>2~6초마다(가끔 두 번 연달아) 0.16초 동안 눈을 감았다 뜬다: 감기 0.06초 → 뜨기 0.10초</summary>
        void Blink(float t)
        {
            if (face == null || blinkIdx < 0) return;
            if (blinkStart < 0f && t >= nextBlink) { blinkStart = t; doubleBlink = rng.NextDouble() < 0.15; blinks++; }
            float w = 0f;
            if (blinkStart >= 0f)
            {
                float u = t - blinkStart;
                if (u < 0f) w = 0f;
                else if (u < 0.06f) w = u / 0.06f;
                else if (u < 0.16f) w = 1f - (u - 0.06f) / 0.10f;
                else
                {
                    if (doubleBlink) { doubleBlink = false; blinkStart = t + 0.08f; }
                    else { blinkStart = -1f; nextBlink = t + Rand(2f, 6f); }
                }
            }
            face.SetBlendShapeWeight(blinkIdx, Mathf.Clamp01(w) * 100f);
        }
    }

    /// <summary>
    /// 결말 첫 장면의 주인공 자세(2026-12-22 평가 "팔을 벌리고 뻣뻣하게 서 있다").
    /// 놀이용 대기 동작 위에 몸 방향 · 짝다리 · 내린 왼팔 · 물건을 든 오른손 · 고개를 덧입힌다(대기 동작 · 자세 보정이 끝난 뒤에 돈다).
    /// 오른손 물건: 서류 봉투(마더에게 맡긴다) 또는 전송 단말(모두에게 공개한다). 손바닥 위에 얹고 엄지로 누른다.
    /// 장면이 끝나면 Remove로 떼고 몸 방향을 돌려놓는다. 놀이 중에는 붙지 않는다.
    /// </summary>
    [DefaultExecutionOrder(990)] // 해부학 지킴이(900) · 윤곽 빛(950) 뒤, 두건 흔들림(1000) 앞
    public class EndingHeroPose : MonoBehaviour
    {
        /// <summary>고개: 숙임(+도) · 옆으로 돌림(+ = 오른쪽). 컷이 바꾼다</summary>
        public float nod = 24f, turn;
        public Transform item;
        public bool phone;
        public Transform Hand => hand[1];
        public Transform Head => head;
        /// <summary>물건을 든 손의 손가락 뿌리 가운데</summary>
        public Vector3 Knuckle => (fin[0, 0].position + fin[3, 0].position) * 0.5f;
        public Vector3 Forward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        Animator an;
        Transform hips, spine, chest, neck, head;
        readonly Transform[] up = new Transform[2], low = new Transform[2], hand = new Transform[2], thigh = new Transform[2], shin = new Transform[2], foot = new Transform[2];
        readonly Transform[,] fin = new Transform[4, 3];
        readonly Transform[] thumb = new Transform[3];
        float yaw; Quaternion rot0; GripHand grip2;
        readonly System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();

        public static EndingHeroPose Attach(GameObject player, float yaw)
        {
            var an = player != null ? player.GetComponentInChildren<Animator>() : null;
            if (an == null || !an.isHuman || an.GetBoneTransform(HumanBodyBones.RightIndexProximal) == null || an.GetBoneTransform(HumanBodyBones.RightLittleProximal) == null) return null;
            var p = player.AddComponent<EndingHeroPose>();
            p.an = an; p.yaw = yaw; p.rot0 = player.transform.rotation;
            p.hips = an.GetBoneTransform(HumanBodyBones.Hips); p.spine = an.GetBoneTransform(HumanBodyBones.Spine); p.chest = an.GetBoneTransform(HumanBodyBones.Chest);
            p.neck = an.GetBoneTransform(HumanBodyBones.Neck); p.head = an.GetBoneTransform(HumanBodyBones.Head);
            for (int s = 0; s < 2; s++)
            {
                bool L = s == 0;
                p.up[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                p.low[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                p.hand[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                p.thigh[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                p.shin[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                p.foot[s] = an.GetBoneTransform(L ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            }
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++) p.fin[i, j] = an.GetBoneTransform(HumanBodyBones.RightIndexProximal + i * 3 + j);
            for (int j = 0; j < 3; j++) p.thumb[j] = an.GetBoneTransform(HumanBodyBones.RightThumbProximal + j);
            p.grip2 = GripHand.FromHumanoid(an, false, GripHand.HeroTipsR);
            // 싸우던 끝이라 손에 칼이 남아 있어도 이 장면에서는 보이지 않게(손 뼈 아래 소품)
            for (int s = 0; s < 2; s++)
                foreach (var m in p.hand[s].GetComponentsInChildren<MeshRenderer>(true)) if (!m.forceRenderingOff) { m.forceRenderingOff = true; p.hidden.Add(m); }
            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return p;
        }

        public void Remove()
        {
            transform.rotation = rot0;
            foreach (var m in hidden) if (m != null) m.forceRenderingOff = false;
            enabled = false;
            Destroy(this);
        }

        static void Aim(Transform b, Transform c, Vector3 dir)
        {
            if (b == null || c == null) return;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, dir) * b.rotation;
        }

        Vector3 FingerDir() => (Knuckle - hand[1].position).normalized;
        Vector3 PalmDir() => Vector3.Cross(fin[3, 0].position - fin[0, 0].position, FingerDir()).normalized;

        void LateUpdate()
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 f = Forward, r = Vector3.Cross(Vector3.up, f), u = Vector3.up;
            float breath = Mathf.Sin(Time.time * 1.5f);

            // 짝다리: 왼 다리에 무게, 오른 무릎은 조금 굽혀 앞으로. 발 방향은 그대로 두고, 낮아진 만큼 골반을 내린다
            if (hips != null && foot[0] != null && foot[1] != null)
            {
                float y0 = Mathf.Min(foot[0].position.y, foot[1].position.y);
                Quaternion fl = foot[0].rotation, fr = foot[1].rotation;
                hips.rotation = Quaternion.AngleAxis(2.5f, f) * hips.rotation;
                Aim(thigh[0], shin[0], -u - r * 0.02f + f * 0.02f); Aim(shin[0], foot[0], -u - r * 0.02f - f * 0.03f);
                Aim(thigh[1], shin[1], -u + r * 0.10f + f * 0.20f); Aim(shin[1], foot[1], -u + r * 0.03f - f * 0.10f);
                foot[0].rotation = fl; foot[1].rotation = Quaternion.AngleAxis(12f, u) * fr;
                hips.position += u * (y0 - Mathf.Min(foot[0].position.y, foot[1].position.y));
            }
            // 어깨에 힘을 뺀 등: 살짝 숙이고 골반 기울기를 되돌린다
            if (spine != null) spine.rotation = Quaternion.AngleAxis(-3f, f) * Quaternion.AngleAxis(4f + breath * 0.5f, r) * spine.rotation;
            if (chest != null) chest.rotation = Quaternion.AngleAxis(3f, r) * chest.rotation;

            // 왼팔: 몸 옆에 내리고 팔꿈치만 조금
            Aim(up[0], low[0], -u - r * 0.20f - f * 0.03f);
            Aim(low[0], hand[0], -u - r * 0.05f + f * 0.24f);

            // 오른손: 물건을 배꼽 위 앞으로
            Vector3 sh = up[1].position;
            if (!phone && grip2 != null) HoldEnvelope(sh + f * 0.27f - r * 0.06f - u * (0.30f - breath * 0.003f), sh + r * 0.45f - u * 0.6f, f, r, u);
            else HoldByHand(sh, f, r, u, breath);
            if (neck != null) neck.rotation = Quaternion.AngleAxis(turn * 0.4f, u) * Quaternion.AngleAxis(nod * 0.4f, r) * neck.rotation;
            if (head != null) head.rotation = Quaternion.AngleAxis(turn * 0.6f, u) * Quaternion.AngleAxis(nod * 0.6f + breath * 0.4f, r) * head.rotation;
        }

        /// <summary>
        /// 서류 봉투를 집는다(2026-12-22, 평가 "봉투 위에 주먹이 얹혀 있고 봉투가 떠 보인다"): 엄지는 윗면, 네 손가락은 밑면에 붙여 뒤쪽 모서리를 문다.
        /// 전에는 봉투가 손가락 뿌리에서 2cm만 물려 엄지 볼록살이 모서리에 얹힌 주먹처럼 보였다. 비틀림은 GripHand가 나눈다.
        /// </summary>
        void HoldEnvelope(Vector3 wrist, Vector3 pole, Vector3 f, Vector3 r, Vector3 u)
        {
            const float Half = 0.005f, Bite = 0.030f; // 봉투 두께 절반, 뒤 모서리가 손가락 뿌리보다 손바닥 쪽으로 들어온 길이(m)
            const float Lift = 0.0235f;               // 손가락 뿌리 뼈 → 봉투 가운데(m)
            Vector3 fd = (f * 0.90f - r * 0.35f + u * 0.10f).normalized, nd = u * 0.95f - r * 0.25f - f * 0.2f;
            grip2.Solve(wrist + fd * (grip2.Knuckle - hand[1].position).magnitude, fd, nd, pole);
            Vector3 fg = grip2.FingerDir, n = grip2.PalmDir, x = Vector3.Cross(n, fg), k = grip2.Knuckle;
            for (int i = 0; i < 4; i++)
            {   // 밑면: 손가락 반지름만큼 아래를 곧게
                Vector3 lo = k + n * (Lift - Half - 0.0095f) + x * Vector3.Dot(fin[i, 0].position - k, x);
                grip2.Follow(i, lo + fg * 0.03f, lo + fg * 0.14f);
            }
            float side = Vector3.Dot(thumb[0].position - k, x); float over = Lift + Half + 0.0135f; // 윗면 + 엄지 반지름
            grip2.Follow(4, k - fg * (Bite + 0.012f) + n * (over + 0.0045f) + x * (side * 0.8f), k + n * over + x * (side * 0.55f), k + fg * 0.05f + n * over + x * (side * 0.35f));
            if (item == null) return;
            item.rotation = Quaternion.LookRotation(fg, n);
            item.position = k + n * Lift + fg * (0.13f - Bite); // 봉투 뒤 모서리는 물건 기준 z −0.13
        }

        /// <summary>전송 단말(손바닥 위) 또는 손 뼈대를 못 읽은 모델의 봉투</summary>
        void HoldByHand(Vector3 sh, Vector3 f, Vector3 r, Vector3 u, float breath)
        {
            Vector3 goal = phone ? sh + f * 0.30f - r * 0.10f - u * 0.20f : sh + f * 0.27f - r * 0.06f - u * 0.30f;
            goal += u * (breath * 0.003f);
            CharacterProceduralPose.TwoBoneIK(up[1], low[1], hand[1], goal, sh + r * 0.45f - u * 0.6f, 1f);
            Quaternion q2 = hand[1].rotation;
            Vector3 fd = (phone ? -r * 0.75f + f * 0.55f + u * 0.18f : f * 0.72f - r * 0.62f + u * 0.10f).normalized;
            Vector3 nd = phone ? u * 0.78f - f * 0.55f : u * 0.95f - f * 0.25f;
            Quaternion grip = Quaternion.LookRotation(fd, nd) * Quaternion.Inverse(Quaternion.LookRotation(FingerDir(), PalmDir())) * q2;
            hand[1].rotation = grip;
            if (grip2 != null) grip2.Settle(1f); // 비틀림을 어깨 · 팔꿈치 · 손목에 나눈다
            Vector3 fg = FingerDir(), n = PalmDir(), top = (fin[0, 0].position - fin[3, 0].position).normalized;
            for (int i = 0; i < 4; i++)
            {
                float ang = 0f;
                for (int j = 0; j < 3; j++)
                {
                    var b = fin[i, j]; if (b == null || b.childCount == 0) continue;
                    ang += phone ? (j == 0 ? 8f : j == 1 ? 58f : 34f) : (j == 0 ? -2f : 1f); // 단말: 먼 모서리를 감는다 / 봉투: 밑을 받친다
                    Aim(b, b.GetChild(0), Quaternion.AngleAxis(ang, Vector3.Cross(fg, n)) * fg);
                }
            }
            for (int j = 0; j < 3; j++)
            {   // 엄지는 윗면을 누른다
                var b = thumb[j]; if (b == null || b.childCount == 0) continue;
                Vector3 to = j == 0 ? fg * 0.45f + n * 0.75f + top * 0.45f : j == 1 ? fg * 0.85f + n * 0.25f + top * 0.15f : fg * 0.9f - n * 0.12f;
                Aim(b, b.GetChild(0), to);
            }
            if (item != null)
            {
                item.rotation = phone ? Quaternion.LookRotation(top, n) : Quaternion.LookRotation(fg, n);
                item.position = Knuckle + n * (phone ? 0.023f : 0.027f) + fg * (phone ? 0.012f : 0.075f);
            }
        }
    }
}

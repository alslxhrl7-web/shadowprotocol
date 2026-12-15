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
}

#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 동작 점검 기록기(에디터 전용, 2026-12-08). 플레이어에 붙여 매 프레임 최종 자세(애니메이션 + 절차적 보정 뒤)의
    /// 휴머노이드 근육값을 기록한다. 근육값 |v|>1은 아바타의 인체 가동 범위를 벗어난 것(관절 꺾임),
    /// 프레임 간 2차 차분이 크면 자세가 튄 것(부드럽지 않음)으로 본다. shotEvery 프레임마다 앞·옆 사진을 남긴다.
    /// ShadowProtocolPlaytest가 -playtest-audit일 때 붙이고 Flush()로 요약을 받는다.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class MotionAuditRecorder : MonoBehaviour
    {
        public const float LimitOver = 1.02f, PopD2 = 0.12f;
        // 뼈 튐(2026-12-08 4차): 근육값은 무릎이 거의 다 펴지면 허벅지↔정강이 비틀림이 서로 주고받는 등 분해 계산 때문에 튈 수 있어,
        // 실제 뼈(부모 기준 로컬 회전)의 각속도 변화와 월드 위치 가속도를 따로 잰다. 기준 프레임 길이 RefDt(0.02초)로 환산해
        // 프레임 길이가 들쭉날쭉해도(슬로모션·끊김) 같은 기준으로 본다. 기존 근육 판정은 그대로 둔다.
        // 5차(2026-12-08) 판정 정리:
        //  ① 위치는 월드가 아니라 캐릭터 몸(플레이어 루트) 기준으로 잰다. 4차는 월드 위치라, 출발 순간(F53 플레이어 속도 0→2.5 m/s 한 프레임 —
        //     PlayerController 가속이 즉시) 몸 전체가 움직이기 시작한 것이 손·팔 "위치 튐"으로 잡혔다. 몸 전체 이동·회전은 관절 튐이 아니고
        //     시험의 "몸 방향 튐"·이동 검사가 따로 본다.
        //  ② 같은 프레임의 보정 전 자세(애니메이터 출력 = 클립+레이어 섞음, CharacterProceduralPose.onRawPose)로 같은 지표를 재,
        //     "보정이 만든 튐" = 최종 튐이 기준을 넘고, 클립 자체 튐보다 기준의 절반(회전 4°/프레임, 위치 2cm/프레임²) 넘게 큰 것.
        //     보정 전 자세를 못 받으면(onRawPose 연결 없음) 모든 튐을 보정 탓으로 센다(유리하게 빼지 않음). 발이 땅에 닿는 순간 회전이 멈추는 것처럼
        //     클립에 이미 있는 충격은 "클립 자체 튐"으로 따로 센다(빼서 숨기지 않고 둘 다 적는다). 4차의 clip_dump(Walk.csv 등)는 뼈 위치만 있어
        //     회전 튐을 비교할 수 없으므로 실행 중 같은 프레임 비교를 쓴다.
        //  ③ 근육 2차 차분 튐 중 같은 프레임에 뼈 튐이 없는 것은 근육 분해(무릎이 다 펴질 때 비틀림이 허벅지↔정강이로 다시 나뉨) 현상으로 따로 센다.
        /// <summary>회전 각속도 변화(도/기준 프레임), 위치 가속(m/기준 프레임²), 기준 프레임 길이(초)</summary>
        public const float BoneRotPop = 8f, BonePosPop = 0.04f, RefDt = 0.02f;
        public int shotEvery = 5, shotSize = 384;
        [System.NonSerialized] public bool handShot; // 적 NPC 검수: 오른손 가까이 사진(손가락 자세 확인)
        string dir;
        Animator an;
        HumanPoseHandler hph;
        HumanPose pose;
        float[] p1, p2;
        double t1, t2; // p1·p2를 기록한 게임 시각(근육 2차 차분을 프레임 길이로 환산)
        int frame, overFrames, popFrames, bonePopFrames, bonePopOursFrames, bonePopClipFrames, popNoBoneFrames;
        readonly StringBuilder csv = new StringBuilder(), events = new StringBuilder(), boneCsv = new StringBuilder();
        readonly System.Collections.Generic.Dictionary<string, float> worstOver = new System.Collections.Generic.Dictionary<string, float>();
        readonly System.Collections.Generic.Dictionary<string, float> worstBonePop = new System.Collections.Generic.Dictionary<string, float>();
        readonly System.Collections.Generic.Dictionary<string, float> worstOursPop = new System.Collections.Generic.Dictionary<string, float>();
        Transform root;
        CharacterProceduralPose poseComp;
        // 보정 전 자세(지금 프레임)와 그 지표용 이전 값
        Quaternion[] rawRot, rawPrevRot;
        Vector3[] rawPos, rawPrevPos, rawAngVel, rawLinVel;
        bool rawCaptured, rawHasPrev, rawHasVel;

        static readonly HumanBodyBones[] AuditBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
        };
        Transform[] bones;
        Quaternion[] boneRot;
        Vector3[] bonePos, boneAngVel, boneLinVel;
        bool boneHasPrev, boneHasVel;
        double boneLastTime;
        Camera cam;
        RenderTexture rt;
        Texture2D tex;

        public static MotionAuditRecorder Attach(string caseName, string root)
        {
            var pc = FindAnyObjectByType<PlayerController>();
            return pc != null ? AttachTo(pc.gameObject, caseName, root) : null;
        }

        /// <summary>
        /// 적 경비(이름으로 찾음)에 붙인다(2026-12-08 적 NPC 동작 검수). 판정·문턱값은 플레이어와 같고,
        /// 기록은 root/caseName_경비_이름/ 에 남는다. 경비 이동은 NavMeshAgent라 몸 기준(경비 루트) 위치로 잰다.
        /// </summary>
        public static MotionAuditRecorder AttachGuard(string caseName, string root, string guardName)
        {
            foreach (var g in FindObjectsByType<GuardAI>(FindObjectsSortMode.None))
                if (g.name == guardName) { var r = AttachTo(g.gameObject, caseName + "_경비_" + guardName, root); if (r != null) r.handShot = true; return r; }
            return null;
        }

        static MotionAuditRecorder AttachTo(GameObject host, string caseName, string root)
        {
            var pc = host;
            var an = host.GetComponentInChildren<Animator>();
            if (an == null || !an.isHuman) return null;
            var r = pc.gameObject.AddComponent<MotionAuditRecorder>();
            r.an = an;
            r.dir = Path.Combine(root, caseName);
            Directory.CreateDirectory(r.dir);
            r.hph = new HumanPoseHandler(an.avatar, an.transform);
            r.csv.Append("frame,time");
            foreach (var m in HumanTrait.MuscleName) r.csv.Append(',').Append(m.Replace(',', ' '));
            r.csv.AppendLine();
            r.bones = new Transform[AuditBones.Length];
            for (int i = 0; i < AuditBones.Length; i++) r.bones[i] = an.GetBoneTransform(AuditBones[i]);
            r.boneRot = new Quaternion[AuditBones.Length];
            r.bonePos = new Vector3[AuditBones.Length];
            r.boneAngVel = new Vector3[AuditBones.Length];
            r.boneLinVel = new Vector3[AuditBones.Length];
            r.root = pc.transform;
            int n = AuditBones.Length;
            r.rawRot = new Quaternion[n]; r.rawPrevRot = new Quaternion[n];
            r.rawPos = new Vector3[n]; r.rawPrevPos = new Vector3[n]; r.rawAngVel = new Vector3[n]; r.rawLinVel = new Vector3[n];
            r.poseComp = pc.GetComponentInChildren<CharacterProceduralPose>();
            if (r.poseComp != null) r.poseComp.onRawPose += r.CaptureRaw;
            r.boneCsv.AppendLine("frame,time,dt,maxRotPopBone,maxRotPop(deg/ref),maxPosPopBone,maxPosPop(m/ref),maxRotOverClip(deg/ref),maxPosOverClip(m/ref)");
            return r;
        }

        /// <summary>보정 전 자세 잡기(CharacterProceduralPose.LateUpdate 첫머리에서 불림): 부모 기준 회전, 몸 기준 위치</summary>
        void CaptureRaw()
        {
            if (bones == null || root == null) return;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                rawRot[i] = bones[i].localRotation;
                rawPos[i] = root.InverseTransformPoint(bones[i].position);
            }
            rawCaptured = true;
        }

        void OnDestroy()
        {
            if (poseComp != null) poseComp.onRawPose -= CaptureRaw;
        }

        static Vector3 AngVel(Quaternion q, Quaternion prev, float dt)
        {
            (q * Quaternion.Inverse(prev)).ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return Vector3.zero;
            return axis * (ang / dt);
        }

        /// <summary>
        /// 실제 뼈 튐: 부모 기준 로컬 회전의 각속도(도/초 벡터)가 지난 프레임과 얼마나 달라졌는지(× RefDt = 도/기준 프레임),
        /// 월드 위치 속도가 얼마나 달라졌는지(× RefDt = m/기준 프레임). 시간은 기록된 프레임 사이의 실제 경과(게임 시간)로 나눈다.
        /// </summary>
        bool MeasureBones()
        {
            // 2026-12-08: 슬로 모션 프레임(dt 0.002초)도 기록하므로 시각은 double로 뺀다(t=200초 float 정밀도 1.5e-5초가 dt의 1%라)
            double nowD = Time.timeAsDouble;
            float now = (float)nowD;
            float dt = boneHasPrev ? (float)(nowD - boneLastTime) : 0f;
            bool pop = false, ours = false, clipPop = false;
            bool useRaw = rawCaptured;
            int worstR = -1, worstP = -1; float wr = 0f, wp = 0f, wrOver = 0f, wpOver = 0f;
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                if (b == null) continue;
                Quaternion q = b.localRotation;
                Vector3 p = root != null ? root.InverseTransformPoint(b.position) : b.position; // 몸 기준 위치(①)
                if (boneHasPrev && dt > 1e-5f)
                {
                    Vector3 w = AngVel(q, boneRot[i], dt);
                    Vector3 v = (p - bonePos[i]) / dt;
                    // 같은 프레임의 보정 전 자세 지표(②)
                    float rrp = 0f, rpp = 0f;
                    Vector3 rw = Vector3.zero, rv = Vector3.zero;
                    if (useRaw && rawHasPrev)
                    {
                        rw = AngVel(rawRot[i], rawPrevRot[i], dt);
                        rv = (rawPos[i] - rawPrevPos[i]) / dt;
                        if (rawHasVel) { rrp = (rw - rawAngVel[i]).magnitude * RefDt; rpp = (rv - rawLinVel[i]).magnitude * RefDt; }
                    }
                    if (boneHasVel)
                    {
                        float rp = (w - boneAngVel[i]).magnitude * RefDt;
                        float pp = (v - boneLinVel[i]).magnitude * RefDt;
                        if (rp > wr) { wr = rp; worstR = i; }
                        if (pp > wp) { wp = pp; worstP = i; }
                        wrOver = Mathf.Max(wrOver, rp - rrp); wpOver = Mathf.Max(wpOver, pp - rpp);
                        string n = AuditBones[i].ToString();
                        if (rp > BoneRotPop)
                        {
                            pop = true;
                            bool mine = !(useRaw && rawHasVel) || rp - rrp > BoneRotPop * 0.5f;
                            if (mine) ours = true; else clipPop = true;
                            events.AppendLine($"F{frame} t={now:0.00} 뼈 튐 {n} 회전 {rp:0.0}°/프레임 (클립 {rrp:0.0}) {(mine ? "보정" : "클립 자체")} (각속도 {boneAngVel[i].magnitude:0}→{w.magnitude:0}°/s, dt {dt:0.000})");
                            if (!worstBonePop.TryGetValue(n + " 회전", out float o) || rp > o) worstBonePop[n + " 회전"] = rp;
                            if (mine && (!worstOursPop.TryGetValue(n + " 회전", out float o2) || rp > o2)) worstOursPop[n + " 회전"] = rp;
                        }
                        if (pp > BonePosPop)
                        {
                            pop = true;
                            bool mine = !(useRaw && rawHasVel) || pp - rpp > BonePosPop * 0.5f;
                            if (mine) ours = true; else clipPop = true;
                            events.AppendLine($"F{frame} t={now:0.00} 뼈 튐 {n} 위치 {pp * 100f:0.0}cm/프레임² (클립 {rpp * 100f:0.0}) {(mine ? "보정" : "클립 자체")} (몸 기준 속도 {boneLinVel[i].magnitude:0.00}→{v.magnitude:0.00}m/s, dt {dt:0.000})");
                            if (!worstBonePop.TryGetValue(n + " 위치(m)", out float o) || pp > o) worstBonePop[n + " 위치(m)"] = pp;
                            if (mine && (!worstOursPop.TryGetValue(n + " 위치(m)", out float o2) || pp > o2)) worstOursPop[n + " 위치(m)"] = pp;
                        }
                    }
                    boneAngVel[i] = w; boneLinVel[i] = v;
                    if (useRaw && rawHasPrev) { rawAngVel[i] = rw; rawLinVel[i] = rv; }
                }
                boneRot[i] = q; bonePos[i] = p;
                if (useRaw) { rawPrevRot[i] = rawRot[i]; rawPrevPos[i] = rawPos[i]; }
            }
            if (boneHasPrev && dt > 1e-5f) { boneHasVel = true; if (useRaw && rawHasPrev) rawHasVel = true; }
            if (useRaw) rawHasPrev = true;
            boneHasPrev = true; boneLastTime = nowD;
            if (ours) bonePopOursFrames++;
            if (clipPop && !ours) bonePopClipFrames++;
            boneCsv.Append(frame).Append(',').Append(now.ToString("0.000")).Append(',').Append(dt.ToString("0.0000")).Append(',')
                   .Append(worstR >= 0 ? AuditBones[worstR].ToString() : "").Append(',').Append(wr.ToString("0.00")).Append(',')
                   .Append(worstP >= 0 ? AuditBones[worstP].ToString() : "").Append(',').Append(wp.ToString("0.000")).Append(',')
                   .Append(wrOver.ToString("0.00")).Append(',').Append(wpOver.ToString("0.000")).AppendLine();
            return pop;
        }

        void LateUpdate()
        {
            // 시간이 멈춘 프레임(에디터 단계 진행·일시 정지 dt 0)만 건너뛴다. 2026-12-08 전에는 dt 0.005초 미만을 모두 건너뛰어,
            // 암살 슬로 모션(시간 배율 0.25 밑) 동안 약 50프레임·게임 시간 0.255초가 빠지고 그 움직임이 한 프레임에 몰려 튐으로 잡혔다(F34).
            if (an == null || Time.deltaTime <= 1e-5f) return;
            double tNow = Time.timeAsDouble;
            frame++;
            hph.GetHumanPose(ref pose);
            var m = pose.muscles;
            csv.Append(frame).Append(',').Append(Time.time.ToString("0.000"));
            foreach (var v in m) csv.Append(',').Append(v.ToString("0.000"));
            csv.AppendLine();

            bool over = false, pop = false;
            for (int i = 0; i < m.Length; i++)
            {
                string n = HumanTrait.MuscleName[i];
                if (Mathf.Abs(m[i]) > LimitOver)
                {
                    over = true;
                    if (!worstOver.TryGetValue(n, out float w) || Mathf.Abs(m[i]) > Mathf.Abs(w)) worstOver[n] = m[i];
                }
                if (p2 != null)
                {
                    // 2차 차분 = 근육 속도(값/초)가 지난 구간과 얼마나 달라졌는지 × 기준 프레임 RefDt(뼈 튐과 같은 환산).
                    // 프레임 길이가 0.02초로 고르면 예전 m − 2p1 + p2와 같다(2026-12-08, 슬로 모션 프레임도 기록하면서)
                    float dA = Mathf.Max(1e-5f, (float)(tNow - t1)), dB = Mathf.Max(1e-5f, (float)(t1 - t2));
                    float d2 = ((m[i] - p1[i]) / dA - (p1[i] - p2[i]) / dB) * RefDt;
                    if (Mathf.Abs(d2) > PopD2) { pop = true; events.AppendLine($"F{frame} t={Time.time:0.00} 튐 {n} 2차차분 {d2:+0.00;-0.00} (값 {p2[i]:0.00}→{p1[i]:0.00}→{m[i]:0.00})"); }
                }
            }
            if (over) overFrames++;
            if (pop) popFrames++;
            bool bonePop = MeasureBones();
            if (bonePop) bonePopFrames++;
            if (pop && !bonePop) popNoBoneFrames++; // 근육 값만 튀고 뼈는 안 튐(③ 근육 분해)
            p2 = p1; p1 = (float[])m.Clone();
            t2 = t1; t1 = tNow;
            if (frame % shotEvery == 0) Shoot();
        }

        void Shoot()
        {
            if (cam == null)
            {
                var go = new GameObject("MotionAuditCam");
                cam = go.AddComponent<Camera>();
                cam.fieldOfView = 38f; cam.nearClipPlane = 0.05f; cam.enabled = false;
                rt = new RenderTexture(shotSize, shotSize, 24, RenderTextureFormat.ARGB32);
                tex = new Texture2D(shotSize, shotSize, TextureFormat.RGB24, false);
                cam.targetTexture = rt;
            }
            Transform t = transform;
            Vector3 aim = t.position + Vector3.up * 0.9f;
            foreach (var (view, off) in new[] { ("front", (t.forward + t.right * 0.35f).normalized), ("side", t.right) })
            {
                cam.transform.position = aim + off * 3.0f + Vector3.up * 0.2f;
                cam.transform.LookAt(aim);
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, shotSize, shotSize), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, $"f{frame:0000}_{view}.png"), tex.EncodeToPNG());
            }
            var hand = handShot ? an.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (hand != null)
            {
                Vector3 hc = hand.position + (hand.position - an.GetBoneTransform(HumanBodyBones.RightLowerArm).position).normalized * 0.06f;
                cam.transform.position = hc + (t.forward * 0.8f + t.right * 0.5f + Vector3.up * 0.2f).normalized * 0.55f;
                cam.transform.LookAt(hc);
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, shotSize, shotSize), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, $"f{frame:0000}_hand.png"), tex.EncodeToPNG());
            }
        }

        /// <summary>CSV·사건 목록을 쓰고 요약을 돌려준다</summary>
        public string Flush()
        {
            File.WriteAllText(Path.Combine(dir, "muscles.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(dir, "events.txt"), events.ToString());
            File.WriteAllText(Path.Combine(dir, "bones.csv"), boneCsv.ToString());
            var sb = new StringBuilder($"[동작 점검] 프레임 {frame}, 가동 범위 넘음 {overFrames}프레임, 자세 튐 {popFrames}프레임(그중 뼈 튐 없는 근육 분해 {popNoBoneFrames}), " +
                                       $"뼈 튐 {bonePopFrames}프레임(보정이 만든 튐 {bonePopOursFrames}, 클립 자체 튐만 {bonePopClipFrames}{(poseComp == null ? ", 보정 전 자세 없음" : "")})\n");
            foreach (var kv in worstOver) sb.AppendLine($"  범위 넘음 {kv.Key}: 최대 {kv.Value:+0.00;-0.00}");
            foreach (var kv in worstBonePop)
                sb.AppendLine(kv.Key.EndsWith("(m)") ? $"  뼈 튐 {kv.Key.Replace("(m)", "")}: 최대 {kv.Value * 100f:0.0}cm/프레임²" : $"  뼈 튐 {kv.Key}: 최대 {kv.Value:0.0}°/프레임");
            foreach (var kv in worstOursPop)
                sb.AppendLine(kv.Key.EndsWith("(m)") ? $"  보정 튐 {kv.Key.Replace("(m)", "")}: 최대 {kv.Value * 100f:0.0}cm/프레임²" : $"  보정 튐 {kv.Key}: 최대 {kv.Value:0.0}°/프레임");
            if (cam != null) { Destroy(cam.gameObject); rt.Release(); }
            return sb.ToString();
        }
    }
}
#endif

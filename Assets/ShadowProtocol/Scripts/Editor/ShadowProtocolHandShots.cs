using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-26 주인공 손가락 확인용 사진 시험(사용자 "손가락 물리 해부학적으로 보고 고친뒤에").
    /// 서기 · 걷기 · 달리기 · 웅크림 · 주먹 · 칼 쥐기를 차례로 하며 게임 조명 그대로 두 손을 가까이서(앞 · 바깥 옆 · 뒤 · 아래 비스듬) 찍어
    /// Captures/hand_shots/&lt;이름&gt;/에 남기고, 마디별 굽힘(MCP · PIP · DIP) · 손끝 사이 거리 · 프레임 사이 떨림 · 손 파고듦을 잰다.
    /// </summary>
    public static class ShadowProtocolHandShots
    {
        static string dir, tag, lastAct;
        static StringBuilder log;
        static float actT0; static int stage;
        static PlayerController pc; static Animator an; static CharacterProceduralPose cp; static HeroHandRig rig; static StabProps props;
        static readonly float[][] cur = { new float[12], new float[12] }, prev = { new float[12], new float[12] };
        static readonly double[][] sum = { new double[14], new double[14] };
        static readonly double[] gapSum = new double[8];
        static int n; static float jitter, penMax; static bool havePrev; static string penInfo = ""; static float palmMax; static int palmOver, penOver;
        static readonly float[] dipGap = new float[3], mcpGap = new float[3]; static readonly double[] lat = new double[6], latM = new double[6];
        static readonly string[] FN = { "검지", "중지", "약지", "새끼" };

        public static string Report => log != null ? log.ToString() : "";

        public static void Begin(string name)
        {
            tag = name;
            dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "hand_shots", name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            log = new StringBuilder(); lastAct = null; pc = null; an = null; cp = null; rig = null; props = null; n = 0;
            log.AppendLine("단위: 각 = 도(첫 마디 MCP/둘째 마디 PIP/끝 마디 DIP, 0 = 곧게 폄), 거리 = cm. 손끝 사이 = 검지–중지 · 중지–약지 · 약지–새끼 손끝 거리, 엄지 = 엄지 끝 ↔ 검지 둘째 마디");
            var N = new Vector2(0f, 1f);
            ShadowProtocolHumanProbe.Run(new List<ShadowProtocolHumanProbe.Act>
            {
                new ShadowProtocolHumanProbe.Act { name = "가만히", seconds = 1.0f },
                new ShadowProtocolHumanProbe.Act { name = "손 서기", seconds = 2.8f },
                new ShadowProtocolHumanProbe.Act { name = "손 걷기", seconds = 3.0f, move = N },
                new ShadowProtocolHumanProbe.Act { name = "손 달리기", seconds = 2.6f, move = N, run = true },
                new ShadowProtocolHumanProbe.Act { name = "손 멈춤", seconds = 1.6f },
                new ShadowProtocolHumanProbe.Act { name = "손 웅크림", seconds = 2.6f, crouch = true },
                new ShadowProtocolHumanProbe.Act { name = "손 일어섬", seconds = 1.6f },
                new ShadowProtocolHumanProbe.Act { name = "손 주먹", seconds = 2.4f },
                new ShadowProtocolHumanProbe.Act { name = "손 칼", seconds = 2.6f },
                new ShadowProtocolHumanProbe.Act { name = "손 끝", seconds = 0.6f },
            });
            ShadowProtocolHumanProbe.BeforeStep = Step;
        }

        public static string End()
        {
            ShadowProtocolHumanProbe.BeforeStep = null;
            Flush(); Force(null);
            string r = Report;
            try { File.WriteAllText(Path.Combine(dir, "report.txt"), r); } catch (IOException) { }
            return r;
        }

        static void Force(string act)
        {
            CharacterProceduralPose.HeroTestFist = act == "손 주먹" ? 1f : -1f;
            if (props != null) { if (act == "손 칼") { if (!props.Shown) props.Show(true); } else if (lastAct == "손 칼" && props.Shown) props.Show(false); }
        }

        static void Flush()
        {
            if (lastAct == null || n == 0) return;
            var sb = new StringBuilder($"[{lastAct}] 표본 {n} 새 손 {(rig != null && rig.Ready ? "예" : "아니오")} | ");
            for (int h = 0; h < 2; h++)
            {
                sb.Append(h == 0 ? "왼손 " : "오른손 ");
                for (int f = 0; f < 4; f++) sb.Append($"{FN[f]} {sum[h][f * 3] / n:0}/{sum[h][f * 3 + 1] / n:0}/{sum[h][f * 3 + 2] / n:0} ");
                sb.Append($"엄지 {sum[h][12] / n:0}/{sum[h][13] / n:0} 손끝 사이 {gapSum[h * 4] / n:0.0} · {gapSum[h * 4 + 1] / n:0.0} · {gapSum[h * 4 + 2] / n:0.0} 엄지 {gapSum[h * 4 + 3] / n:0.0} 옆 간격(끝 마디 관절/첫 마디 관절) {lat[h * 3] / n:0.0}/{latM[h * 3] / n:0.0} · {lat[h * 3 + 1] / n:0.0}/{latM[h * 3 + 1] / n:0.0} · {lat[h * 3 + 2] / n:0.0}/{latM[h * 3 + 2] / n:0.0} | ");
            }
            sb.Append($"프레임 사이 각 변화 최대 {jitter:0.00}° | 손 파고듦 최대: 손바닥만(옛 기준) {palmMax * 100f:0.0}cm(1cm 넘은 표본 {palmOver}/{n}) · 손가락 포함 {penMax * 100f:0.0}cm(1cm 넘은 표본 {penOver}/{n})");
            if (penMax > 0.01f) sb.Append($"\n  [파고듦] {penInfo}");
            if (rig != null && lastAct == "손 서기") sb.Append($"\n  [진단] 왼손 {rig.DebugInfo(false)}\n  [진단] 오른손 {rig.DebugInfo(true)}");
            log.AppendLine(sb.ToString());
            n = 0;
        }

        static void Step()
        {
            if (pc == null)
            {
                pc = Object.FindAnyObjectByType<PlayerController>();
                if (pc == null) return;
                an = pc.GetComponentInChildren<Animator>(); cp = pc.GetComponentInChildren<CharacterProceduralPose>(); rig = pc.GetComponentInChildren<HeroHandRig>(); props = pc.GetComponentInChildren<StabProps>();
            }
            if (an == null || !an.isHuman) return;
            string act = ShadowProtocolHumanProbe.CurrentActName;
            if (act != lastAct)
            {
                Flush(); Force(act);
                lastAct = act; actT0 = Time.time; stage = 0; penMax = 0f; palmMax = 0f; palmOver = penOver = 0; jitter = 0f; havePrev = false;
                for (int h = 0; h < 2; h++) for (int i = 0; i < 14; i++) sum[h][i] = 0;
                for (int i = 0; i < 8; i++) gapSum[i] = 0; for (int i = 0; i < 6; i++) lat[i] = latM[i] = 0;
            }
            else Force(act);
            float e = Time.time - actT0;
            if (!act.StartsWith("손 ")) return;
            if (e > 1.0f) Sample();
            string key = act == "손 서기" ? "stand" : act == "손 걷기" ? "walk" : act == "손 달리기" ? "run" : act == "손 웅크림" ? "crouch" : act == "손 주먹" ? "fist" : act == "손 칼" ? "knife" : null;
            if (key == null) return;
            if (stage == 0 && e > (key == "walk" || key == "run" ? 1.4f : 1.9f)) { stage = 1; Shots(key); }
            else if (stage == 1 && key == "walk" && e > 1.75f) { stage = 2; Shots("walk2"); }
        }

        static Transform T(HumanBodyBones b) => an.GetBoneTransform(b);

        static void Sample()
        {
            for (int h = 0; h < 2; h++)
            {
                bool right = h == 1; float tm = 0f, ti = 0f; Vector3[] tip = new Vector3[5]; Vector3 idx2;
                if (rig != null && rig.Ready)
                {
                    rig.Measure(right, cur[h], out tm, out ti);
                    for (int f = 0; f < 5; f++) tip[f] = rig.Tip(right, f);
                    rig.Spacing(right, dipGap, mcpGap); for (int f = 0; f < 3; f++) { lat[h * 3 + f] += dipGap[f] * 100f; latM[h * 3 + f] += mcpGap[f] * 100f; }
                    idx2 = rig.Bone(right, 0, 1).position;
                }
                else
                {
                    // 옛 손: 뼈 자리로 잰다(끝 마디는 손끝 뼈가 없어 0)
                    Transform hand = T(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    int first = (int)(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                    for (int f = 0; f < 4; f++)
                    {
                        Transform a = T((HumanBodyBones)(first + f * 3)), b = T((HumanBodyBones)(first + f * 3 + 1)), c = T((HumanBodyBones)(first + f * 3 + 2));
                        if (a == null || b == null || c == null || hand == null) continue;
                        cur[h][f * 3] = Vector3.Angle(a.position - hand.position, b.position - a.position); cur[h][f * 3 + 1] = Vector3.Angle(b.position - a.position, c.position - b.position); cur[h][f * 3 + 2] = 0f;
                        tip[f] = c.position;
                    }
                    Transform t3 = T(right ? HumanBodyBones.RightThumbDistal : HumanBodyBones.LeftThumbDistal), i2 = T((HumanBodyBones)(first + 1));
                    tip[4] = t3 != null ? t3.position : Vector3.zero; idx2 = i2 != null ? i2.position : Vector3.zero;
                }
                for (int i = 0; i < 12; i++) { sum[h][i] += cur[h][i]; if (havePrev) jitter = Mathf.Max(jitter, Mathf.Abs(cur[h][i] - prev[h][i])); prev[h][i] = cur[h][i]; }
                sum[h][12] += tm; sum[h][13] += ti;
                for (int f = 0; f < 3; f++) gapSum[h * 4 + f] += (tip[f + 1] - tip[f]).magnitude * 100f;
                gapSum[h * 4 + 3] += (tip[4] - idx2).magnitude * 100f;
            }
            havePrev = true; n++;
            {
                ShadowProtocolHumanProbe.HandPenFingers = false; float palm = ShadowProtocolHumanProbe.HandPenetration(pc); palmMax = Mathf.Max(palmMax, palm); if (palm > 0.01f) palmOver++;
                ShadowProtocolHumanProbe.HandPenFingers = true; float pen = ShadowProtocolHumanProbe.HandPenetration(pc); ShadowProtocolHumanProbe.HandPenFingers = false;
                if (pen > 0.01f) penOver++;
                if (pen > penMax) { penMax = pen; penInfo = ShadowProtocolHumanProbe.DbgHandPen + " / " + (cp != null ? cp.DebugHandClear() : ""); }
            }
        }

        static void Shots(string key)
        {
            var go = new GameObject("HandShotCam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 26f; cam.nearClipPlane = 0.03f;
            const int S = 640; var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; var tex = new Texture2D(S, S, TextureFormat.RGB24, false);
            Transform t = pc.transform;
            for (int h = 0; h < 2; h++)
            {
                bool right = h == 1; Transform hand = T(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand), mid = T(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                if (hand == null || mid == null) continue;
                Vector3 c = Vector3.Lerp(hand.position, mid.position, 0.9f), o = right ? t.right : -t.right;
                foreach (var (view, d) in new[] { ("front", t.forward), ("out", o), ("back", -t.forward), ("low", (t.forward * 0.7f + o * 0.6f - Vector3.up * 0.5f).normalized) })
                {
                    go.transform.position = c + d * 0.48f; go.transform.LookAt(c, Vector3.up);
                    cam.Render();
                    var p = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply(); RenderTexture.active = p;
                    File.WriteAllBytes(Path.Combine(dir, $"{key}_{(right ? "R" : "L")}_{view}.jpg"), tex.EncodeToJPG(92));
                }
            }
            cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            // 몸 전체(앞 · 옆 · 뒤)도 한 벌
            ShadowProtocolPoseShot.Take($"hand_shots/{tag}/{key}_body", 2.4f, 640, 0.95f);
        }
    }
}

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
        public int shotEvery = 5, shotSize = 384;
        string dir;
        Animator an;
        HumanPoseHandler hph;
        HumanPose pose;
        float[] p1, p2;
        int frame, overFrames, popFrames;
        readonly StringBuilder csv = new StringBuilder(), events = new StringBuilder();
        readonly System.Collections.Generic.Dictionary<string, float> worstOver = new System.Collections.Generic.Dictionary<string, float>();
        Camera cam;
        RenderTexture rt;
        Texture2D tex;

        public static MotionAuditRecorder Attach(string caseName, string root)
        {
            var pc = FindAnyObjectByType<PlayerController>();
            var an = pc != null ? pc.GetComponentInChildren<Animator>() : null;
            if (an == null || !an.isHuman) return null;
            var r = pc.gameObject.AddComponent<MotionAuditRecorder>();
            r.an = an;
            r.dir = Path.Combine(root, caseName);
            Directory.CreateDirectory(r.dir);
            r.hph = new HumanPoseHandler(an.avatar, an.transform);
            r.csv.Append("frame,time");
            foreach (var m in HumanTrait.MuscleName) r.csv.Append(',').Append(m.Replace(',', ' '));
            r.csv.AppendLine();
            return r;
        }

        void LateUpdate()
        {
            if (an == null || Time.deltaTime < 0.005f) return; // 에디터 단계 진행의 0프레임은 건너뜀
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
                    float d2 = m[i] - 2f * p1[i] + p2[i];
                    if (Mathf.Abs(d2) > PopD2) { pop = true; events.AppendLine($"F{frame} t={Time.time:0.00} 튐 {n} 2차차분 {d2:+0.00;-0.00} (값 {p2[i]:0.00}→{p1[i]:0.00}→{m[i]:0.00})"); }
                }
            }
            if (over) overFrames++;
            if (pop) popFrames++;
            p2 = p1; p1 = (float[])m.Clone();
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
        }

        /// <summary>CSV·사건 목록을 쓰고 요약을 돌려준다</summary>
        public string Flush()
        {
            File.WriteAllText(Path.Combine(dir, "muscles.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(dir, "events.txt"), events.ToString());
            var sb = new StringBuilder($"[동작 점검] 프레임 {frame}, 가동 범위 넘음 {overFrames}프레임, 자세 튐 {popFrames}프레임\n");
            foreach (var kv in worstOver) sb.AppendLine($"  범위 넘음 {kv.Key}: 최대 {kv.Value:+0.00;-0.00}");
            if (cam != null) { Destroy(cam.gameObject); rt.Release(); }
            return sb.ToString();
        }
    }
}
#endif

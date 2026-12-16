using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 경비 발 끌림 점검(2026-12-16, 사용자 지시 "다리 끌리는 것도 다시 잘 살펴봐"): 주인공용 "사람처럼 조작"은 경비 걸음을 보지 않는다.
    /// 모든 경비를 순찰 30초 + 추격 8초 동안 프레임마다(1배속) 두 발의 가장 낮은 점(발목·발끝 중 낮은 쪽) 높이와 수평 속도를 기록하고,
    /// 바닥에 닿은 발(기준 높이 +2cm 안)이 두 프레임 이상 이어서 0.5 m/s 넘게 쓸려 간 구간을 "끌림"으로 센다.
    /// 결과: 경비마다 걸은 거리 1m당 끌린 거리(cm/m), 가장 긴 끌림 구간. Captures/guard_foot/log.csv에 원자료.
    /// </summary>
    public static class ShadowProtocolGuardFootProbe
    {
        public static string Report = "";
        const int PatrolFrames = 1500, ChaseFrames = 400;
        const float Low = 0.02f, SlideSpeed = 0.5f;
        struct S { public int f; public Vector3 heel, toe; public float agentSpeed; public string state, dbg; }
        class G { public GuardAI g; public string name; public Transform[] foot = new Transform[2], toe = new Transform[2]; public List<S>[] s = { new List<S>(), new List<S>() }; public Vector3 lastPos; public CharacterProceduralPose pose; public float walked; public float walkedChase; }
        static List<G> gs; static int frame, phase; static PlayerController player;

        public static void Begin() { Report = ""; gs = new List<G>(); frame = 0; phase = 0; player = null; }
        // 2026-12-16 걸음 사진: 순찰 중 이름에 ShotGuard가 든 경비의 다리를 옆·뒤에서 ShotFrom~ShotTo 프레임마다 찍는다(Captures/guard_walk/태그_F번호_side.jpg)
        public static string ShotGuard = "", ShotTag = "walk"; public static int ShotFrom = -1, ShotTo = -1;
        static Camera shotCam; static RenderTexture shotRt; static Vector3? shotFixAt; static Vector3 shotFixPos;
        static void ShotLegs(G x, int f)
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Captures", "guard_walk");
            System.IO.Directory.CreateDirectory(dir);
            if (shotCam == null) { var go = new GameObject("GuardWalkCam"); shotCam = go.AddComponent<Camera>(); shotCam.nearClipPlane = 0.05f; shotCam.fieldOfView = 32f; shotRt = new RenderTexture(800, 800, 24, RenderTextureFormat.ARGB32); shotCam.targetTexture = shotRt; }
            Transform t = x.g.transform;
            // 바닥 기준으로 발이 미끄러졌는지 보이게 사진기는 첫 장의 자리·방향에 고정한다(경비를 따라가지 않음). 경비 앞쪽 0.9m를 겨눠 걸어 들어오는 다리가 다 들어오게
            if (f == ShotFrom || shotFixAt == null) { Vector3 a0 = x.toe[0].position + t.forward * 0.15f + Vector3.up * 0.15f; shotFixAt = a0; shotFixPos = a0 - t.right * 1.5f + Vector3.up * 0.1f; }
            foreach (var (nm, off) in new[] { ("side", Vector3.zero) })
            {
                shotCam.fieldOfView = 40f;
                shotCam.transform.position = shotFixPos; shotCam.transform.rotation = Quaternion.LookRotation(shotFixAt.Value - shotFixPos);
                shotCam.Render();
                var prev = RenderTexture.active; RenderTexture.active = shotRt;
                var tex = new Texture2D(shotRt.width, shotRt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, shotRt.width, shotRt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"{ShotTag}_F{f:0000}_{nm}.jpg"), tex.EncodeToJPG(88)); Object.DestroyImmediate(tex);
            }
        }
        public static void EndShots() { if (shotCam != null) { Object.DestroyImmediate(shotCam.gameObject); Object.DestroyImmediate(shotRt); shotCam = null; } ShotGuard = ""; ShotFrom = ShotTo = -1; shotFixAt = null; }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            EditorApplication.Step(); frame++;
            var gm = GameManager.Instance;
            if (gm == null) return true;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return true; }
            if (player == null) player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return true;
            player.UseVirtualInput = true; player.VirtualMoveIsWorld = true; player.VirtualMove = Vector2.zero;
            if (phase == 0)
            {
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut) continue;
                    var an = g.GetComponentInChildren<Animator>();
                    if (an == null || !an.isHuman) continue;
                    var x = new G { g = g, name = g.name + (an.runtimeAnimatorController != null && an.runtimeAnimatorController.name.Contains("Captain") ? "(반장)" : ""), lastPos = g.transform.position };
                    x.foot[0] = an.GetBoneTransform(HumanBodyBones.LeftFoot); x.foot[1] = an.GetBoneTransform(HumanBodyBones.RightFoot);
                    x.toe[0] = an.GetBoneTransform(HumanBodyBones.LeftToes) ?? x.foot[0]; x.toe[1] = an.GetBoneTransform(HumanBodyBones.RightToes) ?? x.foot[1];
                    x.pose = g.GetComponentInChildren<CharacterProceduralPose>(); if (x.pose == null) x.pose = g.GetComponentInParent<CharacterProceduralPose>();
                    if (x.foot[0] != null && x.foot[1] != null) gs.Add(x);
                }
                Report += $"경비 {gs.Count}명\n";
                if (gs.Count == 0) return false;
                phase = 1; frame = 0; return true;
            }
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            foreach (var x in gs)
            {
                if (x.g == null || x.g.IsKnockedOut) continue;
                Vector3 p = x.g.transform.position;
                float d = Vector3.ProjectOnPlane(p - x.lastPos, Vector3.up).magnitude; x.lastPos = p;
                if (d < 1f) { if (phase == 1) x.walked += d; else x.walkedChase += d; }
                for (int k = 0; k < 2; k++)
                    x.s[k].Add(new S { f = (phase == 1 ? 0 : PatrolFrames) + frame, heel = x.foot[k].position - Vector3.up * p.y, toe = x.toe[k].position - Vector3.up * p.y, agentSpeed = d / dt, state = (phase == 1 ? "순찰" : "추격") + "/" + x.g.State, dbg = x.pose != null ? x.pose.GuardFootDbg(k) : "-" });
            }
            if (phase == 1 && ShotGuard.Length > 0 && frame >= ShotFrom && frame <= ShotTo)
                foreach (var x in gs) if (x.g != null && x.name.Contains(ShotGuard)) ShotLegs(x, frame);
            if (phase == 1 && ShotGuard.Length > 0 && frame > ShotTo) return false;
            if (phase == 1 && frame >= PatrolFrames)
            {
                foreach (var x in gs) if (x.g != null && !x.g.IsKnockedOut) x.g.ReceiveAlert(player.transform.position + new Vector3(3f, 0f, 3f));
                phase = 2; frame = 0; return true;
            }
            if (phase == 2 && frame >= ChaseFrames) { Analyse(); return false; }
            return true;
        }

        static void Analyse()
        {
            var csv = new StringBuilder("guard,foot,frame,state,agentSpeed,heelH,toeH,lowH,slideSpeed,dbg(ran path lift swing v clipH culled)\n");
            var sb = new StringBuilder();
            float totalSlide = 0f, totalWalk = 0f; int events = 0; float worst = 0f; string worstTxt = "";
            var evs = new List<(float dist, string txt)>();
            foreach (var x in gs)
            {
                float slideCm = 0f;
                for (int k = 0; k < 2; k++)
                {
                    var L = x.s[k]; if (L.Count < 10) continue;
                    // 기준 높이: 그 발의 가장 낮은 점 높이 3백분위(신발 바닥 두께·뼈 위치 차이를 없앤다)
                    var lows = new List<float>(); foreach (var s in L) lows.Add(Mathf.Min(s.heel.y, s.toe.y)); lows.Sort();
                    float baseH = lows[Mathf.Clamp(lows.Count * 3 / 100, 0, lows.Count - 1)];
                    float run = 0f; int runN = 0, runStart = 0; string runState = ""; float runAgent = 0f;
                    for (int i = 1; i < L.Count; i++)
                    {
                        var a = L[i - 1]; var b = L[i];
                        float ha = Mathf.Min(a.heel.y, a.toe.y) - baseH, hb = Mathf.Min(b.heel.y, b.toe.y) - baseH;
                        Vector3 pa = a.heel.y < a.toe.y ? a.heel : a.toe, pb = a.heel.y < a.toe.y ? b.heel : b.toe;   // 같은 점끼리
                        float hd = new Vector2(pb.x - pa.x, pb.z - pa.z).magnitude;
                        float dtt = 1f / 50f; float sp = hd / dtt;
                        bool slide = ha < Low && hb < Low && sp > SlideSpeed && b.agentSpeed > 0.15f && b.f - a.f == 1;
                        csv.Append(x.name).Append(',').Append(k == 0 ? "L" : "R").Append(',').Append(b.f).Append(',').Append(b.state).Append(',')
                           .Append(b.agentSpeed.ToString("0.00")).Append(',').Append((b.heel.y - baseH).ToString("0.000")).Append(',').Append((b.toe.y - baseH).ToString("0.000")).Append(',')
                           .Append(hb.ToString("0.000")).Append(',').Append(slide ? sp.ToString("0.00") : "").Append(',').Append(b.dbg).Append('\n');
                        if (slide) { if (runN == 0) { runStart = b.f; runState = b.state; runAgent = b.agentSpeed; } run += hd; runN++; slideCm += hd * 100f; }
                        if ((!slide || i == L.Count - 1) && runN > 0)
                        {
                            if (run > 0.02f)
                            {
                                events++;
                                string t = $"{x.name} {(k == 0 ? "왼발" : "오른발")} F{runStart}~{runStart + runN} {runN}프레임 끌림 {run * 100f:0.0}cm (몸속도 {runAgent:0.00} m/s, {runState})";
                                evs.Add((run, t));
                                if (run > worst) { worst = run; worstTxt = t; }
                            }
                            run = 0f; runN = 0;
                        }
                    }
                }
                float walk = x.walked + x.walkedChase;
                totalSlide += slideCm; totalWalk += walk;
                sb.AppendLine($"  {x.name}: 걸은 거리 {walk:0.0}m(순찰 {x.walked:0.0} · 추격 {x.walkedChase:0.0}), 바닥 붙은 발 쓸림 {slideCm:0.0}cm → {(walk > 0.5f ? slideCm / walk : 0f):0.00} cm/m");
            }
            evs.Sort((p, q) => q.dist.CompareTo(p.dist));
            Report += $"전체: 걸은 거리 {totalWalk:0.0}m, 바닥 붙은 발 쓸림 {totalSlide:0.0}cm → {(totalWalk > 0.5f ? totalSlide / totalWalk : 0f):0.00} cm/m, 2cm 넘는 끌림 {events}건\n";
            Report += sb.ToString();
            Report += "가장 긴 끌림(앞 12개):\n";
            for (int i = 0; i < Mathf.Min(12, evs.Count); i++) Report += "  " + evs[i].txt + "\n";
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "guard_foot");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "log.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(dir, "report.txt"), Report);
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 진단용 단계별 뼈 기록기(2026-12-28, 사용자 "팔이 자꾸 덜덜 떨리는 현상 지우고").
    /// 실행 옵션 -autotest-armlog "폴더" 가 있을 때만 켜진다. 옵션이 없으면 아무것도 만들지도 읽지도 않는다(일반 플레이 · 제출판에 영향 없음).
    /// 뼈를 고치는 스크립트들의 실행 순서 사이사이(아래 Orders)에 작은 기록 구성요소를 두고, 같은 프레임 안에서 단계마다
    /// 팔 · 몸통 · 다리 21개 뼈의 localRotation을 적는다. 떨림이 처음 생기는 단계 = 그 바로 앞 순서의 스크립트가 원인.
    /// 결과: stages.bin(단계별 회전, 애니메이터 직후 · 마지막 단계는 루트 기준 위치도), frames.csv(프레임 · 인물마다 상황), meta.txt(뼈 · 단계 · 인물 표).
    /// 같은 폴더의 armcmd.txt 에 「camdist 2.0」 · 「mark 이름」 줄을 쓰면 카메라 거리를 바꾸고 / 구간 이름을 frames.csv에 남긴다.
    /// 풀이: Tools/armlog_analyze.py
    /// </summary>
    public sealed class ArmJitterProbe : MonoBehaviour
    {
        public static ArmJitterProbe Instance;
        // 단계 번호 = 이 표의 순서. 0만 Update, 나머지는 LateUpdate
        public static readonly int[] Orders = { -300, -300, -199, 1, 101, 899, 901, 941, 947, 952, 961, 966, 968, 971, 991, 1001, 20001, 32001 };
        public static readonly string[] StageNames =
        {
            "U-300 업데이트(앞 프레임 결과가 남은 뼈)", "L-300 애니메이터 직후", "L-199 HeroHands(-200) 뒤", "L1 순서0(절차 자세·AnimDriver·파쿠르 등) 뒤",
            "L101 카메라(100) 뒤", "L899", "L901 AnatomyLimiter(900) 뒤", "L941 ChapterObjective(940) 뒤", "L947 StabArmsLate(945)·CombatWristLate/StoryDirector(946) 뒤",
            "L952 StabProps·RimLight(950)·NightReadability(951) 뒤", "L961 GuardGear(960) 뒤", "L966 GuardBatonSwing(965) 뒤", "L968 DragGrip(967) 뒤",
            "L971 GuardPistol·GuardCombat(970) 뒤", "L991 EndingActorLife(990) 뒤", "L1001 HoodSway(1000) 뒤", "L20001 GuardGear 안(20000) 뒤", "L32001 마지막(MotionAudit 32000 뒤)"
        };
        public const int RawStage = 1, FinalStage = 17;
        public static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck,
            HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes,
        };
        const long MaxBytes = 700L * 1024 * 1024; // 넘으면 기록을 멈춘다(디스크 보호)
        const int MaxGuards = 2;

        class Char
        {
            public int id; public string kind, name; public Transform root; public Animator an; public Transform[] b = new Transform[Bones.Length];
            public PlayerController pc; public GuardAI g; public NavMeshAgent agent; public Renderer[] rends;
            public AnimatorControllerParameter[] prm;
            public CharacterProceduralPose pose; public float push1, push2;
        }

        string dir;
        BinaryWriter bin; StreamWriter csv; long bytes; bool full;
        readonly List<Char> chars = new List<Char>(); readonly Dictionary<Animator, Char> byInst = new Dictionary<Animator, Char>();
        readonly List<Char> active = new List<Char>();
        float nextPick, nextCmd; string mark = ""; int seq; int lastSeqFrame = -1; readonly int[] seen = new int[Orders.Length];
        bool orderLogged; ThirdPersonCamera tpc; Camera cam;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var args = System.Environment.GetCommandLineArgs();
            string d = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-autotest-armlog" && !args[i + 1].StartsWith("-")) d = args[i + 1];
            if (d == null) return;
            var go = new GameObject("ArmJitterProbe");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ArmJitterProbe>();
            Instance.Open(Path.GetFullPath(d));
            go.AddComponent<ArmProbeU00>(); go.AddComponent<ArmProbeL01>(); go.AddComponent<ArmProbeL02>(); go.AddComponent<ArmProbeL03>();
            go.AddComponent<ArmProbeL04>(); go.AddComponent<ArmProbeL05>(); go.AddComponent<ArmProbeL06>(); go.AddComponent<ArmProbeL07>();
            go.AddComponent<ArmProbeL08>(); go.AddComponent<ArmProbeL09>(); go.AddComponent<ArmProbeL10>(); go.AddComponent<ArmProbeL11>();
            go.AddComponent<ArmProbeL12>(); go.AddComponent<ArmProbeL13>(); go.AddComponent<ArmProbeL14>(); go.AddComponent<ArmProbeL15>();
            go.AddComponent<ArmProbeL16>(); go.AddComponent<ArmProbeL17>();
        }

        void Open(string d)
        {
            dir = d; Directory.CreateDirectory(dir);
            bin = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(dir, "stages.bin")), 1 << 20));
            csv = new StreamWriter(Path.Combine(dir, "frames.csv"), false, new UTF8Encoding(false), 1 << 18);
            csv.WriteLine("frame,t,dt,udt,char,kind,state,px,py,pz,yaw,vx,vz,speed,rootSpeed,crouch,run,moving,combat,block,attack,dodge," +
                          "footL_vsFwd,footR_vsFwd,footL_vsVel,footR_vsVel,clip1,w1,clip2,w2,trans,camx,camy,camz,camYaw,camPitch,camDist," +
                          "scrHipsX,scrHipsY,scrLHandX,scrLHandY,scrRHandX,scrRHandY,mark,params,hcPush1,hcPush2,penL,penR,keepUsed,keepSnap,sw");
            var sb = new StringBuilder();
            sb.AppendLine("# ArmJitterProbe 기록(2026-12-28). stages.bin 형식: 반복 [int32 frame][int16 stage][int16 char][뼈 수 × float32 4(localRotation x,y,z,w; 뼈 없으면 0 0 0 0)]");
            sb.AppendLine($"#   stage == {RawStage}(애니메이터 직후) 또는 {FinalStage}(마지막)이면 뒤에 [뼈 수 × float32 3(루트 기준 위치, 루트의 로컬 공간 m)]가 더 붙는다");
            sb.AppendLine("bones=" + string.Join(",", System.Array.ConvertAll(Bones, x => x.ToString())));
            for (int i = 0; i < Orders.Length; i++) sb.AppendLine($"stage {i} order {Orders[i]} {StageNames[i]}");
            File.WriteAllText(Path.Combine(dir, "meta.txt"), sb.ToString(), new UTF8Encoding(false));
            Application.quitting += Close;
            Debug.Log("[ArmJitterProbe] 기록 시작: " + dir);
        }

        void Close()
        {
            try { bin?.Flush(); bin?.Close(); csv?.Flush(); csv?.Close(); } catch { }
            bin = null; csv = null;
            try
            {
                var sb = new StringBuilder();
                foreach (var c in chars) sb.AppendLine($"char {c.id} {c.kind} {c.name}");
                sb.AppendLine($"bytes {bytes} full {full}");
                File.AppendAllText(Path.Combine(dir, "meta.txt"), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        void OnDestroy() { Close(); }

        Char Make(Animator an, PlayerController pc, GuardAI g)
        {
            var c = new Char { id = chars.Count, an = an, pc = pc, g = g, kind = pc != null ? "player" : "guard" };
            c.root = pc != null ? pc.transform : g.transform; c.name = c.root.name;
            for (int i = 0; i < Bones.Length; i++) c.b[i] = an.isHuman ? an.GetBoneTransform(Bones[i]) : null;
            c.agent = g != null ? g.GetComponent<NavMeshAgent>() : null;
            c.rends = c.root.GetComponentsInChildren<Renderer>(true);
            c.prm = an.runtimeAnimatorController != null ? an.parameters : new AnimatorControllerParameter[0];
            c.pose = pc != null ? pc.GetComponentInChildren<CharacterProceduralPose>() : null;
            chars.Add(c); byInst[an] = c;
            return c;
        }

        void Pick()
        {
            nextPick = Time.unscaledTime + 0.5f;
            if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
            if (tpc == null) tpc = FindAnyObjectByType<ThirdPersonCamera>();
            active.Clear();
            var p = FindAnyObjectByType<PlayerController>();
            if (p != null)
            {
                var an = p.GetComponentInChildren<Animator>();
                if (an != null && an.isHuman) { if (!byInst.TryGetValue(an, out var c) || c.root == null) c = Make(an, p, null); active.Add(c); }
            }
            Vector3 cp = cam != null ? cam.transform.position : (p != null ? p.transform.position : Vector3.zero);
            var cand = new List<KeyValuePair<float, GuardAI>>();
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                float d = Vector3.Distance(g.transform.position, cp);
                if (d > 18f) continue;
                bool vis = false; foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.isVisible) { vis = true; break; }
                if (vis) cand.Add(new KeyValuePair<float, GuardAI>(d, g));
            }
            cand.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < cand.Count && i < MaxGuards; i++)
            {
                var an = cand[i].Value.GetComponentInChildren<Animator>();
                if (an == null || !an.isHuman) continue;
                if (!byInst.TryGetValue(an, out var c) || c.root == null) c = Make(an, null, cand[i].Value);
                active.Add(c);
            }
        }

        void PollCmd()
        {
            nextCmd = Time.unscaledTime + 0.2f;
            string path = Path.Combine(dir, "armcmd.txt");
            if (!File.Exists(path)) return;
            string text; try { text = File.ReadAllText(path); File.Delete(path); } catch (IOException) { return; }
            foreach (var raw in text.Split('\n'))
            {
                var s = raw.Trim(); if (s.Length == 0) continue;
                var a = s.Split(' ');
                if (a[0] == "camdist" && a.Length > 1 && tpc != null && float.TryParse(a[1], NumberStyles.Float, Inv, out float v)) tpc.distance = v;
                else if (a[0] == "mark") mark = s.Length > 5 ? s.Substring(5).Replace(',', ' ') : "";
                // 시험용 스위치(1 = 켬 = 게임 기본, 0 = 끔): 같은 실행판 안에서 고친 것 전후를 견준다
                else if (a.Length > 1 && a[0] == "handkeep") CharacterProceduralPose.HandClearKeepOff = a[1] == "0";
                else if (a.Length > 1 && a[0] == "handclear2") CharacterProceduralPose.HandClearSecondOff = a[1] == "0";
                else if (a.Length > 1 && a[0] == "batonfix") GuardBatonSwing.NoFlipOff = a[1] == "0";
            }
        }

        /// <summary>단계 기록. 같은 프레임 안 호출 순서도 센다(실행 순서가 뜻대로인지 확인)</summary>
        public void Capture(int stage)
        {
            if (bin == null || full) return;
            int f = Time.frameCount;
            if (f != lastSeqFrame) { lastSeqFrame = f; seq = 0; }
            if (stage == 0)
            {
                if (Time.unscaledTime >= nextPick) Pick();
                if (Time.unscaledTime >= nextCmd) PollCmd();
            }
            if (!orderLogged && f > 300) seen[stage] = ++seq;
            if (!orderLogged && f > 300 && stage == FinalStage)
            {
                orderLogged = true;
                var sb = new StringBuilder("observed call order at frame " + f + ":");
                for (int i = 0; i < seen.Length; i++) sb.Append(' ').Append(i).Append('=').Append(seen[i]);
                File.AppendAllText(Path.Combine(dir, "meta.txt"), sb + "\n", new UTF8Encoding(false));
            }
            foreach (var c in active)
            {
                if (c.root == null || c.an == null) continue;
                bin.Write(f); bin.Write((short)stage); bin.Write((short)c.id);
                for (int i = 0; i < Bones.Length; i++)
                {
                    var t = c.b[i];
                    if (t == null) { bin.Write(0f); bin.Write(0f); bin.Write(0f); bin.Write(0f); continue; }
                    var q = t.localRotation; bin.Write(q.x); bin.Write(q.y); bin.Write(q.z); bin.Write(q.w);
                }
                bytes += 8 + Bones.Length * 16;
                if (stage == RawStage || stage == FinalStage)
                {
                    for (int i = 0; i < Bones.Length; i++)
                    {
                        var t = c.b[i]; Vector3 lp = t != null ? c.root.InverseTransformPoint(t.position) : Vector3.zero;
                        bin.Write(lp.x); bin.Write(lp.y); bin.Write(lp.z);
                    }
                    bytes += Bones.Length * 12;
                }
                if (stage == 3 && c.pose != null) c.push1 = c.pose.LastHandClearPush;
                if (stage == 6 && c.pose != null) c.push2 = c.pose.LastHandClearPush;
                if (stage == FinalStage) Row(c, f);
            }
            if (bytes > MaxBytes) { full = true; Debug.Log("[ArmJitterProbe] 기록 크기 한도에 닿아 멈춤"); Close(); }
        }

        static string N(float v) => float.IsNaN(v) ? "" : v.ToString("0.####", Inv);
        readonly Dictionary<int, Vector3> prevRoot = new Dictionary<int, Vector3>();

        static float FootYaw(Transform foot, Transform toes, Transform lower, Vector3 refDir)
        {
            if (foot == null || refDir.sqrMagnitude < 1e-6f) return float.NaN;
            Vector3 d = toes != null ? toes.position - foot.position : Vector3.ProjectOnPlane(foot.position - (lower != null ? lower.position : foot.position), Vector3.up);
            d.y = 0f; if (d.sqrMagnitude < 1e-8f) return float.NaN;
            refDir.y = 0f;
            return Vector3.SignedAngle(refDir, d, Vector3.up);
        }

        void Row(Char c, int f)
        {
            float dt = Time.deltaTime;
            Vector3 pos = c.root.position;
            float rootSpeed = 0f;
            if (prevRoot.TryGetValue(c.id, out var pp) && dt > 0f) { var dd = pos - pp; dd.y = 0f; rootSpeed = dd.magnitude / dt; }
            prevRoot[c.id] = pos;
            Vector3 vel = c.pc != null ? c.pc.PlanarVelocity : c.agent != null ? c.agent.velocity : Vector3.zero; vel.y = 0f;
            Vector3 fwd = c.root.forward;
            string state = c.pc != null ? "" : c.g != null ? (c.g.IsKnockedOut ? "KO" : c.g.State.ToString()) : "";
            var pc = c.pc != null ? PlayerCombat.Instance : null;
            float yawL = FootYaw(c.b[17], c.b[19], c.b[15], fwd), yawR = FootYaw(c.b[18], c.b[20], c.b[16], fwd);
            float vyL = vel.magnitude > 0.2f ? FootYaw(c.b[17], c.b[19], c.b[15], vel) : float.NaN, vyR = vel.magnitude > 0.2f ? FootYaw(c.b[18], c.b[20], c.b[16], vel) : float.NaN;
            string c1 = "", c2 = ""; float w1 = 0f, w2 = 0f; bool trans = false;
            if (c.an.runtimeAnimatorController != null && c.an.isActiveAndEnabled)
            {
                var info = c.an.GetCurrentAnimatorClipInfo(0);
                foreach (var ci in info) { if (ci.clip == null) continue; if (ci.weight > w1) { c2 = c1; w2 = w1; c1 = ci.clip.name; w1 = ci.weight; } else if (ci.weight > w2) { c2 = ci.clip.name; w2 = ci.weight; } }
                trans = c.an.IsInTransition(0);
                if (trans) foreach (var ci in c.an.GetNextAnimatorClipInfo(0)) if (ci.clip != null && ci.weight > w2 && ci.clip.name != c1) { c2 = "next:" + ci.clip.name; w2 = ci.weight; }
            }
            var sb = new StringBuilder(512);
            foreach (var p in c.prm)
            {
                if (c.an.IsParameterControlledByCurve(p.nameHash)) continue;
                sb.Append(p.name).Append('=');
                switch (p.type)
                {
                    case AnimatorControllerParameterType.Float: sb.Append(c.an.GetFloat(p.nameHash).ToString("0.###", Inv)); break;
                    case AnimatorControllerParameterType.Int: sb.Append(c.an.GetInteger(p.nameHash)); break;
                    default: sb.Append(c.an.GetBool(p.nameHash) ? 1 : 0); break;
                }
                sb.Append('|');
            }
            Vector3 cpos = cam != null ? cam.transform.position : Vector3.zero; Vector3 ce = cam != null ? cam.transform.eulerAngles : Vector3.zero;
            Vector3 sH = Scr(c.b[0]), sL = Scr(c.b[11]), sR = Scr(c.b[12]);
            float penL = float.NaN, penR = float.NaN;
            if (c.pose != null) { c.pose.DebugHandPenNow(out penL, out penR); }
            csv.Write(string.Join(",", new[]
            {
                f.ToString(Inv), Time.time.ToString("0.0000", Inv), dt.ToString("0.00000", Inv), Time.unscaledDeltaTime.ToString("0.00000", Inv), c.id.ToString(Inv), c.kind, state,
                N(pos.x), N(pos.y), N(pos.z), N(c.root.eulerAngles.y), N(vel.x), N(vel.z), N(vel.magnitude), N(rootSpeed),
                B(c.pc != null && c.pc.IsCrouching), B(c.pc != null && c.pc.IsRunning), B(c.pc != null && c.pc.IsMoving),
                B(pc != null && pc.InCombat), B(pc != null && pc.Blocking), B(pc != null && pc.Attacking), B(pc != null && pc.Dodging),
                N(yawL), N(yawR), N(vyL), N(vyR), c1.Replace(',', ' '), N(w1), c2.Replace(',', ' '), N(w2), B(trans),
                N(cpos.x), N(cpos.y), N(cpos.z), N(ce.y), N(ce.x), N(tpc != null ? tpc.distance : float.NaN),
                N(sH.x), N(sH.y), N(sL.x), N(sL.y), N(sR.x), N(sR.y), mark, sb.ToString().Replace(',', ' '),
                N(c.pose != null ? c.push1 : float.NaN), N(c.pose != null ? c.push2 : float.NaN), N(penL), N(penR),
                CharacterProceduralPose.HcKeepUsed.ToString(Inv), CharacterProceduralPose.HcKeepSnap.ToString(Inv),
                (CharacterProceduralPose.HandClearKeepOff ? "k0" : "k1") + (CharacterProceduralPose.HandClearSecondOff ? "s0" : "s1") + (GuardBatonSwing.NoFlipOff ? "b0" : "b1")
            }));
            csv.Write('\n');
        }

        static string B(bool v) => v ? "1" : "0";
        Vector3 Scr(Transform t)
        {
            if (t == null || cam == null) return new Vector3(float.NaN, float.NaN, 0f);
            var s = cam.WorldToScreenPoint(t.position);
            // 1280×720 기준 픽셀로 맞춤(창 크기가 달라도 비교되게)
            float k = 720f / Mathf.Max(1, Screen.height);
            return s.z > 0f ? new Vector3(s.x * k, s.y * k, s.z) : new Vector3(float.NaN, float.NaN, 0f);
        }
    }

    public abstract class ArmProbeStage : MonoBehaviour
    {
        protected abstract int Stage { get; }
        protected void Rec() { var p = ArmJitterProbe.Instance; if (p != null) p.Capture(Stage); }
    }
    [DefaultExecutionOrder(-300)] public sealed class ArmProbeU00 : ArmProbeStage { protected override int Stage => 0; void Update() => Rec(); }
    [DefaultExecutionOrder(-300)] public sealed class ArmProbeL01 : ArmProbeStage { protected override int Stage => 1; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(-199)] public sealed class ArmProbeL02 : ArmProbeStage { protected override int Stage => 2; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(1)] public sealed class ArmProbeL03 : ArmProbeStage { protected override int Stage => 3; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(101)] public sealed class ArmProbeL04 : ArmProbeStage { protected override int Stage => 4; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(899)] public sealed class ArmProbeL05 : ArmProbeStage { protected override int Stage => 5; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(901)] public sealed class ArmProbeL06 : ArmProbeStage { protected override int Stage => 6; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(941)] public sealed class ArmProbeL07 : ArmProbeStage { protected override int Stage => 7; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(947)] public sealed class ArmProbeL08 : ArmProbeStage { protected override int Stage => 8; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(952)] public sealed class ArmProbeL09 : ArmProbeStage { protected override int Stage => 9; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(961)] public sealed class ArmProbeL10 : ArmProbeStage { protected override int Stage => 10; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(966)] public sealed class ArmProbeL11 : ArmProbeStage { protected override int Stage => 11; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(968)] public sealed class ArmProbeL12 : ArmProbeStage { protected override int Stage => 12; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(971)] public sealed class ArmProbeL13 : ArmProbeStage { protected override int Stage => 13; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(991)] public sealed class ArmProbeL14 : ArmProbeStage { protected override int Stage => 14; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(1001)] public sealed class ArmProbeL15 : ArmProbeStage { protected override int Stage => 15; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(20001)] public sealed class ArmProbeL16 : ArmProbeStage { protected override int Stage => 16; void LateUpdate() => Rec(); }
    [DefaultExecutionOrder(32001)] public sealed class ArmProbeL17 : ArmProbeStage { protected override int Stage => 17; void LateUpdate() => Rec(); }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 주인공(ghost7) 양손을 사람 손 모델(장갑)로 바꾼다(2026-12-26, 사용자 "손가락 물리 해부학적으로 보고 고친뒤에").
    /// 원인: ghost7.fbx의 손 메시는 손가락이 빠지거나(오른손 중지 · 약지) 뿔처럼 뾰족했고, 손가락 마디 뼈가 0.6~2cm 간격으로 몰려 있어
    /// 어떤 값을 줘도 갈퀴 · 갈고리로 보였다. 메시 · 재질: Resources/HeroHands(만들기: Tools/HeroHands/hero_fit.py → 메뉴 Hero Hand Build).
    /// 손가락 뼈는 새 마디 자리로 옮기고, 손가락 자세는 클립 대신 HeroHandRig가 해부학 각도(바인드 기준)로 준다.
    /// 되돌리기: HeroHands.Off = true(또는 Resources/HeroHands 폴더를 지움) → 옛 손 · 옛 손가락 코드 그대로.
    /// </summary>
    public static class HeroHands
    {
        /// <summary>시험 · 되돌리기용: 켜면 손을 바꾸지 않는다(이미 바꾼 뒤에는 다음 플레이부터)</summary>
        public static bool Off
        {
            get => off;
            set { off = value; foreach (var r in Object.FindObjectsByType<HeroHandRig>(FindObjectsInactive.Include, FindObjectsSortMode.None)) r.Use(!value); if (!value && Application.isPlaying) ApplyAll(); }
        }
        static bool off;
        const string BodyMesh = "ghost7_body";
        static string Short(string s) => s.Substring(s.LastIndexOf(':') + 1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            ApplyAll();
        }
        static void OnScene(Scene s, LoadSceneMode m) => ApplyAll();

        static void ApplyAll()
        {
            if (off) return;
            foreach (var s in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.sharedMesh != null && s.sharedMesh.name == BodyMesh) Apply(s);
        }

        /// <summary>root 아래 주인공 몸 메시의 손을 바꾸고 손가락 장치를 돌려준다(이미 바꿨으면 그 장치). 주인공이 아니거나 자료가 없으면 null</summary>
        public static HeroHandRig Apply(GameObject root)
        {
            if (root == null) return null;
            var rig = root.GetComponentInChildren<HeroHandRig>(true); if (rig != null) return rig;
            if (off) return null;
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s.sharedMesh != null && s.sharedMesh.name == BodyMesh) return Apply(s);
            return null;
        }

        static HeroHandRig Apply(SkinnedMeshRenderer s)
        {
            var have = s.GetComponent<HeroHandRig>(); if (have != null) return have;
            var src = s.sharedMesh; var m = Resources.Load<Mesh>("HeroHands/SP_Hand_" + src.name); var mat = Resources.Load<Material>("HeroHands/SP_HandSkin_ghost7"); var info = Resources.Load<TextAsset>("HeroHands/hero_hands");
            if (m == null || mat == null || info == null) return null;
            if (m.subMeshCount != src.subMeshCount + 1 || m.blendShapeCount != src.blendShapeCount || m.bindposes.Length != src.bindposes.Length || m.vertexCount <= src.vertexCount)
            { Debug.LogError("[ShadowProtocol] 주인공 손 메시가 지금 몸 모델과 안 맞음 — 메뉴 Hero Hand Dump → hero_fit.py → Hero Hand Build를 다시"); return null; }
            var old = s.sharedMaterials; var mats = new List<Material>(old); while (mats.Count > src.subMeshCount) mats.RemoveAt(mats.Count - 1); mats.Add(mat);
            var newMats = mats.ToArray();
            s.sharedMesh = m; s.sharedMaterials = newMats;
            // 카메라 가림 흐리기(CameraFadeable)가 쥔 재질 목록에도 손 재질을 더한다(안 더하면 개수가 안 맞아 몸 흐리기가 꺼진다)
            foreach (var cf in s.GetComponentsInParent<CameraFadeable>(true))
            {
                if (cf.slots == null) continue;
                foreach (var sl in cf.slots)
                {
                    if (sl == null || sl.renderer != s || sl.opaque == null || sl.opaque.Length != old.Length) continue;
                    bool fadeOk = sl.fade != null && sl.fade.Length == old.Length && sl.fade.Length > 0 && sl.fade[0] != null;
                    var op = new List<Material>(sl.opaque) { mat }; sl.opaque = op.ToArray();
                    if (fadeOk)
                    {
                        var fm = new Material(sl.fade[0]) { name = mat.name + "_Fade" };
                        foreach (var p in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap", "_EmissiveColorMap" }) if (fm.HasProperty(p) && mat.HasProperty(p)) fm.SetTexture(p, mat.GetTexture(p));
                        if (fm.HasProperty("_EmissiveColor") && mat.HasProperty("_EmissiveColor")) fm.SetColor("_EmissiveColor", mat.GetColor("_EmissiveColor"));
                        var fd = new List<Material>(sl.fade) { fm }; sl.fade = fd.ToArray();
                    }
                }
            }
            var rig = s.gameObject.AddComponent<HeroHandRig>();
            rig.Init(s, src, old, m, newMats, info.text);
            // 2026-12-28 A묶음 12번: 맞을 때도 한 줄 남긴다(실행판 Player.log로 손 메시가 실제로 들어갔는지 · 빌드 전 지문 검사 결과를 본다)
            var fp = Resources.Load<TextAsset>("HeroHands/fingerprint_build");
            Debug.Log($"[ShadowProtocol] 주인공 손 메시 적용: 몸 {src.name} 정점 {src.vertexCount} → 손 포함 {m.vertexCount}, 하위 메시 {m.subMeshCount}, 셰이프 키 {m.blendShapeCount}, 뼈 {m.bindposes.Length}, 빌드 지문 검사: {(fp != null ? fp.text.Trim() : "기록 없음")}");
            return rig;
        }
    }

    /// <summary>
    /// 주인공 손가락 장치: 손가락 뼈를 새 마디 자리에 두고, 매 프레임 클립의 손가락 회전 대신 「힘 뺀 손」을 깐다(자세 코드보다 먼저).
    /// 주먹 · 칼 쥐기 · 웅크린 손은 CharacterProceduralPose가 Blend로 그 위에 덮는다.
    /// 자세 값(Resources/HeroHands/hero_hands.json, 도): 네 손가락 = 첫 마디(MCP) 굽힘 · 둘째 마디(PIP) · 끝 마디(DIP) · 벌림,
    /// 엄지 = 손바닥 쪽 벌림 · 검지 쪽 모음 · 맞섬 비틂 · 둘째 마디(MCP) · 끝 마디(IP). 0 = 곧게 편 손가락(바인드 모양이 아니라 해부학 기준).
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class HeroHandRig : MonoBehaviour
    {
        public const int N = 21;
        const float Fan = 4f; // 이웃 손가락 사이 부채 각(도): 편 손가락은 거의 나란하다
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };

        [System.Serializable] class PoseData { public string name; public float[] a; }
        [System.Serializable] class Info { public float[] tipsL, tipsR; public PoseData[] poses; }

        class Hand
        {
            public Transform hand; public readonly Transform[] b = new Transform[15];
            public readonly Quaternion[] bindLocal = new Quaternion[15], q = new Quaternion[15], qInv = new Quaternion[15];
            public readonly Vector3[] localPos = new Vector3[15], oldPos = new Vector3[15]; public readonly bool[] moved = new bool[15];
            public Vector3 n; public readonly Vector3[] a = new Vector3[4], ar = new Vector3[4]; public readonly Quaternion[] restInv = new Quaternion[4];
            public readonly float[] r2 = new float[4], r3 = new float[4]; public float s, sT, tr1, tr2; public Vector3 d0, pal, h;
            public readonly Vector3[] tip = new Vector3[5]; // 끝 마디 뼈 기준 손끝
            public readonly Quaternion[] cur = new Quaternion[15]; // 마지막으로 준 로컬 회전
            public bool ok;
        }
        readonly Hand L = new Hand(), R = new Hand();
        readonly Dictionary<string, float[]> poses = new Dictionary<string, float[]>();
        float[] relax; readonly float[] tmp = new float[N];
        /// <summary>끄면 이 장치가 「힘 뺀 손」을 깔지 않는다(다른 장치가 손가락을 통째로 맡을 때)</summary>
        public bool baseOff;
        public bool Ready => enabled && L.ok && R.ok && relax != null;

        static string Short(string s) => s.Substring(s.LastIndexOf(':') + 1);
        static float Sang(Vector3 a, Vector3 b, Vector3 ax) => Mathf.Atan2(Vector3.Dot(Vector3.Cross(a, b), ax), Vector3.Dot(a, b)) * Mathf.Rad2Deg;
        static Quaternion Rot(Vector3 ax, float deg) => Quaternion.AngleAxis(deg, ax);

        SkinnedMeshRenderer body; Mesh oldMesh, newMesh; Material[] oldMats, newMats;
        public void Init(SkinnedMeshRenderer smr, Mesh src, Material[] srcMats, Mesh hands, Material[] handMats, string json)
        {
            body = smr; oldMesh = src; newMesh = hands; oldMats = srcMats; newMats = handMats; var oldBind = src.bindposes;
            var info = JsonUtility.FromJson<Info>(json);
            if (info != null && info.poses != null) foreach (var p in info.poses) if (p != null && p.a != null && p.a.Length == N) poses[p.name] = p.a;
            poses.TryGetValue("relax", out relax);
            var bones = smr.bones; var bp = smr.sharedMesh.bindposes; var bn = System.Array.ConvertAll(bones, x => x != null ? Short(x.name) : "");
            Setup(L, "Left", bones, bn, bp, oldBind, info != null ? info.tipsL : null); Setup(R, "Right", bones, bn, bp, oldBind, info != null ? info.tipsR : null);
            Place(); Tips(true);
        }

        // 물건 쥐기(GripHand)가 쓰는 주인공 손끝 길이도 새 손에 맞춘다(끄면 옛 값)
        static readonly float[] oldTipsR = (float[])GripHand.HeroTipsR.Clone(), oldTipsL = (float[])GripHand.HeroTipsL.Clone();
        void Tips(bool on)
        {
            for (int f = 0; f < 5; f++)
            {
                GripHand.HeroTipsR[f] = on && R.ok ? R.tip[f].magnitude : oldTipsR[f];
                GripHand.HeroTipsL[f] = on && L.ok ? L.tip[f].magnitude : oldTipsL[f];
            }
        }

        void Setup(Hand H, string side, Transform[] bones, string[] bn, Matrix4x4[] bp, Matrix4x4[] oldBind, float[] tips)
        {
            int ih = System.Array.IndexOf(bn, side + "Hand"); if (ih < 0 || tips == null || tips.Length != 15) return;
            H.hand = bones[ih]; Matrix4x4 hb = bp[ih].inverse; Quaternion hr = Quaternion.Inverse(hb.rotation); Vector3 hp = hb.GetColumn(3);
            var J = new Vector3[5, 4];
            for (int f = 0; f < 5; f++)
            {
                int parent = ih;
                for (int k = 0; k < 3; k++)
                {
                    int i = System.Array.IndexOf(bn, side + "Hand" + Fingers[f] + (k + 1)); if (i < 0 || bones[i] == null) return;
                    int j = f * 3 + k; H.b[j] = bones[i]; var B = bp[i].inverse; J[f, k] = hr * ((Vector3)B.GetColumn(3) - hp);
                    H.q[j] = hr * B.rotation; H.qInv[j] = Quaternion.Inverse(H.q[j]);
                    H.bindLocal[j] = k == 0 ? H.q[j] : H.qInv[j - 1] * H.q[j];
                    H.oldPos[j] = bones[i].localPosition; H.localPos[j] = (bp[parent] * bp[i].inverse).GetColumn(3); H.moved[j] = bp[i] != oldBind[i] || bp[parent] != oldBind[parent];
                    H.cur[j] = H.bindLocal[j]; parent = i;
                }
            }
            // 손끝: 자료(손 뼈 기준 m, 손가락 5개)
            for (int f = 0; f < 5; f++) J[f, 3] = new Vector3(tips[f * 3], tips[f * 3 + 1], tips[f * 3 + 2]);
            for (int f = 0; f < 5; f++) H.tip[f] = H.qInv[f * 3 + 2] * (J[f, 3] - J[f, 2]);
            // 손 좌표: x 검지→새끼, y 손가락 쪽, n 손바닥 쪽
            Vector3 x = J[3, 0] - J[0, 0], y = J[1, 0].normalized; x = (x - y * Vector3.Dot(x, y)).normalized; Vector3 t = J[4, 3];
            Vector3 n = (t - x * Vector3.Dot(t, x) - y * Vector3.Dot(t, y)).normalized; Vector3 c0 = Vector3.Cross(y, n).normalized; x = c0 * Mathf.Sign(Vector3.Dot(c0, x));
            H.n = n; H.s = Mathf.Sign(Vector3.Dot(Vector3.Cross(y, x), n));
            for (int f = 0; f < 4; f++)
            {
                Vector3 c = Rot(n, H.s * Fan * (f - 1)) * y, a = Vector3.Cross(c, n).normalized;
                Vector3 d0 = (J[f, 1] - J[f, 0]).normalized, d1 = (J[f, 2] - J[f, 1]).normalized, d2 = (J[f, 3] - J[f, 2]).normalized;
                float r1 = Mathf.Asin(Mathf.Clamp(Vector3.Dot(d0, n), -1f, 1f)) * Mathf.Rad2Deg; Vector3 p = (d0 - n * Vector3.Dot(d0, n)).normalized; float al = Sang(c, p, n);
                Vector3 ar = Rot(n, al) * a; H.a[f] = a; H.ar[f] = ar; H.restInv[f] = Quaternion.Inverse(Rot(n, al) * Rot(a, r1)); H.r2[f] = Sang(d0, d1, ar); H.r3[f] = 0.6f * H.r2[f]; // 끝 마디의 쉬는 굽힘은 둘째 마디의 0.6배로 본다(손끝 점이 손톱 쪽으로 치우쳐 그대로 재면 −14°로 잘못 나온다)
            }
            {
                Vector3 d0 = (J[4, 1] - J[4, 0]).normalized, d1 = (J[4, 2] - J[4, 1]).normalized, d2 = (J[4, 3] - J[4, 2]).normalized;
                Vector3 v = 0.85f * x + 0.45f * n - 0.2f * y; v = (v - d1 * Vector3.Dot(v, d1)).normalized; H.h = Vector3.Cross(d1, v).normalized;
                H.d0 = d0; H.pal = Vector3.Cross(d0, n).normalized; H.tr1 = Sang(d0, d1, H.h); H.tr2 = 0.3f * H.tr1; H.sT = Mathf.Sign(Vector3.Dot(Vector3.Cross(d0, -x), n));
            }
            H.ok = true;
        }

        void Place()
        {
            foreach (var H in new[] { L, R })
            {
                if (!H.ok) continue;
                for (int j = 0; j < 15; j++) if (H.moved[j]) H.b[j].localPosition = H.localPos[j];
            }
        }

        /// <summary>새 손을 켜고 끈다(끄면 옛 메시 · 옛 뼈 자리 · 옛 손가락 코드). 시험의 전후 비교와 되돌리기용</summary>
        public void Use(bool on)
        {
            if (body == null || on == enabled) return;
            enabled = on; body.sharedMesh = on ? newMesh : oldMesh; Tips(on);
            var cur = body.sharedMaterials; if (cur.Length == (on ? oldMats : newMats).Length) body.sharedMaterials = on ? newMats : oldMats;
            if (!on) foreach (var H in new[] { L, R }) if (H.ok) for (int j = 0; j < 15; j++) if (H.moved[j]) H.b[j].localPosition = H.oldPos[j];
        }

        void LateUpdate()
        {
            Place();
            if (baseOff || relax == null) return;
            Set(L, relax, 1f); Set(R, relax, 1f);
        }

        public float[] Pose(string name) => poses.TryGetValue(name, out var p) ? p : null;

        /// <summary>두 자세를 섞어 dst에(각도 보간)</summary>
        public static void Mix(float[] dst, float[] a, float[] b, float t) { for (int i = 0; i < N; i++) dst[i] = Mathf.LerpUnclamped(a[i], b[i], t); }

        /// <summary>지금 손가락 위에 자세를 w만큼 덮는다</summary>
        public void Blend(bool right, float[] pose, float w)
        {
            if (pose == null || w < 0.001f) return;
            Set(right ? R : L, pose, Mathf.Clamp01(w));
        }
        /// <summary>자세 a→b를 t만큼 섞은 것을 w만큼 덮는다</summary>
        public void Blend(bool right, float[] a, float[] b, float t, float w)
        {
            if (a == null || b == null || w < 0.001f) return;
            Mix(tmp, a, b, t); Set(right ? R : L, tmp, Mathf.Clamp01(w));
        }

        void Set(Hand H, float[] P, float w)
        {
            if (!H.ok) return;
            for (int f = 0; f < 4; f++)
            {
                int o = f * 4, j = f * 3;
                Put(H, j, Rot(H.n, H.s * P[o + 3]) * Rot(H.a[f], P[o]) * H.restInv[f], w);
                Put(H, j + 1, Rot(H.ar[f], P[o + 1] - H.r2[f]), w);
                Put(H, j + 2, Rot(H.ar[f], P[o + 2] - H.r3[f]), w);
            }
            Put(H, 12, Rot(H.n, -H.sT * P[17]) * Rot(H.pal, P[16]) * Rot(H.d0, P[18] * H.sT), w);
            Put(H, 13, Rot(H.h, P[19] - H.tr1), w);
            Put(H, 14, Rot(H.h, P[20] - H.tr2), w);
        }

        static void Put(Hand H, int j, Quaternion d, float w)
        {
            Quaternion q = H.bindLocal[j] * (H.qInv[j] * d * H.q[j]);
            H.b[j].localRotation = w >= 0.999f ? q : Quaternion.Slerp(H.b[j].localRotation, q, w);
        }

        /// <summary>시험용 진단: 손 배율, 배율이 1이 아닌 마디, 부모가 다른 마디, 마디 자리 어긋남, 첫 마디의 옆 각(중지 기준)</summary>
        public string DebugInfo(bool right)
        {
            var H = right ? R : L; if (!H.ok) return "없음";
            var sb = new System.Text.StringBuilder(); Vector3 ls = H.hand.lossyScale; sb.Append($"배율 {ls.x:0.000}/{ls.y:0.000}/{ls.z:0.000}");
            float off = 0f; Quaternion hr = Quaternion.Inverse(H.hand.rotation); var p = new Vector3[4];
            for (int j = 0; j < 15; j++)
            {
                var b = H.b[j]; if ((b.localScale - Vector3.one).sqrMagnitude > 1e-6f) sb.Append($" {b.name} 배율 {b.localScale.x:0.00}/{b.localScale.y:0.00}/{b.localScale.z:0.00}");
                var want = j % 3 == 0 ? H.hand : H.b[j - 1]; if (b.parent != want) sb.Append($" {b.name} 부모 {(b.parent != null ? b.parent.name : "없음")}");
                off = Mathf.Max(off, (b.localPosition - H.localPos[j]).magnitude);
            }
            for (int f = 0; f < 4; f++) { Vector3 d = hr * (H.b[f * 3 + 1].position - H.b[f * 3].position); p[f] = (d - H.n * Vector3.Dot(d, H.n)).normalized; }
            sb.Append($" 자리 어긋남 {off * 1000f:0.0}mm 첫 마디 옆 각 {Sang(p[1], p[0], H.n) * H.s:0.0}/0/{Sang(p[1], p[2], H.n) * H.s:0.0}/{Sang(p[1], p[3], H.n) * H.s:0.0}");
            sb.Append($" 둘째 마디 옆 각");
            for (int f = 0; f < 4; f++) { Vector3 d = hr * (H.b[f * 3 + 2].position - H.b[f * 3 + 1].position); sb.Append($" {Mathf.Asin(Mathf.Clamp(Vector3.Dot(d.normalized, Rot(H.n, H.s * 90f) * p[1]), -1f, 1f)) * Mathf.Rad2Deg:0.0}"); }
            return sb.ToString();
        }
        /// <summary>손끝 자리(월드). finger: 0 검지 … 3 새끼, 4 엄지</summary>
        public Vector3 Tip(bool right, int finger) { var H = right ? R : L; return H.ok ? H.b[finger * 3 + 2].TransformPoint(H.tip[finger]) : Vector3.zero; }
        public Transform Bone(bool right, int finger, int seg) { var H = right ? R : L; return H.ok ? H.b[finger * 3 + seg] : null; }

        /// <summary>시험용: 지금 뼈 회전으로 잰 굽힘(도) — 네 손가락의 MCP · PIP · DIP(해부학 기준, 0 = 곧게 폄), 엄지 MCP · IP. 장치가 준 값을 되읽는 것이 아니라 뼈에서 잰다</summary>
        public void Measure(bool right, float[] outMcpPipDip, out float thumbMcp, out float thumbIp)
        {
            thumbMcp = thumbIp = 0f; var H = right ? R : L; if (!H.ok) return;
            Quaternion hr = Quaternion.Inverse(H.hand.rotation);
            for (int f = 0; f < 4; f++)
            {
                Vector3 d0 = hr * (H.b[f * 3 + 1].position - H.b[f * 3].position).normalized;
                outMcpPipDip[f * 3] = Mathf.Asin(Mathf.Clamp(Vector3.Dot(d0, H.n), -1f, 1f)) * Mathf.Rad2Deg;
                outMcpPipDip[f * 3 + 1] = H.r2[f] + Hinge(H, f * 3 + 1, H.ar[f]); outMcpPipDip[f * 3 + 2] = H.r3[f] + Hinge(H, f * 3 + 2, H.ar[f]);
            }
            thumbMcp = H.tr1 + Hinge(H, 13, H.h); thumbIp = H.tr2 + Hinge(H, 14, H.h);
        }
        /// <summary>마디 j가 바인드 모양에서 축 ax(손 좌표)로 돈 각(도)</summary>
        static float Hinge(Hand H, int j, Vector3 ax)
        {
            Quaternion d = H.q[j] * (Quaternion.Inverse(H.bindLocal[j]) * H.b[j].localRotation) * H.qInv[j];
            float a = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), ax), d.w) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(0f, a);
        }
        /// <summary>시험용: 이웃 손가락 끝 마디 관절 사이의 옆 간격(m, 검지–중지 · 중지–약지 · 약지–새끼)과 첫 마디 관절 사이 간격</summary>
        public void Spacing(bool right, float[] dip3, float[] mcp3)
        {
            var H = right ? R : L; if (!H.ok) return;
            Vector3 lat = (H.b[9].position - H.b[0].position).normalized;
            for (int f = 0; f < 3; f++) { dip3[f] = Mathf.Abs(Vector3.Dot(H.b[(f + 1) * 3 + 2].position - H.b[f * 3 + 2].position, lat)); mcp3[f] = Mathf.Abs(Vector3.Dot(H.b[(f + 1) * 3].position - H.b[f * 3].position, lat)); }
        }
    }
}

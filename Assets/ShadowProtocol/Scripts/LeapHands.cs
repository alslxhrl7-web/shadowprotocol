using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-30 주인공(ghost7) 양손을 Leap 손 v5c(Resources/LeapHands/Hand_R · Hand_L, Generic 리그, 뿌리 뼈 "Hand")로 바꾼다.
    /// 원본: Downloads/사람손_3D작업/GitHub손_Leap_2026-12-29(게임적용_안내.md, LeapHandMount.cs를 이 게임에 맞춰 고침).
    ///  - 몸 메시(HeroHands가 바꾼 SP_Hand_ghost7_body)는 실행 중 복사본에서 손 뼈 가중치 0.5를 넘는 삼각형만 뺀다(정점은 그대로 → HandClear 그대로).
    ///  - Leap 손은 ghost7 손목 뼈(RightHand · LeftHand)의 자식으로 붙인다. 축은 두 손의 관절 자리로 만든 손 좌표계로 맞추고, 중지 MCP(손가락 뿌리) 줄을 겹친다.
    ///  - 손가락은 HeroHandRig가 ghost7 뼈에 준 굽힘(MCP+PIP+DIP)을 손가락마다 재서, Leap 클립 Open → Fist 사이를 그만큼 섞는다(손가락별 따로).
    ///    그래서 서기 · 걷기 · 웅크림 · 주먹 · 칼 쥐기 같은 지금 손 자세 코드가 그대로 Leap 손을 움직인다.
    ///  - 교정 셰이프(corr_*)는 Blender 드라이버와 같은 규칙(굽힘/기준 각)^2, 눌림 셰이프 contact_Fist는 주먹에 가까울수록.
    /// 되돌리기: LeapHands.Off = true(시험용, 다음 프레임부터 옛 손) 또는 Resources/LeapHands 폴더를 지우면 이 장치는 아무것도 하지 않는다.
    /// </summary>
    public static class LeapHands
    {
        public static bool Off
        {
            get => off;
            set { off = value; foreach (var m in Object.FindObjectsByType<LeapHandMount>(FindObjectsInactive.Include, FindObjectsSortMode.None)) m.Use(!value); if (!value && Application.isPlaying) ApplyAll(); }
        }
        static bool off;
        /// <summary>피부색 곱하기(Leap 텍스처가 더 붉다: 중앙값 (213,142,116) → 게임 손 (188,140,118))</summary>
        public static Color SkinTint = new Color(0.883f, 0.986f, 1.017f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            ApplyAll();
        }
        static void OnScene(Scene s, LoadSceneMode m) => ApplyAll();

        static void ApplyAll()
        {
            if (off || Resources.Load<GameObject>("LeapHands/Hand_R") == null) return;
            foreach (var s in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s.sharedMesh == null) continue; string n = s.sharedMesh.name;
                if (n != "ghost7_body" && n != "SP_Hand_ghost7_body") continue;
                if (s.GetComponent<LeapHandMount>() == null) s.gameObject.AddComponent<LeapHandMount>();
            }
        }
    }

    /// <summary>몸 메시(ghost7_body) 오브젝트에 붙는다. 붙이기는 Start(HeroHands가 손 메시를 바꾼 뒤), 손가락은 LateUpdate(모든 자세 코드 뒤)</summary>
    [DefaultExecutionOrder(1000)]
    public class LeapHandMount : MonoBehaviour
    {
        /// <summary>Leap 손 배율(1 = 무기 접촉을 푼 크기). 손가락 길이만 ghost7에 맞추면 0.978</summary>
        public float scale = 1f;
        /// <summary>MCP 줄 맞춘 자리에서 손가락 쪽으로 더 옮길 거리(mm, 음수면 팔 쪽). 손목 이음새가 드러나면 줄인다</summary>
        public float alongMm = 0f;
        [Range(0.3f, 0.95f)] public float handWeightCut = 0.5f;
        /// <summary>마지막으로 붙인 결과(시험 기록용)</summary>
        public string Info { get; private set; } = "";

        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        // 교정 셰이프 기준 각(도): unity_rig_notes.json corr_ref_deg. 엄지 첫 마디(Thumb1)는 셰이프 없음
        static readonly float[] RefDeg = { 85, 95, 70, 85, 95, 70, 85, 95, 70, 85, 95, 70, 0, 55, 70 };

        class Side
        {
            public bool right, ok; public GameObject go; public Transform hand; public SkinnedMeshRenderer smr;
            public readonly Transform[] b = new Transform[15];
            public readonly Quaternion[] bind = new Quaternion[15], open = new Quaternion[15], fist = new Quaternion[15];
            public readonly Vector3[] ax = new Vector3[15]; public readonly int[] corr = new int[15];
            public Vector3 handPos; public Quaternion handRot; public int contactFist = -1;
            // 2027-01-01 장갑 v9 R3(Resources/LeapHands/Glove_R · Glove_L): 같은 뼈 16개에 붙인 두 번째 렌더러, 키는 손과 같은 이름
            public SkinnedMeshRenderer glove; public readonly int[] gcorr = new int[15]; public int gContactFist = -1;
            public readonly float[] curl = new float[5];
        }
        readonly Side L = new Side { right = false }, R = new Side { right = true };
        SkinnedMeshRenderer body; Mesh srcMesh, noHand; HeroHandRig rig; Animator an; Material skin;
        float[] fistSum; readonly float[] meas = new float[12];
        bool started, on = true;

        void Start()
        {
            started = true;
            body = GetComponent<SkinnedMeshRenderer>(); an = GetComponentInParent<Animator>();
            if (body == null || an == null || !an.isHuman) { Info = "사람 뼈대 없음"; enabled = false; return; }
            rig = HeroHands.Apply(an.gameObject);
            if (rig != null) { var f = rig.Pose("fist"); if (f != null) fistSum = new[] { f[0] + f[1] + f[2], f[4] + f[5] + f[6], f[8] + f[9] + f[10], f[12] + f[13] + f[14], f[19] + f[20] }; }
            skin = MakeSkin();
            var sb = new System.Text.StringBuilder();
            Mount(R, sb); Mount(L, sb);
            if (!R.ok && !L.ok) { Info = sb.ToString(); enabled = false; return; }
            srcMesh = body.sharedMesh; noHand = HideBakedHands(srcMesh, body.bones, R.ok, L.ok, handWeightCut, out int removed);
            body.sharedMesh = noHand;
            sb.Append($" 몸 메시 {srcMesh.name} 손 삼각형 뺌 {removed}");
            Info = sb.ToString();
            Debug.Log("[ShadowProtocol] Leap 손 붙임: " + Info);
            if (LeapHands.Off) Use(false);
        }

        /// <summary>켜고 끈다(끄면 몸 메시에 옛 손이 돌아오고 Leap 손은 숨는다). 시험의 전후 비교와 되돌리기용</summary>
        public void Use(bool v)
        {
            on = v;
            if (!started) return;
            foreach (var S in new[] { L, R }) if (S.go != null) S.go.SetActive(v && S.ok);
            if (body != null && srcMesh != null && noHand != null) body.sharedMesh = v ? noHand : srcMesh;
        }

        static Material MakeSkin()
        {
            var baseMat = Resources.Load<Material>("HeroHands/SP_HandSkin_ghost7");
            var dif = Resources.Load<Texture2D>("LeapHands/hand_diffuse_original"); var nrm = Resources.Load<Texture2D>("LeapHands/hand_normal");
            var m = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("HDRP/Lit"));
            m.name = "SP_LeapHandSkin";
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", dif);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", LeapHands.SkinTint);
            if (m.HasProperty("_NormalMap")) { m.SetTexture("_NormalMap", nrm); if (nrm != null) { m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); } else m.DisableKeyword("_NORMALMAP"); }
            // 게임 손의 마스크 맵은 UV가 달라 쓰지 않는다 → 부드러움은 값으로(피부: 덜 번들거리게)
            if (m.HasProperty("_MaskMap")) { m.SetTexture("_MaskMap", null); m.DisableKeyword("_MASKMAP"); }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.4f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        static Transform Find(Transform r, string n) { if (r.name == n) return r; foreach (Transform c in r) { var t = Find(c, n); if (t) return t; } return null; }
        static Transform FindHand(Transform r)
        {
            if (r.name == "Hand" && Find(r, "Index1") != null) return r;
            foreach (Transform c in r) { var t = FindHand(c); if (t) return t; }
            return null;
        }

        static AnimationClip Clip(AnimationClip[] all, string n)
        {
            foreach (var c in all) if (c != null && (c.name == n || c.name.EndsWith("|" + n))) return c;
            foreach (var c in all) if (c != null && c.name.EndsWith(n) && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        static Quaternion Frame(Vector3 wrist, Vector3 middle1, Vector3 index1, Vector3 pinky1)
        {
            Vector3 f = (middle1 - wrist).normalized;
            Vector3 t = Vector3.ProjectOnPlane(index1 - pinky1, f).normalized;
            return Quaternion.LookRotation(f, Vector3.Cross(f, t));
        }

        void Mount(Side S, System.Text.StringBuilder sb)
        {
            string path = S.right ? "LeapHands/Hand_R" : "LeapHands/Hand_L"; string tag = S.right ? "오른손" : "왼손";
            var prefab = Resources.Load<GameObject>(path); if (prefab == null) { sb.Append(tag + " 자료 없음 "); return; }
            Transform gW = an.GetBoneTransform(S.right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            Transform gM = an.GetBoneTransform(S.right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform gI = an.GetBoneTransform(S.right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform gP = an.GetBoneTransform(S.right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            if (gW == null || gM == null || gI == null || gP == null) { sb.Append(tag + " ghost7 손 뼈 없음 "); return; }

            var go = Instantiate(prefab); go.name = "LeapHand_" + (S.right ? "R" : "L"); S.go = go;
            foreach (var a in go.GetComponentsInChildren<Animator>(true)) a.enabled = false; // 클립은 직접 표본으로 뽑아 쓴다
            S.hand = FindHand(go.transform); S.smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (S.hand == null || S.smr == null) { sb.Append(tag + " Leap 뼈 · 메시 없음 "); Destroy(go); S.go = null; return; }
            for (int f = 0; f < 5; f++) for (int k = 0; k < 3; k++)
            {
                var t = Find(S.hand, Fingers[f] + (k + 1)); if (t == null) { sb.Append(tag + " " + Fingers[f] + (k + 1) + " 없음 "); Destroy(go); S.go = null; return; }
                int j = f * 3 + k; S.b[j] = t; S.bind[j] = t.localRotation;
            }
            S.handPos = S.hand.localPosition; S.handRot = S.hand.localRotation;

            // 클립 표본: Open · Fist 손가락 회전을 기억하고 바인드로 돌려 둔다(뿌리 · 손 뼈 · 셰이프도 원래대로)
            var clips = Resources.LoadAll<AnimationClip>(path); var cOpen = Clip(clips, "Open"); var cFist = Clip(clips, "Fist");
            Vector3 gp = go.transform.position; Quaternion gr = go.transform.rotation; Vector3 gs = go.transform.localScale;
            for (int j = 0; j < 15; j++) { S.open[j] = S.bind[j]; S.fist[j] = S.bind[j]; }
            if (cOpen != null) { cOpen.SampleAnimation(go, 0f); for (int j = 0; j < 15; j++) S.open[j] = S.b[j].localRotation; }
            if (cFist != null) { cFist.SampleAnimation(go, 0f); for (int j = 0; j < 15; j++) S.fist[j] = S.b[j].localRotation; }
            go.transform.SetPositionAndRotation(gp, gr); go.transform.localScale = gs;
            S.hand.localPosition = S.handPos; S.hand.localRotation = S.handRot;
            for (int j = 0; j < 15; j++) S.b[j].localRotation = S.bind[j];
            var mesh = S.smr.sharedMesh; for (int i = 0; i < mesh.blendShapeCount; i++) S.smr.SetBlendShapeWeight(i, 0f);
            for (int j = 0; j < 15; j++)
            {
                S.corr[j] = RefDeg[j] > 0f ? mesh.GetBlendShapeIndex("corr_" + S.b[j].name) : -1;
                (Quaternion.Inverse(S.bind[j]) * S.fist[j]).ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) { ang = 360f - ang; ax = -ax; }
                S.ax[j] = ang > 5f ? ax.normalized : Vector3.zero;
            }
            S.contactFist = mesh.GetBlendShapeIndex("contact_Fist");

            // 크기: 손뼈 → 중지 MCP가 49.3mm(Blender에서 잰 값)가 되게 단위만 맞춘 뒤 scale을 곱한다
            Transform lM = S.b[3], lI = S.b[0], lP = S.b[9];
            float d = Vector3.Distance(S.hand.position, lM.position); float unit = d > 1e-5f ? 0.0493f / d : 1f;
            if (Mathf.Abs(unit - 1f) < 0.05f) unit = 1f;
            go.transform.localScale = gs * (unit * scale);
            // 축 맞추기 → 중지 MCP 줄 겹치기 → 손목 뼈 자식
            Quaternion qG = Frame(gW.position, gM.position, gI.position, gP.position);
            Quaternion qL = Frame(S.hand.position, lM.position, lI.position, lP.position);
            go.transform.rotation = qG * Quaternion.Inverse(qL) * go.transform.rotation;
            Vector3 fdir = (gM.position - gW.position).normalized;
            float gWM = Vector3.Distance(gW.position, gM.position), lHM = Vector3.Distance(S.hand.position, lM.position);
            Vector3 target = gW.position + fdir * (gWM - lHM + alongMm * 0.001f);
            go.transform.position += target - S.hand.position;
            go.transform.SetParent(gW, true);

            // 그리기: 몸과 같은 층 · 그림자, 경계는 매 프레임(손이 크게 움직인다)
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = body.gameObject.layer;
            S.smr.renderingLayerMask = body.renderingLayerMask; S.smr.shadowCastingMode = body.shadowCastingMode; S.smr.updateWhenOffscreen = true;
            if (skin != null) { var ms = new Material[Mathf.Max(1, S.smr.sharedMaterials.Length)]; for (int i = 0; i < ms.Length; i++) ms[i] = skin; S.smr.sharedMaterials = ms; }
            MountGlove(S, sb);
            S.ok = true;
            sb.Append($"{tag} 단위 {unit:0.000} 배율 {scale:0.000} ghost7 손목→중지 MCP {gWM * 1000f:0.0}mm Leap 손뼈→중지 MCP {lHM * 1000f:0.0}mm 클립 Open {(cOpen != null ? cOpen.name : "없음")} Fist {(cFist != null ? cFist.name : "없음")} 셰이프 {mesh.blendShapeCount} | ");
        }

        /// <summary>2027-01-01 장갑: Glove_R/L FBX의 렌더러를 Leap 손 뼈(이름이 같음)에 다시 잇고 맨손 렌더러는 숨긴다. 장갑 자료가 없으면 맨손 그대로</summary>
        void MountGlove(Side S, System.Text.StringBuilder sb)
        {
            string side = S.right ? "R" : "L";
            var gp = Resources.Load<GameObject>("LeapHands/Glove_" + side); if (gp == null) { sb.Append("장갑 자료 없음 "); return; }
            var gi = Instantiate(gp); var gs = gi.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (gs == null) { Destroy(gi); sb.Append("장갑 메시 없음 "); return; }
            var map = new Dictionary<string, Transform>();
            foreach (var t in S.hand.GetComponentsInChildren<Transform>(true)) map[t.name] = t;
            var src = gs.bones; var nb = new Transform[src.Length];
            for (int i = 0; i < src.Length; i++)
                if (src[i] == null || !map.TryGetValue(src[i].name, out nb[i])) { Destroy(gi); sb.Append("장갑 뼈 " + (src[i] != null ? src[i].name : "?") + " 없음 "); return; }
            Transform root = gs.rootBone != null && map.ContainsKey(gs.rootBone.name) ? map[gs.rootBone.name] : S.hand;
            var st = S.smr.transform; gs.transform.SetParent(st.parent, false);
            gs.transform.localPosition = st.localPosition; gs.transform.localRotation = st.localRotation; gs.transform.localScale = st.localScale;
            gs.bones = nb; gs.rootBone = root; Destroy(gi);
            var gm = gs.sharedMesh; for (int i = 0; i < gm.blendShapeCount; i++) gs.SetBlendShapeWeight(i, 0f);
            for (int j = 0; j < 15; j++) S.gcorr[j] = S.corr[j] >= 0 ? gm.GetBlendShapeIndex("corr_" + S.b[j].name) : -1;
            S.gContactFist = gm.GetBlendShapeIndex("contact_Fist");
            gs.gameObject.layer = body.gameObject.layer; gs.renderingLayerMask = body.renderingLayerMask; gs.shadowCastingMode = body.shadowCastingMode; gs.updateWhenOffscreen = true;
            var mat = Resources.Load<Material>("LeapHands/SP_HeroGlove_Leap_" + side);
            if (mat != null) { var ms = new Material[Mathf.Max(1, gs.sharedMaterials.Length)]; for (int i = 0; i < ms.Length; i++) ms[i] = mat; gs.sharedMaterials = ms; }
            S.glove = gs; S.smr.enabled = false; // 장갑 낀 주인공: 맨손은 숨김(뼈 · 키 계산은 그대로)
            sb.Append($"장갑 {gs.name} 정점 {gm.vertexCount} 키 {gm.blendShapeCount} 재질 {(mat != null ? mat.name : "없음")} | ");
        }

        /// <summary>몸 메시 복사본에서 세 꼭짓점이 모두 손 뼈(RightHand* · LeftHand*) 가중치 cut을 넘는 삼각형만 뺀다. 이름은 그대로(이름으로 찾는 코드가 있다)</summary>
        static Mesh HideBakedHands(Mesh src, Transform[] bones, bool right, bool left, float cut, out int removed)
        {
            var isHand = new bool[bones.Length]; var isArm = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue; string n = bones[i].name; n = n.Substring(n.LastIndexOf(':') + 1);
                isHand[i] = (right && n.StartsWith("RightHand")) || (left && n.StartsWith("LeftHand"));
                isArm[i] = isHand[i] || (right && n.StartsWith("RightForeArm")) || (left && n.StartsWith("LeftForeArm"));
            }
            Mesh m = Object.Instantiate(src); m.name = src.name;
            var bw = src.boneWeights; var hw = new float[bw.Length]; var aw = new float[bw.Length];
            for (int v = 0; v < bw.Length; v++)
            {
                var w = bw[v]; float s = 0f, a = 0f;
                if (isHand[w.boneIndex0]) s += w.weight0; if (isHand[w.boneIndex1]) s += w.weight1;
                if (isHand[w.boneIndex2]) s += w.weight2; if (isHand[w.boneIndex3]) s += w.weight3;
                if (isArm[w.boneIndex0]) a += w.weight0; if (isArm[w.boneIndex1]) a += w.weight1;
                if (isArm[w.boneIndex2]) a += w.weight2; if (isArm[w.boneIndex3]) a += w.weight3;
                hw[v] = s; aw[v] = a;
            }
            // 2026-12-30 화면: 장갑(HeroHands가 덧붙인 마지막 하위 메시)의 손목 띠는 손 뼈 가중치가 0.5 아래라 남아, 톱니 모양 끝이 Leap 손목 위에 드러났다
            // → 장갑 하위 메시에서는 그쪽 손 · 아래팔 뼈에 조금이라도 붙은 삼각형을 모두 뺀다(몸 하위 메시는 그대로 0.5 규칙)
            int glove = src.name.StartsWith("SP_Hand_") ? src.subMeshCount - 1 : -1;
            removed = 0;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                var tri = src.GetTriangles(sm); var keep = new List<int>(tri.Length);
                for (int k = 0; k < tri.Length; k += 3)
                {
                    if (sm == glove && (aw[tri[k]] > 0.01f || aw[tri[k + 1]] > 0.01f || aw[tri[k + 2]] > 0.01f)) { removed++; continue; }
                    if (hw[tri[k]] > cut && hw[tri[k + 1]] > cut && hw[tri[k + 2]] > cut) { removed++; continue; }
                    keep.Add(tri[k]); keep.Add(tri[k + 1]); keep.Add(tri[k + 2]);
                }
                m.SetTriangles(keep, sm, false);
            }
            m.bounds = src.bounds;
            return m;
        }

        void LateUpdate()
        {
            if (!on || (!R.ok && !L.ok)) return;
            bool rigOn = rig != null && rig.Ready;
            if (rig != null && !rig.enabled) { foreach (var S in new[] { L, R }) if (S.go != null && S.go.activeSelf) S.go.SetActive(false); return; }
            foreach (var S in new[] { L, R }) if (S.ok && S.go != null && !S.go.activeSelf) S.go.SetActive(true);
            Drive(R, rigOn); Drive(L, rigOn);
        }

        void Drive(Side S, bool rigOn)
        {
            if (!S.ok) return;
            if (rigOn && fistSum != null)
            {
                rig.Measure(S.right, meas, out float tm, out float ti);
                for (int f = 0; f < 4; f++) S.curl[f] = Mathf.Clamp((meas[f * 3] + meas[f * 3 + 1] + meas[f * 3 + 2]) / Mathf.Max(1f, fistSum[f]), 0f, 1.08f);
                S.curl[4] = Mathf.Clamp((tm + ti) / Mathf.Max(1f, fistSum[4]), 0f, 1.08f);
            }
            else for (int f = 0; f < 5; f++) S.curl[f] = 0.3f;
            S.hand.localPosition = S.handPos; S.hand.localRotation = S.handRot;
            float avg = 0f;
            for (int f = 0; f < 5; f++)
            {
                float c = S.curl[f]; if (f < 4) avg += c * 0.25f;
                for (int k = 0; k < 3; k++) { int j = f * 3 + k; S.b[j].localRotation = Quaternion.SlerpUnclamped(S.open[j], S.fist[j], c); }
            }
            for (int j = 0; j < 15; j++)
            {
                if (S.corr[j] < 0 || S.ax[j] == Vector3.zero) continue;
                Quaternion d = Quaternion.Inverse(S.bind[j]) * S.b[j].localRotation;
                float flex = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), S.ax[j]), d.w) * Mathf.Rad2Deg; flex = Mathf.DeltaAngle(0f, flex);
                float t = Mathf.Max(flex, 0f) / RefDeg[j];
                S.smr.SetBlendShapeWeight(S.corr[j], Mathf.Min(t * t, 1.5f) * 100f);
            }
            if (S.contactFist >= 0) S.smr.SetBlendShapeWeight(S.contactFist, Mathf.Clamp01((avg - 0.75f) / 0.25f) * 100f);
            if (S.glove != null)
            {
                for (int j = 0; j < 15; j++) if (S.corr[j] >= 0 && S.gcorr[j] >= 0) S.glove.SetBlendShapeWeight(S.gcorr[j], S.smr.GetBlendShapeWeight(S.corr[j]));
                if (S.contactFist >= 0 && S.gContactFist >= 0) S.glove.SetBlendShapeWeight(S.gContactFist, S.smr.GetBlendShapeWeight(S.contactFist));
            }
        }

        /// <summary>시험용: 손가락별 굽힘 비율(0 = Open, 1 = Fist). finger 0 검지 … 3 새끼, 4 엄지</summary>
        public float Curl(bool right, int finger) => (right ? R : L).curl[finger];
        /// <summary>시험용: Leap 손 뼈(없으면 null)</summary>
        public Transform LeapBone(bool right, int finger, int seg) { var S = right ? R : L; return S.ok ? S.b[finger * 3 + seg] : null; }
    }
}

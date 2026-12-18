using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 장비(2026-12-16, 사용자 "무장 경비인데 손에 아무것도 없다"): 경비마다 오른손 진압봉, 허리 오른쪽 권총집+권총, 왼쪽 가슴 손전등(약한 스포트 조명)을 붙인다.
    /// - 씬·프리팹은 고치지 않는다: 씬이 열리면 스스로 모든 GuardAI에 이 컴포넌트를 붙인다(Resources/GuardGear 프리팹).
    /// - 자리: 모델 바인드 자세(SkinnedMeshRenderer.bindposes)에서 인물 축(오른쪽·위·앞)과 Blender에서 잰 치수(m)로 뼈 기준 자리를 정한다.
    ///   권총집은 골반(Hips), 손전등은 가슴(Spine2), 진압봉은 오른손.
    /// - 손: 오른손 손가락을 근육 축(HumanPoseHandler로 잰 0점·축)으로 쥔 각도로 덮어쓴다(절차 자세·해부학 지킴이 뒤, 실행 순서 960).
    ///   쥐는 정도는 시작할 때 손가락 마디가 그리는 원의 반지름이 "봉 반지름 + 손가락 반 두께"가 되게 찾고, 봉은 그 원의 가운데·축에 둔다.
    /// - 손전등 빛: 그림자 없음, 범위 8m, 35°, 경비가 기절·죽으면 끈다(렌즈 발광도 끔).
    /// </summary>
    [DefaultExecutionOrder(960)]
    public class GuardGear : MonoBehaviour
    {
        // ---------------- 조절값 ----------------
        public static float LightCandela = 400f;   // 1차 110cd: 천장등 아래에서 빛 켬/끔 사진이 같았다
        public static float LightRange = 8f;
        public static float LightAngle = 40f;   // 2차: 웅덩이를 조금 넓게(35 → 40)
        public static float LightPitchDown = 18f;  // 1차 7°: 가슴 높이에서 바닥 닿는 곳이 약 12m(범위 8m 밖) → 18°면 약 4.5m
        public static Color LightColor = new Color(1f, 0.95f, 0.86f);
        public static float LightVolumetric = 0.08f; // 1차 0.25: 렌즈 둘레가 뿌연 흰 공처럼 보였다
        // 봉 끝 방향: 아래팔 선에서 앞으로 벌린 각(도). 55 = 팔을 내렸을 때 수평 아래 35°
        public static float BatonForwardAngle = 40f;
        public static float BatonOutward = 0.1f;  // 1차 0.12 → 2차 0.35(봉이 허벅지 앞을 가로질렀다) → 3차 0.1: 팔 벌림 8°·밀기 3.5cm와 함께 걷기 한 주기 측정으로 고름
        // 봉을 끝 쪽으로 밀어 손이 손잡이 끝(버트) 가까이를 쥐게 하는 거리(m). 3차: 걸을 때 버트가 허벅지에 닿았다
        public static float BatonSlide = 0.035f;
        // 봉 든 오른팔을 몸 바깥으로 벌리는 각(°). 3차 측정: 걸을 때 팔이 뒤로 가면 손(버트 쪽)이 허벅지 살에 1.4cm 묻혔다 — 봉 각도·바깥 비율로는 안 풀려 팔을 벌린다
        public static float ArmOut = 8f;
        // 쓰러질 때 봉이 바닥까지 떨어지는 시간(초)
        public static float DropTime = 0.45f;
        const float BatonGripRadius = 0.0170f;   // Blender 진압봉 고무 손잡이 반지름(m)
        const float FingerHalfThick = 0.0105f;   // 장갑 낀 손가락 반 두께(m): 마디 뼈 중심 원 반지름 = 봉 반지름 + 이것

        // 엄지 마디 1·2·3 쥔 값(근육값) — 경비 주먹(CharacterProceduralPose.guardThumbFist)보다 조금 덜
        static readonly Vector3 ThumbGrip = new Vector3(-0.15f, -0.5f, -0.5f);
        // 네 손가락 마디 1·2·3 기준 쥔 값(경비 주먹과 같은 비율) × 찾은 배율 k
        static readonly Vector3 FingerFist = new Vector3(-0.9f, -0.95f, -0.75f);

        // ---------------- 모델별 치수(Blender, 앞 = -Y, 위 = +Z, 인물 오른쪽 = -X) ----------------
        struct Dims
        {
            public Vector3 hips, spine2;          // 뼈 머리 위치
            public Vector3 holster;               // 권총집 원점(벨트 고리 안쪽 면)
            public Vector3 flashlight;            // 손전등 원점(끈 뒷면)
        }
        static readonly Dims Heavy = new Dims
        {
            hips = new Vector3(0.004f, 0.012f, 1.063f), spine2 = new Vector3(0.004f, 0.012f, 1.497f),
            holster = new Vector3(-0.268f, 0.015f, 1.093f),
            flashlight = new Vector3(0.100f, -0.186f, 1.462f),
        };
        static readonly Dims Super = new Dims
        {
            hips = new Vector3(0.004f, 0.018f, 0.988f), spine2 = new Vector3(0.004f, 0.053f, 1.342f),
            holster = new Vector3(-0.256f, 0.012f, 1.018f),
            flashlight = new Vector3(0.100f, -0.133f, 1.312f),
        };

        // ---------------- 붙이기 ----------------
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachAll();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => AttachAll();

        /// <summary>씬의 모든 경비(꺼진 것 포함)에 장비를 단다. 이미 있으면 건너뛴다.</summary>
        public static void AttachAll()
        {
            foreach (var g in Object.FindObjectsByType<GuardAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                { if (g != null && g.GetComponent<GuardGear>() == null) g.gameObject.AddComponent<GuardGear>(); if (g != null && g.GetComponent<GuardPistol>() == null) g.gameObject.AddComponent<GuardPistol>(); if (g != null && g.GetComponent<GuardBatonSwing>() == null) g.gameObject.AddComponent<GuardBatonSwing>(); }
        }

        static GameObject pBaton, pHolster, pLight; static bool loaded, warned;
        static void Load()
        {
            if (loaded) return; loaded = true;
            pBaton = Resources.Load<GameObject>("GuardGear/SP_GuardBaton");
            pHolster = Resources.Load<GameObject>("GuardGear/SP_GuardHolster");
            pLight = Resources.Load<GameObject>("GuardGear/SP_GuardFlashlight");
        }

        // ---------------- 인스턴스 ----------------
        GuardAI guard; Animator anim; SkinnedMeshRenderer smr;
        [System.NonSerialized] public GameObject baton, holster, flashlight;
        [System.NonSerialized] public Light beam;
        [System.NonSerialized] public string Info = "";
        Renderer[] lightRenderers; MaterialPropertyBlock mpb; Color emisOn; bool lit = true;

        class Joint { public Transform bone; public Quaternion zero, grip; public Vector3 axis; public float aPos, aNeg; }
        readonly List<Joint> grip = new List<Joint>();
        float worldScale = 1f;
        [System.NonSerialized] public float GripK, GripRadius;
        Transform hand, lowerArm; Vector3 batonAxisLocal, batonGripLocal; float appliedSlide = -1f; Transform upperArm; bool dropped, settled; float dropT, dropAge; Mesh settleMesh; Vector3 dropFromP, dropToP; Quaternion dropFromR, dropToR; float carryW = 1f; GuardCombat combat;

        void Start()
        {
            guard = GetComponent<GuardAI>();
            anim = GetComponentInChildren<Animator>(true);
            smr = FindBodyRenderer();
            Load();
            if (pBaton == null || pHolster == null || pLight == null)
            {
                if (!warned) { warned = true; Debug.LogWarning("[ShadowProtocol] 경비 장비 프리팹 없음(Resources/GuardGear) — 메뉴 ShadowProtocol/Characters/Build Guard Gear"); }
                enabled = false; return;
            }
            if (anim == null || smr == null) { Info = "뼈대·스킨 없음"; enabled = false; return; }
            var bones = smr.bones; var bp = smr.sharedMesh.bindposes;
            int iHips = Idx(bones, "Hips"), iSp2 = Idx(bones, "Spine2"), iRH = Idx(bones, "RightHand"), iLH = Idx(bones, "LeftHand"), iHead = Idx(bones, "Head");
            if (iHips < 0 || iSp2 < 0 || iRH < 0 || iLH < 0 || iHead < 0) { Info = "뼈 이름 못 찾음"; enabled = false; return; }
            Matrix4x4 B(int i) => smr.transform.localToWorldMatrix * bp[i].inverse;
            Vector3 P(int i) => B(i).GetColumn(3);
            bool sup = (smr.sharedMesh.name + anim.name + (anim.avatar != null ? anim.avatar.name : "")).ToLowerInvariant().Contains("supervisor");
            var d = sup ? Super : Heavy;
            Vector3 R = (P(iRH) - P(iLH)).normalized;
            Vector3 U = Vector3.ProjectOnPlane(P(iHead) - P(iHips), R).normalized;
            Vector3 F = Vector3.Cross(R, U);
            float s = Vector3.Distance(P(iSp2), P(iHips)) / Vector3.Distance(d.spine2, d.hips);
            worldScale = s;
            Vector3 hipsW = P(iHips);
            Vector3 W(Vector3 b) => hipsW + s * (R * -(b.x - d.hips.x) + U * (b.z - d.hips.z) + F * -(b.y - d.hips.y));
            Quaternion rot = Quaternion.LookRotation(F, U);

            int layer = gameObject.layer; uint rl = smr.renderingLayerMask;
            holster = Place(pHolster, bones[iHips], B(iHips), W(d.holster), rot, s, layer, rl);
            flashlight = Place(pLight, bones[iSp2], B(iSp2), W(d.flashlight), rot, s, layer, rl);
            MakeBeam(flashlight.transform);

            // 진압봉: 오른손 쥔 자세를 재고 그 자세의 손 기준 자리에 둔다
            hand = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : bones[iRH];
            lowerArm = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
            upperArm = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
            combat = GetComponent<GuardCombat>();
            if (anim.isHuman && MeasureGrip(hand, out Vector3 cLocal, out Vector3 aLocal))
            {
                baton = Instantiate(pBaton, hand, false);
                baton.name = "GuardGear_Baton";
                baton.transform.localPosition = cLocal;
                // 프리팹 앞(-Z)이 봉 끝. 손 축(aLocal, 검지 쪽)으로 돌린다
                baton.transform.localRotation = Quaternion.FromToRotation(Vector3.back, aLocal);
                batonAxisLocal = hand.InverseTransformDirection(hand.rotation * aLocal).normalized;
                batonGripLocal = baton.transform.localPosition;
                ApplySlide();
                baton.transform.localScale = Vector3.one * s / Mathf.Max(1e-4f, hand.lossyScale.x);
                SetupRenderers(baton, layer, rl);
            }
            else Info += "봉: 손 근육 측정 실패 ";
            mpb = new MaterialPropertyBlock();
            Info += $"{(sup ? "감독관" : "경비")} 배율 {s:0.000} 쥠 k {GripK:0.00} 원 반지름 {GripRadius * 100f:0.0}cm";
        }

        SkinnedMeshRenderer FindBodyRenderer()
        {
            SkinnedMeshRenderer best = null;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.sharedMesh != null && (best == null || r.bones.Length > best.bones.Length)) best = r;
            return best;
        }

        static int Idx(Transform[] bones, string n)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == n) return i;
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name.EndsWith(n)) return i;
            return -1;
        }

        static GameObject Place(GameObject prefab, Transform bone, Matrix4x4 boneBind, Vector3 pos, Quaternion rot, float s, int layer, uint rl)
        {
            var go = Instantiate(prefab, bone, false);
            go.name = "GuardGear_" + prefab.name.Replace("SP_Guard", "");
            Matrix4x4 L = boneBind.inverse * Matrix4x4.TRS(pos, rot, Vector3.one * s);
            go.transform.localPosition = L.GetColumn(3);
            go.transform.localRotation = L.rotation;
            go.transform.localScale = L.lossyScale;
            SetupRenderers(go, layer, rl);
            return go;
        }

        static void SetupRenderers(GameObject go, int layer, uint rl)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.renderingLayerMask = rl; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
        }

        void MakeBeam(Transform fl)
        {
            var go = new GameObject("GuardGear_Beam");
            go.transform.SetParent(fl, false);
            // 렌즈(Blender 0, -0.0566, 0.047 → 프리팹 0, 0.047, 0.0566) 바로 앞
            go.transform.localPosition = new Vector3(0f, 0.047f, 0.064f);
            go.transform.localRotation = Quaternion.Euler(LightPitchDown, 0f, 0f);
            beam = go.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.spotAngle = LightAngle;
            beam.innerSpotAngle = LightAngle * 0.45f;
            beam.range = LightRange;
            beam.color = LightColor;
            beam.shadows = LightShadows.None;
            beam.lightmapBakeType = LightmapBakeType.Realtime;
            beam.renderMode = LightRenderMode.ForcePixel;
            beam.enableSpotReflector = false;
            beam.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            beam.intensity = LightCandela;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = LightVolumetric > 0f;
            hd.volumetricDimmer = LightVolumetric;
            lightRenderers = fl.GetComponentsInChildren<Renderer>(true);
            if (lightRenderers.Length > 0 && lightRenderers[0].sharedMaterial != null && lightRenderers[0].sharedMaterial.HasProperty("_EmissiveColor"))
                emisOn = lightRenderers[0].sharedMaterial.GetColor("_EmissiveColor");
        }

        // ---------------- 손 쥐기 ----------------
        static readonly string[] Fn = { "Thumb", "Index", "Middle", "Ring", "Little" };

        bool MeasureGrip(Transform hand, out Vector3 cLocal, out Vector3 aLocal)
        {
            cLocal = Vector3.zero; aLocal = Vector3.forward;
            if (anim.avatar == null || !anim.avatar.isHuman || hand == null) return false;
            var root = anim.transform;
            var all = root.GetComponentsInChildren<Transform>(true);
            var sp = new Vector3[all.Length]; var sr = new Quaternion[all.Length]; var ss = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++) { sp[i] = all[i].localPosition; sr[i] = all[i].localRotation; ss[i] = all[i].localScale; }
            HumanPoseHandler h = null;
            var joints = new Joint[5, 3];
            bool ok = true;
            try
            {
                h = new HumanPoseHandler(anim.avatar, root);
                var hp = new HumanPose(); h.GetHumanPose(ref hp);
                var zeroM = new float[hp.muscles.Length];
                for (int f = 0; f < 5; f++)
                    for (int sg = 0; sg < 3; sg++)
                    {
                        string name = $"Right {Fn[f]} {sg + 1} Stretched";
                        int mi = System.Array.IndexOf(HumanTrait.MuscleName, name);
                        if (mi < 0) { ok = false; continue; }
                        var bone = anim.GetBoneTransform((HumanBodyBones)HumanTrait.BoneFromMuscle(mi));
                        if (bone == null) { ok = false; continue; }
                        hp.muscles = (float[])zeroM.Clone(); h.SetHumanPose(ref hp);
                        Quaternion z = bone.localRotation;
                        hp.muscles[mi] = 1f; h.SetHumanPose(ref hp);
                        Quaternion pos = Quaternion.Inverse(z) * bone.localRotation;
                        hp.muscles[mi] = -1f; h.SetHumanPose(ref hp);
                        Quaternion neg = Quaternion.Inverse(z) * bone.localRotation;
                        pos.ToAngleAxis(out float aP, out Vector3 axis);
                        if (aP > 180f) { aP = 360f - aP; axis = -axis; }
                        neg.ToAngleAxis(out float aN0, out Vector3 axN);
                        if (aN0 > 180f) { aN0 = 360f - aN0; axN = -axN; }
                        float aN = Vector3.Dot(axN, axis) < 0f ? -aN0 : aN0; // −1 쪽 각(보통 음수)
                        if (aN > -0.5f) aN = -aP;
                        joints[f, sg] = new Joint { bone = bone, zero = z, axis = axis.normalized, aPos = aP, aNeg = aN };
                    }
                if (ok)
                {
                    // 마디 원 반지름이 봉 반지름 + 손가락 반 두께가 되는 배율 k 찾기
                    float target = (BatonGripRadius + FingerHalfThick) * worldScale;
                    float bestK = 0.8f, bestErr = float.MaxValue;
                    for (float k = 0.35f; k <= 1.101f; k += 0.025f)
                    {
                        PoseGrip(joints, k);
                        if (!Circle(hand, joints, out _, out _, out float r)) continue;
                        float e = Mathf.Abs(r - target);
                        if (e < bestErr) { bestErr = e; bestK = k; }
                    }
                    GripK = bestK;
                    PoseGrip(joints, bestK);
                    ok = Circle(hand, joints, out cLocal, out aLocal, out float rr);
                    GripRadius = rr / Mathf.Max(1e-4f, worldScale);
                    // 손 회전 기준(미터) → 손 로컬(뼈 배율 반영)
                    cLocal = hand.InverseTransformVector(hand.rotation * cLocal);
                    grip.Clear();
                    for (int f = 0; f < 5; f++) for (int sg = 0; sg < 3; sg++) { var j = joints[f, sg]; j.grip = j.bone.localRotation; grip.Add(j); }
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[ShadowProtocol] 경비 손 근육 측정 실패: " + ex.Message); ok = false; }
            finally
            {
                if (h != null) h.Dispose();
                for (int i = 0; i < all.Length; i++) { all[i].localPosition = sp[i]; all[i].localRotation = sr[i]; all[i].localScale = ss[i]; }
            }
            return ok;
        }

        static void PoseGrip(Joint[,] joints, float k)
        {
            for (int f = 0; f < 5; f++)
                for (int sg = 0; sg < 3; sg++)
                {
                    var j = joints[f, sg]; if (j == null) continue;
                    float v = f == 0 ? ThumbGrip[sg] : Mathf.Clamp(FingerFist[sg] * k, -0.98f, 0.98f);
                    float ang = v >= 0f ? v * j.aPos : -v * j.aNeg;
                    j.bone.localRotation = j.zero * Quaternion.AngleAxis(ang, j.axis);
                }
        }

        /// <summary>검지·중지·약지의 마디(뿌리·가운데·끝마디·손끝)가 그리는 원: 가운데·봉 축(검지 쪽)·반지름 — 손 회전 기준 월드 길이(m)</summary>
        static Vector3 HL(Transform hand, Vector3 p) => Quaternion.Inverse(hand.rotation) * (p - hand.position);

        static bool Circle(Transform hand, Joint[,] joints, out Vector3 c, out Vector3 axis, out float r)
        {
            c = Vector3.zero; axis = Vector3.zero; r = 0f; int n = 0;
            for (int f = 1; f <= 3; f++)
            {
                Vector3 p1 = HL(hand, joints[f, 0].bone.position);
                Vector3 p2 = HL(hand, joints[f, 1].bone.position);
                Vector3 p3 = HL(hand, joints[f, 2].bone.position);
                Vector3 tip = p3 + (p3 - p2) * 0.9f;
                if (!Circumcenter(p1, p2, tip, out Vector3 cc, out Vector3 nn)) continue;
                c += cc; r += Vector3.Distance(cc, p1);
                axis += nn; n++;
            }
            if (n == 0) return false;
            c /= n; r /= n;
            Vector3 side = HL(hand, joints[1, 0].bone.position) - HL(hand, joints[4, 0].bone.position); // 새끼 → 검지
            axis = axis.normalized;
            if (Vector3.Dot(axis, side) < 0f) axis = -axis;
            return axis.sqrMagnitude > 0.5f;
        }

        static bool Circumcenter(Vector3 a, Vector3 b, Vector3 c, out Vector3 center, out Vector3 normal)
        {
            Vector3 ab = b - a, ac = c - a, n = Vector3.Cross(ab, ac);
            float d = 2f * n.sqrMagnitude;
            center = a; normal = Vector3.up;
            if (d < 1e-14f) return false;
            center = a + (Vector3.Cross(n, ab) * ac.sqrMagnitude + Vector3.Cross(ac, n) * ab.sqrMagnitude) / d;
            normal = n.normalized;
            return true;
        }

        // ---------------- 봉 드는 손목 ----------------
        // 1차 사진: 경비 대기 동작은 손등이 앞을 봐서, 주먹 축(=봉)이 몸 앞을 가로질러 왼손 쪽으로 누웠다.
        // → 봉 끝이 "아래팔 선에서 앞으로 BatonForwardAngle°, 살짝 바깥"을 보게 손을 돌린다. 비틀기의 절반은 아래팔(엎침·뒤침),
        //   나머지 비틀기와 꺾임은 손목이 받는다(한 관절에 90° 비틀림이 몰리지 않게). 싸우는 중·기절하면 풀어 주먹 그대로.
        /// <summary>봉 끝 방향: 아래팔 선 f에서 앞(fwd)으로 angle°, 바깥(right)으로 outward 비율. 시험 도구가 후보값을 견줄 때도 쓴다</summary>
        public static Vector3 BatonWant(Vector3 f, Vector3 fwd, Vector3 right, float angle, float outward)
        {
            Vector3 fp = Vector3.ProjectOnPlane(fwd, f).normalized, rp = Vector3.ProjectOnPlane(right, f).normalized;
            float th = angle * Mathf.Deg2Rad;
            return (f * Mathf.Cos(th) + fp * Mathf.Sin(th) + rp * outward).normalized;
        }
        void ApplySlide()
        {
            if (baton == null || hand == null) return;
            appliedSlide = BatonSlide;
            baton.transform.localPosition = batonGripLocal + hand.InverseTransformVector(hand.rotation * batonAxisLocal) * (BatonSlide * worldScale);
        }
        /// <summary>기절·죽음: 봉을 손에서 떼어 경비 뿌리 아래로 옮기고, 손 밑 바닥까지 떨어져 눕는 자리를 정한다(물리 없이 정해진 곡선 — 쓰러지는 몸·플레이어와 부딪히지 않는다).</summary>
        void DropBaton()
        {
            dropped = true; dropT = 0f;
            var bt = baton.transform;
            bt.SetParent(transform, true);
            dropFromP = bt.position; dropFromR = bt.rotation;
            float sc = Mathf.Max(1e-4f, worldScale);
            Vector3 up = Vector3.up, start = bt.position + up * 0.3f * sc;
            float groundY = transform.position.y; Vector3 n = up; float best = float.MaxValue;
            foreach (var h in Physics.RaycastAll(start, Vector3.down, 4f * sc, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform) || (h.rigidbody != null && !h.rigidbody.isKinematic) || h.collider.GetComponentInParent<CharacterController>() != null) continue;
                if (h.distance < best) { best = h.distance; groundY = h.point.y; n = h.normal; }
            }
            // 봉 축(끝 = -Z)을 바닥에 눕힌다. 축이 거의 수직이면 경비 오른쪽으로
            Vector3 tipDir = -bt.forward, flat = Vector3.ProjectOnPlane(tipDir, n);
            if (flat.sqrMagnitude < 0.04f) flat = Vector3.ProjectOnPlane(transform.right, n);
            flat.Normalize();
            // 봉 가운데(원점에서 끝 쪽 0.21m)가 손 바로 밑에 오도록
            Vector3 below = new Vector3(dropFromP.x, groundY, dropFromP.z) + Vector3.ProjectOnPlane(transform.right, n).normalized * 0.06f * sc;
            dropToR = Quaternion.AngleAxis(Random.Range(-25f, 25f), n) * Quaternion.LookRotation(-flat, n);
            // 회전 뒤 가운데가 같은 자리에 오도록 다시 맞춘다
            Vector3 mid = below + n * 0.019f * sc;
            dropToP = mid - (dropToR * Vector3.back) * 0.21f * sc;
        }
        void FallBaton()
        {
            if (baton == null) return;
            dropAge += Time.deltaTime;
            // 몸이 다 쓰러진 뒤(1.6초) 한 번: 봉이 몸 밑에 깔렸으면 몸에서 먼 쪽 바닥으로 밀어낸다
            if (!settled && dropT >= 1f && dropAge > 1.6f) { settled = true; SettleBaton(); }
            if (dropT >= 1f) return;
            dropT = Mathf.Min(1f, dropT + Time.deltaTime / Mathf.Max(0.05f, DropTime));
            float t = dropT * dropT; // 떨어질수록 빨라진다
            var bt = baton.transform;
            bt.SetPositionAndRotation(Vector3.Lerp(dropFromP, dropToP, t), Quaternion.Slerp(dropFromR, dropToR, Mathf.SmoothStep(0f, 1f, dropT)));
        }
        /// <summary>몸 스킨 메시를 한 번 구워, 봉(반지름 + 2cm)과 겹치는 몸 정점이 없을 때까지 봉을 바닥을 따라 몸 반대쪽으로 3cm씩 옮긴다(최대 60cm). 결과 거리는 SettleInfo에.</summary>
        void SettleBaton()
        {
            if (smr == null) return;
            if (settleMesh == null) settleMesh = new Mesh();
            smr.BakeMesh(settleMesh, false);
            var v = settleMesh.vertices;
            var M = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]);
            var bt = baton.transform;
            float sc = Mathf.Max(1e-4f, worldScale), clear = 0.035f * sc;
            Vector3 Butt() => bt.TransformPoint(0f, 0f, 0.09f);
            Vector3 Tip() => bt.TransformPoint(0f, 0f, -0.51f);
            float Gap()
            {
                Vector3 a = Butt(), ab = Tip() - a; float L2 = Mathf.Max(ab.sqrMagnitude, 1e-9f), m = float.MaxValue;
                foreach (var p in v) { float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / L2); float d = (a + ab * t - p).sqrMagnitude; if (d < m) m = d; }
                return Mathf.Sqrt(m);
            }
            float g0 = Gap(), g = g0; int steps = 0;
            if (g < clear)
            {
                // 몸 정점 중 봉 가까이(25cm 안) 있는 것들의 가운데에서 봉 가운데로 향하는 바닥 방향
                Vector3 mid = (Butt() + Tip()) * 0.5f, near = Vector3.zero; int cnt = 0;
                foreach (var p in v) if ((p - mid).sqrMagnitude < 0.0625f * sc * sc) { near += p; cnt++; }
                Vector3 away = cnt > 0 ? mid - near / cnt : mid - transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 1e-6f) away = transform.right;
                away.Normalize();
                while (g < clear && steps < 20) { bt.position += away * 0.03f * sc; steps++; g = Gap(); }
            }
            SettleInfo = $"몸과 간격 {g0 / sc * 100f:0.0}cm → {g / sc * 100f:0.0}cm (옮김 {steps * 3}cm)";
        }
        public string SettleInfo = "";
        public bool BatonDropped => dropped;
        public Transform Hand => hand;
        public Transform LowerArm => lowerArm;

        void CarryBaton(bool down)
        {
            if (hand == null || lowerArm == null) return;
            bool fight = combat != null && combat.Engaged;
            carryW = Mathf.MoveTowards(carryW, down || fight ? 0f : 1f, Time.deltaTime * 3f);
            if (carryW < 0.001f) return;
            float w = Mathf.SmoothStep(0f, 1f, carryW);
            if (upperArm != null && ArmOut != 0f)
            {
                Vector3 arm = hand.position - upperArm.position, ax = Vector3.Cross(arm, transform.right);
                if (ax.sqrMagnitude > 1e-8f) upperArm.rotation = Quaternion.AngleAxis(ArmOut * w, ax.normalized) * upperArm.rotation;
            }
            Vector3 f = hand.position - lowerArm.position;
            if (f.sqrMagnitude < 1e-6f) return;
            f.Normalize();
            Vector3 fp = Vector3.ProjectOnPlane(transform.forward, f), rp = Vector3.ProjectOnPlane(transform.right, f);
            if (fp.sqrMagnitude < 1e-4f) return;
            Vector3 want = BatonWant(f, transform.forward, transform.right, BatonForwardAngle, BatonOutward);
            Vector3 a = hand.TransformDirection(batonAxisLocal).normalized;
            float tw = Vector3.SignedAngle(Vector3.ProjectOnPlane(a, f), Vector3.ProjectOnPlane(want, f), f);
            lowerArm.rotation = Quaternion.AngleAxis(tw * 0.5f * w, f) * lowerArm.rotation;
            a = hand.TransformDirection(batonAxisLocal).normalized;
            hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, want), w) * hand.rotation;
        }

        // ---------------- 매 프레임 ----------------
        void LateUpdate()
        {
            bool down = guard != null && guard.IsKnockedOut;
            if (baton != null && !Mathf.Approximately(appliedSlide, BatonSlide)) ApplySlide();
            if (down && baton != null && !dropped) DropBaton();
            if (dropped) FallBaton();
            else if (baton != null && baton.activeInHierarchy) CarryBaton(down);
            // 오른손 손가락을 봉을 쥔 각도로(애니메이션·절차 자세가 정한 손가락 위에 덮어쓴다). 봉을 놓친 뒤에는 덮어쓰지 않는다
            if (baton != null && baton.activeInHierarchy && !dropped)
                foreach (var j in grip) j.bone.localRotation = j.grip;
            bool on = !down && flashlight != null && flashlight.activeInHierarchy;
            if (on != lit)
            {
                lit = on;
                if (beam != null) beam.enabled = on;
                if (lightRenderers != null)
                    foreach (var r in lightRenderers)
                    {
                        if (r == null) continue;
                        r.GetPropertyBlock(mpb);
                        if (on) mpb.Clear(); else mpb.SetColor("_EmissiveColor", Color.black);
                        r.SetPropertyBlock(mpb);
                    }
            }
        }
    }
}

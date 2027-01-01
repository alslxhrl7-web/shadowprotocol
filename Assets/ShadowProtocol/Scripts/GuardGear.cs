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
        const float BatonLength = 0.88f; // 허리에 꽂았을 때 끝이 무릎 위에서 끝나게
        // 봉 든 오른팔을 몸 바깥으로 벌리는 각(°). 3차 측정: 걸을 때 팔이 뒤로 가면 손(버트 쪽)이 허벅지 살에 1.4cm 묻혔다 — 봉 각도·바깥 비율로는 안 풀려 팔을 벌린다
        public static float ArmOut = 8f;
        // 2026-12-29 사용자 "경비 손 고치고"(실행판 12-29 12:42 사진 7_2 · 13_2 · 13_3): 싸우는 중에는 봉 방향 맞추기(TurnBaton)를 껐다 —
        // 기록(ArmJitterProbe, 960 앞뒤): 순찰 중엔 손을 평균 43~47도 돌리는데 전투 Idle · HitReact · Attack에선 0.0~0.3도.
        // 그래서 봉이 주먹 클립 축 그대로 몸 앞을 가로질러 왼손 끝에 걸리거나(서기), 걸을 때 몸 뒤 · 허벅지 속으로 숨었다(걷기).
        // → 싸우는 중에도 맞춘다. 방향은 「봉 끝이 몸 앞 · CombatTipUp도 위 · 조금 바깥」, 아래팔과의 각은 CombatWristMin~Max 안,
        //   손목 세 축은 사람 한계(ArmJoints) 안으로 묶는다. 휘두르기(GuardBatonSwing, 965)는 이 자세에서 출발해 덮어쓴다
        public static float CombatTipUp = 20f, CombatOutward = 0.15f, CombatWristMin = 70f, CombatWristMax = 115f;
        // 휘두를 때 왼손(가슴 앞 막는 자리)을 펴진 손바닥 대신 느슨한 주먹으로(네 손가락 FingerFist × 이 값, 엄지 ThumbGrip)
        public static float LeftFistK = 0.9f; // 2026-12-29 0.75 → 0.9, 엄지는 LeftThumb(사진 after2/중무장_전투대기_왼손앞비스듬: 엄지 · 검지가 벌어진 채)
        static readonly Vector3 LeftThumb = new Vector3(-0.45f, -0.85f, -0.85f);
        // 봉 쥔 손 측정 끝에 마지막 손가락 모양으로 봉 축을 다시 맞춘다(2026-12-29). 시험에서 전후 비교용으로 끌 수 있다(시작 전에 바꿔야 함)
        public static bool RefitAfterTweaks = true;
        // 2026-12-29 2차(사진 guardhand/after/조끼_전투대기_오른손옆: 봉 손잡이가 손등 살을 뚫음). 원인(실행 중 뼈 측정):
        //  ① SetWrap이 사람 쥔 각(WrapRatio)을 「편 손」이 아니라 근육 0 자세(조끼 손은 이미 뿌리 36~40 · 가운데 35도 굽음) 위에 더하고 ③ 덧굽힘까지 얹어
        //     조끼 손가락 가운데 관절이 140도 안팎(사람 한계 약 110도)까지 굽은 꽉 쥔 주먹이 됐다.
        //  ② FitAxis는 축까지 「거리」만 봐서, 그 작은 고리 가운데 = 손등뼈 면(마디 줄에서 손바닥 쪽 −0.4cm)에 축을 놓았다 → 봉이 손바닥 살 속 · 손등으로 지난다.
        // → 조끼 경비(사람 손 모델)만: 굽힘은 편 손(근육 +1) 기준 사람 각, 짧은 손가락에 맞게 덜 굽을 수 있게, 축은 손바닥 쪽으로 손바닥 반두께 + 봉 반지름 이상, 손가락 덧굽힘 ③은 뺀다.
        //   중무장(장갑)은 사진에서 주먹 안으로 들어와 그대로 둔다
        public static bool VestAnatomicGrip = true;
        const float PalmHalfThick = 0.014f; // 손바닥뼈 중심에서 손바닥 살 겉까지(m)
        // 2026-12-29 3차(본체 지시 「중무장도 숫자로 사람 한계를 넘으면 고친다」: 측정 해부각 129/149/103도, 축 마디줄 +0.4 · 검지뿌리 −1.3cm): 중무장(장갑)도 같은 맞춤. 장갑 두께만큼 손바닥 쪽 목표를 늘린다
        // 7차(감독 지시, Fable 「중무장 전투대기 · 전투걷기 오른손 확실히 나빠짐」: 엄지와 손바닥 사이 구멍, 봉이 손가락 끝 쪽) → 13:25판 쥐기로 되돌린다. 나아진 증거가 있을 때만 다시 켠다
        public static bool HeavyAnatomicGrip = false;
        const float PalmHalfThickGlove = 0.018f;
        // 2026-12-29 7차(Fable 61.5점: 봉이 손가락 끝 고리에 걸림, 조끼 타격 고리가 봉보다 크고 손가락이 벌어짐):
        //  봉축이 손바닥 쪽 목표보다 PalmOver 넘게 손가락 쪽이면 벌점, 조끼 맨손 손가락 반두께는 장갑보다 얇게
        public static float VestPalmDeeper = 0.010f, VestDWant = 0f, VestPipAdd = 6f, VestButtOut = 0.04f, HeavyPalmOut = 0.012f, VestThumbOppMax = 45f, VestThumbGap = 0.0175f; // 8차(17:01 실행 중 비교: 가운데 +12는 중지 116도로 사람 한계 넘음 → +6에서 104도. 맞섬 상한 45는 끝에 붙고 엄지끝-검지 0.8cm → 30)
        public static float PalmOver = 0.005f;
        const float VestFingerHalfThick = 0.0085f;
        // 조끼: 전투대기 뒤침 82~84도(after3 shots_log) → 손목 비틀림을 이 안으로
        public static float VestTwistMax = 75f;
        // 조끼 왼손 느슨한 주먹(편 손 기준 사람 각: 뿌리 · 가운데 · 끝). 근육값 주먹(CharacterProceduralPose.guardFist)은 조끼 손에서 지나치게 말려 새끼 손톱이 손바닥을 뚫었다(after3/조끼_전투대기_왼손옆)
        // 8차 0번(Fable 7차: 70/90/45는 봉 쥘 때 각이라 빈손에서 갈퀴 — 나빠짐). 빈 주먹: 뿌리 80~90 · 가운데 100~110, 새끼 끝마디만 덜(손톱이 손바닥 살을 뚫지 않게, 손끝 깊이 측정 tool/fistprobe)
        public static Vector3 VestFistIdx = new Vector3(88f, 100f, 70f), VestFistLit = new Vector3(85f, 92f, 55f); // 9차 17:30 실제 각 측정: 82/102/45가 뼈에 그대로 들어갔는데(어긋남 0) 끝마디가 펴져 갈퀴 — 옛 주먹은 95/88/79. 새끼는 손끝 깊이 2.1cm(손톱 관통 옛 주먹 1.9) // 16:58 fistprobe: 옛 근육 주먹(손톱 관통) 새끼 끝 깊이 1.9cm, 82/100/45 1.9, 78/95/35 2.3 → 새끼만 덜
        public static Vector3 VestLeftRelax = new Vector3(30f, 35f, 25f); // 8차 1번: 평소 왼손 힘 뺀 손(20~40도 고르게)
        static readonly Vector3 VestLeftWrap = new Vector3(70f, 90f, 45f); // 7차 2판: 62/80/40은 편 손에 가까웠다(after4/시험/조끼_전투대기_왼손앞비스듬)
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
            public Vector3 holster;               // 권총집 원점(벨트 고리 안쪽 면). 왼쪽 허리: 오른손엔 봉이 있어 왼손으로 뽑는다
            public Vector3 flashlight;            // 손전등 원점(끈 뒷면)
        }
        static readonly Dims Heavy = new Dims
        {
            hips = new Vector3(0.004f, 0.012f, 1.063f), spine2 = new Vector3(0.004f, 0.012f, 1.497f),
            holster = new Vector3(0.210f, 0.082f, 0.965f),
            flashlight = new Vector3(0.100f, -0.183f, 1.455f),
        };
        static readonly Dims Super = new Dims
        {
            hips = new Vector3(0.004f, 0.018f, 0.988f), spine2 = new Vector3(0.004f, 0.053f, 1.342f),
            holster = new Vector3(0.168f, 0.134f, 1.022f),
            flashlight = new Vector3(-0.100f, -0.131f, 1.312f),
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
        /// <summary>시험용: 손가락마다 맞춘 굽힘 배율(엄지 · 검지 · 중지 · 약지 · 새끼)</summary>
        [System.NonSerialized] public string GripFit = "";
        Transform hand, lowerArm; Vector3 batonAxisLocal, batonGripLocal; float appliedSlide = -1f; Transform upperArm; bool dropped, settled; float dropT, dropAge; Mesh settleMesh; Vector3 dropFromP, dropToP; Quaternion dropFromR, dropToR; float carryW = 1f, fightW; bool anatGrip, supHand; GuardCombat combat; ArmJoints armJ; readonly List<Joint> leftFist = new List<Joint>(), leftRelax = new List<Joint>(); ArmJoints armL;

        void Start()
        {
            guard = GetComponent<GuardAI>();
            anim = GetComponentInChildren<Animator>(true);
            GuardHands.Apply(gameObject); // 손 모델 · 손가락 마디 자리(쥔 자세를 재기 전에)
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
            // 중무장은 허벅지 권총집: 벨트 걸이 · 허벅지 띠(Tools/PistolGrip/leg.py)와 함께 왼쪽 허벅지 뼈에 매단다(골반에 매달면 다리가 움직일 때 떠 보인다)
            int iLeg = sup ? -1 : Idx(bones, "LeftUpLeg"); var pLeg = iLeg >= 0 ? Resources.Load<GameObject>("GuardGear/SP_GuardHolsterLeg") : null; int iHol = pLeg != null ? iLeg : iHips;
            // 위 축(골반 → 머리)은 머리가 앞으로 나온 만큼 기울어 허벅지에서 몇 cm 밀린다 → 중무장 권총집 · 띠는 모델 좌표 그대로 쓴다
            Transform mr = anim.transform; Vector3 hp = W(d.holster), ex = mr.TransformPoint(new Vector3(-d.holster.x, d.holster.z, -d.holster.y)); Quaternion hr = rot;
            if (pLeg != null) { Info += $"권총집 자리 바로잡음 {Vector3.Distance(hp, ex) * 100f:0.0}cm 기울기 {Quaternion.Angle(rot, mr.rotation):0.0}° "; if (Vector3.Distance(hp, ex) < 0.15f * s) { hp = ex; hr = mr.rotation; } }
            holster = Place(pHolster, bones[iHol], B(iHol), hp, hr, s, layer, rl);
            if (pLeg != null) SkinStrap(pLeg, smr.transform.worldToLocalMatrix * Matrix4x4.TRS(hp, hr, Vector3.one * s), layer, rl);
            // 몸에 덧대는 부품(주머니 · 봉 고리 · 소맷단, Tools/PistolGrip/kit.py)과 봉을 꽂는 자리: 모두 모델 좌표
            var pKit = Resources.Load<GameObject>(sup ? "GuardGear/SP_GuardKit_Super" : "GuardGear/SP_GuardKit_Heavy");
            if (pKit != null) SkinStrap(pKit, smr.transform.worldToLocalMatrix * mr.localToWorldMatrix, layer, rl);
            Vector3 sb = sup ? new Vector3(-0.226f, 0.085f, 1.105f) : new Vector3(-0.236f, 0.090f, 1.175f); hips = bones[iHips];
            Matrix4x4 SL = B(iHips).inverse * Matrix4x4.TRS(mr.TransformPoint(new Vector3(-sb.x, sb.z, -sb.y)), mr.rotation * Quaternion.Euler(-90f, 0f, 0f), Vector3.one); stowP = SL.GetColumn(3); stowR = SL.rotation;
            // 손전등: 조끼 경비는 오른쪽 가슴(왼손으로 뽑는 총 뒤에 겹쳐 보이지 않게), 중무장은 왼쪽 가슴(조끼 기울기만큼 8도 눕힘). 모델 좌표 그대로 두고 그 자리 조끼 면과 같은 뼈 비율로 움직인다
            Vector3 fp = mr.TransformPoint(new Vector3(-d.flashlight.x, d.flashlight.z, -d.flashlight.y)); Info += $"손전등 자리 바로잡음 {Vector3.Distance(fp, W(d.flashlight)) * 100f:0.0}cm ";
            flashlight = Place(pLight, bones[iSp2], B(iSp2), fp, sup ? mr.rotation : mr.rotation * Quaternion.Euler(-4f, 0f, 0f), s, layer, rl);
            flashlight.AddComponent<GuardSkinRider>().Bind(smr, fp, 0.05f * s);
            MakeBeam(flashlight.transform);

            // 진압봉: 오른손 쥔 자세를 재고 그 자세의 손 기준 자리에 둔다
            hand = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : bones[iRH];
            lowerArm = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
            upperArm = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
            combat = GetComponent<GuardCombat>();
            supHand = sup; anatGrip = sup ? VestAnatomicGrip : HeavyAnatomicGrip;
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
                baton.transform.localScale = new Vector3(1f, 1f, BatonLength) * s / Mathf.Max(1e-4f, hand.lossyScale.x);
                FitButt();
                SetupRenderers(baton, layer, rl);
            }
            else Info += "봉: 손 근육 측정 실패 ";
            if (anim.isHuman) { armJ = ArmJoints.Build(anim, true); MeasureLeftFist(); }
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

        /// <summary>몸 면의 한 자리에 얹힌 장비를 그 자리 살과 같은 뼈 비율로 움직인다(뼈 하나에만 매달면 상체를 숙일 때 면에서 떠 보인다)</summary>
        [DefaultExecutionOrder(20000)]
        public class GuardSkinRider : MonoBehaviour
        {
            Transform[] b; Matrix4x4[] m; float[] w;
            public void Bind(SkinnedMeshRenderer smr, Vector3 world, float radius)
            {
                var mesh = smr.sharedMesh; var v = mesh.vertices; var bw = mesh.boneWeights; var bp = mesh.bindposes; var bn = smr.bones; Vector3 p = smr.transform.InverseTransformPoint(world); float r = radius / Mathf.Max(1e-5f, smr.transform.lossyScale.x); var sum = new Dictionary<int, float>();
                for (int i = 0; i < v.Length; i++) { float d = (v[i] - p).sqrMagnitude; if (d < r * r) AddWeight(sum, bw[i], Mathf.Exp(-4f * d / (r * r))); }
                if (sum.Count == 0) { enabled = false; return; }
                NoArms(sum, bn, 0f); var q = TopWeights(sum, new List<int>()); var ix = new[] { q.boneIndex0, q.boneIndex1, q.boneIndex2, q.boneIndex3 }; w = new[] { q.weight0, q.weight1, q.weight2, q.weight3 };
                // 지금 놓인 자리(묶는 자세 기준)를 몸 메시 좌표로 바꿔 둔다
                int own = System.Array.IndexOf(bn, transform.parent); Matrix4x4 L = (own >= 0 ? bp[own].inverse : Matrix4x4.identity) * Matrix4x4.TRS(transform.localPosition, transform.localRotation, transform.localScale);
                if (own < 0) { enabled = false; return; }
                b = new Transform[4]; m = new Matrix4x4[4]; for (int i = 0; i < 4; i++) { b[i] = bn[ix[i]]; m[i] = bp[ix[i]] * L; }
            }
            void LateUpdate()
            {
                if (b == null) return; Vector3 p = Vector3.zero, f = Vector3.zero, u = Vector3.zero;
                for (int i = 0; i < 4; i++) { if (w[i] <= 0f || b[i] == null) continue; var M = b[i].localToWorldMatrix * m[i]; p += w[i] * (Vector3)M.GetColumn(3); f += w[i] * (Vector3)M.GetColumn(2); u += w[i] * (Vector3)M.GetColumn(1); }
                if (f.sqrMagnitude > 1e-12f) transform.SetPositionAndRotation(p, Quaternion.LookRotation(f, u));
            }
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

        static readonly Dictionary<Mesh, Mesh> strapMesh = new Dictionary<Mesh, Mesh>();

        /// <summary>허벅지 띠 · 벨트 걸이를 몸과 같은 뼈로 움직이는 스킨 메시로 만든다(딱딱한 채로 뼈에 달면 다리를 굽힐 때 살에 묻히거나 뜬다). 가중치는 가까운 몸 정점 3개의 평균</summary>
        void SkinStrap(GameObject prefab, Matrix4x4 toBody, int layer, uint rl) { foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true)) SkinPart(prefab, mf, toBody, layer, rl); }

        /// <summary>반소매 끝이 아래팔을 따라가는 비율(x = 몸 가운데에서 팔 방향 m, 팔꿈치 0.45). 소맷단 · 소매 천이 같은 값을 써야 굽힐 때 서로 뚫지 않는다</summary>
        public static float SleeveBend(float x) => Mathf.SmoothStep(0f, 1f, (x - 0.405f) / 0.09f);

        public static void AddWeight(Dictionary<int, float> sum, BoneWeight x, float f)
        {
            void Add(int k, float g) { if (g > 0f) { sum.TryGetValue(k, out float o); sum[k] = o + g; } }
            Add(x.boneIndex0, x.weight0 * f); Add(x.boneIndex1, x.weight1 * f); Add(x.boneIndex2, x.weight2 * f); Add(x.boneIndex3, x.weight3 * f);
        }
        /// <summary>겨드랑이 아래 몸통은 팔을 따라가지 않게 한다(팔을 뒤로 당기면 반사띠가 꺾였다). y = 모델 높이 m</summary>
        public static void NoArms(Dictionary<int, float> sum, Transform[] bn, float y)
        {
            float f = Mathf.SmoothStep(0f, 1f, (y - 1.20f) / 0.12f); if (f >= 1f) return; float rest = 0f; var arm = new List<int>();
            foreach (var kv in sum) { string n = bn[kv.Key] != null ? bn[kv.Key].name : ""; if (n.EndsWith("Arm") || n.Contains("Hand")) arm.Add(kv.Key); else rest += kv.Value; }
            if (rest > 1e-4f) foreach (int k in arm) sum[k] *= f;
        }
        /// <summary>큰 것 넷만 남겨 합이 1이 되게</summary>
        public static BoneWeight TopWeights(Dictionary<int, float> sum, List<int> key)
        {
            key.Clear(); key.AddRange(sum.Keys); key.Sort((p, q) => sum[q].CompareTo(sum[p])); int n = Mathf.Min(4, key.Count); float t = 0f; for (int k = 0; k < n; k++) t += sum[key[k]];
            var r = new BoneWeight { boneIndex0 = key[0], weight0 = sum[key[0]] / t }; if (n > 1) { r.boneIndex1 = key[1]; r.weight1 = sum[key[1]] / t; } if (n > 2) { r.boneIndex2 = key[2]; r.weight2 = sum[key[2]] / t; } if (n > 3) { r.boneIndex3 = key[3]; r.weight3 = sum[key[3]] / t; }
            return r;
        }

        void SkinPart(GameObject prefab, MeshFilter mf, Matrix4x4 toBody, int layer, uint rl)
        {
            var body = smr.sharedMesh; bool rigid = mf.name.StartsWith("Pouch") || mf.name.StartsWith("Ring"); // 딱딱한 것은 골반에만 붙인다
            if (!strapMesh.TryGetValue(mf.sharedMesh, out var m) || m == null)
            {
                Matrix4x4 M = toBody * (prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix); m = Instantiate(mf.sharedMesh); m.name = "GuardGear_Strap"; Debug.Log("[권총] 덧댄 부품 " + mf.name + ": " + Info);
                var v = m.vertices; var n = m.normals; var b = new Bounds(M.MultiplyPoint3x4(v[0]), Vector3.zero);
                for (int i = 0; i < v.Length; i++) { v[i] = M.MultiplyPoint3x4(v[i]); n[i] = M.MultiplyVector(n[i]).normalized; b.Encapsulate(v[i]); }
                b.Expand(b.size.magnitude * 0.2f); var bv = body.vertices; var bw = body.boneWeights; var near = new List<int>(); var bn = smr.bones; var other = new bool[bn.Length]; for (int i = 0; i < bn.Length; i++) other[i] = bn[i] != null && (mf.name.StartsWith("KneeR") ? bn[i].name.EndsWith("LeftUpLeg") || bn[i].name.EndsWith("LeftLeg") : !mf.name.StartsWith("Vest") && !mf.name.StartsWith("Belt") && !mf.name.StartsWith("PouchRight") && (bn[i].name.EndsWith("RightUpLeg") || bn[i].name.EndsWith("RightLeg"))); // 반대쪽 다리 살은 따라가지 않는다
                for (int i = 0; i < bv.Length; i++) if (b.Contains(bv[i]) && !other[bw[i].boneIndex0]) near.Add(i);
                // 조끼는 정점이 많다: 2.5cm 칸으로 나눠 가까운 몸 정점만 본다
                var cell = new Dictionary<Vector3Int, List<int>>(); float cs = 0.025f * M.MultiplyVector(Vector3.right).magnitude; Vector3Int CK(Vector3 q) => new Vector3Int(Mathf.FloorToInt(q.x / cs), Mathf.FloorToInt(q.y / cs), Mathf.FloorToInt(q.z / cs));
                foreach (int j in near) { var ck = CK(bv[j]); if (!cell.TryGetValue(ck, out var cl)) cell[ck] = cl = new List<int>(); cl.Add(j); }
                var pick = new List<int>(); var w = new BoneWeight[v.Length]; var sum = new Dictionary<int, float>(); var key = new List<int>();
                int ih = Idx(bn, "Hips"); bool cuff = mf.name.StartsWith("Cuff"), soft = mf.name.StartsWith("Vest") || mf.name.StartsWith("Belt") || mf.name.StartsWith("Knee"); var mv = mf.sharedMesh.vertices; Matrix4x4 toModel = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++)
                {
                    if (rigid) { w[i] = new BoneWeight { boneIndex0 = ih, weight0 = 1f }; continue; }
                    if (cuff) { float x = toModel.MultiplyPoint3x4(mv[i]).x, f = SleeveBend(Mathf.Abs(x)); string sd = x < 0f ? "Left" : "Right"; w[i] = new BoneWeight { boneIndex0 = Idx(bn, sd + "Arm"), weight0 = 1f - f, boneIndex1 = Idx(bn, sd + "ForeArm"), weight1 = f }; continue; }
                    if (soft)
                    {   // 조끼 · 벨트: 둘레 살의 비율을 거리로 고르게 섞는다(가까운 세 점만 베끼면 띠 가장자리가 톱니처럼 깨진다)
                        sum.Clear(); var cc = CK(v[i]); float sg = cs * 0.75f;
                        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if (cell.TryGetValue(cc + new Vector3Int(x, y, z), out var cl3)) foreach (int j in cl3)
                            AddWeight(sum, bw[j], Mathf.Exp(-(bv[j] - v[i]).sqrMagnitude / (sg * sg)));
                        if (sum.Count > 0) { NoArms(sum, bn, toModel.MultiplyPoint3x4(mv[i]).y); w[i] = TopWeights(sum, key); continue; }
                    }
                    int a0 = -1, a1 = -1, a2 = -1; float d0 = 1e30f, d1 = 1e30f, d2 = 1e30f;
                    pick.Clear(); var c0 = CK(v[i]); for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if (cell.TryGetValue(c0 + new Vector3Int(x, y, z), out var cl2)) pick.AddRange(cl2);
                    foreach (int j in pick.Count >= 3 ? pick : near) { float q = (bv[j] - v[i]).sqrMagnitude; if (q < d0) { d2 = d1; a2 = a1; d1 = d0; a1 = a0; d0 = q; a0 = j; } else if (q < d1) { d2 = d1; a2 = a1; d1 = q; a1 = j; } else if (q < d2) { d2 = q; a2 = j; } }
                    sum.Clear(); void Add(int k, float f) { if (f > 0f) { sum.TryGetValue(k, out float o); sum[k] = o + f; } }
                    foreach (int j in new[] { a0, a1, a2 }) if (j >= 0) { var x = bw[j]; Add(x.boneIndex0, x.weight0); Add(x.boneIndex1, x.weight1); Add(x.boneIndex2, x.weight2); Add(x.boneIndex3, x.weight3); }
                    key.Clear(); key.AddRange(sum.Keys); key.Sort((p, q) => sum[q].CompareTo(sum[p])); float t = 0f; for (int k = 0; k < Mathf.Min(4, key.Count); k++) t += sum[key[k]]; if (t <= 0f) continue;
                    var r = new BoneWeight { boneIndex0 = key[0], weight0 = sum[key[0]] / t };
                    if (key.Count > 1) { r.boneIndex1 = key[1]; r.weight1 = sum[key[1]] / t; } if (key.Count > 2) { r.boneIndex2 = key[2]; r.weight2 = sum[key[2]] / t; } if (key.Count > 3) { r.boneIndex3 = key[3]; r.weight3 = sum[key[3]] / t; }
                    w[i] = r;
                }
                m.vertices = v; m.normals = n; m.RecalculateTangents(); m.boneWeights = w; m.bindposes = body.bindposes; m.RecalculateBounds(); strapMesh[mf.sharedMesh] = m;
            }
            var go = new GameObject("GuardGear_" + mf.name); go.transform.SetParent(smr.transform.parent, false); go.transform.SetLocalPositionAndRotation(smr.transform.localPosition, smr.transform.localRotation); go.transform.localScale = smr.transform.localScale;
            var sk = go.AddComponent<SkinnedMeshRenderer>(); sk.sharedMesh = m; sk.quality = SkinQuality.Bone4; smr.quality = SkinQuality.Bone4; /* 화질 설정의 2뼈로는 이웃 정점이 어긋나 반사띠가 계단이 된다 */ sk.bones = smr.bones; sk.rootBone = smr.rootBone; sk.localBounds = smr.localBounds; sk.sharedMaterials = mf.GetComponent<MeshRenderer>().sharedMaterials; SetupRenderers(go, layer, rl);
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
#if UNITY_EDITOR
            beam.lightmapBakeType = LightmapBakeType.Realtime; // 편집기 전용 속성: 실행판에는 없어 빌드가 실패했다(2026-12-23). 새 Light의 기본값이 실시간이다
#endif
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
                // 손가락 펼침(Spread) 근육: 뿌리 마디가 옆으로 도는 축(손가락 모으기용)
                var spreadAxis = new Vector3[5];
                for (int f = 0; f < 5 && ok; f++) // 8차: 엄지(0)도 — 맞섬 돌리기
                {
                    int mi = System.Array.IndexOf(HumanTrait.MuscleName, $"Right {Fn[f]} Spread");
                    if (mi < 0) continue;
                    var b0 = joints[f, 0].bone;
                    hp.muscles = (float[])zeroM.Clone(); h.SetHumanPose(ref hp);
                    Quaternion z0 = b0.localRotation;
                    hp.muscles[mi] = 1f; h.SetHumanPose(ref hp);
                    (Quaternion.Inverse(z0) * b0.localRotation).ToAngleAxis(out float sa, out Vector3 sx);
                    if (sa > 180f) sx = -sx;
                    if (sa > 0.5f) spreadAxis[f] = sx.normalized;
                }
                hp.muscles = (float[])zeroM.Clone(); h.SetHumanPose(ref hp);
                if (ok)
                {
                    // 마디 원 반지름이 봉 반지름 + 손가락 반 두께가 되는 배율 k 찾기
                    float fht = supHand && anatGrip ? VestFingerHalfThick : FingerHalfThick;
                    float target = (BatonGripRadius + fht) * worldScale;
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
                    // 2026-12-25 사용자 「이게 제대로 된 봉 잡는 걸로 보이니?」, 시험 측정: 마디-봉 축 거리가 중지 끝 0.9cm(봉 속) · 검지 가운데 4.1cm(뜸) · 엄지 5.5~6.8cm(안 감쌈).
                    // 세 손가락 원 중심의 평균은 손가락마다 어긋나 봉이 고리 한가운데에 놓이지 않았다 →
                    // ① 네 손가락 마디 12개가 모두 봉 축에서 target 거리에 오게 축 자리 · 기울기를 찾고 ② 손가락마다 굽힘을 따로 맞추기를 세 번 번갈아 하고
                    // ③ 엄지는 검지 · 중지 등 위를 덮도록(축에서 target + 손가락 두께) 굽힌다
                    if (ok)
                    {
                        // 2026-12-25 원인: 손가락 근육 범위 끝(-0.98)이 관절마다 약 45~50도라, 그 덜 굽은 손가락에 봉 축을 맞추니 봉이 손가락 갈고리 쪽으로 끌려갔다(Fable 55 · 74 · 67점)
                        // → 먼저 손가락을 사람이 봉을 쥔 각(WrapRatio: 뿌리 75 · 가운데 95 · 끝 50도)으로 굽히고, 그 주먹 안에 봉 축을 맞춘 뒤, 손가락마다 ±15% 안에서만 맞춘다
                        var kf = new float[5]; for (int f = 0; f < 5; f++) kf[f] = bestK; kf[0] = 1f;
                        var kw = new float[] { 1f, 1f, 1f, 1f, 1f };
                        kf[0] = FitFinger(hand, joints, kf, 0, cLocal, aLocal, target + fht * 2f * worldScale);
                        PoseGrip(joints, kf);
                        bool an = anatGrip;
                        for (int f = 1; f < 5; f++) SetWrap(joints, f, 1f, an);
                        // 손바닥 축(손 회전 기준): 손가락 쪽 dP, 엄지 쪽 aP, 손바닥 쪽 nP(굽은 가운데 마디 쪽으로 부호)
                        var mcpF = new Vector3[4]; Vector3 mcpM = Vector3.zero, pipM = Vector3.zero;
                        for (int f = 1; f < 5; f++) { mcpF[f - 1] = HL(hand, joints[f, 0].bone.position); mcpM += mcpF[f - 1] / 4f; pipM += HL(hand, joints[f, 1].bone.position) / 4f; }
                        Vector3 dP = HL(hand, joints[2, 0].bone.position).normalized, aP = Vector3.ProjectOnPlane(mcpF[0] - mcpF[3], dP).normalized, nP = Vector3.Cross(dP, aP);
                        if (Vector3.Dot(pipM - mcpM, nP) < 0f) nP = -nP;
                        float sWant = (BatonGripRadius + (supHand ? PalmHalfThick - (an ? VestPalmDeeper : 0f) : PalmHalfThickGlove)) * worldScale; // 8차 2번: 조끼 봉이 손바닥에서 1~1.5cm 뜸(Fable 7차)
                        Palm palm = an ? new Palm { mcp = mcpF, n = nP, d = dP, row = mcpM, mid = mcpM * 0.5f, want = sWant, over = PalmOver * worldScale, dWant = (supHand ? VestDWant : -0.015f) * worldScale } : null; // 7차: 조끼 손목 쪽 선호 1.5 → 0.8cm(치켜듦 새끼 쪽 손바닥 뿌리 혹) // 2차(14:09 사진 after2/조끼_평소걷기: 봉이 손가락 끝 고리에 걸리고 검지가 펴짐)
                        if (an && Vector3.Dot(cLocal + aLocal.normalized * Vector3.Dot(mcpM - cLocal, aLocal.normalized) - mcpM, nP) < sWant)
                        {   // 처음 축이 손바닥 안 · 손등 쪽이면 손바닥 쪽으로 옮겨 놓고 맞추기 시작
                            Vector3 q = cLocal + aLocal.normalized * Vector3.Dot(mcpM - cLocal, aLocal.normalized);
                            cLocal += nP * (sWant - Vector3.Dot(q - mcpM, nP));
                        }
                        for (int round = 0; round < 3; round++)
                        {
                            FitAxis(hand, joints, ref cLocal, ref aLocal, target, palm);
                            for (int f = 1; f < 5; f++) kw[f] = FitWrap(hand, joints, f, cLocal, aLocal, target, an);
                            if (an) for (int f = 3; f < 5; f++) if (kw[f] < kw[2]) { kw[f] = kw[2]; SetWrap(joints, f, kw[f], true); } if (an && kw[1] < kw[2] - 0.06f) { kw[1] = kw[2] - 0.06f; SetWrap(joints, 1, kw[1], true); } // 7차: 검지만 덜 굽어 솟지 않게 // 약지 · 새끼는 중지보다 덜 감기지 않는다(쥔 손 끝이 따로 떨어져 보였다)
                        }
                        // Fable 비교 검사 지시(2026-12-25, 사용자 「페이블이 시키는대로 작업해」) — r16 판 기준
                        // ① 새끼 쪽 접점을 축으로 봉을 12도 돌려 검지 쪽이 검지 뿌리 쪽으로(손바닥 쪽) 들어가게 ② 봉 전체를 손바닥 중심 쪽으로 1cm
                        Vector3 mcp = Vector3.zero; for (int f = 1; f < 5; f++) mcp += HL(hand, joints[f, 0].bone.position); mcp /= 4f;
                        Vector3 prox = Vector3.ProjectOnPlane(-mcp, aLocal);
                        if (prox.sqrMagnitude > 1e-6f)
                        {
                            prox.Normalize();
                            Vector3 lit = HL(hand, joints[4, 0].bone.position);
                            Vector3 pivot = cLocal + aLocal * Vector3.Dot(lit - cLocal, aLocal); // 새끼 뿌리에 가장 가까운 축 위 점
                            Vector3 na = (aLocal.normalized + prox * Mathf.Tan(12f * Mathf.Deg2Rad)).normalized; // 검지 쪽(+a) 끝이 손바닥 · 손목 쪽으로
                            cLocal = pivot - na * Vector3.Dot(pivot - cLocal, aLocal.normalized);
                            aLocal = na;
                            cLocal += Vector3.ProjectOnPlane(prox, aLocal).normalized * 0.01f * worldScale;
                        }
                        if (an) FitAxis(hand, joints, ref cLocal, ref aLocal, target, palm); // 돌리고 옮긴 축이 손바닥 쪽 한계를 넘었으면 되돌린다
                        for (int f = 1; f < 5; f++) kw[f] = FitWrap(hand, joints, f, cLocal, aLocal, target, an);
                        if (an) for (int f = 3; f < 5; f++) if (kw[f] < kw[2]) { kw[f] = kw[2]; SetWrap(joints, f, kw[f], true); } if (an && kw[1] < kw[2] - 0.06f) { kw[1] = kw[2] - 0.06f; SetWrap(joints, 1, kw[1], true); } // 7차: 검지만 덜 굽어 솟지 않게
                        // 엄지는 마지막에 손가락 등 위(target + 손가락 두께)로
                        kw[0] = an ? FitThumb(hand, joints, cLocal, aLocal, target + fht * 2f * worldScale, fht * 2f * worldScale * 0.9f, supHand ? 1.0f : 1.6f) // 조끼 맨손은 엄지 뿌리를 ThumbWrap(25도) 넘게 돌리면 물갈퀴 피부가 무너져 검은 자국(after3/조끼_평소서기_오른손앞비스듬, 상한 1.6에서 뿌리 40도). 엄지 끝이 검지 등을 파고들지 않게(after2/조끼_평소서기_오른손앞비스듬 검은 틈)
                                   : FitWrap(hand, joints, 0, cLocal, aLocal, target + fht * 2f * worldScale); // 엄지도 근육 범위(6/39/39도)에서 멈춰 서 있었다 → 사람 각(ThumbWrap)으로
                        float thumbOpp = 0f;
                        float thumbGap = -1f, gapAt0 = -1f;
                        if (an && supHand && spreadAxis[0] != Vector3.zero)
                        {   // 9차(8차 맞섬 찾기는 상한 끝 · 0도로만 가 못 씀): 엄지 뿌리(CMC, Thumb Spread 축)를 직접 돌려 엄지 끝마디 · 손끝과 검지 · 중지 마디 선분 사이를 VestThumbGap(1.5~2cm 가운데)에 맞춘다. 봉 속은 안 됨
                            var j0 = joints[0, 0]; Quaternion fl0 = Quaternion.Inverse(j0.zero) * j0.bone.localRotation;
                            float want = VestThumbGap * worldScale, bE = float.MaxValue;
                            for (float aa = -VestThumbOppMax; aa <= VestThumbOppMax + 0.01f; aa += 1f)
                            {
                                j0.bone.localRotation = j0.zero * Quaternion.AngleAxis(aa, spreadAxis[0]) * fl0;
                                var tb1 = joints[0, 1].bone; var tb2 = joints[0, 2].bone; Vector3 tt = tb2.position + (tb2.position - tb1.position) * 0.9f;
                                float md = float.MaxValue;
                                for (int f = 1; f <= 2; f++)
                                {
                                    Vector3[] q = { joints[f, 0].bone.position, joints[f, 1].bone.position, joints[f, 2].bone.position, joints[f, 2].bone.position + (joints[f, 2].bone.position - joints[f, 1].bone.position) * 0.9f };
                                    for (int i = 0; i < 3; i++) foreach (var pt in new[] { tb2.position, tt }) { Vector3 u = q[i + 1] - q[i]; float t = Mathf.Clamp01(Vector3.Dot(pt - q[i], u) / Mathf.Max(1e-8f, u.sqrMagnitude)); md = Mathf.Min(md, Vector3.Distance(pt, q[i] + u * t)); }
                                }
                                float e = (md - want) * (md - want) + Mathf.Abs(aa) * 1e-8f;
                                foreach (var pt in new[] { tb2.position, tt }) { float dax = AxisDist(HL(hand, pt), cLocal, aLocal); if (dax < target) e += 50f * (target - dax) * (target - dax); }
                                if (Mathf.Abs(aa) < 0.01f) gapAt0 = md;
                                if (e < bE) { bE = e; thumbOpp = aa; thumbGap = md; }
                            }
                            j0.bone.localRotation = j0.zero * Quaternion.AngleAxis(thumbOpp, spreadAxis[0]) * fl0;
                        }
                        // ③ 가운데 +17 · 끝 +12도, 약지 · 새끼 뿌리 +12도 ④ 검지 뿌리 +10도 ⑤ 엄지 끝 +20 · 뿌리 +10도
                        for (int f = 0; f < 5; f++)
                        {
                            Vector3 add = f == 0 ? new Vector3(10f, 0f, 20f) : new Vector3(f >= 3 ? 12f : f == 1 ? 10f : 0f, 17f, 12f);
                            if (an) continue; // 조끼: 손가락은 편 손 기준 사람 각으로 맞췄다(덧굽히면 가운데 관절이 사람 한계를 넘는다). 엄지도 덧굽히면 끝이 검지 등을 파고들어 검은 틈이 보였다(14:14 사진 after2/조끼_전투걷기_오른손앞비스듬)
                            for (int sg = 0; sg < 3; sg++) { var j = joints[f, sg]; j.bone.localRotation = j.bone.localRotation * Quaternion.AngleAxis(add[sg] * Mathf.Sign(j.aNeg), j.axis); }
                        }
                        // ⑥ 검지를 중지 쪽으로 10도, 새끼를 약지 쪽으로 10도 모으기
                        // 7차(조끼 타격 네 손가락 벌어짐): 사람각 맞춤이면 검지 20 · 약지 8(중지 쪽) · 새끼 16도
                        foreach (int f in an ? new[] { 1, 3, 4 } : new[] { 1, 4 })
                        {
                            if (spreadAxis[f] == Vector3.zero) continue;
                            float gA = !an ? 10f : f == 1 ? 20f : f == 3 ? 8f : 16f; // 7차 2판: 14 · 5 · 12도로는 타격 사진(after4/시험/조끼_공격타격)에서 아직 벌어짐
                            var j = joints[f, 0]; Quaternion flex = Quaternion.Inverse(j.zero) * j.bone.localRotation;
                            Vector3 toward = joints[f == 4 ? 3 : 2, 1].bone.position; float best = 0f, bestD = float.MaxValue;
                            foreach (float sgn in new[] { 1f, -1f })
                            {
                                j.bone.localRotation = j.zero * Quaternion.AngleAxis(gA * sgn, spreadAxis[f]) * flex;
                                float dd = Vector3.Distance(joints[f, 1].bone.position, toward);
                                if (dd < bestD) { bestD = dd; best = sgn; }
                            }
                            j.bone.localRotation = j.zero * Quaternion.AngleAxis(gA * best, spreadAxis[f]) * flex;
                        }
                        // 2026-12-29 사용자 "경비 손 고치고"(고치기 전 사진 guardhand/before/조끼_평소서기_오른손앞비스듬: 봉 손잡이가 굽은 손가락 가운데 마디 바깥을 지나고 손끝이 봉 너머에 보임):
                        // ③~⑥에서 손가락을 더 굽히고 모은 뒤 봉 축을 다시 맞추지 않아, 마지막 손가락 고리와 봉 축이 어긋났다 → 마지막 모양에 축을 한 번 더 맞춘다
                        if (an && supHand && VestPipAdd != 0f) for (int f = 1; f <= 2; f++) { var j = joints[f, 1]; j.bone.localRotation = j.bone.localRotation * Quaternion.AngleAxis(VestPipAdd * Mathf.Sign(j.aNeg), j.axis); } // 8차 2번: 검지 · 중지 고리 틈(타격 사진)
                        if (RefitAfterTweaks) FitAxis(hand, joints, ref cLocal, ref aLocal, target, palm);
                        if (!an && !supHand && HeavyPalmOut != 0f) cLocal += nP * HeavyPalmOut * worldScale; // 8차 8번: 중무장(끔) 봉이 손 안 1.5cm 묻힘 → 손바닥 쪽으로. 손가락 모양은 그대로
                        float sum = 0f; int cnt = 0;
                        for (int f = 1; f < 5; f++) for (int sg = 0; sg < 3; sg++) { sum += AxisDist(HL(hand, joints[f, sg].bone.position), cLocal, aLocal); cnt++; }
                        rr = sum / Mathf.Max(1, cnt);
                        GripFit = "";
                        for (int f = 0; f < 5; f++)
                        {
                            GripFit += $"{kw[f]:0.00}(";
                            for (int sg = 0; sg < 3; sg++) GripFit += $"{Quaternion.Angle(joints[f, sg].zero, joints[f, sg].bone.localRotation):0}{(sg < 2 ? "/" : "")}";
                            GripFit += "도) ";
                        }
                        // 진단(2026-12-29): 봉 축에서 마디까지 거리(cm, 모델 배율 1 기준). 봉이 고리 안이면 모두 목표 언저리, 바깥이면 끝마디 · 손끝이 크게 벌어진다
                        float ws = Mathf.Max(1e-4f, worldScale);
                        Vector3 dcC = cLocal, dcA = aLocal; string Dc(Vector3 pHL) => (AxisDist(pHL, dcC, dcA) / ws * 100f).ToString("0.0");
                        GripFit += $"| 축거리cm 목표 {target / ws * 100f:0.0} (뿌리/가운데/끝/손끝)";
                        for (int f = 1; f < 5; f++)
                        {
                            Vector3 p2 = HL(hand, joints[f, 2].bone.position), p1 = HL(hand, joints[f, 1].bone.position);
                            GripFit += $" {"검중약새"[f - 1]} {Dc(HL(hand, joints[f, 0].bone.position))}/{Dc(p1)}/{Dc(p2)}/{Dc(p2 + (p2 - p1) * 0.9f)}";
                        }
                        GripFit += $" 손바닥가운데 {Dc(mcp * 0.5f)} 엄지끝 {Dc(HL(hand, joints[0, 2].bone.position))} 축다시맞춤 {(RefitAfterTweaks ? "켬" : "끔")}";
                        // 봉 축이 손바닥 쪽(+)인지 손등 쪽(−)인지: 손바닥 법선 nP 성분(cm). 마디 줄(뿌리 관절 평균) · 손바닥 가운데 · 검지 · 새끼 뿌리에서
                        float Sg(Vector3 pHL) { Vector3 q = dcC + dcA.normalized * Vector3.Dot(pHL - dcC, dcA.normalized); return Vector3.Dot(q - pHL, nP) / ws * 100f; }
                        float sRow = Sg(mcpM);
                        GripFit += $" | 봉축 {(sRow >= 0f ? "손바닥 쪽" : "손등 쪽")} 마디줄 {sRow:+0.0;-0.0} 손바닥가운데 {Sg(mcpM * 0.5f):+0.0;-0.0} 검지뿌리 {Sg(mcpF[0]):+0.0;-0.0} 새끼뿌리 {Sg(mcpF[3]):+0.0;-0.0}cm(목표 +{sWant / ws * 100f:0.0} 이상) 손가락방향 {Vector3.Dot(dcC + dcA.normalized * Vector3.Dot(mcpM - dcC, dcA.normalized) - mcpM, dP) / ws * 100f:+0.0;-0.0}cm";
                        // 편 손(근육 +1) 기준 관절 굽힘(도, 사람: 뿌리 ≤90 · 가운데 ≤110 · 끝 ≤80)
                        GripFit += " 해부각";
                        for (int f = 1; f < 5; f++)
                        {
                            GripFit += $" {"검중약새"[f - 1]} ";
                            for (int sg = 0; sg < 3; sg++) { var j = joints[f, sg]; GripFit += $"{Quaternion.Angle(j.zero * Quaternion.AngleAxis(j.aPos, j.axis), j.bone.localRotation):0}{(sg < 2 ? "/" : "")}"; }
                        }
                        {   // 엄지 끝마디 · 손끝에서 검지 · 중지 마디 선분까지 가장 가까운 거리(cm, 손가락 두께 약 2.1 이상이면 안 파고듦)
                            var tb1 = joints[0, 1].bone; var tb2 = joints[0, 2].bone; float md = float.MaxValue;
                            Vector3 tt = tb2.position + (tb2.position - tb1.position) * 0.9f;
                            for (int f = 1; f <= 2; f++)
                            {
                                Vector3[] q = { joints[f, 0].bone.position, joints[f, 1].bone.position, joints[f, 2].bone.position, joints[f, 2].bone.position + (joints[f, 2].bone.position - joints[f, 1].bone.position) * 0.9f };
                                for (int i = 0; i < 3; i++) foreach (var pt in new[] { tb2.position, tt }) { Vector3 u = q[i + 1] - q[i]; float t = Mathf.Clamp01(Vector3.Dot(pt - q[i], u) / Mathf.Max(1e-8f, u.sqrMagnitude)); md = Mathf.Min(md, Vector3.Distance(pt, q[i] + u * t)); }
                            }
                            GripFit += $" 엄지끝-검지중지 {md / ws * 100f:0.0}cm";
                        }
                        GripFit += an ? (supHand ? $" 조끼 사람각 맞춤 엄지뿌리 {thumbOpp:0}도 엄지끝간격 {thumbGap / Mathf.Max(1e-4f, worldScale) * 100f:0.0}cm(0도일 때 {gapAt0 / Mathf.Max(1e-4f, worldScale) * 100f:0.0})" : " 중무장 사람각 맞춤") : " 기존 맞춤";
                        Debug.Log($"[경비 손] {anim.name} 봉 쥔 손: {GripFit}");
                    }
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

        /// <summary>왼손 느슨한 주먹(근육값: 네 손가락 FingerFist × LeftFistK, 엄지 ThumbGrip)의 손가락 로컬 회전을 잰다. 잰 뒤 모든 뼈를 되돌린다</summary>
        void MeasureLeftFist()
        {
            leftFist.Clear();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) return;
            var root = anim.transform; var all = root.GetComponentsInChildren<Transform>(true);
            var sp = new Vector3[all.Length]; var sr = new Quaternion[all.Length]; var ss = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++) { sp[i] = all[i].localPosition; sr[i] = all[i].localRotation; ss[i] = all[i].localScale; }
            HumanPoseHandler h = null;
            try
            {
                h = new HumanPoseHandler(anim.avatar, root);
                var hp = new HumanPose(); h.GetHumanPose(ref hp);
                var m = new float[hp.muscles.Length]; var bones = new List<Transform>();
                for (int f = 0; f < 5; f++)
                    for (int sg = 0; sg < 3; sg++)
                    {
                        int mi = System.Array.IndexOf(HumanTrait.MuscleName, $"Left {Fn[f]} {sg + 1} Stretched");
                        if (mi < 0) continue;
                        var b = anim.GetBoneTransform((HumanBodyBones)HumanTrait.BoneFromMuscle(mi));
                        if (b == null) continue;
                        m[mi] = Mathf.Clamp(f == 0 ? LeftThumb[sg] : FingerFist[sg] * LeftFistK, -0.98f, 0.98f);
                        bones.Add(b);
                    }
                var vj = new List<Joint>(); var vs = new List<int>(); var vf = new List<int>(); leftRelax.Clear();
                if (supHand)
                {   // 7차 조끼(사람 손): 네 손가락은 근육값 대신 편 손(근육 +1) 기준 사람 각 VestLeftWrap
                    var zeroM = new float[hp.muscles.Length];
                    for (int f = 1; f < 5; f++)
                        for (int sg = 0; sg < 3; sg++)
                        {
                            int mi = System.Array.IndexOf(HumanTrait.MuscleName, $"Left {Fn[f]} {sg + 1} Stretched");
                            if (mi < 0) continue;
                            var b = anim.GetBoneTransform((HumanBodyBones)HumanTrait.BoneFromMuscle(mi));
                            if (b == null) continue;
                            hp.muscles = (float[])zeroM.Clone(); h.SetHumanPose(ref hp); Quaternion z = b.localRotation;
                            hp.muscles[mi] = 1f; h.SetHumanPose(ref hp); (Quaternion.Inverse(z) * b.localRotation).ToAngleAxis(out float aP, out Vector3 ax);
                            if (aP > 180f) { aP = 360f - aP; ax = -ax; }
                            hp.muscles[mi] = -1f; h.SetHumanPose(ref hp); (Quaternion.Inverse(z) * b.localRotation).ToAngleAxis(out float aN0, out Vector3 axN);
                            if (aN0 > 180f) { aN0 = 360f - aN0; axN = -axN; }
                            float aN = Vector3.Dot(axN, ax) < 0f ? -aN0 : aN0; if (aN > -0.5f) aN = -aP;
                            vj.Add(new Joint { bone = b, zero = z, axis = ax.normalized, aPos = aP, aNeg = aN }); vs.Add(sg); vf.Add(f);
                        }
                }
                hp.muscles = m; h.SetHumanPose(ref hp);
                for (int i = 0; i < vj.Count; i++) { var j = vj[i]; leftRelax.Add(new Joint { bone = j.bone, grip = j.zero * Quaternion.AngleAxis((VestLeftRelax[vs[i]] - j.aPos) * Mathf.Sign(j.aNeg), j.axis) }); }
                for (int i = 0; i < vj.Count; i++) { var j = vj[i]; Vector3 fa = vf[i] == 4 ? VestFistLit : VestFistIdx; j.bone.localRotation = j.zero * Quaternion.AngleAxis((fa[vs[i]] - j.aPos) * Mathf.Sign(j.aNeg), j.axis); }
                foreach (var b in bones) leftFist.Add(new Joint { bone = b, grip = b.localRotation });
            }
            catch (System.Exception ex) { Debug.LogWarning("[ShadowProtocol] 경비 왼손 주먹 측정 실패: " + ex.Message); leftFist.Clear(); }
            finally
            {
                if (h != null) h.Dispose();
                for (int i = 0; i < all.Length; i++) { all[i].localPosition = sp[i]; all[i].localRotation = sr[i]; all[i].localScale = ss[i]; }
            }
        }

        /// <summary>왼손 손가락을 느슨한 주먹 쪽으로 w(0~1)만큼. 휘두를 때 가슴 앞에 든 왼손(GuardBatonSwing)이 부른다</summary>
        public void LeftFist(float w)
        {
            if (w <= 0.001f) return;
            foreach (var j in leftFist) j.bone.localRotation = Quaternion.Slerp(j.bone.localRotation, j.grip, w);
        }

        static void PoseGrip(Joint[,] joints, float[] kf)
        {
            for (int f = 0; f < 5; f++)
                for (int sg = 0; sg < 3; sg++)
                {
                    var j = joints[f, sg]; if (j == null) continue;
                    float v = Mathf.Clamp((f == 0 ? ThumbGrip[sg] : FingerFist[sg]) * kf[f], -0.98f, 0.98f);
                    float ang = v >= 0f ? v * j.aPos : -v * j.aNeg;
                    j.bone.localRotation = j.zero * Quaternion.AngleAxis(ang, j.axis);
                }
        }

        // 봉(지름 3.4cm)을 쥔 사람 손가락의 관절 굽힘(도): 뿌리 · 가운데 · 끝
        static readonly Vector3 WrapRatio = new Vector3(75f, 95f, 50f);
        static readonly Vector3 ThumbWrap = new Vector3(25f, 45f, 45f); // 엄지 뿌리 · 가운데 · 끝(검지 · 중지 등 위에 눕는 각)

        static void SetWrap(Joint[,] joints, int f, float k, bool anat = false)
        {
            for (int sg = 0; sg < 3; sg++)
            {
                var j = joints[f, sg];
                // anat: 손가락 굽힘을 편 손(근육 +1, 근육 0에서 aPos만큼 펴진 자세) 기준 사람 각으로
                float off = anat && f > 0 ? j.aPos : 0f;
                j.bone.localRotation = j.zero * Quaternion.AngleAxis(((f == 0 ? ThumbWrap : WrapRatio)[sg] * k - off) * Mathf.Sign(j.aNeg), j.axis);
            }
        }

        /// <summary>엄지 굽힘 배율(0.4~1.6): FitWrap과 같은 맞춤에, 엄지 끝마디 · 손끝이 검지 · 중지 마디(뿌리~손끝 선분)에서 sep 안으로 들어가면 벌점</summary>
        static float FitThumb(Transform hand, Joint[,] joints, Vector3 c, Vector3 a, float target, float sep, float hi = 1.6f)
        {
            var seg = new List<Vector3>();
            for (int f = 1; f <= 2; f++)
            {
                Vector3 p0 = joints[f, 0].bone.position, p1 = joints[f, 1].bone.position, p2 = joints[f, 2].bone.position;
                seg.Add(p0); seg.Add(p1); seg.Add(p1); seg.Add(p2); seg.Add(p2); seg.Add(p2 + (p2 - p1) * 0.9f);
            }
            float SegD(Vector3 p) { float m = float.MaxValue; for (int i = 0; i < seg.Count; i += 2) { Vector3 u = seg[i + 1] - seg[i]; float t = Mathf.Clamp01(Vector3.Dot(p - seg[i], u) / Mathf.Max(1e-8f, u.sqrMagnitude)); m = Mathf.Min(m, Vector3.Distance(p, seg[i] + u * t)); } return m; }
            float best = 1f, bestE = float.MaxValue, inner = target * 0.8f;
            for (float k = 0.4f; k <= hi + 1e-3f; k += 0.02f)
            {
                SetWrap(joints, 0, k);
                var b1 = joints[0, 1].bone; var b2 = joints[0, 2].bone;
                Vector3 tipW = b2.position + b2.rotation * Quaternion.Inverse(b2.parent.rotation * joints[0, 2].zero) * (b2.position - b1.position) * 0.9f;
                float e = 0f;
                for (int sg = 1; sg < 4; sg++)
                {
                    float d = AxisDist(HL(hand, sg < 3 ? joints[0, sg].bone.position : tipW), c, a), x = d - target;
                    e += x * x; if (d < inner) e += 8f * (inner - d) * (inner - d);
                }
                foreach (var q in new[] { b2.position, (b2.position + tipW) * 0.5f, tipW })
                { float d = SegD(q); if (d < sep) e += 50f * (sep - d) * (sep - d); }
                if (e < bestE) { bestE = e; best = k; }
            }
            SetWrap(joints, 0, best);
            return best;
        }

        /// <summary>손가락 f의 굽힘 배율(0.85~1.15): 마디와 손끝이 봉 축에서 target에 가장 가깝게(봉 속은 벌점)</summary>
        static float FitWrap(Transform hand, Joint[,] joints, int f, Vector3 c, Vector3 a, float target, bool anat = false)
        {
            float best = 1f, bestE = float.MaxValue, inner = target * 0.8f;
            // anat(조끼): 편 손 기준이라 0.75(뿌리 56 · 가운데 71도)까지 — 0.45까지 두었더니 검지 · 새끼가 거의 펴졌다(14:09 사진). 위 1.1(가운데 관절 약 105도, 사람 한계 안)
            float lo = f == 0 ? 0.4f : anat ? 0.75f : 0.85f, hi = f == 0 ? 1.6f : anat ? 1.101f : 1.151f;
            for (float k = lo; k <= hi; k += 0.01f)
            {
                SetWrap(joints, f, k, anat);
                var b2 = joints[f, 2].bone;
                Vector3 tipW = b2.position + b2.rotation * Quaternion.Inverse(b2.parent.rotation * joints[f, 2].zero) * (b2.position - joints[f, 1].bone.position) * 0.9f;
                float e = 0f;
                for (int sg = 1; sg < 4; sg++)
                {
                    float d = AxisDist(HL(hand, sg < 3 ? joints[f, sg].bone.position : tipW), c, a), x = d - target;
                    e += x * x; if (d < inner) e += 8f * (inner - d) * (inner - d);
                }
                if (e < bestE) { bestE = e; best = k; }
            }
            SetWrap(joints, f, best, anat);
            return best;
        }

        static float AxisDist(Vector3 p, Vector3 c, Vector3 a) => Vector3.Cross(p - c, a).magnitude;

        /// <summary>손가락 f(0 엄지)의 마디 셋(엄지는 가운데 · 끝마디와 손끝)이 봉 축에서 target에 가장 가까워지는 굽힘 배율</summary>
        static float FitFinger(Transform hand, Joint[,] joints, float[] kf, int f, Vector3 c, Vector3 a, float target)
        {
            float best = kf[f], bestE = float.MaxValue, keep = kf[f];
            float lo = f == 0 ? 0.3f : 0.35f, hi = f == 0 ? 1.95f : 1.1f;
            for (float k = lo; k <= hi + 1e-3f; k += 0.025f)
            {
                kf[f] = k; PoseGrip(joints, kf);
                float e = 0f;
                Vector3 p3 = HL(hand, joints[f, 2].bone.position);
                // 2026-12-25: 손끝을 「가운데 마디 연장선」으로 어림해 끝 관절 굽힘이 맞춤에 안 들어갔다 → 끝마디 뼈가 돈 만큼 손끝도 돈다
                Vector3 tip = p3 + Quaternion.Inverse(hand.rotation) * (joints[f, 2].bone.rotation * Quaternion.Inverse(joints[f, 2].bone.parent.rotation * joints[f, 2].zero) * (joints[f, 2].bone.position - joints[f, 1].bone.position)) * 0.9f;
                for (int sg = f == 0 ? 1 : 0; sg < 3; sg++) { float d = AxisDist(HL(hand, joints[f, sg].bone.position), c, a) - target; e += d * d; }
                float dt = AxisDist(tip, c, a) - target; e += dt * dt;
                if (e < bestE) { bestE = e; best = k; }
            }
            kf[f] = keep;
            return best;
        }

        /// <summary>네 손가락 마디 12개가 축에서 target 거리에 오게 봉 축(c 자리 · a 방향, 손 회전 기준)을 좌표 하강으로 맞춘다. 봉 속으로 파고드는 마디는 더 무겁게 친다</summary>
        /// <summary>손바닥 쪽 한계: 네 뿌리 관절(손 회전 기준)에서 봉 축까지의 손바닥 법선 성분이 want 이상이어야 한다(조끼 경비)</summary>
        class Palm { public Vector3[] mcp; public Vector3 n, d, row, mid; public float want, over, dWant; }

        static void FitAxis(Transform hand, Joint[,] joints, ref Vector3 c, ref Vector3 a, float target, Palm palm = null)
        {
            var pts = new List<Vector3>();
            for (int f = 1; f < 5; f++) for (int sg = 0; sg < 3; sg++) pts.Add(HL(hand, joints[f, sg].bone.position));
            float inner = target * 0.75f;
            System.Func<Vector3, Vector3, float> cost = (cc, aa) =>
            {
                float e = 0f;
                foreach (var q in pts) { float d = AxisDist(q, cc, aa); float x = d - target; e += x * x; if (d < inner) e += 8f * (inner - d) * (inner - d); }
                if (palm != null)
                    foreach (var m in palm.mcp)
                    {   // 거리만 보면 손등 쪽 · 손바닥뼈 속 축도 같은 값이 나온다 → 부호로 막는다
                        Vector3 an = aa.normalized, q = cc + an * Vector3.Dot(m - cc, an);
                        float s = Vector3.Dot(q - m, palm.n);
                        if (s < palm.want) e += 30f * (palm.want - s) * (palm.want - s);
                        if (s > palm.want + palm.over) e += 30f * (s - palm.want - palm.over) * (s - palm.want - palm.over); // 7차: 손가락 끝 고리 쪽으로 멀어지지 않게
                    }
                if (palm != null)
                {   // 7차: 손바닥 가운데(손목~마디 줄 가운데)에서도 같은 위쪽 한계
                    Vector3 an = aa.normalized, q = cc + an * Vector3.Dot(palm.mid - cc, an);
                    float s = Vector3.Dot(q - palm.mid, palm.n);
                    if (s > palm.want + palm.over) e += 30f * (s - palm.want - palm.over) * (s - palm.want - palm.over);
                }
                if (palm != null)
                {   // 힘주어 쥘 때 봉은 뿌리 관절 줄보다 조금 손목 쪽(손바닥 안)에 놓인다(약한 선호). 손가락 끝 고리에 걸리지 않게
                    Vector3 an = aa.normalized, q = cc + an * Vector3.Dot(palm.row - cc, an);
                    float x = Vector3.Dot(q - palm.row, palm.d) - palm.dWant; e += 6f * x * x;
                }
                return e;
            };
            a = a.normalized;
            float step = target * 0.5f, ang = 12f, cur = cost(c, a);
            for (int it = 0; it < 60 && (step > target * 0.01f || ang > 0.2f); it++)
            {
                Vector3 u = Vector3.Cross(a, Mathf.Abs(a.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(a, u);
                bool moved = false;
                foreach (var dc in new[] { u, -u, v, -v })
                {
                    var nc = c + dc * step; float e = cost(nc, a);
                    if (e < cur) { cur = e; c = nc; moved = true; }
                }
                foreach (var ax in new[] { u, -u, v, -v })
                {
                    var na = Quaternion.AngleAxis(ang, ax) * a; float e = cost(c, na);
                    if (e < cur) { cur = e; a = na.normalized; moved = true; }
                }
                if (!moved) { step *= 0.5f; ang *= 0.5f; }
            }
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
        //   나머지 비틀기와 꺾임은 손목이 받는다(한 관절에 90° 비틀림이 몰리지 않게). 기절하면 풀어 주먹 그대로.
        //   싸우는 중(2026-12-29부터)은 풀지 않고 전투 방향(CombatWant)으로 바꾼다 — 예전엔 풀어서 봉이 몸 앞을 가로질러 눕거나 걸을 때 몸 뒤로 숨었다.
        /// <summary>봉 끝 방향: 아래팔 선 f에서 앞(fwd)으로 angle°, 바깥(right)으로 outward 비율. 시험 도구가 후보값을 견줄 때도 쓴다</summary>
        public static Vector3 BatonWant(Vector3 f, Vector3 fwd, Vector3 right, float angle, float outward)
        {
            Vector3 fp = Vector3.ProjectOnPlane(fwd, f).normalized, rp = Vector3.ProjectOnPlane(right, f).normalized;
            float th = angle * Mathf.Deg2Rad;
            return (f * Mathf.Cos(th) + fp * Mathf.Sin(th) + rp * outward).normalized;
        }
        /// <summary>2026-12-25 Fable 검사 「봉 밑동이 새끼손가락 쪽으로 안 나온다 — 중지 · 약지 · 새끼가 빈 주먹」: 봉 기준점이 손잡이 밑동이라 봉 전체가 검지 쪽에만 있었다.
        /// 밑동(봉 +Z 끝)이 새끼 뿌리 관절에서 축을 따라 2.5cm 바깥에 오게 봉을 축 방향으로 옮긴다</summary>
        void FitButt()
        {
            var little = anim.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            if (baton == null || little == null) return;
            var bt = baton.transform;
            Vector3 ax = bt.TransformDirection(Vector3.back).normalized; // 봉 끝(검지 쪽) 방향
            float zMax = -1e9f; Vector3 butt = bt.position;
            foreach (var mf in baton.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var bb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 w = mf.transform.TransformPoint(bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                    float z = bt.InverseTransformPoint(w).z;
                    if (z > zMax) { zMax = z; butt = w; }
                }
            }
            float buttProj = Vector3.Dot(butt - little.position, ax);
            float delta = -(supHand && anatGrip ? VestButtOut : 0.015f) * worldScale - buttProj; // Fable: 마개가 새끼 아래로 1~2cm만. 8차 2번: 조끼는 4cm(끝 마개와 새끼가 붙음)
            bt.position += ax * delta;
            batonGripLocal = bt.localPosition - hand.InverseTransformVector(hand.rotation * batonAxisLocal) * (BatonSlide * worldScale);
            GripFit += $"밑동 옮김 {delta / Mathf.Max(1e-4f, worldScale) * 100f:0.0}cm ";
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
        public bool SupportHanded => supHand; // 8차: 조끼(사람 손)인지 — GuardPistol 받침손 새 찾기를 조끼에만

        public static bool WristLimit8 = true;
        /// <summary>8차: 손목 세 축을 주어진 범위로(굽힘 · 젖힘 · 새끼 쪽 · 엄지 쪽 · 비틀림 절댓값, 도). 손 회전만 바꾼다</summary>
        static void LimitWrist(ArmJoints aj, float flexHi, float extHi, float ulnHi, float radHi, float pronHi, float w)
        {
            if (aj == null || aj.hand == null || w <= 0.001f || !aj.Measure(out ArmJoints.Angles A)) return;
            var B = A; B.flex = Mathf.Clamp(A.flex, -extHi, flexHi); B.dev = Mathf.Clamp(A.dev, -radHi, ulnHi); B.pron = Mathf.Clamp(A.pron, -pronHi, pronHi);
            if (Mathf.Abs(B.flex - A.flex) + Mathf.Abs(B.dev - A.dev) + Mathf.Abs(B.pron - A.pron) < 0.1f) return;
            if (aj.Compose(B, out Quaternion q)) aj.hand.rotation = Quaternion.Slerp(aj.hand.rotation, q, w);
        }

        void CarryBaton(bool down)
        {
            if (hand == null || lowerArm == null) return;
            bool fight = combat != null && combat.Engaged;
            carryW = Mathf.MoveTowards(carryW, down ? 0f : 1f, Time.deltaTime * 3f);
            fightW = Mathf.MoveTowards(fightW, fight ? 1f : 0f, Time.deltaTime * 3f); // 순찰 방향 ↔ 전투 방향 0.33초에 걸쳐
            if (carryW < 0.001f) return;
            float w = Mathf.SmoothStep(0f, 1f, carryW), fk = Mathf.SmoothStep(0f, 1f, fightW);
            if (upperArm != null && ArmOut != 0f && fk < 0.999f)
            {   // 팔 벌림은 걸을 때 손이 허벅지에 묻히지 않게 하려는 것: 싸움 클립 팔에는 넣지 않는다
                Vector3 arm = hand.position - upperArm.position, ax = Vector3.Cross(arm, transform.right);
                if (ax.sqrMagnitude > 1e-8f) upperArm.rotation = Quaternion.AngleAxis(ArmOut * w * (1f - fk), ax.normalized) * upperArm.rotation;
            }
            TurnBaton(w, fk);
            if (armJ != null && (fk > 0.001f || anatGrip)) armJ.Clamp(anatGrip ? w : fk * w); // 싸움 방향은 손목 세 축 사람 한계 안. 조끼(사람 손)는 순찰 때도(14:09 측정 새끼 쪽 56 · 뒤침 77도로 손목이 꺾여 보임)
            // 중무장: 싸우는 중 왼손도 느슨한 주먹(사진 guardhand/after/중무장_전투대기_왼손앞비스듬: 엄지 · 검지를 벌려 허공을 집음). 권총을 뽑으면 GuardPistol(970)이 뽑힌 만큼 덮어쓴다
            if (supHand && leftRelax.Count > 0 && fk < 0.999f) { float rw = w * (1f - fk); foreach (var j in leftRelax) j.bone.localRotation = Quaternion.Slerp(j.bone.localRotation, j.grip, rw); } // 8차 1번: 평소 왼손 반쯤 쥔 갈퀴 → 힘 뺀 손
            if (WristLimit8 && fk < 0.999f)
            {   // 8차 4 · 5번: 순찰 손목. 조끼 오른손 젖힘 64 → 35 이하, 왼손 굽힘 30 이하(Fable c_조끼_평소걷기). 중무장 새끼 쪽 37~39 → 30(소매 · 보호대 겹침)
                float pw = w * (1f - fk);
                if (supHand) { LimitWrist(armJ, 75f, 35f, 35f, 20f, 85f, pw); if (armL == null && anim != null && anim.isHuman) armL = ArmJoints.Build(anim, false); LimitWrist(armL, 30f, 65f, 35f, 20f, 85f, pw); }
                else LimitWrist(armJ, 75f, 65f, 30f, 20f, 85f, pw);
            }
            if (fk > 0.001f) LeftFist(fk * w); // 7차: 조끼도(편 손 기준 사람 각 주먹, MeasureLeftFist). 휘두르기(965) 왼손도 같은 주먹으로 가 치켜듦 첫 순간 갈퀴 손이 안 생긴다
            if (supHand && anatGrip && armJ != null && w > 0.001f && armJ.Measure(out ArmJoints.Angles A0) && Mathf.Abs(A0.pron) > VestTwistMax)
            {   // 7차: 조끼 손목 비틀림(전투대기 뒤침 82~84도)을 VestTwistMax 안으로
                A0.pron = Mathf.Clamp(A0.pron, -VestTwistMax, VestTwistMax);
                if (armJ.Compose(A0, out Quaternion q0)) hand.rotation = Quaternion.Slerp(hand.rotation, q0, w);
            }
        }

        /// <summary>싸우는 중 봉 끝 방향: 몸 앞 · CombatTipUp도 위 · 조금 바깥을 아래팔 선 f에 맞춰 고친 방향(아래팔과의 각 CombatWristMin~Max)</summary>
        Vector3 CombatWant(Vector3 f)
        {
            Vector3 F = transform.forward, R = transform.right, U = Vector3.up;
            float e = CombatTipUp * Mathf.Deg2Rad;
            Vector3 d0 = (F * Mathf.Cos(e) + U * Mathf.Sin(e) + R * CombatOutward).normalized;
            Vector3 p = Vector3.ProjectOnPlane(d0 + U * 0.35f, f);
            if (p.sqrMagnitude < 1e-6f) p = Vector3.ProjectOnPlane(F, f);
            if (p.sqrMagnitude < 1e-6f) return d0;
            p.Normalize();
            float a = Mathf.Clamp(Vector3.Angle(f, d0), CombatWristMin, CombatWristMax) * Mathf.Deg2Rad;
            return (f * Mathf.Cos(a) + p * Mathf.Sin(a)).normalized;
        }

        /// <summary>권총을 뽑는 동안 봉 든 오른팔을 몸 옆으로 내린다(싸움 자세로 옆에 벌린 채 굳어 있으면 마네킹처럼 보인다). GuardPistol이 부른다</summary>
        public void HoldLow(float w)
        {
            if (w <= 0f || dropped || hand == null || lowerArm == null || upperArm == null || baton == null) return;
            Vector3 F = transform.forward, R = transform.right;
            void Aim(Transform b, Transform to, Vector3 d) { b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(to.position - b.position, d), w) * b.rotation; }
            Aim(upperArm, lowerArm, Vector3.down + R * 0.30f - F * 0.14f);
            Aim(lowerArm, hand, Vector3.down + R * 0.10f + F * 0.38f);
            TurnBaton(w);
        }

        Transform hips; Vector3 stowP; Quaternion stowR; float stow;
        /// <summary>시험용: 봉이 허리 고리에 꽂힌 정도(1 = 꽂힘)</summary>
        public float Stowed => stow;
        /// <summary>손에 든 봉에서 허리 고리 자리까지(세계 좌표). 봉을 쥔 손이 이만큼 따라가 꽂는다</summary>
        public Vector3 StowDelta => dropped || baton == null || hips == null ? Vector3.zero : hips.TransformPoint(stowP) - baton.transform.position;
        /// <summary>두 손으로 겨누는 동안 봉을 오른쪽 허리 고리에 꽂는다(1 = 꽂힘, 0 = 손에). GuardPistol이 매 프레임 부른다</summary>
        public void Stow(float w)
        {
            if (dropped || baton == null || hand == null || hips == null || (w <= 0f && stow <= 0f)) return;
            stow = w; ApplySlide(); var bt = baton.transform; bt.localRotation = Quaternion.FromToRotation(Vector3.back, batonAxisLocal);
            if (w > 0f) bt.SetPositionAndRotation(Vector3.Lerp(bt.position, hips.TransformPoint(stowP), w), Quaternion.Slerp(bt.rotation, hips.rotation * stowR, w));
        }

        void TurnBaton(float w, float fk = 0f)
        {
            Vector3 f = hand.position - lowerArm.position;
            if (f.sqrMagnitude < 1e-6f) return;
            f.Normalize();
            Vector3 fp = Vector3.ProjectOnPlane(transform.forward, f);
            bool carryOk = fp.sqrMagnitude >= 1e-4f;
            if (!carryOk && fk <= 0.001f) return;
            Vector3 want = carryOk ? BatonWant(f, transform.forward, transform.right, BatonForwardAngle, BatonOutward) : CombatWant(f);
            if (fk > 0.001f) want = Vector3.Slerp(want, CombatWant(f), fk).normalized;
            Vector3 a = hand.TransformDirection(batonAxisLocal).normalized;
            float tw = Vector3.SignedAngle(Vector3.ProjectOnPlane(a, f), Vector3.ProjectOnPlane(want, f), f);
            lowerArm.rotation = Quaternion.AngleAxis(tw * 0.5f * w, f) * lowerArm.rotation;
            a = hand.TransformDirection(batonAxisLocal).normalized;
            hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, want), w) * hand.rotation;
        }

        // 2026-12-26 Fable 8차 97_1 「봉이 손에서 떨어져 떠 보임」: 숨통 끊기는 느린 화면(시간 배율 0.35)인데 쓰러짐 판정과 동시에 봉을 놓아,
        // 아직 서 있는 경비의 편 손 옆에 봉이 1초 넘게 떠 있었다(기록: 손-봉 8cm → 72cm, 손가락 80~95도 펴짐).
        // → 쓰러짐 판정 뒤에도 DropHold초(게임 시간) 동안은 쥔 채로 두고, 그 전에라도 손이 처음 높이의 DropHandFall배 아래로 내려가면(몸이 무너짐) 놓는다.
        //   허리 고리에 꽂혀 있던 봉(권총 겨눔 중)은 예전처럼 바로 떨어진다.
        public static float DropHold = 0.45f, DropHandFall = 0.62f;
        float koT = -1f, koHandY;
        bool ReadyToDrop()
        {
            if (stow > 0.5f || hand == null) return true;
            float y = hand.position.y - transform.position.y;
            if (koT < 0f) { koT = 0f; koHandY = y; }
            koT += Time.deltaTime;
            return koT >= DropHold || y < koHandY * DropHandFall;
        }

        // ---------------- 매 프레임 ----------------
        void LateUpdate()
        {
            bool down = guard != null && guard.IsKnockedOut;
            if (baton != null && !Mathf.Approximately(appliedSlide, BatonSlide)) ApplySlide();
            if (down && baton != null && !dropped && ReadyToDrop()) DropBaton();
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
            if (lit && beam != null) LimitNearBeam();
        }

        // 2026-12-21 재검사(21번): 맞붙어 싸울 때 손전등(400cd)이 50cm 앞 주인공 몸을 1600lx로 비춰 옷이 하얗게 날아가고
        // 그림의 어두운 무늬만 검은 조각으로 남았다 → 주인공이 NearDist보다 가까우면 몸에 닿는 밝기가 NearDist에서와 같게 줄인다
        public static float NearDist = 6f, NearFloor = 0.03f;
        static PlayerController nearPlayer;
        void LimitNearBeam()
        {
            if (nearPlayer == null) nearPlayer = FindAnyObjectByType<PlayerController>();
            float k = 1f;
            if (nearPlayer != null)
            {
                Vector3 to = nearPlayer.transform.position + Vector3.up * 1.1f - beam.transform.position;
                float d = to.magnitude;
                if (d < NearDist && Vector3.Angle(beam.transform.forward, to) < beam.spotAngle * 0.5f + 15f)
                    k = Mathf.Max(NearFloor, (d * d) / (NearDist * NearDist));
            }
            beam.intensity = LightCandela * k;
        }
    }
}

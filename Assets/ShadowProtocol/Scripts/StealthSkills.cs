using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 잠입 액션 기술(2026-12-11 사용자 지시 "액션의 재미 요소, 같은 장르의 재미를 잘 섞어서"):
    /// - <b>고스트 비전</b>(Q 누르고 있기): 세상의 색이 빠지고, 벽 너머 경비는 주황, 목표·쪽지는 금빛으로 겹쳐 보인다.
    ///   잠입 장르의 "감각 모드". 경로를 짜는 재미 — 어디에 누가 있는지 보고 움직인다.
    /// - <b>휘파람</b>(Z): 8 m 소리를 내 가까운 경비를 그 자리로 부른다. 모퉁이에서 불러 등 뒤 제압(E)으로 잇는 유인 놀이.
    /// - 자동 잠행 자세(PlayerController)가 처음 켜질 때 한 번 안내한다.
    /// 씬을 고치지 않도록 GameManager가 있는 씬이 열리면 스스로 생긴다. 겹쳐 그리기 재질은 Resources(SP_GhostGuard/SP_GhostTarget, ScenePolish가 만든다).
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public class StealthSkills : MonoBehaviour
    {
        public static StealthSkills Instance { get; private set; }
        public static bool VisionActive { get; private set; }
        /// <summary>시험·촬영용: 키 없이 고스트 비전을 켠다</summary>
        public static bool ForceVision;
        public float whistleRadius = 15f, whistleCooldown = 4f; // 2026-12-26 Fable 8차 7번: 8m(벽 너머 4m) → 15m(벽 너머 약 8m, 경비 wallMuffle 0.55)
        public float WhistleReady => Mathf.Clamp01(1f - (nextWhistle - Time.time) / whistleCooldown);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Ensure();
            // 다시 시작 · 다음 밤으로 씬을 다시 불러와도 생기게(2026-12-24: 첫 판 뒤로 사라져 휘파람 · 고스트 비전이 듣지 않았다)
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => Ensure();

        static void Ensure()
        {
            if (Instance != null || FindAnyObjectByType<GameManager>() == null) return;
            new GameObject("StealthSkills").AddComponent<StealthSkills>();
        }

        GameManager gm;
        PlayerController player;
        Volume look;
        GhostVisionPass pass;
        AudioSource src;
        AudioClip whistleClip;
        float nextWhistle, rescan, weight;
        bool visionTipShown;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) { Instance = null; VisionActive = false; } }

        void Start()
        {
            gm = GameManager.Instance;
            player = gm != null ? gm.player : FindAnyObjectByType<PlayerController>();

            // 색 빠짐 + 가장자리 어둡게(감각 모드)
            var go = new GameObject("GhostVision_Look");
            go.transform.SetParent(transform, false);
            look = go.AddComponent<Volume>();
            look.isGlobal = true; look.priority = 25f; look.weight = 0f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            var adj = p.Add<ColorAdjustments>(true);
            adj.saturation.Override(-45f); adj.postExposure.Override(0.25f); adj.contrast.Override(-5f); // -75는 겹쳐 그린 주황까지 빼 흰 덩어리로 만들었다
            // 2026-12-11 플레이 점검: 노출 -0.45면 어두운 야드의 바닥·벽이 까맣게 사라져 비전을 켜도 길이 안 보였다 →
            // 슈트 센서가 어둠을 끌어올리는 것으로: 노출 +0.25, 대비 -5, 중간 밝기 감마 +0.3(검정은 남기고 어두운 면을 드러냄)
            var lgg = p.Add<LiftGammaGain>(true);
            lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0.3f));
            adj.colorFilter.Override(new Color(0.78f, 0.88f, 1f));
            var vig = p.Add<Vignette>(true);
            vig.intensity.Override(0.38f); vig.smoothness.Override(0.5f); vig.color.Override(new Color(0.02f, 0.05f, 0.1f));
            look.profile = p;

            // 벽 너머 겹쳐 그리기
            var guardMat = Resources.Load<Material>("SP_GhostGuard");
            var targetMat = Resources.Load<Material>("SP_GhostTarget");
            if (guardMat != null && targetMat != null)
            {
                var cpv = gameObject.AddComponent<CustomPassVolume>();
                cpv.isGlobal = true;
                cpv.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
                pass = (GhostVisionPass)cpv.AddPassOfType(typeof(GhostVisionPass));
                pass.name = "GhostVision";
                pass.guardMat = guardMat; pass.targetMat = targetMat;
                // 2026-12-26 Fable 6차 8번 「기록판이 하얗게 타서 글자 안 보임」(48) · 7차 9번 「목표 상자가 통째로 노란 발광 덩어리 → 윤곽만」(40_2):
                // 목표 면은 발광 0.1배로 옅게 채우고, 윤곽(상자 모서리 선)만 원래 밝기로 그린다(GhostVisionPass)
                var dim = new Material(targetMat) { name = "SP_GhostTarget_Fill" };
                if (dim.HasProperty("_EmissiveColor")) dim.SetColor("_EmissiveColor", targetMat.GetColor("_EmissiveColor") * GhostVisionPass.FillScale);
                if (dim.HasProperty("_EmissionColor")) dim.SetColor("_EmissionColor", targetMat.GetColor("_EmissionColor") * GhostVisionPass.FillScale);
                pass.fillMat = dim;
            }
            else Debug.LogWarning("[ShadowProtocol] 고스트 비전 재질 없음(Resources/SP_GhostGuard·SP_GhostTarget) — 색 빠짐만 쓴다");

            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 0f; src.volume = 0.55f;
            whistleClip = VarcoSound.First("whistle");
        }

        bool CanAct => gm != null && GameManager.GameplayActive && player != null && player.InputEnabled && !player.UseVirtualInput
                       && !(GameUI.Instance != null && GameUI.Instance.PuzzleOpen);

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool want = (ForceVision && gm != null && GameManager.GameplayActive) || (CanAct && Input.GetKey(KeyCode.Q));
            if (want && !VisionActive) VarcoSound.PlayUI("ghost_vision", 0.5f);
            VisionActive = want;
            weight = Mathf.MoveTowards(weight, want ? 1f : 0f, dt * (want ? 6f : 4f));
            if (look != null) look.weight = weight;
            if (pass != null)
            {
                pass.on = weight > 0.35f;
                if (ForceVision && pass.on && rescan > 0.45f) rescan = 0f; // 강제로 켠 첫 프레임에도 대상이 차 있게
                if (pass.on && (rescan -= dt) <= 0f) { rescan = 0.5f; Collect(); }
                // 2026-12-26 Fable 4차 6번 「기록판 4~10m에서 컨테이너를 한 바퀴 돎」: 목표 10m 안이면 Q 없이도 목표만 고스트 비전 빛으로 그린다(벽 너머도 보임)
                bool glow = !pass.on && GoalGlowAt.HasValue && !Chapters.ChapterObjective.AnyBusy && Time.time >= Chapters.ChapterObjective.GlowQuietUntil; // 8차 5번(69, 27_2): 목표 동작 중 · 직후에는 그리지 않는다
                if (glow)
                {
                    if (!pass.goalOnly || (glowRescan -= dt) <= 0f) { glowRescan = 0.5f; CollectGoal(GoalGlowAt.Value); }
                    pass.on = true;
                }
                else if (pass.goalOnly) rescan = 0f; // 고스트 비전으로 바뀌면 바로 다시 모은다
                pass.goalOnly = glow;
            }
            if (want && !visionTipShown && !TutorialStage.Active) // 2026-12-27 10차: 연습 중 쓴 고스트 비전은 이야기 판단(확신도)에 넣지 않는다
            {
                visionTipShown = true;
                StoryDirector.Evidence(4, "벽 너머 경비를 보는 듯 피해 감 — 탐지 장비 보유", "vision");
            }

            if (CanAct && Input.GetKeyDown(KeyCode.Z)) Whistle();

        }

        /// <summary>GameUI가 매 프레임 정한다: 최종 목표가 10m 안이면 그 자리, 아니면 null</summary>
        public static Vector3? GoalGlowAt;
        float glowRescan;
        /// <summary>시험 기록용: 목표 빛으로 그리는 렌더러 수(목표만 그릴 때)</summary>
        public static int GoalGlowCount;
        void CollectGoal(Vector3 at)
        {
            pass.guards.Clear(); pass.targets.Clear();
            foreach (var o in FindObjectsByType<Chapters.ChapterObjective>())
                if ((o.transform.position - at).sqrMagnitude < 9f) foreach (var r in o.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r);
            foreach (var gz in FindObjectsByType<GoalZone>())
                if (gz.visual != null && (gz.transform.position - at).sqrMagnitude < 9f) foreach (var r in gz.visual.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r);
            GoalGlowCount = pass.targets.Count;
        }

        /// <summary>마지막 휘파람을 들은 경비 수(시험 기록용)</summary>
        public static int LastWhistleHeard;

        // ---------------- 휘파람 ----------------
        public bool Whistle()
        {
            if (player == null || Time.time < nextWhistle) return false;
            nextWhistle = Time.time + whistleCooldown;
            GuardAI.WhistleNoise = true; // 2026-12-26 Fable 4차 3번: 휘파람은 조사만
            GuardAI.WhistleHeard.Clear();
            try
            {
                // 2026-12-27 Fable 9차 6번 「휘파람 한 번에 6명 전원」: 먼저 들을 경비를 세고(움직이지 않음), 가까운 GuardAI.WhistleMaxGuards명만 오게 한다
                GuardAI.WhistleDryRun = true;
                NoiseSystem.Emit(player.transform.position, whistleRadius, player.gameObject);
                GuardAI.WhistleDryRun = false;
                Vector3 me = player.transform.position;
                GuardAI.WhistleHeard.Sort((a, b) => (a.transform.position - me).sqrMagnitude.CompareTo((b.transform.position - me).sqrMagnitude));
                var allow = new System.Collections.Generic.HashSet<GuardAI>();
                foreach (var g in GuardAI.WhistleHeard) { if (allow.Count >= GuardAI.WhistleMaxGuards) break; if (g != null && !g.IsKnockedOut) allow.Add(g); }
                GuardAI.WhistleAllowed = allow;
                GuardAI.WhistleHeard.Clear();
                NoiseSystem.Emit(player.transform.position, whistleRadius, player.gameObject);
            }
            finally { GuardAI.WhistleNoise = false; GuardAI.WhistleDryRun = false; GuardAI.WhistleAllowed = null; }
            // 2026-12-26 Fable 6차 6번 「16~26m · 벽 너머 8m에서 반응 · 표시가 없어 되는 기능인지 모름」(17, 63): 실제로 들은 경비만 세고(벽 너머 감쇠 포함),
            // 들은 경비마다 소리 난 곳으로 걸어오는 길을 바닥 화살 선으로 보인다(머리 위 「?」는 GuardStatusIndicator가 띄운다)
            int heard = 0;
            foreach (var g in GuardAI.WhistleHeard)
            {
                if (g == null || g.IsKnockedOut) continue;
                heard++;
                WhistleRing.Path(g.transform.position, player.transform.position, 3.5f);
            }
            if (heard > 0 && !TutorialStage.Active) Challenges.WhistleLures++; // 2026-12-27 10차: 연습 중 휘파람은 도전 과제에 넣지 않는다
            if (src != null && whistleClip != null) src.PlayOneShot(whistleClip);
            // 2026-12-26 Fable 8차 7번 「범위 안에 경비가 없으면 처음 쓸 때부터 안내」: 위쪽 알림이 다른 알림에 덮여도 보이게 자막에도 적는다
            GuardDirector.Say(StoryDirector.Self + (heard > 0 ? "♪ 휘이익—" : $"♪ 휘이익— <color=#9FB4BF>(들리는 {whistleRadius:0}m 안에 경비 없음)</color>"), heard > 0 ? 1.6f : 3f);
            // 2026-12-25 Fable 평가 「휘파람 들리는 범위 표시(20m 경비가 안 옴)」: 바닥에 들리는 범위(반지름 whistleRadius)를 1.6초 그리고, 몇 명이 들었는지 알린다
            WhistleRing.Show(player.transform.position, whistleRadius, 3.2f); // 6차 6번: 1.6 → 3.2초
            LastWhistleHeard = heard;
            if (GameManager.Instance != null) GameManager.Instance.ShowBanner(heard > 0 ? $"휘파람: 경비 {heard}명이 듣고 이쪽으로 온다" : $"휘파람: 들리는 거리 {whistleRadius:0}m(벽 너머 {whistleRadius * 0.55f:0}m) 안에 경비 없음", 3.5f);
            if (heard > 0 && !TutorialStage.Active) StoryDirector.Evidence(5, "휘파람으로 경비를 유인 — 순찰 패턴 숙지", "whistle"); // 2026-12-26 Fable 7차 9번(87): 아무도 못 들었는데 「유인」 분석이 떴다 → 실제로 들은 경비가 있을 때만
            return true;
        }

        // ---------------- 겹쳐 그릴 대상 ----------------
        void Collect()
        {
            pass.guards.Clear(); pass.targets.Clear();
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                foreach (var r in g.GetComponentsInChildren<Renderer>())
                    if (r is SkinnedMeshRenderer || (r is MeshRenderer && r.GetComponentInParent<GuardStatusIndicator>() == null && r.GetComponentInParent<VisionCone>() == null))
                        pass.guards.Add(r);
            }
            bool taken = gm != null && gm.HasData;
            if (!taken)
                foreach (var gz in FindObjectsByType<GoalZone>())
                    if (gz.visual != null) foreach (var r in gz.visual.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r);
            foreach (var note in FindObjectsByType<CodeNote>())
                if (!note.IsRead && note.Available) // 8차: 첫째 · 둘째 밤에는 암호 쪽지를 비추지 않는다
                    foreach (var r in note.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r); // 2026-12-28 A묶음 3번: 주석에 먹혀 쪽지가 한 번도 비치지 않았다(그 대신 다음 줄 던질 물건 반복이 if 몸체가 됐다)
            foreach (var t in FindObjectsByType<ThrowablePickup>())
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r);
        }
    }

    /// <summary>고스트 비전 겹쳐 그리기: 정한 렌더러만 깊이 검사 없이(재질의 ZTest Always) 가산으로 한 번 더 그린다.</summary>
    [System.Serializable]
    public class GhostVisionPass : CustomPass
    {
        [System.NonSerialized] public bool on;
        /// <summary>목표만 그린다(경비는 그리지 않는다)</summary>
        [System.NonSerialized] public bool goalOnly;
        [System.NonSerialized] public Material guardMat, targetMat, fillMat;
        /// <summary>목표 면 채움 밝기(윤곽 선 대비 배율)</summary>
        public const float FillScale = 0.1f;
        /// <summary>윤곽 선 굵기(m)</summary>
        const float EdgeWidth = 0.014f;
        static Mesh cube;
        [System.NonSerialized] public readonly List<Renderer> guards = new List<Renderer>();
        [System.NonSerialized] public readonly List<Renderer> targets = new List<Renderer>();

        protected override void Execute(CustomPassContext ctx)
        {
            if (!on) return;
            CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer, ctx.cameraDepthBuffer, ClearFlag.None);
            if (!goalOnly) Draw(ctx.cmd, guards, guardMat);
            if (fillMat == null) { Draw(ctx.cmd, targets, targetMat); return; }
            Draw(ctx.cmd, targets, fillMat);
            DrawEdges(ctx.cmd, targets, targetMat);
        }

        static readonly Vector3[] corner = new Vector3[8];
        static readonly int[] edgePairs = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };

        /// <summary>목표 렌더러마다 (메시 자기 축 기준) 상자 모서리 12개를 굵기 EdgeWidth의 얇은 막대로 그린다 — 벽 너머로도 보이는 윤곽</summary>
        static void DrawEdges(CommandBuffer cmd, List<Renderer> list, Material m)
        {
            if (m == null) return;
            int p = m.FindPass("ForwardOnly");
            if (p < 0) return;
            if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (cube == null) return;
            foreach (var r in list)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                Vector3 sz = r.bounds.size;
                if (Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z)) < 0.12f) continue; // 손잡이 · 나사 같은 작은 조각은 윤곽을 긋지 않는다(선이 엉켜 덩어리처럼 보임)
                var mf = r.GetComponent<MeshFilter>();
                Bounds b; Matrix4x4 w;
                if (mf != null && mf.sharedMesh != null) { b = mf.sharedMesh.bounds; w = r.transform.localToWorldMatrix; }
                else { b = r.bounds; w = Matrix4x4.identity; }
                Vector3 c = b.center, e = b.extents;
                for (int i = 0; i < 8; i++)
                    corner[i] = w.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                for (int k = 0; k < edgePairs.Length; k += 2)
                {
                    Vector3 a = corner[edgePairs[k]], d = corner[edgePairs[k + 1]] - a;
                    float len = d.magnitude;
                    if (len < 0.01f) continue;
                    var mat = Matrix4x4.TRS(a + d * 0.5f, Quaternion.LookRotation(d / len, Mathf.Abs(d.y) > len * 0.9f ? Vector3.forward : Vector3.up), new Vector3(EdgeWidth, EdgeWidth, len + EdgeWidth));
                    cmd.DrawMesh(cube, mat, m, 0, p);
                }
            }
        }

        static void Draw(CommandBuffer cmd, List<Renderer> list, Material m)
        {
            if (m == null) return;
            int p = m.FindPass("ForwardOnly");
            if (p < 0) return;
            foreach (var r in list)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                int subs = r.sharedMaterials.Length;
                for (int i = 0; i < subs; i++) cmd.DrawRenderer(r, m, i, p);
            }
        }
    }
}

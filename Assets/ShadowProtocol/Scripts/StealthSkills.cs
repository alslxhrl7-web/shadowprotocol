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
        public float whistleRadius = 8f, whistleCooldown = 4f;
        public float WhistleReady => Mathf.Clamp01(1f - (nextWhistle - Time.time) / whistleCooldown);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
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
        bool autoTipShown, visionTipShown;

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
            }
            else Debug.LogWarning("[ShadowProtocol] 고스트 비전 재질 없음(Resources/SP_GhostGuard·SP_GhostTarget) — 색 빠짐만 쓴다");

            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 0f; src.volume = 0.55f;
            whistleClip = MakeWhistle();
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
            }
            if (want && !visionTipShown)
            {
                visionTipShown = true;
                StoryDirector.Evidence(4, "벽 너머 경비를 보는 듯 피해 감 — 탐지 장비 보유", "vision");
            }

            if (CanAct && Input.GetKeyDown(KeyCode.Z)) Whistle();

            // 자동 잠행 자세 첫 안내
            if (!autoTipShown && player != null && player.AutoCrouching && GameManager.GameplayActive && GameUI.Instance != null)
            {
                autoTipShown = true;
                GameUI.Instance.ShowTutorial("<b>경비 근접</b> — 슈트 센서가 알려 저절로 몸을 낮췄다(자동 잠행).\n멀어지면 다시 선다. Ctrl/C 웅크림 고정 · <color=#FFD24D>Q 고스트 비전</color>으로 위치 확인", 7f);
            }
        }

        // ---------------- 휘파람 ----------------
        public bool Whistle()
        {
            if (player == null || Time.time < nextWhistle) return false;
            nextWhistle = Time.time + whistleCooldown;
            NoiseSystem.Emit(player.transform.position, whistleRadius, player.gameObject);
            // 도전 과제 「휘파람 연주자」: 소리가 닿는 거리에 깨어 있는 경비가 있으면 불러낸 것으로 센다
            foreach (var g in GuardAI.All)
                if (g != null && !g.IsKnockedOut && Vector3.Distance(g.transform.position, player.transform.position) <= whistleRadius) { Challenges.WhistleLures++; break; }
            if (src != null && whistleClip != null) src.PlayOneShot(whistleClip);
            GuardDirector.Say(StoryDirector.Self + "♪ 휘이익—", 1.6f);
            StoryDirector.Evidence(5, "휘파람으로 경비를 유인 — 순찰 패턴 숙지", "whistle");
            return true;
        }

        /// <summary>두 번 올라가는 짧은 휘파람(사인파 + 살짝 떨림, 바람 소리 섞음)</summary>
        static AudioClip MakeWhistle()
        {
            const int rate = 44100; float len = 0.62f;
            int n = (int)(rate * len);
            var data = new float[n];
            var rng = new System.Random(7);
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                bool first = t < 0.26f;
                float lt = first ? t / 0.26f : (t - 0.3f) / 0.32f;
                float f = first ? Mathf.Lerp(1650f, 2350f, Mathf.SmoothStep(0, 1, lt)) : Mathf.Lerp(1500f, 2600f, Mathf.SmoothStep(0, 1, Mathf.Clamp01(lt)));
                f *= 1f + 0.006f * Mathf.Sin(t * 2f * Mathf.PI * 7f);
                ph += 2 * System.Math.PI * f / rate;
                float env = first ? Mathf.Sin(Mathf.Clamp01(lt) * Mathf.PI) : (t < 0.3f ? 0f : Mathf.Sin(Mathf.Clamp01(lt) * Mathf.PI) * Mathf.Pow(1f - Mathf.Clamp01(lt) * 0.4f, 1f));
                float breath = ((float)rng.NextDouble() * 2f - 1f) * 0.06f;
                data[i] = (float)System.Math.Sin(ph) * 0.42f * env + breath * env;
            }
            var c = AudioClip.Create("Whistle", n, 1, rate, false);
            c.SetData(data, 0);
            return c;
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
                if (!note.IsRead) foreach (var r in note.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r);
            foreach (var t in FindObjectsByType<ThrowablePickup>())
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>()) pass.targets.Add(r);
        }
    }

    /// <summary>고스트 비전 겹쳐 그리기: 정한 렌더러만 깊이 검사 없이(재질의 ZTest Always) 가산으로 한 번 더 그린다.</summary>
    [System.Serializable]
    public class GhostVisionPass : CustomPass
    {
        [System.NonSerialized] public bool on;
        [System.NonSerialized] public Material guardMat, targetMat;
        [System.NonSerialized] public readonly List<Renderer> guards = new List<Renderer>();
        [System.NonSerialized] public readonly List<Renderer> targets = new List<Renderer>();

        protected override void Execute(CustomPassContext ctx)
        {
            if (!on) return;
            CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer, ctx.cameraDepthBuffer, ClearFlag.None);
            Draw(ctx.cmd, guards, guardMat);
            Draw(ctx.cmd, targets, targetMat);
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

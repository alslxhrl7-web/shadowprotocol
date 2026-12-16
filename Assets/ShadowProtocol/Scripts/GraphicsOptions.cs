using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 그래픽 설정(2026-12-12): 해상도 · 창 모드 · 품질 4단계 · 수직 동기화 · 프레임 제한. PlayerPrefs 저장.
    /// 품질 단계는 QualitySettings 6단계가 모두 같은 HDRP 에셋을 써서 실제로는 텍스처 · LOD만 달랐다 →
    /// 카메라 프레임 설정으로 무거운 효과(SSGI · SSR · 볼류메트릭 · SSAO · 접촉 그림자 · 모션 블러 · HDRP 물 등)를 단계별로 실제로 끈다.
    /// "높음"은 지금까지의 화면 그대로(카메라 설정을 건드리지 않음).
    /// 자동 시험(-autotest)에서는 저장값을 읽지 않고 "높음"을 쓴다(-gfx-tier N 으로만 바꾼다, 저장하지 않음).
    /// </summary>
    public static class GraphicsOptions
    {
        public static readonly string[] TierNames = { "최저", "낮음", "보통", "높음" };
        public static readonly string[] ModeNames = { "전체 화면", "테두리 없는 창", "창 모드" };
        static readonly FullScreenMode[] Modes = { FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
        public static readonly int[] FpsCaps = { 0, 30, 60, 120, 144 };
        public const int High = 3;

        // 단계별로 끄는 HDRP 프레임 설정(높음은 비움 = 건드리지 않음)
        static readonly FrameSettingsField[][] TierOff =
        {
            new[] { FrameSettingsField.SSGI, FrameSettingsField.SSR, FrameSettingsField.TransparentSSR, FrameSettingsField.Volumetrics, FrameSettingsField.VolumetricClouds,
                    FrameSettingsField.SSAO, FrameSettingsField.ContactShadows, FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField,
                    FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Water },
            new[] { FrameSettingsField.SSGI, FrameSettingsField.SSR, FrameSettingsField.TransparentSSR, FrameSettingsField.Volumetrics, FrameSettingsField.VolumetricClouds,
                    FrameSettingsField.ContactShadows, FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField },
            new[] { FrameSettingsField.SSGI, FrameSettingsField.TransparentSSR, FrameSettingsField.ContactShadows },
            new FrameSettingsField[0],
        };
        static readonly FrameSettingsField[] Managed =
        {
            FrameSettingsField.SSGI, FrameSettingsField.SSR, FrameSettingsField.TransparentSSR, FrameSettingsField.Volumetrics, FrameSettingsField.VolumetricClouds,
            FrameSettingsField.SSAO, FrameSettingsField.ContactShadows, FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField,
            FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Water,
        };
        // QualitySettings 단계(0 Very Low: 텍스처 절반 · LOD 0.3, 1 Low, 2 Medium, 마지막 Ultra = 지금까지의 화면).
        // 시작 단계를 기준으로 삼지 않는다: 유니티 실행 파일은 바꾼 품질 단계를 레지스트리에 기억해서,
        // 최저로 두고 끄면 다음 실행의 "시작 단계"가 최저가 된다(2026-12-12 시험 중 실제로 Low로 굳었다). 시작할 때마다 단계를 다시 맞춘다
        static readonly int[] TierQualityLevel = { 0, 1, 2, -1 };

        static bool loaded, testMode;
        static int tier = High, fpsCap;
        static bool vsync = true;

        public static int Tier { get { Load(); return tier; } }
        public static bool VSync { get { Load(); return vsync; } }
        public static int FpsCap { get { Load(); return fpsCap; } }
        public static bool WaterOn => Tier > 0 && PierRuntime.WaterEnabled;

        static bool HasArg(string a) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), a) >= 0;
        static string ArgValue(string a)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == a) return args[i + 1];
            return null;
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            testMode = HasArg("-autotest");
            if (!testMode)
            {
                tier = Mathf.Clamp(PlayerPrefs.GetInt("sp.gfx.tier", High), 0, High);
                vsync = PlayerPrefs.GetInt("sp.gfx.vsync", 1) == 1;
                fpsCap = PlayerPrefs.GetInt("sp.gfx.fps", 0);
                if (System.Array.IndexOf(FpsCaps, fpsCap) < 0) fpsCap = 0;
            }
            var t = ArgValue("-gfx-tier");
            if (t != null && int.TryParse(t, out int ti)) tier = Mathf.Clamp(ti, 0, High);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Load();
            SceneManager.sceneLoaded += (s, m) => ApplyScene();
            ApplyQuality();
            ApplyScene();
            var go = new GameObject("GraphicsOptions");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<Watcher>();
        }

        public static void SetTier(int t, bool save = true)
        {
            Load();
            tier = Mathf.Clamp(t, 0, High);
            if (save && !testMode) PlayerPrefs.SetInt("sp.gfx.tier", tier);
            ApplyQuality();
            ApplyScene();
            Debug.Log($"[ShadowProtocol] 그래픽 품질: {TierNames[tier]} (QualitySettings {QualitySettings.names[QualitySettings.GetQualityLevel()]}, 끈 효과 {TierOff[tier].Length}개)");
        }

        public static void SetVSync(bool on)
        {
            Load();
            vsync = on;
            if (!testMode) PlayerPrefs.SetInt("sp.gfx.vsync", on ? 1 : 0);
            ApplyFrame();
        }

        public static void SetFpsCap(int cap)
        {
            Load();
            fpsCap = System.Array.IndexOf(FpsCaps, cap) >= 0 ? cap : 0;
            if (!testMode) PlayerPrefs.SetInt("sp.gfx.fps", fpsCap);
            ApplyFrame();
        }

        // ---------------- 해상도 · 창 모드 ----------------

        /// <summary>모니터가 지원하는 해상도(가로×세로 중복 제거, 작은 것부터) + 지금 해상도</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (v.x >= 1024 && v.y >= 600 && !list.Contains(v)) list.Add(v);
            }
            var cur = new Vector2Int(Screen.width, Screen.height);
            if (!list.Contains(cur)) list.Add(cur);
            list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return list;
        }

        public static int CurrentModeIndex()
        {
            int i = System.Array.IndexOf(Modes, Screen.fullScreenMode);
            return i < 0 ? 1 : i;
        }

        /// <summary>해상도 · 창 모드 적용(유니티가 레지스트리에 기억해 다음 실행에도 이어진다)</summary>
        public static void ApplyDisplay(Vector2Int res, int modeIndex)
        {
            modeIndex = Mathf.Clamp(modeIndex, 0, Modes.Length - 1);
            Screen.SetResolution(res.x, res.y, Modes[modeIndex]);
            Debug.Log($"[ShadowProtocol] 화면: {res.x}×{res.y} {ModeNames[modeIndex]}");
        }

        // ---------------- 적용 ----------------

        static void ApplyQuality()
        {
            int lvl = TierQualityLevel[tier] < 0 ? QualitySettings.names.Length - 1 : TierQualityLevel[tier];
            if (lvl >= 0 && lvl < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != lvl)
                QualitySettings.SetQualityLevel(lvl, true);
            // 2026-12-16 점검: Very Low·Low·Medium 단계는 정점당 뼈 영향이 1~2개라 어깨·팔꿈치·손목이 접혀 찌그러졌다(스킨 웨이트 잘림).
            // 뼈 4개는 GPU 부담이 거의 없으므로 어느 단계에서도 최소 4개로 올린다(Ultra는 제한 없음 그대로).
            if (QualitySettings.skinWeights != SkinWeights.Unlimited && (int)QualitySettings.skinWeights < (int)SkinWeights.FourBones)
                QualitySettings.skinWeights = SkinWeights.FourBones;
            ApplyFrame(); // 품질 단계가 수직 동기화를 덮어쓰므로 다시
        }

        static void ApplyFrame()
        {
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Application.targetFrameRate = fpsCap > 0 ? fpsCap : -1;
        }

        // 카메라마다 처음 상태를 기억해 두었다가 "높음"에서 되돌린다
        class CamOrig { public bool custom; public bool[] mask, value; }
        static readonly Dictionary<HDAdditionalCameraData, CamOrig> camOrig = new Dictionary<HDAdditionalCameraData, CamOrig>();
        static readonly Dictionary<HDAdditionalLightData, int> lightOrig = new Dictionary<HDAdditionalLightData, int>();
        static GameObject waterFallback;

        public static void ApplyScene()
        {
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) ApplyCamera(cam);
            ApplyShadows();
            ApplyWater();
        }

        internal static void ApplyCamera(Camera cam)
        {
            if (cam == null || cam.cameraType != CameraType.Game) return;
            var hd = cam.GetComponent<HDAdditionalCameraData>();
            if (hd == null) return;
            if (!camOrig.TryGetValue(hd, out var o))
            {
                if (tier == High) return; // 한 번도 바꾼 적 없으면 그대로
                o = new CamOrig { custom = hd.customRenderingSettings, mask = new bool[Managed.Length], value = new bool[Managed.Length] };
                for (int i = 0; i < Managed.Length; i++)
                {
                    o.mask[i] = hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)Managed[i]];
                    o.value[i] = hd.renderingPathCustomFrameSettings.IsEnabled(Managed[i]);
                }
                camOrig[hd] = o;
            }
            var off = TierOff[tier];
            if (tier == High)
            {
                for (int i = 0; i < Managed.Length; i++)
                {
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)Managed[i]] = o.mask[i];
                    hd.renderingPathCustomFrameSettings.SetEnabled(Managed[i], o.value[i]);
                }
                hd.customRenderingSettings = o.custom;
                return;
            }
            hd.customRenderingSettings = true;
            for (int i = 0; i < Managed.Length; i++)
            {
                bool isOff = System.Array.IndexOf(off, Managed[i]) >= 0;
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)Managed[i]] = isOff || o.mask[i];
                hd.renderingPathCustomFrameSettings.SetEnabled(Managed[i], isOff ? false : o.value[i]);
            }
        }

        /// <summary>최저 · 낮음: 그림자 맵 해상도를 가장 낮은 단계로(빛마다 원래 단계는 기억)</summary>
        static void ApplyShadows()
        {
            bool low = tier <= 1;
            foreach (var l in Object.FindObjectsByType<HDAdditionalLightData>(FindObjectsSortMode.None))
            {
                if (l == null) continue;
                if (low)
                {
                    if (!lightOrig.ContainsKey(l)) lightOrig[l] = l.shadowResolution.level;
                    if (!l.shadowResolution.useOverride && l.shadowResolution.level != 0) l.SetShadowResolutionLevel(0);
                }
                else if (lightOrig.TryGetValue(l, out int lv))
                {
                    l.SetShadowResolutionLevel(lv);
                }
            }
            if (!low) lightOrig.Clear();
        }

        /// <summary>최저: HDRP 물을 끄고 같은 자리에 반들반들한 검푸른 평면을 깐다(물 셰이더 · 테셀레이션 · 굴절 계산이 빠진다).
        /// 끌 때 물마다 원래 켜짐 상태를 기억했다가 다른 단계에서 되돌린다(높음에서 한 번도 안 건드린 물은 그대로)</summary>
        static readonly Dictionary<WaterSurface, bool> waterOrig = new Dictionary<WaterSurface, bool>();
        static void ApplyWater()
        {
            bool low = tier == 0;
            WaterSurface main = null;
            foreach (var w in Object.FindObjectsByType<WaterSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (w == null) continue;
                if (main == null) main = w;
                if (low)
                {
                    if (!waterOrig.ContainsKey(w)) waterOrig[w] = w.enabled;
                    w.enabled = false;
                }
                else if (waterOrig.TryGetValue(w, out bool was)) w.enabled = was && PierRuntime.WaterEnabled;
            }
            if (!low) waterOrig.Clear();
            if (main == null) return;
            if (!low) { if (waterFallback != null) waterFallback.SetActive(false); return; }
            if (waterFallback == null)
            {
                waterFallback = GameObject.CreatePrimitive(PrimitiveType.Plane);
                waterFallback.name = "WaterFallback(저사양)";
                Object.Destroy(waterFallback.GetComponent<Collider>());
                var t = main.transform;
                waterFallback.transform.SetPositionAndRotation(t.position, Quaternion.identity);
                var sc = t.lossyScale;
                waterFallback.transform.localScale = new Vector3(sc.x / 10f, 1f, sc.z / 10f);
                var mr = waterFallback.GetComponent<MeshRenderer>();
                var sh = Shader.Find("HDRP/Lit");
                if (sh != null)
                {
                    var m = new Material(sh);
                    m.SetColor("_BaseColor", new Color(0.012f, 0.03f, 0.038f));
                    m.SetFloat("_Smoothness", 0.88f);
                    m.SetFloat("_Metallic", 0f);
                    HDMaterial.ValidateMaterial(m);
                    mr.sharedMaterial = m;
                }
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            waterFallback.SetActive(true);
        }

        /// <summary>나중에 생기는 카메라(전술 시점 · 제작 공정 갤러리)에도 같은 단계를 맞춘다</summary>
        class Watcher : MonoBehaviour
        {
            float t;
            int lastCount;
            void Update()
            {
                t -= Time.unscaledDeltaTime;
                if (t > 0f) return;
                t = 1f;
                int n = Camera.allCamerasCount;
                if (n == lastCount) return;
                lastCount = n;
                foreach (var cam in Camera.allCameras) ApplyCamera(cam);
            }
        }
    }
}

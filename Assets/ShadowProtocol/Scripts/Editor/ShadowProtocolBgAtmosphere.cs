using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 교체 — 대기·조명(2026-12-15, 사용자 "임시로 된 것들 치우고 … 실제 장소처럼 느낄 수 있게").
    /// 모델은 만들지 않는다. 바꾸는 것:
    ///   하늘   : 빛공해 밤하늘 HDRI(NightSkyCity.exr) — 지평선 나트륨 주황·회갈색 번짐, 도시 불빛을 아래에서 받은 낮은 구름층, 별은 구름 틈 밝은 별 몇 개.
    ///            옛 NightSky.exr은 SetPixels 행 순서(아래→위)를 거꾸로 써 구름·지평선 빛이 땅 밑에 있었다 → 큐브맵 방향을 시험 EXR로 재서 맞춘다(Calibrate).
    ///   달     : 판 15°(원반 4.8°) → 판 5°, 원반 0.55°(실제 시직경) + 엷은 달무리(moon_real.png).
    ///   별     : StarDome 2,200개 → 구름 틈 밝은 별 28개(StarsSparse.asset).
    ///   안개   : 덧씌움 볼륨(BgAtmosphere/AtmosphereVolume, 우선순위 5)으로 거리 안개·지평선 연무. 기본 볼륨 프로필(SP_NightVolumeProfile)은 건드리지 않는다.
    ///            창고 안 IndoorDustFog 평균 자유 경로 48 → 400m, 천창 달빛 줄기 9 → 3 lux · 볼류메트릭 14 → 3.
    ///   노출   : 보정 +0.4 → -0.1, 하한 EV -1.0 → -0.5(어두운 곳을 덜 끌어올림 — 화면이 가라앉되 길은 보이게).
    ///   조명색 : 나트륨(고압, 약 2000K) 가로등·고소 투광등 · LED(4000~5000K) 창고 등·선박 투광등을 섞는다. 휘도는 같거나 낮게(올리지 않음).
    ///            가로등 원뿔 135° → 100°(안쪽 50%, 볼류메트릭 1 → 1.8), 창고 천장등 120° → 80°(안쪽 55%) → 빛 아래 둥근 웅덩이, 그 사이는 어둡게.
    ///   바닥   : HDRP 데칼(Tools/gen_bg_atmos_decals.py가 만든 텍스처) — 실링한 균열, 열린 균열, 거북등 균열, 보수 자국, 녹물, 컨테이너 자리, 맨홀, 빗물받이, 바랜 차선, 「서행」·제한속도 10, 벽 밑 먼지 띠.
    ///            비·물웅덩이·젖은 바닥은 넣지 않는다(사용자 결정). 매끈함은 바꾸지 않는다.
    /// 지키는 것: 인물 보조광(PlayerFillLight/CharacterFill)·빛 구역(LightZone, 은신 판정)·충돌체는 건드리지 않는다.
    /// 되돌리기: 바꾸기 전 값을 Assets/ShadowProtocol/Rendering/BgAtmosphere/revert.json에 남기고, 되돌리기 메뉴가 그대로 돌려놓고 새 물체(BgAtmosphere)를 지운다.
    /// 다시 실행하면 먼저 되돌린 뒤 새로 적용한다(여러 번 돌려도 결과가 같다).
    /// 주의: "Graphics Polish" 메뉴를 다시 돌리면 ScenePolish 아래(달·별·실내 안개·천창 줄기)가 새로 만들어지므로 이 메뉴도 다시 돌린다.
    /// </summary>
    public static class ShadowProtocolBgAtmosphere
    {
        const string MenuApply = "ShadowProtocol/배경 교체/대기·조명";
        const string MenuRevert = "ShadowProtocol/배경 교체/대기·조명 되돌리기";
        const string Dir = "Assets/ShadowProtocol/Rendering/BgAtmosphere";
        const string DecalMatDir = Dir + "/Decals";
        const string TexDir = "Assets/ShadowProtocol/Textures/BgAtmosphere";
        const string OldDecalDir = "Assets/ShadowProtocol/Textures/Polish/Decals";
        const string SkyPath = Dir + "/NightSkyCity.exr";
        const string CalibPath = Dir + "/_calib.exr";
        const string ProfilePath = Dir + "/SP_BgAtmosphereProfile.asset";
        const string StarsMeshPath = Dir + "/StarsSparse.asset";
        const string MoonMatPath = Dir + "/MoonReal.mat";
        const string BackupPath = Dir + "/revert.json";
        const string RootName = "BgAtmosphere";
        const string LogPath = "Captures/bg_atmos/apply_log.txt";

        // ---------------------------------------------------------------- 값
        // 볼륨(덧씌움)
        const float FogMeanFreePath = 140f;     // 기본 320
        const float FogMaxHeight = 35f;         // 기본 18
        const float FogMaxDistance = 220f;      // 기본 70(하늘에 덮이는 안개 거리)
        const float FogDepthExtent = 90f;       // 기본 60(볼류메트릭 범위)
        const float FogAnisotropy = 0.65f;      // 기본 0.55(등 둘레 빛무리)
        static readonly Color FogAlbedo = new Color(0.80f, 0.78f, 0.74f); // 기본 (0.78, 0.80, 0.86)
        const float ExpCompensation = -0.1f;    // 기본 0.4
        const float ExpLimitMin = -0.5f;        // 기본 -1.0
        // 실내
        const float IndoorFogMfp = 400f;        // 기본 48
        const float ShaftVolumetric = 3f;       // 기본 14
        const float ShaftLux = 3f;              // 기본 9(실제 달빛 0.1~0.3 lux보다 훨씬 밝아 바닥에 또렷한 흰 사각형이 생겼다)
        // 달·별
        const float MoonPlateDeg = 5f;          // 기본 15(원반 4.8°) → moon_real.png는 판 5°에 원반 0.55°
        const int StarCount = 28;

        // 색(sRGB 필터). 고압 나트륨은 흑체 2000K보다 노랑 쪽(스펙트럼 589nm 넓은 띠)
        static readonly Color Sodium = new Color(1.00f, 0.58f, 0.22f);
        static Color Led4000 => Kelvin(4000f);
        static Color Led4500 => Kelvin(4500f);
        static Color Led5000 => Kelvin(5000f);
        static Color MetalHalide => Kelvin(4200f);

        // LED로 바꾼 가로등 자리(항만이 나트륨 등을 하나씩 LED로 바꾸는 중 — 섞여 있는 것이 실제 모습)
        static readonly Vector2[] LedStreetLamps = { new Vector2(-38.2f, -9f), new Vector2(-17f, 18.2f), new Vector2(-54.4f, -16f) };

        // ---------------------------------------------------------------- 되돌리기 기록
        [Serializable] class LightRec { public string path; public Vector3 pos; public Color color; public bool useTemp; public float temp, intensity, spot, inner, vol; }
        [Serializable] class Backup
        {
            public List<LightRec> lights = new List<LightRec>();
            public string fogPath; public float fogMfp = -1f;
            public string moonPath; public float moonAngular = -1f; public string moonMat;
            public string starsPath; public string starsMesh;
        }

        // ---------------------------------------------------------------- 메뉴
        [MenuItem(MenuApply)]
        public static void ApplyMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[ShadowProtocol] 대기·조명: 플레이 중에는 하지 않는다"); return; }
            var log = new StringBuilder();
            log.AppendLine("대기·조명 적용 " + DateTime.Now);
            if (File.Exists(BackupPath)) { log.AppendLine("이전 적용 되돌림: " + RevertInternal()); }
            EnsureFolder(Dir); EnsureFolder(DecalMatDir);

            var bk = new Backup();
            var root = new GameObject(RootName).transform;

            MakeSky(log);
            BuildVolume(root, log);
            Interior(bk, log);
            MoonAndStars(bk, log);
            Lights(bk, log);
            ImportDecalTextures();
            int nd = BuildDecals(root, log);
            log.AppendLine($"데칼 {nd}개");

            File.WriteAllText(BackupPath, JsonUtility.ToJson(bk, true));
            AssetDatabase.ImportAsset(BackupPath);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            EditorSceneManager.SaveOpenScenes();
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
            File.WriteAllText(LogPath, log.ToString());
            Debug.Log("[ShadowProtocol] 대기·조명 적용: " + LogPath + "\n" + log);
        }

        [MenuItem(MenuRevert)]
        public static void RevertMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[ShadowProtocol] 대기·조명 되돌리기: 플레이 중에는 하지 않는다"); return; }
            string r = RevertInternal();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ShadowProtocol] 대기·조명 되돌림: " + r);
        }

        static string RevertInternal()
        {
            var sb = new StringBuilder();
            var old = GameObject.Find(RootName);
            if (old != null) { Object.DestroyImmediate(old); sb.Append("BgAtmosphere 지움; "); }
            if (!File.Exists(BackupPath)) return sb.Append("기록 없음").ToString();
            var bk = JsonUtility.FromJson<Backup>(File.ReadAllText(BackupPath));
            int n = 0, miss = 0;
            var all = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var rec in bk.lights)
            {
                Light l = null;
                foreach (var c in all) if (PathOf(c.transform) == rec.path && (c.transform.position - rec.pos).sqrMagnitude < 1e-3f) { l = c; break; }
                if (l == null) { miss++; continue; }
                var hd = l.GetComponent<HDAdditionalLightData>();
                l.color = rec.color; l.useColorTemperature = rec.useTemp; l.colorTemperature = rec.temp; l.intensity = rec.intensity;
                if (l.type == LightType.Spot) { l.spotAngle = rec.spot; l.innerSpotAngle = rec.inner; }
                if (hd != null) { hd.volumetricDimmer = rec.vol; EditorUtility.SetDirty(hd); }
                EditorUtility.SetDirty(l);
                n++;
            }
            sb.Append($"조명 {n}개 되돌림(못 찾음 {miss}); ");
            if (!string.IsNullOrEmpty(bk.fogPath))
            {
                var f = FindByPath<LocalVolumetricFog>(bk.fogPath);
                if (f != null) { f.parameters.meanFreePath = bk.fogMfp; EditorUtility.SetDirty(f); sb.Append("실내 안개; "); }
            }
            if (!string.IsNullOrEmpty(bk.moonPath))
            {
                var m = FindByPath<SkyMoon>(bk.moonPath);
                if (m != null)
                {
                    m.angularSize = bk.moonAngular;
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(bk.moonMat);
                    if (mat != null) m.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    EditorUtility.SetDirty(m); EditorUtility.SetDirty(m.GetComponent<MeshRenderer>());
                    sb.Append("달; ");
                }
            }
            if (!string.IsNullOrEmpty(bk.starsPath))
            {
                var s = FindByPath<SkyDome>(bk.starsPath);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(bk.starsMesh);
                if (s != null && mesh != null) { s.GetComponent<MeshFilter>().sharedMesh = mesh; EditorUtility.SetDirty(s.GetComponent<MeshFilter>()); sb.Append("별; "); }
            }
            AssetDatabase.DeleteAsset(BackupPath);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 하늘 HDRI
        /// <summary>시험 EXR(R = u, G = v)을 큐브맵으로 가져와 +X·+Z·위 면 가운데 값을 읽는다 → 방향 ↔ 그림 좌표 규약.</summary>
        static void Calibrate(out float u0, out float sgn, out bool upHigh, StringBuilder log)
        {
            const int W = 256, H = 128;
            var t = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true);
            var px = new Color[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) px[y * W + x] = new Color((x + 0.5f) / W, (y + 0.5f) / H, 0f, 1f);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(CalibPath, t.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat));
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(CalibPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(CalibPath);
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            imp.sRGBTexture = false; imp.mipmapEnabled = false; imp.isReadable = true;
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(CalibPath);
            int s = cube.width;
            Color cx = cube.GetPixel(CubemapFace.PositiveX, s / 2, s / 2);
            Color cz = cube.GetPixel(CubemapFace.PositiveZ, s / 2, s / 2);
            Color cy = cube.GetPixel(CubemapFace.PositiveY, s / 2, s / 2);
            Color cny = cube.GetPixel(CubemapFace.NegativeY, s / 2, s / 2);
            u0 = cx.r;
            float du = Mathf.Repeat(cz.r - cx.r + 0.5f, 1f) - 0.5f;
            sgn = du >= 0f ? 1f : -1f;
            upHigh = cy.g > cny.g;
            log.AppendLine($"하늘 방향 보정: +X u {cx.r:F3} v {cx.g:F3}, +Z u {cz.r:F3}, 위 v {cy.g:F3}, 아래 v {cny.g:F3} → u0 {u0:F3}, 방향 {sgn}, 위=그림 {(upHigh ? "위쪽 행" : "아래쪽 행")} (du {du:F3}, 0.25 근처여야 함)");
            AssetDatabase.DeleteAsset(CalibPath);
        }

        static Vector3 moonDirCached;

        static Vector3 MoonDirection()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.type == LightType.Directional) return -l.transform.forward;
            return ShadowProtocolScenePolish.MoonDir;
        }

        /// <summary>낮은 층적운 덮개(평면 투영 fbm). 달 둘레는 틈. 0..1</summary>
        static float CloudDen(Vector3 d)
        {
            float sy = d.y;
            if (sy <= 0.01f) return 0f;
            float k = 1f / (sy + 0.05f);
            float u = d.x * k * 0.42f + 53f, v = d.z * k * 0.42f + 17f;
            float n = 0f, amp = 0.5f, fr = 1f;
            for (int o = 0; o < 5; o++) { n += Mathf.PerlinNoise(u * fr, v * fr) * amp; amp *= 0.5f; fr *= 2.03f; }
            float den = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((n - 0.40f) / 0.2f));
            den *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sy - 0.01f) / 0.05f));
            float am = Vector3.Angle(d, moonDirCached);
            den *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((am - 5f) / 12f)); // 달은 구름 틈에
            return den;
        }

        static void MakeSky(StringBuilder log)
        {
            moonDirCached = MoonDirection();
            Calibrate(out float u0, out float sgn, out bool upHigh, log);
            const int W = 4096, H = 2048;
            var px = new Color[W * H];
            Color zen = new Color(0.022f, 0.021f, 0.028f);           // 천정: 빛공해로 회청색(완전 검정 아님)
            Color glow = new Color(0.34f, 0.20f, 0.095f);          // 지평선 나트륨 빛공해
            Color broad = new Color(0.050f, 0.038f, 0.030f);         // 넓게 퍼진 산란
            Color cloudBase = new Color(0.16f, 0.10f, 0.058f);     // 도시 불빛을 아래에서 받은 구름 바닥
            Color moonEdge = new Color(0.040f, 0.045f, 0.055f);      // 달빛 받은 구름 가장자리(은회색)
            double sumY = 0; int cnt = 0;
            for (int row = 0; row < H; row++)
            {
                float v = (row + 0.5f) / H;
                float el = (upHigh ? (v - 0.5f) : (0.5f - v)) * Mathf.PI;
                float sy = Mathf.Sin(el), cy = Mathf.Cos(el);
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;
                    float lon = sgn * (u - u0) * Mathf.PI * 2f;
                    float hx = Mathf.Cos(lon), hz = Mathf.Sin(lon);
                    var d = new Vector3(hx * cy, sy, hz * cy);
                    // 바다 쪽(서쪽 -X)은 빛공해가 약하고, 내륙(동쪽 +X)·남북 시가지는 강하다
                    float az = 0.6f + 0.4f * (hx * 0.5f + 0.5f);
                    Color c;
                    if (sy >= 0f)
                    {
                        c = zen + glow * (az * Mathf.Exp(-sy / 0.12f)) + broad * (az * Mathf.Exp(-sy / 0.35f));
                        float den = CloudDen(d);
                        if (den > 0f)
                        {
                            float am = Vector3.Angle(d, moonDirCached);
                            float thin = den * (1f - den) * 4f;
                            Color cc = cloudBase * (az * (0.6f + 1.6f * Mathf.Exp(-sy / 0.25f))) + zen * 0.5f + moonEdge * (thin * Mathf.Exp(-am / 25f));
                            // 결: 구름 안쪽 밝기 변화
                            float tex = 0.85f + 0.3f * Mathf.PerlinNoise(d.x / (sy + 0.05f) * 3.1f + 7f, d.z / (sy + 0.05f) * 3.1f + 3f);
                            c = Color.Lerp(c, cc * tex, den * 0.95f);
                        }
                    }
                    else
                    {
                        Color hor = zen + glow * az + broad * az;
                        c = hor * Mathf.Exp(sy / 0.05f) + new Color(0.012f, 0.011f, 0.010f) * (1f - Mathf.Exp(sy / 0.05f));
                    }
                    c.a = 1f;
                    px[row * W + x] = c;
                    if (sy > 0f && (x & 15) == 0) { sumY += c.r * 0.2126 + c.g * 0.7152 + c.b * 0.0722; cnt++; }
                }
            }
            var tex2 = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true);
            tex2.SetPixels(px); tex2.Apply();
            File.WriteAllBytes(SkyPath, tex2.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat | Texture2D.EXRFlags.CompressZIP));
            Object.DestroyImmediate(tex2);
            AssetDatabase.ImportAsset(SkyPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(SkyPath);
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            imp.sRGBTexture = false; imp.mipmapEnabled = true; imp.isReadable = false;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            log.AppendLine($"하늘 HDRI: {SkyPath} 위 반구 평균 휘도 {sumY / Math.Max(1, cnt):F4} (옛 NightSky.exr 대신, 기본 프로필은 그대로)");
        }

        // ---------------------------------------------------------------- 볼륨(덧씌움)
        static T Comp<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (!p.TryGet<T>(out var c)) { c = p.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, p); }
            c.active = true;
            return c;
        }

        static void BuildVolume(Transform root, StringBuilder log)
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath) != null) AssetDatabase.DeleteAsset(ProfilePath);
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, ProfilePath);
            var env = Comp<VisualEnvironment>(p);
            env.skyType.Override((int)SkyType.HDRI);
            var hdri = Comp<HDRISky>(p);
            hdri.hdriSky.Override(AssetDatabase.LoadAssetAtPath<Cubemap>(SkyPath));
            hdri.exposure.Override(0f); hdri.multiplier.Override(1f); hdri.rotation.Override(0f);

            var fog = Comp<Fog>(p);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(FogMeanFreePath);
            fog.maximumHeight.Override(FogMaxHeight);
            fog.maxFogDistance.Override(FogMaxDistance);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(FogAlbedo);
            fog.anisotropy.Override(FogAnisotropy);
            fog.depthExtent.Override(FogDepthExtent);

            var exp = Comp<Exposure>(p);
            exp.compensation.Override(ExpCompensation);
            exp.limitMin.Override(ExpLimitMin);
            EditorUtility.SetDirty(p);

            var go = new GameObject("AtmosphereVolume");
            go.transform.SetParent(root, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true; v.priority = 5f; v.weight = 1f; v.sharedProfile = p;

            // 기본 값(기록용)
            var baseV = GameObject.Find("Rendering_Volume");
            var bp = baseV != null ? baseV.GetComponent<Volume>().sharedProfile : null;
            if (bp != null && bp.TryGet<Fog>(out var bf) && bp.TryGet<Exposure>(out var be))
                log.AppendLine($"안개: 평균 자유 경로 {bf.meanFreePath.value} → {FogMeanFreePath}, 최대 높이 {bf.maximumHeight.value} → {FogMaxHeight}, 하늘 안개 거리 {bf.maxFogDistance.value} → {FogMaxDistance}, 볼류메트릭 범위 {bf.depthExtent.value} → {FogDepthExtent}, 비등방 {bf.anisotropy.value} → {FogAnisotropy}, 색 {bf.albedo.value} → {FogAlbedo}\n" +
                               $"노출: 보정 {be.compensation.value} → {ExpCompensation}, 하한 {be.limitMin.value} → {ExpLimitMin}");
        }

        // ---------------------------------------------------------------- 창고 안
        static void Interior(Backup bk, StringBuilder log)
        {
            foreach (var f in Object.FindObjectsByType<LocalVolumetricFog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (f.name != "IndoorDustFog") continue;
                bk.fogPath = PathOf(f.transform); bk.fogMfp = f.parameters.meanFreePath;
                log.AppendLine($"실내 먼지 안개 평균 자유 경로 {f.parameters.meanFreePath} → {IndoorFogMfp}");
                f.parameters.meanFreePath = IndoorFogMfp;
                EditorUtility.SetDirty(f);
            }
        }

        // ---------------------------------------------------------------- 달·별
        static void MoonAndStars(Backup bk, StringBuilder log)
        {
            var moon = Object.FindAnyObjectByType<SkyMoon>(FindObjectsInactive.Include);
            if (moon != null)
            {
                var mr = moon.GetComponent<MeshRenderer>();
                bk.moonPath = PathOf(moon.transform); bk.moonAngular = moon.angularSize; bk.moonMat = AssetDatabase.GetAssetPath(mr.sharedMaterial);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/moon_real.png");
                var m = AssetDatabase.LoadAssetAtPath<Material>(MoonMatPath);
                if (m == null) { m = new Material(mr.sharedMaterial); AssetDatabase.CreateAsset(m, MoonMatPath); }
                else m.CopyPropertiesFromMaterial(mr.sharedMaterial);
                m.SetTexture("_UnlitColorMap", tex);
                m.SetTexture("_EmissiveColorMap", tex);
                HDMaterial.ValidateMaterial(m);
                EditorUtility.SetDirty(m);
                mr.sharedMaterial = m;
                log.AppendLine($"달: 판 {moon.angularSize}° → {MoonPlateDeg}°, 원반 {moon.angularSize * 0.32f:F2}° → 0.55°(moon_real.png)");
                moon.angularSize = MoonPlateDeg;
                EditorUtility.SetDirty(moon); EditorUtility.SetDirty(mr);
            }
            var dome = Object.FindAnyObjectByType<SkyDome>(FindObjectsInactive.Include);
            if (dome != null)
            {
                var mf = dome.GetComponent<MeshFilter>();
                bk.starsPath = PathOf(dome.transform); bk.starsMesh = AssetDatabase.GetAssetPath(mf.sharedMesh);
                var mesh = SparseStars(out int placed);
                mf.sharedMesh = mesh;
                EditorUtility.SetDirty(mf);
                log.AppendLine($"별: {bk.starsMesh} → {StarsMeshPath} ({placed}개, 고도 24° 위·구름 틈만)");
            }
        }

        static Mesh SparseStars(out int count)
        {
            const float Rad = 290f;
            var r = new System.Random(1215);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            count = 0;
            int guard = 0;
            while (count < StarCount && guard++ < 200000)
            {
                float u1 = (float)r.NextDouble(), u2 = (float)r.NextDouble();
                float sy = Mathf.Lerp(0.40f, 1f, u1);
                float ph = u2 * Mathf.PI * 2f, cy = Mathf.Sqrt(1f - sy * sy);
                var d = new Vector3(Mathf.Sin(ph) * cy, sy, Mathf.Cos(ph) * cy);
                if (Vector3.Angle(d, moonDirCached) < 10f) continue;
                if (CloudDen(d) > 0.04f) continue;
                // 빛공해 속 맨눈 별: 1등성 몇 개와 2등성 — 아틀라스 단계 1~2(가장 밝은 0단계는 2개만)
                int tier = count < 2 ? 0 : (r.NextDouble() < 0.4 ? 1 : 2);
                int cell = tier + (r.NextDouble() < 0.3 ? 4 : 0);
                float ang = new[] { 0.36f, 0.28f, 0.22f, 0.18f }[tier] * Mathf.Deg2Rad;
                float half = Rad * Mathf.Tan(ang);
                var right = Vector3.Cross(Vector3.up, d).normalized;
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                var up = Vector3.Cross(d, right);
                var c = d * Rad;
                int b = v.Count;
                v.Add(c - right * half - up * half); v.Add(c + right * half - up * half); v.Add(c + right * half + up * half); v.Add(c - right * half + up * half);
                float u0 = cell / 8f, uw = 1f / 8f;
                uv.Add(new Vector2(u0, 0)); uv.Add(new Vector2(u0 + uw, 0)); uv.Add(new Vector2(u0 + uw, 1)); uv.Add(new Vector2(u0, 1));
                tri.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3, b, b + 2, b + 1, b, b + 3, b + 2 });
                count++;
            }
            var mesh = new Mesh { name = "StarsSparse" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (AssetDatabase.LoadAssetAtPath<Mesh>(StarsMeshPath) != null) AssetDatabase.DeleteAsset(StarsMeshPath);
            AssetDatabase.CreateAsset(mesh, StarsMeshPath);
            return mesh;
        }

        // ---------------------------------------------------------------- 조명 색·원뿔
        static void Lights(Backup bk, StringBuilder log)
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string path = PathOf(l.transform);
                Vector3 p = l.transform.position;
                Color target; string kind; float spot = -1f, innerPct = -1f, vol = -1f;
                bool isLedLamp = false;
                foreach (var q in LedStreetLamps) if (Mathf.Abs(p.x - q.x) < 0.5f && Mathf.Abs(p.z - q.y) < 0.5f) isLedLamp = true;
                if (path.Contains("Environment/StreetLamps") || path.Contains("Pier/Lamps"))
                { target = isLedLamp ? Led4000 : Sodium; kind = isLedLamp ? "가로등 LED 4000K" : "가로등 나트륨"; spot = 100f; innerPct = 50f; vol = 1.8f; } // 연무 속 빛 원뿔이 보이게
                else if (path.Contains("Harbor/MastFlood")) { target = Sodium; kind = "고소 투광등 나트륨"; }
                else if (path.Contains("Pier/Water/BankGlow")) { target = Sodium; kind = "건너편 부두 나트륨"; }
                else if (path.Contains("Pier/Crane")) { target = MetalHalide; kind = "크레인 메탈할라이드 4200K"; }
                else if (path.Contains("Pier/Ship")) { target = Led5000; kind = "선박 LED 5000K"; }
                else if (path.Contains("Environment/WorkLights")) { target = Led5000; kind = "창고 천장 LED 5000K"; spot = 80f; innerPct = 55f; }
                else if (path.Contains("Environment/AnnexLights") && l.color.b <= l.color.r) { target = Led4000; kind = "사무동 4000K"; }
                else if (path.Contains("ScenePolish/CeilingPanels")) { target = Led4500; kind = "사무 천장 패널 4500K"; }
                else if (path.Contains("ScenePolish/MoonShafts")) { target = l.color; kind = "천창 달빛 줄기"; vol = ShaftVolumetric; }
                else continue; // 인물 보조광·표시등·서버실·목표물·탈출 신호·달빛·다른 작업자의 벽등은 그대로

                var hd = l.GetComponent<HDAdditionalLightData>();
                bk.lights.Add(new LightRec { path = path, pos = p, color = l.color, useTemp = l.useColorTemperature, temp = l.colorTemperature, intensity = l.intensity, spot = l.spotAngle, inner = l.innerSpotAngle, vol = hd != null ? hd.volumetricDimmer : 1f });

                // 같은 휘도 유지: 색 필터가 바뀌어 어두워지거나 밝아지지 않게 세기 보정(색 온도 곱은 끄고 필터 하나로 정한다)
                Color oldEff = l.color.linear;
                if (l.useColorTemperature) oldEff *= Kelvin(l.colorTemperature).linear;
                // 1판: 따뜻한 색에 맞춰 세기를 올렸더니 사무동 벽이 하얗게 날아갔다 → 휘도는 같거나 낮게만(올리지 않음)
                float k = Mathf.Min(1f, Lum(oldEff) / Mathf.Max(1e-4f, Lum(target.linear)));
                if (path.Contains("MoonShafts")) k = ShaftLux / Mathf.Max(0.01f, l.intensity);
                string before = $"{l.color} {(l.useColorTemperature ? l.colorTemperature + "K" : "")} {l.intensity:F0}{l.lightUnit} {(l.type == LightType.Spot ? l.spotAngle.ToString("F0") + "/" + l.innerSpotAngle.ToString("F0") : "")}";
                l.useColorTemperature = false;
                l.color = target;
                l.intensity *= k;
                if (spot > 0f && l.type == LightType.Spot) { l.spotAngle = spot; l.innerSpotAngle = spot * innerPct / 100f; }
                if (vol >= 0f && hd != null) { hd.volumetricDimmer = vol; EditorUtility.SetDirty(hd); }
                EditorUtility.SetDirty(l);
                log.AppendLine($"조명 {path} {p:F1} [{kind}] {before} → {l.color} {l.intensity:F0}{l.lightUnit} {(l.type == LightType.Spot ? l.spotAngle.ToString("F0") + "/" + l.innerSpotAngle.ToString("F0") : "")}{(vol >= 0f ? " 볼류메트릭 " + vol : "")}");
            }
        }

        static float Lum(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;

        /// <summary>흑체 색 온도 → sRGB 필터(Tanner Helland 근사)</summary>
        public static Color Kelvin(float k)
        {
            float t = k / 100f, r, g, b;
            if (t <= 66f) { r = 255f; g = 99.4708025861f * Mathf.Log(t) - 161.1195681661f; }
            else { r = 329.698727446f * Mathf.Pow(t - 60f, -0.1332047592f); g = 288.1221695283f * Mathf.Pow(t - 60f, -0.0755148492f); }
            b = t >= 66f ? 255f : t <= 19f ? 0f : 138.5177312231f * Mathf.Log(t - 10f) - 305.0447927307f;
            return new Color(Mathf.Clamp01(r / 255f), Mathf.Clamp01(g / 255f), Mathf.Clamp01(b / 255f));
        }

        // ---------------------------------------------------------------- 바닥 데칼
        static void ImportDecalTextures()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                bool normal = p.EndsWith("_n.png");
                bool changed = false;
                if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
                if (!normal && (!imp.alphaIsTransparency || !imp.sRGBTexture)) { imp.alphaIsTransparency = true; imp.sRGBTexture = true; changed = true; }
                if (imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (imp.anisoLevel != 4) { imp.anisoLevel = 4; changed = true; }
                if (changed) imp.SaveAndReimport();
            }
        }

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        static Material DecalMat(string file, float opacity = 1f)
        {
            string key = file + opacity;
            if (mats.TryGetValue(key, out var c) && c != null) return c;
            bool mine = file.StartsWith("ga_") || file.StartsWith("moon_");
            string texPath = (mine ? TexDir : OldDecalDir) + "/" + file;
            string nPath = texPath.Replace(".png", "_n.png");
            var nTex = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath);
            string path = DecalMatDir + "/BgAtm_" + Path.GetFileNameWithoutExtension(file) + (opacity < 1f ? "_o" + Mathf.RoundToInt(opacity * 100) : "") + ".mat";
            var sh = Shader.Find("HDRP/Decal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, opacity));
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", nTex != null ? 1f : 0f);
            if (nTex != null) { m.SetTexture("_NormalMap", nTex); m.SetFloat("_NormalBlendSrc", 0f); }
            m.SetFloat("_AffectMetal", 0f); m.SetFloat("_AffectAO", 0f); m.SetFloat("_AffectSmoothness", 0f);
            m.SetFloat("_DecalBlend", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            mats[key] = m;
            return m;
        }

        static System.Random rnd;
        static float R() => (float)rnd.NextDouble();
        static float Rr(float a, float b) => Mathf.Lerp(a, b, R());

        static readonly List<Vector3> placed = new List<Vector3>(); // (x, 반지름, z)
        static readonly List<Vector3> keep = new List<Vector3>();

        /// <summary>땅인지(위에서 쏜 레이가 높이 ±0.35, 평평한 면에 맞음) 확인하고 높이를 돌려준다</summary>
        static bool Ground(float x, float z, out float y, float top = 40f)
        {
            y = 0f;
            if (!Physics.Raycast(new Vector3(x, top, z), Vector3.down, out var hit, top + 20f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (hit.point.y > 0.35f || hit.point.y < -0.4f || hit.normal.y < 0.97f) return false;
            y = hit.point.y;
            return true;
        }

        /// <summary>바닥 재질 이름으로 아스팔트인지(못 찾으면 부두 안벽 x &lt; -40.5만 콘크리트로 본다)</summary>
        static bool IsAsphalt(float x, float z)
        {
            if (Physics.Raycast(new Vector3(x, 1.2f, z), Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                var r = hit.collider.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null)
                {
                    string n = r.sharedMaterial.name.ToLowerInvariant();
                    if (n.Contains("asphalt")) return true;
                    if (n.Contains("concrete") || n.Contains("quay") || n.Contains("pier") || n.Contains("floor")) return false;
                }
            }
            return x > -40.5f;
        }

        /// <summary>네 모서리와 가운데가 모두 땅이고, 다른 표시·데칼과 겹치지 않으면 놓는다</summary>
        static bool Put(Transform g, string file, Vector3 c, float yaw, Vector2 size, float opacity = 1f, float drawDist = 50f, bool allowOverlap = false, float top = 40f)
        {
            // 아스팔트 전용 무늬(타르 실링·덧씌움 보수·거북등)는 콘크리트 바닥(부두 안벽)에 놓지 않는다 — 1판에서 밝은 콘크리트 위 검은 줄이 전선처럼 보였다
            if ((file.Contains("seal") || file.Contains("patch") || file.Contains("alligator")) && !IsAsphalt(c.x, c.z)) return false;
            float rad = Mathf.Max(size.x, size.y) * 0.5f;
            var q = Quaternion.Euler(0f, yaw, 0f);
            float hx = size.x * 0.45f, hz = size.y * 0.45f;
            float ymax = -9f;
            foreach (var o in new[] { Vector3.zero, new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, -hz), new Vector3(-hx, 0, -hz) })
            {
                var w = c + q * o;
                if (!Ground(w.x, w.z, out float y, top)) return false;
                ymax = Mathf.Max(ymax, y);
            }
            foreach (var k in keep) if (Vector2.Distance(new Vector2(c.x, c.z), new Vector2(k.x, k.z)) < k.y + rad * 0.6f) return false;
            if (!allowOverlap) foreach (var k in placed) if (Vector2.Distance(new Vector2(c.x, c.z), new Vector2(k.x, k.z)) < (k.y + rad) * 0.55f) return false;
            var go = new GameObject("Decal_" + Path.GetFileNameWithoutExtension(file));
            go.transform.SetParent(g, false);
            go.transform.SetPositionAndRotation(new Vector3(c.x, ymax, c.z), Quaternion.Euler(90f, yaw, 0f));
            var dp = go.AddComponent<DecalProjector>();
            dp.material = DecalMat(file, opacity);
            dp.size = new Vector3(size.x, size.y, 0.3f);
            dp.pivot = Vector3.zero;
            dp.drawDistance = drawDist;
            dp.fadeScale = 0.8f;
            placed.Add(new Vector3(c.x, rad, c.z));
            return true;
        }

        static int Scatter(Transform g, string file, int n, Rect area, Vector2 sMin, Vector2 sMax, float opacity = 1f, bool axisAligned = false, float drawDist = 50f)
        {
            int ok = 0;
            for (int i = 0; i < n * 25 && ok < n; i++)
            {
                var c = new Vector3(Rr(area.xMin, area.xMax), 0f, Rr(area.yMin, area.yMax));
                float t = R();
                var s = new Vector2(Mathf.Lerp(sMin.x, sMax.x, t), Mathf.Lerp(sMin.y, sMax.y, t));
                float yaw = axisAligned ? (R() < 0.5f ? 0f : 90f) + Rr(-3f, 3f) : R() * 360f;
                if (Put(g, file, c, yaw, s, opacity, drawDist)) ok++;
            }
            return ok;
        }

        /// <summary>바랜 차선: 6m 토막으로 나눠 막힌(컨테이너 밑 등) 토막은 건너뛴다</summary>
        static int Lane(Transform g, string file, Vector3 a, Vector3 b, float width)
        {
            int n = 0;
            float len = Vector3.Distance(a, b);
            float yaw = Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg;
            for (float s = 0f; s + 3f <= len; s += 6f)
            {
                var c = Vector3.Lerp(a, b, (s + 3f) / len);
                if (Put(g, file, c, yaw, new Vector2(width, 6f), 1f, 60f, true)) n++;
            }
            return n;
        }

        static int BuildDecals(Transform root, StringBuilder log)
        {
            rnd = new System.Random(20261215);
            placed.Clear(); keep.Clear(); mats.Clear();
            var g = new GameObject("GroundDecals").transform;
            g.SetParent(root, false);
            // 이미 칠한 표시(시작 지점·하역문·구역 글자·번호) 둘레는 비운다
            foreach (var d in Object.FindObjectsByType<DecalProjector>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (d.transform.IsChildOf(root)) continue;
                string n = d.name;
                if (n.Contains("bay") || n.Contains("hatch") || n.Contains("zone") || n.Contains("number") || n.Contains("line"))
                    keep.Add(new Vector3(d.transform.position.x, Mathf.Max(d.size.x, d.size.y) * 0.5f + 0.3f, d.transform.position.z));
                else placed.Add(new Vector3(d.transform.position.x, Mathf.Max(d.size.x, d.size.y) * 0.5f, d.transform.position.z));
            }
            var ext = GameObject.Find("Extraction_Point");
            if (ext != null) keep.Add(new Vector3(ext.transform.position.x, 2.5f, ext.transform.position.z));

            var sb = new StringBuilder();
            void Count(string name, int n) => sb.Append(name).Append(' ').Append(n).Append(", ");

            // 지역: 야드(아스팔트), 서쪽 부두, 동쪽 마당, 창고 남·북 통로
            var yard = Rect.MinMaxRect(-39.5f, -19.5f, -16.8f, 19.5f);
            var pier = Rect.MinMaxRect(-60f, -24f, -40.5f, 24f);
            var east = Rect.MinMaxRect(16.8f, -22f, 32f, 22f);
            var south = Rect.MinMaxRect(-16f, -24f, 16f, -12.6f);
            var north = Rect.MinMaxRect(-16f, 20.8f, 16f, 30f);
            var areas = new[] { yard, pier, east, south, north };

            // 먼저 큰 것(보수·자리 흔적·거북등) → 겹침 피해 작은 것
            Count("보수", Scatter(g, "ga_patch_0.png", 3, yard, new Vector2(2.4f, 1.6f), new Vector2(3.6f, 2.4f), 1f, true)
                        + Scatter(g, "ga_patch_1.png", 2, yard, new Vector2(3f, 2f), new Vector2(4.2f, 2.8f), 1f, true)
                        + Scatter(g, "ga_patch_0.png", 2, east, new Vector2(2.4f, 1.6f), new Vector2(3.4f, 2.2f), 1f, true)
                        + Scatter(g, "ga_patch_1.png", 1, pier, new Vector2(3f, 2f), new Vector2(3.6f, 2.4f), 1f, true)
                        + Scatter(g, "ga_patch_0.png", 1, south, new Vector2(2.2f, 1.5f), new Vector2(3f, 2f), 1f, true));
            Count("컨테이너 자리", Scatter(g, "ga_footprint.png", 3, yard, new Vector2(2.44f, 6.06f), new Vector2(2.44f, 6.06f), 0.9f, true)
                              + Scatter(g, "ga_footprint.png", 2, pier, new Vector2(2.44f, 6.06f), new Vector2(2.44f, 6.06f), 0.9f, true)
                              + Scatter(g, "ga_footprint.png", 1, east, new Vector2(2.44f, 6.06f), new Vector2(2.44f, 6.06f), 0.9f, true));
            Count("거북등", Scatter(g, "ga_alligator.png", 3, yard, new Vector2(2.2f, 2.2f), new Vector2(3.4f, 3.4f))
                          + Scatter(g, "ga_alligator.png", 1, east, new Vector2(2.4f, 2.4f), new Vector2(3f, 3f))
                          + Scatter(g, "ga_alligator.png", 1, north, new Vector2(2.2f, 2.2f), new Vector2(2.8f, 2.8f)));
            int seal = 0, open = 0;
            foreach (var a in areas)
            {
                float area = a.width * a.height;
                int ns = Mathf.Max(2, Mathf.RoundToInt(area / 90f)), no = Mathf.Max(1, Mathf.RoundToInt(area / 220f));
                for (int k = 0; k < 3; k++) seal += Scatter(g, $"ga_crack_seal_{k}.png", Mathf.CeilToInt(ns / 3f), a, new Vector2(3.6f, 0.9f), new Vector2(6f, 1.4f));
                for (int k = 0; k < 2; k++) open += Scatter(g, $"ga_crack_open_{k}.png", Mathf.CeilToInt(no / 2f), a, new Vector2(2.4f, 1f), new Vector2(3.4f, 1.3f));
            }
            Count("실링 균열", seal); Count("열린 균열", open);
            Count("녹물", Scatter(g, "ga_rust.png", 4, yard, new Vector2(0.8f, 0.8f), new Vector2(1.6f, 1.6f))
                        + Scatter(g, "ga_rust.png", 6, pier, new Vector2(0.8f, 0.8f), new Vector2(1.8f, 1.8f))
                        + Scatter(g, "ga_rust.png", 2, east, new Vector2(0.8f, 0.8f), new Vector2(1.4f, 1.4f)));
            // 옛 얼룩 텍스처를 야드 밖에도(옛 데칼은 야드·홀 안에만 있었다)
            Count("기름·때", Scatter(g, "decal_oil_0.png", 3, pier, new Vector2(0.8f, 0.8f), new Vector2(2f, 2f))
                          + Scatter(g, "decal_oil_1.png", 3, east, new Vector2(0.8f, 0.8f), new Vector2(1.8f, 1.8f))
                          + Scatter(g, "decal_grime.png", 4, pier, new Vector2(3f, 3f), new Vector2(6f, 6f), 0.8f)
                          + Scatter(g, "decal_grime.png", 3, east, new Vector2(3f, 3f), new Vector2(5.5f, 5.5f), 0.8f)
                          + Scatter(g, "decal_oil_2.png", 2, south, new Vector2(0.7f, 0.7f), new Vector2(1.4f, 1.4f))
                          + Scatter(g, "decal_oil_2.png", 2, north, new Vector2(0.7f, 0.7f), new Vector2(1.4f, 1.4f))
                          + Scatter(g, "decal_tire.png", 2, pier, new Vector2(8f, 2.2f), new Vector2(10f, 2.2f), 0.8f));
            Count("맨홀", Scatter(g, "ga_manhole.png", 2, yard, new Vector2(0.75f, 0.75f), new Vector2(0.75f, 0.75f))
                        + Scatter(g, "ga_manhole.png", 1, pier, new Vector2(0.75f, 0.75f), new Vector2(0.75f, 0.75f))
                        + Scatter(g, "ga_manhole.png", 1, east, new Vector2(0.75f, 0.75f), new Vector2(0.75f, 0.75f)));
            Count("빗물받이", Scatter(g, "ga_grate.png", 2, Rect.MinMaxRect(-39.5f, -19.5f, -36f, 19.5f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), 1f, true)
                            + Scatter(g, "ga_grate.png", 2, Rect.MinMaxRect(-44f, -22f, -41f, 22f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), 1f, true)
                            + Scatter(g, "ga_grate.png", 1, east, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), 1f, true));
            // 바랜 차선: 야드 남북 통로 가장자리(흰), 부두 안쪽 통행로(노랑)
            Count("차선", Lane(g, "ga_lane_white.png", new Vector3(-37.5f, 0, -19f), new Vector3(-37.5f, 0, 19f), 0.15f)
                        + Lane(g, "ga_lane_white.png", new Vector3(-39f, 0, -15.5f), new Vector3(-20f, 0, -15.5f), 0.15f)
                        + Lane(g, "ga_lane_yellow.png", new Vector3(-45.5f, 0, -22f), new Vector3(-45.5f, 0, 22f), 0.15f)
                        + Lane(g, "ga_lane_white.png", new Vector3(20f, 0, -20f), new Vector3(20f, 0, 20f), 0.15f));
            // 노면 글씨: 야드 통로 「서행」, 제한속도 10
            int txt = 0;
            for (int i = 0; i < 30 && txt < 1; i++) if (Put(g, "ga_text_slow.png", new Vector3(Rr(-36.5f, -33f), 0, Rr(-13f, -4f)), 0f, new Vector2(1.6f, 3.2f), 1f, 60f)) txt++;
            for (int i = 0; i < 30 && txt < 2; i++) if (Put(g, "ga_speed10.png", new Vector3(Rr(-36.5f, -33f), 0, Rr(4f, 13f)), 180f, new Vector2(2f, 2f), 1f, 60f)) txt++;
            for (int i = 0; i < 30 && txt < 3; i++) if (Put(g, "ga_text_slow.png", new Vector3(Rr(-48f, -46.5f), 0, Rr(-8f, 8f)), 180f, new Vector2(1.6f, 3.2f), 1f, 60f)) txt++;
            Count("노면 글씨", txt);
            // 벽 밑 먼지: 창고(홀 x ±16, z -12~11.5 · 사무동 z ~20) 외벽 선 바깥 0.55m. 2판까지 레이로 벽을 찾았더니 울타리·컨테이너에 먼저 맞아 0개였다
            int dirt = 0;
            for (float z = -9f; z <= 18f; z += 6f) { if (Put(g, "ga_edge_dirt.png", new Vector3(-16.55f, 0, z), 270f, new Vector2(6f, 0.8f), 1f, 45f, true, 1.2f)) dirt++; if (Put(g, "ga_edge_dirt.png", new Vector3(16.55f, 0, z), 90f, new Vector2(6f, 0.8f), 1f, 45f, true, 1.2f)) dirt++; }
            for (float x = -13f; x <= 13f; x += 6f) { if (Put(g, "ga_edge_dirt.png", new Vector3(x, 0, -12.55f), 180f, new Vector2(6f, 0.8f), 1f, 45f, true, 1.2f)) dirt++; if (Put(g, "ga_edge_dirt.png", new Vector3(x, 0, 20.55f), 0f, new Vector2(6f, 0.8f), 1f, 45f, true, 1.2f)) dirt++; }
            Count("벽 밑 먼지", dirt);
            log.AppendLine("데칼: " + sb);
            return g.childCount;
        }

        // ---------------------------------------------------------------- 점검
        [MenuItem("ShadowProtocol/점검/조명·볼륨·빛 구역 목록")]
        public static void Dump()
        {
            var sb = new StringBuilder();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var hd = l.GetComponent<HDAdditionalLightData>();
                sb.AppendLine($"L {PathOf(l.transform)} | {l.type} en {l.enabled && l.gameObject.activeInHierarchy} pos {l.transform.position:F1} col {l.color} temp {(l.useColorTemperature ? l.colorTemperature.ToString("F0") : "-")} I {l.intensity:F1}{l.lightUnit} rng {l.range:F1} ang {l.spotAngle:F0}/{l.innerSpotAngle:F0} vol {(hd != null ? hd.volumetricDimmer : -1):F2} sh {l.shadows} rl {l.renderingLayerMask}");
            }
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"V {PathOf(v.transform)} global {v.isGlobal} prio {v.priority} w {v.weight} profile {(v.sharedProfile != null ? AssetDatabase.GetAssetPath(v.sharedProfile) : "-")}");
            foreach (var f in Object.FindObjectsByType<LocalVolumetricFog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"F {PathOf(f.transform)} pos {f.transform.position:F1} size {f.parameters.size:F1} mfp {f.parameters.meanFreePath:F0} alb {f.parameters.albedo}");
            foreach (var z in Object.FindObjectsByType<LightZone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"Z {PathOf(z.transform)} pos {z.transform.position:F1} size {z.size:F1} b {z.brightness:F2} {z.label}");
            foreach (var d in Object.FindObjectsByType<DecalProjector>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"D {PathOf(d.transform)} pos {d.transform.position:F1} size {d.size:F1}");
            Directory.CreateDirectory("Captures/bg_atmos");
            File.WriteAllText("Captures/bg_atmos/scene_lights.txt", sb.ToString());
            Debug.Log("[ShadowProtocol] 조명 목록: Captures/bg_atmos/scene_lights.txt");
        }

        // ---------------------------------------------------------------- 도우미
        static string PathOf(Transform t)
        {
            string p = t.name;
            for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
            return p;
        }

        static T FindByPath<T>(string path) where T : Component
        {
            foreach (var c in Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (PathOf(c.transform) == path) return c;
            return null;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

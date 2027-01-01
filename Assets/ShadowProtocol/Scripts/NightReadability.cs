using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 어둠 속에서 읽히게(2026-12-21 게임 전체 재검사 79.5점 → 「다. 어둠과 보임」 8.5/16):
    /// ① 가장 어두운 화면의 바닥이 밝기 2~7/255로 거의 검정이었다 → 자동 노출의 하한만 낮춰(어두운 곳에서만 더 밝게 잡힘)
    ///    밝은 홀 · 가로등 아래는 그대로 두고, 그림자 쪽 바탕 빛(간접광)을 조금 올린다.
    /// ② 멀리 · 울타리 뒤 · 화면 끝의 경비가 어둠에 묻혀 알아볼 수 없었다 → 경비마다 머리 위에 아주 약한 바탕 빛을 달아
    ///    모자 · 어깨 윤곽만 떠오르게 한다(그림자 · 공기 산란 없음, 반경 3m).
    /// 들킴 판정은 LightZone 구역으로 하므로 이 빛들은 게임 규칙을 바꾸지 않는다. 실행 옵션 -no-readability 로 끈다.
    /// </summary>
    public class NightReadability : MonoBehaviour
    {
        public static float ExposureLimitMin = -2.0f;   // 배경 대기 프로필 -0.5(밝은 화면은 이 값에 닿지 않아 그대로)
        public static float IndirectDiffuse = 1.6f;     // 간접 확산광 배율(기본 1)
        public static float GuardLightCandela = 2.2f;
        public static float GuardLightRange = 3.2f;
        // 2027-01-01 Fable 12차: 사무동 복도처럼 천장 조명이 있는 실내에서 윤곽 빛이 겹쳐 감독관 팔 · 얼굴이 새하얗고 도포가 번들거렸다 → 천장 아래에서는 윤곽 빛을 줄인다
        public static float IndoorRimScale = 0.3f;
        public static float RimScaleAt(Vector3 chest) => Physics.Raycast(chest + Vector3.up * 0.75f, Vector3.up, 3f, ~0, QueryTriggerInteraction.Ignore) ? IndoorRimScale : 1f;
        public static float ContactThickness = 0.4f, ContactOpacity = 0.7f;
        public static int ContactSamples = 16;

        static NightReadability inst;
        Volume vol;
        float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-readability") >= 0) return;
            var go = new GameObject("NightReadability");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<NightReadability>();
        }

        void Start()
        {
            vol = gameObject.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 15f; // 배경 대기(기본)보다 위, 연출 볼륨(ActionDirector 20)보다 아래
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            var exp = p.Add<Exposure>();
            exp.limitMin.Override(ExposureLimitMin);
            var ind = p.Add<IndirectLightingController>();
            ind.indirectDiffuseLightingMultiplier.Override(IndirectDiffuse);
            // ③ 2026-12-21 재검사(21번): 중무장 경비 허벅지 안쪽에 마름모꼴 밝은 "구멍" — 모델 · 그림에는 흠이 없고(면 빠짐 · 뒤집힌 면 · 밝은 얼룩 0),
            //    가장자리가 점무늬로 끊긴 접촉 그림자(길이 25cm, 불투명 1)가 다리 사이 좁은 틈에서 빠진 자리였다 → 두께를 늘리고 조금 옅게
            var cs = p.Add<ContactShadows>();
            cs.thicknessScale.Override(ContactThickness);
            cs.opacity.Override(ContactOpacity);
            cs.sampleCount = ContactSamples;
            vol.profile = p;
            Debug.Log($"[어둠 읽힘] 노출 하한 {ExposureLimitMin}, 간접광 ×{IndirectDiffuse}, 경비 바탕 빛 {GuardLightCandela}cd");
        }

        // ④ 2026-12-21: 둘째 밤 시작 첫 화면이 거의 검었다(C01) — 자동 노출이 앞 화면(밝은 브리핑)에 맞춰진 채 천천히 따라왔다.
        //    판이 시작되면 몇 프레임 동안 후처리 기록을 지워 노출이 그 자리 밝기로 바로 잡히게 한다
        int resetFrames;
        void OnEnable() { GameManager.PlayBegan += OnPlay; }
        void OnDisable() { GameManager.PlayBegan -= OnPlay; }
        void OnPlay() { resetFrames = 3; }

        void LateUpdate()
        {
            if (resetFrames <= 0) return;
            resetFrames--;
            var cam = Camera.main;
            if (cam == null) return;
            var hc = HDCamera.GetOrCreate(cam);
            if (hc != null) hc.Reset(); // 컷 전환과 같은 처리(노출 · TAA 기록을 지움)
        }

        // 2026-12-29 화면에 1~26px 초록 점이 프레임마다 깜박였다: 부두의 초록 항해등(1500니트)이 홀 반사 프로브에 텍셀 하나(값 1090)로 찍히고,
        // 화면 간접광의 빗나간 광선이 그 텍셀을 읽었다. 그 등만 프로브 촬영에서 뺀다(화면에는 그대로 보인다). 씬 · 재질 파일은 그대로
        bool probeFieldWarned;
        const int ProbeHiddenLayer = 30; // 비어 있는 층(31은 UiShot이 쓴다)
        readonly System.Collections.Generic.HashSet<HDProbe> cleanedProbes = new System.Collections.Generic.HashSet<HDProbe>();

        void KeepPierLampsOutOfProbes()
        {
            var field = typeof(HDProbe).GetField("m_ProbeSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null) { if (!probeFieldWarned) { probeFieldWarned = true; Debug.LogWarning("[어둠 읽힘] 반사 프로브 설정 필드를 못 찾아 부두 초록등 제외를 건너뜀"); } return; }
            bool lampsMoved = false;
            foreach (var probe in FindObjectsByType<HDAdditionalReflectionData>(FindObjectsSortMode.None))
            {
                if (cleanedProbes.Contains(probe)) continue;
                if (!lampsMoved)
                {
                    lampsMoved = true;
                    foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                        foreach (var m in r.sharedMaterials)
                            if (m != null && (m.name.StartsWith("Props2_NavGreen") || m.name.StartsWith("PierNavGreen"))) { r.gameObject.layer = ProbeHiddenLayer; break; }
                }
                var settings = (ProbeSettings)field.GetValue(probe);
                settings.cameraSettings.culling.cullingMask = settings.cameraSettings.culling.cullingMask & ~(1 << ProbeHiddenLayer);
                field.SetValue(probe, settings);
                if (probe.isActiveAndEnabled) { probe.enabled = false; probe.enabled = true; probe.RequestRenderNextUpdate(); } // 이미 찍혔으면 다시
                cleanedProbes.Add(probe);
            }
        }

        void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            KeepPierLampsOutOfProbes();
            int added = 0;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.transform.Find("ReadabilityLight") != null) continue;
                var go = new GameObject("ReadabilityLight");
                go.transform.SetParent(g.transform, false);
                go.transform.localPosition = new Vector3(0f, 2.35f, 0.25f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.range = GuardLightRange;
                l.color = new Color(0.78f, 0.86f, 1f);
                l.lightUnit = LightUnit.Candela;
                l.intensity = GuardLightCandela;
                var hd = go.GetComponent<HDAdditionalLightData>();
                if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
                hd.volumetricDimmer = 0f;
                hd.affectSpecular = false; // 젖은 바닥 · 금속에 반짝이는 점이 생기지 않게
                added++;
            }
            foreach (var g in GuardAI.All)
                if (g != null && g.GetComponent<GuardRim>() == null) g.gameObject.AddComponent<GuardRim>();
            if (added > 0) Debug.Log($"[어둠 읽힘] 경비 {added}명에 바탕 빛 · 윤곽 빛");
        }
    }

    /// <summary>
    /// 경비 윤곽 빛(2026-12-21 검사 3차 11번: 철망 뒤 먼 경비 · 쓰러진 경비가 배경과 밝기 차이 2~5로 묻힘).
    /// 주인공 윤곽 빛(CharacterRimLight)과 같은 방식 — 카메라 반대편 위에서 인물 레이어만 비춰 어깨 · 머리 · 몸 가장자리를 살린다.
    /// 배경은 비추지 않으니 들킴 판정(LightZone)과 바닥 밝기는 그대로다. 쓰러지면 가슴뼈를 따라 위에서 비춘다.
    /// </summary>
    [DefaultExecutionOrder(951)]
    public class GuardRim : MonoBehaviour
    {
        const int CharacterLayerBit = 1 << 1;
        public static float Candela = 38f, DownCandela = 30f;
        // 서 있는 경비의 빛 자리: 발에서 위로 RimUp, 가슴에서 카메라 반대쪽 RimBack · 옆 RimSide, 겨누는 점은 가슴 + RimAim
        public static float RimUp = 2.1f, RimBack = 1.6f, RimSide = 0.5f, RimAim = 0f;
        public static float FarStart = 6f, FarFull = 18f, FarBoost = 3.2f;
        // 2026-12-29 「겹친 남색 제복 둘의 거리감」: 카메라에서 먼 경비일수록 몸 · 장비 색을 아주 조금 어둡게(재질 파일은 그대로, 렌더러 속성 블록).
        // 거리에 따라 늘 부드럽게 바뀌어 깜박이지 않는다. 1 = 끔
        // 같은 날 Fable 검사(57점) 뒤 끔: 화면에서 2~3%만 어두워져 보이지 않았고, 겹친 둘은 거리 차가 1~1.5m라 앞 경비도 함께 어두워진다
        public static float FarDim = 1f, DimStart = 4f, DimFull = 8f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        readonly System.Collections.Generic.Dictionary<(Renderer, int), (Color source, Color written)> tints =
            new System.Collections.Generic.Dictionary<(Renderer, int), (Color, Color)>();
        SkinnedMeshRenderer[] skins; float nextSkinScan; MaterialPropertyBlock block;
        GuardAI guard; Transform chest; Light rim; Camera cam; float rimScale = 1f;

        // 스킨 메시만(몸 · 조끼 등 장비). 손전등 같은 MeshRenderer는 GuardGear가 렌더러 전체 블록으로 발광을 끄므로 건드리지 않는다
        void ApplyFarDim(float camDist)
        {
            float k = Mathf.Lerp(1f, FarDim, Mathf.InverseLerp(DimStart, DimFull, camDist));
            if (skins == null || Time.unscaledTime >= nextSkinScan)
            {
                nextSkinScan = Time.unscaledTime + 1f; // 장비는 뒤늦게 붙는다
                skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            }
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var r in skins)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].HasProperty(BaseColorId)) continue;
                    bool known = tints.TryGetValue((r, i), out var t);
                    if (!known && k > 0.999f) continue;
                    r.GetPropertyBlock(block, i);
                    Color now = block.HasColor(BaseColorId) ? block.GetColor(BaseColorId) : mats[i].GetColor(BaseColorId);
                    // 다른 코드(용역 경비 옷 물들이기)가 색을 바꿨으면 그 색을 새 바탕으로
                    Color source = known && (Vector4.Distance(now, t.written) < 0.002f) ? t.source : now;
                    Color written = new Color(source.r * k, source.g * k, source.b * k, source.a);
                    block.SetColor(BaseColorId, written);
                    r.SetPropertyBlock(block, i);
                    tints[(r, i)] = (source, written);
                }
            }
        }

        void Start()
        {
            guard = GetComponent<GuardAI>();
            var an = GetComponentInChildren<Animator>();
            if (an != null && an.isHuman) chest = an.GetBoneTransform(HumanBodyBones.Chest);
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= CharacterLayerBit;
            var go = new GameObject("GuardRimLight");
            go.transform.SetParent(transform, false);
            rim = go.AddComponent<Light>();
            rim.type = LightType.Spot; rim.spotAngle = 75f; rim.innerSpotAngle = 45f; rim.range = 5.5f;
            rim.color = new Color(0.66f, 0.8f, 1f);
            rim.shadows = LightShadows.None;
            rim.lightUnit = LightUnit.Candela; rim.intensity = Candela;
            rim.renderingLayerMask = CharacterLayerBit;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)CharacterLayerBit;
            hd.affectsVolumetric = false; hd.volumetricDimmer = 0f;
            // 2026-12-29: 이 빛의 반사광이 중무장 경비 몸의 옷감 짜임에 1~4px 회백색 점으로 반짝였다(끄면 점 0) → 확산광만
            hd.affectSpecular = false;
        }

        void LateUpdate()
        {
            if (rim == null) return;
            if (cam == null) cam = Camera.main;
            bool down = guard != null && guard.IsKnockedOut;
            Vector3 target = chest != null ? chest.position : transform.position + Vector3.up * 1.2f;
            Vector3 away = cam != null ? target - cam.transform.position : transform.forward;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, away);
            Vector3 pos = down ? target + Vector3.up * 1.9f + away * 0.9f
                               : new Vector3(target.x, transform.position.y + RimUp, target.z) + away * RimBack + right * RimSide;
            Vector3 aim = down ? target : target + Vector3.up * RimAim;
            rim.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(aim - pos));
            // 2026-12-21 4차 검사 11번: 15m 밖 철망 뒤 경비가 여전히 배경과 밝기 차 2 → 멀수록 세게(6m부터, 18m 이상 3.2배).
            // 인물 레이어만 비추니 들킴 판정 · 배경 밝기는 그대로다.
            float camDist = cam != null ? Vector3.Distance(cam.transform.position, target) : 0f;
            float far = Mathf.Clamp01((camDist - FarStart) / (FarFull - FarStart));
            if (cam != null) ApplyFarDim(camDist);
            rimScale = Mathf.MoveTowards(rimScale, NightReadability.RimScaleAt(target), Time.deltaTime * 2f);
            rim.intensity = (down ? DownCandela : Candela) * (1f + (FarBoost - 1f) * far) * rimScale;
            rim.range = 5.5f + 1.5f * far;
            rim.enabled = true;
        }
    }
}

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

        void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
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
            if (added > 0) Debug.Log($"[어둠 읽힘] 경비 {added}명에 바탕 빛");
        }
    }
}

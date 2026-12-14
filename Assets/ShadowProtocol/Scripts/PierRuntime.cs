using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 부두 실행 중 처리(2026-12-11).
    /// ① 실행 옵션 -no-water: 바다(HDRP 물)를 끈다 — 성능 비교·저사양 확인용.
    /// ② 탈출 단계가 되면 마더의 오토바이 전조등이 켜진다(이야기: "오토바이 시동 걸어 놨어") → 돌아갈 곳이 멀리서도 보인다.
    /// 씬 파일은 건드리지 않는다. 판정과 무관한 연출 조명(그림자 없음).
    /// </summary>
    public class PierRuntime : MonoBehaviour
    {
        public static bool WaterEnabled = true;
        Transform head;
        Light beam;
        Material headMat;
        float on;
        static readonly Color HeadColor = new Color(1f, 0.92f, 0.75f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-water") >= 0) WaterEnabled = false;
            SceneManager.sceneLoaded += (s, m) => Attach();
            Attach();
        }

        static void Attach()
        {
            if (!WaterEnabled)
                foreach (var w in FindObjectsByType<WaterSurface>(FindObjectsInactive.Include)) w.enabled = false;
            var bike = GameObject.Find("MotherBike");
            if (bike == null || bike.GetComponent<PierRuntime>() != null) return;
            bike.AddComponent<PierRuntime>();
        }

        void Start()
        {
            head = transform.Find("Headlight");
            if (head == null) { enabled = false; return; }
            // 2026-12-14 Blender 오토바이 모델(Model/…/HeadLamp)이 있으면 그 렌즈를 밝힌다. 옛 공(Headlight)은 렌더러만 꺼 두고 자리·충돌체로 남는다
            Renderer r = null;
            foreach (var rr in GetComponentsInChildren<Renderer>(true)) if (rr.name == "HeadLamp") { r = rr; break; }
            if (r == null) r = head.GetComponent<MeshRenderer>();
            if (r != null) headMat = r.material;
            var go = new GameObject("HeadlightBeam");
            go.transform.SetParent(transform, false);
            go.transform.position = head.position + transform.forward * 0.12f;
            go.transform.rotation = Quaternion.LookRotation(transform.forward + Vector3.down * 0.12f, Vector3.up);
            beam = go.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.spotAngle = 52f;
            beam.innerSpotAngle = 22f;
            beam.range = 22f;
            beam.color = HeadColor;
            beam.shadows = LightShadows.None;
            beam.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            beam.intensity = 0f;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.volumetricDimmer = 2.2f;
            hd.affectsVolumetric = true;
            beam.enabled = false;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            float target = gm != null && gm.Phase == GameManager.MissionPhase.Extract ? 1f : 0f;
            if (Mathf.Approximately(on, target)) return;
            on = Mathf.MoveTowards(on, target, Time.deltaTime / 0.8f);
            if (beam != null) { beam.enabled = on > 0.001f; beam.intensity = 900f * on; }
            if (headMat != null) headMat.SetColor("_EmissiveColor", HeadColor.linear * Mathf.Lerp(9f, 2600f, on));
        }
    }
}

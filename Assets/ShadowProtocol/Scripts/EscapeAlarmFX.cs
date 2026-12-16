using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 탈출 단계 경보 연출(2026-12-11): 금고에서 기록을 꺼내는 순간(MissionPhase.Extract) 홀 천장과 야드 벽의 붉은 경광등이 돌기 시작한다.
    /// 실내 먼지 안개 속을 붉은 빛줄기가 쓸고 지나가 잠입 단계(푸른 달빛)와 탈출 단계(붉은 경보)의 화면이 달라진다.
    /// 씬 파일은 건드리지 않고 실행 중에 만든다. 게임 판정(노출은 LightZone, 경비 시야)과는 무관한 연출 조명이다 — 그림자 없음.
    /// 실행 옵션 -no-alarmfx 로 끈다(비교·성능 확인용).
    /// </summary>
    public class EscapeAlarmFX : MonoBehaviour
    {
        public static bool Enabled = true;
        public static bool Active { get; private set; }

        // 홀: 트러스 줄(z −6, 5.5) 아래에 매단다(천장 6m). 야드: 홀 서쪽 바깥벽(x −16)에 붙인다.
        static readonly Vector3[] HallSpots = { new Vector3(-8f, 4.9f, -6f), new Vector3(8f, 4.9f, -6f), new Vector3(-8f, 4.9f, 5.5f), new Vector3(8f, 4.9f, 5.5f) };
        static readonly Vector3[] YardSpots = { new Vector3(-16.55f, 4.6f, -7f), new Vector3(-16.55f, 4.6f, 7f) };
        const float HallCeil = 6f;

        public float spinDegPerSec = 170f;
        public float candela = 620f;
        public float volumetric = 3.6f;
        public float range = 24f;
        public float domeNits = 2600f;

        readonly List<Transform> pivots = new List<Transform>();
        readonly List<Light> lights = new List<Light>();
        readonly List<Material> domes = new List<Material>();
        float on;   // 0 꺼짐 → 1 켜짐(0.6초에 걸쳐)
        float angle;
        static readonly Color Red = new Color(1f, 0.07f, 0.04f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-alarmfx") >= 0) Enabled = false;
            SceneManager.sceneLoaded += (s, m) => Attach();
            Attach();
        }

        static void Attach()
        {
            Active = false;
            if (!Enabled || GameManager.Instance == null && FindFirstObjectByType<GameManager>() == null) return;
            if (FindFirstObjectByType<EscapeAlarmFX>() != null) return;
            new GameObject("EscapeAlarmFX").AddComponent<EscapeAlarmFX>();
        }

        void Start()
        {
            var lit = Shader.Find("HDRP/Lit");
            int i = 0;
            foreach (var p in HallSpots) Build(p, lit, i++, true);
            foreach (var p in YardSpots) Build(p, lit, i++, false);
            Apply(0f);
        }

        void Build(Vector3 pos, Shader lit, int index, bool hanging)
        {
            var root = new GameObject("AlarmBeacon_" + index).transform;
            root.SetParent(transform, false);
            root.position = pos;
            var dark = new Material(lit); dark.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.055f)); dark.SetFloat("_Smoothness", 0.35f);
            // 매다는 봉(홀) 또는 벽 받침(야드)
            if (hanging) Part(PrimitiveType.Cylinder, root, new Vector3(0f, (HallCeil - pos.y) * 0.5f + 0.1f, 0f), new Vector3(0.05f, (HallCeil - pos.y) * 0.5f, 0.05f), dark);
            else Part(PrimitiveType.Cube, root, new Vector3(0.2f, -0.02f, 0f), new Vector3(0.45f, 0.06f, 0.14f), dark);
            Part(PrimitiveType.Cylinder, root, new Vector3(0f, 0.06f, 0f), new Vector3(0.26f, 0.04f, 0.26f), dark);
            // 붉은 등갓
            var dome = new Material(lit);
            dome.SetColor("_BaseColor", new Color(0.35f, 0.02f, 0.02f));
            dome.SetFloat("_Smoothness", 0.8f);
            HDMaterial.ValidateMaterial(dome);
            Part(PrimitiveType.Cylinder, root, new Vector3(0f, -0.07f, 0f), new Vector3(0.2f, 0.09f, 0.2f), dome);
            domes.Add(dome);
            // 도는 빛 두 줄(서로 반대쪽). 아래로 22° 숙여 바닥과 안개를 쓴다.
            var pivot = new GameObject("Spin").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, -0.07f, 0f);
            pivot.localRotation = Quaternion.Euler(0f, index * 67f, 0f);
            pivots.Add(pivot);
            for (int k = 0; k < 2; k++)
            {
                var go = new GameObject("Beam" + k);
                go.transform.SetParent(pivot, false);
                go.transform.localRotation = Quaternion.Euler(22f, k * 180f, 0f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 46f;
                l.innerSpotAngle = 20f;
                l.range = range;
                l.color = Red;
                l.shadows = LightShadows.None;
                l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
                l.intensity = 0f;
                var hd = go.GetComponent<HDAdditionalLightData>();
                if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
                hd.volumetricDimmer = volumetric;
                hd.affectsVolumetric = true;
                l.enabled = false;
                lights.Add(l);
            }
        }

        static void Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            bool want = Enabled && gm != null && gm.Phase == GameManager.MissionPhase.Extract && Chapters.ChapterRunner.IsFinal;
            Active = want;
            float target = want ? 1f : 0f;
            if (Mathf.Approximately(on, target) && !want) return;
            on = Mathf.MoveTowards(on, target, Time.deltaTime / 0.6f);
            angle += spinDegPerSec * Time.deltaTime;
            for (int i = 0; i < pivots.Count; i++) pivots[i].localRotation = Quaternion.Euler(0f, angle + i * 67f, 0f);
            Apply(on);
        }

        void Apply(float w)
        {
            foreach (var l in lights)
            {
                if (l == null) continue;
                l.enabled = w > 0.001f;
                l.intensity = candela * w;
            }
            foreach (var m in domes) if (m != null) m.SetColor("_EmissiveColor", Red.linear * (domeNits * w));
        }
    }
}

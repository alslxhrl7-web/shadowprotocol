using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 주인공 윤곽 빛(2026-12-11): 어두운 슈트가 어두운 배경에 묻혀 한 덩어리로 보였다(비교 영상의 주인공은 실루엣이 또렷함).
    /// 정면을 밝히면 뿌옇게 바랜다(2026-11-24 사용자 지적으로 보조광을 줄였음) → 카메라 반대편 위에서 인물 레이어만 비추는
    /// 차가운 빛으로 어깨·머리·팔의 가장자리만 살린다. 배경은 비추지 않는다(렌더링 레이어 1번 = 인물).
    /// 슈트의 청록 발광선도 조금 키운다. 실행 옵션 -no-rim 으로 끈다.
    /// </summary>
    [DefaultExecutionOrder(950)]
    public class CharacterRimLight : MonoBehaviour
    {
        public static bool Enabled = true;
        const int CharacterLayerBit = 1 << 1;

        public float candela = 26f;
        public float back = 1.7f, height = 2.05f, side = 0.55f;
        public float emissiveBoost = 2.2f;
        public Color color = new Color(0.62f, 0.8f, 1f);

        Transform player, chest;
        Light rim;
        Camera cam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-rim") >= 0) Enabled = false;
            SceneManager.sceneLoaded += (s, m) => Attach();
            Attach();
        }

        static void Attach()
        {
            if (!Enabled) return;
            var pc = FindFirstObjectByType<PlayerController>();
            if (pc == null || pc.GetComponentInChildren<CharacterRimLight>() != null) return;
            pc.gameObject.AddComponent<CharacterRimLight>();
        }

        void Start()
        {
            player = transform;
            var an = GetComponentInChildren<Animator>();
            if (an != null && an.isHuman) chest = an.GetBoneTransform(HumanBodyBones.Chest);
            var go = new GameObject("PlayerRimLight");
            rim = go.AddComponent<Light>();
            rim.type = LightType.Spot;
            rim.spotAngle = 70f;
            rim.innerSpotAngle = 40f;
            rim.range = 5f;
            rim.color = color;
            rim.shadows = LightShadows.None;
            rim.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            rim.intensity = candela;
            rim.renderingLayerMask = CharacterLayerBit;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)CharacterLayerBit;
            hd.affectsVolumetric = false;
            // 슈트 발광선(청록 띠·바이저)을 조금 키운다 — 이 인물의 재질 사본에만
            if (emissiveBoost > 1.001f)
                foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    foreach (var m in r.materials)
                        if (m != null && m.HasProperty("_EmissiveColor"))
                        {
                            Color e = m.GetColor("_EmissiveColor");
                            if (e.maxColorComponent > 0.01f) m.SetColor("_EmissiveColor", e * emissiveBoost);
                        }
        }

        void LateUpdate()
        {
            if (rim == null) return;
            if (cam == null) cam = Camera.main;
            Vector3 target = chest != null ? chest.position : player.position + Vector3.up * 1.2f;
            Vector3 away = cam != null ? target - cam.transform.position : player.forward;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : player.forward;
            Vector3 right = Vector3.Cross(Vector3.up, away);
            Vector3 pos = new Vector3(target.x, player.position.y + height, target.z) + away * back + right * side;
            rim.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos));
            rim.enabled = Enabled;
        }

        void OnDestroy() { if (rim != null) Destroy(rim.gameObject); }
    }
}

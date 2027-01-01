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
    /// 2026-12-22 직접 평가 2차 3-5절("그늘에서 주인공이 검은 덩어리, 뒷모습 윤곽 빛이 없다"): 위 뒤쪽 빛 하나로는 뒤에서 보는 화면에
    /// 어깨 윗선만 가늘게 걸렸다 → 카메라 기준 좌우 뒤쪽(몸보다 조금 더 먼 쪽)에서 비추는 약한 옆 윤곽 빛 둘을 더해 몸통 · 자락의 양옆 가장자리를 살린다.
    /// 카메라 쪽 면(화면 가운데)은 비추지 않으니 정면 보조광이 아니고, 인물 레이어만 비춰 바닥 · 벽 밝기와 들킴 판정은 그대로다.
    /// </summary>
    [DefaultExecutionOrder(950)]
    public class CharacterRimLight : MonoBehaviour
    {
        public static bool Enabled = true;
        const int PlayerRimBit = 1 << 5; // 주인공 윤곽 빛 전용. 인물 공용(1 << 1)을 쓰면 가까운 경비의 전용 빛까지 주인공 앞면에 닿는다(2026-12-22)

        public float candela = 26f;
        public float back = 1.7f, height = 2.05f, side = 0.55f;
        public float emissiveBoost = 2.2f;
        public Color color = new Color(0.62f, 0.8f, 1f);

        // 옆 윤곽 빛(2026-12-22). 편집기 씬에 값이 남지 않게 static
        public static float SideCandela = 0f;       // 한쪽 세기(cd). 0이면 끔(기본). 게임 화면 시험: 8이면 등 면이 푸르게 밝아지고 20 이상은 떠 보인다 → 위 뒤쪽 빛만 쓴다
        public static float SideOut = 1.5f, SideBack = 0.5f, SideHeight = 1.35f, SideRange = 3.4f;
        public static Color SideColor = new Color(0.52f, 0.70f, 1f); // 남색 도포가 푸르게 읽히게 조금 더 푸른 빛

        Transform player, chest;
        Light rim, sideL, sideR;
        Camera cam; float rimScale = 1f;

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
            // 2026-12-22: 주인공 모델 렌더러가 인물 레이어 비트 없이(값 1) 들어와 있어 윤곽 빛이 전혀 닿지 않았다(1000cd로도 변화 없음).
            // 경비(GuardRim)처럼 여기서 직접 넣는다. 모델을 바꿔도 빠지지 않는다.
            if (an != null)
                foreach (var r in an.GetComponentsInChildren<Renderer>(true))
                    if (r is SkinnedMeshRenderer || r is MeshRenderer) r.renderingLayerMask |= PlayerRimBit;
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
            rim.renderingLayerMask = PlayerRimBit;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)PlayerRimBit;
            hd.affectsVolumetric = false;
            if (SideCandela > 0.01f) { sideL = MakeSide("PlayerRimSideL"); sideR = MakeSide("PlayerRimSideR"); }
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

        static Light MakeSide(string name)
        {
            var go = new GameObject(name);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.spotAngle = 80f; l.innerSpotAngle = 50f; l.range = SideRange;
            l.color = SideColor; l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela; l.intensity = SideCandela;
            l.renderingLayerMask = PlayerRimBit;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)PlayerRimBit;
            hd.affectsVolumetric = false; hd.volumetricDimmer = 0f;
            return l;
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
            rimScale = Mathf.MoveTowards(rimScale, NightReadability.RimScaleAt(target), Time.deltaTime * 2f);
            rim.intensity = candela * rimScale;
            // 옆 윤곽 빛: 카메라에서 볼 때 몸의 좌우, 몸보다 조금 먼 쪽에서 허리~가슴 높이로 비춘다(웅크리면 몸을 따라 낮아진다)
            if (sideL != null && sideR != null)
            {
                Vector3 mid = Vector3.Lerp(new Vector3(target.x, player.position.y, target.z), target, 0.75f);
                float hy = player.position.y + Mathf.Min(SideHeight, (target.y - player.position.y) + 0.15f);
                for (int i = 0; i < 2; i++)
                {
                    var l = i == 0 ? sideL : sideR;
                    Vector3 p = new Vector3(target.x, hy, target.z) + right * (i == 0 ? -SideOut : SideOut) + away * SideBack;
                    l.transform.SetPositionAndRotation(p, Quaternion.LookRotation(mid - p));
                    l.intensity = SideCandela; l.enabled = Enabled;
                }
            }
        }

        void OnDestroy()
        {
            if (rim != null) Destroy(rim.gameObject);
            if (sideL != null) Destroy(sideL.gameObject);
            if (sideR != null) Destroy(sideR.gameObject);
        }
    }
}

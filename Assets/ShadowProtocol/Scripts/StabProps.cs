using System.Linq;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 찌르기 동안만 GHOST-7 오른손을 주먹 쥔 손 + 칼로 바꿔 낀다. 켜고 끄는 시점은 PlayerTools.AssassinRoutine이 정한다.
    /// 소품 정점이 RightHand 뼈 로컬 좌표라 뼈 아래 로컬 0/0/1로 둔다(ArtSource/.../refine_ai_parts.md "소켓 규약").
    /// </summary>
    public class StabProps : MonoBehaviour
    {
        public GameObject[] prefabs;

        GameObject[] props = new GameObject[0];
        GameObject[] hands = new GameObject[0];
        // 2026-12-13 하회탈 주인공: 허리 뒤 칼집에 꽂힌 단검 손잡이(ghost7_sheathHilt). 찌르는 동안(손에 칼이 있는 동안) 숨겨 칼이 두 자루로 보이지 않게 한다
        GameObject[] sheathed = new GameObject[0];

        void Awake()
        {
            // 2026-12-07: 손 메시 경계 상자가 실제 손에서 0.9m 벗어나 있어, 카메라가 손을 가까이 보면 손이 통째로 안 그려졌다 → 매 프레임 경계를 다시 잰다(손 3개뿐)
            foreach (var s in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s.name.StartsWith("ghost7_handR_")) s.updateWhenOffscreen = true;
            var a = GetComponentInChildren<Animator>();
            Transform bone = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (bone == null || prefabs == null) return;
            props = prefabs.Where(p => p != null).Select(p =>
            {
                var go = Instantiate(p, bone);
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                go.transform.localScale = Vector3.one;
                return go;
            }).ToArray();
            // 2026-12-04: 오른손이 몸 메시에서 떨어져 나온 모델(ghost7_handR_LOD0~2)만 끌 수 있다. 예전 모델은 손이 몸과 한 메시라 그대로 둔다
            // 소품이 없으면 손만 사라지므로 끄지 않는다
            // 렌더러 enabled 가 아니라 오브젝트를 끈다: ThirdPersonCamera 가 플레이어 렌더러 enabled 를 매번 다시 쓴다(2026-12-04)
            // 2026-12-07: 손가락 뼈가 생겨 칼만 쥐면 된다. 주먹 소품이 있을 때만 이완 손을 끈다
            sheathed = GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("ghost7_sheathHilt")).Select(r => r.gameObject).ToArray();
            if (props.Any(p => p.name.Contains("fist"))) hands = GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("ghost7_handR_")).Select(r => r.gameObject).ToArray();
            Show(false);
        }

        public void Show(bool on)
        {
            foreach (var p in props) p.SetActive(on);
            foreach (var h in hands) h.SetActive(!on);
            foreach (var s in sheathed) s.SetActive(!(on && props.Length > 0));
        }
    }
}

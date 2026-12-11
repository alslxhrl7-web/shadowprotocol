using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 달(2026-12-11): 달빛(평행광)이 오는 방향 하늘에 원반·달무리 판을 카메라 기준으로 놓는다.
    /// 밤하늘 HDRI 안에 달을 그리던 방식은 큐브맵 방위 기준이 어긋나 화면에 달이 없었다 → 빛 방향에 직접 붙여 늘 일치시킨다.
    /// 가산 혼합·안개 끔(HDRP/Unlit 투명) 재질은 ScenePolish가 만든다. 건물이 앞에 있으면 깊이로 가려진다.
    /// </summary>
    [ExecuteAlways]
    public class SkyMoon : MonoBehaviour
    {
        [Tooltip("카메라에서 떨어진 거리(m) — 먼 탑(105~150m)보다 뒤, 카메라 그리기 거리보다 앞")]
        public float distance = 280f;
        [Tooltip("판 전체가 차지하는 각도(도). 원반은 그 32%")]
        public float angularSize = 15f;
        public Light moonLight;

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (moonLight == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { moonLight = l; break; }
            if (moonLight == null) return;
            Vector3 dir = -moonLight.transform.forward;
            float d = Mathf.Min(distance, cam.farClipPlane * 0.92f);
            transform.SetPositionAndRotation(cam.transform.position + dir * d, Quaternion.LookRotation(dir, Vector3.up));
            float s = 2f * d * Mathf.Tan(angularSize * 0.5f * Mathf.Deg2Rad);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}

using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 별(2026-12-11): 하늘 큐브맵(면 1024px)은 별 한 점을 1/16로 뭉개 화면에 별이 없었다 → 작은 판 2,200개(한 메시)를 카메라 위치에 붙여 그린다.
    /// 회전은 하지 않는다(월드에 고정된 하늘). 메시·재질(가산·안개 끔)은 ScenePolish가 만든다.
    /// </summary>
    [ExecuteAlways]
    public class SkyDome : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.position = cam.transform.position;
        }
    }
}

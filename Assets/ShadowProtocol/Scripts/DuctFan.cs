using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>덕트 환풍기: 돌고 있으면 덕트를 막는다(배전반으로 정지). 도는 소리 대신 바람 흔들림 없이 날개 회전만.</summary>
    public class DuctFan : MonoBehaviour
    {
        public Transform blades;
        public Collider blocker;
        public float speed = 720f;
        /// <summary>정비용 카세트(격자·모터·날개 뭉치, 원점 = 경첩 세로축). 멈추고 날개가 서면 창고 쪽으로 문처럼 연다 — 열지 않으면 기어 지나갈 때 모터·날개를 뚫고 지나갔다(2026-12-14)</summary>
        public Transform door;
        public float doorOpenAngle = 90f;
        public float doorSpeed = 75f; // 도/초
        public bool Running { get; private set; } = true;

        float spin;

        public void Stop()
        {
            Running = false;
            if (blocker != null) blocker.enabled = false;
        }

        void Update()
        {
            spin = Mathf.MoveTowards(spin, Running ? speed : 0f, Time.deltaTime * 400f);
            if (blades != null) blades.Rotate(spin * Time.deltaTime, 0f, 0f, Space.Self);
            if (door != null && !Running && spin < 1f)
                door.localRotation = Quaternion.RotateTowards(door.localRotation, Quaternion.Euler(0f, doorOpenAngle, 0f), doorSpeed * Time.deltaTime);
        }
    }
}

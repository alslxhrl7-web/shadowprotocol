using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 서버 랙 상태 불빛 띠(2026-12-11): 불빛 텍스처(64 x 2048, 16 px 줄)의 보이는 창을 줄 단위로 무작위로 건너뛰어 깜빡이게 한다.
    /// 판은 내장 Quad(정점 (-,-) (+,-) (-,+) (+,+)), 재질은 가산 발광. 판은 ScenePolish가 만든다.
    /// </summary>
    public class LedPanel : MonoBehaviour
    {
        const float TexW = 64f, TexH = 2048f, Row = 16f;
        Mesh mesh;
        float window, wait;

        void Start()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null) { enabled = false; return; }
            mesh = mf.mesh;
            var s = transform.lossyScale;
            window = Mathf.Clamp(TexW / TexH * (Mathf.Abs(s.y) / Mathf.Max(0.001f, Mathf.Abs(s.x))), 0.05f, 0.95f);
            wait = Random.value * 0.4f;
            Jump();
        }

        void Update()
        {
            wait -= Time.deltaTime;
            if (wait > 0f) return;
            wait = Random.Range(0.12f, 0.5f);
            Jump();
        }

        void Jump()
        {
            int steps = Mathf.Max(1, Mathf.FloorToInt((1f - window) * TexH / Row));
            float v0 = Random.Range(0, steps + 1) * Row / TexH;
            float v1 = v0 + window;
            mesh.uv = new[] { new Vector2(0f, v0), new Vector2(1f, v0), new Vector2(0f, v1), new Vector2(1f, v1) };
        }
    }
}

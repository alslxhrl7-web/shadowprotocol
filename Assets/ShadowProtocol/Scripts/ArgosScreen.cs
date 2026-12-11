using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 서버실 벽의 아르고스 분석 화면(2026-12-11): StoryDirector.Certainty(침입자 정체 확신도)를 숫자·막대·분류 문구로 보여 준다.
    /// 분류 문구 4줄(이야기 3판): 길고양이(&lt;74) · 대형 너구리(74~) · 움직이는 택배 상자(85~) · 전설의 도둑 GHOST-7(98).
    /// 글자는 HDRP 노출의 영향을 덜 받도록 발광 판(숫자 묶음 텍스처의 칸을 UV로 고름)으로 그린다. 판은 ScenePolish가 만든다.
    /// </summary>
    public class ArgosScreen : MonoBehaviour
    {
        public MeshFilter tens, ones, percent, status;
        public Transform barPivot;
        public Renderer[] tinted;            // 숫자·막대: 85% 이상이면 주황
        public Material calm, alert, barCalm, barAlert;
        public Renderer bar;
        public int previewValue = 61;
        int shown = -1;
        float wait;

        void Start() => Show(StoryDirector.Certainty);

        void Update()
        {
            wait -= Time.deltaTime;
            if (wait > 0f) return;
            wait = 0.25f;
            int h = StoryDirector.Certainty;
            if (h != shown) Show(h);
        }

        public void Show(int h)
        {
            shown = h;
            h = Mathf.Clamp(h, 0, 99);
            bool runtime = Application.isPlaying;
            Cell(tens, h / 10, 11, 0, 1, runtime);
            Cell(ones, h % 10, 11, 0, 1, runtime);
            Cell(percent, 10, 11, 0, 1, runtime);
            int row = h >= 98 ? 3 : h >= 85 ? 2 : h >= 74 ? 1 : 0;
            Cell(status, 0, 1, row, 4, runtime);
            if (barPivot != null) barPivot.localScale = new Vector3(Mathf.Max(0.001f, h / 100f), 1f, 1f);
            bool hot = h >= 85;
            if (tinted != null) foreach (var r in tinted) if (r != null) r.sharedMaterial = hot ? alert : calm;
            if (bar != null) bar.sharedMaterial = hot ? barAlert : barCalm;
        }

        /// <summary>내장 Quad 정점 순서 (-,-) (+,-) (-,+) (+,+)에 맞춰 칸 UV를 넣는다. row 0 = 텍스처 맨 위 줄.</summary>
        public static void Cell(MeshFilter mf, int col, int cols, int row, int rows, bool runtime)
        {
            if (mf == null) return;
            var m = runtime ? mf.mesh : mf.sharedMesh;
            if (m == null) return;
            float u0 = col / (float)cols, u1 = (col + 1) / (float)cols;
            float v1 = 1f - row / (float)rows, v0 = 1f - (row + 1) / (float)rows;
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u0, v1), new Vector2(u1, v1) };
        }
    }
}

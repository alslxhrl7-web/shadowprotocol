using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 카메라와 플레이어 사이를 가리는 큰 소품(컨테이너·지게차·선반·사물함·서버)을 반투명하게 한다.
    /// 3인칭 카메라는 이 소품에 부딪혀 당겨지지 않고 통과한다. 미리 만든 Fade 재질(같은 텍스처)로 바꾸고
    /// MaterialPropertyBlock으로 알파만 조절한다(재질 인스턴스를 만들지 않음).
    /// </summary>
    public class CameraFadeable : MonoBehaviour
    {
        public static readonly List<CameraFadeable> All = new List<CameraFadeable>();

        [Serializable]
        public class Slot
        {
            public Renderer renderer;
            public Material[] opaque;
            public Material[] fade;
        }

        public Slot[] slots;
        public float fadedAlpha = 0.28f;
        [Tooltip("카메라가 이 소품의 콜라이더에 부딪혀 당겨지지 않게 한다")]
        public bool cameraPassThrough = true;

        public Bounds WorldBounds { get; private set; }
        public float Alpha => alpha;

        float alpha = 1f, target = 1f;
        bool faded;
        MaterialPropertyBlock mpb;
        readonly HashSet<Collider> colliders = new HashSet<Collider>();

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            mpb = new MaterialPropertyBlock();
            // 씬을 만든 뒤 모델을 다시 가져와 재질 수가 바뀌면(2026-12-09 주인공 머리 재질 추가) 저장해 둔 opaque로 되돌릴 때 재질이 빠져
            // 그 부분 메시가 사라진다 → 현재 재질을 기준으로 삼고, 개수가 안 맞는 fade는 쓰지 않는다.
            if (slots != null)
                foreach (var s in slots)
                {
                    if (s == null || s.renderer == null) continue;
                    var cur = s.renderer.sharedMaterials;
                    if (s.opaque == null || s.opaque.Length != cur.Length)
                    {
                        s.opaque = cur;
                        if (s.fade != null && s.fade.Length != cur.Length) s.fade = null;
                    }
                }
            // 2026-12-21: 투명 재질에 깊이 선행 그리기를 켠 실행용 복사본을 쓴다. 이것이 없으면 흐려진 몸의 안쪽 면 · 뒤쪽 면이 함께 비쳐
            // 껍데기 속이 보이고 탈이 조각나 보였다(봇 HallQuiet t274). 맨 앞 면만 그려져 몸 전체가 고르게 흐려진다.
            if (slots != null)
                foreach (var s in slots)
                    if (s != null && s.fade != null)
                        for (int i = 0; i < s.fade.Length; i++) s.fade[i] = WithDepthPrepass(s.fade[i]);
            RecomputeBounds();
            foreach (var c in GetComponentsInChildren<Collider>()) colliders.Add(c);
        }

        static readonly Dictionary<Material, Material> prepassCopies = new Dictionary<Material, Material>();

        /// <summary>HDRP 투명 재질의 깊이 선행 그리기(Transparent Depth Prepass)를 켠 복사본(원본 재질 파일은 그대로, 같은 원본은 한 복사본을 같이 쓴다)</summary>
        static Material WithDepthPrepass(Material m)
        {
            if (m == null || !m.HasProperty("_TransparentDepthPrepassEnable")) return m;
            if (m.GetFloat("_TransparentDepthPrepassEnable") > 0.5f) return m;
            if (prepassCopies.TryGetValue(m, out var c) && c != null) return c;
            c = new Material(m) { name = m.name + "_Prepass" };
            c.SetFloat("_TransparentDepthPrepassEnable", 1f);
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(c); } catch (Exception) { }
            c.SetShaderPassEnabled("TransparentDepthPrepass", true);
            prepassCopies[m] = c;
            return c;
        }

        public void RecomputeBounds()
        {
            bool has = false;
            var b = new Bounds(transform.position, Vector3.zero);
            if (slots != null)
                foreach (var s in slots)
                {
                    if (s == null || s.renderer == null) continue;
                    if (!has) { b = s.renderer.bounds; has = true; }
                    else b.Encapsulate(s.renderer.bounds);
                }
            WorldBounds = b;
        }

        public bool Owns(Collider c) => colliders.Contains(c);

        /// <summary>이번 프레임 목표 알파(카메라가 매 프레임 호출)</summary>
        public void SetTarget(float a) { target = a; }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            // 흐려질 때는 빨리(0.12초 안), 돌아올 때는 천천히: 카메라 앞을 막는 물건이 반쯤 흐린 판으로 남는 시간을 줄인다(2026-12-21)
            alpha = Mathf.MoveTowards(alpha, target, dt * (target < alpha ? 8f : 4f));
            target = 1f; // 다음 프레임에 다시 요청하지 않으면 원래대로
            bool want = alpha < 0.995f;
            if (want != faded)
            {
                faded = want;
                foreach (var s in slots)
                {
                    if (s == null || s.renderer == null) continue;
                    s.renderer.sharedMaterials = want && s.fade != null && s.fade.Length == s.opaque.Length ? s.fade : s.opaque;
                    if (!want) s.renderer.SetPropertyBlock(null);
                }
            }
            if (!faded) return;
            foreach (var s in slots)
            {
                if (s == null || s.renderer == null || s.fade == null) continue;
                for (int i = 0; i < s.fade.Length; i++)
                {
                    var m = s.fade[i];
                    if (m == null) continue;
                    int id = SPRender.MainColorId(m); // HDRP: _BaseColor
                    if (!m.HasProperty(id)) continue;
                    Color c = m.GetColor(id);
                    c.a = alpha;
                    s.renderer.GetPropertyBlock(mpb, i);
                    mpb.SetColor(id, c);
                    s.renderer.SetPropertyBlock(mpb, i);
                }
            }
        }
    }
}

using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-25 Fable 블라인드 평가 2차 1 · 3번: 베기 한 번마다 보이는 결과.
    /// - 칼 궤적: 베는 동안 칼끝을 따라 흰 · 푸른 띠(TrailRenderer). 크게 휘두른 호가 화면에 남는다.
    /// - 불꽃: 칼이 닿는 순간 맞은 자리에서 주황 · 노란 쇳불꽃 줄기(실제 시간으로 움직여 타격 멈춤 중에도 보인다).
    /// - 쳐내기 신호: 경비가 내려치기 직전(CombatSettings.parrySignalLead초 전) 머리 위에서 노란 별 모양이 번쩍.
    /// 재질은 권총 탄도선(GuardPistol)과 같은 Sprites/Default(빛을 받지 않는 색).
    /// </summary>
    public class SlashFx : MonoBehaviour
    {
        static Material mat;
        static SlashFx sparkHost;
        PlayerCombat pc;
        StabProps props;
        TrailRenderer trail;
        bool wasEmitting;

        static Material Mat()
        {
            if (mat == null)
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh == null) return null;
                mat = new Material(sh) { name = "SlashFx" };
                mat.renderQueue = 3100;
            }
            return mat;
        }

        static Material softMat;
        /// <summary>궤적 전용: 폭 방향(텍스처 V)으로 가장자리가 투명한 무늬를 입힌 재질(번쩍 · 불꽃용 Mat()은 그대로)</summary>
        static Material SoftMat()
        {
            if (softMat != null) return softMat;
            var b = Mat();
            if (b == null) return null;
            var tex = new Texture2D(4, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "SlashSoft" };
            for (int y = 0; y < 32; y++)
            {
                float v = Mathf.Abs(y / 31f * 2f - 1f); // 0 = 가운데, 1 = 가장자리
                float a = Mathf.Pow(Mathf.Clamp01(1f - v), 2.2f);
                for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            softMat = new Material(b) { name = "SlashFxSoft", mainTexture = tex };
            return softMat;
        }

        /// <summary>주인공 칼끝을 따라가는 궤적을 단다(PlayerCombat.Start)</summary>
        public static void Attach(PlayerCombat pc, StabProps props)
        {
            if (pc == null || Mat() == null) return;
            var go = new GameObject("KnifeTrail");
            var fx = go.AddComponent<SlashFx>();
            fx.pc = pc; fx.props = props;
            var t = fx.trail = go.AddComponent<TrailRenderer>();
            // 2026-12-26 Fable 6차 5번 「칼 궤적이 납작한 흰 다각형」(7_1, 43_2): 가장자리가 흐린 얇은 띠(폭 방향 투명 → 가운데 → 투명 무늬), 0.12초 안에 사라진다
            t.sharedMaterial = SoftMat();
            t.textureMode = LineTextureMode.Stretch;
            t.time = 0.12f;
            t.minVertexDistance = 0.015f;
            t.widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.35f, 0.032f), new Keyframe(1f, 0f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.85f, 0.92f, 1f), 0f), new GradientColorKey(new Color(0.6f, 0.75f, 0.95f), 0.4f), new GradientColorKey(new Color(0.4f, 0.55f, 0.85f), 1f) },
                      new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0.3f, 0.4f), new GradientAlphaKey(0f, 1f) });
            t.colorGradient = g;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.receiveShadows = false;
            t.emitting = false;
        }

        /// <summary>시험 기록용: 지금 궤적을 그리는 중인가 · 궤적 점 수</summary>
        public static bool TrailOn { get; private set; }
        public static int TrailPoints { get; private set; }
        public static int SparkBursts, Flashes;

        void LateUpdate()
        {
            if (trail == null) { UpdateSparks(); return; }
            if (pc == null) { Destroy(gameObject); return; }
            if (props == null) props = pc.GetComponentInChildren<StabProps>();
            bool on = pc.Attacking && props != null && props.Shown && props.KnifeTip(out Vector3 tip, out _);
            if (on)
            {
                props.KnifeTip(out Vector3 p, out _);
                if (!wasEmitting) { transform.position = p; trail.Clear(); }
                transform.position = p;
            }
            trail.emitting = on;
            wasEmitting = on;
            TrailOn = on;
            TrailPoints = trail.positionCount;
        }

        // ---------------- 불꽃 · 번쩍(실제 시간) ----------------
        struct Spark { public LineRenderer lr; public Vector3 p, v; public float born, life; public Color c; public float len; }
        const int MaxSparks = 48;
        Spark[] sparks;
        int nextSpark;

        static SlashFx Host()
        {
            if (sparkHost == null)
            {
                if (Mat() == null) return null;
                sparkHost = new GameObject("SlashSparks").AddComponent<SlashFx>();
                sparkHost.sparks = new Spark[MaxSparks];
            }
            return sparkHost;
        }

        LineRenderer Line(int i)
        {
            if (sparks[i].lr == null)
            {
                var go = new GameObject("Spark" + i);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = Mat(); lr.positionCount = 2; lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.numCapVertices = 1;
                sparks[i].lr = lr;
            }
            sparks[i].lr.enabled = true;
            return sparks[i].lr;
        }

        void Add(Vector3 p, Vector3 v, float life, Color c, float len, float width)
        {
            int i = nextSpark; nextSpark = (nextSpark + 1) % MaxSparks;
            var lr = Line(i);
            lr.startWidth = width; lr.endWidth = width * 0.3f;
            sparks[i].p = p; sparks[i].v = v; sparks[i].born = Time.unscaledTime; sparks[i].life = life; sparks[i].c = c; sparks[i].len = len;
        }

        /// <summary>칼이 닿은 자리의 쇳불꽃. dir = 튀는 쪽, big = 무거운 타 · 쳐내기</summary>
        public const float FlashGlow = 0.6f;
        public static void Sparks(Vector3 at, Vector3 dir, bool big)
        {
            var h = Host(); if (h == null) return;
            SparkBursts++;
            int n = big ? 7 : 9; // 2026-12-25 3차 8번: 쳐내기(큰 불꽃) 14 → 7개, 밝기 × FlashGlow
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = (dir + Random.insideUnitSphere * 0.75f).normalized * Random.Range(2.5f, big ? 6.5f : 5f);
                Color c = Color.Lerp(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.15f), Random.value);
                if (big) { c *= FlashGlow; c.a = 1f; }
                // 2026-12-26 Fable 7차 1번 「보통 베기는 맞은 표시가 거의 안 보임」(18_3, 29_3, 57_1): 보통 타 불꽃 수명 0.12~0.22 → 0.2~0.34초, 굵기 0.016 → 0.022m
                h.Add(at, v, big ? Random.Range(0.12f, 0.3f) : Random.Range(0.2f, 0.34f), c, Random.Range(0.05f, 0.11f), 0.022f);
            }
        }

        /// <summary>쳐내기 신호: 경비 머리 위에서 노란 별이 번쩍(약 0.25초)</summary>
        public static void Flash(Vector3 at) => Flash(at, new Color(1f, 0.93f, 0.35f));
        /// <summary>2026-12-27 Fable 9차 3번: 색을 고르는 번쩍(강공격 예고는 빨강)</summary>
        public static void Flash(Vector3 at, Color color)
        {
            var h = Host(); if (h == null) return;
            Flashes++;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                var cam = Camera.main;
                if (cam != null) d = cam.transform.rotation * d; // 화면을 향한 별
                h.Add(at, d * 1.6f, 0.26f, color * FlashGlow, i % 2 == 0 ? 0.16f : 0.1f, i % 2 == 0 ? 0.03f : 0.02f); // 2026-12-25 Fable 3차 8번 「번짐 절반 이하」: 길이 · 굵기 절반(넓이 1/4), 밝기 × FlashGlow
            }
        }

        void UpdateSparks()
        {
            if (sparks == null) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            for (int i = 0; i < MaxSparks; i++)
            {
                var s = sparks[i];
                if (s.lr == null || !s.lr.enabled) continue;
                float k = (now - s.born) / Mathf.Max(0.01f, s.life);
                if (k >= 1f) { s.lr.enabled = false; continue; }
                s.v += Vector3.down * 9f * dt;
                s.p += s.v * dt;
                sparks[i] = s;
                Vector3 tail = s.p - s.v.normalized * s.len * (1f - k * 0.5f);
                s.lr.SetPosition(0, tail); s.lr.SetPosition(1, s.p);
                Color c = s.c; c.a = 1f - k * k;
                Color c2 = c; c2.a *= 0.2f;
                s.lr.startColor = c2; s.lr.endColor = c;
            }
        }
    }
}

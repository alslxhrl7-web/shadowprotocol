using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-25 Fable 블라인드 플레이 평가 고치기에서 더한 화면 표시 · 동작 모음.
    ///  - WhistleRing: 휘파람이 들리는 범위를 바닥에 잠깐 그린다(「20m 경비가 안 온다」 — 범위 8m가 안 보였다)
    ///  - TopDownArrow: Tab 위에서 보기에서 내 위치 · 방향을 큰 화살표로(9번)
    ///  - PlayerFall: 체력이 다하면 주인공이 쓰러지는 동작(7번). 경비의 쓰러짐 클립(HitFall)을 사람형 아바타에 그대로 튼다
    /// </summary>
    static class FixLineMat
    {
        static Material mat;
        public static Material Get()
        {
            if (mat == null) { mat = new Material(Shader.Find("Sprites/Default")) { name = "FixLine" }; mat.renderQueue = 3100; }
            return mat;
        }
    }

    public class WhistleRing : MonoBehaviour
    {
        LineRenderer lr; float life, left; Color col = new Color(0.55f, 0.95f, 1f, 0.9f);

        public static void Show(Vector3 center, float radius, float seconds)
        {
            var go = new GameObject("WhistleRing");
            var w = go.AddComponent<WhistleRing>();
            w.life = w.left = seconds;
            var lr = w.lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = FixLineMat.Get();
            lr.useWorldSpace = true; lr.loop = true; lr.widthMultiplier = 0.14f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.alignment = LineAlignment.TransformZ;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // 바닥에 눕힌 띠
            const int n = 72;
            lr.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector3 p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                float y = Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : center.y;
                lr.SetPosition(i, new Vector3(p.x, y + 0.06f, p.z));
            }
            lr.startColor = lr.endColor = w.col;
        }

        /// <summary>2026-12-26 Fable 6차 6번: 휘파람을 들은 경비 → 소리 난 곳까지 바닥에 걸어오는 방향(끝이 넓은 화살 띠)</summary>
        public static void Path(Vector3 from, Vector3 to, float seconds)
        {
            var go = new GameObject("WhistlePath");
            var w = go.AddComponent<WhistleRing>();
            w.life = w.left = seconds;
            w.col = new Color(1f, 0.85f, 0.35f, 0.85f);
            var lr = w.lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = FixLineMat.Get();
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.alignment = LineAlignment.TransformZ;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Vector3 d = to - from; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.5f) { Destroy(go); return; }
            // 경비 발밑에서 소리 난 곳 1m 앞까지, 끝 0.8m는 화살촉
            Vector3 a = from + d / len * 0.5f, b = from + d / len * Mathf.Max(0.6f, len - 1f);
            float y = Mathf.Max(from.y, to.y) + 0.07f;
            lr.positionCount = 3;
            Vector3 head = b - d / len * Mathf.Min(0.8f, (b - a).magnitude * 0.4f);
            lr.SetPosition(0, new Vector3(a.x, y, a.z)); lr.SetPosition(1, new Vector3(head.x, y, head.z)); lr.SetPosition(2, new Vector3(b.x, y, b.z));
            float hk = Mathf.Clamp01((head - a).magnitude / Mathf.Max(0.01f, (b - a).magnitude));
            lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(hk, 0.1f), new Keyframe(Mathf.Min(1f, hk + 0.001f), 0.45f), new Keyframe(1f, 0.02f));
            lr.startColor = lr.endColor = w.col;
        }

        void Update()
        {
            left -= Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(left / Mathf.Max(0.01f, life));
            var c = col; c.a *= k;
            lr.startColor = lr.endColor = c;
            if (left <= 0f) Destroy(gameObject);
        }
    }

    /// <summary>위에서 보기(Tab)에서만 보이는 큰 화살표: 주인공 머리 위 2.4m, 바라보는 방향</summary>
    public class TopDownArrow : MonoBehaviour
    {
        LineRenderer shaft, ring; Transform player;
        const float LiftAbove = 6f;
        public static TopDownArrow For(Transform player)
        {
            var go = new GameObject("TopDownArrow");
            var a = go.AddComponent<TopDownArrow>();
            a.player = player;
            a.shaft = Make(go.transform, "Arrow", 4);
            a.shaft.widthCurve = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.54f, 0.55f), new Keyframe(0.55f, 1.7f), new Keyframe(1f, 0.02f));
            a.ring = Make(go.transform, "Ring", 40);
            a.ring.loop = true; a.ring.widthMultiplier = 0.16f;
            go.SetActive(false);
            return a;
        }

        static LineRenderer Make(Transform parent, string name, int n)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = FixLineMat.Get();
            lr.useWorldSpace = true; lr.positionCount = n;
            lr.alignment = LineAlignment.TransformZ;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.startColor = lr.endColor = new Color(0.35f, 1f, 0.7f, 1f);
            return lr;
        }

        void LateUpdate()
        {
            if (player == null) { Destroy(gameObject); return; }
            Vector3 p = player.position + Vector3.up * 2.4f, f = player.forward; f.y = 0f;
            f = f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
            Vector3 tail = p - f * 1.1f, tip = p + f * 1.7f;
            // 2026-12-26 Fable 7차 6번 「주인공이 컨테이너에 가려지면 안 보임」(7_1): 고리 · 화살을 카메라 쪽으로 같은 비율(k)로 당겨 그린다 —
            // 화면에서 자리 · 크기는 그대로인데 실제로는 주인공 발밑보다 LiftAbove m 위에 떠 있어 두 단 쌓은 컨테이너(약 5.2m)에도 가리지 않는다
            var cam = Camera.main;
            float k = 1f;
            Vector3 cp = cam != null ? cam.transform.position : player.position;
            if (cam != null && cp.y - player.position.y > LiftAbove + 1f) k = Mathf.Clamp(1f - LiftAbove / (cp.y - player.position.y), 0.25f, 1f);
            Vector3 Pull(Vector3 q) => cp + (q - cp) * k;
            shaft.widthMultiplier = k; ring.widthMultiplier = 0.16f * k;
            shaft.SetPosition(0, Pull(tail)); shaft.SetPosition(1, Pull(Vector3.Lerp(tail, tip, 0.54f))); shaft.SetPosition(2, Pull(Vector3.Lerp(tail, tip, 0.55f))); shaft.SetPosition(3, Pull(tip));
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i * Mathf.PI * 2f / ring.positionCount;
                ring.SetPosition(i, Pull(player.position + new Vector3(Mathf.Cos(a) * 1.5f, 0.1f, Mathf.Sin(a) * 1.5f)));
            }
        }
    }

    /// <summary>주인공 쓰러짐: 경비 애니메이터에 있는 HitFall 클립을 주인공(사람형)에 튼다. 클립이 없으면 몸을 뒤로 눕힌다</summary>
    public class PlayerFall : MonoBehaviour
    {
        PlayableGraph graph; bool hasGraph;
        AnimationPlayableOutput fallOut; float rampT;
        // 2026-12-25 Fable 2차 버그 「쓰러질 때 주인공 얼굴 · 팔이 뒤틀림」: 시험 「고침2 쓰러짐」 0.1초 만에 팔꿈치 169° → 80°, 목 기울기 38° → −44°(클립이 섞임 없이 한 번에 덮임) ·
        // 경비 클립을 주인공 몸에 그대로 틀어 목 · 아래팔이 크게 돌았다 → ① 0.25초에 걸쳐 섞어 들어간다 ② 목 · 머리 · 아래팔 · 손은 쓰러지기 시작할 때 자세를 KeepPose만큼 남긴다
        const float RampSeconds = 0.25f, KeepPose = 0.5f;
        Transform[] keepBones; Quaternion[] keepRot;
        Transform tipRoot; float tipT, tipDur; Quaternion tipFrom;
        public static float LastDuration { get; private set; }
        public static bool LastUsedClip { get; private set; }

        /// <summary>쓰러짐을 시작하고, 다 쓰러질 때까지 걸리는 시간(초)을 돌려준다</summary>
        public static float Play(PlayerController p)
        {
            if (p == null) return 0f;
            var an = p.GetComponentInChildren<Animator>();
            AnimationClip clip = null;
            foreach (var g in GuardAI.All)
            {
                var ga = g != null ? g.GetComponentInChildren<Animator>() : null;
                if (ga == null || ga.runtimeAnimatorController == null) continue;
                foreach (var c in ga.runtimeAnimatorController.animationClips) if (c != null && c.name.Contains("HitFall")) { clip = c; break; }
                if (clip != null) break;
            }
            var pf = p.gameObject.GetComponent<PlayerFall>() ?? p.gameObject.AddComponent<PlayerFall>();
            foreach (var pose in p.GetComponentsInChildren<CharacterProceduralPose>()) pose.enabled = false; // 손 · 발 보정이 쓰러지는 몸을 다시 세우지 않게
            foreach (var lim in p.GetComponentsInChildren<AnatomyLimiter>()) lim.enabled = false;
            float dur;
            if (an != null && an.isHuman && clip != null)
            {
                pf.graph = PlayableGraph.Create("PlayerFall");
                pf.graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                var output = AnimationPlayableOutput.Create(pf.graph, "Fall", an);
                output.SetWeight(0f); // 애니메이터 컨트롤러보다 나중에 만든 출력이라 그 위에 덮는다(Update에서 RampSeconds에 걸쳐 1로)
                pf.fallOut = output; pf.rampT = 0f;
                var kb = new System.Collections.Generic.List<Transform>();
                foreach (var b in new[] { HumanBodyBones.Neck, HumanBodyBones.Head, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand }) { var t = an.GetBoneTransform(b); if (t != null) kb.Add(t); }
                pf.keepBones = kb.ToArray(); pf.keepRot = new Quaternion[pf.keepBones.Length];
                for (int i = 0; i < pf.keepBones.Length; i++) pf.keepRot[i] = pf.keepBones[i].localRotation;
                var cp = AnimationClipPlayable.Create(pf.graph, clip);
                cp.SetApplyFootIK(false);
                output.SetSourcePlayable(cp);
                pf.graph.Play(); pf.hasGraph = true;
                dur = Mathf.Clamp(clip.length, 0.8f, 1.8f);
                LastUsedClip = true;
            }
            else
            {
                pf.tipRoot = an != null ? an.transform : p.transform;
                pf.tipFrom = pf.tipRoot.localRotation; pf.tipT = 0f; pf.tipDur = dur = 0.9f;
                LastUsedClip = false;
            }
            LastDuration = dur;
            Debug.Log($"[ShadowProtocol] 주인공 쓰러짐: {(LastUsedClip ? "클립 " + clip.name : "몸 눕히기")} {dur:0.00}초");
            return dur;
        }

        void LateUpdate()
        {
            if (!hasGraph || keepBones == null) return;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rampT / RampSeconds)) * KeepPose;
            for (int i = 0; i < keepBones.Length; i++) if (keepBones[i] != null) keepBones[i].localRotation = Quaternion.Slerp(keepBones[i].localRotation, keepRot[i], w);
        }

        void Update()
        {
            if (hasGraph && rampT < RampSeconds) { rampT += Time.deltaTime; if (fallOut.IsOutputValid()) fallOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rampT / RampSeconds))); }
            if (tipRoot == null || tipT >= tipDur) return;
            tipT += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tipT / tipDur));
            tipRoot.localRotation = tipFrom * Quaternion.Euler(-85f * k, 0f, 0f);
        }

        void OnDestroy() { if (hasGraph && graph.IsValid()) graph.Destroy(); }
    }
}

using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 해부학 한계 지킴이(2026-12-11, 사용자 "모든 동작에 사람이라면 절대 나올 수 없는 구조인 것을 고칠 수 있도록 해").
    /// 모든 인물(주인공·경비·반장)에게 붙어 매 프레임 마지막(다른 자세 보정이 끝난 뒤)에 AnatomyCheck.Correct로
    /// 무릎·팔꿈치 옆꺾임/반대로 꺾임, 고관절·허리·목·손목의 과한 각을 사람 한계 안으로 되돌린다.
    /// 클립 데이터(VARCO·미사모)는 그대로 두고 화면에 나가는 자세만 고친다 — 어떤 클립을 새로 넣어도 같은 규칙이 걸린다.
    /// 씬을 고치지 않도록 게임 씬이 열리면 스스로 붙는다.
    /// </summary>
    [DefaultExecutionOrder(900)]
    public class AnatomyLimiter : MonoBehaviour
    {
        public static bool Enabled = true;
        /// <summary>지금까지 고친 항목 수(시험 기록용)</summary>
        public static long TotalFixes;
        static float nextLog = 20f;
        static int Count;
        void OnEnable() => Count++;
        void OnDisable() => Count--;
        static readonly System.Collections.Generic.Dictionary<string, int> Kinds = new System.Collections.Generic.Dictionary<string, int>();
        static readonly System.Collections.Generic.Dictionary<string, float> Worst = new System.Collections.Generic.Dictionary<string, float>();
        static readonly System.Collections.Generic.Dictionary<string, string> WorstAt = new System.Collections.Generic.Dictionary<string, string>();
        readonly System.Collections.Generic.List<AnatomyCheck.Hit> hits = new System.Collections.Generic.List<AnatomyCheck.Hit>();
        // 2026-12-28: 위 Kinds는 고치기 「전」에 잰 것이다. 뚫음(손 · 팔꿈치 몸통, 두 다리)은 고친 뒤(손 겹침 2차까지 끝난 뒤)에도 한 번 더 재서
        // 「[고친 뒤]」 줄로 따로 남긴다 — 실제 화면에 남은 뚫음을 시험에서 셀 수 있게
        static readonly System.Collections.Generic.Dictionary<string, int> AfterKinds = new System.Collections.Generic.Dictionary<string, int>();
        static readonly System.Collections.Generic.Dictionary<string, float> AfterWorst = new System.Collections.Generic.Dictionary<string, float>();
        static readonly System.Collections.Generic.Dictionary<string, string> AfterAt = new System.Collections.Generic.Dictionary<string, string>();
        readonly System.Collections.Generic.List<AnatomyCheck.Hit> hitsAfter = new System.Collections.Generic.List<AnatomyCheck.Hit>();
        SkinnedMeshRenderer[] rends;
        string who;
        AnatomyCheck chk;
        Animator anim;
        CharacterProceduralPose pose;
        static AnatomyCheck.Limits limits = AnatomyCheck.Limits.Human;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            // 성능 비교용: -no-anatomy 로 실행하면 지킴이가 재지도 고치지도 않는다
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-anatomy") >= 0) Enabled = false;
            // 다시 하기(씬 재로딩)에도 붙도록
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnLoaded;
            Attach();
        }

        static void OnLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => Attach();

        static void Attach()
        {
            foreach (var a in FindObjectsByType<Animator>(FindObjectsInactive.Include))
            {
                if (a.GetComponent<AnatomyLimiter>() != null) continue;
                if (a.GetComponentInParent<PlayerController>() == null && a.GetComponentInParent<GuardAI>() == null) continue;
                a.gameObject.AddComponent<AnatomyLimiter>();
            }
        }

        /// <summary>지금까지 잡은 항목(인물·항목별 프레임 수, 최악 값: 도, 뚫음은 cm)</summary>
        public static string Report()
        {
            var top = new System.Text.StringBuilder();
            foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(Kinds, x => x.Value), 12))
                top.Append($"\n    {kv.Key}: {kv.Value}프레임, 최악 {Worst[kv.Key]:0.0}" + (WorstAt.TryGetValue(kv.Key, out var at) && at != "" ? $" @ {at}" : ""));
            var after = new System.Text.StringBuilder();
            foreach (var kv in System.Linq.Enumerable.OrderByDescending(AfterKinds, x => x.Value))
                after.Append($"\n    [고친 뒤] {kv.Key}: {kv.Value}프레임, 최악 {AfterWorst[kv.Key]:0.0}" + (AfterAt.TryGetValue(kv.Key, out var at2) && at2 != "" ? $" @ {at2}" : ""));
            if (AfterKinds.Count == 0) after.Append("\n    [고친 뒤] 뚫음 남은 프레임 0");
            after.Append($" (몸통 뚫음 보정 {AnatomyCheck.TorsoFixes}프레임, 이어 받음 {AnatomyCheck.TorsoKeepUsed} · 바로 {AnatomyCheck.TorsoKeepSnap})");
            return $"[AnatomyLimiter] 붙은 인물 {Count}명, 지금까지 고친 항목 {TotalFixes}{top}{after}";
        }

        void Start()
        {
            anim = GetComponent<Animator>();
            pose = GetComponentInParent<CharacterProceduralPose>();
            if (pose == null) pose = GetComponentInChildren<CharacterProceduralPose>();
            chk = AnatomyCheck.Build(gameObject);
            rends = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Component owner = GetComponentInParent<PlayerController>();
            if (owner == null) owner = GetComponentInParent<GuardAI>();   // Unity 객체는 ?? 대신 == null(파괴된 객체 판정)
            who = owner != null ? owner.name : name;
            if (!chk.Valid) { Debug.LogWarning($"[AnatomyLimiter] {name}: {chk.Describe()} — 끔"); enabled = false; }
        }

        /// <summary>가장 비중 큰 클립 이름과 진행도(원인 찾기용)</summary>
        string ClipCtx()
        {
            string ctx = "";
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                float bw = 0f;
                foreach (var ci in anim.GetCurrentAnimatorClipInfo(0)) if (ci.clip != null && ci.weight > bw) { bw = ci.weight; ctx = ci.clip.name; }
                ctx += $" {anim.GetCurrentAnimatorStateInfo(0).normalizedTime % 1f:0.00}" + (anim.IsInTransition(0) ? " 전환 중" : "");
            }
            return ctx;
        }

        void LateUpdate()
        {
            if (!Enabled || chk == null) return;
            if (anim != null && !anim.enabled) return;
            // 화면 밖 경비(CullUpdateTransforms)는 애니메이션이 뼈를 덮어쓰지 않는다 — 보이지도 않으므로 건드리지 않는다
            bool seen = false;
            foreach (var r in rends) if (r != null && r.isVisible) { seen = true; break; }
            if (!seen) return;
            // 무엇을 고쳤는지 기록(시험 확인용): 고치기 전에 잰 항목을 인물·항목별로 센다
            chk.Measure(limits, hits);
            foreach (var h in hits)
            {
                string k = who + " · " + h.kind;
                Kinds[k] = Kinds.TryGetValue(k, out var c) ? c + 1 : 1;
                float v = h.kind.Contains("뚫음") ? h.value * 100f : h.value;   // 뚫음은 cm, 나머지는 도
                if (!Worst.TryGetValue(k, out var w) || v > w)
                {
                    Worst[k] = v;
                    WorstAt[k] = ClipCtx(); // 어느 동작의 어디에서 나왔는지(원인 찾기용)
                }
            }
            // 주인공: 지킴이가 다리를 세우며 휘두르는 발을 바닥 아래로 내리지 않게(2026-12-13) — 고치기 전 발 위치를 넘겨 되올린다
            Transform lf = pose != null ? pose.LeftFootBone : null, rf = pose != null ? pose.RightFootBone : null;
            Vector3 lb = lf != null ? lf.position : Vector3.zero, rb = rf != null ? rf.position : Vector3.zero;
            TotalFixes += chk.Correct(limits, 2f, Time.deltaTime);
            if (lf != null && rf != null) pose.KeepSwingFeetAfterAnatomy(lb, rb);
            if (pose != null) pose.AfterAnatomy(); // 2026-12-16 손-허벅지 겹침 방지를 지킴이 뒤에 한 번 더
            chk.MeasurePen(limits, hitsAfter); // 2026-12-28 고친 뒤 남은 뚫음
            foreach (var h in hitsAfter)
            {
                string k = who + " · " + h.kind;
                AfterKinds[k] = AfterKinds.TryGetValue(k, out var c) ? c + 1 : 1;
                float v = h.value * 100f;
                if (!AfterWorst.TryGetValue(k, out var w) || v > w) { AfterWorst[k] = v; AfterAt[k] = ClipCtx(); }
            }
            if (Time.unscaledTime >= nextLog) { nextLog = Time.unscaledTime + 30f; Debug.Log(Report()); }
        }
    }
}

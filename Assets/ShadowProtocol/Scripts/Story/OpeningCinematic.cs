using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace ShadowProtocol
{
    /// <summary>
    /// 오프닝 장면(2026-12-27 사용자 "게임시작 누르면 스토리 큰틀을 보여주면서 시작하는 오프닝만들고 … 처음하는사람도 이해할수있개해놔").
    /// 타이틀 「작전 시작」(새 작전) → 이 장면(약 69초) → 첫째 밤 브리핑. 내용은 STORY.md 6판 그대로(새 설정 없음, 결말 · 금고 카드 내용은 보이지 않는다).
    ///   컷 1 해령항 야드 전경 → 2 멈춰 선 크레인 7 → 3 당직 경비조 → 4 7번 창고 정면 → 5 부두 앞 분식집(빈 자리) → 6 GHOST-7 → 7 제목.
    /// 결말 장면(EndingCinematics)과 같은 화면 문법: 위아래 검은 띠, 컷 사이 검은 막, 느린 카메라, 아래 띠 안 자막.
    /// 건너뛰기: Esc 바로 · 아무 키 길게(오른쪽 위에 작게 표시). 이어 하기 · 밤 고르기 · 다시 시작 · 둘째/셋째 밤에는 나오지 않는다(ChapterRunner.NewCampaign만 건다).
    /// 자동 시험 · 사람플레이 장치에서는 재생하지 않는다(실행 옵션 -opening 또는 -opening-shots가 있을 때만). 재생 중에 작전이 시작되면 그 자리에서 끝낸다.
    /// 대사마다 키(op_01 …)가 있다: Resources/GameAudio/vo_op_01 같은 이름의 소리가 생기면 자막과 함께 난다(지금은 자막뿐).
    /// 실행 옵션(확인용): -opening-shots "폴더" = 자막마다 사진 1장(opening_cut번호_대사키.png) + opening_log.txt, 사람플레이가 아니면 타이틀에서 스스로 「작전 시작」을 누른다.
    ///                   -opening-skip-at 초 = 그 시각에 건너뛰기, -opening-quit = 끝나면 게임을 끈다.
    /// </summary>
    public class OpeningCinematic : MonoBehaviour
    {
        public static OpeningCinematic Instance { get; private set; }
        public static bool Playing { get; private set; }
        /// <summary>새 작전을 눌렀다: 다음 브리핑이 열릴 때 재생한다</summary>
        public static bool Armed { get; private set; }
        /// <summary>이번 새 작전에서 끝까지 봤다(건너뛰지 않음) → 야드의 프롤로그 글 카드는 내지 않는다</summary>
        public static bool Completed { get; private set; }
        public static float Clock { get; private set; }
        public static int CutIndex { get; private set; }
        public static string CutName { get; private set; } = "";
        public static float FadeAlpha => Instance != null && Instance.fade != null ? Instance.fade.color.a : 0f;
        /// <summary>마지막 재생의 컷 · 자막 기록(시험 보고용)</summary>
        public static readonly StringBuilder Log = new StringBuilder();

        const float BarHeight = 118f;
        const float HoldToSkip = 0.7f;
        const string Narr = "<color=#E4E8EC>", Gold = "<color=#FFE0A0>", End = "</color>";

        static bool seenThisSession;
        static string shotDir;
        static float skipAt = -1f;
        static bool quitAfter, forced, humanPlay;

        // ---------------- 켜기 ----------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Playing = false; Armed = false; Completed = false; seenThisSession = false; Finished = null;
            shotDir = null; skipAt = -1f; quitAfter = false; forced = false; humanPlay = false;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i], next = i + 1 < args.Length ? args[i + 1] : null;
                if (a == "-opening") forced = true;
                if (a == "-opening-shots" && next != null && !next.StartsWith("-")) { shotDir = Path.GetFullPath(next); forced = true; }
                if (a == "-opening-skip-at" && next != null) float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out skipAt);
                if (a == "-opening-quit") quitAfter = true;
                if (a == "-humanplay") humanPlay = true;
            }
            GameManager.FlowChanged -= OnFlow;
            GameManager.FlowChanged += OnFlow;
            if (shotDir != null)
            {
                try { Directory.CreateDirectory(shotDir); } catch (Exception e) { Debug.LogWarning("[Opening] 사진 폴더를 만들지 못함: " + e.Message); }
                if (!humanPlay)
                {
                    var go = new GameObject("OpeningAutoStart");
                    DontDestroyOnLoad(go);
                    go.AddComponent<AutoStart>();
                }
            }
        }

        /// <summary>-opening-shots만 준 실행: 타이틀이 1.5초 떠 있으면 「작전 시작」과 같은 것을 부른다(사람이 누르지 않아도 사진을 남기게)</summary>
        class AutoStart : MonoBehaviour
        {
            float held;
            void Update()
            {
                var gm = GameManager.Instance;
                if (gm == null || GameUI.Instance == null || gm.Flow != GameManager.FlowState.Title) { held = 0f; return; }
                held += Time.unscaledDeltaTime;
                if (held < 1.5f) return;
                Debug.Log("[Opening] 확인용 자동 시작: 작전 시작");
                Chapters.ChapterRunner.NewCampaign();
                gm.OpenBriefing();
                Destroy(gameObject);
            }
        }

        /// <summary>자동 시험 · 사람플레이 장치: 따로 켜지 않으면 재생하지 않는다</summary>
        public static bool AutoSkip
        {
            get
            {
                if (forced) return false;
                if (Application.isBatchMode || humanPlay) return true;
                foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("-autotest")) return true;
#if UNITY_EDITOR
                if (UnityEditor.SessionState.GetBool("sp.playtest.running", false)) return true;
#endif
                return false;
            }
        }

        /// <summary>실행 옵션으로 오프닝을 켰는가(사람플레이 장치가 기다릴지 정한다)</summary>
        public static bool Wanted => forced;

        /// <summary>타이틀 「작전 시작 / 새 작전」(ChapterRunner.NewCampaign)이 부른다</summary>
        public static void Arm() { Armed = true; Completed = false; }
        /// <summary>이어 하기 · 밤 고르기 · 자동 플레이: 오프닝 없음</summary>
        public static void Disarm() { Armed = false; Completed = false; }
        /// <summary>오프닝이 끝났다(끝까지 봄 · 건너뜀 · 작전 시작으로 끊김 모두). 인자 = 끝까지 봤는가. 이때 흐름은 브리핑이고, 화면 · 카메라 · 커서는 이미 돌려놓은 뒤다</summary>
        public static event Action<bool> Finished;
        public static void SkipNow() { if (Instance != null && Playing) Instance.skip = true; }

        static void OnFlow(GameManager.FlowState f)
        {
            if (Playing && f != GameManager.FlowState.Briefing)
            {
                // 장면 도중에 작전이 시작됐다(자동 플레이가 「작전 개시」를 불렀다) → 그 자리에서 끝낸다
                if (Instance != null) Instance.Abort();
                return;
            }
            if (f != GameManager.FlowState.Briefing || !Armed) return;
            Armed = false;
            if (AutoSkip) { Debug.Log("[Opening] 재생 안 함: 자동 시험 · 사람플레이"); return; }
            if (seenThisSession && !forced) { Debug.Log("[Opening] 재생 안 함: 이번 실행에서 이미 봄"); return; }
            if (Camera.main == null) { Debug.Log("[Opening] 재생 안 함: 카메라 없음"); return; }
            if (Instance == null) new GameObject("OpeningCinematic").AddComponent<OpeningCinematic>();
            Instance.Begin();
        }

        // ---------------- 상태 ----------------
        bool skip, aborted;
        float frameDt, holdTime;
        Camera cam;
        Vector3 camPos0; Quaternion camRot0; float camFov0;
        bool cursorWas; CursorLockMode cursorLockWas;
        Transform setRoot;
        readonly List<Behaviour> offBehaviours = new List<Behaviour>();
        readonly List<Renderer> offRenderers = new List<Renderer>();
        readonly List<Light> offLights = new List<Light>();
        readonly List<Canvas> offCanvases = new List<Canvas>();
        AudioSource audioSrc;

        Font font;
        GameObject canvasGo;
        Image fade, barTop, barBottom, skipFill;
        RawImage picture;
        Text subtitle, caption, titleBig, titleSmall, titleLabel, skipText;
        CanvasGroup captionGroup, titleGroup, skipGroup, subtitleGroup, pictureGroup;
        float subtitleTimer, captionAge = -1f, endFade = -1f;

        void Awake() { Instance = this; }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; if (Playing) TutorialStage.OpeningFinished(); Playing = false; }
        }

        void Begin()
        {
            Playing = true; Completed = false; seenThisSession = true;
            TutorialStage.OpeningRunning = true; // 조작 연습은 이것이 꺼진 뒤에 시작한다(TutorialStage)
            Clock = 0f; CutIndex = 0; CutName = ""; skip = false; aborted = false; holdTime = 0f; endFade = -1f;
            Log.Clear();
            Log.AppendLine("오프닝 장면");
            cam = Camera.main;
            if (canvasGo == null) BuildUi();
            canvasGo.SetActive(true);
            SetFade(1f); // 단추를 누른 그 프레임에 검은 막(뒤에서 타이틀 → 브리핑으로 바뀌는 것이 보이지 않게)
            subtitle.text = ""; subtitleTimer = 0f; captionAge = -1f; captionGroup.alpha = 0f; titleGroup.alpha = 0f; pictureGroup.alpha = 0f;
            subtitleGroup.alpha = 0f; skipGroup.alpha = 0f;
            SetBars(1f);
            if (audioSrc == null)
            {
                audioSrc = gameObject.AddComponent<AudioSource>();
                audioSrc.playOnAwake = false; audioSrc.spatialBlend = 0f; audioSrc.ignoreListenerPause = true;
            }
            TakeScene();
            StartCoroutine(Run());
            Debug.Log("[Opening] 시작");
        }

        void TakeScene()
        {
            camPos0 = cam.transform.position; camRot0 = cam.transform.rotation; camFov0 = cam.fieldOfView;
            cursorWas = Cursor.visible; cursorLockWas = Cursor.lockState;
            Cursor.visible = false;
            offBehaviours.Clear(); offRenderers.Clear(); offLights.Clear(); offCanvases.Clear();
            foreach (var b in cam.GetComponents<MonoBehaviour>())
                if (b != null && b.enabled && (b is ThirdPersonCamera || b is TopDownCamera)) { b.enabled = false; offBehaviours.Add(b); }
            // 놀이용 표시물(시야 부채꼴, 머리 위 상태 표시, 소음 고리, 탈출 지점 표시)은 장면에 나오지 않게
            foreach (var v in FindObjectsByType<VisionCone>(FindObjectsSortMode.None)) Hide(v, v.GetComponent<Renderer>());
            foreach (var s in FindObjectsByType<GuardStatusIndicator>(FindObjectsSortMode.None))
                Hide(s, s.label != null ? s.label.GetComponent<Renderer>() : null, s.orb, s.barRenderer);
            foreach (var n in FindObjectsByType<PlayerNoiseRing>(FindObjectsSortMode.None)) Hide(n, n.GetComponent<Renderer>());
            foreach (var z in FindObjectsByType<ExtractionZone>(FindObjectsSortMode.None))
            {
                Hide(z, z.marker);
                if (z.beacon != null && z.beacon.enabled) { z.beacon.enabled = false; offLights.Add(z.beacon); }
            }
            // 게임 화면(타이틀 · 브리핑)은 장면 동안 그리지 않는다. 끝나면 검은 막 아래에서 다시 켠다
            var ui = GameUI.Instance;
            if (ui != null)
                foreach (var c in ui.GetComponentsInChildren<Canvas>(true))
                    if (c != null && c.enabled && c.isRootCanvas) { c.enabled = false; offCanvases.Add(c); }
            setRoot = new GameObject("OpeningSet").transform;
            setRoot.SetParent(transform, false);
        }

        void Hide(Behaviour b, params Renderer[] rs)
        {
            if (b != null && b.enabled) { b.enabled = false; offBehaviours.Add(b); }
            if (rs == null) return;
            foreach (var r in rs) if (r != null && r.enabled) { r.enabled = false; offRenderers.Add(r); }
        }

        void ReturnScene()
        {
            foreach (var r in offRenderers) if (r != null) r.enabled = true;
            foreach (var l in offLights) if (l != null) l.enabled = true;
            foreach (var b in offBehaviours) if (b != null) b.enabled = true;
            foreach (var c in offCanvases) if (c != null) c.enabled = true;
            offRenderers.Clear(); offLights.Clear(); offBehaviours.Clear(); offCanvases.Clear();
            if (setRoot != null) Destroy(setRoot.gameObject);
            if (cam != null) { cam.transform.SetPositionAndRotation(camPos0, camRot0); cam.fieldOfView = camFov0; }
            Cursor.visible = cursorWas; Cursor.lockState = cursorLockWas;
        }

        // ---------------- 매 프레임 ----------------
        void Update()
        {
            float raw = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (!Playing)
            {
                // 끝난 뒤: 검은 막을 걷으며 브리핑을 드러낸다
                if (endFade >= 0f)
                {
                    endFade += raw;
                    float a = 1f - Mathf.Clamp01(endFade / 0.7f);
                    SetFade(a); SetBars(a);
                    subtitleGroup.alpha = 0f; skipGroup.alpha = 0f;
                    if (a <= 0f) { endFade = -1f; canvasGo.SetActive(false); }
                }
                return;
            }
            frameDt = raw;
            Clock += frameDt;

            // 건너뛰기: Esc 바로, 아무 키 길게. 처음 0.6초는 타이틀에서 누르던 단추일 수 있어 받지 않는다
            if (Clock > 0.6f)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) skip = true;
                holdTime = Input.anyKey ? holdTime + frameDt : 0f;
                if (holdTime >= HoldToSkip) skip = true;
            }
            if (skipAt >= 0f && Clock >= skipAt) skip = true;
            skipFill.rectTransform.sizeDelta = new Vector2(320f * Mathf.Clamp01(holdTime / HoldToSkip), 4f);
            skipGroup.alpha = Mathf.MoveTowards(skipGroup.alpha, Clock < 6f || holdTime > 0f ? 1f : 0.45f, frameDt * 2f);

            if (subtitleTimer > 0f)
            {
                subtitleTimer -= frameDt;
                subtitleGroup.alpha = Mathf.Min(subtitleGroup.alpha + frameDt / 0.25f, Mathf.Clamp01(subtitleTimer / 0.35f));
            }
            else subtitleGroup.alpha = 0f;

            if (captionAge >= 0f)
            {
                captionAge += frameDt;
                captionGroup.alpha = Mathf.Clamp01((captionAge - 0.7f) / 0.6f) * Mathf.Clamp01((5.2f - captionAge) / 0.8f);
                if (captionAge > 5.2f) captionAge = -1f;
            }
        }

        // ---------------- 진행 ----------------
        struct Cue { public float at, sec; public string id, text; public bool radio; }
        /// <summary>id = 대사 키(나중에 음성 파일 이름 vo_&lt;id&gt;)</summary>
        static Cue C(float at, string id, string text, float sec, bool radio = false) => new Cue { at = at, id = id, text = text, sec = sec, radio = radio };

        IEnumerator Run()
        {
            for (float t = 0f; t < 0.4f && !skip; t += frameDt) yield return null; // 검은 화면에서 한 숨
            yield return HarborCut();
            yield return CraneCut();
            yield return GuardCut();
            yield return WarehouseCut();
            yield return SnackbarCut();
            yield return HeroCut();
            yield return TitleCut();
            Finish();
        }

        void Finish()
        {
            if (!Playing) return;
            Completed = !skip && !aborted;
            Log.AppendLine(aborted ? $"[{Clock:0.0}s] 작전이 시작되어 끝냄" : skip ? $"[{Clock:0.0}s] 건너뜀" : $"[{Clock:0.0}s] 끝");
            Debug.Log($"[Opening] {(aborted ? "작전 시작으로 끝냄" : skip ? "건너뜀" : "끝")} ({Clock:0.0}s, 컷 {CutIndex})");
            titleGroup.alpha = 0f; captionGroup.alpha = 0f; subtitleGroup.alpha = 0f; pictureGroup.alpha = 0f; skipGroup.alpha = 0f;
            if (audioSrc != null) audioSrc.Stop();
            ReturnScene();
            Playing = false;
            TutorialStage.OpeningFinished();
            if (aborted) { SetFade(0f); SetBars(0f); endFade = -1f; canvasGo.SetActive(false); }
            else { SetFade(1f); endFade = 0f; }
            if (shotDir != null)
            {
                try { File.WriteAllText(Path.Combine(shotDir, "opening_log.txt"), Log.ToString(), Encoding.UTF8); }
                catch (Exception e) { Debug.LogWarning("[Opening] 기록을 쓰지 못함: " + e.Message); }
            }
            try { Finished?.Invoke(Completed); } catch (Exception e) { Debug.LogException(e); }
            if (quitAfter) StartCoroutine(QuitSoon());
        }

        IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(2f); // 마지막 사진 · 기록이 디스크에 닿을 시간
            Application.Quit();
        }

        void Abort()
        {
            if (!Playing) return;
            aborted = true; skip = true;
            StopAllCoroutines();
            Finish();
        }

        /// <summary>
        /// 카메라 한 컷: p0 → p1로 천천히 움직이며 l0 → l1을 본다. 앞뒤는 검은 막으로 잇는다.
        /// cues는 컷 안의 시각(초)에 맞춰 자막을 띄운다. tick은 컷 안의 시각을 받아 소품을 움직인다. shotAt = 확인 사진을 찍는 시각.
        /// </summary>
        IEnumerator Shot(string name, float seconds, Vector3 p0, Vector3 l0, Vector3 p1, Vector3 l1, float fov0, float fov1,
            string place, Cue[] cues, Action<float> tick = null, float fadeIn = 1.0f, float fadeOut = 0.8f, float shotAt = -1f)
        {
            if (skip) yield break;
            CutIndex++; CutName = name;
            Log.AppendLine($"[{Clock:0.0}s] 컷 {CutIndex} {name} ({seconds:0.#}초)" + (string.IsNullOrEmpty(place) ? "" : " — " + place));
            if (!string.IsNullOrEmpty(place)) { caption.text = place; captionAge = 0f; } else { captionAge = -1f; captionGroup.alpha = 0f; }
            int ci = 0, pi = 0;
            bool shot = false;
            bool perCue = shotAt < 0f && cues != null && cues.Length > 0; // 자막마다 1장(뜬 지 1.2초 뒤), 자막이 없으면 컷 가운데 1장
            if (!perCue && shotAt < 0f) shotAt = seconds * 0.5f;
            for (float t = 0f; t < seconds && !skip; t += frameDt)
            {
                float u = t / seconds;
                Vector3 pos = Vector3.Lerp(p0, p1, u), look = Vector3.Lerp(l0, l1, u);
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
                cam.fieldOfView = Mathf.Lerp(fov0, fov1, u);
                float a = 0f;
                if (fadeIn > 0f) a = Mathf.Max(a, 1f - t / fadeIn);
                if (fadeOut > 0f) a = Mathf.Max(a, (t - (seconds - fadeOut)) / fadeOut);
                SetFade(Mathf.Clamp01(a));
                while (cues != null && ci < cues.Length && t >= cues[ci].at) { Say(cues[ci]); ci++; }
                if (tick != null) tick(t);
                if (perCue) { if (pi < cues.Length && t >= cues[pi].at + 1.2f) { Photo(cues[pi].id); pi++; } }
                else if (!shot && t >= shotAt) { shot = true; Photo("cut"); }
                yield return null;
            }
            if (fadeOut > 0f || skip) SetFade(1f);
            captionAge = -1f; captionGroup.alpha = 0f;
        }

        void Photo(string tag)
        {
            if (shotDir == null) return;
            string file = Path.Combine(shotDir, $"opening_cut{CutIndex}_{tag}.png"); // 파일 이름은 영문 · 숫자만(컷 이름은 opening_log.txt에)
            try { ScreenCapture.CaptureScreenshot(file); Log.AppendLine($"[{Clock:0.0}s]   사진: {file}"); }
            catch (Exception e) { Debug.LogWarning("[Opening] 사진을 찍지 못함: " + e.Message); }
        }

        void Say(Cue c)
        {
            subtitle.text = c.text;
            subtitleTimer = c.sec;
            Log.AppendLine($"[{Clock:0.0}s]   자막 {c.id} ({c.sec:0.#}초): {StripTags(c.text)}");
            // 음성: Resources/GameAudio/vo_<id>가 있으면 그것을, 없으면 무전 대사에만 짧은 무전음
            if (VoiceReady(c.id)) { VarcoSound.PlayUI("vo_" + c.id, 1f); return; }
            if (!c.radio || audioSrc == null) return;
            var am = AudioManager.Instance;
            if (am != null && am.radioBeep != null) audioSrc.PlayOneShot(am.radioBeep, 0.4f * GameSettings.SfxVolume);
        }

        static readonly Dictionary<string, bool> voiceKnown = new Dictionary<string, bool>();
        static bool VoiceReady(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (voiceKnown.TryGetValue(id, out bool has)) return has;
            has = Resources.Load<AudioClip>("GameAudio/vo_" + id) != null;
            voiceKnown[id] = has;
            return has;
        }

        static string StripTags(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool tag = false;
            foreach (char ch in s)
            {
                if (ch == '<') tag = true;
                else if (ch == '>') tag = false;
                else if (!tag) sb.Append(ch);
            }
            return sb.ToString();
        }

        // ---------------- 카메라 자리 고르기 ----------------

        /// <summary>카메라 자리가 물체 속이거나 볼 곳이 가까이서 가려지면 위로 올린다(EndingCinematics와 같은 방식)</summary>
        static float Lift(Vector3 pos, Vector3 look)
        {
            float up = 0f;
            for (int i = 0; i < 6; i++)
            {
                Vector3 p = pos + Vector3.up * up;
                float d = Vector3.Distance(p, look);
                bool inside = Physics.CheckSphere(p, 0.35f, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = Physics.Linecast(p, look, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) && hit.distance < d * 0.6f;
                if (!inside && !blocked) break;
                up += 1.2f;
            }
            return up;
        }

        /// <summary>피사체보다 앞에서 화면을 가리는 물체가 화면의 몇 %를 덮는지(9×6 광선)</summary>
        static float FrameBlocked(Vector3 p, Vector3 look, float vfov, float groundY)
        {
            Vector3 f = (look - p).normalized;
            Vector3 r = Vector3.Cross(Vector3.up, f).normalized, u = Vector3.Cross(f, r);
            float th = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad), tw = th * 16f / 9f;
            float reach = Vector3.Distance(p, look) * 0.8f;
            int hit = 0, all = 0;
            for (int i = 0; i < 9; i++)
                for (int j = 0; j < 6; j++)
                {
                    float sx = (i / 8f * 2f - 1f) * 0.97f, sy = (j / 5f * 2f - 1f) * 0.95f;
                    Vector3 dir = (f + r * (sx * tw) + u * (sy * th)).normalized;
                    all++;
                    if (Physics.Raycast(p, dir, out RaycastHit h, reach, ~0, QueryTriggerInteraction.Ignore) && h.point.y > groundY + 0.15f) hit++;
                }
            return all > 0 ? (float)hit / all : 0f;
        }

        static readonly float[] YawTry = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f, 150f, -150f, 180f };
        static readonly float[] DistTry = { 1f, 0.78f };

        /// <summary>
        /// 사람(서 있는 발 자리 feet)을 찍을 카메라 자리: 바라는 방향(prefYaw, 도)에서 시작해 좌우로 돌려 가며
        /// 자리가 비어 있고, 가슴까지 막히지 않고, 화면을 가리는 것이 가장 적은 곳을 고른다. 못 찾으면 false.
        /// </summary>
        static bool Vantage(Vector3 feet, float chest, float dist, float height, float fov, float prefYaw, out Vector3 pos, out float blockedBest)
        {
            Vector3 target = feet + Vector3.up * chest;
            pos = Vector3.zero; blockedBest = 1f;
            foreach (float scale in DistTry)
                foreach (float dy in YawTry)
                {
                    float d = dist * scale;
                    Vector3 dir = Quaternion.Euler(0f, prefYaw + dy, 0f) * Vector3.forward;
                    Vector3 p = feet + dir * d + Vector3.up * height;
                    if (Physics.CheckSphere(p, 0.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    float len = Vector3.Distance(p, target);
                    if (Physics.Linecast(p, target, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) && h.distance < len - 0.9f) continue; // 끝 0.9m는 그 사람 자신의 몸
                    float b = FrameBlocked(p, target, fov, feet.y);
                    if (b < blockedBest) { blockedBest = b; pos = p; }
                    if (b < 0.06f) return true; // 충분히 트였다: 바라는 방향에 가까운 것을 쓴다
                }
            return blockedBest < 0.3f;
        }

        Light SetLight(Vector3 at, Color c, float candela, float range)
        {
            var go = new GameObject("OpeningLight");
            go.transform.SetParent(setRoot, false);
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.color = c;
            l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            l.intensity = candela;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = false;
            return l;
        }

        void ClearLights()
        {
            if (setRoot == null) return;
            foreach (var l in setRoot.GetComponentsInChildren<Light>()) Destroy(l.gameObject);
        }

        // ================= 컷 1: 해령항 야드 전경 =================
        IEnumerator HarborCut()
        {
            if (skip) yield break;
            // 부두 북쪽 위에서 야드 너머 7번 창고를 본다(첫째 밤 시작 연출과 같은 자리 — 사진으로 확인된 구도). 천천히 내려가며 다가간다
            Vector3 p0 = StoryDirector.YardShotPos + new Vector3(-1.2f, 0.5f, 0.9f), p1 = StoryDirector.YardShotPos + new Vector3(1.4f, -0.4f, -1.0f);
            Vector3 look = StoryDirector.YardShotLook;
            yield return Shot("해령항 야드", 8.8f, p0, look + Vector3.up * 0.6f, p1, look, 50f, 46f, "해령항 · 새벽 1시 40분", new[]
            {
                C(1.4f, "op_01", Narr + "해령항, 벨로스 7번 물류 창고." + End, 3.3f),
                C(5.0f, "op_02", Narr + "3주 전 이 시각, 여기서 한 사람이 쓰러졌다." + End, 3.4f),
            }, null, 1.3f, 0.8f);
        }

        // ================= 컷 2: 멈춰 선 크레인 7 =================
        IEnumerator CraneCut()
        {
            if (skip) yield break;
            // 크레인 7(부두 북쪽, 붐 높이 36m). 결말의 뉴스 컷과 같은 자리에서, 아래에서 위로 천천히 올려다본다(사고 장면은 재현하지 않는다 — 멈춰 선 기계만)
            Vector3 look = new Vector3(-60f, 30f, 33.5f);
            Vector3 p0 = new Vector3(-34f, 18f, -4f), p1 = new Vector3(-36.2f, 18.7f, -1.2f);
            bool creak = false;
            yield return Shot("크레인 7", 11.2f, p0, look + Vector3.down * 9f, p1, look, 35f, 32f, "크레인 7", new[]
            {
                C(0.9f, "op_03", Narr + "야간 하역 노동자 한도윤. 크레인 7에 깔려, 아직 깨어나지 못했다." + End, 5.0f),
                C(6.3f, "op_04", Narr + "회사는 「작업자 부주의」 한 줄로 사건을 닫았다." + End, 3.9f),
            }, t =>
            {
                if (!creak && t > 0.6f) { creak = true; VarcoSound.PlayUI("crane_creak", 0.35f); }
            });
        }

        // ================= 컷 3: 당직 경비조 =================
        IEnumerator GuardCut()
        {
            if (skip) yield break;
            var cues = new[]
            {
                C(0.9f, "op_05", Narr + "그날 밤 당직 경비조는 119보다 먼저, 11분 동안 현장을 치웠다." + End, 5.3f),
                C(6.6f, "op_06", Narr + "그 값으로 수당을 받고, 지금도 같은 창고를 지킨다." + End, 4.1f),
            };
            const float fov = 30f;
            const string place = "벨로스 경비조 · 그날 밤의 당직조";
            // 서 있는 경비 한 명을 멀리서 좁은 화각으로. 서쪽(부두 · 야드) 경비부터 찾는다
            var guards = new List<GuardAI>();
            foreach (var g in GuardAI.All) if (g != null && g.gameObject.activeInHierarchy && !g.IsKnockedOut) guards.Add(g);
            guards.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            GuardAI pick = null; Vector3 at = Vector3.zero; float best = 1f;
            foreach (var g in guards)
            {
                Transform gt = g.transform;
                if (Vantage(gt.position, 1.3f, 6.2f, 1.45f, fov, gt.eulerAngles.y + 35f, out Vector3 p, out float b) && b < best)
                {
                    best = b; pick = g; at = p;
                    if (b < 0.06f) break;
                }
            }
            if (pick != null)
            {
                Vector3 chest = pick.transform.position + Vector3.up * 1.3f;
                Vector3 fwd = (chest - at).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                Vector3 p1 = at + side * 0.8f + fwd * 0.5f;
                if (Physics.CheckSphere(p1, 0.4f, ~0, QueryTriggerInteraction.Ignore) || Physics.Linecast(at, p1, ~0, QueryTriggerInteraction.Ignore)) p1 = at + fwd * 0.4f;
                // 옆 뒤에서 닿는 찬 빛 한 줄기(윤곽이 밤 배경에서 떨어지게). 장면이 끝나면 없앤다 — 들킴 판정과는 무관
                SetLight(chest - side * 1.8f + fwd * 1.2f + Vector3.up * 0.9f, new Color(0.62f, 0.78f, 1f), 14f, 5f);
                Log.AppendLine($"  경비: {pick.name}, 가림 {best * 100f:0}%");
                Vector3 l0 = chest + Vector3.up * 0.1f;
                yield return Shot("당직 경비조", 11.6f, at, l0, p1, l0, fov, fov - 2f, place, cues);
                ClearLights();
                yield break;
            }
            // 경비를 찍을 자리가 없으면: 야드 출입문 쪽에서 창고를 본다
            Log.AppendLine("  경비를 찍을 자리를 못 찾음 → 야드 출입문 쪽 전경으로 대신");
            Vector3 door = new Vector3(-15.5f, 2.0f, -1f);
            Vector3 q0 = new Vector3(-37f, 2.2f, -4.4f), q1 = new Vector3(-35.4f, 2.1f, -4.0f);
            float up = Mathf.Max(Lift(q0, door), Lift(q1, door));
            q0.y += up; q1.y += up;
            yield return Shot("당직 경비조", 11.6f, q0, door, q1, door, 40f, 38f, place, cues);
        }

        // ================= 컷 4: 7번 창고 정면 =================
        IEnumerator WarehouseCut()
        {
            if (skip) yield break;
            Vector3 door = new Vector3(-15.5f, 2.0f, -1f); // 홀 하역문
            Vector3 p0 = new Vector3(-29f, 1.5f, -2.5f), p1 = new Vector3(-26.2f, 1.6f, -1.9f);
            float up = Mathf.Max(Lift(p0, door), Lift(p1, door));
            p0.y += up; p1.y += up;
            yield return Shot("7번 창고", 9.2f, p0, door + Vector3.up * 0.5f, p1, door, 45f, 41f, "벨로스 7번 창고", new[]
            {
                C(0.9f, "op_07", Narr + "그날 밤의 진짜 기록은 이 창고 금고 안에 있다." + End, 3.7f),
                C(5.0f, "op_08", Gold + "모레 아침 9시, 그 기록은 폐기된다." + End, 3.4f),
            });
        }

        // ================= 컷 5: 부두 앞 새벽 분식집(밤 사이 장면과 같은 그림) =================
        IEnumerator SnackbarCut()
        {
            if (skip) yield break;
            var tex = Resources.Load<Texture2D>("Interlude/snackbar");
            var cues = new[]
            {
                C(1.0f, "op_09", StoryDirector.Mother + "도윤이는 매일 새벽 두 시 반, 저 자리에 앉았어. 3주째 비어 있다.", 5.3f, true),
                C(6.8f, "op_10", StoryDirector.Mother + "일곱째. 지워지기 전에, 그 기록을 가져와.", 3.8f, true),
            };
            const float len = 11.4f;
            const string place = "부두 앞 새벽 분식집";
            Vector3 cp = cam.transform.position, cl = cp + cam.transform.forward * 5f;
            float f = cam.fieldOfView;
            if (tex == null)
            {
                // 그림이 없으면 검은 화면 위 자막만(대사는 빠뜨리지 않는다)
                Log.AppendLine("  분식집 그림 없음 → 검은 화면");
                yield return Shot("새벽 분식집", len, cp, cl, cp, cl, f, f, place, cues, t => SetFade(1f));
                yield break;
            }
            picture.texture = tex;
            float aspect = tex.width / (float)tex.height;
            var rt = picture.rectTransform;
            rt.sizeDelta = aspect >= 16f / 9f ? new Vector2(1080f * aspect, 1080f) : new Vector2(1920f, 1920f / aspect);
            rt.localScale = new Vector3(1.05f, 1.05f, 1f); rt.anchoredPosition = Vector2.zero;
            pictureGroup.alpha = 1f;
            yield return Shot("새벽 분식집", len, cp, cl, cp, cl, f, f, place, cues, t =>
            {
                // 빈 의자 쪽으로 천천히 다가간다(그림 가운데에서 오른쪽 아래). 위아래 검은 띠가 가장자리를 덮는다
                float u = Mathf.SmoothStep(0f, 1f, t / len);
                float s = Mathf.Lerp(1.05f, 1.15f, u);
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = new Vector2(Mathf.Lerp(0f, -85f, u), Mathf.Lerp(0f, 72f, u));
            });
            pictureGroup.alpha = 0f;
        }

        // ================= 컷 6: GHOST-7 =================
        IEnumerator HeroCut()
        {
            if (skip) yield break;
            var cues = new[]
            {
                C(0.9f, "op_11", StoryDirector.Mother + "길을 막는 놈은… 네가 정해.", 3.6f, true),
                C(5.0f, "op_12", Narr + "칼은 죽이고, 주먹은 기절시킨다. 죽인 수가 결말을 가른다." + End, 4.7f),
            };
            var gm = GameManager.Instance;
            Transform pt = gm != null && gm.player != null ? gm.player.transform : null;
            const float fov = 36f;
            Vector3 at = Vector3.zero; float blocked = 1f;
            // 등 뒤 오른쪽 아래에서: 주인공의 어깨 너머로 밤의 부두가 보인다(얼굴은 첫째 밤 시작 연출이 비춘다)
            if (pt != null && Vantage(pt.position, 1.25f, 3.5f, 1.05f, fov, pt.eulerAngles.y + 180f - 32f, out at, out blocked))
            {
                Vector3 chest = pt.position + Vector3.up * 1.3f;
                Vector3 toHero = (chest - at).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, toHero);
                Vector3 p1 = at + toHero * 0.55f + Vector3.up * 0.08f;
                // 임시 빛 두 개(장면 동안만): 카메라 반대편 뒤에서 윤곽을 따는 찬 빛, 카메라 옆에서 옷 결을 살리는 약한 따뜻한 빛
                SetLight(chest + toHero * 1.3f - side * 1.1f + Vector3.up * 0.9f, new Color(0.6f, 0.8f, 1f), 16f, 4.5f);
                SetLight(at + side * 1.2f + Vector3.up * 0.5f, new Color(1f, 0.9f, 0.78f), 5f, 5f);
                Log.AppendLine($"  주인공: 자리 ({pt.position.x:0.0}, {pt.position.z:0.0}), 가림 {blocked * 100f:0}%");
                // 주인공을 화면 왼쪽 3분의 1에 두고 오른쪽에 밤 풍경을 비운다
                Vector3 look = chest + side * 0.55f + Vector3.up * 0.05f;
                yield return Shot("GHOST-7", 10.5f, at, look, p1, look + Vector3.up * 0.08f, fov, fov - 2f, null, cues);
                ClearLights();
                yield break;
            }
            // 주인공을 찍을 자리가 없으면: 야드 전경을 한 번 더(대사는 빠뜨리지 않는다)
            Log.AppendLine("  주인공을 찍을 자리를 못 찾음 → 야드 전경으로 대신");
            Vector3 p0 = StoryDirector.YardShotPos + new Vector3(1.4f, -0.4f, -1.0f), look2 = StoryDirector.YardShotLook;
            yield return Shot("GHOST-7", 10.5f, p0, look2, p0 + new Vector3(1.2f, -0.3f, -0.8f), look2, 44f, 41f, null, cues);
        }

        // ================= 컷 7: 제목 =================
        IEnumerator TitleCut()
        {
            if (skip) yield break;
            CutIndex++; CutName = "제목";
            const float len = 6.2f;
            Log.AppendLine($"[{Clock:0.0}s] 컷 {CutIndex} 제목 ({len:0.#}초)");
            titleLabel.text = "벨로스 7번 창고 · 기록 폐기까지 사흘 밤";
            titleBig.text = "GHOST-7";
            titleSmall.text = "길을 막는 경비조를 몇이나 남길지는 당신이 정한다."; // 숫자(「여섯」)는 쓰지 않는다: 세 밤을 합치면 경비가 6명이 아니다
            SetFade(1f);
            bool shot = false;
            for (float t = 0f; t < len && !skip; t += frameDt)
            {
                titleGroup.alpha = Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01((len - t) / 0.7f);
                if (!shot && t >= 2.6f) { shot = true; Photo("title"); }
                yield return null;
            }
            titleGroup.alpha = 0f;
        }

        // ================= 화면 덮개 =================
        void SetFade(float a) { var c = fade.color; c.a = Mathf.Clamp01(a); fade.color = c; }

        void SetBars(float w)
        {
            float h = BarHeight * Mathf.Clamp01(w);
            barTop.rectTransform.sizeDelta = new Vector2(0f, h);
            barBottom.rectTransform.sizeDelta = new Vector2(0f, h);
        }

        RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        Image Box(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color c)
        {
            var img = Rect(name, parent, anchor, pivot, pos, size).gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        Text Label(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, int fontSize, Color c, TextAnchor align, FontStyle style = FontStyle.Normal, bool shadow = true)
        {
            var t = Rect(name, parent, anchor, pivot, pos, size).gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = c;
            t.alignment = align;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            if (shadow)
            {
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
                sh.effectDistance = new Vector2(2f, -2f);
            }
            return t;
        }

        Image Stretch(string name, Transform parent, bool top, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 0f);
            var img = go.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        void BuildUi()
        {
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Arial" }, 32); }
            catch { font = null; }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            canvasGo = new GameObject("OpeningCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 45; // 게임 화면(UICanvas 10) · 결말 장면(40) 위, 밤 표지(500) · 밤 사이 장면(600) 아래
            canvas.pixelPerfect = true;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>(); // 검은 막이 아래 화면의 단추를 가로막게
            var root = canvasGo.transform;
            Vector2 tl = new Vector2(0f, 1f), tr = new Vector2(1f, 1f), mid = new Vector2(0.5f, 0.5f), bc = new Vector2(0.5f, 0f);

            // --- 그림 컷(분식집): 검은 막 · 검은 띠 아래 ---
            var pic = Rect("Picture", root, mid, mid, Vector2.zero, new Vector2(1920f, 1080f));
            picture = pic.gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            pictureGroup = pic.gameObject.AddComponent<CanvasGroup>();
            pictureGroup.blocksRaycasts = false; pictureGroup.interactable = false;
            pictureGroup.alpha = 0f;

            // --- 장소 · 시각 글 ---
            var cap = Rect("Caption", root, tl, tl, new Vector2(90f, -150f), new Vector2(1100f, 48f));
            captionGroup = cap.gameObject.AddComponent<CanvasGroup>();
            captionGroup.blocksRaycasts = false; captionGroup.interactable = false;
            Box("Back", cap, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-14f, 0f), new Vector2(600f, 54f), new Color(0f, 0f, 0f, 0.75f));
            Box("Mark", cap, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, 34f), new Color(1f, 0.88f, 0.63f, 0.9f));
            caption = Label("T", cap, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(1060f, 48f), 30, new Color(0.9f, 0.92f, 0.94f), TextAnchor.MiddleLeft);
            captionGroup.alpha = 0f;

            // --- 검은 막(그림 · 장소 글을 덮는다) ---
            var fgo = new GameObject("Fade", typeof(RectTransform));
            var frt = fgo.GetComponent<RectTransform>();
            frt.SetParent(root, false);
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            fade = fgo.AddComponent<Image>();
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.raycastTarget = true; // 장면 중에는 아래 화면(브리핑)의 단추가 눌리지 않게

            // --- 위아래 검은 띠 ---
            barTop = Stretch("BarTop", root, true, Color.black);
            barBottom = Stretch("BarBottom", root, false, Color.black);

            // --- 제목 ---
            var title = Rect("Title", root, mid, mid, Vector2.zero, new Vector2(1600f, 500f));
            titleGroup = title.gameObject.AddComponent<CanvasGroup>();
            titleGroup.blocksRaycasts = false; titleGroup.interactable = false;
            titleLabel = Label("Label", title, mid, mid, new Vector2(0f, 130f), new Vector2(1000f, 44f), 28, new Color(1f, 0.88f, 0.63f), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            titleBig = Label("Big", title, mid, mid, new Vector2(0f, 40f), new Vector2(1600f, 140f), 104, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Box("Rule", title, mid, mid, new Vector2(0f, -46f), new Vector2(360f, 2f), new Color(1f, 1f, 1f, 0.35f));
            titleSmall = Label("Small", title, mid, new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(1400f, 120f), 36, new Color(0.92f, 0.93f, 0.94f), TextAnchor.UpperCenter, FontStyle.Normal, false);
            titleSmall.lineSpacing = 1.25f;
            titleGroup.alpha = 0f;

            // --- 자막(아래 검은 띠 안) ---
            subtitle = Label("Subtitle", root, bc, bc, new Vector2(0f, 8f), new Vector2(1720f, BarHeight - 12f), 38, Color.white, TextAnchor.MiddleCenter);
            subtitleGroup = subtitle.gameObject.AddComponent<CanvasGroup>();
            subtitleGroup.blocksRaycasts = false; subtitleGroup.interactable = false;
            subtitleGroup.alpha = 0f;

            // --- 건너뛰기 안내(위 검은 띠 오른쪽, 작게) ---
            var sk = Rect("Skip", root, tr, tr, new Vector2(-40f, -34f), new Vector2(320f, 50f));
            skipGroup = sk.gameObject.AddComponent<CanvasGroup>();
            skipGroup.blocksRaycasts = false; skipGroup.interactable = false;
            skipText = Label("T", sk, tr, tr, Vector2.zero, new Vector2(360f, 34f), 24, new Color(0.7f, 0.74f, 0.78f), TextAnchor.MiddleRight, FontStyle.Normal, false);
            skipText.text = "건너뛰기: Esc · 아무 키 길게";
            Box("Track", sk, tr, tr, new Vector2(0f, -40f), new Vector2(320f, 4f), new Color(1f, 1f, 1f, 0.15f));
            skipFill = Box("Fill", sk, tl, tl, new Vector2(0f, -40f), new Vector2(0f, 4f), new Color(1f, 0.88f, 0.63f, 0.95f));
        }
    }
}

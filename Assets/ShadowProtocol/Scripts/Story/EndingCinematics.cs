using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace ShadowProtocol
{
    /// <summary>
    /// 결말 장면(2026-12-15, STORY.md 6판 「다음에 만들 것 — 결말 컷」, 사용자 지시 "5번은 만들고").
    /// 탈출 지점에서 「마더에게 맡긴다 / 모두에게 공개한다」를 고른 뒤, 결과 화면 전에 20~40초 장면을 보여 준다.
    /// 결말 4종 = 죽인 수(0명 「유령」 / 1명 이상 「피의 밤」) × 보낼 곳(1 마더 / 2 공개).
    ///   유령 × 마더   : 부두 오토바이 → 조용한 창고 앞(아르고스 판정 보류) → 병원 복도(가족 · 변호사) → 제목
    ///   유령 × 공개   : 부두 오토바이 → 멈춰 선 크레인 + 뉴스 화면 → 병원 복도(가족이 벽 TV를 본다) → 제목
    ///   피의 밤 × 마더 : 부두 오토바이 → 창고 앞 구급차 불빛(들것) → 병원 복도(복도 끝에 경광등 빛) → 제목
    ///   피의 밤 × 공개 : 부두 오토바이 → 창고 앞 구급차 불빛 → 멈춰 선 크레인 + 뉴스 화면(첫 줄이 「경비 N명 피살」) → 제목
    /// 기존 장소(부두 · 크레인 · 창고 앞)는 카메라 컷으로 쓰고, 새 장소(병원 복도)와 구급차 · 들것은 실행 중에 기본 도형으로 만든다.
    /// 사람(가족 둘 · 변호사 · 구급대원 둘)은 씬에 있는 경비 반장 모델을 실행 중에 복제해 쓴다(MakeActor): 뼈대와 스킨 메시만 새로 엮고
    /// (경비 스크립트 · 충돌체는 가져오지 않는다), 옷 색은 바탕색 텍스처를 읽어 옷 부분만 다시 칠하고, 앉기 · 서기 자세는 뼈를 돌려 잡는다.
    /// 모델을 못 찾으면 이어 붙인 도형 인형(Figure)으로 대신한다.
    /// 씬 파일은 건드리지 않는다. 뉴스 화면은 화면 덮개(uGUI)로 그린다(방송 자막 띠 · 흐르는 자막).
    /// 건너뛰기: 아무 키 길게(0.7초) 또는 Esc. 자동 시험(-autotest…, 배치 모드)에서는 재생하지 않는다(-endings 를 주면 재생).
    /// 2026-12-22 평가 "전부 멀리서 잡은 고정 화면": 결말마다 손 · 얼굴 가까운 컷을 넣었다(전체 길이는 그대로 40초 이하 — 있던 컷을 나눠 썼다).
    ///   모두: 기록을 든 GHOST-7의 손 → 탈 얼굴 / 유령 · 피의 밤 × 마더: 봉투를 건네는 손 / 유령 × 공개: 무릎 위 두 손 / 피의 밤: 들것을 쥔 구급대원 손
    /// 과한 표현은 피한다: 들것은 흰 천으로 덮인 모양뿐이고 피 · 상처는 그리지 않는다.
    /// </summary>
    public class EndingCinematics : MonoBehaviour
    {
        public static EndingCinematics Instance { get; private set; }
        /// <summary>결말 장면이 재생 중(HUD 숨김 · R 재시작 막기에 쓴다)</summary>
        public static bool Playing { get; private set; }
        /// <summary>장면 시작부터 흐른 시간(초). 프레임이 느려도 한 프레임에 0.1초까지만 간다(편집기 시험에서 한 프레임씩 넘길 때도 고르게)</summary>
        public static float Clock { get; private set; }
        public static int CutIndex { get; private set; }
        public static string CutName { get; private set; } = "";
        /// <summary>화면을 덮은 검은 막의 진하기(0~1). 사진 시험이 어두운 순간을 피하는 데 쓴다</summary>
        public static float FadeAlpha => Instance != null && Instance.fade != null ? Instance.fade.color.a : 0f;
        /// <summary>마지막 재생의 컷 · 자막 기록(시험 보고용)</summary>
        public static readonly StringBuilder Log = new StringBuilder();

        const string Radio = "<color=#A9B4BC>무전</color>  ";
        const string News = "<color=#E8ECF0>뉴스</color>  ";
        const float BarHeight = 118f;
        const float HoldToSkip = 0.7f;

        /// <summary>자동 시험에서는 결말 장면을 재생하지 않는다(결과 화면을 바로 기다리는 시험이 많다)</summary>
        public static bool AutoSkip
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                if (Array.IndexOf(args, "-endings") >= 0) return false;
                if (Application.isBatchMode) return true;
                foreach (var a in args) if (a.StartsWith("-autotest")) return true;
                return false;
            }
        }

        /// <summary>
        /// 결말 장면을 시작한다. 죽인 수 · 기절시킨 수는 KillLedger에서 읽는다. 끝나면(또는 건너뛰면) onDone을 부른다.
        /// 재생하지 않았으면 false(자동 시험, 카메라 없음, 이미 재생 중) — 그때 onDone은 부르지 않는다.
        /// </summary>
        /// <param name="force">시험용: 자동 시험 판정을 무시하고 재생</param>
        public static bool Play(int ending, Action onDone, bool force = false)
        {
            if (Playing) return false;
            if (!force && AutoSkip) return false;
            if (Camera.main == null) return false;
            if (Instance == null) new GameObject("EndingCinematics").AddComponent<EndingCinematics>();
            Instance.Begin(Mathf.Clamp(ending, 1, 2), onDone);
            return true;
        }

        public static void SkipNow() { if (Instance != null && Playing) Instance.skip = true; }

        // ---------------- 상태 ----------------
        int ending, kills, kos, guardsTotal;
        bool multiNight;
        bool bloody, skip;
        Action onDone;
        float frameDt, holdTime;
        Camera cam;
        Vector3 camPos0; Quaternion camRot0; float camFov0;
        bool alarmWas, alarmTaken;
        Transform setRoot;
        readonly List<Behaviour> offBehaviours = new List<Behaviour>();
        readonly List<Renderer> offRenderers = new List<Renderer>();
        readonly List<Light> offLights = new List<Light>();
        AudioSource audioSrc;

        // 깜박이는 것들(구급차 경광등, 병원 형광등 · TV)
        struct Flasher { public Light light; public Material lens; public Color color; public float candela, nits, phase; public int kind; }
        readonly List<Flasher> flashers = new List<Flasher>();

        // 화면 덮개
        Font font;
        GameObject canvasGo;
        Image fade, barTop, barBottom, skipFill, newsBand;
        Text subtitle, caption, titleBig, titleSmall, titleLabel, skipText, newsHead, newsSub, newsTicker, newsTag, newsClock;
        CanvasGroup captionGroup, titleGroup, newsGroup, skipGroup, subtitleGroup;
        RectTransform tickerRt, tickerMask;
        float subtitleTimer, captionAge = -1f, barsTarget, bars, endFade = -1f;

        void Awake() { Instance = this; }

        void OnDestroy()
        {
            if (alarmTaken) { EscapeAlarmFX.Enabled = alarmWas; alarmTaken = false; }
            if (Instance == this) { Instance = null; Playing = false; }
        }

        void Begin(int e, Action done)
        {
            ending = e; onDone = done;
            kills = Chapters.ChapterRunner.CampaignKillsIncludingNow; kos = Chapters.ChapterRunner.CampaignKnockoutsIncludingNow; bloody = kills > 0;
            guardsTotal = Chapters.ChapterRunner.CampaignGuardsIncludingNow; multiNight = Chapters.ChapterRunner.Campaign && Chapters.ChapterRunner.IsFinal;
            Playing = true; Clock = 0f; CutIndex = 0; CutName = ""; skip = false; holdTime = 0f; endFade = -1f;
            Log.Clear();
            Log.AppendLine($"결말 장면: {(bloody ? "피의 밤" : "유령")} × {(ending == 1 ? "마더에게 맡긴다" : "모두에게 공개한다")} (죽임 {kills}, 기절 {kos}, 근무한 경비 {guardsTotal}{(multiNight ? " · 사흘 합계" : "")})");
            cam = Camera.main;
            if (canvasGo == null) BuildUi();
            canvasGo.SetActive(true);
            SetFade(0f);
            subtitle.text = ""; subtitleTimer = 0f; captionAge = -1f; captionGroup.alpha = 0f; titleGroup.alpha = 0f; newsGroup.alpha = 0f;
            bars = 0f; barsTarget = 1f;
            if (audioSrc == null)
            {
                audioSrc = gameObject.AddComponent<AudioSource>();
                audioSrc.playOnAwake = false; audioSrc.spatialBlend = 0f; audioSrc.ignoreListenerPause = true;
            }
            TakeScene();
            StartCoroutine(Run());
            Debug.Log($"[ShadowProtocol] 결말 장면 시작: {(bloody ? "피의 밤" : "유령")} · 선택 {ending} (죽임 {kills}, 기절 {kos})");
        }

        // ---------------- 장면 빌려 쓰기 · 돌려놓기 ----------------
        void TakeScene()
        {
            camPos0 = cam.transform.position; camRot0 = cam.transform.rotation; camFov0 = cam.fieldOfView;
            offBehaviours.Clear(); offRenderers.Clear(); offLights.Clear();
            // 게임 카메라 조종을 잠시 끈다(장면이 카메라를 직접 움직인다)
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
            // 2026-12-22: 부두까지 쫓아온 경비가 첫 장면에 함께 찍히지 않게, 주인공 25 m 안의 경비는 그리지 않는다
            var pl = GameManager.Instance != null ? GameManager.Instance.player : null;
            if (pl != null)
                foreach (var g in FindObjectsByType<GuardAI>(FindObjectsSortMode.None))
                    if ((g.transform.position - pl.transform.position).sqrMagnitude < 25f * 25f)
                        foreach (var r in g.GetComponentsInChildren<Renderer>()) if (!r.forceRenderingOff) { r.forceRenderingOff = true; offGuards.Add(r); }
            // 탈출 단계의 붉은 경보등은 끈다(경보가 멎은 뒤의 장면 — 구급차 불빛과 섞이지 않게)
            alarmWas = EscapeAlarmFX.Enabled; alarmTaken = true;
            EscapeAlarmFX.Enabled = false;
            setRoot = new GameObject("EndingSet").transform;
            setRoot.SetParent(transform, false);
            flashers.Clear();
            humanSearched = false; humanSrc = null;
        }

        readonly List<Renderer> offGuards = new List<Renderer>();
        void Hide(Behaviour b, params Renderer[] rs)
        {
            if (b != null && b.enabled) { b.enabled = false; offBehaviours.Add(b); }
            if (rs == null) return;
            foreach (var r in rs) if (r != null && r.enabled) { r.enabled = false; offRenderers.Add(r); }
        }

        void ReturnScene()
        {
            foreach (var r in offRenderers) if (r != null) r.enabled = true;
            foreach (var r in offGuards) if (r != null) r.forceRenderingOff = false;
            offGuards.Clear();
            foreach (var l in offLights) if (l != null) l.enabled = true;
            foreach (var b in offBehaviours) if (b != null) b.enabled = true;
            offRenderers.Clear(); offLights.Clear(); offBehaviours.Clear();
            if (alarmTaken) { EscapeAlarmFX.Enabled = alarmWas; alarmTaken = false; }
            flashers.Clear();
            if (hero != null) { hero.Remove(); hero = null; }
            if (setRoot != null) Destroy(setRoot.gameObject);
            if (cam != null) { cam.transform.SetPositionAndRotation(camPos0, camRot0); cam.fieldOfView = camFov0; }
        }

        // ---------------- 매 프레임 ----------------
        void Update()
        {
            float raw = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // 끝난 뒤: 검은 막을 걷으며 결과 화면을 드러낸다
            if (!Playing)
            {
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

            // 건너뛰기: Esc 바로, 아무 키 길게. 처음 0.6초는 선택 창에서 누르던 키일 수 있어 받지 않는다
            if (Clock > 0.6f)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) skip = true;
                holdTime = Input.anyKey ? holdTime + frameDt : 0f;
                if (holdTime >= HoldToSkip) skip = true;
            }
            skipFill.rectTransform.sizeDelta = new Vector2(320f * Mathf.Clamp01(holdTime / HoldToSkip), 4f);
            skipGroup.alpha = Mathf.MoveTowards(skipGroup.alpha, Clock < 5f || holdTime > 0f ? 1f : 0.35f, frameDt * 2f);

            bars = Mathf.MoveTowards(bars, barsTarget, frameDt / 0.8f);
            SetBars(bars);

            if (subtitleTimer > 0f)
            {
                subtitleTimer -= frameDt;
                subtitleGroup.alpha = Mathf.Clamp01(subtitleTimer / 0.35f);
            }
            else subtitleGroup.alpha = 0f;

            if (captionAge >= 0f)
            {
                captionAge += frameDt;
                captionGroup.alpha = Mathf.Clamp01((captionAge - 0.7f) / 0.6f) * Mathf.Clamp01((5.2f - captionAge) / 0.8f);
                if (captionAge > 5.2f) captionAge = -1f;
            }

            if (newsGroup.alpha > 0.01f && tickerRt != null)
            {
                float x = tickerRt.anchoredPosition.x - 150f * frameDt;
                if (x < -tickerRt.sizeDelta.x) x = tickerMask.rect.width;
                tickerRt.anchoredPosition = new Vector2(x, 0f);
                int sec = 12 * 60 + Mathf.FloorToInt(Clock); // 새벽 3시 12분부터
                newsClock.text = $"03:{sec / 60 % 60:00}";
            }

            UpdateFlashers();
        }

        void UpdateFlashers()
        {
            for (int i = 0; i < flashers.Count; i++)
            {
                var f = flashers[i];
                float w;
                switch (f.kind)
                {
                    case 0: // 구급차 경광등: 1초 주기, 반 주기씩 번갈아 두 번 번쩍
                    {
                        float p = Mathf.Repeat(Clock + f.phase, 1f);
                        w = (p < 0.12f || (p > 0.2f && p < 0.32f)) ? 1f : 0.02f;
                        break;
                    }
                    case 1: // 낡은 형광등: 가끔 꺼질 듯 떤다
                    {
                        float n = Mathf.PerlinNoise(Clock * 9f, f.phase);
                        w = n < 0.32f ? 0.25f + n : 1f;
                        break;
                    }
                    default: // TV 불빛: 화면이 바뀌듯 천천히 출렁인다
                        w = 0.65f + 0.35f * Mathf.PerlinNoise(Clock * 2.3f, f.phase);
                        break;
                }
                if (f.light != null) f.light.intensity = f.candela * w;
                if (f.lens != null) f.lens.SetColor("_EmissiveColor", f.color.linear * (f.nits * w));
            }
        }

        // ---------------- 진행 ----------------
        struct Cue { public float at, sec; public string text; public bool radio; }
        static Cue C(float at, string text, float sec, bool radio = true) => new Cue { at = at, text = text, sec = sec, radio = radio };

        IEnumerator Run()
        {
            // 플레이 화면에서 검은 막으로
            for (float t = 0f; t < 0.6f && !skip; t += frameDt) { SetFade(t / 0.6f); yield return null; }
            SetFade(1f);
            yield return BikeCut();
            if (bloody) yield return AmbulanceCut();
            else if (ending == 1) yield return QuietYardCut();
            if (ending == 2) yield return NewsCut();
            if (ending == 1 || !bloody) yield return HospitalCut();
            yield return TitleCut();
            Finish();
        }

        void Finish()
        {
            Log.AppendLine(skip ? $"[{Clock:0.0}s] 건너뜀" : $"[{Clock:0.0}s] 끝");
            Debug.Log($"[ShadowProtocol] 결말 장면 {(skip ? "건너뜀" : "끝")} ({Clock:0.0}s)");
            SetFade(1f);
            titleGroup.alpha = 0f; newsGroup.alpha = 0f; captionGroup.alpha = 0f; subtitleGroup.alpha = 0f;
            if (audioSrc != null) audioSrc.Stop();
            ReturnScene();
            Playing = false;
            endFade = 0f;
            var done = onDone; onDone = null;
            if (done != null) done();
        }

        /// <summary>
        /// 카메라 한 컷: p0 → p1로 천천히 움직이며 l0 → l1을 본다. 앞뒤는 검은 막으로 잇는다.
        /// cues는 컷 안의 시각(초)에 맞춰 자막을 띄운다. tick은 컷 안의 시각을 받아 소품을 움직인다.
        /// </summary>
        IEnumerator Shot(string name, float seconds, Vector3 p0, Vector3 l0, Vector3 p1, Vector3 l1, float fov0, float fov1,
            string place, Cue[] cues, Action<float> tick = null, float fadeIn = 0.9f, float fadeOut = 0.8f)
        {
            if (skip) yield break;
            CutIndex++; CutName = name;
            Log.AppendLine($"[{Clock:0.0}s] 컷 {CutIndex} {name} ({seconds:0.#}초)" + (string.IsNullOrEmpty(place) ? "" : " — " + place));
            if (!string.IsNullOrEmpty(place)) { caption.text = place; captionAge = 0f; } else { captionAge = -1f; captionGroup.alpha = 0f; }
            int ci = 0;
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
                yield return null;
            }
            if (fadeOut > 0f || skip) SetFade(1f);
            captionAge = -1f; captionGroup.alpha = 0f;
        }

        void Say(Cue c)
        {
            subtitle.text = c.text;
            subtitleTimer = c.sec;
            subtitleGroup.alpha = 1f;
            Log.AppendLine($"[{Clock:0.0}s]   자막: {StripTags(c.text)}");
            if (!c.radio || audioSrc == null) return;
            float v = GameSettings.SfxVolume;
            var am = AudioManager.Instance;
            if (am != null && am.radioBeep != null) audioSrc.PlayOneShot(am.radioBeep, 0.4f * v);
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

        /// <summary>카메라 자리가 물체 속이거나 볼 곳이 가까이서 가려지면 위로 올린다(야드 컨테이너 배치를 몰라도 화면이 막히지 않게)</summary>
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

        /// <summary>카메라 자리가 비어 있고, 볼 곳(구급차 뒷문 — 차 자체에 닿는 것은 괜찮다) · 들것 쪽 앞이 막히지 않았는가</summary>
        static bool ClearView(Vector3 p, Vector3 look, Vector3 near)
        {
            if (Physics.CheckSphere(p, 0.45f, ~0, QueryTriggerInteraction.Ignore)) return false;
            float d = Vector3.Distance(p, look);
            if (Physics.Linecast(p, look, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) && h.distance < d - 1.8f) return false;
            if (Physics.Linecast(p, near, ~0, QueryTriggerInteraction.Ignore)) return false;
            // 화면 아래쪽(카메라 앞 아래 2m)에 가까운 물체가 끼면 화면 아래를 덮는다
            Vector3 fwd = look - p; fwd.y = 0f; fwd = fwd.normalized;
            if (Physics.Linecast(p, p + fwd * 2.5f + Vector3.down * 0.7f, ~0, QueryTriggerInteraction.Ignore)) return false;
            return FrameClear(p, look, 36f, groundY: p.y - 1.0f);
        }

        /// <summary>화면 전체(7×5 격자)로 광선을 쏴서, 바닥이 아닌 물체가 가까이(minDist 안) 화면 일부를 덮는지 본다.
        /// 2026-12-15: 가운데 한 줄만 검사하면 가장자리의 컨테이너 문 · 기둥이 화면 4분의 1을 가렸다</summary>
        static bool FrameClear(Vector3 p, Vector3 look, float vfov, float groundY, float minDist = 3.2f)
        {
            Vector3 f = (look - p).normalized;
            Vector3 r = Vector3.Cross(Vector3.up, f).normalized, u = Vector3.Cross(f, r);
            float th = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad), tw = th * 16f / 9f;
            for (int i = 0; i < 7; i++)
                for (int j = 0; j < 5; j++)
                {
                    float sx = (i / 6f * 2f - 1f) * 0.95f, sy = (j / 4f * 2f - 1f) * 0.95f;
                    Vector3 dir = (f + r * (sx * tw) + u * (sy * th)).normalized;
                    if (Physics.Raycast(p, dir, out RaycastHit h, minDist, ~0, QueryTriggerInteraction.Ignore) && h.point.y > groundY + 0.15f)
                        return false;
                }
            return true;
        }

        /// <summary>2026-12-15: 피사체(look)보다 앞에서 화면을 가리는 물체가 화면의 몇 %를 덮는지(9×6 광선).
        /// 가까운 거리만 보던 FrameClear는 8~15m 떨어져 화면 한쪽 4분의 1을 덮는 컨테이너를 놓쳤다</summary>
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

        // ================= 컷 1: 부두의 오토바이 =================
        IEnumerator BikeCut()
        {
            if (skip) yield break;
            var bikeGo = GameObject.Find("MotherBike");
            Vector3 bike = bikeGo != null ? bikeGo.transform.position : new Vector3(-58.4f, 0f, -15.6f);
            var gm = GameManager.Instance;
            Vector3 who = gm != null && gm.player != null ? gm.player.transform.position : new Vector3(-56.5f, 0f, -13f);
            if ((who - bike).sqrMagnitude > 12f * 12f) who = bike + new Vector3(1.9f, 0f, 2.6f); // 시험에서 주인공이 멀리 있을 때
            Vector3 mid = (bike + who) * 0.5f; mid.y = bike.y + 1.0f;
            // 북동쪽(부두 안쪽 빈 바닥)에서 남서쪽 바다를 등지고 본다: 앞에 GHOST-7, 뒤에 전조등
            // 2026-12-22: 물러나던 카메라를 다가가게 바꾸고 조금 더 가까이
            Vector3 p0 = mid + new Vector3(4.7f, 0.35f, 4.4f), p1 = mid + new Vector3(4.0f, 0.2f, 3.7f);
            float up = Mathf.Max(Lift(p0, mid), Lift(p1, mid));
            p0.y += up; p1.y += up;
            Cue[] cues;
            if (ending == 1)
                cues = bloody
                    ? new[] { C(1.3f, StoryDirector.Mother + "……왔어. 기록부터 줘. 피 얘기는 나중에.", 3.8f) }
                    : new[] { C(1.3f, StoryDirector.Mother + "기록 받았어. 여기서부터는 내가 들고 갈게.", 3.8f) };
            else
                cues = bloody
                    ? new[] { C(1.2f, StoryDirector.Self + "……보낸다.", 1.8f, false), C(3.1f, StoryDirector.Mother + "보내. ……네가 한 일도 같이 나가겠지만.", 3.2f) }
                    : new[] { C(1.2f, StoryDirector.Self + "……보낸다.", 1.8f, false), C(3.1f, StoryDirector.Mother + "한 번 나가면 못 주워 담아. ……그래, 보내.", 3.2f) };
            // 7초 = 넓게 2.8 + 손 2.1 + 탈 얼굴 2.1 (자세를 못 잡는 모델이면 예전처럼 넓은 컷 7초)
            float yaw = Mathf.Atan2(p0.x - who.x, p0.z - who.z) * Mathf.Rad2Deg + HeroYawFromCamera;
            hero = gm != null && gm.player != null && (gm.player.transform.position - who).sqrMagnitude < 0.01f ? EndingHeroPose.Attach(gm.player.gameObject, yaw) : null;
            const string place = "해령항 부두 · 새벽 3시 10분";
            if (hero == null)
            {
                bool gone = false;
                yield return Shot("부두 오토바이", 7f, p0, mid, p1, mid + Vector3.up * 0.15f, 42f, 40f, place, cues, t =>
                {
                    if (!gone && t > 5.7f) { gone = true; VarcoSound.PlayUI("bike_leave", 0.8f); }
                });
                yield break;
            }
            hero.phone = ending == 2;
            hero.item = ending == 2 ? BuildSender(setRoot) : BuildEnvelope(setRoot, bloody);
            const float len1 = 2.8f, len2 = 2.1f, len3 = 2.1f;
            var wideCues = Array.FindAll(cues, c => c.at < len1);
            var handCues = Array.ConvertAll(Array.FindAll(cues, c => c.at >= len1), c => { c.at -= len1; return c; });
            hero.nod = 22f; hero.turn = 0f;
            yield return Shot("부두 오토바이", len1, p0, mid, p1, mid, 40f, 38f, place, wideCues, null, 0.9f, 0f);
            if (skip) yield break;

            // 손: 기록을 든 손 위에서 비스듬히(탐조등이 드는 카메라 쪽)
            Vector3 f = hero.Forward, toCam = p1 - who; toCam.y = 0f; toCam = toCam.normalized;
            Vector3 k = hero.Knuckle;
            Vector3 h0 = k + toCam * 0.46f + f * 0.20f + Vector3.up * 0.36f, h1 = k + toCam * 0.39f + f * 0.18f + Vector3.up * 0.32f;
            yield return Shot("기록을 든 손", len2, h0, k, h1, k, 30f, 29f, null, handCues, null, 0f, 0f);
            if (skip) yield break;

            // 얼굴: 숙였던 고개를 들어 화면 밖을 본다
            Vector3 Face() => hero.Head.position + Vector3.up * 0.085f + f * 0.05f;
            Vector3 fc = Face() + Vector3.up * 0.01f;
            Vector3 side = (f + toCam * 0.85f).normalized;
            bool left = false;
            yield return Shot("탈 얼굴", len3, fc + side * 0.95f - Vector3.up * 0.05f, fc, fc + side * 0.84f - Vector3.up * 0.04f, fc, 30f, 30f, null, null, t =>
            {
                float g = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.1f));
                hero.nod = Mathf.Lerp(16f, 1f, g); hero.turn = Mathf.Lerp(0f, bloody ? -10f : 8f, g);
                // 컷이 어두워질 때 떠나는 소리(다음 컷으로 이어지는 소리 다리)
                if (!left && t > len3 - 1.3f) { left = true; VarcoSound.PlayUI("bike_leave", 0.8f); }
            }, 0f, 0.8f);
        }

        /// <summary>첫 장면에서 주인공이 카메라에서 옆으로 돌아선 각(도). 정면을 보고 서 있던 것을 비스듬히</summary>
        const float HeroYawFromCamera = 48f;
        EndingHeroPose hero;

        /// <summary>기록 봉투(손바닥 위: z = 긴 쪽, y = 윗면). 흰 이름표와 붉은 「폐기」 도장 자국, 피의 밤이면 모서리에 피 묻은 손가락 자국</summary>
        static Transform BuildEnvelope(Transform parent, bool blood)
        {
            var t = new GameObject("RecordEnvelope").transform;
            t.SetParent(parent, false);
            Part(PrimitiveType.Cube, t, new Vector3(0f, 0.001f, 0.03f), new Vector3(0.23f, 0.010f, 0.32f), Mat(new Color(0.55f, 0.43f, 0.26f), 0.18f), true);
            Part(PrimitiveType.Cube, t, new Vector3(0f, 0.0065f, 0.165f), new Vector3(0.226f, 0.002f, 0.045f), Mat(new Color(0.47f, 0.36f, 0.21f), 0.18f)); // 접은 덮개
            Part(PrimitiveType.Cube, t, new Vector3(0.02f, 0.0068f, 0.085f), new Vector3(0.12f, 0.0015f, 0.06f), Mat(new Color(0.78f, 0.77f, 0.72f), 0.2f)); // 이름표
            var ink = Mat(new Color(0.08f, 0.09f, 0.1f), 0.2f);
            for (int i = 0; i < 3; i++) Part(PrimitiveType.Cube, t, new Vector3(0.012f, 0.0078f, 0.101f - i * 0.015f), new Vector3(i == 2 ? 0.05f : 0.09f, 0.0008f, 0.0035f), ink);
            var red = Mat(new Color(0.5f, 0.05f, 0.04f), 0.2f);
            foreach (float s in new[] { -1f, 1f })
            {   // 도장 테두리
                Part(PrimitiveType.Cube, t, new Vector3(-0.072f + s * 0.02f, 0.0068f, 0.10f), new Vector3(0.003f, 0.001f, 0.043f), red);
                Part(PrimitiveType.Cube, t, new Vector3(-0.072f, 0.0068f, 0.10f + s * 0.02f), new Vector3(0.043f, 0.001f, 0.003f), red);
            }
            if (blood)
            {
                var bl = Mat(new Color(0.24f, 0.012f, 0.01f), 0.45f);
                for (int i = 0; i < 3; i++)
                    Part(PrimitiveType.Sphere, t, new Vector3(0.085f - i * 0.004f, 0.0066f, 0.02f + i * 0.023f), new Vector3(0.042f - i * 0.007f, 0.0014f, 0.014f), bl, false, new Vector3(0f, 8f, 0f));
            }
            return t;
        }

        /// <summary>전송 단말(손바닥 위: z = 긴 쪽, y = 화면 쪽). 켜진 화면이 손가락을 옅게 비춘다</summary>
        Transform BuildSender(Transform parent)
        {
            var t = new GameObject("SenderDevice").transform;
            t.SetParent(parent, false);
            Part(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.076f, 0.010f, 0.156f), Mat(new Color(0.03f, 0.032f, 0.036f), 0.55f), true);
            Part(PrimitiveType.Cube, t, new Vector3(0f, 0.0053f, 0f), new Vector3(0.068f, 0.001f, 0.142f), Emis(new Color(0.05f, 0.14f, 0.2f), 14f));
            var line = Emis(new Color(0.7f, 0.92f, 1f), 26f);
            for (int i = 0; i < 4; i++) Part(PrimitiveType.Cube, t, new Vector3(i == 3 ? -0.01f : 0f, 0.006f, 0.055f - i * 0.011f), new Vector3(i == 3 ? 0.032f : 0.052f, 0.0006f, 0.0032f), line);
            Part(PrimitiveType.Cube, t, new Vector3(0f, 0.006f, -0.012f), new Vector3(0.054f, 0.0006f, 0.010f), Emis(new Color(0.1f, 0.24f, 0.3f), 14f)); // 전송 막대 바탕
            Part(PrimitiveType.Cube, t, new Vector3(-0.004f, 0.0063f, -0.012f), new Vector3(0.046f, 0.0006f, 0.010f), Emis(new Color(0.3f, 1f, 0.6f), 40f)); // 전송 막대
            PointLight(t, new Vector3(0f, 0.09f, 0.02f), new Color(0.6f, 0.88f, 1f), 0.10f, 0.45f, 0f);
            return t;
        }

        // ================= 컷: 조용한 창고 앞(유령 × 마더) =================
        IEnumerator QuietYardCut()
        {
            if (skip) yield break;
            Vector3 door = new Vector3(-15.5f, 2.0f, -1f); // 홀 하역문
            Vector3 p0 = new Vector3(-29f, 1.5f, -2.5f), p1 = new Vector3(-25.5f, 1.6f, -1.8f);
            float up = Mathf.Max(Lift(p0, door), Lift(p1, door));
            p0.y += up; p1.y += up;
            string koTail = kos > 0 ? $" 기절 {kos}명 — 전원 호흡 확인." : "";
            yield return Shot("조용한 창고 앞", 7.5f, p0, door, p1, door, 45f, 42f, "벨로스 7번 창고", new[]
            {
                C(1.0f, StoryDirector.Argus + "야간 경계 종료. 경비 사망 0명." + koTail, 3.2f),
                C(4.4f, StoryDirector.Argus + "판정: 보류. 침입 목적 — 사실 기록 회수.", 2.9f),
            });
        }

        // ---------------- 수가 들어가는 결말 문구(2026-12-27 사용자 "실제 숫자로 바꿔 결말의 전원사망도 바꿔") ----------------
        // kills · kos = 사흘 합계(연습 판 · 한 밤 판은 그 밤), total = 그동안 근무한 경비 수의 합. 「전원」은 정말 모두 죽였을 때만(예전: 6명 이상이면 전원).
        // 죽은 사람과 기절한 사람은 섞지 않는다. 한 명이라도 살았으면 산 사람 수를 함께 적는다.
        public static bool AllDead(int kills, int total) => total > 0 && kills >= total;
        static string Span(bool multiNight) => multiNight ? "사흘 밤 사이 " : "오늘 새벽 ";
        public static string RadioDeadLine(int kills, int total, bool multiNight)
            => AllDead(kills, total) ? $"7번 창고, {(multiNight ? "사흘 밤 근무한 " : "")}경비 {total}명. 전원 사망 확인."
                                     : $"7번 창고, {(multiNight ? "사흘 밤 사이 " : "")}경비원 {kills}명. 사망 확인.";
        public static string NewsHeadLine(int kills, int total)
            => AllDead(kills, total) ? $"7번 창고 경비 {total}명 전원 피살"
                                     : $"7번 창고 경비 {kills}명 피살" + (total > kills ? $" · {total - kills}명 생존" : "");
        public static string NewsLeadLine(int kills, int total, bool multiNight)
            => AllDead(kills, total) ? $"속보입니다. {Span(multiNight)}벨로스 7번 창고에서 경비 {total}명이 모두 숨졌습니다."
                                     : $"속보입니다. {Span(multiNight)}벨로스 7번 창고에서 경비원 {kills}명이 숨졌습니다.";
        public static string SafeTickerLine(int kos, int total)
            => kos > 0 ? $"쓰러졌던 경비 {kos}명 모두 의식 회복" : total > 0 ? $"경비 {total}명 전원 무사" : "경비 전원 무사";

        /// <summary>확인용(실행 옵션 -ending-lines "파일"): 아무도 안 죽임 · 일부만 죽임 · 모두 죽임 세 경우의 결말 문구를 지금 장면의 실제 경비 수로 만들어 파일에 적는다. 화면은 바꾸지 않는다</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void LinesDumpBoot()
        {
            var args = Environment.GetCommandLineArgs();
            string path = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-ending-lines" && !args[i + 1].StartsWith("-")) path = args[i + 1];
            if (path == null) return;
            var go = new GameObject("EndingLinesDump");
            DontDestroyOnLoad(go);
            go.AddComponent<LinesDump>().path = System.IO.Path.GetFullPath(path);
        }

        class LinesDump : MonoBehaviour
        {
            public string path;
            float t;
            void Update()
            {
                t += Time.unscaledDeltaTime;
                if (t < 2f || GameManager.Instance == null) return; // 경비가 모두 켜진 뒤
                int night = Chapters.ChapterRunner.GuardsOnDuty, total = night * 3;
                var sb = new StringBuilder();
                sb.AppendLine($"결말 문구 점검 — 지금 장면의 경비 {night}명, 사흘 합계로 치면 {total}명");
                sb.AppendLine($"밤 시작 무전: {StripTags(StoryDirector.DutyLine())}");
                void Case(string name, int k, int ko, int tot, bool multi)
                {
                    sb.AppendLine($"[{name}] 죽임 {k} · 기절 {ko} · 근무한 경비 {tot} · {(multi ? "사흘 작전" : "한 밤")}");
                    if (k > 0)
                    {
                        sb.AppendLine("  구급차 무전: " + RadioDeadLine(k, tot, multi));
                        if (ko > 0) sb.AppendLine($"  구급차 무전 2: 의식 없는 {ko}명은 살아 있다. 먼저 이송한다.");
                        sb.AppendLine("  뉴스 큰 줄: " + NewsHeadLine(k, tot));
                        sb.AppendLine("  뉴스 첫 말: " + NewsLeadLine(k, tot, multi));
                    }
                    else sb.AppendLine("  뉴스 흐르는 자막: 침입자는 아무도 죽이지 않았다 ◆ " + SafeTickerLine(ko, tot));
                    sb.AppendLine("  마더가 세는 말(그 수일 때): " + (k >= 3 ? StoryDirector.KillWord(k) + ". ……나도 세고 있어." : "(3명부터 나옴)"));
                }
                Case("아무도 안 죽임", 0, 0, total, true);
                Case("아무도 안 죽임, 기절 2", 0, 2, total, true);
                Case("일부만 죽임", Mathf.Max(1, total / 3), 1, total, true);
                Case("한 명만 살림", Mathf.Max(1, total - 1), 0, total, true);
                Case("모두 죽임", total, 0, total, true);
                Case("한 밤 판에서 모두 죽임", night, 0, night, false);
                Case("예전 기준(6명)만 죽임", 6, 0, total, true);
                try { System.IO.File.WriteAllText(path, sb.ToString(), Encoding.UTF8); Debug.Log("[ShadowProtocol] 결말 문구 점검을 적음: " + path); }
                catch (Exception e) { Debug.LogWarning("[ShadowProtocol] 결말 문구 점검을 쓰지 못함: " + e.Message); }
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-ending-lines-quit") >= 0) Application.Quit();
                Destroy(gameObject);
            }
        }

        // ================= 컷: 창고 앞 구급차 불빛(피의 밤) =================
        IEnumerator AmbulanceCut()
        {
            if (skip) yield break;
            // 하역문 앞 야드에서 빈 자리를 찾는다(구급차 + 뒤쪽 들것 자리). 차는 건물 벽과 나란히(앞이 북쪽)
            Vector3[] spots =
            {
                new Vector3(-22.5f, 0f, 0.5f), new Vector3(-24.5f, 0f, 0f), new Vector3(-21f, 0f, 2f), new Vector3(-26.5f, 0f, -1f),
                new Vector3(-23f, 0f, 5f), new Vector3(-28f, 0f, 3f), new Vector3(-30f, 0f, -3f), new Vector3(-33f, 0f, 0f),
            };
            Vector3 a = spots[0];
            foreach (var s in spots)
                if (!Physics.CheckBox(s + new Vector3(0f, 1.4f, -1.2f), new Vector3(1.5f, 1.0f, 4.2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) { a = s; break; }
            BuildAmbulance(a, Mathf.Clamp(kills, 1, 3));
            Log.AppendLine($"  구급차 자리 ({a.x:0.0}, {a.z:0.0}), 들것 {Mathf.Clamp(kills, 1, 3)}개");

            string dead = RadioDeadLine(kills, guardsTotal, multiNight);
            var wide = new List<Cue> { C(1.0f, Radio + dead, 3.0f) };
            if (kos > 0) wide.Add(C(4.2f, Radio + $"의식 없는 {kos}명은 살아 있다. 먼저 이송한다.", 2.6f));

            Vector3 look = a + new Vector3(0f, 1.3f, -1.5f);
            Vector3 p0 = a + new Vector3(-9.5f, 1.5f, -7.5f), p1 = a + new Vector3(-8f, 1.7f, -9f);
            // 2026-12-15: 넓은 컷도 화면 가장자리가 가까운 컨테이너 문에 가렸다 → 비스듬한 여러 자리 중 화면 전체가 트인 곳
            Vector2[] wideTry = { new Vector2(-9.5f, -7.5f), new Vector2(9.5f, -7.5f), new Vector2(-7f, -10f), new Vector2(7f, -10f),
                                  new Vector2(-11f, -4f), new Vector2(11f, -4f), new Vector2(-4f, -12f), new Vector2(4f, -12f), new Vector2(0f, -13f),
                                  new Vector2(-2f, -15f), new Vector2(2f, -15f), new Vector2(-6f, -14f), new Vector2(6f, -14f), new Vector2(-13f, -8f), new Vector2(13f, -8f),
                                  new Vector2(-5f, -9f), new Vector2(5f, -9f), new Vector2(0f, -10f) };
            // 2026-12-15: 처음 통과한 자리 대신, 피사체 앞을 가리는 비율이 가장 적은 자리를 고른다(전에는 모든 자리가 기준을 넘어 올림으로 빠졌고 오른쪽 15%가 컨테이너였다)
            bool wideOk = false; float bestBlock = 2f;
            foreach (var c in wideTry)
            {
                Vector3 c0 = a + new Vector3(c.x, 1.6f, c.y);
                Vector3 dir = look - c0; dir.y = 0f; dir = dir.normalized;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                Vector3 c1 = c0 + dir * 1.2f + side * 0.8f + Vector3.up * 0.15f;   // 살짝 다가가며 옆으로 흐른다
                if (Physics.CheckSphere(c0, 0.45f, ~0, QueryTriggerInteraction.Ignore) || Physics.CheckSphere(c1, 0.45f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!FrameClear(c0, look, 40f, a.y, 3.2f) || !FrameClear(c1, look, 38f, a.y, 3.2f)) continue;
                if (Physics.Linecast(c0, look, out RaycastHit wh, ~0, QueryTriggerInteraction.Ignore) && wh.distance < Vector3.Distance(c0, look) - 2.5f) continue;
                float blk = Mathf.Max(FrameBlocked(c0, look, 40f, a.y), FrameBlocked(c1, look, 38f, a.y));
                if (blk < bestBlock) { bestBlock = blk; p0 = c0; p1 = c1; wideOk = true; }
            }
            float up = 0f;
            if (!wideOk)
            {
                up = Mathf.Max(Lift(p0, look), Lift(p1, look));
                p0.y += up; p1.y += up;
            }
            Log.AppendLine($"  넓은 컷 카메라 ({p0.x - a.x:0.0}, {p0.z - a.z:0.0}) {(wideOk ? "트인 자리" : "올림")} 가림 {FrameBlocked(p0, look, 40f, a.y) * 100f:0}%");
            yield return Shot("창고 앞 구급차(넓게)", 7f, p0, look, p1, look, 40f, 38f, "벨로스 7번 창고 앞", wide.ToArray());

            // 들것과 구급대원 너머로 열린 뒷문을 본다(2026-12-15: 예전 자리는 너무 가깝고 낮아 뒷문 안쪽 흰 면이 화면을 다 채웠다)
            Vector3 l0 = a + new Vector3(0f, 1.45f, -1.5f), l1 = a + new Vector3(0f, 1.55f, -1.5f);
            // 2026-12-15: 한 자리에서 Lift로 올리기만 하면 카메라가 컨테이너 지붕 바로 위에 앉아 지붕이 화면 아래 절반을 가렸다.
            // 여러 자리 중 뒷문 · 들것 둘 다 트인 곳을 먼저 고르고, 없을 때만 올린다
            Vector3 q0 = a + new Vector3(-3.4f, 1.0f, -9.8f), q1 = a + new Vector3(-2.6f, 1.05f, -9.1f);
            Vector3 strPt = a + new Vector3(0f, 0.8f, -5f);
            Vector2[] camTry = { new Vector2(-3.4f, -9.8f), new Vector2(3.4f, -9.8f), new Vector2(-1.6f, -10.3f), new Vector2(1.6f, -10.3f),
                                 new Vector2(-2.6f, -8.2f), new Vector2(2.6f, -8.2f), new Vector2(-4.6f, -8.4f), new Vector2(4.6f, -8.4f), new Vector2(0f, -8.6f) };
            bool found = false;
            foreach (var c in camTry)
            {
                Vector3 c0 = a + new Vector3(c.x, 1.0f, c.y);
                Vector3 dir = l0 - c0; dir.y = 0f; dir = dir.normalized;
                Vector3 c1 = c0 + dir * 1.05f + Vector3.up * 0.05f;
                if (ClearView(c0, l0, strPt) && ClearView(c1, l1, strPt)) { q0 = c0; q1 = c1; found = true; break; }
            }
            if (!found)
            {
                up = Mathf.Max(Lift(q0, l0), Lift(q1, l1));
                q0.y += up; q1.y += up;
            }
            Log.AppendLine($"  들것 컷 카메라 ({q0.x - a.x:0.0}, {q0.z - a.z:0.0}) {(found ? "트인 자리" : "올림")}");
            // 6초 = 들것 너머 3.4 + 들것을 쥔 손 2.6
            yield return Shot("창고 앞 구급차(들것 너머)", 3.4f, q0, l0, Vector3.Lerp(q0, q1, 0.57f), Vector3.Lerp(l0, l1, 0.57f), 35f, 34.4f, null, new[]
            {
                C(0.7f, StoryDirector.Argus + $"판정: 살인 침입자 — 사망 {kills}명.", 2.5f),
            }, null, 0.9f, 0f);
            if (skip) yield break;
            Transform mh = carryMedic != null ? carryMedic.B("RightHand") : null, ml = carryMedic != null ? carryMedic.B("LeftHand") : null;
            Vector3 gripAt = mh != null && ml != null ? (mh.position + ml.position) * 0.5f : a + new Vector3(0f, 0.85f, -5.9f);
            Vector3 near = mh != null ? mh.position : gripAt;
            // 시신 가방 쪽(차 쪽) 위에서 손잡이를 쥔 두 손을 본다: 가까운 손이 앞, 가방 끝이 화면 아래에 걸린다
            Vector3 g0 = near + new Vector3(0.56f, 0.34f, 0.46f), g1 = near + new Vector3(0.47f, 0.30f, 0.40f);
            Vector3 gl = Vector3.Lerp(near, gripAt, 0.5f) + new Vector3(0f, -0.02f, 0.05f);
            yield return Shot("들것을 쥔 손", 2.6f, g0, gl, g1, gl, 34f, 33f, null, new[]
            {
                C(0.15f, StoryDirector.Argus + "이 기록도 삭제하지 않는다.", 2.2f),
            }, null, 0f, 0.8f);
        }

        // ================= 컷: 멈춰 선 크레인 + 뉴스 화면(공개) =================
        IEnumerator NewsCut()
        {
            if (skip) yield break;
            // 크레인 7(부두 북쪽, 붐 높이 36m · 매달린 컨테이너). 높은 곳에서 멀리 당겨 찍은 방송 화면처럼
            Vector3 look = new Vector3(-60f, 30f, 33.5f);
            Vector3 p0 = new Vector3(-34f, 18f, -4f), p1 = new Vector3(-37f, 19f, 0f);
            string ticker;
            Cue[] cues;
            if (bloody)
            {
                string head = NewsHeadLine(kills, guardsTotal);
                newsHead.text = head;
                newsSub.text = "벨로스 크레인 사고 「원본 기록」도 같은 시각 공개 — 재조사 착수";
                newsBand.color = new Color(0.36f, 0.03f, 0.03f, 1f);
                ticker = $"경찰, 침입자를 살인 용의자로 추적   ◆   경비원 {kills}명 사망" + (kos > 0 ? $" · {kos}명 부상" : "") +
                         "   ◆   3주 전 크레인 사고, 119 호출 11분 지연 드러나   ◆   벨로스 「사실관계 재조사」   ◆   크레인 7 가동 정지";
                cues = new[]
                {
                    C(1.2f, News + NewsLeadLine(kills, guardsTotal, multiNight), 4.6f, false),
                    C(6.1f, News + "같은 시각 공개된 사고 기록은 두 번째 소식으로 밀렸습니다.", 4.2f, false),
                };
            }
            else
            {
                newsHead.text = "벨로스 7번 창고 크레인 사고 「원본 기록」 공개";
                newsSub.text = "119 호출 11분 지연 · 사유 「현장 정리」 — 벨로스 「재조사 착수」";
                newsBand.color = new Color(0.05f, 0.1f, 0.24f, 1f);
                ticker = "침입자는 아무도 죽이지 않았다   ◆   " + SafeTickerLine(kos, guardsTotal) +
                         "   ◆   온라인에서는 침입자를 「유령」이라 불러   ◆   기록 폐기 예정 시각 6시간 앞두고 공개   ◆   크레인 7 가동 정지";
                cues = new[]
                {
                    C(1.2f, News + "오늘 새벽 3시, 3주 전 크레인 사고의 원본 기록이 공개됐습니다.", 4.4f, false),
                    C(6.4f, News + "침입자는 아무도 죽이지 않았습니다. 사람들은 그를 「유령」이라 부릅니다.", 4.6f, false),
                };
            }
            newsTag.text = "속보";
            newsTicker.text = ticker;
            tickerRt.sizeDelta = new Vector2(newsTicker.preferredWidth + 40f, 44f);
            tickerRt.anchoredPosition = new Vector2(tickerMask.rect.width * 0.35f, 0f);
            Log.AppendLine($"  뉴스 큰 줄: {newsHead.text}");
            Log.AppendLine($"  뉴스 작은 줄: {newsSub.text}");
            Log.AppendLine($"  뉴스 흐르는 자막: {ticker}");
            bool creak = false;
            // 피의 밤 × 공개는 병원 컷이 없어 이 컷에서 1초 줄인다(합계 40초 이하: 0.6 + 7 + 7 + 6 + 11.5 + 7 = 39.1초)
            float len = bloody ? 11.5f : 12.5f;
            yield return Shot("멈춰 선 크레인 + 뉴스 화면", len, p0, look, p1, look, 34f, 31f, null, cues, t =>
            {
                // 뉴스 띠는 화면이 밝아진 뒤 올라오고, 어두워지기 전에 내려간다
                newsGroup.alpha = Mathf.Clamp01((t - 0.6f) / 0.5f) * Mathf.Clamp01((len - 0.7f - t) / 0.4f);
                if (!creak && t > 0.5f) { creak = true; VarcoSound.PlayUI("crane_creak", 0.35f); }
            });
            newsGroup.alpha = 0f;
        }

        // ================= 컷: 병원 복도 =================
        IEnumerator HospitalCut()
        {
            if (skip) yield break;
            // 게임 맵에서 멀리 떨어진 곳에 복도 세트를 짓는다(맵 조명 · 안개 볼륨 밖)
            var o = new Vector3(320f, 40f, 320f);
            var hall = new GameObject("HospitalCorridor").transform;
            hall.SetParent(setRoot, false);
            hall.position = o;
            bool tv = ending == 2, lawyer = ending == 1;
            Actor adult, second, lawyerActor;
            Transform envelope;
            BuildHospital(hall, tv, lawyer, bloody, out adult, out second, out lawyerActor, out envelope);
            Vector3 W(float x, float y, float z) => o + new Vector3(x, y, z);

            // 길이(2026-12-15): 두 컷 8 + 6.5초 → 6.5 + 5초. 가장 긴 결말(피의 밤 × 마더)이 0.6 + 7 + 7 + 6 + 6.5 + 5 + 7 = 39.1초
            // 2026-12-22: 6.5 → 멀리 4.0 + 손 2.5
            const float len1 = 4.0f, lenHand = 2.5f, len2 = 5f;
            string place = "해령의료원 중환자실 앞" + (lawyer ? " · 아침 8시" : "");
            Cue[] first, second2;
            if (lawyer)
            {
                first = new[] { C(1.2f, "기록은 한도윤의 가족과 변호사에게 넘어갔다.", 4.2f, false) };
                second2 = bloody
                    ? new[] { C(0.6f, $"9시, 재조사가 시작됐다. 같은 시각, 7번 창고에서 시신 {kills}구가 나왔다.", 4.2f, false) }
                    : new[] { C(0.6f, "9시, 폐기 대신 재조사가 시작됐다. 그 밤, 죽은 사람은 없다.", 4.2f, false) };
            }
            else
            {
                first = new[] { C(1.0f, "그날 밤 119는 11분 늦게 불렸다.", 2.8f, false), C(3.9f, "이제 모두가 안다.", 2.3f, false) };
                second2 = new[] { C(0.6f, "아침 9시, 금고는 비어 있었다. 폐기할 것이 남지 않았다.", 4.2f, false) };
            }

            // 봉투를 건네는 정도 g(0~1) · TV를 올려다보는 정도를 두 컷이 이어서 쓴다
            void Act(float g)
            {
                if (second != null) { second.Sit(0f, tv ? Mathf.Lerp(9f, -17f, g) : 12f); second.ClaspLap(); }
                if (lawyer)
                {
                    // 변호사가 서류 봉투를 내민다 → 앉은 어른이 고개를 숙이고 두 손으로 받는다
                    if (lawyerActor != null) lawyerActor.Offer(Mathf.Lerp(0.3f, 1f, g), 12f);
                    PlaceEnvelope(envelope, lawyerActor, g);
                    if (adult != null) { adult.Sit(g * 0.9f, Mathf.Lerp(6f, 20f, g)); Receive(g); }
                }
                else if (tv && adult != null)
                {
                    // 가족이 벽 TV를 올려다본다. 두 손은 무릎 위에 포갠다
                    adult.Sit(0f, Mathf.Lerp(16f, -13f, g));
                    adult.ClaspLap();
                }
            }
            // 받는 두 손: 봉투 먼 끝 밑으로 손바닥을 위로 해서
            void Receive(float g)
            {
                float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((g - 0.35f) / 0.6f));
                if (w <= 0f || envelope == null || !adult.model) return;
                Vector3 far = envelope.TransformPoint(new Vector3(0f, -0.004f, 0.175f)), toLawyer = -envelope.forward, side = adult.root.right;
                adult.Grip(true, far - side * 0.065f - Vector3.up * 0.024f, toLawyer, Vector3.up, 6f, 10f, 10f, w);
                adult.Grip(false, far + side * 0.065f - Vector3.up * 0.024f, toLawyer, Vector3.up, 6f, 10f, 10f, w);
            }
            var firstWide = Array.FindAll(first, c => c.at < len1 - 0.2f);
            var firstHand = Array.ConvertAll(Array.FindAll(first, c => c.at >= len1 - 0.2f), c => { c.at = Mathf.Max(0.1f, c.at - len1); return c; });

            // ① 복도 입구에서 멀리: 형광등 아래 긴 의자에 앉은 가족 둘
            Vector3 benchLook = W(-0.7f, 1.0f, 12.6f);
            yield return Shot("병원 복도(멀리)", len1, W(0.95f, 1.25f, 2.6f), benchLook, W(0.7f, 1.3f, 5.0f), benchLook, 38f, 36f, place, firstWide,
                t => Act(0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t / len1 - 0.35f) / 0.6f))), 0.9f, 0f);
            if (skip) yield break;

            // ①-2 손: 봉투를 건네고 받는 손 / 공개 결말은 무릎 위에 놓인 아내의 두 손(TV 빛이 어른거린다)
            Act(1f); // 다 건넨 자리를 재고 카메라를 잡는다
            Vector3 handAt = lawyer && envelope != null ? envelope.position
                : adult != null && adult.model && adult.B("LeftHand") != null && adult.B("RightHand") != null ? (adult.B("LeftHand").position + adult.B("RightHand").position) * 0.5f : W(-0.95f, 0.72f, 13.1f);
            Act(0.5f);
            Vector3 s0 = handAt + (lawyer ? new Vector3(0.10f, 0.34f, -0.72f) : new Vector3(0.62f, 0.34f, -0.34f)), s1 = Vector3.Lerp(s0, handAt, 0.12f);
            yield return Shot("병원 복도(손)", lenHand, s0, handAt, s1, handAt, 34f, 33f, null, firstHand,
                t => Act(Mathf.Lerp(0.5f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.5f)))), 0f, 0.8f);

            // ② 중환자실 문 쪽에서 되돌아본다: 긴 복도와 사람들
            Vector3 back = W(-0.8f, 0.95f, 12.4f);
            yield return Shot("병원 복도(문 쪽에서)", len2, W(0.85f, 1.55f, 20.6f), back, W(0.55f, 1.5f, 19.4f), back, 40f, 38f, null, second2, t => Act(1f));
        }

        /// <summary>서류 봉투를 변호사 오른손 앞에 둔다(g 0 = 허리께에 세워 든 채, 1 = 앞으로 눕혀 내민다). 모델이 없으면 예전처럼 두 자리 사이를 옮긴다.</summary>
        static void PlaceEnvelope(Transform envelope, Actor who, float g)
        {
            if (envelope == null) return;
            Transform hand = who != null && who.model ? who.B("RightHand") : null;
            if (hand == null)
            {
                envelope.localPosition = Vector3.Lerp(new Vector3(-0.42f, 1.02f, 12.95f), new Vector3(-1.02f, 0.66f, 12.95f), g);
                return;
            }
            // 2026-12-22: 손등 아래 떠 있던 봉투 → 손바닥을 위로 해 밑을 받치고, 봉투는 손가락 위에 얹는다
            Transform r = who.root;
            Vector3 k = r.TransformPoint(Vector3.Lerp(new Vector3(0.17f, 0.95f, 0.26f), new Vector3(0.10f, 0.93f, 0.46f), g));
            Vector3 fd = (r.forward + r.up * Mathf.Lerp(0.5f, 0.08f, g)).normalized, n = Vector3.Cross(fd, r.right).normalized;
            who.Grip(false, k, fd, n, 2f, 3f, 3f, 1f);
            envelope.SetPositionAndRotation(who.Knuckle(false) + n * 0.024f + fd * 0.09f, Quaternion.LookRotation(fd, n));
        }

        // ================= 컷: 제목 =================
        IEnumerator TitleCut()
        {
            if (skip) yield break;
            CutIndex++; CutName = "제목";
            Log.AppendLine($"[{Clock:0.0}s] 컷 {CutIndex} 제목 (7초)");
            SetFade(1f);
            string last, sub;
            if (ending == 1)
            {
                last = bloody ? "……손 씻고 들어와. 자리는 비워 뒀어. 묻지는 않을게." : "수고했어, 일곱째. 오늘은 그 자리에 네가 앉아.";
                sub = "돌려줄 곳으로";
            }
            else
            {
                last = bloody ? "……기록은 살았어. 너는 당분간 죽은 걸로 해." : "……이제 숨을 데가 없겠네. 그래도 잘했어.";
                sub = "모두가 보는 곳으로";
            }
            titleLabel.text = "결   말";
            titleBig.text = bloody ? "피의 밤" : "유령";
            titleBig.color = bloody ? new Color(1f, 0.36f, 0.3f) : new Color(0.86f, 0.95f, 0.92f);
            titleSmall.text = sub + "\n<size=26><color=#9AA6AE>" + (bloody ? $"죽은 사람 {kills}명. 아르고스는 그 수를 지우지 않는다." : "그 밤, 죽은 사람은 없다.") + "</color></size>";
            Log.AppendLine($"  제목: {titleBig.text} · {sub}");
            bool said = false;
            for (float t = 0f; t < 7f && !skip; t += frameDt)
            {
                if (!said && t > 0.5f) { said = true; Say(C(0f, StoryDirector.Mother + last, 4.2f)); }
                titleGroup.alpha = Mathf.Clamp01((t - 2.6f) / 1.2f) * Mathf.Clamp01((7f - t) / 0.7f);
                yield return null;
            }
            titleGroup.alpha = 0f;
        }

        // ================= 세트: 도형 도우미 =================
        static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();
        static Shader litShader;

        /// <summary>기본 도형의 메시만 빌린다(충돌체 없는 장식으로 쓰려고)</summary>
        static Mesh PrimMesh(PrimitiveType t)
        {
            if (meshes.TryGetValue(t, out var m) && m != null) return m;
            var tmp = GameObject.CreatePrimitive(t);
            m = tmp.GetComponent<MeshFilter>().sharedMesh;
            tmp.SetActive(false); // 지워지기 전 한 프레임 동안 보이거나 부딪히지 않게
            Destroy(tmp);
            meshes[t] = m;
            return m;
        }

        static Material Mat(Color c, float smooth = 0.3f, float metal = 0f)
        {
            if (litShader == null) litShader = Shader.Find("HDRP/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");
            if (litShader == null) return null;
            var m = new Material(litShader);
            SPRender.SetColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        /// <summary>빛나는 면(nits). EscapeAlarmFX와 같은 방식(_EmissiveColor + ValidateMaterial)</summary>
        static Material Emis(Color c, float nits)
        {
            var m = Mat(new Color(c.r * 0.08f, c.g * 0.08f, c.b * 0.08f), 0.6f);
            if (m == null) return null;
            if (m.HasProperty("_EmissiveColor")) { m.SetColor("_EmissiveColor", c.linear * nits); HDMaterial.ValidateMaterial(m); }
            return m;
        }

        static Transform Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material m, bool shadow = false, Vector3 euler = default(Vector3))
        {
            var go = new GameObject(type.ToString());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = PrimMesh(type);
            var r = go.AddComponent<MeshRenderer>();
            if (m != null) r.sharedMaterial = m;
            r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Light PointLight(Transform parent, Vector3 localPos, Color c, float candela, float range, float volumetric = 1f)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.color = c;
            l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            l.intensity = candela;
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = volumetric > 0f;
            hd.volumetricDimmer = volumetric;
            return l;
        }

        void AddFlasher(Light l, Material lens, Color c, float candela, float nits, float phase, int kind)
        {
            flashers.Add(new Flasher { light = l, lens = lens, color = c, candela = candela, nits = nits, phase = phase, kind = kind });
        }

        // ================= 사람: 씬의 인물 모델을 복제해 쓴다 =================
        /// <summary>옷 색(sRGB). cloth = 제복 천(모자 · 셔츠 · 바지), vest = 조끼, stripe = 조끼의 밝은 띠, tint = 텍스처를 다시 칠하지 못했을 때 재질에 곱하는 색</summary>
        struct Wardrobe { public Color cloth, vest, stripe, tint; }
        const int RoleFamilyA = 0, RoleFamilyB = 1, RoleLawyer = 2, RoleMedic = 3;
        const int PoseStand = 0, PoseSit = 1, PoseOffer = 2, PoseCarry = 3;
        static readonly Wardrobe[] wardrobes =
        {
            // 가족 ①: 회갈색 옷에 베이지 겉옷
            new Wardrobe { cloth = new Color(0.22f, 0.19f, 0.17f), vest = new Color(0.40f, 0.36f, 0.30f), stripe = new Color(0.40f, 0.36f, 0.30f), tint = new Color(0.55f, 0.5f, 0.45f) },
            // 가족 ②: 짙은 청록 옷에 팥죽색 겉옷
            new Wardrobe { cloth = new Color(0.15f, 0.19f, 0.20f), vest = new Color(0.32f, 0.15f, 0.16f), stripe = new Color(0.32f, 0.15f, 0.16f), tint = new Color(0.5f, 0.42f, 0.42f) },
            // 변호사: 짙은 회색 양복(조끼 · 띠까지 한 벌 색)
            new Wardrobe { cloth = new Color(0.10f, 0.10f, 0.12f), vest = new Color(0.13f, 0.13f, 0.15f), stripe = new Color(0.13f, 0.13f, 0.15f), tint = new Color(0.3f, 0.3f, 0.33f) },
            // 구급대원: 짙은 남색 옷에 형광 연두 조끼 · 밝은 반사 띠(경비 반장의 주황 조끼와 다른 사람으로 읽히게)
            new Wardrobe { cloth = new Color(0.09f, 0.12f, 0.17f), vest = new Color(0.78f, 0.92f, 0.12f), stripe = new Color(0.86f, 0.88f, 0.9f), tint = new Color(0.85f, 0.95f, 0.6f) },
        };
        static readonly Material[] roleMats = new Material[4];
        static Mesh roleMatsMesh; // roleMats를 만든 메시(다른 모델이 뽑히면 다시 만든다)
        SkinnedMeshRenderer humanSrc; bool humanSearched;

        /// <summary>
        /// 장면에 세울 사람 하나. root의 앞은 +z, 발은 root 높이의 바닥에 닿는다. 자세는 뼈를 돌려 잡는다(Animator 없음 — 멈춘 자세).
        /// 자세 함수는 부를 때마다 기준 자세(메시의 바인드 자세 = T자세)에서 다시 잡으므로 매 프레임 불러 조금씩 바꿔도 된다.
        /// 방향 값은 사람 기준(x 오른쪽 · y 위 · z 앞)이고, 팔은 x를 「몸 바깥쪽」으로 적으면 왼팔에서 뒤집힌다.
        /// </summary>
        class Actor
        {
            public Transform root;
            public bool model;              // 진짜 사람 모델인가(아니면 도형 인형)
            public Transform fallbackNeck;  // 도형 인형의 목 받침
            Transform[] order = new Transform[0]; Quaternion[] rest = new Quaternion[0];
            readonly Dictionary<string, Transform> byName = new Dictionary<string, Transform>();

            public Transform B(string n) { Transform t; byName.TryGetValue(n, out t); return t; }

            /// <summary>뼈 목록(부모 먼저)을 받아 지금 자세를 기준 자세로 적어 둔다</summary>
            public void Capture(List<Transform> bonesParentFirst)
            {
                order = bonesParentFirst.ToArray();
                rest = new Quaternion[order.Length];
                Quaternion inv = Quaternion.Inverse(root.rotation);
                for (int i = 0; i < order.Length; i++)
                {
                    rest[i] = inv * order[i].rotation;
                    string n = order[i].name;
                    int c = n.LastIndexOf(':');
                    if (c >= 0) n = n.Substring(c + 1);
                    if (!byName.ContainsKey(n)) byName[n] = order[i];
                }
            }

            void ResetPose()
            {
                Quaternion q = root.rotation;
                for (int i = 0; i < order.Length; i++) order[i].rotation = q * rest[i];
            }

            /// <summary>bone에서 child로 가는 방향이 dir(사람 기준)이 되게 bone을 돌린다</summary>
            void Aim(string bone, string child, Vector3 dir)
            {
                Transform b = B(bone), c = B(child);
                if (b == null || c == null) return;
                Vector3 cur = c.position - b.position;
                if (cur.sqrMagnitude < 1e-8f) return;
                b.rotation = Quaternion.FromToRotation(cur, root.TransformDirection(dir)) * b.rotation;
            }

            /// <summary>앞으로 숙인다(+) · 뒤로 젖힌다(−)</summary>
            void Lean(string bone, float deg)
            {
                Transform b = B(bone);
                if (b != null) b.rotation = Quaternion.AngleAxis(deg, root.right) * b.rotation;
            }

            void Arm(bool left, Vector3 upper, Vector3 fore)
            {
                string s = left ? "Left" : "Right";
                float m = left ? -1f : 1f;
                Aim(s + "Arm", s + "ForeArm", new Vector3(upper.x * m, upper.y, upper.z));
                Aim(s + "ForeArm", s + "Hand", new Vector3(fore.x * m, fore.y, fore.z));
            }

            /// <summary>고개: +면 숙이고 −면 든다(도)</summary>
            void Nod(float deg)
            {
                if (!model)
                {
                    if (fallbackNeck != null) fallbackNeck.localRotation = Quaternion.Euler(0f, 0f, -deg);
                    return;
                }
                Lean("Neck", deg * 0.4f);
                Lean("Head", deg * 0.6f);
            }

            static readonly Vector3 UpperDown = new Vector3(0.16f, -1f, 0.02f), ForeDown = new Vector3(0.10f, -1f, 0.16f);

            /// <summary>서 있기: 팔을 내려 몸 옆에</summary>
            public void Stand(float nod)
            {
                if (model)
                {
                    ResetPose();
                    Arm(true, UpperDown, ForeDown);
                    Arm(false, UpperDown, ForeDown);
                }
                Nod(nod);
            }

            /// <summary>서서 오른손을 앞으로 내민다(g 0 = 내린 팔, 1 = 다 내민 팔)</summary>
            public void Offer(float g, float nod)
            {
                if (model)
                {
                    ResetPose();
                    Arm(true, UpperDown, ForeDown);
                    Arm(false, Vector3.Lerp(UpperDown, new Vector3(0.10f, -0.72f, 0.68f), g), Vector3.Lerp(ForeDown, new Vector3(-0.05f, -0.12f, 1f), g));
                }
                Nod(nod);
            }

            /// <summary>서서 몸을 조금 숙이고 두 손을 앞 아래로(들것 손잡이를 잡은 자세)</summary>
            public void Carry(float nod)
            {
                if (model)
                {
                    ResetPose();
                    Lean("Spine", 40f); // 2026-12-22: 10 → 28 → 40(28도에서는 팔을 다 펴도 손이 손잡이 위 3.3cm에 떠 있었다)
                    var up = new Vector3(0.12f, -1f, 0.2f); var fo = new Vector3(0f, -0.9f, 0.45f);
                    Arm(true, up, fo);
                    Arm(false, up, fo);
                }
                Nod(nod);
            }

            /// <summary>앉기: 허벅지를 앞으로, 정강이를 아래로, 두 손은 허벅지 위. reach(0~1)만큼 두 손을 앞으로 든다(무언가를 받는 손)</summary>
            public void Sit(float reach, float nod)
            {
                if (model)
                {
                    ResetPose();
                    Aim("LeftUpLeg", "LeftLeg", new Vector3(-0.10f, -0.10f, 1f));
                    Aim("RightUpLeg", "RightLeg", new Vector3(0.10f, -0.10f, 1f));
                    Aim("LeftLeg", "LeftFoot", new Vector3(0f, -1f, 0.06f));
                    Aim("RightLeg", "RightFoot", new Vector3(0f, -1f, 0.06f));
                    Lean("Spine", 6f + reach * 13f); // 받을 때는 몸을 앞으로
                    var up = new Vector3(0.18f, -1f, 0.22f);
                    var fo = Vector3.Lerp(new Vector3(-0.12f, -0.42f, 1f), new Vector3(-0.05f, 0.05f, 1f), reach);
                    Arm(true, up, fo);
                    Arm(false, up, fo);
                }
                Nod(nod);
            }

            /// <summary>손가락 뿌리 가운데(검지 · 새끼)</summary>
            public Vector3 Knuckle(bool left)
            {
                string s = left ? "LeftHand" : "RightHand";
                return (B(s + "Index1").position + B(s + "Pinky1").position) * 0.5f;
            }

            static readonly string[] FourFingers = { "Index", "Middle", "Ring", "Pinky" };

            /// <summary>
            /// 가까운 손 컷용 쥐기(2026-12-22): 손가락 뿌리를 knuckle 자리에, 손가락 방향 fdir · 손바닥이 보는 쪽 palm이 되게 팔을 풀고 손가락 마디를 c1 · c2 · c3도 감는다.
            /// 자세(Sit · Offer · Carry)를 잡은 뒤에 부른다. w(0~1)만큼만 섞는다.
            /// </summary>
            public void Grip(bool left, Vector3 knuckle, Vector3 fdir, Vector3 palm, float c1, float c2, float c3, float w)
            {
                string s = left ? "Left" : "Right";
                Transform up = B(s + "Arm"), low = B(s + "ForeArm"), hand = B(s + "Hand"), i1 = B(s + "HandIndex1"), p1 = B(s + "HandPinky1");
                if (!model || up == null || low == null || hand == null || i1 == null || p1 == null) return;
                Vector3 FDir() => (Knuckle(left) - hand.position).normalized;
                Vector3 PDir() => Vector3.Cross(i1.position - hand.position, p1.position - hand.position).normalized * (left ? 1f : -1f);
                fdir = Vector3.Slerp(FDir(), fdir.normalized, w); palm = Vector3.Slerp(PDir(), palm.normalized, w); knuckle = Vector3.Lerp(Knuckle(left), knuckle, w);
                float len = (Knuckle(left) - hand.position).magnitude, m = left ? -1f : 1f;
                CharacterProceduralPose.TwoBoneIK(up, low, hand, knuckle - fdir * len, up.position + root.right * (0.35f * m) - root.up * 0.6f - root.forward * 0.15f, 1f);
                Quaternion q = hand.rotation;
                Quaternion grip = Quaternion.LookRotation(fdir, palm) * Quaternion.Inverse(Quaternion.LookRotation(FDir(), PDir())) * q;
                hand.rotation = grip;
                var gh = Hand(left); if (gh != null) gh.Settle(1f); // 비틀림을 어깨 · 팔꿈치 · 손목에 나눈다
                Vector3 curl = Vector3.Cross(FDir(), PDir()).normalized;
                foreach (var f in FourFingers)
                    for (int j = 1; j <= 3; j++)
                    {
                        var b = B(s + "Hand" + f + j);
                        if (b != null) b.rotation = Quaternion.AngleAxis((j == 1 ? c1 : j == 2 ? c2 : c3) * w, curl) * b.rotation;
                    }
            }

            readonly GripHand[] grips = new GripHand[2]; readonly bool[] gripTried = new bool[2];
            /// <summary>쥐기 계산용 팔(없으면 null). 원래 자세는 Capture가 적어 둔 바인드 자세</summary>
            GripHand Hand(bool left)
            {
                int i = left ? 0 : 1;
                if (!gripTried[i])
                {
                    gripTried[i] = true;
                    var g = new GripHand(left, n => B((left ? "Left" : "Right") + n), t => { int k = Array.IndexOf(order, t); return k < 0 ? (Quaternion?)null : rest[k]; }, MedicTips);
                    if (g.valid) grips[i] = g;
                }
                return grips[i];
            }
            static readonly float[] MedicTips = { 0.022f, 0.022f, 0.018f, 0.013f, 0.025f }; // 구급대원 손끝 길이(m)

            /// <summary>
            /// 가로 봉을 위에서 감아쥔다(2026-12-22): 손바닥이 봉에 닿고 네 손가락은 봉 앞을 돌아 밑으로, 엄지는 뒤에서 밑으로.
            /// at = 봉 가운데, radius = 봉 반지름, face = 앞(사람이 보는 쪽)
            /// </summary>
            public bool GripBar(bool left, Vector3 at, float radius)
            {
                var g = model ? Hand(left) : null; if (g == null) return false;
                Vector3 u = root.up, f = root.forward, r = root.right; float m = left ? -1f : 1f;
                Vector3 fd = (f * 0.66f - u * 0.75f).normalized, n = Vector3.Cross(fd, r).normalized; if (Vector3.Dot(n, u) > 0f) n = -n;
                g.Solve(at - n * (radius + 0.017f), fd, n, g.up.position + r * (0.35f * m) - u * 0.6f - f * 0.15f);
                var path = new Vector3[25];
                for (int i = 0; i < 5; i++)
                {
                    bool th = i == 4; float rr = radius + (th ? 0.0125f : 0.010f);
                    Vector3 p = g.chain[i][0].position - at, o = at + r * (th ? -m * 0.045f : Vector3.Dot(p, r)); p -= r * Vector3.Dot(p, r);
                    float a0 = th ? 185f : Mathf.Min(Mathf.Atan2(Vector3.Dot(p, u), Vector3.Dot(p, f)) * Mathf.Rad2Deg, 75f) - 20f, step = th ? 6f : -10f; // 0 = 봉 앞, 90 = 위, 180 = 뒤
                    for (int k = 0; k < path.Length; k++) { float a = (a0 + step * k) * Mathf.Deg2Rad; path[k] = o + (f * Mathf.Cos(a) + u * Mathf.Sin(a)) * rr; }
                    g.Follow(i, path);
                }
                Log.AppendLine($"  들것 손잡이 {(left ? "왼" : "오른")}손: 어긋남 {g.Miss * 1000f:0}mm, 손목 꺾임 {g.Wrist:0}°, 돈 각 {g.Twist:0}°");
                return true;
            }

            /// <summary>앉은 사람의 두 손을 무릎 위에 포갠다(Sit 뒤에)</summary>
            public void ClaspLap()
            {
                Transform lu = B("LeftUpLeg"), ll = B("LeftLeg"), ru = B("RightUpLeg"), rl = B("RightLeg");
                if (!model || lu == null || ll == null || ru == null || rl == null) return;
                Vector3 p = (Vector3.Lerp(lu.position, ll.position, 0.5f) + Vector3.Lerp(ru.position, rl.position, 0.5f)) * 0.5f + root.up * 0.095f;
                Vector3 r = root.right, f = root.forward, u = root.up;
                Grip(true, p + r * 0.005f, r * 0.75f + f * 0.6f - u * 0.12f, -u, 12f, 22f, 16f, 1f);
                Grip(false, p - r * 0.005f + f * 0.012f + u * 0.034f, -r * 0.75f + f * 0.55f - u * 0.12f, -u - r * 0.1f, 16f, 26f, 18f, 1f);
            }

            public void Pose(int pose, float nod)
            {
                if (pose == PoseSit) Sit(0f, nod);
                else if (pose == PoseOffer) Offer(0.3f, nod);
                else if (pose == PoseCarry) Carry(nod);
                else Stand(nod);
            }
        }

        /// <summary>
        /// 씬에서 사람 모델(뼈 있는 스킨 메시)을 찾는다. 경비 반장(사람 얼굴 · 셔츠 · 조끼 — 장비가 가장 적다)을 가장 먼저,
        /// 없으면 중무장 경비병, 그것도 없으면 아무 경비 모델. 쓰러졌거나 꺼진 경비여도 된다(메시와 뼈 이름만 빌린다).
        /// </summary>
        SkinnedMeshRenderer FindHuman()
        {
            if (humanSearched) return humanSrc;
            humanSearched = true; humanSrc = null;
            int rank = 0;
            foreach (var s in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s == null || s.sharedMesh == null || s.bones == null || s.bones.Length < 15) continue;
                if (s.transform.IsChildOf(transform)) continue; // 이 장면이 만든 복제
                string n = (s.name + " " + s.sharedMesh.name).ToLowerInvariant();
                int r = n.Contains("supervisor") ? 3 : n.Contains("heavyguard") ? 2 : s.GetComponentInParent<GuardAI>(true) != null ? 1 : 0;
                if (r > rank) { rank = r; humanSrc = s; }
            }
            Log.AppendLine(humanSrc != null ? $"  사람 모델: {humanSrc.sharedMesh.name}(뼈 {humanSrc.bones.Length}개)" : "  사람 모델: 씬에서 못 찾음 → 도형 인형으로 대신함");
            return humanSrc;
        }

        static Transform Mirror(Transform src, Transform parent, Dictionary<Transform, Transform> map)
        {
            var t = new GameObject(src.name).transform;
            t.SetParent(parent, false);
            t.localPosition = src.localPosition; t.localRotation = src.localRotation; t.localScale = src.localScale;
            map[src] = t;
            for (int i = 0; i < src.childCount; i++) Mirror(src.GetChild(i), t, map);
            return t;
        }

        static int Depth(Transform t) { int d = 0; while (t.parent != null) { d++; t = t.parent; } return d; }

        /// <summary>
        /// 사람 하나를 세운다. localPos = 발 디딜 바닥 자리(앉은 사람은 엉덩이 바로 아래 바닥), yaw = 보는 방향(0 = +z), size = 키 배율.
        /// 씬의 사람 모델에서 뼈대(자리만)와 스킨 메시를 새로 엮는다. 뼈는 메시의 바인드 자세로 되돌린 뒤(쓰러진 경비에서 빌려도 반듯하게)
        /// 자세를 잡고, 발이 바닥에 닿게 올리거나 내린다. 모델이 없으면 도형 인형.
        /// </summary>
        Actor MakeActor(Transform parent, Vector3 localPos, float yaw, float size, int role, int pose, float nod)
        {
            var a = new Actor();
            a.root = new GameObject("Person" + role).transform;
            a.root.SetParent(parent, false);
            a.root.localPosition = localPos;
            a.root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            a.root.localScale = Vector3.one * size;

            // 결말 전용 인물 모델(Resources/Ending/People — 아내 · 아들 · 변호사 · 구급대원)이 있으면 그것을, 없으면 씬의 경비 모델을 빌린다.
            // 전용 모델은 키가 모델에 들어 있어 size를 쓰지 않는다. 구급대원 둘은 같은 모델이라 서 있는 쪽만 키를 조금 줄여 다른 사람으로 읽히게 한다
            var own = EndingPeople.Template(EndingPeople.RoleName(role));
            var src = own != null ? own : FindHuman();
            if (own != null)
            {
                size = role == RoleMedic && pose == PoseStand ? 0.955f : 1f;
                a.root.localScale = Vector3.one * size;
            }
            Transform srcRoot = null;
            if (src != null)
            {
                var an = src.GetComponentInParent<Animator>(true);
                srcRoot = an != null ? an.transform : src.transform.parent;
                if (srcRoot == null || !src.transform.IsChildOf(srcRoot)) srcRoot = null;
                else foreach (var b in src.bones) if (b == null || !b.IsChildOf(srcRoot)) { srcRoot = null; break; }
            }
            if (srcRoot == null)
            {
                // 대신 쓰는 도형 인형(앞이 +x라 −90° 돌려 +z에 맞춘다)
                var skin = Mat(new Color(0.32f, 0.24f, 0.2f), 0.3f);
                var holder = new GameObject("FigureHolder").transform;
                holder.SetParent(a.root, false);
                holder.localRotation = Quaternion.Euler(0f, -90f, 0f);
                Figure(holder, Vector3.zero, 0f, 1f, pose == PoseSit, Mat(wardrobes[role].cloth, 0.25f), skin, out a.fallbackNeck);
                a.Pose(pose, nod);
                return a;
            }

            // 뼈대 복제(자리만) + 스킨 메시
            var map = new Dictionary<Transform, Transform>();
            Transform mr = Mirror(srcRoot, a.root, map);
            mr.localPosition = Vector3.zero;
            mr.localRotation = Quaternion.identity;
            mr.localScale = srcRoot.lossyScale;
            Transform node = map[src.transform];
            Mesh mesh = src.sharedMesh;
            var srcBones = src.bones;
            var bones = new Transform[srcBones.Length];
            for (int i = 0; i < bones.Length; i++) bones[i] = map[srcBones[i]];

            // 바인드 자세로: 부모 뼈부터(뼈의 월드 자리 = 메시 자리 × 바인드 행렬의 역)
            var binds = mesh.bindposes;
            var idx = new List<int>();
            for (int i = 0; i < bones.Length && i < binds.Length; i++) idx.Add(i);
            idx.Sort((x, y) => Depth(bones[x]).CompareTo(Depth(bones[y])));
            var ordered = new List<Transform>();
            foreach (int i in idx)
            {
                Matrix4x4 m = node.localToWorldMatrix * binds[i].inverse;
                Vector3 fw = m.GetColumn(2), up = m.GetColumn(1);
                if (fw.sqrMagnitude > 1e-12f && up.sqrMagnitude > 1e-12f)
                    bones[i].SetPositionAndRotation(m.GetColumn(3), Quaternion.LookRotation(fw, up));
                if (!ordered.Contains(bones[i])) ordered.Add(bones[i]);
            }
            // 바인드 행렬을 못 읽었으면(드묾) 지금 자세를 기준으로 삼는다
            if (ordered.Count == 0)
            {
                foreach (var b in bones) if (b != null && !ordered.Contains(b)) ordered.Add(b);
                ordered.Sort((x, y) => Depth(x).CompareTo(Depth(y)));
            }

            var smr = node.gameObject.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            Transform rb;
            if (src.rootBone != null && map.TryGetValue(src.rootBone, out rb)) smr.rootBone = rb;
            smr.localBounds = src.localBounds;
            smr.updateWhenOffscreen = true; // 자세가 바뀌어도 화면 밖 판정이 틀리지 않게
            smr.quality = src.quality;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (own != null) smr.sharedMaterials = own.sharedMaterials; // 전용 모델은 제 옷 재질 그대로
            else smr.sharedMaterial = RoleMaterial(src, role);

            a.model = true;
            a.Capture(ordered);

            // 정면 맞추기(씬 빌더와 같은 방법): 왼 → 오른 엉덩이 뼈가 오른쪽, 발끝이 가리키는 쪽이 앞
            Transform lUp = a.B("LeftUpLeg"), rUp = a.B("RightUpLeg"), lFoot = a.B("LeftFoot"), rFoot = a.B("RightFoot");
            if (lUp != null && rUp != null)
            {
                Vector3 right = rUp.position - lUp.position; right.y = 0f;
                if (right.sqrMagnitude > 1e-8f)
                {
                    Vector3 fwd = Vector3.Cross(right.normalized, Vector3.up);
                    Transform lToe = a.B("LeftToeBase"), rToe = a.B("RightToeBase");
                    if (lFoot != null && rFoot != null && lToe != null && rToe != null)
                    {
                        Vector3 toes = (lToe.position - lFoot.position) + (rToe.position - rFoot.position);
                        if (Vector3.Dot(toes, fwd) < 0f) fwd = -fwd;
                    }
                    mr.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(fwd, a.root.forward, Vector3.up), Vector3.up) * mr.rotation;
                    a.Capture(ordered); // 돌린 뒤의 자세가 기준
                }
            }

            // 발목 높이(바인드 자세에서 발 뼈 − 메시 가장 낮은 곳)
            float ankle = 0.09f * size;
            if (lFoot != null && rFoot != null)
            {
                Bounds mb = mesh.bounds;
                float sole = float.MaxValue;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                    sole = Mathf.Min(sole, node.TransformPoint(c).y);
                }
                float h = Mathf.Min(lFoot.position.y, rFoot.position.y) - sole;
                if (h > 0f && h < 0.3f * size) ankle = h;
            }

            // 2026-12-15: 숨쉬기 · 고개 흔들림 · 눈 깜빡임 · 시선(완전히 멈춘 사람은 마네킹처럼 보인다).
            // 자세를 잡기 전(바인드 자세)에 붙여야 눈의 정면 방향을 바르게 잰다
            a.root.gameObject.AddComponent<EndingActorLife>().Init(a.root, role * 3 + pose);
            a.Pose(pose, nod);
            // 들것 손잡이를 쥔 구급대원만 손가락을 만다(아내 · 변호사 손은 그대로)
            if (own != null && pose == PoseCarry && role == RoleMedic)
            {
                EndingPeople.CurlFingers(a.root, true, 45f);
                EndingPeople.CurlFingers(a.root, false, 45f);
            }

            // 엉덩이를 뿌리 바로 위에, 발을 바닥에
            Vector3 shift = Vector3.zero;
            Transform hips = a.B("Hips");
            if (hips != null) { shift = a.root.position - hips.position; shift.y = 0f; }
            if (lFoot != null && rFoot != null) shift.y = a.root.position.y + ankle - Mathf.Min(lFoot.position.y, rFoot.position.y);
            mr.position += shift;
            return a;
        }

        /// <summary>
        /// 역할별 옷 재질: 모델 재질을 복제하고, 바탕색 텍스처를 읽어 옷 부분(남색 천 · 주황 조끼 · 밝은 띠)만 역할 색으로 다시 칠한다.
        /// 살갗 · 머리털 · 검은 장비(허리띠 · 구두)는 그대로 둔다. 텍스처를 못 읽거나 옷 색을 못 찾으면(다른 모델) 재질 색만 곱한다.
        /// </summary>
        static Material RoleMaterial(SkinnedMeshRenderer src, int role)
        {
            if (roleMatsMesh != src.sharedMesh) { for (int i = 0; i < roleMats.Length; i++) roleMats[i] = null; roleMatsMesh = src.sharedMesh; }
            if (roleMats[role] != null) return roleMats[role];
            Material from = null;
            foreach (var m in src.sharedMaterials)
            {
                if (m == null) continue;
                if (from == null) from = m;
                if (m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null) { from = m; break; }
            }
            if (from == null) return Mat(wardrobes[role].cloth, 0.25f);
            var mat = new Material(from) { name = "EndingPerson" + role + " (runtime)" };
            SPRender.SetColor(mat, Color.white);
            Texture baseTex = mat.HasProperty("_BaseColorMap") ? mat.GetTexture("_BaseColorMap") : null;
            Texture2D painted = baseTex != null ? Repaint(baseTex, wardrobes[role]) : null;
            if (painted != null)
            {
                mat.SetTexture("_BaseColorMap", painted);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", painted);
            }
            else SPRender.SetColor(mat, wardrobes[role].tint);
            roleMats[role] = mat;
            return mat;
        }

        /// <summary>바탕색 텍스처를 1024칸으로 읽어 와(읽기 잠긴 텍스처도 화면 버퍼를 거쳐 읽는다) 옷 색만 바꾼 새 텍스처를 만든다. 옷 부분이 5%도 안 되면 null.</summary>
        static Texture2D Repaint(Texture src, Wardrobe w)
        {
            const int S = 1024;
            var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Color32[] px;
            Texture2D tex;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                tex = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "EndingPersonColor (runtime)" };
                tex.ReadPixels(new Rect(0, 0, S, S), 0, 0, false);
                px = tex.GetPixels32();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ShadowProtocol] 결말 장면: 인물 텍스처를 읽지 못함 — " + e.Message);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                return null;
            }
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            int changed = 0;
            for (int i = 0; i < px.Length; i++)
            {
                Color32 p = px[i];
                float r = p.r / 255f, g = p.g / 255f, b = p.b / 255f;
                float max = Mathf.Max(r, Mathf.Max(g, b)), min = Mathf.Min(r, Mathf.Min(g, b)), d = max - min;
                float sat = max > 0.001f ? d / max : 0f;
                float hue = 0f;
                if (d > 0.001f)
                {
                    if (max == r) hue = 60f * ((g - b) / d);
                    else if (max == g) hue = 60f * (2f + (b - r) / d);
                    else hue = 60f * (4f + (r - g) / d);
                    if (hue < 0f) hue += 360f;
                }
                Color c; float k;
                if (sat > 0.68f && max > 0.5f && hue > 8f && hue < 42f) { c = w.vest; k = max / 0.94f; }          // 주황 조끼(살갗은 채도가 낮아 걸리지 않는다)
                else if (sat < 0.22f && max > 0.55f) { c = w.stripe; k = max / 0.82f; }                            // 밝은 반사 띠
                else if (hue > 195f && hue < 255f && sat > 0.22f && max > 0.08f) { c = w.cloth; k = max / 0.36f; } // 남색 천
                else continue;
                k = Mathf.Clamp(k, 0.3f, 1.5f); // 원래 그림의 주름 · 그늘은 밝기 비율로 남긴다
                px[i] = new Color32((byte)(255f * Mathf.Clamp01(c.r * k)), (byte)(255f * Mathf.Clamp01(c.g * k)), (byte)(255f * Mathf.Clamp01(c.b * k)), p.a);
                changed++;
            }
            if (changed < px.Length / 20) { Destroy(tex); return null; }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>
        /// 대신 쓰는 도형 인형(사람 모델을 못 찾았을 때만). 앞은 로컬 +x. 머리는 목 받침(z축이 끄덕임)을 돌려준다.
        /// 골반 덩이를 넣고 몸통을 내려, 다리 · 몸통 · 머리가 하나로 이어져 보이게 했다.
        /// </summary>
        static Transform Figure(Transform parent, Vector3 localPos, float yaw, float size, bool seated, Material cloth, Material skin, out Transform neck)
        {
            var root = new GameObject(seated ? "FigureSeated" : "FigureStanding").transform;
            root.SetParent(parent, false);
            root.localPosition = localPos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * size;
            float hip = seated ? 0.5f : 0.9f;
            if (seated)
            {
                foreach (float s in new[] { -0.1f, 0.1f })
                {
                    Part(PrimitiveType.Capsule, root, new Vector3(0.22f, hip + 0.02f, s), new Vector3(0.15f, 0.24f, 0.15f), cloth, false, new Vector3(0f, 0f, 90f)); // 허벅지
                    Part(PrimitiveType.Capsule, root, new Vector3(0.44f, hip - 0.25f, s), new Vector3(0.13f, 0.25f, 0.13f), cloth);                                  // 정강이
                    Part(PrimitiveType.Capsule, root, new Vector3(0.12f, hip + 0.32f, s * 2.3f), new Vector3(0.1f, 0.27f, 0.1f), cloth, false, new Vector3(0f, 0f, -28f)); // 무릎에 얹은 팔
                }
            }
            else
            {
                foreach (float s in new[] { -0.1f, 0.1f })
                {
                    Part(PrimitiveType.Capsule, root, new Vector3(0f, 0.47f, s), new Vector3(0.16f, 0.47f, 0.16f), cloth);
                    Part(PrimitiveType.Capsule, root, new Vector3(0.02f, hip + 0.3f, s * 2.4f), new Vector3(0.1f, 0.31f, 0.1f), cloth);
                }
            }
            Part(PrimitiveType.Sphere, root, new Vector3(0f, hip + 0.02f, 0f), new Vector3(0.27f, 0.26f, 0.38f), cloth);   // 골반
            Part(PrimitiveType.Capsule, root, new Vector3(0f, hip + 0.3f, 0f), new Vector3(0.27f, 0.38f, 0.38f), cloth);   // 몸통
            neck = new GameObject("Neck").transform;
            neck.SetParent(root, false);
            neck.localPosition = new Vector3(0f, hip + 0.68f, 0f);
            Part(PrimitiveType.Capsule, neck, new Vector3(0f, 0.0f, 0f), new Vector3(0.11f, 0.1f, 0.11f), skin);            // 목
            Part(PrimitiveType.Sphere, neck, new Vector3(0.02f, 0.13f, 0f), new Vector3(0.21f, 0.24f, 0.2f), skin);
            return root;
        }

        // ================= 세트: 병원 복도 =================
        /// <summary>
        /// 길이 24m · 폭 3.4m · 높이 2.9m 복도. 로컬 z가 복도 방향(0 = 입구, 24 = 중환자실 문), 의자는 왼쪽 벽(x −) z 11.4~13.6.
        /// tv = 오른쪽 벽 TV(공개 결말), lawyer = 서류 봉투를 든 변호사(마더 결말), redBlue = 복도 끝 창으로 드는 경광등 빛(피의 밤).
        /// 사람: adult · second = 긴 의자에 앉은 가족 둘, lawyerActor = 변호사(없으면 null).
        /// 2026-12-15: 병원 키트 프리팹(Resources/Ending/HospitalKit — 벽 · 천장 · 문 · 의자 · 난간 모델)이 있으면 상자 대신 그 모델을 놓는다.
        /// 빛 · 사람 · 봉투 · TV · 경광등 창은 그대로다. 프리팹이 없으면 예전 도형으로 짓는다.
        /// </summary>
        void BuildHospital(Transform hall, bool tv, bool lawyer, bool redBlue, out Actor adult, out Actor second, out Actor lawyerActor, out Transform envelope)
        {
            const float L = 24f, Wd = 3.4f, Hh = 2.9f;
            var wall = Mat(new Color(0.7f, 0.74f, 0.7f), 0.25f);
            var band = Mat(new Color(0.36f, 0.48f, 0.46f), 0.35f);
            var floor = Mat(new Color(0.55f, 0.57f, 0.54f), 0.5f);
            var ceil = Mat(new Color(0.72f, 0.72f, 0.7f), 0.1f);
            var dark = Mat(new Color(0.05f, 0.055f, 0.06f), 0.4f);
            var wood = Mat(new Color(0.36f, 0.25f, 0.16f), 0.45f);
            var vinyl = Mat(new Color(0.14f, 0.24f, 0.36f), 0.45f);
            var steel = Mat(new Color(0.5f, 0.52f, 0.54f), 0.6f, 0.8f);
            var doorMat = Mat(new Color(0.5f, 0.56f, 0.58f), 0.4f);
            Transform kit = LoadHospitalKit(hall);
            bool useKit = kit != null;

            if (!useKit)
            {
            // 상자 뼈대(달빛이 새지 않게 그림자를 드리운다)
            Part(PrimitiveType.Cube, hall, new Vector3(0f, -0.05f, L * 0.5f), new Vector3(Wd + 0.4f, 0.1f, L + 0.4f), floor, true);
            Part(PrimitiveType.Cube, hall, new Vector3(0f, Hh + 0.05f, L * 0.5f), new Vector3(Wd + 0.4f, 0.1f, L + 0.4f), ceil, true);
            foreach (float s in new[] { -1f, 1f })
            {
                Part(PrimitiveType.Cube, hall, new Vector3(s * (Wd * 0.5f + 0.05f), Hh * 0.5f, L * 0.5f), new Vector3(0.1f, Hh, L + 0.4f), wall, true);
                Part(PrimitiveType.Cube, hall, new Vector3(s * (Wd * 0.5f - 0.01f), 0.5f, L * 0.5f), new Vector3(0.02f, 1.0f, L), band);           // 허리 아래 색 띠
                Part(PrimitiveType.Cube, hall, new Vector3(s * (Wd * 0.5f - 0.015f), 1.02f, L * 0.5f), new Vector3(0.03f, 0.04f, L), steel);       // 띠 위 몰딩
            }
            Part(PrimitiveType.Cube, hall, new Vector3(0f, Hh * 0.5f, -0.05f), new Vector3(Wd + 0.4f, Hh, 0.1f), wall, true);
            Part(PrimitiveType.Cube, hall, new Vector3(0f, Hh * 0.5f, L + 0.05f), new Vector3(Wd + 0.4f, Hh, 0.1f), wall, true);
            // 오른쪽 벽 손잡이 난간
            Part(PrimitiveType.Cube, hall, new Vector3(Wd * 0.5f - 0.08f, 0.9f, L * 0.5f), new Vector3(0.05f, 0.05f, L - 2f), wood);
            // 옆 병실 문(닫힘) 몇 개
            foreach (float z in new[] { 5.5f, 16.5f })
                Part(PrimitiveType.Cube, hall, new Vector3(Wd * 0.5f - 0.02f, 1.05f, z), new Vector3(0.04f, 2.1f, 1.0f), doorMat);
            Part(PrimitiveType.Cube, hall, new Vector3(-Wd * 0.5f + 0.02f, 1.05f, 7.5f), new Vector3(0.04f, 2.1f, 1.0f), doorMat);
            }

            // 복도 끝 중환자실 두 짝 문: 창으로 안쪽 불빛이 샌다
            var glow = Emis(new Color(0.8f, 1f, 0.9f), 520f);
            var sign = Emis(new Color(0.45f, 1f, 0.65f), 160f);
            if (useKit)
            {
                // 키트의 문 창(양쪽)에 같은 불빛 재질을 입힌다. 문짝 · 표지등은 모델에 들어 있다
                KitMaterial(kit, "IcuGlow_L", glow);
                KitMaterial(kit, "IcuGlow_R", glow);
            }
            else
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    Part(PrimitiveType.Cube, hall, new Vector3(s * 0.56f, 1.05f, L - 0.04f), new Vector3(1.08f, 2.1f, 0.06f), doorMat);
                    Part(PrimitiveType.Cube, hall, new Vector3(s * 0.56f, 1.52f, L - 0.08f), new Vector3(0.36f, 0.52f, 0.02f), glow);
                    Part(PrimitiveType.Cube, hall, new Vector3(s * 0.1f, 1.05f, L - 0.09f), new Vector3(0.03f, 0.5f, 0.04f), steel); // 손잡이
                }
                Part(PrimitiveType.Cube, hall, new Vector3(0f, 2.42f, L - 0.07f), new Vector3(1.0f, 0.22f, 0.03f), sign);
            }
            PointLight(hall, new Vector3(0f, 1.6f, L - 1.1f), new Color(0.8f, 1f, 0.9f), 45f, 7f);

            // 천장 형광등: 3 · 8(떤다) · 13(의자 위) · 18(꺼짐) · 22
            float[] zs = { 3f, 8f, 13f, 18f, 22f };
            for (int i = 0; i < zs.Length; i++)
            {
                bool dead = i == 3, flick = i == 1;
                var tube = new Color(0.9f, 0.97f, 1f);
                var m = Emis(tube, dead ? 12f : 900f);
                if (useKit) KitMaterial(kit, "LampLens_" + i, m); // 매입 등 몸체는 모델, 관만 깜박임용 재질로 바꾼다
                else
                {
                    Part(PrimitiveType.Cube, hall, new Vector3(0f, Hh - 0.06f, zs[i]), new Vector3(0.3f, 0.05f, 1.3f), dark);
                    Part(PrimitiveType.Cube, hall, new Vector3(0f, Hh - 0.095f, zs[i]), new Vector3(0.22f, 0.03f, 1.2f), m);
                }
                if (dead) continue;
                float cd = i == 2 ? 85f : 65f;
                var l = PointLight(hall, new Vector3(0f, Hh - 0.4f, zs[i]), tube, cd, 7.5f);
                if (flick) AddFlasher(l, m, tube, cd, 900f, 3.7f, 1);
            }

            // 긴 의자(왼쪽 벽)
            float bx = -Wd * 0.5f + 0.32f;
            if (!useKit) // 키트에는 같은 자리 · 같은 높이(앉는 면 0.475)의 3인 연결 의자가 들어 있다
            {
                Part(PrimitiveType.Cube, hall, new Vector3(bx, 0.44f, 12.5f), new Vector3(0.5f, 0.07f, 2.4f), vinyl);
                Part(PrimitiveType.Cube, hall, new Vector3(-Wd * 0.5f + 0.1f, 0.78f, 12.5f), new Vector3(0.06f, 0.5f, 2.4f), vinyl);
                foreach (float z in new[] { 11.5f, 12.5f, 13.5f })
                    Part(PrimitiveType.Cube, hall, new Vector3(bx, 0.2f, z), new Vector3(0.44f, 0.4f, 0.05f), steel);
            }
            // 의자 옆 빈 자리에 놓인 종이컵 하나(오래 기다린 흔적)
            Part(PrimitiveType.Cylinder, hall, new Vector3(bx + 0.05f, 0.53f, 12.5f), new Vector3(0.07f, 0.05f, 0.07f), Mat(new Color(0.8f, 0.78f, 0.7f), 0.2f));

            // 가족: 어른 둘(긴 의자에 나란히 앉아 복도 건너편을 본다). 씬의 사람 모델을 복제해 옷 색만 바꾼다
            // 2026-12-21(검사 3차 표 밖 7번): 0.67 m로 붙어 앉아 복도 끝에서 보면 한 덩어리였다 → 가운데 자리를 비우고 양 끝에 앉힌다(종이컵은 빈 자리)
            adult = MakeActor(hall, new Vector3(bx - 0.04f, 0f, 13.1f), 90f, 1f, RoleFamilyA, PoseSit, tv ? 16f : 6f);
            second = MakeActor(hall, new Vector3(bx - 0.04f, 0f, 11.9f), 90f, 0.94f, RoleFamilyB, PoseSit, tv ? 9f : 12f);
            // 얼굴이 형광등 그늘에 묻혔다 → 복도 건너편 얼굴 높이에서 약한 보조등(그림자 없음)
            PointLight(hall, new Vector3(bx + 1.5f, 1.35f, 12.5f), new Color(1f, 0.93f, 0.84f), 5f, 2.8f, 0f);

            envelope = null; lawyerActor = null;
            if (lawyer)
            {
                // 변호사(짙은 회색 양복): 어른 앞에 서서 서류 봉투를 내민다
                lawyerActor = MakeActor(hall, new Vector3(-0.26f, 0f, 13.0f), 270f, 1.02f, RoleLawyer, PoseOffer, 12f);
                envelope = BuildEnvelope(hall, bloody); // 첫 장면에서 맡긴 그 봉투
                PlaceEnvelope(envelope, lawyerActor, 0f);
            }
            if (tv)
            {
                // 벽 TV: 푸른 화면 아래 붉은 자막 띠(멀리서 뉴스로 읽힌다)
                float tx = Wd * 0.5f;
                var blue = new Color(0.5f, 0.68f, 1f);
                var screen = Emis(blue, 220f);
                Part(PrimitiveType.Cube, hall, new Vector3(tx - 0.07f, 2.02f, 12.5f), new Vector3(0.07f, 0.64f, 1.06f), dark);
                Part(PrimitiveType.Cube, hall, new Vector3(tx - 0.11f, 2.05f, 12.5f), new Vector3(0.01f, 0.46f, 0.96f), screen);
                Part(PrimitiveType.Cube, hall, new Vector3(tx - 0.11f, 1.78f, 12.5f), new Vector3(0.012f, 0.08f, 0.96f), Emis(new Color(1f, 0.12f, 0.08f), 180f));
                var l = PointLight(hall, new Vector3(tx - 0.6f, 1.95f, 12.5f), blue, 26f, 5.5f);
                AddFlasher(l, screen, blue, 26f, 220f, 1.3f, 2);
            }
            if (redBlue)
            {
                // 복도 끝 창: 바깥 응급실 진입로의 경광등 빛이 벽을 물들인다(그 밤 창고에서 실려 온 사람들)
                float tx = Wd * 0.5f;
                Part(PrimitiveType.Cube, hall, new Vector3(tx - 0.02f, 1.65f, 20.6f), new Vector3(0.03f, 1.1f, 1.5f), Mat(new Color(0.02f, 0.03f, 0.05f), 0.9f));
                Part(PrimitiveType.Cube, hall, new Vector3(tx - 0.04f, 1.65f, 20.6f), new Vector3(0.04f, 1.18f, 0.05f), steel);
                var red = new Color(1f, 0.08f, 0.05f); var bl = new Color(0.1f, 0.25f, 1f);
                AddFlasher(PointLight(hall, new Vector3(tx - 0.35f, 1.7f, 20.3f), red, 0f, 8f), null, red, 38f, 0f, 0f, 0);
                AddFlasher(PointLight(hall, new Vector3(tx - 0.35f, 1.7f, 20.9f), bl, 0f, 8f), null, bl, 38f, 0f, 0.5f, 0);
            }
        }

        /// <summary>
        /// 병원 키트 프리팹을 복도 뿌리 아래 원점에 놓는다(모델은 복도 로컬 좌표로 지어져 있다). 없거나 뼈대(Shell)가 빠졌으면 null → 예전 도형으로 짓는다.
        /// 만드는 곳: 편집기 메뉴 "ShadowProtocol/배경 교체/병원 키트"
        /// </summary>
        static Transform LoadHospitalKit(Transform hall)
        {
            var prefab = Resources.Load<GameObject>("Ending/HospitalKit");
            if (prefab == null) return null;
            var go = Instantiate(prefab, hall, false);
            go.name = "HospitalKit";
            var t = go.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            if (KitFind(t, "Shell") == null) { Destroy(go); return null; }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            return t;
        }

        static Transform KitFind(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var f = KitFind(t.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>키트의 이름 붙은 부품(형광등 관 · 문 창)에 실행 중 만든 재질을 입힌다</summary>
        static void KitMaterial(Transform kit, string name, Material m)
        {
            if (m == null) return;
            var t = KitFind(kit, name);
            var r = t != null ? t.GetComponent<Renderer>() : null;
            if (r == null) return;
            var arr = r.sharedMaterials;
            for (int i = 0; i < arr.Length; i++) arr[i] = m;
            r.sharedMaterials = arr;
        }

        // ================= 세트: 구급차 · 들것 =================
        /// <summary>
        /// 구급차(앞이 +z)와 뒤쪽 들것. 들것은 흰 천으로 덮인 모양뿐이다(피 · 상처 없음).
        /// 2026-12-15 손질: ① 뒷문 안쪽이 하얗게 날아가던 것 — 빛나는 흰 면(70nit) + 실내등 55cd를 없애고, 빛을 받는 안벽 · 의자 · 장비함 ·
        /// 천장등 띠(20nit) + 실내등 9cd로 바꿨다. ② 흰 상자 둘로 보이던 차 모양 — 운전석을 보닛 · 지붕 · 기운 앞 유리로 나누고
        /// 옆면 바둑무늬 띠 · 옆 창 · 문 이음 · 바퀴 집 · 범퍼 · 전조등 · 거울 · 뒤 발판을 달았다. ③ 경광등 세기를 낮췄다(화면 전체가 물들던 것).
        /// </summary>
        Actor carryMedic; // 들것을 쥔 구급대원(손 가까운 컷)
        Transform carried; // 그 들것(모델이 없으면 null)
        /// <summary>구급대원 두 손으로 들것 밀대(검은 고무 손잡이: 가운데 높이 0.80 m, 끝에서 1.09 m, 굵기 4 cm)를 위에서 감아쥔다</summary>
        void HoldStretcher()
        {
            if (carryMedic == null || carried == null) return;
            Vector3 a = carried.TransformPoint(new Vector3(0f, 0.80f, 1.09f)), b = carried.TransformPoint(new Vector3(0f, 0.80f, -1.09f)), m = carryMedic.root.position;
            Vector3 bar = (a - m).sqrMagnitude < (b - m).sqrMagnitude ? a : b, f = carryMedic.root.forward, u = Vector3.up, r = carryMedic.root.right;
            for (int s = 0; s < 2; s++)
                if (!carryMedic.GripBar(s == 0, bar + r * (s == 0 ? -0.105f : 0.105f), 0.02f))
                carryMedic.Grip(s == 0, bar + r * (s == 0 ? -0.105f : 0.105f) + u * 0.036f - f * 0.012f, f * 0.94f - u * 0.34f, -u * 0.94f - f * 0.34f, 48f, 78f, 50f, 1f);
        }
        void BuildAmbulance(Vector3 pos, int stretchers)
        {
            var root = new GameObject("Ambulance").transform;
            root.SetParent(setRoot, false);
            root.position = pos;
            // 2026-12-15 배경 교체: Blender로 직접 만든 119 구급차 · 들것 · 시신 가방 모델(Resources/Ending/Vehicles). 모델이 없으면 아래 옛 상자 방식
            float firstX = 0f;
            var ambModel = Resources.Load<GameObject>("Ending/Vehicles/Ambulance");
            var strModel = Resources.Load<GameObject>("Ending/Vehicles/Stretcher");
            if (ambModel != null && strModel != null)
                firstX = BuildAmbulanceModel(root, ambModel, strModel, stretchers);
            else
            {
            var white = Mat(new Color(0.66f, 0.66f, 0.64f), 0.5f);
            var dark = Mat(new Color(0.03f, 0.03f, 0.035f), 0.4f);
            var glass = Mat(new Color(0.02f, 0.03f, 0.04f), 0.92f);
            var checkA = Mat(new Color(0.72f, 0.68f, 0.08f), 0.45f);
            var checkB = Mat(new Color(0.05f, 0.30f, 0.14f), 0.45f);
            var rubber = Mat(new Color(0.02f, 0.02f, 0.02f), 0.15f);
            var steel = Mat(new Color(0.45f, 0.46f, 0.48f), 0.6f, 0.8f);
            var sheet = Mat(new Color(0.74f, 0.74f, 0.72f), 0.15f);
            var inner = Mat(new Color(0.42f, 0.42f, 0.4f), 0.3f);
            var seat = Mat(new Color(0.10f, 0.16f, 0.24f), 0.4f);
            var warm = new Color(1f, 0.9f, 0.74f);

            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.48f, 0f), new Vector3(1.9f, 0.3f, 5.1f), dark, true);           // 차대
            Part(PrimitiveType.Cube, root, new Vector3(0f, 1.5f, -0.7f), new Vector3(2.0f, 1.9f, 3.6f), white, true);         // 환자실
            Part(PrimitiveType.Cube, root, new Vector3(0f, 2.47f, -0.7f), new Vector3(1.9f, 0.05f, 3.5f), white);              // 지붕 턱
            // 운전석: 보닛 + 지붕 + 기운 앞 유리
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.98f, 1.85f), new Vector3(1.9f, 0.86f, 1.6f), white, true);       // 보닛 · 문 아래
            Part(PrimitiveType.Cube, root, new Vector3(0f, 1.75f, 1.55f), new Vector3(1.84f, 0.7f, 1.0f), white, true);       // 운전석 지붕
            Part(PrimitiveType.Cube, root, new Vector3(0f, 1.755f, 2.225f), new Vector3(1.7f, 0.77f, 0.05f), glass, false, new Vector3(-27f, 0f, 0f)); // 앞 유리
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.62f, 2.68f), new Vector3(1.95f, 0.2f, 0.1f), dark);              // 앞 범퍼
            Part(PrimitiveType.Cube, root, new Vector3(0f, 1.0f, 2.655f), new Vector3(0.8f, 0.2f, 0.02f), dark);              // 그릴
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.6f, -2.62f), new Vector3(1.9f, 0.12f, 0.25f), dark);             // 뒤 발판
            foreach (float s in new[] { -1f, 1f })
            {
                Part(PrimitiveType.Cube, root, new Vector3(s * 0.9f, 1.755f, 2.225f), new Vector3(0.07f, 0.8f, 0.07f), white, false, new Vector3(-27f, 0f, 0f)); // 앞 기둥
                Part(PrimitiveType.Cube, root, new Vector3(s * 0.925f, 1.76f, 1.6f), new Vector3(0.02f, 0.5f, 0.8f), glass);          // 운전석 옆 유리
                Part(PrimitiveType.Cube, root, new Vector3(s * 1.02f, 1.55f, 2.0f), new Vector3(0.08f, 0.22f, 0.12f), dark);          // 거울
                Part(PrimitiveType.Cube, root, new Vector3(s * 0.7f, 1.0f, 2.655f), new Vector3(0.3f, 0.16f, 0.03f), Emis(warm, 18f)); // 전조등(약하게)
                Part(PrimitiveType.Cube, root, new Vector3(s * 1.005f, 1.95f, -0.3f), new Vector3(0.02f, 0.4f, 0.9f), glass);         // 환자실 옆 창
                Part(PrimitiveType.Cube, root, new Vector3(s * 1.005f, 1.5f, 0.55f), new Vector3(0.012f, 1.75f, 0.02f), dark);        // 옆문 이음
                // 옆면 바둑무늬 띠(노랑 · 초록이 번갈아)
                for (int k = 0; k < 6; k++)
                    Part(PrimitiveType.Cube, root, new Vector3(s * 1.006f, 1.18f, -2.2f + k * 0.6f), new Vector3(0.02f, 0.3f, 0.6f), k % 2 == 0 ? checkA : checkB);
                foreach (float wz in new[] { 1.6f, -1.6f })
                {
                    Part(PrimitiveType.Cylinder, root, new Vector3(s * 0.93f, 0.38f, wz), new Vector3(0.76f, 0.13f, 0.76f), rubber, false, new Vector3(0f, 0f, 90f));
                    Part(PrimitiveType.Cylinder, root, new Vector3(s * 1.0f, 0.38f, wz), new Vector3(0.36f, 0.07f, 0.36f), steel, false, new Vector3(0f, 0f, 90f)); // 바퀴 가운데
                    Part(PrimitiveType.Cube, root, new Vector3(s * 0.985f, 0.66f, wz), new Vector3(0.06f, 0.3f, 1.0f), dark);         // 바퀴 집
                }
                Part(PrimitiveType.Cube, root, new Vector3(s * 1.03f, 1.48f, -2.95f), new Vector3(0.05f, 1.7f, 0.9f), white);         // 활짝 열린 뒷문
                Part(PrimitiveType.Cube, root, new Vector3(s * 1.0f, 1.85f, -2.95f), new Vector3(0.02f, 0.4f, 0.5f), glass);          // 뒷문 창
                Part(PrimitiveType.Cube, root, new Vector3(s * 0.8f, 0.85f, -2.52f), new Vector3(0.22f, 0.12f, 0.03f), Emis(new Color(1f, 0.05f, 0.03f), 22f)); // 미등
            }
            // 열린 뒷문 안: 빛을 받는 안벽과 세간(빛나는 면이 아니다 — 약한 실내등 하나가 비춘다)
            Part(PrimitiveType.Cube, root, new Vector3(0f, 1.52f, -2.505f), new Vector3(1.78f, 1.62f, 0.02f), inner);                 // 안벽
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.76f, -2.53f), new Vector3(1.78f, 0.1f, 0.05f), dark);                    // 바닥 턱
            Part(PrimitiveType.Cube, root, new Vector3(-0.55f, 1.05f, -2.54f), new Vector3(0.55f, 0.5f, 0.06f), seat);                // 긴 의자
            Part(PrimitiveType.Cube, root, new Vector3(-0.55f, 1.55f, -2.53f), new Vector3(0.55f, 0.4f, 0.04f), seat);                // 등받이
            Part(PrimitiveType.Cube, root, new Vector3(0.6f, 1.5f, -2.54f), new Vector3(0.46f, 1.3f, 0.06f), steel);                  // 장비함
            Part(PrimitiveType.Cube, root, new Vector3(0.6f, 1.8f, -2.575f), new Vector3(0.22f, 0.13f, 0.01f), Emis(new Color(0.4f, 1f, 0.6f), 6f)); // 감시 장치 화면
            Part(PrimitiveType.Cube, root, new Vector3(0f, 2.27f, -2.53f), new Vector3(0.9f, 0.05f, 0.03f), Emis(warm, 20f));         // 천장등 띠
            PointLight(root, new Vector3(0f, 1.95f, -2.95f), warm, 9f, 4.5f, 0.3f);

            // 지붕 경광등(환자실 지붕 앞쪽): 빨강 · 파랑이 번갈아 두 번씩 번쩍인다
            var red = new Color(1f, 0.06f, 0.04f); var blue = new Color(0.08f, 0.22f, 1f);
            Part(PrimitiveType.Cube, root, new Vector3(0f, 2.52f, 0.7f), new Vector3(1.6f, 0.08f, 0.36f), dark);
            var lensR = Emis(red, 0f); var lensB = Emis(blue, 0f);
            Part(PrimitiveType.Cube, root, new Vector3(-0.45f, 2.61f, 0.7f), new Vector3(0.6f, 0.13f, 0.3f), lensR);
            Part(PrimitiveType.Cube, root, new Vector3(0.45f, 2.61f, 0.7f), new Vector3(0.6f, 0.13f, 0.3f), lensB);
            AddFlasher(PointLight(root, new Vector3(-0.6f, 3.0f, 0.7f), red, 0f, 26f, 1.4f), lensR, red, 300f, 1200f, 0f, 0);
            AddFlasher(PointLight(root, new Vector3(0.6f, 3.0f, 0.7f), blue, 0f, 26f, 1.4f), lensB, blue, 300f, 1200f, 0.5f, 0);
            // 뒤쪽 위 작은 경광등 한 쌍(들것 쪽을 물들인다)
            AddFlasher(PointLight(root, new Vector3(-0.7f, 2.6f, -2.7f), red, 0f, 12f), null, red, 70f, 0f, 0.5f, 0);
            AddFlasher(PointLight(root, new Vector3(0.7f, 2.6f, -2.7f), blue, 0f, 12f), null, blue, 70f, 0f, 0f, 0);

            // 들것: 흰 천으로 덮인 모양
            for (int i = 0; i < stretchers; i++)
            {
                float x = (i - (stretchers - 1) * 0.5f) * 1.3f, z = -4.9f - (i % 2) * 0.35f;
                if (i == 0) firstX = x;
                var st = new GameObject("Stretcher").transform;
                st.SetParent(root, false);
                st.localPosition = new Vector3(x, 0f, z);
                st.localRotation = Quaternion.Euler(0f, (i - 1) * 4f, 0f);
                Part(PrimitiveType.Cube, st, new Vector3(0f, 0.62f, 0f), new Vector3(0.6f, 0.05f, 1.95f), steel);
                foreach (float sx in new[] { -0.26f, 0.26f })
                    foreach (float sz in new[] { -0.8f, 0.8f })
                    {
                        Part(PrimitiveType.Cube, st, new Vector3(sx, 0.33f, sz), new Vector3(0.035f, 0.56f, 0.035f), steel);
                        Part(PrimitiveType.Cylinder, st, new Vector3(sx, 0.06f, sz), new Vector3(0.12f, 0.02f, 0.12f), rubber, false, new Vector3(0f, 0f, 90f)); // 바퀴
                    }
                // 2026-12-15: 캡슐 하나는 분홍 소시지처럼 보였다 → 흰 시트 아래 사람 모양(머리 · 가슴 · 골반 · 다리 · 발끝) + 옆으로 늘어진 천
                Part(PrimitiveType.Cube, st, new Vector3(0f, 0.665f, 0f), new Vector3(0.72f, 0.03f, 2.02f), sheet);                    // 펼친 시트
                foreach (float sx in new[] { -0.36f, 0.36f })
                    Part(PrimitiveType.Cube, st, new Vector3(sx, 0.55f, 0f), new Vector3(0.015f, 0.24f, 1.9f), sheet);                 // 옆으로 늘어진 천
                Part(PrimitiveType.Sphere, st, new Vector3(0f, 0.74f, 0.78f), new Vector3(0.2f, 0.15f, 0.24f), sheet);                 // 머리
                Part(PrimitiveType.Capsule, st, new Vector3(0f, 0.73f, 0.35f), new Vector3(0.46f, 0.24f, 0.15f), sheet, false, new Vector3(90f, 0f, 0f)); // 가슴
                Part(PrimitiveType.Capsule, st, new Vector3(0f, 0.72f, -0.05f), new Vector3(0.4f, 0.2f, 0.13f), sheet, false, new Vector3(90f, 0f, 0f));  // 골반
                foreach (float lx in new[] { -0.1f, 0.1f })
                    Part(PrimitiveType.Capsule, st, new Vector3(lx, 0.71f, -0.5f), new Vector3(0.14f, 0.42f, 0.1f), sheet, false, new Vector3(90f, 0f, 0f)); // 다리
                foreach (float lx in new[] { -0.11f, 0.11f })
                    Part(PrimitiveType.Sphere, st, new Vector3(lx, 0.77f, -0.88f), new Vector3(0.1f, 0.14f, 0.08f), sheet);           // 발끝
            }
            }
            // 구급대원 둘(씬의 사람 모델 복제, 형광 조끼): 하나는 첫 들것 손잡이를 잡고, 하나는 열린 뒷문 옆에서 들것을 내려다본다
            carryMedic = MakeActor(root, new Vector3(firstX, 0f, -6.11f), 0f, 1f, RoleMedic, PoseCarry, 2f);
            HoldStretcher();
            MakeActor(root, new Vector3(1.6f, 0f, -3.45f), 245f, 0.98f, RoleMedic, PoseStand, 14f);
        }

        /// <summary>
        /// 2026-12-15 모델 구급차(한국형 119 승합 구급차, 뒷문 두 짝 활짝 열림, 실내 · 들것 · 시신 가방). 원점 · 방향은 옛 상자 구급차와 같다(앞 +z, 뒷면 z -2.62).
        /// 경광등: 모델의 렌즈 물체(LensRoofRed/Blue · LensRearRed/Blue)에 깜빡이는 재질을 끼우고, 그 자리 위에 빛을 둔다. 실내등은 환자실 천장 뒤쪽.
        /// 충돌체는 없앤다(카메라 자리 검사가 Physics를 쓴다). 첫 들것의 x를 돌려준다(구급대원 자리).
        /// </summary>
        float BuildAmbulanceModel(Transform root, GameObject ambModel, GameObject strModel, int stretchers)
        {
            var amb = Instantiate(ambModel, root, false);
            amb.name = "AmbulanceModel";
            amb.transform.localPosition = Vector3.zero; amb.transform.localRotation = Quaternion.identity; amb.transform.localScale = Vector3.one;
            StripColliders(amb);

            var red = new Color(1f, 0.06f, 0.04f); var blue = new Color(0.08f, 0.22f, 1f);
            var warm = new Color(1f, 0.9f, 0.74f);
            var lensR = Emis(red, 0f); var lensB = Emis(blue, 0f);
            var lensR2 = Emis(red, 0f); var lensB2 = Emis(blue, 0f);
            // 렌즈 물체를 못 찾으면 모델을 만든 자리 값(Blender 스크립트와 같다)
            Vector3 roofR = new Vector3(-0.40f, 2.70f, 0.95f), roofB = new Vector3(0.40f, 2.70f, 0.95f);
            Vector3 rearR = new Vector3(-0.80f, 2.475f, -2.635f), rearB = new Vector3(0.80f, 2.475f, -2.635f);
            foreach (var r in amb.GetComponentsInChildren<Renderer>(true))
            {
                Material lens = null;
                Vector3 c = root.InverseTransformPoint(r.bounds.center);
                switch (r.name)
                {
                    case "LensRoofRed": lens = lensR; roofR = c; break;
                    case "LensRoofBlue": lens = lensB; roofB = c; break;
                    case "LensRearRed": lens = lensR2; rearR = c; break;
                    case "LensRearBlue": lens = lensB2; rearB = c; break;
                }
                if (lens != null)
                {
                    r.sharedMaterial = lens;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                else r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            // 지붕 경광등: 빨강 · 파랑이 번갈아 두 번씩(옛 구급차와 같은 세기 · 주기)
            AddFlasher(PointLight(root, roofR + new Vector3(-0.15f, 0.3f, 0f), red, 0f, 26f, 1.4f), lensR, red, 300f, 1200f, 0f, 0);
            AddFlasher(PointLight(root, roofB + new Vector3(0.15f, 0.3f, 0f), blue, 0f, 26f, 1.4f), lensB, blue, 300f, 1200f, 0.5f, 0);
            // 뒤 지붕 모서리 작은 경광등(들것 쪽을 물들인다)
            AddFlasher(PointLight(root, rearR + new Vector3(0f, 0.12f, -0.1f), red, 0f, 12f), lensR2, red, 70f, 600f, 0.5f, 0);
            AddFlasher(PointLight(root, rearB + new Vector3(0f, 0.12f, -0.1f), blue, 0f, 12f), lensB2, blue, 70f, 600f, 0f, 0);
            // 실내등: 환자실 천장 뒤쪽(천장 조명 패널 아래). 열린 뒷문으로 새어 나와 들것 쪽 바닥을 조금 비춘다
            PointLight(root, new Vector3(0f, 2.2f, -2.1f), warm, 9f, 4f, 0.3f);

            // 들것(시신 가방을 벨트 두 줄로 고정한 채). 자리 · 기울기는 옛 들것과 같고, 발쪽 손잡이가 구급대원 손에 오게 0.08 m 앞으로
            float firstX = 0f;
            for (int i = 0; i < stretchers; i++)
            {
                float x = (i - (stretchers - 1) * 0.5f) * 1.55f, z = -4.82f - (i % 2) * 0.25f; // 2026-12-21: 1.3 m는 비스듬한 컷에서 들것이 서로 파고들어 보였다(검사 3차 25번)
                if (i == 0) firstX = x;
                var st = Instantiate(strModel, root, false);
                if (i == 0) carried = st.transform;
                st.name = "Stretcher";
                st.transform.localPosition = new Vector3(x, 0f, z);
                st.transform.localRotation = Quaternion.Euler(0f, (i - 1) * 2f, 0f);
                st.transform.localScale = Vector3.one;
                StripColliders(st);
            }
            return firstX;
        }

        /// <summary>모델에 딸려 온 충돌체를 끈다(같은 프레임의 Physics 검사에도 걸리지 않게 먼저 끄고 지운다)</summary>
        static void StripColliders(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }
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

        /// <summary>가로로 늘어나는 칸(위 또는 아래에 붙는다)</summary>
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

            canvasGo = new GameObject("EndingCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40; // 게임 화면(UICanvas 10) 위
            canvas.pixelPerfect = true; // 글자가 반 픽셀 자리에 놓여 번지지 않게(2026-12-22)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = canvasGo.transform;
            Vector2 bl = Vector2.zero, tl = new Vector2(0f, 1f), tr = new Vector2(1f, 1f), br = new Vector2(1f, 0f), mid = new Vector2(0.5f, 0.5f), bc = new Vector2(0.5f, 0f);

            // --- 뉴스 화면(그림 위, 검은 막 아래) ---
            var news = Rect("News", root, mid, mid, Vector2.zero, new Vector2(1920f, 1080f));
            newsGroup = news.gameObject.AddComponent<CanvasGroup>();
            newsGroup.blocksRaycasts = false; newsGroup.interactable = false;
            // 방송사 표시(가상의 지역 방송 「해령뉴스」)
            var bug = Box("Channel", news, tr, tr, new Vector2(-90f, -150f), new Vector2(250f, 56f), new Color(0.04f, 0.08f, 0.2f, 0.92f));
            Label("Name", bug.transform, mid, mid, Vector2.zero, new Vector2(250f, 56f), 28, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false).text = "HRN 해령뉴스";
            var live = Box("Live", news, tr, tr, new Vector2(-350f, -150f), new Vector2(96f, 56f), new Color(0.85f, 0.08f, 0.06f, 0.95f));
            Label("T", live.transform, mid, mid, Vector2.zero, new Vector2(96f, 56f), 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false).text = "LIVE";
            Label("Where", news, tl, tl, new Vector2(90f, -150f), new Vector2(900f, 44f), 28, new Color(0.92f, 0.94f, 0.96f), TextAnchor.UpperLeft).text = "해령항 벨로스 부두 · 크레인 7";
            // 아래 자막 띠: 속보 딱지 + 큰 줄 + 작은 줄 + 흐르는 자막
            var tag = Box("Tag", news, bl, bl, new Vector2(90f, 336f), new Vector2(150f, 48f), new Color(0.85f, 0.08f, 0.06f, 0.97f));
            newsTag = Label("T", tag.transform, mid, mid, Vector2.zero, new Vector2(150f, 48f), 28, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            newsBand = Box("Headline", news, bl, bl, new Vector2(90f, 250f), new Vector2(1740f, 86f), new Color(0.05f, 0.1f, 0.24f, 1f));
            newsHead = Label("T", newsBand.transform, mid, mid, new Vector2(10f, 0f), new Vector2(1680f, 86f), 50, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold, false);
            newsHead.horizontalOverflow = HorizontalWrapMode.Overflow;
            var subBand = Box("Sub", news, bl, bl, new Vector2(90f, 196f), new Vector2(1740f, 54f), new Color(0.9f, 0.91f, 0.93f, 1f));
            newsSub = Label("T", subBand.transform, mid, mid, new Vector2(10f, 0f), new Vector2(1680f, 54f), 30, new Color(0.08f, 0.09f, 0.12f), TextAnchor.MiddleLeft, FontStyle.Bold, false);
            newsSub.horizontalOverflow = HorizontalWrapMode.Overflow;
            var clockBox = Box("Clock", news, bl, bl, new Vector2(90f, 148f), new Vector2(120f, 44f), new Color(0.85f, 0.08f, 0.06f, 0.97f));
            newsClock = Label("T", clockBox.transform, mid, mid, Vector2.zero, new Vector2(120f, 44f), 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            newsClock.text = "03:12";
            var tick = Box("Ticker", news, bl, bl, new Vector2(210f, 148f), new Vector2(1620f, 44f), new Color(0.02f, 0.02f, 0.03f, 1f));
            tick.gameObject.AddComponent<RectMask2D>();
            tickerMask = tick.rectTransform;
            newsTicker = Label("T", tick.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4000f, 44f), 26, new Color(0.92f, 0.93f, 0.95f), TextAnchor.MiddleLeft, FontStyle.Normal, false);
            newsTicker.horizontalOverflow = HorizontalWrapMode.Overflow;
            tickerRt = newsTicker.rectTransform;
            newsGroup.alpha = 0f;

            // --- 장소 · 시각 글 ---
            var cap = Rect("Caption", root, tl, tl, new Vector2(90f, -150f), new Vector2(1100f, 48f));
            captionGroup = cap.gameObject.AddComponent<CanvasGroup>();
            captionGroup.blocksRaycasts = false; captionGroup.interactable = false;
            Box("Back", cap, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-14f, 0f), new Vector2(600f, 54f), new Color(0f, 0f, 0f, 0.75f)); // 2026-12-21 검사: 밝은 조명 위에서 안 읽혔다
            Box("Mark", cap, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, 34f), new Color(1f, 0.88f, 0.63f, 0.9f));
            caption = Label("T", cap, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(1060f, 48f), 30, new Color(0.9f, 0.92f, 0.94f), TextAnchor.MiddleLeft);
            captionGroup.alpha = 0f;

            // --- 검은 막(그림 · 뉴스 · 장소 글을 덮는다) ---
            var fgo = new GameObject("Fade", typeof(RectTransform));
            var frt = fgo.GetComponent<RectTransform>();
            frt.SetParent(root, false);
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            fade = fgo.AddComponent<Image>();
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.raycastTarget = true; // 장면 중에는 아래 화면의 버튼이 눌리지 않게

            // --- 위아래 검은 띠 ---
            barTop = Stretch("BarTop", root, true, Color.black);
            barBottom = Stretch("BarBottom", root, false, Color.black);

            // --- 제목 ---
            var title = Rect("Title", root, mid, mid, Vector2.zero, new Vector2(1600f, 500f));
            titleGroup = title.gameObject.AddComponent<CanvasGroup>();
            titleGroup.blocksRaycasts = false; titleGroup.interactable = false;
            titleLabel = Label("Label", title, mid, mid, new Vector2(0f, 130f), new Vector2(800f, 44f), 28, new Color(1f, 0.88f, 0.63f), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            titleBig = Label("Big", title, mid, mid, new Vector2(0f, 40f), new Vector2(1600f, 140f), 104, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Box("Rule", title, mid, mid, new Vector2(0f, -46f), new Vector2(360f, 2f), new Color(1f, 1f, 1f, 0.35f));
            titleSmall = Label("Small", title, mid, new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(1400f, 120f), 36, new Color(0.92f, 0.93f, 0.94f), TextAnchor.UpperCenter, FontStyle.Normal, false);
            titleGroup.alpha = 0f;

            // --- 자막(아래 검은 띠 안) ---
            subtitle = Label("Subtitle", root, bc, bc, new Vector2(0f, 8f), new Vector2(1720f, BarHeight - 12f), 38, Color.white, TextAnchor.MiddleCenter);
            subtitleGroup = subtitle.gameObject.AddComponent<CanvasGroup>();
            subtitleGroup.blocksRaycasts = false; subtitleGroup.interactable = false;
            subtitleGroup.alpha = 0f;

            // --- 건너뛰기 안내(위 검은 띠 오른쪽) ---
            var sk = Rect("Skip", root, tr, tr, new Vector2(-40f, -34f), new Vector2(320f, 50f));
            skipGroup = sk.gameObject.AddComponent<CanvasGroup>();
            skipGroup.blocksRaycasts = false; skipGroup.interactable = false;
            skipText = Label("T", sk, tr, tr, Vector2.zero, new Vector2(360f, 34f), 24, new Color(0.7f, 0.74f, 0.78f), TextAnchor.MiddleRight, FontStyle.Normal, false);
            skipText.text = "건너뛰기: 아무 키 길게 · Esc";
            Box("Track", sk, tr, tr, new Vector2(0f, -40f), new Vector2(320f, 4f), new Color(1f, 1f, 1f, 0.15f));
            skipFill = Box("Fill", sk, tl, tl, new Vector2(0f, -40f), new Vector2(0f, 4f), new Color(1f, 0.88f, 0.63f, 0.95f));
        }
    }
}

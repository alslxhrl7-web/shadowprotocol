using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShadowProtocol
{
    /// <summary>
    /// uGUI 화면 전체(코드로 생성): 타이틀·브리핑·일시정지·설정·결과, 플레이 HUD
    /// (탐지 게이지, 화면 밖 경비 표시, 미니맵 — 본 적 있는 경비만, 현재 목표, 상태·던질 물건, 안내 문구, 무전 자막, 도움말).
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        public PlayerController player;
        public PlayerTools tools;
        ParkourController parkour;
        [Header("지도 범위(월드 XZ)")]
        public Vector2 mapMin = new Vector2(-61.5f, -21.5f);
        public Vector2 mapMax = new Vector2(16.5f, 22.5f);
        [Tooltip("NavMesh는 끊겼지만 사람은 지나가는 곳(지도에만 길로 칠함). x,z 최소·최대")]
        public Rect[] mapPassages = { Rect.MinMaxRect(-42f, -5.9f, -38.8f, -2.9f) };
        public Vector3 goalPosition = new Vector3(13.2f, 0f, 17.4f);
        public Vector3 extractPosition = new Vector3(-56.5f, 0f, -13f);
        public int mapPixelsPerMeter = 8;
        public MakingOfGallery gallery;

        static readonly Color Accent = new Color(0.35f, 0.85f, 1f);
        static readonly Color PanelColor = new Color(0.02f, 0.035f, 0.055f, 0.975f), SolidPanel = new Color(0.02f, 0.035f, 0.055f, 1f);
        static readonly Color ButtonColor = new Color(0.1f, 0.18f, 0.24f, 0.95f);

        Font font;
        RectTransform root;
        GameObject titleScreen, briefingScreen, pauseScreen, settingsScreen, resultScreen, hud;
        bool settingsOpen;

        Image gaugeFill;
        RectTransform gaugeFillRect;
        Image hpFill, blockFill, blockBack, dodgeFill, dodgeBack;
        GameObject hpFrame;
        const float HpBarWidth = 296f, GaugeWidth = 500f;
        static readonly Color HpIvory = new Color(0.92f, 0.89f, 0.80f), HpDanger = new Color(0.80f, 0.34f, 0.29f), HpGuard = new Color(0.62f, 0.72f, 0.80f), HpDodge = new Color(0.66f, 0.64f, 0.56f);
        Text hpLabel, hpNote;
        Text gaugeLabel, objectiveText, statusText, throwText, promptText, bannerText, radioText, tutorialText;
        CanvasGroup bannerGroup, radioGroup, tutorialGroup, storyGroup;
        // 2026-12-26 Fable 5차 2번 「숨통 끊기 입력 시간을 줄어드는 막대로」 · 10번 「따라오는 경비가 있을 때 화면 경고」
        GameObject finBar; RectTransform finFillRt; Text behindWarn, hurtDir;
        Image behindWarnBg; // 2026-12-29 뒤 경고 글자가 인물 위에 떠 읽기 어려움
        const float FinBarWidth = 260f, BehindWarnRange = 10f;
        RectTransform storyRt;
        Text storyTitle, storyBody, resultStory;
        GameObject choiceWin;
        float storyTimer;
        GameObject storyPhoto;
        RawImage minimap;
        RectTransform minimapRect, mmPlayer, mmGoal, mmExtract;
        readonly List<Image> mmGuards = new List<Image>();
        readonly List<RectTransform> indicators = new List<RectTransform>();
        readonly List<Text> indicatorSymbols = new List<Text>();
        readonly List<Text> indicatorDistances = new List<Text>();
        readonly List<Image> indicatorBars = new List<Image>();
        Texture2D mapTex;
        readonly HashSet<GuardAI> seen = new HashSet<GuardAI>();
        float seenTimer;

        readonly Queue<KeyValuePair<string, float>> radioQueue = new Queue<KeyValuePair<string, float>>();
        float radioTimer, tutorialTimer;

        Text resultTitle, resultStats, resultValues, resultGrade, resultGradeTitle, resultLog, resultChallenges, resultBest;
        // 화면 겹침 정리(2026-12-12): 경비 방향 표시가 피해 갈 HUD 칸, 글 길이에 맞춰 늘어나는 목표 칸
        RectTransform tutAccentRt, objectiveFrame, gaugeFrameRt, minimapFrameRt, legendRt, statusFrameRt, radioRt, tutorialRt, bannerRt;
        const float ObjectiveMinHeight = 86f;
        Button resultCheckpoint, resultRestart, pauseCheckpoint;
        Slider sSens, sMusic, sSfx, sFov;
        Toggle tInvert, tBlood;
        Text vSens, vMusic, vSfx, vFov;

        // ---------------- 쪽지 카드(2026-12-14) ----------------
        // 사용자: "소품이나 힌트얻는거 보면 지금 대충만든게임 그이상 그이하도 아니니까 신경좀써"
        // 코드 쪽지를 읽으면 화면 오른쪽 가운데로 종이 한 장이 미끄러져 들어온다. 게임은 멈추지 않고 조작도 막지 않는다.
        RectTransform noteCardRt;
        CanvasGroup noteGroup;
        Text notePlace, noteBody, noteBig, noteCount;
        readonly Image[] noteBoxes = new Image[4];
        readonly Text[] noteBoxTexts = new Text[4];
        float noteAge = -1f;
        const float NoteSlide = 0.25f, NoteStay = 4.5f, NoteFade = 0.4f;
        const float NoteW = 388f, NoteH = 400f, NoteRestX = -16f, NoteY = -70f;

        public int SeenGuardCount => seen.Count;

        /// <summary>코드 쪽지를 읽었을 때 카드를 띄운다(이미 읽은 쪽지면 같은 카드를 다시 보여 줄 뿐 조각 수는 그대로)</summary>
        public void ShowNoteCard(int color, string place)
        {
            if (noteCardRt == null || color < 0 || color > 3) return;
            noteAge = 0f;
            float tilt = (Random.value < 0.5f ? -1f : 1f) * Random.Range(1.2f, 3f);
            noteCardRt.localRotation = Quaternion.Euler(0f, 0f, tilt);
            noteCardRt.localScale = Vector3.one * 0.8f; // 2026-12-21 검사: 카드가 화면 오른쪽의 경비를 덮었다 → 작게
            noteCardRt.anchoredPosition = new Vector2(NoteRestX + NoteW + 60f, NoteY);
            noteGroup.alpha = 0f;

            notePlace.text = place;
            noteBody.text = PuzzleState.NoteLines[color];
            // 종이(크림색) 위에서는 밝은 색이 묻히니 글자색은 어둡게 눌러 쓴다
            noteBig.color = Color.Lerp(PuzzleState.Colors[color], Color.black, 0.45f);
            noteBig.text = $"<size=30>{PuzzleState.Icons[color]} {PuzzleState.ColorNames[color]} =</size>  {PuzzleState.DigitOf(color)}";
            noteCount.text = $"코드 조각 {PuzzleState.NotesRead.Count}/4";
            for (int c = 0; c < 4; c++)
            {
                bool got = PuzzleState.NotesRead.Contains(c);
                noteBoxes[c].color = got ? new Color(0.16f, 0.13f, 0.1f, 0.95f) : new Color(0.16f, 0.13f, 0.1f, 0.35f);
                noteBoxTexts[c].text = got ? $"{PuzzleState.Icons[c]}{PuzzleState.DigitOf(c)}" : "?";
                noteBoxTexts[c].color = got ? PuzzleState.Colors[c] : new Color(0.75f, 0.7f, 0.6f);
            }
        }

        // ---------------- 사진 카드(2026-12-20): 첫째 밤 기록판 사진 · 둘째 밤 열쇠 본 ----------------
        RectTransform photoRt; CanvasGroup photoGroup; RawImage photoImg; Text photoCap; Image flashImg; float photoAge = -1f, flashT;
        const float PhotoW = 470f, PhotoH = 400f, PhotoStay = 2.4f; // 2026-12-26 Fable 7차 9번 「촬영 사진 카드가 4초 넘게 오른쪽을 가림」(40): 6.5 → 2.4초(다 보이는 시간 약 2초 + 사라짐 0.4초)

        public void ShowPhotoCard(Texture tex, string caption, bool flash)
        {
            if (photoRt == null || tex == null) return;
            photoImg.texture = tex; photoCap.text = caption; photoAge = 0f;
            noteAge = -1f; // 쪽지 카드와 같은 자리
            if (flash) flashT = 0.35f;
        }

        /// <summary>오른쪽 카드(쪽지 · 사진)의 높이 자리: 목표 칸 바로 아래로 내려 겹치지 않게(가로로 긴 화면은 칸이 낮아 사진이 목표 글을 덮었다, 2026-12-22)</summary>
        float SideCardY(float cardH)
        {
            float objBottom = -objectiveFrame.anchoredPosition.y + objectiveFrame.sizeDelta.y; // 화면 위에서 잰 거리
            return Mathf.Min(NoteY, root.rect.height * 0.5f - objBottom - 20f - cardH * 0.5f);
        }

        void UpdatePhotoCard(float dt)
        {
            if (photoGroup == null) return;
            flashT = Mathf.Max(0f, flashT - dt);
            flashImg.color = new Color(1f, 1f, 1f, flashT / 0.35f * 0.55f);
            var gmp = GameManager.Instance;
            if (photoAge < 0f || (gmp != null && gmp.Flow != GameManager.FlowState.Playing)) { photoGroup.alpha = 0f; return; } // 일시정지 조작표와 겹치지 않게
            photoAge += dt;
            if (photoAge >= PhotoStay) { photoAge = -1f; photoGroup.alpha = 0f; return; }
            float e = 1f - Mathf.Clamp01(photoAge / 0.3f); e = 1f - e * e * e;
            photoRt.anchoredPosition = new Vector2(NoteRestX + (1f - e) * (PhotoW + 60f), SideCardY(PhotoH));
            photoGroup.alpha = Mathf.Clamp01(photoAge / 0.1f) * Mathf.Clamp01((PhotoStay - photoAge) / NoteFade);
        }

        void BuildPhotoCard(Transform h)
        {
            Vector2 right = new Vector2(1f, 0.5f), top = new Vector2(0.5f, 1f), mid = new Vector2(0.5f, 0.5f);
            flashImg = Panel("Flash", h, mid, mid, Vector2.zero, new Vector2(4000f, 2400f), new Color(1f, 1f, 1f, 0f));
            var card = Panel("PhotoCard", h, right, right, new Vector2(NoteRestX, NoteY), new Vector2(PhotoW, PhotoH), new Color(0.9f, 0.9f, 0.87f, 1f));
            photoRt = card.rectTransform; photoRt.localRotation = Quaternion.Euler(0f, 0f, -1.6f);
            photoGroup = card.gameObject.AddComponent<CanvasGroup>(); photoGroup.alpha = 0f; photoGroup.blocksRaycasts = false; photoGroup.interactable = false;
            var rt = NewRect("Shot", card.transform, top, top, new Vector2(0f, -14f), new Vector2(PhotoW - 28f, 300f));
            photoImg = rt.gameObject.AddComponent<RawImage>(); photoImg.raycastTarget = false;
            photoCap = PaperLabel(card.transform, "", 21, new Color(0.14f, 0.13f, 0.12f), TextAnchor.MiddleCenter, 322f, 64f, FontStyle.Bold);
        }

        void UpdateNoteCard(float dt)
        {
            UpdatePhotoCard(dt);
            if (noteGroup == null) return;
            if (noteAge < 0f) { if (noteGroup.alpha != 0f) noteGroup.alpha = 0f; return; }
            noteAge += dt;
            float total = NoteSlide + NoteStay;
            if (noteAge >= total) { noteAge = -1f; noteGroup.alpha = 0f; return; }
            float e = Mathf.Clamp01(noteAge / NoteSlide);
            e = 1f - (1f - e) * (1f - e) * (1f - e); // 빠르게 들어와 사뿐히 멈춘다
            noteCardRt.anchoredPosition = new Vector2(NoteRestX + (1f - e) * (NoteW + 60f), SideCardY(NoteH * 0.8f));
            noteGroup.alpha = Mathf.Clamp01(noteAge / 0.1f) * Mathf.Clamp01((total - noteAge) / NoteFade);
        }

        // 종이 위 글자: 기본 Label의 검은 그림자는 크림색 바탕에서 지저분하니 끈다
        Text PaperLabel(Transform parent, string text, int size, Color color, TextAnchor align, float y, float h, FontStyle style = FontStyle.Normal)
        {
            var top = new Vector2(0.5f, 1f);
            var t = Label(parent, text, size, color, align, top, top, new Vector2(0f, -y), new Vector2(NoteW - 48f, h), style);
            var sh = t.GetComponent<Shadow>();
            if (sh != null) sh.enabled = false;
            return t;
        }

        void BuildNoteCard(Transform h)
        {
            Vector2 right = new Vector2(1f, 0.5f), top = new Vector2(0.5f, 1f), mid = new Vector2(0.5f, 0.5f);
            // 바깥 = 가장자리 어두운 테두리, 안쪽 = 크림색 종이
            var edge = Panel("NoteCard", h, right, right, new Vector2(NoteRestX, NoteY), new Vector2(NoteW, NoteH), new Color(0.42f, 0.33f, 0.2f, 1f));
            noteCardRt = edge.rectTransform;
            noteGroup = edge.gameObject.AddComponent<CanvasGroup>();
            noteGroup.alpha = 0f;
            noteGroup.blocksRaycasts = false;
            noteGroup.interactable = false;
            var paper = Panel("Paper", edge.transform, mid, mid, Vector2.zero, new Vector2(NoteW - 10f, NoteH - 10f), new Color(0.95f, 0.91f, 0.78f, 1f));
            Color ink = new Color(0.2f, 0.15f, 0.1f);

            notePlace = PaperLabel(paper.transform, "", 21, new Color(0.4f, 0.32f, 0.22f), TextAnchor.MiddleCenter, 9f, 32f, FontStyle.Bold);
            Panel("Rule1", paper.transform, top, top, new Vector2(0f, -44f), new Vector2(NoteW - 56f, 2f), new Color(0.4f, 0.32f, 0.22f, 0.35f));
            noteBody = PaperLabel(paper.transform, "", 23, ink, TextAnchor.UpperLeft, 54f, 108f); // 2026-12-21 재검사: 카드를 0.8배로 줄인 뒤 글이 작았다(1080 환산 14.4) → 키움
            noteBig = PaperLabel(paper.transform, "", 64, ink, TextAnchor.MiddleCenter, 168f, 84f, FontStyle.Bold);
            Panel("Rule2", paper.transform, top, top, new Vector2(0f, -266f), new Vector2(NoteW - 56f, 2f), new Color(0.4f, 0.32f, 0.22f, 0.35f));
            noteCount = PaperLabel(paper.transform, "", 25, new Color(0.4f, 0.32f, 0.22f), TextAnchor.MiddleCenter, 272f, 34f, FontStyle.Bold);
            for (int c = 0; c < 4; c++)
            {
                var box = Panel("Slot" + c, paper.transform, top, top, new Vector2(-126f + c * 84f, -314f), new Vector2(76f, 56f), new Color(0.16f, 0.13f, 0.1f, 0.35f));
                noteBoxes[c] = box;
                var bt = Label(box.transform, "?", 28, Color.white, TextAnchor.MiddleCenter, mid, mid, Vector2.zero, new Vector2(76f, 56f), FontStyle.Bold);
                var sh = bt.GetComponent<Shadow>();
                if (sh != null) sh.enabled = false;
                noteBoxTexts[c] = bt;
            }
            // 위쪽 반투명 테이프 조각(종이 밖으로 살짝 나온다)
            var tape = Panel("Tape", edge.transform, top, mid, new Vector2(0f, 2f), new Vector2(120f, 30f), new Color(0.92f, 0.9f, 0.7f, 0.55f));
            tape.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -2.5f);
        }

        void Awake()
        {
            Instance = this;
            GuardDirector.Radio += OnRadio;
            GameManager.PlayBegan += OnPlayBegan;
            BuildCanvas();
        }

        void OnDestroy()
        {
            GuardDirector.Radio -= OnRadio;
            GameManager.PlayBegan -= OnPlayBegan;
            if (Instance == this) Instance = null;
            if (mapTex != null) Destroy(mapTex);
        }

        void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (tools == null && player != null) tools = player.GetComponent<PlayerTools>();
            BuildMapTexture();
            minimap.texture = mapTex;
            foreach (var ri in briefingScreen.GetComponentsInChildren<RawImage>(true)) ri.texture = mapTex;
            RefreshSettingsControls();
        }

        // ================= 공용 =================

        /// <summary>이야기 카드(금고 반전 등)를 위 가운데에 띄운다</summary>
        /// <param name="photo">기록 카드 그림을 보일지(프롤로그처럼 그림이 없는 카드는 false — 글 폭이 넓어진다)</param>
        public void ShowStoryCard(string title, string body, float seconds, bool photo = true)
        {
            if (storyPhoto != null) storyPhoto.SetActive(photo);
            storyBody.rectTransform.sizeDelta = new Vector2(photo ? 660f : 860f, 240f);
            storyTitle.text = title;
            storyBody.fontSize = photo ? 26 : 30;
            storyBody.text = body;
            float bodyH = Mathf.Ceil(storyBody.preferredHeight); // 카드 높이를 글 길이에 맞춘다
            storyBody.rectTransform.sizeDelta = new Vector2(storyBody.rectTransform.sizeDelta.x, bodyH);
            storyRt.sizeDelta = new Vector2(940f, Mathf.Max(photo ? 330f : 200f, bodyH + 114f));
            storyTimer = seconds;
        }

        public void ShowTutorial(string text, float seconds)
        {
            tutorialText.text = text;
            // 2026-12-21: 글자를 22px로 키운 만큼 글 길이에 맞춰 상자 높이를 늘린다(왼쪽 위에 붙어 있어 아래로만 자란다)
            tutorialText.rectTransform.sizeDelta = new Vector2(670f, 60f);
            float th = Mathf.Max(60f, Mathf.Ceil(tutorialText.preferredHeight) + 30f); // 2027-01-01 「아랫줄이 잘림」: 위아래 여백 7 → 15
            tutorialText.rectTransform.sizeDelta = new Vector2(670f, th);
            tutorialRt.sizeDelta = new Vector2(700f, th + 6f);
            tutAccentRt.sizeDelta = new Vector2(6f, th + 6f);
            tutorialTimer = seconds;
        }

        string radioSpeaker;
        /// <summary>자막 첫머리 「&lt;color=..&gt;이름&lt;/color&gt;」의 이름(무전 · 주인공 대사 등 다른 꼴이면 null)</summary>
        static string SpeakerOf(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith("<color=")) return null;
            int a = text.IndexOf('>'), b = text.IndexOf("</color>");
            return a > 0 && b > a ? text.Substring(a + 1, b - a - 1) : null;
        }
        /// <summary>그 이름의 경비가 모두 쓰러졌나(죽음 · 기절). 같은 이름의 깨어 있는 경비가 있으면 false</summary>
        static bool SpeakerDown(string who)
        {
            if (string.IsNullOrEmpty(who)) return false;
            bool any = false;
            foreach (var g in GuardAI.All)
            {
                if (g == null) continue;
                string cs = string.IsNullOrEmpty(g.callSign) ? g.name : g.callSign;
                if (cs != who) continue;
                if (!g.IsKnockedOut) return false;
                any = true;
            }
            return any;
        }

        void OnRadio(string text, float seconds)
        {
            radioQueue.Enqueue(new KeyValuePair<string, float>(text, seconds));
        }

        // ================= 갱신 =================

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            var flow = gm.Flow;
            bool showSettings = settingsOpen && (flow == GameManager.FlowState.Title || flow == GameManager.FlowState.Paused);
            if (!showSettings) settingsOpen = false;
            SetActive(titleScreen, flow == GameManager.FlowState.Title && !showSettings);
            if (flow != GameManager.FlowState.Title || (Input.GetKeyDown(KeyCode.Escape) && nightSelectOpen)) nightSelectOpen = false;
            SetActive(nightSelect, nightSelectOpen && flow == GameManager.FlowState.Title);
            if (flow == GameManager.FlowState.Title) hintPlayed = 0f; // 새로 잡은 사람에게는 조작 안내를 다시 보여 준다
            if (flow == GameManager.FlowState.Briefing) UpdateBriefingNight();
            SetActive(briefingScreen, flow == GameManager.FlowState.Briefing);
            SetActive(pauseScreen, flow == GameManager.FlowState.Paused && !showSettings);
            SetActive(settingsScreen, showSettings);
            SetActive(resultScreen, flow == GameManager.FlowState.Result);
            if (flow != GameManager.FlowState.Playing && flow != GameManager.FlowState.Paused) StealthSkills.GoalGlowAt = null;
            // 결말 장면(Story/EndingCinematics.cs) 중에는 HUD를 걷는다 — 장면이 자막 · 검은 띠를 직접 그린다. 밤 제목이 떠 있는 동안도 걷는다(왼쪽 아래 안내와 겹친다)
            SetActive(hud, (flow == GameManager.FlowState.Playing || flow == GameManager.FlowState.Paused) && !EndingCinematics.Playing && !StoryDirector.IntroPlaying && !Chapters.TitleCard.Showing);

            float udt = Time.unscaledDeltaTime;
            UpdateRadio(udt, flow == GameManager.FlowState.Paused);
            if (flow == GameManager.FlowState.Playing || flow == GameManager.FlowState.Paused) UpdateHud(gm, udt);
            // 2026-12-27 Fable 9차 1번 「추락 중 일시정지의 체크포인트에서 재시작이 꺼져 있음」: 저장한 곳이 없으면 꺼졌다 → 늘 누를 수 있게, 없으면 그 밤 시작에서(실패 화면과 같은 규칙)
            if (flow == GameManager.FlowState.Paused && pauseCheckpoint != null)
            {
                pauseCheckpoint.interactable = true;
                var pt = pauseCheckpoint.GetComponentInChildren<Text>();
                if (pt != null) pt.text = CheckpointData.Has ? "체크포인트에서 재시작" : "밤 시작에서 재시작";
            }
            if (flow == GameManager.FlowState.Result) UpdateResult(gm);
            if (showSettings) UpdateSettingsLabels();
            UpdatePuzzles(flow);
            bool menuFlow = flow == GameManager.FlowState.Title || flow == GameManager.FlowState.Paused;
            if (!menuFlow) { galleryOpen = false; creditsOpen = false; }
            if (galleryOpen || creditsOpen) { SetActive(titleScreen, false); SetActive(pauseScreen, false); }
            SetActive(makingOfScreen, galleryOpen);
            SetActive(creditsScreen, creditsOpen);
            if (galleryOpen) UpdateMakingOf();
            else if (gallery != null && gallery.Current >= 0) { gallery.Hide(); }
        }

        static void SetActive(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        // 2026-12-22 결말 선택 창이 뜨면 시작 설명 상자 · 알림 · 무전/기록 자막 · 쪽지/사진 카드 · 도움말 · 행동 안내 · 왼쪽 아래 상태 줄을 숨긴다(창 제목과 겹쳤다).
        // 다른 곳의 갱신(UpdateRadio 등)은 그대로 두고, 그 뒤(LateUpdate)에 덮어 가리기만 한다. 창이 닫히면 상태 줄만 되살리고 나머지는 원래 갱신이 다시 채운다
        bool choiceHid;
        void LateUpdate()
        {
            var gm = GameManager.Instance;
            bool ch = gm != null && gm.ChoiceOpen && gm.Flow == GameManager.FlowState.Playing;
            if (ch)
            {
                storyTimer = 0f;
                foreach (var g in new[] { storyGroup, bannerGroup, radioGroup, noteGroup, photoGroup, tutorialGroup, missionGroup }) if (g != null) g.alpha = 0f;
                if (promptText != null) promptText.text = "";
                if (statusFrameRt != null) statusFrameRt.gameObject.SetActive(false);
                if (hpFrame != null) hpFrame.SetActive(false);
                choiceHid = true;
            }
            else if (choiceHid)
            {
                choiceHid = false;
                if (statusFrameRt != null) statusFrameRt.gameObject.SetActive(true);
            }
        }

        const float CineRadioMaxW = 1160f, CineRadioLeft = 740f, PuzzleRight = 560f;
        float radioWantW = 1300f;
        Vector3 prevPlayerPos; bool havePrevPos; float realSpeed;
        void UpdateRadio(float dt, bool paused = false)
        {
            // 2026-12-14 게임 사진: 일시정지 메뉴 아래쪽에 무전 자막이 비쳐 「P / Esc : 계속」과 겹쳤다 → 일시정지 중엔 숨기고 남은 시간도 멈춘다
            if (paused) { radioGroup.alpha = 0f; return; }
            // 2026-12-27 Fable 9차 7·8번 「암살 연출 중 자막 상자가 손을 덮음」: 연출 중에는 화면 아래 10%(바닥 위 12, 높이 92 → 위끝 104 / 1080) · 왼쪽 아래 상태 칸 오른쪽으로
            {
                bool cine = tools != null && tools.InTakedown;
                // 2026-12-27 1차 실행판 확인 3/8_1 「긴 자막이 상자 양 끝에 걸림」: 연출 중 줄인 상자 폭(1160)이 연출이 끝난 뒤에도 남아 한 줄 글(약 1170)이 상자 밖으로 나갔다
                // → 줄마다 잰 폭(radioWantW)을 두고, 연출 중에만 줄이고 끝나면 되돌린다
                float w = cine ? Mathf.Min(radioWantW, CineRadioMaxW) : radioWantW;
                if (Mathf.Abs(radioRt.sizeDelta.x - w) > 0.5f) radioRt.sizeDelta = new Vector2(w, radioRt.sizeDelta.y);
                // 2026-12-27 1차 실행판 확인 3/11_4 「키패드 창이 자막 첫 글자를 가림」: 퍼즐 창(왼쪽 40~560)이 떠 있으면 자막 상자 왼끝을 창 오른쪽(580)으로 민다
                float puzzleX = PuzzleOpen ? Mathf.Max(0f, PuzzleRight + 20f + w * 0.5f - root.rect.width * 0.5f) : 0f;
                radioRt.anchoredPosition = cine ? new Vector2(Mathf.Max(0f, CineRadioLeft + w * 0.5f - root.rect.width * 0.5f), 12f) : new Vector2(puzzleX, 158f);
                radioText.rectTransform.sizeDelta = new Vector2(cine ? w - 60f : 1240f, radioText.rectTransform.sizeDelta.y);
            }
            // 2026-12-25 Fable 3차 버그 「죽은 경비의 잡담 자막이 암살 직후 나옴」: 말하는 경비가 쓰러지면 그 줄을 바로 거두고, 대기 줄에서도 뺀다
            bool alerted = GuardAI.AnyAlerted; // 2026-12-26 Fable 4차 9번: 경보 중에는 평상시 혼잣말 · 잡담 자막을 끊는다(대기 줄에서도 뺀다)
            if (radioTimer > 0.4f && (SpeakerDown(radioSpeaker) || (alerted && StoryDirector.IsIdleLine(radioText.text)))) radioTimer = 0.4f;
            if (radioTimer > 0f)
            {
                radioTimer -= dt;
                radioGroup.alpha = Mathf.Clamp01(radioTimer / 0.4f);
                return;
            }
            radioGroup.alpha = 0f;
            while (radioQueue.Count > 0 && (SpeakerDown(SpeakerOf(radioQueue.Peek().Key)) || (alerted && StoryDirector.IsIdleLine(radioQueue.Peek().Key)))) radioQueue.Dequeue();
            if (radioQueue.Count == 0) return;
            var m = radioQueue.Dequeue();
            radioSpeaker = SpeakerOf(m.Key);
            radioText.text = m.Key;
            radioWantW = Mathf.Clamp(radioText.preferredWidth + 110f, 420f, 1300f);
            radioRt.sizeDelta = new Vector2(radioWantW, radioRt.sizeDelta.y); // 짧은 대사에 빈 띠가 넓게 깔리지 않게
            radioTimer = m.Value;
            radioGroup.alpha = 1f;
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.radioBeep, 0.45f);
        }

        Image[] spotEdges;
        const float SpotEdgeWidth = 14f;
        /// <summary>시험 기록용: 테두리 경고가 켜져 있는가</summary>
        public bool SpotEdgeOn => spotEdges != null && spotEdges[0] != null && spotEdges[0].gameObject.activeSelf;
        void UpdateSpotEdges()
        {
            if (spotEdges == null) return;
            bool on = false;
            foreach (var g in GuardAI.All) if (g != null && g.SpotWarning && g.CanSeePlayer) { on = true; break; }
            // 2027-01-01 「경보 · 전투 중에도 화면 테두리 붉은 띠가 켜져 있음」: 「곧 들킨다」 경고라 이미 들킨 뒤에는 끈다
            if (on && ((PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat) || GuardAI.AnyAlerted)) on = false;
            float a = on ? 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 18f) : 0f;
            foreach (var e in spotEdges)
            {
                if (e == null) continue;
                SetActive(e.gameObject, on);
                if (on) e.color = new Color(1f, 0.16f, 0.1f, a);
            }
        }

        void UpdateHud(GameManager gm, float dt)
        {
            UpdateSpotEdges();
            // 탐지 게이지
            float maxSusp = 0f;
            GuardState worst = GuardState.Patrol;
            foreach (var g in GuardAI.All)
            {
                if (g.IsKnockedOut) continue;
                maxSusp = Mathf.Max(maxSusp, g.Suspicion);
                if (Severity(g.State) > Severity(worst)) worst = g.State;
            }
            gaugeFillRect.sizeDelta = new Vector2(GaugeWidth * Mathf.Clamp01(maxSusp), gaugeFillRect.sizeDelta.y);
            gaugeFill.color = maxSusp < 0.01f ? GuardAI.ColorFor(GuardState.Patrol) : GuardAI.ColorFor(worst == GuardState.Patrol ? GuardState.Suspicious : worst);
            string alarm = GuardDirector.Instance != null && GuardDirector.Instance.AlarmActive ? "  <color=#FF5040>경보 발령</color>" : "";
            gaugeLabel.text = $"탐지 {Mathf.RoundToInt(maxSusp * 100f)}%   ·   {StateName(worst)}{alarm}";

            string frag = "";
            if (PuzzleState.NotesRead.Count > 0 && !gm.HasData && Chapters.ChapterRunner.IsFinal) // 8차 8번: 조각은 마지막 밤 키패드에만 쓴다
            {
                frag = "\n<size=24>코드 조각 ";
                for (int c = 0; c < 4; c++)
                    frag += $" <color=#{PuzzleState.ColorHex[c]}>{PuzzleState.Icons[c]}{(PuzzleState.NotesRead.Contains(c) ? PuzzleState.DigitOf(c).ToString() : "?")}</color>";
                frag += "</size>";
            }
            // 2026-12-28 A묶음 3번 (275_2): 키패드를 한 번 열어 본 뒤에는 아직 안 읽은 조각 자리와 거리를 적는다(고스트 비전으로도 빛난다 — StealthSkills)
            if (KeypadPanel.SeenThisRun && !gm.HasData && Chapters.ChapterRunner.IsFinal && player != null && PuzzleState.NotesRead.Count < 4)
            {
                string left = "";
                foreach (var pi in PuzzleInteractable.All)
                {
                    if (!(pi is CodeNote cn) || cn.IsRead || !cn.Available) continue;
                    Vector3 dd = cn.transform.position - player.transform.position; dd.y = 0f;
                    left += (left.Length > 0 ? " · " : "") + $"<color=#{PuzzleState.ColorHex[cn.color]}>◇ {cn.place} {dd.magnitude:0}m</color>";
                }
                if (left.Length > 0) frag += (frag.Length > 0 ? "" : "\n") + "\n<size=22>남은 조각: " + left + "  <color=#A0A0A0>(Q 고스트 비전으로 빛남)</color></size>";
            }
            // 2026-12-22: 「현재 목표」 머리글을 빼고, 문구 앞의 「목표: · 복귀: · 탈출:」만 색으로 띄운다(글 수 줄이기)
            string goal = gm.CurrentObjective;
            int colon = goal.IndexOf(": ");
            string obj = colon > 0 && colon < 5 ? "<color=#59D9FF><b>" + goal.Substring(0, colon) + "</b></color>  " + goal.Substring(colon + 2) : goal;
            // 2026-12-25: 할 일 아래 줄에 어디로(방위 · 거리). 문을 거쳐야 하면 그 문부터
            if (player != null && gm.CurrentResult == GameManager.Result.Playing)
            {
                guide = ObjectiveMarker.Resolve(gm, player.transform.position, goalPosition, extractPosition);
                // 2026-12-26 Fable 4차 6번 「기록판 4~10m에서 방위 문구가 5번 바뀌며 컨테이너를 한 바퀴 돎」: 최종 목표가 GoalCloseRange 안이면
                // 길 모퉁이 대신 목표 자리 그대로 가리키고, 방위 문구를 끄고, 목표를 고스트 비전 빛으로 강조한다(StealthSkills.GoalGlowAt)
                GoalClose = !guide.viaDoor && guide.distance < GoalCloseRange;
                if (!GoalClose) FollowPath(player.transform.position); // 2026-12-25 Fable 9번: 곧은 줄 대신 길을 따라 다음 모퉁이
                StealthSkills.GoalGlowAt = GoalClose && !gm.HasData && gm.Phase != GameManager.MissionPhase.Extract ? guide.point : (Vector3?)null;
                obj += "\n<size=25><color=#A8F0C8>▸ " + (GoalClose ? $"{guide.where} · 바로 근처 {guide.distance:0}m (빛나는 곳)" : guide.Line(player.transform.position)) + "</color></size>";
            }
            else StealthSkills.GoalGlowAt = null;
            obj += frag;
            UpdateMissionCard(gm, dt);
            bool missionUp = missionWait >= 0f || missionAge >= 0f; // 작전 카드가 먼저, 이야기 카드 · 도움말은 그 뒤
            if (objectiveText.text != obj)
            {
                objectiveText.text = obj;
            }
            // 화면 배율이 바뀌면(시작 첫 프레임 · 창 크기 바꾸기) 줄 수가 달라진다 → 글이 그대로여도 높이를 다시 맞춘다(2026-12-22)
            float need = Mathf.Ceil(objectiveText.preferredHeight) + 36f; // 2026-12-22: 글자를 키운 뒤 마지막 줄(코드 조각 ★)이 칸 밖으로 나가 여유 12 더
            if (Mathf.Abs(objectiveText.rectTransform.sizeDelta.y - need) > 0.5f)
            {
                objectiveText.rectTransform.sizeDelta = new Vector2(objectiveText.rectTransform.sizeDelta.x, need);
                objectiveFrame.sizeDelta = new Vector2(objectiveFrame.sizeDelta.x, Mathf.Max(ObjectiveMinHeight, need));
            }

            if (player != null)
            {
                // 2026-12-25 Fable 2차 버그: 암살 중 「달리기」, Shift인데 「걷기」로 보이던 것 → 암살 중이면 「암살」, Shift + 이동이면 가속 중에도 「달리기」, 끌기 · 막기로 못 달리면 그 까닭
                bool killing = tools != null && tools.InTakedown;
                // 2026-12-25 Fable 3차 버그 「끌 때 · 싸울 때 상태가 앉기」: 끄는 중이면 「끌기」, 전투 중이면 「전투」
                bool dragging = tools != null && tools.Dragging != null, fighting = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat;
                // 2026-12-27 1차 실행판 확인 1/35_3 「벽에 막혀 서 있는데 「달리기」」: 상태 글자가 바라는 속도(planarVel)만 봤다 → 실제로 움직인 수평 속도(0.25초 고르기)가 0.5m/s 아래면 「정지」
                {
                    Vector3 pp = player.transform.position; float sdt = Mathf.Max(dt, 1e-4f);
                    float v = havePrevPos ? new Vector2(pp.x - prevPlayerPos.x, pp.z - prevPlayerPos.z).magnitude / sdt : 0f;
                    if (dt > 0f) { realSpeed = Mathf.Lerp(realSpeed, Mathf.Min(v, 20f), 1f - Mathf.Exp(-dt / 0.25f)); prevPlayerPos = pp; havePrevPos = true; }
                }
                bool stuck = realSpeed < 0.5f;
                string stance = killing ? "<color=#FF7060>암살</color>"
                    : dragging ? "<color=#FFD24D>끌기</color>"
                    : fighting ? "<color=#FF7060>전투</color>"
                    : player.IsCrouching ? (player.IsMoving ? "<color=#9FE0A0>앉아 걷기</color>" : "<color=#9FE0A0>앉기</color>")
                    : stuck ? "정지"
                    : player.IsRunning || (player.RunHeld && !player.BlockRun) ? "달리기"
                    : player.RunHeld && player.BlockRun ? "걷기 <size=80%>(끄는 중 · 막는 중엔 못 달림)</size>"
                    : (player.IsMoving ? "걷기" : "정지");
                float b = player.Brightness;
                string light = b < 0.55f ? "<color=#7FA7FF>어두움</color>" : (b < 0.9f ? "보통" : "<color=#FFE070>밝음</color>");
                // 2026-12-22: 「자세 · 시간」 글은 뺐다(자세는 몸으로 보이고, 시간은 결과 화면에 나온다)
                statusText.text = $"<b>{stance}</b>   ·   소음 <b>{player.CurrentNoiseRadius:0}m</b>   ·   노출 <b>{light}</b>";
            }
            if (tools != null)
            {
                int n = tools.Throwables;
                string kind = n > 0 ? ThrowablePickup.KindName(tools.NextKind) : "-";
                throwText.text = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat
                    ? "<color=#9FC>좌클릭</color> 베기(기절) · <color=#9FC>우클릭</color> 막기 · <color=#9FC>Space</color> 구르기 · <color=#9FC>E</color> 숨통 끊기(죽임)"
                    : !PlayerTools.ThrowingEnabled
                    ? "<color=#9FC>Z</color> 휘파람 · <color=#9FC>E</color> 등 뒤 암살 · <color=#9FC>F</color> 끌기 · <color=#9FC>Q</color> 고스트 비전"// 가운데에 [E] 안내가 뜨면 E 설명은 하나만
                    : n > 0
                    ? $"던질 물건 <b>{n}/{tools.maxThrowables}</b> ({kind})   <color=#9FC>우클릭 조준 · 좌클릭 던지기 · G</color>"
                    : $"던질 물건 <b>0/{tools.maxThrowables}</b>   <color=#889>바닥의 병·캔을 주울 수 있다</color>";
                UpdateHintRow(gm, n, dt);
                if (parkour == null) parkour = tools.GetComponent<ParkourController>();
                // 이야기 카드(기록 공개 등)가 떠 있는 동안은 행동 안내를 숨겨 카드·첫마디 자막과 겹치지 않게 한다(2026-12-11). 쪽지 카드가 떠 있는 동안은 그 쪽지의 「살펴보기」만 숨긴다(카드가 그 글을 반쯤 덮었다)
                promptText.text = (storyTimer > 0.3f && !missionUp) || (noteAge >= 0f && tools.Prompt != null && tools.Prompt.EndsWith(notePlace.text + " 살펴보기")) ? "" : tools.Prompt ?? (parkour != null ? parkour.Prompt : null) ?? "";
                // 2027-01-01: 연습 중에는 「[F] 내려놓기」가 연습 창 · 목표 표시와 겹쳤다 → 화면 가운데 오른쪽 빈 곳으로
                promptText.rectTransform.anchoredPosition = TutorialStage.Active ? new Vector2(520f, -640f) : new Vector2(0f, -196f);
            }

            var pc = PlayerCombat.Instance;
            // 2026-12-22 평가 "경보로 총을 맞는데 체력이 안 보인다": 가득이 아니거나 싸우는 중, 또는 경비가 총을 뽑아 겨누는 동안(첫 발 전)에도 작게 보인다
            bool gunOnMe = false;
            foreach (var gg in GuardAI.All)
            {
                if (gg == null || gg.IsKnockedOut) continue;
                var gpist = gg.GetComponent<GuardPistol>();
                if (gpist != null && gpist.Draw >= 0.5f) { gunOnMe = true; break; }
            }
            SetActive(hpFrame, TestShowHealth || (pc != null && (pc.InCombat || gunOnMe || pc.Health01 < 0.999f)));
            if (hpFrame != null) ((RectTransform)hpFrame.transform).anchoredPosition = new Vector2(16f, 16f + statusFrameRt.sizeDelta.y + 2f); // 상태 칸 바로 위(칸 높이가 줄면 같이 내려온다)
            if (pc != null)
            {
                hpFill.rectTransform.sizeDelta = new Vector2(HpBarWidth * pc.Health01, hpFill.rectTransform.sizeDelta.y);
                hpFill.color = Color.Lerp(HpDanger, HpIvory, Mathf.InverseLerp(0.25f, 0.4f, pc.Health01));
                hpLabel.text = !pc.InCombat && gunOnMe ? "<color=#D9776A>총구</color>" : pc.InCombat ? (pc.BlockBroken ? "<color=#D9776A>깨짐</color>" : pc.Blocking ? "<color=#AFC3D2>막기</color>" : "<color=#D9776A>전투</color>") : "체력";
                if (hpNote != null)
                {
                    float cap = Mathf.Min(CombatSettings.Current.playerHealth, CombatSettings.Current.regenMax);
                    bool capped = !pc.InCombat && pc.Health < CombatSettings.Current.playerHealth - 0.5f && pc.Health >= cap - 0.5f;
                    string note = capped ? $"쉬어도 {cap / CombatSettings.Current.playerHealth * 100f:0}%까지" : "";
                    if (hpNote.text != note) hpNote.text = note;
                }
                bool showBlock = pc.InCombat && (pc.Blocking || pc.BlockBroken || pc.BlockStamina01 < 0.999f);
                if (blockFill != null)
                {
                    blockFill.gameObject.SetActive(showBlock); blockBack.gameObject.SetActive(showBlock);
                    float bs = pc.BlockBroken ? 0f : pc.BlockStamina01;
                    blockFill.rectTransform.sizeDelta = new Vector2(HpBarWidth * bs, 3f);
                    blockFill.color = bs < 0.35f ? HpDanger : HpGuard;
                }
                if (dodgeFill != null)
                {
                    bool showDodge = pc.InCombat && pc.DodgeStamina01 < 0.999f;
                    dodgeFill.gameObject.SetActive(showDodge); dodgeBack.gameObject.SetActive(showDodge);
                    float ds = pc.DodgeStamina01;
                    dodgeFill.rectTransform.sizeDelta = new Vector2(HpBarWidth * ds, 2f);
                    dodgeFill.color = ds < CombatSettings.Current.dodgeStaminaCost - 0.001f ? HpDanger : HpDodge;
                }
            }

            UpdateFinisherBar();
            UpdateBehindWarn();
            UpdateHurtDir();

            string banner = gm.Banner;
            bannerGroup.alpha = string.IsNullOrEmpty(banner) ? 0f : Mathf.Clamp01(gm.BannerTimer / 0.15f);
            if (!string.IsNullOrEmpty(banner) && bannerText.text != banner)
            {
                bannerText.text = banner;
                bannerText.rectTransform.sizeDelta = new Vector2(BannerMaxWidth - 60f, 90f);
                bannerRt.sizeDelta = new Vector2(Mathf.Clamp(bannerText.preferredWidth + 90f, 320f, BannerMaxWidth), Mathf.Max(54f, Mathf.Ceil(bannerText.preferredHeight) + 14f));
                // 2026-12-22: 긴 알림(「기록 회수! … 탈출하라」)이 두 줄로 꺾여 아래 상자에 붙었다 → 한 줄이 되게 넓히되 오른쪽 끝은 지도 칸(왼쪽끝 x=1542) 앞에서 멈춘다(넓을수록 왼쪽으로 민다)
                bannerRt.anchoredPosition = new Vector2(-Mathf.Max(0f, (bannerRt.sizeDelta.x - 1140f) * 0.5f), bannerRt.anchoredPosition.y);
            }
            // 2027-01-01 감독(재미 검수 사진 10_2): 연습 3단계 창 뒤로 「발각! …」 띠 글자가 비침 → 연습 창(위 92px, 높이 210)이 떠 있는 동안 띠를 창 아래로 내린다
            bannerRt.anchoredPosition = new Vector2(bannerRt.anchoredPosition.x, TutorialStage.Active ? -(TutorialStage.PanelBottom + 14f) : -94f);

            if (storyTimer > 0f && !missionUp) storyTimer -= dt;
            storyGroup.alpha = missionUp ? 0f : Mathf.Clamp01(storyTimer / 0.8f);
            storyRt.anchoredPosition = new Vector2(16f, -TopUnderBanner(storyRt.sizeDelta.x));
            // 9차 8번: 이야기 카드 · 할 일 카드를 왼쪽 위로 옮겼으니, 같은 자리의 도움말 상자는 카드가 떠 있는 동안 그 아래로 비킨다
            {
                float leftTop = -156f;
                if (storyGroup.alpha > 0.05f) leftTop = Mathf.Min(leftTop, storyRt.anchoredPosition.y - storyRt.sizeDelta.y - 10f);
                else if (missionGroup.alpha > 0.05f) leftTop = Mathf.Min(leftTop, missionRt.anchoredPosition.y - missionRt.sizeDelta.y * 0.5f * missionRt.localScale.y - 10f);
                tutorialRt.anchoredPosition = new Vector2(16f, leftTop);
            }
            SetActive(choiceWin, gm.ChoiceOpen);
            if (gm.ChoiceOpen)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) gm.ChooseEnding(1);
                else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) gm.ChooseEnding(2);
            }

            // 2026-12-11: 이야기 카드(프롤로그 등)가 떠 있는 동안은 도움말을 미룬다 — 카드 왼쪽 아래와 겹쳤다. 시간도 멈춰 카드가 걷히면 온전히 보인다
            bool cardUp = storyTimer > 0.3f || missionUp;
            if (tutorialTimer > 0f && !cardUp) tutorialTimer -= dt;
            if (PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat) tutorialTimer = 0f; // 전투 중엔 잠입 도움말을 바로 걷는다(옅어지며 남은 상자가 글자 · 배경과 겹쳐 보였다)
            if (Chapters.ChapterObjective.AnyBusy) cardUp = true; // 기록판 · 열쇠함을 들여다보는 동안
            tutorialGroup.alpha = cardUp ? 0f : Mathf.Clamp01(tutorialTimer / 0.5f);

            UpdateNoteCard(dt);
            UpdateSeen(dt);
            UpdateMinimap(gm);
            UpdateIndicators();
            UpdateGoalMarker(gm);
        }

        // ---------------- 목표 표시 · 작전 카드(2026-12-25) ----------------
        ObjectiveMarker.Info guide;

        // ---------------- 2026-12-25 Fable 블라인드 평가 9번 「목표 표시 길 안내: 직선 대신 다음 모퉁이를 차례로(NavMesh 경로)」 ----------------
        // ObjectiveMarker가 고른 목표(문 또는 목표)까지 길찾기 경로를 구해, 화면 표시 · 방위 줄은 1.5m보다 먼 첫 모퉁이를, 거리는 경로 길이를 쓴다
        UnityEngine.AI.NavMeshPath goalPath;
        float pathTimer; Vector3 pathFor, pathCorner; float pathLen = -1f; bool pathOk;
        /// <summary>시험 기록용: 지금 가리키는 모퉁이와 목표, 경로 모퉁이 수</summary>
        public string PathDebug { get; private set; } = "";

        /// <summary>최종 목표가 이 거리(m) 안이면 방위 문구 없이 목표를 바로 가리킨다(Fable 4차 6번)</summary>
        const float GoalCloseRange = 10f;
        /// <summary>시험 기록용: 지금 「바로 근처」 안내인가</summary>
        [System.NonSerialized] public bool GoalClose;
        void FollowPath(Vector3 from)
        {
            if (goalPath == null) goalPath = new UnityEngine.AI.NavMeshPath();
            Vector3 goal = guide.point;
            pathTimer -= Time.unscaledDeltaTime;
            bool passed = pathOk && new Vector2(pathCorner.x - from.x, pathCorner.z - from.z).magnitude < 1.5f;
            if (pathTimer <= 0f || passed || (goal - pathFor).sqrMagnitude > 0.25f)
            {
                pathTimer = 0.3f; pathFor = goal; pathOk = false;
                if (UnityEngine.AI.NavMesh.SamplePosition(from, out var a, 2f, UnityEngine.AI.NavMesh.AllAreas) &&
                    UnityEngine.AI.NavMesh.SamplePosition(goal, out var b, 3f, UnityEngine.AI.NavMesh.AllAreas) &&
                    UnityEngine.AI.NavMesh.CalculatePath(a.position, b.position, UnityEngine.AI.NavMesh.AllAreas, goalPath) &&
                    goalPath.status != UnityEngine.AI.NavMeshPathStatus.PathInvalid && goalPath.corners.Length >= 2)
                {
                    var c = goalPath.corners;
                    pathLen = 0f; for (int i = 1; i < c.Length; i++) pathLen += Vector3.Distance(c[i - 1], c[i]);
                    int k = 1;
                    while (k < c.Length - 1 && new Vector2(c[k].x - from.x, c[k].z - from.z).magnitude < 1.5f) k++;
                    pathCorner = k < c.Length - 1 ? c[k] : goal; // 마지막 모퉁이 = 목표 자리 그대로(문 높이 · 자리를 ObjectiveMarker 값으로)
                    pathOk = goalPath.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
                    PathDebug = System.FormattableString.Invariant($"모퉁이 {c.Length - 2}개, 다음 ({pathCorner.x:0.0},{pathCorner.z:0.0}), 목표 ({goal.x:0.0},{goal.z:0.0}), 경로 {pathLen:0.0}m, 곧은 거리 {guide.distance:0.0}m, 완전 {pathOk}");
                }
                else PathDebug = "경로 없음";
            }
            if (!pathOk) return;
            guide.aim = pathCorner; // 2026-12-28 A묶음 4번: 화면 표시만 길 모퉁이로. 글(방위 · 이름 · 거리)은 guide.point(문 · 목표) 그대로
            // 2026-12-27 1차 실행판 확인 1/39_3 · 1/43_1 「출입문이 바로 옆(수평 2.3m)인데 6~7m」: 거리를 길찾기 경로 길이(높낮이 · 돌아가는 길 포함)와 견줘 큰 값으로 썼다
            // → 화면 거리는 목표(문)까지 수평 곧은 거리 그대로(ObjectiveMarker.Flat). 경로 길이는 PathDebug에만 남긴다
        }
        RectTransform goalMarkerRt, goalArrowRt, missionRt;
        CanvasGroup goalMarkerGroup, missionGroup;
        Text goalDiamond, goalLabel, missionBody;
        static readonly Color GoalColor = new Color(0.3f, 1f, 0.55f);
        const float GoalNear = 6f, MissionStay = 3.6f, MissionShrink = 0.45f, MissionW = 780f;
        float missionWait = -1f, missionAge = -1f;

        void OnPlayBegan() { missionWait = 0f; missionAge = -1f; }

        void BuildGoalGuide(Transform h)
        {
            var mid = new Vector2(0.5f, 0.5f);
            goalMarkerRt = NewRect("GoalMarker", h, mid, mid, Vector2.zero, new Vector2(30f, 30f));
            goalMarkerRt.SetAsFirstSibling(); // HUD 칸 · 자막보다 뒤에 그린다
            goalMarkerGroup = goalMarkerRt.gameObject.AddComponent<CanvasGroup>();
            goalMarkerGroup.alpha = 0f;
            goalDiamond = Label(goalMarkerRt, "◆", 28, GoalColor, TextAnchor.MiddleCenter, mid, mid, Vector2.zero, new Vector2(36f, 36f));
            goalArrowRt = Label(goalMarkerRt, "▲", 20, GoalColor, TextAnchor.MiddleCenter, mid, mid, Vector2.zero, new Vector2(26f, 26f)).rectTransform;
            goalLabel = Label(goalMarkerRt, "", 24, new Color(0.85f, 1f, 0.9f), TextAnchor.MiddleCenter, mid, mid, new Vector2(0f, -28f), new Vector2(360f, 30f), FontStyle.Bold);

            var top = new Vector2(0.5f, 1f);
            var card = Panel("MissionCard", h, top, mid, new Vector2(0f, -290f), new Vector2(MissionW, 240f), PanelColor);
            missionRt = card.rectTransform;
            missionGroup = card.gameObject.AddComponent<CanvasGroup>();
            missionGroup.alpha = 0f;
            Panel("Accent", card.transform, top, top, Vector2.zero, new Vector2(MissionW, 5f), GoalColor);
            Label(card.transform, "이번 밤 할 일", 28, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -16f), new Vector2(MissionW - 40f, 38f), FontStyle.Bold);
            missionBody = Label(card.transform, "", 30, Color.white, TextAnchor.UpperLeft, top, top, new Vector2(0f, -68f), new Vector2(MissionW - 56f, 140f));
            missionBody.lineSpacing = 1.25f;
            Label(card.transform, "Tab : 위에서 보기 · 이 카드 다시 보기", 20, new Color(0.65f, 0.75f, 0.8f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(MissionW - 40f, 28f));
        }

        static GameUI cardOwner;
        static readonly Vector3[] cardCorners = new Vector3[4];
        /// <summary>지금 떠 있는 이야기 · 할 일 카드의 화면 비율 좌표(0~1, 왼쪽 아래 0) 칸을 into에 담고 개수를 돌려준다(경비 머리 위 표시가 피한다)</summary>
        public static int CardViewRects(Rect[] into)
        {
            var u = cardOwner; int n = 0;
            if (u == null || u.root == null) return 0;
            if (u.CardRect(u.storyGroup, u.storyRt, out Rect a)) into[n++] = a;
            if (u.CardRect(u.missionGroup, u.missionRt, out Rect b)) into[n++] = b;
            return n;
        }
        bool CardRect(CanvasGroup g, RectTransform rt, out Rect view)
        {
            view = default;
            if (g == null || rt == null || g.alpha < 0.3f || !g.gameObject.activeInHierarchy) return false;
            rt.GetWorldCorners(cardCorners);
            Vector2 a = root.InverseTransformPoint(cardCorners[0]), b = root.InverseTransformPoint(cardCorners[2]);
            Rect r = root.rect;
            view = Rect.MinMaxRect((a.x - r.xMin) / r.width, (a.y - r.yMin) / r.height, (b.x - r.xMin) / r.width, (b.y - r.yMin) / r.height);
            return true;
        }
        // 2026-12-29 「총에 맞았다!」 알림 띠 왼쪽이 왼쪽 위 카드(할 일 · 이야기)와 겹침 → 알림이 떠 있고 가로로 겹치면 카드를 띠 아래로 내린다
        float TopUnderBanner(float cardWidth)
        {
            if (bannerGroup.alpha <= 0.05f || bannerRt.anchoredPosition.x - bannerRt.sizeDelta.x * 0.5f >= -root.rect.width * 0.5f + cardWidth + 24f) return 100f;
            return Mathf.Max(100f, -bannerRt.anchoredPosition.y + bannerRt.sizeDelta.y + 10f);
        }

        /// <summary>밤이 시작되면(얼굴 연출 · 밤 제목 뒤) 한 번, 위에서 보기(Tab · V)를 켤 때마다 다시. 끝에는 목표 칸으로 줄어든다</summary>
        void UpdateMissionCard(GameManager gm, float dt)
        {
            bool playing = gm.Flow == GameManager.FlowState.Playing;
            if (playing && !PuzzleOpen && (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.V)))
            {
                var tc = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : null; // 카메라가 먼저 갱신된다(실행 순서)
                if (tc != null) { missionWait = -1f; missionAge = tc.IsTopDown ? 0f : -1f; }
            }
            // 2027-01-01 튜토리얼을 첫째 밤 시작에 붙이면서 「이번 밤 할 일」 카드가 연습 창(위 가운데)과 겹쳤다: 연습을 정하는 동안 · 연습 중에는 미뤘다가 끝나면(건너뛰어도) 띄운다
            bool practice = TutorialStage.Active || TutorialStage.Pending;
            if (practice && missionAge >= 0f) { missionAge = -1f; missionWait = 0f; }
            if (missionWait >= 0f)
            {
                bool clear = playing && !practice && !StoryDirector.IntroPlaying && !Chapters.TitleCard.Showing;
                missionWait = clear ? missionWait + Mathf.Min(dt, 0.05f) : 0f;
                if (missionWait >= 0.4f) { missionWait = -1f; missionAge = 0f; }
            }
            if (missionAge >= 0f && playing) missionAge += Mathf.Min(dt, 0.1f);
            if (missionAge >= MissionStay + MissionShrink || gm.CurrentResult != GameManager.Result.Playing) missionAge = -1f;
            if (missionAge < 0f || !playing || player == null) { missionGroup.alpha = 0f; objectiveText.canvasRenderer.SetAlpha(1f); return; }

            string goal = gm.CurrentObjective;
            goal = goal.Substring(goal.IndexOf(": ") + 2);
            const string n1 = "<color=#7CFFB0><b>1</b></color>  ", n2 = "<color=#7CFFB0><b>2</b></color>  ", n3 = "<color=#7CFFB0><b>3</b></color>  ";
            string body = n1 + goal + "\n" + n2 + guide.Line(player.transform.position) + (guide.viaDoor ? " → " + guide.goalPlace : "");
            if (!gm.HasData) body += "\n" + n3 + "끝나면 " + ObjectiveMarker.BackText;
            missionBody.text = body;
            float bodyH = Mathf.Ceil(missionBody.preferredHeight);
            missionBody.rectTransform.sizeDelta = new Vector2(MissionW - 56f, bodyH);
            missionRt.sizeDelta = new Vector2(MissionW, bodyH + 122f);

            float k = Mathf.SmoothStep(0f, 1f, (missionAge - MissionStay) / MissionShrink);
            // 2026-12-27 Fable 9차 8번 「이번 밤 할 일 카드가 화면 가운데를 가림」: 위 가운데 → 왼쪽 위(탐지 막대 아래 줄)
            float cardTop = TopUnderBanner(MissionW);
            var rest = new Vector2(-root.rect.width * 0.5f + MissionW * 0.5f + 16f, -cardTop - missionRt.sizeDelta.y * 0.5f);
            // 2026-12-26 Fable 6차 8번 「위에서 보기 카드가 [F] 끌기 안내 · 지도 가운데를 가림」(4_4, 50_1): 위에서 보기일 때는 왼쪽 위로 비키고 0.8배
            var tcm = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : null;
            bool topView = tcm != null && tcm.IsTopDown;
            float baseScale = topView ? 0.8f : 1f;
            if (topView) rest = new Vector2(-root.rect.width * 0.5f + MissionW * 0.4f + 24f, -110f - missionRt.sizeDelta.y * 0.4f);
            objectiveFrame.GetWorldCorners(rectCorners);
            Vector2 to = (Vector2)root.InverseTransformPoint((rectCorners[0] + rectCorners[2]) * 0.5f) - new Vector2(0f, root.rect.height * 0.5f);
            missionRt.anchoredPosition = Vector2.Lerp(rest, to, k);
            missionRt.localScale = Vector3.one * Mathf.Lerp(baseScale, 0.35f, k);
            // 2026-12-26 Fable 4차 10번 「카드가 줄어들 때 오른쪽 목표 칸 글자와 겹침」: 카드는 줄어드는 앞 60%에 다 사라지고, 목표 칸 글자는 그 뒤에 나타난다
            missionGroup.alpha = Mathf.Clamp01(missionAge / 0.25f) * (1f - Mathf.SmoothStep(0f, 1f, k / 0.6f));
            objectiveText.canvasRenderer.SetAlpha(k > 0f ? Mathf.Clamp01((k - 0.6f) / 0.4f) : 1f);
        }

        /// <summary>목표(또는 거쳐 갈 문) 위의 ◆와 거리. 화면 밖이면 가장자리에 방향 화살표. HUD 칸 · 경비 표시는 피한다</summary>
        /// <summary>시험용: 목표 표시 자리 계산 값</summary>
        [System.NonSerialized] public string GoalDebug = "";
        readonly List<Rect> labelRects = new List<Rect>();
        void UpdateGoalMarker(GameManager gm)
        {
            var cam = Camera.main;
            if (cam == null || player == null || gm.CurrentResult != GameManager.Result.Playing || gm.ChoiceOpen || PuzzleOpen || Chapters.ChapterObjective.AnyBusy
                || (TutorialStage.Active && TutorialStage.StepNo != 8) // 2027-01-01: 연습 중 목표 표시는 설명하는 8단계(고스트 비전 · 목표)에서만
                || (PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat && !ThirdPersonCamera.TopDownNow)) // 2026-12-25 Fable 2차 10번 「전투 중 목표 표시 숨김」 — 7차 6번(34_1): 작전 보기(위에서 보기)에서는 전투 중에도 늘 보인다
            {
                goalMarkerGroup.alpha = 0f;
                return;
            }
            bool near = guide.distance < GoalNear;
            goalLabel.enabled = !near;
            goalLabel.text = $"{guide.tag} {guide.distance:0}m";
            float labelHalf = near ? 0f : goalLabel.preferredWidth * 0.5f;

            // 2026-12-25 시험: 하역문이 정면인데 표시가 화면 왼쪽 아래 끝(-958, -394)에 섰다 → 화면 픽셀(WorldToScreenPoint)과 캔버스 크기가 서로 다른 화면을 기준으로 했다.
            // 카메라 비율 좌표(0~1)를 캔버스 크기에 곱해 자리를 잡는다(카메라 · 캔버스 해상도가 달라도 같은 자리)
            Vector3 sp = cam.WorldToViewportPoint(guide.aim + Vector3.up * 2f);
            Vector2 half = root.rect.size * 0.5f;
            Vector2 p = new Vector2((sp.x - 0.5f) * 2f * half.x, (sp.y - 0.5f) * 2f * half.y);
            Vector3 oldSp = cam.WorldToScreenPoint(guide.aim + Vector3.up * 2f);
            GoalDebug = System.FormattableString.Invariant($"비율 ({sp.x:0.00},{sp.y:0.00},{sp.z:0.0}) 옛 픽셀 ({oldSp.x:0},{oldSp.y:0}) 카메라 칸 {cam.pixelWidth}x{cam.pixelHeight} 화면 {UnityEngine.Screen.width}x{UnityEngine.Screen.height} 캔버스 {root.rect.width:0}x{root.rect.height:0} 목표점 ({guide.point.x:0.0},{guide.point.z:0.0}) 표시점 ({guide.aim.x:0.0},{guide.aim.z:0.0})");
            // 2026-12-27 Fable 9차 7번(완주판 138_1, 재현: 밤1 문짝 북쪽 (-41.4, -2.3)) 「목표가 뒤에 있는데 표시는 앞에 그려지고 글은 '뒤'」:
            // 방위 글(ObjectiveMarker.Bearing)은 주인공 자리에서 재는데 표시는 카메라에서 투영해, 길 모퉁이가 주인공 등 뒤 · 카메라 앞(둘 사이)에 오면
            // 카메라 코앞의 점이 화면 앞쪽에 크게 비껴 그려졌다 → 주인공보다 뒤인 점은 화면 안에 그리지 않고, 주인공에서 본 방향의 가장자리 화살표(아래 = 뒤)로
            Vector3 camF = cam.transform.forward; camF.y = 0f;
            Vector3 fromHero = guide.aim - player.transform.position; fromHero.y = 0f;
            bool behindHero = camF.sqrMagnitude > 1e-4f && Vector3.Dot(fromHero, camF.normalized) < -0.3f;
            bool off = sp.z < 0f || behindHero || Mathf.Abs(p.x) > half.x - 40f || Mathf.Abs(p.y) > half.y - 40f;
            Vector2 dir = sp.z < 0f ? -p : p;
            if (off)
            {   // 2026-12-26 Fable 4차 6번: 화면 밖이면 가장자리 화살표를 카메라에서 본 실제 목표 방향(오른쪽 = 오른쪽, 위 = 앞, 아래 = 뒤)으로
                Vector3 to = behindHero ? fromHero : guide.aim - cam.transform.position; to.y = 0f;
                Vector3 cf = cam.transform.forward; cf.y = 0f; Vector3 cr = cam.transform.right; cr.y = 0f;
                if (to.sqrMagnitude > 0.01f && cf.sqrMagnitude > 1e-4f) dir = new Vector2(Vector3.Dot(to, cr.normalized), Vector3.Dot(to, cf.normalized)).normalized * 1000f;
            }
            if (off) p = EdgePoint(dir.sqrMagnitude < 1f ? Vector2.down : dir, half);

            var rects = HudRects();
            if (storyGroup.alpha > 0.05f) AddHudRect(storyRt, "이야기 카드");
            foreach (var ind in indicators)
                if (ind.gameObject.activeSelf) rects.Add(new Rect(ind.anchoredPosition - new Vector2(35f, 46f), new Vector2(70f, 70f)));
            labelRects.Clear(); labelRects.AddRange(rects); // 글 자리 고르기용(아래에서 칸을 넓히기 전 그대로)
            // 글자가 경비 표시보다 넓은 만큼 칸을 좌우로 키워서 같은 겹침 판정을 쓴다
            float extra = Mathf.Max(0f, labelHalf + 4f - IndSide);
            for (int i = 0; i < rects.Count; i++) { var r = rects[i]; r.xMin -= extra; r.xMax += extra; rects[i] = r; }
            // 2026-12-25 시험(둘째 밤 하역문이 정면 1도 앞인데 표시는 화면 왼쪽 끝): 화면 안의 표시를 HUD 칸 밖으로 「가장 가까운 빈자리」에 옮기면
            // 가운데 작전 카드 · 자막을 피하다 멀리 밀려나 엉뚱한 곳을 가리켰다 → 화면 안이면 실제 자리에 두고, 칸에 가리면 흐리게만 한다
            bool covered = false;
            if (off) p = AvoidHud(p, half, rects);
            else covered = HitsAny(p, rects);

            goalMarkerRt.anchoredPosition = p;
            Vector2 d = dir.sqrMagnitude < 1f ? Vector2.down : dir.normalized;
            // 2026-12-25 사진 「화면 왼쪽 가장자리에서 '울타리 출입문 22m'이 '입문 22m'로 잘림」: 가운데 정렬 + 글 너비 계산으로 밀어 넣던 것을
            // 가장자리 가까이(화면 폭의 1/4 바깥)에서는 글이 화면 안쪽으로 펼쳐지게 바꾼다(글 너비를 몰라도 잘리지 않는다)
            float y = off && d.y < -0.5f ? 28f : -28f; // 아래를 가리키는 화살표와 겹치지 않게 글은 위로
            // 같은 날 사진: 글이 이야기 카드 밑으로 들어갔다 → 가운데 · 오른쪽으로 펼침 · 왼쪽으로 펼침 중 화면 안이고 다른 칸과 안 겹치는 첫 자리(없으면 화면 안쪽으로 펼침)
            var lr = goalLabel.rectTransform;
            float w = labelHalf * 2f, lh = 30f;
            int side = p.x < -half.x * 0.5f ? 1 : p.x > half.x * 0.5f ? -1 : 0; // 1 = 오른쪽으로 펼침
            foreach (int cand in new[] { 0, 1, -1 })
            {
                float x0 = cand == 0 ? p.x - w * 0.5f : cand > 0 ? p.x - 14f : p.x + 14f - w;
                var r = new Rect(x0, p.y + y - lh * 0.5f, w, lh);
                if (r.xMin < -half.x + 8f || r.xMax > half.x - 8f) continue;
                bool hit = false; foreach (var hr in labelRects) if (hr.Overlaps(r)) { hit = true; break; }
                if (!hit) { side = cand; break; }
            }
            if (side > 0) { lr.pivot = new Vector2(0f, 0.5f); goalLabel.alignment = TextAnchor.MiddleLeft; lr.anchoredPosition = new Vector2(-14f, y); }
            else if (side < 0) { lr.pivot = new Vector2(1f, 0.5f); goalLabel.alignment = TextAnchor.MiddleRight; lr.anchoredPosition = new Vector2(14f, y); }
            else { lr.pivot = new Vector2(0.5f, 0.5f); goalLabel.alignment = TextAnchor.MiddleCenter; lr.anchoredPosition = new Vector2(0f, y); }
            goalArrowRt.gameObject.SetActive(off);
            if (off)
            {
                goalArrowRt.anchoredPosition = d * 24f;
                goalArrowRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
            goalMarkerRt.localScale = Vector3.one * (near ? 0.7f : 1f);
            goalMarkerGroup.alpha = covered ? 0.3f : near ? 0.6f : 0.85f;
        }

        /// <summary>화면 안의 표시가 HUD 칸에 가리면 가장 조금 움직이는 쪽으로 칸 밖에 놓는다</summary>
        static Vector2 StepOut(Vector2 p, Vector2 half, List<Rect> rects)
        {
            if (!HitsAny(p, rects)) return p;
            Vector2 best = p;
            float bestD = float.MaxValue;
            foreach (var r in rects)
            {
                if (!IndicatorHits(p, r)) continue;
                foreach (var q in new[] { new Vector2(p.x, r.yMin - IndUp), new Vector2(p.x, r.yMax + IndDown), new Vector2(r.xMin - IndSide, p.y), new Vector2(r.xMax + IndSide, p.y) })
                {
                    float d = (q - p).sqrMagnitude;
                    if (d < bestD && Mathf.Abs(q.x) < half.x && Mathf.Abs(q.y) < half.y && !HitsAny(q, rects)) { best = q; bestD = d; }
                }
            }
            return best;
        }

        // ---------------- 조작 안내 줄(2026-12-22) ----------------
        // 늘 떠 있어 화면이 답답했다 → 처음 HintIntro초(밤이 이어져도 합쳐서 센다)는 계속, 그 뒤로는 상황(전투 시작 · 던질 물건 수)이 바뀔 때만 HintOnChange초
        const float HintIntro = 150f, HintOnChange = 8f, StatusWithHint = 106f, StatusOnly = 58f, BannerMaxWidth = 1380f;
        static float hintPlayed;
        float hintLeft, hintFade = 1f;
        int hintKey = int.MinValue;

        void UpdateHintRow(GameManager gm, int throwables, float dt)
        {
            if (gm.Flow == GameManager.FlowState.Playing) hintPlayed += dt;
            int key = PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat ? -1 : throwables;
            if (key != hintKey) { hintKey = key; hintLeft = HintOnChange; }
            hintLeft -= dt;
            // 2026-12-27 감독 21번(1차 실행판 확인 9_모델_암살_칼_밤1_7_4): 암살 · 숨통 끊기 · 연출 화면 동안은 아래 조작 안내를 숨겨 자막만 보이게(연출이 끝나면 다시)
            bool staged = (tools != null && tools.InTakedown) || ThirdPersonCamera.InStagedShot;
            hintFade = Mathf.MoveTowards(hintFade, !staged && (hintPlayed < HintIntro || hintLeft > 0f) ? 1f : 0f, dt / (staged ? 0.2f : 0.4f));
            // 2026-12-27 1차 실행판 확인 3/24_2 「아래 조작 도움말 줄이 화면 밖으로 잘림」: 사라지는 동안 칸 높이가 먼저 줄어 칸 위에 붙은 둘째 줄 글이 칸 아래 · 화면 밖으로 삐져나왔다
            // → 글이 먼저 사라지고(hintFade 1 → 0.5) 그다음 칸이 준다(0.5 → 0). 나타날 때는 그 반대
            float textA = Mathf.Clamp01((hintFade - 0.5f) * 2f);
            throwText.color = new Color(1f, 1f, 1f, textA);
            throwText.enabled = textA > 0.01f;
            float w = Mathf.Max(statusText.preferredWidth, throwText.enabled ? throwText.preferredWidth : 0f) + 64f;
            statusFrameRt.sizeDelta = new Vector2(Mathf.Min(w, 1240f), Mathf.Lerp(StatusOnly, StatusWithHint, Mathf.Clamp01(hintFade * 2f)));
        }

        void UpdateFinisherBar()
        {
            // 2026-12-26 Fable 6차 3번 「안내 뒤 눌러도 죽임 안 됨」(70, 83, 88): 막대는 실제로 E가 먹는 경비(FinisherTarget)가 있을 때만
            float left = 0f;
            var ft = PlayerCombat.Instance != null ? PlayerCombat.Instance.FinisherTarget : null;
            if (ft != null) left = ft.Broken ? Mathf.Max(0.05f, ft.Posture01) : 1f;
            SetActive(finBar, left > 0f);
            if (left > 0f) finFillRt.sizeDelta = new Vector2(FinBarWidth * left, finFillRt.sizeDelta.y);
        }

        /// <summary>화면에 안 보이는(카메라 뒤 · 화면 밖) BehindWarnRange m 안에서 수상히 여기거나 쫓는 경비가 있으면 「뒤」 경고</summary>
        static readonly float[] HurtRadius = { 170f, 125f, 215f, 260f, 305f }, HurtTurn = { 0f, 9f, -9f, 18f, -18f };
        int hurtPick;
        static Vector2 HurtSpot(float ang, int i)
        {
            float r = HurtRadius[i % HurtRadius.Length], a = (ang + HurtTurn[i / HurtRadius.Length]) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r);
        }
        bool HurtSpotFree(float ang, int i)
        {
            Vector2 p = HurtSpot(ang, i); Rect all = root.rect;
            const float half = 48f; // 2027-01-01: 24에서는 ◀가 「!」에 붙어 한 덩어리로 보였다
            return !GuardStatusIndicator.Blocks(new Rect(0.5f + (p.x - half) / all.width, 0.5f + (p.y - half) / all.height, half * 2f / all.width, half * 2f / all.height));
        }
        void UpdateHurtDir()
        {
            var pc = PlayerCombat.Instance; var cam = Camera.main;
            float age = pc != null ? Time.time - pc.LastHurtAt : 99f;
            if (pc == null || cam == null || age > 1.2f || age < 0f) { if (hurtDir.text.Length > 0) hurtDir.text = ""; return; }
            Vector3 d = pc.LastHurtFrom - pc.transform.position; d.y = 0f;
            Vector3 f = cam.transform.forward; f.y = 0f;
            if (d.sqrMagnitude < 0.01f || f.sqrMagnitude < 1e-4f) { hurtDir.text = ""; return; }
            float ang = Vector3.SignedAngle(f, d, Vector3.up); // 오른쪽 +
            var rt = hurtDir.rectTransform;
            // 2026-12-29 Fable 3차 「빨간 세모가 경비 얼굴 · 막대 위에 섬」: 방향은 그대로 두고 비어 있는 반지름(안 되면 각도를 조금) 자리를 고른다. 비어 있으면 지난 자리를 지켜 떨지 않는다
            if (!HurtSpotFree(ang, hurtPick))
                for (int i = 0; i < HurtRadius.Length * HurtTurn.Length; i++)
                    if (HurtSpotFree(ang, i)) { hurtPick = i; break; }
            rt.anchoredPosition = HurtSpot(ang, hurtPick);
            rt.localRotation = Quaternion.Euler(0f, 0f, -ang);
            hurtDir.text = "▲";
            var c = hurtDir.color; c.a = Mathf.Clamp01((1.2f - age) / 0.4f); hurtDir.color = c;
        }

        void UpdateBehindWarn()
        {
            var cam = Camera.main;
            string msg = "";
            if (cam != null && player != null)
            {
                Vector3 fwd = cam.transform.forward; fwd.y = 0f;
                float best = BehindWarnRange;
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut || g.State == GuardState.Patrol) continue;
                    Vector3 d = g.transform.position - player.transform.position;
                    if (Mathf.Abs(d.y) > 2.5f) continue;
                    d.y = 0f;
                    float m = d.magnitude;
                    if (m >= best || Vector3.Angle(fwd, d) < 90f) continue;
                    Vector3 vp = cam.WorldToViewportPoint(g.transform.position + Vector3.up * 1.2f);
                    if (vp.z > 0f && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f) continue; // 화면에 보이는 경비는 경고하지 않는다(2차 시험 사진: 옆 1m 경비에게도 떴다)
                    best = m;
                    msg = (g.State == GuardState.Alert ? "! 뒤에서 경비가 쫓아온다  " : "? 뒤에 경비가 있다  ") + $"{m:0}m";
                }
            }
            if (finBar != null && finBar.activeSelf) msg = ""; // 한 번에 하나: 숨통 끊기 막대가 먼저
            if (behindWarn.text != msg) behindWarn.text = msg;
            behindWarnBg.enabled = msg.Length > 0;
            if (msg.Length > 0) behindWarnBg.rectTransform.sizeDelta = new Vector2(behindWarn.preferredWidth + 36f, 38f);
        }

        void UpdateSeen(float dt)
        {
            seenTimer -= dt;
            if (seenTimer > 0f) return;
            seenTimer = 0.2f;
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var g in GuardAI.All)
            {
                if (g == null || seen.Contains(g)) continue;
                if (g.State == GuardState.Alert) { seen.Add(g); continue; }
                Vector3 eye = g.EyePosition;
                if ((eye - cam.transform.position).sqrMagnitude > 40f * 40f) continue;
                Vector3 vp = cam.WorldToViewportPoint(eye);
                if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) continue;
                if (Physics.Linecast(cam.transform.position, eye, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    var hg = hit.collider.GetComponentInParent<GuardAI>();
                    if (hg != g && hit.collider.GetComponentInParent<PlayerController>() == null && hit.collider.GetComponentInParent<CameraFadeable>() == null) continue;
                }
                seen.Add(g);
            }
        }

        Vector2 MapPos(Vector3 w, Vector2 size)
        {
            return new Vector2((w.x - mapMin.x) / (mapMax.x - mapMin.x) * size.x, (w.z - mapMin.y) / (mapMax.y - mapMin.y) * size.y);
        }

        void UpdateMinimap(GameManager gm)
        {
            Vector2 size = minimapRect.rect.size;
            if (player != null)
            {
                mmPlayer.anchoredPosition = MapPos(player.transform.position, size);
                mmPlayer.localEulerAngles = new Vector3(0f, 0f, -player.transform.eulerAngles.y);
            }
            bool data = gm.HasData;
            mmGoal.gameObject.SetActive(!data);
            mmGoal.anchoredPosition = MapPos(Chapters.ChapterRunner.IsFinal ? goalPosition : Chapters.ChapterRunner.ObjectivePos, size);
            mmExtract.gameObject.SetActive(data);
            mmExtract.anchoredPosition = MapPos(Chapters.NightLayout.ExtractOverride ?? extractPosition, size);

            int i = 0;
            foreach (var g in GuardAI.All)
            {
                if (g == null || !seen.Contains(g)) continue;
                if (i >= mmGuards.Count)
                {
                    var dot = NewImage("GuardDot", minimapRect, Color.white);
                    var rt = dot.rectTransform;
                    rt.anchorMin = rt.anchorMax = Vector2.zero;
                    rt.sizeDelta = new Vector2(11f, 11f);
                    mmGuards.Add(dot);
                }
                var img = mmGuards[i++];
                img.gameObject.SetActive(true);
                img.rectTransform.anchoredPosition = MapPos(g.transform.position, size);
                img.color = g.IsKnockedOut ? new Color(0.55f, 0.55f, 0.6f) : GuardAI.ColorFor(g.State);
                img.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
            }
            for (; i < mmGuards.Count; i++) mmGuards[i].gameObject.SetActive(false);
        }

        void UpdateIndicators()
        {
            var cam = Camera.main;
            int used = 0;
            if (cam != null)
            {
                Vector2 half = root.rect.size * 0.5f;
                var rects = HudRects();
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut) continue;
                    // 2026-12-25 Fable 블라인드 평가 3번 「화면 밖 경비가 나를 보기 시작하면 가장자리 방향 표시」: 의심도가 오르기 전이라도 나를 보는 순간부터
                    if (g.State == GuardState.Patrol && g.Suspicion < 0.05f && !g.CanSeePlayer) continue;
                    // 2026-12-25: 목표 표시와 같이 카메라 비율 좌표로(카메라가 그리는 칸과 화면 크기가 다르면 화면 픽셀로는 자리가 틀렸다)
                    Vector3 sp = cam.WorldToViewportPoint(g.transform.position + Vector3.up * 2f);
                    bool behind = sp.z < 0f;
                    Vector2 local = new Vector2((sp.x - 0.5f) * 2f * half.x, (sp.y - 0.5f) * 2f * half.y);
                    if (!behind && Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y) continue;
                    if (behind) local = -local;
                    if (local.sqrMagnitude < 1f) local = Vector2.down;
                    Vector2 p = EdgePoint(local, half);
                    p = AvoidHud(p, half, rects);
                    p = AvoidOtherIndicators(p, half, used);
                    if (used >= indicators.Count) MakeIndicator();
                    var rt = indicators[used];
                    rt.gameObject.SetActive(true);
                    rt.anchoredPosition = p;
                    Color col = GuardAI.ColorFor(g.State == GuardState.Patrol ? GuardState.Suspicious : g.State);
                    indicatorBars[used].color = col;
                    indicatorSymbols[used].text = g.State == GuardState.Alert ? "!" : "?";
                    indicatorSymbols[used].color = col;
                    float dist = player != null ? Vector3.Distance(player.transform.position, g.transform.position) : 0f;
                    indicatorDistances[used].text = $"{dist:0}m";
                    indicatorDistances[used].color = col;
                    used++;
                }
            }
            for (int i = used; i < indicators.Count; i++) indicators[i].gameObject.SetActive(false);
        }

        // ---------------- 경비 방향 표시가 HUD를 피해 가기(2026-12-12) ----------------
        // 빌드 54 사진: 왼쪽 아래 '? 15m'가 상태 칸의 '휘파람' 글자 위에, 전투 칸 위에 겹쳤다.
        // 화면 가장자리 점을 구한 뒤, HUD 칸과 겹치면 가장 적게 움직이는 쪽(위·아래·옆)으로 밀어낸다.
        // 표시 크기: 가운데 기준 좌우 35, 위 24, 아래 46(거리 글자) + 여유 4
        const float IndSide = 39f, IndUp = 28f, IndDown = 50f;
        const float EdgeTop = 40f, EdgeBottom = 56f; // 2027-01-01: 아래 가장자리에서 거리 글자(가운데 아래 46)가 화면 밖으로 잘렸다
        readonly List<Rect> hudRects = new List<Rect>();
        readonly List<string> hudRectNames = new List<string>();
        static readonly Vector3[] rectCorners = new Vector3[4];

        /// <summary>
        /// 2026-12-26 Fable 6차 4번 「화면 가장자리 표시끼리 겹쳐 거리 숫자가 안 보임」(66, 76_1): 이미 놓은 표시(앞의 used개)와 겹치면
        /// 좌우 가장자리에서는 위아래로, 위아래 가장자리에서는 옆으로 한 칸씩 밀어낸다.
        /// </summary>
        Vector2 AvoidOtherIndicators(Vector2 p, Vector2 half, int used)
        {
            float w = IndSide * 2f + 4f, h = IndUp + IndDown + 4f;
            bool sideEdge = Mathf.Abs(p.x) >= half.x - 60f;
            for (int tries = 0; tries < 8; tries++)
            {
                bool hit = false;
                for (int i = 0; i < used && i < indicators.Count; i++)
                {
                    Vector2 q = indicators[i].anchoredPosition;
                    if (Mathf.Abs(q.x - p.x) < w && Mathf.Abs(q.y - p.y) < h)
                    {
                        hit = true;
                        if (sideEdge) p.y = (p.y <= q.y ? q.y - h : q.y + h);
                        else p.x = (p.x <= q.x ? q.x - w : q.x + w);
                    }
                }
                if (!hit) break;
            }
            p.x = Mathf.Clamp(p.x, -half.x + 40f, half.x - 40f);
            p.y = Mathf.Clamp(p.y, -half.y + EdgeBottom, half.y - EdgeTop);
            return p;
        }

        static Vector2 EdgePoint(Vector2 local, Vector2 half)
        {
            const float margin = 40f;
            const float mid = (EdgeBottom - EdgeTop) * 0.5f, ym = (EdgeBottom + EdgeTop) * 0.5f;
            float k = Mathf.Min((half.x - margin) / Mathf.Max(Mathf.Abs(local.x), 0.001f), (half.y - ym) / Mathf.Max(Mathf.Abs(local.y), 0.001f));
            return local * k + new Vector2(0f, mid);
        }

        List<Rect> HudRects()
        {
            hudRects.Clear();
            hudRectNames.Clear();
            AddHudRect(gaugeFrameRt, "탐지 게이지");
            AddHudRect(minimapFrameRt, "지도");
            AddHudRect(legendRt, "지도 범례");
            AddHudRect(objectiveFrame, "목표 칸");
            AddHudRect(statusFrameRt, "상태 칸");
            if (hpFrame != null && hpFrame.activeSelf) AddHudRect((RectTransform)hpFrame.transform, "체력 칸");
            if (radioGroup != null && radioGroup.alpha > 0.05f) AddHudRect(radioRt, "무전 자막");
            if (tutorialGroup != null && tutorialGroup.alpha > 0.05f) AddHudRect(tutorialRt, "도움말");
            if (bannerGroup != null && bannerGroup.alpha > 0.05f) AddHudRect(bannerRt, "배너");
            if (noteGroup != null && noteGroup.alpha > 0.05f) AddHudRect(noteCardRt, "쪽지 카드");
            if (photoGroup != null && photoGroup.alpha > 0.05f) AddHudRect(photoRt, "사진 카드");
            if (missionGroup != null && missionGroup.alpha > 0.05f) AddHudRect(missionRt, "작전 카드");
            return hudRects;
        }

        void AddHudRect(RectTransform rt, string name)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return;
            rt.GetWorldCorners(rectCorners);
            Vector2 a = root.InverseTransformPoint(rectCorners[0]), b = root.InverseTransformPoint(rectCorners[2]);
            hudRects.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            hudRectNames.Add(name);
        }

        static bool IndicatorHits(Vector2 p, Rect r) =>
            p.x > r.xMin - IndSide && p.x < r.xMax + IndSide && p.y > r.yMin - IndUp && p.y < r.yMax + IndDown;

        // HUD 칸과 겹치면 화면 가장자리 띠를 따라 양쪽으로 8px씩 미끄러지며 가장 가까운 빈자리를 찾는다.
        // (예전 방식인 칸 하나씩 밀어내기는 지도 · 목표 칸, 상태 · 체력 칸 사이를 오가다 자리를 못 찾았다 — 72방향 중 8곳)
        static Vector2 AvoidHud(Vector2 p, Vector2 half, List<Rect> rects)
        {
            if (!HitsAny(p, rects)) return p;
            const float margin = 40f;
            float hx = half.x - margin, hy = half.y - (EdgeBottom + EdgeTop) * 0.5f;
            var mid = new Vector2(0f, (EdgeBottom - EdgeTop) * 0.5f);
            float per = 4f * (hx + hy);
            float t0 = RingParam(p - mid, hx, hy);
            for (float s = 8f; s <= per * 0.5f; s += 8f)
            {
                var a = RingPoint(t0 + s, hx, hy, per) + mid;
                if (!HitsAny(a, rects)) return a;
                var b = RingPoint(t0 - s, hx, hy, per) + mid;
                if (!HitsAny(b, rects)) return b;
            }
            return p;
        }

        static bool HitsAny(Vector2 p, List<Rect> rects)
        {
            foreach (var r in rects) if (IndicatorHits(p, r)) return true;
            return false;
        }

        // 가장자리 띠 위치 t: 오른쪽 아래 모서리에서 시작해 반시계(오른쪽 변 위로 → 위 변 왼쪽으로 → 왼쪽 변 아래로 → 아래 변 오른쪽으로)
        static float RingParam(Vector2 p, float hx, float hy)
        {
            float x = Mathf.Clamp(p.x, -hx, hx), y = Mathf.Clamp(p.y, -hy, hy);
            float dr = hx - x, dt = hy - y, dl = x + hx, db = y + hy;
            float m = Mathf.Min(Mathf.Min(dr, dt), Mathf.Min(dl, db));
            if (m == dr) return y + hy;
            if (m == dt) return 2f * hy + (hx - x);
            if (m == dl) return 2f * hy + 2f * hx + (hy - y);
            return 4f * hy + 2f * hx + (x + hx);
        }

        static Vector2 RingPoint(float t, float hx, float hy, float per)
        {
            t = Mathf.Repeat(t, per);
            if (t < 2f * hy) return new Vector2(hx, -hy + t);
            t -= 2f * hy;
            if (t < 2f * hx) return new Vector2(hx - t, hy);
            t -= 2f * hx;
            if (t < 2f * hy) return new Vector2(-hx, hy - t);
            t -= 2f * hy;
            return new Vector2(-hx + t, -hy);
        }

        /// <summary>시험용: 화면 가장자리 72방향에 경비 표시를 놓아 HUD 칸과 겹치는 수(0이어야 함)</summary>
        public int IndicatorOverlapSweep(out int total)
        {
            Vector2 half = root.rect.size * 0.5f;
            var rects = HudRects();
            int bad = 0; total = 0;
            for (int a = 0; a < 360; a += 5)
            {
                var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                var p = AvoidHud(EdgePoint(dir * 1000f, half), half, rects);
                total++;
                for (int i = 0; i < rects.Count; i++)
                    if (IndicatorHits(p, rects[i])) { bad++; Debug.Log($"[AutoTest] 경비 표시 겹침: {a}° → ({p.x:0},{p.y:0}) {hudRectNames[i]}"); break; }
            }
            return bad;
        }

        /// <summary>시험용: 지금 보이는 HUD 칸끼리 겹치는 쌍(지도 칸 안의 범례는 설계상 포함이라 뺀다)</summary>
        public string HudOverlapReport()
        {
            var rects = HudRects();
            var names = new List<string>(hudRectNames);
            var sb = new System.Text.StringBuilder();
            int n = 0;
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    if ((names[i] == "지도" && names[j] == "지도 범례") || (names[i] == "지도 범례" && names[j] == "지도")) continue;
                    if (!rects[i].Overlaps(rects[j])) continue;
                    var o = Rect.MinMaxRect(Mathf.Max(rects[i].xMin, rects[j].xMin), Mathf.Max(rects[i].yMin, rects[j].yMin), Mathf.Min(rects[i].xMax, rects[j].xMax), Mathf.Min(rects[i].yMax, rects[j].yMax));
                    sb.Append($" [{names[i]}×{names[j]} {o.width:0}×{o.height:0}]");
                    n++;
                }
            // 목표 칸 글이 칸 밖으로 넘치는지
            float over = objectiveText.preferredHeight + 14f - objectiveFrame.rect.height;
            if (over > 1f) { sb.Append($" [목표 글 넘침 {over:0}]"); n++; }
            return $"겹침 {n}건(칸 {rects.Count}개, 캔버스 {root.rect.width:0}×{root.rect.height:0}){sb}";
        }

        /// <summary>시험용: 설정 창 열기</summary>
        public void OpenSettings() { settingsOpen = true; RefreshSettingsControls(); }
        public void CloseSettings() { settingsOpen = false; }
        /// <summary>시험용: 체력 칸을 늘 보이게(겹침 사진)</summary>
        internal static bool TestShowHealth;

        void UpdateResult(GameManager gm)
        {
            bool won = gm.CurrentResult == GameManager.Result.Won;
            // 6판: 제목은 죽인 수로 갈리는 이름(유령 / 피의 밤), 기록을 보낸 곳은 결말 문구 첫 줄에 적는다(제목 칸 폭 800)
            bool night = !Chapters.ChapterRunner.IsFinal;
            resultTitle.text = won ? (gm.Ending > 0 ? "결말 — " + StoryDirector.ToneTitle : night ? Chapters.ChapterRunner.Title(Chapters.ChapterRunner.Active) + " 끝" : "임무 성공") : "임무 실패";
            resultStory.text = won && gm.Ending > 0 ? StoryDirector.EndingText(gm.Ending)
                : won && night ? (KillLedger.Kills > 0 ? $"<color=#FF9EC8>마더</color>: \"……{KillLedger.Kills}명. 내일 밤, 창고가 그 자리를 기억할 거야.\""
                                 : KillLedger.Knockouts > 0 ? "<color=#FF9EC8>마더</color>: \"쓰러진 자리는 내일 용역이 메운다. 낯선 얼굴은 동선을 모르지.\""
                                 : "<color=#FF9EC8>마더</color>: \"아무도 모르게. 그게 내일 밤을 연다.\"") : "";
            // 밤 결과는 뒤 3D 장면(바짝 붙은 물체 등)이 비치지 않게 더 어둡게. 결말은 장면이 보이게 그대로
            var rsImg = resultScreen != null ? resultScreen.GetComponent<Image>() : null;
            if (rsImg != null) rsImg.color = new Color(0f, 0f, 0f, won && night ? 0.95f : 0.62f);
            // 2026-12-20: 밤을 무사히 끝냈으면 죽인 수와 상관없이 성공색(빨간 제목이 실패처럼 보였다). 죽인 수는 아래 줄에서만 빨갛게
            resultTitle.color = !won ? new Color(1f, 0.35f, 0.3f) : !night && StoryDirector.Bloody ? new Color(1f, 0.42f, 0.36f) : new Color(0.4f, 1f, 0.6f);
            string g = gm.Grade;
            // 2026-12-12: 실패면 등급("-")을 200 크기로 그려 흰 막대만 떴다 → 등급 칸을 통째로 숨긴다
            resultGrade.gameObject.SetActive(won);
            resultGradeTitle.gameObject.SetActive(won);
            resultGrade.text = g;
            resultGrade.color = g == "S" ? new Color(1f, 0.85f, 0.3f) : g == "A" ? new Color(0.4f, 1f, 0.6f) : g == "B" ? Accent : new Color(0.8f, 0.8f, 0.85f);
            string undetected = gm.Detections == 0 ? "   <color=#7CFFB0>한 번도 들키지 않음</color>" : "";
            // 둘째 밤부터는 이번 밤 수 옆에 사흘 누적을 나란히(아르고스 판정은 누적 기준이라 숫자가 두 벌로 보였다)
            int allK = Chapters.ChapterRunner.CampaignKillsIncludingNow, allKo = Chapters.ChapterRunner.CampaignKnockoutsIncludingNow;
            bool later = Chapters.ChapterRunner.Campaign && (int)Chapters.ChapterRunner.Active > 1;
            string sumK = later ? $"   <color=#8FB8C8>(사흘 합계 {allK}명)</color>" : "", sumKo = later ? $"   <color=#8FB8C8>(사흘 합계 {allKo}명)</color>" : "";
            resultStats.text =
                "시간\n발각\n죽인 경비\n기절시킨 경비\n" + (won ? "점수" : "사유");
            resultValues.text = // 값은 따로 한 칸(빈칸으로 맞추면 글자 폭이 달라 줄이 어긋났다)
                $"<b>{FormatTime(gm.Elapsed)}</b>\n" +
                $"<b>{gm.Detections}</b>{undetected}\n" +
                $"<b>{(KillLedger.ShownKills > 0 ? "<color=#FF6A5A>" + KillLedger.ShownKills + "</color>" : "0")}</b>{sumK}\n" +
                $"<b>{KillLedger.ShownKnockouts}</b>{sumKo}\n" +
                (won ? $"<b>{gm.Score}</b>" + (gm.ScoreWhy.Length > 0 ? $"   <size=20><color=#8FB8C8>감점 {gm.ScoreWhy}</color></size>" : "") : $"<b>{gm.CaughtBy}에게 {gm.LostReason}</b>");
            resultValues.horizontalOverflow = HorizontalWrapMode.Overflow; // 2026-12-26 Fable 8차 3번 「감점 글이 큰 글씨로 판정 글 위에 겹침」(38 · 77 · 124): 점수 줄이 칸 폭 640을 넘어 둘째 줄로 넘어가 판정 글을 덮었다 → 본문보다 작은 20pt 한 줄, 줄바꿈 없음
            // 2026-12-22 평가 "아르고스 판정은 읽기 힘들다": 판정 → 분류 → 근거 순서로 크게, 근거 · 배운 것은 마지막 두 개만
            var hist = PlayerBehaviorLog.History;
            var why = StoryDirector.CertaintyReasons;
            string log = (won ? StoryDirector.ArgosVerdict() + "\n" : "") +
                         $"아르고스 분류  <color=#FF9EC8><b>{StoryDirector.ClassName(StoryDirector.Certainty)}</b></color>  (확신도 {StoryDirector.Certainty}%)";
            if (why.Count > 0) log += "\n<color=#9FB4BF>근거  " + (why.Count > 1 ? why[why.Count - 2] + " / " : "") + why[why.Count - 1] + "</color>";
            // 2026-12-26 Fable 8차 3번 「경비가 배운 것 #4 두 줄 중복」(124): 같은 글이 연달아 쌓이면 한 줄만
            //   경비 번호만 다른 줄(「용역 경비 5 … / 용역 경비 4 …」)도 같은 줄로 보고 「외 n건」으로 합친다
            var learned = new System.Collections.Generic.List<string>(); var learnedKey = new System.Collections.Generic.List<string>(); var learnedMore = new System.Collections.Generic.List<int>();
            for (int i = hist.Count - 1; i >= 0; i--)
            {
                string key = System.Text.RegularExpressions.Regex.Replace(hist[i], @"\d+", "#");
                int at = learnedKey.IndexOf(key);
                if (at >= 0) { learnedMore[at]++; continue; }
                if (learned.Count >= 2) continue;
                learned.Add(hist[i]); learnedKey.Add(key); learnedMore.Add(0);
            }
            for (int i = learned.Count - 1; i >= 0; i--) log += "\n<color=#9FB4BF>경비가 배운 것  " + learned[i] + (learnedMore[i] > 0 ? $"  (외 {learnedMore[i]}건)" : "") + "</color>";
            resultLog.text = log;
            resultLog.rectTransform.sizeDelta = new Vector2(won && !night ? 860f : 1260f, 290f);
            resultChallenges.text = won && !night ? Challenges.ResultText().Replace("size=15", "size=18") : ""; // 도전 과제는 마지막 밤 기준
            // 2026-12-27 Fable 9차 8번 「점수 0 · 16명 사망인데 '최고 등급 · 최고 기록 갱신!'」(완주판 211): 처음 남긴 기록이면 「첫 기록」으로
            resultBest.text = !won || night ? "" : Challenges.FirstRecord ? "<color=#C8D8E0>첫 기록 — 다음 판의 기준</color>" : Challenges.NewBestGrade && Challenges.NewBestTime ? "<color=#FFD24D>최고 등급 · 최고 기록 갱신!</color>"
                : Challenges.NewBestTime ? "<color=#FFD24D>최고 기록 갱신!</color>" : Challenges.NewBestGrade ? "<color=#FFD24D>최고 등급 갱신!</color>" : "";
            // 2026-12-25 Fable 블라인드 평가 10번 「실패 화면에도 체크포인트에서 재시작」: 졌으면 늘 보인다(아직 저장한 곳이 없으면 그 밤 시작 자리에서)
            resultCheckpoint.gameObject.SetActive(!won);
            // 2026-12-26 Fable 7차 9번 「실패 화면 첫 단추 글자가 두 줄로 넘침」(9_1): 「체크포인트(밤 시작)에서 재시작」(17자, 28pt)이 단추 폭 340을 넘었다 → 짧게(약 290 · 240)
            resultCheckpoint.GetComponentInChildren<Text>().text = CheckpointData.Has ? "체크포인트에서 재시작" : "밤 시작에서 재시작";
            resultRestart.GetComponentInChildren<Text>().text = won ? (night ? "이 밤 다시" : "다시 플레이") : "처음부터 다시";
            SetActive(resultNext != null ? resultNext.gameObject : null, Chapters.ChapterRunner.CanGoNext);
        }

        static int Severity(GuardState s) => s == GuardState.Alert ? 3 : s == GuardState.Search ? 2 : s == GuardState.Suspicious ? 1 : 0;

        static string StateName(GuardState s)
        {
            switch (s)
            {
                case GuardState.Suspicious: return "의심";
                case GuardState.Alert: return "경보/추격";
                case GuardState.Search: return "수색";
                default: return "순찰";
            }
        }

        static string FormatTime(float t)
        {
            int m = Mathf.FloorToInt(t / 60f);
            return $"{m:00}:{t - m * 60f:00.0}";
        }

        // ================= 미니맵 텍스처(NavMesh) =================

        void BuildMapTexture()
        {
            int w = Mathf.CeilToInt((mapMax.x - mapMin.x) * mapPixelsPerMeter);
            int h = Mathf.CeilToInt((mapMax.y - mapMin.y) * mapPixelsPerMeter);
            var walk = new float[w * h];
            for (int i = 0; i < walk.Length; i++) walk[i] = -999f;
            var tri = NavMesh.CalculateTriangulation();
            var v = tri.vertices;
            var idx = tri.indices;
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                Vector3 a = v[idx[t]], b = v[idx[t + 1]], c = v[idx[t + 2]];
                Vector2 pa = ToPix(a), pb = ToPix(b), pc = ToPix(c);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))));
                int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))));
                int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
                float area = Edge(pa, pb, pc);
                if (Mathf.Abs(area) < 1e-5f) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        float w0 = Edge(pb, pc, p) / area, w1 = Edge(pc, pa, p) / area, w2 = Edge(pa, pb, p) / area;
                        if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue;
                        float hy = a.y * w0 + b.y * w1 + c.y * w2;
                        int k = y * w + x;
                        if (hy > walk[k]) walk[k] = hy;
                    }
            }
            // 2026-12-14 직접 플레이: 부두→야드 문(x −40.4, z −4.4)은 몸은 지나가는데 NavMesh가 끊겨(경로 x −41에서 끝) 지도에 길이 없었다 → 지도에만 칠한다
            foreach (var r in mapPassages)
            {
                Vector2 a = ToPix(new Vector3(r.xMin, 0f, r.yMin)), b = ToPix(new Vector3(r.xMax, 0f, r.yMax));
                for (int y = Mathf.Max(0, (int)a.y); y <= Mathf.Min(h - 1, (int)b.y); y++)
                    for (int x = Mathf.Max(0, (int)a.x); x <= Mathf.Min(w - 1, (int)b.x); x++)
                        if (walk[y * w + x] < -900f) walk[y * w + x] = 0f;
            }
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int k = y * w + x;
                    float hy = walk[k];
                    if (hy < -900f) { px[k] = new Color32(8, 11, 16, 215); continue; }
                    bool edge = false;
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) edge = true;
                    else if (walk[k - 1] < -900f || walk[k + 1] < -900f || walk[k - w] < -900f || walk[k + w] < -900f) edge = true;
                    float wx = mapMin.x + (x + 0.5f) / mapPixelsPerMeter;
                    Color32 c;
                    if (hy > 1.5f) c = new Color32(70, 100, 128, 235);          // 캣워크
                    else if (wx < -15.5f) c = new Color32(34, 44, 54, 225);     // 야드
                    else c = new Color32(30, 62, 72, 230);                      // 실내
                    if (edge) c = new Color32(95, 170, 190, 245);
                    px[k] = c;
                }
            mapTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "MinimapTex", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            mapTex.SetPixels32(px);
            mapTex.Apply(false, false);
        }

        Vector2 ToPix(Vector3 p) => new Vector2((p.x - mapMin.x) * mapPixelsPerMeter, (p.z - mapMin.y) * mapPixelsPerMeter);
        static float Edge(Vector2 a, Vector2 b, Vector2 c) => (c.x - a.x) * (b.y - a.y) - (c.y - a.y) * (b.x - a.x);

        // ================= 생성 =================

        void BuildCanvas()
        {
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Arial" }, 32); }
            catch { font = null; }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGO = new GameObject("UICanvas");
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            canvas.pixelPerfect = true; // 2026-12-22: 1920×1080이 아닌 화면에서는 글자가 반 픽셀 자리에 놓여 번졌다 → 화소 자리에 맞춘다
            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGO.AddComponent<GraphicRaycaster>();
            root = canvasGO.GetComponent<RectTransform>();

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            BuildHud();
            BuildTitle();
            BuildBriefing();
            BuildPause();
            BuildSettings();
            BuildResult();
            BuildPuzzles();
            BuildMakingOf();
            BuildCredits();
        }

        RectTransform NewRect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        RectTransform Stretch(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        Image NewImage(string name, Transform parent, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        Image Panel(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color c)
        {
            var rt = NewRect(name, parent, anchor, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        Text Label(Transform parent, string text, int size, Color color, TextAnchor align, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, FontStyle style = FontStyle.Normal)
        {
            var rt = NewRect("Text", parent, anchor, pivot, pos, box);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        Button MakeButton(Transform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size, UnityAction onClick)
        {
            var rt = NewRect("Button_" + text, parent, anchor, new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            var btn = rt.gameObject.AddComponent<Button>();
            var cb = btn.colors;
            cb.normalColor = ButtonColor;
            cb.highlightedColor = new Color(0.18f, 0.42f, 0.55f, 1f);
            cb.pressedColor = new Color(0.3f, 0.65f, 0.8f, 1f);
            cb.selectedColor = ButtonColor;
            cb.disabledColor = new Color(0.1f, 0.12f, 0.14f, 0.6f);
            btn.colors = cb;
            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            btn.onClick.AddListener(() => AudioManager.Click());
            // 마우스를 올렸을 때의 짧은 선택음(VARCO 소리가 있을 때만)
            var hover = rt.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { if (btn.interactable) VarcoSound.PlayUI("ui_select", 0.35f); });
            hover.triggers.Add(enter);
            btn.onClick.AddListener(onClick);
            var accent = NewImage("Accent", rt, Accent);
            var art = accent.rectTransform;
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.sizeDelta = new Vector2(5f, 0f);
            art.anchoredPosition = Vector2.zero;
            var t = Label(rt, text, 28, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            t.raycastTarget = false;
            return btn;
        }

        Slider MakeSlider(Transform parent, string label, float min, float max, float y, out Text valueText, UnityAction<float> onChange)
        {
            Label(parent, label, 26, Color.white, TextAnchor.MiddleLeft, new Vector2(0.5f, 1f), new Vector2(0f, 0.5f), new Vector2(-300f, y), new Vector2(260f, 40f));
            var res = new DefaultControls.Resources();
            var go = DefaultControls.CreateSlider(res);
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(-20f, y);
            rt.sizeDelta = new Vector2(260f, 22f);
            foreach (var img in go.GetComponentsInChildren<Image>(true))
            {
                if (img.name == "Background") img.color = new Color(0.12f, 0.16f, 0.2f);
                else if (img.name == "Fill") img.color = Accent;
                else if (img.name == "Handle") { img.color = Color.white; img.rectTransform.sizeDelta = new Vector2(18f, 0f); }
            }
            var s = go.GetComponent<Slider>();
            s.minValue = min;
            s.maxValue = max;
            var nav = s.navigation; nav.mode = Navigation.Mode.None; s.navigation = nav;
            s.onValueChanged.AddListener(onChange);
            valueText = Label(parent, "", 24, Accent, TextAnchor.MiddleLeft, new Vector2(0.5f, 1f), new Vector2(0f, 0.5f), new Vector2(260f, y), new Vector2(120f, 40f));
            return s;
        }

        GameObject Screen(string name, Color dim)
        {
            var rt = Stretch(name, root);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = dim;
            img.raycastTarget = true;
            rt.gameObject.SetActive(false);
            return rt.gameObject;
        }

        // ---------------- HUD ----------------

        void BuildHud()
        {
            var h = Stretch("HUD", root);
            hud = h.gameObject;
            Vector2 top = new Vector2(0.5f, 1f), mid = new Vector2(0.5f, 0.5f);

            // 탐지 게이지(위 가운데)
            gaugeFrameRt = Panel("GaugeFrame", h, top, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(GaugeWidth + 20f, 66f), SolidPanel).rectTransform; // 2027-01-01 「탐지 막대 안 흐린 얼룩」 = 뒤의 밝은 창문이 비친 것 → 불투명
            Panel("GaugeBack", h, top, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(GaugeWidth, 14f), new Color(0.045f, 0.06f, 0.075f, 1f));
            gaugeFill = Panel("GaugeFill", h, top, new Vector2(0f, 1f), new Vector2(-GaugeWidth * 0.5f, -24f), new Vector2(0f, 14f), GuardAI.ColorFor(GuardState.Patrol));
            gaugeFillRect = gaugeFill.rectTransform;
            gaugeLabel = Label(h, "탐지 0%", 26, Color.white, TextAnchor.MiddleCenter, top, new Vector2(0.5f, 1f), new Vector2(0f, -41f), new Vector2(GaugeWidth, 34f));

            // 배너(토스트)
            var bannerBg = Panel("Banner", h, top, new Vector2(0.5f, 1f), new Vector2(0f, -94f), new Vector2(900f, 54f), SolidPanel);
            bannerRt = bannerBg.rectTransform;
            bannerGroup = bannerBg.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerText = Label(bannerBg.transform, "", 26, new Color(0.55f, 1f, 0.75f), TextAnchor.MiddleCenter, mid, mid, Vector2.zero, new Vector2(880f, 44f));

            // 숨통 끊기 남은 시간 막대(화면 가운데 아래): 쳐내거나 베어 무너진 경비가 있는 동안만
            var finBack = Panel("FinisherBar", h, mid, mid, new Vector2(440f, -110f), new Vector2(FinBarWidth + 8f, 40f), PanelColor); // 2027-01-01 「안내 띠가 주인공 위에 쌓임」: 화면 가운데 → 오른쪽 옆
            finBar = finBack.gameObject;
            Label(finBack.transform, "<color=#FF7060>[E]</color> 숨통 끊기", 20, Color.white, TextAnchor.MiddleCenter, mid, mid, new Vector2(0f, 7f), new Vector2(FinBarWidth, 24f));
            var finFill = Panel("FinisherFill", finBack.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(4f, 4f), new Vector2(FinBarWidth, 8f), new Color(1f, 0.44f, 0.38f, 1f));
            finFillRt = finFill.rectTransform;
            finBar.SetActive(false);
            // 뒤에서 다가오는 경비 경고(화면 가운데 아래)
            behindWarnBg = Panel("BehindWarnBg", h, mid, mid, new Vector2(480f, -170f), new Vector2(360f, 38f), PanelColor);
            behindWarnBg.enabled = false;
            behindWarn = Label(h, "", 24, new Color(1f, 0.45f, 0.3f), TextAnchor.MiddleCenter, mid, mid, new Vector2(480f, -170f), new Vector2(520f, 34f), FontStyle.Bold);
            // 2026-12-27 Fable 9차 4번 「이유 없는 피해」: 맞은 쪽을 가리키는 빨간 표시(화면 가운데 둘레, 1.2초)
            hurtDir = Label(h, "", 46, new Color(1f, 0.25f, 0.2f), TextAnchor.MiddleCenter, mid, mid, Vector2.zero, new Vector2(80f, 60f), FontStyle.Bold);

            // 미니맵(오른쪽 위) + 현재 목표
            float mmW = 350f, mmH = mmW * (mapMax.y - mapMin.y) / (mapMax.x - mapMin.x);
            minimapFrameRt = Panel("MinimapFrame", h, Vector2.one, Vector2.one, new Vector2(-16f, -16f), new Vector2(mmW + 12f, mmH + 60f), PanelColor).rectTransform; // 범례 줄까지 바탕을 깐다(뒤 간판 글자와 섞이던 문제, 2026-12-11)
            var mmRt = NewRect("Minimap", h, Vector2.one, Vector2.one, new Vector2(-22f, -22f), new Vector2(mmW, mmH));
            minimap = mmRt.gameObject.AddComponent<RawImage>();
            minimap.raycastTarget = false;
            minimapRect = mmRt;
            mmGoal = Label(mmRt, "◆", 22, new Color(0.3f, 1f, 0.55f), TextAnchor.MiddleCenter, Vector2.zero, mid, Vector2.zero, new Vector2(30f, 30f)).rectTransform;
            mmExtract = Label(mmRt, "◎", 24, new Color(0.3f, 1f, 0.55f), TextAnchor.MiddleCenter, Vector2.zero, mid, Vector2.zero, new Vector2(30f, 30f)).rectTransform;
            mmPlayer = Label(mmRt, "▲", 20, Accent, TextAnchor.MiddleCenter, Vector2.zero, mid, Vector2.zero, new Vector2(26f, 26f), FontStyle.Bold).rectTransform;
            legendRt = Label(h, "◆ 목표  ▲ 나  ◇ 본 경비", 27, new Color(0.82f, 0.9f, 0.94f), TextAnchor.UpperRight, Vector2.one, Vector2.one, new Vector2(-22f, -mmH - 26f), new Vector2(mmW, 40f)).rectTransform;
            legendRt.GetComponent<Text>().horizontalOverflow = HorizontalWrapMode.Overflow; // 줄이 바뀌어 목표 칸을 덮지 않게
            // 2026-12-12: 목표 칸은 위에 붙이고 글 길이만큼 아래로 늘린다. 예전엔 높이 78 고정 + 가운데 정렬이라
            // "코드 조각" 줄이 붙어 네 줄이 되면 글이 위로 넘쳐 '현재 목표'가 지도 범례 밑에 깔렸다
            var objBg = Panel("ObjectiveFrame", h, Vector2.one, Vector2.one, new Vector2(-16f, -mmH - 82f), new Vector2(mmW + 12f, ObjectiveMinHeight), PanelColor);
            objectiveFrame = objBg.rectTransform;
            objectiveText = Label(objBg.transform, "", 30, Color.white, TextAnchor.UpperLeft, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(mmW - 10f, 70f));

            // 상태·던질 물건(왼쪽 아래)
            var stBg = Panel("StatusFrame", h, Vector2.zero, Vector2.zero, new Vector2(16f, 16f), new Vector2(1240f, StatusWithHint), PanelColor);
            statusFrameRt = stBg.rectTransform;
            statusText = Label(stBg.transform, "", 30, Color.white, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -7f), new Vector2(1220f, 42f));
            throwText = Label(stBg.transform, "", 30, Color.white, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -57f), new Vector2(1220f, 42f));

            // 2026-12-26 Fable 4차 2번: 곧 들킬 때(GuardAI.SpotWarning) 화면 네 가장자리에 붉은 띠
            spotEdges = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var e = Panel("SpotEdge" + i, h, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(1f, 0.16f, 0.1f, 0f));
                var rt = e.rectTransform;
                rt.anchorMin = i == 1 ? new Vector2(1f, 0f) : Vector2.zero;
                rt.anchorMax = i == 0 ? new Vector2(0f, 1f) : i == 3 ? new Vector2(1f, 0f) : Vector2.one;
                if (i == 2) rt.anchorMin = new Vector2(0f, 1f);
                rt.pivot = i == 0 ? new Vector2(0f, 0.5f) : i == 1 ? new Vector2(1f, 0.5f) : i == 2 ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = i < 2 ? new Vector2(SpotEdgeWidth, 0f) : new Vector2(0f, SpotEdgeWidth);
                rt.SetAsFirstSibling();
                spotEdges[i] = e; e.gameObject.SetActive(false);
            }

            // 체력(상태 위, 전투 중이거나 다쳤을 때만)
            var hpBg = Panel("HealthFrame", h, Vector2.zero, Vector2.zero, new Vector2(16f, 124f), new Vector2(420f, 30f), PanelColor); // 2027-01-01 사용자 「체력바도 너무 촌스러우니까」: 굵은 초록 막대 → 얇은 상아색 막대(낮을 때만 옅은 붉은색), 경비 머리 위 칸 막대와 같은 색
            hpFrame = hpBg.gameObject;
            Panel("HealthBack", hpBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(HpBarWidth, 6f), new Color(1f, 1f, 1f, 0.1f));
            hpFill = Panel("HealthFill", hpBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(HpBarWidth, 6f), HpIvory);
            hpLabel = Label(hpBg.transform, "", 24, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(96f, 32f), FontStyle.Bold);
            // 2026-12-27 Fable 9차 8번 「체력이 전투 밖에서 60%까지만 회복(표시가 없음)」: 회복 상한에 닿으면 막대 빈 칸에 짧은 설명
            // 2026-12-27 1차 실행판 확인 1/33_2 「쉬어도 60%까지 글씨가 너무 작음」: 막대 안 16 → 막대 칸 오른쪽 바깥에 24 굵게 + 어두운 테두리(밝은 바닥 위에서도 읽히게)
            hpNote = Label(hpBg.transform, "", 24, new Color(1f, 0.86f, 0.55f), TextAnchor.MiddleLeft, new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(260f, 34f), FontStyle.Bold);
            hpNote.horizontalOverflow = HorizontalWrapMode.Overflow;
            { var ol = hpNote.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0f, 0f, 0f, 0.85f); ol.effectDistance = new Vector2(1.5f, -1.5f); }
            // 2026-12-27 Fable 9차 3번: 막기 버티기 막대(체력 막대 바로 아래, 막는 중이거나 덜 찼을 때만)
            blockBack = Panel("BlockBack", hpBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, -8f), new Vector2(HpBarWidth, 3f), new Color(1f, 1f, 1f, 0.07f));
            blockFill = Panel("BlockFill", hpBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, -8f), new Vector2(HpBarWidth, 3f), HpGuard);
            // 2026-12-28 Fable 10차: 구르기 게이지 막대(막기 막대 아래, 전투 중 덜 찼을 때만). 한 번 구를 몫 아래면 붉게
            dodgeBack = Panel("DodgeBack", hpBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, -12f), new Vector2(HpBarWidth, 2f), new Color(1f, 1f, 1f, 0.07f));
            dodgeFill = Panel("DodgeFill", hpBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, -12f), new Vector2(HpBarWidth, 2f), HpDodge);

            // 안내 문구·무전 자막(아래 가운데)
            // 2026-12-12: 무전 자막 아래끝 132 → 158. 전투 체력 칸(16~436, 104~148)과 자막 상자 왼쪽 아래가 겹쳤다. 안내 문구도 그만큼 올린다
            // 2026-12-25 Fable 2차 10번 「큰 [E] 암살 글자를 탐지 막대 아래로」: 주인공 옆(아래 가운데 오른쪽) → 위 가운데 탐지 막대 칸(위끝 −14 ~ −80) 바로 아래
            promptText = Label(h, "", 32, new Color(1f, 0.92f, 0.5f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -196f), new Vector2(1000f, 96f), FontStyle.Bold);
            promptText.horizontalOverflow = HorizontalWrapMode.Overflow;
            // 2026-12-25 Fable 3차 버그 「[E] 암살이 잘린 큰 글씨」「[F] 끌기가 다른 안내 줄과 겹침」: 큰 글씨(54)가 높이 64 칸에서 잘렸고, 칸(위 −58~−122)이 배너(위 −88~−142)와 겹쳤다
            //   → 배너 아래(가운데 −196, 높이 96)로 내리고 세로로 넘쳐도 그린다
            promptText.verticalOverflow = VerticalWrapMode.Overflow;
            // (예전) 2026-12-21: 주인공 몸(화면 가운데 아래)을 덮지 않게 몸 오른쪽 옆에 둔다 // 무전 자막(위끝 246)과 띄움
            var radioBg = Panel("Radio", h, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 158f), new Vector2(1300f, 92f), new Color(0.015f, 0.03f, 0.025f, 0.97f)); // 2026-12-11 이야기 대사·기록 조각이 두 줄까지(1100×64 → 1240×88)
            radioRt = radioBg.rectTransform;
            radioGroup = radioBg.gameObject.AddComponent<CanvasGroup>();
            radioGroup.alpha = 0f;
            var rIcon = Panel("RadioIcon", radioBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(6f, 92f), new Color(0.4f, 1f, 0.5f));
            rIcon.raycastTarget = false;
            radioText = Label(radioBg.transform, "", 28, new Color(0.85f, 1f, 0.88f), TextAnchor.MiddleCenter, mid, mid, new Vector2(4f, 0f), new Vector2(1240f, 88f));

            // 이야기 카드(금고 반전, 위 가운데) · 결말 선택 창(가운데) — 2026-12-11 STORY.md 2판
            // 2026-12-27 Fable 9차 8번 「시작 이야기 상자가 화면 가운데를 가림」(본판/밤1/1): 위 가운데 → 왼쪽 위(탐지 막대 아래 줄)
            var card = Panel("StoryCard", h, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -100f), new Vector2(940f, 330f), new Color(0.05f, 0.05f, 0.06f, 0.97f));
            storyRt = card.rectTransform;
            cardOwner = this;
            storyGroup = card.gameObject.AddComponent<CanvasGroup>();
            storyGroup.alpha = 0f;
            var cardAccent = Panel("CardAccent", card.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(8f, 0f), new Color(1f, 0.62f, 0.78f)).rectTransform;
            cardAccent.anchorMin = Vector2.zero; cardAccent.anchorMax = new Vector2(0f, 1f); // 카드 높이를 따라간다
            // 기록 카드 그림(이야기 6판 「벨로스 기밀 보관 #0417 — 아르고스 원본 로그」): 로그 출력지 + 줄 + 빨간 「폐기」 도장
            var photo = Panel("Photo", card.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-40f, 0f), new Vector2(200f, 250f), new Color(0.86f, 0.86f, 0.83f, 1f));
            photo.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -4f);
            storyPhoto = photo.gameObject;
            Label(photo.transform, "ARGOS #0417", 20, new Color(0.14f, 0.2f, 0.28f), TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(180f, 30f), FontStyle.Bold);
            for (int i = 0; i < 6; i++)
                Panel("Ink", photo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f + (i % 2) * 6f, -56f - i * 26f), new Vector2(i == 5 ? 110f : 150f - (i % 3) * 16f, 3f), new Color(0.15f, 0.16f, 0.18f, 0.75f));
            var stamp = Panel("Stamp", photo.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 18f), new Vector2(58f, 58f), new Color(0.78f, 0.12f, 0.08f, 0.85f));
            stamp.rectTransform.pivot = new Vector2(1f, 0f);
            Label(stamp.transform, "폐기", 18, new Color(1f, 0.92f, 0.85f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58f, 58f), FontStyle.Bold);
            storyTitle = Label(card.transform, "", 30, new Color(1f, 0.62f, 0.78f), TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -26f), new Vector2(650f, 40f), FontStyle.Bold);
            storyBody = Label(card.transform, "", 24, Color.white, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -76f), new Vector2(660f, 240f));

            var ch = Panel("EndingChoice", h, mid, mid, new Vector2(0f, 40f), new Vector2(1000f, 380f), new Color(0.03f, 0.04f, 0.06f, 0.95f));
            ch.raycastTarget = true;
            choiceWin = ch.gameObject;
            Label(ch.transform, "탈출 지점", 40, new Color(1f, 0.62f, 0.78f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(900f, 56f), FontStyle.Bold);
            Label(ch.transform, "마더의 오토바이가 시동을 켠 채 기다린다.\n품 안에는 그날 밤의 원본 로그. 폐기까지 <b>6시간</b>.", 28, new Color(0.88f, 0.92f, 0.95f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(920f, 90f));
            MakeButton(ch.transform, "[1] 마더에게 맡긴다", new Vector2(0.5f, 0f), new Vector2(-235f, 80f), new Vector2(430f, 72f), () => GameManager.Instance?.ChooseEnding(1));
            MakeButton(ch.transform, "[2] 모두에게 공개한다", new Vector2(0.5f, 0f), new Vector2(235f, 80f), new Vector2(430f, 72f), () => GameManager.Instance?.ChooseEnding(2));
            choiceWin.SetActive(false);

            // 도움말(왼쪽 가운데)
            var tutBg = Panel("Tutorial", h, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -156f), new Vector2(700f, 130f), new Color(0.02f, 0.05f, 0.075f, 1f)); // 2027-01-01: 뒤 불빛이 글자 위 붉은 줄처럼 비쳤다 → 불투명
            tutorialRt = tutBg.rectTransform;
            tutorialGroup = tutBg.gameObject.AddComponent<CanvasGroup>();
            tutorialGroup.alpha = 0f;
            tutAccentRt = Panel("TutAccent", tutBg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(6f, 130f), new Color(1f, 0.85f, 0.3f)).rectTransform;
            tutorialText = Label(tutBg.transform, "", 26, Color.white, TextAnchor.MiddleLeft, mid, mid, new Vector2(6f, 0f), new Vector2(670f, 124f));

            BuildPhotoCard(h);
            BuildNoteCard(h); // 쪽지 카드(오른쪽 가운데, 2026-12-14)
            BuildGoalGuide(h);
        }

        void MakeIndicator()
        {
            var rt = NewRect("Indicator", hud.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(48f, 48f));
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.65f);
            bg.raycastTarget = false;
            var bar = Panel("Bar", rt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(48f, 4f), Color.white);
            var sym = Label(rt, "?", 32, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(48f, 36f), FontStyle.Bold);
            var dist = Label(rt, "", 22, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, -28f), new Vector2(80f, 28f));
            indicators.Add(rt);
            indicatorBars.Add(bar);
            indicatorSymbols.Add(sym);
            indicatorDistances.Add(dist);
        }

        // ---------------- 타이틀 ----------------

        static Sprite fadeSprite;
        static Sprite HorizontalFadeSprite()
        {
            if (fadeSprite != null) return fadeSprite;
            const int W = 256;
            var tex = new Texture2D(W, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int x = 0; x < W; x++)
            {
                float u = x / (W - 1f);
                float a = u < 0.45f ? 0.72f : 0.72f * Mathf.SmoothStep(1f, 0f, (u - 0.45f) / 0.55f);
                for (int y = 0; y < 4; y++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            fadeSprite = Sprite.Create(tex, new Rect(0, 0, W, 4), new Vector2(0.5f, 0.5f));
            return fadeSprite;
        }

        void BuildTitle()
        {
            titleScreen = Screen("TitleScreen", new Color(0f, 0.01f, 0.03f, 0.35f));
            var t = titleScreen.transform;
            var left = new Vector2(0f, 0.5f);
            // 2026-12-16: 예전 판은 860px에서 딱 끊겨 화면에 세로 경계선이 보였다 → 왼쪽 진하고 오른쪽으로 서서히 사라지는 그러데이션
            var shade = Panel("TitleShade", t, left, left, Vector2.zero, new Vector2(1250f, 1400f), new Color(0f, 0.02f, 0.05f, 1f));
            shade.sprite = HorizontalFadeSprite();
            // 2026-12-22 평가 "제목 화면 설명 줄이 배경에 묻힌다": 설명 줄 뒤를 어두운 띠로 받친다
            var lineBack = Panel("TitleLineBack", t, left, left, new Vector2(96f, 84f), new Vector2(1500f, 124f), new Color(0f, 0.012f, 0.03f, 0.95f));
            lineBack.sprite = HorizontalFadeSprite(); // 글이 끝나는 곳까지는 진하고 그 너머로 서서히 사라진다(가장자리 선이 안 보이게)
            Label(t, "GHOST-7", 96, Accent, TextAnchor.MiddleLeft, left, left, new Vector2(120f, 250f), new Vector2(1000f, 120f), FontStyle.Bold);
            Label(t, "7번 창고", 36, Color.white, TextAnchor.MiddleLeft, left, left, new Vector2(126f, 165f), new Vector2(900f, 50f));
            Label(t, "오늘 밤 되찾을 것은 단 하나, 지워지기 전의 그날 밤 기록.", 28, new Color(0.86f, 0.92f, 0.95f), TextAnchor.MiddleLeft, left, left, new Vector2(126f, 118f), new Vector2(900f, 34f));
            Label(t, "경비는 당신의 행동을 기억한다. 같은 길은 두 번 통하지 않는다.", 28, new Color(1f, 0.74f, 0.86f), TextAnchor.MiddleLeft, left, left, new Vector2(126f, 84f), new Vector2(900f, 34f), FontStyle.Italic);
            string rec = Challenges.TitleLine();
            if (rec != "") Label(t, rec, 24, new Color(1f, 0.85f, 0.35f), TextAnchor.MiddleLeft, left, left, new Vector2(126f, 48f), new Vector2(900f, 30f));
            var gm = GameManager.Instance;
            // 2026-12-16 사흘 밤: 이어 하기(저장 있을 때) · 새 작전 · 밤 고르기
            float by = -10f;
            var cd = Chapters.ChapterRunner.Data;
            if (Chapters.ChapterRunner.HasSave && cd.next >= 2 && cd.next <= 3)
            {
                MakeButton(t, "이어 하기 — " + (cd.next == 2 ? "둘째 밤" : "마지막 밤"), left, new Vector2(126f + 190f, by), new Vector2(380f, 62f), () => { Chapters.ChapterRunner.ContinueCampaign(); GameManager.Instance?.OpenBriefing(); });
                by -= 72f;
            }
            MakeButton(t, Chapters.ChapterRunner.HasSave && cd.next >= 2 ? "새 작전(처음부터)" : "작전 시작", left, new Vector2(126f + 190f, by), new Vector2(380f, 62f), () => { Chapters.ChapterRunner.NewCampaign(); GameManager.Instance?.OpenBriefing(); });
            by -= 72f;
            MakeButton(t, "밤 고르기", left, new Vector2(126f + 190f, by), new Vector2(380f, 62f), () => nightSelectOpen = true);
            by -= 72f;
            // 2026-12-27 10차 튜토리얼: 기본 조작 연습 다시 보기(첫째 밤 연습 판, 저장 · 기록을 건드리지 않고 끝나면 타이틀로)
            // 2027-01-01 사용자 「튜토리얼을 메뉴에서 따로 만들기보다 게임 시작하면」: 「조작 연습」 단추를 뺐다. 연습은 첫째 밤 시작에 열린다(TutorialStage.Wait)
            BuildNightSelect(t);
            // 2026-12-14 사용자 "제작과정 게임에서 안보이게 해": 제작 공정 갤러리 입구를 모두 뺐다(갤러리 코드는 OpenGallery로 남김)
            MakeButton(t, "설정", left, new Vector2(126f + 190f, by), new Vector2(380f, 62f), () => { settingsOpen = true; RefreshSettingsControls(); });
            by -= 72f;
            // 2026-12-14 사용자 "크래딧같이 어떻게 만들었는지를 게임내에서 알수있게 하지마": 크레딧 버튼과 화면 아래 제작 표기 줄(CreditLine)을 뺐다
            MakeButton(t, "종료", left, new Vector2(126f + 190f, by), new Vector2(380f, 62f), () => GameManager.Instance?.QuitGame());
        }

        // ---------------- 밤 고르기(2026-12-16) ----------------

        bool nightSelectOpen;
        GameObject nightSelect;

        /// <summary>시험용: 밤 고르기 창 열기</summary>
        public void OpenNightSelect() { nightSelectOpen = true; }

        void BuildNightSelect(Transform title)
        {
            var c = new Vector2(0.5f, 0.5f);
            var frame = Panel("NightSelect", title, c, c, new Vector2(300f, -20f), new Vector2(760f, 560f), PanelColor);
            nightSelect = frame.gameObject;
            var f = frame.transform;
            Vector2 top = new Vector2(0.5f, 1f);
            Label(f, "밤 고르기", 44, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -50f), new Vector2(600f, 60f), FontStyle.Bold);
            var d = Chapters.ChapterRunner.Data;
            for (int i = 1; i <= 3; i++)
            {
                var id = (Chapters.ChapterId)i;
                bool open = Chapters.ChapterRunner.Unlocked(id);
                bool cleared = i < d.next;
                string info = !open ? "  (잠김)" : cleared
                    ? $"  · 죽임 {d.kills[i]} · 기절 {d.knockouts[i]}" + (d.bestTime[i] > 0f ? $" · 최고 {FormatTime(d.bestTime[i])}" : "")
                    : "  · 다음 밤";
                var b = MakeButton(f, Chapters.ChapterRunner.Title(id) + info, top, new Vector2(0f, -70f - i * 92f), new Vector2(660f, 74f),
                    () => { Chapters.ChapterRunner.PlayNight(id); nightSelectOpen = false; GameManager.Instance?.OpenBriefing(); });
                b.interactable = open;
            }
            Label(f, "이미 지난 밤을 다시 하면 연습입니다(저장된 진행은 바뀌지 않음)", 22, new Color(0.65f, 0.75f, 0.8f), TextAnchor.MiddleCenter, top, top, new Vector2(0f, -400f), new Vector2(700f, 30f));
            MakeButton(f, "닫기", new Vector2(0.5f, 0f), new Vector2(0f, 56f), new Vector2(300f, 60f), () => nightSelectOpen = false);
            nightSelect.SetActive(false);
        }

        // ---------------- 브리핑 ----------------

        string briefingFinalStory;
        Text briefingBody, briefingGoalMark, briefingExtractMark, briefingStartMark;
        int briefingShown = -1;

        /// <summary>2026-12-16 사흘 밤: 브리핑 이야기 · 목표 · 지도 표시를 지금 밤에 맞춘다</summary>
        void UpdateBriefingNight()
        {
            if (briefingBody == null) return;
            var id = Chapters.ChapterRunner.Active;
            int key = (int)id * 2 + (Chapters.ChapterRunner.FromMenu ? 1 : 0);
            if (key == briefingShown) return;
            briefingShown = key;
            briefingBody.text = Chapters.ChapterRunner.BriefingStory() ?? briefingFinalStory;
            if (briefingTitle != null) briefingTitle.text = Chapters.ChapterRunner.FromMenu ? "작전 브리핑 · " + Chapters.ChapterRunner.Title(id) : "작전 브리핑";
            if (briefingGoalMark != null)
            {
                bool fin = Chapters.ChapterRunner.IsFinal;
                briefingGoalMark.text = fin ? "◆ 기록 금고" : id == Chapters.ChapterId.Night1Yard ? "◆ 크레인 7 기록판" : "◆ 경비실 사물함";
                var w = fin ? goalPosition + new Vector3(0f, 0f, 1.8f) : Chapters.ChapterRunner.ObjectivePos + (id == Chapters.ChapterId.Night2Hall ? new Vector3(-1.5f, 0f, -2.6f) : new Vector3(0f, 0f, 1.8f)); // 둘째 밤: 「사무동」 글자와 겹치지 않게 아래로
                PlaceMark(briefingGoalMark, MapPos(w, briefingMapSize));
            }
            // 시작 · 탈출 표시: 밤마다 시작 자리와 돌아갈 자리가 다르다(메뉴로 들어온 판만)
            if (briefingExtractMark != null && briefingStartMark != null)
            {
                bool menu = Chapters.ChapterRunner.FromMenu;
                Vector3 ex = menu && id == Chapters.ChapterId.Night2Hall ? Chapters.NightLayout.Night2Start : extractPosition;
                Vector3? st = !menu ? (Vector3?)null : id == Chapters.ChapterId.Night1Yard ? Chapters.NightLayout.Night1Start : id == Chapters.ChapterId.Night3Vault ? Chapters.NightLayout.Night3Start : (Vector3?)null;
                briefingExtractMark.text = !menu ? "◎ 시작·탈출" : id == Chapters.ChapterId.Night2Hall ? "◎ 시작·복귀" : id == Chapters.ChapterId.Night1Yard ? "◎ 복귀(오토바이)" : "◎ 탈출(오토바이)";
                PlaceMark(briefingExtractMark, MapPos(ex + new Vector3(3f, 0f, -2.6f), briefingMapSize));
                briefingStartMark.transform.parent.gameObject.SetActive(st.HasValue);
                if (st.HasValue) PlaceMark(briefingStartMark, MapPos(st.Value + new Vector3(0f, 0f, 2f), briefingMapSize));
            }
        }

        /// <summary>받침 위 지도 표시: 받침(부모)을 옮기고 너비를 글에 맞춘다</summary>
        static void PlaceMark(Text t, Vector2 pos)
        {
            var plate = (RectTransform)t.transform.parent;
            plate.anchoredPosition = pos;
            plate.sizeDelta = new Vector2(t.preferredWidth + 14f, 28f);
        }

        /// <summary>브리핑 핵심 3줄(왜 · 할 일 · 돌아올 곳). 밤마다의 문구는 ChapterRunner.BriefingStory</summary>
        public static string ThreeLines(string why, string todo, string back) =>
            why + "\n<size=22> </size>\n<color=#7CFFB0><b>1</b></color>  " + todo + "\n<size=22> </size>\n<color=#7CFFB0><b>2</b></color>  " + back;

        Text briefingTitle;
        Vector2 briefingMapSize;

        void BuildBriefing()
        {
            briefingScreen = Screen("BriefingScreen", new Color(0f, 0.01f, 0.03f, 0.94f)); // 선형 색 공간이라 0.8은 눈에 절반만 어두워 보였다
            var t = briefingScreen.transform;
            var c = new Vector2(0.5f, 0.5f);
            var frame = Panel("BriefingFrame", t, c, c, Vector2.zero, new Vector2(1640f, 740f), PanelColor);
            var f = frame.transform;
            Vector2 tl = new Vector2(0f, 1f);
            briefingTitle = Label(f, "작전 브리핑", 52, Accent, TextAnchor.UpperLeft, tl, tl, new Vector2(50f, -36f), new Vector2(800f, 70f), FontStyle.Bold);
            // 2026-12-13 사용자 지시 "작전브리핑 좀 더 축약해서 필요한 것만, 나머지는 직접 알아가게"
            // 2026-12-22 평가 "작은 글씨로 꽉 찬 한 화면" → 핵심 3줄(왜 · 할 일 · 돌아올 곳)만 크게. 배경 이야기는 시작 카드 · 무전, 조작은 현장 도움말과 일시정지 조작표에 있다
            briefingFinalStory = ThreeLines("사고 원본 기록이 <color=#FFE0A0>아침 9시</color>에 폐기된다.", "북동쪽 서버실 금고에서 <b>원본 기록</b>을 꺼낸다.", "서쪽 부두 <b>오토바이</b>로 탈출한다.");
            float mw = 780f, mh = mw * (mapMax.y - mapMin.y) / (mapMax.x - mapMin.x);
            briefingBody = Label(f, briefingFinalStory, 38, Color.white, TextAnchor.UpperLeft, tl, tl, new Vector2(50f, -146f), new Vector2(1640f - mw - 150f, mh));
            briefingMapSize = new Vector2(mw, mh);
            var mapRt = NewRect("BriefingMap", f, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-50f, -120f), new Vector2(mw, mh));
            var ri = mapRt.gameObject.AddComponent<RawImage>();
            ri.raycastTarget = false;
            System.Action<string, Vector3, Color, int> mark = (txt, w, col, size) =>
            {
                var lt = Label(mapRt, txt, size, col, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(0.5f, 0.5f), MapPos(w, new Vector2(mw, mh)), new Vector2(200f, 30f), FontStyle.Bold);
                lt.horizontalOverflow = HorizontalWrapMode.Overflow;
            };
            Color zone = new Color(0.85f, 0.92f, 1f, 0.9f);
            mark("야드", new Vector3(-27f, 0f, 1f), zone, 26);
            mark("메인 홀", new Vector3(0f, 0f, 2f), zone, 26);
            // 2026-12-21: 「사무동」 · 「서버실」 글이 벽 선과 겹쳐 읽기 어려웠다 → 어두운 받침 판 위에 올린다(색은 zone 그대로)
            System.Action<string, Vector3, Color, int> zonePlate = (txt, w, col, size) =>
            {
                var plate = Panel("ZonePlate", mapRt, Vector2.zero, new Vector2(0.5f, 0.5f), MapPos(w, new Vector2(mw, mh)), new Vector2(96f, 30f), new Color(0.02f, 0.04f, 0.05f, 0.88f));
                var lt = Label(plate.transform, txt, size, col, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 26f), FontStyle.Bold);
                lt.horizontalOverflow = HorizontalWrapMode.Overflow;
            };
            zonePlate("사무동", new Vector3(-6f, 0f, 16.8f), zone, 22);
            zonePlate("서버실", new Vector3(10.5f, 0f, 14f), zone, 22);
            // 2026-12-13: 들어가는 길(환기구 · 하역문 · 사무동 문 · 덕트 · 캣워크)은 지도에서 뺐다 — 현장에서 찾는다
            // 2026-12-21 재검사: 녹색 표시 글이 지도의 벽 선 · 상자 테두리 위에 걸쳐 읽기 어려웠다 → 어두운 받침 위에 올린다
            System.Func<string, Vector3, Color, Text> plateMark = (txt, w, col) =>
            {
                var plate = Panel("MarkPlate", mapRt, Vector2.zero, new Vector2(0.5f, 0.5f), MapPos(w, new Vector2(mw, mh)), new Vector2(120f, 24f), new Color(0.02f, 0.04f, 0.05f, 0.82f));
                var lt = Label(plate.transform, txt, 20, col, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 24f), FontStyle.Bold);
                lt.horizontalOverflow = HorizontalWrapMode.Overflow;
                return lt;
            };
            briefingGoalMark = plateMark("◆ 기록 금고", goalPosition + new Vector3(0f, 0f, 1.8f), new Color(0.3f, 1f, 0.55f));
            briefingExtractMark = plateMark("◎ 시작·탈출", extractPosition + new Vector3(3f, 0f, -2.6f), new Color(0.3f, 1f, 0.55f));
            briefingStartMark = plateMark("▲ 시작", extractPosition, new Color(0.35f, 0.85f, 1f));
            briefingStartMark.transform.parent.gameObject.SetActive(false);
            MakeButton(f, "작전 개시", new Vector2(1f, 0f), new Vector2(-50f - 170f, 70f), new Vector2(340f, 70f), () => { if (!Chapters.Interlude.IsShowing) GameManager.Instance?.StartMission(); }); // 2026-12-26 Fable 7차 11번 「분식집 장면 중에 작전이 흐름」(85): 장면이 떠 있는 동안은 눌러도 시작하지 않는다
            MakeButton(f, "뒤로", new Vector2(1f, 0f), new Vector2(-50f - 340f - 30f - 110f, 70f), new Vector2(220f, 70f), () => GameManager.Instance?.BackToTitleScreen());
        }

        // ---------------- 일시정지 ----------------

        void BuildPause()
        {
            pauseScreen = Screen("PauseScreen", new Color(0f, 0f, 0f, 0.93f)); // 0.55는 뒤의 노란 구역 표지 · 전등이 글자 위로 비쳤다(선형 색 공간)
            var c = new Vector2(0.5f, 0.5f);
            var f = Panel("PauseFrame", pauseScreen.transform, c, c, new Vector2(-310f, 0f), new Vector2(560f, 640f), PanelColor).transform; // 크레딧 버튼을 빼며 한 칸(80) 줄임
            Vector2 top = new Vector2(0.5f, 1f);
            Label(f, "일시정지", 48, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -34f), new Vector2(500f, 70f), FontStyle.Bold);
            MakeButton(f, "계속하기", top, new Vector2(0f, -150f), new Vector2(420f, 64f), () => GameManager.Instance?.Resume());
            MakeButton(f, "설정", top, new Vector2(0f, -230f), new Vector2(420f, 64f), () => { settingsOpen = true; RefreshSettingsControls(); });
            pauseCheckpoint = MakeButton(f, "체크포인트에서 재시작", top, new Vector2(0f, -310f), new Vector2(420f, 64f), () => GameManager.Instance?.Restart());
            MakeButton(f, "처음부터 다시", top, new Vector2(0f, -390f), new Vector2(420f, 64f), () => GameManager.Instance?.RestartFromBeginning());
            // 2026-12-14: 크레딧(제작 도구·공정 글) 버튼을 뺐다
            MakeButton(f, "타이틀로", top, new Vector2(0f, -470f), new Vector2(420f, 64f), () => GameManager.Instance?.QuitToTitle());
            // 2026-12-20: 조작표 한 장. 브리핑은 짧게 두고, 들킨 순간 무엇을 눌러야 하는지는 여기서 언제든 본다
            var kf = Panel("PauseControls", pauseScreen.transform, c, c, new Vector2(310f, 0f), new Vector2(600f, 640f), PanelColor).transform;
            Label(kf, "조작", 34, Accent, TextAnchor.MiddleLeft, top, top, new Vector2(0f, -34f), new Vector2(520f, 50f), FontStyle.Bold);
            float ky = -96f;
            foreach (var (head, rows) in new[]
            {
                ("움직임", new[] { ("WASD", "이동"), ("Shift", "달리기(소리가 크다)"), ("Ctrl / C", "앉기"), ("Space", "뛰어넘기 · 올라가기") }),
                ("숨어서", new[] { ("E", "등 뒤 암살(죽임) · 살펴보기"), ("F", "쓰러진 경비 끌기"), ("Z", "휘파람으로 부르기"), ("Q", "고스트 비전"), ("Tab", "위에서 보기") }),
                ("들켰을 때", new[] { ("좌클릭", "베기(기절)"), ("우클릭", "막기 · 직전에 누르면 반격"), ("Space", "구르기"), ("E", "비틀거리는 경비 숨통 끊기(죽임)") }),
            })
            {
                Label(kf, head, 23, new Color(1f, 0.78f, 0.5f), TextAnchor.MiddleLeft, top, top, new Vector2(0f, ky), new Vector2(520f, 28f), FontStyle.Bold); ky -= 32f;
                foreach (var (key, what) in rows)
                {
                    Label(kf, key, 22, new Color(0.6f, 1f, 0.8f), TextAnchor.MiddleLeft, top, top, new Vector2(-200f, ky), new Vector2(120f, 28f), FontStyle.Bold);
                    Label(kf, what, 22, Color.white, TextAnchor.MiddleLeft, top, top, new Vector2(76f, ky), new Vector2(400f, 28f)); ky -= 31f;
                }
                ky -= 9f;
            }
            Label(f, "P / Esc : 계속", 20, new Color(0.65f, 0.75f, 0.8f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(500f, 30f));
        }

        // ---------------- 설정 ----------------

        // 2026-12-12: 두 칸 — 왼쪽 조작 · 소리(예전 그대로), 오른쪽 그래픽(해상도 · 화면 모드 · 품질 · 수직 동기화 · 프레임 제한)
        Text vRes, vMode, vTier, vTierNote, vFps, vDisplayNote;
        Toggle tVsync;
        Button bApplyDisplay;
        List<Vector2Int> gfxRes = new List<Vector2Int>();
        int gfxResIdx, gfxModeIdx;
        static readonly string[] TierNotes =
        {
            "HDRP 물 · 볼류메트릭 안개 · 화면 반사 · 앰비언트 오클루전 · 접촉 그림자 · 모션 블러 끔, 텍스처 절반, 그림자 낮춤",
            "볼류메트릭 안개 · 화면 반사 · 접촉 그림자 · 모션 블러 · 피사계 심도 끔, 그림자 낮춤",
            "화면 공간 GI · 투명 반사 · 접촉 그림자 끔",
            "모든 효과 켬(기본)",
        };

        void BuildSettings()
        {
            settingsScreen = Screen("SettingsScreen", new Color(0f, 0f, 0f, 0.6f));
            var c = new Vector2(0.5f, 0.5f);
            var f = Panel("SettingsFrame", settingsScreen.transform, c, c, Vector2.zero, new Vector2(1540f, 760f), new Color(0.03f, 0.05f, 0.08f, 0.97f)).transform; // 뒤 HUD · 이야기 카드 글자가 비치지 않게 거의 불투명
            Vector2 top = new Vector2(0.5f, 1f);
            Label(f, "설정", 46, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -50f), new Vector2(700f, 70f), FontStyle.Bold);
            var left = NewRect("LeftCol", f, top, top, new Vector2(-370f, 0f), Vector2.zero);
            var right = NewRect("RightCol", f, top, top, new Vector2(370f, 0f), Vector2.zero);
            Color head = new Color(0.65f, 0.8f, 0.88f);
            Label(left, "조작 · 소리", 24, head, TextAnchor.MiddleLeft, top, new Vector2(0f, 0.5f), new Vector2(-300f, -150f), new Vector2(400f, 36f), FontStyle.Bold);
            Label(right, "그래픽", 24, head, TextAnchor.MiddleLeft, top, new Vector2(0f, 0.5f), new Vector2(-300f, -150f), new Vector2(400f, 36f), FontStyle.Bold);
            Panel("ColDivider", f, top, top, new Vector2(0f, -150f), new Vector2(2f, 480f), new Color(1f, 1f, 1f, 0.08f)).rectTransform.pivot = new Vector2(0.5f, 1f);

            sSens = MakeSlider(left, "마우스 감도", 0.5f, 6f, -210f, out vSens, v => GameSettings.MouseSensitivity = v);
            sMusic = MakeSlider(left, "음악 볼륨", 0f, 1f, -276f, out vMusic, v => GameSettings.MusicVolume = v);
            sSfx = MakeSlider(left, "효과음 볼륨", 0f, 1f, -342f, out vSfx, v => GameSettings.SfxVolume = v);
            sFov = MakeSlider(left, "시야각(FOV)", 50f, 85f, -408f, out vFov, v => GameSettings.Fov = Mathf.Round(v));
            tInvert = MakeToggle(left, "마우스 Y축 반전", -474f, v => GameSettings.InvertY = v);
            tBlood = MakeToggle(left, "피 표현", -540f, v => GameSettings.Blood = v);
            Label(left, "끄면 피 튀김 · 핏자국 없음", 17, new Color(0.65f, 0.75f, 0.8f), TextAnchor.MiddleLeft, top, new Vector2(0f, 0.5f), new Vector2(60f, -540f), new Vector2(300f, 30f));

            vRes = MakeCycler(right, "해상도", -210f, d => { if (gfxRes.Count > 0) gfxResIdx = (gfxResIdx + d + gfxRes.Count) % gfxRes.Count; });
            vMode = MakeCycler(right, "화면 모드", -276f, d => gfxModeIdx = (gfxModeIdx + d + GraphicsOptions.ModeNames.Length) % GraphicsOptions.ModeNames.Length);
            bApplyDisplay = MakeButton(right, "화면 적용", top, new Vector2(150f, -336f), new Vector2(276f, 46f), () =>
            {
                if (gfxRes.Count > 0) GraphicsOptions.ApplyDisplay(gfxRes[gfxResIdx], gfxModeIdx);
            });
            vDisplayNote = Label(right, "", 17, new Color(0.65f, 0.75f, 0.8f), TextAnchor.MiddleLeft, top, new Vector2(0f, 0.5f), new Vector2(-300f, -336f), new Vector2(290f, 40f));
            vTier = MakeCycler(right, "그래픽 품질", -408f, d => GraphicsOptions.SetTier(Mathf.Clamp(GraphicsOptions.Tier + d, 0, GraphicsOptions.High)));
            vTierNote = Label(right, "", 17, new Color(0.65f, 0.75f, 0.8f), TextAnchor.UpperLeft, top, new Vector2(0f, 1f), new Vector2(-300f, -434f), new Vector2(690f, 48f));
            tVsync = MakeToggle(right, "수직 동기화", -506f, v => GraphicsOptions.SetVSync(v));
            vFps = MakeCycler(right, "프레임 제한", -572f, d =>
            {
                // 수직 동기화가 켜져 있으면 제한값이 먹지 않으므로, 제한을 고르면 수직 동기화를 끈다
                if (GraphicsOptions.VSync) { GraphicsOptions.SetVSync(false); tVsync.SetIsOnWithoutNotify(false); }
                int i = System.Array.IndexOf(GraphicsOptions.FpsCaps, GraphicsOptions.FpsCap);
                i = (i + d + GraphicsOptions.FpsCaps.Length) % GraphicsOptions.FpsCaps.Length;
                GraphicsOptions.SetFpsCap(GraphicsOptions.FpsCaps[i]);
            });
            MakeButton(f, "닫기", new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(320f, 64f), () => settingsOpen = false);
        }

        /// <summary>◀ 값 ▶ 고르기(드롭다운 대신: 마우스 한 번에 한 칸)</summary>
        Text MakeCycler(Transform col, string label, float y, System.Action<int> step)
        {
            Vector2 top = new Vector2(0.5f, 1f);
            Label(col, label, 26, Color.white, TextAnchor.MiddleLeft, top, new Vector2(0f, 0.5f), new Vector2(-300f, y), new Vector2(260f, 40f));
            MakeButton(col, "◀", top, new Vector2(10f, y), new Vector2(48f, 44f), () => { step(-1); UpdateSettingsLabels(); });
            MakeButton(col, "▶", top, new Vector2(290f, y), new Vector2(48f, 44f), () => { step(1); UpdateSettingsLabels(); });
            return Label(col, "", 24, Accent, TextAnchor.MiddleCenter, top, new Vector2(0.5f, 0.5f), new Vector2(150f, y), new Vector2(220f, 40f));
        }

        Toggle MakeToggle(Transform f, string label, float y, UnityEngine.Events.UnityAction<bool> onChange)
        {
            Vector2 top = new Vector2(0.5f, 1f);
            Label(f, label, 26, Color.white, TextAnchor.MiddleLeft, top, new Vector2(0f, 0.5f), new Vector2(-300f, y), new Vector2(260f, 40f));
            var tg = DefaultControls.CreateToggle(new DefaultControls.Resources());
            tg.transform.SetParent(f, false);
            var trt = (RectTransform)tg.transform;
            trt.anchorMin = trt.anchorMax = top;
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(-20f, y);
            trt.sizeDelta = new Vector2(60f, 40f);
            foreach (var img in tg.GetComponentsInChildren<Image>(true))
            {
                if (img.name == "Background") { img.color = new Color(0.12f, 0.16f, 0.2f); img.rectTransform.sizeDelta = new Vector2(34f, 34f); }
                if (img.name == "Checkmark") { img.color = Accent; img.rectTransform.sizeDelta = new Vector2(22f, 22f); } // 2026-12-03: 예전 (-10,-10)은 크기가 음수라 체크 표시가 안 보였다
            }
            var lbl = tg.GetComponentInChildren<Text>();
            if (lbl != null) lbl.text = "";
            var t = tg.GetComponent<Toggle>();
            t.onValueChanged.AddListener(onChange);
            return t;
        }

        void RefreshSettingsControls()
        {
            if (sSens == null) return;
            sSens.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            sMusic.SetValueWithoutNotify(GameSettings.MusicVolume);
            sSfx.SetValueWithoutNotify(GameSettings.SfxVolume);
            sFov.SetValueWithoutNotify(GameSettings.Fov);
            tInvert.SetIsOnWithoutNotify(GameSettings.InvertY);
            tBlood.SetIsOnWithoutNotify(GameSettings.Blood);
            gfxRes = GraphicsOptions.Resolutions();
            gfxResIdx = Mathf.Max(0, gfxRes.IndexOf(new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height)));
            gfxModeIdx = GraphicsOptions.CurrentModeIndex();
            tVsync.SetIsOnWithoutNotify(GraphicsOptions.VSync);
            UpdateSettingsLabels();
        }

        void UpdateSettingsLabels()
        {
            vSens.text = GameSettings.MouseSensitivity.ToString("0.0");
            vMusic.text = Mathf.RoundToInt(GameSettings.MusicVolume * 100f) + "%";
            vSfx.text = Mathf.RoundToInt(GameSettings.SfxVolume * 100f) + "%";
            vFov.text = Mathf.RoundToInt(GameSettings.Fov) + "°";
            if (vRes == null) return;
            var res = gfxRes.Count > 0 ? gfxRes[Mathf.Clamp(gfxResIdx, 0, gfxRes.Count - 1)] : new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height);
            vRes.text = $"{res.x}×{res.y}";
            vMode.text = GraphicsOptions.ModeNames[gfxModeIdx];
            bool pending = res.x != UnityEngine.Screen.width || res.y != UnityEngine.Screen.height || gfxModeIdx != GraphicsOptions.CurrentModeIndex();
            bApplyDisplay.interactable = pending;
            vDisplayNote.text = pending ? "<color=#FFD24D>바뀐 값 적용 전</color>" : "지금 화면";
            int t = GraphicsOptions.Tier;
            vTier.text = GraphicsOptions.TierNames[t];
            vTierNote.text = TierNotes[t];
            int cap = GraphicsOptions.FpsCap;
            vFps.text = GraphicsOptions.VSync ? "모니터에 맞춤" : cap == 0 ? "무제한" : cap + " fps";
        }

        // ---------------- 결과 ----------------

        Button resultNext;

        void BuildResult()
        {
            resultScreen = Screen("ResultScreen", new Color(0f, 0f, 0f, 0.62f));
            var c = new Vector2(0.5f, 0.5f);
            var f = Panel("ResultFrame", resultScreen.transform, c, c, Vector2.zero, new Vector2(1400f, 940f), PanelColor).transform;
            Vector2 tl = new Vector2(0f, 1f), tr = new Vector2(1f, 1f);
            resultTitle = Label(f, "임무 성공", 64, Color.white, TextAnchor.UpperLeft, tl, tl, new Vector2(66f, -34f), new Vector2(1000f, 90f), FontStyle.Bold);
            resultGradeTitle = Label(f, "등급", 26, new Color(0.7f, 0.8f, 0.85f), TextAnchor.UpperCenter, tr, tr, new Vector2(-60f, -50f), new Vector2(260f, 40f));
            resultGrade = Label(f, "S", 150, Color.white, TextAnchor.UpperCenter, tr, tr, new Vector2(-60f, -76f), new Vector2(260f, 170f), FontStyle.Bold); // 2026-12-22: 200 → 170(최고 기록 줄이 등급 글자 밑에 걸렸다)
            // 2026-12-11: 결말 문구 칸(위) 추가 → 기록·AI 기록을 아래로, 창 780 → 920
            resultStory = Label(f, "", 27, new Color(0.9f, 0.92f, 0.95f), TextAnchor.UpperLeft, tl, tl, new Vector2(70f, -130f), new Vector2(960f, 150f));
            resultStats = Label(f, "", 31, Color.white, TextAnchor.UpperLeft, tl, tl, new Vector2(70f, -304f), new Vector2(230f, 230f));
            resultStats.color = new Color(0.72f, 0.82f, 0.88f);
            resultValues = Label(f, "", 31, Color.white, TextAnchor.UpperLeft, tl, tl, new Vector2(310f, -304f), new Vector2(640f, 230f));
            resultLog = Label(f, "", 27, new Color(0.88f, 0.93f, 0.96f), TextAnchor.UpperLeft, tl, tl, new Vector2(70f, -546f), new Vector2(1260f, 290f));
            Panel("LogRule", f, tl, tl, new Vector2(70f, -528f), new Vector2(880f, 2f), new Color(0.35f, 0.85f, 1f, 0.35f));
            // 2026-12-11 도전 과제·최고 기록(등급 아래 오른쪽 칸). 로그 폭 1050 → 770
            resultChallenges = Label(f, "", 22, Color.white, TextAnchor.UpperLeft, tr, tr, new Vector2(-24f, -280f), new Vector2(430f, 540f)); // 2026-12-22: 20 → 22, 설명 17 → 18(자리가 되는 만큼), 폭 390 → 430
            resultBest = Label(f, "", 22, new Color(0.75f, 0.85f, 0.9f), TextAnchor.UpperCenter, tr, tr, new Vector2(-24f, -244f), new Vector2(430f, 32f)); // 도전 과제 칸과 같은 폭 · 한 줄, 등급 글자(위끝 -76 ~ 아래끝 -246) 밑
            Vector2 b = new Vector2(0.5f, 0f);
            resultCheckpoint = MakeButton(f, "체크포인트에서 재시도", b, new Vector2(-370f, 70f), new Vector2(340f, 64f), () => GameManager.Instance?.Restart());
            // 2026-12-16 사흘 밤: 이긴 밤 결과에서 체크포인트 자리(이길 땐 숨음)에 「다음 밤」
            resultNext = MakeButton(f, "다음 밤 ▶", b, new Vector2(-370f, 70f), new Vector2(340f, 64f), Chapters.ChapterRunner.GoToNextNight);
            resultNext.gameObject.SetActive(false);
            resultRestart = MakeButton(f, "처음부터 다시", b, new Vector2(0f, 70f), new Vector2(340f, 64f), () => GameManager.Instance?.RestartFromBeginning());
            MakeButton(f, "타이틀로", b, new Vector2(370f, 70f), new Vector2(340f, 64f), () => GameManager.Instance?.QuitToTitle());
            Label(f, "R : 다시 하기", 22, new Color(0.6f, 0.7f, 0.75f), TextAnchor.MiddleRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 8f), new Vector2(300f, 26f));
        }
    

        // ================= 퍼즐 UI(키패드·배전반) =================

        GameObject keypadWin, breakerWin;
        KeypadPanel curKeypad;
        BreakerPanel curBreaker;
        Text keypadEntry, keypadSlots, keypadInfo, breakerInfo;
        readonly Image[] breakerCells = new Image[9];
        string entry = "";
        int breakerHint = -1;

        public bool PuzzleOpen => (keypadWin != null && keypadWin.activeSelf) || (breakerWin != null && breakerWin.activeSelf);
        public KeypadPanel OpenKeypadPanel => keypadWin != null && keypadWin.activeSelf ? curKeypad : null;
        public BreakerPanel OpenBreakerPanel => breakerWin != null && breakerWin.activeSelf ? curBreaker : null;

        void BuildPuzzles()
        {
            // 왼쪽 가운데(미니맵·목표·탐지 게이지를 가리지 않는다)
            Vector2 rc = new Vector2(0f, 0.5f), top = new Vector2(0.5f, 1f);
            // 키패드(오른쪽 가운데 — 게이지·경비 표시는 계속 보인다)
            var kp = Panel("KeypadWindow", root, rc, rc, new Vector2(40f, 10f), new Vector2(520f, 750f), new Color(0.03f, 0.05f, 0.08f, 0.96f));
            kp.raycastTarget = true;
            keypadWin = kp.gameObject;
            var k = kp.transform;
            Label(k, "보안 키패드", 38, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -40f), new Vector2(480f, 50f), FontStyle.Bold);
            keypadSlots = Label(k, "", 30, Color.white, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -100f), new Vector2(480f, 44f));
            keypadEntry = Label(k, "_ _ _ _", 54, new Color(0.6f, 1f, 0.7f), TextAnchor.MiddleCenter, top, top, new Vector2(0f, -160f), new Vector2(480f, 70f), FontStyle.Bold);
            for (int i = 0; i < 10; i++)
            {
                int d = i == 9 ? 0 : i + 1;
                int col = i == 9 ? 1 : i % 3, row = i == 9 ? 3 : i / 3;
                // 2026-12-09: 버튼 기준점이 가운데라 첫 줄 위쪽이 입력 칸(−160~−230)과 겹쳤다 → 40 내림
                MakeButton(k, d.ToString(), top, new Vector2(-120f + col * 120f, -290f - row * 80f), new Vector2(104f, 68f), () => KeypadDigit(d));
            }
            MakeButton(k, "지우기", top, new Vector2(-120f, -530f), new Vector2(104f, 68f), () => { entry = ""; });
            MakeButton(k, "입력", top, new Vector2(120f, -530f), new Vector2(104f, 68f), KeypadSubmit);
            MakeButton(k, "힌트 +20초·소음", top, new Vector2(-110f, -610f), new Vector2(220f, 56f), () =>
            {
                if (curKeypad == null) return;
                string h = curKeypad.Hint();
                keypadInfo.text = h != null ? "힌트: " + h + $"  (남은 힌트 {curKeypad.HintsLeft})" : curKeypad.HintsLeft <= 0 ? "힌트는 두 번까지 — 남은 조각은 쪽지에서 찾아라" : "모든 조각을 이미 알고 있다";
            });
            MakeButton(k, "닫기 (Esc)", top, new Vector2(120f, -610f), new Vector2(200f, 56f), ClosePuzzle);
            keypadInfo = Label(k, "", 20, new Color(0.85f, 0.9f, 0.95f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(490f, 60f));
            keypadWin.SetActive(false);

            // 배전반 3×3
            var bp = Panel("BreakerWindow", root, rc, rc, new Vector2(40f, 10f), new Vector2(520f, 680f), new Color(0.03f, 0.05f, 0.08f, 0.96f));
            bp.raycastTarget = true;
            breakerWin = bp.gameObject;
            var b = bp.transform;
            Label(b, "배전반", 38, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -40f), new Vector2(480f, 50f), FontStyle.Bold);
            // 2026-12-27 Fable 9차 7번 「배전반 설명 글 끝이 칸에 가려짐」(171_3): 한 줄이 넘쳐 둘째 줄이 칸 밑으로 들어갔다 → 두 줄로 나눠 글자를 줄이고 칸 위에서 끝나게
            Label(b, "스위치를 모두 <color=#5AE07A>초록</color>으로.\n누른 칸과 상하좌우가 함께 바뀐다.", 18, Color.white, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -94f), new Vector2(480f, 56f)).verticalOverflow = VerticalWrapMode.Overflow;
            // 2026-12-27 1차 실행판 확인 3/16_2 「설명 둘째 줄이 칸에 가려짐 · 칸 이름이 흐림」: 글 두 줄의 실제 높이(약 56)가 칸 윗끝(-130)을 넘었다 → 칸 · 단추 · 창을 40 내리고 늘림,
            // 칸 이름은 진하고 굵게(예전 18 · 투명도 0.85 · 보통 굵기라 초록 · 빨강 칸 위에서 흐렸다)
            for (int i = 0; i < 9; i++)
            {
                int idx = i;
                // 9차 7번: 칸 단추에 이름(「칸 1-1」 = 1행 1열) — 사람플레이 장치의 menu로도 누를 수 있게
                var btn = MakeButton(b, $"칸 {i / 3 + 1}-{i % 3 + 1}", top, new Vector2(-120f + (i % 3) * 120f, -220f - (i / 3) * 112f), new Vector2(104f, 100f), () => { if (curBreaker != null) { curBreaker.Press(idx); breakerHint = -1; } });
                var bt = btn.GetComponentInChildren<Text>(); if (bt != null) { bt.fontSize = 21; bt.fontStyle = FontStyle.Bold; bt.color = new Color(0.02f, 0.03f, 0.04f, 1f); bt.alignment = TextAnchor.LowerCenter; foreach (var fx in bt.GetComponents<Shadow>()) fx.enabled = false; }
                breakerCells[i] = btn.GetComponent<Image>();
                var cb = btn.colors; cb.normalColor = Color.white; cb.highlightedColor = new Color(0.85f, 0.85f, 0.85f); cb.selectedColor = Color.white; btn.colors = cb;
            }
            MakeButton(b, "힌트 (+15초·소음)", top, new Vector2(-110f, -570f), new Vector2(220f, 56f), () => { if (curBreaker != null) breakerHint = curBreaker.Hint(); });
            MakeButton(b, "닫기 (Esc)", top, new Vector2(120f, -570f), new Vector2(200f, 56f), ClosePuzzle);
            breakerInfo = Label(b, "", 20, new Color(0.85f, 0.9f, 0.95f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(490f, 50f));
            breakerWin.SetActive(false);
        }

        void BeginPuzzle()
        {
            if (player != null) { player.InputEnabled = false; player.ForceStand = true; }
            ThirdPersonCamera.LockCursor(false);
        }

        public void OpenKeypad(KeypadPanel k)
        {
            ClosePuzzle();
            curKeypad = k;
            entry = "";
            keypadInfo.text = k.WrongStreak > 0 ? $"<color=#FF6050>틀린 횟수 {k.WrongStreak}/{KeypadPanel.MaxWrong} — {KeypadPanel.MaxWrong}번 틀리면 경보</color>" : $"남은 조각은 사무동 경비실·사무실·창고에 있다. {KeypadPanel.MaxWrong}번 틀리면 경보, 힌트는 소음이 난다.";
            keypadWin.SetActive(true);
            BeginPuzzle();
            if (GuardDirector.Instance != null) GuardDirector.Instance.RecordPuzzleUse(k.puzzleId, k.puzzleLabel);
        }

        public void OpenBreaker(BreakerPanel b)
        {
            ClosePuzzle();
            curBreaker = b;
            breakerHint = -1;
            breakerWin.SetActive(true);
            BeginPuzzle();
            if (GuardDirector.Instance != null) GuardDirector.Instance.RecordPuzzleUse(b.puzzleId, b.puzzleLabel);
        }

        public void ClosePuzzle()
        {
            bool was = PuzzleOpen;
            if (keypadWin != null) keypadWin.SetActive(false);
            if (breakerWin != null) breakerWin.SetActive(false);
            if (!was) return;
            if (player != null)
            {
                player.ForceStand = false;
                player.InputEnabled = GameManager.GameplayActive;
            }
            if (GameManager.GameplayActive) ThirdPersonCamera.LockCursor(true);
        }

        public void KeypadDigit(int d)
        {
            if (entry.Length < 4) { entry += d.ToString(); VarcoSound.PlayUI("keypad_press", 0.55f); }
        }

        public void KeypadSubmit()
        {
            if (curKeypad == null || entry.Length < 4) return;
            bool ok = curKeypad.Submit(entry);
            // 2026-12-27 Fable 9차 7번: 틀린 횟수와 3번째의 결과(경보 · 잠김)를 미리 보인다
            keypadInfo.text = ok ? "<color=#7CFFB0>해제됨</color>" : curKeypad.WrongStreak == 0
                ? $"<color=#FF6050>오답 {KeypadPanel.MaxWrong}회! 보안 경보 — 경비가 온다 · {KeypadPanel.LockSeconds:0}초 잠김</color>"
                : $"<color=#FF6050>오답! 경고음 ({curKeypad.WrongStreak}/{KeypadPanel.MaxWrong}) — {KeypadPanel.MaxWrong}번 틀리면 경보가 울리고 잠긴다</color>";
            entry = "";
            if (ok) ClosePuzzle();
        }

        void UpdatePuzzles(GameManager.FlowState flow)
        {
            if (!PuzzleOpen) return;
            if (flow != GameManager.FlowState.Playing && flow != GameManager.FlowState.Paused) { ClosePuzzle(); return; }
            if (GameManager.IsOver) { ClosePuzzle(); return; }
            if (keypadWin.activeSelf && curKeypad != null)
            {
                string s = "";
                for (int i = 0; i < 4; i++)
                {
                    int c = PuzzleState.ColorAt(i);
                    string d = PuzzleState.NotesRead.Contains(c) ? PuzzleState.DigitOf(c).ToString() : "?";
                    s += $"  <color=#{PuzzleState.ColorHex[c]}>{PuzzleState.Icons[c]}{d}</color>";
                }
                keypadSlots.text = "자리 순서:" + s;
                string e = "";
                for (int i = 0; i < 4; i++) e += (i < entry.Length ? entry[i].ToString() : "_") + (i < 3 ? " " : "");
                keypadEntry.text = e;
                if (Time.time < curKeypad.LockedUntil) keypadInfo.text = $"<color=#FF6050>오답 {KeypadPanel.MaxWrong}회: 보안 경보 · {curKeypad.LockedUntil - Time.time:0}초 잠김</color>";
                if (flow == GameManager.FlowState.Playing)
                {
                    for (int d = 0; d <= 9; d++)
                        if (Input.GetKeyDown(KeyCode.Alpha0 + d) || Input.GetKeyDown(KeyCode.Keypad0 + d)) KeypadDigit(d);
                    if (Input.GetKeyDown(KeyCode.Backspace) && entry.Length > 0) entry = entry.Substring(0, entry.Length - 1);
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) KeypadSubmit();
                }
            }
            if (breakerWin.activeSelf && curBreaker != null)
            {
                for (int i = 0; i < 9; i++)
                {
                    Color c = curBreaker.Cells[i] ? new Color(0.25f, 0.85f, 0.4f) : new Color(0.75f, 0.2f, 0.18f);
                    if (i == breakerHint) c = Color.Lerp(c, new Color(1f, 0.9f, 0.3f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f));
                    breakerCells[i].color = c;
                }
                breakerInfo.text = curBreaker.Solved ? "<color=#7CFFB0>차단 완료</color>" : $"누른 횟수 {curBreaker.Presses}   ·   푸는 동안 서 있어 노출된다!";
                if (curBreaker.Solved) ClosePuzzle();
            }
        }


        // ================= 제작 공정 갤러리·크레딧 =================

        /// <summary>사실과 맞는 제작 표기(레벨 구조는 Unity 기본 도형, 사운드는 코드 합성)</summary>
        public const string CreditLine =
            "3D models and animations: VARCO 3D + Blender\n" +
            "캐릭터·소품·환경 모델: VARCO 3D → Blender  ·  애니메이션: VARCO Animate → Blender  ·  게임 장치·UI 표시물: Unity 기본 도형  ·  효과음·음악: VARCO Sound";

        GameObject makingOfScreen, creditsScreen;
        bool galleryOpen, creditsOpen;
        int galleryIndex, stageIndex;
        bool show3D;
        Text galTitle, galNote, galCaption, galStats, galPage, galStageText;
        Image galImage;
        RawImage galView;
        GameObject galImageGroup, galViewGroup;
        readonly System.Collections.Generic.List<Image> galButtons = new System.Collections.Generic.List<Image>();

        public bool GalleryOpen => galleryOpen;
        public void OpenGallery(int index, bool threeD) { galleryOpen = true; SelectEntry(index); show3D = threeD; }
        public void SetGalleryMode(int m) { if (gallery != null) gallery.SetMode((MakingOfGallery.ViewMode)m); show3D = true; }
        public void SetGalleryStage(int s) { stageIndex = s; show3D = false; }
        // 2026-12-14 사용자 "크래딧같이 어떻게 만들었는지를 게임내에서 알수있게 하지마": 크레딧 창은 열리지 않는다(코드는 남김)
        public void OpenCredits(bool on) { creditsOpen = false; }

        void BuildMakingOf()
        {
            makingOfScreen = Screen("MakingOfScreen", new Color(0.01f, 0.02f, 0.04f, 0.97f));
            var t = makingOfScreen.transform;
            Vector2 tl = new Vector2(0f, 1f), tr = new Vector2(1f, 1f), top = new Vector2(0.5f, 1f);
            Label(t, "제작 공정  ·  VARCO 3D + Blender", 44, Accent, TextAnchor.UpperLeft, tl, tl, new Vector2(48f, -28f), new Vector2(1200f, 60f), FontStyle.Bold);
            int n = gallery != null && gallery.entries != null ? gallery.entries.Length : 0;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var e = gallery.entries[i];
                var b = MakeButton(t, e.title + (e.pending ? " (교체 예정)" : ""), tl, new Vector2(48f + 170f, -120f - i * 46f), new Vector2(340f, 40f), () => SelectEntry(idx));
                b.GetComponentInChildren<Text>().fontSize = 21;
                galButtons.Add(b.GetComponent<Image>());
            }
            galTitle = Label(t, "", 36, Color.white, TextAnchor.UpperLeft, tl, tl, new Vector2(440f, -100f), new Vector2(1000f, 50f), FontStyle.Bold);
            galNote = Label(t, "", 20, new Color(0.78f, 0.86f, 0.9f), TextAnchor.UpperLeft, tl, tl, new Vector2(440f, -150f), new Vector2(1400f, 60f));
            var area = NewRect("ViewArea", t, tl, tl, new Vector2(440f, -215f), new Vector2(1100f, 720f));
            galImageGroup = area.gameObject;
            var bg = area.gameObject.AddComponent<Image>(); bg.color = new Color(0.06f, 0.08f, 0.11f); bg.raycastTarget = false;
            galImage = NewImage("StageImage", area, Color.white);
            var irt = galImage.rectTransform; irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.offsetMin = new Vector2(10f, 10f); irt.offsetMax = new Vector2(-10f, -10f);
            galImage.preserveAspect = true;
            galStageText = Label(area, "", 26, new Color(0.88f, 0.94f, 1f), TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 620f));
            var view = NewRect("View3D", t, tl, tl, new Vector2(440f, -215f), new Vector2(1100f, 720f));
            galViewGroup = view.gameObject;
            galView = view.gameObject.AddComponent<RawImage>(); galView.raycastTarget = false;
            galCaption = Label(t, "", 24, new Color(1f, 0.9f, 0.55f), TextAnchor.UpperLeft, tl, tl, new Vector2(440f, -945f), new Vector2(1100f, 40f));
            galPage = Label(t, "", 22, Color.white, TextAnchor.UpperRight, tl, tl, new Vector2(440f, -945f), new Vector2(1100f, 40f));
            galStats = Label(t, "", 22, new Color(0.7f, 0.95f, 1f), TextAnchor.UpperLeft, tl, tl, new Vector2(440f, -985f), new Vector2(1100f, 40f));
            float x0 = -300f;
            MakeButton(t, "◀ 이전 단계", tr, new Vector2(x0 - 0f, -260f), new Vector2(260f, 56f), () => { show3D = false; stageIndex = Mathf.Max(0, stageIndex - 1); });
            MakeButton(t, "다음 단계 ▶", tr, new Vector2(x0, -326f), new Vector2(260f, 56f), () => { show3D = false; stageIndex++; });
            Label(t, "3D 턴테이블(실제 게임 모델)", 20, new Color(0.7f, 0.8f, 0.85f), TextAnchor.MiddleCenter, tr, tr, new Vector2(x0 + 130f, -396f), new Vector2(320f, 30f));
            MakeButton(t, "텍스처", tr, new Vector2(x0, -450f), new Vector2(260f, 56f), () => SetGalleryMode(0));
            MakeButton(t, "회색 클레이", tr, new Vector2(x0, -516f), new Vector2(260f, 56f), () => SetGalleryMode(1));
            MakeButton(t, "와이어프레임", tr, new Vector2(x0, -582f), new Vector2(260f, 56f), () => SetGalleryMode(2));
            MakeButton(t, "닫기", tr, new Vector2(x0, -980f), new Vector2(260f, 56f), () => galleryOpen = false);
            makingOfScreen.SetActive(false);
        }

        void SelectEntry(int i)
        {
            galleryIndex = i;
            stageIndex = 0;
            show3D = false;
            if (gallery != null) gallery.Show(i);
        }

        void UpdateMakingOf()
        {
            if (gallery == null || gallery.entries == null || gallery.entries.Length == 0) return;
            var e = gallery.entries[Mathf.Clamp(galleryIndex, 0, gallery.entries.Length - 1)];
            if (gallery.Current != galleryIndex) gallery.Show(galleryIndex);
            for (int i = 0; i < galButtons.Count; i++) galButtons[i].color = i == galleryIndex ? new Color(0.55f, 0.85f, 1f) : Color.white;
            galTitle.text = e.title + (e.pending ? "  <size=22><color=#FFC04D>고품질 리빌드로 교체 예정</color></size>" : "");
            galNote.text = e.note;
            int stages = e.stages != null ? e.stages.Length : 0;
            if (stages == 0) show3D = true;
            stageIndex = Mathf.Clamp(stageIndex, 0, Mathf.Max(0, stages - 1));
            galImageGroup.SetActive(!show3D);
            galViewGroup.SetActive(show3D);
            if (show3D)
            {
                galView.texture = gallery.Texture;
                string[] modes = { "텍스처", "회색 클레이", "와이어프레임" };
                galCaption.text = "게임 안 모델 턴테이블  ·  " + modes[(int)gallery.Mode];
                galPage.text = stages > 0 ? "◀ 이전 단계로 공정 이미지" : "공정 이미지 자료 없음";
            }
            else
            {
                var s = e.stages[stageIndex];
                galImage.sprite = s.image;
                bool hasText = !string.IsNullOrEmpty(s.text);
                galImage.enabled = s.image != null || !hasText;
                galImage.color = s.image != null ? Color.white : new Color(0.15f, 0.17f, 0.2f);
                galStageText.text = s.image == null && hasText ? s.text : "";
                galCaption.text = $"{stageIndex + 1}. {s.caption}" + (s.image == null && !hasText ? "  (자료 없음)" : "");
                galPage.text = $"{stageIndex + 1} / {stages}   → 마지막: 3D 턴테이블";
                if (stageIndex >= stages - 1 && Input.GetKeyDown(KeyCode.RightArrow)) show3D = true;
            }
            galStats.text = gallery.Stats;
            if (Input.GetKeyDown(KeyCode.RightArrow) && !show3D) { if (stageIndex < stages - 1) stageIndex++; else show3D = true; }
            if (Input.GetKeyDown(KeyCode.LeftArrow)) { if (show3D && stages > 0) show3D = false; else stageIndex = Mathf.Max(0, stageIndex - 1); }
        }

        void BuildCredits()
        {
            creditsScreen = Screen("CreditsScreen", new Color(0.01f, 0.02f, 0.04f, 0.95f));
            var c = new Vector2(0.5f, 0.5f);
            var f = Panel("CreditsFrame", creditsScreen.transform, c, c, Vector2.zero, new Vector2(1300f, 860f), PanelColor).transform;
            Vector2 top = new Vector2(0.5f, 1f);
            Label(f, "크레딧", 48, Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -50f), new Vector2(1200f, 70f), FontStyle.Bold);
            Label(f,
                "<b>GHOST-7 : 7번 창고</b>  —  적응형 AI 잠입 작전\n\n" +
                "<b><color=#59D9FF>3D models and animations: VARCO 3D + Blender</color></b>\n" +
                "· 주인공(하회탈·도포 로봇 GHOST-7)·중무장 경비병·경비 반장: VARCO 3D 생성 → Blender 다듬기·리깅\n" +
                "· 소품(컨테이너·지게차·서버·사물함·선반·상자·데이터 코어 등): VARCO 3D 생성 → Blender 정리(컨테이너는 Blender에서 새로 모델링)\n" +
                "· 환경(벽·바닥·아스팔트·펜스·캣워크·가로등·트러스·안전선): VARCO 3D 참조·팔레트 → Blender 최종본\n" +
                "· 캐릭터 애니메이션: VARCO Animate → Blender 리타깃·정리\n" +
                "· 주인공 이동 동작(대기 · 걷기 · 뛰기 · 앉기 · 앉아 걷기): VARCO Animate 생성, 팔 흔들기 · 디딘 발 고정 보정(실제 사람 보행 측정값 기준)\n\n" +
                "<b>그 밖의 제작 방식(정확한 표기)</b>\n" +
                "· 레벨 충돌 구조: Unity 기본 도형(겉모습은 위 환경 모델)\n" +
                "· 보안문·키패드·배전반·환풍기 등 퍼즐 장치, 레이저 빔: Unity 기본 도형\n" +
                "· 소음 고리·상태 표시 등 UI 표시물: Unity 기본 도형·라인 렌더러\n" +
                "· 효과음·음악: VARCO Sound 생성(빈 곳은 코드 합성 소리로 채움)\n" +
                "· UI: Unity uGUI(코드 생성), 글꼴: 운영체제 맑은 고딕\n" +
                "· 게임 로직·적응형 경비 AI: Unity C#",
                24, Color.white, TextAnchor.UpperLeft, top, top, new Vector2(0f, -120f), new Vector2(1180f, 600f));
            MakeButton(f, "닫기", new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(320f, 62f), () => creditsOpen = false);
            creditsScreen.SetActive(false);
        }
}
}

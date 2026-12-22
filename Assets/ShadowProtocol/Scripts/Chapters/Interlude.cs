using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ShadowProtocol.Chapters
{
    /// <summary>
    /// 밤 사이 장면 「새벽 분식집」: 결과 화면 「다음 밤」 → (이 장면) → 다음 밤 브리핑.
    /// 그림 한 장(Resources/Interlude/snackbar) 위로 천천히 다가가며 마더 대사 3~5줄 + GHOST-7 0~1줄.
    /// 갈림(설계 문서 03_W03): 지난 밤 죽인 수 0 / 1 이상, 첫 칼이 그 밤이었는지. 마더는 살인을 시키지도 말리지도 않는다.
    /// 아무 키·클릭 = 다음 줄, Esc = 건너뛰기. 시간은 실제 시간으로 흐른다(브리핑은 멈춤 상태).
    /// </summary>
    public class Interlude : MonoBehaviour
    {
        public struct Line { public string who, text; public Line(string w, string t) { who = w; text = t; } }

        public static bool IsShowing => current != null;
        /// <summary>시험용: 지금 상태 한 줄</summary>
        public static string DebugState => current == null ? "없음" : $"{current.lines.Count}줄, 첫 줄 「{current.lines[0].who}: {current.lines[0].text}」, 그림 {(current.pic != null)}";
        /// <summary>시험용: 바로 닫기</summary>
        /// <summary>시험 사진용: 글에 key가 든 줄로 바로 넘긴다(없으면 그대로)</summary>
        public static void JumpForTest(string key)
        {
            if (current == null) return;
            int i = current.lines.FindIndex(x => x.text.Contains(key));
            if (i < 0) return;
            current.index = i - 1; current.Advance();
        }

        public static void SkipForTest() { if (current != null) { Destroy(current.gameObject); current = null; } }
        static Interlude current;

        CanvasGroup group;
        RectTransform pic;
        Text speaker, body;
        List<Line> lines;
        int index = -1;
        float lineT, fadeT = -1f, totalT;
        const float LineSeconds = 4.2f;

        /// <summary>night = 방금 끝낸 밤(1 또는 2)</summary>
        public static List<Line> LinesFor(int night, int killsThatNight, int killsBefore)
        {
            var l = new List<Line>();
            bool killed = killsThatNight > 0, first = killed && killsBefore == 0;
            if (night == 1)
            {
                if (!killed)
                {
                    l.Add(new Line("마더", "왔네. 면 붇기 전에 먹어."));
                    l.Add(new Line("마더", "기록판 사진 봤어. 7번 크레인 안전 정지가 풀린 시각이 그대로 찍혀 있더라. 02시 14분."));
                    l.Add(new Line("마더", "경비들은 어땠어. …오늘도 그냥 피곤한 얼굴이었지."));
                    l.Add(new Line("마더", "오늘 밤엔 안으로 들어간다. 홀 경비실 사물함에 사무동 열쇠가 있어."));
                    l.Add(new Line("GHOST-7", "…국물이 짜요."));
                }
                else
                {
                    l.Add(new Line("마더", "앉아. …손은 씻었니."));
                    l.Add(new Line("마더", "아침 뉴스에 나왔어. 7번 창고 야간 경비 사망. 이름이랑 나이까지."));
                    l.Add(new Line("마더", "기록판 사진은 받았어. 02시 14분에 안전 정지가 풀렸는데, 서명란이 비어 있더라.")); // 2026-12-21 재검사: 이 갈래엔 첫째 밤 사진 이야기가 없었다
                    l.Add(new Line("마더", "나는 하라고도, 하지 말라고도 안 했어. 그건 네 몫이야."));
                    l.Add(new Line("마더", "오늘 밤엔 용역들이 그 자리를 채운다. 모르는 얼굴은 어디로 걸을지 몰라."));
                    l.Add(new Line("마더", "경비실 사물함. 사무동 열쇠야. 먹고 자."));
                }
            }
            else
            {
                if (!killed && killsBefore == 0)
                {
                    l.Add(new Line("마더", "열쇠 본 잘 떴네. 내 손이 기억하는 그 모양 그대로야."));
                    l.Add(new Line("마더", "오늘 밤이 마지막이다. 내일 아침 9시가 되면 서버실 기록이 지워져."));
                    l.Add(new Line("마더", "사무동 서쪽 문으로 들어가. 금고까지는 네가 나보다 잘 알 거야."));
                    l.Add(new Line("마더", "끝나면 여기로 와. 국 데워 둘게."));
                }
                else if (first)
                {
                    l.Add(new Line("마더", "어젯밤이 처음이었구나. 얼굴 보면 알아."));
                    l.Add(new Line("마더", "창고 쪽에 비상이 걸렸어. 오늘 밤은 경계가 한 단계 높다."));
                    l.Add(new Line("마더", "열쇠 본은 떴어. 사무동 서쪽 문으로 들어가면 돼."));
                    l.Add(new Line("마더", "아침 9시 전에 끝내. 그다음은 너 혼자 정하는 거야."));
                    l.Add(new Line("GHOST-7", "…알아요."));
                }
                else if (killed)
                {
                    l.Add(new Line("마더", killsThatNight > 1 ? $"또 {killsThatNight}명. 뉴스가 이제 '연쇄'라는 말을 쓰더라." : "또 한 명. 뉴스가 이제 '연쇄'라는 말을 쓰더라."));
                    l.Add(new Line("마더", "경계 등급이 올라갔어. 오늘 밤 경비들은 더 멀리 본다."));
                    l.Add(new Line("마더", "사무동 서쪽 문, 금고, 그리고 부두. 마지막 밤이다."));
                    l.Add(new Line("마더", "…국은 데워 둘게. 오든 안 오든."));
                }
                else
                {
                    l.Add(new Line("마더", "어젯밤엔 아무도 안 죽었구나. 뉴스가 조용했어."));
                    l.Add(new Line("마더", "그래도 어제 일은 남아. 창고는 기억하고 있어."));
                    l.Add(new Line("마더", "열쇠 본은 떴어. 사무동 서쪽 문으로 들어가. 내일 아침 9시 전에."));
                    l.Add(new Line("마더", "끝나면 여기로 와."));
                }
            }
            return l;
        }

        public static void Show(List<Line> lines)
        {
            if (current != null) Destroy(current.gameObject);
            var go = new GameObject("Interlude_Snackbar");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 600;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            var it = go.AddComponent<Interlude>();
            current = it;
            it.lines = lines;
            it.group = go.AddComponent<CanvasGroup>();
            it.group.alpha = 0f;

            var black = NewImage(go.transform, "Black", Color.black);
            black.raycastTarget = true; // 뒤 브리핑 단추가 눌리지 않게
            Stretch(black.rectTransform);

            var tex = Resources.Load<Texture2D>("Interlude/snackbar");
            if (tex != null)
            {
                var raw = new GameObject("Picture").AddComponent<RawImage>();
                raw.transform.SetParent(go.transform, false);
                raw.texture = tex;
                it.pic = raw.rectTransform;
                // 화면을 덮도록(잘라서) 맞춘다
                float aspect = tex.width / (float)tex.height;
                it.pic.anchorMin = it.pic.anchorMax = new Vector2(0.5f, 0.5f);
                it.pic.sizeDelta = aspect >= 16f / 9f ? new Vector2(1080f * aspect, 1080f) : new Vector2(1920f, 1920f / aspect);
            }
            // 아래쪽 어둡게(자막 읽기)
            // 2026-12-18: 위 경계가 딱 잘린 검은 네모가 싸 보였다 → 아래에서 위로 서서히 옅어지는 그라데이션(세로 256칸, smoothstep)
            var shade = new GameObject("Shade").AddComponent<RawImage>();
            shade.transform.SetParent(go.transform, false);
            shade.raycastTarget = false;
            shade.texture = ShadeTexture();
            var sr = shade.rectTransform; sr.anchorMin = new Vector2(0f, 0f); sr.anchorMax = new Vector2(1f, 0.42f); sr.offsetMin = sr.offsetMax = Vector2.zero;

            Font font = null;
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Arial" }, 32); } catch { }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // 2026-12-18 검토: 왼쪽 위에 두니 그림의 메뉴판과 겹쳐 안 읽혔다 → 아래 어두운 띠 안, 화자 이름 위 왼쪽
            var place = MakeText(go.transform, "새벽 5시 · 부두 앞 분식집", 28, new Color(0.85f, 0.78f, 0.62f), new Vector2(0.04f, 0.33f), TextAnchor.LowerLeft, font);
            place.fontStyle = FontStyle.Bold; place.rectTransform.pivot = new Vector2(0f, 0f);
            it.speaker = MakeText(go.transform, "", 34, new Color(1f, 0.78f, 0.45f), new Vector2(0.5f, 0.235f), TextAnchor.MiddleCenter, font);
            it.speaker.fontStyle = FontStyle.Bold;
            it.body = MakeText(go.transform, "", 42, new Color(0.95f, 0.95f, 0.93f), new Vector2(0.5f, 0.14f), TextAnchor.MiddleCenter, font);
            var hint = MakeText(go.transform, "아무 키: 다음 · Esc: 건너뛰기", 24, new Color(0.8f, 0.8f, 0.8f, 0.9f), new Vector2(0.96f, 0.04f), TextAnchor.LowerRight, font);
            hint.rectTransform.pivot = new Vector2(1f, 0f);
            it.Advance();
            Debug.Log($"[Chapter] 밤 사이 장면: {lines.Count}줄, 그림 {(tex != null)}");
        }

        static Texture2D shadeTex;
        internal static Texture2D ShadeTexture()
        {
            if (shadeTex != null) return shadeTex;
            shadeTex = new Texture2D(1, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "InterludeShade" };
            var px = new Color32[256];
            for (int y = 0; y < 256; y++)
            {
                float t = 1f - y / 255f;            // 아래 1 → 위 0
                float a = 0.72f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.7f)); // 아래 70%(자막 · 화자 이름 자리)는 진하게, 위 30%에서 0으로 부드럽게
                px[y] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
            }
            shadeTex.SetPixels32(px); shadeTex.Apply(false, true);
            return shadeTex;
        }

        static Image NewImage(Transform p, string name, Color c)
        {
            var img = new GameObject(name).AddComponent<Image>();
            img.transform.SetParent(p, false);
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        static Text MakeText(Transform p, string s, int size, Color c, Vector2 anchor, TextAnchor align, Font font)
        {
            var t = new GameObject("Text").AddComponent<Text>();
            t.transform.SetParent(p, false);
            t.font = font; t.fontSize = size; t.color = c; t.text = s; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.raycastTarget = false;
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0f, 0f, 0f, 0.8f); sh.effectDistance = new Vector2(2f, -2f);
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = new Vector2(align == TextAnchor.UpperLeft ? 0f : 0.5f, align == TextAnchor.UpperLeft ? 1f : 0.5f);
            r.sizeDelta = new Vector2(1500f, 110f);
            return t;
        }

        void Advance()
        {
            index++;
            lineT = 0f;
            if (index >= lines.Count) { fadeT = 0f; return; }
            speaker.text = lines[index].who;
            speaker.color = lines[index].who == "마더" ? new Color(1f, 0.78f, 0.45f) : new Color(0.35f, 0.85f, 1f);
            body.text = lines[index].text;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            totalT += dt;
            if (pic != null)
            {
                // 천천히 다가가기(켄 번스): 40초에 걸쳐 1.00 → 1.08
                float s = 1f + 0.08f * Mathf.Clamp01(totalT / 40f);
                pic.localScale = new Vector3(s, s, 1f);
                pic.anchoredPosition = new Vector2(-18f * Mathf.Clamp01(totalT / 40f), 8f * Mathf.Clamp01(totalT / 40f));
            }
            if (fadeT >= 0f)
            {
                fadeT += dt;
                group.alpha = Mathf.Clamp01(1f - fadeT / 0.9f);
                // 2026-12-21 검사: 사라지는 동안 막간 글이 뒤 브리핑 글과 겹쳐 보였다 → 글은 바로 끈다(그림만 서서히)
                foreach (var tx in GetComponentsInChildren<Text>()) tx.enabled = false;
                if (fadeT > 0.9f) { current = null; Destroy(gameObject); }
                return;
            }
            group.alpha = Mathf.Clamp01(totalT / 0.8f);
            lineT += dt;
            if (Input.GetKeyDown(KeyCode.Escape)) { fadeT = 0f; return; }
            bool press = totalT > 0.5f && (Input.anyKeyDown || Input.GetMouseButtonDown(0));
            if (press || lineT > LineSeconds + body.text.Length * 0.03f) Advance();
            body.color = new Color(0.95f, 0.95f, 0.93f, Mathf.Clamp01(lineT / 0.35f));
        }
    }
}

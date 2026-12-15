using System;
using System.Collections.Generic;
using System.Text;

namespace ShadowProtocol.Audio
{
    /// <summary>무전 말소리 음색(화자마다 하나)</summary>
    public enum VoiceKind { None, Mother, Argus, Guard, Self }

    /// <summary>
    /// 무전 「말소리 흉내」 절차 합성(2026-12-15). 녹음·TTS 없이 대사 글자로 소리를 만든다.
    /// - 한글 음절을 초성·중성·종성으로 나눠, 초성은 자음 소리(터짐·마찰·콧소리), 중성은 모음 포먼트, 종성은 닫힘으로 낸다.
    ///   알아듣는 말은 아니지만 실제 대사의 음절 수·모음 색·쉼표·마침표 리듬을 그대로 따른다.
    /// - 화자별 음색: 마더(낮은 여성, 끝을 내려 긁는 건조한 말투 + 무전기 대역·잡음·딸깍),
    ///   아르고스(높낮이 두 칸뿐인 기계음 + 저해상도 디지털 방송), 경비(낮은 남성, 무전기 없이 가까이),
    ///   GHOST-7(작고 금속성 울림).
    /// - UnityEngine을 쓰지 않는다: 같은 파일을 콘솔 미리듣기 도구(Tools/RadioVoicePreview)에서도 그대로 컴파일한다.
    /// 같은 대사는 언제나 같은 소리(대사 글자로 난수 씨앗을 정한다).
    /// </summary>
    public static class RadioVoiceSynth
    {
        public const int SampleRate = 22050;

        /// <summary>화자 음색 설정</summary>
        public class Preset
        {
            public float f0 = 170f;            // 기본 음높이(Hz)
            public float syllPerSec = 5.6f;    // 말 빠르기(음절/초)
            public float formantScale = 1f;    // 성도 길이(포먼트 배율)
            public float declination = 0.16f;  // 한 구절 동안 음높이가 내려가는 정도
            public float jitter = 0.025f;      // 음절마다 음높이 흔들림
            public float fryEnd = 0.35f;       // 문장 끝 음절을 낮게 긁는 정도(건조한 말투)
            public int pitchSteps = 0;         // 0이면 자연 억양, 2 이상이면 그 칸 수로만 움직이는 기계 억양
            public float breathiness = 0.05f;  // 숨소리 섞임
            public float buzz = 0f;            // 0: 성대(톱니) 1: 네모 펄스(기계)
            public float ringMod = 0f;         // 고리 변조 섞임(기계음)
            public float ringHz = 55f;
            public float evenTiming = 0f;      // 1이면 모든 음절 같은 길이(기계)
            public float hp = 320f, lp = 2900f;// 대역(무전기)
            public float drive = 2.2f;         // 무전기 찌그러짐
            public float hiss = 0.035f;        // 무전 잡음
            public float crackle = 0.6f;       // 지직거림(초당 횟수)
            public int crushHz = 0;            // 0이면 끔. 디지털 표본 낮추기
            public int crushBits = 0;          // 0이면 끔. 디지털 양자화
            public bool squelch = true;        // 무전 송신 딸깍·끝 「치익」
            public bool dataChirp = false;     // 아르고스 송신 시작 삑
            public float combMs = 0f;          // 금속성 울림(짧은 되먹임 지연)
            public float gain = 0.8f;
        }

        public static Preset Get(VoiceKind v)
        {
            switch (v)
            {
                case VoiceKind.Mother:
                    // 중년 여성·전직 잠입 전문가: 낮고 느리고, 문장 끝을 떨어뜨려 긁는다
                    return new Preset { f0 = 168f, syllPerSec = 6.0f, formantScale = 0.94f, declination = 0.2f, jitter = 0.03f,
                        fryEnd = 0.45f, breathiness = 0.07f, hp = 330f, lp = 2700f, drive = 2.4f, hiss = 0.026f, crackle = 0.8f, gain = 0.85f };
                case VoiceKind.Argus:
                    // 경비 AI: 두 칸짜리 음높이, 고르게 끊는 박자, 네모 펄스 + 고리 변조 + 저해상도
                    return new Preset { f0 = 118f, syllPerSec = 7.2f, formantScale = 0.9f, declination = 0.04f, jitter = 0f, fryEnd = 0f,
                        pitchSteps = 2, breathiness = 0.01f, buzz = 0.85f, ringMod = 0.35f, ringHz = 61f, evenTiming = 0.85f,
                        hp = 240f, lp = 3600f, drive = 1.4f, hiss = 0.012f, crackle = 0f, crushHz = 7350, crushBits = 7,
                        squelch = false, dataChirp = true, combMs = 2.6f, gain = 0.7f };
                case VoiceKind.Guard:
                    // 경비 잡담: 무전기 없이 몇 미터 앞에서 들리는 낮은 남자 목소리
                    return new Preset { f0 = 112f, syllPerSec = 6.6f, formantScale = 0.84f, declination = 0.14f, jitter = 0.035f,
                        fryEnd = 0.2f, breathiness = 0.06f, hp = 120f, lp = 2400f, drive = 1.1f, hiss = 0f, crackle = 0f,
                        squelch = false, gain = 0.5f };
                case VoiceKind.Self:
                    // GHOST-7(하회탈 로봇): 작고 부드러운 목소리에 금속성 울림
                    return new Preset { f0 = 150f, syllPerSec = 5.8f, formantScale = 0.97f, declination = 0.12f, jitter = 0.012f,
                        fryEnd = 0.1f, breathiness = 0.03f, buzz = 0.25f, hp = 200f, lp = 3400f, drive = 1.2f, hiss = 0f, crackle = 0f,
                        squelch = false, combMs = 4.2f, gain = 0.55f };
            }
            return null;
        }

        // ---------------- 대사 → 음절 ----------------

        enum Onset { None, Stop, Aspirated, Tense, Affricate, Fricative, Nasal, Liquid, H }
        enum Coda { None, Nasal, Liquid, Stop }

        struct Syll
        {
            public float f1, f2, f3;       // 모음 목표 포먼트
            public float g1, g2;           // 이중모음 시작점(F1,F2). 0이면 없음
            public Onset onset;
            public Coda coda;
            public float pauseAfter;       // 이 음절 뒤 쉼(초)
            public bool phraseEnd, question, sentenceEnd;
        }

        // 한국어 단모음 포먼트(성인 여성 기준 Hz): ㅏ ㅓ ㅗ ㅜ ㅡ ㅣ ㅔ(ㅐ)
        static readonly float[,] V =
        {
            { 880f, 1520f, 2800f }, // 0 ㅏ
            { 660f, 1160f, 2750f }, // 1 ㅓ
            { 460f, 860f, 2700f },  // 2 ㅗ
            { 380f, 960f, 2650f },  // 3 ㅜ
            { 410f, 1560f, 2800f }, // 4 ㅡ
            { 330f, 2700f, 3250f }, // 5 ㅣ
            { 540f, 2200f, 2900f }, // 6 ㅔ/ㅐ
        };

        // 중성 21자 → (목표 모음, 시작 활음: -1 없음, 5 ㅣ계, 3 ㅜ계, 4 ㅡ계)
        static readonly int[,] Jung =
        {
            {0,-1},{6,-1},{0,5},{6,5},{1,-1},{6,-1},{1,5},{6,5},{2,-1},{0,3},{6,3},
            {6,3},{2,5},{3,-1},{1,3},{6,3},{5,3},{3,5},{4,-1},{5,4},{5,-1}
        };

        static Onset OnsetOf(int cho)
        {
            switch (cho)
            {
                case 0: case 3: case 7: return Onset.Stop;           // ㄱ ㄷ ㅂ
                case 1: case 4: case 8: case 10: case 13: return Onset.Tense; // ㄲ ㄸ ㅃ ㅆ ㅉ
                case 15: case 16: case 17: return Onset.Aspirated;   // ㅋ ㅌ ㅍ
                case 12: case 14: return Onset.Affricate;            // ㅈ ㅊ
                case 9: return Onset.Fricative;                      // ㅅ
                case 18: return Onset.H;                             // ㅎ
                case 2: case 6: return Onset.Nasal;                  // ㄴ ㅁ
                case 5: return Onset.Liquid;                         // ㄹ
            }
            return Onset.None;                                       // ㅇ
        }

        static Coda CodaOf(int jong)
        {
            switch (jong)
            {
                case 0: return Coda.None;
                case 4: case 5: case 6: case 16: case 21: return Coda.Nasal; // ㄴ ㄵ ㄶ ㅁ ㅇ
                case 8: case 9: case 10: case 11: case 12: case 13: case 14: case 15: return Coda.Liquid; // ㄹ 계열
            }
            return Coda.Stop;
        }

        /// <summary>리치 텍스트 꼬리표(&lt;color&gt; 등)를 지운다</summary>
        public static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            bool inTag = false;
            foreach (char c in s)
            {
                if (c == '<') { inTag = true; continue; }
                if (c == '>') { inTag = false; continue; }
                if (!inTag) sb.Append(c);
            }
            return sb.ToString();
        }

        static List<Syll> Parse(string text, Random rng)
        {
            var list = new List<Syll>();
            void Pause(float sec, bool end, bool q, bool sent)
            {
                if (list.Count == 0) return;
                var s = list[list.Count - 1];
                s.pauseAfter = Math.Max(s.pauseAfter, sec);
                s.phraseEnd |= end; s.question |= q; s.sentenceEnd |= sent;
                list[list.Count - 1] = s;
            }
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 0xAC00 && c <= 0xD7A3)
                {
                    int code = c - 0xAC00;
                    int jong = code % 28, jung = (code / 28) % 21, cho = code / 28 / 21;
                    int v = Jung[jung, 0], g = Jung[jung, 1];
                    var s = new Syll
                    {
                        f1 = V[v, 0], f2 = V[v, 1], f3 = V[v, 2],
                        onset = OnsetOf(cho), coda = CodaOf(jong),
                    };
                    if (g >= 0) { s.g1 = V[g, 0]; s.g2 = V[g, 1]; }
                    list.Add(s);
                }
                else if (char.IsLetterOrDigit(c))
                {
                    // 숫자·영문(98%, GHOST-7 등): 글자마다 가짜 음절 하나(모음은 난수)
                    int v = rng.Next(7);
                    list.Add(new Syll { f1 = V[v, 0], f2 = V[v, 1], f3 = V[v, 2],
                        onset = (Onset)(1 + rng.Next(8)), coda = rng.Next(3) == 0 ? Coda.Stop : Coda.None });
                }
                else if (c == '%') list.Add(new Syll { f1 = V[4, 0], f2 = V[4, 1], f3 = V[4, 2], onset = Onset.Fricative, coda = Coda.Nasal });
                else if (c == ' ') Pause(0.035f, false, false, false);
                else if (c == ',' || c == '·' || c == ':' || c == ';') Pause(0.2f, true, false, false);
                else if (c == '—' || c == '-' || c == '→' || c == '(' || c == ')' || c == '「' || c == '」') Pause(0.24f, true, false, false);
                else if (c == '.' || c == '!' || c == '。')
                {
                    // 「……」는 마침표 여럿 또는 줄임표 글자 → 더 긴 쉼
                    Pause(0.36f, true, false, true);
                }
                else if (c == '…') Pause(0.55f, true, false, true);
                else if (c == '?') Pause(0.4f, true, true, true);
                else if (c == '\n') Pause(0.3f, true, false, true);
            }
            if (list.Count > 0) { var s = list[list.Count - 1]; s.phraseEnd = true; s.sentenceEnd = true; list[list.Count - 1] = s; }
            return list;
        }

        // ---------------- 필터 ----------------

        struct Biquad
        {
            float b0, b1, b2, a1, a2, z1, z2;
            public static Biquad Make(int type, float f, float q)
            {
                // RBJ: 0 저역통과, 1 고역통과, 2 대역통과(봉우리 0dB)
                var bq = new Biquad();
                bq.Set(type, f, q);
                return bq;
            }
            public void Set(int type, float f, float q)
            {
                f = Math.Max(20f, Math.Min(f, SampleRate * 0.45f));
                double w = 2 * Math.PI * f / SampleRate, cs = Math.Cos(w), sn = Math.Sin(w), al = sn / (2 * q);
                double nb0, nb1, nb2, a0 = 1 + al;
                if (type == 0) { nb0 = (1 - cs) / 2; nb1 = 1 - cs; nb2 = (1 - cs) / 2; }
                else if (type == 1) { nb0 = (1 + cs) / 2; nb1 = -(1 + cs); nb2 = (1 + cs) / 2; }
                else { nb0 = al; nb1 = 0; nb2 = -al; }
                b0 = (float)(nb0 / a0); b1 = (float)(nb1 / a0); b2 = (float)(nb2 / a0);
                a1 = (float)(-2 * cs / a0); a2 = (float)((1 - al) / a0);
            }
            public float Run(float x)
            {
                float y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }

        // ---------------- 합성 ----------------

        /// <summary>
        /// 대사 한 줄의 말소리를 만든다. maxSeconds(자막이 떠 있는 시간)를 넘지 않게 말을 조금 빠르게 하고,
        /// 그래도 길면 뒤를 자르고 끝 잡음으로 닫는다. 반환: 모노 표본(SampleRate). 말할 것이 없으면 null.
        /// </summary>
        public static float[] Render(string rawText, VoiceKind kind, float maxSeconds)
        {
            var p = Get(kind);
            if (p == null) return null;
            string text = StripTags(rawText);
            int seed = 17;
            foreach (char ch in text) seed = seed * 31 + ch;
            var rng = new Random(seed ^ (int)kind * 7919);
            var sylls = Parse(text, rng);
            if (sylls.Count == 0) return null;

            float lead = p.squelch ? 0.07f : p.dataChirp ? 0.16f : 0.02f; // 말 앞 여백(딸깍·삑)
            float tail = p.squelch ? 0.16f : 0.08f;
            float baseDur = 1f / p.syllPerSec;

            // 음절 길이(마침 음절은 늘인다) + 쉼
            var dur = new float[sylls.Count];
            float speech = 0f;
            for (int i = 0; i < sylls.Count; i++)
            {
                float d = baseDur * (1f + (1f - p.evenTiming) * (float)(rng.NextDouble() * 0.36 - 0.18));
                if (sylls[i].coda != Coda.None) d *= 1.08f;
                if (sylls[i].sentenceEnd) d *= 1f + 0.5f * (1f - p.evenTiming);
                dur[i] = d;
                speech += d + sylls[i].pauseAfter;
            }
            // 자막 시간 안에 맞춘다: 0.72배까지 빠르게, 그 뒤는 자른다
            float budget = Math.Max(0.4f, maxSeconds - 0.45f) - lead - tail;
            float speed = 1f;
            if (speech > budget) speed = Math.Max(0.72f, budget / speech);
            float total = lead + Math.Min(speech * speed, budget) + tail;
            int n = (int)(total * SampleRate);
            var buf = new float[n];

            // 음절 시작 시각
            var start = new float[sylls.Count];
            float t = lead;
            for (int i = 0; i < sylls.Count; i++) { start[i] = t; t += (dur[i] + sylls[i].pauseAfter) * speed; }
            int speechEndSample = Math.Min(n, (int)((total - tail) * SampleRate));

            // 구절별 억양(구절 안에서 서서히 내림)
            var f0s = new float[sylls.Count];
            {
                int ph0 = 0;
                for (int i = 0; i < sylls.Count; i++)
                {
                    if (!sylls[i].phraseEnd && i != sylls.Count - 1) continue;
                    int len = i - ph0 + 1;
                    float startHi = 1.06f + (float)rng.NextDouble() * 0.05f;
                    for (int k = ph0; k <= i; k++)
                    {
                        float x = len <= 1 ? 1f : (k - ph0) / (float)(len - 1);
                        float f = startHi - p.declination * x;
                        if (k == ph0 + 1 && len > 3) f += 0.04f; // 둘째 음절 살짝 올림(한국어 구절 첫머리)
                        f *= 1f + p.jitter * (float)(rng.NextDouble() * 2 - 1);
                        if (p.pitchSteps >= 2)
                        {
                            // 기계 억양: 두 칸(낮음·높음)으로만. 문장 끝은 낮은 칸
                            int step = ((seed >> (k % 13)) ^ k) & 1;
                            f = step == 0 ? 1f : 1.122f;
                            if (k == i && sylls[k].sentenceEnd) f = 0.944f;
                        }
                        f0s[k] = f;
                    }
                    if (sylls[i].question) f0s[i] *= 1.28f;
                    ph0 = i + 1;
                }
            }

            // 성대 소리 → 포먼트 셋 → 합치기
            var bp1 = new Biquad(); var bp2 = new Biquad(); var bp3 = new Biquad();
            var nasalLp = Biquad.Make(0, 320f, 0.9f);
            var fricHp = Biquad.Make(1, 3200f, 0.7f);
            var burstBp = Biquad.Make(2, 1800f, 1.2f);
            var hBp = new Biquad();
            double phase = 0, ringPh = 0;
            float cf1 = sylls[0].f1, cf2 = sylls[0].f2, cf3 = sylls[0].f3;
            float cf0 = p.f0 * f0s[0];
            int si = 0;
            const int Block = 32;
            float fs = p.formantScale;
            float lastSrc = 0f;

            for (int b = 0; b < n; b += Block)
            {
                float tb = b / (float)SampleRate;
                while (si + 1 < sylls.Count && tb >= start[si + 1]) si++;
                var s = sylls[si];
                float sd = dur[si] * speed;
                float u = (tb - start[si]) / sd; // 음절 안 진행(0~1, 넘으면 쉼)

                // 목표 포먼트: 이중모음이면 앞 35%는 활음에서 미끄러져 온다
                float tf1 = s.f1, tf2 = s.f2, tf3 = s.f3;
                if (s.g1 > 0f && u < 0.35f) { float k = Math.Max(0f, u) / 0.35f; tf1 = s.g1 + (s.f1 - s.g1) * k; tf2 = s.g2 + (s.f2 - s.g2) * k; }
                float glide = s.g1 > 0f ? 0.5f : 0.22f;
                cf1 += (tf1 - cf1) * glide; cf2 += (tf2 - cf2) * glide; cf3 += (tf3 - cf3) * 0.15f;

                // 음높이: 문장 끝 음절은 떨어뜨리고(건조한 말투) 거칠게
                float tf0 = p.f0 * f0s[si];
                bool fry = s.sentenceEnd && p.fryEnd > 0f && u > 0.4f;
                if (fry) tf0 *= 1f - 0.25f * p.fryEnd * Math.Min(1f, (u - 0.4f) / 0.6f);
                cf0 += (tf0 - cf0) * (p.pitchSteps >= 2 ? 0.6f : 0.18f);

                bp1.Set(2, cf1 * fs, 5.5f); bp2.Set(2, cf2 * fs, 7f); bp3.Set(2, cf3 * fs, 9f);
                hBp.Set(2, cf2 * fs, 2.5f); // ㅎ: 다음 모음 모양의 숨소리

                int end = Math.Min(n, b + Block);
                for (int i = b; i < end; i++)
                {
                    float ti = i / (float)SampleRate;
                    if (i >= speechEndSample) break;
                    float ui = (ti - start[si]) / sd;
                    if (ui < 0f || ui > 1f) continue; // 쉼: 아무 소리도 안 냄(잡음은 아래에서)

                    // 음절 모양: 초성(앞 0~25%) → 모음 → 종성(끝 18%)
                    float onsetLen = s.onset == Onset.None ? 0f : s.onset == Onset.Nasal || s.onset == Onset.Liquid ? 0.16f
                        : s.onset == Onset.Fricative || s.onset == Onset.H || s.onset == Onset.Affricate ? 0.26f : 0.12f;
                    float codaStart = s.coda == Coda.None ? 1f : 0.8f;
                    float env = Math.Min(1f, ui / 0.06f) * Math.Min(1f, (1f - ui) / 0.12f);
                    env = Math.Max(0f, env);

                    // 성대 소리: 톱니(사람) ↔ 네모 펄스(기계)
                    float f0now = cf0;
                    if (fry && rng.NextDouble() < 0.02 * p.fryEnd * 3) phase += 0.25; // 긁는 소리: 주기 가끔 건너뜀
                    phase += f0now / SampleRate;
                    if (phase >= 1) phase -= Math.Floor(phase);
                    float saw = (float)(1 - 2 * phase);
                    float sq = phase < 0.32 ? 1f : -0.47f;
                    float src = saw * (1f - p.buzz) + sq * p.buzz;
                    float noise = (float)(rng.NextDouble() * 2 - 1);
                    src = src * (1f - p.breathiness) + noise * p.breathiness * 2f;
                    src = 0.7f * src + 0.3f * lastSrc; lastSrc = src; // 고역 조금 깎기(성대 기울기)

                    float vowel = bp1.Run(src) * 1.0f + bp2.Run(src) * 0.55f + bp3.Run(src) * 0.22f;
                    // 잡음 갈래는 표본마다 한 번씩만 돌린다(필터 상태가 섞이지 않게)
                    float burst = burstBp.Run(noise), fric = fricHp.Run(noise), breathN = hBp.Run(noise), nasal = nasalLp.Run(src);
                    float o = 0f;
                    if (ui < onsetLen)
                    {
                        float k = ui / onsetLen;
                        switch (s.onset)
                        {
                            // 자음 소리(cons)는 k=1에서 0이 되고, 모음(vowel)은 Ramp로 0→1 — 경계에서 소리가 튀지 않는다
                            case Onset.Stop: o = (k < 0.4f ? 0f : burst * 1.6f * Math.Max(0f, 1f - (k - 0.4f) / 0.3f)) + vowel * Ramp(k, 0.45f); break;
                            case Onset.Tense: o = (k < 0.6f ? 0f : burst * 0.9f * Math.Max(0f, 1f - (k - 0.6f) / 0.15f)) + vowel * Ramp(k, 0.6f); break;
                            case Onset.Aspirated: o = (k < 0.3f ? 0f : (fric * 0.9f + burst * 0.4f) * (1f - k)) + vowel * Ramp(k, 0.55f); break;
                            case Onset.Affricate: o = (k < 0.25f ? 0f : fric * 1.2f * (1f - k)) + vowel * Ramp(k, 0.5f); break;
                            case Onset.Fricative: o = fric * 1.1f * Math.Min(1f, k * 3f) * (1f - k) + vowel * Ramp(k, 0.6f); break;
                            case Onset.H: o = breathN * 0.9f * (1f - k) + vowel * k; break;
                            case Onset.Nasal: o = nasal * 1.4f * (1f - k) + vowel * Ramp(k, 0.2f); break;
                            case Onset.Liquid: o = vowel * (0.55f + 0.45f * k); break;
                        }
                    }
                    else if (ui > codaStart)
                    {
                        float k = (ui - codaStart) / (1f - codaStart);
                        switch (s.coda)
                        {
                            case Coda.Nasal: o = nasal * 1.3f * k + vowel * (1f - k); break;
                            case Coda.Liquid: o = vowel * (1f - k * 0.6f) * 0.8f; break;
                            default: o = vowel * Math.Max(0f, 1f - k * 3f); break; // 터짐 받침: 막혀 끊긴다
                        }
                    }
                    else o = vowel;

                    float amp = 0.9f + 0.1f * (float)Math.Sin(si * 2.3);
                    buf[i] += o * env * amp * 0.9f;
                }
            }

            // 기계음 처리: 고리 변조 · 금속성 울림
            if (p.ringMod > 0f)
                for (int i = 0; i < n; i++)
                {
                    ringPh += p.ringHz / SampleRate;
                    float r = (float)Math.Sin(2 * Math.PI * ringPh);
                    buf[i] = buf[i] * (1f - p.ringMod) + buf[i] * r * p.ringMod * 1.6f;
                }
            if (p.combMs > 0f)
            {
                int d = Math.Max(1, (int)(p.combMs * 0.001f * SampleRate));
                for (int i = d; i < n; i++) buf[i] += buf[i - d] * 0.45f;
            }

            // 목소리 크기를 먼저 맞춘다(그래야 찌그러짐·잡음 비율이 대사마다 같다)
            {
                float vp = 0f;
                for (int i = 0; i < n; i++) vp = Math.Max(vp, Math.Abs(buf[i]));
                if (vp < 1e-5f) return null;
                float g = 0.6f / vp;
                for (int i = 0; i < n; i++) buf[i] *= g;
            }

            // 무전 앞뒤: 딸깍 + 짧은 잡음 / 아르고스는 데이터 삑 두 번
            int speechStart = (int)(lead * SampleRate);
            if (p.squelch)
            {
                Click(buf, 0, 0.6f, rng);
                for (int i = 0; i < speechStart && i < n; i++) buf[i] += (float)(rng.NextDouble() * 2 - 1) * 0.25f * (1f - i / (float)speechStart);
                int tailStart = speechEndSample;
                int tailLen = n - tailStart;
                for (int i = 0; i < tailLen; i++)
                {
                    float k = i / (float)tailLen;
                    buf[tailStart + i] += (float)(rng.NextDouble() * 2 - 1) * 0.42f * (k < 0.08f ? k / 0.08f : 1f - (k - 0.08f) / 0.92f);
                }
                Click(buf, Math.Max(0, n - 220), 0.7f, rng);
            }
            if (p.dataChirp)
            {
                Tone(buf, (int)(0.012f * SampleRate), 0.045f, 1320f, 0.32f);
                Tone(buf, (int)(0.07f * SampleRate), 0.05f, 1760f, 0.32f);
                Tone(buf, Math.Max(0, speechEndSample + (int)(0.015f * SampleRate)), 0.04f, 990f, 0.22f);
            }

            // 무전 잡음(쉿)·지직: 송신 중 내내 깔린다. 대역 필터 앞에 넣어 무전기 대역 안에만 남게 한다
            float crackRate = p.crackle / SampleRate;
            for (int i = 0; i < n; i++)
            {
                if (p.hiss > 0f) buf[i] += (float)(rng.NextDouble() * 2 - 1) * p.hiss;
                if (crackRate > 0f && rng.NextDouble() < crackRate) Click(buf, i, 0.15f + (float)rng.NextDouble() * 0.2f, rng);
            }

            // 대역(무전기) → 찌그러짐 → 디지털 낮춤
            var hp1 = Biquad.Make(1, p.hp, 0.707f); var hp2 = Biquad.Make(1, p.hp, 0.707f);
            var lp1 = Biquad.Make(0, p.lp, 0.707f); var lp2 = Biquad.Make(0, p.lp, 0.707f);
            float hold = 0f; int holdN = 0;
            int holdEvery = p.crushHz > 0 ? Math.Max(1, SampleRate / p.crushHz) : 1;
            float q = p.crushBits > 0 ? (1 << (p.crushBits - 1)) : 0f;
            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = buf[i];
                x = lp2.Run(lp1.Run(hp2.Run(hp1.Run(x))));
                x = (float)Math.Tanh(x * p.drive) / (float)Math.Tanh(p.drive);
                if (p.crushHz > 0)
                {
                    if (holdN-- <= 0) { hold = x; holdN = holdEvery - 1; }
                    x = hold;
                }
                if (q > 0f) x = (float)Math.Round(x * q) / q;
                buf[i] = x;
                peak = Math.Max(peak, Math.Abs(x));
            }
            // 크기 맞춤(봉우리 기준) + 끝 잘림 소리 없앰
            float norm = peak > 1e-4f ? p.gain / peak : 0f;
            int fade = Math.Min(n, 160);
            for (int i = 0; i < n; i++)
            {
                float g = norm;
                if (i >= n - fade) g *= (n - i) / (float)fade;
                buf[i] *= g;
            }
            return buf;
        }

        /// <summary>from에서 0, 1에서 1로 부드럽게 오른다</summary>
        static float Ramp(float k, float from)
        {
            float x = Math.Max(0f, Math.Min(1f, (k - from) / (1f - from)));
            return x * x * (3f - 2f * x);
        }

        static void Click(float[] buf, int at, float amp, Random rng)
        {
            for (int k = 0; k < 40 && at + k < buf.Length; k++)
                buf[at + k] += amp * (float)Math.Exp(-k / 6.0) * (k % 2 == 0 ? 1f : -0.6f) * (0.8f + 0.4f * (float)rng.NextDouble());
        }

        static void Tone(float[] buf, int at, float sec, float hz, float amp)
        {
            int len = (int)(sec * SampleRate);
            for (int k = 0; k < len && at + k < buf.Length; k++)
            {
                float env = Math.Min(1f, k / 60f) * Math.Min(1f, (len - k) / 120f);
                buf[at + k] += amp * env * (Math.Sin(2 * Math.PI * hz * k / SampleRate) > 0 ? 1f : -1f) * 0.6f;
            }
        }
    }
}

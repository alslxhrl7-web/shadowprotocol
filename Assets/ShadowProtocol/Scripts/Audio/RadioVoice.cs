using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol.Audio
{
    /// <summary>
    /// 무전 말소리 재생기(2026-12-15). GuardDirector.Radio(무전 자막)를 듣고, 자막이 화면에 뜨는 순간에 맞춰
    /// 화자(마더·아르고스·경비·GHOST-7)별 절차 합성 말소리(RadioVoiceSynth)를 낸다.
    /// - 다른 파일을 고치지 않고 붙는다: 스스로 생겨나(RuntimeInitializeOnLoadMethod) Radio 이벤트를 구독한다.
    /// - GameUI의 무전 자막 대기열과 같은 규칙(실시간 시계, 일시정지 중 멈춤, 앞 자막이 끝나야 다음)으로
    ///   자체 대기열을 돌려 자막과 소리가 어긋나지 않게 한다.
    /// - 기록 조각·안내 문구처럼 화자가 없는 자막은 소리를 내지 않는다.
    /// - 볼륨은 효과음 볼륨(GameSettings.SfxVolume)을 따른다.
    /// </summary>
    public class RadioVoice : MonoBehaviour
    {
        public static RadioVoice Instance { get; private set; }

        /// <summary>끄면 자막만 나온다(설정 메뉴나 시험용)</summary>
        public static bool Enabled = true;
        /// <summary>말소리 전체 크기(효과음 볼륨에 곱한다)</summary>
        public static float Volume = 0.8f;

        // 경비 잡담 이름표 색(StoryDirector.Guard와 같은 색)
        const string GuardColorTag = "<color=#FFD24D>";

        class Item
        {
            public string key;
            public VoiceKind kind;
            public float seconds;
            public AudioClip clip;                                  // 이미 만든 소리(캐시)
            public System.Threading.Tasks.Task<float[]> job;        // 만드는 중인 소리(백그라운드)
            public float wait;                                      // 자막이 뜬 뒤 소리를 기다린 시간
        }
        Item current;

        readonly Queue<Item> queue = new Queue<Item>();
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        AudioSource src;
        float timer;
        bool wasPaused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("RadioVoice");
            DontDestroyOnLoad(go);
            go.AddComponent<RadioVoice>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.ignoreListenerPause = true; // 일시정지는 아래에서 직접 다룬다
            src.priority = 32;
        }

        void OnEnable()
        {
            GuardDirector.Radio += OnRadio;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDisable()
        {
            GuardDirector.Radio -= OnRadio;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var c in cache.Values) if (c != null) Destroy(c);
            cache.Clear();
        }

        /// <summary>장면을 다시 불러오면 GameUI의 자막 대기열도 새로 생긴다 → 같이 비운다</summary>
        void OnSceneLoaded(Scene s, LoadSceneMode m)
        {
            queue.Clear();
            current = null;
            timer = 0f;
            if (src != null) src.Stop();
        }

        void OnRadio(string text, float seconds)
        {
            // 소리는 들어오는 즉시 백그라운드에서 만든다(한 줄 10~30ms — 여러 줄이 한꺼번에 와도 화면이 멈추지 않게)
            var kind = Enabled ? SpeakerOf(text) : VoiceKind.None;
            var it = new Item { seconds = seconds, kind = kind };
            if (kind != VoiceKind.None)
            {
                it.key = KeyOf(text, kind, seconds);
                if (!cache.TryGetValue(it.key, out it.clip) || it.clip == null)
                {
                    string body = BodyOf(text);
#if UNITY_WEBGL
                    it.job = System.Threading.Tasks.Task.FromResult(RadioVoiceSynth.Render(body, kind, seconds));
#else
                    it.job = System.Threading.Tasks.Task.Run(() => RadioVoiceSynth.Render(body, kind, seconds));
#endif
                }
            }
            queue.Enqueue(it);
        }

        static string KeyOf(string text, VoiceKind kind, float seconds) => (int)kind + "|" + seconds.ToString("0.0") + "|" + text;

        AudioClip MakeClip(string key, VoiceKind kind, float[] data)
        {
            if (data == null || data.Length == 0) return null;
            var c = AudioClip.Create("RadioVoice_" + kind, data.Length, 1, RadioVoiceSynth.SampleRate, false);
            c.SetData(data, 0);
            if (cache.Count > 96) { foreach (var old in cache.Values) if (old != null && old != src.clip) Destroy(old); cache.Clear(); }
            cache[key] = c;
            return c;
        }

        /// <summary>자막 앞머리(화자 이름표)로 음색을 고른다</summary>
        public static VoiceKind SpeakerOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return VoiceKind.None;
            if (text.StartsWith(StoryDirector.Mother)) return VoiceKind.Mother;
            if (text.StartsWith(StoryDirector.Argus)) return VoiceKind.Argus;
            if (text.StartsWith(StoryDirector.Self)) return VoiceKind.Self;
            if (text.StartsWith(GuardColorTag)) return VoiceKind.Guard;
            return VoiceKind.None;
        }

        /// <summary>이름표를 뗀 실제 대사</summary>
        static string BodyOf(string text)
        {
            if (!text.StartsWith("<color")) return text;
            int cut = text.IndexOf("</color>", System.StringComparison.Ordinal);
            return cut >= 0 ? text.Substring(cut + "</color>".Length) : text;
        }

        /// <summary>자막 없이 말소리만 바로 낸다(컷신·시험용, 이 자리에서 바로 합성한다)</summary>
        public void SpeakNow(string text, VoiceKind kind, float seconds)
        {
            string key = KeyOf(text, kind, seconds);
            if (!cache.TryGetValue(key, out var c) || c == null)
                c = MakeClip(key, kind, RadioVoiceSynth.Render(BodyOf(text), kind, seconds));
            if (c == null) return;
            src.Stop();
            src.clip = c;
            src.volume = Volume * GameSettings.SfxVolume;
            src.Play();
        }

        void Update()
        {
            // GameUI.UpdateRadio와 같은 규칙으로 돈다(실시간, 일시정지 중엔 시간이 멈춘다)
            var gm = GameManager.Instance;
            if (gm == null) return; // GameUI도 GameManager가 없으면 자막 대기열을 멈춘다
            bool paused = gm.Flow == GameManager.FlowState.Paused;
            if (paused != wasPaused)
            {
                wasPaused = paused;
                if (paused) src.Pause(); else src.UnPause();
            }
            if (paused) return;
            if (src.isPlaying) src.volume = Volume * GameSettings.SfxVolume;

            float dt = Time.unscaledDeltaTime;
            // 자막은 떴는데 소리가 아직 만드는 중이면 조금(0.35초까지) 기다렸다 낸다. 더 늦으면 이 줄은 건너뛴다
            if (current != null && current.job != null)
            {
                current.wait += dt;
                if (current.job.IsCompleted)
                {
                    var job = current.job; current.job = null;
                    if (job.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && current.wait < 0.35f)
                        Play(MakeClip(current.key, current.kind, job.Result));
                }
                else if (current.wait >= 0.35f) current.job = null;
            }

            if (timer > 0f) { timer -= dt; return; }
            if (queue.Count == 0) return;
            current = queue.Dequeue();
            timer = current.seconds;
            src.Stop();
            if (!Enabled) { current.job = null; return; }
            if (current.clip == null && current.key != null && cache.TryGetValue(current.key, out var cached) && cached != null)
                current.clip = cached; // 같은 줄이 앞에서 이미 만들어졌다
            if (current.clip != null) { current.job = null; Play(current.clip); }
        }

        void Play(AudioClip c)
        {
            if (c == null) return;
            src.clip = c;
            src.volume = Volume * GameSettings.SfxVolume;
            src.Play();
        }
    }
}

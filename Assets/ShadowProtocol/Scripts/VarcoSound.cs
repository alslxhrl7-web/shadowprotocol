using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// VARCO Sound로 뽑은 소리를 이름으로 꺼내는 창구(2026-12-11, 목록은 Docs/SOUND_LIST.md).
    /// 파일은 Assets/ShadowProtocol/Resources/VarcoAudio/ 에 둔다: 이름.wav 또는 이름_0.wav, 이름_1.wav …(변형).
    /// 파일이 없으면 null/빈 배열 → 부르는 쪽이 지금의 합성음을 그대로 쓴다(없어도 게임은 그대로 돈다).
    /// </summary>
    public static class VarcoSound
    {
        // 2026-12-19 사용자 "지금 만든 소리는 하나도 안 어울린다, 적용한 것 빼고 새로 만들어놔": 옛 소리(VarcoAudio · 합성음)는 더 읽지 않는다.
        // 새 소리(Tools/SoundForge)는 사용자가 듣고 좋다고 하면 Resources/GameAudio에 넣는다. 파일이 없으면 그 소리는 안 난다
        const string Folder = "GameAudio/";
        static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();

        public static AudioClip[] Set(string name)
        {
            if (cache.TryGetValue(name, out var hit)) return hit;
            var list = new List<AudioClip>();
            var single = Resources.Load<AudioClip>(Folder + name);
            if (single != null) list.Add(single);
            for (int i = 0; i < 8; i++)
            {
                var c = Resources.Load<AudioClip>(Folder + name + "_" + i);
                if (c == null) { if (i > 0) break; else continue; }
                list.Add(c);
            }
            var arr = list.ToArray();
            cache[name] = arr;
            Debug.Log("[VarcoSound] " + name + " 변형 " + arr.Length + "개"); // 이름마다 한 번(실행 기록으로 소리가 붙었는지 확인)
            return arr;
        }

        public static bool Has(string name) => Set(name).Length > 0;
        public static AudioClip First(string name) { var a = Set(name); return a.Length > 0 ? a[0] : null; }
        public static AudioClip Any(string name) 
        {
            var a = Set(name);
            if (a.Length < 2) return a.Length > 0 ? a[0] : null;
            int i = Random.Range(0, a.Length);
            if (lastPick.TryGetValue(name, out int p) && p == i) i = (i + 1 + Random.Range(0, a.Length - 1)) % a.Length; // 같은 녹음을 잇달아 틀지 않는다
            lastPick[name] = i;
            return a[i];
        }
        static readonly Dictionary<string, int> lastPick = new Dictionary<string, int>();

        /// <summary>자리에서 한 번 재생. 파일이 없으면 false(부르는 쪽이 옛 소리를 낸다).</summary>
        public static bool PlayAt(string name, Vector3 pos, float vol = 1f, float minDist = 1f, float maxDist = 20f, float pitchJitter = 0.04f)
        {
            var c = Any(name);
            var am = AudioManager.Instance;
            if (c == null || am == null) return false;
            am.PlayAt(c, pos, vol, minDist, maxDist, 1f + Random.Range(-pitchJitter, pitchJitter));
            return true;
        }

        /// <summary>화면 소리(2D)로 한 번 재생. 파일이 없으면 false.</summary>
        public static bool PlayUI(string name, float vol = 1f)
        {
            var c = Any(name);
            var am = AudioManager.Instance;
            if (c == null || am == null) return false;
            am.PlayUI(c, vol);
            return true;
        }

        public static void PlayUIDelayed(string name, float delay, float vol = 1f)
        {
            var c = Any(name);
            var am = AudioManager.Instance;
            if (c != null && am != null) am.PlayUIDelayed(c, delay, vol);
        }

        /// <summary>잠깐 뒤에 자리에서 재생(쓰러지는 소리처럼 동작보다 늦게 나야 하는 것)</summary>
        public static void PlayAtDelayed(string name, Vector3 pos, float delay, float vol = 1f, float minDist = 1f, float maxDist = 20f)
        {
            var c = Any(name);
            var am = AudioManager.Instance;
            if (c != null && am != null) am.PlayAtDelayed(c, pos, delay, vol, minDist, maxDist);
        }
    }

    /// <summary>
    /// 공간 소리(환경음)와 탈출 연출 소리(2026-12-11). 씬 수정 없이 스스로 붙는다. 실행 옵션 -no-ambience 로 끈다.
    /// 주인공이 있는 구역(부두 · 야드 · 창고 · 서버실)에 따라 반복 재생 4개의 크기를 부드럽게 섞는다.
    /// 탈출 단계: 경보 버저(반복)와 마더의 오토바이 공회전(오토바이 자리에서 3D)이 켜진다.
    /// 파일이 하나도 없으면 아무것도 만들지 않는다.
    /// </summary>
    public class AmbienceDirector : MonoBehaviour
    {
        static bool disabled;
        AudioSource harbor, yard, hall, server, alarm, bike, drag;
        readonly List<AudioSource> lasers = new List<AudioSource>();
        Transform player;
        PlayerController pc;
        PlayerTools tools;
        float eventT = 14f;
        float lookT;
        readonly float[] level = new float[4];

        [Tooltip("환경음 전체 크기")] public float ambienceGain = 0.55f;
        [Tooltip("경보 버저 크기")] public float alarmGain = 0.32f;
        [Tooltip("오토바이 공회전 크기")] public float bikeGain = 0.8f;
        [Tooltip("기절한 경비를 끌 때의 소리 크기")] public float dragGain = 0.6f;
        [Tooltip("레이저 발생기 소리 크기")] public float laserGain = 0.3f;
        [Tooltip("멀리서 가끔 나는 소리(뱃고동 · 크레인 · 철문) 크기")] public float distantGain = 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-ambience") >= 0) disabled = true;
            SceneManager.sceneLoaded += (s, m) => Attach();
            Attach();
        }

        static void Attach()
        {
            if (disabled || FindFirstObjectByType<AmbienceDirector>() != null) return;
            if (AudioManager.Instance == null) return;
            ReplaceOneShots(AudioManager.Instance);
            bool any = VarcoSound.Has("amb_harbor_night") || VarcoSound.Has("amb_yard_night") || VarcoSound.Has("amb_warehouse")
                || VarcoSound.Has("amb_server_room") || VarcoSound.Has("alarm_klaxon") || VarcoSound.Has("bike_idle");
            if (any) new GameObject("AmbienceDirector").AddComponent<AmbienceDirector>();
            if (VarcoSound.Has("music_stealth") && FindFirstObjectByType<VarcoMusicDirector>() == null)
                new GameObject("VarcoMusicDirector").AddComponent<VarcoMusicDirector>();
        }

        // 이미 있는 효과음 칸을 VARCO 소리로 바꾼다(파일이 있는 것만)
        static void ReplaceOneShots(AudioManager am)
        {
            var a = VarcoSound.Set("step_boot_concrete"); if (a.Length > 0) am.stepConcrete = a;
            a = VarcoSound.Set("step_metal_grate"); if (a.Length > 0) am.stepMetal = a;
            a = VarcoSound.Set("step_asphalt"); if (a.Length > 0) am.stepAsphalt = a;
            var c = VarcoSound.First("takedown"); if (c != null) am.knockout = c;
            am.radioBeep = VarcoSound.First("radio_click"); // 무전은 말소리 없이 송신 딸깍만
            am.uiClick = VarcoSound.First("ui_confirm");
            am.guardSuspicious = VarcoSound.First("guard_suspicious"); am.guardAlert = VarcoSound.First("guard_alert"); am.dataJingle = VarcoSound.First("data_secured");
            am.winSting = VarcoSound.First("sting_win"); am.failSting = VarcoSound.First("sting_fail"); am.bottleBreak = VarcoSound.First("bottle_break"); am.canLand = VarcoSound.First("can_land");
            am.pickup = VarcoSound.First("pickup"); am.throwWhoosh = VarcoSound.First("throw_whoosh"); am.checkpoint = VarcoSound.First("checkpoint");
        }

        AudioSource Loop(string name, bool spatial)
        {
            var c = VarcoSound.First(name);
            if (c == null) return null;
            var go = new GameObject("Amb_" + name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = c;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            s.spatialBlend = spatial ? 1f : 0f;
            s.dopplerLevel = 0f;
            if (spatial) { s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 2.5f; s.maxDistance = 38f; }
            s.Play();
            return s;
        }

        void Start()
        {
            harbor = Loop("amb_harbor_night", false);
            yard = Loop("amb_yard_night", false);
            hall = Loop("amb_warehouse", false);
            server = Loop("amb_server_room", false);
            alarm = Loop("alarm_klaxon", false);
            bike = Loop("bike_idle", true);
            if (bike != null)
            {
                var b = GameObject.Find("MotherBike");
                if (b != null) bike.transform.position = b.transform.position + Vector3.up * 0.6f;
                else { Destroy(bike.gameObject); bike = null; }
            }
            drag = Loop("drag_body", false);
            if (VarcoSound.Has("laser_hum"))
                foreach (var lg in FindObjectsByType<LaserGrid>(FindObjectsSortMode.None))
                {
                    var s = Loop("laser_hum", true);
                    if (s == null) break;
                    s.transform.position = lg.transform.position + Vector3.up;
                    s.minDistance = 1f; s.maxDistance = 9f;
                    s.time = Random.Range(0f, s.clip.length * 0.9f);
                    lasers.Add(s);
                }
            level[0] = 1f; // 시작은 부두
            src = new[] { harbor, yard, hall, server };
        }

        // 구역별 목표 크기: 0 부두, 1 야드, 2 창고(홀 · 사무동), 3 서버실 · 금고
        static void Targets(Vector3 p, float[] t)
        {
            t[0] = t[1] = t[2] = t[3] = 0f;
            if (p.x < -40.4f) { t[0] = 1f; t[1] = 0.25f; }
            else if (p.x < -16.3f) { t[1] = 1f; t[0] = Mathf.InverseLerp(-26f, -40.4f, p.x) * 0.5f; t[2] = Mathf.InverseLerp(-22f, -16.3f, p.x) * 0.35f; }
            else if (p.x > 6f && p.z > 12.2f) { t[3] = 1f; t[2] = 0.3f; }
            else { t[2] = 1f; t[1] = Mathf.InverseLerp(-10f, -16.3f, p.x) * 0.3f; }
        }

        readonly float[] target = new float[4];
        AudioSource[] src = new AudioSource[4];

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (player == null && (lookT -= dt) <= 0f)
            {
                lookT = 1f;
                pc = FindFirstObjectByType<PlayerController>();
                if (pc != null) { player = pc.transform; tools = pc.GetComponent<PlayerTools>(); }
            }
            if (player != null) Targets(player.position, target);
            float k = 1f - Mathf.Exp(-dt * 1.6f);
            float sfx = GameSettings.SfxVolume;
            for (int i = 0; i < 4; i++)
            {
                level[i] = Mathf.Lerp(level[i], target[i], k);
                if (src[i] != null) src[i].volume = level[i] * ambienceGain * sfx;
            }

            var gm = GameManager.Instance;
            bool extract = gm != null && gm.Phase == GameManager.MissionPhase.Extract && !GameManager.IsOver && Chapters.ChapterRunner.IsFinal;
            // 경보 버저는 건물 안에서 크게, 야드에서 작게, 부두에서는 멀리서 희미하게
            float alarmT = extract ? Mathf.Clamp01(level[2] + level[3] + level[1] * 0.45f + level[0] * 0.15f) : 0f;
            if (alarm != null) alarm.volume = Mathf.Lerp(alarm.volume, alarmT * alarmGain * sfx, k * 1.5f);
            if (bike != null) bike.volume = Mathf.Lerp(bike.volume, (extract ? bikeGain : 0f) * sfx, k);

            // 끄는 소리: 기절한 경비를 잡고 실제로 움직일 때만
            if (drag != null)
            {
                bool dragging = tools != null && tools.Dragging != null && pc != null && pc.PlanarVelocity.sqrMagnitude > 0.09f;
                drag.volume = Mathf.Lerp(drag.volume, (dragging ? dragGain : 0f) * sfx, 1f - Mathf.Exp(-dt * 6f));
            }
            for (int i = 0; i < lasers.Count; i++) if (lasers[i] != null) lasers[i].volume = laserGain * sfx;

            // 바깥(부두 · 야드)에 있을 때 멀리서 가끔 나는 소리
            bool playing = gm != null && GameManager.GameplayActive && !GameManager.IsOver;
            if (player != null && playing && level[0] + level[1] > 0.6f && (eventT -= dt) <= 0f)
            {
                eventT = Random.Range(18f, 38f);
                Vector3 p = player.position;
                bool pier = level[0] > level[1];
                int pick = Random.Range(0, 3);
                if (pick == 0) VarcoSound.PlayAt("ship_horn_far", p + new Vector3(-45f, 4f, Random.Range(-30f, 30f)), distantGain, 30f, 140f, 0.03f);
                else if (pick == 1 && pier) VarcoSound.PlayAt("crane_creak", p + new Vector3(Random.Range(-14f, 6f), 16f, Random.Range(10f, 26f)), distantGain, 12f, 70f, 0.05f);
                else VarcoSound.PlayAt("gate_creak", new Vector3(-40.4f, 1.5f, Mathf.Clamp(p.z, -8f, 8f)), distantGain * 0.8f, 4f, 30f, 0.05f);
            }
        }
    }

    /// <summary>
    /// VARCO Sound로 만든 음악(2026-12-11). music_stealth 파일이 있으면 합성 음악 3층을 끄고 이쪽이 맡는다.
    /// 곡끼리 박자 · 조가 달라 겹치지 않고 하나씩 넘긴다: 잠입(평상시) → 긴장(의심 · 수색) → 탈출(발각 · 탈출 단계),
    /// 제목 · 브리핑 화면은 타이틀 곡, 임무 성공 뒤는 결말 곡. 없는 곡은 잠입 곡으로 대신한다.
    /// </summary>
    public class VarcoMusicDirector : MonoBehaviour
    {
        static readonly string[] Names = { "music_stealth", "music_tension", "music_escape", "music_title", "music_ending" };
        static readonly float[] Gain = { 0.55f, 0.6f, 0.62f, 0.6f, 0.6f };
        readonly AudioSource[] src = new AudioSource[5];
        readonly float[] level = new float[5];
        readonly float[] lastHeard = { -99f, -99f, -99f, -99f, -99f };
        int current = -1, pending = -1;
        float pendingSince;

        void Start()
        {
            for (int i = 0; i < Names.Length; i++)
            {
                var c = VarcoSound.First(Names[i]);
                if (c == null) continue;
                var s = gameObject.AddComponent<AudioSource>();
                s.clip = c; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f;
                s.ignoreListenerPause = true;
                src[i] = s;
            }
            if (AudioManager.Instance != null) AudioManager.Instance.MusicMuted = true;
        }

        void Update()
        {
            var am = AudioManager.Instance;
            var gm = GameManager.Instance;
            if (am == null || gm == null) return;
            am.MusicMuted = true;
            bool menu = gm.Flow == GameManager.FlowState.Title || gm.Flow == GameManager.FlowState.Briefing;
            int want;
            if (menu) want = 3;
            else if (GameManager.IsOver) want = gm.CurrentResult == GameManager.Result.Won ? 4 : 0;
            else if ((gm.Phase == GameManager.MissionPhase.Extract && Chapters.ChapterRunner.IsFinal) || am.Threat == 2) want = 2;
            else if (am.Threat == 1) want = 1;
            else want = 0;
            if (src[want] == null) want = 0;
            if (src[want] == null) return;

            // 2026-12-12 기술 시험: 경비 상태가 한 프레임씩 흔들리자 긴장 ↔ 탈출 곡이 0.3초에 20번 바뀌며 탈출 곡을 매번 처음부터 틀었다.
            // 원하는 곡이 잠시 유지될 때만 바꾼다(더 급한 쪽은 0.25초, 누그러지는 쪽은 2초). 메뉴 · 결말은 바로.
            float now = Time.unscaledTime;
            if (want != pending) { pending = want; pendingSince = now; }
            bool urgentUp = current < 0 || want >= 3 || (want == 2 && current < 2) || (want == 1 && current == 0);
            float need = urgentUp ? 0.25f : 2f;
            if (current >= 3 || current == 4) need = 0f; // 메뉴 · 결말에서 넘어갈 때
            if (want != current && now - pendingSince >= need)
            {
                // 타이틀 · 결말 · 탈출 곡은 처음부터(최근 8초 안에 듣던 곡이면 이어서), 잠입 · 긴장 곡은 멈췄던 자리에서 이어서
                var s = src[want];
                bool fresh = want >= 2 && now - lastHeard[want] > 8f;
                if (fresh || (!s.isPlaying && s.time <= 0f)) { s.Stop(); s.time = 0f; s.Play(); }
                else if (!s.isPlaying) s.UnPause();
                current = want;
                Debug.Log("[VarcoMusic] " + Names[want] + " t=" + now.ToString("0.0"));
            }
            if (current >= 0) lastHeard[current] = now;
            want = current >= 0 ? current : want;

            float dt = Time.unscaledDeltaTime;
            float mv = GameSettings.MusicVolume;
            for (int i = 0; i < src.Length; i++)
            {
                if (src[i] == null) continue;
                float t = i == want ? 1f : 0f;
                float rate = t > level[i] ? 1.1f : 0.7f; // 약 1~1.5초에 걸쳐 넘긴다
                level[i] = Mathf.MoveTowards(level[i], t, dt * rate);
                src[i].volume = level[i] * Gain[i] * mv * (GameManager.IsOver && want == 0 ? 0.5f : 1f);
                if (i != want && level[i] <= 0f && src[i].isPlaying) src[i].Pause();
            }
        }
    }
}

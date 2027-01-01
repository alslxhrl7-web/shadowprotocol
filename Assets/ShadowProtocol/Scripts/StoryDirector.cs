using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 이야기 연출(2026-12-11, STORY.md 5판 「7번 창고」): 무전 대사(마더·아르고스·경비 잡담·기록 조각),
    /// 아르고스 「침입자 정체 확신도」, 금고의 사고 원본 기록, 수색조 출동, 탈출 지점의 결말 선택.
    /// 씬을 고치지 않도록 GameManager가 있는 씬이 열리면 스스로 생긴다.
    /// 5판: 화면(밤 항구·레이저·무장 경비)의 무게에 맞춰 목표를 "아침 9시에 폐기될 사고 기록"으로 바꿨다(사용자 지시 2026-12-11).
    /// 게임 장치와 이야기를 묶는다: 적응형 경비 AI가 플레이어 행동을 배울수록 침입자를 좁혀 가고(미확인 → 내부 구조를 아는 자 → 전문 침입자),
    /// 금고에서 GHOST-7이라고 맞힌다. 그 기록을 지우지 않고 남긴 것도 아르고스였다.
    /// 6판(2026-12-14, 사용자 "그냥 19세로 가자" · "이야기줄거리도 바꾸고"): 등 뒤 암살 · 숨통 끊기(E) = 죽임, 전투 베기 = 기절(KillLedger).
    /// 마더는 살인을 시키지도 막지도 않고, 아르고스는 죽인 수를 그대로 기록해 판정한다.
    /// 결말은 기록을 보낼 곳(선택 1·2) × 죽인 수(0명 = 유령, 1명 이상 = 피의 밤)로 갈린다.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class StoryDirector : MonoBehaviour
    {
        public static StoryDirector Instance { get; private set; }

        // 화자 색(STORY.md 대사 원칙)
        public const string Mother = "<color=#FF9EC8>마더</color>  ";
        public const string Argus = "<color=#7FD8FF>아르고스</color>  ";
        public const string Record = "<color=#A9B4BC>기록</color>  ";
        public const string Self = "<color=#FFFFFF><b>GHOST-7</b></color>  ";
        static string Guard(string callSign) => $"<color=#FFD24D>{callSign}</color>  ";

        /// <summary>재시작해도 같은 대사를 되풀이하지 않는다(처음부터 다시 하면 비운다)</summary>
        static readonly HashSet<string> spoken = new HashSet<string>();
        /// <summary>아르고스가 잰 침입자 정체 확신도(%)</summary>
        public static int Certainty { get; private set; } = 61;
        static readonly List<string> reasons = new List<string>();
        static (int certainty, int reasons) beforeReveal;
        public static IReadOnlyList<string> CertaintyReasons => reasons;

        /// <summary>확신도에 따른 아르고스의 분류(서버실 화면 문구와 같은 문턱: 74·85·98)</summary>
        public static string ClassName(int c) =>
            c >= 98 ? "GHOST-7" : c >= 85 ? "전문 침입자" : c >= 74 ? "내부 구조를 아는 자" : "미확인 침입체";

        /// <summary>서버실 정문 홀 쪽(정문은 x 9~11, z 11.5)</summary>
        public static readonly Vector3 VaultDoorHall = new Vector3(10f, 0f, 9.6f);
        /// <summary>수색조가 뒤지는 곳: 탈출 길목인 홀 가운데(금고 문 앞이 아니다 — 레이저 칸 안에서는 피할 곳이 없다)</summary>
        public static readonly Vector3 SearchPoint = new Vector3(4.5f, 0f, 3.5f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Ensure();
            // 다시 시작 · 다음 밤으로 씬을 다시 불러와도 생기게(2026-12-24: 첫 판 뒤로 사라져 대사 · 수색조 · 결말 선택이 나오지 않았다)
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => Ensure();

        static void Ensure()
        {
            if (Instance != null || FindAnyObjectByType<GameManager>() == null) return;
            new GameObject("StoryDirector").AddComponent<StoryDirector>();
        }

        GameManager gm;
        PlayerController player;
        int lastKills, lastKo, lastDet, lastNotes;
        GameManager.MissionPhase lastPhase;
        float chatterCool = 12f, darkStill, t;
        int chatterIdx;
        readonly List<(string label, Bounds b)> zones = new List<(string, Bounds)>();
        bool begun;

        void Awake() { Instance = this; IntroPlaying = false; } // 연출 도중 플레이가 끝나면 정적 값이 남는다(도메인 다시 올리기 끔)
        void OnDestroy() { if (Instance == this) Instance = null; GameManager.PlayBegan -= OnPlayBegan; }

        void Start()
        {
            gm = GameManager.Instance;
            player = gm != null ? gm.player : FindAnyObjectByType<PlayerController>();
            foreach (var z in FindObjectsByType<CheckpointZone>(FindObjectsSortMode.None))
                zones.Add((z.label, new Bounds(z.transform.position, z.size)));
            GameManager.PlayBegan += OnPlayBegan;
            if (gm != null && gm.Flow == GameManager.FlowState.Playing) OnPlayBegan();
        }

        void OnPlayBegan()
        {
            if (begun) return;
            begun = true;
            if (gm != null && !gm.StartedFromCheckpoint) { spoken.Clear(); Certainty = 61; reasons.Clear(); }
            else if (gm != null && gm.Phase == GameManager.MissionPhase.Infiltrate && spoken.Remove("reveal"))
            {   // 기록을 꺼내기 전으로 돌아왔다: 다시 꺼내면 공개 카드 · 대사 · 수색조가 또 나온다
                Certainty = beforeReveal.certainty; reasons.RemoveRange(beforeReveal.reasons, reasons.Count - beforeReveal.reasons);
            }
            lastKills = KillLedger.Kills;
            lastKo = KillLedger.Knockouts;
            lastDet = gm != null ? gm.Detections : 0;
            lastNotes = PuzzleState.NotesRead.Count;
            lastPhase = gm != null ? gm.Phase : GameManager.MissionPhase.Infiltrate;
            // STORY.md 6판: 새로 시작할 때만 프롤로그 카드(그 밤 첫 시도에만: 쓰러질 때마다 되풀이하지 않는다)
            if (PlayerBehaviorLog.Attempts <= 1) { StartCoroutine(FaceIntro()); StartCoroutine(Prologue()); }
            var night = Chapters.ChapterRunner.Active;
            if (!Chapters.ChapterRunner.FromMenu)
                StartCoroutine(Lines("intro", 4f, // 2027-01-01: 아르고스 「야간 경계 시작」을 작전 시작 직후 첫 줄로(전에는 마더 두 줄 뒤라 첫 암살 뒤에 나왔다)
                    (DutyLineMark, 4.5f),
                    (Mother + "7번 창고 앞이지? 거기가 그 야드야. 아침 9시 전에 기록 가져와.", 5f),
                    (Mother + "경비조는 그날 밤 그대로야. 돈 받고 입 닫은 놈들. 길을 막으면… 네가 정해.", 5.5f)));
            else if (night == Chapters.ChapterId.Night1Yard)
                StartCoroutine(Lines("intro", 4f, // 2027-01-01: 아르고스 「야간 경계 시작」을 작전 시작 직후 첫 줄로(전에는 마더 두 줄 뒤라 첫 암살 뒤에 나왔다)
                    (DutyLineMark, 4.5f),
                    (Mother + "부두 끝이지? 저 크레인들 너머가 그 야드야. 오늘은 보기만 해.", 5f),
                    (Mother + "경비조는 그날 밤 그대로야. 돈 받고 입 닫은 놈들. 길을 막으면… 네가 정해.", 5.5f)));
            else if (night == Chapters.ChapterId.Night2Hall)
                StartCoroutine(Lines("intro", 7.5f,
                    (Mother + "하역문 앞이지? 오늘은 안이야. 경비실 사물함, 본만 떠.", 5f),
                    (Mother + "열쇠가 없어진 걸 알면 내일 밤은 없어. 흔적 남기지 마.", 5f)));
            else
                StartCoroutine(Lines("intro", 7.5f,
                    (Mother + "사무동 문 열렸지? 마지막이야. 아침 9시 전에 기록 가져와.", 5f),
                    (Mother + "나올 땐 서쪽 부두 오토바이로. 시동 걸어 둘게.", 4.5f)));
        }

        bool Once(string key) => spoken.Add(key);

        // ---------------- 2026-12-16 시작 얼굴 비추기(사용자 지시 "처음에 시작할때 얼굴 비춰서 포커싱 해주고") ----------------
        // 새로 시작할 때만: 탈 얼굴을 비춘 뒤 오른쪽으로 돌아 등 뒤 평소 시점으로 빠진다.
        // 2026-12-24 "어둠 속에서 탈이 드러나는 암살자 등장": 고개 숙인 윤곽만 보이다가 고개를 들며 옆 빛이 탈에 든다. 카메라는 비스듬한 앞 아래에서 좁은 화각으로 다가간다.
        // 2026-12-22 평가 "첫 장면이 컨테이너 벽을 보는 뒷모습": 첫째 밤은 얼굴 1.25초 → 야드 전경(갈 곳) 1.55초로 끊어 보여 준 뒤, 카메라가 등 뒤로 내려온다.
        // 그동안 조작은 막고, 아무 키나 누르면 바로 넘어간다. 플레이 시험(봇·사진)은 건너뛴다(PlayFaceIntro로 부르면 시험에서도 돈다).
        public static bool IntroPlaying { get; private set; }
        public const float IntroSeconds = 3.9f, IntroFaceSeconds = 2.4f; // 2026-12-22 얼굴 1.25 → 2.4초(탈 표정이 읽히게), 야드 전경 1.5초
        static bool TestRun => Application.isBatchMode || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autotest") >= 0
#if UNITY_EDITOR
            || UnityEditor.SessionState.GetBool("sp.playtest.running", false)
#endif
            ;
        /// <summary>첫째 밤 야드 전경 자리(부두 북쪽 위)와 보는 곳(기록판이 걸린 야드 너머 7번 창고 정면)</summary>
        public static readonly Vector3 YardShotPos = new Vector3(-50f, 9.5f, 11f), YardShotLook = new Vector3(-22f, 1.5f, -4f);
        IEnumerator FaceIntro(bool forced = false)
        {
            if (player == null || (TestRun && !forced)) yield break;
            var cam = FindAnyObjectByType<ThirdPersonCamera>();
            var anim = player.GetComponentInChildren<Animator>();
            if (cam == null) yield break;
            IntroPlaying = true;
            bool hadInput = player.InputEnabled;
            player.InputEnabled = false;
            // 2026-12-24: 주인공을 가로등 밑으로 옮기던 것을 없애고 시작 자리 그대로 찍는다. 대신 이 장면 동안만 주인공에게만 닿는 임시 빛을 쓴다(FaceRig: 바닥 · 벽 · 경비 밝기와 들킴 판정은 그대로)
            Transform pt = player.transform;
            var rig = FaceRig.Create(transform, pt, anim);
            float angle = 0f, t0 = 0f;
            bool skip = false;
            // 1) 첫 프레임부터 얼굴 샷. 얼굴 점은 자세가 끝난 뒤의 것(FaceRig)이라 매 프레임 다시 겨눠야 얼굴이 화면에서 흐르지 않는다
            cam.SetShotFov(FaceFov, true);
            for (int i = 0; ; i++)
            {
                if (i <= 3) { angle = rig.CamAngle = PickFaceAngle(pt, rig.Face); t0 = Time.unscaledTime; } // 밤 배치가 다음 프레임에 주인공을 옮기고 셔터를 내린다 → 자리가 잡힐 때까지 다시 고른다
                rig.T = Time.unscaledTime - t0;
                if (rig.T >= IntroFaceSeconds || (i > 3 && (skip = SkipPressed()))) break; // 처음 몇 프레임은 메뉴에서 시작을 누른 키라 세지 않는다
                Vector3 shot = FaceShot(pt, rig.Face, angle, rig.T / IntroFaceSeconds, out Vector3 aim);
                Vector3 at = ClearShot(rig.Face, shot);
                aim = Vector3.Lerp(rig.Face, aim, (at - rig.Face).magnitude / (shot - rig.Face).magnitude); // 막혀서 당겨져도 탈의 화면 자리는 그대로
                cam.CinematicShot(at, aim, 0.5f);
                if (i == 0) cam.SnapCinematicShot();
                yield return null;
            }
            bool yard = Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard;
            Vector3 f = rig.Face;
            bool cut = skip || yard; // 끊어 넘기면 임시 빛 · 흐림 · 고개 · 화각도 그 프레임에 없앤다
            cam.SetShotFov(0f, cut);
            if (cut) rig.Close();
            // 2) 오른쪽 앞 3/4로 물러나 탈과 몸을 함께 보인 뒤(1.6m), 오른쪽 어깨 쪽으로 돌아 평소 등 뒤 시점에 이어진다
            //    (정면에서 곧장 등 뒤로 섞으면 카메라가 몸을 뚫고 지나간다 → 옆 자리를 한 번 거친다)
            if (!skip && yard)
            {
                // 첫째 밤: 부두 위에서 갈 곳(야드 · 7번 창고)을 내려다본다. 끊어 넘기고 천천히 나아간다
                cam.CinematicShot(YardShotPos, YardShotLook, 2f);
                yield return null;
                cam.CinematicShot(YardShotPos + new Vector3(1.6f, -0.5f, -1.2f), YardShotLook, IntroSeconds - IntroFaceSeconds, 1.6f, 0.6f);
                while (Time.unscaledTime - t0 < IntroSeconds && !(skip = SkipPressed())) yield return null;
                if (skip) cam.EndCinematicShot(0.25f);
            }
            else if (!skip)
            {
                Vector3 Side(float s) => ClearShot(f, f + (pt.forward * 0.75f + pt.right * s).normalized * 1.6f - Vector3.up * 0.12f);
                Vector3 to = Side(1f), left = Side(-1f);
                if ((left - f).magnitude > (to - f).magnitude + 0.3f) to = left; // 오른쪽이 벽이면 왼쪽으로 돈다
                cam.CinematicShot(to, f - Vector3.up * 0.25f, 1.1f, 0.75f, 1.1f);
                while (Time.unscaledTime - t0 < IntroSeconds && !SkipPressed())
                {
                    rig.Fade = 1f - (Time.unscaledTime - t0 - IntroFaceSeconds) / 0.7f; // 이어지는 화면이라 임시 빛 · 흐림 · 고개를 천천히 거둔다
                    yield return null;
                }
                rig.Close();
            }
            else cam.EndCinematicShot(0.08f); // 얼굴 앞에서 등 뒤로: 천천히 섞으면 머리를 뚫고 지나간다 → 거의 끊어 넘긴다
            if (gm == null || gm.Flow != GameManager.FlowState.Paused) player.InputEnabled = hadInput; // Esc로 건너뛰면 일시정지 메뉴가 뜬다: 조작은 돌아올 때 GameManager가 켠다
            IntroPlaying = false;
        }

        // 얼굴 샷 구도: 주인공 옆 앞에서 조금 아래, 좁은 화각. 카메라를 화면 왼쪽으로 비켜 탈을 왼쪽 아래 밤 제목에서 떼어 놓는다
        const float FaceFov = 32f, FaceFar = 0.95f, FaceNear = 0.80f, FacePushAngle = 8f, FaceDrop = 0.15f, FaceShift = 0.16f;
        static readonly float[] FaceAngles = { 28f, 50f, 75f }; // 정면에서 옆으로 벌어진 각(도). 앞이 막히면 더 옆에서

        /// <summary>angle: 음수 = 주인공 왼쪽 앞. push 0 → 1로 다가가며 정면 쪽으로 조금 돈다</summary>
        static Vector3 FaceShot(Transform pt, Vector3 face, float angle, float push, out Vector3 aim)
        {
            push = Mathf.SmoothStep(0f, 1f, push);
            Vector3 dir = Quaternion.AngleAxis(Mathf.MoveTowards(angle, 0f, FacePushAngle * push), Vector3.up) * pt.forward;
            aim = face + Vector3.Cross(Vector3.up, dir) * FaceShift;
            return aim + dir * Mathf.Lerp(FaceFar, FaceNear, push) - Vector3.up * FaceDrop;
        }

        /// <summary>시작 자리는 밤마다 다르다: 다가가는 처음과 끝이 모두 트인 각을 왼쪽 앞부터 고르고, 다 막혔으면 가장 넓은 각(남는 만큼은 ClearShot이 당긴다)</summary>
        static float PickFaceAngle(Transform pt, Vector3 face)
        {
            float best = -FaceAngles[0], bestRoom = -1f;
            foreach (float a in FaceAngles)
                for (int s = -1; s <= 1; s += 2)
                {
                    float room = 1f;
                    for (int push = 0; push <= 1; push++)
                    {
                        Vector3 want = FaceShot(pt, face, a * s, push, out _);
                        room = Mathf.Min(room, (ClearShot(face, want) - face).magnitude / (want - face).magnitude);
                    }
                    if (room > bestRoom + 0.02f) { bestRoom = room; best = a * s; }
                }
            return best;
        }

        /// <summary>얼굴에서 want까지 가다 벽 · 물건에 막히면 그 앞 자리. 평소 카메라 검사는 컨테이너 · 선반을 흐리게 하고 통과하므로 여기서는 쓰지 않는다</summary>
        static Vector3 ClearShot(Vector3 face, Vector3 want)
        {
            Vector3 d = want - face; float room = d.magnitude; d /= room;
            foreach (var h in Physics.SphereCastAll(face, 0.15f, d, room, ~0, QueryTriggerInteraction.Ignore))
                if (h.distance > 0f && h.distance < room && h.collider.GetComponentInParent<PlayerController>() == null && h.collider.GetComponentInParent<GuardAI>() == null) room = h.distance;
            return face + d * room;
        }

        /// <summary>
        /// 시작 얼굴 장면 동안만 있는 장치(2026-12-24): 탈에 드는 옆 빛 · 뒤 윤곽 빛 · 배경 흐림 · 고개 들기. Close 또는 씬 전환으로 사라지며 남기는 것이 없다.
        /// 빛은 주인공 윤곽 빛 레이어(CharacterRimLight의 1 << 5)만 비춘다. 들킴 판정은 LightZone(데이터 상자)만 보므로 영향이 없다.
        /// </summary>
        [DefaultExecutionOrder(946)] // 자세 보정(0) · 해부학 지킴이(900) · 팔 마무리(945) 뒤, 두건 흔들림(1000) 앞
        class FaceRig : MonoBehaviour
        {
            const int HeroLayer = 1 << 5;
            const float KeyCandela = 45f, KeyElev = 20f, KeyDist = 1.6f, KeyFromCam = 88f;   // 카메라에서 옆으로 88도(카메라가 28도면 정면에서 반대쪽 60도) → 카메라 쪽 볼은 그늘
            const float BackCandela = 40f, BackElev = 25f, BackDist = 1.3f, BackFromCam = 122f; // 카메라 쪽 뒤(정면에서 150도)
            const float NodDown = 22f, NodUp = 6f, RaiseFrom = 0.7f, RaiseTo = 1.4f, NeckShare = 0.35f; // 고개 숙임(도)과 드는 때(초)
            const float BlurStart = 1.3f, BlurFull = 5f; // 배경 흐림: 카메라에서 거리(m)

            /// <summary>장면 시각(초)</summary>
            public float T;
            /// <summary>1 = 다 켬, 0 = 거둠</summary>
            public float Fade = 1f;
            /// <summary>카메라가 선 각(음수 = 주인공 왼쪽 앞)</summary>
            public float CamAngle;
            /// <summary>자세가 끝난 뒤의 탈 한가운데(코 높이). 몸 기준으로 기억해 주인공이 옮겨져도 바로 따라간다</summary>
            public Vector3 Face => hero.TransformPoint(faceLocal);

            Transform hero, neck, head;
            Vector3 faceLocal = new Vector3(0f, 1.745f, 0.07f);
            Quaternion neckRaw, neckBent, headRaw, headBent;
            Light key, back;
            VolumeProfile profile;
            DepthOfField dof;

            public static FaceRig Create(Transform parent, Transform hero, Animator anim)
            {
                var go = new GameObject("FaceIntroRig");
                go.transform.SetParent(parent, false);
                var rig = go.AddComponent<FaceRig>();
                rig.hero = hero;
                if (anim != null && anim.isHuman) { rig.neck = anim.GetBoneTransform(HumanBodyBones.Neck); rig.head = anim.GetBoneTransform(HumanBodyBones.Head); }
                rig.key = rig.MakeLight("FaceRimKey", new Color(1f, 0.82f, 0.62f), 16f, 8f, LightShadows.Soft); // 그림자 = 갓 챙 그늘
                rig.back = rig.MakeLight("FaceRimBack", new Color(0.55f, 0.72f, 1f), 40f, 20f, LightShadows.None);
                rig.profile = ScriptableObject.CreateInstance<VolumeProfile>();
                rig.dof = rig.profile.Add<DepthOfField>();
                rig.dof.focusMode.Override(DepthOfFieldMode.Manual);
                rig.dof.nearFocusStart.Override(0f); rig.dof.nearFocusEnd.Override(0f); // 가까운 쪽은 흐리지 않는다
                var v = go.AddComponent<Volume>();
                v.isGlobal = true; v.priority = 25f; v.sharedProfile = rig.profile;
                rig.Apply();
                return rig;
            }

            Light MakeLight(string name, Color color, float angle, float inner, LightShadows shadows)
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = angle; l.innerSpotAngle = inner; l.range = 4f;
                l.color = color; l.shadows = shadows;
                l.lightUnit = LightUnit.Candela; l.intensity = 0f;
                l.renderingLayerMask = HeroLayer;
                var hd = go.GetComponent<HDAdditionalLightData>();
                if (hd == null) hd = go.AddComponent<HDAdditionalLightData>();
                hd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)HeroLayer; // 그림자 층도 함께 묶여 벽 · 컨테이너는 이 빛을 가리지 않는다
                hd.affectsVolumetric = false;
                return l;
            }

            void LateUpdate() { if (hero != null) Apply(); }

            void Apply()
            {
                float fade = Mathf.SmoothStep(0f, 1f, Fade), up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RaiseFrom, RaiseTo, T));
                float nod = Mathf.Lerp(NodDown, NodUp, up) * fade;
                Bend(neck, ref neckRaw, ref neckBent, nod * NeckShare);
                Bend(head, ref headRaw, ref headBent, neck != null ? nod * (1f - NeckShare) : nod);
                // 머리뼈 원점은 두개골 아래(턱 높이)라 코 높이까지 올린다. 숙인 만큼 같이 돌린다
                if (head != null) faceLocal = hero.InverseTransformPoint(head.position + Quaternion.AngleAxis(nod, hero.right) * (Vector3.up * 0.085f + hero.forward * 0.07f));
                float side = Mathf.Sign(CamAngle);
                Aim(key, CamAngle - side * KeyFromCam, KeyElev, KeyDist, KeyCandela * up * fade);
                Aim(back, CamAngle + side * BackFromCam, BackElev, BackDist, BackCandela * fade);
                dof.farFocusStart.Override(Mathf.Lerp(10f, BlurStart, fade)); dof.farFocusEnd.Override(Mathf.Lerp(20f, BlurFull, fade));
            }

            /// <summary>애니메이터가 뼈를 다시 쓴 프레임이면 그 회전을, 아니면(시간이 멈춤) 기억해 둔 회전을 바탕으로 숙인다 — 각이 쌓이지 않는다</summary>
            void Bend(Transform bone, ref Quaternion raw, ref Quaternion bent, float deg)
            {
                if (bone == null) return;
                if (bone.localRotation != bent) raw = bone.localRotation;
                bone.localRotation = raw;
                bone.Rotate(hero.right, deg, Space.World);
                bent = bone.localRotation;
            }

            void Aim(Light l, float yaw, float elev, float dist, float candela)
            {
                Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * hero.forward * Mathf.Cos(elev * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elev * Mathf.Deg2Rad);
                l.transform.SetPositionAndRotation(Face + dir * dist, Quaternion.LookRotation(-dir));
                l.intensity = candela;
            }

            /// <summary>바로 끄고(빛 · 흐림 · 고개) 없앤다</summary>
            public void Close() { gameObject.SetActive(false); Destroy(gameObject); }

            void OnDisable()
            {
                if (neck != null && neck.localRotation == neckBent) neck.localRotation = neckRaw;
                if (head != null && head.localRotation == headBent) head.localRotation = headRaw;
            }

            void OnDestroy() { Destroy(profile); }
        }

        bool introForced;
        bool SkipPressed() => !introForced && Input.anyKeyDown;
        /// <summary>시험·사진용: 지금 얼굴 비추기를 돌린다(시험 판 건너뛰기를 무시)</summary>
        // 2026-12-16: 예전엔 정적 표시(ForceIntro)를 켜고 끝에 껐는데, 영상이 먼저 끝나 표시가 남아 다음 시험마다 처음 3.4초 조작이 막혔다(경사로 '입력 있는데 멈춤')
        public void PlayFaceIntro() { introForced = true; StartCoroutine(FaceIntro(true)); }

        /// <summary>프롤로그(STORY.md 6판): 해령항의 새벽, 3주 전의 사고. 6초 뒤 사라진다.</summary>
        IEnumerator Prologue()
        {
            if (Chapters.ChapterRunner.Active == Chapters.ChapterId.Night2Hall) yield break; // 사흘 밤: 둘째 밤은 브리핑과 아르고스 무전으로 시작
            if (!Once("prologue")) yield break;
            if (OpeningCinematic.Completed) yield break; // 2026-12-27: 오프닝 장면을 끝까지 봤으면 같은 내용의 글 카드는 내지 않는다(건너뛴 사람에게는 그대로 보여 준다)
            yield return new WaitForSeconds(0.6f);
            while (IntroPlaying || Chapters.TitleCard.Showing) yield return null; // 얼굴 비추기 · 밤 표지가 끝난 뒤 카드
            // 2026-12-27: 조작 연습은 시작 연출 1초 뒤에 열린다 → 그때까지 기다려 보고, 연습이 열렸으면 끝난 뒤에 카드를 낸다(연습 화면과 겹치지 않게)
            yield return new WaitForSeconds(1.3f);
            if (TutorialStage.Active) { while (TutorialStage.Active) yield return null; yield return new WaitForSeconds(1f); }
            bool finalMenu = Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.IsFinal;
            if (GameUI.Instance != null)
                GameUI.Instance.ShowStoryCard(finalMenu ? "해령항, 새벽 2시 10분" : "해령항, 새벽 1시 40분",
                    "3주 전, 하역 노동자 한도윤이 크레인 7에 깔렸다.\n" +
                    "회사는 「작업자 부주의」로 덮었고,\n" +
                    "경비조는 돈을 받고 입을 닫았다.\n" +
                    (Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard ? "<color=#FFE0A0>모레 아침 9시, 그날 밤의 기록이 지워진다.</color>" : "<color=#FFE0A0>아침 9시, 그날 밤의 기록이 지워진다.</color>"), 6.5f, false);
        }

        static void Say(string text, float seconds) => GuardDirector.Say(text, seconds);
        /// <summary>서버실 덕트 안 ~ 출구(x 3.1~6.4, z 17.8~19.4). y는 발 + 0.5 m 기준</summary>
        static readonly Bounds DuctBounds = new Bounds(new Vector3(4.75f, 0.6f, 18.6f), new Vector3(3.3f, 1.4f, 1.6f));

        IEnumerator Lines(string key, float delay, params (string text, float sec)[] lines)
        {
            if (!Once(key)) yield break;
            if (delay > 0f) yield return new WaitForSeconds(delay);
            yield return SayStaged(lines);
        }

        /// <summary>2026-12-21: 여러 줄 자막이 한순간에 몰리지 않게 줄 사이를 2.5초 띄워 차례로 보낸다</summary>
        public const float SubtitleGap = 2.5f;
        const string DutyLineMark = "\u0001duty";
        /// <summary>아르고스의 밤 시작 방송: 경비 수는 글에 박지 않고 지금 나와 있는 수를 센다</summary>
        public static string DutyLine()
        {
            int n = Chapters.ChapterRunner.GuardsOnDuty;
            return Argus + (n > 0 ? $"야간 경계 시작. 무장 경비 {n}명 배치. 침입체 분석 가동." : "야간 경계 시작. 침입체 분석 가동.");
        }

        IEnumerator SayStaged(params (string text, float sec)[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) yield return new WaitForSeconds(SubtitleGap);
                // 2026-12-27: 조작 연습(TutorialStage) 동안에는 본편 무전 · 이야기 대사를 내지 않는다. 연습이 끝나고 한 숨 뒤에 이어 말한다
                if (TutorialStage.Active || TutorialStage.Pending) { while (TutorialStage.Active || TutorialStage.Pending) yield return null; yield return new WaitForSeconds(1.5f); } // 2027-01-01: 연습을 정하는 동안에도 기다린다(「야간 경계 시작」이 연습 앞에 나왔다)
                string text = lines[i].text;
                if (text == DutyLineMark)
                {   // 2026-12-27 사용자 "실제 숫자로 바꿔": 그 밤에 실제로 나와 있는 경비를 말하는 순간에 센다(조작 연습 중에는 실제 경비가 꺼져 있으니 끝난 뒤에)
                    while (TutorialStage.Active) yield return null;
                    text = DutyLine();
                }
                Say(text, lines[i].sec);
            }
        }

        /// <summary>다른 장치(휘파람 등)가 아르고스에게 단서를 넘긴다</summary>
        public static void Evidence(int amount, string reason, string key)
        {
            if (Instance != null && Instance.begun) Instance.AddCertainty(amount, reason, key);
        }

        void AddCertainty(int amount, string reason, string key)
        {
            if (!Once("h_" + key)) return;
            int before = Certainty;
            if (Certainty < 98) Certainty = Mathf.Min(97, Certainty + amount); // 98%는 금고에서. 한번 확정되면 탈출하며 한 행동으로 내려가지 않는다
            reasons.Add(reason);
            // 10% 단위를 넘을 때마다 아르고스 방송(침입자가 좁혀지는 압박)
            if (Certainty / 10 > before / 10)
                Say(Argus + $"침입체 분석 — {reason}. 확신도 {Certainty}%. 분류: {ClassName(Certainty)}.", 5.5f);
        }

        // 2026-12-27: 열까지만 있어 11명부터 「11명」으로 말투가 바뀌었다 → 우리말 수를 아흔아홉까지 만든다(열하나, 스물둘 …)
        static readonly string[] KillOnes = { "", "하나", "둘", "셋", "넷", "다섯", "여섯", "일곱", "여덟", "아홉" };
        static readonly string[] KillTens = { "", "열", "스물", "서른", "마흔", "쉰", "예순", "일흔", "여든", "아흔" };
        public static string KillWord(int n) => n <= 0 ? "" : n >= 100 ? n + "명" : KillTens[n / 10] + KillOnes[n % 10];

        void Update()
        {
            if (gm == null || !begun || !GameManager.GameplayActive || player == null || TutorialStage.Active) return; // 조작 연습 중에는 이야기 진행(대사 · 확신도)을 멈춘다
            float dt = Time.deltaTime;
            t += dt;

            // 칼 = 죽임(KillLedger.Kills). 마더는 시키지도 막지도 않는다 — 센 수만 말한다
            if (KillLedger.Kills > lastKills)
            {
                lastKills = KillLedger.Kills;
                StartCoroutine(Lines("kill1", 1.6f, (Mother + "……칼 썼구나. 말 안 해. 네가 정한 거니까.", 4.5f)));
                if (lastKills >= 3) StartCoroutine(Lines("kill3", 1.6f, (Mother + KillWord(lastKills) + ". ……나도 세고 있어.", 3.5f))); // 2026-12-26 Fable 8차 10번 「마더 대사 『셋』인데 실제 5명」(56): 센 수를 그대로
                AddCertainty(9, "경비를 칼로 살해 — 급소 한 번", "kill");
            }
            // 전투 베기 = 기절(KillLedger.Knockouts). 기절한 경비는 이 판 안에서 다시 일어나지 않는다(깨어나는 기능 없음 — GuardAI.IsDead 주석).
            // 그래서 대사는 깨어남을 예고하지 않는다. 칼과의 차이는 마더가 세지 않는 것 · 아르고스 판정 · 결말 장면(구급차가 오는가)으로 드러난다
            if (KillLedger.Knockouts > lastKo)
            {
                lastKo = KillLedger.Knockouts;
                StartCoroutine(Lines("ko1", 1.4f, (Mother + "베고도 숨은 붙여 뒀네. ……그건 안 셀게.", 5f)));
                AddCertainty(7, "경비를 죽이지 않고 쓰러뜨림", "ko");
            }
            // 첫 발각
            if (gm.Detections > lastDet)
            {
                lastDet = gm.Detections;
                StartCoroutine(Lines("det1", 2.5f, (Mother + "들켰어? 괜찮아. 나도 처음엔 그랬어. 숨 한 번 고르고 다시 해.", 4.5f)));
                AddCertainty(6, "발각 직후 엄폐 — 훈련된 반응", "det");
            }
            // 기록 조각(코드 쪽지): 읽은 순서대로 그날 밤의 은폐가 드러난다
            int notes = PuzzleState.NotesRead.Count;
            if (notes > lastNotes)
            {
                lastNotes = notes;
                ShowFragment(notes);
                if (notes == 2) AddCertainty(7, "사고 관련 서류만 골라 읽음", "notes");
            }
            // 어두운 곳에서 꼼짝 않고 오래 머묾
            darkStill = !player.IsMoving && player.Brightness < 0.5f ? darkStill + dt : 0f;
            if (darkStill > 7f) AddCertainty(8, "감시 사각을 알고 기다림 — 내부 구조 숙지", "still");

            // 구역 진입
            Vector3 p = player.transform.position + Vector3.up * 0.5f;
            foreach (var z in zones)
            {
                if (!z.b.Contains(p)) continue;
                if (z.label.Contains("홀")) StartCoroutine(Lines("z_hall", 0.5f, (Mother + "천창 달빛 보이지? 빛줄기는 밟지 말고 그림자로만 가." + (Chapters.ChapterRunner.IsFinal && !GameManager.Instance.HasData ? " 금고는 북동쪽 서버실." : ""), 5.5f)));
                else if (z.label.Contains("사무")) StartCoroutine(Lines("z_office", 0.5f, (Mother + "쪽지 보이면 읽어 둬. 덮은 일은 늘 서류에 자국을 남겨.", 4.5f)));
                else if (z.label.Contains("서버")) StartCoroutine(Lines("z_server", 0.5f, (Mother + "레이저는 숨 쉬듯 켜졌다 꺼져. 박자를 세. 서두르지 마.", 4.5f)));
            }
            // 2026-12-28 A묶음 2번 (289 · 290_1 「덕트로 들어오면 박자 대사가 회수 뒤에야 나옴」): 덕트 출구 (6.2, 18.9)와 금고 쪽은 서버실 구역(z ≤ 18.5, x ≤ 10.5) 밖이었다
            // → 덕트 안(입구 x 5.5, z 18~19.2)부터 출구까지 들어오면 같은 대사(같은 Once 키)를 기다림 없이 낸다
            if (DuctBounds.Contains(p)) StartCoroutine(Lines("z_server", 0f, (Mother + "레이저는 숨 쉬듯 켜졌다 꺼져. 박자를 세. 서두르지 마.", 4.5f)));

            // 금고 회수 → 탈출 단계로 바뀐 순간 = 기록 공개 + 수색조 출동
            if (gm.Phase != lastPhase)
            {
                lastPhase = gm.Phase;
                if (gm.Phase == GameManager.MissionPhase.Extract && Chapters.ChapterRunner.IsFinal) StartCoroutine(Reveal());
            }

            Chatter(dt);
        }

        // ---------------- 기록 조각 ----------------
        static readonly string[][] Fragments =
        {
            new[] { "11월 20일 하역 일지 — 「마감 03:00. 크레인 7 안전 정지 해제 승인: ______」 서명란이 긁혀 지워져 있다." },
            new[] { "경비조 통지(11월 21일) — 「7번 야드 사고 언급 금지. 특별 수당 6명분 지급. 어기면 회수.」" },
            new[] { "폐기 예정 목록 — 「#0417 사고 원본 기록. 감사 보존 종료 내일 09:00, 금고에서 꺼내 물리 폐기.」" },
            new[] { "아르고스 기록 — 「02:14 안전 정지 해제, 사유: 마감. 02:43 119 호출. 삭제 요청 3회 — 거부.」" },
        };

        void ShowFragment(int n)
        {
            if (n < 1 || n > Fragments.Length) return;
            if (!Once("frag" + n)) return;
            var frag = Fragments[n - 1];
            var staged = new (string text, float sec)[frag.Length];
            for (int i = 0; i < frag.Length; i++) staged[i] = (Record + frag[i], 6.5f);
            StartCoroutine(SayStaged(staged));
            if (n == 3) StartCoroutine(Lines("frag3m", 6.8f, (Mother + "9시라…… 시간 없어. 서둘러.", 4f)));
        }

        // ---------------- 경비 잡담 ----------------
        static readonly string[] ChatterLines =
        {
            // 6판: 죽일 이유(은폐에 가담, 입막음 돈)와 망설일 이유(그 돈이 간 곳, 남은 가책)를 번갈아 듣게 한다
            "그 하역하던 사람, 아직 못 깨어났대. 3주째야.",
            "그날 119보다 청소를 먼저 불렀잖아. 그 11분, 난 아직도 세.",
            "입 다무는 값이 월급보다 많아. 그러니까 다들 다물지.",
            "애 수술비가 그 돈에서 나왔어. ……나더러 어쩌라고.",
            "금고에 종이 몇 장 넣어 놓고 우리한테 무기까지 쥐여 줬어. 뭘 숨기는지 뻔하지.",
            "9시에 그거 태우면 끝이래. 우리도 여기서 빠지고.",
        };

        /// <summary>평상시 경비 잡담 · 혼잣말 자막인가(경보가 울리면 GameUI가 거둔다)</summary>
        public static bool IsIdleLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.Contains("(혼잣말)")) return true;
            foreach (var l in ChatterLines) if (text.EndsWith(l)) return true;
            return false;
        }

        void Chatter(float dt)
        {
            chatterCool -= dt;
            if (chatterCool > 0f || chatterIdx >= ChatterLines.Length || GuardAI.AnyAlerted) return; // 2026-12-26 Fable 4차 9번: 경보 중엔 잡담 없음
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State != GuardState.Patrol || g.Suspicion > 0.05f || g.callSign.StartsWith("용역")) continue; // 어젯밤 온 용역은 사고 날 이야기를 모른다
                if ((g.transform.position - player.transform.position).sqrMagnitude > 9f * 9f) continue;
                Say(Guard(g.callSign) + ChatterLines[chatterIdx++], 5f);
                chatterCool = 28f;
                return;
            }
        }

        // ---------------- 기록 공개 + 수색조 ----------------
        IEnumerator Reveal()
        {
            if (!Once("reveal")) yield break;
            beforeReveal = (Certainty, reasons.Count);
            Certainty = 98;
            reasons.Add("금고에서 사고 원본 기록만 가져감");
            yield return new WaitForSeconds(1.2f);
            ShowRevealCard(9f);
            var am = AudioManager.Instance;
            if (am != null) am.PlayUI(am.radioBeep, 0.3f);
            yield return new WaitForSeconds(2.5f);
            StartCoroutine(SayStaged(
                (Self + "……사고가 아니었네.", 3.5f),
            (Mother + "그래. 사고가 아니었어. 11분 동안 치운 것도.", 4f),
            (Mother + "40년 전 금고 앞에서 나는 칼을 썼어. 그래서 너한테는 시키지도, 말리지도 못해.", 6f),
            (Argus + "경고. 침입체 재분석. 확신도 98%.", 4.5f),
            (Argus + (Chapters.ChapterRunner.CampaignKillsIncludingNow > 0
                ? $"분류 확정 — GHOST-7. 경비 사망 {Chapters.ChapterRunner.CampaignKillsIncludingNow}명 기록. 수색조, 무력 사용을 허가한다."
                : "분류 확정 — GHOST-7. 경비 사망 0명. 수색조, 홀을 수색하라."), 5.5f),
            (Mother + "수색조가 홀로 온대. 오토바이 시동 걸어 놨어. 뒤돌아보지 말고 서쪽 부두로 와.", 5f)));
            // 레이저 칸을 빠져나올 시간을 준 뒤 출발한다
            yield return new WaitForSeconds(8f);
            int sent = DispatchSearchTeam(2);
            if (sent > 0) Say("<color=#FFD24D>수색조</color>  홀 수색 시작! 구석구석 봐!", 3.5f);
        }

        /// <summary>
        /// 수색조(액션 요소, 2026-12-11): 깨어 있는 순찰 경비 중 홀 가운데(SearchPoint)에서 가까운 n명이 그곳을 뒤지러 온다.
        /// 들킨 것은 아니다(의심 상태) — 탈출 길에 긴장을 더할 뿐, 숨거나 캣워크로 돌아가면 피할 수 있다.
        /// 금고 문 8 m 안의 경비는 뽑지 않는다(1차: 정문 경비가 문 앞으로 와 레이저 칸 안의 주인공을 봐 피할 길 없이 잡혔다).
        /// </summary>
        public static int DispatchSearchTeam(int n)
        {
            var list = new List<GuardAI>();
            foreach (var g in GuardAI.All)
                if (g != null && !g.IsKnockedOut && g.State == GuardState.Patrol && !g.stationary
                    && (g.transform.position - VaultDoorHall).sqrMagnitude > 8f * 8f) list.Add(g);
            list.Sort((a, b) => (a.transform.position - SearchPoint).sqrMagnitude.CompareTo((b.transform.position - SearchPoint).sqrMagnitude));
            int sent = 0;
            foreach (var g in list)
            {
                if (sent >= n) break;
                g.Investigate(SearchPoint);
                sent++;
            }
            Debug.Log($"[ShadowProtocol] 수색조 출동: {sent}명 → 홀 가운데");
            return sent;
        }

        public static void ShowRevealCard(float seconds)
        {
            if (GameUI.Instance == null) return;
            GameUI.Instance.ShowStoryCard("벨로스 기밀 보관 #0417",
                "<b>아르고스 원본 로그</b> — 11월 20일, 7번 야드\n" +
                "02:14  크레인 7 안전 정지 해제 · 사유: 하역 마감\n" +
                "02:31  크레인 7 충돌 · 작업자 1명 중상\n" +
                "02:43  119 호출 — 11분 지연 · 사유: 현장 정리\n" +
                "<color=#8C99A3>보고서 기재: 「작업자 부주의」</color>\n\n" +
                "<color=#FFE0A0>삭제 요청 3회 — 거부. 사실 기록은 삭제하지 않는다.</color>", seconds);
        }

        // ---------------- 결말 ----------------
        // 2026-12-15: 결과 화면 전에 보여 주는 결말 장면은 Story/EndingCinematics.cs(GameManager.ChooseEnding이 부른다). 여기 문구는 결과 화면용
        // 6판: 기록을 보낼 곳(1 마더에게 / 2 모두에게)은 탈출 지점에서 고르고, 그 밤의 이름은 죽인 수가 정한다(0명 = 유령, 1명 이상 = 피의 밤)
        public static readonly string[] EndingTitles = { "", "돌려줄 곳으로", "모두가 보는 곳으로" };

        /// <summary>이번 판에 칼로 한 명이라도 죽였는가</summary>
        public static bool Bloody => Chapters.ChapterRunner.CampaignKillsIncludingNow > 0;
        /// <summary>죽인 수로 갈리는 결말 이름</summary>
        public static string ToneTitle => Bloody ? "피의 밤" : "유령";
        /// <summary>배너·기록용 전체 이름(예: "피의 밤 · 돌려줄 곳으로")</summary>
        public static string EndingTitle(int ending) =>
            ending >= 1 && ending < EndingTitles.Length ? ToneTitle + " · " + EndingTitles[ending] : ToneTitle;

        public static string EndingText(int ending)
        {
            int k = Chapters.ChapterRunner.CampaignKillsIncludingNow;
            string head = ending >= 1 && ending < EndingTitles.Length ? "<color=#FFE0A0><b>" + EndingTitles[ending] + "</b></color>\n" : "";
            switch (ending)
            {
                case 1:
                    return head + (k == 0
                        ? "아침 8시, 기록은 한도윤의 가족과 변호사에게 넘어갔다.\n" +
                          "9시, 폐기 대신 <color=#7CFFB0>재조사</color>가 시작됐다. 그 밤, 죽은 사람은 없다.\n" +
                          Mother + "수고했어, 일곱째. 오늘은 그 자리에 네가 앉아."
                        : "아침 8시, 기록은 한도윤의 가족과 변호사에게 넘어갔다.\n" +
                          $"9시, <color=#7CFFB0>재조사</color>가 시작됐다. 같은 시각 7번 창고에서 <color=#FF6A5A>시신 {k}구</color>가 나왔다.\n" +
                          Mother + "……손 씻고 들어와. 자리는 비워 뒀어. 묻지는 않을게.");
                case 2:
                    return head + (k == 0
                        ? "새벽 3시, 원본 로그가 공개됐다. 벨로스는 <color=#7CFFB0>재조사</color>를 발표했다.\n" +
                          "뉴스는 침입자를 「아무도 죽이지 않은 유령」이라 불렀다.\n" +
                          Mother + "……이제 숨을 데가 없겠네. 그래도 잘했어."
                        : "새벽 3시, 원본 로그가 공개됐다. 벨로스는 <color=#7CFFB0>재조사</color>를 발표했다.\n" +
                          $"뉴스 첫 줄은 사고 기록이 아니었다 — <color=#FF6A5A>「7번 창고 경비 {k}명 피살」</color>.\n" +
                          Mother + "……기록은 살았어. 너는 당분간 죽은 걸로 해.");
            }
            return "";
        }

        /// <summary>결과 화면: 아르고스의 최종 판정 한 줄(죽인 수 · 기절시킨 수 반영)</summary>
        public static string ArgosVerdict()
        {
            int k = Chapters.ChapterRunner.CampaignKillsIncludingNow, ko = Chapters.ChapterRunner.CampaignKnockoutsIncludingNow;
            string tail = ko > 0 ? $" 기절 {ko}명." : "";
            return k == 0
                ? "<color=#7FD8FF>판정: 보류</color> — 침입 목적: 사실 기록 회수. 사망 0명." + tail
                : $"<color=#FF6A5A>판정: 살인 침입자</color> — 사망 {k}명." + tail + " 이 기록도 삭제하지 않는다.";
        }

        /// <summary>탈출 지점 선택 직전 대사</summary>
        public static void SayChoicePrompt()
        {
            Say(Mother + (Bloody ? "기록은 무사하지? ……피 얘기는 나중에 해. 이걸 어디로 보낼래?" : "기록은 무사하지? 이제 이걸 어디로 보낼래?"), 4.5f);
        }
    }
}

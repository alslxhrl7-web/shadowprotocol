using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
            lastKills = KillLedger.Kills;
            lastKo = KillLedger.Knockouts;
            lastDet = gm != null ? gm.Detections : 0;
            lastNotes = PuzzleState.NotesRead.Count;
            lastPhase = gm != null ? gm.Phase : GameManager.MissionPhase.Infiltrate;
            // STORY.md 6판: 새로 시작할 때만 프롤로그 카드
            if (gm == null || !gm.StartedFromCheckpoint) { StartCoroutine(FaceIntro()); StartCoroutine(Prologue()); }
            var night = Chapters.ChapterRunner.Active;
            if (!Chapters.ChapterRunner.FromMenu)
                StartCoroutine(Lines("intro", 7.5f,
                    (Mother + "7번 창고 앞이지? 거기가 그 야드야. 아침 9시 전에 기록 가져와.", 5f),
                    (Mother + "경비조는 그날 밤 그대로야. 돈 받고 입 닫은 놈들. 길을 막으면… 네가 정해.", 5.5f),
                    (Argus + "야간 경계 시작. 무장 경비 6명 배치. 침입체 분석 가동.", 4.5f)));
            else if (night == Chapters.ChapterId.Night1Yard)
                StartCoroutine(Lines("intro", 7.5f,
                    (Mother + "부두 끝이지? 저 크레인들 너머가 그 야드야. 오늘은 보기만 해.", 5f),
                    (Mother + "경비조는 그날 밤 그대로야. 돈 받고 입 닫은 놈들. 길을 막으면… 네가 정해.", 5.5f),
                    (Argus + "야간 경계 시작. 무장 경비 6명 배치. 침입체 분석 가동.", 4.5f)));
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
        // 새로 시작할 때만: 탈 얼굴 정면 아래에서 천천히 다가가며(초점 = 탈) 잠깐 멈췄다가, 오른쪽으로 돌아 등 뒤 평소 시점으로 빠진다.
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
            Transform head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (cam == null) yield break;
            IntroPlaying = true;
            bool hadInput = player.InputEnabled;
            player.InputEnabled = false;
            // 2026-12-22 첫째 밤: 시작 자리(-52,14)는 가로등 불빛이 닿지 않아 얼굴이 어둠에 묻혔다. 얼굴 장면 동안만 주인공을 씬에 이미 있는 가로등 · 투광등이
            // 얼굴 앞 위에서 비추는 자리(FindLitSpot)로 옮겨 그 불빛 쪽을 보게 하고, 장면이 끝나면 시작 자리 · 방향 그대로 되돌린다(새 빛은 없음).
            // 첫 프레임에 등 뒤 화면이 비치지 않게 얼굴 샷은 밤 시작 자리 기준으로 바로 잡는다(밤 표지의 검은 막이 처음 0.35초 덮는다)
            bool n1 = Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard;
            bool lit = false; Vector3 litPos = Vector3.zero; float litYaw = 180f;
            Vector3 origPos = Chapters.NightLayout.Night1Start; Quaternion origRot = Quaternion.Euler(0f, 180f, 0f);
            Transform pt = player.transform;
            if (n1)
            {
                lit = FindLitSpot(Chapters.NightLayout.Night1Start, out litPos, out litYaw);
                if (lit)
                {
                    // 첫 프레임부터 얼굴 샷(섞는 시간 없이)이고 주인공도 그 자리에 있게 한다. 밤 배치가 주인공을 시작 자리로 옮기면(다음 프레임) 그 프레임에 다시 옮긴다
                    MoveHero(pt, litPos, Quaternion.Euler(0f, litYaw, 0f));
                    Vector3 fa = litPos + Vector3.up * 1.745f + Quaternion.Euler(0f, litYaw, 0f) * Vector3.forward * 0.07f;
                    cam.CinematicShot(fa + Quaternion.Euler(0f, litYaw, 0f) * Vector3.forward * 0.62f - Vector3.up * 0.05f, fa, 2.6f);
                    cam.SnapCinematicShot();
                }
            }
            for (int i = 0; i < 3; i++)
            {
                yield return null; // 첫 프레임 자세가 잡힌 뒤 머리 자리를 읽는다 / 밤 배치(ChapterRunner.ApplyLayoutNextFrame)가 다음 프레임에 주인공을 옮긴다
                if (n1 && lit)
                {
                    Vector3 d = pt.position - Chapters.NightLayout.Night1Start; d.y = 0f;
                    if (d.sqrMagnitude < 0.25f) { origPos = pt.position; origRot = pt.rotation; } // 밤 배치가 옮긴 시작 자리 · 방향을 기억
                    MoveHero(pt, litPos, Quaternion.Euler(0f, litYaw, 0f));
                }
            }
            // 겨눌 점 = 탈 한가운데(코 높이): 머리뼈 원점은 두개골 아래(턱 높이)라 그대로 겨누면 얼굴이 화면 위로 밀렸다(시작 영상 1차)
            Vector3 Face() => (head != null ? head.position + Vector3.up * 0.085f : pt.position + Vector3.up * 1.66f) + pt.forward * 0.07f;
            float t0 = Time.unscaledTime;
            bool skip = false;
            // 1) 탈 정면, 눈높이보다 조금 아래(올려다보는 각 = 위압감) 0.62m에서 0.44m로 천천히 밀고 들어간다
            Vector3 f = Face();
            cam.CinematicShot(f + pt.forward * 0.62f - Vector3.up * 0.05f, f, 2.6f);
            yield return null;
            f = Face();
            cam.CinematicShot(f + pt.forward * 0.44f - Vector3.up * 0.04f, f, 2.6f, 1.2f);
            while (Time.unscaledTime - t0 < IntroFaceSeconds && !(skip = SkipPressed())) yield return null;
            if (n1 && lit) MoveHero(pt, origPos, origRot); // 얼굴 장면이 끝나면 시작 자리 · 방향 그대로(플레이가 시작되는 자리와 방향은 바뀌지 않는다)
            // 2) 오른쪽 앞 3/4로 물러나 탈과 몸을 함께 보인 뒤(1.6m), 오른쪽 어깨 쪽으로 돌아 평소 등 뒤 시점에 이어진다
            //    (정면에서 곧장 등 뒤로 섞으면 카메라가 몸을 뚫고 지나간다 → 옆 자리를 한 번 거친다)
            if (!skip && Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard)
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
                f = Face();
                Vector3 side = (pt.forward * 0.75f + pt.right).normalized;
                cam.CinematicShot(f + side * 1.6f - Vector3.up * 0.12f, f - Vector3.up * 0.25f, 1.1f, 0.75f, 1.1f);
                while (Time.unscaledTime - t0 < IntroSeconds && !SkipPressed()) yield return null;
            }
            else cam.EndCinematicShot(0.08f); // 얼굴 앞에서 등 뒤로: 천천히 섞으면 머리를 뚫고 지나간다 → 거의 끊어 넘긴다
            player.InputEnabled = hadInput;
            IntroPlaying = false;
        }
        static void MoveHero(Transform pt, Vector3 pos, Quaternion rot)
        {
            var cc = pt.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            pt.SetPositionAndRotation(pos, rot);
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>
        /// 시작 자리(start) 가까이에서 씬의 가로등 · 투광등(스포트/점 빛)이 얼굴 앞 위에서 비추는 서는 자리와 방향(도)을 계산으로 고른다.
        /// 빛 아래 땅에서 1.6 · 2.2 · 3.0m 떨어진 12방향 후보 중, 걸을 수 있는 땅 · 스포트 원뿔 안 · 빛에서 얼굴까지 막힘 없음 · 카메라 자리(얼굴 앞 0.62m)가 비어 있음 ·
        /// 근처(14m)에 경비 없음을 지키고, 점수 = 세기 × 앞면 각(수평) / 거리² 가 가장 큰 곳. 못 찾으면 false.
        /// 씬 파일 계산: 시작 자리(-52,14)에서 16m 안 빛은 부두 가로등(-42.5,5.7,13) 세기 820, (-38.2,5.7,9) 820, 배 옆 조명(-61,7.7,20·6) 2585뿐이고 모두 아래를 향한 스포트 —
        /// 시작 자리는 어느 원뿔에도 안 들어 어둡다.
        /// </summary>
        static bool FindLitSpot(Vector3 start, out Vector3 pos, out float yaw)
        {
            pos = start; yaw = 180f;
            float best = 0f; bool found = false; Light bestLight = null; float bestOff = 0f, bestElev = 0f;
            foreach (var L in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (L == null || !L.enabled || !L.gameObject.activeInHierarchy || L.type == LightType.Directional || L.intensity < 200f) continue;
                if (L.GetComponentInParent<GuardAI>() != null || L.GetComponentInParent<PlayerController>() != null) continue;
                Vector3 lp = L.transform.position;
                if (Vector2.Distance(new Vector2(lp.x, lp.z), new Vector2(start.x, start.z)) > 16f || lp.y - start.y < 3f) continue;
                foreach (float r in new[] { 1.6f, 2.4f, 3.2f, 4.2f, 5.5f })
                    for (int a = 0; a < 360; a += 30)
                        foreach (float off in new[] { -37.5f, 37.5f }) // 빛이 얼굴 정면에서 앞옆 37.5도(30~45도)로 들어오게 비스듬히 선다
                        {
                            Vector3 outward = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), 0f, Mathf.Cos(a * Mathf.Deg2Rad));
                            Vector3 g = new Vector3(lp.x, start.y, lp.z) + outward * r;
                            if (!UnityEngine.AI.NavMesh.SamplePosition(g, out var nh, 0.35f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                            Vector3 p = nh.position + Vector3.up * 0.05f;
                            Vector3 fwd = Quaternion.Euler(0f, off, 0f) * (-outward);
                            Vector3 face = p + Vector3.up * 1.745f;
                            Vector3 to = lp - face; float d = to.magnitude; Vector3 dir = to / d;
                            if (L.type == LightType.Spot && Vector3.Angle(L.transform.forward, -dir) > L.spotAngle * 0.5f * 0.8f) continue; // 원뿔 가장자리는 어둡다
                            if (Physics.Linecast(lp - dir * 0.6f, face + dir * 0.5f, out _, ~0, QueryTriggerInteraction.Ignore)) continue;
                            if (Physics.CheckSphere(face + fwd * 0.62f - Vector3.up * 0.05f, 0.18f, ~0, QueryTriggerInteraction.Ignore)) continue;
                            bool guardNear = false;
                            foreach (var gd in GuardAI.All) if (gd != null && !gd.IsKnockedOut && Vector2.Distance(new Vector2(gd.transform.position.x, gd.transform.position.z), new Vector2(p.x, p.z)) < 14f) { guardNear = true; break; }
                            if (guardNear) continue;
                            Vector3 h = new Vector3(dir.x, 0f, dir.z).normalized;
                            float horiz = Vector3.Angle(fwd, h);                 // 정면에서 빛까지 옆각(목표 37.5도)
                            float elev = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg; // 높이각(너무 가파르면 볼 · 눈가에 검은 그림자)
                            float sideF = Mathf.Max(0.15f, 1f - Mathf.Abs(horiz - 37.5f) / 40f);
                            float elevF = elev <= 35f ? 1f : Mathf.Max(0.12f, 1f - (elev - 35f) / 35f);
                            float sc = L.intensity * sideF * elevF * Mathf.Max(0.1f, Mathf.Cos(horiz * Mathf.Deg2Rad)) / (d * d);
                            if (sc > best) { best = sc; pos = p; yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg; found = true; bestLight = L; bestOff = horiz; bestElev = elev; }
                        }
            }
            Debug.Log(found ? $"[FaceIntro] 얼굴 빛 {bestLight.name}: 앞옆각 {bestOff:0}도 높이각 {bestElev:0}도 점수 {best:0.##} 자리 {pos}" : "[FaceIntro] 밝은 자리를 못 찾음 — 시작 자리 그대로");
            return found;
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
            yield return new WaitForSeconds(0.6f);
            while (IntroPlaying || Chapters.TitleCard.Showing) yield return null; // 얼굴 비추기 · 밤 표지가 끝난 뒤 카드
            bool finalMenu = Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.IsFinal;
            if (GameUI.Instance != null)
                GameUI.Instance.ShowStoryCard(finalMenu ? "해령항, 새벽 2시 10분" : "해령항, 새벽 1시 40분",
                    "3주 전, 하역 노동자 한도윤이 크레인 7에 깔렸다.\n" +
                    "회사는 「작업자 부주의」로 덮었고,\n" +
                    "경비조는 돈을 받고 입을 닫았다.\n" +
                    (Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard ? "<color=#FFE0A0>모레 아침 9시, 그날 밤의 기록이 지워진다.</color>" : "<color=#FFE0A0>아침 9시, 그날 밤의 기록이 지워진다.</color>"), 6.5f, false);
        }

        static void Say(string text, float seconds) => GuardDirector.Say(text, seconds);

        IEnumerator Lines(string key, float delay, params (string text, float sec)[] lines)
        {
            if (!Once(key)) yield break;
            if (delay > 0f) yield return new WaitForSeconds(delay);
            yield return SayStaged(lines);
        }

        /// <summary>2026-12-21: 여러 줄 자막이 한순간에 몰리지 않게 줄 사이를 2.5초 띄워 차례로 보낸다</summary>
        public const float SubtitleGap = 2.5f;
        IEnumerator SayStaged(params (string text, float sec)[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) yield return new WaitForSeconds(SubtitleGap);
                Say(lines[i].text, lines[i].sec);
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
            Certainty = Mathf.Min(97, Certainty + amount); // 98%는 금고에서
            reasons.Add(reason);
            // 10% 단위를 넘을 때마다 아르고스 방송(침입자가 좁혀지는 압박)
            if (Certainty / 10 > before / 10)
                Say(Argus + $"침입체 분석 — {reason}. 확신도 {Certainty}%. 분류: {ClassName(Certainty)}.", 5.5f);
        }

        void Update()
        {
            if (gm == null || !begun || !GameManager.GameplayActive || player == null) return;
            float dt = Time.deltaTime;
            t += dt;

            // 칼 = 죽임(KillLedger.Kills). 마더는 시키지도 막지도 않는다 — 센 수만 말한다
            if (KillLedger.Kills > lastKills)
            {
                lastKills = KillLedger.Kills;
                StartCoroutine(Lines("kill1", 1.6f, (Mother + "……칼 썼구나. 말 안 해. 네가 정한 거니까.", 4.5f)));
                if (lastKills >= 3) StartCoroutine(Lines("kill3", 1.6f, (Mother + "셋. ……나도 세고 있어.", 3.5f)));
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
                if (z.label.Contains("홀")) StartCoroutine(Lines("z_hall", 0.5f, (Mother + "천창 달빛 보이지? 빛줄기는 밟지 말고 그림자로만 가. 금고는 북동쪽 서버실.", 5.5f)));
                else if (z.label.Contains("사무")) StartCoroutine(Lines("z_office", 0.5f, (Mother + "쪽지 보이면 읽어 둬. 덮은 일은 늘 서류에 자국을 남겨.", 4.5f)));
                else if (z.label.Contains("서버")) StartCoroutine(Lines("z_server", 0.5f, (Mother + "레이저는 숨 쉬듯 켜졌다 꺼져. 박자를 세. 서두르지 마.", 4.5f)));
            }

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

        void Chatter(float dt)
        {
            chatterCool -= dt;
            if (chatterCool > 0f || chatterIdx >= ChatterLines.Length) return;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut || g.State != GuardState.Patrol || g.Suspicion > 0.05f) continue;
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

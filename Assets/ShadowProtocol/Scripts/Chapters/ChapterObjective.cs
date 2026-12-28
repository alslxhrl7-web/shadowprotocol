using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol.Chapters
{
    /// <summary>
    /// 첫째·둘째 밤 목표(2026-12-20 다시 만듦). 예전: 초록 원 안에 1.5초 서 있기 — 찍을 기록판도, 본뜰 열쇠도 화면에 없었다.
    ///  첫째 밤: 야드 컨테이너 벽의 크레인 7 기록함 앞에서 E → 소형 사진기를 들어 찍는다(번쩍임 + 사진 카드)
    ///  둘째 밤: 경비실 사물함의 열쇠함 앞에서 E → 열쇠를 점토 통에 눌러 본을 뜬다(열쇠는 제자리로, 본 사진 카드)
    /// 하는 동안 움직이거나 들키면 처음부터. 소품은 Resources/NightProps(메뉴 ShadowProtocol/Night Props).
    /// </summary>
    public class ChapterObjective : PuzzleInteractable
    {
        const string Dir = "NightProps/";
        static readonly Vector3 BoardPos = new Vector3(-26f, 1.42f, -6.79f), KeyBoxPos = new Vector3(-14.405f, 1.36f, 16.2f);

        public bool Busy { get; private set; }
        /// <summary>목표 동작 중: 화면 왼쪽 도움말을 걷는다(기록지를 가렸다)</summary>
        public static bool AnyBusy { get; private set; }
        /// <summary>2026-12-26 Fable 8차 5번 「클로즈업에 강조 상자가 화면을 덮음」(69) · 「목표 E 때 카메라가 상자 안에 파묻힘」(27_2): 동작 중과 끝난 뒤 이 시각까지는 목표 빛(StealthSkills.GoalGlowAt)을 그리지 않는다</summary>
        public static float GlowQuietUntil;
        const float CamMinFromGoal = 1.3f;
        Vector3 camPos, camLook;
        public float Progress => Busy ? Mathf.Clamp01(t / duration) : 0f;

        bool photo, shot;
        float t, duration;
        Vector3 startPos, look;
        GameObject prop, held;
        Transform key; Vector3 keyRest, keyMid; Quaternion keyRot;
        PlayerController player;
        PlayerReach reach;

        public static GameObject Spawn(Vector3 stand, bool photo)
        {
            Vector3 p = NavMesh.SamplePosition(stand, out var hit, 2f, NavMesh.AllAreas) ? hit.position : stand;
            var go = new GameObject("ChapterObjective");
            go.transform.position = p;
            var o = go.AddComponent<ChapterObjective>();
            o.photo = photo; o.radius = photo ? 1.6f : 1.15f; // 2026-12-27 Fable 9차 7번 「첫째 밤 기록판 앞 [E] 안내가 처음에 안 뜸」: 1.15 → 1.6m o.duration = photo ? 1.7f : 3.2f;
            o.puzzleId = photo ? "CraneLog" : "KeyMould"; o.puzzleLabel = photo ? "크레인 7 기록판" : "사무동 열쇠";
            var pre = Resources.Load<GameObject>(Dir + (photo ? "NP_LogBoard" : "NP_KeyBox"));
            o.look = photo ? BoardPos : KeyBoxPos;
            if (pre != null)
            {
                o.prop = Instantiate(pre, o.look, Quaternion.LookRotation(photo ? Vector3.forward : Vector3.right), go.transform);
                foreach (var c in o.prop.GetComponentsInChildren<Transform>(true)) if (c.name == "OfficeKey") { o.key = c; o.keyRest = c.position; o.keyRot = c.rotation; var kr = c.GetComponentInChildren<Renderer>(); o.keyMid = (kr != null ? kr.bounds.center : c.position) - c.position; }
                if (o.key != null) o.look = o.key.position;
            }
            else Debug.LogError("[Chapter] 목표 소품 없음: " + Dir);
            Debug.Log($"[Chapter] 목표 지점 {p} ({o.puzzleLabel})");
            return go;
        }

        void Start() { player = FindAnyObjectByType<PlayerController>(); }

        static bool Open { get { var gm = GameManager.Instance; return gm != null && gm.Phase == GameManager.MissionPhase.Infiltrate; } }
        public override bool Available => !Busy && Open;
        public override string PromptText => photo ? "[E] 기록판 찍기" : "[E] 열쇠 본뜨기";

        public override void Interact(PlayerTools tools)
        {
            if (Busy || player == null || !Open) return;
            Busy = true; shot = false; t = 0f; startPos = player.transform.position;
            reach = player.GetComponent<PlayerReach>(); if (reach == null) reach = player.gameObject.AddComponent<PlayerReach>();
            var pre = Resources.Load<GameObject>(Dir + (photo ? "NP_HeldCam" : "NP_HeldTin"));
            if (pre != null) held = Instantiate(pre);
            reach.Begin(look, photo, held != null ? held.transform : null);
            AnyBusy = true;
            // 등 뒤에서는 몸이 소품을 가린다 → 왼쪽 어깨 위에서 손과 소품을 함께 본다
            Vector3 f = look - startPos; f.y = 0f; f.Normalize(); Vector3 left = Vector3.Cross(f, Vector3.up), h = startPos + Vector3.up * 1.42f;
            camPos = h + left * 0.44f + f * (photo ? -0.22f : 0.06f) + Vector3.up * 0.24f; camLook = Vector3.Lerp(h + f * 0.45f, look, 0.6f) + Vector3.up * (photo ? 0.07f : 0f); // 위쪽 안내 띠가 이름판을 덮지 않게
            // 8차 5번(27_2): 카메라가 목표물에서 CamMinFromGoal m 안이면 그만큼 뒤로(벽에 막히면 막히기 직전까지)
            Vector3 away = camPos - look; float ad = away.magnitude;
            if (ad < CamMinFromGoal && ad > 0.01f)
            {
                Vector3 want = look + away / ad * CamMinFromGoal;
                camPos = Physics.Linecast(camPos, want, out var wh, ~0, QueryTriggerInteraction.Ignore) ? wh.point - (want - camPos).normalized * 0.15f : want;
            }
            Frame();
        }

        void Frame()
        {
            var tc = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : null;
            if (tc != null && !tc.IsTopDown) tc.CinematicShot(camPos, camLook, 0.25f, 0.2f, 0.5f);
        }

        void Stop()
        {
            Busy = AnyBusy = false;
            GlowQuietUntil = Time.time + 1.5f;
            if (reach != null) reach.End();
            if (held != null) Destroy(held, 0.35f);
            held = null;
            if (key != null) key.SetPositionAndRotation(keyRest, keyRot);
        }

        protected override void OnDisable() { if (Busy) Stop(); base.OnDisable(); }

        void Update()
        {
            if (!Busy || player == null) return;
            var gm = GameManager.Instance;
            if (!GameManager.GameplayActive) { if (GameManager.IsOver) Stop(); return; } // 일시정지는 그대로 기다린다
            Vector3 d = player.transform.position - startPos; d.y = 0f;
            var pc = PlayerCombat.Instance;
            if (d.magnitude > 0.3f || (pc != null && pc.InCombat)) { Stop(); gm.ShowBanner(photo ? "손이 흔들렸다 — 다시 찍어라" : "본이 뭉개졌다 — 다시 떠라", 1.6f); return; }
            Vector3 f = look - player.transform.position; f.y = 0f;
            player.FaceDirection = f;
            t += Time.deltaTime;
            Frame();
            float p = t / duration;
            gm.ShowBanner(photo ? (shot || p >= 0.72f ? "찍었다" : "초점을 맞춘다…") : "열쇠를 점토에 누른다…", 0.3f);
            if (!photo && key != null)
            {   // 고리에서 들어 → 점토 통에 누르고 → 제자리로
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.36f, p)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 0.94f, p)));
                if (held != null)
                {   // 눕혀서 점토 면에 붙인다: 걸린 열쇠의 아래 → 통 긴 쪽, 앞면 → 위
                    Vector3 n0 = -f.normalized, side = Vector3.Cross(Vector3.up, f).normalized;
                    Quaternion lie = Quaternion.LookRotation(Vector3.up, side) * Quaternion.Inverse(Quaternion.LookRotation(n0, Vector3.up));
                    Vector3 laid = held.transform.position + Vector3.up * 0.0035f - lie * keyMid;
                    key.SetPositionAndRotation(Vector3.Lerp(keyRest, laid, k), Quaternion.Slerp(Quaternion.identity, lie, k) * keyRot);
                }
            }
            if (photo && !shot && p >= 0.72f) { shot = true; Card(true); }
            if (p < 1f) return;
            if (!photo) Card(false);
            Stop();
            gm.ChapterGoalReached(ChapterRunner.GoalBanner);
            // 8차 5번 「촬영 뒤 기록판이 회색 민짜 상자로 떠서 주인공을 가림」(28_1): 끝난 목표물은 카메라가 돌아온 뒤(0.6초) 숨긴다
            if (prop != null) { var pp = prop; StartCoroutine(HideLater(pp)); }
            GuardDirector.Say("<color=#FF9EC8>마더</color>  " + (photo ? "두 시 십사 분. 서명란이 비어 있네. ……됐어, 돌아와." : "본만 떴지? 그래. 내일 밤, 사무동 문은 네가 연다."), 5f);
            Debug.Log($"[Chapter] 목표 완료: {puzzleLabel}");
        }

        System.Collections.IEnumerator HideLater(GameObject go)
        {
            yield return new WaitForSeconds(0.6f);
            if (go != null) go.SetActive(false);
        }

        void Card(bool flash)
        {
            if (GameUI.Instance == null) return;
            GameUI.Instance.ShowPhotoCard(Resources.Load<Texture2D>(Dir + (photo ? "NP_Photo_Log" : "NP_Photo_Key")),
                photo ? "02:14  안전 정지 해제 — 서명 없음" : "사무동 열쇠, 본", flash);
        }
    }

    /// <summary>목표물 앞에서 사진기는 두 손으로 눈높이에 들고(2026-12-22), 점토 통은 오른손으로 뻗는다. 걷기·대기 동작과 자세 보정(해부학 지킴이 900)이 끝난 뒤에 팔만 덧입힌다.</summary>
    [DefaultExecutionOrder(940)]
    public class PlayerReach : MonoBehaviour
    {
        Transform up, low, hand, item, head, neckB;
        Transform idx, lit;
        readonly Transform[,] fin = new Transform[4, 3]; readonly Transform[] thumb = new Transform[3];
        Vector3 look; bool photo, on; float w;

        void Awake()
        {
            var a = GetComponentInChildren<Animator>();
            if (a == null || !a.isHuman) return;
            up = a.GetBoneTransform(HumanBodyBones.RightUpperArm); low = a.GetBoneTransform(HumanBodyBones.RightLowerArm); hand = a.GetBoneTransform(HumanBodyBones.RightHand);
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++) fin[i, j] = a.GetBoneTransform(HumanBodyBones.RightIndexProximal + i * 3 + j);
            for (int j = 0; j < 3; j++) thumb[j] = a.GetBoneTransform(HumanBodyBones.RightThumbProximal + j);
            idx = fin[0, 0]; lit = fin[3, 0];
            head = a.GetBoneTransform(HumanBodyBones.Head); neckB = a.GetBoneTransform(HumanBodyBones.Neck);
        }

        public void Begin(Vector3 lookAt, bool isPhoto, Transform held) { look = lookAt; photo = isPhoto; item = held; on = true; gripLogged = false; }
        public void End() { on = false; }

        void LateUpdate()
        {
            bool both = photo && head != null && (item != null || !on) && GripsReady(); // 내리는 끝에 사진기가 먼저 사라져도 두 손 그대로 내린다
            w = Mathf.MoveTowards(w, on ? 1f : 0f, Time.deltaTime / (both ? 0.42f : 0.3f)); // 두 손을 얼굴 앞까지 올리는 데는 조금 더 걸린다
            if (w <= 0f || hand == null) return;
            float e = Mathf.SmoothStep(0f, 1f, w);
            Vector3 fwd = look - transform.position; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd), sh = up.position;
            if (both) { HoldCameraBoth(e, fwd, right); return; }
            // 사진: 눈높이보다 조금 아래, 얼굴 앞으로 든다 / 열쇠: 열쇠 바로 아래 앞쪽에 점토 통을 댄다
            float len = (low.position - up.position).magnitude + (hand.position - low.position).magnitude;
            Vector3 goal = photo ? sh + fwd * 0.36f - right * 0.12f + Vector3.up * 0.06f : look - fwd * 0.22f + Vector3.down * 0.07f;
            goal = sh + Vector3.ClampMagnitude(goal - sh, len * 0.96f);
            Quaternion q0 = up.rotation, q1 = low.rotation, q2 = hand.rotation;
            CharacterProceduralPose.TwoBoneIK(up, low, hand, goal, sh + right * 0.45f + Vector3.down * 0.6f, 1f);
            Quaternion a0 = up.rotation, a1 = low.rotation;
            up.rotation = Quaternion.Slerp(q0, a0, e); low.rotation = Quaternion.Slerp(q1, a1, e); hand.rotation = q2;
            if (idx == null || lit == null) return;
            // 손 방향: 사진기는 손바닥이 안쪽(왼쪽)을 보고 손가락이 앞면을 감는다 / 점토 통은 손바닥을 위로 해 얹는다
            Vector3 fDir = photo ? (fwd + Vector3.up * 0.08f).normalized : fwd, nDir = photo ? -right : Vector3.up;
            Quaternion grip = Quaternion.LookRotation(fDir, nDir) * Quaternion.Inverse(Quaternion.LookRotation(FingerDir(), PalmDir())) * q2;
            hand.rotation = Quaternion.Slerp(q2, grip, e);
            if (GripsReady()) gR.Settle(e); // 비틀림을 어깨 · 팔꿈치 · 손목에 나눈다(2026-12-22)
            Vector3 f = FingerDir(), n = PalmDir();
            for (int i = 0; i < 4; i++)
            {
                float ang = 0f;
                for (int j = 0; j < 3; j++)
                {
                    var b = fin[i, j]; if (b == null || b.childCount == 0) continue;
                    ang += photo ? (i == 0 ? (j == 0 ? 68f : 14f) : (j == 0 ? 35f : 50f)) : // 사진기: 검지는 윗면 셔터에 얹고 나머지는 앞면을 감는다
                         (j == 0 ? 8f : 18f);
                    Vector3 to = Quaternion.AngleAxis(ang, Vector3.Cross(f, n)) * f;
                    b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(b.GetChild(0).position - b.position, to) * b.rotation, e);
                }
            }
            Vector3 top = (idx.position - lit.position).normalized; // 검지 쪽
            if (photo) for (int j = 0; j < 3; j++)
            {   // 엄지는 사진기 뒷면을 받친다
                var b = thumb[j]; if (b == null || b.childCount == 0) continue;
                Vector3 to = (n * (j == 0 ? 0.55f : 1f) + f * (j == 0 ? 0.6f : 0.35f) + top * 0.25f).normalized;
                b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(b.GetChild(0).position - b.position, to) * b.rotation, e);
            }
            else for (int j = 0; j < 3; j++)
            {   // 통 옆면에 엄지를 붙인다
                var b = thumb[j]; if (b == null || b.childCount == 0) continue;
                Vector3 to = (f + n * (j == 0 ? 0.45f : 0.2f) - top * (j == 0 ? -0.15f : 0.25f)).normalized;
                b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(b.GetChild(0).position - b.position, to) * b.rotation, e);
            }
            if (item == null) return;
            Vector3 knuckle = (idx.position + lit.position) * 0.5f; // 손가락이 시작하는 자리
            if (photo) { item.rotation = Quaternion.LookRotation((look - knuckle).normalized); item.position = knuckle + n * 0.064f + top * ((idx.position - lit.position).magnitude * 0.5f - 0.038f) + f * 0.014f; }
            else { item.rotation = Quaternion.LookRotation(-fwd); /* 뚜껑은 먼 쪽: 점토 면이 화면에 보인다 */ item.position = knuckle + n * 0.036f + f * 0.015f; }
            item.localScale = Vector3.one * (e > 0.25f ? 1f : 0f);
        }

        Vector3 FingerDir() => ((idx.position + lit.position) * 0.5f - hand.position).normalized;
        Vector3 PalmDir() => Vector3.Cross(lit.position - idx.position, FingerDir()).normalized;

        // ---- 두 손으로 눈높이에 들기(2026-12-22 두 번째 고침, 평가 3-9 "손목이 사탕 포장처럼 꼬인다" · 3-10 "손가락이 앞면을 덮는다") ----
        // 두 손이 거울처럼 양옆을 잡는다: 검지는 윗면(오른손은 셔터), 가운뎃손가락부터는 옆면을 지나 끝만 앞 모서리에 걸고(렌즈에서 떨어짐), 엄지는 뒷면을 받친다.
        // 왼 손바닥을 위로 뒤집어 바닥을 받치던 예전 자세가 왼 손목을 가장 많이 비틀었다. 비틀림 나누기 · 손가락 굽힘은 GripHand.
        const float EyeUp = 0.085f, EyeFwd = 0.09f;      // 머리 뼈 → 눈(m)
        const float CamAhead = 0.27f, CamBelow = 0.05f;  // 눈 → 사진기(앞 · 아래, m)
        const float HandTilt = 30f, HandYaw = 10f;       // 손가락이 앞에서 위로 들린 각 · 안쪽으로 모인 각(도)
        const float BodyX = 0.0431f, BodyTop = 0.0225f, BodyFront = 0.013f, BodyBack = -0.0136f; // 렌즈를 뺀 몸통 면(소품 기준, m). 렌즈는 가운데 반지름 0.019
        GripHand gR, gL; bool gripTried, gripLogged;
        /// <summary>마지막 두 손 자세의 손목 꺾임(도): 오른손, 왼손</summary>
        public float WristR { get; private set; }
        public float WristL { get; private set; }
        public string GripInfo { get; private set; } = "";

        bool GripsReady()
        {
            if (gripTried) return gR != null && gL != null;
            gripTried = true; var an = GetComponentInChildren<Animator>();
            gR = GripHand.FromHumanoid(an, false, GripHand.HeroTipsR); gL = GripHand.FromHumanoid(an, true, GripHand.HeroTipsL);
            if (gR == null || gL == null) Debug.LogWarning("[사진기 쥔 손] 손 뼈대를 못 읽음 — 한 손 자세로 든다");
            return gR != null && gL != null;
        }

        void HoldCameraBoth(float e, Vector3 fwd, Vector3 right)
        {
            // 고개를 살짝 숙여 사진기 뒷면을 본다
            if (neckB != null) neckB.rotation = Quaternion.AngleAxis(4f * e, right) * neckB.rotation;
            head.rotation = Quaternion.AngleAxis(5f * e, right) * head.rotation;
            Vector3 c = head.position + Vector3.up * (EyeUp - CamBelow) + fwd * (EyeFwd + CamAhead);
            Quaternion q = Quaternion.LookRotation((look - c).normalized);
            HoldCamera(gR, c, q, e);
            // 올리는 중에는 사진기가 오른손을 따라간다
            Quaternion rel = Quaternion.Inverse(solvedHand) * q; Vector3 off = Quaternion.Inverse(solvedHand) * (c - solvedAt);
            HoldCamera(gL, c, q, e);
            if (item != null)
            {
                item.SetPositionAndRotation(gR.hand.position + gR.hand.rotation * off, gR.hand.rotation * rel);
                item.localScale = Vector3.one * (e > 0.25f ? 1f : 0f);
            }
            WristR = gR.Wrist; WristL = gL.Wrist;
            if (e >= 0.999f && !gripLogged)
            {
                gripLogged = true;
                GripInfo = $"돈 각 오른 {gR.Twist:0}° 왼 {gL.Twist:0}°(위팔 · 팔꿈치 · 손목이 나눔) · 자리 어긋남 {gR.Miss * 1000f:0}/{gL.Miss * 1000f:0}mm · 손끝에서 렌즈 가운데까지 최소 {LensGap(c, q) * 1000f:0}mm";
                Debug.Log($"[사진기 쥔 손] {GripInfo} · 손목 꺾임 {WristR:0}°/{WristL:0}°");
            }
        }

        Quaternion solvedHand; Vector3 solvedAt;
        void HoldCamera(GripHand h, Vector3 c, Quaternion q, float e)
        {
            Vector3 P(float x, float y, float z) => c + q * new Vector3(h.side * x, y, z); // x는 그 손 쪽
            h.Save();
            Vector3 f = q * new Vector3(-h.side * Mathf.Tan(HandYaw * Mathf.Deg2Rad), Mathf.Tan(HandTilt * Mathf.Deg2Rad), 1f), n = q * new Vector3(-h.side, 0.12f, 0f);
            h.Solve(P(BodyX + 0.019f, -0.004f, -0.026f), f, n, h.up.position + q * new Vector3(h.side * 0.45f, 0f, 0.05f) - Vector3.up * 0.6f);
            const float fr = 0.0115f; // 손가락 반지름
            h.Follow(0, P(BodyX + 0.004f, BodyTop + 0.016f, -0.004f), P(0.024f, BodyTop + fr, 0.004f), P(0.012f, BodyTop + fr, 0.006f));
            for (int i = 1; i < 4; i++)
            {
                float y = i == 1 ? 0.010f : i == 2 ? -0.006f : -0.020f;
                h.Follow(i, P(BodyX + fr, y, BodyFront - 0.004f), P(BodyX + 0.002f, y, BodyFront + fr), P(0.024f, y, BodyFront + fr - 0.002f));
            }
            h.Follow(4, P(BodyX, -0.012f, BodyBack - 0.030f), P(0.030f, -0.008f, BodyBack - 0.0165f), P(0.010f, -0.004f, BodyBack - 0.0150f));
            solvedHand = h.hand.rotation; solvedAt = h.hand.position;
            h.Blend(e);
        }

        /// <summary>앞으로 넘어온 손끝과 렌즈 가운데 사이 가장 가까운 거리(m, 사진기 앞면에서 본 거리)</summary>
        float LensGap(Vector3 c, Quaternion q)
        {
            float best = 9f;
            foreach (var h in new[] { gR, gL }) for (int i = 1; i < 4; i++) { Vector3 p = Quaternion.Inverse(q) * (h.Tip(i) - c); best = Mathf.Min(best, new Vector2(p.x, p.y).magnitude); }
            return best;
        }
    }
}

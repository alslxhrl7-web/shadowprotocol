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
            o.photo = photo; o.radius = 1.15f; o.duration = photo ? 1.7f : 3.2f;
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
            GuardDirector.Say("<color=#FF9EC8>마더</color>  " + (photo ? "두 시 십사 분. 서명란이 비어 있네. ……됐어, 돌아와." : "본만 떴지? 그래. 내일 밤, 사무동 문은 네가 연다."), 5f);
            Debug.Log($"[Chapter] 목표 완료: {puzzleLabel}");
        }

        void Card(bool flash)
        {
            if (GameUI.Instance == null) return;
            GameUI.Instance.ShowPhotoCard(Resources.Load<Texture2D>(Dir + (photo ? "NP_Photo_Log" : "NP_Photo_Key")),
                photo ? "02:14  안전 정지 해제 — 서명 없음" : "사무동 열쇠, 본", flash);
        }
    }

    /// <summary>목표물 앞에서 오른손을 들어 뻗는다. 걷기·대기 동작과 자세 보정(해부학 지킴이 900)이 끝난 뒤에 팔만 덧입힌다.</summary>
    [DefaultExecutionOrder(940)]
    public class PlayerReach : MonoBehaviour
    {
        Transform up, low, hand, item;
        Transform idx, lit;
        readonly Transform[,] fin = new Transform[4, 3];
        readonly Transform[] thumb = new Transform[3];
        Vector3 look; bool photo, on; float w;

        void Awake()
        {
            var a = GetComponentInChildren<Animator>();
            if (a == null || !a.isHuman) return;
            up = a.GetBoneTransform(HumanBodyBones.RightUpperArm); low = a.GetBoneTransform(HumanBodyBones.RightLowerArm); hand = a.GetBoneTransform(HumanBodyBones.RightHand);
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++) fin[i, j] = a.GetBoneTransform(HumanBodyBones.RightIndexProximal + i * 3 + j);
            for (int j = 0; j < 3; j++) thumb[j] = a.GetBoneTransform(HumanBodyBones.RightThumbProximal + j);
            idx = fin[0, 0]; lit = fin[3, 0];
        }

        public void Begin(Vector3 lookAt, bool isPhoto, Transform held) { look = lookAt; photo = isPhoto; item = held; on = true; EnsureBox(); }
        public void End() { on = false; }

        void LateUpdate()
        {
            w = Mathf.MoveTowards(w, on ? 1f : 0f, Time.deltaTime / 0.3f);
            if (w <= 0f || hand == null) return;
            float e = Mathf.SmoothStep(0f, 1f, w);
            Vector3 fwd = look - transform.position; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd), sh = up.position;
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
            // 손목만 비틀리지 않게 아래팔이 절반을 나눠 돈다
            Vector3 axis = (hand.position - low.position).normalized;
            Quaternion d = grip * Quaternion.Inverse(q2); float tw = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), axis), d.w) * Mathf.Rad2Deg; tw = Mathf.DeltaAngle(0f, tw);
            low.rotation = Quaternion.AngleAxis(tw * 0.5f * e, axis) * low.rotation;
            hand.rotation = Quaternion.Slerp(q2, grip, e);
            Vector3 f = FingerDir(), n = PalmDir();
            if (photo && item != null && boxOk)
            {   // 2026-12-21 Fable 지적 "사진기를 들 때 손가락이 떠 있다": 정한 각도로만 굽혀 손가락 끝만 모서리에 걸렸다
                // → 사진기를 먼저 손바닥에 놓고, 손가락마다 사진기 상자 면에 닿을 때까지 굽힘을 찾는다(GripCamera)
                Vector3 top0 = (idx.position - lit.position).normalized, knuckle0 = (idx.position + lit.position) * 0.5f;
                item.rotation = Quaternion.LookRotation((look - knuckle0).normalized);
                item.localScale = Vector3.one * (e > 0.25f ? 1f : 0f);
                // 손바닥 쪽 면이 손바닥 표면(손가락 뿌리에서 palmSkin)에 붙게. 앞면 모서리는 첫 마디 끝(0.85배)에 — 첫 마디는 면에 눕고 둘째·끝마디가 앞면을 감는다
                // (1차: 앞면을 뿌리에서 3cm에 두었더니 첫 마디가 모서리에 걸쳐 둘째 마디부터 곧게 뻗었다)
                float prox = fin[1, 0] != null && fin[1, 1] != null ? (fin[1, 1].position - fin[1, 0].position).magnitude : 0.045f;
                Vector3 c0 = knuckle0 + n * (palmSkin + Extent(n)) + top0 * ((idx.position - lit.position).magnitude * 0.5f - 0.03f) + f * (prox * 0.85f - Extent(f));
                item.position = c0 - item.rotation * box.center;
                GripCamera(f, n, top0, e);
                return;
            }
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

        // ---- 사진기 쥐기(2026-12-21): 사진기 상자(소품 메시 경계)에 손가락이 닿게 ----
        const float fingerR = 0.009f;  // 손가락 반지름(m) — 뼈 중심선이 면에서 이만큼이면 닿음
        const float palmSkin = 0.016f; // 손가락 뿌리 뼈에서 손바닥 표면까지(m)
        Bounds box; bool boxOk; Transform boxOf;
        readonly Quaternion[] keep = new Quaternion[3];
        /// <summary>마지막 사진기 쥐기: 닿은 손가락 수(검지~새끼)와 손가락별 면까지 거리(mm, 음수 = 살짝 눌림)</summary>
        public int GripContacts { get; private set; }
        public string GripInfo { get; private set; } = "";
        bool gripLogged;

        void EnsureBox()
        {
            if (item == boxOf) return;
            boxOf = item; boxOk = false; gripLogged = false;
            if (item == null) return;
            Matrix4x4 w2l = Matrix4x4.TRS(item.position, item.rotation, Vector3.one).inverse;
            bool any = false; Bounds b = default;
            foreach (var mf in item.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds; Matrix4x4 m = w2l * mf.transform.localToWorldMatrix;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            box = b; boxOk = any && b.size.sqrMagnitude > 1e-6f;
        }

        /// <summary>사진기 상자가 세계 방향 dir 쪽으로 중심에서 뻗은 길이(m)</summary>
        float Extent(Vector3 dir)
        {
            Vector3 l = Quaternion.Inverse(item.rotation) * dir;
            return Mathf.Abs(l.x) * box.extents.x + Mathf.Abs(l.y) * box.extents.y + Mathf.Abs(l.z) * box.extents.z;
        }

        /// <summary>상자 면까지 거리(m, 안쪽이면 음수). 소품 크기는 1(쥐는 동안)</summary>
        float BoxDist(Vector3 p)
        {
            Vector3 q = Quaternion.Inverse(item.rotation) * (p - item.position) - box.center;
            Vector3 d = new Vector3(Mathf.Abs(q.x), Mathf.Abs(q.y), Mathf.Abs(q.z)) - box.extents;
            return Vector3.Max(d, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0f);
        }

        /// <summary>손가락 i의 마디 j 선분과 상자 사이 가장 가까운 거리(m, 손가락 두께 뺌). 끝마디는 자식 뼈가 없어 둘째 마디 길이의 0.8배로 끝을 잡는다</summary>
        float SegGap(int i, int j)
        {
            var b = fin[i, j]; if (b == null) return 9f;
            Vector3 a = b.position, c;
            if (b.childCount > 0) c = b.GetChild(0).position;
            else
            {
                var m = fin[i, 1]; if (m == null || m.childCount == 0) return 9f;
                c = a + b.rotation * (Quaternion.Inverse(m.rotation) * (m.GetChild(0).position - m.position)) * 0.8f;
            }
            float best = Mathf.Min(BoxDist((a + c) * 0.5f), BoxDist(c));
            if (j > 0) best = Mathf.Min(best, BoxDist(a));
            return best - fingerR;
        }

        /// <summary>첫 마디 방향 = 손가락 방향에서 손바닥 쪽으로 a0°, 둘째 마디 = a0+a1°, 끝마디는 클립 굽힘에 a2°를 더한다</summary>
        void SetCurl(int i, float a0, float a1, float a2, Vector3 f, Vector3 n, float e)
        {
            Vector3 ax = Vector3.Cross(f, n);
            for (int j = 0; j < 3; j++) if (fin[i, j] != null) fin[i, j].localRotation = keep[j];
            for (int j = 0; j < 2; j++)
            {
                var b = fin[i, j]; if (b == null || b.childCount == 0) continue;
                Vector3 to = Quaternion.AngleAxis(j == 0 ? a0 : a0 + a1, ax) * f;
                b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(b.GetChild(0).position - b.position, to) * b.rotation, e);
            }
            if (fin[i, 2] != null) fin[i, 2].rotation = Quaternion.AngleAxis(a2 * e, ax) * fin[i, 2].rotation;
        }

        /// <summary>g(x)가 0 이하가 되는 가장 작은 x를 [lo, hi]에서 찾는다(닿기 시작하는 굽힘). 끝까지 안 닿으면 hi</summary>
        static float FirstTouch(System.Func<float, float> g, float lo, float hi)
        {
            if (g(lo) <= 0f) return lo;
            if (g(hi) > 0f) return hi;
            for (int k = 0; k < 11; k++) { float mid = (lo + hi) * 0.5f; if (g(mid) > 0f) lo = mid; else hi = mid; }
            return hi;
        }

        void GripCamera(Vector3 f, Vector3 n, Vector3 top, float e)
        {
            var sb = new System.Text.StringBuilder();
            int touch = 0;
            for (int i = 0; i < 4; i++)
            {
                if (fin[i, 0] == null) continue;
                for (int j = 0; j < 3; j++) if (fin[i, j] != null) keep[j] = fin[i, j].localRotation;
                int fi = i;
                // 1) 첫 마디: 사진기 손바닥 쪽 면에 닿을 때까지(최대 80°) 2) 둘째·끝마디: 앞면을 감아 닿을 때까지(최대 105°, 끝마디는 0.7배)
                float a0 = FirstTouch(x => { SetCurl(fi, x, 0f, 0f, f, n, 1f); return SegGap(fi, 0); }, 0f, 80f);
                // 2차 사진: 첫 마디만으로 닿으면 둘째 마디부터 곧게 뻗어 검지가 셔터 위로 떴다 → 첫 마디는 12° 덜 굽히고 둘째 마디부터 굽혀 닿게
                a0 = Mathf.Max(0f, a0 - 12f);
                float a1 = FirstTouch(x => { SetCurl(fi, a0, x, x * 0.7f, f, n, 1f); return Mathf.Min(SegGap(fi, 1), SegGap(fi, 2)); }, 0f, 105f);
                SetCurl(i, a0, a1, a1 * 0.7f, f, n, 1f);
                float gap = Mathf.Min(SegGap(i, 0), Mathf.Min(SegGap(i, 1), SegGap(i, 2)));
                if (gap < 0.004f) touch++;
                sb.Append($"{(i == 0 ? "검지" : i == 1 ? "중지" : i == 2 ? "약지" : "새끼")} {gap * 1000f:0}mm({a0:0}°+{a1:0}°) ");
                if (e < 0.999f) SetCurl(i, a0, a1, a1 * 0.7f, f, n, e);
            }
            // 엄지: 사진기 뒷면(몸 쪽)을 받친다 — 기존 방향에서 상자 중심 쪽으로 닿을 때까지 돌린다
            Vector3 center = item.position + item.rotation * box.center;
            for (int j = 0; j < 3; j++)
            {
                var b = thumb[j]; if (b == null || b.childCount == 0) continue;
                Vector3 baseTo = (n * (j == 0 ? 0.55f : 1f) + f * (j == 0 ? 0.6f : 0.35f) + top * 0.25f).normalized;
                Vector3 toC = (center - b.position).normalized;
                Quaternion q0 = b.rotation;
                float tLo = 0f, tHi = 1f, t = 0f;
                for (int k = 0; k < 8; k++)
                {
                    float mid = (tLo + tHi) * 0.5f;
                    Vector3 to = Vector3.Slerp(baseTo, toC, mid);
                    b.rotation = Quaternion.FromToRotation(b.GetChild(0).position - b.position, to) * b.rotation;
                    float g = BoxDist(b.GetChild(0).position) - fingerR;
                    b.rotation = q0;
                    if (g > 0f) tLo = mid; else { tHi = mid; t = mid; }
                }
                if (t == 0f) t = tLo;
                Vector3 toF = Vector3.Slerp(baseTo, toC, t);
                b.rotation = Quaternion.Slerp(q0, Quaternion.FromToRotation(b.GetChild(0).position - b.position, toF) * q0, e);
            }
            float tg = thumb[2] != null && thumb[2].childCount > 0 ? BoxDist(thumb[2].GetChild(0).position) - fingerR : 9f;
            GripContacts = touch;
            GripInfo = $"닿은 손가락 {touch}/4 · {sb}· 엄지 끝 {tg * 1000f:0}mm · 사진기 {box.size.x * 100f:0.0}×{box.size.y * 100f:0.0}×{box.size.z * 100f:0.0}cm";
            if (e >= 0.999f && !gripLogged) { gripLogged = true; Debug.Log("[사진기 쥔 손] " + GripInfo); }
        }
    }
}

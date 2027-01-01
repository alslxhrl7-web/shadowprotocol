using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 상황별 도움말(야드에서 이동·웅크리기·숨기·던지기·암살). 한 번 본 도움말은 다시 띄우지 않는다(재시작 포함).
    /// 경비 머리 위 아이콘 설명은 경비를 처음 화면에서 봤을 때 한 번.
    /// </summary>
    public class TutorialDirector : MonoBehaviour
    {
        public PlayerController player;
        public PlayerTools tools;
        public float hintSeconds = 7f;

        float playTime, cooldown;
        bool basicsChecked;

        void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (tools == null && player != null) tools = player.GetComponent<PlayerTools>();
        }

        bool Try(string key, string text)
        {
            if (Session.TutorialShown.Contains(key) || cooldown > 0f || GameUI.Instance == null) return false;
            Session.TutorialShown.Add(key);
            GameUI.Instance.ShowTutorial(text, hintSeconds);
            cooldown = hintSeconds + 1.5f;
            return true;
        }

        void Update()
        {
            if (!GameManager.GameplayActive || player == null) { basicsChecked = false; return; }
            if (TutorialStage.Active || TutorialStage.Pending) return; // 2026-12-27 10차: 기본 조작 연습 중에는 상황 도움말을 띄우지 않는다(연습이 끝나면 배운 것은 본 것으로 표시) // 타이틀로 나갔다 다시 들어오면 밤이 바뀌었을 수 있다
            if (PlayerCombat.Instance != null && PlayerCombat.Instance.InCombat) return; // 싸우는 중엔 새 도움말을 띄우지 않는다
            if (!basicsChecked)
            {
                // 2026-12-22: 첫째 밤을 끝내고 이어지는 작전(이어 하기 · 다음 밤)의 둘째 · 셋째 밤에서는 기초(이동 · 앉기 · 경비 표시)를 다시 알리지 않는다.
                // 타이틀에서 이어 하기를 고르기 전에 Start가 이미 돌았으므로 플레이가 시작된 첫 프레임에 한 번 본다. 밤 고르기 연습 판(Campaign=false)은 그대로
                basicsChecked = true;
                if (Chapters.ChapterRunner.FromMenu && Chapters.ChapterRunner.Campaign && Chapters.ChapterRunner.Active != Chapters.ChapterId.Night1Yard)
                { Session.TutorialShown.Add("move"); Session.TutorialShown.Add("crouch"); Session.TutorialShown.Add("icons"); }
            }
            float dt = Time.deltaTime;
            playTime += dt;
            cooldown -= dt;
            if (cooldown > 0f) return;

            if (playTime > 1f && Try("move", "<b>이동</b>  WASD · 마우스로 시점\nShift 달리기(발소리가 크다) · Space 뛰어넘기\nEsc 일시정지에 조작표가 있다")) return;

            GuardAI nearest = null;
            float nd = float.MaxValue;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                float d = Vector3.Distance(g.transform.position, player.transform.position);
                if (d < nd) { nd = d; nearest = g; }
            }

            // 경비 아이콘 설명: 경비가 화면에 처음 보일 때
            var cam = Camera.main;
            if (nearest != null && cam != null && nd < 28f && !Session.TutorialShown.Contains("icons"))
            {
                Vector3 vp = cam.WorldToViewportPoint(nearest.transform.position + Vector3.up * 1.5f);
                bool onScreen = vp.z > 0f && vp.x > 0.1f && vp.x < 0.9f && vp.y > 0.1f && vp.y < 0.9f;
                bool visible = false;
                if (onScreen)
                {
                    if (!Physics.Linecast(cam.transform.position, nearest.EyePosition, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)) visible = true;
                    else visible = hit.collider.GetComponentInParent<GuardAI>() == nearest;
                }
                if (visible)
                {
                    if (Try("icons", "<b>경비 머리 위 표시</b>\n<color=#59F273>초록 순찰</color> · <color=#FFD933>? 의심</color> · <color=#FF8C26>?? 수색</color> · <color=#FF3333>! 경보</color>\n얼굴이 향한 쪽을 피해 움직여라.")) return;
                }
            }

            if (playTime > 6f && nd < 20f && Try("crouch", "<b>앉기</b>  Ctrl 또는 C\n발소리가 나지 않고 눈에 덜 띈다.")) return;

            // 2026-12-21: 안내는 시간이 아니라 상황에 건다 — 숨기: 첫 경비가 12m 안에 올 때 / 휘파람: 길이 처음 막힐 때(경비가 길목에 서 있을 때)
            float maxSusp = 0f;
            foreach (var g in GuardAI.All) if (!g.IsKnockedOut) maxSusp = Mathf.Max(maxSusp, g.Suspicion);
            if ((nd < 12f || maxSusp > 0.12f) &&
                Try("hide", "<b>숨기</b>  위쪽 막대가 다 차면 들킨다.\n어두운 곳이나 상자 뒤에 앉으면 천천히 찬다.")) return;

            bool blocked = false;
            foreach (var g in GuardAI.All)
            {
                if (g == null || g.IsKnockedOut) continue;
                if (!g.stationary && g.WaitTimer <= 0.5f) continue;
                if (Vector3.Distance(g.transform.position, player.transform.position) < 14f) { blocked = true; break; }
            }
            if (blocked && Try("whistle", "<b>휘파람</b>  Z — 가까운 경비를 부른다\n숨어서 불러 등 뒤를 잡거나 길을 비워라.")) return;

            // 2026-12-13: 브리핑을 줄인 대신 현장에서 알려 준다(고스트 비전)
            if (playTime > 25f && nd < 25f && Try("vision", "<b>고스트 비전</b>  Q 누르고 있기\n벽 너머 경비 · 목표 · 쪽지가 보인다.")) return;

            if (PlayerTools.ThrowingEnabled && tools != null && tools.Throwables > 0 && playTime > 10f && nd < 18f &&
                Try("throw", "<b>던지기</b>  우클릭 조준(포물선 표시) → 좌클릭 던지기 · G 빠른 던지기\n떨어진 곳에서 소리가 나 경비가 확인하러 간다. 병·캔은 바닥에서 주울 수 있다.")) return;

            if (nearest != null && nd < 5f)
            {
                Vector3 toPlayer = player.transform.position - nearest.transform.position;
                toPlayer.y = 0f;
                if (Vector3.Angle(nearest.transform.forward, toPlayer) > 100f &&
                    Try("takedown", "<b>암살</b>  들키지 않은 경비의 등 뒤에서 [E] — <color=#FF6A5A>죽는다</color>. 죽인 수가 결말을 가른다.\n맞서 싸워 벤 경비는 기절만 한다. [F]로 끌어 숨겨라.")) return;
            }
        }
    }
}

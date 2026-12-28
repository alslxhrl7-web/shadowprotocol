using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 보안 코드 조각(쪽지·CCTV 모니터 메모·화이트보드). E로 읽으면 색과 숫자 하나를 알게 된다.
    /// 숫자는 판마다 무작위(PuzzleState).
    /// </summary>
    public class CodeNote : PuzzleInteractable
    {
        [Range(0, 3)] public int color;
        public string place = "쪽지";
        public TextMesh display;
        public Renderer marker;

        public bool IsRead => PuzzleState.NotesRead.Contains(color);
        public override string PromptText => $"[E] {place} 살펴보기";
        public override bool NeedsSight => true; // 2026-12-26 Fable 7차 10번: 벽 너머에서는 읽지 못한다
        /// <summary>2026-12-26 Fable 8차 8번 「둘째 밤 열쇠 본뜨기가 조각 없이 됨」(69, 70): 암호 조각은 마지막 밤 서버실 키패드에만 쓴다(의도) → 첫째 · 둘째 밤에는 읽지 않게 해 헷갈리지 않게</summary>
        public override bool Available => Chapters.ChapterRunner.IsFinal;

        void Start()
        {
            // 2026-12-14: 읽기 전엔 색 기호만(숫자·물음표 없음)
            if (display != null) display.text = PuzzleState.Icons[color];
            if (display != null) display.color = PuzzleState.Colors[color];
        }

        void Update()
        {
            // 2026-12-14 사용자: "소품이나 힌트얻는거 보면 지금 대충만든게임 그이상 그이하도 아니니까 신경좀써"
            // 머리 위 빛나는 공은 늘 끈다(필드는 씬 참조 때문에 남김). 찾기는 고스트 비전과 가까이 갔을 때의 안내로 충분하다
            if (marker != null && marker.enabled) marker.enabled = false;
            // 멀리서는 색 기호만 보이고, 가까이 가서 읽어야 숫자를 알 수 있다
            // 글자는 벽 너머로 비치지 않게 가까이(6m)에서만 보인다
            var gmi = GameManager.Instance;
            if (display != null && gmi != null && gmi.player != null)
            {
                bool near = (gmi.player.transform.position - transform.position).sqrMagnitude < 36f && Unblocked();
                if (display.gameObject.activeSelf != near) display.gameObject.SetActive(near);
            }
            if (display != null) display.text = PuzzleState.Icons[color] + (IsRead ? " " + PuzzleState.DigitOf(color) : "");
            if (display != null && !Chapters.ChapterRunner.IsFinal && display.gameObject.activeSelf) display.gameObject.SetActive(false); // 8차: 마지막 밤이 아니면 색 기호도 숨긴다
        }

        public override void Interact(PlayerTools tools)
        {
            // 2026-12-26 Fable 7차 10번 「CCTV 메모 읽을 때 주인공이 반대쪽을 봄」(73): 읽는 동안 메모 쪽으로 몸을 돌린다(0.2초)
            if (tools != null) StartCoroutine(TurnToMe(tools.transform));
            Read();
        }

        System.Collections.IEnumerator TurnToMe(Transform body)
        {
            Vector3 d = transform.position - body.position; d.y = 0f;
            if (d.sqrMagnitude < 0.01f) yield break;
            Quaternion from = body.rotation, to = Quaternion.LookRotation(d.normalized, Vector3.up);
            for (float t = 0f; t < 0.2f && body != null; t += Time.deltaTime)
            {
                body.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / 0.2f));
                yield return null;
            }
            if (body != null) body.rotation = to;
        }

        public void Read()
        {
            bool first = PuzzleState.NotesRead.Add(color);
            PuzzleState.NotesFound.Add(color);
            var gm = GameManager.Instance;
            // 2026-12-14: 한 줄 배너 대신 화면 오른쪽의 쪽지 카드(GameUI.ShowNoteCard). 다시 읽어도 카드는 다시 뜨고 조각 수는 늘지 않는다
            if (GameUI.Instance != null) GameUI.Instance.ShowNoteCard(color, place);
            else if (gm != null)
            {
                string txt = $"{place}: <color=#{PuzzleState.ColorHex[color]}>{PuzzleState.Icons[color]} {PuzzleState.ColorNames[color]} = {PuzzleState.DigitOf(color)}</color>  ({PuzzleState.NotesRead.Count}/4 조각)";
                gm.ShowBanner(txt, 4f);
            }
            var am = AudioManager.Instance;
            if (first && !VarcoSound.PlayUI("paper_take", 0.7f) && am != null) am.PlayUI(am.pickup, 0.6f);
            if (first)
            {
                if (GuardDirector.Instance != null) GuardDirector.Instance.RecordPuzzleUse(puzzleId, puzzleLabel);
                Debug.Log($"[ShadowProtocol] 코드 조각 읽음: {PuzzleState.ColorNames[color]}={PuzzleState.DigitOf(color)} ({place})");
            }
        }
        // 2026-12-27 Fable 9차 8번(완주판 밤3/165_1) 「화이트보드 빛 글씨가 벽 너머로 비침」: 글자(GUI/Text Shader)는 HDRP에서 깊이 검사 없이 그려져,
        // 6m 거리 제한만으로는 칸막이 바로 반대편 복도(-0.1, 12.4)에서 사무실 화이트보드의 「■ 1」이 거울 글씨로 비쳤다
        // → 카메라가 쪽지 앞면 쪽에 있고, 카메라에서 글자까지 벽 · 소품이 막지 않을 때만 켠다(주인공 · 경비 몸과 쪽지 자신은 무시)
        static readonly RaycastHit[] occHits = new RaycastHit[8];
        bool Unblocked()
        {
            var cam = Camera.main;
            if (cam == null) return true;
            Vector3 c = cam.transform.position;
            Vector3 face = transform.forward; // 쪽지 · 보드의 읽는 쪽
            Vector3 target = display.transform.position + face * 0.05f;
            if (Vector3.Dot(c - target, face) < 0f) return false; // 보드 뒤(벽 너머)
            Vector3 d = target - c;
            float len = d.magnitude;
            if (len < 0.05f) return true;
            int n = Physics.RaycastNonAlloc(c, d / len, occHits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var t = occHits[i].collider.transform;
                if (t.IsChildOf(transform)) continue;
                if (t.GetComponentInParent<PlayerController>() != null || t.GetComponentInParent<GuardAI>() != null) continue;
                return false;
            }
            return true;
        }
    }
}

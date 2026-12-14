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
                bool near = (gmi.player.transform.position - transform.position).sqrMagnitude < 36f;
                if (display.gameObject.activeSelf != near) display.gameObject.SetActive(near);
            }
            if (display != null) display.text = PuzzleState.Icons[color] + (IsRead ? " " + PuzzleState.DigitOf(color) : "");
        }

        public override void Interact(PlayerTools tools) { Read(); }

        public void Read()
        {
            bool first = PuzzleState.NotesRead.Add(color);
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
    }
}

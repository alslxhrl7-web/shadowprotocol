using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-26 Fable 8차 8번 「경비실 게시판이 빛나는 쪽지처럼 보이는데 E 안내 없음」(65_1, 66, 67):
    /// 씬의 게시판(Corkboard)에 붙어 E로 읽게 한다. 읽으면 내용만 알림으로 보이고 게임 상태는 바꾸지 않는다.
    /// </summary>
    public class NoticeBoard : PuzzleInteractable
    {
        public override string PromptText => "[E] 게시판 살펴보기";
        public override bool NeedsSight => true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            Attach();
        }

        static void OnLoaded(Scene s, LoadSceneMode m) => Attach();

        static void Attach()
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Corkboard" || t.GetComponent<NoticeBoard>() != null) continue;
                var b = t.gameObject.AddComponent<NoticeBoard>();
                b.radius = 1.6f;
                b.puzzleId = "NoticeBoard";
                b.puzzleLabel = "게시판";
            }
        }

        public override void Interact(PlayerTools tools)
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            string key = Chapters.ChapterRunner.IsFinal ? "  <color=#9FB4BF>서버실 암호 조각은 사무동 곳곳의 쪽지 · 메모에 있다.</color>"
                                                        : "  <color=#9FB4BF>쓸 만한 건 없다.</color>";
            gm.ShowBanner("게시판: 근무 교대표 · 안전 수칙 · 분실물 안내." + key, 4f);
        }
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-11 사용자 지시 "던지기 기능 통째로 빼": 씬을 처음부터 다시 만들지 않고 지금 씬에서 던지기를 걷어 낸다.
    /// 애니메이션 설정 다시(로봇 던지기 클립을 지웠으니 컨트롤러 참조를 다시 잡는다) → 바닥의 병/캔(Throwables) 지우기 → 시작 개수 0 → 저장.
    /// 배치: -executeMethod ShadowProtocol.EditorTools.ShadowProtocolRemoveThrowing.ApplyBatch
    /// </summary>
    public static class ShadowProtocolRemoveThrowing
    {
        public static void ApplyBatch()
        {
            ShadowProtocolAnimBuilder.Setup();
            var scene = EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            int removed = 0;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == "Throwables") { removed += root.transform.childCount; Object.DestroyImmediate(root); }
            foreach (var p in Object.FindObjectsByType<ThrowablePickup>(FindObjectsInactive.Include))
            { removed++; Object.DestroyImmediate(p.gameObject); }
            var tools = Object.FindAnyObjectByType<PlayerTools>(FindObjectsInactive.Include);
            if (tools != null) { tools.startThrowables = 0; EditorUtility.SetDirty(tools); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[RemoveThrowing] 줍는 물건 {removed}개 지움, 시작 개수 0, 씬 저장");
        }
    }
}

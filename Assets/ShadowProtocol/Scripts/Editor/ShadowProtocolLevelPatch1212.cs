using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.AI.Navigation;
using UnityEngine.AI;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-12 쪽지 구간 레벨 손질(사람 대역 시험 18번 중 0번 성공 → 원인: 쪽지가 경비 외길 순찰로 끝에 몰림).
    /// 저장된 씬에서 세 곳만 고친다(씬 전체를 다시 만들면 다른 곳이 바뀔 위험). LevelLayout · ScenePuzzles 코드도 같은 값으로 고쳐 두었다.
    /// 1) 노랑 쪽지: 창고 안쪽(감독관이 3초씩 둘러보는 막다른 방) → 홀 서쪽 상자(Crate_W3) 남쪽 면
    /// 2) 홀 서쪽 경비 순찰 북쪽 끝 z 7.5 → 4.5(사무동 문 앞에 틈)
    /// 3) 사무동 문 앞 서쪽 낮은 상자 Crate_W4(-7.6, 7.6) — 숨어서 기다릴 자리
    /// </summary>
    public static class ShadowProtocolLevelPatch1212
    {
        public static readonly Vector3 YellowNotePos = new Vector3(-11.5f, 1.05f, 7.73f);
        public const string YellowNotePlace = "홀 서쪽 상자에 붙은 메모";
        public static readonly Vector3 CrateW4Pos = new Vector3(-7.6f, 0.6f, 7.6f);
        public const float WestNorthZ = 4.5f;
        /// <summary>사무동 감독관이 창고 안(순찰 2번 지점)에서 기다리는 배율</summary>
        public const float OfficeStorageWaitScale = 3.4f; // 3초 × 3.4 ≈ 10초(빌드 52: 7.8초로는 사무실 → 키패드 → 입력 약 10초에 모자람)

        /// <summary>2026-12-12 2차: 옆문 키패드 틈. 감독관이 창고에서 3초만 머물러, 사무실에서 나와 키패드를 누르는 사이(약 8초)에
        /// 나와서 봤다(사람 대역 8번 중 0번, 정답 봇도 실패). 창고 선반 확인을 8초로 늘린다. 길찾기는 그대로.</summary>
        public static void ApplyOfficeDwellBatch()
        {
            var scene = EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            var go = GameObject.Find("Guard_Office");
            var g = go != null ? go.GetComponent<GuardAI>() : null;
            if (g == null) { Debug.LogError("[LevelPatch] Guard_Office 없음"); return; }
            g.designWaitScale = new[] { 1f, OfficeStorageWaitScale };
            EditorUtility.SetDirty(g);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[LevelPatch] 완료: 사무동 감독관 창고 대기 {g.waitAtPoint * OfficeStorageWaitScale:0.0}초");
        }

        public static void ApplyBatch()
        {
            var scene = EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            // 1) 노랑 쪽지
            var note = GameObject.Find("CodeNote_노랑");
            if (note == null) { Debug.LogError("[LevelPatch] CodeNote_노랑 없음"); return; }
            note.transform.SetPositionAndRotation(YellowNotePos, Quaternion.Euler(0f, 180f, 0f));
            var cn = note.GetComponent<CodeNote>(); cn.place = YellowNotePlace; EditorUtility.SetDirty(cn);
            EditorUtility.SetDirty(note.transform);
            // 2) 홀 서쪽 경비 순찰
            var route = GameObject.Find("Guard_West_Route");
            if (route == null) { Debug.LogError("[LevelPatch] Guard_West_Route 없음"); return; }
            foreach (Transform p in route.transform)
                if (p.position.z > 7f) { p.position = new Vector3(p.position.x, p.position.y, WestNorthZ); EditorUtility.SetDirty(p); }
            var gw = GameObject.Find("Guard_West");
            if (gw != null && gw.transform.position.z > 7f) { gw.transform.position = new Vector3(gw.transform.position.x, gw.transform.position.y, WestNorthZ); EditorUtility.SetDirty(gw.transform); }
            // 3) 낮은 상자(Crate_W1을 꾸밈째 복제)
            var old = GameObject.Find("Crate_W4");
            if (old != null) Object.DestroyImmediate(old);
            var w1 = GameObject.Find("Crate_W1");
            if (w1 == null) { Debug.LogError("[LevelPatch] Crate_W1 없음"); return; }
            var w4 = Object.Instantiate(w1, w1.transform.parent);
            w4.name = "Crate_W4";
            w4.transform.position = new Vector3(CrateW4Pos.x, w1.transform.position.y, CrateW4Pos.z);
            // 4) 길찾기 다시 굽기(부두 패치와 같은 방식)
            var level = GameObject.Find("Level");
            var surface = level != null ? level.GetComponent<NavMeshSurface>() : null;
            if (surface != null)
            {
                string path = surface.navMeshData != null ? AssetDatabase.GetAssetPath(surface.navMeshData) : null;
                Physics.SyncTransforms();
                surface.BuildNavMesh();
                if (surface.navMeshData == null) { Debug.LogError("[LevelPatch] 길찾기 굽기 결과가 비었습니다."); return; }
                if (string.IsNullOrEmpty(path)) { Debug.LogError("[LevelPatch] 길찾기 자산 경로를 모름"); return; }
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(path) != null) AssetDatabase.DeleteAsset(path);
                surface.navMeshData.name = "NavMesh-Level";
                AssetDatabase.CreateAsset(surface.navMeshData, path);
                EditorUtility.SetDirty(surface);
                Debug.Log("[LevelPatch] 길찾기 다시 구움: " + path);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LevelPatch] 완료: 노랑 쪽지 {YellowNotePos}, 서쪽 경비 북쪽 끝 z {WestNorthZ}, Crate_W4 {w4.transform.position}");
        }
    }
}

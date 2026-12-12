using System.Collections.Generic;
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
        // ---------- 2026-12-12 3차: 사무동 복도 숨을 자리 + 감독관 출발 신호(사용자 "둘 다") ----------
        // 숨을 자리는 문 서쪽 남쪽 벽 구석: 감독관 순찰점(-1, 13.1)에서는 문틀(벽 두께 0.5)이 시야를 끊는다.
        // 상자는 그 북쪽에서 사무실 안쪽 · 문간에서 들어오는 시선을 막는다(1차 자리 -5.6, 15.0은 길찾기가 깎여 실제 설 자리가 상자 그늘 밖이었다)
        public static readonly Vector3 OfficeCoverPos = new Vector3(-5.75f, 0.6f, 15.8f);
        public static readonly Vector3 OfficeCoverSize = new Vector3(0.9f, 1.2f, 0.9f);
        public static readonly Vector3 OfficeHidePos = new Vector3(-5.85f, 0f, 14.92f); // 경비 길찾기(반지름 0.5)로는 못 들어가는 틈, 주인공(가는 몸)은 선다
        public static readonly string[] OfficeDepartLines = { "창고 점검 끝.", "…선반 이상 없음. 다음.", "후, 여긴 됐고. 복도 돈다." };

        /// <summary>감독관 출발 신호 설정(LevelLayout · 패치 공용)</summary>
        public static void SetupOfficeSignal(GuardAI g)
        {
            g.departSignalPoint = 1; // 창고 안
            g.departLines = (string[])OfficeDepartLines.Clone();
            g.departSound = "gate_creak";
            g.departHearRadius = 18f;
        }

        /// <summary>사무실(화이트보드 방) 문 안 서쪽에 낮은 상자. 감독관 순찰점(-1, 13.1)에서 문 너머 대각선 시야를 끊고, 그 뒤가 숨을 자리.
        /// 저장된 씬만 고친다(LevelLayout도 같은 값). 길찾기 다시 굽고, 감독관 순찰로 여러 점에서 숨을 자리까지 시야선을 재어 남긴다.</summary>
        public static void ApplyOfficeCoverBatch()
        {
            var scene = EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath, OpenSceneMode.Single);
            var go = GameObject.Find("Guard_Office");
            var g = go != null ? go.GetComponent<GuardAI>() : null;
            if (g == null) { Debug.LogError("[LevelPatch] Guard_Office 없음"); return; }
            SetupOfficeSignal(g);
            EditorUtility.SetDirty(g);
            var old = GameObject.Find("Crate_OfficeCover");
            if (old != null) Object.DestroyImmediate(old);
            var w1 = GameObject.Find("Crate_W1");
            if (w1 == null) { Debug.LogError("[LevelPatch] Crate_W1 없음"); return; }
            var c = Object.Instantiate(w1, w1.transform.parent);
            c.name = "Crate_OfficeCover";
            // Crate_W1은 1.5 × 1.2 × 1.5 — 사무실 안에 맞게 가로 · 세로만 줄인다(높이 1.2 유지)
            Vector3 sc = w1.transform.localScale;
            c.transform.localScale = new Vector3(sc.x * OfficeCoverSize.x / 1.5f, sc.y, sc.z * OfficeCoverSize.z / 1.5f);
            c.transform.position = new Vector3(OfficeCoverPos.x, w1.transform.position.y, OfficeCoverPos.z);
            var b = new Bounds(c.transform.position, Vector3.zero);
            foreach (var r in c.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Debug.Log($"[LevelPatch] 가림막 범위 {b.min:F2} ~ {b.max:F2}");
            // 파란 상자 묶음은 속이 비어 시야선이 샜다 → 겉을 덮는 상자 충돌체(시야 · 몸 모두 막음)
            var bc = c.GetComponent<BoxCollider>() ?? c.AddComponent<BoxCollider>();
            bc.center = c.transform.InverseTransformPoint(b.center);
            Vector3 ls = c.transform.lossyScale;
            bc.size = new Vector3(b.size.x / Mathf.Max(0.001f, Mathf.Abs(ls.x)), b.size.y / Mathf.Max(0.001f, Mathf.Abs(ls.y)), b.size.z / Mathf.Max(0.001f, Mathf.Abs(ls.z)));
            bc.enabled = true;
            // 길찾기
            var level = GameObject.Find("Level");
            var surface = level != null ? level.GetComponent<NavMeshSurface>() : null;
            if (surface != null)
            {
                string path = surface.navMeshData != null ? AssetDatabase.GetAssetPath(surface.navMeshData) : null;
                Physics.SyncTransforms();
                surface.BuildNavMesh();
                if (surface.navMeshData == null || string.IsNullOrEmpty(path)) { Debug.LogError("[LevelPatch] 길찾기 굽기 실패"); return; }
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(path) != null) AssetDatabase.DeleteAsset(path);
                surface.navMeshData.name = "NavMesh-Level";
                AssetDatabase.CreateAsset(surface.navMeshData, path);
                EditorUtility.SetDirty(surface);
            }
            Physics.SyncTransforms();
            // 시야선: 감독관 눈(1.6m) → 숨은 주인공(웅크림 머리 0.95 · 가슴 0.6). 순찰로 = (-1, 13.1) ↔ 창고 문 (2.7, 14.3) ↔ (2.7, 17)
            var eyes = new List<Vector3>();
            for (float x = -1f; x <= 2.7f + 0.01f; x += 0.6f) eyes.Add(new Vector3(x, 1.6f, 13.1f + (x + 1f) / 3.7f * 1.2f));
            eyes.Add(new Vector3(-1f, 1.6f, 13.1f));
            eyes.Add(new Vector3(-2.0f, 1.6f, 13.2f)); // 여유: 순찰점보다 1m 서쪽
            var doorEyes = new[] { new Vector3(-3.3f, 1.6f, 13.6f), new Vector3(-3.3f, 1.6f, 15.2f), new Vector3(-1.5f, 1.6f, 18.5f) }; // 참고: 문 앞 · 문 안 · 사무실 안쪽
            int seen = 0, total = 0;
            var sb = new System.Text.StringBuilder();
            foreach (var hide in new[] { OfficeHidePos, OfficeHidePos + new Vector3(0.25f, 0f, 0f), OfficeHidePos + new Vector3(0f, 0f, -0.25f) })
                foreach (var e in eyes)
                    foreach (float h in new[] { 0.95f, 0.6f })
                    {
                        total++;
                        Vector3 tgt = new Vector3(hide.x, h, hide.z);
                        if (!Physics.Linecast(e, tgt, out var hit, ~0, QueryTriggerInteraction.Ignore)) { seen++; sb.Append($" 보임[{e.x:0.0},{e.z:0.0}→{tgt.x:0.00},{tgt.y:0.00},{tgt.z:0.00}]"); }
                    }
            Debug.Log($"[LevelPatch] 숨을 자리 시야선(감독관 순찰로): {total}개 중 {seen}개 보임{sb}");
            var sb2 = new System.Text.StringBuilder();
            foreach (var e in doorEyes)
                foreach (float h in new[] { 0.95f, 0.6f })
                    sb2.Append($" [{e.x:0.0},{e.z:0.0} 높이{h}: {(Physics.Linecast(e, new Vector3(OfficeHidePos.x, h, OfficeHidePos.z), ~0, QueryTriggerInteraction.Ignore) ? "가림" : "보임")}]");
            Debug.Log($"[LevelPatch] 참고 시야선(문 앞 · 문 안 · 사무실 안쪽):{sb2}");
            bool onNav = NavMesh.SamplePosition(OfficeHidePos, out var nh, 0.5f, NavMesh.AllAreas);
            Debug.Log($"[LevelPatch] 숨을 자리 길찾기 위: {onNav} {(onNav ? nh.position.ToString("F2") : "")}");
            {
                var hits = Physics.OverlapBox(new Vector3(OfficeHidePos.x, 0.9f, OfficeHidePos.z), new Vector3(0.45f, 0.8f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                var names = new System.Text.StringBuilder();
                foreach (var h in hits) names.Append($" {h.name}({h.bounds.min.x:0.00},{h.bounds.min.z:0.00}~{h.bounds.max.x:0.00},{h.bounds.max.z:0.00})");
                bool near = NavMesh.SamplePosition(OfficeHidePos, out var nn, 2f, NavMesh.AllAreas);
                Debug.Log($"[LevelPatch] 숨을 자리 겹친 물체:{names} / 가장 가까운 길찾기 {(near ? nn.position.ToString("F2") : "없음")}");
                var area = new Bounds(new Vector3(-5.5f, 1f, 15.3f), new Vector3(2.0f, 2f, 1.8f));
                var rn = new System.Text.StringBuilder();
                foreach (var r in Object.FindObjectsByType<Renderer>())
                    if (r.enabled && r.bounds.Intersects(area) && r.bounds.min.y < 1.5f) rn.Append($" {r.name}[{r.bounds.min.x:0.00},{r.bounds.min.y:0.00},{r.bounds.min.z:0.00}~{r.bounds.max.x:0.00},{r.bounds.max.y:0.00},{r.bounds.max.z:0.00}]");
                var grid = new System.Text.StringBuilder();
                for (float z = 17.0f; z >= 14.6f; z -= 0.3f)
                {
                    grid.Append($"\n  z{z:0.0} ");
                    for (float x = -6.1f; x <= -2.5f; x += 0.3f)
                        grid.Append(NavMesh.SamplePosition(new Vector3(x, 0.1f, z), out var gh, 0.12f, NavMesh.AllAreas) ? "■" : "·");
                }
                Debug.Log($"[LevelPatch] 사무실 서남쪽 길찾기 격자(x -6.1 → -2.5, 0.3m):{grid}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LevelPatch] 완료: 가림막 {c.transform.position}, 감독관 출발 신호(창고) 대사 {OfficeDepartLines.Length}개");
        }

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

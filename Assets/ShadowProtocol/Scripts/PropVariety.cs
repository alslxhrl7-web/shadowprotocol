using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadowProtocol
{
    /// <summary>
    /// 보이는 것 다듬기(2026-12-21 게임 전체 검사 85점 → 깎인 곳):
    /// ① 홀 상자 더미가 모두 똑같았다 → 자리마다 섞은 더미(Resources/PropVariety) 가운데 하나로 바꾼다(자리로 고르므로 늘 같다).
    /// ② 야드 아스팔트가 거의 검정(그림 평균 55/255)이라 길이 안 보였다 → 그 재질의 사본만 조금 밝힌다(원본 재질 파일은 그대로).
    /// 들킴 판정은 LightZone 구역으로 하므로 바닥 밝기를 바꿔도 게임 규칙은 그대로다. 실행 옵션 -no-variety 로 끈다.
    /// </summary>
    public static class PropVariety
    {
        public static float AsphaltLift = 1.32f; // sRGB 배율(선형 약 1.85배)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-no-variety") >= 0) return;
            SceneManager.sceneLoaded += (s, m) => Apply();
            Apply();
        }

        // 메인 홀 안쪽 공간(ShadowProtocolScenePolish의 HallX0..HallZ1, 높이 0..6.3). 광선이 이 상자를 벗어나는 거리
        static float ExitHall(Vector3 p, Vector3 d)
        {
            Vector3 lo = new Vector3(-16f, -0.05f, -12f), hi = new Vector3(16f, 6.3f, 11.5f);
            float t = 999f;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-5f) continue;
                float e = ((d[i] > 0 ? hi[i] : lo[i]) - p[i]) / d[i];
                if (e >= 0f) t = Mathf.Min(t, e);
            }
            return t;
        }

        static void Apply()
        {
            var set = Resources.Load<PropVarietySet>("PropVariety/BinsSet");
            int bins = 0, floors = 0;
            Material lifted = null;
            // 실행하면 움직이지 않는 물건은 한 덩어리로 묶여(static batching) 모델 이름이 사라진다 → 물체 이름과 재질 이름으로 찾고,
            // 원래 것은 그리기만 끄고 같은 자리에 섞은 더미를 새로 놓는다(충돌체는 원래 것 그대로)
            if (set != null && set.meshes != null && set.meshes.Length > 0)
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (r.name != "Prop_Bins" || !r.enabled || r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("Prop_Bins")) continue;
                    var t = r.transform; var p = t.position;
                    int h = Mathf.Abs(Mathf.RoundToInt(p.x * 7.3f) * 31 + Mathf.RoundToInt(p.z * 5.1f) * 17);
                    var pick = set.meshes[h % set.meshes.Length]; if (pick == null) continue;
                    var go = new GameObject("Prop_Bins_Mixed");
                    go.transform.SetParent(t.parent, false);
                    go.transform.localPosition = t.localPosition; go.transform.localRotation = t.localRotation; go.transform.localScale = t.localScale;
                    go.layer = t.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = pick;
                    var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterials = set.materials;
                    nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows; nr.renderingLayerMask = r.renderingLayerMask;
                    r.enabled = false;
                    bins++;
                }
            // ①-2 2026-12-21 재검사(16번): 선반 화물도 같은 포장이 한 화면에 6~9개 → 자리마다 돌리고 · 색을 섞고 · 몇 칸 비운 선반 가운데 하나로.
            //      카메라가 가리면 흐려지는 기능(CameraFadeable)이 원래 그리기를 잡고 있으니 새 그리기로 옮겨 준다
            int shelves = 0;
            var shelfSet = Resources.Load<PropVarietySet>("PropVariety/ShelfSet");
            if (shelfSet != null && shelfSet.meshes != null && shelfSet.meshes.Length > 0)
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (r.name != "Prop_Shelf" || !r.enabled || r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("Prop_Shelf")) continue;
                    var t = r.transform; var p = t.position;
                    int h = Mathf.Abs(Mathf.RoundToInt(p.x * 3.7f) * 29 + Mathf.RoundToInt(p.z * 4.3f) * 13);
                    var pick = shelfSet.meshes[h % shelfSet.meshes.Length]; if (pick == null) continue;
                    var go = new GameObject("Prop_Shelf_Mixed");
                    go.transform.SetParent(t.parent, false);
                    go.transform.localPosition = t.localPosition; go.transform.localRotation = t.localRotation; go.transform.localScale = t.localScale;
                    go.layer = t.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = pick;
                    var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterials = shelfSet.materials;
                    nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows; nr.renderingLayerMask = r.renderingLayerMask;
                    var fadeable = r.GetComponentInParent<CameraFadeable>();
                    if (fadeable != null && fadeable.slots != null)
                        foreach (var sl in fadeable.slots)
                        {
                            if (sl == null || sl.renderer != r) continue;
                            var fm = sl.fade != null && sl.fade.Length > 0 ? sl.fade[0] : null;
                            sl.renderer = nr; sl.opaque = shelfSet.materials;
                            sl.fade = fm != null ? new[] { fm, fm, fm } : null;
                        }
                    r.enabled = false;
                    shelves++;
                }
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var ms = r.sharedMaterials; bool hit = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null || ms[i].name != "env_asphalt") continue;
                    if (lifted == null)
                    {
                        lifted = new Material(ms[i]) { name = "env_asphalt (밝힘)" };
                        var c = lifted.GetColor("_BaseColor");
                        lifted.SetColor("_BaseColor", new Color(c.r * AsphaltLift, c.g * AsphaltLift, c.b * AsphaltLift, c.a));
                    }
                    ms[i] = lifted; hit = true;
                }
                if (hit) { r.sharedMaterials = ms; floors++; }
            }
            // ③ 2026-12-21 판단 보류 확인: 천창 달빛 줄기(상자 빛, 길이 30m)가 홀 남쪽 벽을 지나 바깥까지 뻗어
            //    벽 밖 안개에 파란 네모로 비쳤다 → 줄기마다 처음 닿는 벽 · 바닥까지만 비추게 길이를 줄인다(사람 · 움직이는 물건은 무시)
            var shaftLog = new System.Text.StringBuilder();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            {
                if (l.type != LightType.Box || l.transform.parent == null || l.transform.parent.name != "MoonShafts") continue;
                var hd = l.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                float w = hd != null ? hd.shapeWidth * 0.5f : 0f, h = hd != null ? hd.shapeHeight * 0.5f : 0f;
                var t = l.transform; float far = 0f; bool atWall = false;
                foreach (var o in new[] { Vector2.zero, new Vector2(-w, -h), new Vector2(w, -h), new Vector2(-w, h), new Vector2(w, h), new Vector2(0, -h), new Vector2(0, h) })
                {
                    var start = t.position + t.right * o.x + t.up * o.y;
                    float d = Mathf.Min(l.range, ExitHall(start, t.forward)); // 홀 공간(벽 안쪽)을 벗어나는 곳에서도 끊는다
                    foreach (var hit in Physics.RaycastAll(start, t.forward, l.range, ~0, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
                    {
                        var c = hit.collider;
                        if (c.attachedRigidbody != null || c is CharacterController || c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null) continue;
                        d = hit.distance; break;
                    }
                    far = Mathf.Max(far, d);
                    var end = start + t.forward * d;
                    if (end.y > 0.3f && (end.z < -11.4f || end.z > 10.9f || Mathf.Abs(end.x) > 15.4f)) atWall = true;
                }
                float old = l.range; l.range = Mathf.Min(old, far + 0.25f);
                // 가운데 줄기가 바닥보다 벽에 먼저 닿으면(남쪽 천창), 벽 바로 안쪽에 붙은 빛줄기의 공기 산란이 멀리서 볼 때
                // 벽 밖으로 번진다(공기 산란은 깊이를 굵은 칸으로 계산) → 그 줄기만 공기 산란을 끈다. 바닥 · 벽을 비추는 빛은 그대로
                // 가운데 줄기가 바닥(높이 0)보다 홀 옆벽에 먼저 닿는지 홀 크기로 계산(보 · 배관에 먼저 맞는 것과 상관없이)
                float toFloor = t.forward.y < -1e-4f ? t.position.y / -t.forward.y : 999f;
                if (ExitHall(t.position, t.forward) < toFloor - 0.5f) atWall = true;
                shaftLog.Append($" z{t.position.z:0.0}:{old:0}→{l.range:0.0}m");
                if (hd != null && atWall) { hd.volumetricDimmer = 0f; shaftLog.Append("(바깥벽에 닿음 → 공기 산란 끔)"); }
            }
            // ④ 2026-12-21 재검사(15번): 철망(가는 철사 격자)의 그림자가 그림자 지도 해상도보다 가늘어 바닥에 톱니 점으로 깨졌다
            //    → 철망 재질을 쓴 그리기는 그림자를 끈다(울타리 기둥 · 틀 · 문짝은 다른 재질이라 그림자 유지)
            int fences = 0; var fenceMats = new System.Collections.Generic.HashSet<string>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                bool inFence = false;
                for (var p = r.transform; p != null && !inFence; p = p.parent) { var n = p.name; inFence = n.IndexOf("Fence", System.StringComparison.OrdinalIgnoreCase) >= 0; }
                if (!inFence) continue;
                bool wire = false;
                foreach (var m in r.sharedMaterials) { if (m == null) continue; fenceMats.Add(m.name); var mn = m.name.ToLowerInvariant(); if (mn.Contains("galv") || mn == "fencemetal" || mn.Contains("chain") || mn.Contains("wire")) wire = true; }
                if (!wire || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) continue;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; fences++;
            }
            // ⑤ 2026-12-21(검사 3차 15번 G02): 바닥 차선 데칼이 컨테이너 밑동까지 덮여 옆면에 흰 세로 토막이 찍혔다
            //    → 바닥 데칼(위에서 아래로 찍는 것) 상자 안에 바닥보다 30cm 넘게 솟은 물건이 있으면 그 데칼은 받는 층을 바닥만으로 줄이는 대신 끈다
            int decals = 0; var decalNames = new System.Collections.Generic.List<string>();
            foreach (var dp in Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.DecalProjector>(FindObjectsSortMode.None))
            {
                if (dp == null || !dp.enabled || dp.GetComponentInParent<BloodFx>() != null) continue;
                if (Vector3.Dot(dp.transform.forward, Vector3.down) < 0.7f) continue; // 바닥에 찍는 것만
                { var dn = dp.name.ToLowerInvariant(); if (!dn.Contains("line") && !dn.Contains("lane") && !dn.Contains("text")) continue; } // 칠 표시만(때 · 기름 · 녹 자국은 물건 밑에 번져도 자연스럽다)
                Vector3 c = dp.transform.TransformPoint(dp.pivot);
                Vector3 half = Vector3.Scale(dp.size * 0.5f, dp.transform.lossyScale);
                var hits = Physics.OverlapBox(c, new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z)), dp.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                foreach (var h in hits)
                {
                    if (h.GetComponentInParent<GuardAI>() != null || h.GetComponentInParent<PlayerController>() != null) continue;
                    var b2 = h.bounds; if (b2.size.x > 30f || b2.size.z > 30f) continue; // 바닥 판
                    if (b2.max.y > c.y + 0.3f && b2.min.y < c.y + 0.3f) { blocked = true; break; }
                }
                if (!blocked) continue;
                dp.enabled = false; decals++; if (decalNames.Count < 8) decalNames.Add(dp.name);
            }
            Debug.Log($"[보이는 것 다듬기] 물건에 걸친 바닥 데칼 끔 {decals}개 ({string.Join("/", decalNames)})");
            Debug.Log($"[보이는 것 다듬기] 상자 더미 {bins}곳 섞음, 선반 {shelves}곳 섞음, 아스팔트 {floors}곳 밝힘, 달빛 줄기 길이{shaftLog}, 철망 그림자 끔 {fences}개 (울타리 재질: {string.Join("/", fenceMats)})");
        }
    }
}

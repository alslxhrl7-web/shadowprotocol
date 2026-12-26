using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.Chapters
{
    /// <summary>
    /// 밤마다 다른 장소(2026-12-16 사용자 "한군데에서 3밤을 보내면 너무 루즈해"):
    ///  첫째 밤 — 부두·야드(야외): 배 옆 북쪽 부두에서 시작, 건물 출입구 셋을 셔터로 닫음, 홀 경비 둘이 야외 순찰
    ///  둘째 밤 — 창고 홀·캣워크·경비실(실내): 홀 하역문 밖에서 시작해 같은 자리로 복귀, 별관 서쪽 문은 닫음
    ///  마지막 밤 — 별관(사무동)→서버실 금고→부두 탈출: 둘째 밤에 본뜬 열쇠로 별관 서쪽 문 앞에서 시작
    /// 경비 나누기(2026-12-23 사용자 "마지막 밤을 기준으로 갈수록 어려워지게, 경비를 고르게 분배"): 지나가는 길을 맡는 경비가 3 → 4 → 5명, 한 명이 거의 다 맡는 밤이 없게.
    /// 밤 고르기·이어 하기로 들어온 판(ChapterRunner.FromMenu)에만 적용한다 — 자동 시험·봇은 지금 데모 그대로.
    /// </summary>
    public static class NightLayout
    {
        public static readonly Vector3 Night1Start = new Vector3(-52f, 0f, 14f);
        // 2026-12-20: 하역문 정면(-19.5, -1)은 홀 통로 경비가 열린 문으로 보고 다가왔다 → 문 북쪽 벽 뒤
        public static readonly Vector3 Night2Start = new Vector3(-18.5f, 0f, 5.6f);
        public static readonly Vector3 Night3Start = new Vector3(-19f, 0f, 12.9f);

        static readonly List<GameObject> spawned = new List<GameObject>();
        /// <summary>복귀 지점을 옮긴 밤이면 그 자리(미니맵용), 아니면 null</summary>
        public static Vector3? ExtractOverride;

        public static void Apply(ChapterId night, bool fromCheckpoint)
        {
            ExtractOverride = null;
            foreach (var g in spawned) if (g != null) Object.Destroy(g);
            spawned.Clear();
            if (quayBound != null) quayBound.enabled = true; // 첫째 밤 현문 사다리 발치에서 나눠 둔 부두 끝 벽을 되돌린다(첫째 밤이면 다시 나눈다)
            switch (night)
            {
                case ChapterId.Night1Yard:
                    Shutter("Shutter_LoadingDoor", new Vector3(-15.35f, 2.2f, -1f), new Vector3(0.25f, 4.4f, 4.3f));
                    Shutter("Shutter_Vent", new Vector3(-15.35f, 0.65f, -7.9f), new Vector3(0.25f, 1.4f, 1.5f));
                    Shutter("Shutter_AnnexWest", new Vector3(-15.35f, 1.25f, 12.9f), new Vector3(0.25f, 2.5f, 2f));
                    // 2026-12-20: 북쪽 끝 10 → 0. 시작 자리 (-52, 14)에서 6.4m라 가끔 시작 5초 만에 들켜 쓰러졌다(시야 11.6). 
                    // 같은 날 걸어서 시험: 문(-46, -4.4) 앞만 맴돌면 피해서 지나갈 틈이 2분 동안 없었다 → 남쪽 오토바이 쪽까지 크게 돌아 문이 비는 때를 만든다
                    // 2026-12-23: 야드 순찰 경비를 출입문 안쪽으로(예전 고리는 기록판 쪽에서 원래 야드 경비와 겹치고 문 앞이 비었다)
                    Reroute("Guard_West", new Vector3(-50f, 0f, -15f), new Vector3(-56.5f, 0f, -8f), new Vector3(-52f, 0f, 0f), new Vector3(-46f, 0f, -2f));
                    Reroute("Guard_Center", new Vector3(-33f, 0f, -1f), new Vector3(-34f, 0f, -10f), new Vector3(-39f, 0f, -10f), new Vector3(-39f, 0f, 6f));
                    Rename("Guard_West", "부두 경비"); Rename("Guard_Center", "야드 순찰 경비"); // 홀 경비 둘이 이 밤엔 밖을 돈다
                    // 2026-12-25 Fable 블라인드 평가 1번 「첫 암살을 반드시 성공하게: 첫째 밤 시작 지점에서 15m 안에 등을 돌리고 서 있는 경비 한 명」:
                    // 닫힌 창고 안에 있던 금고 경비를 현문 사다리 발치 부두에 세운다(시작 자리에서 약 9m, 바다 · 사다리 쪽 남남서를 본다 → 시작 자리에서 다가가면 등 뒤)
                    if (Post("Guard_Vault", Night1Post, Night1PostYaw, 12f)) Rename("Guard_Vault", "부두 초소 경비");
                    // 10번 「높은 곳 덮치기」: 배 옆 현문 사다리를 오를 수 있게(사다리 · 갑판 끝에 충돌체) → 위에서 아래 경비에게 공중 암살
                    Gangway();
                    // 10번 「중간 저장」: 첫째 밤에는 체크포인트 구역이 없어 실패 화면에 「체크포인트에서 재시작」이 안 떴다 → 울타리 출입문 안쪽 · 기록판 앞
                    Checkpoint(11, "야드 출입문", new Vector3(-36.5f, 1.5f, -4.4f), new Vector3(6f, 3f, 6f));
                    Checkpoint(12, "야드 기록판", new Vector3(-29f, 1.5f, -4.5f), new Vector3(6f, 3f, 6f));
                    PierPocket();
                    // 2026-12-25 Fable 2차 버그 「야드 출입문 앞 밝은 공터에 경비 3명이 겹쳐 숨을 곳이 없음」: 문 바깥 두 곳 · 안쪽 한 곳에 짐 더미(1.3m, 앉으면 가려짐). 순찰점과 겹치지 않는 자리
                    foreach (var (p, yaw) in GateCover) Cover("Pier_Tarp", p, yaw);
                    if (!fromCheckpoint) MovePlayer(Night1Start, 180f);
                    break;
                case ChapterId.Night2Hall:
                    Shutter("Shutter_AnnexWest", new Vector3(-15.35f, 1.25f, 12.9f), new Vector3(0.25f, 2.5f, 2f));
                    // 실내 밤: 야드 경비(원래 x=-19 남북 순찰 — 하역문 밖 시작 지점을 그대로 지나감)를 홀 서쪽 통로로
                    // 2026-12-23: 통로 경비 혼자 76%를 맡고 셋은 길과 먼 동쪽에 있었다 → 하역문 안쪽(감독관) · A 구역 선반(통로 경비) · B 구역 선반과 사무동 문 앞(서쪽 경비) · 복도(사무동 감독관)
                    Reroute("Guard_Center", new Vector3(-8.8f, 0f, -7.7f), new Vector3(-8.7f, 0f, -5f), new Vector3(-12.5f, 0f, -1.3f), new Vector3(-11.3f, 0f, -6.5f)); // 마지막 점 = 환기구 쪽 구석(x -12보다 서쪽은 캣워크 경사로 위)
                    Reroute("Guard_West", new Vector3(-1.5f, 0f, 8.5f), new Vector3(-1.5f, 0f, -6f), new Vector3(-5.2f, 0f, -6f), new Vector3(-5.2f, 0f, 9f));
                    OfficeBeat(-7.5f);
                    Reroute("Guard_Yard", new Vector3(-7.7f, 0f, -3f), new Vector3(-7.7f, 0f, 2.4f), new Vector3(-10.4f, 0f, 2.4f), new Vector3(-10.4f, 0f, -2.9f)); // 북쪽 끝 2.4: 더 올리면(3.4도) 선반 A를 북쪽으로 돌아 사무동 문 1.3m 앞을 지나간다
                    Rename("Guard_Yard", "홀 통로 경비");
                    MoveExtraction(Night2Start);
                    if (!fromCheckpoint) MovePlayer(Night2Start, 150f);
                    break;
                case ChapterId.Night3Vault:
                    // 원래 순찰(-19,-17)→(-19,17)→(-31,17)이 사무동 서쪽 문 앞 시작 지점을 지나간다 → 시작 자리에서 먼 출입문 쪽 고리로(2026-12-20: x=-19에서는 북쪽 끝 3이어도 시작 자리까지 9.9m라 시야 12.8m에 들어 가끔 시작하자마자 들켰다)
                    // 2026-12-23: 사무동 감독관 혼자 거의 다 맡고(98%) 돌아가는 길은 비어 있었다 → 홀 · 야드 출입문 · 부두에도 한 명씩
                    // 2026-12-24: 부두는 자리를 안 옮기는 야드 경비가 맡는다 — 홀 동쪽 경비를 두었더니 홀에서 들킨 뒤 캣워크로 불려 가다 울타리에 막혀 서 버리고, 다시 시작하면 부두가 비었다
                    Reroute("Guard_Yard", new Vector3(-46f, 0f, 0f), new Vector3(-54f, 0f, 0f), new Vector3(-54f, 0f, -9f), new Vector3(-46f, 0f, -7f)); Rename("Guard_Yard", "부두 남쪽 경비");
                    if (Reroute("Guard_Vault", new Vector3(-32f, 0f, -10f), new Vector3(-32f, 0f, 0f), new Vector3(-39f, 0f, 3f), new Vector3(-39f, 0f, -10f))) Rename("Guard_Vault", "야드 서쪽 경비"); // 캣워크로 옮긴 판에는 이름도 그대로
                    Reroute("Guard_West", new Vector3(-6.5f, 0f, -3f), new Vector3(-10.4f, 0f, -3f), new Vector3(-10.4f, 0f, 6.5f), new Vector3(-6f, 0f, 6f));
                    Reroute("Guard_Center", new Vector3(6.3f, 0f, 3.5f), new Vector3(10f, 0f, -2f), new Vector3(10f, 0f, -9f), new Vector3(3f, 0f, -9f), new Vector3(3f, 0f, 4f));
                    OfficeBeat(-2f);
                    if (!fromCheckpoint) MovePlayer(Night3Start, 90f);
                    break;
            }
            Debug.Log($"[Chapter] 밤 {(int)night} 장소 적용: 막은 곳 {spawned.Count}");
        }

        // ---------------- 2026-12-25 Fable 블라인드 평가 고치기(첫째 밤) ----------------
        /// <summary>1번: 시작 자리 근처 등 돌린 초소 경비 자리 · 바라보는 방향(도). 현문 사다리(x -60.2 → -61.2, z 3 → 11.5)에서 수평 약 3.2m</summary>
        public static readonly Vector3 Night1Post = new Vector3(-57.5f, 0f, 7.5f);
        public const float Night1PostYaw = 200f;

        /// <summary>한 자리에 서서 좌우로 조금만 둘러보는 초소 경비로 세운다(등이 시작 자리 쪽으로 남게 둘러보는 각은 작게)</summary>
        static bool Post(string guardName, Vector3 at, float yaw, float scan)
        {
            GuardAI g = null;
            foreach (var x in GuardAI.All) if (x != null && x.gameObject.name == guardName) g = x;
            if (g == null || (GuardDirector.Instance != null && GuardDirector.Instance.IsAdapted(g))) return false;
            var holder = new GameObject(guardName + "_NightPost");
            spawned.Add(holder);
            var t = new GameObject("P0").transform;
            t.SetParent(holder.transform, false);
            t.position = OnNav(at);
            t.rotation = Quaternion.Euler(0f, yaw, 0f);
            var agent = g.GetComponent<NavMeshAgent>();
            if (agent != null && agent.isOnNavMesh) agent.Warp(t.position); else g.transform.position = t.position;
            g.transform.rotation = t.rotation;
            g.scanSpeed = 0.35f;
            g.SetPatrolRoute(new[] { t }, true, scan);
            return true;
        }

        /// <summary>10번: 현문 사다리(배경 메시, 충돌체 없음)에 오를 수 있는 판 · 양옆 낮은 난간, 꼭대기 갑판 끝에 설 자리. 경비 길찾기에는 넣지 않는다</summary>
        public static readonly Vector3 GangwayBottom = new Vector3(-60.15f, 0.25f, 3f), GangwayTop = new Vector3(-61.15f, 6.6f, 11.5f);
        static void Gangway()
        {
            var root = new GameObject("Night1_GangwayClimb");
            spawned.Add(root);
            SplitQuayBound(root.transform);
            Vector3 a = GangwayBottom, b = GangwayTop, d = b - a;
            Quaternion rot = Quaternion.LookRotation(d.normalized, Vector3.up);
            Vector3 up = rot * Vector3.up, right = rot * Vector3.right;
            // 판: 윗면이 사다리 윗면(두께 0.08의 위)과 맞게. 아래 끝은 부두 바닥까지 이어 턱이 없게
            Box(root.transform, "Ramp", (a + b) * 0.5f + up * (0.04f - 0.12f), rot, new Vector3(1.0f, 0.24f, d.magnitude + 0.6f));
            foreach (float s in new[] { -1f, 1f })
                Box(root.transform, "RampSide", (a + b) * 0.5f + right * (0.52f * s) + up * 0.45f, rot, new Vector3(0.06f, 0.9f, d.magnitude));
            // 꼭대기: 갑판 끝(배 옆 x -61.6)에서 배 안쪽 3m, 사다리 끝 z 앞뒤 3m — 사람이 서서 내려다볼 자리
            Box(root.transform, "DeckLanding", new Vector3(-63.2f, b.y - 0.15f, b.z), Quaternion.identity, new Vector3(3.6f, 0.3f, 6f));
            // 갑판 바깥쪽 끝 낮은 턱(떨어지는 실수 방지, 0.5m — 공중 암살 궤적은 그 위로 지나간다)
            Box(root.transform, "DeckLip", new Vector3(-61.45f, b.y + 0.25f, b.z - 1.6f), Quaternion.identity, new Vector3(0.1f, 0.5f, 2.8f));
            Box(root.transform, "DeckLip", new Vector3(-61.45f, b.y + 0.25f, b.z + 2.4f), Quaternion.identity, new Vector3(0.1f, 0.5f, 1.2f));
            // 배 갑판에는 충돌체가 없어 발판 밖으로 걸어 나가면 배를 뚫고 물로 떨어졌다(시험 「고침 10 높은 곳」: 꼭대기에서 계속 걸어 y -11) → 발판 북 · 남 · 서쪽 막이
            Box(root.transform, "DeckEdgeN", new Vector3(-63.2f, b.y + 0.6f, b.z + 3.05f), Quaternion.identity, new Vector3(3.8f, 1.2f, 0.1f));
            Box(root.transform, "DeckEdgeS", new Vector3(-63.2f, b.y + 0.6f, b.z - 3.05f), Quaternion.identity, new Vector3(3.8f, 1.2f, 0.1f));
            Box(root.transform, "DeckEdgeW", new Vector3(-65.05f, b.y + 0.6f, b.z), Quaternion.identity, new Vector3(0.1f, 1.2f, 6.2f));
            // 2026-12-25 Fable 2차 6번 「눈에 띄는 오르는 길」: 사다리 양옆 난간 위에 작업등 띠(호박색, 어둠 속에서 길이 읽히게) + 발치 · 꼭대기 작은 등
            foreach (float s in new[] { -1f, 1f })
            {
                var go = new GameObject("GangwayGuideLine"); go.transform.SetParent(root.transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = FixLineMat.Get(); lr.useWorldSpace = true; lr.widthMultiplier = 0.035f; lr.positionCount = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.startColor = lr.endColor = new Color(1f, 0.68f, 0.25f, 0.85f);
                lr.SetPosition(0, a + right * (0.52f * s) + up * 0.92f); lr.SetPosition(1, b + right * (0.52f * s) + up * 0.92f);
            }
            foreach (var (p, name) in new[] { (a + Vector3.up * 1.4f, "GangwayLampLow"), (b + Vector3.up * 1.6f, "GangwayLampTop") })
            {
                var lg = new GameObject(name); lg.transform.SetParent(root.transform, false); lg.transform.position = p;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.7f, 0.35f); l.range = 3.5f; l.shadows = LightShadows.None;
                lg.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                l.lightUnit = UnityEngine.Rendering.LightUnit.Candela; l.intensity = 40f;
            }
        }

        public static readonly (Vector3, float)[] GateCover = { (new Vector3(-44.0f, 0f, -5.8f), 90f), (new Vector3(-43.4f, 0f, 1.2f), 0f), (new Vector3(-36.2f, 0f, -8.0f), 0f) };
        public static int CoverPlaced; // 시험 기록용

        /// <summary>씬의 짐 더미(src)를 복제해 p에 놓는다. 경비 길찾기가 피해 가게 NavMesh를 판다. 원본이 정적 묶음이면(복제하면 묶음 전체가 그려진다) 놓지 않는다</summary>
        static void Cover(string src, Vector3 p, float yaw)
        {
            var s = GameObject.Find(src);
            if (s == null) { Debug.Log($"[NightLayout] 엄폐물 원본 {src} 없음"); return; }
            foreach (var r in s.GetComponentsInChildren<Renderer>()) if (r.isPartOfStaticBatch) { Debug.Log($"[NightLayout] {src}는 정적 묶음 — 복제 안 함"); return; }
            var go = Object.Instantiate(s);
            go.name = src + "_GateCover";
            go.transform.SetPositionAndRotation(new Vector3(p.x, s.transform.position.y, p.z), Quaternion.Euler(0f, yaw, 0f) * s.transform.rotation);
            Bounds b = new Bounds(go.transform.position, Vector3.zero); bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (go.GetComponentInChildren<Collider>() == null) { var bc = go.AddComponent<BoxCollider>(); bc.center = go.transform.InverseTransformPoint(b.center); bc.size = Quaternion.Inverse(go.transform.rotation) * b.size; bc.size = new Vector3(Mathf.Abs(bc.size.x), Mathf.Abs(bc.size.y), Mathf.Abs(bc.size.z)); }
            var holder = new GameObject(go.name + "_Nav");
            holder.transform.position = b.center;
            var obs = holder.AddComponent<NavMeshObstacle>();
            obs.carving = true; obs.shape = NavMeshObstacleShape.Box; obs.size = b.size + new Vector3(0.1f, 0f, 0.1f);
            spawned.Add(go); spawned.Add(holder); CoverPlaced++;
        }

        static void Box(Transform parent, string name, Vector3 center, Quaternion rot, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, rot);
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }

        /// <summary>10번: 첫째 밤 체크포인트 구역(창고 안 세 곳은 이 밤엔 셔터로 닫혀 있다)</summary>
        static void Checkpoint(int index, string label, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Night1_Checkpoint_" + index);
            go.transform.position = center;
            var cz = go.AddComponent<CheckpointZone>();
            cz.index = index; cz.label = label; cz.size = size;
            spawned.Add(go);
        }

        /// <summary>9번 「첫째 밤 시작 지점 왼쪽 앞 컨테이너 사이 막다른 구석은 막거나 길로 연다」(자리는 조사 시험 통행 지도로 정함)</summary>
        static void PierPocket()
        {
            // 조사(2026-12-25 「액션 조사」 통행 지도): 시작 자리(-52,14)에서 남동쪽 앞, 컨테이너 12 · 13(z 2.8~5.6, x -54.3~-48.1) 북쪽 면과
            // 컨테이너 9 · 11(x -48.7~-46.3, z 6~12) 서쪽 면이 0.55m 틈으로 엇갈려 길처럼 보이지만 못 지나가는 꺾인 구석(-49,5.8)이 된다
            // → 길로 연다: 9 · 11 더미를 북쪽으로 0.9m 옮겨 1.35m 통로를 만든다(그 동쪽 컨테이너 10 아래 빈 바닥 → 울타리 옆 길로 이어진다)
            if (pocketOpened) return;
            int moved = 0;
            foreach (var n in new[] { "PierContainer_9", "PierContainer_11" })
            {
                var go = GameObject.Find(n);
                if (go == null) continue;
                go.transform.position += new Vector3(0f, 0f, PocketShift);
                moved++;
            }
            pocketOpened = moved > 0;
            if (moved > 0) Physics.SyncTransforms();
            Debug.Log($"[ShadowProtocol] 첫째 밤 막다른 구석 열기: 컨테이너 {moved}개를 북쪽으로 {PocketShift}m");
        }
        public const float PocketShift = 0.9f;
        static bool pocketOpened;

        /// <summary>
        /// 부두 끝 보이지 않는 벽(Bound_Pier_Quay, x -60.7~-59.9, 높이 3m)이 현문 사다리 아래쪽을 막았다(조사 충돌체 목록).
        /// 사다리 발치(z 1.6~7.6)만 비우고 남북 두 토막으로 나눈다. z 7.6부터는 사다리 위 발 높이가 3m를 넘어 벽 위로 지나간다
        /// </summary>
        static void SplitQuayBound(Transform root)
        {
            var b = GameObject.Find("Bound_Pier_Quay");
            if (b == null) return;
            var bc = b.GetComponent<BoxCollider>();
            if (bc == null || !bc.enabled) return;
            var w = bc.bounds;
            bc.enabled = false;
            quayBound = bc;
            float z0 = GangwayBottom.z - 1.4f, z1 = 7.6f;
            Box(root, "QuayBound_S", new Vector3(w.center.x, w.center.y, (w.min.z + z0) * 0.5f), Quaternion.identity, new Vector3(w.size.x, w.size.y, z0 - w.min.z));
            Box(root, "QuayBound_N", new Vector3(w.center.x, w.center.y, (z1 + w.max.z) * 0.5f), Quaternion.identity, new Vector3(w.size.x, w.size.y, w.max.z - z1));
            // 사다리 발치 바깥(물 쪽)으로 걸어 나가지 않게: 사다리 왼쪽(배 쪽 반대편이 아니라 물 쪽) 낮은 막이
            Box(root, "QuayBound_Foot", new Vector3(-60.95f, 0.6f, GangwayBottom.z - 0.7f), Quaternion.identity, new Vector3(0.3f, 1.2f, 1.6f));
            // 부두 바닥(x ≥ -60)과 사다리 발치(x -60.15) 사이 바닥 없는 틈을 메운다
            Box(root, "QuayFootFloor", new Vector3(-60.4f, -0.15f, GangwayBottom.z - 0.6f), Quaternion.identity, new Vector3(1.0f, 0.3f, 2.0f));
        }
        static BoxCollider quayBound;

        /// <summary>첫째 밤: 창고가 닫혀 있어 적응형 지휘가 맡길 길이 없다</summary>
        public static bool Closed => ChapterRunner.FromMenu && ChapterRunner.Active == ChapterId.Night1Yard;
        /// <summary>적응형 지휘가 옮기지 않는 경비: 야드 경비의 초소(사무동 서쪽 문 앞)는 둘째 · 마지막 밤 시작 자리를 덮치고, 둘째 밤 감독관은 이미 하역문 안쪽을 돈다</summary>
        public static bool Keeps(GuardAI g) => Closed || (ChapterRunner.FromMenu && g != null && (g.gameObject.name == "Guard_Yard" || (g.gameObject.name == "Guard_Center" && ChapterRunner.Active == ChapterId.Night2Hall)));

        /// <summary>복귀 단계 문구(마지막 밤이 아닐 때)</summary>
        public static string ReturnText(ChapterId night) => night == ChapterId.Night2Hall
            ? "복귀: 홀 하역문 밖 시작 지점(녹색 표시)으로"
            : "복귀: 서쪽 부두의 오토바이(녹색 표시)로";

        static Vector3 OnNav(Vector3 p)
        {
            Vector3 q = NavMesh.SamplePosition(p, out var hit, 5f, NavMesh.AllAreas) ? hit.position : p;
            if (Free(q)) return q;
            // 2026-12-17 통과 점검: 길찾기 판이 부두 컨테이너 밑에도 깔려 있어 순찰점 (-47,10)에 선 경비가 컨테이너 속 32cm까지 들어갔다
            // → 몸 캡슐이 벽 · 물건과 겹치면 둘레(0.5~4m, 16방향)에서 빈 자리를 찾는다
            // 2026-12-18 검토: 벽 반대편 자리를 고르지 않게, 먼저 원래 자리에서 허리 높이로 막힘 없이 보이는 곳만(갇힌 물건 안에서 시작한 선은 그 물건 벽에 걸리지 않는다)
            for (int pass = 0; pass < 2; pass++)
                for (float r = 0.5f; r <= 4f; r += 0.5f)
                    for (int k = 0; k < 16; k++)
                    {
                        Vector3 c = q + Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward * r;
                        if (!NavMesh.SamplePosition(c, out var h2, 0.4f, NavMesh.AllAreas) || !Free(h2.position)) continue;
                        if (pass == 0 && Physics.Linecast(q + Vector3.up * 1.0f, h2.position + Vector3.up * 1.0f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        return h2.position;
                    }
            return q;
        }

        static readonly Collider[] freeBuf = new Collider[16];
        static bool Free(Vector3 feet)
        {
            int n = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.5f, 0.35f, freeBuf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = freeBuf[i];
                if (c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                return false;
            }
            return true;
        }

        /// <summary>내려진 셔터: 창고 벽 재질을 빌려 쓰고, 충돌체 + 길찾기 막기(경비도 돌아간다)</summary>
        static void Shutter(string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            var wall = GameObject.Find("Wall_S");
            var wr = wall != null ? wall.GetComponentInChildren<Renderer>() : null;
            var r = go.GetComponent<Renderer>();
            if (wr != null) r.sharedMaterial = wr.sharedMaterial;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", new Color(0.66f, 0.68f, 0.7f, 1f)); // 아연 도금 셔터(밤에도 닫힌 게 읽히게 밝은 쪽)
            r.SetPropertyBlock(mpb);
            var obs = go.AddComponent<NavMeshObstacle>();
            obs.carving = true;
            obs.shape = NavMeshObstacleShape.Box;
            obs.size = Vector3.one;
            // 셔터 가로 골: 얇은 띠 몇 줄(같은 재질, 조금 어둡게)
            int ribs = Mathf.Max(2, Mathf.RoundToInt(size.y / 0.35f));
            var rib = new MaterialPropertyBlock();
            rib.SetColor("_BaseColor", new Color(0.42f, 0.44f, 0.47f, 1f));
            for (int i = 1; i < ribs; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(b.GetComponent<Collider>());
                b.name = "Rib";
                b.transform.SetParent(go.transform, false);
                b.transform.localPosition = new Vector3(0f, -0.5f + i / (float)ribs, 0f);
                b.transform.localScale = new Vector3(1.25f, 0.06f / size.y, 1f);
                var br = b.GetComponent<Renderer>();
                br.sharedMaterial = r.sharedMaterial;
                br.SetPropertyBlock(rib);
            }
            spawned.Add(go);
            // 셔터 위 보안등(바깥 = 서쪽): 닫힌 셔터가 어둠에 묻히지 않게. 그림자 없음
            var lamp = new GameObject(name + "_Lamp");
            lamp.transform.SetParent(go.transform.parent, false);
            lamp.transform.position = center + new Vector3(-1.1f, size.y * 0.5f + 0.5f, 0f);
            lamp.transform.LookAt(center + Vector3.down * size.y * 0.15f);
            var l = lamp.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = 80f; l.innerSpotAngle = 40f; l.range = 7f;
            l.color = new Color(1f, 0.86f, 0.66f);
            l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            l.intensity = 380f;
            var hd = lamp.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = lamp.AddComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = false;
            spawned.Add(lamp);
        }

        /// <summary>자리가 바뀐 경비의 호출 부호도 맞춘다(결과 화면에 「홀 서쪽 경비 (야드 북쪽)」처럼 이름과 장소가 어긋났다). 용역은 그대로</summary>
        static void Rename(string guardName, string sign)
        {
            foreach (var g in GuardAI.All) if (g != null && g.gameObject.name == guardName && !g.callSign.StartsWith("용역")) g.callSign = sign;
        }

        static bool Reroute(string guardName, params Vector3[] pts)
        {
            GuardAI g = null;
            foreach (var x in GuardAI.All) if (x != null && x.gameObject.name == guardName) g = x;
            if (g == null || (GuardDirector.Instance != null && GuardDirector.Instance.IsAdapted(g))) return false; // 적응형 지휘가 자주 쓴 길로 옮긴 경비는 그대로(결과 화면 「경비가 배운 것」)
            pts = pts.Select(OnNav).ToArray();
            int first = SafestStart(g, pts);
            pts = pts.Skip(first).Concat(pts.Take(first)).ToArray();
            var holder = new GameObject(guardName + "_NightRoute");
            spawned.Add(holder);
            var ts = new Transform[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                var t = new GameObject("P" + i).transform;
                t.SetParent(holder.transform, false);
                t.position = pts[i];
                Vector3 dir = pts[(i + 1) % pts.Length] - pts[i]; dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) t.rotation = Quaternion.LookRotation(dir);
                ts[i] = t;
            }
            var agent = g.GetComponent<NavMeshAgent>();
            if (agent != null && agent.isOnNavMesh) agent.Warp(ts[0].position);
            else g.transform.position = ts[0].position;
            Vector3 came = ts[0].position - ts[ts.Length - 1].position; came.y = 0f;
            g.transform.rotation = Quaternion.LookRotation(came); // 방금 그 점에 들어온 것처럼 선다(씬에 놓인 방향 그대로 서 있었다)
            g.SetPatrolRoute(ts, false, 0f);
            return true;
        }

        /// <summary>
        /// 체크포인트에서 다시 시작하면 그 자리를 가장 늦게 보는 순찰점부터 돈다. 2026-12-24: 「가장 가까운 점을 맨 나중에」로는 선반을 되돌아 나오는 경비가 바로 봤고
        /// (둘째 밤 홀에서 저장될 만한 자리의 19%가 서 있으면 3초 안에 발각), 창고에서 저장하면 감독관이 코앞에서 시작했다
        /// </summary>
        public static int SafestStart(GuardAI g, Vector3[] pts) => CheckpointData.Has ? Enumerable.Range(0, pts.Length).OrderByDescending(i => Unseen(g, pts, i)).First() : 0;

        /// <summary>i번째 점에서 출발한 경비가 체크포인트 자리를 처음 볼 때까지 걷는 거리(m)</summary>
        static float Unseen(GuardAI g, Vector3[] pts, int i)
        {
            int n = pts.Length;
            float walked = 0f;
            var path = new NavMeshPath();
            Vector3 you = CheckpointData.Position, face = pts[i] - pts[(i + n - 1) % n];
            bool Sees(Vector3 at, float half)
            {
                Vector3 to = you - at; to.y = 0f;
                return to.magnitude < 2f || (to.magnitude < 12f && Vector3.Angle(face, to) < half && g.HasLineOfSight(at + Vector3.up * 1.6f, you + Vector3.up * 1.2f));
            }
            for (int k = 0; k < n; k++)
            {
                if (Sees(pts[(i + k) % n], 80f)) return walked; // 순찰점에 서면 좌우로 두리번거린다
                NavMesh.CalculatePath(pts[(i + k) % n], pts[(i + k + 1) % n], NavMesh.AllAreas, path);
                var c = path.corners;
                for (int j = 1; j < c.Length; j++)
                    for (Vector3 at = c[j - 1]; (c[j] - at).magnitude > 0.25f; at = Vector3.MoveTowards(at, c[j], 0.5f), walked += 0.5f)
                    {
                        face = c[j] - at;
                        if (Sees(at, 60f)) return walked;
                    }
            }
            return walked;
        }

        /// <summary>사무동 감독관: 창고 점검(10초, 끝나면 「창고 점검 끝」 신호) → 복도 → 다시 창고</summary>
        static void OfficeBeat(float corridorEnd)
        {
            if (!Reroute("Guard_Office", new Vector3(2.7f, 0f, 17f), new Vector3(corridorEnd, 0f, 13.1f))) return;
            foreach (var g in GuardAI.All) if (g != null && g.gameObject.name == "Guard_Office") g.designWaitScale = g.patrolPoints[0].position.z > 15f ? new[] { 3.4f, 1f } : new[] { 1f, 3.4f }; // 창고(z 17)에서 오래
        }

        static void MovePlayer(Vector3 p, float yaw)
        {
            var pl = Object.FindAnyObjectByType<PlayerController>();
            if (pl == null) return;
            var cc = pl.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            pl.transform.SetPositionAndRotation(OnNav(p) + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
            if (cc != null) cc.enabled = true;
            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            if (tpc != null) tpc.SnapBehindPlayer();
        }

        static void MoveExtraction(Vector3 p)
        {
            var ez = Object.FindAnyObjectByType<ExtractionZone>();
            if (ez == null) return;
            Vector3 to = OnNav(p), delta = to - ez.transform.position;
            // 바닥 표시 · 빛이 구역의 자식이 아니면 따로 같이 옮긴다
            if (ez.marker != null && !ez.marker.transform.IsChildOf(ez.transform)) ez.marker.transform.position += delta;
            if (ez.beacon != null && !ez.beacon.transform.IsChildOf(ez.transform)) ez.beacon.transform.position += delta;
            ez.transform.position = to;
            ExtractOverride = to;
        }
    }
}

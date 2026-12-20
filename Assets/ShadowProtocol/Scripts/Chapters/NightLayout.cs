using System.Collections.Generic;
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
            switch (night)
            {
                case ChapterId.Night1Yard:
                    Shutter("Shutter_LoadingDoor", new Vector3(-15.35f, 2.2f, -1f), new Vector3(0.25f, 4.4f, 4.3f));
                    Shutter("Shutter_Vent", new Vector3(-15.35f, 0.65f, -7.9f), new Vector3(0.25f, 1.4f, 1.5f));
                    Shutter("Shutter_AnnexWest", new Vector3(-15.35f, 1.25f, 12.9f), new Vector3(0.25f, 2.5f, 2f));
                    // 2026-12-20: 북쪽 끝 10 → 0. 시작 자리 (-52, 14)에서 6.4m라 가끔 시작 5초 만에 들켜 쓰러졌다(시야 11.6). 
                    // 같은 날 걸어서 시험: 문(-46, -4.4) 앞만 맴돌면 피해서 지나갈 틈이 2분 동안 없었다 → 남쪽 오토바이 쪽까지 크게 돌아 문이 비는 때를 만든다
                    Reroute("Guard_West", new Vector3(-48f, 0f, -14f), new Vector3(-53f, 0f, -14f), new Vector3(-53f, 0f, -2f), new Vector3(-48f, 0f, 0f));
                    Reroute("Guard_Center", new Vector3(-33f, 0f, 8f), new Vector3(-24f, 0f, 10f), new Vector3(-22f, 0f, -12f), new Vector3(-33f, 0f, -12f));
                    Rename("Guard_West", "부두 경비"); Rename("Guard_Center", "야드 순찰 경비"); // 홀 경비 둘이 이 밤엔 밖을 돈다
                    if (!fromCheckpoint) MovePlayer(Night1Start, 180f);
                    break;
                case ChapterId.Night2Hall:
                    Shutter("Shutter_AnnexWest", new Vector3(-15.35f, 1.25f, 12.9f), new Vector3(0.25f, 2.5f, 2f));
                    // 실내 밤: 야드 경비(원래 x=-19 남북 순찰 — 하역문 밖 시작 지점을 그대로 지나감)를 홀 서쪽 통로로
                    Reroute("Guard_Yard", new Vector3(-12f, 0f, 4f), new Vector3(-12f, 0f, -8f), new Vector3(-9f, 0f, -8f), new Vector3(-9f, 0f, 4f)); // 2026-12-20: 북쪽 끝 8 → 4. 사무동 문(-5.3, 9.5) 4m 앞에서 돌아서 지나갈 틈이 거의 없었다
                    Rename("Guard_Yard", "홀 통로 경비");
                    MoveExtraction(Night2Start);
                    if (!fromCheckpoint) MovePlayer(Night2Start, 150f);
                    break;
                case ChapterId.Night3Vault:
                    // 원래 순찰(-19,-17)→(-19,17)→(-31,17)이 사무동 서쪽 문 앞 시작 지점을 지나간다 → 야드 남쪽 고리만(2026-12-20: 북쪽 끝 3 → -4. 3이면 시작 자리까지 9.9m라 시야 12.8m에 들어 가끔 시작하자마자 들켰다)
                    Reroute("Guard_Yard", new Vector3(-19f, 0f, -17f), new Vector3(-19f, 0f, -4f), new Vector3(-31f, 0f, -4f), new Vector3(-28f, 0f, -9f));
                    if (!fromCheckpoint) MovePlayer(Night3Start, 90f);
                    break;
            }
            Debug.Log($"[Chapter] 밤 {(int)night} 장소 적용: 막은 곳 {spawned.Count}");
        }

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

        static void Reroute(string guardName, params Vector3[] pts)
        {
            GuardAI g = null;
            foreach (var x in GuardAI.All) if (x != null && x.gameObject.name == guardName) g = x;
            if (g == null) return;
            var holder = new GameObject(guardName + "_NightRoute");
            spawned.Add(holder);
            var ts = new Transform[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                var t = new GameObject("P" + i).transform;
                t.SetParent(holder.transform, false);
                t.position = OnNav(pts[i]);
                Vector3 nxt = OnNav(pts[(i + 1) % pts.Length]);
                Vector3 dir = nxt - t.position; dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) t.rotation = Quaternion.LookRotation(dir);
                ts[i] = t;
            }
            var agent = g.GetComponent<NavMeshAgent>();
            if (agent != null && agent.isOnNavMesh) agent.Warp(ts[0].position);
            else g.transform.position = ts[0].position;
            g.SetPatrolRoute(ts, false, 0f);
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

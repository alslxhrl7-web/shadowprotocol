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
            GateLeafSolid();
            ScreenGlowTame();
            YardLampTrim(); // 2027-01-01 레벨 디자인 ④
            OfficeCornerFill();
            DoorJambBevels(); // 2026-12-28 1차 실행판 확인 3/40_1 「경비실 문짝 모서리에서 제자리걸음」
            GuardRoomCabinetFill(); // 2026-12-28 같은 확인 3/39~42 서류함 구석
            BoundCaps(); // 2026-12-29 사용자 결정 「맵밖으로 나가지만 않으면」: 3m 경계벽보다 높은 윗면(부두 2단 컨테이너 5.19m 끝 ↔ Bound_Pier_N 0.28m)에서 걸어 떨어지면 벽 위에 내려서 맵 밖으로 나갈 수 있었다
            switch (night)
            {
                case ChapterId.Night1Yard:
                    Shutter("Shutter_LoadingDoor", new Vector3(-15.35f, 2.2f, -1f), new Vector3(0.25f, 4.4f, 4.3f));
                    Shutter("Shutter_Vent", new Vector3(-15.35f, 0.65f, -7.9f), new Vector3(0.25f, 1.4f, 1.5f));
                    Shutter("Shutter_AnnexWest", new Vector3(-15.35f, 1.25f, 12.9f), new Vector3(0.25f, 2.5f, 2f));
                    // 2026-12-20: 북쪽 끝 10 → 0. 시작 자리 (-52, 14)에서 6.4m라 가끔 시작 5초 만에 들켜 쓰러졌다(시야 11.6). 
                    // 같은 날 걸어서 시험: 문(-46, -4.4) 앞만 맴돌면 피해서 지나갈 틈이 2분 동안 없었다 → 남쪽 오토바이 쪽까지 크게 돌아 문이 비는 때를 만든다
                    // 2026-12-23: 야드 순찰 경비를 출입문 안쪽으로(예전 고리는 기록판 쪽에서 원래 야드 경비와 겹치고 문 앞이 비었다)
                    // 2027-01-01 레벨 디자인 ①(Fable 12차 「첫 모퉁이(컨테이너 12 옆 -50.6, 5.8) 30m 안 경비 3~4명」): 북쪽 점 (-52, 0)은 첫 모퉁이에서 5.9m → (-52.5, -5)로 11.2m(울타리 문 앞을 가로지르는 (-46, -2)는 그대로 — 뒤 구간 긴장은 남긴다)
                    Reroute("Guard_West", new Vector3(-50f, 0f, -15f), new Vector3(-56.5f, 0f, -8f), new Vector3(-52.5f, 0f, -5f), new Vector3(-46f, 0f, -2f));
                    // 2026-12-26 Fable 5차 9번 「출입문 안쪽 경비가 목표로 가는 길목 3m 옆에 서 있어 3번 중 3번 걸림」: 첫 대기점 (-33, -1)은 문 → 기록판 길(z -4.4)에서 3.4m → (-32, 2.5)로 6.9m 비킨다(문 앞을 가로지르는 순찰은 그대로)
                    // 2027-01-01 레벨 디자인 ①②: 북쪽 끝 (-39, 6)은 울타리 너머에서 컨테이너 골목(z 3~6)을 정면으로 내려다봤다(12.1m, 「골목 끝에서 이쪽을 봄」) → (-39, -0.5): 골목에서 비키고 울타리 문 안쪽(-37.6, -4.45)은 그대로 지킨다
                    Reroute("Guard_Center", new Vector3(-32f, 0f, 2.5f), new Vector3(-34f, 0f, -10f), new Vector3(-39f, 0f, -10f), new Vector3(-39f, 0f, -0.5f));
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
                    // 2027-01-01 레벨 디자인 ②: 첫 모퉁이 동쪽 컨테이너 골목(컨테이너 12 동쪽 끝 x -48.2 ~ 울타리 x -40.4, 컨테이너 10 남쪽 면 z 6.0 아래)이 밝고 가릴 것이 없었다 → 골목 가운데 낮은 짐 더미 하나(1.3m, 앉으면 가려짐)
                    Cover("Pier_Tarp", AlleyCover, 0f);
                    // 울타리 문 길 잇기(GuardPursuit.EnsureGateLink)는 2026-12-28부터 모든 밤에서 switch 뒤에 부른다
                    if (!fromCheckpoint) MovePlayer(Night1Start, 180f);
                    break;
                case ChapterId.Night2Hall:
                    Shutter("Shutter_AnnexWest", new Vector3(-15.35f, 1.25f, 12.9f), new Vector3(0.25f, 2.5f, 2f));
                    // 실내 밤: 야드 경비(원래 x=-19 남북 순찰 — 하역문 밖 시작 지점을 그대로 지나감)를 홀 서쪽 통로로
                    // 2026-12-23: 통로 경비 혼자 76%를 맡고 셋은 길과 먼 동쪽에 있었다 → 하역문 안쪽(감독관) · A 구역 선반(통로 경비) · B 구역 선반과 사무동 문 앞(서쪽 경비) · 복도(사무동 감독관)
                    // 2027-01-01 레벨 디자인 ⑤⑥ · 재미 개선 5번 「둘째 밤 시작(체크포인트) 6m 안 경비 없음」: 예전 고리 (-12.5, -1.3) · (-11.3, -6.5)는 하역문 안쪽(-15, -1, 체크포인트 「메인 홀」 저장 자리)에서 2.5 · 6.6m였고,
                    // 그림자 규칙을 막 배운 경사로 기둥 옆(-11.1, -6.7)에서 1.2m로 마주쳤다 → 선반(Shelf_Start x -10.5 ~ -9.5) 동쪽 통로(x -8.8 ~ -7.5)만 돈다. 하역문 안쪽에서 가장 가까운 길이 6.2m
                    Reroute("Guard_Center", new Vector3(-8.8f, 0f, -7.7f), new Vector3(-8.7f, 0f, -3.2f), new Vector3(-7.7f, 0f, 1.8f), new Vector3(-7.5f, 0f, -3.2f));
                    Reroute("Guard_West", new Vector3(-1.5f, 0f, 8.5f), new Vector3(-1.5f, 0f, -6f), new Vector3(-5.2f, 0f, -6f), new Vector3(-5.2f, 0f, 9f));
                    OfficeBeat(-7.5f);
                    // 2027-01-01 레벨 디자인 ⑥ 「그림자 규칙을 배우는 첫 구간은 경비 1명만」: 홀 통로 경비(예전 (-7.7 ~ -10.4, -3 ~ 2.4), 하역문 안쪽에서 4.5m)를 뒤 구간 — 사무동 문(-5.3, 11.5)으로 가는 홀 북쪽 — 으로 옮긴다
                    Reroute("Guard_Yard", Night2YardRoute);
                    Rename("Guard_Yard", "홀 북쪽 경비");
                    MoveExtraction(Night2Start);
                    // 2027-01-01 레벨 디자인 ⑤ 「하역문으로 들어서면 정면이 경사로(Ramp_W x -14 ~ -12)와 서쪽 벽(x -15) 사이 1m 틈 — 막다른 곳처럼 보이고 길잡이가 「뒤 사무동 문」으로 바뀜 · 카메라가 들림」:
                    // 틈 남쪽은 데크 밑으로 홀(-11.5, -10.2)과 이어지고 가운데(z -7.9)에 바깥 환기구가 있어 환기구 길로는 남긴다 → 하역문 쪽 입구만 상자 두 개(1.9m, 뛰어넘기 1.25m보다 높음)로 막는다
                    Block("Crate_W2", new Vector3(-14.5f, 0.6f, -3.1f), new Vector3(0.94f, 1.2f, 1.2f));
                    Block("Crate_W2", new Vector3(-14.5f, 1.55f, -3.05f), new Vector3(0.86f, 0.7f, 1.0f));
                    if (!fromCheckpoint) MovePlayer(Night2Start, 155f); // 2027-01-01 ⑤: 하역문 가운데(-15.5, -1) 쪽으로(150 → 155°)
                    break;
                case ChapterId.Night3Vault:
                    // 원래 순찰(-19,-17)→(-19,17)→(-31,17)이 사무동 서쪽 문 앞 시작 지점을 지나간다 → 시작 자리에서 먼 출입문 쪽 고리로(2026-12-20: x=-19에서는 북쪽 끝 3이어도 시작 자리까지 9.9m라 시야 12.8m에 들어 가끔 시작하자마자 들켰다)
                    // 2026-12-23: 사무동 감독관 혼자 거의 다 맡고(98%) 돌아가는 길은 비어 있었다 → 홀 · 야드 출입문 · 부두에도 한 명씩
                    // 2026-12-24: 부두는 자리를 안 옮기는 야드 경비가 맡는다 — 홀 동쪽 경비를 두었더니 홀에서 들킨 뒤 캣워크로 불려 가다 울타리에 막혀 서 버리고, 다시 시작하면 부두가 비었다
                    // 2027-01-01 사용자 결정 「넓혀」(탈출 틈): 동쪽 변 x -46은 울타리 문(-41.8,-2.1)에서 4.2m라 문 앞에서 들켰고, 한 바퀴 31초가 금고 경비 40초와 엇갈려 틈이 28~93초마다 · 안전 출발 0~5.6초였다
                    // → 동쪽 변을 x -51.5로(문에서 9.7m). 순찰 흉내 계산(n3gap/robust.py, 위상 6가지)으로 6초 넘는 틈이 위상과 상관없이 40초마다
                    Reroute("Guard_Yard", new Vector3(-51.5f, 0f, 0f), new Vector3(-54f, 0f, 0f), new Vector3(-54f, 0f, -9f), new Vector3(-51.5f, 0f, -7f)); Rename("Guard_Yard", "부두 남쪽 경비");
                    if (Reroute("Guard_Vault", new Vector3(-32f, 0f, -10f), new Vector3(-32f, 0f, 0f), new Vector3(-39f, 0f, 3f), new Vector3(-39f, 0f, -10f))) Rename("Guard_Vault", "야드 서쪽 경비"); // 캣워크로 옮긴 판에는 이름도 그대로
                    Reroute("Guard_West", new Vector3(-6.5f, 0f, -3f), new Vector3(-10.4f, 0f, -3f), new Vector3(-10.4f, 0f, 6.5f), new Vector3(-6f, 0f, 6f));
                    Reroute("Guard_Center", new Vector3(6.3f, 0f, 3.5f), new Vector3(10f, 0f, -2f), new Vector3(10f, 0f, -9f), new Vector3(3f, 0f, -9f), new Vector3(3f, 0f, 4f));
                    // 2027-01-01 레벨 디자인 ③ 「키패드 앞(4.9, 12.5, 폭 2m 복도 막다른 끝)에서 가만히 있어도 곧 들킴」: 복도 끝 -2는 키패드에서 6.9m라 창고에서 나와 돌아설 때마다 키패드가 시야(9m) 안이었다
                    // → 복도 끝을 -6으로(키패드에서 10.9m): 창고에서 나오면 등을 키패드로 두고 서쪽으로 가고, 돌아설 때는 시야 밖에서 돌아선다(창고 점검 시간은 그대로)
                    OfficeBeat(Night3OfficeCorridorEnd, 4.4f);
                    SignLamp(); // 같은 ③: 키패드 문 위 「관계자 외 출입 금지」 표지에 약한 조명
                    // (OfficeBeat 창고 시간 4.4) 2026-12-30 셋째 밤 봇 2/4 「옆문 키패드에서 감독관에게 들킴」: 창고 점검 10초 안에 사무실 → 키패드 8.4 m + 네 자리 입력이라 오타 한 번이면 숨을 곳 없이 정면으로 보였다 → 약 13초
                    if (!fromCheckpoint) MovePlayer(Night3Start, 90f);
                    break;
            }
            // 2026-12-27 10차 「경비 추격」: 문에서 경비 길이 끊겨 쫓던 경비가 문 앞에서 멈췄다 → 문 양쪽 길을 재고 끊겼으면 잇는다(로그 「울타리 문 길 검사」)
            // 2026-12-28 Fable 10차 블라인드 335_1 「셋째 밤 마지막 경비가 8m 옆 출입문을 두고 울타리 너머에서 총만 쏨」: 첫째 밤 기록에 「끊김(PathPartial) → 이음」 —
            // 구운 길 자체가 문 통로에서 끊겨 있는데 잇기는 첫째 밤에만 했다 → 모든 밤에서 잇는다(문짝 길 막기 GateLeafSolid도 매 밤 적용된다)
            GuardPursuit.EnsureGateLink();
            Debug.Log($"[Chapter] 밤 {(int)night} 장소 적용: 막은 곳 {spawned.Count}");
        }

        // ---------------- 2026-12-25 Fable 블라인드 평가 고치기(첫째 밤) ----------------
        /// <summary>1번: 시작 자리 근처 등 돌린 초소 경비 자리 · 바라보는 방향(도). 현문 사다리(x -60.2 → -61.2, z 3 → 11.5)에서 수평 약 3.2m</summary>
        // 2026-12-28 A묶음 6번 (22_1 · 23_1 「연습이 끝나자마자 진짜 경비 앞」): (-57.5, 7.5)는 출발 자리 (-52, 14)에서 8.5m라 달리기 소음(10m)에 바로 들렸다
        // → (-58.3, 4.5): 출발에서 11.4m(소음 밖), 사다리 발치(-60.15, 3)에서 2.4m(공중 암살 동선 그대로)
        public static readonly Vector3 Night1Post = new Vector3(-58.3f, 0f, 4.5f);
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
            // 2026-12-27 Fable 9차 1번 「부두 서쪽 끝 추락」(본판/밤1/20·21·24): 사다리 발치를 비운 틈(z 3.1~7.6)에는 판 밑에 바닥도 벽도 없어
            // (-60.2, 0, 6.3)에서 서쪽으로 걸으면 판 밑을 지나 바다로 끝없이 떨어졌다 → 안벽 끝(x -60.7~-59.9)에 판 밑면보다 6cm 낮은 계단식 벽(0.5m 토막)
            {
                Vector3 p0 = a + up * -0.2f; // 판 밑면이 지나는 점(판 두께 0.24, 중심이 윗면 아래 0.08)
                float Under(float x, float z) => p0.y - (up.x * (x - p0.x) + up.z * (z - p0.z)) / up.y;
                // 같은 날 사람플레이 재시험: 안벽 끝 폭(x -60.7~)만 막았더니 판 아래 끝(-60.4, 3.8)에서 발치 바닥(z 3.4까지)과 첫 토막(z 3.6부터) 사이,
                // 판 서쪽 반 밑으로 판 밑면에 눌려 미끄러져 떨어졌다 → 판 폭 전체(서쪽 가장자리 + 0.15)부터 안벽(x -59.9)까지, z 2.6~7.6을 끊김 없이 채운다
                for (float z = 2.6f; z < 7.6f - 0.01f; z += 0.5f)
                {
                    float z1 = Mathf.Min(z + 0.5f, 7.6f);
                    float cx = Mathf.Lerp(a.x, b.x, Mathf.InverseLerp(a.z, b.z, z)), cx1 = Mathf.Lerp(a.x, b.x, Mathf.InverseLerp(a.z, b.z, z1));
                    float xw = Mathf.Min(cx, cx1) - 0.65f, xe = -59.9f;
                    // 그 토막에서 밑면이 가장 낮은 높이(네 모서리 중 최소)
                    float under = Mathf.Min(Mathf.Min(Under(xw, z), Under(xe, z)), Mathf.Min(Under(xw, z1), Under(xe, z1)));
                    float top = Mathf.Max(under - 0.06f, 0f);
                    Box(root.transform, "QuayUnderRamp", new Vector3((xw + xe) * 0.5f, (top - 1f) * 0.5f, (z + z1) * 0.5f), Quaternion.identity, new Vector3(xe - xw, top + 1f, z1 - z));
                }
                // 같은 날 재시험(위치 기록): 발치 바닥 → 판 아래 끝 턱(y 0.2)에 올라 서쪽으로 미끄러지며 서쪽 난간 밑 · 발치 막이(z 3.1까지) 끝 사이로 빠져
                // (-61.44, 3.43)에서 바다로 떨어졌다 → 판 서쪽 가장자리 바깥에 바닥 아래부터 판 위 1.3m까지 두께 0.4m 막이를 끊김 없이(z 2.6~7.6)
                for (float z = 2.6f; z < 7.6f - 0.01f; z += 0.5f)
                {
                    float z1 = Mathf.Min(z + 0.5f, 7.6f);
                    float edge = Mathf.Min(Mathf.Lerp(a.x, b.x, Mathf.InverseLerp(a.z, b.z, z)), Mathf.Lerp(a.x, b.x, Mathf.InverseLerp(a.z, b.z, z1))) - 0.52f;
                    float wTop = Mathf.Max(Under(edge, z1) + 0.3f, 0f) + 1.3f;
                    Box(root.transform, "QuayRampWestGuard", new Vector3(edge - 0.22f, (wTop - 1f) * 0.5f, (z + z1) * 0.5f), Quaternion.identity, new Vector3(0.4f, wTop + 1f, z1 - z));
                }
            }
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

        // ---------------- 2027-01-01 레벨 디자인 6곳(Fable 12차 고침 확인 「레벨 디자인」 표) ----------------
        /// <summary>②: 첫째 밤 컨테이너 골목 가운데 짐 더미 자리. 울타리 너머 야드(-39, 5)에서 골목 서쪽(-47, 4.2)을 보는 선이 이 더미(앉은 키 아래)를 지난다</summary>
        public static readonly Vector3 AlleyCover = new Vector3(-45.5f, 0f, 4.3f);
        /// <summary>⑥: 둘째 밤 홀 북쪽 경비(Guard_Yard) 고리 — 선반 A(x -9.5 ~ -8.5, z -2 ~ 6) 북쪽에서 사무동 문(-5.3, 11.5)으로 가는 길목. 하역문 안쪽(-15, -1)에서 가장 가까운 점 10.2m</summary>
        public static readonly Vector3[] Night2YardRoute = { new Vector3(-13f, 0f, 9f), new Vector3(-9.8f, 0f, 9.5f), new Vector3(-9.8f, 0f, 7f) };
        /// <summary>③: 셋째 밤 사무동 감독관 복도 끝 x(예전 -2)</summary>
        public const float Night3OfficeCorridorEnd = -6f;
        public static int BlocksPlaced; // 시험 기록용

        /// <summary>⑤: 씬의 상자(src, 축 정렬)를 복제해 크기 size(m)로 늘리고 줄여 가운데가 center에 오게 놓는다. 경비 길찾기에도 판다. 원본이 정적 묶음이면 놓지 않는다</summary>
        static void Block(string src, Vector3 center, Vector3 size)
        {
            var s = GameObject.Find(src);
            if (s == null) { Debug.Log($"[NightLayout] 막이 원본 {src} 없음"); return; }
            var rs = s.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            foreach (var r in rs) if (r.isPartOfStaticBatch) { Debug.Log($"[NightLayout] {src}는 정적 묶음 — 복제 안 함"); return; }
            Bounds sb = rs[0].bounds; foreach (var r in rs) sb.Encapsulate(r.bounds);
            var go = Object.Instantiate(s);
            go.name = src + "_NightBlock";
            go.transform.rotation = s.transform.rotation;
            Vector3 k = new Vector3(size.x / Mathf.Max(sb.size.x, 0.01f), size.y / Mathf.Max(sb.size.y, 0.01f), size.z / Mathf.Max(sb.size.z, 0.01f));
            go.transform.localScale = Vector3.Scale(s.transform.lossyScale, k);
            go.transform.position = s.transform.position;
            Physics.SyncTransforms();
            Bounds b = new Bounds(go.transform.position, Vector3.zero); bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            go.transform.position += center - b.center;
            if (go.GetComponentInChildren<Collider>() == null) { var bc = go.AddComponent<BoxCollider>(); bc.center = go.transform.InverseTransformPoint(center); bc.size = new Vector3(size.x / go.transform.lossyScale.x, size.y / go.transform.lossyScale.y, size.z / go.transform.lossyScale.z); }
            var holder = new GameObject(go.name + "_Nav");
            holder.transform.position = new Vector3(center.x, center.y, center.z);
            var obs = holder.AddComponent<NavMeshObstacle>();
            obs.carving = true; obs.shape = NavMeshObstacleShape.Box; obs.size = size + new Vector3(0.1f, 0f, 0.1f);
            spawned.Add(go); spawned.Add(holder); BlocksPlaced++;
            Physics.SyncTransforms();
        }

        /// <summary>
        /// ④(Fable 12차 n3_3 「사무동 서쪽 문 앞 마당: 바닥이 밝고 그림자도 뚜렷한데 화면에는 노출 어두움」): 바닥을 밝히는 것은 창문이 아니라 야드 가로등(StreetLamps/Lamp, (-17, 5.7, 18.2), 707cd, 퍼짐 100°)이었다.
        /// 빛 원이 바닥에서 반지름 약 6.8m(5.7 · tan 50°, z 11.4까지)인데 노출 구역 LightZone_YardLamp는 9 × 9m(z 15.1부터)라 보이는 빛과 판정이 어긋났다.
        /// 구역을 넓히면 셋째 밤 시작 자리(-19, 12.9, 가로등에서 5.7m)가 밝아지므로 → 가로등 퍼짐을 80°(반지름 4.8m)로 줄여 빛 원을 구역에 맞춘다. 주인공 그림자는 달빛(방향광)이라 어디서나 생긴다
        /// </summary>
        public const float YardLampSpot = 80f;
        static void YardLampTrim()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type != LightType.Spot || l.transform.parent == null || l.transform.parent.parent == null || l.transform.parent.parent.name != "StreetLamps") continue;
                Vector3 p = l.transform.position;
                if (Mathf.Abs(p.x + 17f) > 1f || Mathf.Abs(p.z - 18.2f) > 1f) continue;
                if (l.spotAngle > YardLampSpot) { l.spotAngle = YardLampSpot; l.innerSpotAngle = Mathf.Min(l.innerSpotAngle, YardLampSpot - 30f); }
            }
        }

        /// <summary>③: 셋째 밤 키패드 문(SecurityDoor_Side, 문 면 x 5.44) 위 「관계자 외 출입 금지」 표지를 비추는 약한 작업등(그림자 없음, 안개에 빛줄기 없음). 경비 탐지(LightZone)는 바꾸지 않는다</summary>
        public const float SignLampCandela = 30f;
        static void SignLamp()
        {
            var door = GameObject.Find("SecurityDoor_Side");
            if (door == null) return;
            Vector3 sign = new Vector3(5.44f, 2.0f, door.transform.position.z);
            var lg = new GameObject("Night3_SignLamp");
            lg.transform.position = new Vector3(4.55f, 2.6f, sign.z);
            lg.transform.LookAt(sign);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Spot; l.spotAngle = 60f; l.innerSpotAngle = 30f; l.range = 2.6f;
            l.color = new Color(1f, 0.88f, 0.7f); l.shadows = LightShadows.None;
            var hd = lg.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = lg.AddComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = false;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela; l.intensity = SignLampCandela;
            spawned.Add(lg);
        }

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

        /// <summary>선 원기둥(캡슐) 충돌체: 바닥 자리 (x, z), 반지름 r, 윗끝 top m. 아래 반구는 바닥 아래로 묻어 바닥 ~ top-r까지 온 반지름</summary>
        static void Capsule(Transform parent, string name, float x, float z, float r, float top)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, 0f, z);
            var cc = go.AddComponent<CapsuleCollider>();
            cc.direction = 1; cc.radius = r;
            cc.height = top + r;              // 아래 끝 -r(바닥 아래) ~ 위 끝 top
            cc.center = new Vector3(0f, (top - r) * 0.5f, 0f);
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

        /// <summary>2026-12-27 Fable 9차 8번(완주판 밤3/184_1) 「서버실에서 주인공이 하얗게 날아감」: 서버실 벽 화면(ArgosScreen)의 번짐 점광원이
        /// 1300cd · 화면 앞 0.6m · 키 1.75m라, 그 앞을 지나는 주인공 머리에 0.5m 안에서 수천 lux가 떨어졌다(같은 방 천장등은 260) → 벽 · 바닥에 조금 번지는 정도로</summary>
        public const float ScreenGlowCandela = 25f;
        /// <summary>
        /// 2026-12-27 1차 실행판 확인 3/32_2 「셋째 밤 사무실 (-6.4~-4.7, 15.0) 구석에서 걸으면 갇힘」: 칸막이 Partition_Room_1(x -7.25~-6.75) · 복도 칸막이 Partition_Corr_2(z 14.0~14.5) ·
        /// 사무실 상자 Crate_OfficeCover(x -6.2~-5.3, z 15.35~16.25) 사이에 몸(반지름 0.35)이 들어가면 나갈 틈이 동쪽 약 5cm · 북쪽 0.55m뿐이라 걸음으로는 못 나왔다(달리면 관성으로 빠짐)
        /// → 그 구석(칸막이 동쪽 면 ~ 상자 서쪽 면, 복도 칸막이 북쪽 면 ~ 상자 남쪽 면)을 보이지 않는 상자로 메운다. 상자가 다른 자리로 옮겨졌으면 놓지 않는다
        /// </summary>
        static void OfficeCornerFill()
        {
            var crate = GameObject.Find("Crate_OfficeCover");
            var c = crate != null ? crate.GetComponentInChildren<Collider>() : null;
            if (c == null) return;
            Bounds cb = c.bounds;
            const float wallE = -6.75f, corrN = 14.5f;
            float gapX = cb.min.x - wallE, gapZ = cb.min.z - corrN;
            if (gapX <= 0.05f || gapX > 1.0f || gapZ <= 0.05f || gapZ > 1.2f) return; // 상자가 옮겨졌거나 틈이 몸보다 넓음(갇히지 않음)
            var root = new GameObject("Night_OfficeCornerFill");
            spawned.Add(root);
            Box(root.transform, "OfficeCornerFill", new Vector3((wallE + cb.min.x) * 0.5f, 1.25f, (corrN + cb.min.z) * 0.5f), Quaternion.identity, new Vector3(gapX - 0.02f, 2.5f, gapZ - 0.02f));
        }

        // ---------------- 2026-12-28 1차 실행판 확인 3/40_1 「경비실 문짝 모서리에서 제자리걸음」 고침(감독 세션 방법 A) ----------------
        /// <summary>
        /// 원인(진단 2026-12-28, 1차 3/40_2 · 42_2): 칸막이 문(폭 1.8m)을 지나려면 몸(반지름 0.35) 중심이 가운데 1.1m 안에 있어야 하는데,
        /// 문설주 모서리(벽 끝)보다 바깥에서 문 쪽으로 누르면 모서리가 몸을 벽 쪽(문 반대쪽)으로 밀어 제자리걸음을 했다((-10.2, 14.9)에서 남쪽을 눌러 동쪽으로 미끄러짐).
        /// → 칸막이 문 3곳(경비실 · 사무실 · 창고) 양쪽 문설주의 방 쪽 · 복도 쪽에 보이지 않는 마름모(정사각 상자를 45° 돌려 반을 벽에 묻음)를 세운다.
        ///   문 쪽 비스듬한 면이 몸을 문 안으로 미끄러뜨리고, 벽을 따라 걸어오면 반대쪽 비스듬한 면을 타고 넘어가 쐐기 틈이 생기지 않는다(얇은 판 한 장이면 판과 벽 사이에 끼었다).
        /// 높이 1.3m: 뛰어넘기 최대 1.25m(ParkourController.maxVaultHeight)보다 높아 저절로 넘지 않고, 발 IK(CharacterProceduralPose.GroundY) · 끌기 바닥 검사(PlayerTools.UpdateDrag)가
        /// 발 위 0.6m(막이 안)에서 쏘므로 윗면을 바닥으로 잡지 않는다. 카메라는 CameraFadeable(cameraPassThrough)로 통과. 경비 길찾기(NavMesh)는 2026-12-29부터 막이 자리를 판다(아래 DoorJambBevels).
        /// 이름은 Bound_로 시작하지 않는다(GuardAI.SeeThrough가 철망으로 보아 시야를 절반으로 줄인다)
        /// </summary>
        public const float JambBevelHeight = 1.3f, JambBevelRoom = 0.75f, JambBevelCorridor = 0.6f;
        /// <summary>2026-12-28 A묶음 5번 (212 · 216 · 247 · 272 「막이 꼭짓점 · 면에 걸림」): 45° 마름모는 방 쪽 0.53 · 복도 쪽 0.42m 튀어나와 꼭짓점에 걸렸고,
        /// 문 모서리에서 dx 벽 쪽인 몸을 문으로 밀려면 h ≥ dx + 0.247이어야 해 dx 0.28 안만 잡았다(1차 (-10.2, 14.9)는 dx 0.2).
        /// → 벽 면에 반쯤 묻은 선 원기둥(중심 = 문 모서리에서 벽 쪽으로 r): dx < r이면 늘 문 쪽으로 밀고, 튀어나옴은 r(방 0.35 · 복도 0.30). 윗끝은 예전과 같은 1.3m(경비 눈높이 아래, 뛰어넘기 최대 1.25보다 높음)</summary>
        public const float JambRoundRoom = 0.35f, JambRoundCorridor = 0.30f;
        static readonly (float a, float b)[] PartitionDoors = { (-12.2f, -10.4f), (-4.2f, -2.4f), (1.8f, 3.6f) }; // 경비실 · 사무실 · 창고(ShadowProtocolLevelLayout 칸막이, z 14.0~14.5)
        public static int JambBevelsPlaced; // 시험 기록용

        static void DoorJambBevels()
        {
            var root = new GameObject("Night_DoorJambBevels");
            spawned.Add(root);
            var fade = root.AddComponent<CameraFadeable>();
            fade.slots = new CameraFadeable.Slot[0]; // 렌더러 없음(LateUpdate가 slots를 돈다)
            fade.cameraPassThrough = true;
            JambBevelsPlaced = 0;
            foreach (var (a, b) in PartitionDoors)
                foreach (int jamb in new[] { -1, 1 })     // -1 서쪽 문설주(벽은 x < a), +1 동쪽 문설주(벽은 x > b)
                    foreach (int side in new[] { 1, -1 }) // +1 방 쪽 면(z 14.5), -1 복도 쪽 면(z 14.0)
                    {
                        float x = jamb < 0 ? a : b, z = 14.25f + side * 0.25f;
                        // 복도(폭 2m)는 0.6(튀어나옴 0.42 → z 13.2로 걷는 몸에 안 닿음). 사무실 서쪽 방 쪽은 0.75면 사무실 상자(Crate_OfficeCover) 모서리와 0.63m(몸보다 좁음) 틈이 생겨 0.6
                        float r = side < 0 || (a == -4.2f && jamb < 0) ? JambRoundCorridor : JambRoundRoom;
                        // 벽 끝이 그 자리에 있고 문 쪽이 비어 있을 때만(배치가 바뀌었으면 놓지 않는다)
                        if (!SolidAt(new Vector3(x + jamb * 0.1f, 1f, 14.25f)) || SolidAt(new Vector3(x - jamb * 0.1f, 1f, 14.25f))) { Debug.Log($"[NightLayout] 문설주 막이 건너뜀 ({x}, {z})"); continue; }
                        Capsule(root.transform, "JambRound", x + jamb * r, z, r, JambBevelHeight);
                        // 2026-12-29 사흘 밤 시험 통과 점검 「Guard_Office ↔ JambRound 85틱, 최대 8.9cm」: 막이를 길찾기에 넣지 않아 창고 문 → 복도로 꺾는 경비가
                        // 벽 모서리만 피해 돌고 0.30m 튀어나온 막이에 몸이 박혔다 → 막이 자리를 NavMesh에서 판다(문 안쪽으로는 벽 모서리를 판 범위보다 더 들어가지 않는다)
                        var nob = root.transform.GetChild(root.transform.childCount - 1).gameObject.AddComponent<NavMeshObstacle>();
                        nob.shape = NavMeshObstacleShape.Capsule; nob.radius = r; nob.height = JambBevelHeight; nob.center = new Vector3(0f, JambBevelHeight * 0.5f, 0f);
                        nob.carving = true; nob.carveOnlyStationary = true;
                        JambBevelsPlaced++;
                    }
            Physics.SyncTransforms();
            Debug.Log($"[NightLayout] 문설주 둥근 막이 {JambBevelsPlaced}개 (방 쪽 반지름 {JambRoundRoom}, 복도 쪽 {JambRoundCorridor}, 높이 {JambBevelHeight} m)");
        }

        /// <summary>
        /// 같은 날 1차 3/39~42: 경비실 서류함(FilingCabinet, 남동 구석) 남쪽 면과 복도 칸막이 방 쪽 면(z 14.5) 사이 틈(0.56m)이 몸(0.7m)보다 좁은 막다른 구석이라
        /// (-8.1, 14.9)에서 동쪽으로 누르면 서류함 모서리에 걸려 섰다 → 서류함 서쪽 면에 맞춰 서류함 높이(1.32m, 뛰어넘기 최대보다 높음)로 메운다. 서류함이 옮겨졌으면 놓지 않는다
        /// </summary>
        static void GuardRoomCabinetFill()
        {
            var cab = GameObject.Find("ScenePolish/Interior/Props/GuardRoom/FilingCabinet");
            var c = cab != null ? cab.GetComponentInChildren<Collider>() : null;
            if (c == null) return;
            Bounds cb = c.bounds;
            const float roomE = -7.25f, corrN = 14.5f; // Partition_Room_1 서쪽 면, Partition_Corr_2 방 쪽 면
            float gapZ = cb.min.z - corrN, gapE = roomE - cb.max.x;
            if (gapZ <= 0.05f || gapZ >= 0.7f || gapE < -0.01f || gapE > 0.1f || cb.max.y < 1.26f) return; // 옮겨졌거나 틈이 몸보다 넓음 · 낮아서 메우면 뛰어넘기에 걸림
            var root = new GameObject("Night_GuardRoomCabinetFill");
            spawned.Add(root);
            var fade = root.AddComponent<CameraFadeable>();
            fade.slots = new CameraFadeable.Slot[0];
            fade.cameraPassThrough = true;
            float w = roomE - 0.01f - cb.min.x, d = gapZ - 0.02f, top = cb.max.y;
            Box(root.transform, "CabinetCornerFill", new Vector3(cb.min.x + w * 0.5f, top * 0.5f, corrN + 0.01f + d * 0.5f), Quaternion.identity, new Vector3(w, top, d));
            Physics.SyncTransforms();
        }

        static readonly Collider[] solidBuf = new Collider[8];
        /// <summary>그 점에 인물이 아닌 단단한 충돌체가 있나</summary>
        static bool SolidAt(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, 0.05f, solidBuf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (solidBuf[i].GetComponentInParent<GuardAI>() == null && solidBuf[i].GetComponentInParent<PlayerController>() == null) return true;
            return false;
        }

        static void ScreenGlowTame()
        {
            var g = GameObject.Find("ArgosScreen/ScreenGlow");
            var l = g != null ? g.GetComponent<Light>() : null;
            if (l == null) return;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            l.intensity = Mathf.Min(l.intensity, ScreenGlowCandela);
        }

        /// <summary>2026-12-27 Fable 9차 8번 「문짝 옆 (-41.4, -2.8) 걸림」(밤1_다시/29~30): 야드 출입문의 열어 둔 철문 문짝(GateLeaf, 경첩 (-40.4, -2.97)에서 서쪽으로 2.8m)에
        /// 충돌체가 없어 주인공이 문짝을 뚫고 들어간 뒤, 문 북쪽의 보이지 않는 경계벽(Bound_W_N, z -2.91부터) 모서리에 걸려 섰다 → 문짝을 단단하게(보이는 대로 막는다).
        /// 경비 길찾기에도 장애물로 판다(문 통로 z -5.83 ~ -3.08은 그대로 열림)</summary>
        static void GateLeafSolid()
        {
            var leaf = GameObject.Find("ScenePolish/Pier/Gate/GateLeaf");
            if (leaf == null || leaf.GetComponent<BoxCollider>() != null) return;
            var rs = leaf.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            // 문짝 자체 좌표로 막대들의 범위를 잰다(문짝은 y축으로만 돌아 있다)
            var inv = leaf.transform.worldToLocalMatrix;
            Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
            foreach (var r in rs)
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = inv.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c);
                }
            }
            float len = mx.x - mn.x;
            var box = leaf.AddComponent<BoxCollider>();
            box.center = new Vector3((mn.x + mx.x) * 0.5f, 1.1f, 0f);
            box.size = new Vector3(len, 2.2f, 0.12f);
            var ob = leaf.AddComponent<NavMeshObstacle>();
            ob.shape = NavMeshObstacleShape.Box;
            ob.center = box.center;
            ob.size = new Vector3(len, 2.2f, 0.3f);
            ob.carving = true;
            Physics.SyncTransforms();
        }

        /// <summary>9번 「첫째 밤 시작 지점 왼쪽 앞 컨테이너 사이 막다른 구석은 막거나 길로 연다」(자리는 조사 시험 통행 지도로 정함)</summary>
        static void PierPocket()
        {
            // 조사(2026-12-25 「액션 조사」 통행 지도): 시작 자리(-52,14)에서 남동쪽 앞, 컨테이너 12 · 13(z 2.8~5.6, x -54.3~-48.1) 북쪽 면과
            // 컨테이너 9 · 11(x -48.7~-46.3, z 6~12) 서쪽 면이 0.55m 틈으로 엇갈려 길처럼 보이지만 못 지나가는 꺾인 구석(-49,5.8)이 된다
            // → 길로 연다: 9 · 11 더미를 북쪽으로 0.9m 옮겨 1.35m 통로를 만든다(그 동쪽 컨테이너 10 아래 빈 바닥 → 울타리 옆 길로 이어진다)
            // 2026-12-27 Fable 9차 8번 「컨테이너 틈 (-49.0, 5.8) 걸림」(밤1_다시/17~21): 예전엔 static bool로 「한 번 열었음」을 기억해,
            // 밤을 다시 시작하면(장면을 새로 불러와 컨테이너가 원래 자리로 돌아와도) 두 번째 판부터 열지 않아 틈이 0.55m로 남았다 → 옮긴 물체(장면마다 새 물체)로 기억한다
            int moved = 0;
            pocketMoved.RemoveWhere(o => o == null); // 지난 판 장면의 (부서진) 컨테이너
            foreach (var n in new[] { "PierContainer_9", "PierContainer_11" })
            {
                var go = GameObject.Find(n);
                if (go == null || !pocketMoved.Add(go)) continue;
                go.transform.position += new Vector3(0f, 0f, PocketShift);
                moved++;
            }
            // 2026-12-27 1차 실행판 확인 1/2 「컨테이너 틈 동쪽 입구 (-47.8, 5.4)에서 서쪽으로 못 들어감(z 5.8이면 됨)」: 틈 남쪽 벽인 컨테이너 12의 동쪽 끝면
            // (x -48.17, z 2.98~5.42)이 틈(z 5.42~6.87) 바로 옆에서 정면으로 막아, 틈보다 몇 cm 남쪽을 겨누면 끝면에 붙어 제자리걸음을 했다
            // → 끝면 북동 모서리에서 동남쪽으로 45° 비스듬한 보이지 않는 막이(1m): 그 높이로 서쪽을 누르면 막이를 따라 틈으로 미끄러져 들어간다
            var c12 = GameObject.Find("PierContainer_12");
            var c12c = c12 != null ? c12.GetComponent<BoxCollider>() : null;
            if (c12c != null)
            {
                var b = c12c.bounds;
                var root = new GameObject("Night1_PierGapFunnel");
                spawned.Add(root);
                Vector3 a = new Vector3(b.max.x + 0.02f, 0f, b.max.z + 0.03f), e = new Vector3(b.max.x + 0.72f, 0f, b.max.z - 0.67f);
                Vector3 dir = e - a;
                Box(root.transform, "GapFunnel", (a + e) * 0.5f + Vector3.up * 1.3f, Quaternion.LookRotation(dir.normalized, Vector3.up), new Vector3(0.1f, 2.6f, dir.magnitude));
                Physics.SyncTransforms();
            }
            Debug.Log($"[ShadowProtocol] 첫째 밤 막다른 구석 열기: 컨테이너 {moved}개를 북쪽으로 {PocketShift}m");
        }
        public const float PocketShift = 0.9f;
        static readonly HashSet<GameObject> pocketMoved = new HashSet<GameObject>();

        /// <summary>
        /// 부두 끝 보이지 않는 벽(Bound_Pier_Quay, x -60.7~-59.9, 높이 3m)이 현문 사다리 아래쪽을 막았다(조사 충돌체 목록).
        /// 사다리 발치(z 1.6~7.6)만 비우고 남북 두 토막으로 나눈다. z 7.6부터는 사다리 위 발 높이가 3m를 넘어 벽 위로 지나간다
        /// </summary>
        /// <summary>
        /// 보이지 않는 경계벽(Bound_*, 윗면 2.5~3.5m) 충돌체를 위로 BoundCapTop m까지 늘린다(보이는 것 없음, 바닥 쪽은 그대로).
        /// 주인공은 일반 점프가 없어 3m 벽을 넘으려면 더 높은 윗면에서 떨어져 벽 위에 내려서야 했다 → 벽 위에 설 자리를 없앤다.
        /// 부두 끝 벽(Quay)은 첫째 밤 현문 사다리가 그 위를 지나가므로 늘리지 않는다(그쪽은 물이라 오를 곳이 벽보다 낮다).
        /// 여러 번 불러도 같다(이미 늘린 벽은 윗면이 BoundCapTop이라 건너뜀).
        /// </summary>
        public const float BoundCapTop = 8f;
        public static int BoundCapsRaised; // 시험 기록용
        static void BoundCaps()
        {
            BoundCapsRaised = 0;
            foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = c.name;
                if (!n.StartsWith("Bound_") || n.Contains("Quay") || c.isTrigger) continue;
                Transform t = c.transform;
                if (Vector3.Dot(t.up, Vector3.up) < 0.999f) continue; // 기운 벽은 손대지 않는다
                float sy = Mathf.Abs(t.lossyScale.y);
                if (sy < 1e-4f) continue;
                Vector3 ctr = c.center, size = c.size;
                float top = t.TransformPoint(ctr + Vector3.up * (size.y * 0.5f)).y;
                if (top < 2.5f || top > 3.5f) continue;
                float add = (BoundCapTop - top) / sy;
                size.y += add; ctr.y += add * 0.5f;
                c.size = size; c.center = ctr;
                BoundCapsRaised++;
            }
            Debug.Log($"[NightLayout] 경계벽 위로 늘림 {BoundCapsRaised}개(윗면 {BoundCapTop}m, 부두 끝 벽 제외)");
        }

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
            // 2026-12-27 1차 실행판 확인 1/20 「경사판 발치 틈 (-60.4, 0, 2.0)에서 잘 못 나옴 · 전투 카메라가 정면에 바짝 붙음」: 서쪽 QuayBound_Foot(x -60.8)과
            // 남쪽 QuayBound_S(z 1.6) 사이 폭 0.9m × 길이 1m의 막다른 구석이었다 → 메운다(사다리 발치는 동쪽 부두 바닥 · z 2.5~3.4로 그대로 오른다)
            Box(root, "QuayFootPocketFill", new Vector3(-60.375f, w.center.y, z0 + 0.45f), Quaternion.identity, new Vector3(0.85f, w.size.y, 0.9f));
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
        static void OfficeBeat(float corridorEnd, float storageScale = 3.4f)
        {
            if (!Reroute("Guard_Office", new Vector3(2.7f, 0f, 17f), new Vector3(corridorEnd, 0f, 13.1f))) return;
            foreach (var g in GuardAI.All) if (g != null && g.gameObject.name == "Guard_Office") g.designWaitScale = g.patrolPoints[0].position.z > 15f ? new[] { storageScale, 1f } : new[] { 1f, storageScale }; // 창고(z 17)에서 오래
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

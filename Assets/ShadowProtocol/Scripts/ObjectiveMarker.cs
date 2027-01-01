using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 지금 목표까지의 안내(2026-12-25 사용자 "처음에 어디로 가는건지 도 구체적으로 미션이 안보여지니까").
    /// 어디를 가리킬지(벽 너머면 거쳐 갈 문부터) · 이름 · 방위 · 거리를 정한다. 그리기는 GameUI.
    /// 방위는 지도 기준(지도 위쪽 = +Z = 북).
    /// </summary>
    public static class ObjectiveMarker
    {
        public struct Info
        {
            public Vector3 point;      // 지금 가리키는 자리(문 또는 목표). 글(이름 · 방위 · 거리)은 모두 이 자리 기준
            public Vector3 aim;        // 화면 표시 · 가장자리 화살표가 가리킬 자리(GameUI.FollowPath가 길 모퉁이로 바꾼다. 처음 값 = point)
            public string tag;         // 화면 표시에 붙는 짧은 이름
            public string where;       // 지금 가리키는 곳의 이름
            public string goalPlace;   // 최종 목표의 이름
            public bool viaDoor;
            public float distance;

            // 2026-12-28 A묶음 4번 (50_1 「앞 15m인데 '뒤'」): 예전에는 FollowPath가 point를 길 모퉁이로 바꿔, 방위는 모퉁이 · 이름과 거리는 문(목표)이라 서로 어긋났다 → 방위도 point
            public string Line(Vector3 from) => $"{Bearing(from, point)} {where} · {distance:0}m";
        }

        enum Area { Pier, Yard, Hall, Corridor, SecurityRoom, Office, Storage, Vault }

        struct Door
        {
            public Area a, b; public Vector3 pos; public string name;
            public Door(Area a, Area b, float x, float z, string name) { this.a = a; this.b = b; pos = new Vector3(x, 0f, z); this.name = name; }
        }

        // 장면 생성 코드(ShadowProtocolLevelLayout · ScenePier)의 문 자리
        const int LoadingDoor = 1, WestDoor = 2;
        static readonly Door[] doors =
        {
            new Door(Area.Pier, Area.Yard, -40.4f, -4.4f, "울타리 출입문"),
            new Door(Area.Yard, Area.Hall, -15.5f, -1f, "하역문"),
            new Door(Area.Yard, Area.Corridor, -15.5f, 12.9f, "사무동 서쪽 문"),
            new Door(Area.Hall, Area.Corridor, -5.3f, 11.5f, "사무동 문"),
            new Door(Area.Hall, Area.Vault, 10f, 11.5f, "서버실 정문"),
            new Door(Area.Corridor, Area.Vault, 5.5f, 12.9f, "서버실 옆문"),
            new Door(Area.Corridor, Area.SecurityRoom, -11.3f, 14.25f, "경비실 문"),
            new Door(Area.Corridor, Area.Office, -3.3f, 14.25f, "사무실 문"),
            new Door(Area.Corridor, Area.Storage, 2.7f, 14.25f, "창고 문"),
        };

        static Area AreaOf(Vector3 p)
        {
            if (p.x < -40.4f) return Area.Pier;
            if (p.x < -15.5f) return Area.Yard;
            if (p.z < 11.5f) return Area.Hall;
            if (p.x > 5.5f) return Area.Vault;
            if (p.z < 14.25f) return Area.Corridor;
            return p.x < -7f ? Area.SecurityRoom : p.x < 0.5f ? Area.Office : Area.Storage;
        }

        /// <summary>밤 배치(NightLayout)가 셔터로 막은 문</summary>
        static bool Shut(int door)
        {
            if (!Chapters.ChapterRunner.FromMenu || Chapters.ChapterRunner.IsFinal) return false;
            return door == WestDoor || (door == LoadingDoor && Chapters.ChapterRunner.Active == Chapters.ChapterId.Night1Yard);
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        /// <summary>문을 거치는 가장 짧은 길의 길이. first · second = 먼저 지날 문 두 개(-1 = 없음)</summary>
        static float Shortest(Area at, Vector3 from, Area to, Vector3 goal, int seen, out int first, out int second)
        {
            first = second = -1;
            if (at == to) return Flat(from, goal);
            float best = float.MaxValue;
            seen |= 1 << (int)at;
            for (int i = 0; i < doors.Length; i++)
            {
                var d = doors[i];
                if ((d.a != at && d.b != at) || Shut(i)) continue;
                Area next = d.a == at ? d.b : d.a;
                if ((seen & (1 << (int)next)) != 0) continue;
                float len = Flat(from, d.pos) + Shortest(next, d.pos, to, goal, seen, out int after, out _);
                if (len < best) { best = len; first = i; second = after; }
            }
            return best;
        }

        static bool ReturnsToShutter => Chapters.ChapterRunner.Active == Chapters.ChapterId.Night2Hall && Chapters.NightLayout.ExtractOverride.HasValue;

        /// <summary>목표를 끝낸 뒤 할 일(작전 카드 셋째 줄)</summary>
        public static string BackText => ReturnsToShutter ? "홀 하역문 밖 시작 지점으로 돌아가기"
            : Chapters.ChapterRunner.IsFinal ? "서쪽 부두 오토바이로 탈출" : "서쪽 부두 오토바이로 돌아가기";

        /// <summary>지금 단계의 목표(탈출 전 = 밤 목표 · 금고, 뒤 = 돌아갈 자리)까지의 안내</summary>
        public static Info Resolve(GameManager gm, Vector3 from, Vector3 vaultPos, Vector3 extractPos)
        {
            var info = new Info();
            Vector3 goal;
            var night = Chapters.ChapterRunner.Active;
            if (gm.HasData)
            {
                goal = Chapters.NightLayout.ExtractOverride ?? extractPos;
                info.tag = ReturnsToShutter ? "복귀 지점" : "오토바이";
                info.goalPlace = ReturnsToShutter ? "하역문 밖 시작 지점" : "부두 오토바이";
            }
            else if (night == Chapters.ChapterId.Night1Yard) { goal = Chapters.ChapterRunner.ObjectivePos; info.tag = "기록판"; info.goalPlace = "야드 컨테이너"; }
            else if (night == Chapters.ChapterId.Night2Hall) { goal = Chapters.ChapterRunner.ObjectivePos; info.tag = "열쇠함"; info.goalPlace = "경비실 열쇠함"; }
            else { goal = vaultPos; info.tag = "금고"; info.goalPlace = "서버실 금고"; }

            Shortest(AreaOf(from), from, AreaOf(goal), goal, 0, out int door, out int then);
            if (door >= 0 && Flat(from, doors[door].pos) < 1.2f) door = then; // 문턱에 서면 그다음 곳을 가리킨다
            info.viaDoor = door >= 0;
            info.point = info.viaDoor ? doors[door].pos : goal;
            info.where = info.viaDoor ? doors[door].name : info.goalPlace;
            if (info.viaDoor) info.tag = doors[door].name;
            info.distance = Flat(from, info.point);
            info.aim = info.point;
            return info;
        }

        // 2026-12-26 Fable 7차 9번 「방향 글자(동 · 남서…)가 나침반 없이 쓸모없고 자주 바뀜」: 카메라 기준 앞 · 오른쪽 · 뒤 · 왼쪽 네 칸.
        // 칸 경계(±45° · ±135°)에서 왔다 갔다 하지 않게 지금 칸을 BearingHold° 더 넘어야 바꾼다.
        static readonly string[] bearings = { "앞", "오른쪽", "뒤", "왼쪽" };
        const float BearingHold = 12f;
        static int lastBearing = -1;
        /// <summary>시점을 바꿀 때(위에서 보기 켜고 끔) 버팀을 푼다</summary>
        public static void ResetBearing() => lastBearing = -1;

        static string Bearing(Vector3 from, Vector3 to)
        {
            // 2026-12-28 A묶음 4번 (56_1 · 207_1 「위에서 보기에서 같은 자리인데 다른 낱말」): Camera.main은 위에서 보기면 아래를 봐 평평하게 편 방향이 달라졌다
            // → 3인칭 카메라의 좌우 각(위에서 보기 중에도 그대로 남음)을 쓴다. 없을 때만 Camera.main
            Vector3 f;
            float? vy = ThirdPersonCamera.ViewYaw;
            if (vy.HasValue) f = Quaternion.Euler(0f, vy.Value, 0f) * Vector3.forward;
            else { var cam = Camera.main; f = cam != null ? cam.transform.forward : Vector3.forward; }
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            Vector3 d = to - from; d.y = 0f;
            float a = Vector3.SignedAngle(f, d, Vector3.up); // 오른쪽 +
            int i = (Mathf.RoundToInt(a / 90f) + 4) % 4;
            if (lastBearing >= 0 && i != lastBearing && Mathf.Abs(Mathf.DeltaAngle(a, lastBearing * 90f)) < 45f + BearingHold) i = lastBearing;
            lastBearing = i;
            return bearings[i];
        }
    }
}

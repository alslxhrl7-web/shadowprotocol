using System.Collections.Generic;
using UnityEngine;
using static ShadowProtocol.EditorTools.ShadowProtocolBot;

namespace ShadowProtocol.EditorTools
{
    /// <summary>봇 테스트 경로(플레이 모드에서 ShadowProtocolBot.Run에 넘긴다)</summary>
    public static class ShadowProtocolBotRoutes
    {
        static Vector3 V(float x, float z, float y = 0f) => new Vector3(x, y, z);

        static readonly Vector3 Start = V(-56.5f, -13f); // 2026-12-11: 부두(예전 야드 -35.5, -15)
        // 부두 → 서쪽 울타리 출입문(z -4.4) → 야드
        static readonly Vector3[] PierToYard = { V(-46.6f, -11.4f), V(-46.2f, -4.4f), V(-41.6f, -4.4f), V(-38.6f, -4.4f) };
        static readonly Vector3 Core = V(13.2f, 17.4f);
        static readonly Vector3 LaserN = new Vector3(-0.72f, 0f, -0.694f).normalized;

        // 야드 서쪽 → 사무동 출입문(우회로)
        static readonly Vector3[] YardToOffice = { V(-46.6f, -11.4f), V(-46.2f, -4.4f), V(-41.6f, -4.4f), V(-38.6f, -4.4f), V(-38.2f, 8f), V(-30.5f, 10.2f), V(-26.8f, 11f), V(-22.6f, 8.3f), V(-17.5f, 12.9f), V(-13.5f, 13.1f) };
        // 야드 → 정면 하역문
        static readonly Vector3[] YardToFront = { V(-46.6f, -11.4f), V(-46.2f, -4.4f), V(-41.6f, -4.4f), V(-38.6f, -4.4f), V(-31f, -0.4f), V(-24f, -0.8f), V(-17.5f, -1f), V(-13.6f, -0.6f) };
        // 홀: 남쪽(캣워크 아래) → 동쪽 벽 → 서버실 정문 앞(정문 경비 등 뒤)
        static readonly Vector3[] HallToVaultDoor = { V(-12.2f, -10.4f), V(-3f, -10.4f), V(4.5f, -10.4f), V(10.4f, -10.2f), V(10.4f, -2.4f), V(13.4f, -1.2f), V(13.4f, 5.2f), V(13.3f, 9.6f) };

        /// <summary>숨을 곳(2026-12-12): 사무동 방 안쪽 · 홀 그늘 모퉁이 · 야드. 위험해지면 봇이 가까운 곳으로 숨는다(사람처럼)</summary>
        static void SetHidePoints()
        {
            var h = ShadowProtocolBot.HidePoints;
            h.Clear();
            h.Add(("경비실 안", V(-12.6f, 16.4f)));
            h.Add(("사무실 안쪽", V(-1.5f, 18f)));
            h.Add(("사무실 문 옆", V(-4.8f, 16.2f)));
            h.Add(("창고 안", V(2.7f, 16.6f)));
            h.Add(("복도 서쪽 문 밖", V(-15.5f, 13f)));
            h.Add(("홀 입구 그늘", V(-13.6f, -0.6f)));
            h.Add(("홀 서쪽 상자 옆", V(-10.4f, 7.0f)));
            h.Add(("사무동 문 앞 상자 뒤", V(-8.4f, 8.9f)));
            h.Add(("홀 남서 모퉁이", V(-12.2f, -10.4f)));
            h.Add(("A 구역 선반 옆", V(-8.6f, -4.5f)));
            h.Add(("홀 남쪽 벽", V(-3f, -10.4f)));
            h.Add(("홀 동남 모퉁이", V(10.4f, -10.2f)));
            // 2026-12-12: 서버실 정문 경비를 제압해도 12m 안에 숨길 곳이 없어 몸을 늘 그대로 뒀다(빌드 46~50 6번)
            h.Add(("서버실 안 옆문 북쪽(복도 축에서 비켜남)", V(7.2f, 15.0f))); // 옆문과 일직선(7.1, 13.0)이면 복도 끝 감독관이 문 너머로 봤다
            h.Add(("사무실 문 안 서쪽 구석(상자 옆)", V(-5.85f, 14.92f))); // 문틀이 감독관 시야를 끊는 자리, 가림막 Crate_OfficeCover 남쪽(LevelPatch1212.OfficeHidePos)
            h.Add(("홀 동북 모퉁이 그늘", V(14.2f, 9.0f)));
        }

        static void AddMoves(List<Step> s, IEnumerable<Vector3> pts, bool crouch = true)
        {
            foreach (var p in pts) s.Add(Move(p, crouch));
        }

        static List<Vector3> Rev(Vector3[] a) { var l = new List<Vector3>(a); l.Reverse(); return l; }

        static GuardAI G(string n) { var go = GameObject.Find("Guards/" + n); return go != null ? go.GetComponent<GuardAI>() : null; }

        static void VaultAndBack(List<Step> s, Vector3 entry, Vector3 inside, System.Func<bool> waitBeforeExit = null, string waitLabel = null)
        {
            // 문 앞 경비에게 발소리가 들리지 않게 웅크려 들어간다
            s.Add(Move(entry, crouch: true, nav: false, check: false, label: "enter vault"));
            s.Add(Move(inside, crouch: true, nav: false, check: false, label: "inside vault"));
            s.Add(Move(LaserLane(LaserMids[0]), crouch: false, nav: false, check: false, label: "laser start"));
            s.AddRange(Laser(true));
            // 기록 진열장(받침 충돌체)이 코어 자리에 생겨 정중앙으로는 못 간다(2026-12-11) → 마지막 레이저 칸(받침 앞 정면, 코어에서 0.72)에서 [E] 회수(2026-12-28 A묶음 8번: 닿기만 해서는 회수되지 않는다)
            s.Add(Move(LaserLane(LaserMids[4]), crouch: false, nav: false, check: false, label: "data core"));
            s.Add(WaitUntil("data secured", () =>
            {
                var gm = GameManager.Instance;
                if (gm.HasData) return true;
                var pl = Object.FindAnyObjectByType<PlayerController>();
                if (pl != null && PuzzleInteractable.Nearest(pl.transform.position) is GoalZone gz) gz.Interact(null);
                return gm.HasData;
            }, false));
            s.Add(Move(LaserLane(LaserMids[4]), crouch: false, nav: false, check: false, label: "laser exit start"));
            s.AddRange(Laser(false));
            // 레이저 안쪽(문에서 안 보이는 곳)에서 나갈 때를 기다린다
            if (waitBeforeExit != null) s.Add(WaitUntil(waitLabel ?? "wait before exit", waitBeforeExit, true));
            s.Add(Move(inside, crouch: true, nav: false, check: false, label: "vault inside (out)"));
            s.Add(Move(entry, crouch: true, nav: false, hold: 1.5f, label: "vault door (out)"));
        }

        /// <summary>경로 1(도구 없음): 정면 하역문 → 홀 남쪽·동쪽 벽 → 정문 경비 등 뒤의 키패드(UI 흐름) → 레이저 격자 → 코어 → 같은 길로 탈출</summary>
        /// <summary>홀을 건너는 길: false = 캣워크(기본), true = 남쪽 바닥. 다시 하기에서 직전 실패가 건너는 구간이면 바꾼다
        /// (사람처럼. 적응형 지휘가 잡힌 자리로 순찰을 옮겨 같은 길은 같은 자리에서 또 잡혔다, 빌드 49)</summary>
        public static bool HallFloor;

        /// <summary>2026-12-20 밤 목표: 소품 앞에서 안내가 뜨면 E. 흔들려 취소되면 다시 누른다</summary>
        static Step PressGoal()
        {
            float next = 0f; int tries = 0;
            return new Step
            {
                name = "밤 목표 E",
                tick = () =>
                {
                    var gm = GameManager.Instance;
                    if (gm.Phase != GameManager.MissionPhase.Infiltrate) { Log.AppendLine($"    목표 완료, 누른 횟수 {tries}"); return true; }
                    var o = Object.FindAnyObjectByType<Chapters.ChapterObjective>(); var tl = Object.FindAnyObjectByType<PlayerTools>();
                    var pl = Object.FindAnyObjectByType<PlayerController>(); pl.VirtualMove = Vector2.zero;
                    if (o == null || o.Busy || Time.time < next) return false;
                    if (tl.Prompt != null && tl.Prompt.Contains(o.PromptText)) { tries++; next = Time.time + 1f; o.Interact(tl); }
                    return false;
                }
            };
        }

        /// <summary>첫째 밤을 처음부터 걸어서: 북쪽 부두 → 출입문 → 기록판 → 오토바이</summary>
        /// <summary>첫째 밤 울타리 문을 지나기 전 기다릴 자리(부두 컨테이너 9 남쪽 · 12 동쪽 모퉁이. 야드 순찰 경비 선 x -39에서 8.4m(웅크림 가장자리 시야 7.7m 밖), 초소 · 부두 경비 (-52, 0) 쪽은 컨테이너 12가 가림. 문까지 곧은 길. (-49.5, 8)은 컨테이너 12에 막혀 길이 초소 쪽으로 돌아 들켰다(21:13 판))</summary>
        static readonly Vector3 PierWait = new Vector3(-47.4f, 0f, 5.3f);

        public static List<Step> Night1Walk()
        {
            var s = new List<Step>(); NightHides();
            // 울타리 문은 한 번에 지난다(문 한가운데에서 멈추면 부두 경비 정면): 문 북쪽 → 문 → 안쪽 컨테이너 뒤
            // 2026-12-29 1순위 진행막힘: 예전 기다릴 자리 「울타리 문 북쪽」(-42, 1.4)은 짐 더미(-43.4, 1.2)와 철망(Bound_W_N, x -41) 사이라
            // 2026-12-27부터 철망 너머로 보는 야드 순찰 경비(x -39 선, z -10~6)에게 5.2m에서 드러났다(20:31 판 4번 모두 단계 2/10에서 짐)
            // → 어느 경비의 웅크림 시야(5.9m, 가장자리 7.7m)에도 들지 않는 부두 북쪽 컨테이너 모퉁이 (-47.4, 5.3)에서 기다렸다가 문을 한 번에 지난다
            AddMoves(s, new[] { V(-43.3f, 11f), PierWait, V(-35.1f, -6.2f), V(-28f, -5.2f), V(-26f, -6.05f) });
            s.Add(PressGoal());
            AddMoves(s, new[] { V(-35.1f, -6.2f), V(-42.6f, -9.2f), Start });
            s.Add(WaitSeconds(6f));
            return s;
        }

        /// <summary>둘째 밤을 처음부터 걸어서: 하역문 → 홀 서쪽 → 사무동 복도 → 경비실 열쇠함 → 같은 길로 복귀</summary>
        public static List<Step> Night2Walk()
        {
            var s = new List<Step>(); NightHides();
            var go = new[] { V(-17.6f, 2.6f), V(-12.6f, 2.5f), V(-8f, 9.2f), V(-11.3f, 13.2f), V(-13.7f, 16.2f) }; // 하역문 밖 → 문 안 북쪽 상자 옆 → 사무동 문 앞 상자 뒤 → 복도 서쪽
            AddMoves(s, go); s.Add(PressGoal());
            var back = Rev(go); back.RemoveAt(0); AddMoves(s, back); s.Add(Move(Chapters.NightLayout.Night2Start));
            s.Add(WaitSeconds(6f));
            return s;
        }

        /// <summary>마지막 밤을 처음부터 걸어서: 사무동 서쪽 문 → 쪽지 네 장 → 옆문 키패드 → 코어 → 같은 길로 부두까지(암호 경로에서 앞의 야드 구간만 뺀다)</summary>
        public static List<Step> Night3Walk()
        {
            var s = CodeRoute(); s.RemoveRange(0, YardToOffice.Length - 2); NightHides(true);
            int back = s.FindIndex(x => x.name == "supervisor inside storage"); back = s.FindIndex(back, x => x.target is Vector3 t && (t - YardToOffice[YardToOffice.Length - 1]).sqrMagnitude < 0.01f); // 사무동 서쪽 문으로 나온 뒤
            s.RemoveRange(back, s.Count - back);
            // 홀 서쪽 경비와 사무동 감독관이 비슷한 박자(26 · 25초)로 돌아 사무동 문 앞에 서 있으면 양쪽에서 끼인다 → 홀 북서 모퉁이와 사무실 안에서만 기다리고 한 번에 건넌다
            int hall = s.FindIndex(x => x.name == "office out"); s.RemoveRange(hall, s.FindIndex(x => x.name == "hide in office") - hall);
            s.InsertRange(hall, new[] { Move(V(-12.1f, 10.1f)), Move(NoteStand(3), label: "yellow note (hall crate)", standAfter: true), ReadNote(3), Move(V(-12.1f, 10.1f), label: "홀 북서 모퉁이(쪽지 뒤)") });
            s[s.FindIndex(x => x.name == "hide in office")] = Move(V(-2.2f, 16.6f), label: "hide in office"); // 문 바로 안쪽(-3.3, 16.0)은 감독관이 복도 끝에서 돌아설 때 보인다
            AddMoves(s, new[] { V(-17.5f, 12.9f), V(-22.6f, 8.3f), V(-30.1f, 7.5f) }); NightExit(s);
            return s;
        }

        /// <summary>마지막 밤 야드 → 부두: 컨테이너 뒤 → 울타리 문(한 번에) → 부두 남쪽 → 오토바이</summary>
        static void NightExit(List<Step> s, bool fromNorth = true)
        {
            if (!fromNorth) // 홀 길(-24, -0.8)에서 오는 판: 커밋된 원래 길 그대로
            {
                AddMoves(s, new[] { V(-34.5f, -1.9f), V(-41.8f, -2.1f), V(-46.9f, -15.5f) });
                s.Add(Move(Start, label: "extraction")); s.Add(WaitSeconds(2f));
                return;
            }
            // 2026-12-30 셋째 밤 4~6판: 울타리 문은 금고 경비 고리(x -39 선, 2.8 m)와 야드 경비 고리(x -46 선, 4.2 m) 사이에 끼었고, 탈출 자리(-56.5, -13)는 야드 고리 남서 모퉁이에서 4.7 m다.
            //  · 문 밖(-42, -2.1)이나 컨테이너 북쪽(-34.5, -1.9, 금고 고리 안쪽)에서 기다리면 30~39초마다 도는 두 경비 중 하나가 곁에 온다(4판 2/4, 6판 4/4).
            //  · 걸음 기록 track_3.csv 240초로 계산(웅크림 시야 7 m · 47°, 곁눈 4.7 m · 100°): 북쪽 자리(-30.1, 7.5)는 늘 안전하고, 여기서 끝까지 한 번에 가도 되는 때는
            //    「야드 경비가 남쪽 변을 동쪽으로(-53.5 < x < -47) 걷고 + 금고 경비가 서쪽 변을 남쪽으로 또는 남쪽 변을 동쪽으로 걸을 때」(30~90초마다 6초쯤, 28/28 안전, 계산기 n3/exit_sim.py)
            //  → 사람도 두 경비를 보고 맞추는 틈이 있다(게임 쪽은 그대로). 봇은 북쪽 자리에서 그 틈을 기다렸다가 중간에 서지 않고 탈출 자리까지 간다(120초 넘으면 그냥 간다)
            float exitWaitFrom = -1f;
            s.Add(ShadowProtocolBot.WaitUntil("탈출 틈(야드 경비 남쪽 변 동쪽 · 금고 경비 서쪽 변 남쪽)", () =>
            {
                if (exitWaitFrom < 0f) exitWaitFrom = Time.time;
                if (Time.time - exitWaitFrom > 120f) return true;
                var yard = G("Guard_Yard"); var vault = G("Guard_Vault");
                bool yardOk = yard == null || yard.IsKnockedOut;
                if (!yardOk && yard.State == GuardState.Patrol)
                {
                    Vector3 y = yard.transform.position; float h = Heading(yard.transform);
                    yardOk = y.z < -6.4f && h > 40f && h < 120f && y.x < -47f && y.x > -53.5f;
                }
                bool vaultOk = vault == null || vault.IsKnockedOut;
                if (!vaultOk && vault.State == GuardState.Patrol)
                {
                    Vector3 v = vault.transform.position; float h = Heading(vault.transform);
                    vaultOk = (Mathf.Abs(v.x + 39f) < 0.6f && h > 150f && h < 215f && v.z < 2.8f) || (v.z < -9.4f && h > 60f && h < 120f && v.x < -35.5f);
                }
                return yardOk && vaultOk;
            }));
            s.Add(Move(V(-34.5f, -1.9f), check: false, hold: 0f));
            s.Add(Move(V(-41.8f, -2.1f), check: false, hold: 0f));
            s.Add(Move(V(-46.9f, -15.5f), check: false, hold: 0f));
            // 2026-12-30 7판 이긴 시도 「det=1」: 부두 남쪽 끝에 닿았을 때 야드 경비가 서쪽 변을 남쪽으로 내려오다 남서 모퉁이(-54, -9)에서 1초쯤 남쪽을 봤고,
            // 그 6.8 m 앞을 지나다 들켰다(계산 기록보다 1~2초 늦음) → 부두 남쪽 끝(어느 순찰 자리에서도 7 m 밖이거나 시야각 밖)에서 야드 경비가 모퉁이를 돌아
            // 남쪽 변을 동쪽으로 걷기 시작했거나 동쪽 변을 북쪽으로 걸을 때 탈출 자리로 간다(25초 넘으면 그냥 간다)
            float dockWaitFrom = -1f;
            s.Add(ShadowProtocolBot.WaitUntil("탈출 자리 틈(야드 경비가 남서 모퉁이를 지남)", () =>
            {
                if (dockWaitFrom < 0f) dockWaitFrom = Time.time;
                if (Time.time - dockWaitFrom > 25f) return true;
                var yard = G("Guard_Yard");
                if (yard == null || yard.IsKnockedOut) return true;
                if (yard.State != GuardState.Patrol) return false;
                Vector3 y = yard.transform.position; float h = Heading(yard.transform);
                return (h > 40f && h < 120f && y.x > -52.5f) || h < 30f || h > 330f;
            }));
            s.Add(Move(Start, check: false, label: "extraction")); s.Add(WaitSeconds(2f));
        }

        /// <summary>경비 향(북 0°, 동 90°, 0~360)</summary>
        static float Heading(Transform t) { float h = Mathf.Atan2(t.forward.x, t.forward.z) * Mathf.Rad2Deg; return h < 0f ? h + 360f : h; }

        /// <summary>숨을 곳에 2026-12-23 새 순찰에서 어느 경비에게도 안 보이는 자리(계산)를 더한다</summary>
        static void NightHides(bool last = false)
        {
            SetHidePoints(); var h = ShadowProtocolBot.HidePoints;
            if (last) h.RemoveAll(x => x.Item1 == "홀 서쪽 상자 옆" || x.Item1 == "사무동 문 앞 상자 뒤"); // 마지막 밤에는 홀 서쪽 경비가 바로 옆을 돈다
            h.Add(("부두 북쪽 기다릴 자리", PierWait)); h.Add(("울타리 문 북쪽", V(-42f, 1.4f))); h.Add(("울타리 문 남쪽", V(-42.6f, -9.2f))); h.Add(("울타리 안 컨테이너 남쪽", V(-35.1f, -6.2f))); h.Add(("울타리 안 컨테이너 북쪽", V(-34.5f, -1.9f)));
            h.Add(("크레인 7 앞", V(-24.4f, -5.8f))); h.Add(("부두 남쪽 끝", V(-46.9f, -15.5f))); h.Add(("하역문 밖 북쪽", V(-17.6f, 2.6f))); h.Add(("하역문 안 상자 옆", V(-12.4f, 2.5f))); h.Add(("홀 북서 모퉁이", V(-12.8f, 10.1f)));
        }

        /// <summary>길 도중 before 단계 앞에서 seen에 서 있다가 일부러 들키고, flee로 달아나 숨었다가 남은 길을 마저 간다</summary>
        public static List<Step> Seen(List<Step> s, string before, Vector3 seen, params Vector3[] flee)
        {
            s.InsertRange(s.FindIndex(x => x.name.StartsWith(before)), new[] { Move(seen, label: "들킬 자리"), GetSeen(flee) });
            return s;
        }

        /// <summary>마지막 밤을 암살로: 창고로 돌아서는 감독관을 뒤따라 제압하고, duct면 배전반으로 환풍기를 멈춰 덕트로, 아니면 몸을 끌고 출입증으로 옆문을 지난다</summary>
        public static List<Step> Night3Tools(bool duct)
        {
            var s = new List<Step>(); var o = OfficeTools(); NightHides(true);
            AddMoves(s, new[] { V(-17.5f, 12.9f), V(-13.5f, 13.1f), V(-11.3f, 13.2f) });
            s.Add(Move(V(-2.2f, 16.6f), label: "hide in office"));
            s.Add(WaitUntil("감독관이 창고로 돌아섬", () => { var g = G("Guard_Office"); var p = g.transform.position; return g.IsKnockedOut || (g.State == GuardState.Patrol && g.patrolPoints[g.PatrolIndex].position.z > 16f && p.x > -0.2f && p.z < 14.2f); }));
            int a = o.FindIndex(x => x.name.StartsWith("takedown")), b = o.FindLastIndex(x => x.target is Vector3 t && (t - V(-11.3f, 13.2f)).sqrMagnitude < 0.01f);
            if (!duct) s.AddRange(o.GetRange(a, b + 1 - a));
            else
            {
                Vector3 mouth = V(3.4f, 18.4f), exit = V(7.4f, 18.5f);
                s.Add(o[a]); s.Add(Move(V(4.1f, 16.3f), crouch: false, check: false, label: "배전반 앞")); s.Add(Breaker());
                s.Add(Move(mouth, check: false, label: "덕트 입구")); s.Add(WaitSeconds(4.6f)); s.Add(Move(exit, nav: false, check: false, label: "덕트 지나 서버실"));
                VaultAndBack(s, V(7.2f, 16.4f), V(8.8f, 13.6f));
                s.Add(Move(exit, nav: false, check: false, label: "덕트 입구(나올 때)")); s.Add(Move(mouth, nav: false, check: false, label: "덕트 지나 창고"));
                s.Add(Move(V(-3.3f, 13.1f))); s.Add(Move(V(-11.3f, 13.2f)));
            }
            AddMoves(s, new[] { V(-17.5f, 12.9f), V(-22.6f, 8.3f), V(-30.1f, 7.5f) }); NightExit(s);
            return s;
        }

        /// <summary>마지막 밤을 홀 정문 키패드로: 사무동 서쪽 문 → 쪽지 네 장 → 홀 · 캣워크 → 정문 키패드 → 코어 → 캣워크 · 하역문 → 부두(쪽지 뒤는 홀 경로와 같다)</summary>
        public static List<Step> Night3Hall()
        {
            var s = Night3Walk(); int cut = s.FindIndex(x => x.name == "홀 북서 모퉁이(쪽지 뒤)") + 1; s.RemoveRange(cut, s.Count - cut);
            var h = HallQuiet(); int i = h.FindIndex(x => x.name == "ramp W foot");
            s.AddRange(h.GetRange(i, h.FindIndex(x => x.name == "ramp W down") + 2 - i));
            AddMoves(s, new[] { V(-17.5f, -1f), V(-24f, -0.8f) }); NightExit(s, false); NightHides(true);
            return s;
        }

        public static List<Step> HallQuiet()
        {
            var s = new List<Step>();
            SetHidePoints();
            AddMoves(s, YardToFront);
            // 2026-12-12: 암호를 얻는 구간. 쪽지 없이 정문 키패드에서 힌트를 누르면 소음에 정문 경비가 돌아선다(빌드 40에서 두 번 발각)
            // 2026-12-12 레벨 손질 뒤: 선반 A 서쪽 샛길 → 노랑 쪽지 → 상자 W4 뒤 → 사무동 문
            s.Add(Move(V(-10.4f, 2.5f), label: "west lane"));
            YellowNoteHall(s);
            s.Add(Move(V(-5.3f, 9.5f), label: "office door (hall side)"));
            s.Add(Move(V(-5.3f, 12.7f), label: "office corridor"));
            s.Add(Move(V(-11.3f, 13.2f)));
            NotesTour(s);
            s.Add(Move(V(-5.3f, 12.7f), label: "back to office door"));
            s.Add(Move(V(-5.3f, 9.5f)));
            s.Add(Move(V(-8.4f, 8.9f)));
            s.Add(Move(V(-10.4f, 2.5f), label: "west lane (back)"));
            // 2026-12-12 빌드 46: 홀 남쪽 벽은 홀 감독관(Guard_Center) 순찰로, (10.4, -10.2)는 그 회전점이라 쪽지 구간 뒤 시간대에 늘 마주쳤다.
            // 사람처럼 캣워크(어둡고 경비 머리 위)로 홀을 건넌다 — 탈출 때 쓰는 길과 같은 길
            if (HallFloor) AddMoves(s, HallToVaultDoor);
            else
            {
                s.Add(Move(V(-13f, -1.6f), label: "ramp W foot"));
                s.Add(Move(V(-13f, -9.8f, 3.2f), crouch: true, nav: false, label: "ramp W up"));
                s.Add(Move(V(0f, -10.1f, 3.2f), crouch: true, nav: false, label: "catwalk mid (in)"));
                s.Add(Move(V(14f, -9.7f, 3.2f), crouch: true, nav: false, label: "catwalk east end"));
                s.Add(Move(V(14f, -2.0f), crouch: true, nav: false, label: "ramp E down"));
                s.Add(Move(V(14f, -1.6f)));
                s.Add(Move(V(13.4f, 5.2f)));
                s.Add(Move(V(13.3f, 9.6f)));
            }
            s.Add(Move(V(11.5f, 10.25f), crouch: true, nav: false, hold: 5f, label: "front keypad", standAfter: true)); // 키패드는 서서 조작
            s.Add(Keypad("Keypad_Front"));
            VaultAndBack(s, V(10f, 12.7f), V(10f, 14.2f));
            s.Add(Move(V(11.5f, 10.25f), crouch: true, nav: false, hold: 1f));
            // 돌아갈 때는 캐트워크(어둡고 경비 머리 위)로 홀을 건너 하역문으로 나간다
            s.Add(Move(V(13.3f, 9.6f)));
            s.Add(Move(V(13.4f, 5.2f)));
            s.Add(Move(V(14f, -1.6f)));
            s.Add(Move(V(14f, -9.7f, 3.2f), crouch: true, nav: false, label: "ramp E up"));
            s.Add(Move(V(0f, -10.1f, 3.2f), crouch: true, nav: false, label: "catwalk mid"));
            s.Add(Move(V(-13f, -10.1f, 3.2f), crouch: true, nav: false, label: "catwalk west"));
            s.Add(Move(V(-13f, -2.0f), crouch: true, nav: false, label: "ramp W down"));
            s.Add(Move(V(-13.6f, -0.6f), crouch: true, nav: false));
            var back = Rev(YardToFront); back.RemoveAt(0);
            AddMoves(s, back);
            s.Add(Move(Start, label: "extraction"));
            s.Add(WaitSeconds(2f));
            return s;
        }

        /// <summary>
        /// 경로 2(도구 사용): 사무동 → 사무실에 숨었다가 창고로 가는 감독관을 뒤따라 등 뒤 제압 → 기절체를 끌고 옆문 키패드 →
        /// 서버실 안에 숨김 → 레이저 → 코어 → 사무동으로 탈출(무전 확인하러 온 경비는 기절체를 못 찾는다)
        /// </summary>
        public static List<Step> OfficeTools()
        {
            var s = new List<Step>();
            SetHidePoints();
            AddMoves(s, YardToOffice);
            s.Add(Move(V(-11.3f, 13.2f)));
            s.Add(Move(V(-3.3f, 16.2f), label: "hide in office"));
            s.Add(WaitUntil("supervisor leaves for storage", () =>
            {
                var g = G("Guard_Office");
                return g == null || g.IsKnockedOut || (g.State == GuardState.Patrol && g.PatrolIndex == 1 && g.transform.position.x > -0.2f && g.transform.position.z < 14.2f);
            }));
            s.Add(Takedown("Guard_Office"));
            s.Add(Drag(true));
            s.Add(Move(V(2.7f, 13.2f), crouch: false, nav: false, check: false, label: "drag → corridor"));
            s.Add(Move(V(4.4f, 12.75f), crouch: false, nav: false, check: false, label: "drag → side keypad"));
            s.Add(Drag(false));
            s.Add(Keypad("Keypad_Side"));
            s.Add(Drag(true));
            s.Add(Move(V(6.9f, 12.9f), crouch: false, nav: false, check: false, label: "drag → vault"));
            s.Add(Move(V(7.1f, 16.6f), crouch: false, nav: false, check: false, label: "hide body in vault"));
            s.Add(Drag(false));
            // 무전 확인하러 온 홀 동쪽 경비(Guard_Vault)가 순찰로 돌아갈 때까지 서버실 안에서 기다린다(웅크림 1.25 m/s에서 복도에서 마주침)
            VaultAndBack(s, V(7.2f, 13.2f), V(8.8f, 13.6f), () => { var g = G("Guard_Vault"); return g == null || g.IsKnockedOut || g.State == GuardState.Patrol; }, "east guard back on patrol");
            // 서버실 문 앞으로 나가기 전에 안전 확인(무전 확인하러 온 홀 동쪽 경비가 복도에 있으면 서버실 안에서 기다린다. 웅크림 1.25 m/s에서 마주쳤음)
            s.Add(Move(V(6.9f, 12.9f), crouch: true, nav: false, hold: 1.5f));
            s.Add(Move(V(4.2f, 12.9f), crouch: true, nav: false, hold: 2f));
            s.Add(Move(V(-3.3f, 13.1f)));
            s.Add(Move(V(-11.3f, 13.2f)));
            AddMoves(s, Rev(YardToOffice));
            s.Add(Move(Start, label: "extraction"));
            s.Add(WaitSeconds(2f));
            return s;
        }

        /// <summary>
        /// 경로 3(암호 얻기, 2026-12-12 사용자 "키패드 암호도 얻는 구간도 만들고"): 야드 → 사무동 서쪽 문 →
        /// 경비실 CCTV 메모(빨강) → 사무실 화이트보드(초록) · 사물함 쪽지(파랑) → 홀 서쪽 상자 메모(노랑, 2026-12-12 이동) → 읽은 숫자로 옆문 키패드 →
        /// 서버실 레이저 → 코어 → 사무동으로 탈출. 도구(제압 · 끌기)는 쓰지 않는다 — 감독관이 사무동을 도는 사이를 피해 다녀야 한다.
        /// </summary>
        /// <summary>사무동 복도에서 쪽지 세 장(경비실 → 사무실 화이트보드 · 사물함)을 읽고 사무실 앞 복도(-3.3, 13.1)에서 끝난다</summary>
        static void NotesTour(List<Step> s)
        {
            // 경비실
            s.Add(Move(V(-11.3f, 15.6f), label: "guard room"));
            s.Add(Move(NoteStand(0), label: "red note (CCTV)", standAfter: true));
            s.Add(ReadNote(0));
            // 사무동 복도는 감독관이 (-1, 13.1)에서 서쪽을 훑는 외길 — 감독관이 창고에 들어가 기다리기 시작한 뒤에만 나간다
            // (감독 세션 시험 빌드 53: 홀 경로 20단계 · 암호 경로 15단계 대부분이 이 복도에서 마주침). 사람은 보고 움직이기까지 늦다
            s.Add(SupervisorInStorage("supervisor in storage (guard room)"));
            s.Add(Move(V(-11.3f, 13.2f), label: "guard room out"));
            // 사무실(화이트보드 → 사물함)
            s.Add(Move(V(-3.3f, 13.1f)));
            s.Add(Move(V(-3.3f, 15.8f), label: "office"));
            s.Add(Move(NoteStand(2), label: "green note (whiteboard)", standAfter: true));
            s.Add(ReadNote(2));
            s.Add(Move(NoteStand(1), label: "blue note (locker)", standAfter: true));
            s.Add(ReadNote(1));
            s.Add(Move(V(-3.3f, 13.1f), label: "office out"));
            // 노랑 쪽지는 2026-12-12부터 홀 서쪽 상자(YellowNoteHall)
        }

        /// <summary>사무동 감독관이 창고 지점에 도착해 기다리기 시작할 때까지(쓰러졌거나 경계 중이 아닐 때). 사람 대역은 0.3~1.2초 늦게 움직인다</summary>
        static Step SupervisorInStorage(string label)
        {
            float goAt = -1f;
            return new Step
            {
                name = label,
                enter = () => goAt = -1f,
                tick = () =>
                {
                    ShadowProtocolBot.HoldStill(true);
                    var g = G("Guard_Office");
                    bool ok = g == null || g.IsKnockedOut || (g.State == GuardState.Patrol && g.transform.position.z > 16.2f && g.WaitTimer < 3f);
                    if (!ok) { goAt = -1f; return false; }
                    if (goAt < 0f) goAt = ShadowProtocolBot.Now + (ShadowProtocolBot.Human ? ShadowProtocolBot.R(0.3f, 1.2f) : 0f);
                    return ShadowProtocolBot.Now >= goAt;
                }
            };
        }

        /// <summary>홀 서쪽 상자의 노랑 쪽지(2026-12-12 레벨 손질). 사무동 문(홀 쪽) 앞 Crate_W4 뒤에서 시작 · 끝</summary>
        static void YellowNoteHall(List<Step> s)
        {
            s.Add(Move(V(-10.4f, 7.0f), label: "west lane north"));
            s.Add(Move(NoteStand(3), label: "yellow note (hall crate)", standAfter: true));
            s.Add(ReadNote(3));
            s.Add(Move(V(-8.4f, 8.9f), label: "behind crate W4"));
        }

        public static List<Step> CodeRoute()
        {
            var s = new List<Step>();
            SetHidePoints();
            AddMoves(s, YardToOffice);
            s.Add(Move(V(-11.3f, 13.2f), label: "office corridor west"));
            NotesTour(s);
            // 노랑 쪽지(홀 서쪽 상자)를 읽고 사무동으로 돌아온다
            s.Add(Move(V(-5.3f, 12.7f), label: "office door (corridor side)"));
            s.Add(Move(V(-5.3f, 9.5f), label: "office door (hall side)"));
            s.Add(Move(V(-8.4f, 8.9f)));
            YellowNoteHall(s);
            s.Add(Move(V(-5.3f, 9.5f)));
            s.Add(Move(V(-5.3f, 12.7f)));
            // 사무실에 숨어 있다가 감독관이 창고 안으로 들어가 북쪽을 보는 사이 옆문으로(레벨이 의도한 틈). (-1, 13.1)은 감독관 순찰 지점이라 서 있으면 안 된다(빌드 46)
            s.Add(Move(V(-3.3f, 13.1f)));
            s.Add(Move(V(-3.3f, 16.2f), label: "hide in office"));
            s.Add(WaitUntil("supervisor inside storage", () =>
            {
                var g = G("Guard_Office");
                // 창고 지점에 도착해 기다리기 시작한 뒤(걸어 들어가는 중에 나가면 남은 틈이 모자랐다, 빌드 52)
                return g == null || g.IsKnockedOut || (g.State == GuardState.Patrol && g.transform.position.z > 16.2f && g.WaitTimer < 1.5f);
            }));
            // 옆문 키패드(읽은 숫자로, 모르는 칸은 힌트). 사무실에서 곧장(복도에 따로 서지 않는다)
            s.Add(Move(V(4.4f, 12.75f), hold: 4f, label: "side keypad", standAfter: true));
            s.Add(Keypad("Keypad_Side"));
            VaultAndBack(s, V(7.2f, 13.2f), V(8.8f, 13.6f), () => GuardAI.All.TrueForAll(g => g == null || g.IsKnockedOut || g.State == GuardState.Patrol), "guards back on patrol"); // 확인하러 오는 두 명은 밤 배치마다 다르다
            s.Add(Move(V(6.9f, 12.9f), crouch: true, nav: false, hold: 1.5f));
            s.Add(Move(V(4.2f, 12.9f), crouch: true, nav: false, hold: 2f));
            s.Add(Move(V(-3.3f, 13.1f)));
            s.Add(Move(V(-11.3f, 13.2f)));
            AddMoves(s, Rev(YardToOffice));
            s.Add(Move(Start, label: "extraction"));
            s.Add(WaitSeconds(2f));
            return s;
        }

        /// <summary>적응 테스트: 캣워크를 지나고 재시도(체크포인트)하기를 n번</summary>
        public static List<Step> CatwalkProbe(int attempts)
        {
            var s = new List<Step>();
            for (int i = 0; i < attempts; i++)
            {
                if (i == 0) AddMoves(s, YardToFront);
                s.Add(Move(V(-13f, -1.6f)));
                s.Add(Move(V(-13f, -9.8f, 3.2f), crouch: true, nav: false, label: "ramp up"));
                s.Add(Move(V(-9f, -10.1f, 3.2f), crouch: true, nav: false, label: "catwalk"));
                s.Add(Move(V(-4f, -10.1f, 3.2f), crouch: true, nav: false, label: "catwalk mid"));
                s.Add(WaitSeconds(0.5f));
                s.Add(Restart(true));
            }
            s.Add(WaitSeconds(6f));
            return s;
        }
    }
}

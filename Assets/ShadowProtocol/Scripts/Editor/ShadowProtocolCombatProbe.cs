using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 전투 시험(플레이 모드, ShadowProtocolAssassinProbe와 같은 방식: 에디터를 멈춘 채 프레임을 직접 진행).
    /// Basic: 전투 진입 → 가만히 한 대 맞기 → 예고 끝 직전 막기로 반격 → 연타로 쓰러뜨림 → 잠입 복귀.
    /// Aggressive: 진입하자마자 플레이어가 계속 때린다 → 경비가 실제로 반격(플레이어가 맞음)하는지.
    /// TwoGuards: 경비 2명과 동시에 싸운다 → 둘 다 전투에 들어오고 플레이어가 확실히 위험한지.
    /// 메뉴 ShadowProtocol/Test/Combat Probe *(플레이 중), 결과는 Report와 콘솔.
    /// </summary>
    public static class ShadowProtocolCombatProbe
    {
        public enum Mode { Basic, Aggressive, TwoGuards }
        public static bool Running { get; private set; }
        public static string Report { get; private set; } = "";
        public static int PauseAtFrame = -1; // 이 프레임에서 멈춘다(스크린샷용). Resume()으로 계속
        public static int Frame => frame;
        // 2026-12-21: 마무리 찌르기 사진 — 맞는 순간 시간 멈춤 동안 프레임이 빨리 지나 300프레임 안에 찌르는 순간이 안 찍혔다 → 찌르기가 끝나고 90프레임 뒤까지 기다린다(최대 3000프레임)
        static int finisherDoneAt = -1;
        static bool FinisherBusy(int waited)
        {
            if (waited <= 300) finisherDoneAt = -1;
            if (!UseFinisher || waited > 3000) return false;
            var t = Object.FindAnyObjectByType<PlayerTools>();
            if (t != null && t.InTakedown) { finisherDoneAt = -1; return true; }
            if (finisherDoneAt < 0) finisherDoneAt = waited;
            return waited - finisherDoneAt < 90;
        }

        public static bool UseFinisher; // 참이면 찌를 수 있을 때 E(마무리 찌르기)를 누른다
        public static void Resume() { holding = false; PauseAtFrame = -1; }
        static bool holding;

        enum Step { Setup, WaitEngage, TakeHit, Parry, AfterParry, Fight, WaitExit }
        static Mode mode;
        static Step step;
        static int frame, stepFrame, parries, maxEngaged;
        static string guardName;
        static float hpBefore, parryAt, staggered, nextSwing;
        static StringBuilder log;
        static PlayerController player;
        static PlayerCombat combat;
        static readonly List<GuardCombat> guards = new List<GuardCombat>();

        [MenuItem("ShadowProtocol/Test/Combat Probe")] static void MenuBasic() => Begin(Mode.Basic);
        [MenuItem("ShadowProtocol/Test/Combat Probe (Player Attacks First)")] static void MenuAggressive() => Begin(Mode.Aggressive);
        [MenuItem("ShadowProtocol/Test/Combat Probe (Two Guards)")] static void MenuTwo() => Begin(Mode.TwoGuards);

        static int counter0, stains0, floor0;
        public static void Begin(Mode m = Mode.Basic, string guard = "Guard_Yard")
        {
            mode = m; guardName = guard;
            counter0 = GuardCombat.CounterSwings; stains0 = BloodFx.ClothStains; floor0 = BloodFx.FloorStains;
            guards.Clear();
            step = Step.Setup; frame = stepFrame = maxEngaged = 0; holding = false;
            log = new StringBuilder($"시나리오 {m}\n");
            CharacterProceduralPose.ResetCombatWristStats();
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPaused = true;
        }

        static void Stop(string why)
        {
            log.AppendLine($"F{frame} 끝: {why} (맞은 횟수 {(combat != null ? combat.HitsTaken : 0)}, 최대 동시 전투 경비 {maxEngaged})");
            log.AppendLine(CharacterProceduralPose.CombatWristReport()); // 2026-12-26 주인공 손목 세 축 한계 기록
            if (player != null) { player.UseVirtualInput = false; player.VirtualMoveIsWorld = false; } // 조작을 돌려준다
            Running = false;
            EditorApplication.update -= Tick;
            Report = log.ToString();
            Debug.Log("[ShadowProtocol] 전투 시험\n" + Report);
        }

        static void Tick()
        {
            if (!Running) { EditorApplication.update -= Tick; return; }
            if (!EditorApplication.isPlaying) { Stop("플레이 모드 아님"); return; }
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            for (int i = 0; i < 4 && Running && !holding; i++)
            {
                if (frame == PauseAtFrame) { holding = true; Report = log.ToString(); return; }
                Advance(); EditorApplication.Step(); frame++;
            }
        }

        static void Next(Step s, string note) { log.AppendLine($"F{frame} t={Time.time:0.00} {note}"); step = s; stepFrame = frame; }
        static bool Timeout(int frames, string what) { if (frame - stepFrame < frames) return false; Stop("시간 초과: " + what); return true; }

        static void Advance()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return; }
            if (gm.CurrentResult != GameManager.Result.Playing) { Stop($"임무 종료 {gm.CurrentResult} ({gm.CaughtBy}에게 {gm.LostReason})"); return; }
            if (player == null) { player = Object.FindAnyObjectByType<PlayerController>(); combat = player != null ? player.GetComponent<PlayerCombat>() : null; }
            if (combat == null) { Stop("PlayerCombat 없음"); return; }
            player.UseVirtualInput = true;
            player.VirtualMoveIsWorld = true;
            player.VirtualMove = Vector2.zero;
            player.VirtualCrouch = false;
            combat.VirtualBlock = false;
            int engaged = 0;
            foreach (var g in GuardCombat.All) if (g.Engaged) engaged++;
            maxEngaged = Mathf.Max(maxEngaged, engaged);

            switch (step)
            {
                case Step.Setup: Setup(); break;
                case Step.WaitEngage:
                    if (!combat.InCombat) { Timeout(300, "전투 진입"); break; }
                    hpBefore = combat.Health;
                    Next(mode == Mode.Basic ? Step.TakeHit : Step.Fight, $"전투 진입 OK (전투 경비 {engaged}명)");
                    break;
                case Step.TakeHit:
                    if (combat.Health < hpBefore) { Next(Step.Parry, $"피격 OK: 체력 {hpBefore:0} → {combat.Health:0}"); hpBefore = combat.Health; parries = combat.Parries; }
                    else Timeout(400, "피격");
                    break;
                case Step.Parry:
                    float left = guards[0].WindupLeft;
                    combat.VirtualBlock = left >= 0f && left < CombatSettings.Current.parryWindow - 0.1f; // 2026-12-25 2차: 판정 창(타격 직전 0.35초) 안에 우클릭 = 쳐내기
                    if (combat.Health < hpBefore) { Stop($"반격 실패: 체력 {hpBefore:0} → {combat.Health:0}"); return; }
                    if (combat.Parries > parries) { parryAt = Time.time; staggered = 0f; nextSwing = -1f; Next(Step.AfterParry, $"반격 OK: 피해 없음 (체력 {combat.Health:0})"); }
                    else Timeout(500, "반격");
                    break;
                case Step.AfterParry: // 손대지 않고 3초 본다: 설정한 만큼 실제로 비틀거리는지(2026-12-24)
                    if (guards[0].Staggered) staggered += Time.deltaTime;
                    if (nextSwing < 0f && guards[0].WindupLeft >= 0f) nextSwing = Time.time - parryAt;
                    if (Time.time - parryAt > 3f || combat.Health < hpBefore) { hpBefore = combat.Health; Next(Step.Fight, $"반격 뒤 비틀거림 {staggered:0.00}초(설정 {CombatSettings.Current.parryStagger:0.0}초), 다음 휘두름 시작 {nextSwing:0.00}초 뒤"); }
                    break;
                case Step.Fight: Fight(gm); break;
                case Step.WaitExit:
                    if (!combat.InCombat) Stop($"잠입 복귀 OK (체력 {combat.Health:0})");
                    else if (frame - stepFrame >= 300 && !FinisherBusy(frame - stepFrame)) Stop($"전투 계속: 합류한 경비 {engaged}명이 남음(정상일 수 있음)");
                    break;
            }
        }

        static void Setup()
        {
            GuardCombat first = null, second = null;
            foreach (var g in GuardCombat.All) if (g.name == guardName) first = g;
            if (first == null) { Stop("경비 없음: " + guardName); return; }
            guards.Add(first);
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = first.transform.position + first.transform.forward * 2f;
            player.transform.rotation = Quaternion.LookRotation(-first.transform.forward);
            cc.enabled = true;
            player.ResetMotion();
            if (mode == Mode.TwoGuards)
            {
                float best = float.MaxValue;
                foreach (var g in GuardCombat.All)
                {
                    float d = (g.transform.position - first.transform.position).sqrMagnitude;
                    if (g != first && !g.Guard.IsKnockedOut && d < best) { best = d; second = g; }
                }
                if (second == null) { Stop("두 번째 경비 없음"); return; }
                var ag = second.GetComponent<UnityEngine.AI.NavMeshAgent>();
                Vector3 at = player.transform.position + player.transform.right * 2f;
                if (ag != null && ag.enabled) ag.Warp(at); else second.transform.position = at;
                guards.Add(second);
            }
            Physics.SyncTransforms();
            foreach (var g in guards) g.Guard.JoinCombat(player.transform.position);
            Next(Step.WaitEngage, $"배치: 경비 {guards.Count}명({string.Join(", ", guards.ConvertAll(g => g.name))}) 체력 {combat.Health:0}");
        }

        /// <summary>가장 가까운 남은 경비에게 붙어 계속 때린다(3타 뒤 회복 시간은 PlayerCombat이 지킨다)</summary>
        static void Fight(GameManager gm)
        {
            GuardCombat target = null;
            float best = float.MaxValue;
            foreach (var g in guards)
            {
                float d = (g.transform.position - player.transform.position).sqrMagnitude;
                if (!g.Guard.IsKnockedOut && d < best) { best = d; target = g; }
            }
            if (target == null)
            {
                string verdict = mode == Mode.Basic ? "" : combat.HitsTaken > 0 ? " · 경비 반격 OK" : " · 경비 반격 없음(문제)";
                Next(Step.WaitExit, $"모두 쓰러뜨림 (전투 쓰러뜨림 {gm.CombatKnockouts}, 체력 {combat.Health:0}, 맞은 횟수 {combat.HitsTaken}){verdict} · 반격 휘두르기 {GuardCombat.CounterSwings - counter0}번 · 옷 얼룩 {BloodFx.ClothStains - stains0}개 · 바닥 자국 {BloodFx.FloorStains - floor0}개");
                return;
            }
            Vector3 d3 = target.transform.position - player.transform.position; d3.y = 0f;
            if (d3.magnitude > 1.4f) player.VirtualMove = new Vector2(d3.x, d3.z).normalized;
            if (UseFinisher && combat.FinisherTarget != null && (frame - stepFrame) % 8 == 4)
            {
                combat.VirtualFinisher = true; // 2026-12-14: 마무리 찌르기(E) 시험
                log.AppendLine($"F{frame} E 찌르기 {combat.FinisherTarget.name} 체력 {combat.FinisherTarget.Health:0}");
            }
            if ((frame - stepFrame) % 8 == 0)
            {
                combat.VirtualAttack = true;
                log.AppendLine($"F{frame} 누름 {target.name} 체력 {target.Health:0} 예고 {target.WindingUp} 플레이어 체력 {combat.Health:0} 맞음 {combat.HitsTaken} 거리 {d3.magnitude:0.00} 헛침 {combat.Whiffs} 틈 {combat.LastPunchGap:0.00} 전투 {combat.InCombat} 공격중 {combat.Attacking} 상대전투 {target.Engaged} 쓰러짐 {target.Guard.IsKnockedOut} [{target.DebugState}] 배율 {Time.timeScale:0.000} 실시간 {Time.unscaledTime:0.0} 흐름 {gm.Flow}");
            }
            Timeout(4000, "쓰러뜨림"); // 2026-12-16: 편집기가 초당 ~250프레임이라 1500프레임 = 실제 6초뿐이고, 타격 멈춤·느린 화면(실제 시간 기준)이 그 대부분을 먹었다 → 시험 여유만 늘림(판정 기준은 그대로)
        }
    }
}

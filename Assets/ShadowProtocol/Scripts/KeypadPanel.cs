using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 서버실 보안문 키패드. 사무동에 흩어진 코드 조각(색별 숫자)을 키패드의 색 순서대로 입력한다.
    /// 오답: 경고음 + 소음(근처 경비 의심), 3회 연속 오답이면 10초 잠금. 힌트: 아직 모르는 조각 하나 공개(시간 +20초, 작은 소음).
    /// </summary>
    public class KeypadPanel : PuzzleInteractable
    {
        // 2026-12-27 Fable 9차 7번 「[E] 안내가 처음에 안 뜸」: 장치 앞 1.5m(판 중심 기준)는 벽에 붙은 판 앞에 서도 안 닿았다 → 2m
        void Awake() { radius = Mathf.Max(radius, 2f); }
        public SecurityDoor[] doors;
        public float wrongNoise = 9f;
        public float hintNoise = 5f;
        public float hintTimePenalty = 20f;
        public Renderer screen;
        [Tooltip("힌트로 알려 주는 조각 수 한도(2026-12-26 Fable 8차 8번 「힌트 4번이면 암호 4자리 전부」 → 최대 2자리)")]
        public int maxHints = 2;
        public int HintsLeft => Mathf.Max(0, maxHints - PuzzleState.Hinted.Count);

        public int WrongStreak { get; private set; }
        public const int MaxWrong = 3; public const float LockSeconds = 15f, AlarmRadius = 22f;
        public static int Alarms; // 시험 기록용
        public float LockedUntil { get; private set; }
        public bool Solved => doors != null && doors.Length > 0 && !doors[0].locked;
        public override bool Available => !Solved;
        /// <summary>2026-12-28 A묶음 3번 (293): 문 안쪽에서 벽 너머 키패드 안내가 떴다(반경 2 m, 벽 막힘을 안 봄) → 벽 · 문에 막히면 안 뜬다</summary>
        public override bool NeedsSight => true;
        public override string PromptText => Time.time < LockedUntil ? $"키패드 잠김 ({LockedUntil - Time.time:0}초)" : "[E] 보안 키패드";

        /// <summary>2026-12-28 A묶음 3번 (275_2 「조각이 어디 있는지 표시가 없음」): 이번 판에 키패드를 한 번 열어 봤나(씨앗으로 판을 가른다) → GameUI가 남은 조각 자리를 적는다</summary>
        static int seenSeed = int.MinValue;
        public static bool SeenThisRun => seenSeed == PuzzleState.Seed;

        public override void Interact(PlayerTools tools)
        {
            if (Time.time < LockedUntil) return;
            seenSeed = PuzzleState.Seed;
            if (GameUI.Instance != null) GameUI.Instance.OpenKeypad(this);
        }

        /// <summary>코드 제출(UI·봇 공용). 맞으면 문이 열린다.</summary>
        public bool Submit(string code)
        {
            if (Solved) return true;
            if (Time.time < LockedUntil) return false;
            var am = AudioManager.Instance;
            if (code == PuzzleState.Code)
            {
                foreach (var d in doors) if (d != null) d.Unlock();
                WrongStreak = 0;
                if (!VarcoSound.PlayAt("keypad_ok", transform.position, 0.9f, 1f, 10f, 0f) && am != null) am.PlayAt(am.checkpoint, transform.position, 0.9f, 1f, 10f);
                if (GuardDirector.Instance != null) GuardDirector.Instance.RecordPuzzleUse(puzzleId, puzzleLabel);
                if (GameManager.Instance != null) GameManager.Instance.ShowBanner("보안문 해제", 2.5f);
                Debug.Log($"[ShadowProtocol] 키패드 해제: {name} 코드 {code}");
                return true;
            }
            WrongStreak++;
            MakeNoise(wrongNoise);
            if (!VarcoSound.PlayAt("keypad_error", transform.position, 1f, 2f, 18f, 0f) && am != null) am.PlayAt(am.guardSuspicious, transform.position, 1f, 2f, 18f, 0.6f);
            // 2026-12-27 Fable 9차 7번 「틀려도 경고음뿐이라 찍어서 열림」(완주판 179~182): 3번 틀리면 잠김(15초)에 더해 보안 경보 — 근처(AlarmRadius m) 경비가 키패드로 수색하러 온다
            if (WrongStreak >= MaxWrong)
            {
                LockedUntil = Time.time + LockSeconds; WrongStreak = 0; Alarms++;
                int n = 0;
                foreach (var g in GuardAI.All)
                {
                    if (g == null || g.IsKnockedOut || (g.transform.position - transform.position).sqrMagnitude > AlarmRadius * AlarmRadius) continue;
                    g.ReceiveAlarm(transform.position); n++;
                }
                if (GuardDirector.Instance != null) GuardDirector.Instance.RaiseAlarm(transform.position, n > 0 ? $"[무전] 보안 시스템: 키패드 3회 오입력! 경비 {n}명 확인 바람" : "[무전] 보안 시스템: 키패드 3회 오입력 (응답하는 경비 없음 — 기록됨)");
            }
            Debug.Log($"[ShadowProtocol] 키패드 오답: {code} (정답 아님) — 경보음, 소음 반경 {wrongNoise}m");
            return false;
        }

        /// <summary>힌트: 모르는 조각 하나를 알려준다(시간 패널티·소음)</summary>
        public string Hint()
        {
            for (int slot = 0; slot < 4; slot++)
            {
                int c = PuzzleState.ColorAt(slot);
                if (PuzzleState.NotesRead.Contains(c)) continue;
                if (HintsLeft <= 0) return null;
                PuzzleState.NotesRead.Add(c); PuzzleState.Hinted.Add(c);
                MakeNoise(hintNoise);
                if (GameManager.Instance != null) GameManager.Instance.AddTimePenalty(hintTimePenalty);
                return $"{PuzzleState.ColorNames[c]} = {PuzzleState.DigitOf(c)}";
            }
            return null;
        }
    }
}

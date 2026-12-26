namespace ShadowProtocol
{
    /// <summary>
    /// 한 판 동안 경비를 어떻게 쓰러뜨렸는지 센다(2026-12-14 19세 개편: 칼 = 죽임, 주먹 = 기절).
    /// 전투 코드가 올리고(Kill/KnockOut), 결말·결과 화면이 읽는다. 작전 시작 때 Reset.
    /// </summary>
    public static class KillLedger
    {
        public static int Kills { get; private set; }
        public static int Knockouts { get; private set; }

        public static void Reset() { Kills = 0; Knockouts = 0; CarriedKills = CarriedKnockouts = 0; }
        // 2026-12-25 Fable 3차 버그 「체크포인트 재시작 뒤 실패 화면 죽인 경비 0」: 체크포인트 전 기록(결과 화면 표시용). Kills · Knockouts(다음 밤 명단)는 그대로 이번 시도만 센다
        public static int CarriedKills { get; private set; }
        public static int CarriedKnockouts { get; private set; }
        public static int ShownKills => Kills + CarriedKills;
        public static int ShownKnockouts => Knockouts + CarriedKnockouts;
        public static void Carry(int kills, int knockouts) { CarriedKills = kills; CarriedKnockouts = knockouts; }
        public static void Kill() { Kills++; }
        public static void KnockOut() { Knockouts++; }
    }
}

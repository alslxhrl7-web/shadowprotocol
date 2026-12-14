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

        public static void Reset() { Kills = 0; Knockouts = 0; }
        public static void Kill() { Kills++; }
        public static void KnockOut() { Knockouts++; }
    }
}

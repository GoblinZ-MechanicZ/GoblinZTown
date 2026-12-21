using System;

namespace Game.Contracts
{
    /// <summary>Данные забега, переживающие перезагрузку сцены (статики сбрасываются не всегда).</summary>
    public static class RunContext
    {
        public static int Seed;
        public static int LifetimeGoldEarned;
        public static int GamesPlayed;
        public static int GamesWon;

        public static void ResetRun()
        {
            LifetimeGoldEarned = 0;
            GamesPlayed = 0;
            GamesWon = 0;
        }

        public static int RollNewSeed() => new Random().Next(1, int.MaxValue);
    }
}

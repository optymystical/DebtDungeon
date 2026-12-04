using System;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Everything the game remembers between launches. Alpha saves only the debt and a few totals for the
    /// ending screen; the character itself is not saved (each run starts with a new one).
    /// A plain data container: JsonUtility turns it into text and back, which needs [Serializable] and
    /// public fields. Only DebtRules changes it, so the open fields don't leak rules into other classes.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        /// <summary>Bump this when a field changes meaning, so an old save can be detected and upgraded.</summary>
        public const int CurrentVersion = 1;

        public int Version;
        public int StartingDebt;
        public int Debt;
        public int RunsEscaped;
        public int Deaths;
        public int TotalPaid;
    }
}

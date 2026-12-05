namespace DebtDungeon.Game
{
    /// <summary>
    /// What one finished run did to the debt: a snapshot taken when the run ends, so the end screen can show
    /// it even after the save has been reset (the ending). Read-only, like Core's DamageInfo and KillInfo.
    /// </summary>
    public readonly struct RunResult
    {
        public RunResult(bool escaped, int runGold, int goldPaid, int debtBefore, int debtAfter,
            int runsEscaped, int deaths, int totalPaid)
        {
            Escaped = escaped;
            RunGold = runGold;
            GoldPaid = goldPaid;
            DebtBefore = debtBefore;
            DebtAfter = debtAfter;
            RunsEscaped = runsEscaped;
            Deaths = deaths;
            TotalPaid = totalPaid;
        }

        /// <summary>True if the player escaped the last floor, false if they died.</summary>
        public bool Escaped { get; }

        /// <summary>Gold the player was carrying when the run ended.</summary>
        public int RunGold { get; }

        /// <summary>Gold that went to the debt (0 on a death; never more than was owed).</summary>
        public int GoldPaid { get; }

        public int DebtBefore { get; }
        public int DebtAfter { get; }

        /// <summary>True when this run paid the last of the debt.</summary>
        public bool PaidOff => Escaped && DebtAfter <= 0;

        // Totals over the whole save, including this run (for the ending screen).
        public int RunsEscaped { get; }
        public int Deaths { get; }
        public int TotalPaid { get; }
    }
}

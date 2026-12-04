using System;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The debt loop's rules, with no Unity objects and no saving, so Edit Mode tests can check them directly:
    /// a new save starts at the starting debt; escaping pays the run's gold (never more than is owed);
    /// dying pays nothing and leaves the debt as it was.
    /// </summary>
    public static class DebtRules
    {
        /// <summary>A fresh save for a New Game.</summary>
        public static SaveData CreateNew(int startingDebt)
        {
            int debt = Math.Max(1, startingDebt);
            return new SaveData
            {
                Version = SaveData.CurrentVersion,
                StartingDebt = debt,
                Debt = debt
            };
        }

        /// <summary>The player escaped the last floor: their gold goes to the debt. Changes the save.</summary>
        public static RunResult PayRun(SaveData save, int runGold)
        {
            if (save == null)
            {
                throw new ArgumentNullException(nameof(save));
            }

            int debtBefore = save.Debt;

            // Clamp: negative gold pays nothing, and gold beyond the debt isn't taken (it's lost with the run).
            int paid = Math.Min(Math.Max(runGold, 0), debtBefore);

            save.Debt = debtBefore - paid;
            save.TotalPaid += paid;
            save.RunsEscaped++;

            return new RunResult(true, runGold, paid, debtBefore, save.Debt, save.RunsEscaped, save.Deaths, save.TotalPaid);
        }

        /// <summary>The player died: the run's gold is lost and the debt is unchanged. Only the death count changes.</summary>
        public static RunResult RecordDeath(SaveData save, int runGold)
        {
            if (save == null)
            {
                throw new ArgumentNullException(nameof(save));
            }

            save.Deaths++;
            return new RunResult(false, runGold, 0, save.Debt, save.Debt, save.RunsEscaped, save.Deaths, save.TotalPaid);
        }
    }
}

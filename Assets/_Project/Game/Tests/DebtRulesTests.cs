using NUnit.Framework;

namespace DebtDungeon.Game.Tests
{
    /// <summary>
    /// Edit Mode tests for the debt loop (Trello: "Debt loop and save data"). They test DebtRules and the JSON
    /// round trip only, never PlayerPrefs, so running them can't touch the real save on this PC.
    /// </summary>
    public class DebtRulesTests
    {
        [Test]
        public void NewGame_StartsAtTheStartingDebt()
        {
            SaveData save = DebtRules.CreateNew(1500);

            Assert.AreEqual(1500, save.Debt);
            Assert.AreEqual(1500, save.StartingDebt);
            Assert.AreEqual(SaveData.CurrentVersion, save.Version);
        }

        [Test]
        public void Escaping_PaysTheRunsGold()
        {
            SaveData save = DebtRules.CreateNew(1500);

            RunResult result = DebtRules.PayRun(save, 340);

            Assert.AreEqual(340, result.GoldPaid);
            Assert.AreEqual(1160, save.Debt);
            Assert.AreEqual(1, save.RunsEscaped);
            Assert.IsFalse(result.PaidOff);
        }

        // Acceptance test: does a death leave the debt unchanged?
        [Test]
        public void Dying_LeavesTheDebtUnchanged()
        {
            SaveData save = DebtRules.CreateNew(1500);

            RunResult result = DebtRules.RecordDeath(save, 340);

            Assert.AreEqual(1500, save.Debt);
            Assert.AreEqual(0, result.GoldPaid);
            Assert.AreEqual(1, save.Deaths);
            Assert.IsFalse(result.PaidOff);
        }

        // Acceptance test: does paying it off show the ending? (The end screen shows it when PaidOff is true.)
        [Test]
        public void PayingTheLastOfIt_IsPaidOff_AndTakesOnlyWhatIsOwed()
        {
            SaveData save = DebtRules.CreateNew(500);

            RunResult result = DebtRules.PayRun(save, 800);

            Assert.IsTrue(result.PaidOff);
            Assert.AreEqual(0, save.Debt);
            Assert.AreEqual(500, result.GoldPaid, "Paid more than was owed.");
            Assert.AreEqual(500, save.TotalPaid);
        }

        [Test]
        public void NegativeGold_PaysNothing()
        {
            SaveData save = DebtRules.CreateNew(1500);

            DebtRules.PayRun(save, -50);

            Assert.AreEqual(1500, save.Debt);
        }

        // Acceptance test: does the debt persist after quitting and relaunching? The save is this JSON text,
        // so if it round-trips, the debt does too. (Relaunching itself is checked by hand in a build.)
        [Test]
        public void Save_RoundTripsThroughJson()
        {
            SaveData save = DebtRules.CreateNew(1500);
            DebtRules.PayRun(save, 340);
            DebtRules.RecordDeath(save, 90);

            SaveData loaded = SaveSystem.FromJson(SaveSystem.ToJson(save));

            Assert.IsNotNull(loaded);
            Assert.AreEqual(1160, loaded.Debt);
            Assert.AreEqual(1, loaded.RunsEscaped);
            Assert.AreEqual(1, loaded.Deaths);
            Assert.AreEqual(340, loaded.TotalPaid);
        }

        [Test]
        public void BrokenSaveText_LoadsAsNoSave()
        {
            Assert.IsNull(SaveSystem.FromJson("not json at all"));
            Assert.IsNull(SaveSystem.FromJson("{}"), "Text without a version isn't one of our saves.");
            Assert.IsNull(SaveSystem.FromJson(string.Empty));
        }
    }
}

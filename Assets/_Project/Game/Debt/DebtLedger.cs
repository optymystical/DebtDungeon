using System;
using System.Globalization;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The live debt for the whole game, shared by both scenes: the main menu, the HUD and the end screens read
    /// it, and RunDebt reports finished runs to it. Static for the same reason as GameSettings: the debt belongs
    /// to the player, not to one scene, and must survive the MainMenu to Main scene load.
    /// Loads the save once before the first scene; every change is written straight back to the save.
    /// </summary>
    public static class DebtLedger
    {
        private static SaveData _save;

        /// <summary>Raised after the debt changes (New Game, or a run ending).</summary>
        public static event Action DebtChanged;

        /// <summary>True while a debt is in progress (there is something to Continue).</summary>
        public static bool HasSave => _save != null;

        /// <summary>Gold still owed. 0 when there is no save.</summary>
        public static int Debt => _save != null ? _save.Debt : 0;

        /// <summary>True once a run has ended in this scene and LastResult describes it.</summary>
        public static bool HasLastResult { get; private set; }

        /// <summary>What the last finished run did to the debt. Only meaningful when HasLastResult is true.</summary>
        public static RunResult LastResult { get; private set; }

        // Domain reload is off (Enter Play Mode Options), so clear everything each time Play starts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _save = null;
            DebtChanged = null;
            HasLastResult = false;
            LastResult = default;
        }

        // Before the first scene's Awake, so the menu already knows whether to offer Continue.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadSaved()
        {
            _save = SaveSystem.Load();
        }

        /// <summary>New Game: replaces any save with a fresh debt.</summary>
        public static void StartNewGame(int startingDebt)
        {
            _save = DebtRules.CreateNew(startingDebt);
            SaveSystem.Write(_save);
            DebtChanged?.Invoke();
        }

        /// <summary>Starts a debt if there isn't one, e.g. when Main is played straight from the Editor.</summary>
        public static void EnsureSave(int startingDebt)
        {
            if (_save == null)
            {
                StartNewGame(startingDebt);
            }
        }

        /// <summary>Forgets the last run's result. RunDebt calls it when a run starts, so a Retry starts clean.</summary>
        public static void ClearLastResult()
        {
            HasLastResult = false;
            LastResult = default;
        }

        /// <summary>The player escaped the last floor: pay the run's gold. Paying it all off deletes the save.</summary>
        public static RunResult RecordEscape(int runGold)
        {
            RunResult result = DebtRules.PayRun(_save, runGold);
            Finish(result);
            return result;
        }

        /// <summary>The player died: the run's gold is lost and the debt stays as it was.</summary>
        public static RunResult RecordDeath(int runGold)
        {
            RunResult result = DebtRules.RecordDeath(_save, runGold);
            Finish(result);
            return result;
        }

        /// <summary>Gold amounts the same way everywhere: 1500 becomes "1,500" on every PC's language settings.</summary>
        public static string Format(int gold)
        {
            return gold.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static void Finish(RunResult result)
        {
            LastResult = result;
            HasLastResult = true;

            if (result.PaidOff)
            {
                // The ending: the result above keeps the totals for the screen; the menu goes back to New Game only.
                _save = null;
                SaveSystem.Delete();
            }
            else
            {
                SaveSystem.Write(_save);
            }

            DebtChanged?.Invoke();
        }
    }
}

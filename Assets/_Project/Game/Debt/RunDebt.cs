using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Main-scene side of the debt loop: when the run ends, reports the run's gold to DebtLedger
    /// (escaped = pay it, died = lose it). GameManager calls Settle just before it announces Won or Dead,
    /// so every end screen hears the state change with the debt already updated.
    /// Quitting to the menu mid-run reports nothing: the gold is lost and the debt is unchanged, like a death
    /// that isn't counted. Put it on the GameManager's object in Main, next to RunStatsTracker.
    /// </summary>
    [DisallowMultipleComponent]
    public class RunDebt : MonoBehaviour
    {
        [Tooltip("Only used when Main is played without a save (straight from the Editor). Empty = the default 1,500.")]
        [SerializeField] private DebtSettings _settings;

        [Tooltip("Leave empty to use the RunStatsTracker on this object (its Gold is the run's gold).")]
        [SerializeField] private RunStatsTracker _stats;

        // A run ends once. Guards against Won and Dead both arriving (e.g. dying in the exit's frame).
        private bool _settled;

        private void Awake()
        {
            if (_stats == null)
            {
                _stats = GetComponent<RunStatsTracker>();
            }

            // Every Retry reloads Main, so this runs once per run.
            DebtLedger.EnsureSave(DebtSettings.GetStartingDebt(_settings));
            DebtLedger.ClearLastResult();
        }

        /// <summary>Called by GameManager when the state becomes Won or Dead. Any other state is ignored.</summary>
        public void Settle(GameState endState)
        {
            if (_settled || (endState != GameState.Won && endState != GameState.Dead))
            {
                return;
            }

            _settled = true;
            int runGold = _stats != null ? _stats.Gold : 0;

            if (endState == GameState.Won)
            {
                DebtLedger.RecordEscape(runGold);
            }
            else
            {
                DebtLedger.RecordDeath(runGold);
            }
        }
    }
}

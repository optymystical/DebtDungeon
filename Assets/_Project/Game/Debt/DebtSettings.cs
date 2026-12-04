using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Design data for the debt loop: how much a new debtor owes. One asset in Data/Game, assigned to the
    /// MainMenuScreen (for New Game) and to RunDebt in Main (for playing Main straight from the Editor).
    /// The balance pass tunes the number here, in the Inspector, with no code change.
    /// </summary>
    [CreateAssetMenu(fileName = "DebtSettings", menuName = "Debt Dungeon/Game/Debt Settings")]
    public class DebtSettings : ScriptableObject
    {
        /// <summary>Used when no asset is assigned, so a missing reference never breaks the menu or a run.</summary>
        public const int DefaultStartingDebt = 1500;

        [Tooltip("Gold owed at the start of a New Game. About 3 good runs at Alpha's gold rates.")]
        [SerializeField, Min(1)] private int _startingDebt = DefaultStartingDebt;

        /// <summary>Gold owed at the start of a New Game.</summary>
        public int StartingDebt => _startingDebt;

        /// <summary>The asset's starting debt, or the default when no asset is assigned.</summary>
        public static int GetStartingDebt(DebtSettings settings)
        {
            return settings != null ? settings.StartingDebt : DefaultStartingDebt;
        }
    }
}

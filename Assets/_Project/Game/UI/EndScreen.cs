using DebtDungeon.Core;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The death screen and the results screen (same layout): what happened, the run's stats, what the run did to
    /// the debt, Retry and Main Menu. When an escape pays the debt off, the results screen becomes the ending
    /// ("Debt Paid!", totals for the whole save, Main Menu only).
    /// Shown when the game enters Dead or Won. Put it on the GameManager's object in the Main scene, next to a
    /// RunStatsTracker. The debt comes from DebtLedger, which RunDebt updates just before Won or Dead is announced.
    /// </summary>
    [DisallowMultipleComponent]
    public class EndScreen : MonoBehaviour
    {
        [Tooltip("Leave empty to use the GameManager on this object.")]
        [SerializeField] private GameManager _gameManager;

        [Tooltip("Leave empty to use the RunStatsTracker on this object.")]
        [SerializeField] private RunStatsTracker _stats;

        private GameObject _root;
        private KillInfo _death;
        private bool _hasDeath;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _subtitle;
        private TextMeshProUGUI _statsText;
        private TextMeshProUGUI _debtText;
        private UnityEngine.UI.Button _retryButton;
        private UnityEngine.UI.Button _menuButton;

        private void Awake()
        {
            if (_gameManager == null)
            {
                _gameManager = GetComponent<GameManager>();
            }

            if (_stats == null)
            {
                _stats = GetComponent<RunStatsTracker>();
            }

            Build();
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            GameEvents.GameStateChanged += OnGameStateChanged;
            GameEvents.PlayerDied += OnPlayerDied;
        }

        private void OnDisable()
        {
            GameEvents.GameStateChanged -= OnGameStateChanged;
            GameEvents.PlayerDied -= OnPlayerDied;
        }

        private void OnGameStateChanged(GameState previous, GameState current)
        {
            bool isEnd = current == GameState.Dead || current == GameState.Won;
            _root.SetActive(isEnd);
            if (isEnd)
            {
                Refresh(current);

                // The ending hides Retry (the debt is gone), so Main Menu is the first button there.
                UIKit.Select(_retryButton.gameObject.activeSelf ? _retryButton : _menuButton);
            }
        }

        // PlayerDied and the switch to Dead happen in the same frame, and Unity doesn't promise which listener
        // runs first (RunStatsTracker may not have stored the kill yet). So keep our own copy of the kill from the event.
        private void OnPlayerDied(KillInfo kill)
        {
            _death = kill;
            _hasDeath = true;
            Refresh(GameState.Dead);
        }

        private void Refresh(GameState state)
        {
            bool died = state == GameState.Dead;
            bool paidOff = !died && DebtLedger.HasLastResult && DebtLedger.LastResult.PaidOff;
            _retryButton.gameObject.SetActive(!paidOff);

            if (paidOff)
            {
                ShowEnding(DebtLedger.LastResult);
                return;
            }

            _debtText.text = DescribeDebt(died);
            if (_debtText.text.Length > 0)
            {
                _debtText.text += "\n<size=80%>" + CarryOverNote + "</size>";
            }
            _title.text = died ? "You Died" : "You Escaped!";
            _title.color = died ? UIKit.WarningText : UIKit.Accent;
            _subtitle.text = died ? DescribeDeath() : "A camp fell, the way out opened, and you reached it. The collectors will want their cut.";

            if (_stats == null)
            {
                _statsText.text = string.Empty;
                return;
            }

            _statsText.text =
                $"Floor  {RunSession.Depth}/{RunSession.FloorsPerRun}     Time  {RunStatsTracker.FormatTime(_stats.ElapsedSeconds)}     Level  {_stats.Level}     Gold  {_stats.Gold}\n" +
                $"Goblins slain  {_stats.GetKills(Faction.Goblin)}     Spiders slain  {_stats.GetKills(Faction.Spider)}     " +
                $"Undead slain  {_stats.GetKills(Faction.Undead)}";
        }

        // One line about the debt. Empty until RunDebt has settled this run (PlayerDied can arrive just before that).
        private static string DescribeDebt(bool died)
        {
            if (!DebtLedger.HasLastResult)
            {
                return string.Empty;
            }

            RunResult result = DebtLedger.LastResult;
            string debtLeft = DebtLedger.Format(result.DebtAfter);

            // Dec 9 (playtest: "what do I do with this gold?"): dying always says plainly that nothing was paid
            if (died)
            {
                return result.RunGold > 0
                    ? $"You paid nothing toward your debt: your {DebtLedger.Format(result.RunGold)} gold was lost with you. Debt still {debtLeft}"
                    : $"You paid nothing toward your debt. Debt still {debtLeft}";
            }

            return result.GoldPaid > 0
                ? $"Paid {DebtLedger.Format(result.GoldPaid)} gold to the collectors. Debt left: {debtLeft}"
                : $"You brought back no gold. Debt still {debtLeft}";
        }

        // QA sweep (Dec 16): what carries over. Shown under the debt line on death and escape (not on Debt Paid).
        private const string CarryOverNote = "Your debt is saved; this debtor's levels and skills are not. Retry restarts this build at level 1.";

        // The ending: this escape paid the last of the debt. Totals cover every run of the save.
        private void ShowEnding(RunResult result)
        {
            _title.text = "Debt Paid!";
            _title.color = UIKit.Accent;
            _subtitle.text = "The collectors take their last coin. You climb out of the dungeon owing nothing.";
            _statsText.text =
                $"Runs escaped  {result.RunsEscaped}     Deaths  {result.Deaths}     Gold paid  {DebtLedger.Format(result.TotalPaid)}\n" +
                (_stats != null ? $"Last run  {RunStatsTracker.FormatTime(_stats.ElapsedSeconds)}     Level  {_stats.Level}     Gold  {_stats.Gold}" : string.Empty);
            _debtText.text = "Your debt is cleared. New Game starts a fresh one.";
        }

        private string DescribeDeath()
        {
            if (!_hasDeath || string.IsNullOrEmpty(_death.KillerName))
            {
                return "You were slain.";
            }

            return $"Slain by {CleanName(_death.KillerName)}";
        }

        // A killer without an IKillReward name falls back to its GameObject name, e.g. "GoblinGrunt(Clone)".
        private static string CleanName(string name)
        {
            return name.Replace("(Clone)", string.Empty).Trim();
        }

        private void Build()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "End Screen Canvas", 110);
            _root = canvas.gameObject;

            RectTransform backdrop = UIKit.CreatePanel(canvas.transform, "Backdrop", UIKit.Backdrop);
            UIKit.Stretch(backdrop);

            RectTransform window = UIKit.CreatePanel(backdrop, "Window", UIKit.PanelColor);
            UIKit.Center(window, new Vector2(860f, 680f)); // QA sweep: 620 -> 680 for the carry-over note
            UIKit.AddVerticalLayout(window, 18f, 40);

            _title = UIKit.CreateText(window, string.Empty, 72f, TextAlignmentOptions.Center, UIKit.TextColor);
            _subtitle = UIKit.CreateText(window, string.Empty, 32f, TextAlignmentOptions.Center, UIKit.MutedText);
            _statsText = UIKit.CreateText(window, string.Empty, 28f, TextAlignmentOptions.Center, UIKit.TextColor);
            _debtText = UIKit.CreateText(window, string.Empty, 28f, TextAlignmentOptions.Center, UIKit.WarningText);
            _retryButton = UIKit.CreateButton(window, "Retry", _gameManager.Retry, 64f);
            _menuButton = UIKit.CreateButton(window, "Main Menu", _gameManager.QuitToMainMenu, 64f);
        }
    }
}

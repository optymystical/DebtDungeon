using DebtDungeon.Core;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The pause screen: shown while the game is Paused (Esc, handled by the GameManager), with Resume,
    /// How to Play and Options (the same windows as the main menu's) and Main Menu.
    /// Builds its own UI in Awake. Put it on the GameManager's object in the Main scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class PauseMenu : MonoBehaviour
    {
        [Tooltip("Leave empty to use the GameManager on this object.")]
        [SerializeField] private GameManager _gameManager;

        private GameObject _root;
        private UnityEngine.UI.Button _resumeButton;
        private UnityEngine.UI.Button _howToPlayButton;
        private UnityEngine.UI.Button _optionsButton;
        private HowToPlayPanel _howToPlay;
        private OptionsPanel _options;

        private void Awake()
        {
            if (_gameManager == null)
            {
                _gameManager = GetComponent<GameManager>();
            }

            Build();
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            GameEvents.GameStateChanged += OnGameStateChanged;
        }

        private void OnDisable()
        {
            GameEvents.GameStateChanged -= OnGameStateChanged;
        }

        private void OnGameStateChanged(GameState previous, GameState current)
        {
            // The station also pauses the game, but shows its own screen instead of this one.
            bool visible = current == GameState.Paused && !_gameManager.IsStationOpen;
            _root.SetActive(visible);

            // Always start a pause on the main window, even if How to Play or Options was open when it was resumed.
            _howToPlay.Hide();
            _options.Hide();
            if (visible)
            {
                UIKit.Select(_resumeButton);
            }
        }

        private void ShowHowToPlay(bool visible)
        {
            if (visible)
            {
                _howToPlay.Show();
            }
            else
            {
                _howToPlay.Hide();
                UIKit.Select(_howToPlayButton);
            }
        }

        private void ShowOptions(bool visible)
        {
            if (visible)
            {
                _options.Show();
            }
            else
            {
                _options.Hide();
                UIKit.Select(_optionsButton);
            }
        }

        private void Build()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "Pause Canvas", 100);
            _root = canvas.gameObject;

            RectTransform backdrop = UIKit.CreatePanel(canvas.transform, "Backdrop", UIKit.Backdrop);
            UIKit.Stretch(backdrop);

            RectTransform window = UIKit.CreatePanel(backdrop, "Window", UIKit.PanelColor);
            UIKit.Center(window, new Vector2(560f, 660f)); // QA sweep: 580 -> 660 for the Main Menu note
            UIKit.AddVerticalLayout(window, 20f, 40);

            UIKit.CreateText(window, "Paused", 64f, TextAlignmentOptions.Center, UIKit.Accent);
            _resumeButton = UIKit.CreateButton(window, "Resume", _gameManager.TogglePause, 64f);
            _howToPlayButton = UIKit.CreateButton(window, "How to Play", () => ShowHowToPlay(true), 64f);
            _optionsButton = UIKit.CreateButton(window, "Options", () => ShowOptions(true), 64f);
            UIKit.CreateButton(window, "Main Menu", _gameManager.QuitToMainMenu, 64f);
            // QA sweep (Dec 16): say what leaving does, since only the debt carries over (RunDebt reports nothing).
            UIKit.CreateText(window, "Main Menu ends this run: your debt is kept, this run's gold and debtor are not.", 20f,
                TextAlignmentOptions.Center, UIKit.MutedText);
            UIKit.CreateText(window, "Esc or P to resume", 24f, TextAlignmentOptions.Center, UIKit.MutedText);

            // The shared How to Play window, inside this canvas so it hides whenever the pause screen does.
            _howToPlay = new HowToPlayPanel(canvas.transform, () => ShowHowToPlay(false));

            // Options too (Dec 10), so sound, video and keys can change mid-run.
            _options = new OptionsPanel(canvas.transform, () => ShowOptions(false));
        }
    }
}

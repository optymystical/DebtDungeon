using DebtDungeon.Core;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The title screen: Continue Debt (grayed out until there is a debt) and New Game (both go to character creation), How to Play, Options (the shared
    /// OptionsPanel: General, Audio, Video, Controls), Credits and Quit. Shows the saved debt; Continue only appears while a
    /// debt is in progress, and New Game asks before replacing one.
    /// Shown while the game is in MainMenu. Put it on the GameManager's object in the MainMenu scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class MainMenuScreen : MonoBehaviour
    {
        [Tooltip("Leave empty to use the GameManager on this object.")]
        [SerializeField] private GameManager _gameManager;

        [Tooltip("Data/Game/DebtSettings: the debt a New Game starts with. Empty = the default 1,500.")]
        [SerializeField] private DebtSettings _debtSettings;

        private GameObject _root;
        private GameObject _credits;
        private OptionsPanel _options;
        private GameObject _confirmNewGame;
        private HowToPlayPanel _howToPlay;
        private UnityEngine.UI.Button _continueButton;
        private UnityEngine.UI.Button _newGameButton;
        private UnityEngine.UI.Button _confirmCancelButton;
        private TextMeshProUGUI _debtText;
        private TextMeshProUGUI _continueHint;
        private TextMeshProUGUI _continueLabel;
        private TextMeshProUGUI _confirmText;
        private UnityEngine.UI.Button _howToPlayButton;
        private UnityEngine.UI.Button _optionsButton;
        private UnityEngine.UI.Button _creditsBackButton;

        private void Awake()
        {
            if (_gameManager == null)
            {
                _gameManager = GetComponent<GameManager>();
            }

            Build();
            _credits.SetActive(false);
            _options.Hide();
            _confirmNewGame.SetActive(false);
            Show(GameEvents.CurrentGameState == GameState.MainMenu);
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
            Show(current == GameState.MainMenu);
        }

        private void Show(bool visible)
        {
            _root.SetActive(visible);
            if (visible)
            {
                _credits.SetActive(false);
                _options.Hide();
                _confirmNewGame.SetActive(false);
                _howToPlay.Hide();
                RefreshDebt();
                SelectFirstButton();
            }
        }

        // The debt line and which start buttons show. Run each time the menu appears, since a run may have
        // changed the debt (or paid it off) since the last time.
        // QA sweep (Dec 16, card "Continue did not work as intended"): Continue always shows but is grayed out
        // until there's a debt, and the line under the buttons says plainly that only the debt carries over.
        private void RefreshDebt()
        {
            bool hasSave = DebtLedger.HasSave;
            _continueButton.interactable = hasSave;
            _continueLabel.alpha = hasSave ? 1f : 0.45f;
            _debtText.gameObject.SetActive(hasSave);
            if (hasSave)
            {
                _debtText.text = $"You owe {DebtLedger.Format(DebtLedger.Debt)} gold";
                _continueHint.text = "Continue Debt keeps what you owe, not your character: every run starts with a new debtor.";
            }
            else
            {
                _continueHint.text = "No debt yet. New Game takes one on.";
            }
        }

        // Continue when there's a debt to continue, otherwise New Game.
        private void SelectFirstButton()
        {
            UIKit.Select(DebtLedger.HasSave ? _continueButton : _newGameButton);
        }

        // Continue keeps the saved debt. Only the debt is saved, so a run always starts with a new character
        // (the character creator says so too).
        private void Continue()
        {
            _gameManager.OpenCharacterCreation();
        }

        // New Game with no save starts right away; with a debt in progress it asks first.
        private void NewGame()
        {
            if (DebtLedger.HasSave)
            {
                ShowConfirmNewGame(true);
                return;
            }

            StartNewGame();
        }

        private void StartNewGame()
        {
            DebtLedger.StartNewGame(DebtSettings.GetStartingDebt(_debtSettings));
            _gameManager.OpenCharacterCreation();
        }

        private void ShowConfirmNewGame(bool visible)
        {
            _confirmNewGame.SetActive(visible);
            if (visible)
            {
                string owed = DebtLedger.Format(DebtLedger.Debt);
                string fresh = DebtLedger.Format(DebtSettings.GetStartingDebt(_debtSettings));
                _confirmText.text = $"You owe {owed} gold. A new game replaces that with a fresh debt of {fresh} gold. " +
                                    "(Characters never carry over either way: every run starts with a new debtor.)";

                // Cancel is selected first, so pressing Enter by accident doesn't wipe the save.
                UIKit.Select(_confirmCancelButton);
            }
            else
            {
                UIKit.Select(_newGameButton);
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

        private void ShowCredits(bool visible)
        {
            _credits.SetActive(visible);
            if (visible)
            {
                UIKit.Select(_creditsBackButton);
            }
            else
            {
                SelectFirstButton();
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

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Build()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "Main Menu Canvas", 10);
            _root = canvas.gameObject;

            RectTransform background = UIKit.CreatePanel(canvas.transform, "Background", new Color(0.05f, 0.04f, 0.07f, 1f));
            UIKit.Stretch(background);

            RectTransform column = UIKit.CreateGroup(background, "Column");
            // Wide enough for the tagline on one line and tall enough for everything, so the layout never has
            // to squeeze a label below its real height (that's what made the tagline overlap Start).
            UIKit.Center(column, new Vector2(960f, 940f));
            UIKit.AddVerticalLayout(column, 22f, 0);

            // The title sits straight on the dark background, so it uses the on-dark colours (gold and vellum)
            UIKit.CreateText(column, "Debt Dungeon", 104f, TextAlignmentOptions.Center, UIKit.TitleOnDark);
            UIKit.CreateText(column, "Work off what you owe. Try not to die doing it.", 28f, TextAlignmentOptions.Center, UIKit.TextOnDark);
            _debtText = UIKit.CreateText(column, string.Empty, 32f, TextAlignmentOptions.Center, UIKit.WarningOnDark);
            // The buttons sit in their own group, padded in from the sides so they stay 560 px wide.
            RectTransform buttons = UIKit.CreateGroup(column, "Buttons");
            UIKit.AddVerticalLayout(buttons, 22f, 0).padding = new RectOffset(200, 200, 0, 0);
            _continueButton = UIKit.CreateButton(buttons, "Continue Debt", Continue, 72f);
            _continueLabel = _continueButton.GetComponentInChildren<TextMeshProUGUI>();
            _newGameButton = UIKit.CreateButton(buttons, "New Game", NewGame, 72f);
            _howToPlayButton = UIKit.CreateButton(buttons, "How to Play", () => ShowHowToPlay(true), 72f);
            _optionsButton = UIKit.CreateButton(buttons, "Options", () => ShowOptions(true), 72f);
            UIKit.CreateButton(buttons, "Credits", () => ShowCredits(true), 72f);
#if !UNITY_WEBGL || UNITY_EDITOR
            // A web page can't close itself, so the browser build has no Quit button.
            UIKit.CreateButton(buttons, "Quit", Quit, 72f);
#endif
            // QA sweep (Dec 16): under the buttons, what Continue keeps (set in RefreshDebt)
            _continueHint = UIKit.CreateText(column, string.Empty, 24f, TextAlignmentOptions.Center, UIKit.TextOnDark);

            // Credits: a window over the menu
            RectTransform credits = UIKit.CreatePanel(background, "Credits", UIKit.Backdrop);
            UIKit.Stretch(credits);
            _credits = credits.gameObject;
            RectTransform window = UIKit.CreatePanel(credits, "Window", UIKit.PanelColor);
            UIKit.Center(window, new Vector2(860f, 780f));
            UIKit.AddVerticalLayout(window, 14f, 40);
            UIKit.CreateText(window, "Debt Dungeon", 56f, TextAlignmentOptions.Center, UIKit.Accent);
            UIKit.CreateText(window, "by Debt Collectors", 28f, TextAlignmentOptions.Center, UIKit.MutedText);
            UIKit.CreateText(window,
                "Christopher Caplinger: team lead, Progression, Core, integration\n" +
                "Gregory Rooney: Floor & Levels\n" +
                "Larry Miller: Faction AI\n" +
                "Matthew Phillips: Player & Combat",
                26f, TextAlignmentOptions.Center, UIKit.TextColor);
            UIKit.CreateText(window,
                "Skill trees and stats adapted from Flow State, a tabletop RPG by Christopher Caplinger\n" +
                "Inspired by Streets of Rogue\n\n" +
                "Font: Pixelify Sans (SIL Open Font License)\n" +
                "Made in Unity 6\n" +
                "Pixel art, sound effects and code support: Claude (Anthropic)\n\n" +
                "Full Sail University, 2026",
                22f, TextAlignmentOptions.Center, UIKit.MutedText);
            _creditsBackButton = UIKit.CreateButton(window, "Back", () => ShowCredits(false), 64f);

            // Options: the shared window with General / Audio / Video / Controls pages (Dec 10)
            _options = new OptionsPanel(background, () => ShowOptions(false));

            // New Game confirmation: shown only when a debt is in progress.
            RectTransform confirm = UIKit.CreatePanel(background, "Confirm New Game", UIKit.Backdrop);
            UIKit.Stretch(confirm);
            _confirmNewGame = confirm.gameObject;
            RectTransform confirmWindow = UIKit.CreatePanel(confirm, "Window", UIKit.PanelColor);
            UIKit.Center(confirmWindow, new Vector2(720f, 440f));
            UIKit.AddVerticalLayout(confirmWindow, 16f, 40);
            UIKit.CreateText(confirmWindow, "Start over?", 56f, TextAlignmentOptions.Center, UIKit.Accent);
            _confirmText = UIKit.CreateText(confirmWindow, string.Empty, 28f, TextAlignmentOptions.Center, UIKit.TextColor);
            UIKit.CreateButton(confirmWindow, "Start Over", StartNewGame, 64f);
            _confirmCancelButton = UIKit.CreateButton(confirmWindow, "Cancel", () => ShowConfirmNewGame(false), 64f);

            // How to Play: the shared window (also used by the pause menu), built last so it sits on top.
            _howToPlay = new HowToPlayPanel(background, () => ShowHowToPlay(false));
        }
    }
}

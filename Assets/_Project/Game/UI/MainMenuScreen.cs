using DebtDungeon.Core;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The title screen: Continue and New Game (both go to character creation), How to Play, Options (master,
    /// music and SFX volume, fullscreen), Credits and Quit. Shows the saved debt; Continue only appears while a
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
        private GameObject _options;
        private GameObject _confirmNewGame;
        private HowToPlayPanel _howToPlay;
        private UnityEngine.UI.Button _continueButton;
        private UnityEngine.UI.Button _newGameButton;
        private UnityEngine.UI.Button _confirmCancelButton;
        private TextMeshProUGUI _debtText;
        private TextMeshProUGUI _confirmText;
        private UnityEngine.UI.Button _howToPlayButton;
        private UnityEngine.UI.Button _optionsButton;
        private UnityEngine.UI.Button _creditsBackButton;
        private UnityEngine.UI.Button _optionsBackButton;
        private UnityEngine.UI.Button _fullscreenButton;
        private TextMeshProUGUI _volumeText;
        private TextMeshProUGUI _musicText;
        private TextMeshProUGUI _sfxText;

        private void Awake()
        {
            if (_gameManager == null)
            {
                _gameManager = GetComponent<GameManager>();
            }

            Build();
            _credits.SetActive(false);
            _options.SetActive(false);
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
                _options.SetActive(false);
                _confirmNewGame.SetActive(false);
                _howToPlay.Hide();
                RefreshDebt();
                SelectFirstButton();
            }
        }

        // The debt line and which start buttons show. Run each time the menu appears, since a run may have
        // changed the debt (or paid it off) since the last time.
        private void RefreshDebt()
        {
            bool hasSave = DebtLedger.HasSave;
            _continueButton.gameObject.SetActive(hasSave);
            _debtText.gameObject.SetActive(hasSave);
            if (hasSave)
            {
                _debtText.text = $"You owe {DebtLedger.Format(DebtLedger.Debt)} gold";
            }
        }

        // Continue when there's a debt to continue, otherwise New Game.
        private void SelectFirstButton()
        {
            UIKit.Select(DebtLedger.HasSave ? _continueButton : _newGameButton);
        }

        // Continue keeps the saved debt. Only the debt is saved, so a run always starts with a new character.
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
                _confirmText.text = $"You owe {owed} gold. A new game replaces that with a fresh debt of {fresh} gold.";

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
            _options.SetActive(visible);
            if (visible)
            {
                RefreshOptions();
            }

            UIKit.Select(visible ? _optionsBackButton : _optionsButton);
        }

        private void ChangeVolume(float step)
        {
            GameSettings.SetMasterVolume(GameSettings.MasterVolume + step);
            RefreshOptions();
        }

        private void ChangeMusic(float step)
        {
            GameSettings.SetMusicVolume(GameSettings.MusicVolume + step);
            RefreshOptions();
        }

        private void ChangeSfx(float step)
        {
            GameSettings.SetSfxVolume(GameSettings.SfxVolume + step);
            RefreshOptions();
        }

        private void ToggleFullscreen()
        {
            GameSettings.SetFullscreen(!GameSettings.Fullscreen);
            RefreshOptions();
        }

        private void RefreshOptions()
        {
            _volumeText.text = $"Master  {Percent(GameSettings.MasterVolume)}";
            _musicText.text = $"Music  {Percent(GameSettings.MusicVolume)}";
            _sfxText.text = $"Sound effects  {Percent(GameSettings.SfxVolume)}";
            UIKit.SetButtonLabel(_fullscreenButton, GameSettings.Fullscreen ? "Fullscreen: On" : "Fullscreen: Off");
        }

        private static string Percent(float volume)
        {
            return Mathf.RoundToInt(volume * 100f) + "%";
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

            RectTransform background = UIKit.CreatePanel(canvas.transform, "Background", new Color(0.07f, 0.07f, 0.08f, 1f));
            UIKit.Stretch(background);

            RectTransform column = UIKit.CreateGroup(background, "Column");
            // Wide enough for the tagline on one line and tall enough for everything, so the layout never has
            // to squeeze a label below its real height (that's what made the tagline overlap Start).
            UIKit.Center(column, new Vector2(960f, 940f));
            UIKit.AddVerticalLayout(column, 22f, 0);

            UIKit.CreateText(column, "Debt Dungeon", 96f, TextAlignmentOptions.Center, UIKit.Accent);
            UIKit.CreateText(column, "Work off what you owe. Try not to die doing it.", 28f, TextAlignmentOptions.Center, UIKit.MutedText);
            _debtText = UIKit.CreateText(column, string.Empty, 32f, TextAlignmentOptions.Center, UIKit.WarningText);
            // The buttons sit in their own group, padded in from the sides so they stay 560 px wide.
            RectTransform buttons = UIKit.CreateGroup(column, "Buttons");
            UIKit.AddVerticalLayout(buttons, 22f, 0).padding = new RectOffset(200, 200, 0, 0);
            _continueButton = UIKit.CreateButton(buttons, "Continue", Continue, 72f);
            _newGameButton = UIKit.CreateButton(buttons, "New Game", NewGame, 72f);
            _howToPlayButton = UIKit.CreateButton(buttons, "How to Play", () => ShowHowToPlay(true), 72f);
            _optionsButton = UIKit.CreateButton(buttons, "Options", () => ShowOptions(true), 72f);
            UIKit.CreateButton(buttons, "Credits", () => ShowCredits(true), 72f);
            UIKit.CreateButton(buttons, "Quit", Quit, 72f);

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

            // Options: same kind of window. Volume uses - / + buttons (like the creator's < / >) so the keyboard works.
            RectTransform options = UIKit.CreatePanel(background, "Options", UIKit.Backdrop);
            UIKit.Stretch(options);
            _options = options.gameObject;
            RectTransform optionsWindow = UIKit.CreatePanel(options, "Window", UIKit.PanelColor);
            UIKit.Center(optionsWindow, new Vector2(680f, 620f));
            UIKit.AddVerticalLayout(optionsWindow, 16f, 40);
            UIKit.CreateText(optionsWindow, "Options", 56f, TextAlignmentOptions.Center, UIKit.Accent);

            _volumeText = CreateVolumeRow(optionsWindow, "Master", ChangeVolume);
            _musicText = CreateVolumeRow(optionsWindow, "Music", ChangeMusic);
            _sfxText = CreateVolumeRow(optionsWindow, "Sound effects", ChangeSfx);

            _fullscreenButton = UIKit.CreateButton(optionsWindow, string.Empty, ToggleFullscreen, 64f);
            UIKit.CreateText(optionsWindow, "More options in Beta.", 22f, TextAlignmentOptions.Center, UIKit.MutedText);
            _optionsBackButton = UIKit.CreateButton(optionsWindow, "Back", () => ShowOptions(false), 64f);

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

        // One "-  Music 60%  +" row. changeBy is called with -0.1 or +0.1.
        private static TextMeshProUGUI CreateVolumeRow(Transform parent, string name, System.Action<float> changeBy)
        {
            RectTransform row = UIKit.CreateGroup(parent, name + " Row");
            UIKit.AddHorizontalLayout(row, 12f, 0);
            UIKit.SetSize(row, 64f);
            UIKit.SetSize(UIKit.CreateButton(row, "-", () => changeBy(-0.1f), 64f), 64f, 80f).flexibleWidth = 0f;
            TextMeshProUGUI text = UIKit.CreateText(row, string.Empty, 30f, TextAlignmentOptions.Center, UIKit.TextColor);
            UIKit.SetSize(UIKit.CreateButton(row, "+", () => changeBy(0.1f), 64f), 64f, 80f).flexibleWidth = 0f;
            return text;
        }
    }
}

using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Runs the game flow in one scene. Owns a GameStateMachine and applies what each state means:
    /// announces it through GameEvents, freezes or unfreezes time, and loads scenes for Start, Retry and Main Menu.
    /// One per scene (MainMenu and Main), with its Start State set to match. No DontDestroyOnLoad and no singleton:
    /// the last announced state carries across scene loads in GameEvents.CurrentGameState.
    /// UI buttons call the public methods.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameManager : MonoBehaviour
    {
        /// <summary>Build index of the MainMenu scene (title and character creation).</summary>
        public const int MainMenuSceneIndex = 0;

        /// <summary>Build index of the Main scene (the dungeon run).</summary>
        public const int MainSceneIndex = 1;

        [Tooltip("MainMenu in the MainMenu scene, Playing in the Main scene.")]
        [SerializeField] private GameState _startState = GameState.MainMenu;

        [Tooltip("Toggles pause while Playing or Paused. Its own action, so it works whatever action maps the player has enabled.")]
        [SerializeField] private InputAction _pauseAction = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");

        // GR Addition
        [Tooltip("The Floor object's FloorBootstrap. Exits on floors before the last build the next floor instead of ending the run.")]
        [SerializeField] private FloorBootstrap _floorRun;

        [Tooltip("Main only. Leave empty to use the RunDebt on this object; the MainMenu scene has none.")]
        [SerializeField] private RunDebt _runDebt;

        private GameStateMachine _machine;

        /// <summary>The state the game is in now.</summary>
        public GameState CurrentState => _machine.Current;

        /// <summary>
        /// True while the equipment station has the game paused. The state is still Paused (so time stops and
        /// Player ignores input), but the pause menu stays hidden and Esc closes the station instead.
        /// </summary>
        public bool IsStationOpen { get; private set; }

        private void Awake()
        {
            _machine = new GameStateMachine(_startState);

            if (_runDebt == null)
            {
                _runDebt = GetComponent<RunDebt>();
            }
        }

        private void OnEnable()
        {
            _machine.StateChanged += OnStateChanged;
            GameEvents.PlayerDied += OnPlayerDied;
            AddPauseKeyP();
            _pauseAction.Enable();
        }

        private void Start()
        {
            // Announce this scene's starting state. The previous state is whatever the last scene announced.
            // Listeners in this scene subscribed in OnEnable, which runs before Start, so they all hear it.
            ApplyTimeScale(_machine.Current);
            GameEvents.RaiseGameStateChanged(GameEvents.CurrentGameState, _machine.Current);
        }

        private void Update()
        {
            // Esc while choosing a new key (Options > Controls) cancels that instead of pausing (Dec 10)
            if (_pauseAction.WasPressedThisFrame() && !KeyBindings.IsUsingEscape)
            {
                TogglePause();
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            PauseWhenLeavingFullscreen();
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // QA sweep (Dec 16, professor's P1 and card "Pressing ESC twice if in full screen"): in a browser the first
        // Esc only takes the page out of fullscreen; the game never hears that key press. So we watch for the
        // page leaving fullscreen and pause then, and one Esc both leaves fullscreen and pauses.
        private bool _wasFullscreen;

        private void PauseWhenLeavingFullscreen()
        {
            bool isFullscreen = Screen.fullScreen;
            if (_wasFullscreen && !isFullscreen && _machine.Current == GameState.Playing)
            {
                TogglePause();
            }

            _wasFullscreen = isFullscreen;
        }
#endif

        // Dec 13 (Chris/Claude): P pauses too. In the browser (WebGL) the first Esc press leaves fullscreen or
        // the pointer lock and never reaches the game. P isn't used by any other action. The action is saved in
        // both scenes with only Esc, so the binding is added here (once) instead of in the Inspector.
        private void AddPauseKeyP()
        {
            const string pKey = "<Keyboard>/p";
            foreach (InputBinding binding in _pauseAction.bindings)
            {
                if (binding.path == pKey)
                {
                    return;
                }
            }
            _pauseAction.AddBinding(pKey);
        }

        private void OnDisable()
        {
            _machine.StateChanged -= OnStateChanged;
            GameEvents.PlayerDied -= OnPlayerDied;
            _pauseAction.Disable();
        }

        /// <summary>Main menu's Start button: go to character creation (same scene).</summary>
        public void OpenCharacterCreation()
        {
            TryChange(GameState.CharacterCreation);
        }

        /// <summary>Creator's Back button: return to the title (same scene).</summary>
        public void BackToTitle()
        {
            TryChange(GameState.MainMenu);
        }

        /// <summary>Creator's Confirm button: start the run by loading the Main scene.</summary>
        public void StartRun()
        {
            if (TryChange(GameState.Playing))
            {
                SceneManager.LoadScene(MainSceneIndex);
            }
        }

        /// <summary>Pause if playing, resume if paused. Any other state ignores it.</summary>
        [ContextMenu("Toggle Pause")]
        public void TogglePause()
        {
            if (IsStationOpen)
            {
                CloseStation();
            }
            else if (_machine.Current == GameState.Playing)
            {
                TryChange(GameState.Paused);
            }
            else if (_machine.Current == GameState.Paused)
            {
                TryChange(GameState.Playing);
            }
        }

        /// <summary>The station screen opens: pause without the pause menu. False if the game isn't Playing.</summary>
        public bool TryOpenStation()
        {
            if (_machine.Current != GameState.Playing)
            {
                return false;
            }

            // Set the flag before the state change, so the pause menu already knows to stay hidden
            // when it hears GameStateChanged.
            IsStationOpen = true;
            if (!TryChange(GameState.Paused))
            {
                IsStationOpen = false;
                return false;
            }

            return true;
        }

        /// <summary>The station screen closes: resume play.</summary>
        public void CloseStation()
        {
            if (!IsStationOpen)
            {
                return;
            }

            IsStationOpen = false;
            if (_machine.Current == GameState.Paused)
            {
                TryChange(GameState.Playing);
            }
        }

        /// <summary>Called by the exit when the player walks into it.</summary>
        [ContextMenu("Report Exit Reached")]
        public void ReportExitReached()
        {
            // Floors 1-2: the exit leads down to the next floor. The last floor's exit ends the run. - GR
            if (_floorRun != null && _floorRun.TryBuildNextFloor())
            {
                return;
            }

            TryChange(GameState.Won);
        }

        /// <summary>Death or results screen's Retry button: a fresh run, by reloading the Main scene.</summary>
        [ContextMenu("Retry")]
        public void Retry()
        {
            if (_machine.Current != GameState.Dead && _machine.Current != GameState.Won)
            {
                return;
            }

            if (TryChange(GameState.Playing))
            {
                SceneManager.LoadScene(MainSceneIndex);
            }
        }

        /// <summary>Pause, death or results screen's Main Menu button.</summary>
        [ContextMenu("Quit To Main Menu")]
        public void QuitToMainMenu()
        {
            if (TryChange(GameState.MainMenu))
            {
                SceneManager.LoadScene(MainMenuSceneIndex);
            }
        }

        private bool TryChange(GameState next)
        {
            if (_machine.TryChangeState(next))
            {
                return true;
            }

            Debug.LogWarning($"Game flow: can't go from {_machine.Current} to {next}.", this);
            return false;
        }

        private void OnStateChanged(GameState previous, GameState current)
        {
            ApplyTimeScale(current);

            // Settle the debt before announcing Won or Dead, so the end screens hear the state change with the
            // debt already updated (listener order between components isn't guaranteed, so we don't rely on it).
            if (_runDebt != null && (current == GameState.Won || current == GameState.Dead))
            {
                _runDebt.Settle(current);
            }

            GameEvents.RaiseGameStateChanged(previous, current);
        }

        private void OnPlayerDied(KillInfo kill)
        {
            TryChange(GameState.Dead);
        }

        /// <summary>QA sweep (Dec 16): game speed while the Tab screen is open (slow motion instead of a pause).</summary>
        public const float MenuSlowMotionScale = 0.3f;

        // Set by SkillScreen while it's open. Static because the screen and this manager don't reference each other.
        private static bool _menuSlowMotion;

        // Physics normally steps every 0.02 s of game time. In slow motion that would be only ~15 steps per real
        // second and movement would look choppy, so the step shrinks with the time scale. This is the normal value.
        private static float _defaultFixedDeltaTime = 0.02f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CaptureTimeDefaults()
        {
            _defaultFixedDeltaTime = Time.fixedDeltaTime;
            _menuSlowMotion = false;
        }

        /// <summary>
        /// QA sweep (Dec 16): SkillScreen calls this when it opens (true) and closes (false). Only applies while
        /// Playing: pause and the end screens still stop time completely.
        /// </summary>
        public static void SetMenuSlowMotion(bool on)
        {
            _menuSlowMotion = on;
            ApplyTimeScale(GameEvents.CurrentGameState);
        }

        private static void ApplyTimeScale(GameState state)
        {
            float scale = 1f;
            if (GameStateMachine.IsTimeFrozen(state))
            {
                scale = 0f;
            }
            else if (_menuSlowMotion && state == GameState.Playing)
            {
                scale = MenuSlowMotionScale;
            }

            Time.timeScale = scale;
            // Time.fixedDeltaTime can't be 0, so a frozen game keeps the normal step (no physics runs anyway).
            Time.fixedDeltaTime = _defaultFixedDeltaTime * (scale > 0f ? scale : 1f);
        }
    }
}

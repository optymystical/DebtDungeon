using DebtDungeon.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The exit the first destroyed spawner leaves behind. The living player stands on it and presses Interact (F) to
    /// go down: GameManager builds the next floor, or ends the run on the last one.
    /// QA fix (card "Next Floor"): it used to fire on touch, so being knocked onto it skipped the floor. Now a
    /// "[F] Descend" prompt ("[F] Escape" on the last floor) fades in while the player stands on it, like chests.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class LevelExit : MonoBehaviour
    {
        private const string InteractActionName = "Player/Interact";
        private const string DescendLabel = "Descend";
        private const string EscapeLabel = "Escape";

        [Header("Prompt")]
        [Tooltip("Where the prompt sits, relative to the exit.")]
        [SerializeField] private Vector2 _promptOffset = new Vector2(0f, 0.85f);
        [SerializeField, Min(0.5f)] private float _promptFontSize = 3f;
        [Tooltip("Seconds for the prompt to fade fully in or out.")]
        [SerializeField, Min(0.01f)] private float _promptFadeSeconds = 0.15f;

        private GameManager _gameManager;
        private InputAction _interactAction;
        private Health _playerOnExit; // null while the player isn't standing on the exit
        private TextMeshPro _prompt;
        private bool _used;

        /// <summary>Called by ExitSpawner right after it creates the exit.</summary>
        public void Initialize(GameManager gameManager)
        {
            _gameManager = gameManager;
        }

        // Runs when the component is first added in the Editor: makes the collider a trigger for you.
        private void Reset()
        {
            GetComponent<Collider2D>().isTrigger = true;
        }

        private void Awake()
        {
            _interactAction = InputSystem.actions.FindAction(InteractActionName);
            if (_interactAction == null)
            {
                Debug.LogError("LevelExit can't find the " + InteractActionName + " input action.", this);
            }

            CreatePrompt();
        }

        private void Update()
        {
            FadePrompt();
            if (_used || _gameManager == null || _playerOnExit == null)
            {
                return;
            }

            bool interactPressed = _interactAction != null && _interactAction.WasPressedThisFrame();
            if (interactPressed && _playerOnExit.IsAlive && GameEvents.CurrentGameState == GameState.Playing)
            {
                // One press, one floor: a held or repeated key can't trigger the exit twice
                _used = true;
                _gameManager.ReportExitReached();
            }
        }

        // Built in code like the chest's prompt, so the exit prefab doesn't need a text child
        private void CreatePrompt()
        {
            GameObject promptObject = new GameObject("Interact Prompt");
            promptObject.transform.SetParent(transform, false);
            promptObject.transform.localPosition = _promptOffset;

            string action = RunSession.IsFinalFloor ? EscapeLabel : DescendLabel;
            _prompt = promptObject.AddComponent<TextMeshPro>();
            _prompt.text = "[" + InteractKey.NameOf(_interactAction) + "] " + action;
            _prompt.fontSize = _promptFontSize;
            _prompt.alignment = TextAlignmentOptions.Center;
            _prompt.fontStyle = FontStyles.Bold;
            _prompt.textWrappingMode = TextWrappingModes.NoWrap;
            _prompt.rectTransform.sizeDelta = new Vector2(4f, 1f);

            // Same sorting layer as the exit's art, drawn above it
            SpriteRenderer art = GetComponentInChildren<SpriteRenderer>();
            if (art != null)
            {
                _prompt.sortingLayerID = art.sortingLayerID;
                _prompt.sortingOrder = art.sortingOrder + 20;
            }

            _prompt.alpha = 0f;
        }

        // Fades in while the player stands on the exit, out when they step off. Unscaled, like the chest prompt.
        private void FadePrompt()
        {
            float target = _playerOnExit != null && !_used ? 1f : 0f;
            _prompt.alpha = Mathf.MoveTowards(_prompt.alpha, target, Time.unscaledDeltaTime / _promptFadeSeconds);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            Health health = PlayerHealthOf(other);
            if (health != null)
            {
                _playerOnExit = health;
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (PlayerHealthOf(other) != null)
            {
                _playerOnExit = null;
            }
        }

        // The player's collider may sit on a child object, so look upward for its Health
        private static Health PlayerHealthOf(Collider2D other)
        {
            Health health = other.GetComponentInParent<Health>();
            return health != null && health.Faction == Faction.Player ? health : null;
        }
    }
}

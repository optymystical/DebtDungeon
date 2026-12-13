using DebtDungeon.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>
    /// A chest on a floor's Chest spawn point. The player opens it with Interact (F) while standing beside it: it pays
    /// its gold through GameEvents.GoldCollected (the HUD and run stats count it) and sometimes holds potions.
    /// Unopened chests pulse so they're easy to spot; opening one gives a quick pop and dims it.
    /// While the player stands beside an unopened chest, a "[F] Open" prompt fades in above it.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class Chest : MonoBehaviour
    {
        private const string InteractActionName = "Player/Interact";

        [Tooltip("The chest's sprite, on a child object so the pulse never resizes the trigger.")]
        [SerializeField] private SpriteRenderer _sprite;

        [Header("Feedback")]
        [Tooltip("How much the unopened chest grows and shrinks, so it catches the eye.")]
        [SerializeField, Min(0f)] private float _pulseAmount = 0.08f;
        [SerializeField, Min(0f)] private float _pulseSpeed = 3f;
        [Tooltip("Size burst when the chest opens, settling back to normal.")]
        [SerializeField, Min(1f)] private float _openPopScale = 1.35f;
        [SerializeField, Min(0.01f)] private float _openPopSeconds = 0.15f;
        [SerializeField] private Color _openedColor = new Color(0.55f, 0.55f, 0.55f);

        [Header("Prompt")]
        [Tooltip("Where the \"[F] Open\" prompt sits, relative to the chest.")]
        [SerializeField] private Vector2 _promptOffset = new Vector2(0f, 0.85f);
        [SerializeField, Min(0.5f)] private float _promptFontSize = 3f;
        [Tooltip("Seconds for the prompt to fade fully in or out.")]
        [SerializeField, Min(0.01f)] private float _promptFadeSeconds = 0.15f;

        private InputAction _interactAction;
        private ChestReward _reward;
        private Transform _visual;
        private Vector3 _visualScale;
        private bool _playerInside;
        private bool _isOpened;
        private SpriteRig2D _rig; // art pass: plays the lid opening, if the prefab has the rig
        private float _popTimer;
        private TextMeshPro _prompt;

        /// <summary>True once the player has opened this chest.</summary>
        public bool IsOpened => _isOpened;
     
        /// <summary>Sets what this chest holds. ChestPlacer calls it right after placing the chest.</summary>
        public void Initialize(ChestReward reward)
        {
            _reward = reward;
        }

        // Runs when the component is first added in the Editor: makes the collider a trigger for you
        private void Reset()
        {
            GetComponent<Collider2D>().isTrigger = true;
        }

        private void Awake()
        {
            _rig = GetComponent<SpriteRig2D>();
            if (_sprite == null)
            {
                Debug.LogError("Chest needs its child SpriteRenderer assigned.", this);
                enabled = false;
                return;
            }

            // With top-down art the rig's child is what you see, so that's what pulses; otherwise the old sprite.
            _visual = _rig != null && _rig.VisualTransform != null ? _rig.VisualTransform : _sprite.transform;
            _visualScale = _visual.localScale;
            _interactAction = InputSystem.actions.FindAction(InteractActionName);
            if (_interactAction == null)
            {
                Debug.LogError("Chest can't find the " + InteractActionName + " input action.", this);
            }

            CreatePrompt();
        }

        private void Update()
        {
            if (_isOpened)
            {
                AnimateOpenPop();
                return;
            }

            Pulse();
            FadePrompt();

            bool interactPressed = _interactAction != null && _interactAction.WasPressedThisFrame();
            if (_playerInside && interactPressed && GameEvents.CurrentGameState == GameState.Playing)
            {
                Open();
            }
        }

        private void Open()
        {
            _isOpened = true;
            _popTimer = 0f;
            _sprite.color = _openedColor;
            _prompt.alpha = 0f; // nothing left to open
            if (_rig != null)
            {
                _rig.PlayAttack(true); // lid opens and stays open
            }

            GameplaySounds.PlayChestOpen(); // the coin sound follows from GoldCollected below

            GameEvents.RaiseGoldCollected(_reward.Gold);
            if (_reward.Potions > 0)
            {
                GameEvents.RaiseSpawnPotion(_reward.Potions, transform.position);
            }

            // Debug-only log (Dec 10): Editor and Development Builds, not release
            if (Debug.isDebugBuild)
            {
                Debug.Log("Chest opened: " + _reward.Gold + " gold" + (_reward.Potions > 0 ? " and "
                    + _reward.Potions + " potion." : "."), this);
            }
        }

        // Grows the unopened chest a little and back, so it stands out on the floor
        private void Pulse()
        {
            float scale = 1f + Mathf.Sin(Time.time * _pulseSpeed) * _pulseAmount;
            _visual.localScale = _visualScale * scale;
        }

        // Builds the prompt in code (like DamageNumbers), so the chest prefab doesn't need a text child.
        private void CreatePrompt()
        {
            GameObject promptObject = new GameObject("Interact Prompt");
            promptObject.transform.SetParent(transform, false);
            promptObject.transform.localPosition = _promptOffset;

            _prompt = promptObject.AddComponent<TextMeshPro>();
            _prompt.text = "[" + GetInteractKeyName() + "] Open";
            _prompt.fontSize = _promptFontSize;
            _prompt.alignment = TextAlignmentOptions.Center;
            _prompt.fontStyle = FontStyles.Bold;
            _prompt.textWrappingMode = TextWrappingModes.NoWrap;
            _prompt.rectTransform.sizeDelta = new Vector2(4f, 1f);

            // Same sorting layer as the chest, drawn above it and anything standing next to it.
            _prompt.sortingLayerID = _sprite.sortingLayerID;
            _prompt.sortingOrder = _sprite.sortingOrder + 20;
            _prompt.alpha = 0f;
        }

        // The key shown in the prompt comes from the Interact action's keyboard binding, so a rebind updates it.
        private string GetInteractKeyName()
        {
            if (_interactAction != null)
            {
                foreach (InputBinding binding in _interactAction.bindings)
                {
                    if (binding.effectivePath.StartsWith("<Keyboard>"))
                    {
                        return InputControlPath.ToHumanReadableString(binding.effectivePath,
                            InputControlPath.HumanReadableStringOptions.OmitDevice);
                    }
                }
            }

            return "F";
        }

        // Fades the prompt in while the player is in range, out when they leave. Unscaled, like TutorialSign.
        private void FadePrompt()
        {
            float target = _playerInside ? 1f : 0f;
            _prompt.alpha = Mathf.MoveTowards(_prompt.alpha, target, Time.unscaledDeltaTime / _promptFadeSeconds);
        }

        // A quick burst that settles to normal size, then this component stops updating
        private void AnimateOpenPop()
        {
            _popTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(_popTimer / _openPopSeconds);
            _visual.localScale = _visualScale * Mathf.Lerp(_openPopScale, 1f, progress);

            if (progress >= 1f)
            {
                enabled = false;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (IsPlayer(other))
            {
                _playerInside = true;
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (IsPlayer(other))
            {
                _playerInside = false;
            }
        }

        // The player's collider may sit on a child object, so look upward for its Health
        private static bool IsPlayer(Collider2D other)
        {
            Health health = other.GetComponentInParent<Health>();
            return health != null && health.Faction == Faction.Player;
        }
    }
}

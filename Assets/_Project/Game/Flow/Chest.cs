using System;
using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>
    /// A chest on a floor's Chest spawn point. The player opens it with Interact (F) while standing beside it: it pays
    /// its gold through GameEvents.GoldCollected (the HUD and run stats count it) and sometimes holds a health potion.
    /// Unopened chests pulse so they're easy to spot; opening one gives a quick pop and dims it.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class Chest : MonoBehaviour
    {
        private const string InteractActionName = "Player/Interact";

        /// <summary>
        /// Raised when an opened chest held a health potion (the parameter is how many). Player's potion system
        /// listens once the Health potion card lands.
        /// </summary>
        public static event Action<int> PotionFound;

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

        private InputAction _interactAction;
        private ChestReward _reward;
        private Transform _visual;
        private Vector3 _visualScale;
        private bool _playerInside;
        private bool _isOpened;
        private float _popTimer;

        /// <summary>True once the player has opened this chest.</summary>
        public bool IsOpened => _isOpened;

        // Domain reload is off (Enter Play Mode Options), so static events must be cleared each time Play starts
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PotionFound = null;
        }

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
            if (_sprite == null)
            {
                Debug.LogError("Chest needs its child SpriteRenderer assigned.", this);
                enabled = false;
                return;
            }

            _visual = _sprite.transform;
            _visualScale = _visual.localScale;
            _interactAction = InputSystem.actions.FindAction(InteractActionName);
            if (_interactAction == null)
            {
                Debug.LogError("Chest can't find the " + InteractActionName + " input action.", this);
            }
        }

        private void Update()
        {
            if (_isOpened)
            {
                AnimateOpenPop();
                return;
            }

            Pulse();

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

            GameEvents.RaiseGoldCollected(_reward.Gold);
            if (_reward.HasPotion)
            {
                PotionFound?.Invoke(1);
            }

            Debug.Log("Chest opened: " + _reward.Gold + " gold" + (_reward.HasPotion ? " and a health potion." : "."), this);
        }

        // Grows the unopened chest a little and back, so it stands out on the floor
        private void Pulse()
        {
            float scale = 1f + Mathf.Sin(Time.time * _pulseSpeed) * _pulseAmount;
            _visual.localScale = _visualScale * scale;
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

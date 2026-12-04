using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Player
{
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Rigidbody2D _rb;
        [SerializeField] private HitFeedback _hitFeedback;
        [SerializeField] private AbilityRunner _abilityRunner;
        [SerializeField] private HealthPotions _healthPotions;

        [Header("Settings")]
        [SerializeField] private float _baseMoveSpeed = 1f;
        [SerializeField] private float _martialMoveSpeed = 1f;
        [SerializeField] private float _magicMoveSpeed = 0.85f;
        [SerializeField] private float _archetypeSpeedMultiplier = 1f;
        [SerializeField] private float _turnSpeed = 1f;
        [SerializeField] private float _dodgeSpeed = 1f;

        [Header("Blink")]
        [Tooltip("Layers that stop a blink. Empty = the Walls layer (set in Awake).")]
        [SerializeField] private LayerMask _blinkBlockers;

        [Tooltip("Radius of the circle swept along the blink path. Keep it just under the collider's inner radius " +
                 "(0.29 for the triangle), so a player touching a wall can still blink away from it.")]
        [SerializeField, Min(0.05f)] private float _blinkClearance = 0.25f;

        // Movement and Camera
        private Vector2 _moveInput;
        private Camera _camera;
        private Vector3 _mouseWorldPos; 
        private Vector2 _mouseDirection;
        // Set through BeginSprint / BeginDodge / EndSprint (called by AbilityRunner), not written directly.
        private bool _isSprinting;
        private bool _isDodgeing;
        private Vector2 _dodgeTarget;

        // Input
        private InputAction _moveAction;
        private InputAction _attackAction;
        private InputAction _ability1Action;
        private InputAction _ability2Action;
        private InputAction _ability3Action;
        private InputAction _ability4Action;
        private InputAction _ability5Action;
        private InputAction _defensiveAction;
        private InputAction _sprintAction;
        private InputAction _interactAction;
        private InputAction _useItemAction;
        private InputAction _openInventoryAction;
        private InputAction _openSkillsAction;
        private InputAction _pauseAction;

        // Burden
        private int _currentBurdenStep = 0;
        public int CurrentBurdenStep => _currentBurdenStep;
        private float _burdenMultiplier = 1f;
        private Archetype _archetype = Archetype.Martial; // set by Game's PlayerBootstrap through SetArchetype

        // Water (from the floor) and status slows (from StatusEffects) are separate, so one never overwrites the other.
        private float _terrainMultiplier = 1f;
        private float _statusSpeedMultiplier = 1f;

        private void Awake()
        {
            _camera = Camera.main;

            if (_blinkBlockers.value == 0)
            {
                _blinkBlockers = LayerMask.GetMask("Walls");
            }
            _moveAction = InputSystem.actions.FindAction("Player/Move");
            _attackAction = InputSystem.actions.FindAction("Player/Attack");
            _ability1Action = InputSystem.actions.FindAction("Player/Ability 1");
            _ability2Action = InputSystem.actions.FindAction("Player/Ability 2");
            _ability3Action = InputSystem.actions.FindAction("Player/Ability 3");
            _ability4Action = InputSystem.actions.FindAction("Player/Ability 4");
            _ability5Action = InputSystem.actions.FindAction("Player/Ability 5");
            _defensiveAction = InputSystem.actions.FindAction("Player/Defensive Ability");
            _sprintAction = InputSystem.actions.FindAction("Player/Sprint");
            _interactAction = InputSystem.actions.FindAction("Player/Interact");
            _useItemAction = InputSystem.actions.FindAction("Player/Use Item");
            _openInventoryAction = InputSystem.actions.FindAction("Player/Open Inventory");
            _openSkillsAction = InputSystem.actions.FindAction("Player/Open Skills");
            _pauseAction = InputSystem.actions.FindAction("Player/Pause");
            _abilityRunner = GetComponent<AbilityRunner>();
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        private void Start()
        {
            // Unlock the cursor to the center of the screen
            Cursor.lockState = CursorLockMode.None;
            // Make the cursor visible  NOT WORKING?
            Cursor.visible = true;

        }

        // Update is called once per frame
        private void Update()
        {
            // Core v1.4: no player input while paused or on the death/results screen.
            if (IsInputBlocked())
            {
                _moveInput = Vector2.zero;
                return;
            }

            GatherInput();
            FaceCursor();
        }

        public void SetArchetype(Archetype archetype)
        {
            _archetype = archetype;
            _archetypeSpeedMultiplier = archetype == Archetype.Magic ? _magicMoveSpeed : _martialMoveSpeed;

            // Burden's effect on speed depends on the archetype, so recompute it in case burden was set first.
            ApplyBurdenSpeed();
        }

        // Blocked only in the frozen states, so sandbox scenes without a GameManager still accept input.
        private bool IsInputBlocked()
        {
            GameState state = GameEvents.CurrentGameState;
            return state == GameState.Paused || state == GameState.Dead || state == GameState.Won || _isSprinting;
        }

        // FixedUpdate is called once per frame
        private void FixedUpdate()
        {
            bool isKnockingBack = _hitFeedback != null && _hitFeedback.IsKnockingBack;
            if (_rb != null && !isKnockingBack && !_isDodgeing)
            {
                _rb.linearVelocity = _moveInput * _baseMoveSpeed * _archetypeSpeedMultiplier * _burdenMultiplier * _terrainMultiplier
                    * _statusSpeedMultiplier;

                // Rotates sprite to face destination while moving
                if (_moveInput != Vector2.zero)
                {
                    Quaternion targetRotation = Quaternion.LookRotation(Vector3.forward, _moveInput);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _turnSpeed * Time.deltaTime);
                }
                _rb.angularVelocity = 0;
            }
            // Dodging (started by AbilityRunner's Sprint method). Moved with the Rigidbody's velocity rather than by
            // setting the position, so the physics engine stops the roll at walls instead of passing through them.
            else if (_isDodgeing && _rb != null)
            {
                Vector2 toTarget = _dodgeTarget - _rb.position;
                float stepThisFrame = _dodgeSpeed * Time.fixedDeltaTime;

                // On the last step, only go as far as the target, so the roll doesn't overshoot it.
                _rb.linearVelocity = toTarget.magnitude <= stepThisFrame
                    ? toTarget / Time.fixedDeltaTime
                    : toTarget.normalized * _dodgeSpeed;
            }
        }

        /// <summary>Called by AbilityRunner when a dodge or blink starts: movement input is ignored until EndSprint.</summary>
        public void BeginSprint()
        {
            _isSprinting = true;
        }

        /// <summary>Called by AbilityRunner for a dodge: rolls toward target (in world space) until EndSprint.</summary>
        public void BeginDodge(Vector2 target)
        {
            _isDodgeing = true;
            _dodgeTarget = target;
        }

        /// <summary>Called by AbilityRunner when the dodge or blink is over: normal movement resumes.</summary>
        public void EndSprint()
        {
            _isSprinting = false;
            _isDodgeing = false;
        }

        // Reacts to keyboard and mouse input
        private void GatherInput()
        {
            // Read Move the same way as every other action (project-wide actions), instead of a
            // PlayerInput component also driving the same asset.
            _moveInput = _moveAction.ReadValue<Vector2>();

            _mouseWorldPos = _camera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            _mouseWorldPos.z = 0;
            _mouseDirection = (_mouseWorldPos - transform.position).normalized;

            // Can the player click left and right mouse button at once?
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                // Not used for now
            }
            else if (_attackAction.WasPressedThisFrame())
            {
                _abilityRunner.TryUseBasicAttack(_mouseDirection);
            }

            // Can the player click a mouse button and any of these keys at once?
            if (_ability1Action.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(1, _mouseDirection);
            }
            else if (_ability2Action.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(2, _mouseDirection);
            }
            else if (_ability3Action.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(3, _mouseDirection);
            }
            else if (_ability4Action.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(4, _mouseDirection);
            }
            else if (_ability5Action.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(5, _mouseDirection);
            }
            else if (_defensiveAction.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(6, _mouseDirection);
            }
            else if (_sprintAction.WasPressedThisFrame())
            {
                _abilityRunner.TryUseAbility(7, _mouseDirection);
            }
            else if (_interactAction.WasPressedThisFrame())
            {
                // Not used for now?
            }
            else if (_useItemAction.WasPressedThisFrame())
            {
                _healthPotions.TryDrinkPotion();
            }
            // Menu keys
            else if (_openInventoryAction.WasPressedThisFrame())
            {
                // Not used for now
            }
            else if (_openSkillsAction.WasPressedThisFrame())
            {
                // Not used for now?
            }
            else if (_pauseAction.WasPressedThisFrame())
            {
                // Not used for now?
            }

            // Scroll through consumables
            Vector2 scroll = Mouse.current.scroll.ReadValue();
            if (scroll.y > 0)
            {
                // Not used for now
            }
            else if (scroll.y < 0)
            {
                // Not used for now
            }
        }

        private void FaceCursor()
        {
            // Rotates sprite to face cursor when stationary
            if (_moveInput == Vector2.zero)
            {
                Quaternion targetRotation = Quaternion.LookRotation(Vector3.forward, _mouseDirection);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _turnSpeed * Time.deltaTime);
            }
        }

        public void SetBurdenSteps(int steps)
        {
            _currentBurdenStep = Mathf.Clamp(steps, 0, 2);
            ApplyBurdenSpeed();
        }

        // Burden rework: burden slows Martial movement only. A Magic character keeps full speed, and its burden
        // lengthens the blink cooldown instead (AbilityRunner reads CurrentBurdenStep for that).
        private void ApplyBurdenSpeed()
        {
            if (_archetype == Archetype.Magic)
            {
                _burdenMultiplier = 1f;
                return;
            }

            // Adjust _burdenMultiplier based on current Burden Step
            switch (_currentBurdenStep)
            {
                case 0:
                    _burdenMultiplier = 1f;
                    break;
                case 1:
                    _burdenMultiplier = 0.9f;
                    break;
                case 2:
                    _burdenMultiplier = 0.8f;
                    break;
            }
        }

        // Speed multiplier from the ground under the player (water). 1 = normal
        public void SetTerrainMultiplier(float multiplier)
        {
            _terrainMultiplier = Mathf.Max(0f, multiplier);
        }

        // Speed multiplier from status effects (Slowed). 1 = normal. Set by StatusEffects
        public void SetStatusSpeedMultiplier(float multiplier)
        {
            _statusSpeedMultiplier = Mathf.Max(0f, multiplier);
        }

        // Teleports the player a distance in direction, stopping short of the first wall in the way.
        // A CircleCast sweeps a circle the size of the player along the path; if it touches a wall, hit.centroid is
        // where the circle's center was at that moment, which is the furthest spot that's still clear.
        public void Blink(Vector2 direction, float distance)
        {
            Vector2 start = transform.position;
            Vector2 landing = start + direction * distance;

            RaycastHit2D hit = Physics2D.CircleCast(start, _blinkClearance, direction, distance, _blinkBlockers);
            if (hit.collider != null)
            {
                landing = hit.centroid;
            }

            // Move both: the transform for this frame, the Rigidbody so physics agrees on the next step.
            transform.position = landing;
            if (_rb != null)
            {
                _rb.position = landing;
            }
        }
    }
}

using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Player
{
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Rigidbody2D _rb;
        [SerializeField] private CircleCollider2D _collider;
        [SerializeField] private HitFeedback _hitFeedback;
        [SerializeField] private AbilityRunner _abilityRunner;
        [SerializeField] private Potions _potions;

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

        [Tooltip("When the full blink distance lands in a wall, step back toward the player this far at a time " +
                 "until there's room to stand.")]
        [SerializeField, Min(0.02f)] private float _blinkSearchStep = 0.1f;

        // The current floor (FloorIntegration hands it over). Lets a blink refuse spots outside the map or in walls.
        private IFloorQuery _floor;

        // Movement and Camera
        private Vector2 _moveInput;
        private Camera _camera;
        private Vector3 _mouseWorldPos; 
        private Vector2 _mouseDirection;

        /// <summary>Art pass (Chris/Claude): direction from the player to the mouse, for facing the top-down sprite.</summary>
        public Vector2 AimDirection => _mouseDirection;
        // Set through BeginSprint / BeginDodge / EndSprint (called by AbilityRunner), not written directly.
        private bool _isSprinting;
        private bool _isDodgeing;
        private Vector2 _dodgeTarget;

        // For Body Slam ability
        private bool _isBodySlamming;
        private int _bodySlamDamage = 0;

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
        private InputAction _useHealthPotionAction;
        private InputAction _useEnergyPotionAction;
        private InputAction _openInventoryAction;
        private InputAction _openSkillsAction;
        private InputAction _pauseAction;

        // Burden
        private int _currentBurdenStep = 0;
        public int CurrentBurdenStep => _currentBurdenStep;
        private Archetype _archetype = Archetype.Martial; // set by Game's PlayerBootstrap through SetArchetype

        // Trudge: while on, burden doesn't slow movement (the steps themselves are untouched)
        private bool _ignoreBurdenSpeed;

        // Each burden step takes 10% off movement speed. Standing in water counts as one more step (see GetBurdenSpeedMultiplier).
        private const float SpeedLostPerBurdenStep = 0.1f;

        // Status slows (from StatusEffects) and Dash are separate multipliers, so one never overwrites the other.
        private float _statusSpeedMultiplier = 1f;
        private float _dashMultiplier = 1f;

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
            _useHealthPotionAction = InputSystem.actions.FindAction("Player/Health Potion");
            _useEnergyPotionAction = InputSystem.actions.FindAction("Player/Energy Potion");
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
        }

        // Blocked only in the frozen states, so sandbox scenes without a GameManager still accept input.
        // QA sweep (Dec 16, Core v1.20): also blocked while a menu over play is open (Tab screen, station), so a
        // click on a menu button doesn't swing the weapon in the background.
        private bool IsInputBlocked()
        {
            GameState state = GameEvents.CurrentGameState;
            return state == GameState.Paused || state == GameState.Dead || state == GameState.Won || _isSprinting ||
                   GameEvents.IsGameplayInputBlocked;
        }

        public void SetIgnoreBurdenSpeed(bool ignore)
        {
            _ignoreBurdenSpeed = ignore;
        }

        // FixedUpdate is called once per frame
        private void FixedUpdate()
        {
            bool isKnockingBack = _hitFeedback != null && _hitFeedback.IsKnockingBack;
            if (_rb != null && !isKnockingBack && !_isDodgeing)
            {
                _rb.linearVelocity = _moveInput * _baseMoveSpeed * _archetypeSpeedMultiplier *
                    GetBurdenSpeedMultiplier() * _statusSpeedMultiplier * _dashMultiplier;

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

        // Used to detect if damage should be dealt to an enemy the player body slams into
        public void BeginBodySlam(int damage)
        {
            _isBodySlamming = true;
            _bodySlamDamage = damage;
        }

        // Dec 13 (Chris/Claude): only living enemies (it used to hit anything with Health, including your own
        // Emplace wall), found from a child collider too, and only once per slam.
        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!_isBodySlamming)
            {
                return;
            }

            Health target = collision.collider.GetComponentInParent<Health>();
            if (target != null && target.IsAlive && target.Faction != Faction.Player)
            {
                _isBodySlamming = false;
                _abilityRunner.BodySlam(target, _bodySlamDamage);
            }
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
            _isBodySlamming = false;
            _bodySlamDamage = 0;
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

            // QA sweep (Dec 16): the old "if left mouse was pressed, do nothing" branch is gone. It ran before the
            // Attack check, so with Attack rebound to left click the press was swallowed and no attack happened.
            if (_attackAction.WasPressedThisFrame())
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
                // Dodge and blink go the way the player is looking, ie toward the mouse.
                Vector2 sprintDirection = _mouseDirection;
                _abilityRunner.TryUseAbility(7, sprintDirection);
            }
            else if (_interactAction.WasPressedThisFrame())
            {
                // Not used for now?
            }
            else if (_useHealthPotionAction.WasPressedThisFrame())
            {
                _potions.TryDrinkPotion(Potions.PotionTypes.Health);
            }
            else if (_useEnergyPotionAction.WasPressedThisFrame())
            {
                _potions.TryDrinkPotion(Potions.PotionTypes.Energy);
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
            // 0-3: Light armor 1, Medium 2, Heavy 3 (Progression's Loadout caps burden at 3 since Dec 9).
            _currentBurdenStep = Mathf.Clamp(steps, 0, 3);
        }

        // Burden rework: burden slows Martial movement only. A Magic character keeps full speed, and its burden
        // lengthens the blink cooldown instead (AbilityRunner reads CurrentBurdenStep for that).
        // Water slows everyone by one more step: a Martial character at 0-3 steps moves at 1-4 steps in water, Magic 0 -> 1.
        // Trudge ignores both (it switches off the burden slowdown).
        private float GetBurdenSpeedMultiplier()
        {
            if (_ignoreBurdenSpeed)
            {
                return 1f;
            }

            int steps = _archetype == Archetype.Magic ? 0 : _currentBurdenStep;
            if (IsInWater())
            {
                steps++;
            }

            return 1f - SpeedLostPerBurdenStep * steps;
        }

        // Water tiles report a move-speed multiplier below 1 (FloorGen's water marker); every other tile reports 1.
        // Only the tile under the player's center counts.
        private bool IsInWater()
        {
            if (_floor == null || _rb == null)
            {
                return false;
            }

            return _floor.GetMoveSpeedMultiplier(_floor.WorldToCell(_rb.position)) < 0.99f;
        }

        // Speed multiplier from status effects (Slowed). 1 = normal. Set by StatusEffects
        public void SetStatusSpeedMultiplier(float multiplier)
        {
            _statusSpeedMultiplier = Mathf.Max(0f, multiplier);
        }

        // Speed multiplier from Dash ability. 1 = normal. Set by Dash's execute.
        public void SetDashMultiplier(float multiplier)
        {
            _dashMultiplier = Mathf.Max(0f, multiplier);
        }

        /// <summary>Game's FloorIntegration calls this when a floor is ready, so blinks know where the floor is.</summary>
        public void SetFloor(IFloorQuery floor)
        {
            _floor = floor;
        }

        // Teleports the player up to distance in direction. Walls in between block it (have to see where you are going),
        // but the landing spot has to have room: if the full distance ends in a wall or off the floor, it steps back toward
        // the player until a spot fits. If nothing in range fits, the player stays put.
        public void Blink(Vector2 direction, float distance)
        {
            Vector2 start = transform.position;
            Vector2 landing = start;

            // Clamp distance so we never pass through a wall
            RaycastHit2D hit = Physics2D.Raycast(start, direction, distance, LayerMask.GetMask("Walls"));
            if (hit.collider != null)
            {
                distance = hit.distance - _collider.bounds.extents.x;
            }

            for (float step = distance; step > 0f; step -= _blinkSearchStep)
            {
                Vector2 spot = start + direction * step;
                if (CanStandAt(spot))
                {
                    landing = spot;
                    break;
                }
            }

            // Move both: the transform for this frame, the Rigidbody so physics agrees on the next step.
            transform.position = landing;
            if (_rb != null)
            {
                _rb.position = landing;
            }
        }

        // A spot fits if a circle the player's size touches no wall collider and (when the floor is known) the center
        // and four edge points of that circle are all on walkable tiles. The tile check catches walls even if their
        // collider is outline-only, and stops a blink across the outer wall into the empty space off the map.
        private bool CanStandAt(Vector2 spot)
        {
            if (Physics2D.OverlapCircle(spot, _blinkClearance, _blinkBlockers) != null)
            {
                return false;
            }

            if (_floor == null)
            {
                return true; // sandbox scenes without a floor: colliders only
            }

            return IsWalkableAt(spot)
                && IsWalkableAt(spot + Vector2.up * _blinkClearance)
                && IsWalkableAt(spot + Vector2.down * _blinkClearance)
                && IsWalkableAt(spot + Vector2.left * _blinkClearance)
                && IsWalkableAt(spot + Vector2.right * _blinkClearance);
        }

        private bool IsWalkableAt(Vector2 worldPoint)
        {
            return _floor.IsWalkable(_floor.WorldToCell(worldPoint));
        }
    }
}

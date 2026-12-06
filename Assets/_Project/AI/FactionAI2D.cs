using DebtDungeon.Core;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SocialPlatforms.Impl;

namespace DebtDungeon.AI
{
    public enum AIState
    {
        Wander,
        Chase,
        Attack,
        Flee,
        Return,
        Rally,
        Raid,
        Investigate
    }

    public enum UnitRole
    {
        Resident,
        Guard
    }


    /// <summary>
    /// State machine that handles faction AI decisions, A* pathing, role leashing, raids, and telegraphed attacks.
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D))]
    public class FactionAI2D : MonoBehaviour
    {
        private const float ScanIntervalSeconds = 0.2f;
        private const int MaxScanColliders = 24;
        private const float RaidArrivalDistance = 2f;

        private Color _baseSpriteColor = Color.white;
        private float _backstepTimer;
        private Vector2 _backstepVelocity;

        [Header("Faction & Masks")]
        [SerializeField] private FactionData _factionData;
        [SerializeField] private LayerMask _targetMask;
        [SerializeField] private LayerMask _obstacleMask;

        [Header("Role & Leash")]
        [SerializeField] private UnitRole _role = UnitRole.Resident;
        [SerializeField] private float _residentLeashDistance = 10f;
        [SerializeField] private float _guardLeashDistance = 4.5f;

        [Header("Pathing")]
        [SerializeField] private float _waypointTolerance = 0.35f;
        [SerializeField] private float _repathThresholdDistance = 2.5f;
        [SerializeField] private float _repathCooldown = 0.4f;
        [SerializeField] private float _cornerAvoidanceRadius = 0.5f;
        [SerializeField] private Vector2 _pauseRange = new Vector2(1.5f, 3.5f);
        [SerializeField] private float _scavengeRadius = 5.0f;

        [Header("Telegraphed Combat")]
        [SerializeField, Range(0.3f, 1.5f)] private float _attackTelegraphDuration = 0.65f;
        [SerializeField] private float _attackCooldown = 1.2f;
        [SerializeField, Range(0f, 0.5f)] private float _fleeHealthThreshold = 0.2f;

        [Header("Spider Tuning")]
        [SerializeField] private float _spiderAmbushBurstSpeedMultiplier = 1.35f;
        [SerializeField] private float _spiderAmbushBurstDuration = 1.5f;
        [SerializeField] private float _spiderFlankWeight = 0.55f;

        [Header("Visuals & Barks")]
        [SerializeField] private Vector3 _barkOffset = new Vector3(0f, 0.85f, 0f);
        [SerializeField] private float _barkCooldownSeconds = 2.5f;       
        [SerializeField] private LineRenderer _trajectoryLine;
        [SerializeField] private GameObject _windupWarningCirclePrefab;

        private float _nextBarkAllowedTime;

        private float _pauseTimer;
        private bool _pauseLook;
        private bool _campPause;
        private GameObject _targetGoldDrop;
        private int _goldBonus;

        private OrcBruteAbility _orcBruteAbility;
        private BroodguardAbility _broodguardAbility;

        public int GoldBonus => _goldBonus;

        private Vector2 _lockedAimPosition;
        private GameObject _activeWindupCircle;
        private Vector2 _investigatePosition;
        private float _investigateTimer;
        private float _ambushBurstTimer;
        private float _flankSign = 1f;

        private const float PlayerCombatPingInterval = 1.0f;
        private float _playerCombatPingTimer;
        private Health _cachedTargetHealth;
        private ICombatState _cachedTargetCombatState;

        private CombatAgent2D _agent;
        private AIState _currentState = AIState.Wander;
        private Health _currentTarget;

        private Vector2 _spawnAnchor;
        private Vector2 _rivalTerritoryOrigin;
        private Vector2 _wanderDestination;
        private Vector2 _rallyPoint;
        private bool _hasSpawnAnchor;
        private bool _isRaiding;
        private bool _isRallying;
        private float _raidSweepTimer;

        private List<Vector2> _waypoints = new List<Vector2>();
        private int _waypointIndex;
        private Vector2 _lastPathTargetPos = new Vector2(float.MaxValue, float.MaxValue);
        private float _repathTimer;
        private float _scanTimer;
        private float _cohesionTimer;
        private Vector2 _cachedCohesion;

        private readonly Collider2D[] _scanBuffer = new Collider2D[MaxScanColliders];
        private ContactFilter2D _targetFilter;

        private float _nextAttackTime;
        private float _telegraphTimer;
        private bool _isTelegraphing;
        private Vector2 _desiredVelocity;

        private IFloorQuery _floor;
        private Func<Vector2Int, bool> _floorWalkableQuery;

        public AIState CurrentState => _currentState;
        public UnitRole Role => _role;
        public bool IsAlive => _agent != null && _agent.IsAlive;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _targetFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            TryGetComponent(out _orcBruteAbility);
            TryGetComponent(out _broodguardAbility);
        }

        private void Start()
        {
            _cohesionTimer = UnityEngine.Random.Range(0f, 0.25f);
            _flankSign = UnityEngine.Random.value < 0.5f ? 1f : -1f;

            if (!_hasSpawnAnchor)
            {
                _spawnAnchor = transform.position;
                _hasSpawnAnchor = true;
            }

            if (_agent.VisualRenderer != null)
            {
                _baseSpriteColor = _agent.VisualRenderer.color;
            }

            _scanTimer = UnityEngine.Random.Range(0f, ScanIntervalSeconds);
            PickNewWanderDestination();
        }

        private void OnEnable()
        {
            if (_agent != null)
            {
                _agent.OnAttackedBy += HandleAttackedBy;
            }

            NoiseEventBus.OnNoiseEmitted += HandleNoiseHeard;
        }

        private void OnDisable()
        {
            if (_agent != null)
            {
                _agent.OnAttackedBy -= HandleAttackedBy;
            }

            NoiseEventBus.OnNoiseEmitted -= HandleNoiseHeard;
            ClearRangedTelegraphs();
        }

        private void HandleNoiseHeard(Vector2 noisePos, float soundRadius)
        {
            if (!IsAlive || _agent.Stats == null || _agent.Stats.HearingRadius <= 0f)
            {
                return;
            }

            // Fearless units (flee threshold <= 0, e.g. Undead phalanx) ignore off-screen noise distractions
            if (_fleeHealthThreshold <= 0f)
            {
                return;
            }

            if (_currentState == AIState.Attack || _currentState == AIState.Chase || _currentState == AIState.Flee)
            {
                return;
            }

            float maxListenDist = Mathf.Min(_agent.Stats.HearingRadius, soundRadius);
            if (Vector2.Distance(transform.position, noisePos) <= maxListenDist)
            {
                _investigatePosition = noisePos;
                _investigateTimer = 4.0f;
                TransitionToState(AIState.Investigate);
                ForceRepath(_investigatePosition);
            }
        }

        public void ConfigureRole(
            UnitRole role,
            Vector2 spawnAnchor,
            LayerMask obstacleMask,
            FactionData factionData = null,
            Vector2 rivalTerritory = default)
        {
            _role = role;
            _spawnAnchor = spawnAnchor;
            _hasSpawnAnchor = true;
            _obstacleMask = obstacleMask;

            if (factionData != null)
            {
                _factionData = factionData;
            }

            _rivalTerritoryOrigin = rivalTerritory;
            PickNewWanderDestination();
        }

        public void SetFloorQuery(IFloorQuery floor)
        {
            _floor = floor;
            if (_floor != null)
            {
                _floorWalkableQuery = _floor.IsWalkable;
            }
        }

        public void SetFloorWalkableQuery(Func<Vector2Int, bool> walkableQuery)
        {
            _floorWalkableQuery = walkableQuery;
        }

        public void TriggerRaidState(Vector2 raidTargetPosition)
        {
            if (!IsAlive)
            {
                return;
            }

            _rivalTerritoryOrigin = raidTargetPosition;
            _isRallying = false;
            _isRaiding = true;
            _isTelegraphing = false;
            _raidSweepTimer = 3.0f;
            TransitionToState(AIState.Raid);
            ForceRepath(raidTargetPosition);
        }

        public void BeginRally(Vector2 rallyPoint)
        {
            if (!IsAlive)
            {
                return;
            }

            _rallyPoint = rallyPoint;
            _isRallying = true;
            _isRaiding = true;
            _isTelegraphing = false;
            TransitionToState(AIState.Rally);
            ForceRepath(rallyPoint);
        }

        /// <summary>
        /// Wrap-up addition (Chris/Claude): drops the current target if it's this one, as if it went out of sight.
        /// The normal state routing picks the next state (Wander / Rally / Raid) on the next update.
        /// Used by Game's showcase ghost mode.
        /// </summary>
        public void ForgetTarget(Health target)
        {
            if (target == null || _currentTarget != target)
            {
                return;
            }

            _currentTarget = null;
            _isTelegraphing = false;
            ClearRangedTelegraphs();
        }

        public void CancelRally()
        {
            if (!IsAlive)
            {
                return;
            }

            EndRaid();
        }

        public bool IsAtRallyPoint(float tolerance = 1.25f)
        {
            return IsAlive && _currentState == AIState.Rally &&
                   Vector2.Distance(transform.position, _rallyPoint) <= tolerance;
        }

        private void Update()
        {
            if (!IsAlive)
            {
                _desiredVelocity = Vector2.zero;
                return;
            }

            _repathTimer -= Time.deltaTime;
            _scanTimer -= Time.deltaTime;

            EvaluateStateTransitions();
            NotifyPlayerInCombat();
            ExecuteStateLogic();
        }

        private void FixedUpdate()
        {
            if (!IsAlive || _agent.Rigidbody == null)
            {
                return;
            }

            if ((_orcBruteAbility != null && _orcBruteAbility.IsBusyWithAbility) || (_broodguardAbility != null && _broodguardAbility.IsLunging))
            {
                return;
            }

            if (_backstepTimer > 0f)
            {
                _backstepTimer -= Time.fixedDeltaTime;
                _agent.Rigidbody.linearVelocity = _backstepVelocity;
                return;
            }

            if (_isTelegraphing)
            {
                _agent.Rigidbody.linearVelocity = Vector2.zero;
                return;
            }

            float tileSpeedMultiplier = 1f;
            if (_floor != null)
            {
                Vector2Int currentCell = _floor.WorldToCell(transform.position);
                tileSpeedMultiplier = _floor.GetMoveSpeedMultiplier(currentCell);
            }

            _agent.Rigidbody.linearVelocity = _desiredVelocity * tileSpeedMultiplier;
        }

        private void EvaluateStateTransitions()
        {
            float healthRatio = _agent.MaxHealth > 0 ? (float)_agent.CurrentHealth / _agent.MaxHealth : 1f;

            // 1. Low-health flee check (only when there is something to flee from)
            bool hasLiveTarget = _currentTarget != null && _currentTarget.IsAlive;
            if (_currentState != AIState.Flee && _currentState != AIState.Raid && healthRatio <= _fleeHealthThreshold && hasLiveTarget)
            {
                _isTelegraphing = false;
                ClearRangedTelegraphs();
                TransitionToState(AIState.Flee);
                return;
            }

            // 1b. While fleeing, skip the other rules until the threat is gone, then head home.
            if (_currentState == AIState.Flee)
            {
                float fleeSightRadius = _agent.Stats != null ? _agent.Stats.SightRadius : 6f;
                bool threatGone = !hasLiveTarget ||
                    Vector2.Distance(transform.position, _currentTarget.transform.position) > fleeSightRadius * 1.3f;

                if (threatGone)
                {
                    _currentTarget = null;
                    TransitionToState(AIState.Return);
                    ForceRepath(_spawnAnchor);
                }

                return;
            }

            // 2. Territory leash check (raiders and rallying units are not leashed until their raid ends)
            bool attackingSpawner = _currentTarget != null && _currentTarget.GetComponent<FactionSpawner2D>() != null;
            if (!_isRaiding && !_isRallying && !attackingSpawner && (_currentState == AIState.Wander || _currentState == AIState.Chase))
            {
                float maxLeash = _role == UnitRole.Guard ? _guardLeashDistance : _residentLeashDistance;
                if (Vector2.Distance(transform.position, _spawnAnchor) > maxLeash)
                {
                    _currentTarget = null;
                    _isTelegraphing = false;
                    ClearRangedTelegraphs();
                    TransitionToState(AIState.Return);
                    ForceRepath(_spawnAnchor);
                    return;
                }
            }

            // 3. Return completion with 60% hysteresis buffer to prevent leash edge freezing
            if (_currentState == AIState.Return)
            {
                float maxLeash = _role == UnitRole.Guard ? _guardLeashDistance : _residentLeashDistance;
                if (Vector2.Distance(transform.position, _spawnAnchor) <= maxLeash * 0.6f)
                {
                    TransitionToState(AIState.Wander);
                    PickNewWanderDestination();
                }

                return;
            }

            // 4. Target acquisition & line-of-sight check
            if (_currentTarget == null || !_currentTarget.IsAlive)
            {
                if (_scanTimer <= 0f)
                {
                    _scanTimer = ScanIntervalSeconds;
                    _currentTarget = ScanForHostileTarget();
                }
            }
            else if (!HasLineOfSight(_currentTarget.transform))
            {
                float sightRadius = _agent.Stats != null ? _agent.Stats.SightRadius : 6f;
                if (Vector2.Distance(transform.position, _currentTarget.transform.position) > sightRadius * 1.3f)
                {
                    _currentTarget = null;
                }
            }

            // 5. Combat vs Rally/Raid/Patrol state routing
            if (_currentTarget != null && _currentTarget.IsAlive)
            {
                float attackRange = _agent.Stats != null ? _agent.Stats.AttackRange : 1.2f;
                float distToTarget = GetDistanceToTarget(_currentTarget);

                if (distToTarget <= attackRange)
                {
                    if (_currentState != AIState.Attack)
                    {
                        TransitionToState(AIState.Attack);
                    }
                }
                else if (_currentState != AIState.Chase && !_isTelegraphing)
                {
                    TransitionToState(AIState.Chase);
                }
            }
            else
            {
                _isTelegraphing = false;
                ClearRangedTelegraphs();
                if (_currentState == AIState.Chase || _currentState == AIState.Attack)
                {
                    if (_isRallying)
                    {
                        TransitionToState(AIState.Rally);
                        ForceRepath(_rallyPoint);
                    }
                    else
                    {
                        TransitionToState(_isRaiding ? AIState.Raid : AIState.Wander);
                    }
                }
            }
        }

        private void ExecuteStateLogic()
        {
            float moveSpeed = _agent.Stats != null ? _agent.Stats.MoveSpeed : 3.5f;

            switch (_currentState)
            {
                case AIState.Wander:
                    // Spiders lurk motionless in ambush until prey enters range or makes noise
                    if (_agent.Faction == Faction.Spider && (_agent.Stats == null || !_agent.Stats.IsRangedKiter))
                    {
                        _desiredVelocity = Vector2.zero;
                        break;
                    }

                    // Goblin gold scavenging
                    if (_agent.Faction == Faction.Goblin && _role == UnitRole.Resident)
                    {
                        if (_targetGoldDrop == null)
                        {
                            _targetGoldDrop = FindNearbyGoldDrop();
                        }

                        if (_targetGoldDrop != null)
                        {
                            UpdatePathfinding(_targetGoldDrop.transform.position);
                            _desiredVelocity = ComputeSmoothSteering() * (moveSpeed * 0.8f);

                            if (Vector2.Distance(transform.position, _targetGoldDrop.transform.position) <= 0.65f)
                            {
                                _goldBonus += 5;
                                Destroy(_targetGoldDrop);
                                _targetGoldDrop = null;
                                TryShowBark(AIBarkType.Rally);
                            }
                            break;
                        }
                    }

                    // Idle pause at destination
                    if (_pauseTimer > 0f)
                    {
                        _pauseTimer -= Time.deltaTime;
                        _desiredVelocity = Vector2.zero;

                        if (_campPause && _agent.VisualRenderer != null)
                        {
                            _agent.VisualRenderer.flipX = (_spawnAnchor.x < transform.position.x);
                        }
                        else if (!_pauseLook && _pauseTimer <= 1.0f && _agent.VisualRenderer != null)
                        {
                            _pauseLook = true;
                            _agent.VisualRenderer.flipX = !_agent.VisualRenderer.flipX;
                        }

                        if (_pauseTimer <= 0f)
                        {
                            PickNewWanderDestination();
                        }
                        break;
                    }

                    // Move toward guard post destination
                    if (Vector2.Distance(transform.position, _wanderDestination) <= 0.6f)
                    {
                        _pauseTimer = UnityEngine.Random.Range(_pauseRange.x, _pauseRange.y);
                        if (_role == UnitRole.Guard)
                        {
                            _pauseTimer += 1.5f;
                        }
                        _pauseLook = false;
                        break;
                    }

                    UpdatePathfinding(_wanderDestination);
                    float wanderScale = _fleeHealthThreshold <= 0f ? 0.55f : 0.65f;
                    _desiredVelocity = ComputeSmoothSteering() * (moveSpeed * wanderScale);
                    break;

                case AIState.Investigate:
                    _investigateTimer -= Time.deltaTime;
                    UpdatePathfinding(_investigatePosition);
                    _desiredVelocity = ComputeSmoothSteering() * (moveSpeed * 0.85f);

                    if (_investigateTimer <= 0f || Vector2.Distance(transform.position, _investigatePosition) <= 0.8f)
                    {
                        TransitionToState(AIState.Wander);
                        PickNewWanderDestination();
                    }
                    break;

                case AIState.Rally:
                    if (Vector2.Distance(transform.position, _rallyPoint) <= 1.0f)
                    {
                        _desiredVelocity = Vector2.zero;
                    }
                    else
                    {
                        UpdatePathfinding(_rallyPoint);
                        _desiredVelocity = ComputeSmoothSteering() * moveSpeed;
                    }
                    break;

                case AIState.Raid:
                    Vector2 raidDest = _rivalTerritoryOrigin != Vector2.zero ? _rivalTerritoryOrigin : _wanderDestination;

                    if (Vector2.Distance(transform.position, raidDest) <= RaidArrivalDistance)
                    {
                        _desiredVelocity = Vector2.zero;
                        _currentTarget = ScanForHostileTarget();
                        if (_currentTarget != null)
                        {
                            break;
                        }

                        _raidSweepTimer -= Time.deltaTime;
                        if (_raidSweepTimer <= 0f)
                        {
                            EndRaid();
                        }
                        break;
                    }

                    UpdatePathfinding(raidDest);
                    _desiredVelocity = ComputeSmoothSteering() * moveSpeed;
                    break;

                case AIState.Return:
                    UpdatePathfinding(_spawnAnchor);
                    _desiredVelocity = ComputeSmoothSteering() * moveSpeed;
                    break;

                case AIState.Chase:
                    if (_currentTarget != null)
                    {
                        if (_ambushBurstTimer > 0f)
                        {
                            _ambushBurstTimer -= Time.deltaTime;
                        }

                        if (_orcBruteAbility != null && _orcBruteAbility.TryStartBullRush(_currentTarget))
                        {
                            break;
                        }

                        if (_broodguardAbility != null && _broodguardAbility.TryLungeOrAcidSlam(_currentTarget))
                        {
                            break;
                        }

                        float effectiveMoveSpeed = _orcBruteAbility != null
                            ? moveSpeed * _orcBruteAbility.SpeedMultiplier
                            : moveSpeed;

                        float dist = Vector2.Distance(transform.position, _currentTarget.transform.position);
                        if (_agent.Stats != null && _agent.Stats.IsRangedKiter && dist < _agent.Stats.MinKeepDistance)
                        {
                            Vector2 retreatDir = ((Vector2)transform.position - (Vector2)_currentTarget.transform.position).normalized;
                            Vector2 kiteTarget = (Vector2)transform.position + retreatDir * 3f;
                            UpdatePathfinding(kiteTarget);
                            _desiredVelocity = ComputeSmoothSteering() * effectiveMoveSpeed;
                        }
                        else
                        {
                            UpdatePathfinding(_currentTarget.transform.position);
                            Vector2 heading = ComputeSmoothSteering();

                            // Spiders circle the flanks of targets slowed by Web Weavers
                            if (_agent.Faction == Faction.Spider &&
                                _currentTarget.TryGetComponent(out StatusEffectReceiver2D targetStatus) &&
                                targetStatus.SpeedMultiplier < 0.99f)
                            {
                                Vector2 toTarget = ((Vector2)_currentTarget.transform.position - (Vector2)transform.position).normalized;
                                Vector2 flankPerp = new Vector2(-toTarget.y, toTarget.x) * _flankSign;
                                heading = (heading + flankPerp * _spiderFlankWeight).normalized;
                            }

                            float burstMult = _ambushBurstTimer > 0f ? _spiderAmbushBurstSpeedMultiplier : 1f;
                            _desiredVelocity = heading * (effectiveMoveSpeed * burstMult);
                        }
                    }
                    break;

                case AIState.Attack:
                    if (_currentTarget != null && !_isTelegraphing && _agent.Stats != null && _agent.Stats.IsRangedKiter)
                    {
                        float dist = Vector2.Distance(transform.position, _currentTarget.transform.position);
                        if (dist < _agent.Stats.MinKeepDistance)
                        {
                            Vector2 retreatDir = ((Vector2)transform.position - (Vector2)_currentTarget.transform.position).normalized;
                            Vector2 kiteTarget = (Vector2)transform.position + retreatDir * 3f;
                            UpdatePathfinding(kiteTarget);
                            _desiredVelocity = ComputeSmoothSteering() * moveSpeed;
                            HandleTelegraphedAttack();
                            break;
                        }
                    }

                    _desiredVelocity = Vector2.zero;
                    HandleTelegraphedAttack();
                    break;

                case AIState.Flee:
                    Vector2 fleeDest;
                    if (_agent.Faction == Faction.Goblin && TryFindNearestAlliedGuardOrBase(out Vector2 rallyBackupPos))
                    {
                        fleeDest = rallyBackupPos;
                    }
                    else
                    {
                        Vector2 threatPos = _currentTarget != null ? (Vector2)_currentTarget.transform.position : _rivalTerritoryOrigin;
                        Vector2 fleeDir = ((Vector2)transform.position - threatPos).normalized;
                        fleeDest = (Vector2)transform.position + fleeDir * 5f;
                    }

                    UpdatePathfinding(fleeDest);
                    _desiredVelocity = ComputeSmoothSteering() * (moveSpeed * 1.15f);
                    break;
            }
        }

        private void HandleTelegraphedAttack()
        {
            if (_currentTarget == null || !_currentTarget.IsAlive)
            {
                _isTelegraphing = false;
                ClearRangedTelegraphs();
                if (_agent.VisualRenderer != null)
                {
                    _agent.VisualRenderer.color = _baseSpriteColor;
                }
                _currentState = _isRallying ? AIState.Rally : (_isRaiding ? AIState.Raid : AIState.Wander);
                return;
            }

            float attackRange = _agent.Stats != null ? _agent.Stats.AttackRange : 1.1f;
            float windupDuration = _agent.Stats != null ? _agent.Stats.AttackWindupSeconds : _attackTelegraphDuration;
            if (_orcBruteAbility != null)
            {
                windupDuration *= _orcBruteAbility.WindupMultiplier;
            }
            float cooldown = _agent.Stats != null ? _agent.Stats.AttackCooldownSeconds : _attackCooldown;
            bool isRanged = _agent.Stats != null && _agent.Stats.IsRangedKiter && _agent.Stats.ProjectilePrefab != null;

            Vector2 toTarget = (Vector2)_currentTarget.transform.position - (Vector2)transform.position;
            float dist = GetDistanceToTarget(_currentTarget);

            if (!_isTelegraphing)
            {
                if (dist > attackRange * 1.15f)
                {
                    _currentState = AIState.Chase;
                    return;
                }

                if (Time.time >= _nextAttackTime)
                {
                    _agent.Rigidbody.linearVelocity = Vector2.zero;
                    _isTelegraphing = true;
                    _telegraphTimer = windupDuration;

                    if (TryGetComponent(out UnitAnimator2D unitAnim))
                    {
                        unitAnim.TriggerAttackAnimation(windupDuration); // art pass: frames spread over the windup
                    }

                    if (_agent.VisualRenderer != null)
                    {
                        _agent.VisualRenderer.color = new Color(1f, 0.65f, 0.2f);
                    }

                    // Wrap-up addition (Chris/Claude): melee attacks show their reach while winding up.
                    // ExecuteCoreCombatAttack hits the target if it's within AttackRange * 1.25, so the ring
                    // is that size. It follows the attacker and is removed by ClearRangedTelegraphs.
                    if (!isRanged && _agent.Stats != null && _agent.Stats.ShowGroundWarningCircle && _windupWarningCirclePrefab != null)
                    {
                        ClearRangedTelegraphs();
                        _activeWindupCircle = Instantiate(_windupWarningCirclePrefab, transform.position, Quaternion.identity, transform);
                        float meleeDiameter = attackRange * 1.25f * 2f;
                        _activeWindupCircle.transform.localScale = new Vector3(meleeDiameter, meleeDiameter, 1f);
                    }

                    if (isRanged)
                    {
                        _lockedAimPosition = _currentTarget.transform.position;

                        if (_agent.Stats.ShowTrajectoryTelegraph && _trajectoryLine != null)
                        {
                            _trajectoryLine.enabled = true;
                            _trajectoryLine.positionCount = 2;
                            _trajectoryLine.SetPosition(0, transform.position);
                            _trajectoryLine.SetPosition(1, _lockedAimPosition);
                        }

                        if (_agent.Stats.ShowGroundWarningCircle && _windupWarningCirclePrefab != null)
                        {
                            _activeWindupCircle = Instantiate(_windupWarningCirclePrefab, _lockedAimPosition, Quaternion.identity);
                            float diameter = Mathf.Max(0.45f, _agent.Stats.AoERadius) * 2f;
                            _activeWindupCircle.transform.localScale = new Vector3(diameter, diameter, 1f);
                        }
                    }
                }
                return;
            }

            _agent.Rigidbody.linearVelocity = Vector2.zero;
            _telegraphTimer -= Time.deltaTime;

            if (isRanged && _trajectoryLine != null && _trajectoryLine.enabled)
            {
                _trajectoryLine.SetPosition(0, transform.position);
            }

            if (_telegraphTimer <= 0f)
            {
                _isTelegraphing = false;
                _nextAttackTime = Time.time + cooldown;

                // Art pass (Chris/Claude): the windup is over, so play the release frames.
                if (TryGetComponent(out UnitAnimator2D releaseAnim))
                {
                    releaseAnim.TriggerAttackRelease();
                }
                ClearRangedTelegraphs();

                if (_agent.VisualRenderer != null)
                {
                    _agent.VisualRenderer.color = _baseSpriteColor;
                }

                if (isRanged)
                {
                    GameObject projObj = Instantiate(_agent.Stats.ProjectilePrefab, transform.position, Quaternion.identity);
                    if (projObj.TryGetComponent(out TelegraphedProjectile2D proj))
                    {
                        proj.Initialize(
                            transform.position,
                            _lockedAimPosition,
                            gameObject,
                            _agent.Faction,
                            _agent.Stats,
                            _targetMask,
                            _obstacleMask);
                    }

                    NoiseEventBus.EmitNoise(transform.position, 6.5f);
                }
                else if (dist <= attackRange * 1.35f)
                {
                    if (_orcBruteAbility != null)
                    {
                        _orcBruteAbility.ExecuteOverheadCleave(toTarget);
                    }
                    else
                    {
                        ExecuteCoreCombatAttack();
                    }

                    float backstepDist = _agent.Stats != null ? _agent.Stats.PostAttackBackstepDistance : 0f;
                    float backstepDur = _agent.Stats != null ? _agent.Stats.PostAttackBackstepDuration : 0.25f;
                    if (backstepDist > 0.01f && backstepDur > 0.01f)
                    {
                        Vector2 awayDir = dist > 0.01f ? -toTarget.normalized : -((Vector2)transform.up);
                        _backstepVelocity = awayDir * (backstepDist / backstepDur);
                        _backstepTimer = backstepDur;
                    }
                }
            }
        }

        private void ClearRangedTelegraphs()
        {
            if (_trajectoryLine != null)
            {
                _trajectoryLine.enabled = false;
            }

            if (_activeWindupCircle != null)
            {
                Destroy(_activeWindupCircle);
                _activeWindupCircle = null;
            }
        }

        private void TryShowBark(AIBarkType barkType, bool bypassCooldown = false)
        {
            if (!bypassCooldown && Time.time < _nextBarkAllowedTime)
            {
                return;
            }

            _nextBarkAllowedTime = Time.time + _barkCooldownSeconds;
            AIBarkPopup.Spawn(transform.position + _barkOffset, barkType);
        }

        private void ExecuteCoreCombatAttack()
        {
            if (_agent.VisualRenderer != null)
            {
                _agent.VisualRenderer.color = _baseSpriteColor;
            }

            if (_currentTarget == null || !_currentTarget.IsAlive)
            {
                return;
            }

            float attackRange = _agent.Stats != null ? _agent.Stats.AttackRange : 1.2f;
            float dist = GetDistanceToTarget(_currentTarget);

            if (dist > attackRange * 1.25f)
            {
                return;
            }

            int accuracy = _agent.Stats != null ? _agent.Stats.Accuracy : CombatRules.BaseAccuracy;
            // Wrap-up change (Chris/Claude, Core v1.7): roll against the target so its defenses (Close Quarters) count.
            HitResult hitResult = CombatRules.RollHitAgainst(accuracy, _currentTarget, true);

            if (hitResult == HitResult.Miss)
            {
                return;
            }

            int baseDamage = _agent.Stats != null ? _agent.Stats.AttackDamage : 8;
            int finalDamage = CombatRules.GetDamage(baseDamage, hitResult);
            DamageType damageType = _agent.Stats != null ? _agent.Stats.DamageType : DamageType.Physical;
            bool isCritical = hitResult == HitResult.Critical;

            if (_currentTarget.TryGetComponent(out CombatAgent2D targetAgent))
            {
                float knockback = _agent.Stats != null ? _agent.Stats.KnockbackForce : 5f;
                Vector2 hitDir = ((Vector2)_currentTarget.transform.position - (Vector2)transform.position).normalized;
                targetAgent.QueueKnockback(hitDir, knockback);
            }

            DamageInfo damageInfo = new DamageInfo(finalDamage, damageType, gameObject, _agent.Faction, isCritical);
            _currentTarget.TakeDamage(damageInfo);

            NoiseEventBus.EmitNoise(transform.position, 7.5f);
        }

        private void HandleAttackedBy(GameObject attackerObj)
        {
            if (!IsAlive || attackerObj == null)
            {
                return;
            }

            Health attackerHealth = attackerObj.GetComponentInParent<Health>();
            if (attackerHealth == null || !attackerHealth.IsAlive)
            {
                return;
            }

            if (attackerHealth.Faction == _agent.Faction)
            {
                return;
            }

            if (_currentTarget == null || attackerHealth.Faction == Faction.Player)
            {
                _currentTarget = attackerHealth;
                if (_currentState != AIState.Attack && _currentState != AIState.Flee)
                {
                    TransitionToState(AIState.Chase);
                    ForceRepath(attackerHealth.transform.position);
                }
            }
        }

        private Health ScanForHostileTarget()
        {
            float sightRadius = _agent.Stats != null ? _agent.Stats.SightRadius : 6f;
            _targetFilter.useLayerMask = _targetMask.value != 0;
            _targetFilter.layerMask = _targetMask;

            int hitCount = Physics2D.OverlapCircle(transform.position, sightRadius, _targetFilter, _scanBuffer);

            Health bestTarget = null;
            float bestScore = float.MinValue;
            bool isControlWeaver = _agent.Stats != null && _agent.Stats.IsRangedKiter;            

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = _scanBuffer[i];
                if (col == null || col.gameObject == gameObject)
                {
                    continue;
                }

                Health candidate = col.GetComponentInParent<Health>();
                if (candidate == null || candidate == _agent.Health || !candidate.IsAlive)
                {
                    continue;
                }

                if (!IsHostileTo(candidate.Faction) || !HasLineOfSight(candidate.transform))
                {
                    continue;
                }

                float dist = Vector2.Distance(transform.position, candidate.transform.position);
                float score = (sightRadius - dist) * 2.0f;

                // Bonus for finishing off wounded targets (< 40% HP)
                if (candidate.MaxHealth > 0 && (float)candidate.CurrentHealth / candidate.MaxHealth <= 0.4f)
                {
                    score += 4.5f;
                }

                // Deprioritize static spawners when active enemy fighters are nearby
                if (candidate.GetComponent<FactionSpawner2D>() != null)
                {
                    score -= 3.5f;
                }

                // Control/ranged kiters prefer un-slowed targets to spread crowd control
                if (isControlWeaver && candidate.TryGetComponent(out StatusEffectReceiver2D status) && status.SpeedMultiplier < 0.99f)
                {
                    score -= 5.0f;
                }

                if (_agent.Faction == Faction.Spider && !isControlWeaver &&
                    candidate.TryGetComponent(out StatusEffectReceiver2D preyStatus) && preyStatus.SpeedMultiplier < 0.99f)
                {
                    score += 8.0f;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestTarget = candidate;
                }
            }

            return bestTarget;
        }

        private bool IsHostileTo(Faction otherFaction)
        {
            if (_factionData != null)
            {
                return _factionData.IsHostile(_agent.Faction, otherFaction);
            }

            if (_agent.Faction == otherFaction)
            {
                return false;
            }

            return _agent.Faction == Faction.Player || otherFaction == Faction.Player ||
                   (_agent.Faction == Faction.Goblin && otherFaction == Faction.Spider) ||
                   (_agent.Faction == Faction.Spider && otherFaction == Faction.Goblin);
        }

        private void NotifyPlayerInCombat()
        {
            if ((_currentState != AIState.Chase && _currentState != AIState.Attack) ||
                _currentTarget == null ||
                !_currentTarget.IsAlive ||
                _currentTarget.Faction != Faction.Player)
            {
                _playerCombatPingTimer = 0f;
                return;
            }

            _playerCombatPingTimer -= Time.deltaTime;
            if (_playerCombatPingTimer > 0f)
            {
                return;
            }

            _playerCombatPingTimer = PlayerCombatPingInterval;

            if (_cachedTargetHealth != _currentTarget)
            {
                _cachedTargetHealth = _currentTarget;
                _cachedTargetCombatState = _currentTarget.GetComponentInParent<ICombatState>();
            }

            _cachedTargetCombatState?.MarkInCombat();
        }

        private bool HasLineOfSight(Transform targetTransform)
        {
            if (targetTransform == null)
            {
                return false;
            }

            Vector2 origin = transform.position;
            Vector2 dir = (Vector2)targetTransform.position - origin;
            RaycastHit2D hit = Physics2D.Raycast(origin, dir.normalized, dir.magnitude, _obstacleMask);
            if (hit.collider == null)
            {
                return true;
            }

            return hit.collider.transform.IsChildOf(targetTransform);
        }

        private float GetDistanceToTarget(Health target)
        {
            if (target == null)
            {
                return float.MaxValue;
            }

            Collider2D targetCol = target.GetComponent<Collider2D>();
            Vector2 targetPoint = targetCol != null
                ? targetCol.ClosestPoint(transform.position)
                : (Vector2)target.transform.position;

            return Vector2.Distance(transform.position, targetPoint);
        }

        private void UpdatePathfinding(Vector2 destination)
        {
            float targetDelta = Vector2.Distance(destination, _lastPathTargetPos);

            if ((targetDelta >= _repathThresholdDistance || _waypoints == null || _waypointIndex >= _waypoints.Count) && _repathTimer <= 0f)
            {
                ForceRepath(destination);
            }
        }

        private void ForceRepath(Vector2 destination)
        {
            _repathTimer = _repathCooldown;
            _lastPathTargetPos = destination;
            _waypoints = Pathfinding2D.FindPath(transform.position, destination, _obstacleMask, _floorWalkableQuery);
            _waypointIndex = 0;
        }

        private Vector2 ComputeSmoothSteering()
        {
            if (_waypoints == null || _waypointIndex >= _waypoints.Count)
            {
                return Vector2.zero;
            }

            Vector2 currentPos = transform.position;
            Vector2 nextWaypoint = _waypoints[_waypointIndex];

            if (Vector2.Distance(currentPos, nextWaypoint) <= _waypointTolerance)
            {
                _waypointIndex++;
                if (_waypointIndex >= _waypoints.Count)
                {
                    return Vector2.zero;
                }

                nextWaypoint = _waypoints[_waypointIndex];
            }

            Vector2 desiredHeading = (nextWaypoint - currentPos).normalized;

            if (_currentState == AIState.Wander || _currentState == AIState.Chase)
            {
                Vector2 cohesion = ComputePackCohesionSteering();
                if (cohesion != Vector2.zero)
                {
                    desiredHeading = (desiredHeading + cohesion).normalized;
                }
            }

            Collider2D nearbyWall = Physics2D.OverlapCircle(currentPos, _cornerAvoidanceRadius, _obstacleMask);
            if (nearbyWall != null)
            {
                Vector2 closestWallPoint = nearbyWall.ClosestPoint(currentPos);
                Vector2 pushAway = (currentPos - closestWallPoint).normalized;
                desiredHeading = (desiredHeading + pushAway * 0.45f).normalized;
            }

            return desiredHeading;
        }

        private Vector2 ComputePackCohesionSteering()
        {
            if (_agent.Stats == null || _agent.Stats.PackCohesionWeight <= 0f)
            {
                return Vector2.zero;
            }

            _cohesionTimer = 0.25f;
            float radius = _agent.Stats.PackCohesionRadius;
            _targetFilter.useLayerMask = _targetMask.value != 0;
            _targetFilter.layerMask = _targetMask;

            int hitCount = Physics2D.OverlapCircle(transform.position, radius, _targetFilter, _scanBuffer);

            Vector2 centerOfMass = Vector2.zero;
            int allyCount = 0;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = _scanBuffer[i];
                if (col == null || col.gameObject == gameObject)
                {
                    continue;
                }

                Health ally = col.GetComponentInParent<Health>();
                if (ally != null && ally.IsAlive && ally.Faction == _agent.Faction)
                {
                    centerOfMass += (Vector2)ally.transform.position;
                    allyCount++;
                }
            }

            if (allyCount == 0)
            {
                _cachedCohesion = Vector2.zero;
                return _cachedCohesion;
            }

            centerOfMass /= allyCount;
            Vector2 toPack = centerOfMass - (Vector2)transform.position;

            _cachedCohesion = toPack.magnitude < 1.4f
                ? Vector2.zero
                : toPack.normalized * _agent.Stats.PackCohesionWeight;

            return _cachedCohesion;
        }

        private void PickNewWanderDestination()
        {
            _campPause = false;

            if (_role == UnitRole.Guard)
            {
                Vector2 postOffset = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(0.8f, 2.0f);
                _wanderDestination = _spawnAnchor + postOffset;
                return;
            }

            // 35% chance for Residents to gather near their spawner hut/nest and face inward
            if (UnityEngine.Random.value < 0.35f)
            {
                Vector2 campRing = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(1.4f, 2.4f);
                _wanderDestination = _spawnAnchor + campRing;
                _campPause = true;
                return;
            }

            float wanderRadius = _residentLeashDistance * 0.7f;
            _wanderDestination = _spawnAnchor + UnityEngine.Random.insideUnitCircle * wanderRadius;
        }

        private GameObject FindNearbyGoldDrop()
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _scavengeRadius);
            GameObject closest = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] != null && hits[i].name.IndexOf("Gold", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    float dist = Vector2.Distance(transform.position, hits[i].transform.position);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        closest = hits[i].gameObject;
                    }
                }
            }

            return closest;
        }

        private bool TryFindNearestAlliedGuardOrBase(out Vector2 backupPos)
        {
            backupPos = _spawnAnchor;
            float bestDist = float.MaxValue;
            bool found = false;

            int hitCount = Physics2D.OverlapCircle(transform.position, 14f, _targetFilter, _scanBuffer);
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = _scanBuffer[i];
                if (col == null || col.gameObject == gameObject)
                {
                    continue;
                }

                if (col.TryGetComponent(out FactionAI2D allyAI) && allyAI.IsAlive &&
                    allyAI.Role == UnitRole.Guard && allyAI.GetComponent<Health>()?.Faction == _agent.Faction)
                {
                    float dist = Vector2.Distance(transform.position, allyAI.transform.position);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        backupPos = allyAI.transform.position;
                        found = true;
                    }
                }
            }

            return found || _hasSpawnAnchor;
        }

        private void EndRaid()
        {
            _isRallying = false;
            _isRaiding = false;
            _desiredVelocity = Vector2.zero;
            TransitionToState(AIState.Return);
            ForceRepath(_spawnAnchor);
        }

        private void TransitionToState(AIState newState)
        {
            if (_currentState == newState)
            {
                return;
            }

            AIState previousState = _currentState;
            _currentState = newState;

            if (_agent != null && _agent.VisualRenderer != null && !_isTelegraphing)
            {
                _agent.VisualRenderer.color = Color.white;
            }

            switch (newState)
            {
                case AIState.Chase:
                    if (previousState == AIState.Wander || previousState == AIState.Investigate)
                    {
                        TryShowBark(AIBarkType.Alert);

                        if (_agent.Faction == Faction.Goblin)
                        {
                            NoiseEventBus.EmitNoise(transform.position, 6.5f);
                        }
                        else if (_agent.Faction == Faction.Spider)
                        {
                            _ambushBurstTimer = _spiderAmbushBurstDuration;
                        }
                    }
                    break;
                case AIState.Investigate:
                    TryShowBark(AIBarkType.Investigate);
                    break;
                case AIState.Flee:
                    TryShowBark(AIBarkType.Flee, bypassCooldown: true);
                    break;
                case AIState.Rally:
                    if (previousState == AIState.Wander)
                    {
                        TryShowBark(AIBarkType.Rally);
                    }
                    break;
                case AIState.Return:
                    if (previousState == AIState.Chase || previousState == AIState.Investigate)
                    {
                        TryShowBark(AIBarkType.Confused);
                    }
                    break;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (_agent == null)
            {
                _agent = GetComponent<CombatAgent2D>();
            }

            Vector3 currentPos = transform.position;

            if (_agent != null && _agent.Stats != null)
            {
                Gizmos.color = new Color(1f, 0.92f, 0.016f, 0.25f);
                Gizmos.DrawWireSphere(currentPos, _agent.Stats.SightRadius);
            }

            if (_currentTarget != null && _currentTarget.IsAlive)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(currentPos, _currentTarget.transform.position);
            }

            if (_waypoints != null && _waypoints.Count > 0)
            {
                Gizmos.color = Color.green;
                Vector3 lastNode = currentPos;

                for (int i = _waypointIndex; i < _waypoints.Count; i++)
                {
                    Vector3 nextNode = _waypoints[i];
                    Gizmos.DrawLine(lastNode, nextNode);
                    Gizmos.DrawWireSphere(nextNode, 0.14f);
                    lastNode = nextNode;
                }
            }

            string targetName = _currentTarget != null ? _currentTarget.name : "None";
            string stateLabel = $"[{_role} | {_currentState}]\nTarget: {targetName}";

            GUIStyle labelStyle = new GUIStyle();
            labelStyle.normal.textColor = (_factionData != null && _agent != null)
                ? _factionData.GetDebugColor(_agent.Faction)
                : Color.white;
            labelStyle.fontSize = 11;
            labelStyle.fontStyle = FontStyle.Bold;
            labelStyle.alignment = TextAnchor.MiddleCenter;

            UnityEditor.Handles.Label(currentPos + Vector3.up * 0.9f, stateLabel, labelStyle);
        }
#endif
    }
}

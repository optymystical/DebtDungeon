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
        Investigate,
        Search
    }

    public enum UnitRole
    {
        Resident,
        Guard
    }

    /// <summary>
    /// QoL pass (Chris/Claude, Dec 6): which chunks a unit patrols once the floor exists.
    /// Territory = all of its faction's Minor and Major chunks (common units).
    /// Stronghold = its faction's Major chunks only (elites: the two stronger types).
    /// Wilds = Neutral chunks (stray encounters from a faction that has no territory on this floor).
    /// </summary>
    public enum PatrolScope
    {
        Territory,
        Stronghold,
        Wilds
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

        /// <summary>Hook for audio systems (e.g. Chris's alert SFX) when any enemy spots the player.</summary>
        public static event Action<FactionAI2D, Vector2> OnPlayerSpotted;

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

        [Header("Floor 1 Pacing & Search")]
        [Tooltip("Multiplier applied to Chase speed (set to 0.75 on Floor 1 by FactionFloorDirector).")]
        [SerializeField, Range(0.4f, 1.5f)] private float _chaseSpeedMultiplier = 1f;
        [Tooltip("How long an enemy searches the player's last seen position after losing line of sight.")]
        [SerializeField, Min(0.5f)] private float _searchDuration = 3.0f;

        [Header("Performance (30 FPS WebGL & Beta Pass)")]
        [Tooltip("Units beyond this distance from the player update AI less frequently.")]
        [SerializeField, Min(6f)] private float _nearPlayerActiveRadius = 15f;
        [Tooltip("AI think interval (seconds) when out of player sight/range.")]
        [SerializeField, Range(0.1f, 0.5f)] private float _distantTickInterval = 0.25f;
        [Tooltip("Skip A* pathfinding and use fast wall-feeler steering (auto-enabled on Spiderlings).")]
        [SerializeField] private bool _useSimpleSteering;

        [Header("Pathing")]
        [SerializeField] private float _waypointTolerance = 0.35f;
        [SerializeField] private float _repathThresholdDistance = 2.5f;
        [SerializeField] private float _repathCooldown = 0.4f;
        [SerializeField] private float _cornerAvoidanceRadius = 0.5f;
        [SerializeField] private Vector2 _pauseRange = new Vector2(1.5f, 3.5f);
        [SerializeField] private float _scavengeRadius = 5.0f;

        [Header("Territory Patrol (used once the floor exists)")]
        [Tooltip("Seconds a unit waits at each patrol stop before walking to the next.")]
        [SerializeField, Min(0f)] private float _patrolPauseSeconds = 5f;
        [Tooltip("The wait varies by up to this much either way, so a group doesn't move in lockstep.")]
        [SerializeField, Min(0f)] private float _patrolPauseVariance = 1f;
        [Tooltip("Melee spiders wait this long at a stop instead: they lie in ambush.")]
        [SerializeField, Min(0f)] private float _ambushPauseSeconds = 15f;
        [Tooltip("Stops are picked within this many chunks of the unit when possible, so patrols stay local.")]
        [SerializeField, Min(0)] private int _patrolChunkReach = 1;
        [Tooltip("A stop closer than this is skipped, so every leg is a real walk.")]
        [SerializeField, Min(0f)] private float _minPatrolLeg = 3f;
        [Tooltip("If a unit gets no closer to its stop for this long (caught on a corner), it picks another stop.")]
        [SerializeField, Min(0.5f)] private float _stuckSeconds = 3f;

        [Header("Crowding and Ally Alerts (QoL pass)")]
        [Tooltip("Units steer apart from other units closer than this, so packs don't jam in doorways.")]
        [SerializeField, Min(0.1f)] private float _separationRadius = 0.9f;
        [Tooltip("How strongly units steer apart (0 = not at all).")]
        [SerializeField, Min(0f)] private float _separationWeight = 0.8f;
        [Tooltip("If a unit moves at under 30% of its intended speed for this long, it's blocked and side-steps.")]
        [SerializeField, Min(0.05f)] private float _blockedSeconds = 0.35f;
        [Tooltip("How long a side-step lasts.")]
        [SerializeField, Min(0.05f)] private float _sidestepSeconds = 0.5f;
        [Tooltip("A unit pushed further than this from its next waypoint (knockback, a hop) plans a new path.")]
        [SerializeField, Min(0.5f)] private float _offPathDistance = 1.5f;
        [Tooltip("Body radius used to check a hit-and-run hop for walls.")]
        [SerializeField, Min(0.05f)] private float _bodyRadius = 0.35f;

        [Header("Chasing (Dec 6 fix)")]
        [Tooltip("While the unit can still see who it's chasing, its leash is this many times longer.")]
        [SerializeField, Min(1f)] private float _visibleChaseLeashMultiplier = 2f;
        [Tooltip("After giving up a chase at the leash, the unit ignores that target for this long (unless hit).")]
        [SerializeField, Min(0f)] private float _giveUpIgnoreSeconds = 5f;

        [Header("Raids (Dec 6 fix)")]
        [Tooltip("Once raiders reach the target they roam around it this long, fighting what they find, then go home.")]
        [SerializeField, Min(1f)] private float _raidSweepSeconds = 20f;
        [Tooltip("How far from the raid target the roaming stops can be (tiles).")]
        [SerializeField, Min(1f)] private float _raidSweepRadius = 6f;
        [Tooltip("When a unit is hit, same-faction units this close who can see it join the fight.")]
        [SerializeField, Min(0f)] private float _allyAlertRadius = 7f;

        [Header("Spider Ambush Stealth (melee spiders only)")]
        [Tooltip("A melee spider standing still this long blends in: Game's fog of war hides it until the player is close.")]
        [SerializeField, Min(0f)] private float _camouflageDelay = 1.5f;
        [Tooltip("While blended in, the spider only springs on targets this close (its ambush range).")]
        [SerializeField, Min(0.5f)] private float _ambushTriggerRadius = 2.2f;
        [Tooltip("The player can see a blended-in spider from this close: one step before its ambush range.")]
        [SerializeField, Min(0.5f)] private float _camouflageRevealRadius = 3.5f;

        [Header("Telegraphed Combat")]
        [SerializeField, Range(0.3f, 1.5f)] private float _attackTelegraphDuration = 0.65f;
        [SerializeField] private float _attackCooldown = 1.2f;
        [SerializeField, Range(0f, 0.5f)] private float _fleeHealthThreshold = 0.2f;

        [Header("Flee Recovery")]
        [SerializeField, Min(1f)] private float _fleeDuration = 3.2f;
        private float _fleeTimer;
        private Vector2 _fleeDestination;
        private bool _hasFleeDestination;

        [Header("Spider Tuning")]
        [SerializeField] private float _spiderAmbushBurstSpeedMultiplier = 1.35f;
        [SerializeField] private float _spiderAmbushBurstDuration = 1.5f;
        [SerializeField] private float _spiderFlankWeight = 0.55f;

        [Header("Visuals & Barks")]
        [SerializeField] private Vector3 _barkOffset = new Vector3(0f, 0.85f, 0f);
        [SerializeField] private float _barkCooldownSeconds = 2.5f;
        [SerializeField] private LineRenderer _trajectoryLine; // old thin aim line; replaced by AttackTelegraph2D, kept hidden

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
        private Vector2 _lockedAttackDir;           // melee direction, fixed when the windup starts (Orc cleave cone)
        private AttackTelegraph2D _activeTelegraph; // the warning shown during the current windup
        private Health _ignoredTarget;              // the target this unit last gave up chasing
        private float _ignoreTargetUntil;
        private Vector2 _investigatePosition;
        private float _investigateTimer;
        private Vector2 _lastKnownTargetPos;
        private float _searchTimer;
        private bool _searchLookedLeft;
        private float _ambushBurstTimer;
        private float _flankSign = 1f;
        private float _distantAiTimer;
        private float _wallFlipCooldown;

        private const float PlayerCombatPingInterval = 1.0f;
        private float _playerCombatPingTimer;
        private Health _cachedTargetHealth;
        private ICombatState _cachedTargetCombatState;

        private CombatAgent2D _agent;
        private StatusEffectReceiver2D _status;   // Dec 13: cached so Chilled can slow attacks without GetComponent per frame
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
        private bool _raidArrived;          // reached the raid target and is now sweeping round it
        private Vector2 _raidSweepPoint;    // current roaming stop near the target
        private float _raidSweepLegTimer;   // gives up on a stop it can't reach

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

        // Territory patrol (QoL pass). _patrolCells = the chunk cells this unit may patrol, built once per floor.
        private PatrolScope _patrolScope = PatrolScope.Territory;
        private readonly List<Vector2Int> _patrolCells = new List<Vector2Int>();
        private Vector2 _engageAnchor;           // where the unit left its patrol to chase, investigate or raid
        private float _bestDistanceToStop = float.MaxValue;
        private float _stuckTimer;
        private float _stillTimer;               // how long the unit has stood still on patrol (spider stealth)
        private float _blockedTimer;             // how long the unit has been pushing without moving
        private float _sidestepTimer;            // > 0 while side-stepping around a blocker
        private float _spawnGraceTimer;

        public AIState CurrentState => _currentState;
        public UnitRole Role => _role;
        public PatrolScope Scope => _patrolScope;

        /// <summary>The unit's stats (UnitConfig), so the director can tell commons from elites.</summary>
        public UnitConfig Stats => _agent != null ? _agent.Stats : null;

        // True once the unit has a floor and chunks to patrol. Sandbox scenes without a floor keep Larry's
        // original spawn-radius wandering.
        private bool UsesTerritoryPatrol => _floor != null && _patrolCells.Count > 0;

        // The point leash and Return are measured from. Patrolling units roam the whole territory, so distance
        // from where they spawned means nothing; they're leashed to where they left their patrol instead.
        private Vector2 LeashAnchor => UsesTerritoryPatrol ? _engageAnchor : _spawnAnchor;

        /// <summary>
        /// QoL pass: a melee spider that has stood still on patrol for _camouflageDelay is blended in. Game's fog of
        /// war hides it from the player unless they're within CamouflageRevealRadius; it attacks inside its
        /// (smaller) ambush range. Moving, chasing or being hit ends it.
        /// </summary>
        public bool IsCamouflaged => IsAmbusher && _currentState == AIState.Wander && _stillTimer >= _camouflageDelay;
        public float CamouflageRevealRadius => _camouflageRevealRadius;

        // Melee spiders lie in ambush at their stops; ranged spiders patrol like everyone else.
        private bool IsAmbusher => _agent != null && _agent.Faction == Faction.Spider
                                   && (_agent.Stats == null || !_agent.Stats.IsRangedKiter);
        public bool IsAlive => _agent != null && _agent.IsAlive;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            EnsureValidObstacleMask();

            if (TryGetComponent(out SpiderlingGrowth _))
            {
                _useSimpleSteering = true;
            }

            _targetFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            TryGetComponent(out _orcBruteAbility);
            TryGetComponent(out _broodguardAbility);
            if (!TryGetComponent(out _status))
            {
                _status = gameObject.AddComponent<StatusEffectReceiver2D>();
            }
        }

        private void EnsureValidObstacleMask()
        {
            if (_obstacleMask.value == 0)
            {
                int mask = LayerMask.GetMask("Wall", "Walls", "Obstacle", "Obstacles", "Default");
                if (mask != 0)
                {
                    _obstacleMask = mask;
                }
            }
        }

        public void ResetForPool()
        {
            _currentState = AIState.Wander;
            _currentTarget = null;
            _ignoredTarget = null;
            _ignoreTargetUntil = 0f;
            _isRaiding = false;
            _isRallying = false;
            _raidArrived = false;
            _isTelegraphing = false;
            _telegraphTimer = 0f;
            _backstepTimer = 0f;
            _desiredVelocity = Vector2.zero;
            _waypoints.Clear();
            _waypointIndex = 0;
            _lastPathTargetPos = new Vector2(float.MaxValue, float.MaxValue);
            _distantAiTimer = UnityEngine.Random.Range(0f, _distantTickInterval);
            _fleeTimer = 0f;
            _hasFleeDestination = false;

            _blockedTimer = 0f;
            _sidestepTimer = 0f;
            _stuckTimer = 0f;
            _repathTimer = 0f;
            _stillTimer = 0f;
            _pauseTimer = 0f;
            _wallFlipCooldown = 0f;
            _spawnGraceTimer = 0.5f;



            ClearRangedTelegraphs();

            // QA sweep (Dec 16, Chris/Claude): forget the floor too. A pooled unit lives in the DontDestroyOnLoad
            // pool between uses, so after a Retry or a new run it still pointed at the last run's FloorQuery, whose
            // tilemap was destroyed with that scene (MissingReferenceException in FixedUpdate). Spawners call
            // SetFloorQuery right after Spawn, so the unit gets the current floor; one that doesn't is left with
            // none, like a newly created unit.
            _floor = null;
            _floorWalkableQuery = null;
        }

        private void Start()
        {
            _spawnGraceTimer = 0.5f;
            _cohesionTimer = UnityEngine.Random.Range(0f, 0.25f);
            _distantAiTimer = UnityEngine.Random.Range(0f, _distantTickInterval);
            _flankSign = UnityEngine.Random.value < 0.5f ? 1f : -1f;

            if (!_hasSpawnAnchor)
            {
                _spawnAnchor = transform.position;
                _hasSpawnAnchor = true;
            }

            _engageAnchor = _spawnAnchor;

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
            _engageAnchor = spawnAnchor;
            _hasSpawnAnchor = true;

            if (obstacleMask.value != 0)
            {
                _obstacleMask = obstacleMask;
            }
            EnsureValidObstacleMask();

            if (factionData != null)
            {
                _factionData = factionData;
            }

            _rivalTerritoryOrigin = rivalTerritory;
            PickNewWanderDestination();
        }

        public void SetChaseSpeedMultiplier(float multiplier)
        {
            _chaseSpeedMultiplier = Mathf.Clamp(multiplier, 0.4f, 1.5f);
        }

        public void SetSimpleSteering(bool enabled)
        {
            _useSimpleSteering = enabled;
        }

        /// <summary>The floor this unit was given, or null. Lets abilities check tiles before spawning.</summary>
        public IFloorQuery Floor => _floor;

        public void SetFloorQuery(IFloorQuery floor)
        {
            _floor = floor;
            if (_floor != null)
            {
                _floorWalkableQuery = _floor.IsWalkable;
            }

            RebuildPatrolCells();
        }

        /// <summary>
        /// QoL pass: which chunks this unit patrols. The director calls it after spawning (elites get Stronghold,
        /// stray neutral encounters get Wilds); everyone else keeps the default, Territory.
        /// </summary>
        public void SetPatrolScope(PatrolScope scope)
        {
            _patrolScope = scope;
            RebuildPatrolCells();
            if (_currentState == AIState.Wander)
            {
                PickNewWanderDestination();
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
            _raidSweepTimer = _raidSweepSeconds;
            _raidArrived = false;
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

        private bool IsNearPlayer()
        {
            if (!PlayerFlowField.HasValidPlayer)
            {
                return true;
            }

            float maxDistSq = _nearPlayerActiveRadius * _nearPlayerActiveRadius;
            return ((Vector2)transform.position - PlayerFlowField.PlayerPosition).sqrMagnitude <= maxDistSq;
        }

        private void Update()
        {
            if (!IsAlive)
            {
                _desiredVelocity = Vector2.zero;
                return;
            }

            // Units out of player sight/range update AI decisions at 4 Hz instead of 60 Hz
            bool nearPlayer = IsNearPlayer() || _currentState == AIState.Attack || _isTelegraphing;
            float dt = Time.deltaTime;

            if (!nearPlayer)
            {
                _distantAiTimer -= dt;
                if (_distantAiTimer > 0f)
                {
                    return;
                }

                dt = _distantTickInterval;
                _distantAiTimer = _distantTickInterval;
            }

            _repathTimer -= dt;
            _scanTimer -= dt;

            EvaluateStateTransitions();
            NotifyPlayerInCombat(dt);
            ExecuteStateLogic(dt);

            // Stealth clock: counts while the unit stands still on patrol, resets the moment it moves or engages
            bool standingStill = _currentState == AIState.Wander && _desiredVelocity.sqrMagnitude < 0.01f;
            _stillTimer = standingStill ? _stillTimer + dt : 0f;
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
                if (_backstepTimer <= 0f)
                {
                    RequestRepath(); // the hop moved it off its path; plan from where it landed
                }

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

        private void LateUpdate()
        {
            if (gameObject.name.Contains("GoblinKing"))
            {
                Debug.Log($"[GK-Late] vel={_agent.Rigidbody.linearVelocity}");
            }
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
                _fleeTimer -= Time.deltaTime;
                float fleeSightRadius = _agent.Stats != null ? _agent.Stats.SightRadius : 6f;
                bool threatGone = !hasLiveTarget ||
                    Vector2.Distance(transform.position, _currentTarget.transform.position) > fleeSightRadius * 1.3f;

                if (threatGone || _fleeTimer <= 0f)
                {
                    _currentTarget = null;
                    _hasFleeDestination = false;
                    TransitionToState(AIState.Wander);
                    PickNewWanderDestination();
                }

                return;
            }

            // 2. Territory leash check (raiders and rallying units are not leashed until their raid ends)
            bool attackingSpawner = _currentTarget != null && _currentTarget.GetComponent<FactionSpawner2D>() != null;
            // A patrolling unit walking its territory is never leashed; only a chase is (QoL pass).
            bool patrolWalk = UsesTerritoryPatrol && _currentState == AIState.Wander;
            if (!_isRaiding && !_isRallying && !attackingSpawner && !patrolWalk
                && (_currentState == AIState.Wander || _currentState == AIState.Chase))
            {
                float maxLeash = _role == UnitRole.Guard ? _guardLeashDistance : _residentLeashDistance;

                // Dec 6 fix: a unit that can still see its target keeps chasing a while longer. Before, a chase that
                // crossed the leash gave up, walked back a few tiles, spotted the player again and chased again:
                // the "toward you, back, toward you" shamble.
                bool chasingInSight = _currentState == AIState.Chase && hasLiveTarget && HasLineOfSight(_currentTarget.transform);
                if (chasingInSight)
                {
                    maxLeash *= _visibleChaseLeashMultiplier;
                }

                if (Vector2.Distance(transform.position, LeashAnchor) > maxLeash)
                {
                    // ...and once it does give up, it doesn't turn straight back for the same target
                    if (hasLiveTarget)
                    {
                        _ignoredTarget = _currentTarget;
                        _ignoreTargetUntil = Time.time + _giveUpIgnoreSeconds;
                    }

                    _currentTarget = null;
                    _isTelegraphing = false;
                    ClearRangedTelegraphs();
                    TransitionToState(AIState.Return);
                    ForceRepath(LeashAnchor);
                    return;
                }
            }

            // 3. Return completion with 60% hysteresis buffer to prevent leash edge freezing
            if (_currentState == AIState.Return)
            {
                float maxLeash = _role == UnitRole.Guard ? _guardLeashDistance : _residentLeashDistance;
                if (Vector2.Distance(transform.position, LeashAnchor) <= maxLeash * 0.6f)
                {
                    TransitionToState(AIState.Wander);
                    PickNewWanderDestination();
                }

                return;
            }

            // 4. Target acquisition & strict wall line-of-sight check
            if (_currentTarget == null || !_currentTarget.IsAlive)
            {
                if (_scanTimer <= 0f)
                {
                    _scanTimer = ScanIntervalSeconds;
                    _currentTarget = ScanForHostileTarget();

                    // A blended-in spider ignores prey outside its ambush range, so the player can spot it
                    // first by moving carefully (Chris, Dec 6)
                    if (_currentTarget != null && IsCamouflaged
                        && Vector2.Distance(transform.position, _currentTarget.transform.position) > _ambushTriggerRadius)
                    {
                        _currentTarget = null;
                    }
                }
            }
            else if (HasLineOfSight(_currentTarget.transform))
            {
                // Keep updating last seen position while target is visible
                _lastKnownTargetPos = _currentTarget.transform.position;
            }
            else
            {
                // Lost sight behind a wall or out of range: move to Search state at last seen position
                Vector2 lostPos = _lastKnownTargetPos != Vector2.zero
                    ? _lastKnownTargetPos
                    : (Vector2)_currentTarget.transform.position;

                _currentTarget = null;
                _isTelegraphing = false;
                ClearRangedTelegraphs();

                if (!_isRallying && !_isRaiding)
                {
                    _lastKnownTargetPos = lostPos;
                    _searchTimer = _searchDuration;
                    _searchLookedLeft = false;
                    TransitionToState(AIState.Search);
                    ForceRepath(_lastKnownTargetPos);
                    return;
                }
            }

            // 5. Combat vs Search/Rally/Raid/Patrol state routing
            if (_currentTarget != null && _currentTarget.IsAlive)
            {
                _lastKnownTargetPos = _currentTarget.transform.position;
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
            else if (_currentState != AIState.Search)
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

        private void ExecuteStateLogic(float dt)
        {
            float moveSpeed = _agent.Stats != null ? _agent.Stats.MoveSpeed : 3.5f;

            switch (_currentState)
            {
                case AIState.Wander:
                    // Spiders lurk motionless in ambush until prey enters range or makes noise.
                    // With a territory patrol they walk between ambush spots instead (long waits at each stop).
                    if (IsAmbusher && !UsesTerritoryPatrol)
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
                            _desiredVelocity = SteerToward(_targetGoldDrop.transform.position, dt) * (moveSpeed * 0.8f);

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
                        _pauseTimer -= dt;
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
                        if (UsesTerritoryPatrol)
                        {
                            float baseWait = IsAmbusher ? _ambushPauseSeconds : _patrolPauseSeconds;
                            _pauseTimer = Mathf.Max(0f, baseWait + UnityEngine.Random.Range(-_patrolPauseVariance, _patrolPauseVariance));
                        }
                        else
                        {
                            _pauseTimer = UnityEngine.Random.Range(_pauseRange.x, _pauseRange.y);
                            if (_role == UnitRole.Guard)
                            {
                                _pauseTimer += 1.5f;
                            }
                        }

                        _pauseLook = false;
                        break;
                    }

                    if (UsesTerritoryPatrol && IsStuckOnPatrol(dt))
                    {
                        PickNewWanderDestination(); // caught on a corner or an unreachable stop: try another
                        break;
                    }

                    float wanderScale = _fleeHealthThreshold <= 0f ? 0.55f : 0.65f;
                    _desiredVelocity = SteerToward(_wanderDestination, dt) * (moveSpeed * wanderScale);
                    break;

                case AIState.Search:
                    _searchTimer -= dt;
                    if (Vector2.Distance(transform.position, _lastKnownTargetPos) > 0.75f)
                    {
                        _desiredVelocity = SteerToward(_lastKnownTargetPos, dt) * (moveSpeed * _chaseSpeedMultiplier * 0.9f);
                    }
                    else
                    {
                        // Reached last seen spot: pause and look around briefly before giving up
                        _desiredVelocity = Vector2.zero;
                        if (_agent.VisualRenderer != null && !_searchLookedLeft && _searchTimer <= _searchDuration * 0.5f)
                        {
                            _searchLookedLeft = true;
                            _agent.VisualRenderer.flipX = !_agent.VisualRenderer.flipX;
                        }
                    }

                    if (_searchTimer <= 0f)
                    {
                        TransitionToState(AIState.Return);
                        ForceRepath(LeashAnchor);
                    }
                    break;

                case AIState.Investigate:
                    _investigateTimer -= dt;
                    _desiredVelocity = SteerToward(_investigatePosition, dt) * (moveSpeed * 0.85f);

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
                        _desiredVelocity = SteerToward(_rallyPoint, dt) * moveSpeed;
                    }
                    break;

                case AIState.Raid:
                    Vector2 raidDest = _rivalTerritoryOrigin != Vector2.zero ? _rivalTerritoryOrigin : _wanderDestination;

                    if (!_raidArrived && Vector2.Distance(transform.position, raidDest) <= RaidArrivalDistance)
                    {
                        _raidArrived = true;
                        _raidSweepPoint = raidDest;
                        _raidSweepLegTimer = 0f;
                    }

                    // Dec 6 fix: raiders used to stand at the target for 3 s, see nobody, and go home, so a raid
                    // rarely showed up in enemy territory. Now they roam stops round the target for _raidSweepSeconds.
                    // Anything hostile they see is picked up by the normal target scan in EvaluateStateTransitions,
                    // and they come back to the sweep after each fight.
                    if (_raidArrived)
                    {
                        _raidSweepTimer -= dt;
                        if (_raidSweepTimer <= 0f)
                        {
                            EndRaid();
                            break;
                        }

                        _raidSweepLegTimer += dt;
                        if (Vector2.Distance(transform.position, _raidSweepPoint) <= 1f || _raidSweepLegTimer > 6f)
                        {
                            _raidSweepPoint = PickRaidSweepPoint(raidDest);
                            _raidSweepLegTimer = 0f;
                        }

                        _desiredVelocity = SteerToward(_raidSweepPoint, dt) * (moveSpeed * 0.8f);
                        break;
                    }

                    _desiredVelocity = SteerToward(raidDest, dt) * moveSpeed;
                    break;

                case AIState.Return:
                    _desiredVelocity = SteerToward(LeashAnchor, dt) * moveSpeed;
                    break;

                case AIState.Chase:
                    if (_currentTarget != null)
                    {
                        if (_ambushBurstTimer > 0f)
                        {
                            _ambushBurstTimer -= dt;
                        }

                        if (_orcBruteAbility != null && _orcBruteAbility.TryStartBullRush(_currentTarget))
                        {
                            break;
                        }

                        if (_broodguardAbility != null && _broodguardAbility.TryLungeOrAcidSlam(_currentTarget))
                        {
                            break;
                        }

                        float effectiveMoveSpeed = (_orcBruteAbility != null
                            ? moveSpeed * _orcBruteAbility.SpeedMultiplier
                            : moveSpeed) * _chaseSpeedMultiplier;

                        float dist = Vector2.Distance(transform.position, _currentTarget.transform.position);
                        if (_agent.Stats != null && _agent.Stats.IsRangedKiter && dist < _agent.Stats.MinKeepDistance)
                        {
                            Vector2 retreatDir = ((Vector2)transform.position - (Vector2)_currentTarget.transform.position).normalized;
                            Vector2 kiteTarget = (Vector2)transform.position + retreatDir * 3f;
                            _desiredVelocity = SteerToward(kiteTarget, dt) * effectiveMoveSpeed;
                        }
                        else
                        {
                            Vector2 heading = ComputeChaseHeading(_currentTarget, dt);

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
                            _desiredVelocity = SteerToward(kiteTarget, dt) * (moveSpeed * _chaseSpeedMultiplier);
                            HandleTelegraphedAttack(dt);
                            break;
                        }
                    }

                    _desiredVelocity = Vector2.zero;
                    HandleTelegraphedAttack(dt);
                    break;

                case AIState.Flee:
                    if (!_hasFleeDestination || Vector2.Distance(transform.position, _fleeDestination) <= 0.6f)
                    {
                        if (_agent.Faction == Faction.Goblin && TryFindNearestAlliedGuardOrBase(out Vector2 rallyBackupPos))
                        {
                            _fleeDestination = rallyBackupPos;
                        }
                        else
                        {
                            Vector2 threatPos = _currentTarget != null ? (Vector2)_currentTarget.transform.position : _rivalTerritoryOrigin;
                            _fleeDestination = PickWalkableFleePoint(threatPos);
                        }

                        _hasFleeDestination = true;
                    }

                    _desiredVelocity = SteerToward(_fleeDestination, dt) * (moveSpeed * 1.15f);
                    break;
            }
        }

        private Vector2 SteerToward(Vector2 destination, float dt)
        {
            if (_useSimpleSteering && _currentState != AIState.Flee)
            {
                return ComputeSimpleSteering(destination, dt);
            }

            UpdatePathfinding(destination);
            return ComputeSmoothSteering(dt);
        }

        // Fast direct steering with wall feelers (used by Spiderlings instead of A*)
        private Vector2 ComputeSimpleSteering(Vector2 destination, float dt)
        {
            if (_wallFlipCooldown > 0f)
            {
                _wallFlipCooldown -= dt;
            }

            Vector2 currentPos = transform.position;
            Vector2 toDest = destination - currentPos;
            if (toDest.sqrMagnitude < 0.0025f)
            {
                return Vector2.zero;
            }

            Vector2 dir = toDest.normalized;
            if (_obstacleMask.value != 0 && Physics2D.CircleCast(currentPos, _bodyRadius, dir, 0.9f, _obstacleMask))
            {
                Vector2 leftProbe = Quaternion.Euler(0f, 0f, 45f * _flankSign) * dir;
                Vector2 rightProbe = Quaternion.Euler(0f, 0f, -45f * _flankSign) * dir;

                if (!Physics2D.CircleCast(currentPos, _bodyRadius, leftProbe, 0.9f, _obstacleMask))
                {
                    dir = leftProbe;
                }
                else if (!Physics2D.CircleCast(currentPos, _bodyRadius, rightProbe, 0.9f, _obstacleMask))
                {
                    dir = rightProbe;
                }
                else
                {
                    if (_wallFlipCooldown <= 0f)
                    {
                        _flankSign = -_flankSign;
                        _wallFlipCooldown = 0.45f;
                    }

                    dir = Quaternion.Euler(0f, 0f, 90f * _flankSign) * dir;
                }
            }

            return ApplyCrowdAvoidance(currentPos, dir, dt);
        }

        private void HandleTelegraphedAttack(float dt)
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

            // Dec 13 (Chill, Core v1.19): a Chilled unit winds up and recovers more slowly (1 = normal).
            float attackTimeMultiplier = _status != null ? _status.AttackTimeMultiplier : 1f;
            windupDuration *= attackTimeMultiplier;
            cooldown *= attackTimeMultiplier;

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

                    _lockedAttackDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : (Vector2)transform.up;
                    if (isRanged)
                    {
                        _lockedAimPosition = _currentTarget.transform.position;
                    }

                    ShowWindupTelegraph(windupDuration, attackRange, isRanged);
                }
                return;
            }

            _agent.Rigidbody.linearVelocity = Vector2.zero;
            _telegraphTimer -= dt;

            if (_telegraphTimer <= 0f)
            {
                _isTelegraphing = false;
                _nextAttackTime = Time.time + cooldown;

                // Art pass (Chris/Claude): the windup is over, so play the release frames.
                if (TryGetComponent(out UnitAnimator2D releaseAnim))
                {
                    releaseAnim.TriggerAttackRelease();
                }
                ReleaseWindupTelegraph(isRanged);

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
                else if (_orcBruteAbility != null)
                {
                    // The cleave hits whoever is inside the cone it showed, even if its target stepped back
                    _orcBruteAbility.ExecuteOverheadCleave(_lockedAttackDir);
                }
                else if (dist <= attackRange * 1.35f)
                {
                    ExecuteCoreCombatAttack();

                    float backstepDist = _agent.Stats != null ? _agent.Stats.PostAttackBackstepDistance : 0f;
                    float backstepDur = _agent.Stats != null ? _agent.Stats.PostAttackBackstepDuration : 0.25f;
                    if (backstepDist > 0.01f && backstepDur > 0.01f)
                    {
                        Vector2 awayDir = dist > 0.01f ? -toTarget.normalized : -((Vector2)transform.up);

                        // QoL pass: hop somewhere clear. Straight back if possible, otherwise angled away; if every
                        // direction is walled in, skip the hop rather than grind into the wall.
                        if (TryFindClearBackstep(awayDir, backstepDist, out Vector2 clearDir))
                        {
                            _backstepVelocity = clearDir * (backstepDist / backstepDur);
                            _backstepTimer = backstepDur;
                        }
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

            if (_activeTelegraph != null)
            {
                _activeTelegraph.Cancel();
                _activeTelegraph = null;
            }
        }

        // Telegraph pass (Chris/Claude, Dec 6). Each attack shows its real hit area, filling up over the windup:
        // - basic melee: a circle of AttackRange * 1.25 round the attacker (ExecuteCoreCombatAttack's reach)
        // - Orc Brute: a cone in the locked direction, the exact area ExecuteOverheadCleave hits
        // - straight shots (rock, skull): a strip from the attacker to past the aim point
        // - lobbed shots (web): a circle where it lands, still filling while the shot is in the air
        private void ShowWindupTelegraph(float windupDuration, float attackRange, bool isRanged)
        {
            ClearRangedTelegraphs();
            UnitConfig stats = _agent.Stats;
            if (stats == null)
            {
                return;
            }

            Vector2 origin = transform.position;

            if (!isRanged)
            {
                if (_orcBruteAbility != null)
                {
                    _activeTelegraph = AttackTelegraph2D.Cone(origin, _lockedAttackDir, _orcBruteAbility.CleaveReach,
                        _orcBruteAbility.CleaveConeAngle, windupDuration, transform);
                }
                else if (stats.ShowGroundWarningCircle)
                {
                    _activeTelegraph = AttackTelegraph2D.Circle(origin, attackRange * 1.25f, windupDuration, transform);
                }

                return;
            }

            TelegraphedProjectile2D shot = stats.ProjectilePrefab.GetComponent<TelegraphedProjectile2D>();
            bool isLobbed = shot != null && !shot.IsDirectLine;
            Vector2 toAim = _lockedAimPosition - origin;

            if (isLobbed)
            {
                if (stats.ShowGroundWarningCircle && stats.AoERadius > 0.05f)
                {
                    // The fill should finish when the shot lands: windup + flight time (distance / speed)
                    float flightSeconds = toAim.magnitude / Mathf.Max(1f, stats.ProjectileSpeed);
                    _activeTelegraph = AttackTelegraph2D.Circle(_lockedAimPosition, stats.AoERadius, windupDuration + flightSeconds);
                }
            }
            else if (stats.ShowTrajectoryTelegraph)
            {
                // A straight shot flies past the aim point until it hits something, so the strip runs a little beyond
                float width = shot != null ? shot.CollisionRadius * 2f : 0.4f;
                float length = toAim.magnitude + 1.5f;
                _activeTelegraph = AttackTelegraph2D.Line(origin, toAim, length, Mathf.Max(0.3f, width), windupDuration);
            }
        }

        // The windup ended and the attack went off. A lobbed shot's landing circle keeps filling until it lands
        // (it removes itself); everything else flashes now.
        private void ReleaseWindupTelegraph(bool isRanged)
        {
            if (_trajectoryLine != null)
            {
                _trajectoryLine.enabled = false;
            }

            if (_activeTelegraph == null)
            {
                return;
            }

            TelegraphedProjectile2D shot = isRanged && _agent.Stats != null && _agent.Stats.ProjectilePrefab != null
                ? _agent.Stats.ProjectilePrefab.GetComponent<TelegraphedProjectile2D>()
                : null;
            bool isLobbed = shot != null && !shot.IsDirectLine;

            if (!isLobbed)
            {
                _activeTelegraph.Complete();
            }

            _activeTelegraph = null; // no longer ours to cancel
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
                _lastKnownTargetPos = attackerHealth.transform.position;
                _ignoredTarget = null; // hitting it brings it back, even right after a give-up
                if (_currentState != AIState.Attack && _currentState != AIState.Flee)
                {
                    TransitionToState(AIState.Chase);
                    ForceRepath(attackerHealth.transform.position);
                }
            }

            AlertNearbyAllies(attackerHealth);
        }

        // QoL pass: being hit calls for help. Same-faction units within _allyAlertRadius that can see this unit
        // turn on the attacker. One hop only: an alerted ally doesn't call others, so a hit can't chain across the map.
        private void AlertNearbyAllies(Health attacker)
        {
            if (_allyAlertRadius <= 0f)
            {
                return;
            }

            _targetFilter.useLayerMask = _targetMask.value != 0;
            _targetFilter.layerMask = _targetMask;
            int hitCount = Physics2D.OverlapCircle(transform.position, _allyAlertRadius, _targetFilter, _scanBuffer);
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = _scanBuffer[i];
                if (col == null || col.attachedRigidbody == _agent.Rigidbody)
                {
                    continue;
                }

                FactionAI2D ally = col.GetComponentInParent<FactionAI2D>();
                if (ally != null && ally != this && ally.IsAlive && ally._agent.Faction == _agent.Faction)
                {
                    ally.ReceiveAllyAlert(attacker, transform);
                }
            }
        }

        // Joins the fight unless already busy with a live target, fleeing, or unable to see the ally that was hit
        private void ReceiveAllyAlert(Health attacker, Transform hitAlly)
        {
            if (attacker == null || !attacker.IsAlive || !IsHostileTo(attacker.Faction))
            {
                return;
            }

            bool busy = _currentTarget != null && _currentTarget.IsAlive;
            if (busy || _currentState == AIState.Flee || !HasLineOfSight(hitAlly))
            {
                return;
            }

            _currentTarget = attacker;
            _lastKnownTargetPos = attacker.transform.position;
            _ignoredTarget = null;
            TransitionToState(AIState.Chase);
            ForceRepath(attacker.transform.position);
            TryShowBark(AIBarkType.Alert);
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

                // Gave up chasing this one a moment ago (Dec 6 fix); other targets are still fair game
                if (candidate == _ignoredTarget && Time.time < _ignoreTargetUntil)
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

        private void NotifyPlayerInCombat(float dt)
        {
            if ((_currentState != AIState.Chase && _currentState != AIState.Attack) ||
                _currentTarget == null ||
                !_currentTarget.IsAlive ||
                _currentTarget.Faction != Faction.Player)
            {
                _playerCombatPingTimer = 0f;
                return;
            }

            _playerCombatPingTimer -= dt;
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

            EnsureValidObstacleMask();

            Vector2 origin = transform.position;
            Vector2 targetPos = targetTransform.position;

            bool prevQueriesHitTriggers = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = false;
            RaycastHit2D hit = Physics2D.Linecast(origin, targetPos, _obstacleMask);
            Physics2D.queriesHitTriggers = prevQueriesHitTriggers;

            if (hit.collider == null)
            {
                return true;
            }

            return hit.collider.transform == targetTransform || hit.collider.transform.IsChildOf(targetTransform);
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
            if (_useSimpleSteering)
            {
                return;
            }

            float targetDelta = Vector2.Distance(destination, _lastPathTargetPos);

            if ((targetDelta >= _repathThresholdDistance || _waypoints == null || _waypointIndex >= _waypoints.Count) && _repathTimer <= 0f)
            {
                ForceRepath(destination);
            }
        }

        private void ForceRepath(Vector2 destination)
        {
            if (_useSimpleSteering)
            {
                return;
            }

            _repathTimer = _repathCooldown;
            _lastPathTargetPos = destination;
            _waypoints = Pathfinding2D.FindPath(transform.position, destination, _obstacleMask, _floorWalkableQuery);
            _waypointIndex = 0;
        }

        private Vector2 ComputeSmoothSteering(float dt)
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

            // QoL pass: knocked or shoved more than a tile and a half off the path, the next waypoint may be round a
            // corner (walking straight at it means walking into the wall), so plan again from here.
            if (Vector2.Distance(currentPos, nextWaypoint) > _offPathDistance)
            {
                RequestRepath();
            }

            Vector2 desiredHeading = (nextWaypoint - currentPos).normalized;

            // Dec 6 fix: pack cohesion only while patrolling. During a chase it pulled the leading unit back toward
            // the pack behind it, so Grunts and Risen (the two units with strong cohesion) turned round mid-chase.
            if (_currentState == AIState.Wander)
            {
                Vector2 cohesion = ComputePackCohesionSteering();
                if (cohesion != Vector2.zero)
                {
                    desiredHeading = (desiredHeading + cohesion).normalized;
                }
            }

            // QoL pass: keep a little space from other units, and side-step when shoved up against one
            desiredHeading = ApplyCrowdAvoidance(currentPos, desiredHeading, dt);

            Collider2D nearbyWall = Physics2D.OverlapCircle(currentPos, _cornerAvoidanceRadius, _obstacleMask);
            if (nearbyWall != null)
            {
                Vector2 closestWallPoint = nearbyWall.ClosestPoint(currentPos);
                Vector2 pushAway = (currentPos - closestWallPoint).normalized;
                desiredHeading = (desiredHeading + pushAway * 0.85f).normalized;
            }

            return desiredHeading;
        }

        // Makes UpdatePathfinding plan again on its next call: forgetting the last target means any destination
        // counts as "moved far enough", and clearing the cooldown lets it run straight away.
        private void RequestRepath()
        {
            _lastPathTargetPos = new Vector2(float.MaxValue, float.MaxValue);
            _repathTimer = 0f;
        }

        // Dec 6 fix: if a body-sized circle can slide straight to the target without touching a wall, go straight at
        // it. Otherwise use the shared player flow-field (when chasing the player) or A* path.
        private Vector2 ComputeChaseHeading(Health target, float dt)
        {
            Vector2 targetPos = target.transform.position;
            Vector2 currentPos = transform.position;
            Vector2 toTarget = targetPos - currentPos;
            float distance = toTarget.magnitude;
            if (distance < 0.01f)
            {
                return Vector2.zero;
            }

            Vector2 direction = toTarget / distance;
            bool clearShot = !Physics2D.CircleCast(currentPos, _bodyRadius, direction, distance, _obstacleMask);
            if (!clearShot)
            {
                // One shared path map from the player's tile for all chasing units
                if (target.Faction == Faction.Player &&
                    PlayerFlowField.TryGetDirectionToPlayer(currentPos, out Vector2 flowDir))
                {
                    return ApplyCrowdAvoidance(currentPos, flowDir, dt);
                }

                if (_useSimpleSteering)
                {
                    return ComputeSimpleSteering(targetPos, dt);
                }


                UpdatePathfinding(targetPos);
                return ComputeSmoothSteering(dt);
            }

            RequestRepath(); // the old path is stale now; plan fresh if the way gets blocked again
            return ApplyCrowdAvoidance(currentPos, direction, dt);
        }

        // Tries the hop straight back, then 45 and 90 degrees to either side. A circle the size of the body is swept
        // along each (CircleCast); the first one that doesn't touch a wall wins.
        private bool TryFindClearBackstep(Vector2 awayDir, float distance, out Vector2 clearDir)
        {
            float[] angles = { 0f, 45f, -45f, 90f, -90f };
            foreach (float angle in angles)
            {
                Vector2 candidate = Quaternion.Euler(0f, 0f, angle) * awayDir;
                if (!Physics2D.CircleCast(transform.position, _bodyRadius, candidate, distance, _obstacleMask))
                {
                    clearDir = candidate;
                    return true;
                }
            }

            clearDir = Vector2.zero;
            return false;
        }

        // Separation (a classic flocking rule): every nearby unit pushes this one away, harder the closer it is
        // (push = away / distance², so a unit half as far pushes four times as hard). Added to the path heading,
        // packs fan out instead of stacking on one doorway tile.
        // Blocked check: if the Rigidbody moves much slower than the unit is trying to, something is in the way
        // (usually another unit on the same path), so it steps sideways for a moment and the jam unpicks itself.
        private Vector2 ApplyCrowdAvoidance(Vector2 currentPos, Vector2 heading, float dt)
        {
            Vector2 push = Vector2.zero;
            if (_separationWeight > 0f)
            {
                _targetFilter.useLayerMask = _targetMask.value != 0;
                _targetFilter.layerMask = _targetMask;
                int hitCount = Physics2D.OverlapCircle(currentPos, _separationRadius, _targetFilter, _scanBuffer);
                for (int i = 0; i < hitCount; i++)
                {
                    Collider2D col = _scanBuffer[i];
                    if (col == null || col.isTrigger || col.attachedRigidbody == _agent.Rigidbody)
                    {
                        continue;
                    }

                    // Never shy away from the thing it's fighting, or melee units would hover out of reach
                    if (_currentTarget != null && col.transform.IsChildOf(_currentTarget.transform))
                    {
                        continue;
                    }

                    Vector2 away = currentPos - (Vector2)col.transform.position;
                    float distanceSquared = Mathf.Max(away.sqrMagnitude, 0.01f);
                    push += away / distanceSquared;
                }
            }

            Vector2 result = heading + push * (_separationWeight * 0.25f);

            if (_spawnGraceTimer > 0f)
            {
                _spawnGraceTimer -= dt;
                _blockedTimer = 0f;
                _sidestepTimer = 0f;
                return result.sqrMagnitude > 0.0001f ? result.normalized : heading;
            }

            if (_agent.Rigidbody != null && _desiredVelocity.sqrMagnitude > 0.25f)
            {
                bool barelyMoving = _agent.Rigidbody.linearVelocity.sqrMagnitude < _desiredVelocity.sqrMagnitude * 0.09f;
                _blockedTimer = barelyMoving ? _blockedTimer + dt : 0f;
                if (_blockedTimer >= _blockedSeconds)
                {
                    _blockedTimer = 0f;
                    _sidestepTimer = _sidestepSeconds;
                    _flankSign = -_flankSign; // alternate sides, so two stuck units don't dodge into each other forever
                    RequestRepath();           // and plan a fresh path from wherever it's stuck
                }
            }

            if (_sidestepTimer > 0f)
            {
                _sidestepTimer -= dt;
                Vector2 sideways = new Vector2(-heading.y, heading.x) * _flankSign;
                result += sideways * 1.2f;
            }

            return result.sqrMagnitude > 0.0001f ? result.normalized : heading;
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
            _bestDistanceToStop = float.MaxValue;
            _stuckTimer = 0f;

            if (UsesTerritoryPatrol && TryPickPatrolStop(out Vector2 stop))
            {
                _wanderDestination = stop;
                ForceRepath(stop);
                return;
            }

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

        // ---------------------------------------------------------------- Territory patrol (QoL pass, Dec 6)

        // Collects the chunk cells this unit may patrol. Asked once per floor; the floor never changes under it.
        private void RebuildPatrolCells()
        {
            _patrolCells.Clear();
            if (_floor == null || _agent == null)
            {
                return;
            }

            Faction faction = _agent.Faction;
            if (_patrolScope == PatrolScope.Stronghold)
            {
                _patrolCells.AddRange(_floor.GetChunkCells(faction, ChunkIntensity.Major));
            }

            // Territory, or a Stronghold unit whose faction has no Major chunk left to patrol
            if (_patrolCells.Count == 0 && _patrolScope != PatrolScope.Wilds)
            {
                _patrolCells.AddRange(_floor.GetChunkCells(faction, ChunkIntensity.Minor));
                _patrolCells.AddRange(_floor.GetChunkCells(faction, ChunkIntensity.Major));
            }

            // Wilds, or a faction with no territory on this floor at all: roam the neutral chunks
            if (_patrolCells.Count == 0)
            {
                _patrolCells.AddRange(_floor.GetChunkCells(Faction.Neutral, ChunkIntensity.Neutral));
            }
        }

        // Picks an open tile in one of the unit's patrol chunks, preferring chunks close by so a patrol
        // walks between neighbouring rooms instead of marching across the whole floor every time.
        private bool TryPickPatrolStop(out Vector2 stop)
        {
            stop = transform.position;
            Vector2Int here = _floor.TileToChunkCell(_floor.WorldToCell(transform.position));

            List<Vector2Int> nearby = new List<Vector2Int>();
            foreach (Vector2Int cell in _patrolCells)
            {
                // Chebyshev distance: diagonal neighbours count as one step, like a king in chess
                int steps = Mathf.Max(Mathf.Abs(cell.x - here.x), Mathf.Abs(cell.y - here.y));
                if (steps <= _patrolChunkReach)
                {
                    nearby.Add(cell);
                }
            }

            List<Vector2Int> pool = nearby.Count > 0 ? nearby : _patrolCells;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                Vector2Int cell = pool[UnityEngine.Random.Range(0, pool.Count)];
                BoundsInt bounds = _floor.GetChunkTileBounds(cell);

                // Skip the chunk's border ring: it's wall except for the door slots
                Vector2Int tile = new Vector2Int(
                    UnityEngine.Random.Range(bounds.xMin + 1, bounds.xMax - 1),
                    UnityEngine.Random.Range(bounds.yMin + 1, bounds.yMax - 1));

                if (!IsOpenTile(tile))
                {
                    continue;
                }

                Vector2 candidate = _floor.CellToWorld(tile);
                if (Vector2.Distance(candidate, transform.position) < _minPatrolLeg)
                {
                    continue;
                }

                stop = candidate;
                return true;
            }

            return false;
        }

        // A stop has to be walkable and so do its four neighbours, so units never park against a wall.
        private bool IsOpenTile(Vector2Int tile)
        {
            return _floor.IsWalkable(tile)
                && _floor.IsWalkable(tile + Vector2Int.up)
                && _floor.IsWalkable(tile + Vector2Int.down)
                && _floor.IsWalkable(tile + Vector2Int.left)
                && _floor.IsWalkable(tile + Vector2Int.right);
        }

        // True when the unit hasn't got meaningfully closer to its stop for _stuckSeconds.
        private bool IsStuckOnPatrol(float dt)
        {
            float distance = Vector2.Distance(transform.position, _wanderDestination);
            if (distance < _bestDistanceToStop - 0.25f)
            {
                _bestDistanceToStop = distance;
                _stuckTimer = 0f;
                return false;
            }

            _stuckTimer += dt;
            return _stuckTimer >= _stuckSeconds;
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

        // A random open tile within _raidSweepRadius of the raid target. Tries a dozen spots; without a floor
        // (sandbox scenes) or if none is open, it just uses the target itself.
        private Vector2 PickRaidSweepPoint(Vector2 raidTarget)
        {
            if (_floor == null)
            {
                return raidTarget;
            }

            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 candidate = raidTarget + UnityEngine.Random.insideUnitCircle * _raidSweepRadius;
                Vector2Int tile = _floor.WorldToCell(candidate);
                if (IsOpenTile(tile))
                {
                    return _floor.CellToWorld(tile);
                }
            }

            return raidTarget;
        }

        private void EndRaid()
        {
            _raidArrived = false;
            _isRallying = false;
            _isRaiding = false;
            _desiredVelocity = Vector2.zero;
            TransitionToState(AIState.Return);
            ForceRepath(LeashAnchor);
        }

        private Vector2 PickWalkableFleePoint(Vector2 threatPos)
        {
            Vector2 awayDir = (Vector2)transform.position - threatPos;
            awayDir = awayDir.sqrMagnitude > 0.01f ? awayDir.normalized : UnityEngine.Random.insideUnitCircle.normalized;

            Vector2 bestPoint = LeashAnchor;
            float bestScore = float.MinValue;

            for (int i = 0; i < 12; i++)
            {
                float angle = UnityEngine.Random.Range(-110f, 110f);
                Vector2 candidate = (Vector2)transform.position + (Vector2)(Quaternion.Euler(0f, 0f, angle) * awayDir) * UnityEngine.Random.Range(4f, 8f);

                if (_floor != null)
                {
                    Vector2Int cell = _floor.WorldToCell(candidate);
                    if (!_floor.IsOnFloor(cell) || !_floor.IsWalkable(cell))
                    {
                        continue;
                    }
                    candidate = _floor.CellToWorld(cell);
                }

                if (_obstacleMask.value != 0 && Physics2D.OverlapCircle(candidate, _bodyRadius, _obstacleMask) != null)
                {
                    continue;
                }

                float score = Vector2.Distance(candidate, threatPos) - Vector2.Distance(candidate, LeashAnchor) * 0.35f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPoint = candidate;
                }
            }

            return bestPoint;
        }

        private void TransitionToState(AIState newState)
        {
            if (_currentState == newState)
            {
                return;
            }

            AIState previousState = _currentState;
            _currentState = newState;

            // Leaving the patrol (to chase, investigate, rally or raid): remember the spot to come back to.
            if (previousState == AIState.Wander)
            {
                _engageAnchor = transform.position;
            }

            if (_agent != null && _agent.VisualRenderer != null && !_isTelegraphing)
            {
                _agent.VisualRenderer.color = Color.white;
            }

            switch (newState)
            {
                case AIState.Chase:
                    if (previousState == AIState.Wander || previousState == AIState.Investigate || previousState == AIState.Search)
                    {
                        // Show "!" over the unit when noticing the player and fire event for Chris's alert sound
                        bool noticedPlayer = _currentTarget != null && _currentTarget.Faction == Faction.Player;
                        TryShowBark(AIBarkType.Alert, bypassCooldown: noticedPlayer);
                        if (noticedPlayer)
                        {
                            OnPlayerSpotted?.Invoke(this, transform.position);
                        }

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
                case AIState.Search:
                    TryShowBark(AIBarkType.Investigate);
                    break;
                case AIState.Investigate:
                    TryShowBark(AIBarkType.Investigate);
                    break;
                case AIState.Flee:
                    _fleeTimer = _fleeDuration;
                    _hasFleeDestination = false;
                    TryShowBark(AIBarkType.Flee, bypassCooldown: true);
                    break;
                case AIState.Rally:
                    if (previousState == AIState.Wander)
                    {
                        TryShowBark(AIBarkType.Rally);
                    }
                    break;
                case AIState.Return:
                    if (previousState == AIState.Chase || previousState == AIState.Investigate || previousState == AIState.Search)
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

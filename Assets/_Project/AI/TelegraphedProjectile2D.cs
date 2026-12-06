using UnityEngine;
using DebtDungeon.Core;


namespace DebtDungeon.AI
{
    /// <summary>
    /// Slow, readable projectile with optional ground landing circle, arc hop, AoE impact,
    /// and Control effects (Slow + togglable Poison).
    /// </summary>
    public class TelegraphedProjectile2D : MonoBehaviour
    {
        [Header("Flight & Collision")]
        [SerializeField] private bool _isDirectLineProjectile = true;
        [SerializeField] private LayerMask _obstacleMask;
        [SerializeField] private float _collisionRadius = 0.2f;

        // Read by FactionAI2D's telegraphs (Dec 6): straight shots get a lane, lobbed shots a landing circle
        public bool IsDirectLine => _isDirectLineProjectile;
        public float CollisionRadius => _collisionRadius;

        [Header("Visuals")]
        [SerializeField] private SpriteRenderer _projectileSprite;
        [SerializeField] private Transform _groundWarningRing;
        [SerializeField] private float _arcHeight = 0.85f;

        private Vector2 _startPos;
        private Vector2 _targetPos;
        private Vector2 _lastGroundPos;
        private Vector2 _direction;
        private float _speed;
        private float _maxFlightDistance;
        private float _distanceTraveled;
        private float _flightDuration;
        private float _elapsed;

        private GameObject _owner;
        private Faction _ownerFaction;
        private UnitConfig _config;
        private LayerMask _targetMask;
        private bool _initialized;

        //private static readonly Collider2D[] ImpactBuffer = new Collider2D[16];

        public void Initialize(
            Vector2 startPos,
            Vector2 targetPos,
            GameObject owner,
            Faction ownerFaction,
            UnitConfig config,
            LayerMask targetMask,
            LayerMask obstacleMaskOverride = default)
        {
            _startPos = startPos;
            //_targetPos = targetPos;
            _owner = owner;
            _ownerFaction = ownerFaction;
            _config = config;
            _targetMask = targetMask;

            if (obstacleMaskOverride.value != 0)
            {
                _obstacleMask = obstacleMaskOverride;
            }
            else if (_obstacleMask.value == 0)
            {
                int wallsLayer = LayerMask.NameToLayer("Walls");
                if (wallsLayer >= 0)
                {
                    _obstacleMask = 1 << wallsLayer;
                }
            }

            Vector2 delta = targetPos - startPos;
            float rawDistance = delta.magnitude;
            _direction = rawDistance > 0.001f ? (delta / rawDistance) : Vector2.right;

            // Clamp ground-targeted shots so the landing zone never sits behind a wall
            if (!_isDirectLineProjectile && _obstacleMask.value != 0 && rawDistance > 0.05f)
            {
                RaycastHit2D preWallHit = Physics2D.CircleCast(startPos, _collisionRadius, _direction, rawDistance, _obstacleMask);
                if (preWallHit.collider != null)
                {
                    targetPos = preWallHit.centroid;
                    delta = targetPos - startPos;
                    rawDistance = delta.magnitude;
                }
            }

            _targetPos = targetPos;
            _lastGroundPos = startPos;

            _speed = Mathf.Max(1f, config.ProjectileSpeed);
            _maxFlightDistance = Mathf.Max(config.PreferredRange + 1.5f, rawDistance + 1.5f);
            _distanceTraveled = 0f;

            _flightDuration = Mathf.Max(0.2f, rawDistance / _speed);
            _elapsed = 0f;
            _initialized = true;

            transform.position = startPos;

            if (_groundWarningRing != null)
            {
                bool showRing = !_isDirectLineProjectile && config.ShowGroundWarningCircle && config.AoERadius > 0.05f;
                _groundWarningRing.gameObject.SetActive(showRing);
                if (showRing)
                {
                    _groundWarningRing.SetParent(null);
                    _groundWarningRing.position = _targetPos;
                    float diameter = config.AoERadius * 2f;
                    _groundWarningRing.localScale = new Vector3(diameter, diameter, 1f);
                }
            }
        }

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            if (_isDirectLineProjectile)
            {
                UpdateDirectProjectile();
            }
            else
            {
                UpdateGroundTargetedProjectile();
            }
        }

        private void UpdateDirectProjectile()
        {
            float step = _speed * Time.deltaTime;
            Vector2 currentPos = transform.position;

            // 1. Stop immediately if hitting a wall along this frame's travel segment
            RaycastHit2D wallHit = Physics2D.CircleCast(currentPos, _collisionRadius, _direction, step, _obstacleMask);
            if (wallHit.collider != null)
            {
                transform.position = wallHit.centroid;
                NoiseEventBus.EmitNoise(transform.position, 4.5f);
                CleanupAndDestroy();
                return;
            }

            // 2. Check for first hostile target along travel segment
            RaycastHit2D targetHit = Physics2D.CircleCast(currentPos, _collisionRadius, _direction, step, _targetMask);
            if (targetHit.collider != null && targetHit.collider.gameObject != _owner)
            {
                Health targetHealth = targetHit.collider.GetComponentInParent<Health>();
                if (targetHealth != null && targetHealth.IsAlive && targetHealth.Faction != _ownerFaction)
                {
                    ApplyEffectsToTarget(targetHealth, currentPos);
                    NoiseEventBus.EmitNoise(targetHit.point, 6f);
                    CleanupAndDestroy();
                    return;
                }
            }

            // 3. Advance straight forward until max flight distance
            transform.position = new Vector3(
                currentPos.x + _direction.x * step,
                currentPos.y + _direction.y * step,
                transform.position.z);

            _distanceTraveled += step;
            if (_distanceTraveled >= _maxFlightDistance)
            {
                CleanupAndDestroy();
            }
        }

        private void UpdateGroundTargetedProjectile()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _flightDuration);

            Vector2 nextGroundPos = Vector2.Lerp(_startPos, _targetPos, t);
            Vector2 frameDelta = nextGroundPos - _lastGroundPos;
            float frameDist = frameDelta.magnitude;

            // Sweep between _lastGroundPos and nextGroundPos against Walls so lobbed shots cannot tunnel through walls
            if (_obstacleMask.value != 0 && frameDist > 0.0001f)
            {
                RaycastHit2D wallHit = Physics2D.CircleCast(_lastGroundPos, _collisionRadius, frameDelta / frameDist, frameDist, _obstacleMask);
                if (wallHit.collider != null)
                {
                    _targetPos = wallHit.centroid;
                    DetonateAtTarget();
                    return;
                }
            }

            _lastGroundPos = nextGroundPos;

            float heightOffset = (_config.Style == AttackStyle.RangedSpitter)
                ? Mathf.Sin(t * Mathf.PI) * _arcHeight
                : 0f;

            transform.position = new Vector3(nextGroundPos.x, nextGroundPos.y + heightOffset, transform.position.z);

            if (t >= 1f)
            {
                DetonateAtTarget();
            }
        }

        private void DetonateAtTarget()
        {
            float radius = Mathf.Max(0.45f, _config.AoERadius);            
            Collider2D[] colliders = Physics2D.OverlapCircleAll(_targetPos, radius, _targetMask);

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D col = colliders[i];
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = col.GetComponentInParent<Health>();
                if (targetHealth == null || !targetHealth.IsAlive || targetHealth.Faction == _ownerFaction)
                {
                    continue;
                }
                ApplyEffectsToTarget(targetHealth, _targetPos);
            }
            NoiseEventBus.EmitNoise(_targetPos, 6f);
            CleanupAndDestroy();
        }
        private void ApplyEffectsToTarget(Health targetHealth, Vector2 impactOrigin)
        {
            // 1. Direct / AoE Impact Damage
            DamageInfo impact = new DamageInfo(
                _config.AttackDamage,
                _config.DamageType,
                _owner,
                _ownerFaction,
                false);
            targetHealth.TakeDamage(impact);

            // 2. Knockback (for Goblin Rocks)
            if (_config.KnockbackForce > 0f && targetHealth.TryGetComponent(out CombatAgent2D targetAgent))
            {
                Vector2 pushDir = ((Vector2)targetHealth.transform.position - _targetPos).normalized;
                if (pushDir == Vector2.zero)
                {
                    pushDir = (_targetPos - _startPos).normalized;
                }
                targetAgent.QueueKnockback(pushDir, _config.KnockbackForce);
            }

            // 3. Control Effects (Web Weaver Slow + Togglable Poison)
            if (_config.Style == AttackStyle.ControlWeaver)
            {
                // Core v1.5: anyone with an IStatusReceiver (the player's StatusEffects, a unit's receiver).
                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();

                // Units get a receiver on demand. Never add one to the player: it already has StatusEffects,
                // and a second slow system would fight its movement code.
                if (receiver == null && targetHealth.Faction != Faction.Player)
                {
                    receiver = targetHealth.gameObject.AddComponent<StatusEffectReceiver2D>();
                }

                if (receiver != null)
                {
                    receiver.ApplyStatus(StatusEffectType.Slowed, _config.SlowDurationSeconds, _config.SlowMultiplier, _owner, _ownerFaction, 1);

                    if (_config.ApplyPoison)
                    {
                        // Core ticks poison every 1 s (all current unit configs already use 1 s).
                        receiver.ApplyStatus(StatusEffectType.Poisoned, _config.PoisonDurationSeconds, _config.PoisonTickDamage, _owner, _ownerFaction, 1);
                    }
                }
            }
        }
        private void CleanupAndDestroy()
        {
            if (_groundWarningRing != null)
            {
                Destroy(_groundWarningRing.gameObject);
            }

            Destroy(gameObject);
        }       
        
    }
}

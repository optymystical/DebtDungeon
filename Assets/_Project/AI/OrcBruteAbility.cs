using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Handles Orc Brute's special ability, rage, bull rush, and cleave.
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D))]
    [RequireComponent(typeof(FactionAI2D))]
    public class OrcBruteAbility : MonoBehaviour
    {
        [Header("Enrage")]
        [SerializeField] private float _enrageThreshold = 0.35f;
        [SerializeField] private float _enrageSpeedMultiplier = 1.2f;
        [SerializeField] private float _enrageWindupMultiplier = 0.75f;
        [SerializeField] private Color _enrageTint = new Color(1f, 0.45f, 0.35f);

        [Header("Bull Rush")]
        [SerializeField] private float _minRushDistance = 3.8f;
        [SerializeField] private float _maxRushDistance = 6.2f;
        [SerializeField] private float _rushSpeed = 11.5f;
        [SerializeField] private float _rushCooldown = 7.5f;
        [SerializeField] private int _rushImpactDamage = 14;
        [SerializeField] private float _wallStunDuration = 0.7f;
        [Tooltip("Telegraph pass (Dec 6): the brute plants its feet and shows its charge path for this long first.")]
        [SerializeField] private float _rushWindupSeconds = 0.6f;
        [SerializeField] private float _rushWidth = 0.84f; // the hit check below sweeps a 0.42-radius circle
        [SerializeField] private LayerMask _obstacleMask;
        [SerializeField] private LayerMask _targetMask;

        [Header("Cleave")]
        [SerializeField] private float _cleaveRadius = 1.65f;
        [SerializeField, Range(60f, 160f)] private float _cleaveConeAngle = 115f;
        [SerializeField] private float _cleaveKnockback = 9.5f;

        private CombatAgent2D _agent;
        private FactionAI2D _ai;

        // QA sweep (Dec 16, Chris/Claude): Chill reaches special attacks too, at StatusEffectReceiver2D's smaller
        // share. Cooldowns and windups are multiplied by this when they start, so a Chilled unit uses its specials
        // less often. 1 when not Chilled.
        private StatusEffectReceiver2D _status;

        private float ChillTime(float seconds)
        {
            return seconds * StatusEffectReceiver2D.SpecialTimeMultiplierFor(_status);
        }
        private bool _isEnraged;
        private bool _isRushing;
        private float _stunTimer;
        private float _nextRushTime;
        private Vector2 _rushDirection;
        private float _rushDistanceRemaining;
        private float _rushWindupTimer;
        private AttackTelegraph2D _rushTelegraph;

        public bool IsBusyWithAbility => _isRushing || _stunTimer > 0f || _rushWindupTimer > 0f;

        // The cleave's danger zone, for FactionAI2D's cone telegraph: everything within CleaveReach of the brute and
        // within half the cone angle of the swing direction. ExecuteOverheadCleave uses exactly the same test.
        public float CleaveReach => _cleaveRadius + CleaveForwardOffset;
        public float CleaveConeAngle => _cleaveConeAngle;
        private const float CleaveForwardOffset = 0.85f;
        public float SpeedMultiplier => _isEnraged ? _enrageSpeedMultiplier : 1f;
        public float WindupMultiplier => _isEnraged ? _enrageWindupMultiplier : 1f;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _status = GetComponent<StatusEffectReceiver2D>();

            if (_obstacleMask.value == 0)
            {
                int walls = LayerMask.NameToLayer("Walls");
                if (walls >= 0)
                {
                    _obstacleMask = 1 << walls;
                }
            }
        }

        private void OnEnable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.HealthChanged += HandleHealthChanged;
            }
        }

        private void OnDisable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.HealthChanged -= HandleHealthChanged;
            }
        }

        private void HandleHealthChanged(int current, int max)
        {
            if (!_isEnraged && max > 0 && (float)current / max <= _enrageThreshold)
            {
                _isEnraged = true;
                if (_agent.VisualRenderer != null)
                {
                    _agent.VisualRenderer.color = _enrageTint;
                }
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.0f, AIBarkType.Rally);
            }
        }

        private void FixedUpdate()
        {
            if (!_agent.IsAlive)
            {
                return;
            }

            if (_stunTimer > 0f)
            {
                _stunTimer -= Time.fixedDeltaTime;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
                return;
            }

            // Charge windup: stand still while the strip fills, then go
            if (_rushWindupTimer > 0f)
            {
                _rushWindupTimer -= Time.fixedDeltaTime;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
                if (_rushWindupTimer <= 0f)
                {
                    _isRushing = true;
                    if (_rushTelegraph != null)
                    {
                        _rushTelegraph.Complete();
                        _rushTelegraph = null;
                    }
                }

                return;
            }

            if (!_isRushing)
            {
                return;
            }

            float step = _rushSpeed * Time.fixedDeltaTime;
            Vector2 pos = transform.position;

            // Check wall impact first, so brute gets stunned if the player dodges.
            RaycastHit2D wallHit = Physics2D.CircleCast(pos, 0.35f, _rushDirection, step, _obstacleMask);
            if (wallHit.collider != null)
            {
                _isRushing = false;
                _stunTimer = _wallStunDuration;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
                NoiseEventBus.EmitNoise(wallHit.point, 8f);
                AIBarkPopup.Spawn(transform.position + Vector3.up * 0.9f, AIBarkType.Confused);
                return;
            }

            // Collision check
            RaycastHit2D targetHit = Physics2D.CircleCast(pos, 0.42f, _rushDirection, step, _targetMask);
            if (targetHit.collider != null && targetHit.collider.gameObject != gameObject)
            {
                Health victim = targetHit.collider.GetComponentInParent<Health>();
                if (victim != null && victim.IsAlive && victim.Faction != _agent.Faction)
                {
                    _isRushing = false;
                    _agent.Rigidbody.linearVelocity = Vector2.zero;
                    victim.TakeDamage(new DamageInfo(_rushImpactDamage, DamageType.Physical, gameObject, _agent.Faction, false));
                    if (victim.TryGetComponent(out CombatAgent2D victimAgent))
                    {
                        victimAgent.QueueKnockback(_rushDirection, _cleaveKnockback);
                    }
                    return;
                }
            }

            _agent.Rigidbody.linearVelocity = _rushDirection * _rushSpeed;
            _rushDistanceRemaining -= step;
            if (_rushDistanceRemaining <= 0f)
            {
                _isRushing = false;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
            }
        }

        
        public bool TryStartBullRush(Health target)
        {
            if (_isRushing || _stunTimer > 0f || Time.time < _nextRushTime || target == null)
            {
                return false;
            }

            Vector2 toTarget = (Vector2)target.transform.position - (Vector2)transform.position;
            float dist = toTarget.magnitude;
            if (dist < _minRushDistance || dist > _maxRushDistance)
            {
                return false;
            }

            Vector2 dir = toTarget / dist;
            if (Physics2D.CircleCast(transform.position, 0.35f, dir, dist, _obstacleMask).collider != null)
            {
                return false;
            }

            _nextRushTime = Time.time + ChillTime(_rushCooldown);
            _rushDirection = dir;
            _rushDistanceRemaining = dist + 0.75f;

            // Telegraph pass (Dec 6): the charge used to start instantly. Now the direction is locked here and shown
            // as a strip; the brute charges when it fills, so the player can sidestep out of the lane.
            _rushWindupTimer = ChillTime(_rushWindupSeconds * WindupMultiplier);
            _rushTelegraph = AttackTelegraph2D.Line(transform.position, dir, _rushDistanceRemaining, _rushWidth, _rushWindupTimer, transform);
            AIBarkPopup.Spawn(transform.position + Vector3.up * 0.95f, AIBarkType.Alert);
            return true;
        }
        
        public void ExecuteOverheadCleave(Vector2 aimDirection)
        {
            Vector2 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector2.right;
            Vector2 arcCenter = (Vector2)transform.position + dir * CleaveForwardOffset;

            // Telegraph pass (Dec 6): a plain cone (within CleaveReach of the brute, inside the angle) so the hit
            // area is exactly the cone the player was shown. It used to be a circle pushed 0.85 forward, cut by the
            // angle, which reached less far to the sides than any simple shape could show.
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, CleaveReach, _targetMask);

            int baseDamage = _agent.Stats != null ? _agent.Stats.AttackDamage : 16;
            float halfAngle = _cleaveConeAngle * 0.5f;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null || hits[i].gameObject == gameObject)
                {
                    continue;
                }
                Health victim = hits[i].GetComponentInParent<Health>();
                if (victim == null || !victim.IsAlive || victim.Faction == _agent.Faction)
                {
                    continue;
                }

                Vector2 toVictim = ((Vector2)victim.transform.position - (Vector2)transform.position).normalized;
                if (Vector2.Angle(dir, toVictim) <= halfAngle)
                {
                    victim.TakeDamage(new DamageInfo(baseDamage, DamageType.Physical, gameObject, _agent.Faction, false));
                    if (victim.TryGetComponent(out CombatAgent2D victimAgent))
                    {
                        victimAgent.QueueKnockback(dir, _cleaveKnockback);
                    }
                }
            }

            NoiseEventBus.EmitNoise(arcCenter, 8.5f);
        }

    }
}

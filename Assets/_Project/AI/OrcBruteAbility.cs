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
        [SerializeField] private LayerMask _obstacleMask;
        [SerializeField] private LayerMask _targetMask;

        [Header("Cleave")]
        [SerializeField] private float _cleaveRadius = 1.65f;
        [SerializeField, Range(60f, 160f)] private float _cleaveConeAngle = 115f;
        [SerializeField] private float _cleaveKnockback = 9.5f;

        private CombatAgent2D _agent;
        private FactionAI2D _ai;
        private bool _isEnraged;
        private bool _isRushing;
        private float _stunTimer;
        private float _nextRushTime;
        private Vector2 _rushDirection;
        private float _rushDistanceRemaining;

        public bool IsBusyWithAbility => _isRushing || _stunTimer > 0f;
        public float SpeedMultiplier => _isEnraged ? _enrageSpeedMultiplier : 1f;
        public float WindupMultiplier => _isEnraged ? _enrageWindupMultiplier : 1f;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();            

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

            _nextRushTime = Time.time + _rushCooldown;
            _rushDirection = dir;
            _rushDistanceRemaining = dist + 0.75f;
            _isRushing = true;
            AIBarkPopup.Spawn(transform.position + Vector3.up * 0.95f, AIBarkType.Alert);
            return true;
        }
        
        public void ExecuteOverheadCleave(Vector2 aimDirection)
        {
            Vector2 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector2.right;
            Vector2 arcCenter = (Vector2)transform.position + dir * 0.85f;
            Collider2D[] hits = Physics2D.OverlapCircleAll(arcCenter, _cleaveRadius, _targetMask);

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

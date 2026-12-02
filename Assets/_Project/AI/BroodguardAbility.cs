using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Handles Broodguard abilities, including: Lunge Bite, Acid Puddle, gift on death
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D))]
    public class BroodguardAbility : MonoBehaviour
    {
        [Header("Lunge Bite")]
        [SerializeField] private float _lungeRange = 2.8f;
        [SerializeField] private float _lungeSpeed = 12f;
        [SerializeField] private float _lungeCooldown = 5.0f;
        [SerializeField] private int _bonusVenomDamage = 8;
        [SerializeField] private int _healOnDebuffedHit = 8;

        [Header("Acid puddle")]
        [SerializeField] private GameObject _acidPuddlePrefab; 
        [SerializeField] private float _acidSlamCooldown = 8.5f; 

        [Header("Death Burst")]
        [SerializeField] private GameObject _spiderlingPrefab;
        [SerializeField] private UnitConfig _spiderlingConfig;
        [SerializeField, Range(0, 3)] private int _spiderlingsOnDeath = 2;

        private CombatAgent2D _agent;
        private float _nextLungeTime;
        private float _nextAcidTime;
        private bool _isLunging;
        private Vector2 _lungeDir;
        private float _lungeTimer;
        private Health _lungeTarget;

        public bool IsLunging => _isLunging;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
        }

        private void OnEnable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.Died += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.Died -= HandleDied;
            }
        }

        private void FixedUpdate()
        {
            if (!_isLunging || !_agent.IsAlive)
            {
                return;
            }

            _lungeTimer -= Time.fixedDeltaTime;
            _agent.Rigidbody.linearVelocity = _lungeDir * _lungeSpeed;

            if (_lungeTarget != null && _lungeTarget.IsAlive &&
                Vector2.Distance(transform.position, _lungeTarget.transform.position) <= 1.15f)
            {
                LandLungeBite(_lungeTarget);
                _isLunging = false;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
                return;
            }

            if (_lungeTimer <= 0f)
            {
                _isLunging = false;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
            }
        }

        public bool TryLungeOrAcidSlam(Health target)
        {
            if (_isLunging || target == null || !target.IsAlive)
            {
                return false;
            }

            float dist = Vector2.Distance(transform.position, target.transform.position);

            // Acid
            if (_acidPuddlePrefab != null && dist <= 2.2f && Time.time >= _nextAcidTime)
            {
                _nextAcidTime = Time.time + _acidSlamCooldown;
                GameObject puddleObj = Instantiate(_acidPuddlePrefab, target.transform.position, Quaternion.identity);
                if (puddleObj.TryGetComponent(out AcidPuddle2D puddle))
                {
                    puddle.Initialize(gameObject, _agent.Faction);
                }
                NoiseEventBus.EmitNoise(transform.position, 6.5f);
                return false; // Does not lock movement
            }

            // Lunge Bite
            if (dist >= 1.5f && dist <= _lungeRange && Time.time >= _nextLungeTime)
            {
                _nextLungeTime = Time.time + _lungeCooldown;
                _lungeTarget = target;
                _lungeDir = ((Vector2)target.transform.position - (Vector2)transform.position).normalized;
                _lungeTimer = 0.24f;
                _isLunging = true;
                return true;
            }

            return false;
        }

        private void LandLungeBite(Health victim)
        {
            int baseDamage = _agent.Stats != null ? _agent.Stats.AttackDamage : 14;
            bool targetDebuffed = victim.TryGetComponent(out StatusEffectReceiver2D status) && status.SpeedMultiplier < 0.99f;

            int totalDamage = targetDebuffed ? baseDamage + _bonusVenomDamage : baseDamage;
            victim.TakeDamage(new DamageInfo(totalDamage, DamageType.Poison, gameObject, _agent.Faction, targetDebuffed));

            if (targetDebuffed && _agent.Health != null)
            {
                _agent.Health.Heal(_healOnDebuffedHit);
            }
        }

        private void HandleDied(KillInfo kill)
        {
            if (_spiderlingPrefab == null || _spiderlingsOnDeath <= 0)
            {
                return;
            } 

            for (int i = 0; i < _spiderlingsOnDeath; i++)
            {
                Vector2 offset = Random.insideUnitCircle.normalized * 0.65f;
                GameObject mini = Instantiate(_spiderlingPrefab, (Vector2)transform.position + offset, Quaternion.identity);
                if (mini.TryGetComponent(out CombatAgent2D miniCombat) && _spiderlingConfig != null)
                {
                    miniCombat.Initialize(_spiderlingConfig);
                }
            }
        }
    }
}

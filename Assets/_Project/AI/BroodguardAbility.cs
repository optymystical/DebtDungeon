using System.Collections;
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
        [Tooltip("Telegraph pass (Dec 6): crouch this long, showing the lunge lane, before leaping.")]
        [SerializeField] private float _lungeWindupSeconds = 0.45f;
        [Tooltip("The bite lands if the target is this close at any point during the leap.")]
        [SerializeField] private float _biteReach = 0.8f;

        [Header("Acid puddle")]
        [SerializeField] private GameObject _acidPuddlePrefab; 
        [SerializeField] private float _acidSlamCooldown = 8.5f; 
        [Tooltip("Telegraph pass (Dec 6): the puddle's area is shown this long before it appears.")]
        [SerializeField] private float _acidWarningSeconds = 0.6f;

        [Header("Death Burst")]
        [SerializeField] private GameObject _spiderlingPrefab;
        [SerializeField] private UnitConfig _spiderlingConfig;
        [SerializeField, Range(0, 3)] private int _spiderlingsOnDeath = 2;

        private CombatAgent2D _agent;

        // QA sweep (Dec 16, Chris/Claude): Chill reaches special attacks too, at StatusEffectReceiver2D's smaller
        // share. Cooldowns and windups are multiplied by this when they start, so a Chilled unit uses its specials
        // less often. 1 when not Chilled.
        private StatusEffectReceiver2D _status;

        private float ChillTime(float seconds)
        {
            return seconds * StatusEffectReceiver2D.SpecialTimeMultiplierFor(_status);
        }
        private float _nextLungeTime;
        private float _nextAcidTime;
        private bool _isLunging;
        private Vector2 _lungeDir;
        private float _lungeTimer;
        private Health _lungeTarget;
        private float _lungeWindupTimer;
        private AttackTelegraph2D _lungeTelegraph;

        private const float LungeSeconds = 0.24f;

        // FactionAI2D leaves the movement alone while this is true, so it covers the crouch as well as the leap
        public bool IsLunging => _isLunging || _lungeWindupTimer > 0f;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _status = GetComponent<StatusEffectReceiver2D>();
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
            if (!_agent.IsAlive)
            {
                return;
            }

            // Crouch: hold still while the lane fills, then leap
            if (_lungeWindupTimer > 0f)
            {
                _lungeWindupTimer -= Time.fixedDeltaTime;
                _agent.Rigidbody.linearVelocity = Vector2.zero;
                if (_lungeWindupTimer <= 0f)
                {
                    _isLunging = true;
                    _lungeTimer = LungeSeconds;
                    if (_lungeTelegraph != null)
                    {
                        _lungeTelegraph.Complete();
                        _lungeTelegraph = null;
                    }
                }

                return;
            }

            if (!_isLunging)
            {
                return;
            }

            _lungeTimer -= Time.fixedDeltaTime;
            _agent.Rigidbody.linearVelocity = _lungeDir * _lungeSpeed;

            if (_lungeTarget != null && _lungeTarget.IsAlive &&
                Vector2.Distance(transform.position, _lungeTarget.transform.position) <= _biteReach)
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
            if (_lungeWindupTimer > 0f)
            {
                return true; // still crouching: keep FactionAI2D from starting anything else
            }

            if (_isLunging || target == null || !target.IsAlive)
            {
                return false;
            }

            float dist = Vector2.Distance(transform.position, target.transform.position);

            // Acid
            if (_acidPuddlePrefab != null && dist <= 2.2f && Time.time >= _nextAcidTime)
            {
                _nextAcidTime = Time.time + ChillTime(_acidSlamCooldown);
                StartCoroutine(AcidSlamRoutine(target.transform.position));
                return false; // Does not lock movement
            }

            // Lunge Bite
            if (dist >= 1.5f && dist <= _lungeRange && Time.time >= _nextLungeTime)
            {
                _nextLungeTime = Time.time + ChillTime(_lungeCooldown);
                _lungeTarget = target;
                _lungeDir = ((Vector2)target.transform.position - (Vector2)transform.position).normalized;

                // Telegraph pass (Dec 6): the leap used to start instantly. Direction is locked now; the strip covers
                // the leap (speed x time) plus the bite reach on every side, so standing outside it is safe.
                _lungeWindupTimer = ChillTime(_lungeWindupSeconds);
                float laneLength = _lungeSpeed * LungeSeconds + _biteReach;
                _lungeTelegraph = AttackTelegraph2D.Line(transform.position, _lungeDir, laneLength, _biteReach * 2f, _lungeWindupTimer, transform);
                return true;
            }

            return false;
        }

        // Telegraph pass (Dec 6): show the puddle's area first, then drop it. The spot is fixed when the slam starts.
        private IEnumerator AcidSlamRoutine(Vector2 position)
        {
            AcidPuddle2D puddlePrefab = _acidPuddlePrefab.GetComponent<AcidPuddle2D>();
            float radius = puddlePrefab != null ? puddlePrefab.Radius : 1.45f;
            AttackTelegraph2D warning = AttackTelegraph2D.Circle(position, radius, _acidWarningSeconds);

            yield return new WaitForSeconds(_acidWarningSeconds);

            if (!_agent.IsAlive)
            {
                if (warning != null)
                {
                    warning.Cancel();
                }

                yield break;
            }

            GameObject puddleObj = Instantiate(_acidPuddlePrefab, position, Quaternion.identity);
            if (puddleObj.TryGetComponent(out AcidPuddle2D puddle))
            {
                puddle.Initialize(gameObject, _agent.Faction);
            }

            NoiseEventBus.EmitNoise(transform.position, 6.5f);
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

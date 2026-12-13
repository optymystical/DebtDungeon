using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Status effects on AI units. Implements Core's IStatusReceiver (v1.5), the same interface the player uses,
    /// so projectiles and traps apply effects the same way to anyone.
    /// Dec 13 (Chris/Claude, Core v1.19): also Chilled (slower attacks, from the Cold tree's Chill) and Degraded
    /// (easier to hit, from the Acid tree's Degrade). Degraded is read through Core's IDefenseModifier, which
    /// CombatRules.RollHitAgainst looks for on whoever is being attacked.
    /// </summary>
    public class StatusEffectReceiver2D : MonoBehaviour, IStatusReceiver, IDefenseModifier
    {
        private Health _health;
        private Rigidbody2D _rb;
        private SpriteRenderer _renderer;

        private float _slowTimer;
        private float _slowMultiplier = 1f;

        private float _poisonTimer;
        private float _poisonTickTimer;
        private int _poisonTickDamage;
        private float _poisonTickInterval = 1f;
        private GameObject _poisonSource;
        private Faction _poisonFaction;

        private float _chillTimer;
        private float _chillMultiplier = 1f;

        private float _degradeTimer;
        private int _degradeAccuracy;

        public float SpeedMultiplier => _slowTimer > 0f ? _slowMultiplier : 1f;
        public bool IsSlowed => _slowTimer > 0f;
        public bool IsPoisoned => _poisonTimer > 0f;

        /// <summary>Chilled: how much longer attack windups and cooldowns take (1 = normal, 1.5 = 50% slower).</summary>
        public float AttackTimeMultiplier => _chillTimer > 0f ? _chillMultiplier : 1f;
        public bool IsChilled => _chillTimer > 0f;
        public bool IsDegraded => _degradeTimer > 0f;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _rb = GetComponent<Rigidbody2D>();
            _renderer = GetComponentInChildren<SpriteRenderer>();
        }

        // Dec 13: the unit pool (UnitPoolManager) disables dead units and enables them again as new ones, so
        // clear every effect here; otherwise a reused unit could spawn still slowed, poisoned, chilled or degraded.
        private void OnDisable()
        {
            _slowTimer = 0f;
            _slowMultiplier = 1f;
            _poisonTimer = 0f;
            _poisonSource = null;
            _chillTimer = 0f;
            _chillMultiplier = 1f;
            _degradeTimer = 0f;
            _degradeAccuracy = 0;
        }

        /// <summary>Core's IStatusReceiver. Slowed: magnitude = speed multiplier. Poisoned: magnitude = damage per 1 s tick.</summary>
        public void ApplyStatus(StatusEffectType type, float duration, float magnitude, GameObject source,
            Faction sourceFaction, int stacks)
        {
            switch (type)
            {
                case StatusEffectType.Slowed:
                    ApplySlow(magnitude, duration);
                    break;
                case StatusEffectType.Poisoned:
                    ApplyPoison(Mathf.Max(1, Mathf.RoundToInt(magnitude)), 1f, duration, source, sourceFaction);
                    break;
                case StatusEffectType.Chilled:
                    ApplyChill(magnitude, duration);
                    break;
                case StatusEffectType.Degraded:
                    ApplyDegrade(Mathf.RoundToInt(magnitude), duration);
                    break;
                // Strengthened and Weakened aren't built yet.
            }
        }

        public void ApplySlow(float multiplier, float duration)
        {
            if (duration <= 0f)
            {
                return;
            }
            _slowMultiplier = Mathf.Clamp(multiplier, 0.1f, 1f);
            _slowTimer = Mathf.Max(_slowTimer, duration);
        }

        /// <summary>Chilled: attacks take `multiplier` times as long (at least 1). Refreshes like Slowed.</summary>
        public void ApplyChill(float multiplier, float duration)
        {
            if (duration <= 0f)
            {
                return;
            }
            _chillMultiplier = Mathf.Clamp(multiplier, 1f, 3f);
            _chillTimer = Mathf.Max(_chillTimer, duration);
        }

        /// <summary>Degraded: attacks against this unit get `accuracy` added. Refreshes like Slowed.</summary>
        public void ApplyDegrade(int accuracy, float duration)
        {
            if (duration <= 0f)
            {
                return;
            }
            _degradeAccuracy = accuracy;
            _degradeTimer = Mathf.Max(_degradeTimer, duration);
        }

        /// <summary>Core's IDefenseModifier: Degraded makes this unit easier to hit, melee or ranged.</summary>
        public int GetDefenderAccuracyModifier(bool isMeleeAttack)
        {
            return _degradeTimer > 0f ? _degradeAccuracy : 0;
        }

        public void ApplyPoison(int tickDamage, float tickInterval, float duration, GameObject source, Faction sourceFaction)
        {
            if (duration <= 0f || tickDamage <= 0)
            {
                return;
            }
            _poisonTickDamage = tickDamage;
            _poisonTickInterval = Mathf.Max(0.2f, tickInterval);
            _poisonTimer = Mathf.Max(_poisonTimer, duration);
            _poisonTickTimer = _poisonTickInterval;
            _poisonSource = source;
            _poisonFaction = sourceFaction;
        }

        private void Update()
        {
            if (_slowTimer > 0f)
            {
                _slowTimer -= Time.deltaTime;
                if (_slowTimer <= 0f)
                {
                    _slowMultiplier = 1f;
                }
            }

            if (_chillTimer > 0f)
            {
                _chillTimer -= Time.deltaTime;
            }
            if (_degradeTimer > 0f)
            {
                _degradeTimer -= Time.deltaTime;
            }

            if (_poisonTimer > 0f && _health != null && _health.IsAlive)
            {
                _poisonTimer -= Time.deltaTime;
                _poisonTickTimer -= Time.deltaTime;

                if (_poisonTickTimer <= 0f)
                {
                    _poisonTickTimer = _poisonTickInterval;
                    DamageInfo dot = new DamageInfo(_poisonTickDamage, DamageType.Poison, _poisonSource, _poisonFaction, false);
                    _health.TakeDamage(dot);
                }
            }
        }

        private void FixedUpdate()
        {
            // Automatically scales velocity for both PlayerController and FactionAI2D
            if (_slowTimer > 0f && _rb != null)
            {
                _rb.linearVelocity *= _slowMultiplier;
            }
        }
    }
}

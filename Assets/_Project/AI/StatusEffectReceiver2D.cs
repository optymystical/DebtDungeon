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
    /// QA sweep (Dec 16, Chris/Claude): runs after FactionAI2D every physics step (execution order), a weaker slow no
    /// longer replaces a stronger one, and Chill also slows special attacks, by a smaller share (cards "Frostbite
    /// doesn't apply multiple stacks of Slowed" and "Chill doesn't slow enemy attack speed").
    /// </summary>
    // The slow works by scaling the velocity FactionAI2D sets in its FixedUpdate. Unity doesn't promise which of two
    // scripts' FixedUpdate runs first, and if this one ran first FactionAI2D overwrote the slowed velocity, so the
    // slow did nothing. 100 = after every script with the default order (0).
    [DefaultExecutionOrder(100)]
    public class StatusEffectReceiver2D : MonoBehaviour, IStatusReceiver, IDefenseModifier
    {
        [Tooltip("QA sweep (Dec 16): how much of Chill reaches special attacks (lunges, rushes, boss abilities). " +
                 "0.35 turns Chill's 1.5x attack time (33% fewer attacks) into 1.18x (15% fewer); 0 = basic attacks only.")]
        [SerializeField, Range(0f, 1f)] private float _chillSpecialShare = 0.35f;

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

        private float _burnTimer;
        private float _burnTickTimer;
        private int _burnTickDamage;
        private float _burnTickInterval = 1f;
        private GameObject _burnSource;
        private Faction _burnFaction;

        private float _stainTimer;
        private float _stainTickTimer;
        private int _stainTickDamage;
        private float _stainTickInterval = 1f;
        private GameObject _stainSource;
        private Faction _stainFaction;

        private float _chillTimer;
        private float _chillMultiplier = 1f;

        private float _degradeTimer;
        private int _degradeAccuracy;

        public float SpeedMultiplier => _slowTimer > 0f ? _slowMultiplier : 1f;
        public bool IsSlowed => _slowTimer > 0f;
        public bool IsPoisoned => _poisonTimer > 0f;

        /// <summary>Chilled: how much longer attack windups and cooldowns take (1 = normal, 1.5 = 50% slower).</summary>
        public float AttackTimeMultiplier => _chillTimer > 0f ? _chillMultiplier : 1f;

        /// <summary>
        /// QA sweep (Dec 16): Chill for special attacks (Brute rush, Broodguard lunge, boss abilities): the same
        /// slowdown at a smaller share. 1.5 with the default 0.35 share = 1 + 0.5 x 0.35 = 1.18.
        /// </summary>
        public float SpecialAttackTimeMultiplier => 1f + (AttackTimeMultiplier - 1f) * _chillSpecialShare;

        /// <summary>
        /// QA sweep (Dec 16): the special-attack Chill multiplier of whatever unit this is on, or 1 if it has no
        /// receiver. Ability scripts call it when a cooldown or windup starts: seconds x this.
        /// </summary>
        public static float SpecialTimeMultiplierFor(StatusEffectReceiver2D receiver)
        {
            return receiver != null ? receiver.SpecialAttackTimeMultiplier : 1f;
        }
        public bool IsChilled => _chillTimer > 0f;
        public bool IsDegraded => _degradeTimer > 0f;

        // ---- Debuff tints (QA sweep, Dec 16, card "Elemental Debuffs", Chris/Claude) ----
        // While Poisoned, Slowed, Chilled, Burning or Stained, the unit's art is tinted that effect's colour, so the
        // player can see what's on it. With several at once, the one applied most recently shows. These timers are
        // only for the tint; the effects themselves keep their own timers above.
        private static readonly StatusEffectType[] TintedEffects =
        {
            StatusEffectType.Poisoned, StatusEffectType.Slowed, StatusEffectType.Chilled,
            StatusEffectType.Burning, StatusEffectType.Stained
        };

        private static readonly Color PoisonedTint = new Color(0.55f, 1f, 0.45f);
        // Dec 16 (Matthew's test): Slowed was a pale grey that only darkened the art by ~10%, so nobody could see
        // that Frost had slowed anything. Now an icy blue; Chilled (which only comes with Frost's slow) is a deeper,
        // darker blue so the two still read differently.
        private static readonly Color SlowedTint = new Color(0.35f, 0.65f, 1f);
        private static readonly Color ChilledTint = new Color(0.3f, 0.4f, 1f);
        private static readonly Color BurningTint = new Color(1f, 0.58f, 0.3f);
        private static readonly Color StainedTint = new Color(0.92f, 1f, 0.3f);

        private readonly float[] _tintTimers = new float[TintedEffects.Length];
        private readonly float[] _tintAppliedAt = new float[TintedEffects.Length];
        private SpriteRenderer _tintTarget; // the rig's Visual renderer: what you actually see

        private void Awake()
        {
            _health = GetComponent<Health>();
            _rb = GetComponent<Rigidbody2D>();
            _renderer = GetComponentInChildren<SpriteRenderer>();

            // Only units drawn through a SpriteRig2D are tinted: the rig resets the Visual's colour from the source
            // every LateUpdate, and this script's LateUpdate runs after it (execution order 100), so the tint is
            // re-applied on top each frame and never builds up or fights the hit flash.
            SpriteRig2D rig = GetComponent<SpriteRig2D>();
            if (rig != null && rig.VisualTransform != null)
            {
                _tintTarget = rig.VisualTransform.GetComponent<SpriteRenderer>();
            }
        }

        // Dec 13: the unit pool (UnitPoolManager) disables dead units and enables them again as new ones, so
        // clear every effect here; otherwise a reused unit could spawn still slowed, poisoned, chilled or degraded.
        private void OnDisable()
        {
            _slowTimer = 0f;
            _slowMultiplier = 1f;
            _poisonTimer = 0f;
            _poisonSource = null;
            _burnTimer = 0f;
            _burnSource = null;
            _stainTimer = 0f;
            _stainSource = null;
            _chillTimer = 0f;
            _chillMultiplier = 1f;
            _degradeTimer = 0f;
            _degradeAccuracy = 0;
            for (int i = 0; i < _tintTimers.Length; i++)
            {
                _tintTimers[i] = 0f;
            }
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
                case StatusEffectType.Burning:
                    // Core v1.20: same damage-over-time as Poisoned (as before), tracked separately for the tint
                    ApplyBurning(Mathf.Max(1, Mathf.RoundToInt(magnitude)), 1f, duration, source, sourceFaction);
                    _burnTimer = Mathf.Max(_burnTimer, duration);
                    break;
                case StatusEffectType.Stained:
                    ApplyStained(Mathf.Max(1, Mathf.RoundToInt(magnitude)), 1f, duration, source, sourceFaction);
                    _stainTimer = Mathf.Max(_stainTimer, duration);
                    break;
                // Strengthened and Weakened aren't built yet.
            }

            MarkTint(type, duration);
        }

        // Starts (or extends) the tint for an effect and makes it the newest one.
        private void MarkTint(StatusEffectType type, float duration)
        {
            // Ignore certain types if target is building
            if (_health.IsBuilding)
            {
                if (type == StatusEffectType.Slowed || type == StatusEffectType.Poisoned || type == StatusEffectType.Chilled
                    || type == StatusEffectType.Strengthened || type == StatusEffectType.Weakened)
                {
                    return;
                }
            }

            int index = System.Array.IndexOf(TintedEffects, type);
            if (index < 0 || duration <= 0f)
            {
                return;
            }

            _tintTimers[index] = Mathf.Max(_tintTimers[index], duration);
            _tintAppliedAt[index] = Time.time;
        }

        private static Color TintFor(StatusEffectType type)
        {
            switch (type)
            {
                case StatusEffectType.Poisoned: return PoisonedTint;
                case StatusEffectType.Slowed: return SlowedTint;
                case StatusEffectType.Chilled: return ChilledTint;
                case StatusEffectType.Burning: return BurningTint;
                default: return StainedTint;
            }
        }

        // After the rig has copied this frame's colour onto the Visual: multiply in the newest active tint, with a
        // gentle pulse so it reads as an effect rather than a different unit.
        private void LateUpdate()
        {
            if (_tintTarget == null)
            {
                return;
            }

            int newest = -1;
            for (int i = 0; i < _tintTimers.Length; i++)
            {
                if (_tintTimers[i] > 0f && (newest < 0 || _tintAppliedAt[i] > _tintAppliedAt[newest]))
                {
                    newest = i;
                }
            }

            if (newest < 0)
            {
                return;
            }

            // 0.55-0.85 of the way to the tint colour (was 0.45-0.75): every debuff reads a little stronger.
            float strength = 0.7f + 0.15f * Mathf.Sin(Time.time * 6f);
            Color tint = Color.Lerp(Color.white, TintFor(TintedEffects[newest]), strength);
            Color current = _tintTarget.color;
            _tintTarget.color = new Color(current.r * tint.r, current.g * tint.g, current.b * tint.b, current.a);
        }

        public void ApplySlow(float multiplier, float duration)
        {
            // Abort if target is building
            if (_health.IsBuilding)
            {
                return;
            }

            if (duration <= 0f)
            {
                return;
            }
            // QA sweep (Dec 16): the strongest slow wins. A weaker one (a spider web re-applies 0.55 every frame
            // you stand on it) used to replace a stronger one straight away, so Frostbite's deeper stacks were
            // undone on webs. A weaker slow only takes over once the stronger one has ended.
            float clamped = Mathf.Clamp(multiplier, 0.1f, 1f);
            if (_slowTimer > 0f && clamped > _slowMultiplier)
            {
                return;
            }

            _slowMultiplier = clamped;
            _slowTimer = Mathf.Max(_slowTimer, duration);
        }

        /// <summary>Chilled: attacks take `multiplier` times as long (at least 1). Refreshes like Slowed.</summary>
        public void ApplyChill(float multiplier, float duration)
        {
            // Abort if target is building
            if (_health.IsBuilding)
            {
                return;
            }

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
            // Abort if target is building
            if (_health.IsBuilding)
            {
                return;
            }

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

        public void ApplyBurning(int tickDamage, float tickInterval, float duration, GameObject source, Faction sourceFaction)
        {
            if (duration <= 0f || tickDamage <= 0)
            {
                return;
            }
            _burnTickDamage = tickDamage;
            _burnTickInterval = Mathf.Max(0.2f, tickInterval);
            _burnTimer = Mathf.Max(_burnTimer, duration);
            _burnTickTimer = _burnTickInterval;
            _burnSource = source;
            _burnFaction = sourceFaction;
        }

        public void ApplyStained(int tickDamage, float tickInterval, float duration, GameObject source, Faction sourceFaction)
        {
            if (duration <= 0f || tickDamage <= 0)
            {
                return;
            }
            _stainTickDamage = tickDamage;
            _stainTickInterval = Mathf.Max(0.2f, tickInterval);
            _stainTimer = Mathf.Max(_stainTimer, duration);
            _stainTickTimer = _stainTickInterval;
            _stainSource = source;
            _stainFaction = sourceFaction;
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
            for (int i = 0; i < _tintTimers.Length; i++)
            {
                if (_tintTimers[i] > 0f)
                {
                    _tintTimers[i] -= Time.deltaTime;
                }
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

            if (_burnTimer > 0f && _health != null && _health.IsAlive)
            {
                _burnTimer -= Time.deltaTime;
                _burnTickTimer -= Time.deltaTime;

                if (_burnTickTimer <= 0f)
                {
                    _burnTickTimer = _burnTickInterval;
                    DamageInfo dot = new DamageInfo(_burnTickDamage, DamageType.Magic, _burnSource, _burnFaction, false);
                    _health.TakeDamage(dot);
                }
            }

            if (_stainTimer > 0f && _health != null && _health.IsAlive)
            {
                _stainTimer -= Time.deltaTime;
                _stainTickTimer -= Time.deltaTime;

                if (_stainTickTimer <= 0f)
                {
                    _stainTickTimer = _stainTickInterval;
                    DamageInfo dot = new DamageInfo(_stainTickDamage, DamageType.Magic, _stainSource, _stainFaction, false);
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

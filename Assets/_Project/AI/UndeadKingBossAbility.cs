using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Undead King boss abilities:
    /// - Unstoppable - immune to knockback and stun
    /// - Bone shields: 3 orbiting skull shields
    /// - Raise the Fallen - revives nearby undead
    /// - Eruption - dark fire
    /// - Soul leech (Phase 2): HP drain on player, heals Undead King
    /// AI-Assisted: Gemini used for ability script; tested and verified in Unity 6.3 LTS.
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D), typeof(FactionAI2D))]
    public class UndeadKingBossAbility : MonoBehaviour
    {
        [Header("Masks & References")]
        [SerializeField] private LayerMask _hostileMask; 
        [SerializeField] private LayerMask _obstacleMask; 

        [Header("Immunities")]
        [SerializeField] private float _marchSpeed = 1.8f;

        [Header("Bone Shields")]
        [SerializeField] private int _maxShieldCharges = 3;
        [SerializeField] private float _shieldRegenCooldown = 12.0f;
        [SerializeField] private float _shieldOrbitRadius = 0.95f;
        [SerializeField] private float _shieldOrbitSpeed = 140f;
        [SerializeField] private GameObject _orbitingSkullVisualPrefab;

        [Header("Rise")]
        [SerializeField] private float _raiseCooldown = 10.0f;
        [SerializeField] private float _corpseSenseRadius = 11.0f;
        [SerializeField] private GameObject _bonePilePrefab;
        [SerializeField] private GameObject _risenShamblerPrefab;
        [SerializeField] private UnitConfig _risenShamblerConfig;

        [Header("Eruption")]
        [SerializeField] private float _eruptionCooldown = 8.0f;
        [SerializeField] private float _eruptionTelegraphDuration = 1.2f;
        [SerializeField] private float _tileSize = 1.0f;
        [SerializeField] private int _gridRadiusTiles = 3;
        [SerializeField] private int _eruptionDamage = 24;
        [SerializeField] private GameObject _eruptionFireVfxPrefab;

        [Header("Leech")]
        [SerializeField, Range(0.1f, 0.9f)] private float _phase2HealthRatio = 0.50f;
        [Tooltip("A hostile this close (and in sight) is targeted by the soul leech.")]
        [SerializeField] private float _leechRange = 4.0f;
        [SerializeField] private int _leechDrainPerSecond = 6;
        [SerializeField] private LineRenderer _leechLineRenderer;

        // QA sweep (Dec 16, card "A green line appeared for a larger undead enemy", Chris/Claude): the leech is now
        // an attack you can see coming and escape. Its tip creeps out from the King toward the target at a steady
        // speed (measured from the King, so backing away keeps the gap) and only drains once it reaches them. Past
        // the leash range, or out of sight, the target escapes and the beam pulls back. The old 2 s "charge" that
        // showed a faint line straight onto the player is gone.
        [Tooltip("How fast the beam's tip creeps out from the King, in units (tiles) per second.")]
        [SerializeField, Min(0.1f)] private float _leechReachSpeed = 1.75f;

        [Tooltip("The farthest the beam can stretch. A target past this escapes and the beam pulls back.")]
        [SerializeField, Min(0.5f)] private float _leechLeashRange = 6.5f;

        [Tooltip("Seconds before the King reaches for anyone again after a target escapes.")]
        [SerializeField, Min(0f)] private float _leechRetryDelay = 1.5f;

        [Tooltip("The soul wisp at the beam's tip while it reaches (spr_fx_soul_leech_tip, 4 frames).")]
        [SerializeField] private Sprite[] _leechTipFrames = new Sprite[0];

        [Tooltip("The warning ring around the target (spr_fx_soul_leech_ring, 2 frames). Fades as the target nears the leash range.")]
        [SerializeField] private Sprite[] _leechRingFrames = new Sprite[0];

        private CombatAgent2D _agent;

        // QA sweep (Dec 16, Chris/Claude): Chill reaches special attacks too, at StatusEffectReceiver2D's smaller
        // share. Attack cooldowns are multiplied by this when they start (summons and the shield aren't attacks, so
        // they're left alone). 1 when not Chilled.
        private StatusEffectReceiver2D _status;

        private float ChillTime(float seconds)
        {
            return seconds * StatusEffectReceiver2D.SpecialTimeMultiplierFor(_status);
        }
        private Rigidbody2D _rb;

        private int _currentShieldCharges;
        private float _shieldRegenTimer;
        private readonly List<GameObject> _shieldOrbs = new List<GameObject>();

        private readonly List<BonePile2D> _activeBonePiles = new List<BonePile2D>();
        private float _raiseTimer = 6.0f;
        private float _eruptionTimer = 3.5f;
        private bool _useCheckerboardPattern;

        private bool _isPhase2;
        private Transform _tetherCandidate;
        private bool _isTetherLocked;
        private float _tetherTickAccum;

        // QA sweep (Dec 16): the reaching beam. _leechReach = how far the tip is from the King right now.
        private float _leechReach;
        private Vector2 _leechDirection = Vector2.right;
        private float _leechRetryTimer;
        private SpriteRenderer _leechTip;
        private SpriteRenderer _leechRing;

        // Soul purple, matching the King. Thin and see-through while it reaches, bright and pulsing once it drains.
        private static readonly Color LeechReachingColor = new Color(0.72f, 0.42f, 1f, 0.55f);
        private static readonly Color LeechDrainingColor = new Color(0.82f, 0.5f, 1f, 0.95f);
        private static readonly Color LeechEndColor = new Color(0.95f, 0.85f, 1f, 0.95f);
        private const float LeechFramesPerSecond = 10f;
        private FactionAI2D _ai;

        private void Awake()
        {
            _ai = GetComponent<FactionAI2D>();
            _agent = GetComponent<CombatAgent2D>();
            _status = GetComponent<StatusEffectReceiver2D>();
            _rb = GetComponent<Rigidbody2D>();

            if (_leechLineRenderer != null)
            {
                _leechLineRenderer.positionCount = 2;
                _leechLineRenderer.enabled = false;

                // Telegraph pass (Dec 6): the prefab had the line on the Default sorting layer, which draws below the
                // floor, so the tether was invisible. Actors at order 6 puts it over the units it connects.
                _leechLineRenderer.sortingLayerName = "Actors";
                _leechLineRenderer.sortingOrder = 6;
            }

            // QA sweep (Dec 16): the beam's tip and the target's warning ring are made here, so the prefab only
            // needs the two sprite lists. They aren't children of the King: they must not turn or flip with him.
            _leechTip = CreateLeechSprite("Soul Leech Tip", 7);
            _leechRing = CreateLeechSprite("Soul Leech Ring", -1);
        }

        private SpriteRenderer CreateLeechSprite(string objectName, int sortingOrder)
        {
            GameObject spriteObject = new GameObject(objectName);
            SpriteRenderer spriteRenderer = spriteObject.AddComponent<SpriteRenderer>();
            spriteRenderer.sortingLayerName = "Actors";
            spriteRenderer.sortingOrder = sortingOrder;
            spriteObject.SetActive(false);
            return spriteRenderer;
        }

        private void OnDestroy()
        {
            // The tip and ring live outside the King, so they go when he does.
            if (_leechTip != null)
            {
                Destroy(_leechTip.gameObject);
            }

            if (_leechRing != null)
            {
                Destroy(_leechRing.gameObject);
            }
        }

        private void Start()
        {
            if (_agent.Stats != null)
            {
                _agent.Stats.MoveSpeed = _marchSpeed;
                _agent.Stats.KnockbackForce = 7.5f;
            }

            RestoreBoneShield();
        }

        [Header("Out-of-Combat Regen")]
        [SerializeField] private float _regenDelaySeconds = 10f;
        [SerializeField] private float _regenPercentPerSecond = 0.08f; // 8% max HP/sec

        private float _lastDamagedTime;
        private float _regenAccumulator;

        private void OnEnable()
        {
            _lastDamagedTime = Time.time;

            if (_agent.Health != null)
            {
                _agent.Health.Damaged += HandleSelfDamaged;
            }
        }

        private void OnDisable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.Damaged -= HandleSelfDamaged;
            }

            ClearShieldOrbs();
            ResetLeech();
        }

        private void FixedUpdate()
        {
            // knockback & stun immunity
            if (_agent.IsAlive && _agent.Stats != null)
            {
                _agent.Stats.MoveSpeed = _marchSpeed;
            }
        }

        private void Update()
        {
            if (!_agent.IsAlive)
            {
                DisableTetherVisual();
                return;
            }

            UpdateShieldOrbitAndRegen();
            UpdateOutOfCombatRegen();

            _raiseTimer -= Time.deltaTime;
            _eruptionTimer -= Time.deltaTime;

            if (_raiseTimer <= 0f)
            {
                _raiseTimer = _raiseCooldown;
                ExecuteRaiseTheFallen();
            }

            if (_eruptionTimer <= 0f)
            {
                _eruptionTimer = ChillTime(_eruptionCooldown);
                StartCoroutine(NecroticEruptionRoutine());
            }

            if (!_isPhase2 && _agent.Health != null &&
                _agent.Health.CurrentHealth <= _agent.Health.MaxHealth * _phase2HealthRatio)
            {
                _isPhase2 = true;
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.25f, AIBarkType.Alert);
                NoiseEventBus.EmitNoise(transform.position, 12.0f);
            }

            if (_isPhase2)
            {
                UpdateSoulTether();
            }
        }

        private void HandleSelfDamaged(DamageInfo info, int damageTaken)
        {
            if (damageTaken > 0)
            {
                _lastDamagedTime = Time.time;
            }

            if (_currentShieldCharges <= 0 || damageTaken <= 0 || !_agent.IsAlive)
            {
                return;
            }

            _currentShieldCharges--;
            _agent.Health.Heal(damageTaken);

            if (_shieldOrbs.Count > 0)
            {
                int lastIdx = _shieldOrbs.Count - 1;
                if (_shieldOrbs[lastIdx] != null)
                {
                    Destroy(_shieldOrbs[lastIdx]);
                }
                _shieldOrbs.RemoveAt(lastIdx);
            }

            if (_currentShieldCharges == 0)
            {
                _shieldRegenTimer = _shieldRegenCooldown;
            }
        }

        private void UpdateOutOfCombatRegen()
        {
            if (_agent == null || _agent.Health == null || !_agent.IsAlive)
            {
                return;
            }

            if (_ai != null && (_ai.CurrentState == AIState.Attack || _ai.CurrentState == AIState.Chase || _ai.CurrentState == AIState.Search))
            {
                _lastDamagedTime = Time.time;
                _regenAccumulator = 0f;
                return;
            }

            if (_isTetherLocked)
            {
                _lastDamagedTime = Time.time;
                _regenAccumulator = 0f;
                return;
            }

            if (_agent.Health.CurrentHealth >= _agent.Health.MaxHealth)
            {
                _regenAccumulator = 0f;
                return;
            }

            if (Time.time - _lastDamagedTime < _regenDelaySeconds)
            {
                _regenAccumulator = 0f;
                return;
            }

            _regenAccumulator += _agent.Health.MaxHealth * _regenPercentPerSecond * Time.deltaTime;
            int healAmount = Mathf.FloorToInt(_regenAccumulator);
            if (healAmount > 0)
            {
                _regenAccumulator -= healAmount;
                _agent.Health.Heal(healAmount);
            }
        }

        private void UpdateShieldOrbitAndRegen()
        {
            if (_currentShieldCharges <= 0)
            {
                _shieldRegenTimer -= Time.deltaTime;
                if (_shieldRegenTimer <= 0f)
                {
                    RestoreBoneShield();
                }
                return;
            }

            for (int i = 0; i < _shieldOrbs.Count; i++)
            {
                if (_shieldOrbs[i] == null)
                {
                    continue;
                }

                float angleDeg = Time.time * _shieldOrbitSpeed + (360f / _shieldOrbs.Count) * i;
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * _shieldOrbitRadius;
                _shieldOrbs[i].transform.position = transform.position + offset;
            }
        }

        private void RestoreBoneShield()
        {
            ClearShieldOrbs();
            _currentShieldCharges = _maxShieldCharges;

            if (_orbitingSkullVisualPrefab == null)
            {
                return;
            }

            for (int i = 0; i < _maxShieldCharges; i++)
            {
                GameObject orb = Instantiate(_orbitingSkullVisualPrefab, transform.position, Quaternion.identity, transform);
                _shieldOrbs.Add(orb);
            }
        }

        private void ClearShieldOrbs()
        {
            for (int i = 0; i < _shieldOrbs.Count; i++)
            {
                if (_shieldOrbs[i] != null)
                {
                    Destroy(_shieldOrbs[i]);
                }
            }
            _shieldOrbs.Clear();
        }
        
        public void NotifyUnitDiedNearby(Vector3 deathPosition)
        {
            if (!_agent.IsAlive || _bonePilePrefab == null)
            {
                return;
            }

            if (Vector2.Distance(transform.position, deathPosition) > _corpseSenseRadius)
            {
                return;
            }

            GameObject pileObj = Instantiate(_bonePilePrefab, deathPosition, Quaternion.identity);
            if (pileObj.TryGetComponent(out BonePile2D pile))
            {
                _activeBonePiles.Add(pile);
            }
        }

        private void ExecuteRaiseTheFallen()
        {
            _activeBonePiles.RemoveAll(p => p == null || p.IsCrushed);
            if (_activeBonePiles.Count == 0 || _risenShamblerPrefab == null)
            {
                return;
            }

            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.25f, AIBarkType.Alert);
            NoiseEventBus.EmitNoise(transform.position, 11.0f);
            AISoundCues.Raise(AISoundCue.UndeadRaised, transform.position); // Dec 13: sound hook

            for (int i = 0; i < _activeBonePiles.Count; i++)
            {
                BonePile2D pile = _activeBonePiles[i];
                if (pile == null || pile.IsCrushed)
                {
                    continue;
                }

                Vector3 pos = pile.transform.position;
                pile.ConsumeAndDestroy();

                GameObject risenObj = Instantiate(_risenShamblerPrefab, pos, Quaternion.identity);
                if (risenObj.TryGetComponent(out CombatAgent2D combat) && _risenShamblerConfig != null)
                {
                    combat.Initialize(_risenShamblerConfig);
                }

                // Resurrect at 50% Max HP
                if (risenObj.TryGetComponent(out Health risenHealth))
                {
                    int halfDamage = Mathf.FloorToInt(risenHealth.MaxHealth * 0.5f);
                    if (halfDamage > 0)
                    {
                        risenHealth.TakeDamage(new DamageInfo(halfDamage, DamageType.Physical, gameObject, _agent.Faction, false));
                    }
                }

                if (risenObj.TryGetComponent(out FactionAI2D ai))
                {
                    ai.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, null, pos);
                }
            }

            _activeBonePiles.Clear();
        }

        private IEnumerator NecroticEruptionRoutine()
        {
            // Telegraph pass (Dec 6): snap to the centre of the tile the King stands on. Tile x covers x..x+1, so its
            // centre is floor(x) + 0.5. Rounding snapped to tile *corners*, so every eruption square straddled four
            // floor tiles instead of lining up with one.
            Vector2 centerSnap = new Vector2(
                Mathf.Floor(transform.position.x / _tileSize) * _tileSize + _tileSize * 0.5f,
                Mathf.Floor(transform.position.y / _tileSize) * _tileSize + _tileSize * 0.5f);
            Vector2 hitSize = Vector2.one * (_tileSize * 0.85f); // the same box the damage check below uses

            List<Vector2> targetTiles = new List<Vector2>();
            List<AttackTelegraph2D> telegraphs = new List<AttackTelegraph2D>();

            for (int dx = -_gridRadiusTiles; dx <= _gridRadiusTiles; dx++)
            {
                for (int dy = -_gridRadiusTiles; dy <= _gridRadiusTiles; dy++)
                {
                    if (dx == 0 && dy == 0)
                    {
                        continue;
                    }

                    bool includeTile = _useCheckerboardPattern
                        ? ((Mathf.Abs(dx) + Mathf.Abs(dy)) % 2 == 0)
                        : (dx == 0 || dy == 0 || Mathf.Abs(dx) == Mathf.Abs(dy));

                    if (!includeTile)
                    {
                        continue;
                    }

                    Vector2 tilePos = centerSnap + new Vector2(dx * _tileSize, dy * _tileSize);
                    if (Physics2D.OverlapCircle(tilePos, 0.2f, _obstacleMask) != null)
                    {
                        continue;
                    }

                    targetTiles.Add(tilePos);

                    // Red squares: warning telegraph only (no damage during this phase)
                    telegraphs.Add(AttackTelegraph2D.Box(tilePos, hitSize, _eruptionTelegraphDuration));
                }
            }

            _useCheckerboardPattern = !_useCheckerboardPattern;

            yield return new WaitForSeconds(_eruptionTelegraphDuration);

            if (!_agent.IsAlive)
            {
                for (int i = 0; i < telegraphs.Count; i++)
                {
                    if (telegraphs[i] != null)
                    {
                        telegraphs[i].Cancel();
                    }
                }

                yield break;
            }

            for (int i = 0; i < telegraphs.Count; i++)
            {
                if (telegraphs[i] != null)
                {
                    telegraphs[i].Complete();
                }
            }

            // Spawn the green soulfire VFX on every warned tile
            for (int i = 0; i < targetTiles.Count; i++)
            {
                if (_eruptionFireVfxPrefab != null)
                {
                    Instantiate(_eruptionFireVfxPrefab, targetTiles[i], Quaternion.identity);
                }
            }

            // Green soulfire deals damage while it lingers on the floor
            float burnDuration = 1.5f;   // Match the visible lifetime of your soulfire VFX prefab
            float tickInterval = 0.5f;   // Damage tick rate while standing in the green fire
            float elapsed = 0f;
            int tickDamage = Mathf.Max(1, _eruptionDamage / 3); // Splits total damage across 3 ticks

            while (elapsed < burnDuration && _agent.IsAlive)
            {
                for (int i = 0; i < targetTiles.Count; i++)
                {
                    Collider2D[] hits = Physics2D.OverlapBoxAll(targetTiles[i], hitSize, 0f, _hostileMask);
                    for (int h = 0; h < hits.Length; h++)
                    {
                        if (hits[h] == null)
                        {
                            continue;
                        }

                        Health victim = hits[h].GetComponentInParent<Health>();
                        if (victim != null && victim.IsAlive && victim.Faction != _agent.Faction)
                        {
                            victim.TakeDamage(new DamageInfo(tickDamage, DamageType.Poison, gameObject, _agent.Faction, false));
                        }
                    }
                }

                yield return new WaitForSeconds(tickInterval);
                elapsed += tickInterval;
            }
        }

        // QA sweep (Dec 16): the soul leech as a visible, escapable attack (see the Leech header above).
        private void UpdateSoulTether()
        {
            // After a target escapes, the beam pulls back and the King waits a moment before reaching again.
            if (_leechRetryTimer > 0f)
            {
                _leechRetryTimer -= Time.deltaTime;
                RetractBeam();
                return;
            }

            // Keep the current target while it's alive, in sight and inside the leash. Otherwise it has escaped.
            if (_tetherCandidate != null && !IsStillLeechable(_tetherCandidate))
            {
                _tetherCandidate = null;
                _isTetherLocked = false;
                _leechRetryTimer = _leechRetryDelay;
                RetractBeam();
                return;
            }

            if (_tetherCandidate == null)
            {
                Transform nearest = FindNearestHostile(_leechRange);
                if (nearest == null || !HasLineOfSight(nearest.position))
                {
                    RetractBeam();
                    return;
                }

                // A new target: the beam starts at the King and creeps out toward it.
                _tetherCandidate = nearest;
                _isTetherLocked = false;
                _leechReach = 0f;
                _tetherTickAccum = 0f;
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.25f, AIBarkType.Alert);
            }

            Vector2 origin = BeamOrigin();
            Vector2 toTarget = BeamTargetPoint(_tetherCandidate) - origin;
            float distance = toTarget.magnitude;
            if (distance > 0.001f)
            {
                _leechDirection = toTarget / distance;
            }

            if (!_isTetherLocked)
            {
                // The tip grows by a fixed amount each second from the King, whatever the target does. Backing
                // away keeps the gap; standing still lets it arrive.
                _leechReach += _leechReachSpeed * Time.deltaTime;
                if (_leechReach >= distance)
                {
                    _isTetherLocked = true;
                    _tetherTickAccum = 0f;
                    AIBarkPopup.Spawn(transform.position + Vector3.up * 1.25f, AIBarkType.Alert);
                }
            }

            if (_isTetherLocked)
            {
                _leechReach = distance; // latched: the beam stays on the target as they move
            }

            DrawBeam(origin, Mathf.Min(_leechReach, distance), _isTetherLocked);
            DrawWarningRing(_tetherCandidate, distance);

            if (!_isTetherLocked)
            {
                return;
            }

            // Leech HP, once a second while latched (unchanged)
            _tetherTickAccum += Time.deltaTime;
            if (_tetherTickAccum >= 1.0f)
            {
                _tetherTickAccum -= 1.0f;
                Health victim = _tetherCandidate.GetComponentInParent<Health>();
                if (victim != null && victim.IsAlive)
                {
                    victim.TakeDamage(new DamageInfo(_leechDrainPerSecond, DamageType.Magic, gameObject, _agent.Faction, false));
                    _agent.Health.Heal(_leechDrainPerSecond);
                }
            }
        }

        // Alive, active, inside the leash range and in sight.
        private bool IsStillLeechable(Transform target)
        {
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            Health health = target.GetComponentInParent<Health>();
            if (health != null && !health.IsAlive)
            {
                return false;
            }

            float distance = Vector2.Distance(BeamOrigin(), BeamTargetPoint(target));
            return distance <= _leechLeashRange && HasLineOfSight(target.position);
        }

        private Vector2 BeamOrigin()
        {
            return transform.position + Vector3.up * 0.4f;
        }

        private static Vector2 BeamTargetPoint(Transform target)
        {
            return target.position + Vector3.up * 0.3f;
        }

        private bool HasLineOfSight(Vector3 targetPos)
        {
            Vector2 origin = transform.position;
            Vector2 dir = (Vector2)targetPos - origin;
            return Physics2D.Raycast(origin, dir.normalized, dir.magnitude, _obstacleMask).collider == null;
        }

        // The beam from the King to its tip. Thin and faint while reaching; thick, bright and pulsing while draining.
        private void DrawBeam(Vector2 origin, float length, bool draining)
        {
            Vector2 tip = origin + _leechDirection * length;

            if (_leechLineRenderer != null)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 14f);
                _leechLineRenderer.enabled = length > 0.05f;
                _leechLineRenderer.startColor = draining ? LeechDrainingColor : LeechReachingColor;
                _leechLineRenderer.endColor = draining ? LeechEndColor : LeechReachingColor;
                _leechLineRenderer.startWidth = draining ? 0.12f + 0.05f * pulse : 0.07f;
                _leechLineRenderer.endWidth = draining ? 0.08f + 0.04f * pulse : 0.05f;
                _leechLineRenderer.SetPosition(0, origin);
                _leechLineRenderer.SetPosition(1, tip);
            }

            // The wisp rides the tip while it reaches. Once latched it's on the target, so the ring shows instead.
            bool showTip = !draining && length > 0.05f;
            ShowAnimatedSprite(_leechTip, _leechTipFrames, showTip, tip, 1f);
        }

        // A ring around the target while the beam is after them. It fades as they near the leash range, so the
        // player can see how far they still have to run.
        private void DrawWarningRing(Transform target, float distance)
        {
            float escape = Mathf.InverseLerp(_leechLeashRange, _leechLeashRange * 0.5f, distance); // 1 near, 0 at the leash
            float alpha = Mathf.Lerp(0.15f, 1f, escape);
            ShowAnimatedSprite(_leechRing, _leechRingFrames, true, target.position, alpha);
        }

        // Pulls the beam back toward the King after a target escapes or is lost, then hides it.
        private void RetractBeam()
        {
            ShowAnimatedSprite(_leechRing, _leechRingFrames, false, Vector2.zero, 0f);
            if (_leechReach <= 0f)
            {
                DisableTetherVisual();
                return;
            }

            _leechReach = Mathf.Max(0f, _leechReach - _leechReachSpeed * 4f * Time.deltaTime);
            DrawBeam(BeamOrigin(), _leechReach, false);
        }

        private void ShowAnimatedSprite(SpriteRenderer target, Sprite[] frames, bool visible, Vector2 position, float alpha)
        {
            if (target == null)
            {
                return;
            }

            bool hasArt = frames != null && frames.Length > 0;
            target.gameObject.SetActive(visible && hasArt);
            if (!visible || !hasArt)
            {
                return;
            }

            int frame = Mathf.FloorToInt(Time.time * LeechFramesPerSecond) % frames.Length;
            target.sprite = frames[frame];
            target.transform.position = position;
            target.color = new Color(1f, 1f, 1f, alpha);
        }

        // Clears the leech when the King dies or is switched off (the unit pool reuses units).
        private void ResetLeech()
        {
            _tetherCandidate = null;
            _isTetherLocked = false;
            _leechReach = 0f;
            _leechRetryTimer = 0f;
            DisableTetherVisual();
        }

        private void DisableTetherVisual()
        {
            if (_leechLineRenderer != null && _leechLineRenderer.enabled)
            {
                _leechLineRenderer.enabled = false;
            }

            if (_leechTip != null)
            {
                _leechTip.gameObject.SetActive(false);
            }

            if (_leechRing != null)
            {
                _leechRing.gameObject.SetActive(false);
            }
        }

        private Transform FindNearestHostile(float radius)
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, radius, _hostileMask);
            Transform best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null)
                {
                    continue;
                }

                Health candidate = hits[i].GetComponentInParent<Health>();
                if (candidate == null || !candidate.IsAlive || candidate.Faction == _agent.Faction)
                {
                    continue;
                }

                float d = Vector2.Distance(transform.position, candidate.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = candidate.transform;
                }
            }

            return best;
        }
    }
}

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
        [SerializeField] private float _leechRange = 4.0f;
        [SerializeField] private float _leechChargeTime = 2.0f;
        [SerializeField] private int _leechDrainPerSecond = 6;
        [SerializeField] private LineRenderer _leechLineRenderer;

        private CombatAgent2D _agent;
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
        private float _tetherProximityElapsed;
        private bool _isTetherLocked;
        private float _tetherTickAccum;

        // Telegraph pass (Dec 6): the tether is faint while it charges and solid once it drains
        private static readonly Color TetherChargingColor = new Color(0.55f, 1f, 0.55f, 0.3f);
        private static readonly Color TetherLockedColor = new Color(0.55f, 1f, 0.55f, 0.95f);

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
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

        private void OnEnable()
        {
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

            _raiseTimer -= Time.deltaTime;
            _eruptionTimer -= Time.deltaTime;

            if (_raiseTimer <= 0f)
            {
                _raiseTimer = _raiseCooldown;
                ExecuteRaiseTheFallen();
            }

            if (_eruptionTimer <= 0f)
            {
                _eruptionTimer = _eruptionCooldown;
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

                    // The old TileTelegraph prefab was on the Default sorting layer (under the floor), so it never
                    // showed. Each square now fills over the telegraph time and flashes as it erupts.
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

            for (int i = 0; i < targetTiles.Count; i++)
            {
                Vector2 pos = targetTiles[i];
                if (_eruptionFireVfxPrefab != null)
                {
                    Instantiate(_eruptionFireVfxPrefab, pos, Quaternion.identity);
                }

                Collider2D[] hits = Physics2D.OverlapBoxAll(pos, hitSize, 0f, _hostileMask);
                for (int h = 0; h < hits.Length; h++)
                {
                    if (hits[h] == null)
                    {
                        continue;
                    }

                    Health victim = hits[h].GetComponentInParent<Health>();
                    if (victim != null && victim.IsAlive && victim.Faction != _agent.Faction)
                    {
                        victim.TakeDamage(new DamageInfo(_eruptionDamage, DamageType.Poison, gameObject, _agent.Faction, false));
                    }
                }
            }
        }

        private void UpdateSoulTether()
        {
            Transform nearest = FindNearestHostile(_leechRange);
            if (nearest == null || !HasLineOfSight(nearest.position))
            {
                _tetherCandidate = null;
                _tetherProximityElapsed = 0f;
                _isTetherLocked = false;
                DisableTetherVisual();
                return;
            }

            if (_tetherCandidate != nearest)
            {
                _tetherCandidate = nearest;
                _tetherProximityElapsed = 0f;
                _isTetherLocked = false;
            }

            if (!_isTetherLocked)
            {
                _tetherProximityElapsed += Time.deltaTime;
                if (_tetherProximityElapsed >= _leechChargeTime)
                {
                    _isTetherLocked = true;
                    _tetherTickAccum = 0f;
                    AIBarkPopup.Spawn(transform.position + Vector3.up * 1.25f, AIBarkType.Alert);
                }
                else
                {
                    // Telegraph pass (Dec 6): show the tether forming (faint) so the player knows to break line of
                    // sight or get out of range before it locks and starts draining
                    ShowTetherLine(TetherChargingColor);
                    return;
                }
            }

            // Leech HP
            ShowTetherLine(TetherLockedColor);

            _tetherTickAccum += Time.deltaTime;
            if (_tetherTickAccum >= 1.0f)
            {
                _tetherTickAccum -= 1.0f;
                Health victim = _tetherCandidate.GetComponentInParent<Health>();
                if (victim != null && victim.IsAlive)
                {
                    victim.TakeDamage(new DamageInfo(_leechDrainPerSecond, DamageType.Poison, gameObject, _agent.Faction, false));
                    _agent.Health.Heal(_leechDrainPerSecond);
                }
            }
        }

        private bool HasLineOfSight(Vector3 targetPos)
        {
            Vector2 origin = transform.position;
            Vector2 dir = (Vector2)targetPos - origin;
            return Physics2D.Raycast(origin, dir.normalized, dir.magnitude, _obstacleMask).collider == null;
        }

        private void ShowTetherLine(Color color)
        {
            if (_leechLineRenderer == null || _tetherCandidate == null)
            {
                return;
            }

            _leechLineRenderer.enabled = true;
            _leechLineRenderer.startColor = color;
            _leechLineRenderer.endColor = color;
            _leechLineRenderer.SetPosition(0, transform.position + Vector3.up * 0.4f);
            _leechLineRenderer.SetPosition(1, _tetherCandidate.position + Vector3.up * 0.3f);
        }

        private void DisableTetherVisual()
        {
            if (_leechLineRenderer != null && _leechLineRenderer.enabled)
            {
                _leechLineRenderer.enabled = false;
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

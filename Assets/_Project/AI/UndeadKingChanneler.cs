using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    // <summary>
    // Undead King Channeler is a special AI unit that can channel a ritual to raise undead from nearby graveyards.
    // </summary>
    [RequireComponent(typeof(FactionAI2D), typeof(Health), typeof(Rigidbody2D))]
    public class UndeadKingChanneler : MonoBehaviour
    {
        [Header("Channel Ritual")]
        [SerializeField, Min(1f)] private float _channelDurationMin = 3f;
        [SerializeField, Min(1f)] private float _channelDurationMax = 5f;
        [SerializeField, Min(4f)] private float _ritualCooldown = 22f;
        [SerializeField, Min(1)] private int _raiseGroupMin = 3;
        [SerializeField, Min(1)] private int _raiseGroupMax = 4;
        [SerializeField] private float _raiseRadius = 2.0f;
        [SerializeField] private float _structureAnchorRadius = 2.4f;
        [SerializeField] private GameObject _channelGroundVfxPrefab;
        [SerializeField] private GameObject _channelAuraVfxPrefab;
        [SerializeField] private GameObject _summonPulseVfxPrefab;
        [SerializeField] private GameObject _raiseBurstVfxPrefab;

        private FactionAI2D _ai;
        private Health _health;
        private Rigidbody2D _rb;
        private UndeadCrypt _crypt;
        private List<UndeadGraveyard> _graveyards;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _rivalTargetPos;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;
        private Action<Faction, FactionAI2D> _registerUnitCallback;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedUndead;

        private float _cooldownTimer;
        private float _repositionTimer;
        private Vector3 _currentAnchorPos;
        private bool _isChanneling;
        private SpriteRig2D _rig;

        public bool IsChanneling => _isChanneling;

        private void Awake()
        {
            _ai = GetComponent<FactionAI2D>();
            _health = GetComponent<Health>();
            _rb = GetComponent<Rigidbody2D>();
            TryGetComponent(out _rig);
            _cooldownTimer = 6f;
        }

        public void Configure(
            UndeadCrypt crypt,
            List<UndeadGraveyard> graveyards,
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 rivalTargetPos,
            Func<Faction, UnitRole, bool> canSpawnCheck,
            Action<Faction, FactionAI2D> registerUnitCallback,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedUndead)
        {
            _crypt = crypt;
            _graveyards = graveyards;
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _rivalTargetPos = rivalTargetPos;
            _canSpawnCheck = canSpawnCheck;
            _registerUnitCallback = registerUnitCallback;
            _pickWeightedUndead = pickWeightedUndead;
            _currentAnchorPos = crypt != null ? crypt.transform.position : transform.position;
        }

        private void Update()
        {
            if (_health == null || !_health.IsAlive || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            if (_isChanneling)
            {
                // Hold still while channeling so the player can punish/attack him freely
                _rb.linearVelocity = Vector2.zero;
                return;
            }

            // Periodically shift patrol anchor between the Crypt and Graveyard side structures
            _repositionTimer -= Time.deltaTime;
            if (_repositionTimer <= 0f)
            {
                _repositionTimer = 12f;
                PickNextStructureAnchor();
            }

            // Do not start a new channel while actively swinging in melee
            if (_ai.CurrentState == AIState.Attack || _ai.CurrentState == AIState.Chase)
            {
                return;
            }

            _cooldownTimer -= Time.deltaTime;
            if (_cooldownTimer > 0f)
            {
                return;
            }

            if (_canSpawnCheck != null && !_canSpawnCheck(Faction.Undead, UnitRole.Resident))
            {
                _cooldownTimer = 4f;
                return;
            }

            // Move close to the chosen Crypt or Graveyard before beginning the 3-5s channel
            if (Vector2.Distance(transform.position, _currentAnchorPos) > _structureAnchorRadius)
            {
                Vector2 dir = ((Vector2)_currentAnchorPos - (Vector2)transform.position).normalized;
                _rb.linearVelocity = dir * 3.2f;
                if (_rig != null && dir.sqrMagnitude > 0.001f)
                {
                    _rig.SetFacing(dir);
                }
                return;
            }

            StartCoroutine(ChannelRaiseRoutine());
        }

        private IEnumerator ChannelRaiseRoutine()
        {
            _isChanneling = true;
            _ai.enabled = false;
            _rb.linearVelocity = Vector2.zero;

            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.3f, AIBarkType.Rally);

            GameObject groundVfx = _channelGroundVfxPrefab != null
                ? Instantiate(_channelGroundVfxPrefab, transform.position, Quaternion.identity, transform)
                : null;
            GameObject auraVfx = _channelAuraVfxPrefab != null
                ? Instantiate(_channelAuraVfxPrefab, transform.position, Quaternion.identity, transform)
                : null;

            float duration = UnityEngine.Random.Range(_channelDurationMin, _channelDurationMax);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                if (_health == null || !_health.IsAlive)
                {
                    if (groundVfx != null)
                    {
                        Destroy(groundVfx);
                    }
                    if (auraVfx != null)
                    {
                        Destroy(auraVfx);
                    }
                    _isChanneling = false;
                    yield break;
                }

                _rb.linearVelocity = Vector2.zero;
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (groundVfx != null)
            {
                Destroy(groundVfx);
            }
            if (auraVfx != null)
            {
                Destroy(auraVfx);
            }

            if (_health != null && _health.IsAlive)
            {
                if (_summonPulseVfxPrefab != null)
                {
                    GameObject pulse = Instantiate(_summonPulseVfxPrefab, transform.position, Quaternion.identity);
                    Destroy(pulse, 0.6f);
                }

                RaiseUndeadGroup();
            }

            _ai.enabled = true;
            _isChanneling = false;
            _cooldownTimer = _ritualCooldown;
            PickNextStructureAnchor();
        }

        private void RaiseUndeadGroup()
        {
            if (_pickWeightedUndead == null)
            {
                return;
            }

            AISoundCues.Raise(AISoundCue.UndeadRaised, transform.position); // Dec 13: sound hook
            int count = UnityEngine.Random.Range(_raiseGroupMin, _raiseGroupMax + 1);
            for (int i = 0; i < count; i++)
            {
                if (_canSpawnCheck != null && !_canSpawnCheck(Faction.Undead, UnitRole.Resident))
                {
                    break;
                }

                (GameObject prefab, UnitConfig config) = _pickWeightedUndead(Faction.Undead);
                if (prefab == null)
                {
                    continue;
                }

                Vector3 spawnPos = FindValidRaisePoint();
                GameObject unitObj = Instantiate(prefab, spawnPos, Quaternion.identity);

                if (_raiseBurstVfxPrefab != null)
                {
                    GameObject burst = Instantiate(_raiseBurstVfxPrefab, spawnPos, Quaternion.identity);
                    Destroy(burst, 0.75f);
                }

                if (unitObj.TryGetComponent(out CombatAgent2D combat) && config != null)
                {
                    combat.Initialize(config);
                }

                if (unitObj.TryGetComponent(out FactionAI2D ai))
                {
                    ai.SetFloorQuery(_floor);
                    ai.ConfigureRole(UnitRole.Resident, _currentAnchorPos, _obstacleMask, _factionData, _rivalTargetPos);
                    _registerUnitCallback?.Invoke(Faction.Undead, ai);
                }
            }
        }

        private void PickNextStructureAnchor()
        {
            List<Vector3> candidates = new List<Vector3>();
            if (_crypt != null && !_crypt.IsDestroyed)
            {
                candidates.Add(_crypt.transform.position);
            }

            if (_graveyards != null)
            {
                for (int i = 0; i < _graveyards.Count; i++)
                {
                    if (_graveyards[i] != null && !_graveyards[i].IsDestroyed)
                    {
                        candidates.Add(_graveyards[i].transform.position);
                    }
                }
            }

            if (candidates.Count > 0)
            {
                _currentAnchorPos = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            }
        }

        private Vector3 FindValidRaisePoint()
        {
            for (int i = 0; i < 12; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * _raiseRadius;
                Vector2Int cell = _floor != null ? _floor.WorldToCell(candidate) : Vector2Int.zero;

                if (_floor != null && (!_floor.IsOnFloor(cell) || !_floor.IsWalkable(cell)))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.35f, _obstacleMask) == null)
                {
                    return candidate;
                }
            }

            return transform.position;
        }
    }
}

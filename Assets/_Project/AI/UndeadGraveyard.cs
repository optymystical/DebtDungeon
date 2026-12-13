using UnityEngine;
using System;
using System.Collections;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(Health))]
    public class UndeadGraveyard : MonoBehaviour, IKillReward
    {
        [Header("Rewards")]
        [SerializeField] private string _displayName = "Undead Graveyard";
        [SerializeField] private int _xpReward = 25;
        [SerializeField] private int _goldReward = 12;
        [SerializeField] private MobRarity _rarity = MobRarity.Common;

        [Header("Graveyard Necromancer")]
        [SerializeField] private GameObject _necromancerPrefab;
        [SerializeField] private UnitConfig _necromancerConfig;
        [SerializeField, Min(6f)] private float _necromancerRaiseInterval = 24f;
        [SerializeField] private float _necromancerChannelSeconds = 2.5f;
        [SerializeField, Min(1)] private int _smallRaiseMin = 1;
        [SerializeField, Min(1)] private int _smallRaiseMax = 2;
        [SerializeField] private float _raiseRadius = 1.6f;

        private Health _health;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _rivalTargetPos;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;
        private Action<Faction, FactionAI2D> _registerUnitCallback;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedUndead;

        private FactionAI2D _necromancerAI;
        private float _raiseTimer;
        private bool _isChanneling;
        private bool _isDestroyed;

        public string DisplayName => _displayName;
        public int XpReward => _xpReward;
        public int GoldReward => _goldReward;
        public MobRarity Rarity => _rarity;
        public bool IsDestroyed => _isDestroyed || _health == null || !_health.IsAlive;

        private void Awake()
        {
            _health = GetComponent<Health>();            
            _raiseTimer = UnityEngine.Random.Range(6f, _necromancerRaiseInterval * 0.6f);
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Died += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Died -= HandleDied;
            }
        }

        public void Configure(
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 rivalTargetPos,
            Func<Faction, UnitRole, bool> canSpawnCheck,
            Action<Faction, FactionAI2D> registerUnitCallback,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedUndead)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _rivalTargetPos = rivalTargetPos;
            _canSpawnCheck = canSpawnCheck;
            _registerUnitCallback = registerUnitCallback;
            _pickWeightedUndead = pickWeightedUndead;

            SpawnGraveyardNecromancer();
        }
        public void SetSpawnIntervalMultiplier(float multiplier)
        {
            _necromancerRaiseInterval *= Mathf.Clamp(multiplier, 0.4f, 3f);
            _raiseTimer = Mathf.Min(_raiseTimer, _necromancerRaiseInterval);
        }

        private void SpawnGraveyardNecromancer()
        {
            if (_necromancerPrefab == null)
            {
                return;
            }

            Vector3 spawnPos = FindValidPointAround(1.25f);
            GameObject necroObj = UnitPoolManager.Spawn(_necromancerPrefab, spawnPos, Quaternion.identity);

            if (necroObj.TryGetComponent(out CombatAgent2D combat) && _necromancerConfig != null)
            {
                combat.Initialize(_necromancerConfig);
            }

            if (necroObj.TryGetComponent(out FactionAI2D ai))
            {
                _necromancerAI = ai;
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Guard, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Undead, ai);
            }
        }

        private void Update()
        {
            if (IsDestroyed || _isChanneling || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            // Requires a living Necromancer stationed at this Graveyard to perform the smaller raise
            if (_necromancerAI == null || !_necromancerAI.IsAlive)
            {
                return;
            }

            if (_necromancerAI.CurrentState == AIState.Attack)
            {
                return;
            }

            _raiseTimer -= Time.deltaTime;
            if (_raiseTimer > 0f)
            {
                return;
            }

            if (_canSpawnCheck != null && !_canSpawnCheck(Faction.Undead, UnitRole.Resident))
            {
                _raiseTimer = 4f;
                return;
            }

            StartCoroutine(NecromancerSmallRaiseRoutine());
        }

        private IEnumerator NecromancerSmallRaiseRoutine()
        {
            _isChanneling = true;
            _necromancerAI.enabled = false;

            if (_necromancerAI.TryGetComponent(out Rigidbody2D rb))
            {
                rb.linearVelocity = Vector2.zero;
            }

            AIBarkPopup.Spawn(_necromancerAI.transform.position + Vector3.up * 1.0f, AIBarkType.Rally);

            float elapsed = 0f;
            while (elapsed < _necromancerChannelSeconds)
            {
                if (IsDestroyed || _necromancerAI == null || !_necromancerAI.IsAlive)
                {
                    _isChanneling = false;
                    yield break;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (!IsDestroyed && _necromancerAI != null && _necromancerAI.IsAlive && _pickWeightedUndead != null)
            {
                AISoundCues.Raise(AISoundCue.UndeadRaised, _necromancerAI.transform.position); // Dec 13: sound hook
                int count = UnityEngine.Random.Range(_smallRaiseMin, _smallRaiseMax + 1);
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

                    Vector3 spawnPos = FindValidPointAround(_raiseRadius);
                    GameObject unitObj = UnitPoolManager.Spawn(prefab, spawnPos, Quaternion.identity);

                    if (unitObj.TryGetComponent(out CombatAgent2D combat) && config != null)
                    {
                        combat.Initialize(config);
                    }

                    if (unitObj.TryGetComponent(out FactionAI2D ai))
                    {
                        ai.SetFloorQuery(_floor);
                        ai.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                        _registerUnitCallback?.Invoke(Faction.Undead, ai);
                    }
                }
            }

            if (_necromancerAI != null && _necromancerAI.IsAlive)
            {
                _necromancerAI.enabled = true;
            }

            _isChanneling = false;
            _raiseTimer = _necromancerRaiseInterval;
        }

        private void HandleDied(KillInfo kill)
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            GameEvents.RaiseSideStructureDestroyed(Faction.Undead, transform.position);
            Destroy(gameObject, 0.15f);
        }

        private Vector3 FindValidPointAround(float radius)
        {
            for (int i = 0; i < 10; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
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

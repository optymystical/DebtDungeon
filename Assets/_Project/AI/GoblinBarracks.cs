using System;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Goblin Barracks is a building that can recruit Goblin Civilians into combat units.
    /// <summary>
    [RequireComponent(typeof(Health))]
    public class GoblinBarracks : MonoBehaviour, IKillReward
    {
        [Header("Rewards")]
        [SerializeField] private string _displayName = "Goblin Barracks";
        [SerializeField] private int _xpReward = 50;
        [SerializeField] private int _goldReward = 25;
        [SerializeField] private MobRarity _rarity = MobRarity.Rare;

        [Header("Recruitment")]
        [SerializeField] private float _recruitRadius = 1.65f;
        [SerializeField] private float _troopSpawnOffset = 1.6f;

        [Header("Hut Boss")]
        [SerializeField] private GameObject _bossPrefab;
        [SerializeField] private UnitConfig _bossConfig;
        [SerializeField] private float _bossSpawnOffset = 2.0f;

        private Health _health;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _rivalTargetPos;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;
        private Action<Faction, FactionAI2D> _registerUnitCallback;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedTroop;

        private bool _bossSpawned;
        private bool _isDestroyed;

        public string DisplayName => _displayName;
        public int XpReward => _xpReward;
        public int GoldReward => _goldReward;
        public MobRarity Rarity => _rarity;
        public float RecruitRadius => _recruitRadius;
        public bool IsDestroyed => _isDestroyed || _health == null || !_health.IsAlive;

        private void Awake()
        {
            _health = GetComponent<Health>();            
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Damaged += HandleDamaged;
                _health.Died += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Damaged -= HandleDamaged;
                _health.Died -= HandleDied;
            }
        }

        public void ConfigureFromFloor(
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 rivalTargetPos,
            Func<Faction, UnitRole, bool> canSpawnCheck,
            Action<Faction, FactionAI2D> registerUnitCallback,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedTroop)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _rivalTargetPos = rivalTargetPos;
            _canSpawnCheck = canSpawnCheck;
            _registerUnitCallback = registerUnitCallback;
            _pickWeightedTroop = pickWeightedTroop;
        }

        public bool NeedsTroops()
        {
            if (IsDestroyed || _canSpawnCheck == null)
            {
                return false;
            }

            return _canSpawnCheck(Faction.Goblin, UnitRole.Resident)
                || _canSpawnCheck(Faction.Goblin, UnitRole.Guard);
        }

        /// <summary>
        /// Converts a Goblin Civilian that reached the Barracks into a weighted Goblin combat unit.
        /// </summary>
        public bool TryRecruitCivilian(GoblinCivilian civilian)
        {
            if (IsDestroyed || civilian == null || _pickWeightedTroop == null)
            {
                return false;
            }

            UnitRole targetRole = (_canSpawnCheck != null && _canSpawnCheck(Faction.Goblin, UnitRole.Resident))
                ? UnitRole.Resident
                : UnitRole.Guard;

            if (_canSpawnCheck != null && !_canSpawnCheck(Faction.Goblin, targetRole))
            {
                return false;
            }

            (GameObject prefab, UnitConfig config) = _pickWeightedTroop(Faction.Goblin);
            if (prefab == null)
            {
                return false;
            }

            Vector3 spawnPos = FindClearPointAround(_troopSpawnOffset);
            GameObject unitObj = Instantiate(prefab, spawnPos, Quaternion.identity);

            if (unitObj.TryGetComponent(out CombatAgent2D combat) && config != null)
            {
                combat.Initialize(config);
            }

            if (unitObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(targetRole, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Goblin, ai);
            }

            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.2f, AIBarkType.Rally);
            Destroy(civilian.gameObject);
            return true;
        }

        private void HandleDamaged(DamageInfo info, int amount)
        {
            if (IsDestroyed || _bossSpawned || _bossPrefab == null)
            {
                return;
            }

            if (_health.CurrentHealth <= _health.MaxHealth * 0.5f)
            {
                _bossSpawned = true;
                SpawnBoss();
            }
        }

        private void SpawnBoss()
        {
            Vector3 spawnPos = FindClearPointAround(_bossSpawnOffset, 0.6f);
            GameObject bossObj = Instantiate(_bossPrefab, spawnPos, Quaternion.identity);

            if (bossObj.TryGetComponent(out CombatAgent2D combat) && _bossConfig != null)
            {
                combat.Initialize(_bossConfig);
            }

            if (bossObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Guard, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Goblin, ai);
            }
        }

        private void HandleDied(KillInfo kill)
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            GameEvents.RaiseSpawnerDestroyed(Faction.Goblin, transform.position);
            Destroy(gameObject, 0.15f);
        }

        private Vector3 FindClearPointAround(float radius, float clearanceRadius = 0.35f)
        {
            // First try the requested ring, then fall back to a tighter ring if the Barracks is near a wall
            float[] radii = { radius, radius * 0.65f };

            foreach (float r in radii)
            {
                for (int i = 0; i < 12; i++)
                {
                    float angle = (i / 12f) * Mathf.PI * 2f;
                    Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * r;
                    Vector2Int cell = _floor != null ? _floor.WorldToCell(candidate) : Vector2Int.zero;

                    if (_floor != null && (!_floor.IsOnFloor(cell) || !_floor.IsWalkable(cell)))
                    {
                        continue;
                    }

                    if (Physics2D.OverlapCircle(candidate, clearanceRadius, _obstacleMask) == null)
                    {
                        return candidate;
                    }
                }
            }

            // Last resort: spawn on the Barracks tile center itself rather than blindly 2 units south into a wall
            return transform.position;
        }
    }
}

using UnityEngine;
using System;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{

    /// <summary>
    /// Goblin Civilian Hut is a building that can house Goblin Civilians.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class GoblinCivilianHut : MonoBehaviour, IKillReward
    {
        [Header("Rewards")]
        [SerializeField] private string _displayName = "Goblin Hut";
        [SerializeField] private int _xpReward = 20;
        [SerializeField] private int _goldReward = 10;
        [SerializeField] private MobRarity _rarity = MobRarity.Common;

        [Header("Civilian Spawning")]
        [SerializeField] private GameObject _civilianPrefab;
        [SerializeField] private UnitConfig _civilianConfig;
        [SerializeField, Min(3f)] private float _spawnInterval = 18f;
        [SerializeField] private float _spawnRadius = 1.25f;

        private Health _health;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Func<bool> _canSpawnCivilian;
        private Action<GoblinCivilian> _registerCivilian;

        private float _timer;
        private bool _isDestroyed;

        public string DisplayName => _displayName;
        public int XpReward => _xpReward;
        public int GoldReward => _goldReward;
        public MobRarity Rarity => _rarity;
        public bool IsDestroyed => _isDestroyed || _health == null || !_health.IsAlive;

        private void Awake()
        {
            _health = GetComponent<Health>();           
            _timer = UnityEngine.Random.Range(2f, _spawnInterval * 0.5f);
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
            Func<bool> canSpawnCivilian,
            Action<GoblinCivilian> registerCivilian)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _canSpawnCivilian = canSpawnCivilian;
            _registerCivilian = registerCivilian;
        }

        public void SetSpawnIntervalMultiplier(float multiplier)
        {
            _spawnInterval *= Mathf.Clamp(multiplier, 0.4f, 3f);
            _timer = Mathf.Min(_timer, _spawnInterval);
        }

        private void Update()
        {
            if (IsDestroyed || _civilianPrefab == null)
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }

            _timer = _spawnInterval;
            if (_canSpawnCivilian != null && !_canSpawnCivilian())
            {
                return;
            }

            SpawnCivilian();
        }

        private void SpawnCivilian()
        {
            Vector3 spawnPos = FindWalkablePointAround(_spawnRadius);
            GameObject obj = UnitPoolManager.Spawn(_civilianPrefab, spawnPos, Quaternion.identity);

            if (obj.TryGetComponent(out CombatAgent2D combat) && _civilianConfig != null)
            {
                combat.Initialize(_civilianConfig);
            }

            if (obj.TryGetComponent(out GoblinCivilian civilian))
            {
                civilian.Initialize(_floor, _factionData, _obstacleMask, transform.position);
                _registerCivilian?.Invoke(civilian);
            }
        }

        private void HandleDied(KillInfo kill)
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            GameEvents.RaiseSideStructureDestroyed(Faction.Goblin, transform.position);
            Destroy(gameObject, 0.15f);
        }

        private Vector3 FindWalkablePointAround(float radius)
        {
            for (int i = 0; i < 10; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
                if (_floor != null && !_floor.IsWalkable(_floor.WorldToCell(candidate)))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.3f, _obstacleMask) == null)
                {
                    return candidate;
                }
            }

            return transform.position;
        }
    }
}

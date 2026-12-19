using DebtDungeon.Core;
using System;
using UnityEngine;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Spawns spiderlings and manages the spider pit.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class SpiderPitSpawner : MonoBehaviour, IKillReward
    {
        [Header("Rewards")]
        [SerializeField] private string _displayName = "Spider Pit";
        [SerializeField] private int _xpReward = 50;
        [SerializeField] private int _goldReward = 25;
        [SerializeField] private MobRarity _rarity = MobRarity.Rare;

        [Header("Spawning")]
        [SerializeField] private GameObject _spiderlingPrefab;
        [SerializeField] private UnitConfig _spiderlingConfig;
        [SerializeField, Min(5f)] private float _spawnInterval = 28f;
        [SerializeField, Min(1)] private int _batchMin = 4;
        [SerializeField, Min(1)] private int _batchMax = 6;
        [SerializeField] private float _spawnRadius = 1.8f;

        [Header("Maturation")]
        [SerializeField] private float _growMinSeconds = 18f;
        [SerializeField] private float _growMaxSeconds = 30f;

        [Header("Hut Boss")]
        [SerializeField] private GameObject _bossPrefab;
        [SerializeField] private UnitConfig _bossConfig;
        [SerializeField] private float _bossSpawnOffset = 2.2f;

        [Header("Web Tending")]
        [SerializeField] private GameObject _webTilePrefab;
        [SerializeField] private float _webTendInterval = 16f;
        [SerializeField] private float _webRadius = 2.6f;

        private Health _health;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _rivalTargetPos;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;
        private Action<Faction, FactionAI2D> _registerUnitCallback;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedAdult;

        private float _spawnTimer;
        private float _webTimer;
        private bool _bossSpawned;
        private bool _isDestroyed;

        public string DisplayName => _displayName;
        public int XpReward => _xpReward;
        public int GoldReward => _goldReward;
        public MobRarity Rarity => _rarity;
        public float SpawnInterval => _spawnInterval;
        public bool IsDestroyed => _isDestroyed || _health == null || !_health.IsAlive;

        private void Awake()
        {
            _health = GetComponent<Health>();            
            _spawnTimer = 4f;
            _webTimer = _webTendInterval * 0.5f;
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
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedAdult)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _rivalTargetPos = rivalTargetPos;
            _canSpawnCheck = canSpawnCheck;
            _registerUnitCallback = registerUnitCallback;
            _pickWeightedAdult = pickWeightedAdult;
        }

        public void SetSpawnIntervalMultiplier(float multiplier)
        {
            _spawnInterval *= Mathf.Clamp(multiplier, 0.4f, 3f);
            _spawnTimer = Mathf.Min(_spawnTimer, _spawnInterval);
        }

        private void Update()
        {
            if (IsDestroyed || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = _spawnInterval;
                ReleaseSpiderlingBatch();
            }

            if (_webTilePrefab != null)
            {
                _webTimer -= Time.deltaTime;
                if (_webTimer <= 0f)
                {
                    _webTimer = _webTendInterval;
                    TendWebPatch();
                }
            }
        }

        private void ReleaseSpiderlingBatch()
        {
            if (_spiderlingPrefab == null)
            {
                return;
            }

            int count = UnityEngine.Random.Range(_batchMin, _batchMax + 1);
            int spawned = 0;

            for (int i = 0; i < count; i++)
            {
                if (_canSpawnCheck != null && !_canSpawnCheck(Faction.Spider, UnitRole.Resident))
                {
                    break;
                }

                Vector3 pos = FindClearPointAround(_spawnRadius);
                SpawnSpiderlingAt(pos);
                spawned++;
            }

            if (spawned > 0)
            {
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.2f, AIBarkType.Rally);
            }
        }

        public GameObject SpawnSpiderlingAt(Vector3 position)
        {
            if (_spiderlingPrefab == null)
            {
                return null;
            }

            GameObject obj = UnitPoolManager.Spawn(_spiderlingPrefab, position, Quaternion.identity);
            AISoundCues.Raise(AISoundCue.SpiderHatch, position); // Dec 13: sound hook

            if (obj.TryGetComponent(out CombatAgent2D combat) && _spiderlingConfig != null)
            {
                combat.Initialize(_spiderlingConfig);
            }

            if (obj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Spider, ai);
            }

            if (obj.TryGetComponent(out SpiderlingGrowth growth))
            {
                growth.Configure(
                    _floor,
                    _factionData,
                    _obstacleMask,
                    transform.position,
                    _rivalTargetPos,
                    _growMinSeconds,
                    _growMaxSeconds,
                    _pickWeightedAdult,
                    _registerUnitCallback);
            }

            return obj;
        }

        private void TendWebPatch()
        {
            Vector3 candidate = FindClearPointAround(_webRadius);
            if (Physics2D.OverlapCircle(candidate, 0.45f) == null)
            {
                Instantiate(_webTilePrefab, candidate, Quaternion.identity);
            }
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
                SpawnQueen();
            }
        }

        private void SpawnQueen()
        {
            Vector3 spawnPos = FindClearPointAround(_bossSpawnOffset);
            AISoundCues.Raise(AISoundCue.SpiderSummon, spawnPos); // Dec 13: sound hook (the queen bursts out)
            GameObject bossObj = Instantiate(_bossPrefab, spawnPos, Quaternion.identity);

            if (bossObj.TryGetComponent(out CombatAgent2D combat) && _bossConfig != null)
            {
                combat.Initialize(_bossConfig);
            }

            if (bossObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Guard, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Spider, ai);
            }

            if (bossObj.TryGetComponent(out SpiderBroodSummoner summoner))
            {
                summoner.Configure(this, _canSpawnCheck, _floor, _obstacleMask);
            }
        }

        private void HandleDied(KillInfo kill)
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            GameEvents.RaiseSpawnerDestroyed(Faction.Spider, transform.position);
            Destroy(gameObject, 0.15f);
        }

        private Vector3 FindClearPointAround(float radius)
        {
            for (int i = 0; i < 12; i++)
            {
                float angle = (i / 12f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.2f, 0.2f);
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

using UnityEngine;
using DebtDungeon.Core;
using System;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(Health))]
    public class BroodSac2D : MonoBehaviour, IKillReward
    {
        [Header("Rewards")]
        [SerializeField] private string _displayName = "Brood Sac";
        [SerializeField] private int _xpReward = 15;
        [SerializeField] private int _goldReward = 15;
        [SerializeField] private MobRarity _rarity = MobRarity.Common;

        [Header("Fallback Hatch")]
        [SerializeField] private float _hatchDelay = 5.0f;
        [SerializeField] private int _hatchCount = 3;

        [Header("Pit Spawning")]
        [SerializeField] private GameObject _spiderlingPrefab;
        [SerializeField] private UnitConfig _spiderlingConfig;
        [SerializeField] private GameObject _goldDropPrefab;
        [SerializeField, Min(2)] private int _burstMin = 2;
        [SerializeField, Min(2)] private int _burstMax = 4;
        [SerializeField] private float _spawnRadius = 1.1f;

        private Health _health;
        private Faction _faction = Faction.Spider;
        private LayerMask _obstacleMask;
        private float _timer;
        private bool _resolved;

        
        private SpiderPitSpawner _pit;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private Vector3 _rivalTargetPos;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;
        private Action<Faction, FactionAI2D> _registerUnitCallback;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedAdult;
        private bool _pitLinkedMode;
        private float _dripInterval = 56f;

        public string DisplayName => _displayName;
        public int XpReward => _xpReward;
        public int GoldReward => _goldReward;
        public MobRarity Rarity => _rarity;

       
        public void Initialize(Faction faction, GameObject skitterlingPrefab, UnitConfig config, LayerMask obstacleMask)
        {
            _faction = faction;
            _spiderlingPrefab = skitterlingPrefab;
            _spiderlingConfig = config;
            _obstacleMask = obstacleMask;
            _timer = _hatchDelay;
            _pitLinkedMode = false;
        }
                
        public void SetupFromPit(
            SpiderPitSpawner pit,
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 rivalTargetPos,
            Func<Faction, UnitRole, bool> canSpawnCheck,
            Action<Faction, FactionAI2D> registerUnitCallback,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedAdult)
        {
            _pit = pit;
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _rivalTargetPos = rivalTargetPos;
            _canSpawnCheck = canSpawnCheck;
            _registerUnitCallback = registerUnitCallback;
            _pickWeightedAdult = pickWeightedAdult;
            _pitLinkedMode = true;

            
            _dripInterval = (_pit != null ? _pit.SpawnInterval : 28f) * 2f;
            _timer = UnityEngine.Random.Range(_dripInterval * 0.35f, _dripInterval);
        }

        private void Awake()
        {
            _health = GetComponent<Health>();
            _timer = _hatchDelay;
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Died += HandleSacDestroyed;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Died -= HandleSacDestroyed;
            }
        }

        private void Update()
        {
            if (_resolved || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            _timer -= Time.deltaTime;
            float pulse = 1.0f + Mathf.Sin(Time.time * 10f) * 0.08f;
            transform.localScale = Vector3.one * pulse;

            if (_timer <= 0f)
            {
                if (_pitLinkedMode)
                {
                    _timer = _dripInterval;
                    if (_canSpawnCheck == null || _canSpawnCheck(_faction, UnitRole.Resident))
                    {
                        SpawnSingleSpiderling();
                    }
                }
                else
                {
                    HatchLegacy();
                }
            }
        }

        private void HandleSacDestroyed(KillInfo kill)
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;

            if (_pitLinkedMode)
            {
                int burstCount = UnityEngine.Random.Range(_burstMin, _burstMax + 1);
                for (int i = 0; i < burstCount; i++)
                {
                    if (_canSpawnCheck != null && !_canSpawnCheck(_faction, UnitRole.Resident))
                    {
                        break;
                    }

                    SpawnSingleSpiderling();
                }

                if (_goldDropPrefab != null)
                {
                    Instantiate(_goldDropPrefab, FindValidPoint(), Quaternion.identity);
                }
                else
                {
                    GameEvents.RaiseGoldCollected(_goldReward);
                }
            }

            GameEvents.RaiseSideStructureDestroyed(_faction, transform.position);
            Destroy(gameObject, 0.1f);
        }

        private void HatchLegacy()
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;

            if (_spiderlingPrefab != null)
            {
                AISoundCues.Raise(AISoundCue.SpiderHatch, transform.position); // Dec 13: sound hook
                for (int i = 0; i < _hatchCount; i++)
                {
                    Vector3 spawnPos = FindValidPoint();
                    GameObject unit = Instantiate(_spiderlingPrefab, spawnPos, Quaternion.identity);

                    if (unit.TryGetComponent(out CombatAgent2D combat) && _spiderlingConfig != null)
                    {
                        combat.Initialize(_spiderlingConfig);
                    }

                    if (unit.TryGetComponent(out FactionAI2D ai))
                    {
                        ai.SetFloorQuery(_floor);
                        ai.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, _factionData, spawnPos);
                    }
                }
            }

            Destroy(gameObject);
        }

        private void SpawnSingleSpiderling()
        {
            Vector3 pos = FindValidPoint();
            if (_pit != null && !_pit.IsDestroyed)
            {
                _pit.SpawnSpiderlingAt(pos);
                return;
            }

            if (_spiderlingPrefab == null)
            {
                return;
            }

            GameObject obj = UnitPoolManager.Spawn(_spiderlingPrefab, pos, Quaternion.identity);
            AISoundCues.Raise(AISoundCue.SpiderHatch, pos); // Dec 13: sound hook
            if (obj.TryGetComponent(out CombatAgent2D combat) && _spiderlingConfig != null)
            {
                combat.Initialize(_spiderlingConfig);
            }

            if (obj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(_faction, ai);
            }

            if (obj.TryGetComponent(out SpiderlingGrowth growth))
            {
                growth.Configure(
                    _floor,
                    _factionData,
                    _obstacleMask,
                    transform.position,
                    _rivalTargetPos,
                    18f,
                    30f,
                    _pickWeightedAdult,
                    _registerUnitCallback);
            }
        }

        private Vector3 FindValidPoint()
        {
            for (int i = 0; i < 10; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * _spawnRadius;

                if (_floor != null)
                {
                    Vector2Int cell = _floor.WorldToCell(candidate);
                    if (!_floor.IsOnFloor(cell) || !_floor.IsWalkable(cell))
                    {
                        continue;
                    }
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

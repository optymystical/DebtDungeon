using UnityEngine;
using System;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(FactionAI2D), typeof(Health))]
    public class SpiderBroodSummoner : MonoBehaviour
    {
        [Header("Combat Summons")]
        [SerializeField] private GameObject _spiderlingPrefab;
        [SerializeField] private UnitConfig _spiderlingConfig;
        [SerializeField, Min(4f)] private float _summonCooldown = 14f;
        [SerializeField, Min(1)] private int _summonCountMin = 2;
        [SerializeField, Min(1)] private int _summonCountMax = 3;
        [SerializeField] private float _summonRadius = 1.4f;

        private FactionAI2D _ai;
        private Health _health;
        private SpiderPitSpawner _pit;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;

        // Direct fallback references when spawned outside the Pit (e.g. SingleEnemy or matured Broodguard)
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _homePos;
        private Vector3 _rivalTargetPos;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedAdult;
        private Action<Faction, FactionAI2D> _registerUnitCallback;

        private float _cooldownTimer;

        private void Awake()
        {
            _ai = GetComponent<FactionAI2D>();
            _health = GetComponent<Health>();
            _cooldownTimer = 3f;
        }

        public void Configure(SpiderPitSpawner pit, Func<Faction, UnitRole, bool> canSpawnCheck,
            IFloorQuery floor = null, LayerMask obstacleMask = default)
        {
            _pit = pit;
            _canSpawnCheck = canSpawnCheck;
            _floor = floor;
            _obstacleMask = obstacleMask;
        }      

        public void ConfigureDirect(
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 homePos,
            Vector3 rivalTargetPos,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedAdult,
            Action<Faction, FactionAI2D> registerUnitCallback,
            Func<Faction, UnitRole, bool> canSpawnCheck = null)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _homePos = homePos;
            _rivalTargetPos = rivalTargetPos;
            _pickWeightedAdult = pickWeightedAdult;
            _registerUnitCallback = registerUnitCallback;
            _canSpawnCheck = canSpawnCheck;
        }

        private void Update()
        {
            if (_health == null || !_health.IsAlive || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            bool inCombat = _ai.CurrentState == AIState.Chase || _ai.CurrentState == AIState.Attack;
            if (!inCombat)
            {
                return;
            }

            _cooldownTimer -= Time.deltaTime;
            if (_cooldownTimer > 0f)
            {
                return;
            }

            _cooldownTimer = _summonCooldown;
            SummonCombatSpiderlings();
        }

        private void SummonCombatSpiderlings()
        {
            int count = UnityEngine.Random.Range(_summonCountMin, _summonCountMax + 1);
            int spawned = 0;

            for (int i = 0; i < count; i++)
            {
                if (_canSpawnCheck != null && !_canSpawnCheck(Faction.Spider, UnitRole.Resident))
                {
                    break;
                }

                Vector3 pos = FindValidSummonPoint();
                if (_pit != null && !_pit.IsDestroyed)
                {
                    _pit.SpawnSpiderlingAt(pos);
                    spawned++;
                }
                else if (_spiderlingPrefab != null)
                {
                    SpawnDirectSpiderling(pos);
                    spawned++;
                }
            }

            if (spawned > 0)
            {
                AISoundCues.Raise(AISoundCue.SpiderSummon, transform.position); // Dec 13: sound hook
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.0f, AIBarkType.Rally);
            }
        }

        private void SpawnDirectSpiderling(Vector3 pos)
        {
            GameObject obj = Instantiate(_spiderlingPrefab, pos, Quaternion.identity);
            if (obj.TryGetComponent(out CombatAgent2D combat) && _spiderlingConfig != null)
            {
                combat.Initialize(_spiderlingConfig);
            }

            if (obj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Resident, _homePos, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Spider, ai);
            }

            if (obj.TryGetComponent(out SpiderlingGrowth growth))
            {
                growth.Configure(_floor, _factionData, _obstacleMask, _homePos, _rivalTargetPos, 18f, 30f, _pickWeightedAdult, _registerUnitCallback);
            }
        }

        private Vector3 FindValidSummonPoint()
        {
            for (int i = 0; i < 10; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * _summonRadius;
                Vector2Int cell = _floor != null ? _floor.WorldToCell(candidate) : Vector2Int.zero;

                if (_floor != null && (!_floor.IsOnFloor(cell) || !_floor.IsWalkable(cell)))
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

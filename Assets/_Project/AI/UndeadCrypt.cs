using UnityEngine;
using System;
using System.Collections.Generic;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    // <summary>
    // Undead Crypt is a special structure that can spawn an Undead King Channeler and scatter props around it.
    // </summary>
    [RequireComponent(typeof(Health))]
    public class UndeadCrypt : MonoBehaviour, IKillReward
    {
        [Header("Rewards")]
        [SerializeField] private string _displayName = "Undead Crypt";
        [SerializeField] private int _xpReward = 50;
        [SerializeField] private int _goldReward = 25;
        [SerializeField] private MobRarity _rarity = MobRarity.Rare;

        [Header("Undead King")]
        [SerializeField] private GameObject _kingPrefab;
        [SerializeField] private UnitConfig _kingConfig;
        [SerializeField] private float _kingSpawnOffset = 2.2f;

        [Header("Undead Props")]
        [SerializeField] private GameObject _bonePilePropPrefab;
        [SerializeField, Min(0)] private int _propCount = 3;
        [SerializeField] private float _propRadius = 2.8f;

        private Health _health;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _rivalTargetPos;
        private Func<Faction, UnitRole, bool> _canSpawnCheck;
        private Action<Faction, FactionAI2D> _registerUnitCallback;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedUndead;

        private UndeadKingChanneler _activeKing;
        private bool _isDestroyed;

        public string DisplayName => _displayName;
        public int XpReward => _xpReward;
        public int GoldReward => _goldReward;
        public MobRarity Rarity => _rarity;
        public bool IsDestroyed => _isDestroyed || _health == null || !_health.IsAlive;

        private void Awake()
        {
            _health = GetComponent<Health>();            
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

        public void ConfigureFromFloor(
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 rivalTargetPos,
            Func<Faction, UnitRole, bool> canSpawnCheck,
            Action<Faction, FactionAI2D> registerUnitCallback,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedUndead,
            List<UndeadGraveyard> graveyards)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _rivalTargetPos = rivalTargetPos;
            _canSpawnCheck = canSpawnCheck;
            _registerUnitCallback = registerUnitCallback;
            _pickWeightedUndead = pickWeightedUndead;

            ScatterProps();
            SpawnUndeadKing(graveyards);
        }

        private void SpawnUndeadKing(List<UndeadGraveyard> graveyards)
        {
            if (_kingPrefab == null || _activeKing != null)
            {
                return;
            }

            Vector3 spawnPos = FindClearPointAround(_kingSpawnOffset);
            GameObject kingObj = Instantiate(_kingPrefab, spawnPos, Quaternion.identity);

            if (kingObj.TryGetComponent(out CombatAgent2D combat) && _kingConfig != null)
            {
                combat.Initialize(_kingConfig);
            }

            if (kingObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Guard, transform.position, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Undead, ai);
            }

            if (kingObj.TryGetComponent(out UndeadKingChanneler channeler))
            {
                _activeKing = channeler;
                channeler.Configure(
                    this,
                    graveyards,
                    _floor,
                    _factionData,
                    _obstacleMask,
                    _rivalTargetPos,
                    _canSpawnCheck,
                    _registerUnitCallback,
                    _pickWeightedUndead);
            }
        }

        private void ScatterProps()
        {
            if (_bonePilePropPrefab == null || _propCount <= 0)
            {
                return;
            }

            for (int i = 0; i < _propCount; i++)
            {
                Vector3 pos = FindClearPointAround(_propRadius);
                if (Physics2D.OverlapCircle(pos, 0.45f) == null)
                {
                    Instantiate(_bonePilePropPrefab, pos, Quaternion.identity);
                }
            }
        }

        private void HandleDied(KillInfo kill)
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            GameEvents.RaiseSpawnerDestroyed(Faction.Undead, transform.position);
            Destroy(gameObject, 0.15f);
        }

        private Vector3 FindClearPointAround(float radius)
        {
            for (int i = 0; i < 12; i++)
            {
                float angle = (i / 12f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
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

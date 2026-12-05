using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Puts a chest on every Chest spawn point when a floor is generated, clearing the last floor's chests first.
    /// Lives on the Floor prefab, so Main needs no extra setup. Loot is rolled from the floor seed, so the same run
    /// seed always gives the same chests.
    /// </summary>
    [DisallowMultipleComponent]
    public class ChestPlacer : MonoBehaviour
    {
        // Keeps loot rolls apart from the floor's own random sequences
        private const int LootSeedOffset = 1013;

        [SerializeField] private Chest _chestPrefab;

        [Header("Loot")]
        [SerializeField, Min(1)] private int _baseGold = 15;
        [Tooltip("Extra gold per floor below the first.")]
        [SerializeField, Min(0)] private int _goldPerDepth = 10;
        [Tooltip("Each chest's gold varies by up to this much either way.")]
        [SerializeField, Min(0)] private int _goldVariance = 5;
        [SerializeField, Range(0f, 1f)] private float _potionChance = 0.25f;

        private readonly List<Chest> _chests = new List<Chest>();

        private void Awake()
        {
            if (_chestPrefab == null)
            {
                Debug.LogError("ChestPlacer needs the chest prefab.", this);
            }
        }

        private void OnEnable()
        {
            GameEvents.FloorGenerated += OnFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            ClearChests();
            if (floor == null || _chestPrefab == null)
            {
                return;
            }

            System.Random random = new System.Random(unchecked(RunSession.FloorSeed + LootSeedOffset));
            foreach (SpawnPoint point in floor.GetSpawnPoints())
            {
                if (point.Type != SpawnPointType.Chest)
                {
                    continue;
                }

                Chest chest = Instantiate(_chestPrefab, point.Position, Quaternion.identity);
                chest.Initialize(ChestLoot.Roll(random, floor.Depth, _baseGold, _goldPerDepth, _goldVariance, _potionChance));
                _chests.Add(chest);
            }
        }

        // Team rule for floors rebuilt in place: each module removes what it spawned before the new floor fills in
        private void ClearChests()
        {
            foreach (Chest chest in _chests)
            {
                if (chest != null)
                {
                    Destroy(chest.gameObject);
                }
            }

            _chests.Clear();
        }
    }
}

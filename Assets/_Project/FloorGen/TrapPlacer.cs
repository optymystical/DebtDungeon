using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Puts spike and web traps where the floor's trap markers passed their chance roll, clearing the last floor's
    /// traps first. Lives on the Floor prefab next to FloorGenerator.
    /// </summary>
    [DisallowMultipleComponent]
    public class TrapPlacer : MonoBehaviour
    {
        [SerializeField] private FloorGenerator _floorGenerator;
        [SerializeField] private SpikeTrap _spikePrefab;
        [SerializeField] private WebTrap _webPrefab;

        private readonly List<GameObject> _traps = new List<GameObject>();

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
            ClearTraps();
            if (floor == null || _floorGenerator == null || _spikePrefab == null || _webPrefab == null)
            {
                return;
            }

            Place(_floorGenerator.SpikeTrapPositions, _spikePrefab.gameObject);
            Place(_floorGenerator.WebTrapPositions, _webPrefab.gameObject);
        }

        private void Place(IReadOnlyList<Vector3> positions, GameObject prefab)
        {
            foreach (Vector3 position in positions)
            {
                _traps.Add(Instantiate(prefab, position, Quaternion.identity));
            }
        }

        private void ClearTraps()
        {
            foreach (GameObject trap in _traps)
            {
                if (trap != null)
                {
                    Destroy(trap);
                }
            }

            _traps.Clear();
        }
    }
}

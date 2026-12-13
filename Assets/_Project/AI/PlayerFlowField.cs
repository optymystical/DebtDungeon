using System.Collections.Generic;
using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// A flow field that points toward the player character, for use by AI units to navigate toward the player without expensive pathfinding.   
    /// </summary>
    public static class PlayerFlowField
    {
        private const int MaxFlowFieldCells = 3600;

        private static readonly Vector2Int[] CardinalDirs =
        {
            Vector2Int.up,
            Vector2Int.down,
            Vector2Int.left,
            Vector2Int.right
        };

        private static IFloorQuery _floor;
        private static Transform _playerTransform;
        private static Vector2Int _lastPlayerCell = new Vector2Int(int.MinValue, int.MinValue);
        private static float _nextPlayerLookupTime;

        private static readonly Dictionary<Vector2Int, Vector2> _flowDirections = new Dictionary<Vector2Int, Vector2>(2048);
        private static readonly Queue<Vector2Int> _frontier = new Queue<Vector2Int>(2048);
        private static readonly HashSet<Vector2Int> _visited = new HashSet<Vector2Int>();

        public static Vector2 PlayerPosition
        {
            get
            {
                ResolvePlayer();
                return _playerTransform != null ? (Vector2)_playerTransform.position : Vector2.zero;
            }
        }

        public static bool HasValidPlayer
        {
            get
            {
                ResolvePlayer();
                return _playerTransform != null;
            }
        }

        public static void SetFloor(IFloorQuery floor)
        {
            _floor = floor;
            _lastPlayerCell = new Vector2Int(int.MinValue, int.MinValue);
            _flowDirections.Clear();
        }

        public static void UpdateFieldIfNeeded()
        {
            if (_floor == null)
            {
                return;
            }

            ResolvePlayer();
            if (_playerTransform == null)
            {
                return;
            }

            Vector2Int playerCell = _floor.WorldToCell(_playerTransform.position);
            if (playerCell == _lastPlayerCell && _flowDirections.Count > 0)
            {
                return;
            }

            _lastPlayerCell = playerCell;
            RebuildField(playerCell);
        }

        public static bool TryGetDirectionToPlayer(Vector2 worldPos, out Vector2 direction)
        {
            UpdateFieldIfNeeded();

            if (_floor == null || _flowDirections.Count == 0)
            {
                direction = Vector2.zero;
                return false;
            }

            Vector2Int cell = _floor.WorldToCell(worldPos);
            if (_flowDirections.TryGetValue(cell, out Vector2 dir) && dir.sqrMagnitude > 0.001f)
            {
                // Blend toward tile center slightly so units don't clip wall corners
                Vector2 tileCenter = _floor.CellToWorld(cell);
                Vector2 toCenter = tileCenter - worldPos;
                if (toCenter.sqrMagnitude > 0.04f)
                {
                    direction = (dir + toCenter.normalized * 0.35f).normalized;
                }
                else
                {
                    direction = dir;
                }

                return true;
            }

            direction = Vector2.zero;
            return false;
        }

        private static void RebuildField(Vector2Int originCell)
        {
            _flowDirections.Clear();
            _frontier.Clear();
            _visited.Clear();

            if (!_floor.IsOnFloor(originCell))
            {
                return;
            }

            _visited.Add(originCell);
            _frontier.Enqueue(originCell);
            _flowDirections[originCell] = Vector2.zero;

            int processed = 0;
            while (_frontier.Count > 0 && processed++ < MaxFlowFieldCells)
            {
                Vector2Int current = _frontier.Dequeue();

                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    Vector2Int neighbor = current + CardinalDirs[i];
                    if (_visited.Contains(neighbor))
                    {
                        continue;
                    }

                    if (!_floor.IsOnFloor(neighbor) || !_floor.IsWalkable(neighbor))
                    {
                        continue;
                    }

                    _visited.Add(neighbor);
                    _frontier.Enqueue(neighbor);

                    // Neighbor points back toward `current` (closer to the player)
                    Vector2 stepToPlayer = new Vector2(current.x - neighbor.x, current.y - neighbor.y);
                    _flowDirections[neighbor] = stepToPlayer.normalized;
                }
            }
        }

        private static void ResolvePlayer()
        {
            if (_playerTransform != null && _playerTransform.gameObject.activeInHierarchy)
            {
                return;
            }

            if (Time.time < _nextPlayerLookupTime)
            {
                return;
            }

            _nextPlayerLookupTime = Time.time + 1.0f;
            Health[] allHealth = Object.FindObjectsByType<Health>(FindObjectsSortMode.None);
            for (int i = 0; i < allHealth.Length; i++)
            {
                if (allHealth[i] != null && allHealth[i].IsAlive && allHealth[i].Faction == Faction.Player)
                {
                    _playerTransform = allHealth[i].transform;
                    return;
                }
            }
        }
    }
}

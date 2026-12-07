using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen
{
    /// <summary>Tile helpers that work on the stamped floor and wall tilemaps.</summary>
    public static class TileSearch
    {
        /// <summary>This should be true if the tile has floor and no wall.</summary>
        public static bool IsWalkable(Tilemap floor, Tilemap walls, Vector3Int tile)
        {
            return floor.HasTile(tile) && !walls.HasTile(tile);
        }

        /// <summary>
        /// Breadth-first search outward from start for the closest walkable tile inside area, at most maxSteps away.
        /// Returns false if there is none.
        /// </summary>
        public static bool TryFindNearestWalkable(Tilemap floor, Tilemap walls, Vector3Int start, BoundsInt area,
                                                  int maxSteps, out Vector3Int found)
        {
            found = start;
            Dictionary<Vector3Int, int> steps = new Dictionary<Vector3Int, int>();
            Queue<Vector3Int> queue = new Queue<Vector3Int>();
            steps[start] = 0;
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                Vector3Int current = queue.Dequeue();
                if (IsWalkable(floor, walls, current))
                {
                    found = current;
                    return true;
                }

                if (steps[current] >= maxSteps)
                {
                    continue;
                }

                // Searches through walls on purpose - we want the closest open tile, not a path to it
                foreach (Direction direction in DirectionHelper.Cardinals)
                {
                    Vector2Int offset = DirectionHelper.ToOffset(direction);
                    Vector3Int next = current + new Vector3Int(offset.x, offset.y, 0);
                    if (!area.Contains(next) || steps.ContainsKey(next))
                    {
                        continue;
                    }

                    steps[next] = steps[current] + 1;
                    queue.Enqueue(next);
                }
            }

            return false;
        }
    }
}

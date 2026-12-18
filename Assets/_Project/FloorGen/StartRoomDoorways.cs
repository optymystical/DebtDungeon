using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// QA fix (card "Spawn Room is not safe"): the start chunk's doorways, i.e. its open tiles that lead into another chunk.
    /// Game's StartRoomBarriers seals these until the player leaves.
    /// </summary>
    public static class StartRoomDoorways
    {
        public static List<Vector2Int> Find(IFloorQuery floor)
        {
            List<Vector2Int> doorways = new List<Vector2Int>();
            Vector2Int startChunk = floor.TileToChunkCell(floor.WorldToCell(floor.PlayerStart));
            BoundsInt bounds = floor.GetChunkTileBounds(startChunk);

            for (int x = bounds.xMin; x < bounds.xMax; x++)
            {
                for (int y = bounds.yMin; y < bounds.yMax; y++)
                {
                    Vector2Int tile = new Vector2Int(x, y);
                    if (floor.IsWalkable(tile) && OpensOutward(floor, tile, startChunk))
                    {
                        doorways.Add(tile);
                    }
                }
            }

            return doorways;
        }

        // True if a walkable neighbor of this tile is in a different chunk
        private static bool OpensOutward(IFloorQuery floor, Vector2Int tile, Vector2Int startChunk)
        {
            foreach (Direction direction in DirectionHelper.Cardinals)
            {
                Vector2Int next = tile + DirectionHelper.ToOffset(direction);
                if (floor.TileToChunkCell(next) != startChunk && floor.IsWalkable(next))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Paints the bare shell of a chunk (Beta): floor over the whole footprint, a wall on its outer border, and every
    /// outer door slot left open. The multi-cell chunk builder starts every prefab from this, and the tests use it to
    /// build valid chunks in code. Interior walls and markers are added by hand afterwards.
    /// </summary>
    public static class ChunkShellPainter
    {
        public static void Paint(Tilemap floor, Tilemap walls, RoomFootprint footprint, TileBase floorTile, TileBase wallTile)
        {
            Vector2Int size = RoomFootprints.SizeInTiles(footprint);
            List<Vector2Int> doors = ChunkRules.FootprintDoorTiles(footprint);

            for (int x = 0; x < size.x; x++)
            {
                for (int y = 0; y < size.y; y++)
                {
                    Vector2Int tile = new Vector2Int(x, y);
                    if (!ChunkRules.IsInsideFootprint(tile, footprint))
                    {
                        continue; // the L's empty quarter stays empty
                    }

                    Vector3Int position = new Vector3Int(x, y, 0);
                    floor.SetTile(position, floorTile);
                    if (ChunkRules.IsFootprintBorder(tile, footprint) && !doors.Contains(tile))
                    {
                        walls.SetTile(position, wallTile);
                    }
                }
            }
        }
    }
}

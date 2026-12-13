using UnityEngine;
using System.Collections.Generic;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// The fixed rules every chunk follows: its size where the door slots sit.
    /// </summary>
    public static class ChunkRules
    {
        public const int Size = FloorLayoutGenerator.ChunkSize;
        public const int LastIndex = Size - 1;
        public const int DoorStart = 7;
        public const int DoorWidth = 2;

        ///<summary>Half the chunk size. The player starts on the corner shared by the four middle tiles.</summary>
        public const int Middle = Size / 2;

        /// <summary>One chunk's tiles in its own local coordinates, for reading a whole chunk in one call.</summary>
        public static readonly BoundsInt LocalBounds = new BoundsInt(0, 0, 0, Size, Size, 1);

        /// <summary>Chunk-local tile number <paramref name="index"/> (0 or 1) of the door slot on an edge.</summary>
        public static Vector2Int DoorTile(Direction edge, int index)
        {
            int along = DoorStart + index;
            switch (edge)
            {
                case Direction.North:
                    return new Vector2Int(along, LastIndex);
                case Direction.South:
                    return new Vector2Int(along, 0);
                case Direction.East:
                    return new Vector2Int(LastIndex, along);
                case Direction.West:
                    return new Vector2Int(0, along);
                default:
                    return Vector2Int.zero;
            }
        }

        /// <summary>True for tiles on the outer ring of the chunk.</summary>
        public static bool IsBorder(Vector2Int tile)
        {
            return tile.x == 0 || tile.y == 0 || tile.x == LastIndex || tile.y == LastIndex;
        }

        ///<summary>The edge whose door slot contains this tile, or none</summary>
        public static Direction DoorEdgeAt(Vector2Int tile)
        {
            foreach (Direction edge in DirectionHelper.Cardinals)
            {
                for (int i = 0; i < DoorWidth; i++)
                {
                    if (DoorTile(edge, i) == tile)
                    {
                        return edge;
                    }
                }
            }

            return Direction.None;
        }

        /// <summary>True if a prefab tile lies inside the footprint, unturned. The L's empty quarter is outside (Beta).</summary>
        public static bool IsInsideFootprint(Vector2Int tile, RoomFootprint footprint)
        {
            if (tile.x < 0 || tile.y < 0)
            {
                return false;
            }

            Vector2Int cell = new Vector2Int(tile.x / Size, tile.y / Size);
            return ContainsCell(RoomFootprints.Cells(footprint), cell);
        }

        /// <summary>
        /// The footprint's outer wall line: inside tiles that touch the outside, diagonals included.
        /// For a single chunk this is exactly IsBorder (the outer ring).
        /// </summary>
        public static bool IsFootprintBorder(Vector2Int tile, RoomFootprint footprint)
        {
            if (!IsInsideFootprint(tile, footprint))
            {
                return false;
            }

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (!IsInsideFootprint(tile + new Vector2Int(dx, dy), footprint))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Every outer door tile of a footprint, unturned: two per cell edge that faces outside the footprint.</summary>
        public static List<Vector2Int> FootprintDoorTiles(RoomFootprint footprint)
        {
            List<Vector2Int> result = new List<Vector2Int>();
            IReadOnlyList<Vector2Int> cells = RoomFootprints.Cells(footprint);
            foreach (Vector2Int cell in cells)
            {
                foreach (Direction edge in DirectionHelper.Cardinals)
                {
                    if (ContainsCell(cells, cell + DirectionHelper.ToOffset(edge)))
                    {
                        continue; // an inside edge: the two cells are one room, so there's no door here
                    }

                    for (int i = 0; i < DoorWidth; i++)
                    {
                        result.Add(cell * Size + DoorTile(edge, i));
                    }
                }
            }

            return result;
        }

        private static bool ContainsCell(IReadOnlyList<Vector2Int> cells, Vector2Int cell)
        {
            foreach (Vector2Int footprintCell in cells)
            {
                if (footprintCell == cell)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// A room that spans several grid cells (Beta). The layout decides its shape, turn and cells; ChunkLibrary then
    /// picks a multi-cell chunk for it. If none fits, Chunk stays null and each cell gets an ordinary chunk instead.
    /// </summary>
    public class FloorRoom
    {
        public FloorRoom(RoomFootprint footprint, int rotation, Vector2Int origin, List<Vector2Int> cells)
        {
            Footprint = footprint;
            Rotation = rotation;
            Origin = origin;
            Cells = cells;
        }

        public RoomFootprint Footprint { get; }

        /// <summary>Quarter turns counter-clockwise, 0-3.</summary>
        public int Rotation { get; }

        /// <summary>Bottom-left cell of the turned footprint's box. The stamped chunk starts at this cell's corner.</summary>
        public Vector2Int Origin { get; }

        /// <summary>The grid cells this room covers.</summary>
        public IReadOnlyList<Vector2Int> Cells { get; }

        /// <summary>The multi-cell chunk ChunkLibrary picked, or null if none fit (the cells then use single chunks).</summary>
        public ChunkDefinition Chunk { get; internal set; }

        public bool Contains(Vector2Int cell)
        {
            foreach (Vector2Int roomCell in Cells)
            {
                if (roomCell == cell)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// one chunk cell of the floor grid: who owns it and how strongly. Becomes one 16x16 chunk
    /// </summary>
    public class FloorCell
    {
    public FloorCell(Vector2Int coord)
        {
            Coord = coord;
            Owner = Faction.Neutral;
            Intensity = ChunkIntensity.Neutral;
            IsUsed = true;
            RoomIndex = -1;
        }

        public Vector2Int Coord { get; }

        /// <summary>Heat from each faction on the floor, in the same order as FloorLayoutGenerator.Factions (Beta: up to three).</summary>
        public float[] Heat { get; internal set; }
        public Faction Owner { get; internal set; }
        public ChunkIntensity Intensity { get; internal set; }
        public bool IsStart { get; internal set; }

        /// <summary>False for a cell the floor's shape switched off: no chunk, no doors, nothing built there (Beta).</summary>
        public bool IsUsed { get; internal set; }

        /// <summary>Index into FloorLayoutGenerator.Rooms, or -1 for a single-cell room (Beta).</summary>
        public int RoomIndex { get; internal set; }
        public bool IsInRoom => RoomIndex >= 0;

        ///<summary>Edges that connect to a neighboring cell. The chunk placed here needs at least these openings.</summary>
        public Direction Openings { get; internal set; }

        ///<summary>True if this cell connects to its neighbor in that direction.</summary>
        public bool IsOpen(Direction direction)
        {
            return DirectionHelper.Contains(Openings, direction);
        }
    }
}

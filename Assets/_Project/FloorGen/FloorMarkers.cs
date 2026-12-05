using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>What the chunk markers produced for one floor: spawn points for AI and Game, and water tiles.</summary>
    public class FloorMarkers
    {
        public List<SpawnPoint> SpawnPoints { get; } = new List<SpawnPoint>();
        public HashSet<Vector2Int> WaterTiles { get; } = new HashSet<Vector2Int>();
        /// <summary>World positions of Sign markers, in reading order (row by row from the bottom-left of each chunk).</summary>
        public List<Vector3> SignPositions { get; } = new List<Vector3>();
        /// <summary>World positions of spike traps that passed their chance roll.</summary>
        public List<Vector3> SpikeTraps { get; } = new List<Vector3>();

        /// <summary>World positions of web traps that passed their chance roll.</summary>
        public List<Vector3> WebTraps { get; } = new List<Vector3>();
    }
}

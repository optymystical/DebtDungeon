using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Everything one floor of a run needs: which depth it is, its layout config (grid size, heat, faction slots)
    /// and the chunks it can use. Deeper floors change by swapping assets, not code.
    /// </summary>
    [CreateAssetMenu(fileName = "FloorDepth_", menuName = "Debt Dungeon/Floor Gen/Floor Depth Settings")]
    public class FloorDepthSettings : ScriptableObject
    {
        [Tooltip("Which floor of the run this is: 1 = the first floor.")]
        [SerializeField, Min(1)] private int _depth = 1;
        [Tooltip("Grid size, hotspots, heat, faction slots and marker chances for this floor.")]
        [SerializeField] private FloorGenConfig _layout;
        [Tooltip("The chunks this floor can use.")]
        [SerializeField] private ChunkLibrary _chunks;

        public int Depth => _depth;
        public FloorGenConfig Layout => _layout;
        public ChunkLibrary Chunks => _chunks;

        /// <summary>True when both the layout config and the chunk library are assigned.</summary>
        public bool IsComplete => _layout != null && _chunks != null;
    }
}

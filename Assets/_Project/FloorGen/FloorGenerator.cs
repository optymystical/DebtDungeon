using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Builds the floor in the scene. Game calls Generate(seed) with the run seed; sandbox scenes use the debug seed.
    /// </summary>
    public class FloorGenerator : MonoBehaviour
    {
        [Header("Setup")]
        [Tooltip("One entry per floor of the run (depth 1, 2, 3...).")]
        [SerializeField] private List<FloorDepthSettings> _floors = new List<FloorDepthSettings>();

        [Header("Tilemaps")]
        [SerializeField] private Tilemap _floorTilemap;
        [Tooltip("Needs a Tilemap Collider 2D merged into a Composite Collider 2D, on the Walls layer.")]
        [SerializeField] private Tilemap _wallTilemap;
        [Tooltip("Wall tile used to close door slots a cell doesn't connect through.")]
        [SerializeField] private TileBase _plugTile;

        [Tooltip("Floor tile painted where a chunk has a Water marker.")]
        [SerializeField] private TileBase _waterTile;

        [Header("Debug")]
        [Tooltip("Seed used when this component builds the floor itself (sandbox testing). Game passes the run seed instead.")]
        [SerializeField] private int _debugSeed = 12345;
        [Tooltip("Floor depth the context menus and Generate On Start build (sandbox testing).")]
        [SerializeField, Min(1)] private int _debugDepth = 1;
        [Tooltip("Build a floor on Start with the debug seed. Turn off in Main, where Game decides when to build.")]
        [SerializeField] private bool _generateOnStart = true;
        [SerializeField] private bool _showCellOverlay = true;
        [SerializeField, Range(0f, 1f)] private float _overlayAlpha = 0.35f;

        private FloorLayoutGenerator _layout;
        private FloorGenConfig _config;
        private ChunkLibrary _library;
        private int _currentDepth = 1;
        private int _currentSeed;
        private ChunkDefinition[,] _placedChunks;
        private FloorQuery _floorQuery;
        private FloorMarkers _markers;
        private const float SpawnGizmoRadius = 0.4f;

        public int CurrentSeed => _currentSeed;

        /// <summary>Depth of the floor last built (1 = first floor).</summary>
        public int CurrentDepth => _currentDepth;

        /// <summary>
        /// The last floor built, or null before the first Generate. Most systems get it from GameEvents.FloorGenerated instead.
        /// </summary>
        public IFloorQuery Floor => _floorQuery;

        /// <summary>Sign marker positions on the last floor built (empty before the first Generate).</summary>
        public IReadOnlyList<Vector3> SignPositions => _markers != null ? _markers.SignPositions : (IReadOnlyList<Vector3>)System.Array.Empty<Vector3>();

        /// <summary>Spike traps on the last floor built (empty before the first Generate).</summary>
        public IReadOnlyList<Vector3> SpikeTrapPositions => _markers != null ? _markers.SpikeTraps : (IReadOnlyList<Vector3>)System.Array.Empty<Vector3>();

        /// <summary>Web traps on the last floor built (empty before the first Generate).</summary>
        public IReadOnlyList<Vector3> WebTrapPositions => _markers != null ? _markers.WebTraps : (IReadOnlyList<Vector3>)System.Array.Empty<Vector3>();

        private void Start()
        {
            if (_generateOnStart)
            {
                Generate(_debugSeed, _debugDepth);
            }
        }

        /// <summary>Builds floor 1 from a seed. Same as Generate(seed, 1).</summary>
        public void Generate(int seed)
        {
            Generate(seed, 1);
        }

        /// <summary>Builds the floor at this depth from a seed, using that depth's settings asset.</summary>
        public void Generate(int seed, int depth)
        {
            FloorDepthSettings settings = GetSettings(depth);
            if (settings == null || !IsSetUp())
            {
                return;
            }

            _config = settings.Layout;
            _library = settings.Chunks;
            _currentDepth = depth;
            _currentSeed = seed;

            _layout = new FloorLayoutGenerator(_config, seed);
            FloorCell[,] cells = _layout.Generate();
            _library.PickRooms(_layout.Rooms, cells, seed);
            _placedChunks = _library.PickAll(cells, _layout.Rooms, seed);
            FloorStamper stamper = new FloorStamper(_floorTilemap, _wallTilemap, _plugTile);
            stamper.Stamp(cells, _placedChunks);
            stamper.StampRooms(_layout.Rooms, cells);

            FloorMarkers markers = new MarkerReader(_library, _config).Read(cells, _placedChunks, _layout.Rooms, _floorTilemap, _wallTilemap, seed);
            stamper.PaintWater(markers.WaterTiles, _waterTile);

            StructurePlanner.Plan(markers.SpawnPoints, cells, _layout.Factions, _layout.Hotspots,
            _floorTilemap, _wallTilemap, markers.WaterTiles, _config.SideStructureChance, seed);

            _markers = markers;

            RebuildWallColliders();
            _floorQuery = new FloorQuery(cells, _layout.StartCell, _floorTilemap, _wallTilemap, markers, _config.WaterSpeedMultiplier, depth);

            // Log before raising, so the seed and depth are in the Console even if a listener throws
            Debug.Log("Floor " + depth + " generated (" + _layout.Shape + "; " + string.Join(", ", _layout.Factions) + "). Seed: " + seed, this);
            GameEvents.RaiseFloorGenerated(_floorQuery);
        }

        // QA fix (card "Mimics can spawn slightly into walls"): Unity rebuilds a Tilemap's collider later in the frame,
        // but listeners place things with physics checks the moment FloorGenerated is raised. Rebuilding here means
        // those checks see this floor's walls instead of none (floor 1) or the last floor's.
        private void RebuildWallColliders()
        {
            TilemapCollider2D wallCollider = _wallTilemap.GetComponent<TilemapCollider2D>();
            if (wallCollider == null)
            {
                return;
            }

            wallCollider.ProcessTilemapChanges();

            CompositeCollider2D composite = _wallTilemap.GetComponent<CompositeCollider2D>();
            if (composite != null)
            {
                composite.GenerateGeometry();
            }
        }

        // The settings for this depth, or the deepest one below it, so floor 4 reuses floor 3's settings
        private FloorDepthSettings GetSettings(int depth)
        {
            FloorDepthSettings best = null;
            foreach (FloorDepthSettings settings in _floors)
            {
                if (settings == null || !settings.IsComplete || settings.Depth > depth)
                {
                    continue;
                }

                if (best == null || settings.Depth > best.Depth)
                {
                    best = settings;
                }
            }

            if (best == null)
            {
                Debug.LogError("FloorGenerator has no complete floor settings for depth " + depth + " or below.", this);
            }
            else if (best.Depth != depth)
            {
                Debug.LogWarning("No settings for floor " + depth + "; using floor " + best.Depth + "'s.", this);
            }

            return best;
        }

        // Logs every missing reference at once, so a broken setup is obvious in the Console
        private bool IsSetUp()
        {
            bool isSetUp = true;

            if (_floorTilemap == null || _wallTilemap == null)
            {
                Debug.LogError("FloorGenerator needs both the floor and wall tilemaps.", this);
                isSetUp = false;
            }

            if (_plugTile == null)
            {
                Debug.LogError("FloorGenerator needs a plug tile for unused doors.", this);
                isSetUp = false;
            }

            if (_waterTile == null)
            {
                Debug.LogError("FloorGenerator needs a water tile.", this);
                isSetUp = false;
            }

            return isSetUp;
        }

        [ContextMenu("Generate With Debug Seed")]
        private void GenerateWithDebugSeed()
        {
            Generate(_debugSeed, _debugDepth);
        }

        [ContextMenu("Generate With New Random Seed")]
        private void GenerateWithNewRandomSeed()
        {
            _debugSeed = UnityEngine.Random.Range(0, int.MaxValue);
            Generate(_debugSeed, _debugDepth);
        }

        // Run this before saving the scene, so thousands of stamped tiles don't get committed
        [ContextMenu("Clear Floor")]
        private void ClearFloor()
        {
            if (_floorTilemap != null)
            {
                _floorTilemap.ClearAllTiles();
            }

            if (_wallTilemap != null)
            {
                _wallTilemap.ClearAllTiles();
            }

            _layout = null;
            _placedChunks = null;
            _floorQuery = null;
            _markers = null;
        }

        private void OnDrawGizmos()
        {
            if (_layout == null || _layout.Cells == null || !_showCellOverlay)
            {
                return;
            }

            Vector3 cellSize = new Vector3(FloorLayoutGenerator.ChunkSize - 1, FloorLayoutGenerator.ChunkSize - 1, 0.1f);
            foreach (FloorCell cell in _layout.Cells)
            {
                if (!cell.IsUsed)
                {
                    continue;
                }

                Color color = ColorFor(cell);
                color.a = _overlayAlpha;
                Gizmos.color = color;
                Gizmos.DrawCube(CellCenter(cell.Coord), cellSize);
            }

            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(CellCenter(_layout.StartCell), FloorLayoutGenerator.ChunkSize * 0.3f);

            Gizmos.color = Color.yellow;
            Vector3 markerSize = cellSize * 0.6f;
            foreach (Vector2Int hotspot in _layout.Hotspots)
            {
                Gizmos.DrawWireCube(CellCenter(hotspot), markerSize);
            }

            if (_floorQuery == null)
            {
                return;
            }

            foreach (SpawnPoint point in _floorQuery.GetSpawnPoints())
            {
                Gizmos.color = SpawnColorFor(point.Type);
                Gizmos.DrawSphere(point.Position, SpawnGizmoRadius);
            }
        }

        private Vector3 CellCenter(Vector2Int coord)
        {
            float half = FloorLayoutGenerator.ChunkSize * 0.5f;
            Vector3 offset = new Vector3(coord.x * FloorLayoutGenerator.ChunkSize + half,
                                         coord.y * FloorLayoutGenerator.ChunkSize + half,
                                         0f);
            return transform.position + offset;
        }

        // Design doc palette: goblins green, spiders purple, neutral grey
        private static Color ColorFor(FloorCell cell)
        {
            if (cell.Owner == Faction.Goblin)
            {
                return cell.Intensity == ChunkIntensity.Major ? new Color(0.1f, 0.5f, 0.1f) : new Color(0.5f, 0.85f, 0.4f);
            }

            if (cell.Owner == Faction.Spider)
            {
                return cell.Intensity == ChunkIntensity.Major ? new Color(0.4f, 0.1f, 0.5f) : new Color(0.75f, 0.55f, 0.9f);
            }

            if (cell.Owner == Faction.Undead)
            {
                return cell.Intensity == ChunkIntensity.Major ? new Color(0.15f, 0.45f, 0.4f) : new Color(0.5f, 0.85f, 0.75f);
            }

            return new Color(0.6f, 0.6f, 0.65f);
        }

        private static Color SpawnColorFor(SpawnPointType type)
        {
            switch (type)
            {
                case SpawnPointType.Spawner:
                    return Color.red;
                case SpawnPointType.Station:
                    return Color.cyan;
                case SpawnPointType.Chest:
                    return Color.yellow;
                case SpawnPointType.SideStructure:
                    return Color.magenta;
                default:
                    return new Color(1f, 0.5f, 0f); // single enemy: orange
            }
        }
    }
}

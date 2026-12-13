using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Builds a floor's chunk-cell layout from a seed: the start cell, the faction heat map and intensity bands.
    /// The aim is to run it thousands of times without a scene
    /// </summary>
    public class FloorLayoutGenerator
    {
        /// <summary>Tiles per side of one chunk.</summary>
        public const int ChunkSize = 16;
        private const int MaxDemotionPasses = 100;
        private const int MaxExtraConnectionAttempts = 100;

        private readonly FloorGenConfig _config;
        private readonly System.Random _random;
        private FloorCell[,] _cells;

        // The factions that claim territory on this floor (2, or 3 on Floor 3) and one hotspot each, same order
        private readonly List<Faction> _factions = new List<Faction>();
        private readonly List<Vector2Int> _hotspots = new List<Vector2Int>();

        // Salt for the faction-pair roll, so picking factions never shifts the layout's own random sequence
        private const int FactionPairSalt = 0x5F3759DF;
        // Salt for the shape roll, so the outline has its own random sequence, separate from the layout's rolls
        private const int ShapeSalt = 0x2545F491;
        private readonly System.Random _shapeRandom;

        // Salt for the room rolls, so rooms never shift the door or chunk rolls that follow
        private const int RoomSalt = 0x1B873593;
        private readonly System.Random _roomRandom;
        private readonly List<FloorRoom> _rooms = new List<FloorRoom>();

        private static readonly RoomFootprint[] RoomShapes = { RoomFootprint.Wide, RoomFootprint.Square, RoomFootprint.Corner };

        public FloorLayoutGenerator(FloorGenConfig config, int seed)
        {
            _config = config;
            _random = new System.Random(seed);
            _shapeRandom = new System.Random(unchecked(seed + ShapeSalt));
            _roomRandom = new System.Random(unchecked(seed + RoomSalt));
            _factions.Add(config.FirstFaction);
            _factions.Add(config.SecondFaction);

            if (config.EveryFactionInPool)
            {
                UseWholePool();
            }
            else if (config.RandomFactionPair)
            {
                PickFactionPair(seed);
            }
        }

        /// <summary>Every faction that holds territory on this floor, in heat-slot order.</summary>
        public IReadOnlyList<Faction> Factions => _factions;
        /// <summary>One hotspot per faction, in the same order as Factions.</summary>
        public IReadOnlyList<Vector2Int> Hotspots => _hotspots;

        /// <summary>Multi-cell rooms on this floor (empty when Multi Cell Room Chance is 0).</summary>
        public IReadOnlyList<FloorRoom> Rooms => _rooms;

        // Kept for the two-faction tests and gizmos
        public Faction FirstFaction => _factions[0];
        public Faction SecondFaction => _factions[1];

        // Floor 3 (Beta): every enemy faction in the pool claims territory, not just a pair
        private void UseWholePool()
        {
            List<Faction> pool = CleanPool();
            if (pool.Count < 2)
            {
                return; // keep the two fixed slots
            }

            _factions.Clear();
            _factions.AddRange(pool);
        }

        // Picks two different enemy factions from the config's pool. Its own Random (seed + salt) keeps the
        // heat map, hotspots and chunks exactly as they were for a seed; only which factions own them changes.
        private void PickFactionPair(int seed)
        {
            List<Faction> pool = CleanPool();
            if (pool.Count < 2)
            {
                return; // keep the two fixed slots
            }

            System.Random pairRandom = new System.Random(unchecked(seed + FactionPairSalt));
            int first = pairRandom.Next(pool.Count);
            int second = pairRandom.Next(pool.Count - 1);
            if (second >= first)
            {
                second++; // skip over the first pick, so the two are always different
            }

            _factions[0] = pool[first];
            _factions[1] = pool[second];
        }

        // The config's pool without Neutral, Player or repeats
        private List<Faction> CleanPool()
        {
            List<Faction> pool = new List<Faction>();
            foreach (Faction faction in _config.FactionPool)
            {
                if (faction != Faction.Neutral && faction != Faction.Player && !pool.Contains(faction))
                {
                    pool.Add(faction);
                }
            }

            return pool;
        }

        public Vector2Int FirstHotspot => _hotspots[0];
        public Vector2Int SecondHotspot => _hotspots[1];

        public FloorCell[,] Cells => _cells;
        public Vector2Int StartCell { get; private set; }

        /// <summary>The outline this floor rolled (Full on configs without a shape pool).</summary>
        public FloorShape Shape { get; private set; }

        /// <summary>Builds the layout. The same config and seed always give the same layout.</summary>
        public FloorCell[,] Generate()
        {
            CreateCells();
            ApplyShape();
            PickStartCell();
            PlaceHotspots();
            BuildHeatMap();
            AssignIntensity();
            PlaceRooms();
            BuildSpanningTree();
            AddExtraConnections();
            return _cells;
        }

        /// <summary>Grid distance where diagonal neighbors count as one step.</summary>
        public static int ChebyshevDistance(Vector2Int a, Vector2Int b)
        {
            return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        }

        private void CreateCells()
        {
            int size = _config.GridSize;
            _cells = new FloorCell[size, size];

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    _cells[x, y] = new FloorCell(new Vector2Int(x, y));
                }
            }
        }

        // Switches off the cells outside this floor's shape (Beta: cave-like floors)
        private void ApplyShape()
        {
            Shape = PickShape();
            bool[,] mask = FloorShapeMask.Build(Shape, _config.GridSize, _shapeRandom);
            foreach (FloorCell cell in _cells)
            {
                cell.IsUsed = mask[cell.Coord.x, cell.Coord.y];
            }
        }

        private FloorShape PickShape()
        {
            IReadOnlyList<FloorShape> pool = _config.ShapePool;
            if (pool == null || pool.Count == 0)
            {
                return FloorShape.Full;
            }

            return pool[_shapeRandom.Next(pool.Count)];
        }

        // Prefers a cell with floor on all four sides, so the start room is never on the floor's edge
        // (on the Full shape that's the Alpha rule: anywhere off the outer ring)
        private void PickStartCell()
        {
            List<Vector2Int> options = new List<Vector2Int>();
            foreach (FloorCell cell in _cells)
            {
                if (IsInteriorCell(cell.Coord))
                {
                    options.Add(cell.Coord);
                }
            }

            // A thin cave may have no fully surrounded cell; any used cell will do then
            if (options.Count == 0)
            {
                foreach (FloorCell cell in _cells)
                {
                    if (cell.IsUsed)
                    {
                        options.Add(cell.Coord);
                    }
                }
            }

            StartCell = options[_random.Next(options.Count)];
            _cells[StartCell.x, StartCell.y].IsStart = true;
        }

        // One hotspot per faction, each at least MinHotspotDistance from the start and from every other hotspot.
        // A backtracking search: place one, then look for the rest around it; if they don't fit, undo it and try the next.
        private void PlaceHotspots()
        {
            List<Vector2Int> options = GetCellsFarFrom(StartCell, _config.MinHotspotDistance);
            Shuffle(options, _random);
            _hotspots.Clear();

            if (!TryAddHotspots(options, _factions.Count))
            {
                Debug.LogWarning("No room for " + _factions.Count + " hotspots " + _config.MinHotspotDistance
                                 + " cells apart; using the farthest cells. Check MinHotspotDistance and GridSize.");
                _hotspots.Clear();
                while (_hotspots.Count < _factions.Count)
                {
                    _hotspots.Add(FarthestFromChosen());
                }
            }
        }

        // Recursive: true once 'count' hotspots are placed. Each level tries every option that is far enough
        // from the hotspots already placed, and backs out (RemoveAt) when the rest can't fit around it.
        private bool TryAddHotspots(List<Vector2Int> options, int count)
        {
            if (_hotspots.Count == count)
            {
                return true;
            }

            foreach (Vector2Int option in options)
            {
                if (!IsFarFromEveryHotspot(option))
                {
                    continue;
                }

                _hotspots.Add(option);
                if (TryAddHotspots(options, count))
                {
                    return true;
                }
                _hotspots.RemoveAt(_hotspots.Count - 1); // dead end: undo and try the next option
            }

            return false;
        }

        private bool IsFarFromEveryHotspot(Vector2Int cell)
        {
            foreach (Vector2Int hotspot in _hotspots)
            {
                if (ChebyshevDistance(cell, hotspot) < _config.MinHotspotDistance)
                {
                    return false;
                }
            }

            return true;
        }

        // Fallback only: the used cell whose nearest neighbor (the start or a chosen hotspot) is farthest away
        private Vector2Int FarthestFromChosen()
        {
            Vector2Int best = StartCell;
            int bestDistance = -1;
            foreach (FloorCell cell in _cells)
            {
                if (!cell.IsUsed || cell.IsStart || _hotspots.Contains(cell.Coord))
                {
                    continue;
                }

                int nearest = ChebyshevDistance(cell.Coord, StartCell);
                foreach (Vector2Int hotspot in _hotspots)
                {
                    nearest = Mathf.Min(nearest, ChebyshevDistance(cell.Coord, hotspot));
                }

                if (nearest > bestDistance)
                {
                    best = cell.Coord;
                    bestDistance = nearest;
                }
            }

            return best;
        }

        // Fisher–Yates shuffle: walks back from the end, swapping each item with a random one at or before it.
        // Generic (<T>), so it shuffles hotspot cells and room options alike.
        private static void Shuffle<T>(List<T> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                T temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }

        private void BuildHeatMap()
        {
            // Strength varies per seed, so some floors lean toward one faction
            float[] strengths = new float[_factions.Count];
            for (int i = 0; i < strengths.Length; i++)
            {
                strengths[i] = RandomRange(_config.MinHotspotStrength, _config.MaxHotspotStrength);
            }

            foreach (FloorCell cell in _cells)
            {
                cell.Heat = new float[_factions.Count];
                for (int i = 0; i < _factions.Count; i++)
                {
                    cell.Heat[i] = Influence(cell.Coord, _hotspots[i], strengths[i]);
                }
            }
        }

        private void AssignIntensity()
        {
            foreach (FloorCell cell in _cells)
            {
                if (cell.IsStart || !cell.IsUsed)
                {
                    continue;
                }

                int strongest = StrongestSlot(cell);
                float topHeat = cell.Heat[strongest];
                if (topHeat < _config.MinorThreshold)
                {
                    continue;
                }

                cell.Owner = _factions[strongest];
                cell.Intensity = topHeat >= _config.MajorThreshold ? ChunkIntensity.Major : ChunkIntensity.Minor;
            }

            KeepStartAreaSafe();
            foreach (Faction faction in _factions)
            {
                LimitMajorCells(faction);
            }
        }

        // The faction slot with the most heat in this cell (the earlier slot wins a tie, like Alpha's ">=")
        private static int StrongestSlot(FloorCell cell)
        {
            int best = 0;
            for (int i = 1; i < cell.Heat.Length; i++)
            {
                if (cell.Heat[i] > cell.Heat[best])
                {
                    best = i;
                }
            }

            return best;
        }

        // Groups neighboring Neutral or Minor cells of the same owner into multi-cell rooms (Beta). Runs after territory
        // is set (a room needs one owner) and before doors, so the spanning tree treats a room's inside edges as open.
        private void PlaceRooms()
        {
            _rooms.Clear();
            if (_config.MultiCellRoomChance <= 0f)
            {
                return;
            }

            List<Vector2Int> anchors = new List<Vector2Int>();
            foreach (FloorCell cell in _cells)
            {
                if (CanJoinRoom(cell))
                {
                    anchors.Add(cell.Coord);
                }
            }
            Shuffle(anchors, _roomRandom);

            foreach (Vector2Int anchor in anchors)
            {
                if (_cells[anchor.x, anchor.y].IsInRoom || _roomRandom.NextDouble() >= _config.MultiCellRoomChance)
                {
                    continue;
                }

                TryPlaceRoomAt(anchor);
            }
        }

        // Tries every shape and turn in a random order, with the anchor as each of the room's cells in turn,
        // and places the first one whose cells are all free and match the anchor's owner and intensity
        private void TryPlaceRoomAt(Vector2Int anchor)
        {
            // One number per (shape, turn) pair: option / 4 picks the shape, option % 4 the turn
            List<int> options = new List<int>();
            for (int i = 0; i < RoomShapes.Length * RoomFootprints.RotationCount; i++)
            {
                options.Add(i);
            }
            Shuffle(options, _roomRandom);

            foreach (int option in options)
            {
                RoomFootprint footprint = RoomShapes[option / RoomFootprints.RotationCount];
                int rotation = option % RoomFootprints.RotationCount;
                List<Vector2Int> shape = RoomFootprints.RotatedCells(footprint, rotation);

                foreach (Vector2Int offset in shape)
                {
                    Vector2Int origin = anchor - offset; // puts the anchor at this cell of the room
                    List<Vector2Int> cells = new List<Vector2Int>();
                    bool fits = true;
                    foreach (Vector2Int part in shape)
                    {
                        Vector2Int coord = origin + part;
                        if (!IsUsedCell(coord) || !CanJoinRoomWith(coord, anchor))
                        {
                            fits = false;
                            break;
                        }
                        cells.Add(coord);
                    }

                    if (fits)
                    {
                        AddRoom(footprint, rotation, origin, cells);
                        return;
                    }
                }
            }
        }

        // Neutral or Minor, on the floor, not the start, and not already in a room. Majors hold a main structure each.
        private static bool CanJoinRoom(FloorCell cell)
        {
            bool rightIntensity = cell.Intensity == ChunkIntensity.Neutral || cell.Intensity == ChunkIntensity.Minor;
            return cell.IsUsed && !cell.IsStart && !cell.IsInRoom && rightIntensity;
        }

        private bool CanJoinRoomWith(Vector2Int coord, Vector2Int anchor)
        {
            FloorCell cell = _cells[coord.x, coord.y];
            FloorCell anchorCell = _cells[anchor.x, anchor.y];
            return CanJoinRoom(cell) && cell.Owner == anchorCell.Owner && cell.Intensity == anchorCell.Intensity;
        }

        private void AddRoom(RoomFootprint footprint, int rotation, Vector2Int origin, List<Vector2Int> cells)
        {
            int index = _rooms.Count;
            _rooms.Add(new FloorRoom(footprint, rotation, origin, cells));

            foreach (Vector2Int coord in cells)
            {
                _cells[coord.x, coord.y].RoomIndex = index;
            }

            // Open every inside edge, so the room is one space and the spanning tree sees its cells as connected
            foreach (Vector2Int coord in cells)
            {
                foreach (Direction direction in DirectionHelper.Cardinals)
                {
                    Vector2Int neighbor = coord + DirectionHelper.ToOffset(direction);
                    if (cells.Contains(neighbor) && !_cells[coord.x, coord.y].IsOpen(direction))
                    {
                        Connect(coord, direction);
                    }
                }
            }
        }

        // Demotes the weakest Major cells until the faction is at the cap
        private void LimitMajorCells(Faction faction)
        {
            int passes = 0;
            while (CountMajorCells(faction) > _config.MaxMajorPerFaction)
            {
                passes++;
                if (passes > MaxDemotionPasses)
                {
                    Debug.LogError("LimitMajorCells stopped: the loop is not making progress.");
                    return;
                }

                FloorCell weakest = null;
                foreach (FloorCell cell in _cells)
                {
                    if (cell.Owner != faction || cell.Intensity != ChunkIntensity.Major)
                    {
                        continue;
                    }

                    if (weakest == null || HeatFor(cell, faction) < HeatFor(weakest, faction))
                    {
                        weakest = cell;
                    }
                }

                weakest.Intensity = ChunkIntensity.Minor;
            }
        }

        // The start room is a safe place to get your bearings (Beta, professor feedback 7): every cell within
        // StartSafeRadius of the start is Neutral, so no camp, hut or faction territory sits right next to it.
        private void KeepStartAreaSafe()
        {
            foreach (FloorCell cell in _cells)
            {
                if (ChebyshevDistance(cell.Coord, StartCell) <= _config.StartSafeRadius)
                {
                    cell.Owner = Faction.Neutral;
                    cell.Intensity = ChunkIntensity.Neutral;
                }
            }
        }

        // Randomized depth-first search from the start: carves one path to every cell, with no loops
        private void BuildSpanningTree()
        {
            int size = _config.GridSize;
            bool[,] visited = new bool[size, size];
            Stack<Vector2Int> stack = new Stack<Vector2Int>();
            List<Direction> options = new List<Direction>();

            visited[StartCell.x, StartCell.y] = true;
            stack.Push(StartCell);

            while (stack.Count > 0)
            {
                Vector2Int current = stack.Peek();

                options.Clear();
                foreach (Direction direction in DirectionHelper.Cardinals)
                {
                    Vector2Int next = current + DirectionHelper.ToOffset(direction);
                    if (IsUsedCell(next) && !visited[next.x, next.y])
                    {
                        options.Add(direction);
                    }
                }

                if (options.Count == 0)
                {
                    stack.Pop(); // Dead end: back up to the previous cell
                    continue;
                }

                Direction chosen = options[_random.Next(options.Count)];
                Vector2Int chosenCell = current + DirectionHelper.ToOffset(chosen);
                Connect(current, chosen);
                visited[chosenCell.x, chosenCell.y] = true;
                stack.Push(chosenCell);
            }
        }

        // Adds a few extra links so the floor has loops and more than one route. Only between two used cells.
        private void AddExtraConnections()
        {
            List<Vector2Int> usedCells = new List<Vector2Int>();
            foreach (FloorCell floorCell in _cells)
            {
                if (floorCell.IsUsed)
                {
                    usedCells.Add(floorCell.Coord);
                }
            }

            int added = 0;
            int attempts = 0;

            while (added < _config.ExtraConnections && attempts < MaxExtraConnectionAttempts)
            {
                attempts++;

                Vector2Int cell = usedCells[_random.Next(usedCells.Count)];
                Direction direction = DirectionHelper.Cardinals[_random.Next(DirectionHelper.Cardinals.Length)];
                Vector2Int neighbor = cell + DirectionHelper.ToOffset(direction);

                if (!IsUsedCell(neighbor) || _cells[cell.x, cell.y].IsOpen(direction))
                {
                    continue;
                }

                Connect(cell, direction);
                added++;
            }
        }

        // Opens the shared edge on both sides, so the two chunks' doors line up
        private void Connect(Vector2Int cell, Direction direction)
        {
            Vector2Int neighbor = cell + DirectionHelper.ToOffset(direction);
            _cells[cell.x, cell.y].Openings |= direction;
            _cells[neighbor.x, neighbor.y].Openings |= DirectionHelper.Opposite(direction);
        }

        private bool IsInGrid(Vector2Int coord)
        {
            return coord.x >= 0 && coord.y >= 0 && coord.x < _config.GridSize && coord.y < _config.GridSize;
        }

        private bool IsUsedCell(Vector2Int coord)
        {
            return IsInGrid(coord) && _cells[coord.x, coord.y].IsUsed;
        }

        // A used cell whose four neighbors are all used
        private bool IsInteriorCell(Vector2Int coord)
        {
            if (!IsUsedCell(coord))
            {
                return false;
            }

            foreach (Direction direction in DirectionHelper.Cardinals)
            {
                if (!IsUsedCell(coord + DirectionHelper.ToOffset(direction)))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>How many cells the floor's shape uses. Tests compare this with how many cells are reachable.</summary>
        public static int CountUsedCells(FloorCell[,] cells)
        {
            int count = 0;
            foreach (FloorCell cell in cells)
            {
                if (cell.IsUsed)
                {
                    count++;
                }
            }

            return count;
        }

        private List<Vector2Int> GetCellsFarFrom(Vector2Int origin, int minDistance)
        {
            List<Vector2Int> result = new List<Vector2Int>();
            foreach (FloorCell cell in _cells)
            {
                if (cell.IsUsed && ChebyshevDistance(cell.Coord, origin) >= minDistance)
                {
                    result.Add(cell.Coord);
                }
            }
            return result;
        }

        private float Influence(Vector2Int cell, Vector2Int hotspot, float strength)
        {
            float distance = Vector2Int.Distance(cell, hotspot);
            float falloff = 1f - (distance / _config.HeatRadius);
            return strength * Mathf.Max(0f, falloff);
        }

        private int CountMajorCells(Faction faction)
        {
            int count = 0;
            foreach (FloorCell cell in _cells)
            {
                if (cell.Owner == faction && cell.Intensity == ChunkIntensity.Major)
                {
                    count++;
                }
            }
            return count;
        }

        private float RandomRange(float min, float max)
        {
            return min + (float)_random.NextDouble() * (max - min);
        }

        private float HeatFor(FloorCell cell, Faction faction)
        {
            int slot = _factions.IndexOf(faction);
            return slot >= 0 ? cell.Heat[slot] : 0f;
        }
    }
}

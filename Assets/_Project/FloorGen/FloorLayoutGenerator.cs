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

        // Salt for the faction-pair roll, so picking factions never shifts the layout's own random sequence
        private const int FactionPairSalt = 0x5F3759DF;
        // Salt for the shape roll, so the outline has its own random sequence, separate from the layout's rolls
        private const int ShapeSalt = 0x2545F491;
        private readonly System.Random _shapeRandom;

        public FloorLayoutGenerator(FloorGenConfig config, int seed)
        {
            _config = config;
            _random = new System.Random(seed);
            _shapeRandom = new System.Random(unchecked(seed + ShapeSalt));
            FirstFaction = config.FirstFaction;
            SecondFaction = config.SecondFaction;

            if (config.RandomFactionPair)
            {
                PickFactionPair(seed);
            }
        }

        /// <summary>The two factions that hold territory on this floor (QoL pass: rolled from the seed).</summary>
        public Faction FirstFaction { get; private set; }
        public Faction SecondFaction { get; private set; }

        // Picks two different enemy factions from the config's pool. Its own Random (seed + salt) keeps the
        // heat map, hotspots and chunks exactly as they were for a seed; only which factions own them changes.
        private void PickFactionPair(int seed)
        {
            List<Faction> pool = new List<Faction>();
            foreach (Faction faction in _config.FactionPool)
            {
                if (faction != Faction.Neutral && faction != Faction.Player && !pool.Contains(faction))
                {
                    pool.Add(faction);
                }
            }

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

            FirstFaction = pool[first];
            SecondFaction = pool[second];
        }

        public FloorCell[,] Cells => _cells;
        public Vector2Int StartCell { get; private set; }
        public Vector2Int FirstHotspot { get; private set; }
        public Vector2Int SecondHotspot { get; private set; }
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

        private void PlaceHotspots()
        {
            List<Vector2Int> farFromStart = GetCellsFarFrom(StartCell, _config.MinHotspotDistance);
            if (farFromStart.Count == 0)
            {
                Debug.LogWarning("No cell far enough for the first hotspot; using the farthest one. Check MinHotspotDistance.");
                farFromStart.Add(FarthestUsedCellFrom(StartCell, StartCell));
            }

            // On a cut shape, some first picks leave no room for the second hotspot,
            // so the first may only be a cell that still has at least one partner far enough away
            List<Vector2Int> firstOptions = new List<Vector2Int>();
            foreach (Vector2Int option in farFromStart)
            {
                if (FilterFarFrom(option, farFromStart).Count > 0)
                {
                    firstOptions.Add(option);
                }
            }

            if (firstOptions.Count == 0)
            {
                firstOptions = farFromStart; // no pair exists at all; the second hotspot's fallback below handles it
            }
            FirstHotspot = firstOptions[_random.Next(firstOptions.Count)];

            // The second hotspot must be far from the start AND from the first
            List<Vector2Int> secondOptions = FilterFarFrom(FirstHotspot, farFromStart);
            if (secondOptions.Count == 0)
            {
                Debug.LogWarning("No cell far enough for the second hotspot; using the one farthest from the first.");
                secondOptions.Add(FarthestUsedCellFrom(FirstHotspot, StartCell));
            }
            SecondHotspot = secondOptions[_random.Next(secondOptions.Count)];
        }

        // The options at least MinHotspotDistance away from origin
        private List<Vector2Int> FilterFarFrom(Vector2Int origin, List<Vector2Int> options)
        {
            List<Vector2Int> result = new List<Vector2Int>();
            foreach (Vector2Int option in options)
            {
                if (ChebyshevDistance(option, origin) >= _config.MinHotspotDistance)
                {
                    result.Add(option);
                }
            }

            return result;
        }

        // The used cell farthest from origin, never the excluded cell (the start), so a hotspot always lands on the floor
        private Vector2Int FarthestUsedCellFrom(Vector2Int origin, Vector2Int excluded)
        {
            Vector2Int best = origin;
            int bestDistance = -1;
            foreach (FloorCell cell in _cells)
            {
                if (!cell.IsUsed || cell.Coord == excluded || cell.Coord == origin)
                {
                    continue;
                }

                int distance = ChebyshevDistance(cell.Coord, origin);
                if (distance > bestDistance)
                {
                    best = cell.Coord;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private void BuildHeatMap()
        {
            // Strength varies per seed, so some floors lean goblin and others spider
            float goblinStrength = RandomRange(_config.MinHotspotStrength, _config.MaxHotspotStrength);
            float spiderStrength = RandomRange(_config.MinHotspotStrength, _config.MaxHotspotStrength);

            foreach (FloorCell cell in _cells)
            {
                cell.FirstHeat = Influence(cell.Coord, FirstHotspot, goblinStrength);
                cell.SecondHeat = Influence(cell.Coord, SecondHotspot, spiderStrength);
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

                float topHeat = Mathf.Max(cell.FirstHeat, cell.SecondHeat);
                if (topHeat < _config.MinorThreshold)
                {
                    continue;
                }

                cell.Owner = cell.FirstHeat >= cell.SecondHeat ? FirstFaction : SecondFaction;
                cell.Intensity = topHeat >= _config.MajorThreshold ? ChunkIntensity.Major : ChunkIntensity.Minor;
            }

            KeepStartAreaSafe();
            LimitMajorCells(FirstFaction);
            LimitMajorCells(SecondFaction);
            LimitMajorCells(Faction.Goblin);
            LimitMajorCells(Faction.Spider);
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

        // Adds a few extra links so the floor has loops and more than one route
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
            return faction == FirstFaction ? cell.FirstHeat : cell.SecondHeat;
        }
    }
}

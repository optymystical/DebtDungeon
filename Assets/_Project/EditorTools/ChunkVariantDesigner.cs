using System;
using System.Collections.Generic;

namespace DebtDungeon.EditorTools
{
    /// <summary>What a generated chunk is for. Decides its markers (spawner, enemies, chests).</summary>
    public enum ChunkKind
    {
        Neutral,
        Minor,
        Major
    }

    /// <summary>Which faction a chunk is themed for. Decides the shapes it uses.</summary>
    public enum ChunkTheme
    {
        Neutral,
        Goblin,
        Spider,
        Undead
    }

    /// <summary>A marker the plan asks for. ChunkVariantGenerator turns each into the library's marker tile.</summary>
    public enum PlanMarker
    {
        Spawner,
        Chest,
        Enemy,
        Water,
        SpikeTrap,
        WebTrap
    }

    /// <summary>One designed chunk: which tiles are wall, and where the markers go. 16 x 16, (0,0) bottom-left.</summary>
    public sealed class ChunkPlan
    {
        public const int Size = 16;

        public readonly bool[,] Wall = new bool[Size, Size];
        public readonly Dictionary<(int x, int y), PlanMarker> Markers = new Dictionary<(int x, int y), PlanMarker>();
        public string Style;

        public bool IsOpen(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Size && y < Size && !Wall[x, y];
        }
    }

    /// <summary>
    /// QoL pass (Chris/Claude, Dec 6): designs chunk layouts in plain C# (no Unity types), so the same seed always gives
    /// the same room and the rules can be checked outside Unity. ChunkVariantGenerator turns the plans into prefabs.
    ///
    /// Every plan follows Greg's chunk rules: a wall border with the four 2-wide door slots open (tiles 7-8 on each
    /// edge), every door reachable from every other, and no marker on a wall, in a door slot or on the border.
    /// On top of that the designer keeps the space in front of each door clear and walls off any pocket of floor
    /// the doors can't reach, so units never pick a patrol stop they can't walk to.
    /// </summary>
    public static class ChunkVariantDesigner
    {
        private const int Last = ChunkPlan.Size - 1;
        private const int DoorStart = 7;
        private const int DoorWidth = 2;
        private const int MaxAttempts = 60;

        /// <summary>Designs one chunk. Returns null only if 60 attempts all broke a rule (shouldn't happen).</summary>
        public static ChunkPlan Design(ChunkKind kind, ChunkTheme theme, int seed)
        {
            Random random = new Random(seed);
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                ChunkPlan plan = new ChunkPlan();
                BuildBorder(plan);
                plan.Style = ApplyStyle(plan, theme, random);
                plan.Style += AddDetail(plan, random);
                ClearDoorApproaches(plan);

                (int x, int y) spawnerSpot = (-1, -1);
                if (kind == ChunkKind.Major)
                {
                    // The hut needs a clear patch; it goes near the middle so fights around it have room
                    spawnerSpot = (random.Next(6, 10), random.Next(6, 10));
                    ClearSquare(plan, spawnerSpot.x, spawnerSpot.y, 2);
                }

                WallOffUnreachablePockets(plan);
                if (!AllDoorsConnected(plan) || OpenShare(plan) < 0.5f)
                {
                    continue;
                }

                if (PlaceMarkers(plan, kind, theme, spawnerSpot, random))
                {
                    return plan;
                }
            }

            return null;
        }

        /// <summary>Text picture of a plan for logs and tests: # wall, . floor, S spawner, C chest, E enemy, ~ water, ^ trap.</summary>
        public static string Describe(ChunkPlan plan)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int y = Last; y >= 0; y--)
            {
                for (int x = 0; x < ChunkPlan.Size; x++)
                {
                    char c = plan.Wall[x, y] ? '#' : '.';
                    if (plan.Markers.TryGetValue((x, y), out PlanMarker marker))
                    {
                        c = MarkerChar(marker);
                    }

                    text.Append(c);
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        // ------------------------------------------------------------------ border and doors

        private static bool IsDoorTile(int x, int y)
        {
            bool alongX = x >= DoorStart && x < DoorStart + DoorWidth;
            bool alongY = y >= DoorStart && y < DoorStart + DoorWidth;
            return (alongX && (y == 0 || y == Last)) || (alongY && (x == 0 || x == Last));
        }

        private static bool IsBorder(int x, int y)
        {
            return x == 0 || y == 0 || x == Last || y == Last;
        }

        private static void BuildBorder(ChunkPlan plan)
        {
            for (int x = 0; x < ChunkPlan.Size; x++)
            {
                for (int y = 0; y < ChunkPlan.Size; y++)
                {
                    plan.Wall[x, y] = IsBorder(x, y) && !IsDoorTile(x, y);
                }
            }
        }

        // Two tiles deep and one tile wider than the door stay open, so a door never opens onto a wall
        private static void ClearDoorApproaches(ChunkPlan plan)
        {
            for (int along = DoorStart - 1; along <= DoorStart + DoorWidth; along++)
            {
                for (int depth = 1; depth <= 2; depth++)
                {
                    plan.Wall[along, depth] = false;              // south door
                    plan.Wall[along, Last - depth] = false;       // north door
                    plan.Wall[depth, along] = false;              // west door
                    plan.Wall[Last - depth, along] = false;       // east door
                }
            }
        }

        private static void ClearSquare(ChunkPlan plan, int cx, int cy, int radius)
        {
            for (int x = cx - radius; x <= cx + radius; x++)
            {
                for (int y = cy - radius; y <= cy + radius; y++)
                {
                    if (x > 0 && y > 0 && x < Last && y < Last)
                    {
                        plan.Wall[x, y] = false;
                    }
                }
            }
        }

        private static void SetWall(ChunkPlan plan, int x, int y)
        {
            // Interior only: the border is set by BuildBorder and never touched again
            if (x > 0 && y > 0 && x < Last && y < Last)
            {
                plan.Wall[x, y] = true;
            }
        }

        // ------------------------------------------------------------------ styles

        // Each theme draws from its own list, so goblin camps, spider caves and crypts look different.
        private static string ApplyStyle(ChunkPlan plan, ChunkTheme theme, Random random)
        {
            string[] styles;
            switch (theme)
            {
                case ChunkTheme.Goblin:
                    styles = new[] { "Partitions", "Alcoves", "Pillars", "InnerRoom", "Partitions" };
                    break;
                case ChunkTheme.Spider:
                    styles = new[] { "Caves", "Caves", "Caves", "Pillars", "Alcoves" };
                    break;
                case ChunkTheme.Undead:
                    styles = new[] { "CryptRows", "CryptRows", "InnerRoom", "Partitions", "Pillars" };
                    break;
                default:
                    styles = new[] { "Hall", "Pillars", "InnerRoom", "Partitions", "Alcoves", "Caves" };
                    break;
            }

            string style = styles[random.Next(styles.Length)];
            switch (style)
            {
                case "Pillars":
                    Pillars(plan, random);
                    break;
                case "InnerRoom":
                    InnerRoom(plan, random);
                    break;
                case "Partitions":
                    Partitions(plan, random);
                    break;
                case "Alcoves":
                    Alcoves(plan, random);
                    break;
                case "Caves":
                    Caves(plan, random);
                    break;
                case "CryptRows":
                    CryptRows(plan, random);
                    break;
                default:
                    Hall(plan, random);
                    break;
            }

            return style;
        }

        // Dec 6 (second pass): about half the rooms get a lighter second layer on top of their main shape,
        // so two rooms with the same style still look different.
        private static string AddDetail(ChunkPlan plan, Random random)
        {
            double roll = random.NextDouble();
            if (roll < 0.25)
            {
                Hall(plan, random); // scattered rubble
                return " + Rubble";
            }

            if (roll < 0.45)
            {
                Alcoves(plan, random);
                return " + Nooks";
            }

            return string.Empty;
        }

        // An open room with a little rubble
        private static void Hall(ChunkPlan plan, Random random)
        {
            int rubble = random.Next(2, 6);
            for (int i = 0; i < rubble; i++)
            {
                SetWall(plan, random.Next(2, 14), random.Next(2, 14));
            }
        }

        // Scattered 1x1 and 2x2 pillars
        private static void Pillars(ChunkPlan plan, Random random)
        {
            int count = random.Next(4, 9);
            for (int i = 0; i < count; i++)
            {
                int x = random.Next(2, 13);
                int y = random.Next(2, 13);
                int size = random.Next(1, 3);
                for (int dx = 0; dx < size; dx++)
                {
                    for (int dy = 0; dy < size; dy++)
                    {
                        SetWall(plan, x + dx, y + dy);
                    }
                }
            }
        }

        // A smaller room inside the chunk, open on two to four sides
        private static void InnerRoom(ChunkPlan plan, Random random)
        {
            int left = random.Next(3, 6);
            int bottom = random.Next(3, 6);
            int right = random.Next(10, 13);
            int top = random.Next(10, 13);

            for (int x = left; x <= right; x++)
            {
                SetWall(plan, x, bottom);
                SetWall(plan, x, top);
            }

            for (int y = bottom; y <= top; y++)
            {
                SetWall(plan, left, y);
                SetWall(plan, right, y);
            }

            // Knock a 2-wide gap into some sides (always at least two, so the room isn't a dead end)
            int openSides = random.Next(2, 5);
            List<int> sides = new List<int> { 0, 1, 2, 3 };
            for (int i = 0; i < openSides; i++)
            {
                int pick = random.Next(sides.Count);
                int side = sides[pick];
                sides.RemoveAt(pick);

                if (side == 0 || side == 1)
                {
                    int gap = random.Next(left + 1, right - 1);
                    int y = side == 0 ? bottom : top;
                    plan.Wall[gap, y] = false;
                    plan.Wall[gap + 1, y] = false;
                }
                else
                {
                    int gap = random.Next(bottom + 1, top - 1);
                    int x = side == 2 ? left : right;
                    plan.Wall[x, gap] = false;
                    plan.Wall[x, gap + 1] = false;
                }
            }
        }

        // One or two wall lines across the room, each with one or two gaps
        private static void Partitions(ChunkPlan plan, Random random)
        {
            int lines = random.Next(1, 3);
            for (int i = 0; i < lines; i++)
            {
                bool vertical = random.Next(2) == 0;
                int at = random.Next(2) == 0 ? random.Next(4, 6) : random.Next(10, 12);
                int gaps = random.Next(1, 3);
                HashSet<int> open = new HashSet<int>();
                for (int g = 0; g < gaps; g++)
                {
                    int start = random.Next(2, 12);
                    int width = random.Next(2, 4);
                    for (int w = 0; w < width; w++)
                    {
                        open.Add(start + w);
                    }
                }

                for (int along = 1; along < Last; along++)
                {
                    if (open.Contains(along))
                    {
                        continue;
                    }

                    if (vertical)
                    {
                        SetWall(plan, at, along);
                    }
                    else
                    {
                        SetWall(plan, along, at);
                    }
                }
            }
        }

        // Short walls jutting in from the border, making nooks along the edges
        private static void Alcoves(ChunkPlan plan, Random random)
        {
            int count = random.Next(4, 8);
            for (int i = 0; i < count; i++)
            {
                int side = random.Next(4);
                int along = random.Next(2, 14);
                int length = random.Next(2, 5);
                for (int d = 1; d <= length; d++)
                {
                    switch (side)
                    {
                        case 0: SetWall(plan, along, d); break;
                        case 1: SetWall(plan, along, Last - d); break;
                        case 2: SetWall(plan, d, along); break;
                        default: SetWall(plan, Last - d, along); break;
                    }
                }
            }
        }

        // Organic cave walls: random fill, then a few rounds of "become a wall if most neighbours are walls"
        // (a cellular automaton, the classic cave generator), which melts the noise into rounded blobs.
        private static void Caves(ChunkPlan plan, Random random)
        {
            for (int x = 1; x < Last; x++)
            {
                for (int y = 1; y < Last; y++)
                {
                    plan.Wall[x, y] = random.NextDouble() < 0.4;
                }
            }

            for (int step = 0; step < 4; step++)
            {
                bool[,] next = (bool[,])plan.Wall.Clone();
                for (int x = 1; x < Last; x++)
                {
                    for (int y = 1; y < Last; y++)
                    {
                        int walls = CountWallNeighbours(plan, x, y);
                        next[x, y] = walls >= 5 || (plan.Wall[x, y] && walls >= 4);
                    }
                }

                Array.Copy(next, plan.Wall, next.Length);
            }
        }

        // Rows of tomb-like pillars on a grid, mirrored left to right like a crypt
        private static void CryptRows(ChunkPlan plan, Random random)
        {
            int spacing = random.Next(3, 5);
            int length = random.Next(1, 3);
            for (int y = 3; y < Last - 2; y += spacing)
            {
                for (int x = 3; x < 7; x += 3)
                {
                    for (int l = 0; l < length; l++)
                    {
                        SetWall(plan, x, y + l);
                        SetWall(plan, Last - x, y + l); // mirror
                    }
                }
            }
        }

        private static int CountWallNeighbours(ChunkPlan plan, int x, int y)
        {
            int count = 0;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if ((dx != 0 || dy != 0) && plan.Wall[x + dx, y + dy])
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        // ------------------------------------------------------------------ connectivity

        // Breadth-first flood from the doors. Any floor it never reaches becomes wall: an island of floor is
        // somewhere a unit could pick as a patrol stop and never get to.
        private static void WallOffUnreachablePockets(ChunkPlan plan)
        {
            bool[,] reached = FloodFromDoors(plan);
            for (int x = 1; x < Last; x++)
            {
                for (int y = 1; y < Last; y++)
                {
                    if (!plan.Wall[x, y] && !reached[x, y])
                    {
                        plan.Wall[x, y] = true;
                    }
                }
            }
        }

        private static bool AllDoorsConnected(ChunkPlan plan)
        {
            bool[,] reached = FloodFromDoors(plan);
            for (int x = 0; x < ChunkPlan.Size; x++)
            {
                for (int y = 0; y < ChunkPlan.Size; y++)
                {
                    if (IsDoorTile(x, y) && !reached[x, y])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool[,] FloodFromDoors(ChunkPlan plan)
        {
            bool[,] reached = new bool[ChunkPlan.Size, ChunkPlan.Size];
            Queue<(int x, int y)> queue = new Queue<(int x, int y)>();

            // Start from the south door only: if the other doors are reached too, they're all connected
            reached[DoorStart, 0] = true;
            queue.Enqueue((DoorStart, 0));

            int[] stepX = { 1, -1, 0, 0 };
            int[] stepY = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                (int x, int y) current = queue.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    int nx = current.x + stepX[i];
                    int ny = current.y + stepY[i];
                    if (plan.IsOpen(nx, ny) && !reached[nx, ny])
                    {
                        reached[nx, ny] = true;
                        queue.Enqueue((nx, ny));
                    }
                }
            }

            return reached;
        }

        private static float OpenShare(ChunkPlan plan)
        {
            int open = 0;
            int total = 0;
            for (int x = 1; x < Last; x++)
            {
                for (int y = 1; y < Last; y++)
                {
                    total++;
                    if (!plan.Wall[x, y])
                    {
                        open++;
                    }
                }
            }

            return (float)open / total;
        }

        // ------------------------------------------------------------------ markers

        // Counts per kind (Chris, Dec 6): chests are rare in the open and common where the danger is.
        // Neutral: 1 chest marker (+ maybe water and a spike trap). Minor: 2 chests, 2-3 enemies, maybe a trap.
        // Major: 1 spawner, 3 chests, 2 enemies, maybe a trap.
        private static bool PlaceMarkers(ChunkPlan plan, ChunkKind kind, ChunkTheme theme, (int x, int y) spawnerSpot, Random random)
        {
            if (kind == ChunkKind.Major)
            {
                plan.Markers[spawnerSpot] = PlanMarker.Spawner;
            }

            // Water (Chris, Dec 6: more of it). Neutral rooms often get a pool or a stream across the room;
            // faction rooms sometimes get a pool. Water tiles stay walkable but slow everyone down.
            double waterChance = kind == ChunkKind.Neutral ? 0.75 : theme == ChunkTheme.Spider ? 0.5 : 0.35;
            if (random.NextDouble() < waterChance)
            {
                if (kind == ChunkKind.Neutral && random.NextDouble() < 0.4)
                {
                    PlaceWaterStream(plan, random);
                }
                else
                {
                    PlaceWaterPool(plan, random);
                    if (random.NextDouble() < 0.35)
                    {
                        PlaceWaterPool(plan, random); // sometimes a second, smaller puddle
                    }
                }
            }

            int chests = kind == ChunkKind.Neutral ? 1 : kind == ChunkKind.Minor ? 2 : 3;
            int enemies = kind == ChunkKind.Neutral ? 0 : kind == ChunkKind.Minor ? random.Next(2, 4) : 2;

            // Traps (Chris, Dec 6: more of them): Neutral 0-2, Minor 1-3, Major 1-2.
            // Goblins and undead use spike traps, spiders use webs; neutral rooms mix both.
            int traps = kind == ChunkKind.Neutral ? random.Next(0, 3) : kind == ChunkKind.Minor ? random.Next(1, 4) : random.Next(1, 3);

            if (!PlaceSeveral(plan, PlanMarker.Chest, chests, random) || !PlaceSeveral(plan, PlanMarker.Enemy, enemies, random))
            {
                return false;
            }

            // Traps are a bonus: if a cramped room has no room left for one, it simply goes without
            for (int i = 0; i < traps; i++)
            {
                TryPlace(plan, PickTrap(theme, random), random);
            }

            return true;
        }

        private static PlanMarker PickTrap(ChunkTheme theme, Random random)
        {
            switch (theme)
            {
                case ChunkTheme.Spider:
                    return PlanMarker.WebTrap;
                case ChunkTheme.Neutral:
                    return random.Next(2) == 0 ? PlanMarker.WebTrap : PlanMarker.SpikeTrap;
                default:
                    return PlanMarker.SpikeTrap;
            }
        }

        private static bool PlaceSeveral(ChunkPlan plan, PlanMarker marker, int count, Random random)
        {
            for (int i = 0; i < count; i++)
            {
                if (!TryPlace(plan, marker, random))
                {
                    return false;
                }
            }

            return true;
        }

        // A marker needs open ground all around it, at least 3 tiles from a door, and 3 tiles from other markers
        private static bool TryPlace(ChunkPlan plan, PlanMarker marker, Random random)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                int x = random.Next(2, Last - 1);
                int y = random.Next(2, Last - 1);
                if (IsGoodMarkerSpot(plan, x, y, marker))
                {
                    plan.Markers[(x, y)] = marker;
                    return true;
                }
            }

            return false;
        }

        private static bool IsGoodMarkerSpot(ChunkPlan plan, int x, int y, PlanMarker marker)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (!plan.IsOpen(x + dx, y + dy))
                    {
                        return false;
                    }
                }
            }

            foreach (KeyValuePair<(int x, int y), PlanMarker> other in plan.Markers)
            {
                // Chebyshev distance (diagonals count as one step). Nothing goes on water; otherwise water
                // doesn't push markers away. Traps can sit 2 apart from each other (a small trap cluster);
                // everything else needs 3.
                int distance = Math.Max(Math.Abs(other.Key.x - x), Math.Abs(other.Key.y - y));
                int needed = other.Value == PlanMarker.Water ? 1
                    : IsTrap(marker) && IsTrap(other.Value) ? 2
                    : 3;
                if (distance < needed)
                {
                    return false;
                }
            }

            // Distance to the nearest door's middle (doors sit at 7.5 along each edge)
            return Math.Abs(x - 7.5) + Math.Min(y, Last - y) >= 3.5
                && Math.Abs(y - 7.5) + Math.Min(x, Last - x) >= 3.5;
        }

        private static bool IsTrap(PlanMarker marker)
        {
            return marker == PlanMarker.SpikeTrap || marker == PlanMarker.WebTrap;
        }

        // A 1-2 tile wide stream running across the room, wobbling a little as it goes. Water is walkable, so it
        // never blocks a path; it just slows whoever wades through. Skips walls and the door approaches.
        private static void PlaceWaterStream(ChunkPlan plan, Random random)
        {
            bool vertical = random.Next(2) == 0;
            int lane = random.Next(4, 12);
            int width = random.Next(1, 3);
            for (int along = 1; along < Last; along++)
            {
                if (random.NextDouble() < 0.3)
                {
                    lane = Math.Max(3, Math.Min(12, lane + (random.Next(2) == 0 ? -1 : 1)));
                }

                for (int w = 0; w < width; w++)
                {
                    int x = vertical ? lane + w : along;
                    int y = vertical ? along : lane + w;
                    if (plan.IsOpen(x, y) && !IsBorder(x, y) && !NearDoor(x, y))
                    {
                        plan.Markers[(x, y)] = PlanMarker.Water;
                    }
                }
            }
        }

        private static bool NearDoor(int x, int y)
        {
            return Math.Abs(x - 7.5) + Math.Min(y, Last - y) < 3.5
                || Math.Abs(y - 7.5) + Math.Min(x, Last - x) < 3.5;
        }

        // A small blob of water markers (slows movement); water tiles stay walkable
        private static void PlaceWaterPool(ChunkPlan plan, Random random)
        {
            int cx = random.Next(4, 12);
            int cy = random.Next(4, 12);
            int radius = random.Next(1, 4);
            for (int x = cx - radius; x <= cx + radius; x++)
            {
                for (int y = cy - radius; y <= cy + radius; y++)
                {
                    bool inCircle = (x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius + 1;
                    if (inCircle && plan.IsOpen(x, y) && !IsBorder(x, y) && !NearDoor(x, y) && !plan.Markers.ContainsKey((x, y)))
                    {
                        plan.Markers[(x, y)] = PlanMarker.Water;
                    }
                }
            }
        }

        private static char MarkerChar(PlanMarker marker)
        {
            switch (marker)
            {
                case PlanMarker.Spawner: return 'S';
                case PlanMarker.Chest: return 'C';
                case PlanMarker.Enemy: return 'E';
                case PlanMarker.Water: return '~';
                default: return '^';
            }
        }
    }
}

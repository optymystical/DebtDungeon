using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Every chunk a floor can use, and the rule for choosing one per cell:
    /// same type, and its openings cover every opening the cell needs.
    /// </summary>
    [CreateAssetMenu(fileName = "ChunkLibrary", menuName = "Debt Dungeon/Floor Gen/Chunk Library")]
    public class ChunkLibrary : ScriptableObject
    {
        [SerializeField] private List<ChunkDefinition> _chunks = new List<ChunkDefinition>();
        [Header("Marker tiles")]
        [Tooltip("Painted on a chunk's Markers tilemap. Each becomes a spawn point (or water) when the floor is built.")]
        [SerializeField] private TileBase _spawnerMarker;
        [SerializeField] private TileBase _stationMarker;
        [SerializeField] private TileBase _chestMarker;
        [SerializeField] private TileBase _enemyMarker;
        [SerializeField] private TileBase _waterMarker;
        [SerializeField] private TileBase _signMarker;
        [SerializeField] private TileBase _spikeTrapMarker;
        [SerializeField] private TileBase _webTrapMarker;
        private const int MinSignsPerSpawnChunk = 3;

        // Own random sequence for room picks, so adding room chunks never changes which single chunks a seed gets
        private const int RoomPickSalt = 0x68E31DA4;

        /// <summary>Picks a chunk for a cell. Falls back to a neutral 4-way; returns null only if there is none.</summary>
        public ChunkDefinition Pick(FloorCell cell, System.Random random)
        {
            return Pick(cell, random, null);
        }

        /// <summary>
        /// Same, but prefers chunks this floor hasn't used yet (Beta: areas feel less repetitive). A chunk repeats only
        /// once every fitting chunk is already on the floor. Pass null to pick from all fitting chunks.
        /// </summary>
        public ChunkDefinition Pick(FloorCell cell, System.Random random, HashSet<ChunkDefinition> usedOnFloor)
        {
            List<ChunkDefinition> options = new List<ChunkDefinition>();
            foreach (ChunkDefinition chunk in _chunks)
            {
                if (chunk != null && !chunk.IsMultiCell && IsSameType(chunk, cell) && DirectionHelper.Covers(chunk.Openings, cell.Openings))
                {
                    options.Add(chunk);
                }
            }

            if (options.Count == 0)
            {
                Debug.LogWarning("No chunk fits " + DescribeType(cell) + " with openings " + cell.Openings
                                 + ". Using a neutral 4-way instead.", this);
                foreach (ChunkDefinition chunk in _chunks)
                {
                    if (chunk != null && !chunk.IsMultiCell && !chunk.IsSpawnChunk && chunk.Owner == Faction.Neutral && IsFourWay(chunk))
                    {
                        options.Add(chunk);
                    }
                }
            }

            if (options.Count == 0)
            {
                Debug.LogError("ChunkLibrary has no neutral 4-way chunk to fall back on.", this);
                return null;
            }

            ChunkDefinition picked = PickFresh(options, random, usedOnFloor);
            if (usedOnFloor != null)
            {
                usedOnFloor.Add(picked);
            }

            return picked;
        }

        // Picks from the options this floor hasn't used yet; if every option is used already, picks from all of them
        private static ChunkDefinition PickFresh(List<ChunkDefinition> options, System.Random random, HashSet<ChunkDefinition> usedOnFloor)
        {
            if (usedOnFloor != null)
            {
                List<ChunkDefinition> fresh = new List<ChunkDefinition>();
                foreach (ChunkDefinition option in options)
                {
                    if (!usedOnFloor.Contains(option))
                    {
                        fresh.Add(option);
                    }
                }

                if (fresh.Count > 0)
                {
                    return fresh[random.Next(fresh.Count)];
                }
            }

            return options[random.Next(options.Count)];
        }

        /// <summary>Picks a chunk for every cell. Uses its own random from the seed, so library changes never change the layout.</summary>
        public ChunkDefinition[,] PickAll(FloorCell[,] cells, int seed)
        {
            return PickAll(cells, null, seed);
        }

        /// <summary>
        /// Same as above, but skips cells whose room already has a multi-cell chunk (Beta). Rooms without one
        /// (Chunk == null) get single chunks here like any other cell, and their open inside edges still line up.
        /// </summary>
        public ChunkDefinition[,] PickAll(FloorCell[,] cells, IReadOnlyList<FloorRoom> rooms, int seed)
        {
            System.Random random = new System.Random(seed);
            ChunkDefinition[,] chunks = new ChunkDefinition[cells.GetLength(0), cells.GetLength(1)];
            HashSet<ChunkDefinition> usedOnFloor = new HashSet<ChunkDefinition>();

            foreach (FloorCell cell in cells)
            {
                // Cells outside the floor's shape get no chunk; the stamper and marker reader already skip null chunks
                if (!cell.IsUsed || IsCoveredByRoomChunk(cell, rooms))
                {
                    continue;
                }

                chunks[cell.Coord.x, cell.Coord.y] = Pick(cell, random, usedOnFloor);
            }

            return chunks;
        }

        /// <summary>
        /// Picks a multi-cell chunk for each room (Beta): same footprint, owner and intensity. A room with no match
        /// keeps Chunk = null, and PickAll then gives its cells single chunks instead.
        /// </summary>
        public void PickRooms(IReadOnlyList<FloorRoom> rooms, FloorCell[,] cells, int seed)
        {
            System.Random random = new System.Random(unchecked(seed + RoomPickSalt));
            List<ChunkDefinition> options = new List<ChunkDefinition>();

            foreach (FloorRoom room in rooms)
            {
                FloorCell first = cells[room.Cells[0].x, room.Cells[0].y];
                options.Clear();
                foreach (ChunkDefinition chunk in _chunks)
                {
                    if (chunk != null && chunk.Footprint == room.Footprint && !chunk.IsSpawnChunk
                        && chunk.Owner == first.Owner && chunk.Intensity == first.Intensity)
                    {
                        options.Add(chunk);
                    }
                }

                room.Chunk = options.Count > 0 ? options[random.Next(options.Count)] : null;
            }
        }

        private static bool IsCoveredByRoomChunk(FloorCell cell, IReadOnlyList<FloorRoom> rooms)
        {
            return rooms != null && cell.IsInRoom && rooms[cell.RoomIndex].Chunk != null;
        }

        /// <summary>True if this chunk is in the library and can appear on a floor.</summary>
        public bool Contains(ChunkDefinition chunk)
        {
            return _chunks.Contains(chunk);
        }

        /// <summary>Which marker a tile is. False for any tile that isn't one of the five marker tiles.</summary>
        public bool TryGetMarkerKind(TileBase tile, out MarkerKind kind)
        {
            kind = MarkerKind.Spawner;
            if (tile == null)
            {
                return false;
            }

            if (tile == _spawnerMarker)
            {
                kind = MarkerKind.Spawner;
                return true;
            }

            if (tile == _stationMarker)
            {
                kind = MarkerKind.Station;
                return true;
            }

            if (tile == _chestMarker)
            {
                kind = MarkerKind.Chest;
                return true;
            }

            if (tile == _enemyMarker)
            {
                kind = MarkerKind.Enemy;
                return true;
            }

            if (tile == _waterMarker)
            {
                kind = MarkerKind.Water;
                return true;
            }

            if (tile == _signMarker)
            {
                kind = MarkerKind.Sign;
                return true;
            }
            if (tile == _spikeTrapMarker)
            {
                kind = MarkerKind.SpikeTrap;
                return true;
            }

            if (tile == _webTrapMarker)
            {
                kind = MarkerKind.WebTrap;
                return true;
            }

            return false;
        }

        /// <summary>Checks that every chunk type has a 4-way fallback. Returns every problem found; empty means valid.</summary>
        public List<string> Validate()
        {
            List<string> problems = new List<string>();
            foreach (ChunkDefinition chunk in _chunks)
            {
                if (chunk == null)
                {
                    problems.Add("The chunk list has an empty slot.");
                }
            }

            CheckFourWay(problems, Faction.Neutral, ChunkIntensity.Neutral, true, "Neutral Spawn");
            CheckFourWay(problems, Faction.Neutral, ChunkIntensity.Neutral, false, "Neutral");
            CheckFourWay(problems, Faction.Goblin, ChunkIntensity.Minor, false, "Goblin Minor");
            CheckFourWay(problems, Faction.Goblin, ChunkIntensity.Major, false, "Goblin Major");
            CheckFourWay(problems, Faction.Spider, ChunkIntensity.Minor, false, "Spider Minor");
            CheckFourWay(problems, Faction.Spider, ChunkIntensity.Major, false, "Spider Major");
            CheckFourWay(problems, Faction.Undead, ChunkIntensity.Minor, false, "Undead Minor");
            CheckFourWay(problems, Faction.Undead, ChunkIntensity.Major, false, "Undead Major");

            if (_spawnerMarker == null || _stationMarker == null || _chestMarker == null || _enemyMarker == null || _waterMarker == null || _signMarker == null || _spikeTrapMarker == null || _webTrapMarker == null)
            {
                problems.Add("All eight marker tiles need to be assigned.");
            }

            foreach (ChunkDefinition chunk in _chunks)
            {
                if (chunk != null)
                {
                    CheckMarkers(chunk, problems);
                }
            }
            return problems;
        }

        [ContextMenu("Validate Library")]
        private void LogValidation()
        {
            List<string> problems = Validate();
            if (problems.Count == 0)
            {
                Debug.Log(name + " has a 4-way fallback for every chunk type.", this);
                return;
            }

            foreach (string problem in problems)
            {
                Debug.LogError(name + ": " + problem, this);
            }
        }

        private void CheckFourWay(List<string> problems, Faction owner, ChunkIntensity intensity, bool isSpawn, string typeName)
        {
            foreach (ChunkDefinition chunk in _chunks)
            {
                if (chunk != null && !chunk.IsMultiCell && chunk.Owner == owner && chunk.Intensity == intensity
                    && chunk.IsSpawnChunk == isSpawn && IsFourWay(chunk))
                {
                    return;
                }
            }

            problems.Add("No 4-way " + typeName + " chunk. Every type needs one as its fallback.");
        }

        // One Station, in spawn chunks only; at least one Spawner in Major chunks, and only there;
        // Enemies in faction chunks only; every marker on walkable floor
        private void CheckMarkers(ChunkDefinition chunk, List<string> problems)
        {
            if (chunk.Layout == null)
            {
                return; // ChunkDefinition.Validate already reports a missing layout
            }

            // QA fix (card "Placeholder spider web"): marker tiles painted on Floor or Walls get stamped into the
            // level as coloured squares and never spawn anything
            CheckNoMarkersOn(chunk.Layout.Floor, "Floor", chunk, problems);
            CheckNoMarkersOn(chunk.Layout.Walls, "Walls", chunk, problems);

            int stations = 0;
            int spawners = 0;
            int signs = 0;
            Tilemap markers = chunk.Layout.Markers;
            if (markers != null)
            {
                BoundsInt bounds = chunk.TileBounds;
                int width = bounds.size.x;
                List<Vector2Int> roomDoors = chunk.IsMultiCell ? ChunkRules.FootprintDoorTiles(chunk.Footprint) : null;
                TileBase[] tiles = markers.GetTilesBlock(bounds);
                for (int i = 0; i < tiles.Length; i++)
                {
                    if (tiles[i] == null)
                    {
                        continue;
                    }

                    // GetTilesBlock fills a row at a time: x first, then y
                    Vector2Int tile = new Vector2Int(i % width, i / width);
                    string where = chunk.name + " " + tile;

                    MarkerKind kind;
                    if (!TryGetMarkerKind(tiles[i], out kind))
                    {
                        problems.Add(where + ": the Markers tilemap has a tile that isn't a marker.");
                        continue;
                    }

                    if (!IsWalkable(chunk, tile))
                    {
                        problems.Add(where + ": " + kind + " marker isn't on walkable floor.");
                    }

                    bool inDoorSlot = chunk.IsMultiCell ? roomDoors.Contains(tile) : ChunkRules.DoorEdgeAt(tile) != Direction.None;
                    if (inDoorSlot)
                    {
                        problems.Add(where + ": " + kind + " marker sits in a door slot, which gets walled off when that door isn't used.");
                    }

                    if (kind == MarkerKind.Station)
                    {
                        stations++;
                    }
                    else if (kind == MarkerKind.Spawner)
                    {
                        spawners++;
                        if (chunk.Intensity != ChunkIntensity.Major)
                        {
                            problems.Add(where + ": Spawners only go in Major chunks.");
                        }
                    }
                    else if (kind == MarkerKind.Enemy && chunk.Owner == Faction.Neutral)
                    {
                        problems.Add(where + ": Enemies only go in faction chunks.");
                    }
                    else if (kind == MarkerKind.Sign)
                    {
                        signs++;
                        if (!chunk.IsSpawnChunk)
                        {
                            problems.Add(where + ": Sign markers only go in spawn chunks.");
                        }
                    }
                    else if ((kind == MarkerKind.SpikeTrap || kind == MarkerKind.WebTrap) && chunk.IsSpawnChunk)
                    {
                        problems.Add(where + ": traps can't go in spawn chunks; the start must stay safe.");
                    }
                }
            }

            if (chunk.IsSpawnChunk && stations != 1)
            {
                problems.Add(chunk.name + ": spawn chunks need exactly one Station marker (found " + stations + ").");
            }

            if (!chunk.IsSpawnChunk && stations > 0)
            {
                problems.Add(chunk.name + ": only spawn chunks can have a Station marker.");
            }

            if (chunk.Intensity == ChunkIntensity.Major && spawners == 0)
            {
                problems.Add(chunk.name + ": Major chunks need at least one Spawner marker.");
            }
            if (chunk.IsSpawnChunk && signs < MinSignsPerSpawnChunk)
            {
                problems.Add(chunk.name + ": spawn chunks need at least " + MinSignsPerSpawnChunk + " Sign markers (found " + signs + ").");
            }
        }

        private void CheckNoMarkersOn(Tilemap tilemap, string tilemapName, ChunkDefinition chunk, List<string> problems)
        {
            if (tilemap == null)
            {
                return;
            }

            BoundsInt bounds = chunk.TileBounds;
            int width = bounds.size.x;
            TileBase[] tiles = tilemap.GetTilesBlock(bounds);
            for (int i = 0; i < tiles.Length; i++)
            {
                MarkerKind kind;
                if (tiles[i] != null && TryGetMarkerKind(tiles[i], out kind))
                {
                    // GetTilesBlock fills a row at a time: x first, then y
                    Vector2Int tile = new Vector2Int(i % width, i / width);
                    problems.Add(chunk.name + " " + tile + ": " + kind + " marker painted on the " + tilemapName + " tilemap.");
                }
            }
        }

        private static bool IsWalkable(ChunkDefinition chunk, Vector2Int tile)
        {
            Vector3Int position = new Vector3Int(tile.x, tile.y, 0);
            return chunk.Layout.Floor.HasTile(position) && !chunk.Layout.Walls.HasTile(position);
        }

        // The start cell only takes spawn chunks; every other cell takes a matching faction and intensity
        private static bool IsSameType(ChunkDefinition chunk, FloorCell cell)
        {
            if (cell.IsStart)
            {
                return chunk.IsSpawnChunk;
            }

            return !chunk.IsSpawnChunk && chunk.Owner == cell.Owner && chunk.Intensity == cell.Intensity;
        }

        private static bool IsFourWay(ChunkDefinition chunk)
        {
            return chunk.Openings == Direction.All;
        }

        private static string DescribeType(FloorCell cell)
        {
            return cell.IsStart ? "the start cell" : cell.Owner + " " + cell.Intensity;
        }
    }
}

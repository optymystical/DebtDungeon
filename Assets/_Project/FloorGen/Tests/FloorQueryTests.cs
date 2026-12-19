using System.Collections.Generic;
using DebtDungeon.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for the floor query AI and Game read (Trello: "IFloorQuery and FloorGenerated").</summary>
    public class FloorQueryTests
    {
        private const int SeedCount = 20;
        private const int AcceptanceSeedCount = 50;
        private const int TestSeed = 12345;

        private GameObject _gridObject;
        private Tilemap _floor;
        private Tilemap _walls;
        private Tile _plugTile;
        private FloorGenConfig _config;
        private ChunkLibrary _library;
        private FloorMarkers _markers;

        [SetUp]
        public void SetUp()
        {
            _gridObject = new GameObject("TestGrid");
            _gridObject.AddComponent<Grid>();
            _floor = CreateTilemap("Floor");
            _walls = CreateTilemap("Walls");
            _plugTile = ScriptableObject.CreateInstance<Tile>();
            _config = ScriptableObject.CreateInstance<FloorGenConfig>();

            string[] guids = AssetDatabase.FindAssets("t:ChunkLibrary");
            Assert.AreEqual(1, guids.Length, "Expected exactly one ChunkLibrary asset.");
            _library = AssetDatabase.LoadAssetAtPath<ChunkLibrary>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_gridObject);
            Object.DestroyImmediate(_plugTile);
            Object.DestroyImmediate(_config);
        }

        // Acceptance test (Chris): the player starts in the center of the Neutral start chunk, on a walkable tile
        [Test]
        public void PlayerStart_IsWalkable_AndInTheStartChunk_Over20Seeds()
        {
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, seed);
                FloorQuery floor = Build(layout, seed);
                Vector2Int startTile = floor.WorldToCell(floor.PlayerStart);

                Assert.AreEqual(layout.StartCell, floor.TileToChunkCell(startTile), "PlayerStart outside the start chunk on seed " + seed);
                Assert.IsTrue(floor.IsWalkable(startTile), "PlayerStart on a wall on seed " + seed);
            }
        }

        [Test]
        public void FactionAndIntensity_MatchTheLayout_ForEveryChunk()
        {
            FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, TestSeed);
            FloorQuery floor = Build(layout, TestSeed);

            foreach (FloorCell cell in layout.Cells)
            {
                BoundsInt bounds = floor.GetChunkTileBounds(cell.Coord);
                Vector2Int middle = new Vector2Int(bounds.xMin + ChunkRules.Middle, bounds.yMin + ChunkRules.Middle);

                Assert.AreEqual(cell.Coord, floor.TileToChunkCell(middle));
                Assert.AreEqual(cell.Owner, floor.GetFactionAt(middle), "Wrong faction at " + cell.Coord);
                Assert.AreEqual(cell.Intensity, floor.GetIntensityAt(middle), "Wrong intensity at " + cell.Coord);
            }
        }

        [Test]
        public void GetChunkCells_ListsEveryChunkOnce_UnderItsOwnType()
        {
            FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, TestSeed);
            FloorQuery floor = Build(layout, TestSeed);

            int listed = CountMatching(floor, layout.Cells, Faction.Neutral, ChunkIntensity.Neutral)
                       + CountMatching(floor, layout.Cells, Faction.Goblin, ChunkIntensity.Minor)
                       + CountMatching(floor, layout.Cells, Faction.Goblin, ChunkIntensity.Major)
                       + CountMatching(floor, layout.Cells, Faction.Spider, ChunkIntensity.Minor)
                       + CountMatching(floor, layout.Cells, Faction.Spider, ChunkIntensity.Major);

            Assert.AreEqual(layout.Cells.Length, listed);
        }

        // AI units at the edge ask about neighboring tiles, so off-floor questions must answer safely
        [Test]
        public void TilesOffTheFloor_AreNotWalkable_AndCountAsNeutral()
        {
            FloorQuery floor = Build(new FloorLayoutGenerator(_config, TestSeed), TestSeed);
            Vector2Int left = new Vector2Int(-1, 5);
            Vector2Int right = new Vector2Int(floor.Bounds.xMax, 5);

            Assert.AreEqual(new Vector2Int(-1, 0), floor.TileToChunkCell(left));
            Assert.IsFalse(floor.IsWalkable(left));
            Assert.IsFalse(floor.IsWalkable(right));
            Assert.AreEqual(Faction.Neutral, floor.GetFactionAt(left));
            Assert.AreEqual(ChunkIntensity.Neutral, floor.GetIntensityAt(right));
        }

        [Test]
        public void CellToWorld_AndWorldToCell_RoundTrip()
        {
            FloorQuery floor = Build(new FloorLayoutGenerator(_config, TestSeed), TestSeed);
            Vector2Int[] tiles = { new Vector2Int(0, 0), new Vector2Int(17, 40), new Vector2Int(79, 79) };

            foreach (Vector2Int tile in tiles)
            {
                Assert.AreEqual(tile, floor.WorldToCell(floor.CellToWorld(tile)));
            }
        }

        private FloorQuery Build(FloorLayoutGenerator layout, int seed)
        {
            FloorCell[,] cells = layout.Generate();
            ChunkDefinition[,] chunks = _library.PickAll(cells, seed);
            FloorStamper stamper = new FloorStamper(_floor, _walls, _plugTile);
            stamper.Stamp(cells, chunks);

            _markers = new MarkerReader(_library, _config).Read(cells, chunks, _floor, _walls, seed);
            stamper.PaintWater(_markers.WaterTiles, _plugTile); // Any tile works for water in a test
            return new FloorQuery(cells, layout.StartCell, _floor, _walls, _markers, _config.WaterSpeedMultiplier, 1);
        }

        private Tilemap CreateTilemap(string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(_gridObject.transform);
            return child.AddComponent<Tilemap>();
        }

        // Checks every chunk listed for a type really is that type; returns how many were listed
        private static int CountMatching(FloorQuery floor, FloorCell[,] cells, Faction faction, ChunkIntensity intensity)
        {
            IReadOnlyList<Vector2Int> chunkCells = floor.GetChunkCells(faction, intensity);
            foreach (Vector2Int chunkCell in chunkCells)
            {
                Assert.AreEqual(faction, cells[chunkCell.x, chunkCell.y].Owner);
                Assert.AreEqual(intensity, cells[chunkCell.x, chunkCell.y].Intensity);
            }

            return chunkCells.Count;
        }

        // Acceptance test (Chris): exactly one Station per floor, in the start chunk, for Game to place
        [Test]
        public void EachFloor_HasOneStation_InTheStartChunk_Over20Seeds()
        {
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, seed);
                FloorQuery floor = Build(layout, seed);
                int stations = 0;

                foreach (SpawnPoint point in floor.GetSpawnPoints())
                {
                    if (point.Type != SpawnPointType.Station)
                    {
                        continue;
                    }

                    stations++;
                    Assert.AreEqual(layout.StartCell, floor.TileToChunkCell(floor.WorldToCell(point.Position)),
                                    "Station outside the start chunk on seed " + seed);
                }

                Assert.AreEqual(1, stations, "Wrong station count on seed " + seed);
            }
        }

        // Acceptance test (Larry's spawners): every Major chunk has a spawner of its own faction, and no other chunk has one
        [Test]
        public void Spawners_AreInEveryMajorChunk_AndOnlyThere_Over20Seeds()
        {
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, seed);
                FloorQuery floor = Build(layout, seed);
                HashSet<Vector2Int> chunksWithSpawner = new HashSet<Vector2Int>();

                foreach (SpawnPoint point in floor.GetSpawnPoints())
                {
                    if (point.Type != SpawnPointType.Spawner)
                    {
                        continue;
                    }

                    Vector2Int chunkCell = floor.TileToChunkCell(floor.WorldToCell(point.Position));
                    FloorCell cell = layout.Cells[chunkCell.x, chunkCell.y];
                    Assert.AreEqual(ChunkIntensity.Major, cell.Intensity, "Spawner outside a Major chunk on seed " + seed);
                    Assert.AreEqual(cell.Owner, point.Faction, "Spawner has the wrong faction on seed " + seed);
                    chunksWithSpawner.Add(chunkCell);
                }

                foreach (FloorCell cell in layout.Cells)
                {
                    if (cell.Intensity == ChunkIntensity.Major)
                    {
                        Assert.IsTrue(chunksWithSpawner.Contains(cell.Coord), "Major chunk " + cell.Coord + " has no spawner on seed " + seed);
                    }
                }
            }
        }

        [Test]
        public void EverySpawnPoint_IsOnAWalkableTile_Over50Seeds()
        {
            for (int seed = 0; seed < AcceptanceSeedCount; seed++)
            {
                FloorQuery floor = Build(new FloorLayoutGenerator(_config, seed), seed);
                foreach (SpawnPoint point in floor.GetSpawnPoints())
                {
                    Assert.IsTrue(floor.IsWalkable(floor.WorldToCell(point.Position)), point.Type + " on a wall on seed " + seed);
                }
            }
        }

        [Test]
        public void WaterTiles_SlowMovement_AndStayWalkable_Over20Seeds()
        {
            int waterSeen = 0;
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorQuery floor = Build(new FloorLayoutGenerator(_config, seed), seed);
                foreach (Vector2Int tile in _markers.WaterTiles)
                {
                    waterSeen++;
                    Assert.AreEqual(_config.WaterSpeedMultiplier, floor.GetMoveSpeedMultiplier(tile));
                    Assert.IsTrue(floor.IsWalkable(tile), "Water tile " + tile + " isn't walkable on seed " + seed);
                }
            }

            Assert.Greater(waterSeen, 0, "No water on any floor. Is a Water marker painted in a chunk?");
        }

        // Run seed card: the same seed places the same spawn points, enemy rolls included
        [Test]
        public void SameSeed_PlacesTheSameSpawnPoints()
        {
            IReadOnlyList<SpawnPoint> first = Build(new FloorLayoutGenerator(_config, TestSeed), TestSeed).GetSpawnPoints();
            IReadOnlyList<SpawnPoint> second = Build(new FloorLayoutGenerator(_config, TestSeed), TestSeed).GetSpawnPoints();

            Assert.AreEqual(first.Count, second.Count);
            for (int i = 0; i < first.Count; i++)
            {
                Assert.AreEqual(first[i].Position, second[i].Position);
                Assert.AreEqual(first[i].Type, second[i].Type);
                Assert.AreEqual(first[i].Faction, second[i].Faction);
            }
        }

        // Next-floor card: the floor tells listeners (AI spawn weights) which depth it is
        [Test]
        public void FloorQuery_ReportsTheDepthItWasBuiltFor()
        {
            FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, TestSeed);
            FloorCell[,] cells = layout.Generate();
            ChunkDefinition[,] chunks = _library.PickAll(cells, TestSeed);
            new FloorStamper(_floor, _walls, _plugTile).Stamp(cells, chunks);
            FloorMarkers markers = new MarkerReader(_library, _config).Read(cells, chunks, _floor, _walls, TestSeed);

            FloorQuery floor = new FloorQuery(cells, layout.StartCell, _floor, _walls, markers, _config.WaterSpeedMultiplier, 3);

            Assert.AreEqual(3, floor.Depth);
        }

        // Chests card: does every floor of the run have at least one chest, over 50 seeds?
        [Test]
        public void EveryFloor_HasChests_Over50Seeds()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < AcceptanceSeedCount; seed++)
                {
                    FloorCell[,] cells = new FloorLayoutGenerator(depth.Layout, seed).Generate();
                    ChunkDefinition[,] chunks = depth.Chunks.PickAll(cells, seed);
                    new FloorStamper(_floor, _walls, _plugTile).Stamp(cells, chunks);
                    FloorMarkers markers = new MarkerReader(depth.Chunks, depth.Layout).Read(cells, chunks, _floor, _walls, seed);

                    int chests = 0;
                    foreach (SpawnPoint point in markers.SpawnPoints)
                    {
                        if (point.Type == SpawnPointType.Chest)
                        {
                            chests++;
                        }
                    }

                    Assert.Greater(chests, 0, "No chest on " + depth.name + " seed " + seed);
                }
            }
        }

        // Tutorial signs card: does every floor's spawn chunk carry its signs, over 50 seeds?
        [Test]
        public void EveryFloor_HasTutorialSignsInItsStartChunk_Over50Seeds()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < AcceptanceSeedCount; seed++)
                {
                    FloorLayoutGenerator layout = new FloorLayoutGenerator(depth.Layout, seed);
                    FloorCell[,] cells = layout.Generate();
                    ChunkDefinition[,] chunks = depth.Chunks.PickAll(cells, seed);
                    new FloorStamper(_floor, _walls, _plugTile).Stamp(cells, chunks);
                    FloorMarkers markers = new MarkerReader(depth.Chunks, depth.Layout).Read(cells, chunks, _floor, _walls, seed);

                    Assert.GreaterOrEqual(markers.SignPositions.Count, 3, "Too few signs on " + depth.name + " seed " + seed);
                    foreach (Vector3 position in markers.SignPositions)
                    {
                        Vector2Int chunkCell = new Vector2Int(Mathf.FloorToInt(position.x / ChunkRules.Size), Mathf.FloorToInt(position.y / ChunkRules.Size));
                        Assert.AreEqual(layout.StartCell, chunkCell, "Sign outside the start chunk on " + depth.name + " seed " + seed);
                    }
                }
            }
        }

        // Multi-cell rooms (acceptance): with rooms on, every floor of the run is walkable from the start to every spawn
        // point on the stamped tiles, and room chunks really appear. Runs the full pipeline, rooms included.
        [Test]
        public void EveryFloor_WithRooms_IsWalkableToEverySpawnPoint_Over20Seeds()
        {
            int roomChunksPlaced = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < SeedCount; seed++)
                {
                    FloorLayoutGenerator layout = new FloorLayoutGenerator(depth.Layout, seed);
                    FloorCell[,] cells = layout.Generate();
                    depth.Chunks.PickRooms(layout.Rooms, cells, seed);
                    ChunkDefinition[,] chunks = depth.Chunks.PickAll(cells, layout.Rooms, seed);
                    FloorStamper stamper = new FloorStamper(_floor, _walls, _plugTile);
                    stamper.Stamp(cells, chunks);
                    stamper.StampRooms(layout.Rooms, cells);
                    FloorMarkers markers = new MarkerReader(depth.Chunks, depth.Layout).Read(cells, chunks, layout.Rooms, _floor, _walls, seed);
                    FloorQuery floor = new FloorQuery(cells, layout.StartCell, _floor, _walls, markers, depth.Layout.WaterSpeedMultiplier, depth.Depth);

                    foreach (FloorRoom room in layout.Rooms)
                    {
                        if (room.Chunk != null)
                        {
                            roomChunksPlaced++;
                        }
                    }

                    HashSet<Vector2Int> reached = FloodWalkable(floor, floor.WorldToCell(floor.PlayerStart));
                    foreach (SpawnPoint point in markers.SpawnPoints)
                    {
                        Assert.IsTrue(reached.Contains(floor.WorldToCell(point.Position)),
                                      point.Type + " at " + point.Position + " can't be reached on " + depth.name + " seed " + seed);
                    }
                }
            }

            Assert.Greater(roomChunksPlaced, 0, "No multi-cell chunk was placed; check Multi Cell Room Chance on the floor configs.");
        }

        // Breadth-first search over walkable tiles (up, down, left, right), the same way a unit can walk
        private static HashSet<Vector2Int> FloodWalkable(FloorQuery floor, Vector2Int start)
        {
            HashSet<Vector2Int> reached = new HashSet<Vector2Int>();
            Queue<Vector2Int> queue = new Queue<Vector2Int>();
            reached.Add(start);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                Vector2Int current = queue.Dequeue();
                foreach (Direction direction in DirectionHelper.Cardinals)
                {
                    Vector2Int next = current + DirectionHelper.ToOffset(direction);
                    if (floor.IsWalkable(next) && reached.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            return reached;
        }

        // Traps card: traps roll their chance at generation. Chance 0 places none; chance 1 places them
        [Test]
        public void TrapChance_ZeroPlacesNone_OnePlacesTraps()
        {
            FloorGenConfig never = CreateConfigWithTrapChance(0f);
            FloorGenConfig always = CreateConfigWithTrapChance(1f);
            int placedNever = 0;
            int placedAlways = 0;

            for (int seed = 0; seed < AcceptanceSeedCount; seed++)
            {
                FloorCell[,] cells = new FloorLayoutGenerator(never, seed).Generate();
                ChunkDefinition[,] chunks = _library.PickAll(cells, seed);
                new FloorStamper(_floor, _walls, _plugTile).Stamp(cells, chunks);

                FloorMarkers none = new MarkerReader(_library, never).Read(cells, chunks, _floor, _walls, seed);
                FloorMarkers all = new MarkerReader(_library, always).Read(cells, chunks, _floor, _walls, seed);
                placedNever += none.SpikeTraps.Count + none.WebTraps.Count;
                placedAlways += all.SpikeTraps.Count + all.WebTraps.Count;
            }

            Object.DestroyImmediate(never);
            Object.DestroyImmediate(always);
            Assert.AreEqual(0, placedNever, "Traps placed at 0% chance.");
            Assert.Greater(placedAlways, 0, "No traps placed at 100% chance. Are trap markers painted?");
        }

        // The start must stay safe, and a trap is only fair if creatures can actually step on it
        [Test]
        public void Traps_AreOnWalkableTiles_AndNeverInTheStartChunk_Over50Seeds()
        {
            FloorGenConfig always = CreateConfigWithTrapChance(1f);
            for (int seed = 0; seed < AcceptanceSeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(always, seed);
                FloorCell[,] cells = layout.Generate();
                ChunkDefinition[,] chunks = _library.PickAll(cells, seed);
                new FloorStamper(_floor, _walls, _plugTile).Stamp(cells, chunks);
                FloorMarkers markers = new MarkerReader(_library, always).Read(cells, chunks, _floor, _walls, seed);

                List<Vector3> traps = new List<Vector3>(markers.SpikeTraps);
                traps.AddRange(markers.WebTraps);
                foreach (Vector3 position in traps)
                {
                    Vector3Int tile = _floor.WorldToCell(position);
                    Assert.IsTrue(TileSearch.IsWalkable(_floor, _walls, tile), "Trap on a wall at " + tile + " on seed " + seed);
                    Vector2Int chunkCell = new Vector2Int(Mathf.FloorToInt((float)tile.x / ChunkRules.Size), Mathf.FloorToInt((float)tile.y / ChunkRules.Size));
                    Assert.AreNotEqual(layout.StartCell, chunkCell, "Trap in the start chunk on seed " + seed);
                }
            }

            Object.DestroyImmediate(always);
        }

        // A test-only config with one value changed. SerializedObject edits private serialized fields the same
        // way the Inspector does, so the class doesn't need a public setter just for tests
        private static FloorGenConfig CreateConfigWithTrapChance(float chance)
        {
            FloorGenConfig config = ScriptableObject.CreateInstance<FloorGenConfig>();
            SerializedObject serialized = new SerializedObject(config);
            serialized.FindProperty("_trapChance").floatValue = chance;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return config;
        }

        // Structure markers (acceptance): every faction on every floor has exactly one main structure, over 50 seeds
        [Test]
        public void EveryFaction_HasExactlyOneMainStructure_Over50Seeds()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < AcceptanceSeedCount; seed++)
                {
                    FloorLayoutGenerator layout;
                    FloorCell[,] cells;
                    FloorMarkers markers = BuildFullFloor(depth, seed, out layout, out cells);

                    foreach (Faction faction in layout.Factions)
                    {
                        int mains = 0;
                        foreach (SpawnPoint point in markers.SpawnPoints)
                        {
                            if (point.Type == SpawnPointType.Spawner && point.Faction == faction)
                            {
                                mains++;
                            }
                        }

                        Assert.AreEqual(1, mains, faction + " main structures on " + depth.name + " seed " + seed);
                    }
                }
            }
        }

        // Structure markers (acceptance): side structures appear in both Major and Minor areas across the run's floors
        [Test]
        public void SideStructures_AppearInMajorAndMinorAreas()
        {
            int inMajor = 0;
            int inMinor = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < SeedCount; seed++)
                {
                    FloorLayoutGenerator layout;
                    FloorCell[,] cells;
                    FloorMarkers markers = BuildFullFloor(depth, seed, out layout, out cells);

                    foreach (SpawnPoint point in markers.SpawnPoints)
                    {
                        if (point.Type != SpawnPointType.SideStructure)
                        {
                            continue;
                        }

                        Vector3Int tile = _floor.WorldToCell(point.Position);
                        FloorCell cell = cells[tile.x / ChunkRules.Size, tile.y / ChunkRules.Size];
                        Assert.AreNotEqual(Faction.Neutral, point.Faction, "Neutral side structure on " + depth.name + " seed " + seed);
                        if (cell.Intensity == ChunkIntensity.Major)
                        {
                            inMajor++;
                        }
                        else if (cell.Intensity == ChunkIntensity.Minor)
                        {
                            inMinor++;
                        }
                    }
                }
            }

            Assert.Greater(inMajor, 0, "No side structure in a Major area.");
            Assert.Greater(inMinor, 0, "No side structure in a Minor area; check Side Structure Chance on the floor configs.");
        }

        // QA fix: side structures don't overlap other structures or sit in water
        [Test]
        public void SideStructures_AreSpacedOutAndDry()
        {
            int minSquared = StructurePlanner.MinStructureSpacing * StructurePlanner.MinStructureSpacing;
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < SeedCount; seed++)
                {
                    FloorLayoutGenerator layout;
                    FloorCell[,] cells;
                    FloorMarkers markers = BuildFullFloor(depth, seed, out layout, out cells);
                    List<SpawnPoint> points = markers.SpawnPoints;

                    for (int a = 0; a < points.Count; a++)
                    {
                        if (points[a].Type != SpawnPointType.SideStructure)
                        {
                            continue;
                        }

                        Vector3Int tile = _floor.WorldToCell(points[a].Position);
                        Assert.IsFalse(markers.WaterTiles.Contains(new Vector2Int(tile.x, tile.y)),
                            "Side structure in water on " + depth.name + " seed " + seed);

                        for (int b = 0; b < points.Count; b++)
                        {
                            if (b == a || (points[b].Type != SpawnPointType.Spawner && points[b].Type != SpawnPointType.SideStructure))
                            {
                                continue;
                            }

                            Vector3Int gap = _floor.WorldToCell(points[b].Position) - tile;
                            Assert.GreaterOrEqual(gap.x * gap.x + gap.y * gap.y, minSquared,
                                "Structures overlap on " + depth.name + " seed " + seed);
                        }
                    }
                }
            }
        }

        // QA fix: every start room has doorways to seal, and each one is an open tile of the start chunk
        [Test]
        public void StartRoomDoorways_AreOpenTilesOfTheStartChunk()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                FloorDepthSettings depth = AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid));
                for (int seed = 0; seed < SeedCount; seed++)
                {
                    FloorLayoutGenerator layout;
                    FloorCell[,] cells;
                    FloorMarkers markers = BuildFullFloor(depth, seed, out layout, out cells);
                    FloorQuery query = new FloorQuery(cells, layout.StartCell, _floor, _walls, markers, 1f, 1);

                    List<Vector2Int> doorways = StartRoomDoorways.Find(query);
                    Assert.Greater(doorways.Count, 0, "Start room has no doorways on " + depth.name + " seed " + seed);
                    foreach (Vector2Int tile in doorways)
                    {
                        Assert.IsTrue(query.IsWalkable(tile), "Doorway on a wall on " + depth.name + " seed " + seed);
                        Assert.AreEqual(layout.StartCell, query.TileToChunkCell(tile), "Doorway outside the start chunk on " + depth.name + " seed " + seed);
                    }
                }
            }
        }

        // The full Beta pipeline on a real floor: rooms, single chunks, stamping, markers and the structure plan
        private FloorMarkers BuildFullFloor(FloorDepthSettings depth, int seed, out FloorLayoutGenerator layout, out FloorCell[,] cells)
        {
            layout = new FloorLayoutGenerator(depth.Layout, seed);
            cells = layout.Generate();
            depth.Chunks.PickRooms(layout.Rooms, cells, seed);
            ChunkDefinition[,] chunks = depth.Chunks.PickAll(cells, layout.Rooms, seed);
            FloorStamper stamper = new FloorStamper(_floor, _walls, _plugTile);
            stamper.Stamp(cells, chunks);
            stamper.StampRooms(layout.Rooms, cells);
            FloorMarkers markers = new MarkerReader(depth.Chunks, depth.Layout).Read(cells, chunks, layout.Rooms, _floor, _walls, seed);
            StructurePlanner.Plan(markers.SpawnPoints, cells, layout.Factions, layout.Hotspots, _floor, _walls,
                      markers.WaterTiles, depth.Layout.SideStructureChance, seed);
            return markers;
        }
    }
}

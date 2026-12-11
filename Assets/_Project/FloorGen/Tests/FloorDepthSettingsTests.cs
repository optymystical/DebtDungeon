using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for per-floor settings (Trello: "Floor settings per depth").</summary>
    public class FloorDepthSettingsTests
    {
        private const int SeedCount = 50;
        private const int RunLength = 3;

        private List<FloorDepthSettings> _floors;

        [SetUp]
        public void SetUp()
        {
            _floors = new List<FloorDepthSettings>();
            foreach (string guid in AssetDatabase.FindAssets("t:FloorDepthSettings"))
            {
                _floors.Add(AssetDatabase.LoadAssetAtPath<FloorDepthSettings>(AssetDatabase.GUIDToAssetPath(guid)));
            }
        }

        // A run has 3 floors, so depths 1-3 each need exactly one complete settings asset
        [Test]
        public void Depths1To3_EachHaveOneCompleteSettingsAsset()
        {
            for (int depth = 1; depth <= RunLength; depth++)
            {
                int matches = 0;
                foreach (FloorDepthSettings floor in _floors)
                {
                    if (floor.Depth == depth)
                    {
                        matches++;
                        Assert.IsTrue(floor.IsComplete, floor.name + " is missing its layout or chunks.");
                    }
                }

                Assert.AreEqual(1, matches, "Expected one settings asset for floor " + depth + ".");
            }
        }

        // Acceptance test: does each floor generate at its own size from its own settings?
        [Test]
        public void EachFloor_GeneratesAtItsOwnGridSize()
        {
            foreach (FloorDepthSettings floor in _floors)
            {
                FloorCell[,] cells = new FloorLayoutGenerator(floor.Layout, 0).Generate();
                Assert.AreEqual(floor.Layout.GridSize, cells.GetLength(0), floor.name + " built the wrong width.");
                Assert.AreEqual(floor.Layout.GridSize, cells.GetLength(1), floor.name + " built the wrong height.");
            }
        }

        // Acceptance test: do 50 seeds per floor stay fully connected, with a spawner (Major) for each faction?
        [Test]
        public void EachFloor_StaysConnected_AndKeepsAMajorPerFaction_Over50Seeds()
        {
            foreach (FloorDepthSettings floor in _floors)
            {
                for (int seed = 0; seed < SeedCount; seed++)
                {
                    FloorLayoutGenerator layout = new FloorLayoutGenerator(floor.Layout, seed);
                    FloorCell[,] cells = layout.Generate();
                    string where = floor.name + " seed " + seed;

                    Assert.AreEqual(FloorLayoutGenerator.CountUsedCells(cells), CountReachable(cells, layout.StartCell), "Unreachable cells on " + where);
                    // QoL pass: a floor may roll its own faction pair, so ask the layout which two it picked
                    foreach (DebtDungeon.Core.Faction faction in layout.Factions)
                    {
                        Assert.IsTrue(HasMajor(cells, faction), "No " + faction + " Major on " + where);
                    }
                }
            }
        }

        // Acceptance: does every floor 3 contain goblin, spider and undead territory, with hotspots far enough apart?
        [Test]
        public void Floor3_HasGoblinSpiderAndUndeadTerritory_Over50Seeds()
        {
            FloorDepthSettings floor3 = FindFloor(RunLength);
            Assert.IsNotNull(floor3, "No settings for floor 3.");

            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(floor3.Layout, seed);
                FloorCell[,] cells = layout.Generate();
                string where = "floor 3 seed " + seed;

                Assert.AreEqual(3, layout.Factions.Count, "Not three factions on " + where);
                Assert.IsTrue(HasMajor(cells, DebtDungeon.Core.Faction.Goblin), "No goblin camp on " + where);
                Assert.IsTrue(HasMajor(cells, DebtDungeon.Core.Faction.Spider), "No spider nest on " + where);
                Assert.IsTrue(HasMajor(cells, DebtDungeon.Core.Faction.Undead), "No undead crypt on " + where);

                for (int a = 0; a < layout.Hotspots.Count; a++)
                {
                    for (int b = a + 1; b < layout.Hotspots.Count; b++)
                    {
                        Assert.GreaterOrEqual(FloorLayoutGenerator.ChebyshevDistance(layout.Hotspots[a], layout.Hotspots[b]),
                                              floor3.Layout.MinHotspotDistance, "Hotspots too close on " + where);
                    }
                }
            }
        }

        private static bool HasMajor(FloorCell[,] cells, DebtDungeon.Core.Faction faction)
        {
            foreach (FloorCell cell in cells)
            {
                if (cell.Owner == faction && cell.Intensity == DebtDungeon.Core.ChunkIntensity.Major)
                {
                    return true;
                }
            }

            return false;
        }

        private static int CountReachable(FloorCell[,] cells, Vector2Int start)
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
                    if (!cells[current.x, current.y].IsOpen(direction))
                    {
                        continue;
                    }

                    Vector2Int next = current + DirectionHelper.ToOffset(direction);
                    if (reached.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            return reached.Count;
        }

        // Acceptance test: is each floor larger and more dangerous than the one above it?
        [Test]
        public void DeeperFloors_AreLargerAndMoreDangerous()
        {
            FloorDepthSettings previous = null;
            for (int depth = 1; depth <= RunLength; depth++)
            {
                FloorDepthSettings floor = FindFloor(depth);
                Assert.IsNotNull(floor, "No settings for floor " + depth + ".");

                if (previous != null)
                {
                    string pair = previous.name + " -> " + floor.name;
                    Assert.Greater(floor.Layout.GridSize, previous.Layout.GridSize, "Not larger: " + pair);
                    Assert.Greater(AverageMajorCells(floor), AverageMajorCells(previous), "No more spawner camps: " + pair);
                    Assert.GreaterOrEqual(AverageTerritoryShare(floor), AverageTerritoryShare(previous), "Less enemy territory: " + pair);
                    Assert.GreaterOrEqual(floor.Layout.SingleEnemyChance, previous.Layout.SingleEnemyChance, "Fewer lone enemies: " + pair);
                }

                previous = floor;
            }
        }

        private FloorDepthSettings FindFloor(int depth)
        {
            foreach (FloorDepthSettings floor in _floors)
            {
                if (floor.Depth == depth)
                {
                    return floor;
                }
            }

            return null;
        }

        private static float AverageMajorCells(FloorDepthSettings floor)
        {
            int total = 0;
            for (int seed = 0; seed < SeedCount; seed++)
            {
                foreach (FloorCell cell in new FloorLayoutGenerator(floor.Layout, seed).Generate())
                {
                    if (cell.Intensity == DebtDungeon.Core.ChunkIntensity.Major)
                    {
                        total++;
                    }
                }
            }

            return (float)total / SeedCount;
        }

        // Share of the floor's cells a faction owns (Minor or Major), averaged over the seeds
        private static float AverageTerritoryShare(FloorDepthSettings floor)
        {
            int owned = 0;
            int cellCount = 0;
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorCell[,] cells = new FloorLayoutGenerator(floor.Layout, seed).Generate();
                cellCount += FloorLayoutGenerator.CountUsedCells(cells);
                foreach (FloorCell cell in cells)
                {
                    if (cell.Owner != DebtDungeon.Core.Faction.Neutral)
                    {
                        owned++;
                    }
                }
            }

            return (float)owned / cellCount;
        }
    }
}

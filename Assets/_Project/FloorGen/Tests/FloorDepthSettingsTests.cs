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

                    Assert.AreEqual(cells.Length, CountReachable(cells, layout.StartCell), "Unreachable cells on " + where);
                    Assert.IsTrue(HasMajor(cells, floor.Layout.FirstFaction), "No " + floor.Layout.FirstFaction + " Major on " + where);
                    Assert.IsTrue(HasMajor(cells, floor.Layout.SecondFaction), "No " + floor.Layout.SecondFaction + " Major on " + where);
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
    }
}

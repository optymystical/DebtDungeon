using System.Collections.Generic;
using DebtDungeon.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for Beta's cave-like floor shapes (Trello: "Cave-like floor shapes").</summary>
    public class FloorShapeTests
    {
        private const int SeedCount = 50;
        private const int SmallestGrid = 5;
        private const int LargestGrid = 7;
        private static readonly FloorShape[] CutShapes = { FloorShape.Oblong, FloorShape.Cave, FloorShape.Diamond };

        private readonly List<FloorGenConfig> _configs = new List<FloorGenConfig>();

        [TearDown]
        public void TearDown()
        {
            foreach (FloorGenConfig config in _configs)
            {
                Object.DestroyImmediate(config);
            }
            _configs.Clear();
        }

        // Every shape stays one piece and leaves at least one cell empty, at every grid size our floors use
        [Test]
        public void EveryCutShape_IsOnePiece_AndLeavesCellsEmpty()
        {
            foreach (FloorShape shape in CutShapes)
            {
                for (int size = SmallestGrid; size <= LargestGrid; size++)
                {
                    for (int seed = 0; seed < SeedCount; seed++)
                    {
                        bool[,] mask = FloorShapeMask.Build(shape, size, new System.Random(seed));
                        string where = shape + " " + size + "x" + size + " seed " + seed;

                        Assert.IsTrue(FloorShapeMask.IsConnected(mask), "Split in two: " + where);
                        Assert.Less(CountTrue(mask), size * size, "No empty cells: " + where);
                    }
                }
            }
        }

        // Acceptance: over 50 seeds per shape, is every floor fully connected, with the start and hotspots on the floor?
        [Test]
        public void EveryShape_BuildsAConnectedFloor_Over50Seeds()
        {
            foreach (FloorShape shape in CutShapes)
            {
                FloorGenConfig config = CreateConfig(new FloorShape[] { shape });
                for (int seed = 0; seed < SeedCount; seed++)
                {
                    FloorLayoutGenerator layout = new FloorLayoutGenerator(config, seed);
                    FloorCell[,] cells = layout.Generate();
                    string where = shape + " seed " + seed;

                    Assert.AreEqual(shape, layout.Shape, "Wrong shape on " + where);
                    Assert.AreEqual(FloorLayoutGenerator.CountUsedCells(cells), CountReachable(cells, layout.StartCell),
                                    "Unreachable cells on " + where);
                    Assert.IsTrue(cells[layout.StartCell.x, layout.StartCell.y].IsUsed, "Start off the floor on " + where);
                    Assert.IsTrue(cells[layout.FirstHotspot.x, layout.FirstHotspot.y].IsUsed, "First hotspot off the floor on " + where);
                    Assert.IsTrue(cells[layout.SecondHotspot.x, layout.SecondHotspot.y].IsUsed, "Second hotspot off the floor on " + where);
                    Assert.GreaterOrEqual(FloorLayoutGenerator.ChebyshevDistance(layout.FirstHotspot, layout.SecondHotspot),
                                          config.MinHotspotDistance, "Hotspots too close on " + where);

                    foreach (FloorCell cell in cells)
                    {
                        if (!cell.IsUsed)
                        {
                            Assert.AreEqual(Direction.None, cell.Openings, "Door into empty cell " + cell.Coord + " on " + where);
                            Assert.AreEqual(Faction.Neutral, cell.Owner, "Territory in empty cell " + cell.Coord + " on " + where);
                        }
                    }
                }
            }
        }

        // Acceptance: do floors come out in visibly different shapes?
        [Test]
        public void FloorsRollEveryShapeInThePool()
        {
            FloorGenConfig config = CreateConfig(CutShapes);
            HashSet<FloorShape> seen = new HashSet<FloorShape>();

            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(config, seed);
                layout.Generate();
                seen.Add(layout.Shape);
            }

            Assert.AreEqual(CutShapes.Length, seen.Count, "Some shapes never came up in " + SeedCount + " seeds.");
        }

        // A default config with its shape pool set through SerializedObject, the same way as the trap chance test
        private FloorGenConfig CreateConfig(FloorShape[] shapes)
        {
            FloorGenConfig config = ScriptableObject.CreateInstance<FloorGenConfig>();
            SerializedObject serialized = new SerializedObject(config);
            SerializedProperty pool = serialized.FindProperty("_shapePool");
            pool.arraySize = shapes.Length;
            for (int i = 0; i < shapes.Length; i++)
            {
                pool.GetArrayElementAtIndex(i).intValue = (int)shapes[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();

            _configs.Add(config);
            return config;
        }

        private static int CountTrue(bool[,] mask)
        {
            int count = 0;
            foreach (bool used in mask)
            {
                if (used)
                {
                    count++;
                }
            }

            return count;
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

using System.Collections.Generic;
using DebtDungeon.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for multi-cell rooms in the layout (Trello: "Multi-cell rooms: 2x1, 2x2 and L-shaped").</summary>
    public class FloorRoomTests
    {
        private const int SeedCount = 50;

        private FloorGenConfig _config;

        [SetUp]
        public void SetUp()
        {
            // Every eligible cell tries to start a room, so the tests see as many rooms as possible
            _config = ScriptableObject.CreateInstance<FloorGenConfig>();
            SerializedObject serialized = new SerializedObject(_config);
            serialized.FindProperty("_multiCellRoomChance").floatValue = 1f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_config);
        }

        // Each room is its footprint turned and placed at its origin, on free Neutral or Minor cells of one owner
        [Test]
        public void Rooms_OnlyJoinMatchingNeutralOrMinorCells_Over50Seeds()
        {
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, seed);
                FloorCell[,] cells = layout.Generate();

                for (int i = 0; i < layout.Rooms.Count; i++)
                {
                    FloorRoom room = layout.Rooms[i];
                    string where = "room " + i + " (" + room.Footprint + ") on seed " + seed;
                    List<Vector2Int> expected = RoomFootprints.RotatedCells(room.Footprint, room.Rotation);
                    FloorCell first = cells[room.Cells[0].x, room.Cells[0].y];

                    Assert.AreEqual(expected.Count, room.Cells.Count, "Wrong cell count: " + where);
                    foreach (Vector2Int offset in expected)
                    {
                        Assert.IsTrue(room.Contains(room.Origin + offset), "Cell missing from its footprint: " + where);
                    }

                    foreach (Vector2Int coord in room.Cells)
                    {
                        FloorCell cell = cells[coord.x, coord.y];
                        Assert.IsTrue(cell.IsUsed, "Room on an empty cell: " + where);
                        Assert.IsFalse(cell.IsStart, "Room on the start: " + where);
                        Assert.AreEqual(i, cell.RoomIndex, "Cell points at the wrong room: " + where);
                        Assert.AreNotEqual(ChunkIntensity.Major, cell.Intensity, "Room on a Major cell: " + where);
                        Assert.AreEqual(first.Owner, cell.Owner, "Mixed owners: " + where);
                        Assert.AreEqual(first.Intensity, cell.Intensity, "Mixed intensities: " + where);
                    }
                }
            }
        }

        // A room's inside edges are open both ways, and the whole floor is still reachable from the start
        [Test]
        public void RoomInsides_AreOpen_AndFloorsStayConnected_Over50Seeds()
        {
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, seed);
                FloorCell[,] cells = layout.Generate();

                foreach (FloorRoom room in layout.Rooms)
                {
                    foreach (Vector2Int coord in room.Cells)
                    {
                        foreach (Direction direction in DirectionHelper.Cardinals)
                        {
                            Vector2Int neighbor = coord + DirectionHelper.ToOffset(direction);
                            if (room.Contains(neighbor))
                            {
                                Assert.IsTrue(cells[coord.x, coord.y].IsOpen(direction),
                                              "Closed inside edge at " + coord + " " + direction + " on seed " + seed);
                            }
                        }
                    }
                }

                Assert.AreEqual(FloorLayoutGenerator.CountUsedCells(cells), CountReachable(cells, layout.StartCell),
                                "Unreachable cells on seed " + seed);
            }
        }

        // Acceptance: do 2x1, 2x2 and L rooms all appear across generated floors?
        [Test]
        public void EveryRoomShape_Appears()
        {
            HashSet<RoomFootprint> seen = new HashSet<RoomFootprint>();
            for (int seed = 0; seed < SeedCount; seed++)
            {
                FloorLayoutGenerator layout = new FloorLayoutGenerator(_config, seed);
                layout.Generate();
                foreach (FloorRoom room in layout.Rooms)
                {
                    seen.Add(room.Footprint);
                }
            }

            Assert.IsTrue(seen.Contains(RoomFootprint.Wide), "No 2x1 room in " + SeedCount + " seeds.");
            Assert.IsTrue(seen.Contains(RoomFootprint.Square), "No 2x2 room in " + SeedCount + " seeds.");
            Assert.IsTrue(seen.Contains(RoomFootprint.Corner), "No L room in " + SeedCount + " seeds.");
        }

        // With the chance at 0 (every floor until Part 6), nothing changes from Alpha
        [Test]
        public void ChanceZero_PlacesNoRooms()
        {
            FloorGenConfig plain = ScriptableObject.CreateInstance<FloorGenConfig>();
            FloorLayoutGenerator layout = new FloorLayoutGenerator(plain, 12345);
            FloorCell[,] cells = layout.Generate();

            Assert.AreEqual(0, layout.Rooms.Count);
            foreach (FloorCell cell in cells)
            {
                Assert.IsFalse(cell.IsInRoom, cell.Coord + " is in a room.");
            }

            Object.DestroyImmediate(plain);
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

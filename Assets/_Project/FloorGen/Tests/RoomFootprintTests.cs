using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for multi-cell footprints and their rotation (Trello: "Multi-cell rooms").</summary>
    public class RoomFootprintTests
    {
        private static readonly RoomFootprint[] AllFootprints =
        {
            RoomFootprint.Single, RoomFootprint.Wide, RoomFootprint.Square, RoomFootprint.Corner
        };

        // Four quarter turns bring every tile back where it started
        [Test]
        public void FourQuarterTurns_ReturnEveryTileToItsStart()
        {
            foreach (RoomFootprint footprint in AllFootprints)
            {
                Vector2Int box = RoomFootprints.SizeInTiles(footprint);
                for (int x = 0; x < box.x; x++)
                {
                    for (int y = 0; y < box.y; y++)
                    {
                        Vector2Int point = new Vector2Int(x, y);
                        Vector2Int turned = point;
                        Vector2Int turnedBox = box;
                        for (int step = 0; step < RoomFootprints.RotationCount; step++)
                        {
                            turned = RoomFootprints.Rotate(turned, turnedBox, 1);
                            turnedBox = RoomFootprints.RotatedSize(turnedBox, 1);
                        }

                        Assert.AreEqual(point, turned, footprint + " tile " + point + " didn't come back.");
                    }
                }
            }
        }

        // A turned footprint keeps its cell count and stays inside its turned box, with no cell repeated
        [Test]
        public void RotatedCells_StayInsideTheTurnedBox()
        {
            foreach (RoomFootprint footprint in AllFootprints)
            {
                for (int rotation = 0; rotation < RoomFootprints.RotationCount; rotation++)
                {
                    List<Vector2Int> cells = RoomFootprints.RotatedCells(footprint, rotation);
                    Vector2Int box = RoomFootprints.RotatedSize(RoomFootprints.SizeInCells(footprint), rotation);
                    HashSet<Vector2Int> unique = new HashSet<Vector2Int>(cells);
                    string where = footprint + " rotation " + rotation;

                    Assert.AreEqual(RoomFootprints.Cells(footprint).Count, cells.Count, "Lost a cell: " + where);
                    Assert.AreEqual(cells.Count, unique.Count, "Repeated cell: " + where);
                    foreach (Vector2Int cell in cells)
                    {
                        Assert.IsTrue(cell.x >= 0 && cell.y >= 0 && cell.x < box.x && cell.y < box.y, "Outside the box: " + where);
                    }
                }
            }
        }

        // The L covers all four corners of its box across the four turns, so one prefab gives every orientation
        [Test]
        public void Corner_HasFourDifferentOrientations()
        {
            HashSet<Vector2Int> missingQuarters = new HashSet<Vector2Int>();
            for (int rotation = 0; rotation < RoomFootprints.RotationCount; rotation++)
            {
                HashSet<Vector2Int> cells = new HashSet<Vector2Int>(RoomFootprints.RotatedCells(RoomFootprint.Corner, rotation));
                for (int x = 0; x < 2; x++)
                {
                    for (int y = 0; y < 2; y++)
                    {
                        Vector2Int quarter = new Vector2Int(x, y);
                        if (!cells.Contains(quarter))
                        {
                            missingQuarters.Add(quarter);
                        }
                    }
                }
            }

            Assert.AreEqual(4, missingQuarters.Count, "The L's empty quarter should land in a different corner each turn.");
        }

        // Turning a tile and then finding its cell gives the same answer as finding its cell and then turning that
        [Test]
        public void TileAndCellRotation_Agree()
        {
            foreach (RoomFootprint footprint in AllFootprints)
            {
                Vector2Int tileBox = RoomFootprints.SizeInTiles(footprint);
                Vector2Int cellBox = RoomFootprints.SizeInCells(footprint);
                for (int rotation = 0; rotation < RoomFootprints.RotationCount; rotation++)
                {
                    for (int x = 0; x < tileBox.x; x++)
                    {
                        for (int y = 0; y < tileBox.y; y++)
                        {
                            Vector2Int tile = new Vector2Int(x, y);
                            Vector2Int turnedTile = RoomFootprints.Rotate(tile, tileBox, rotation);
                            Vector2Int cellOfTurned = new Vector2Int(turnedTile.x / ChunkRules.Size, turnedTile.y / ChunkRules.Size);
                            Vector2Int turnedCell = RoomFootprints.Rotate(new Vector2Int(x / ChunkRules.Size, y / ChunkRules.Size), cellBox, rotation);

                            Assert.AreEqual(turnedCell, cellOfTurned, footprint + " rotation " + rotation + " tile " + tile);
                        }
                    }
                }
            }
        }
    }
}

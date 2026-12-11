using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for multi-cell chunk rules and the shell painter (Trello: "Multi-cell rooms").</summary>
    public class MultiCellChunkTests
    {
        private static readonly RoomFootprint[] MultiCell = { RoomFootprint.Wide, RoomFootprint.Square, RoomFootprint.Corner };

        private readonly List<Object> _created = new List<Object>();
        private Tile _floorTile;
        private Tile _wallTile;

        [SetUp]
        public void SetUp()
        {
            _floorTile = ScriptableObject.CreateInstance<Tile>();
            _wallTile = ScriptableObject.CreateInstance<Tile>();
            _created.Add(_floorTile);
            _created.Add(_wallTile);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
            {
                Object.DestroyImmediate(created);
            }
            _created.Clear();
        }

        // The new footprint border is the old outer ring for a single chunk, so Alpha rules didn't change
        [Test]
        public void SingleFootprintBorder_IsTheOuterRing()
        {
            for (int x = 0; x < ChunkRules.Size; x++)
            {
                for (int y = 0; y < ChunkRules.Size; y++)
                {
                    Vector2Int tile = new Vector2Int(x, y);
                    Assert.AreEqual(ChunkRules.IsBorder(tile), ChunkRules.IsFootprintBorder(tile, RoomFootprint.Single), tile.ToString());
                }
            }
        }

        // Two door tiles per outer cell edge: single 4 edges, wide 6, square 8, L 8
        [Test]
        public void FootprintDoorTiles_HaveTwoPerOuterEdge()
        {
            Assert.AreEqual(8, ChunkRules.FootprintDoorTiles(RoomFootprint.Single).Count);
            Assert.AreEqual(12, ChunkRules.FootprintDoorTiles(RoomFootprint.Wide).Count);
            Assert.AreEqual(16, ChunkRules.FootprintDoorTiles(RoomFootprint.Square).Count);
            Assert.AreEqual(16, ChunkRules.FootprintDoorTiles(RoomFootprint.Corner).Count);
        }

        // The painter's shell is valid as-is for every multi-cell footprint
        [Test]
        public void PaintedShell_PassesValidation()
        {
            foreach (RoomFootprint footprint in MultiCell)
            {
                ChunkDefinition chunk = CreatePaintedChunk(footprint);
                List<string> problems = chunk.Validate();
                Assert.IsEmpty(problems, footprint + ": " + string.Join(" | ", problems));
            }
        }

        // Knocking a hole in the outer wall is caught
        [Test]
        public void GapInTheOuterWall_IsReported()
        {
            ChunkDefinition chunk = CreatePaintedChunk(RoomFootprint.Wide);
            chunk.Layout.Walls.SetTile(new Vector3Int(3, 0, 0), null);

            Assert.IsTrue(HasProblem(chunk, "Gap in the outer wall"), string.Join(" | ", chunk.Validate()));
        }

        // Painting in the L's empty quarter is caught
        [Test]
        public void PaintInTheCornersEmptyQuarter_IsReported()
        {
            ChunkDefinition chunk = CreatePaintedChunk(RoomFootprint.Corner);
            chunk.Layout.Floor.SetTile(new Vector3Int(24, 24, 0), _floorTile);

            Assert.IsTrue(HasProblem(chunk, "outside the footprint"), string.Join(" | ", chunk.Validate()));
        }

        // A Major multi-cell chunk is refused (Majors keep their own chunk)
        [Test]
        public void MajorMultiCellChunk_IsReported()
        {
            ChunkDefinition chunk = CreatePaintedChunk(RoomFootprint.Square);
            SerializedObject chunkSo = new SerializedObject(chunk);
            chunkSo.FindProperty("_owner").intValue = (int)DebtDungeon.Core.Faction.Goblin;
            chunkSo.FindProperty("_intensity").intValue = (int)DebtDungeon.Core.ChunkIntensity.Major;
            chunkSo.ApplyModifiedPropertiesWithoutUndo();

            Assert.IsTrue(HasProblem(chunk, "Neutral or Minor rooms"), string.Join(" | ", chunk.Validate()));
        }

        private static bool HasProblem(ChunkDefinition chunk, string fragment)
        {
            foreach (string problem in chunk.Validate())
            {
                if (problem.Contains(fragment))
                {
                    return true;
                }
            }

            return false;
        }

        private ChunkDefinition CreatePaintedChunk(RoomFootprint footprint)
        {
            GameObject chunkObject = new GameObject("Test " + footprint + " Chunk", typeof(Grid));
            _created.Add(chunkObject);
            Tilemap floor = CreateTilemap(chunkObject.transform, "Floor");
            Tilemap walls = CreateTilemap(chunkObject.transform, "Walls");
            ChunkShellPainter.Paint(floor, walls, footprint, _floorTile, _wallTile);

            ChunkLayout layout = chunkObject.AddComponent<ChunkLayout>();
            SerializedObject layoutSo = new SerializedObject(layout);
            layoutSo.FindProperty("_floor").objectReferenceValue = floor;
            layoutSo.FindProperty("_walls").objectReferenceValue = walls;
            layoutSo.ApplyModifiedPropertiesWithoutUndo();

            ChunkDefinition chunk = ScriptableObject.CreateInstance<ChunkDefinition>();
            _created.Add(chunk);
            SerializedObject chunkSo = new SerializedObject(chunk);
            chunkSo.FindProperty("_footprint").intValue = (int)footprint;
            chunkSo.FindProperty("_layout").objectReferenceValue = layout;
            chunkSo.ApplyModifiedPropertiesWithoutUndo();
            return chunk;
        }

        private static Tilemap CreateTilemap(Transform parent, string name)
        {
            GameObject tilemapObject = new GameObject(name, typeof(Tilemap));
            tilemapObject.transform.SetParent(parent, false);
            return tilemapObject.GetComponent<Tilemap>();
        }
    }
}

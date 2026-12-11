using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for stamping turned multi-cell chunks (Trello: "Multi-cell rooms").</summary>
    public class RoomStampTests
    {
        // Lopsided on purpose, so every turn puts it somewhere different
        private static readonly Vector2Int PaintedTile = new Vector2Int(3, 2);
        private static readonly Vector2Int RoomOrigin = new Vector2Int(1, 1);

        private readonly List<Object> _created = new List<Object>();
        private Tilemap _floor;
        private Tilemap _walls;
        private Tile _tile;
        private Tile _plug;

        [SetUp]
        public void SetUp()
        {
            GameObject grid = new GameObject("Test Floor", typeof(Grid));
            _created.Add(grid);
            _floor = CreateTilemap(grid.transform, "Floor");
            _walls = CreateTilemap(grid.transform, "Walls");
            _tile = ScriptableObject.CreateInstance<Tile>();
            _plug = ScriptableObject.CreateInstance<Tile>();
            _created.Add(_tile);
            _created.Add(_plug);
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

        // Each turn puts the painted tile exactly where RoomFootprints.Rotate says, inside the room's cells
        [Test]
        public void TurnedRoom_PutsEachTileWhereRotateSays()
        {
            ChunkDefinition chunk = CreateWideChunk();
            Vector2Int box = RoomFootprints.SizeInTiles(RoomFootprint.Wide);

            for (int rotation = 0; rotation < RoomFootprints.RotationCount; rotation++)
            {
                _floor.ClearAllTiles();
                _walls.ClearAllTiles();
                FloorRoom room = CreateRoom(rotation, chunk);
                FloorCell[,] cells = CreateCells();

                new FloorStamper(_floor, _walls, _plug).StampRooms(new List<FloorRoom> { room }, cells);

                Vector2Int turned = RoomFootprints.Rotate(PaintedTile, box, rotation);
                Vector3Int expected = FloorStamper.ChunkOrigin(RoomOrigin) + new Vector3Int(turned.x, turned.y, 0);
                Assert.AreEqual(_tile, _floor.GetTile(expected), "Painted tile in the wrong place at rotation " + rotation);
                Assert.AreEqual(1, _floor.GetUsedTilesCount(), "Extra floor tiles at rotation " + rotation);

                Vector2Int cellOfTile = new Vector2Int(expected.x / ChunkRules.Size, expected.y / ChunkRules.Size);
                Assert.IsTrue(room.Contains(cellOfTile), "Tile landed outside the room at rotation " + rotation);
            }
        }

        // Outer doors are plugged unless the cell opens that way; the edge between the room's own cells never is
        [Test]
        public void RoomDoors_ArePluggedUnlessTheCellOpensThatWay()
        {
            FloorRoom room = CreateRoom(0, CreateWideChunk()); // cells (1,1) and (2,1)
            FloorCell[,] cells = CreateCells();
            cells[1, 1].Openings = Direction.North | Direction.East; // north leads out; east is the inside edge
            cells[2, 1].Openings = Direction.West;

            new FloorStamper(_floor, _walls, _plug).StampRooms(new List<FloorRoom> { room }, cells);

            Assert.IsNull(DoorWall(new Vector2Int(1, 1), Direction.North), "Open north door was plugged.");
            Assert.IsNull(DoorWall(new Vector2Int(1, 1), Direction.East), "Inside edge was plugged.");
            Assert.AreEqual(_plug, DoorWall(new Vector2Int(1, 1), Direction.West), "Unused west door left open.");
            Assert.AreEqual(_plug, DoorWall(new Vector2Int(2, 1), Direction.North), "Unused north door left open.");
            Assert.AreEqual(_plug, DoorWall(new Vector2Int(2, 1), Direction.East), "Unused east door left open.");
        }

        private TileBase DoorWall(Vector2Int cell, Direction edge)
        {
            Vector2Int tile = ChunkRules.DoorTile(edge, 0);
            return _walls.GetTile(FloorStamper.ChunkOrigin(cell) + new Vector3Int(tile.x, tile.y, 0));
        }

        // A Wide chunk with one floor tile, built in code the way a prefab would hold it
        private ChunkDefinition CreateWideChunk()
        {
            GameObject chunkObject = new GameObject("Test Wide Chunk", typeof(Grid));
            _created.Add(chunkObject);
            Tilemap floor = CreateTilemap(chunkObject.transform, "Floor");
            Tilemap walls = CreateTilemap(chunkObject.transform, "Walls");
            floor.SetTile(new Vector3Int(PaintedTile.x, PaintedTile.y, 0), _tile);

            ChunkLayout layout = chunkObject.AddComponent<ChunkLayout>();
            SerializedObject layoutSo = new SerializedObject(layout);
            layoutSo.FindProperty("_floor").objectReferenceValue = floor;
            layoutSo.FindProperty("_walls").objectReferenceValue = walls;
            layoutSo.ApplyModifiedPropertiesWithoutUndo();

            ChunkDefinition chunk = ScriptableObject.CreateInstance<ChunkDefinition>();
            _created.Add(chunk);
            SerializedObject chunkSo = new SerializedObject(chunk);
            chunkSo.FindProperty("_footprint").intValue = (int)RoomFootprint.Wide;
            chunkSo.FindProperty("_layout").objectReferenceValue = layout;
            chunkSo.ApplyModifiedPropertiesWithoutUndo();
            return chunk;
        }

        private static FloorRoom CreateRoom(int rotation, ChunkDefinition chunk)
        {
            List<Vector2Int> cells = new List<Vector2Int>();
            foreach (Vector2Int offset in RoomFootprints.RotatedCells(RoomFootprint.Wide, rotation))
            {
                cells.Add(RoomOrigin + offset);
            }

            FloorRoom room = new FloorRoom(RoomFootprint.Wide, rotation, RoomOrigin, cells);
            room.Chunk = chunk;
            return room;
        }

        private static FloorCell[,] CreateCells()
        {
            const int GridSize = 4;
            FloorCell[,] cells = new FloorCell[GridSize, GridSize];
            for (int x = 0; x < GridSize; x++)
            {
                for (int y = 0; y < GridSize; y++)
                {
                    cells[x, y] = new FloorCell(new Vector2Int(x, y));
                }
            }

            return cells;
        }

        private static Tilemap CreateTilemap(Transform parent, string name)
        {
            GameObject tilemapObject = new GameObject(name, typeof(Tilemap));
            tilemapObject.transform.SetParent(parent, false);
            return tilemapObject.GetComponent<Tilemap>();
        }
    }
}

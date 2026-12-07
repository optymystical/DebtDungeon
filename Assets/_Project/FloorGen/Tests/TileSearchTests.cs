using NUnit.Framework;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen.Tests
{
    /// <summary>Edit Mode tests for finding open tiles (Trello: "Spawn points only on walkable ground").</summary>
    public class TileSearchTests
    {
        private const int AreaSize = 5;
        private const int MaxSteps = 3;

        private GameObject _gridObject;
        private Tilemap _floor;
        private Tilemap _walls;
        private Tile _tile;
        private BoundsInt _area;

        [SetUp]
        public void SetUp()
        {
            _gridObject = new GameObject("TestGrid");
            _gridObject.AddComponent<Grid>();
            _floor = CreateTilemap("Floor");
            _walls = CreateTilemap("Walls");
            _tile = ScriptableObject.CreateInstance<Tile>();
            _area = new BoundsInt(0, 0, 0, AreaSize, AreaSize, 1);

            foreach (Vector3Int position in _area.allPositionsWithin)
            {
                _floor.SetTile(position, _tile);
            }
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_gridObject);
            Object.DestroyImmediate(_tile);
        }

        [Test]
        public void OpenStart_StaysWhereItIs()
        {
            Vector3Int start = new Vector3Int(2, 2, 0);
            Vector3Int found;

            Assert.IsTrue(TileSearch.TryFindNearestWalkable(_floor, _walls, start, _area, MaxSteps, out found));
            Assert.AreEqual(start, found);
        }

        // Walled in on three sides: the only tile one step away is below it
        [Test]
        public void WalledStart_MovesToTheNearestOpenTile()
        {
            Vector3Int start = new Vector3Int(2, 2, 0);
            _walls.SetTile(start, _tile);
            _walls.SetTile(new Vector3Int(1, 2, 0), _tile);
            _walls.SetTile(new Vector3Int(3, 2, 0), _tile);
            _walls.SetTile(new Vector3Int(2, 3, 0), _tile);
            Vector3Int found;

            Assert.IsTrue(TileSearch.TryFindNearestWalkable(_floor, _walls, start, _area, MaxSteps, out found));
            Assert.AreEqual(new Vector3Int(2, 1, 0), found);
        }

        [Test]
        public void NoOpenTileInTheArea_ReturnsFalse()
        {
            foreach (Vector3Int position in _area.allPositionsWithin)
            {
                _walls.SetTile(position, _tile);
            }

            Vector3Int found;
            Assert.IsFalse(TileSearch.TryFindNearestWalkable(_floor, _walls, new Vector3Int(2, 2, 0), _area, MaxSteps, out found));
        }

        // The tiles outside a 3x3 area are open, but the search must not use them
        [Test]
        public void Search_NeverLeavesItsArea()
        {
            BoundsInt smallArea = new BoundsInt(0, 0, 0, 3, 3, 1);
            foreach (Vector3Int position in smallArea.allPositionsWithin)
            {
                _walls.SetTile(position, _tile);
            }

            Vector3Int found;
            Assert.IsFalse(TileSearch.TryFindNearestWalkable(_floor, _walls, new Vector3Int(1, 1, 0), smallArea, MaxSteps, out found));
        }

        private Tilemap CreateTilemap(string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(_gridObject.transform);
            return child.AddComponent<Tilemap>();
        }
    }
}

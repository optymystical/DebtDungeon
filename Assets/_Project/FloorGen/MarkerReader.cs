using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Reads the markers painted in each placed chunk and turns them into spawn points and water tiles.
    /// Markers are never stamped, so they stay invisible in game.
    /// </summary>
    public class MarkerReader
    {
        private const int MaxRelocateSteps = 3;
        private readonly ChunkLibrary _library;
        private readonly FloorGenConfig _config;

        public MarkerReader(ChunkLibrary library, FloorGenConfig config)
        {
            _library = library;
            _config = config;
        }

        /// <summary>Reads every placed chunk's markers. The same seed always gives the same spawn points.</summary>
        /// <summary>Reads every placed chunk's markers. The same seed always gives the same spawn points.</summary>
        public FloorMarkers Read(FloorCell[,] cells, ChunkDefinition[,] chunks, Tilemap floor, Tilemap walls, int seed)
        {
            return Read(cells, chunks, null, floor, walls, seed);
        }

        /// <summary>Same as above, plus each room's multi-cell chunk (Beta), read through the same turn the stamper used.</summary>
        public FloorMarkers Read(FloorCell[,] cells, ChunkDefinition[,] chunks, IReadOnlyList<FloorRoom> rooms,
                                 Tilemap floor, Tilemap walls, int seed)
        {
            System.Random random = new System.Random(seed);
            FloorMarkers result = new FloorMarkers();

            foreach (FloorCell cell in cells)
            {
                ChunkDefinition chunk = chunks[cell.Coord.x, cell.Coord.y];
                if (chunk == null || chunk.Layout == null || chunk.Layout.Markers == null)
                {
                    continue;
                }

                Vector3Int origin = FloorStamper.ChunkOrigin(cell.Coord);
                BoundsInt chunkArea = new BoundsInt(origin, ChunkRules.LocalBounds.size);
                TileBase[] tiles = chunk.Layout.Markers.GetTilesBlock(ChunkRules.LocalBounds);
                for (int i = 0; i < tiles.Length; i++)
                {
                    Vector3Int tile = origin + new Vector3Int(i % ChunkRules.Size, i / ChunkRules.Size, 0);
                    ReadMarker(result, tiles[i], tile, chunkArea, cell, floor, walls, random);
                }
            }

            if (rooms == null)
            {
                return result;
            }

            foreach (FloorRoom room in rooms)
            {
                if (room.Chunk == null || room.Chunk.Layout == null || room.Chunk.Layout.Markers == null)
                {
                    continue;
                }

                BoundsInt bounds = room.Chunk.TileBounds;
                Vector2Int box = new Vector2Int(bounds.size.x, bounds.size.y);
                Vector2Int turnedBox = RoomFootprints.RotatedSize(box, room.Rotation);
                Vector3Int origin = FloorStamper.ChunkOrigin(room.Origin);
                BoundsInt roomArea = new BoundsInt(origin, new Vector3Int(turnedBox.x, turnedBox.y, 1));
                FloorCell owner = cells[room.Cells[0].x, room.Cells[0].y]; // every cell in a room has the same owner

                TileBase[] tiles = room.Chunk.Layout.Markers.GetTilesBlock(bounds);
                for (int i = 0; i < tiles.Length; i++)
                {
                    Vector2Int turned = RoomFootprints.Rotate(new Vector2Int(i % box.x, i / box.x), box, room.Rotation);
                    Vector3Int tile = origin + new Vector3Int(turned.x, turned.y, 0);
                    ReadMarker(result, tiles[i], tile, roomArea, owner, floor, walls, random);
                }
            }

            return result;
        }

        // Turns one marker tile into a spawn point, trap or water tile.
        // Checked on the stamped tiles, because a door plug can wall in a marker after authoring;
        // the search stays inside this chunk's area so the spawn point keeps the chunk's faction.
        private void ReadMarker(FloorMarkers result, TileBase markerTile, Vector3Int tile, BoundsInt area, FloorCell cell,
                                Tilemap floor, Tilemap walls, System.Random random)
        {
            MarkerKind kind;
            if (!_library.TryGetMarkerKind(markerTile, out kind))
            {
                return;
            }

            Vector3Int placed;
            if (!TileSearch.TryFindNearestWalkable(floor, walls, tile, area, MaxRelocateSteps, out placed))
            {
                Debug.LogWarning(kind + " marker at " + tile + " has no walkable tile nearby, so it was skipped.");
                return;
            }

            if (placed != tile)
            {
                Debug.LogWarning(kind + " marker at " + tile + " was inside a wall and moved to " + placed + ".");
            }

            AddMarker(result, kind, placed, cell, floor.GetCellCenterWorld(placed), random);
        }

        private void AddMarker(FloorMarkers result, MarkerKind kind, Vector3Int tile, FloorCell cell, Vector3 position, System.Random random)
        {
            switch (kind)
            {
                case MarkerKind.Spawner:
                    result.SpawnPoints.Add(new SpawnPoint(position, cell.Owner, SpawnPointType.Spawner));
                    break;
                case MarkerKind.Enemy:
                    // README: single enemies are rolled at generation, so the same marker isn't always occupied
                    if (random.NextDouble() < _config.SingleEnemyChance)
                    {
                        result.SpawnPoints.Add(new SpawnPoint(position, cell.Owner, SpawnPointType.SingleEnemy));
                    }
                    break;
                case MarkerKind.Chest:
                    result.SpawnPoints.Add(new SpawnPoint(position, Faction.Neutral, SpawnPointType.Chest));
                    break;
                case MarkerKind.Station:
                    result.SpawnPoints.Add(new SpawnPoint(position, Faction.Neutral, SpawnPointType.Station));
                    break;
                case MarkerKind.Water:
                    result.WaterTiles.Add(new Vector2Int(tile.x, tile.y));
                    break;
                case MarkerKind.Sign:
                    result.SignPositions.Add(position);
                    break;
                case MarkerKind.SpikeTrap:
                    if (random.NextDouble() < _config.TrapChance)
                    {
                        result.SpikeTraps.Add(position);
                    }
                    break;
                case MarkerKind.WebTrap:
                    if (random.NextDouble() < _config.TrapChance)
                    {
                        result.WebTraps.Add(position);
                    }
                    break;
            }
        }
    }
}

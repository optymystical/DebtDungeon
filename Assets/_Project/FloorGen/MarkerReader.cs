using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.Tilemaps;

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
        public FloorMarkers Read(FloorCell[,] cells, ChunkDefinition[,] chunks, Tilemap floor, Tilemap walls, int seed)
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
                TileBase[] tiles = chunk.Layout.Markers.GetTilesBlock(ChunkRules.LocalBounds);
                for (int i = 0; i < tiles.Length; i++)
                {
                    MarkerKind kind;
                    if (!_library.TryGetMarkerKind(tiles[i], out kind))
                    {
                        continue;
                    }

                    Vector3Int tile = origin + new Vector3Int(i % ChunkRules.Size, i / ChunkRules.Size, 0);

                    // Checked on the stamped tiles, because a door plug can wall in a marker after authoring.
                    // Stay inside this chunk so the spawn point keeps the chunk's faction.
                    BoundsInt chunkArea = new BoundsInt(origin, ChunkRules.LocalBounds.size);
                    Vector3Int placed;
                    if (!TileSearch.TryFindNearestWalkable(floor, walls, tile, chunkArea, MaxRelocateSteps, out placed))
                    {
                        Debug.LogWarning(kind + " marker at " + tile + " has no walkable tile nearby, so it was skipped.");
                        continue;
                    }

                    if (placed != tile)
                    {
                        Debug.LogWarning(kind + " marker at " + tile + " was inside a wall and moved to " + placed + ".");
                    }

                    AddMarker(result, kind, placed, cell, floor.GetCellCenterWorld(placed), random);
                }
            }

            return result;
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

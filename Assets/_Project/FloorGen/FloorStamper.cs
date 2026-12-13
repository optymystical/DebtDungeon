using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Copies each cell's chosen chunk onto the floor and wall tilemaps, then plugs the door slots the cell doesn't use.
    /// </summary>
    public class FloorStamper
    {
        private static readonly BoundsInt ChunkBounds = new BoundsInt(0, 0, 0, ChunkRules.Size, ChunkRules.Size, 1);

        private readonly Tilemap _floor;
        private readonly Tilemap _walls;
        private readonly TileBase _plugTile;

        public FloorStamper(Tilemap floor, Tilemap walls, TileBase plugTile)
        {
            _floor = floor;
            _walls = walls;
            _plugTile = plugTile;
        }

        /// <summary>Clears both tilemaps and stamps every cell. chunks[x, y] is the chunk chosen for cells[x, y].</summary>
        public void Stamp(FloorCell[,] cells, ChunkDefinition[,] chunks)
        {
            _floor.ClearAllTiles();
            _walls.ClearAllTiles();

            foreach (FloorCell cell in cells)
            {
                ChunkDefinition chunk = chunks[cell.Coord.x, cell.Coord.y];
                if (chunk == null)
                {
                    continue;
                }

                Vector3Int origin = ChunkOrigin(cell.Coord);
                CopyTiles(chunk.Layout.Floor, _floor, origin);
                CopyTiles(chunk.Layout.Walls, _walls, origin);
                PlugUnusedDoors(chunk.Openings & ~cell.Openings, origin);
            }
        }

        /// <summary>
        /// Stamps each room's multi-cell chunk (Beta), turned to the room's rotation, then plugs the outer doors the
        /// floor doesn't use. Call after Stamp, which clears the tilemaps first.
        /// </summary>
        public void StampRooms(IReadOnlyList<FloorRoom> rooms, FloorCell[,] cells)
        {
            foreach (FloorRoom room in rooms)
            {
                if (room.Chunk == null || room.Chunk.Layout == null)
                {
                    continue;
                }

                Vector3Int origin = ChunkOrigin(room.Origin);
                BoundsInt bounds = room.Chunk.TileBounds;
                CopyTilesTurned(room.Chunk.Layout.Floor, _floor, bounds, room.Rotation, origin);
                CopyTilesTurned(room.Chunk.Layout.Walls, _walls, bounds, room.Rotation, origin);
                PlugRoomDoors(room, cells);
            }
        }

        // Tile by tile, because a turned block can't be written in one call. Empty tiles are skipped,
        // so the L's empty quarter never erases the neighboring chunk stamped there.
        private static void CopyTilesTurned(Tilemap source, Tilemap target, BoundsInt bounds, int rotation, Vector3Int origin)
        {
            Vector2Int box = new Vector2Int(bounds.size.x, bounds.size.y);
            TileBase[] tiles = source.GetTilesBlock(bounds);
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null)
                {
                    continue;
                }

                // GetTilesBlock fills a row at a time: x first, then y
                Vector2Int local = new Vector2Int(i % box.x, i / box.x);
                Vector2Int turned = RoomFootprints.Rotate(local, box, rotation);
                target.SetTile(origin + new Vector3Int(turned.x, turned.y, 0), tiles[i]);
            }
        }

        // Each room cell's door slots sit in the same place as a single chunk's (tiles 7-8, the middle of the edge),
        // so a turn never moves them. Plug every outer door that doesn't lead to a connected neighbor.
        private void PlugRoomDoors(FloorRoom room, FloorCell[,] cells)
        {
            foreach (Vector2Int coord in room.Cells)
            {
                FloorCell cell = cells[coord.x, coord.y];
                Vector3Int origin = ChunkOrigin(coord);
                foreach (Direction edge in DirectionHelper.Cardinals)
                {
                    if (room.Contains(coord + DirectionHelper.ToOffset(edge)) || cell.IsOpen(edge))
                    {
                        continue;
                    }

                    for (int i = 0; i < ChunkRules.DoorWidth; i++)
                    {
                        Vector2Int tile = ChunkRules.DoorTile(edge, i);
                        _walls.SetTile(origin + new Vector3Int(tile.x, tile.y, 0), _plugTile);
                    }
                }
            }
        }

        /// <summary>Swaps the floor tile under each water marker for the water tile. Water stays walkable, just slower.</summary>
        public void PaintWater(IEnumerable<Vector2Int> waterTiles, TileBase waterTile)
        {
            foreach (Vector2Int tile in waterTiles)
            {
                _floor.SetTile(new Vector3Int(tile.x, tile.y, 0), waterTile);
            }
        }

        /// <summary>Tile position of a cell's bottom-left corner on the floor tilemaps.</summary>
        public static Vector3Int ChunkOrigin(Vector2Int cell)
        {
            return new Vector3Int(cell.x * ChunkRules.Size, cell.y * ChunkRules.Size, 0);
        }

        // Reads the whole 16x16 block in one call and writes it in one call, instead of 256 GetTile/SetTile pairs
        private static void CopyTiles(Tilemap source, Tilemap target, Vector3Int origin)
        {
            TileBase[] tiles = source.GetTilesBlock(ChunkBounds);
            target.SetTilesBlock(new BoundsInt(origin, ChunkBounds.size), tiles);
        }

        private void PlugUnusedDoors(Direction plugs, Vector3Int origin)
        {
            foreach (Direction edge in DirectionHelper.Cardinals)
            {
                if (!DirectionHelper.Contains(plugs, edge))
                {
                    continue;
                }

                for (int i = 0; i < ChunkRules.DoorWidth; i++)
                {
                    Vector2Int tile = ChunkRules.DoorTile(edge, i);
                    _walls.SetTile(origin + new Vector3Int(tile.x, tile.y, 0), _plugTile);
                }
            }
        }
    }
}

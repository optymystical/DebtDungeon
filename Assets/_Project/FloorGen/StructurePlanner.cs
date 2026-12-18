using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Beta: turns a floor's raw spawn points into one main structure per faction plus side structures
    /// (Core v1.18: Spawner = main structure such as a barracks, pit or crypt; SideStructure = hut, egg sack or graveyard).
    /// Main: each faction keeps the Spawner point nearest its hotspot; its other Spawner points become side structures.
    /// Minor territory: each Minor cell (or multi-cell room) rolls SideStructureChance to turn one of its enemy points
    /// into a side structure, picking the one with the most open floor around it so a larger structure fits.
    /// </summary>
    public static class StructurePlanner
    {
        // Open floor is counted in a square this many tiles out from the point (5x5)
        private const int ClearanceReach = 2;

        // Own random sequence, so planning never changes the rolls that placed the points
        private const int StructureSalt = 0x3C6EF372;

        // Structures closer than this many tiles crowd each other: sprites and health bars overlap
        public const int MinStructureSpacing = 6;

        // A structure won't sit on, or right beside, a water tile
        private const int WaterReach = 1;

        public static void Plan(List<SpawnPoint> points, FloorCell[,] cells, IReadOnlyList<Faction> factions,
    IReadOnlyList<Vector2Int> hotspots, Tilemap floor, Tilemap walls, HashSet<Vector2Int> waterTiles,
    float sideStructureChance, int seed)
        {
            KeepOneMainPerFaction(points, factions, hotspots, floor);
            SpaceOutSideStructures(points, floor, waterTiles);
            AddMinorSideStructures(points, cells, floor, walls, waterTiles, sideStructureChance, seed);
        }

        private static void KeepOneMainPerFaction(List<SpawnPoint> points, IReadOnlyList<Faction> factions,
            IReadOnlyList<Vector2Int> hotspots, Tilemap floor)
        {
            for (int f = 0; f < factions.Count; f++)
            {
                // The hotspot is the heart of the faction's territory, so its main structure goes nearest to it
                Vector3 hotspotCenter = CellCenterWorld(hotspots[f], floor);
                int mainIndex = -1;
                float bestDistance = float.MaxValue;
                for (int i = 0; i < points.Count; i++)
                {
                    if (points[i].Type != SpawnPointType.Spawner || points[i].Faction != factions[f])
                    {
                        continue;
                    }

                    float distance = Vector3.Distance(points[i].Position, hotspotCenter);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        mainIndex = i;
                    }
                }

                for (int i = 0; i < points.Count; i++)
                {
                    if (i != mainIndex && points[i].Type == SpawnPointType.Spawner && points[i].Faction == factions[f])
                    {
                        // SpawnPoint is a readonly struct, so swap in a new one with the new type
                        points[i] = new SpawnPoint(points[i].Position, points[i].Faction, SpawnPointType.SideStructure);
                    }
                }
            }
        }

        // A faction's leftover Spawner points become side structures and can sit right next to each other,
        // so each one keeps its spot only if it's clear; otherwise it goes back to being a normal enemy
        private static void SpaceOutSideStructures(List<SpawnPoint> points, Tilemap floor, HashSet<Vector2Int> water)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].Type != SpawnPointType.SideStructure)
                {
                    continue;
                }

                // Demote first so the point doesn't count against itself
                points[i] = new SpawnPoint(points[i].Position, points[i].Faction, SpawnPointType.SingleEnemy);
                if (IsClearForStructure(points[i].Position, points, floor, water))
                {
                    points[i] = new SpawnPoint(points[i].Position, points[i].Faction, SpawnPointType.SideStructure);
                }
            }
        }

        private static void AddMinorSideStructures(List<SpawnPoint> points, FloorCell[,] cells, Tilemap floor, Tilemap walls,
                            HashSet<Vector2Int> water, float chance, int seed)
        {
            if (chance <= 0f)
            {
                return;
            }

            System.Random random = new System.Random(unchecked(seed + StructureSalt));
            HashSet<int> roomsWithStructure = new HashSet<int>(); // one side structure per multi-cell room

            foreach (FloorCell cell in cells)
            {
                if (!cell.IsUsed || cell.Intensity != ChunkIntensity.Minor)
                {
                    continue;
                }

                if (random.NextDouble() >= chance || (cell.IsInRoom && roomsWithStructure.Contains(cell.RoomIndex)))
                {
                    continue;
                }

                int best = -1;
                int bestClearance = -1;
                for (int i = 0; i < points.Count; i++)
                {
                    if (points[i].Type != SpawnPointType.SingleEnemy || ChunkCellOf(points[i].Position, floor) != cell.Coord)
                    {
                        continue;
                    }

                    int clearance = OpenTilesAround(floor.WorldToCell(points[i].Position), floor, walls);
                    if (clearance > bestClearance)
                    {
                        bestClearance = clearance;
                        best = i;
                    }

                    if (!IsClearForStructure(points[i].Position, points, floor, water))
                    {
                        continue; // too close to another structure, or wet
                    }
                }

                if (best < 0)
                {
                    continue; // no enemy spot rolled in this cell
                }

                points[best] = new SpawnPoint(points[best].Position, points[best].Faction, SpawnPointType.SideStructure);
                if (cell.IsInRoom)
                {
                    roomsWithStructure.Add(cell.RoomIndex);
                }
            }
        }

        // True if no structure is within MinStructureSpacing tiles and no water is under or beside the spot
        private static bool IsClearForStructure(Vector3 position, List<SpawnPoint> points, Tilemap floor, HashSet<Vector2Int> water)
        {
            Vector3Int tile = floor.WorldToCell(position);
            for (int dx = -WaterReach; dx <= WaterReach; dx++)
            {
                for (int dy = -WaterReach; dy <= WaterReach; dy++)
                {
                    if (water.Contains(new Vector2Int(tile.x + dx, tile.y + dy)))
                    {
                        return false;
                    }
                }
            }

            int minSquared = MinStructureSpacing * MinStructureSpacing;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].Type != SpawnPointType.Spawner && points[i].Type != SpawnPointType.SideStructure)
                {
                    continue;
                }

                Vector3Int other = floor.WorldToCell(points[i].Position);
                int x = other.x - tile.x;
                int y = other.y - tile.y;
                if (x * x + y * y < minSquared)
                {
                    return false;
                }
            }

            return true;
        }

        // Walkable tiles in the square around a tile: more open floor means a bigger structure fits
        private static int OpenTilesAround(Vector3Int center, Tilemap floor, Tilemap walls)
        {
            int open = 0;
            for (int dx = -ClearanceReach; dx <= ClearanceReach; dx++)
            {
                for (int dy = -ClearanceReach; dy <= ClearanceReach; dy++)
                {
                    if (TileSearch.IsWalkable(floor, walls, center + new Vector3Int(dx, dy, 0)))
                    {
                        open++;
                    }
                }
            }

            return open;
        }

        private static Vector2Int ChunkCellOf(Vector3 position, Tilemap floor)
        {
            Vector3Int tile = floor.WorldToCell(position);
            return new Vector2Int(Mathf.FloorToInt((float)tile.x / ChunkRules.Size), Mathf.FloorToInt((float)tile.y / ChunkRules.Size));
        }

        private static Vector3 CellCenterWorld(Vector2Int cell, Tilemap floor)
        {
            Vector3Int middle = FloorStamper.ChunkOrigin(cell) + new Vector3Int(ChunkRules.Middle, ChunkRules.Middle, 0);
            return floor.CellToWorld(middle);
        }
    }
}

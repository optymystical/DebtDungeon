using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Cell and tile math for multi-cell chunks (Beta). A footprint is painted in one orientation; the generator can
    /// place it turned 0, 90, 180 or 270 degrees counter-clockwise (rotation 0-3), so one prefab covers every orientation.
    /// </summary>
    public static class RoomFootprints
    {
        public const int RotationCount = 4;

        private static readonly Vector2Int[] SingleCells = { new Vector2Int(0, 0) };
        private static readonly Vector2Int[] WideCells = { new Vector2Int(0, 0), new Vector2Int(1, 0) };
        private static readonly Vector2Int[] SquareCells =
        {
            new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(1, 1)
        };
        private static readonly Vector2Int[] CornerCells =
        {
            new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1)
        };

        /// <summary>The footprint's cells, unrotated, relative to its bottom-left cell.</summary>
        public static IReadOnlyList<Vector2Int> Cells(RoomFootprint footprint)
        {
            switch (footprint)
            {
                case RoomFootprint.Wide:
                    return WideCells;
                case RoomFootprint.Square:
                    return SquareCells;
                case RoomFootprint.Corner:
                    return CornerCells;
                default:
                    return SingleCells;
            }
        }

        /// <summary>Width and height in cells, unrotated.</summary>
        public static Vector2Int SizeInCells(RoomFootprint footprint)
        {
            int width = 0;
            int height = 0;
            foreach (Vector2Int cell in Cells(footprint))
            {
                width = Mathf.Max(width, cell.x + 1);
                height = Mathf.Max(height, cell.y + 1);
            }

            return new Vector2Int(width, height);
        }

        /// <summary>Width and height in tiles, unrotated: the size the prefab is painted at.</summary>
        public static Vector2Int SizeInTiles(RoomFootprint footprint)
        {
            return SizeInCells(footprint) * ChunkRules.Size;
        }

        /// <summary>
        /// Turns a point inside a width x height box counter-clockwise, 90 degrees per rotation step, so it lands inside
        /// the turned box with the bottom-left corner still at (0, 0). Works for cells (box in cells) and tiles (box in tiles).
        /// </summary>
        public static Vector2Int Rotate(Vector2Int point, Vector2Int boxSize, int rotation)
        {
            switch (NormalizeRotation(rotation))
            {
                case 1:
                    return new Vector2Int(boxSize.y - 1 - point.y, point.x);
                case 2:
                    return new Vector2Int(boxSize.x - 1 - point.x, boxSize.y - 1 - point.y);
                case 3:
                    return new Vector2Int(point.y, boxSize.x - 1 - point.x);
                default:
                    return point;
            }
        }

        /// <summary>The box size after turning: width and height swap on a quarter or three-quarter turn.</summary>
        public static Vector2Int RotatedSize(Vector2Int boxSize, int rotation)
        {
            return NormalizeRotation(rotation) % 2 == 0 ? boxSize : new Vector2Int(boxSize.y, boxSize.x);
        }

        /// <summary>The footprint's cells after turning, relative to the turned box's bottom-left cell.</summary>
        public static List<Vector2Int> RotatedCells(RoomFootprint footprint, int rotation)
        {
            Vector2Int size = SizeInCells(footprint);
            List<Vector2Int> result = new List<Vector2Int>();
            foreach (Vector2Int cell in Cells(footprint))
            {
                result.Add(Rotate(cell, size, rotation));
            }

            return result;
        }

        // Any whole number becomes 0-3, so -1 means a clockwise quarter turn (3)
        private static int NormalizeRotation(int rotation)
        {
            return ((rotation % RotationCount) + RotationCount) % RotationCount;
        }
    }
}

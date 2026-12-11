using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Which grid cells a floor uses (true) for each FloorShape (Beta: cave-like floors). Every mask is one connected
    /// piece, so the spanning tree can still reach every used cell. Plain C#, so it can be tested without a scene.
    /// </summary>
    public static class FloorShapeMask
    {
        // Oblong: the short radius as a share of the long one (0.75 turns a 5x5 into a rounded 5x3)
        private const float OblongShortSide = 0.75f;

        // Diamond: how far a cell may be from the center, counting x steps plus y steps, as a share of the grid width
        private const float DiamondReach = 0.75f;

        // Cave: share of the cells the erosion removes, and a safety cap on its loop
        private const float CaveEmptyShare = 0.3f;
        private const int MaxCaveAttempts = 500;

        /// <summary>Builds the mask for a size x size grid. The same shape, size and random sequence give the same mask.</summary>
        public static bool[,] Build(FloorShape shape, int size, System.Random random)
        {
            bool[,] used = new bool[size, size];
            switch (shape)
            {
                case FloorShape.Oblong:
                    FillOblong(used, size, random);
                    break;
                case FloorShape.Diamond:
                    FillDiamond(used, size);
                    break;
                case FloorShape.Cave:
                    FillAll(used, size);
                    ErodeCave(used, size, random);
                    break;
                default:
                    FillAll(used, size);
                    break;
            }

            return used;
        }

        /// <summary>True if every used cell can reach every other used cell, moving up, down, left or right.</summary>
        public static bool IsConnected(bool[,] used)
        {
            int size = used.GetLength(0);
            List<Vector2Int> usedCells = new List<Vector2Int>();
            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    if (used[x, y])
                    {
                        usedCells.Add(new Vector2Int(x, y));
                    }
                }
            }

            if (usedCells.Count == 0)
            {
                return false;
            }

            // Breadth-first search from the first used cell, the same idea as the reachability tests
            HashSet<Vector2Int> reached = new HashSet<Vector2Int>();
            Queue<Vector2Int> queue = new Queue<Vector2Int>();
            reached.Add(usedCells[0]);
            queue.Enqueue(usedCells[0]);

            while (queue.Count > 0)
            {
                Vector2Int current = queue.Dequeue();
                foreach (Direction direction in DirectionHelper.Cardinals)
                {
                    Vector2Int next = current + DirectionHelper.ToOffset(direction);
                    if (IsUsed(used, next) && reached.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            return reached.Count == usedCells.Count;
        }

        private static void FillAll(bool[,] used, int size)
        {
            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    used[x, y] = true;
                }
            }
        }

        // An ellipse stretched along a random axis: the far rows (or columns) drop off and the corners round
        private static void FillOblong(bool[,] used, int size, System.Random random)
        {
            float center = (size - 1) * 0.5f;
            float longRadius = size * 0.5f;
            float shortRadius = longRadius * OblongShortSide;
            bool isWide = random.Next(2) == 0;
            float radiusX = isWide ? longRadius : shortRadius;
            float radiusY = isWide ? shortRadius : longRadius;

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    float dx = (x - center) / radiusX;
                    float dy = (y - center) / radiusY;
                    used[x, y] = dx * dx + dy * dy <= 1f;
                }
            }
        }

        // Keeps cells within a set number of x + y steps from the center, so the corners are cut on the diagonal
        private static void FillDiamond(bool[,] used, int size)
        {
            float center = (size - 1) * 0.5f;
            float reach = (size - 1) * DiamondReach;

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    used[x, y] = Mathf.Abs(x - center) + Mathf.Abs(y - center) <= reach;
                }
            }
        }

        // Eats random cells from the outside in. A cell only goes if the rest stays in one piece,
        // which leaves a ragged, cave-like edge
        private static void ErodeCave(bool[,] used, int size, System.Random random)
        {
            int target = Mathf.RoundToInt(size * size * CaveEmptyShare);
            int removed = 0;
            List<Vector2Int> edgeCells = new List<Vector2Int>();

            for (int attempt = 0; attempt < MaxCaveAttempts && removed < target; attempt++)
            {
                edgeCells.Clear();
                for (int x = 0; x < size; x++)
                {
                    for (int y = 0; y < size; y++)
                    {
                        Vector2Int cell = new Vector2Int(x, y);
                        if (used[x, y] && IsOnEdge(used, cell))
                        {
                            edgeCells.Add(cell);
                        }
                    }
                }

                if (edgeCells.Count == 0)
                {
                    return;
                }

                Vector2Int pick = edgeCells[random.Next(edgeCells.Count)];
                used[pick.x, pick.y] = false;
                if (IsConnected(used))
                {
                    removed++;
                }
                else
                {
                    used[pick.x, pick.y] = true; // removing it would split the floor in two, so put it back
                }
            }
        }

        // On the grid's border, or beside a cell that has already been removed
        private static bool IsOnEdge(bool[,] used, Vector2Int cell)
        {
            foreach (Direction direction in DirectionHelper.Cardinals)
            {
                if (!IsUsed(used, cell + DirectionHelper.ToOffset(direction)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsUsed(bool[,] used, Vector2Int cell)
        {
            int size = used.GetLength(0);
            return cell.x >= 0 && cell.y >= 0 && cell.x < size && cell.y < size && used[cell.x, cell.y];
        }
    }
}

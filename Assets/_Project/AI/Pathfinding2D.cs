using UnityEngine;
using System.Collections.Generic;
using System;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Static tile-grid A* pathfinder evaluating walkable cells against collision masks.
    /// </summary>
    public static class Pathfinding2D
    {
        // Dec 6: raised from 4000. Raids path across the whole floor (up to ~80 tiles), and a search that ran out
        // returned a path to the closest tile it had reached, which could be a dead end short of the raid target.
        // Each step is a cheap floor lookup, so the larger limit costs little.
        private const int MaxSearchIterations = 10000;
        private const float NodeRadius = 0.38f;
        private const float TileBoxCheckSize = 0.75f;
        private const float GoalFreeCheckSize = 0.7f;

        private static readonly Vector2Int[] Directions =
        {
            Vector2Int.up,
            Vector2Int.down,
            Vector2Int.left,
            Vector2Int.right
        };

        /// <summary>
        /// Finds the shortest grid path between two points while avoiding obstacle colliders.
        /// </summary>
        public static List<Vector2> FindPath(Vector2 startPos, Vector2 targetPos, LayerMask obstacleMask, Func<Vector2Int, bool> floorWalkableCheck = null)
        {
            // QoL pass (Chris/Claude, Dec 6): a node is a tile. Tile (x, y) covers x..x+1 and y..y+1, so the tile a
            // point is in comes from flooring it, and a unit walks to the tile's centre (x + 0.5, y + 0.5).
            // Rounding used to put nodes, and so every waypoint, on tile *corners*, so paths ran along wall
            // corners and units clipped walls at every turn.
            Vector2Int startNode = Vector2Int.FloorToInt(startPos);
            Vector2Int targetNode = Vector2Int.FloorToInt(targetPos);

            if (startNode == targetNode)
            {
                return new List<Vector2> { targetPos };
            }

            var openSet = new PriorityQueue<Vector2Int>();
            var cameFrom = new Dictionary<Vector2Int, Vector2Int>();
            var gScore = new Dictionary<Vector2Int, float> { [startNode] = 0f };
            var closedSet = new HashSet<Vector2Int>();

            openSet.Enqueue(startNode, Heuristic(startNode, targetNode));

            int iterations = 0;
            Vector2Int closestNode = startNode;
            float closestDistance = float.MaxValue;

            while (openSet.Count > 0 && iterations++ < MaxSearchIterations)
            {
                Vector2Int current = openSet.Dequeue();

                if (current == targetNode)
                {
                    return RetracePath(cameFrom, current, targetPos);
                }

                closedSet.Add(current);

                float currentDist = Heuristic(current, targetNode);
                if (currentDist < closestDistance)
                {
                    closestDistance = currentDist;
                    closestNode = current;
                }

                for (int i = 0; i < Directions.Length; i++)
                {
                    Vector2Int neighbor = current + Directions[i];

                    if (closedSet.Contains(neighbor))
                    {
                        continue;
                    }

                    // 1. Check FloorQuery if available, else Physics overlap on Walls layer
                    //if (floorWalkableCheck != null)
                    //{
                    //    if (!floorWalkableCheck(neighbor))
                    //    {
                    //        continue;
                    //    }
                    //}
                    //else if (Physics2D.OverlapBox(NodeCenter(neighbor), Vector2.one * NodeRadius * 2f, 0f, obstacleMask) != null)
                    //{
                    //    continue;
                    //}

                    if (floorWalkableCheck != null && !floorWalkableCheck(neighbor))
                    {
                        continue;
                    }

                    // 2. Structure & dynamic obstacle colliders
                    if (obstacleMask.value != 0 &&
                        Physics2D.OverlapBox(NodeCenter(neighbor), Vector2.one * NodeRadius * 2f, 0f, obstacleMask) != null)
                    {
                        continue;
                    }

                    float tentativeG = gScore[current] + 1f;

                    if (!gScore.TryGetValue(neighbor, out float currentG) || tentativeG < currentG)
                    {
                        gScore[neighbor] = tentativeG;
                        cameFrom[neighbor] = current;
                        openSet.Enqueue(neighbor, tentativeG + Heuristic(neighbor, targetNode));
                    }
                }
            }

            // Fallback to the closest reachable tile if target is inside an obstacle
            return RetracePath(cameFrom, closestNode, targetPos);
        }

        // The world position of a node: the centre of its tile
        private static Vector2 NodeCenter(Vector2Int node)
        {
            return new Vector2(node.x + 0.5f, node.y + 0.5f);
        }

        private static float Heuristic(Vector2Int a, Vector2Int b)
        {
            return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y); // Manhattan distance
        }

        private static List<Vector2> RetracePath(Dictionary<Vector2Int, Vector2Int> cameFrom, Vector2Int endNode, Vector2 exactTarget)
        {
            var path = new List<Vector2>();
            Vector2Int current = endNode;

            while (cameFrom.ContainsKey(current))
            {
                path.Add(NodeCenter(current));
                current = cameFrom[current];
            }

            path.Reverse();
            if (path.Count > 0)
            {
                path[path.Count - 1] = exactTarget; // Snap final waypoint to exact target coordinate
            }
            return path;
        }

        // Dec 13 (Chris/Claude, lag fix): a binary min-heap. The old queue re-sorted its whole list on every
        // Enqueue and removed from the front of the list on every Dequeue, so a search that ran to the
        // 10,000-step limit (a target it can't reach) took 200+ ms and froze the game each time a unit
        // re-pathed. Now each Enqueue/Dequeue is O(log n). Same results: the lowest priority comes out first.
        //
        // How it works: _elements is a tree stored in a list. The item at index i has children at 2i+1 and 2i+2,
        // and every parent's priority is <= its children's, so the smallest is always at index 0.
        private class PriorityQueue<T>
        {
            private readonly List<(T item, float priority)> _elements = new List<(T, float)>();
            public int Count => _elements.Count;

            public void Enqueue(T item, float priority)
            {
                // Add at the end, then swap it up past any parent with a larger priority.
                _elements.Add((item, priority));
                int child = _elements.Count - 1;
                while (child > 0)
                {
                    int parent = (child - 1) / 2;
                    if (_elements[parent].priority <= _elements[child].priority)
                    {
                        break;
                    }

                    Swap(parent, child);
                    child = parent;
                }
            }

            public T Dequeue()
            {
                // Take the root, move the last item to the root, then swap it down past any smaller child.
                T item = _elements[0].item;
                int last = _elements.Count - 1;
                _elements[0] = _elements[last];
                _elements.RemoveAt(last);

                int parent = 0;
                while (true)
                {
                    int left = parent * 2 + 1;
                    if (left >= _elements.Count)
                    {
                        break;
                    }

                    int right = left + 1;
                    int smallest = right < _elements.Count && _elements[right].priority < _elements[left].priority ? right : left;
                    if (_elements[parent].priority <= _elements[smallest].priority)
                    {
                        break;
                    }

                    Swap(parent, smallest);
                    parent = smallest;
                }

                return item;
            }

            private void Swap(int a, int b)
            {
                (T item, float priority) temp = _elements[a];
                _elements[a] = _elements[b];
                _elements[b] = temp;
            }
        }
    }
}

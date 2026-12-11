using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// Data for one handmade chunk: who owns it, how intense it is, which edges have doors, and its tile prefab.
    /// </summary>
    [CreateAssetMenu(fileName = "Chunk_", menuName = "Debt Dungeon/Floor Gen/Chunk Definition")]
    public class ChunkDefinition : ScriptableObject
    {
        [Header("Placement")]
        [SerializeField] private Faction _owner = Faction.Neutral;
        [SerializeField] private ChunkIntensity _intensity = ChunkIntensity.Neutral;
        [Tooltip("A Neutral Spawn chunk: only ever used for the player's start cell.")]
        [SerializeField] private bool _isSpawnChunk;
        [Tooltip("Beta: how many grid cells this chunk covers. Wide is painted 32x16, Square 32x32, Corner 32x32 with "
                 + "the top-right quarter empty. Every outer door slot of a multi-cell chunk stays open.")]
        [SerializeField] private RoomFootprint _footprint = RoomFootprint.Single;
        [Tooltip("Edges that have a door slot. The generator plugs any opening the floor doesn't need.")]
        [SerializeField] private Direction _openings = Direction.All;

        [Header("Tiles")]
        [SerializeField] private ChunkLayout _layout;

        public Faction Owner => _owner;
        public ChunkIntensity Intensity => _intensity;
        public bool IsSpawnChunk => _isSpawnChunk;

        // "Everything" in the Inspector saves -1 (all bits); keep only the four real edges
        public Direction Openings => _openings & Direction.All;
        public ChunkLayout Layout => _layout;

        public RoomFootprint Footprint => _footprint;
        public bool IsMultiCell => _footprint != RoomFootprint.Single;

        /// <summary>The prefab's painted area in tiles, from (0, 0): 16x16 for a single chunk.</summary>
        public BoundsInt TileBounds
        {
            get
            {
                Vector2Int size = RoomFootprints.SizeInTiles(_footprint);
                return new BoundsInt(0, 0, 0, size.x, size.y, 1);
            }
        }

        /// <summary>Checks this chunk against the authoring rules. Returns every problem found; empty means valid.</summary>
        public List<string> Validate()
        {
            List<string> problems = new List<string>();

            if (_layout == null || _layout.Floor == null || _layout.Walls == null)
            {
                problems.Add("Needs a chunk prefab with a ChunkLayout and both Floor and Walls tilemaps assigned.");
                return problems;
            }

            if (_openings == Direction.None)
            {
                problems.Add("Has no openings, so it can never connect to the rest of the floor.");
            }

            if (_isSpawnChunk && _owner != Faction.Neutral)
            {
                problems.Add("Spawn chunks must be Neutral.");
            }

            bool isNeutral = _owner == Faction.Neutral;
            if (isNeutral != (_intensity == ChunkIntensity.Neutral))
            {
                problems.Add("Neutral chunks need Neutral intensity; faction chunks need Minor or Major.");
            }

            if (IsMultiCell)
            {
                CheckMultiCellRules(problems);
            }
            else
            {
                CheckBorder(problems);
            }
            CheckDoorsConnect(problems);
            if (_isSpawnChunk)
            {
                CheckSpawnCenter(problems);
            }
            return problems;
        }

        [ContextMenu("Validate Chunk")]
        private void LogValidation()
        {
            List<string> problems = Validate();
            if (problems.Count == 0)
            {
                Debug.Log(name + " passes every chunk rule.", this);
                return;
            }

            foreach (string problem in problems)
            {
                Debug.LogError(name + ": " + problem, this);
            }
        }

        // Every border tile is a wall, except the tiles of open door slots
        private void CheckBorder(List<string> problems)
        {
            for (int x = 0; x < ChunkRules.Size; x++)
            {
                for (int y = 0; y < ChunkRules.Size; y++)
                {
                    Vector2Int tile = new Vector2Int(x, y);
                    if (!ChunkRules.IsBorder(tile))
                    {
                        continue;
                    }

                    Direction doorEdge = ChunkRules.DoorEdgeAt(tile);
                    bool isOpenDoor = doorEdge != Direction.None && DirectionHelper.Contains(_openings, doorEdge);
                    bool hasWall = HasWall(tile);

                    if (isOpenDoor && hasWall)
                    {
                        problems.Add("The open " + doorEdge + " door slot has a wall at " + tile + ".");
                    }
                    else if (!isOpenDoor && !hasWall)
                    {
                        problems.Add("Gap in the border wall at " + tile + ".");
                    }
                }
            }
        }

        // Beta multi-cell chunks: Neutral or Minor only, nothing painted outside the footprint, and a closed
        // outer wall with every outer door slot open (the stamper plugs the ones a floor doesn't use)
        private void CheckMultiCellRules(List<string> problems)
        {
            if (_isSpawnChunk)
            {
                problems.Add("Spawn chunks must be single-cell.");
            }

            if (_intensity == ChunkIntensity.Major)
            {
                problems.Add("Multi-cell chunks are for Neutral or Minor rooms; Major cells each keep their own chunk.");
            }

            List<Vector2Int> doorTiles = ChunkRules.FootprintDoorTiles(_footprint);
            BoundsInt bounds = TileBounds;
            for (int x = 0; x < bounds.size.x; x++)
            {
                for (int y = 0; y < bounds.size.y; y++)
                {
                    Vector2Int tile = new Vector2Int(x, y);
                    if (!ChunkRules.IsInsideFootprint(tile, _footprint))
                    {
                        if (HasWall(tile) || _layout.Floor.HasTile(new Vector3Int(x, y, 0)))
                        {
                            problems.Add("Tile " + tile + " is painted outside the footprint (the L's empty quarter must stay empty).");
                        }
                        continue;
                    }

                    if (!ChunkRules.IsFootprintBorder(tile, _footprint))
                    {
                        continue;
                    }

                    bool isDoor = doorTiles.Contains(tile);
                    if (isDoor && HasWall(tile))
                    {
                        problems.Add("The door slot at " + tile + " has a wall; every outer door of a multi-cell chunk stays open.");
                    }
                    else if (!isDoor && !HasWall(tile))
                    {
                        problems.Add("Gap in the outer wall at " + tile + ".");
                    }
                }
            }
        }

        // Breadth-first search from one open door: every other open door tile must be reachable
        private void CheckDoorsConnect(List<string> problems)
        {
            List<Vector2Int> doorTiles = new List<Vector2Int>();
            if (IsMultiCell)
            {
                doorTiles = ChunkRules.FootprintDoorTiles(_footprint); // every outer door of a multi-cell chunk is open
            }
            else
            {
                foreach (Direction edge in DirectionHelper.Cardinals)
                {
                    if (!DirectionHelper.Contains(_openings, edge))
                    {
                        continue;
                    }

                    for (int i = 0; i < ChunkRules.DoorWidth; i++)
                    {
                        doorTiles.Add(ChunkRules.DoorTile(edge, i));
                    }
                }
            }

            if (doorTiles.Count == 0)
            {
                return;
            }

            HashSet<Vector2Int> reached = new HashSet<Vector2Int>();
            Queue<Vector2Int> queue = new Queue<Vector2Int>();
            if (IsWalkable(doorTiles[0]))
            {
                reached.Add(doorTiles[0]);
                queue.Enqueue(doorTiles[0]);
            }

            while (queue.Count > 0)
            {
                Vector2Int current = queue.Dequeue();
                foreach (Direction direction in DirectionHelper.Cardinals)
                {
                    Vector2Int next = current + DirectionHelper.ToOffset(direction);
                    if (!ChunkRules.IsInsideFootprint(next, _footprint) || reached.Contains(next) || !IsWalkable(next))
                    {
                        continue;
                    }

                    reached.Add(next);
                    queue.Enqueue(next);
                }
            }

            foreach (Vector2Int door in doorTiles)
            {
                if (!reached.Contains(door))
                {
                    problems.Add("Door tile " + door + " can't be reached from the other doors.");
                }
            }
        }

        // PlayerStart is the center of the spawn chunk, so the four tiles around it must be floor
        private void CheckSpawnCenter(List<string> problems)
        {
            for (int x =ChunkRules.Middle - 1; x <= ChunkRules.Middle; x++)
            {
                for (int y = ChunkRules.Middle - 1; y <= ChunkRules.Middle; y++)
                {
                    Vector2Int tile = new Vector2Int(x, y);
                    if (!IsWalkable(tile))
                    {
                        problems.Add("Spawn chunks need floor on the four middle tiles (the player start); " + tile + " isn't.");
                    }
                }
            }
        }

        private bool HasWall(Vector2Int tile)
        {
            return _layout.Walls.HasTile(new Vector3Int(tile.x, tile.y, 0));
        }

        private bool IsWalkable(Vector2Int tile)
        {
            return _layout.Floor.HasTile(new Vector3Int(tile.x, tile.y, 0)) && !HasWall(tile);
        }
    }
}

using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Fills the space around the floor with solid rock, so nothing can exist outside the map. Built on
    /// GameEvents.FloorGenerated (and rebuilt if a new floor is generated): four wide rectangles, one per side, each a
    /// BoxCollider2D on the Walls layer plus a tiled, darkened wall sprite.
    /// Why (Dec 10 bug): boss summons pick a spot by checking "no wall touching it". The empty void past the floor's
    /// outer wall had no walls, so a summon could appear there, and its pathfinding then searched the endless void
    /// every repath (heavy lag). With rock out there, those spots are rejected like any other wall. It also replaces
    /// the black void at the map's edges with rock.
    /// FloorIntegration adds this at runtime and hands it the wall sprite, so the Main scene needs no extra setup.
    /// </summary>
    [DisallowMultipleComponent]
    public class FloorBorder : MonoBehaviour
    {
        [Tooltip("The wall art tiled over the border. FloorIntegration sets it; without one the border is a plain dark colour.")]
        [SerializeField] private Sprite _wallSprite;

        [Tooltip("How far the rock reaches past the floor's edge, in tiles. The camera shows about 18 tiles to each side " +
                 "of the player, and boss summons reach 4 tiles out, so 24 covers both with room to spare.")]
        [SerializeField, Min(1f)] private float _thickness = 24f;

        [Tooltip("Tint over the wall art, so the border reads as solid rock rather than a wall you could walk along.")]
        [SerializeField] private Color _tint = new Color(0.42f, 0.42f, 0.48f, 1f);

        private const string WallsLayerName = "Walls";
        private const string WallsSortingLayer = "Walls";
        private const int SortingOrder = -1; // just under the floor's own wall tiles, so their edges stay on top

        // The four sides from the last build, destroyed before building again for a new floor.
        private readonly List<GameObject> _sides = new List<GameObject>();

        private static Sprite s_plainSprite;

        /// <summary>FloorIntegration calls this right after adding the component. Call before the floor is generated.</summary>
        public void SetWallSprite(Sprite wallSprite)
        {
            if (wallSprite != null)
            {
                _wallSprite = wallSprite;
            }
        }

        private void OnEnable()
        {
            GameEvents.FloorGenerated += OnFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            ClearSides();
            if (floor == null)
            {
                return;
            }

            // The floor's outer edge in world space. Bounds is in tile cells and CellToWorld gives a cell's centre,
            // so the edge is half a cell beyond the first and last centres.
            BoundsInt bounds = floor.Bounds;
            Vector3 firstCentre = floor.CellToWorld(new Vector2Int(bounds.xMin, bounds.yMin));
            Vector3 lastCentre = floor.CellToWorld(new Vector2Int(bounds.xMax - 1, bounds.yMax - 1));
            Vector2 halfCell = GetHalfCellSize(floor, bounds, firstCentre);

            Vector2 min = (Vector2)firstCentre - halfCell;
            Vector2 max = (Vector2)lastCentre + halfCell;
            float t = _thickness;

            // Left and right run the full height, corners included; top and bottom fill the gap between them.
            BuildSide("Border Left", new Vector2(min.x - t, min.y - t), new Vector2(min.x, max.y + t));
            BuildSide("Border Right", new Vector2(max.x, min.y - t), new Vector2(max.x + t, max.y + t));
            BuildSide("Border Bottom", new Vector2(min.x, min.y - t), new Vector2(max.x, min.y));
            BuildSide("Border Top", new Vector2(min.x, max.y), new Vector2(max.x, max.y + t));

            FillEmptyCells(floor, halfCell);
        }

        // Dec 10, for cave-like floors: a grid cell the floor generator switched off (IFloorQuery.HasChunk is false)
        // is empty space inside the floor's rectangle. Fill each one with rock too, so nothing can spawn or stand there.
        // Until FloorGen overrides HasChunk every cell counts as present, so this adds nothing on today's floors.
        private void FillEmptyCells(IFloorQuery floor, Vector2 halfCell)
        {
            BoundsInt bounds = floor.Bounds;
            Vector2Int firstChunk = floor.TileToChunkCell(new Vector2Int(bounds.xMin, bounds.yMin));
            Vector2Int lastChunk = floor.TileToChunkCell(new Vector2Int(bounds.xMax - 1, bounds.yMax - 1));

            for (int cy = firstChunk.y; cy <= lastChunk.y; cy++)
            {
                for (int cx = firstChunk.x; cx <= lastChunk.x; cx++)
                {
                    Vector2Int chunkCell = new Vector2Int(cx, cy);
                    if (floor.HasChunk(chunkCell))
                    {
                        continue;
                    }

                    BoundsInt cellTiles = floor.GetChunkTileBounds(chunkCell);
                    Vector2 from = (Vector2)floor.CellToWorld(new Vector2Int(cellTiles.xMin, cellTiles.yMin)) - halfCell;
                    Vector2 to = (Vector2)floor.CellToWorld(new Vector2Int(cellTiles.xMax - 1, cellTiles.yMax - 1)) + halfCell;
                    BuildSide($"Border Cell {cx},{cy}", from, to);
                }
            }
        }

        // Half a tile in world units, measured from the floor itself (one cell over minus this cell), so it stays right
        // if the tile size ever changes. Falls back to 0.5 for a floor one cell wide.
        private static Vector2 GetHalfCellSize(IFloorQuery floor, BoundsInt bounds, Vector3 firstCentre)
        {
            if (bounds.size.x < 2 || bounds.size.y < 2)
            {
                return new Vector2(0.5f, 0.5f);
            }

            Vector3 nextCentre = floor.CellToWorld(new Vector2Int(bounds.xMin + 1, bounds.yMin + 1));
            return new Vector2(Mathf.Abs(nextCentre.x - firstCentre.x), Mathf.Abs(nextCentre.y - firstCentre.y)) * 0.5f;
        }

        // One side: a child object spanning the rectangle from 'from' (bottom-left) to 'to' (top-right).
        private void BuildSide(string sideName, Vector2 from, Vector2 to)
        {
            Vector2 size = to - from;
            Vector2 centre = (from + to) * 0.5f;

            GameObject side = new GameObject(sideName);
            side.transform.SetParent(transform, false);
            side.transform.position = new Vector3(centre.x, centre.y, 0f);

            int wallsLayer = LayerMask.NameToLayer(WallsLayerName);
            if (wallsLayer >= 0)
            {
                side.layer = wallsLayer; // the layer AI, summons and potions treat as "wall"
            }

            // A collider with no Rigidbody2D is static: the cheapest kind, and nothing can push it.
            BoxCollider2D box = side.AddComponent<BoxCollider2D>();
            box.size = size;

            // Tiled draw mode repeats the sprite across 'size' instead of stretching it, so the rock keeps the
            // wall art's pixel scale. The wall sprite is Full Rect, which tiling needs.
            SpriteRenderer art = side.AddComponent<SpriteRenderer>();
            art.sprite = _wallSprite != null ? _wallSprite : GetPlainSprite();
            art.drawMode = SpriteDrawMode.Tiled;
            art.size = size;
            art.color = _wallSprite != null ? _tint : new Color(0.12f, 0.12f, 0.14f, 1f);
            art.sortingLayerName = WallsSortingLayer;
            art.sortingOrder = SortingOrder;

            _sides.Add(side);
        }

        private void ClearSides()
        {
            for (int i = 0; i < _sides.Count; i++)
            {
                if (_sides[i] != null)
                {
                    Destroy(_sides[i]);
                }
            }

            _sides.Clear();
        }

        // A 1x1 white sprite at 1 pixel per unit, for when no wall art is set. Made once and shared.
        private static Sprite GetPlainSprite()
        {
            if (s_plainSprite == null)
            {
                Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                texture.SetPixel(0, 0, Color.white);
                texture.Apply();
                s_plainSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f,
                    0, SpriteMeshType.FullRect);
            }

            return s_plainSprite;
        }
    }
}

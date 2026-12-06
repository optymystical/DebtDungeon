using System.Collections.Generic;
using DebtDungeon.AI;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// QoL pass (Chris/Claude, Dec 6): fog of war. The player sees only what is in line of sight within
    /// _sightRadius tiles. Places they've seen stay mapped but dimmed; places they haven't are black.
    ///
    /// Drawing: one texture pixel per floor tile, stretched over the floor on the FX sorting layer. Each pixel's
    /// alpha is that tile's fog (opaque = unseen, half = explored, clear = in sight). Bilinear filtering blends
    /// neighbouring pixels, so the edge of sight is a soft gradient instead of hard squares.
    ///
    /// Line of sight: a straight line of tiles (Bresenham's line algorithm) from the player's tile to each tile in
    /// range; any wall on the way blocks it. The wall tile itself is visible, so rooms read by their walls.
    ///
    /// Objects: walking units are shown only while their tile is in sight; structures, chests and props are shown
    /// once their tile has been explored (you remember where the hut was). A melee spider that's blended in
    /// (FactionAI2D.IsCamouflaged) stays hidden even in sight until the player is within its reveal radius.
    /// Everything is hidden through SpriteRig2D.SetHiddenByFog (Core v1.16).
    /// Lives on the GameManager in Main, next to FloorIntegration.
    /// </summary>
    [DisallowMultipleComponent]
    public class FogOfWar : MonoBehaviour
    {
        [Tooltip("Leave empty to use the PlayerBootstrap on this object.")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        [Header("Sight")]
        [Tooltip("How far the player can see, in tiles.")]
        [SerializeField, Min(2)] private int _sightRadius = 9;
        [Tooltip("Seconds between sight updates. 0.1 = ten times a second, plenty for walking speed.")]
        [SerializeField, Min(0.02f)] private float _updateInterval = 0.1f;

        [Header("Look")]
        [Tooltip("Fog over places the player has never seen.")]
        [SerializeField] private Color _unseenColor = new Color(0.02f, 0.02f, 0.03f, 1f);
        [Tooltip("How dark explored places are while out of sight (0 = clear, 1 = black).")]
        [SerializeField, Range(0f, 1f)] private float _exploredDarkness = 0.55f;
        [SerializeField] private string _sortingLayer = "FX";
        [SerializeField] private int _sortingOrder = 500;

        private IFloorQuery _floor;
        private int _width;
        private int _height;
        private bool[] _explored;
        private bool[] _visible;
        private readonly List<int> _visibleIndices = new List<int>();
        private Texture2D _texture;
        private Color32[] _pixels;
        private SpriteRenderer _fogRenderer;
        private float _timer;
        private byte _exploredAlpha;

        // Offsets of every tile within the sight circle, worked out once instead of every update
        private readonly List<Vector2Int> _sightOffsets = new List<Vector2Int>();

        // FactionAI2D per rig, looked up once per object (not every update) for the spider stealth check
        private readonly Dictionary<SpriteRig2D, FactionAI2D> _aiByRig = new Dictionary<SpriteRig2D, FactionAI2D>();

        private void Awake()
        {
            if (_bootstrap == null)
            {
                _bootstrap = GetComponent<PlayerBootstrap>();
            }

            _exploredAlpha = (byte)Mathf.RoundToInt(_exploredDarkness * 255f);
            for (int x = -_sightRadius; x <= _sightRadius; x++)
            {
                for (int y = -_sightRadius; y <= _sightRadius; y++)
                {
                    if (x * x + y * y <= _sightRadius * _sightRadius)
                    {
                        _sightOffsets.Add(new Vector2Int(x, y));
                    }
                }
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

        private void OnDestroy()
        {
            if (_texture != null)
            {
                Destroy(_texture);
            }
        }

        // A new floor (including floors 2 and 3) starts fully unexplored
        private void OnFloorGenerated(IFloorQuery floor)
        {
            _floor = floor;
            _aiByRig.Clear();
            if (floor == null)
            {
                return;
            }

            _width = floor.Bounds.size.x;
            _height = floor.Bounds.size.y;
            _explored = new bool[_width * _height];
            _visible = new bool[_width * _height];
            _visibleIndices.Clear();
            BuildFogSprite(floor);
            _timer = 0f; // update on the very next frame
            Version++;   // new floor: the minimap rebuilds
        }

        private void BuildFogSprite(IFloorQuery floor)
        {
            if (_texture != null)
            {
                Destroy(_texture);
            }

            _texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear, // soft edges between fogged and clear tiles
                wrapMode = TextureWrapMode.Clamp
            };

            _pixels = new Color32[_width * _height];
            Color32 unseen = _unseenColor;
            for (int i = 0; i < _pixels.Length; i++)
            {
                _pixels[i] = unseen;
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply();

            if (_fogRenderer == null)
            {
                GameObject fogObject = new GameObject("Fog Of War");
                fogObject.transform.SetParent(transform, false);
                _fogRenderer = fogObject.AddComponent<SpriteRenderer>();
                _fogRenderer.sortingLayerName = _sortingLayer;
                _fogRenderer.sortingOrder = _sortingOrder;
            }

            if (_fogRenderer.sprite != null)
            {
                Destroy(_fogRenderer.sprite); // the last floor's sprite
            }

            // Pivot at the bottom-left and 1 pixel per unit, so pixel (x, y) covers floor tile (x, y) exactly
            _fogRenderer.sprite = Sprite.Create(_texture, new Rect(0, 0, _width, _height), Vector2.zero, 1f);
            Vector3 firstTileCenter = floor.CellToWorld(new Vector2Int(floor.Bounds.xMin, floor.Bounds.yMin));
            _fogRenderer.transform.position = firstTileCenter - new Vector3(0.5f, 0.5f, 0f);
        }

        private void Update()
        {
            if (_floor == null || _bootstrap == null || _bootstrap.PlayerObject == null)
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }

            _timer = _updateInterval;
            Vector3 playerPosition = _bootstrap.PlayerObject.transform.position;
            UpdateSight(_floor.WorldToCell(playerPosition));
            UpdateObjects(playerPosition);
        }

        private void UpdateSight(Vector2Int playerTile)
        {
            // What was in sight last update drops back to "explored"
            foreach (int index in _visibleIndices)
            {
                _visible[index] = false;
                _pixels[index].a = _exploredAlpha;
            }

            _visibleIndices.Clear();

            foreach (Vector2Int offset in _sightOffsets)
            {
                Vector2Int tile = playerTile + offset;
                if (!IsInside(tile) || !HasLineOfSight(playerTile, tile))
                {
                    continue;
                }

                int index = tile.y * _width + tile.x;
                _visible[index] = true;
                _explored[index] = true;
                _visibleIndices.Add(index);
                _pixels[index].a = 0;
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply();
            Version++;
        }

        // Bresenham's line: steps tile by tile from 'from' toward 'to', always moving along the longer axis and
        // stepping the shorter one when the accumulated error says so. Blocked if a tile on the way isn't walkable
        // (a wall or off the floor). The start and end tiles don't count, so a wall you look at is still visible.
        private bool HasLineOfSight(Vector2Int from, Vector2Int to)
        {
            int dx = Mathf.Abs(to.x - from.x);
            int dy = Mathf.Abs(to.y - from.y);
            int stepX = from.x < to.x ? 1 : -1;
            int stepY = from.y < to.y ? 1 : -1;
            int error = dx - dy;
            int x = from.x;
            int y = from.y;

            while (x != to.x || y != to.y)
            {
                int doubled = error * 2;
                if (doubled > -dy)
                {
                    error -= dy;
                    x += stepX;
                }

                if (doubled < dx)
                {
                    error += dx;
                    y += stepY;
                }

                if ((x != to.x || y != to.y) && !_floor.IsWalkable(new Vector2Int(x, y)))
                {
                    return false;
                }
            }

            return true;
        }

        private void UpdateObjects(Vector3 playerPosition)
        {
            GameObject player = _bootstrap.PlayerObject;
            IReadOnlyList<SpriteRig2D> rigs = SpriteRig2D.Active;
            for (int i = 0; i < rigs.Count; i++)
            {
                SpriteRig2D rig = rigs[i];
                if (rig == null || rig.gameObject == player)
                {
                    continue;
                }

                Vector2Int tile = _floor.WorldToCell(rig.transform.position);
                if (!IsInside(tile))
                {
                    rig.SetHiddenByFog(false); // off the floor (e.g. the showcase room): no fog there
                    continue;
                }

                int index = tile.y * _width + tile.x;
                bool hidden = rig.IsMobile ? !_visible[index] : !_explored[index];

                if (!hidden && rig.IsMobile && IsBlendedIn(rig, playerPosition))
                {
                    hidden = true;
                }

                rig.SetHiddenByFog(hidden);
            }
        }

        // A blended-in melee spider stays unseen until the player is within its reveal radius
        private bool IsBlendedIn(SpriteRig2D rig, Vector3 playerPosition)
        {
            if (!_aiByRig.TryGetValue(rig, out FactionAI2D ai))
            {
                rig.TryGetComponent(out ai); // once per rig, then cached
                _aiByRig[rig] = ai;
            }

            return ai != null && ai.IsCamouflaged
                   && Vector2.Distance(rig.transform.position, playerPosition) > ai.CamouflageRevealRadius;
        }

        // ---------- Read-only view for the HUD's minimap (Dec 6) ----------

        /// <summary>The current floor, or null before one is generated.</summary>
        public IFloorQuery Floor => _floor;

        /// <summary>Floor size in tiles (one fog cell per tile).</summary>
        public int Width => _width;
        public int Height => _height;

        /// <summary>Goes up by one every time sight is recalculated, so the minimap redraws only when this changes.</summary>
        public int Version { get; private set; }

        /// <summary>Has the player ever seen this tile? Cells are 0-based from the floor's bottom-left.</summary>
        public bool IsExplored(int x, int y)
        {
            return _explored != null && x >= 0 && y >= 0 && x < _width && y < _height && _explored[y * _width + x];
        }

        /// <summary>Is this tile in the player's line of sight right now?</summary>
        public bool IsVisible(int x, int y)
        {
            return _visible != null && x >= 0 && y >= 0 && x < _width && y < _height && _visible[y * _width + x];
        }

        private bool IsInside(Vector2Int tile)
        {
            return tile.x >= 0 && tile.y >= 0 && tile.x < _width && tile.y < _height;
        }
    }
}

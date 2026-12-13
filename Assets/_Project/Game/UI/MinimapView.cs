using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The HUD's minimap (Chris/Claude, Dec 6): the whole floor drawn on a parchment card in the top-left corner,
    /// showing only what the fog of war says the player has explored.
    ///
    /// Drawing: one texture pixel per floor tile (Point filtering, so tiles stay crisp squares when scaled up),
    /// shown in a RawImage. Unexplored tiles are clear (the parchment shows through), explored walls are ink,
    /// explored floor is shaded, and floor in sight right now is lighter. It redraws only when FogOfWar.Version
    /// changes (FogOfWar recalculates sight every 0.1 s), not every frame.
    /// Markers: a dot for the player and one for the nearest open exit, placed with anchors as a fraction of the
    /// map (0 = left/bottom edge of the floor, 1 = right/top).
    /// Not a MonoBehaviour: HudScreen builds it and calls Update, so no scene setup is needed.
    /// </summary>
    public class MinimapView
    {
        private const float CardSize = 252f;    // the card, in the 1920 x 1080 reference space
        private const float CardBorder = 4f;
        private const float MapPadding = 10f;

        private static readonly Color32 Unexplored = new Color32(0, 0, 0, 0);
        private static readonly Color32 Wall = new Color32(0x24, 0x18, 0x2E, 255);
        private static readonly Color32 ExploredFloor = new Color32(0xC9, 0xBB, 0x9C, 255);
        private static readonly Color32 VisibleFloor = new Color32(0xF4, 0xEC, 0xDA, 255);

        private readonly FogOfWar _fog;
        private readonly ExitSpawner _exits;
        private readonly RectTransform _mapArea;
        private readonly RawImage _map;
        private readonly RectTransform _playerDot;
        private readonly RectTransform _exitDot;

        private Texture2D _texture;
        private Color32[] _pixels;
        private IFloorQuery _drawnFloor;
        private int _drawnVersion = -1;
        private Vector3 _floorOrigin;            // world position of the floor's bottom-left corner

        public MinimapView(Transform canvas, FogOfWar fog, ExitSpawner exits)
        {
            _fog = fog;
            _exits = exits;

            RectTransform card = HudArt.Frame(canvas, "Minimap", HudArt.Outline, HudArt.Vellum, CardBorder);
            Root = card.parent.gameObject;
            HudArt.PlaceTopLeft((RectTransform)card.parent, HudArt.ScreenMargin, HudArt.ScreenMargin, CardSize, CardSize);

            // The map keeps the floor's proportions inside this area (sized in Rebuild)
            _mapArea = UIKit.CreateGroup(card, "Map Area");
            UIKit.Stretch(_mapArea);
            _mapArea.offsetMin = new Vector2(MapPadding, MapPadding);
            _mapArea.offsetMax = new Vector2(-MapPadding, -MapPadding);

            GameObject mapObject = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
            mapObject.transform.SetParent(_mapArea, false);
            _map = mapObject.GetComponent<RawImage>();
            _map.raycastTarget = false;
            UIKit.Center(_map.rectTransform, Vector2.zero);

            _exitDot = CreateDot(_map.rectTransform, "Exit", new Color(0.18f, 0.71f, 0.66f, 1f), 12f);
            _playerDot = CreateDot(_map.rectTransform, "Player", HudArt.VioletInk, 10f);

            Root.SetActive(false); // shown once there's a floor to draw
        }

        public GameObject Root { get; }

        /// <summary>Called every frame by HudScreen with the player's position.</summary>
        public void Update(Vector3 playerPosition)
        {
            if (_fog == null || _fog.Floor == null || _fog.Width <= 0 || _fog.Height <= 0)
            {
                return;
            }

            if (_fog.Floor != _drawnFloor)
            {
                Rebuild(_fog.Floor);
            }

            if (_fog.Version != _drawnVersion)
            {
                _drawnVersion = _fog.Version;
                Redraw(_fog.Floor);
            }

            PlaceDot(_playerDot, playerPosition);

            LevelExit exit = _exits != null && _exits.IsExitOpen ? _exits.GetNearestExit(playerPosition) : null;
            _exitDot.gameObject.SetActive(exit != null);
            if (exit != null)
            {
                PlaceDot(_exitDot, exit.transform.position);
            }
        }

        // A new floor: new texture at the floor's size, and the map resized to keep the floor's proportions
        private void Rebuild(IFloorQuery floor)
        {
            _drawnFloor = floor;
            _drawnVersion = -1;
            int width = _fog.Width;
            int height = _fog.Height;

            if (_texture != null)
            {
                Object.Destroy(_texture);
            }

            _texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            _texture.filterMode = FilterMode.Point;
            _texture.wrapMode = TextureWrapMode.Clamp;
            _pixels = new Color32[width * height];
            _map.texture = _texture;

            // Fit inside the map area: the scale is whichever of width or height runs out of room first
            float room = CardSize - 2f * (CardBorder + MapPadding);
            float scale = Mathf.Min(room / width, room / height);
            _map.rectTransform.sizeDelta = new Vector2(width * scale, height * scale);

            // Cell (0,0)'s centre minus half a tile = the floor's bottom-left corner in the world
            _floorOrigin = floor.CellToWorld(Vector2Int.zero) - new Vector3(0.5f, 0.5f, 0f);
            Root.SetActive(true);
        }

        private void Redraw(IFloorQuery floor)
        {
            int width = _fog.Width;
            int height = _fog.Height;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Color32 pixel = Unexplored;
                    // Dec 10: tiles outside the floor's shape (an empty cell of a cave-like floor) stay blank, so
                    // the map shows the floor's real outline instead of a filled rectangle
                    if (_fog.IsExplored(x, y) && floor.IsOnFloor(new Vector2Int(x, y)))
                    {
                        // The fog only marks tiles it could see, so an explored non-walkable tile is a wall
                        if (!floor.IsWalkable(new Vector2Int(x, y)))
                        {
                            pixel = Wall;
                        }
                        else
                        {
                            pixel = _fog.IsVisible(x, y) ? VisibleFloor : ExploredFloor;
                        }
                    }

                    _pixels[y * width + x] = pixel;
                }
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply();
        }

        // Anchors are fractions of the map: a world position's place across the floor, from 0 to 1
        private void PlaceDot(RectTransform dot, Vector3 worldPosition)
        {
            float u = (worldPosition.x - _floorOrigin.x) / _fog.Width;
            float v = (worldPosition.y - _floorOrigin.y) / _fog.Height;
            Vector2 anchor = new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
            dot.anchorMin = anchor;
            dot.anchorMax = anchor;
        }

        private static RectTransform CreateDot(Transform parent, string name, Color color, float size)
        {
            Image outline = HudArt.Picture(parent, name, HudArt.Circle, HudArt.Outline);
            RectTransform rect = outline.rectTransform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size + 4f, size + 4f);
            rect.anchoredPosition = Vector2.zero;

            Image fill = HudArt.Picture(rect, "Fill", HudArt.Circle, color);
            UIKit.Stretch(fill.rectTransform);
            fill.rectTransform.offsetMin = new Vector2(2f, 2f);
            fill.rectTransform.offsetMax = new Vector2(-2f, -2f);
            return rect;
        }
    }
}

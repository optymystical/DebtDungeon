using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Shows the player where an enemy attack is about to land (Chris/Claude, Dec 6 telegraph pass).
    ///
    /// Every telegraph has two layers: a faint "area" showing the whole danger zone, and a brighter "fill" that grows
    /// from the attacker (or centre) out to the edge while the windup runs. When the fill reaches the edge, the
    /// attack lands, and the shape flashes once. So every enemy reads the same way: get out before it fills.
    ///
    /// Shapes: Circle (around a point), Cone (a slice of a circle, for cleaves), Line (a strip, for charges and
    /// straight shots) and Box (one tile, for the Undead King's eruptions).
    ///
    /// No art assets are needed: the circle and cone pictures are drawn into small textures in code the first time
    /// they're used, then reused (cached) by every later telegraph.
    /// </summary>
    public class AttackTelegraph2D : MonoBehaviour
    {
        private enum Shape
        {
            Circle,
            Cone,
            Line,
            Box
        }

        // Above floors, walls and props; below every unit (units draw at order 0 and up on Actors)
        private const string SortingLayerName = "Actors";
        private const int AreaSortingOrder = -6;
        private const int FillSortingOrder = -5;

        private const int RoundTexturePixels = 96;  // circle and cone pictures are 96 x 96
        private const float RoundRimPixels = 2.5f;  // bright edge around circles and cones
        private const int RectTexturePixels = 8;    // lines and boxes use an 8 x 8 picture, 9-sliced
        private const int RectRimPixels = 2;
        private const float RectPixelsPerUnit = 32f; // the game's PPU, so the rim stays 2 screen pixels thick
        private const float FlashSeconds = 0.1f;

        private static readonly Color AreaColor = new Color(1f, 0.22f, 0.1f, 0.4f);
        private static readonly Color FillColor = new Color(1f, 0.45f, 0.15f, 0.6f);
        private static readonly Color FlashColor = new Color(1f, 0.95f, 0.8f, 0.85f);

        // Cached pictures, built on first use. Checked with == null (not ??=) so Unity's destroyed-object check works.
        private static Sprite _circleSprite;
        private static Sprite _lineSprite;
        private static Sprite _boxSprite;
        private static readonly Dictionary<int, Sprite> _coneSprites = new Dictionary<int, Sprite>();

        private SpriteRenderer _area;
        private SpriteRenderer _fill;
        private Shape _shape;
        private Vector2 _size;         // world size of the whole shape (diameter for circles and cones)
        private float _duration;
        private float _elapsed;
        private float _flashTimer;
        private bool _isFlashing;
        private Transform _follow;
        private bool _hasFollow;

        /// <summary>Fills a circle of <paramref name="radius"/> around <paramref name="center"/>.</summary>
        public static AttackTelegraph2D Circle(Vector2 center, float radius, float duration, Transform follow = null)
        {
            float diameter = radius * 2f;
            return Create(Shape.Circle, center, Vector2.right, new Vector2(diameter, diameter), duration, follow, GetCircleSprite());
        }

        /// <summary>Fills a slice of a circle: <paramref name="angleDegrees"/> wide, centred on <paramref name="direction"/>.</summary>
        public static AttackTelegraph2D Cone(Vector2 origin, Vector2 direction, float radius, float angleDegrees, float duration, Transform follow = null)
        {
            float diameter = radius * 2f;
            return Create(Shape.Cone, origin, direction, new Vector2(diameter, diameter), duration, follow, GetConeSprite(angleDegrees));
        }

        /// <summary>Fills a strip from <paramref name="start"/> along <paramref name="direction"/>, growing away from the start.</summary>
        public static AttackTelegraph2D Line(Vector2 start, Vector2 direction, float length, float width, float duration, Transform follow = null)
        {
            return Create(Shape.Line, start, direction, new Vector2(length, width), duration, follow, GetLineSprite());
        }

        /// <summary>Fills a rectangle centred on <paramref name="center"/>, growing out from the middle.</summary>
        public static AttackTelegraph2D Box(Vector2 center, Vector2 size, float duration)
        {
            return Create(Shape.Box, center, Vector2.right, size, duration, null, GetBoxSprite());
        }

        /// <summary>Moves a telegraph that isn't following anything (e.g. the Spider Queen's shadow tracking the player).</summary>
        public void MoveTo(Vector2 position)
        {
            transform.position = position;
        }

        /// <summary>The attack landed: flash now and remove the telegraph.</summary>
        public void Complete()
        {
            if (!_isFlashing)
            {
                StartFlash();
            }
        }

        /// <summary>The attack was interrupted: remove the telegraph straight away, without the flash.</summary>
        public void Cancel()
        {
            Destroy(gameObject);
        }

        private static AttackTelegraph2D Create(Shape shape, Vector2 position, Vector2 direction, Vector2 size, float duration, Transform follow, Sprite sprite)
        {
            GameObject root = new GameObject("AttackTelegraph");
            root.transform.position = position;

            // Cones and lines are drawn pointing right (+X), so turning the object turns the shape
            Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            root.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            AttackTelegraph2D telegraph = root.AddComponent<AttackTelegraph2D>();
            telegraph.Setup(shape, size, duration, follow, sprite);
            return telegraph;
        }

        private void Setup(Shape shape, Vector2 size, float duration, Transform follow, Sprite sprite)
        {
            _shape = shape;
            _size = size;
            _duration = Mathf.Max(0.05f, duration);
            _follow = follow;
            _hasFollow = follow != null;

            _area = CreateLayer("Area", sprite, AreaColor, AreaSortingOrder);
            _fill = CreateLayer("Fill", sprite, FillColor, FillSortingOrder);

            SetLayerSize(_area, 1f);
            SetLayerSize(_fill, 0f);
        }

        private SpriteRenderer CreateLayer(string layerName, Sprite sprite, Color color, int sortingOrder)
        {
            GameObject child = new GameObject(layerName);
            child.transform.SetParent(transform, false);

            SpriteRenderer sr = child.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingLayerName = SortingLayerName;
            sr.sortingOrder = sortingOrder;

            // Lines and boxes are 9-sliced: stretching them keeps the 2-pixel rim the same thickness
            if (_shape == Shape.Line || _shape == Shape.Box)
            {
                sr.drawMode = SpriteDrawMode.Sliced;
            }

            return sr;
        }

        // progress 0..1: how much of the shape this layer covers
        private void SetLayerSize(SpriteRenderer layer, float progress)
        {
            switch (_shape)
            {
                case Shape.Circle:
                case Shape.Cone:
                    // The picture is 1 x 1 unit, so scaling by the diameter makes it full size
                    layer.transform.localScale = new Vector3(_size.x * progress, _size.y * progress, 1f);
                    break;

                case Shape.Line:
                    // Pivot is the start of the line, so only the length grows
                    layer.size = new Vector2(_size.x * progress, _size.y);
                    break;

                case Shape.Box:
                    layer.size = _size * progress;
                    break;
            }
        }

        private void LateUpdate()
        {
            if (_hasFollow)
            {
                if (_follow == null)
                {
                    Destroy(gameObject); // the attacker is gone, so the attack won't happen
                    return;
                }

                transform.position = _follow.position;
            }

            if (_isFlashing)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f)
                {
                    Destroy(gameObject);
                }

                return;
            }

            _elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(_elapsed / _duration);
            SetLayerSize(_fill, progress);

            if (progress >= 1f)
            {
                StartFlash();
            }
        }

        private void StartFlash()
        {
            _isFlashing = true;
            _flashTimer = FlashSeconds;
            SetLayerSize(_fill, 1f);
            _area.color = FlashColor;
            _fill.color = FlashColor;
        }

        // ---------- Pictures ----------

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite == null)
            {
                _circleSprite = BuildRoundSprite(360f);
            }

            return _circleSprite;
        }

        private static Sprite GetConeSprite(float angleDegrees)
        {
            int key = Mathf.Clamp(Mathf.RoundToInt(angleDegrees), 1, 360);
            if (!_coneSprites.TryGetValue(key, out Sprite sprite) || sprite == null)
            {
                sprite = BuildRoundSprite(key);
                _coneSprites[key] = sprite;
            }

            return sprite;
        }

        private static Sprite GetLineSprite()
        {
            if (_lineSprite == null)
            {
                _lineSprite = BuildRectSprite(new Vector2(0f, 0.5f)); // pivot at the left middle: the line's start
            }

            return _lineSprite;
        }

        private static Sprite GetBoxSprite()
        {
            if (_boxSprite == null)
            {
                _boxSprite = BuildRectSprite(new Vector2(0.5f, 0.5f));
            }

            return _boxSprite;
        }

        // A circle (360) or a slice of one pointing right. Each pixel is: outside (clear), rim (full white) or inside
        // (half-transparent white). The SpriteRenderer's colour tints it.
        private static Sprite BuildRoundSprite(float angleDegrees)
        {
            int size = RoundTexturePixels;
            float radius = size * 0.5f;
            float halfAngle = angleDegrees * 0.5f;
            bool isFullCircle = angleDegrees >= 359.5f;

            Color32 clear = new Color32(255, 255, 255, 0);
            Color32 rim = new Color32(255, 255, 255, 255);
            Color32 inside = new Color32(255, 255, 255, 120);
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Position of the pixel's centre, measured from the middle of the picture
                    Vector2 p = new Vector2(x + 0.5f - radius, y + 0.5f - radius);
                    float distance = p.magnitude;
                    float angleFromRight = isFullCircle ? 0f : Mathf.Abs(Vector2.SignedAngle(Vector2.right, p));

                    Color32 pixel = clear;
                    if (distance <= radius && angleFromRight <= halfAngle)
                    {
                        bool onArc = distance >= radius - RoundRimPixels;

                        // Distance to the nearer straight edge of the slice = distance * sin(angle left to the edge)
                        bool onSide = !isFullCircle
                            && distance * Mathf.Sin((halfAngle - angleFromRight) * Mathf.Deg2Rad) <= RoundRimPixels;

                        pixel = onArc || onSide ? rim : inside;
                    }

                    pixels[y * size + x] = pixel;
                }
            }

            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply();

            // pixelsPerUnit = size, so the sprite is exactly 1 x 1 world unit, pivot in the middle
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        // A small square with a rim, with a 9-slice border the width of the rim (so the rim never stretches)
        private static Sprite BuildRectSprite(Vector2 pivot)
        {
            int size = RectTexturePixels;
            Color32 rim = new Color32(255, 255, 255, 255);
            Color32 inside = new Color32(255, 255, 255, 120);
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool onEdge = x < RectRimPixels || y < RectRimPixels
                        || x >= size - RectRimPixels || y >= size - RectRimPixels;
                    pixels[y * size + x] = onEdge ? rim : inside;
                }
            }

            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply();

            Vector4 border = new Vector4(RectRimPixels, RectRimPixels, RectRimPixels, RectRimPixels);
            return Sprite.Create(texture, new Rect(0, 0, size, size), pivot, RectPixelsPerUnit, 0, SpriteMeshType.FullRect, border);
        }
    }
}

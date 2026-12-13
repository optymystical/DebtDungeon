using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The "Spellbook" HUD look (Chris/Claude, Dec 6): palette, the pixel font, framed panels, and small pixel-art
    /// sprites drawn in code (orb, ring, potion flask, coin), so the HUD needs no imported art. HudScreen and
    /// ObjectiveTracker both build from these, so they match.
    ///
    /// Sprites are drawn once into small textures with Point filtering (crisp pixels when scaled up) and cached.
    /// The checks use == null rather than ??= so Unity's "destroyed object" check works after leaving Play mode.
    /// </summary>
    public static class HudArt
    {
        // Palette, taken from the Spellbook mockup on the design canvas
        public static readonly Color Ink = Hex(0x24182E);
        public static readonly Color Outline = Hex(0x120D18);
        public static readonly Color Vellum = Hex(0xE6DCC4);
        public static readonly Color Page = Hex(0xF4ECDA);
        public static readonly Color PageShade = Hex(0xC9BB9C);
        public static readonly Color FadedInk = Hex(0xA8977A);
        public static readonly Color Violet = Hex(0x4A2E78);
        public static readonly Color VioletLight = Hex(0xB48CFF);
        public static readonly Color VioletInk = Hex(0x6B3FA0);
        public static readonly Color DarkPanel = new Color(0.07f, 0.05f, 0.09f, 0.85f);
        public static readonly Color LightText = Vellum;
        public static readonly Color Health = Hex(0xD63A5F);
        public static readonly Color Energy = Hex(0x3AB7E0);
        public static readonly Color Shroud = Hex(0xA98BFF);
        public static readonly Color Armor = Hex(0xC9CED4);
        public static readonly Color RingTrack = Hex(0x2A1F3E);
        public static readonly Color Gold = Hex(0xFFE08A);
        public static readonly Color Debt = Hex(0xFF8AA0);
        public static readonly Color Xp = Hex(0xF0CF5A);
        public static readonly Color Alarm = Hex(0x9A1F3A);

        // Action bar (Dec 10): dark slate with a gold trim, so the keys you press stand out from the parchment HUD.
        public static readonly Color BarBack = new Color(0.07f, 0.09f, 0.12f, 0.92f);
        public static readonly Color BarTrim = Hex(0xC9A24A);
        public static readonly Color SlotBack = Hex(0x0E1218);
        public static readonly Color SlotBorder = Hex(0x3A4656);
        public static readonly Color KeyChip = Hex(0xF0CF5A);
        public static readonly Color KeyChipText = Hex(0x120D18);
        public static readonly Color KeyChipEmpty = Hex(0x5A6270);
        public static readonly Color CostChip = new Color(0.04f, 0.11f, 0.16f, 0.95f);
        public static readonly Color CostText = Hex(0x7AD4FF);
        public static readonly Color NoEnergyText = Hex(0xFF6A6A);
        public static readonly Color NoEnergyTint = new Color(0.38f, 0.46f, 0.85f, 1f);
        public static readonly Color CooldownSweep = new Color(0f, 0f, 0f, 0.68f);

        // Shared layout of the top-right column, in the 1920 x 1080 reference space: the HUD's currency strip,
        // then ObjectiveTracker's card. Kept here so the two scripts line up.
        public const float ScreenMargin = 36f;
        public const float CurrencyHeight = 48f;
        public const float ObjectiveTop = ScreenMargin + CurrencyHeight + 12f;
        public const float ObjectiveWidth = 435f;
        public const float ObjectiveHeight = 104f;

        private const string FontResource = "fnt_pixelify_sans";

        private static TMP_FontAsset _font;
        private static bool _triedFont;
        private static Sprite _circle;
        private static Sprite _ring;
        private static Sprite _flask;
        private static Sprite _energyFlask;
        private static Sprite _coin;
        private static Sprite _square;

        /// <summary>
        /// The pixel font (Pixelify Sans, OFL licence) as a TextMeshPro font, built at runtime from the TTF in a
        /// Resources folder. Null if the file is missing, so callers keep TMP's default font.
        /// The default font is added as a fallback for any character the pixel font doesn't have.
        /// </summary>
        public static TMP_FontAsset Font
        {
            get
            {
                if (!_triedFont)
                {
                    _triedFont = true;
                    Font ttf = Resources.Load<Font>(FontResource);
                    if (ttf != null)
                    {
                        _font = TMP_FontAsset.CreateFontAsset(ttf);
                        if (_font != null && TMP_Settings.defaultFontAsset != null)
                        {
                            _font.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
                        }
                    }
                }

                return _font;
            }
        }

        // With "Enter Play Mode Options" (no domain reload) these statics would survive into the next play session
        // pointing at destroyed objects; Unity calls this before each session starts, so every run begins clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _font = null;
            _triedFont = false;
        }

        /// <summary>A label in the HUD font, with an optional dark outline so it reads over the dungeon floor.</summary>
        public static TextMeshProUGUI Text(Transform parent, string text, float size, TextAlignmentOptions alignment, Color color, bool outlined)
        {
            TextMeshProUGUI label = UIKit.CreateText(parent, text, size, alignment, color);
            if (Font != null)
            {
                label.font = Font;
            }

            if (outlined)
            {
                // Setting the outline gives this label its own copy of the font material; fine for a few labels
                label.outlineWidth = 0.22f;
                label.outlineColor = Outline;
            }

            return label;
        }

        /// <summary>
        /// A bordered box: an outer image in the border colour with an inner image inset by `border` pixels.
        /// Returns the inner box (put content there). Its parent (the outer box) is what you position.
        /// </summary>
        public static RectTransform Frame(Transform parent, string name, Color borderColor, Color fillColor, float border)
        {
            RectTransform outer = UIKit.CreatePanel(parent, name, borderColor);
            outer.GetComponent<Image>().raycastTarget = false;

            RectTransform inner = UIKit.CreatePanel(outer, "Fill", fillColor);
            inner.GetComponent<Image>().raycastTarget = false;
            UIKit.Stretch(inner);
            inner.offsetMin = new Vector2(border, border);
            inner.offsetMax = new Vector2(-border, -border);
            return inner;
        }

        /// <summary>Places a rect by its top-left corner, measured from its parent's top-left.</summary>
        public static void PlaceTopLeft(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        /// <summary>An Image with one of the sprites below, tinted by color.</summary>
        public static Image Picture(Transform parent, string name, Sprite sprite, Color color)
        {
            GameObject pictureObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            pictureObject.transform.SetParent(parent, false);
            Image image = pictureObject.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // ---------- Sprites ----------

        /// <summary>
        /// A filled circle, lighter at the top and darker at the bottom, with a darker rim: tinted, it looks like a
        /// glass orb of liquid. With Image.Type.Filled + FillMethod.Vertical it fills from the bottom like liquid.
        /// </summary>
        public static Sprite Circle
        {
            get
            {
                if (_circle == null)
                {
                    _circle = BuildRound(64, 0f);
                }

                return _circle;
            }
        }

        /// <summary>A ring (a circle with the middle cut out). With FillMethod.Radial360 it fills like a clock.</summary>
        public static Sprite Ring
        {
            get
            {
                if (_ring == null)
                {
                    _ring = BuildRound(128, 0.86f);
                }

                return _ring;
            }
        }

        /// <summary>The health potion: a 12 x 16 red flask ('r' liquid, 'h' highlight, 's' shade, 'g' glass, 'c' cork).</summary>
        public static Sprite Flask
        {
            get
            {
                if (_flask == null)
                {
                    _flask = BuildPixelArt(FlaskRows('r', 'h', 's'));
                }

                return _flask;
            }
        }

        /// <summary>The energy potion: the same flask in blue (Dec 10, for the second potion slot).</summary>
        public static Sprite EnergyFlask
        {
            get
            {
                if (_energyFlask == null)
                {
                    _energyFlask = BuildPixelArt(FlaskRows('b', 'l', 'n'));
                }

                return _energyFlask;
            }
        }

        /// <summary>A plain white square, for Image.Type.Filled sweeps (the cooldown clock) that need a sprite.</summary>
        public static Sprite Square
        {
            get
            {
                if (_square == null)
                {
                    Color32[] pixels = new Color32[16];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = new Color32(255, 255, 255, 255);
                    }

                    _square = MakeSprite(pixels, 4, 4);
                }

                return _square;
            }
        }

        // One flask shape, filled with the given liquid, highlight and shade codes.
        private static string[] FlaskRows(char liquid, char light, char shade)
        {
            string[] rows =
            {
                "....####....",
                "....#cc#....",
                "...######...",
                "....#gg#....",
                "....#gg#....",
                "...#gggg#...",
                "..#gggggg#..",
                ".#LLLLLLLL#.",
                "#LHHLLLLLLS#",
                "#LHLLLLLLLS#",
                "#LLLLLLLLLS#",
                "#LLLLLLLLLS#",
                "#LLLLLLLLSS#",
                ".#SLLLLLSS#.",
                "..#SSSSSS#..",
                "...######...",
            };

            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = rows[i].Replace('L', liquid).Replace('H', light).Replace('S', shade);
            }

            return rows;
        }

        public static Sprite Coin
        {
            get
            {
                if (_coin == null)
                {
                    _coin = BuildPixelArt(new[]
                    {
                        "..####..",
                        ".#yyyy#.",
                        "#yyddyy#",
                        "#ydyydy#",
                        "#ydyydy#",
                        "#yyddyy#",
                        ".#yyyy#.",
                        "..####..",
                    });
                }

                return _coin;
            }
        }

        // holeFraction 0 = solid disc; 0.86 = ring whose hole is 86% of the radius
        private static Sprite BuildRound(int size, float holeFraction)
        {
            float radius = size * 0.5f;
            float holeRadius = radius * holeFraction;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - radius;
                    float dy = y + 0.5f - radius;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);

                    Color32 pixel = new Color32(255, 255, 255, 0);
                    if (distance <= radius && distance >= holeRadius)
                    {
                        // Shade: 100% at the top, 62% at the bottom; the outer 2 px darker still (the glass rim)
                        float height = (float)y / (size - 1);
                        float shade = Mathf.Lerp(0.62f, 1f, height);
                        if (holeFraction <= 0f && distance >= radius - 2f)
                        {
                            shade *= 0.7f;
                        }

                        byte value = (byte)(255f * shade);
                        pixel = new Color32(value, value, value, 255);
                    }

                    pixels[y * size + x] = pixel;
                }
            }

            return MakeSprite(pixels, size, size);
        }

        // Rows are written top to bottom (as they look); textures store the bottom row first, hence the flip
        private static Sprite BuildPixelArt(string[] rows)
        {
            int height = rows.Length;
            int width = rows[0].Length;
            Color32[] pixels = new Color32[width * height];

            for (int row = 0; row < height; row++)
            {
                for (int x = 0; x < width; x++)
                {
                    int y = height - 1 - row;
                    pixels[y * width + x] = PixelColor(rows[row][x]);
                }
            }

            return MakeSprite(pixels, width, height);
        }

        private static Color32 PixelColor(char code)
        {
            switch (code)
            {
                case '#': return new Color32(0x12, 0x0D, 0x18, 255);
                case 'g': return new Color32(0xF4, 0xEC, 0xDA, 255);
                case 'r': return new Color32(0xD6, 0x3A, 0x5F, 255);
                case 'h': return new Color32(0xFF, 0xA8, 0xBB, 255);
                case 's': return new Color32(0x8A, 0x1E, 0x3A, 255);
                case 'b': return new Color32(0x3A, 0xB7, 0xE0, 255);
                case 'l': return new Color32(0xB8, 0xEE, 0xFF, 255);
                case 'n': return new Color32(0x1E, 0x6A, 0x9A, 255);
                case 'c': return new Color32(0xA0, 0x7A, 0x4E, 255);
                case 'y': return new Color32(0xF5, 0xC5, 0x42, 255);
                case 'd': return new Color32(0x8A, 0x62, 0x10, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        private static Sprite MakeSprite(Color32[] pixels, int width, int height)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }
    }
}

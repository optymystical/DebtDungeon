using UnityEngine;

namespace DebtDungeon.Core
{
    /// <summary>
    /// Core v1.10. A small health bar that floats above anything with a Health component (enemies, huts, bosses).
    /// Add it to the same GameObject as the Health (or a child of it); it needs no other setup.
    /// It builds its own two sprites at runtime (a dark background and a coloured fill), listens to
    /// Health.HealthChanged to resize the fill, and hides when the owner dies.
    /// By default it stays hidden until the first hit, so a room full of healthy enemies isn't covered in bars.
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldHealthBar : MonoBehaviour
    {
        private const string SortingLayerName = "FX";
        private const int BackgroundSortingOrder = 50;
        private const int FillSortingOrder = 51;

        // One white 1x1 sprite shared by every bar in the game. Tinted per renderer, stretched with localScale.
        private static Sprite s_pixelSprite;

        [Header("Size and position (world units; 1 unit = 16 px)")]
        [Tooltip("Bar width. About 1 for regular enemies, 2.5-3 for huts and bosses.")]
        [SerializeField, Min(0.1f)] private float _width = 1f;

        [Tooltip("Bar height. 0.125 = 2 px.")]
        [SerializeField, Min(0.03f)] private float _height = 0.125f;

        [Tooltip("Where the bar's centre sits, relative to this object. Raise Y for taller sprites.")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, 0.75f);

        [Header("Look")]
        [SerializeField] private Color _fillColor = new Color(0.85f, 0.2f, 0.2f, 1f);
        [SerializeField] private Color _backgroundColor = new Color(0f, 0f, 0f, 0.65f);

        [Tooltip("Hidden until the owner first loses health. Off = always shown (e.g. a boss).")]
        [SerializeField] private bool _hideUntilDamaged = true;

        private Health _health;
        private GameObject _barRoot;
        private Transform _fillTransform;
        private bool _hasBeenDamaged;

        private void Awake()
        {
            // Health is usually on the same object; GetComponentInParent also checks this object first.
            _health = GetComponentInParent<Health>();
            if (_health == null)
            {
                Debug.LogWarning($"{nameof(WorldHealthBar)} on '{name}' found no Health on itself or a parent. Disabling.", this);
                enabled = false;
                return;
            }

            BuildBar();
        }

        private void OnEnable()
        {
            if (_health == null)
            {
                return;
            }

            _health.HealthChanged += HandleHealthChanged;
            _health.Died += HandleDied;
        }

        private void OnDisable()
        {
            if (_health == null)
            {
                return;
            }

            _health.HealthChanged -= HandleHealthChanged;
            _health.Died -= HandleDied;
        }

        private void Start()
        {
            // Start runs after every Awake, so Health has set its current HP by now.
            // Something spawned already hurt (e.g. a boss at half HP) shows its bar straight away.
            Refresh(_health.CurrentHealth, _health.MaxHealth);
        }

        private void HandleHealthChanged(int current, int max)
        {
            Refresh(current, max);
        }

        private void HandleDied(KillInfo kill)
        {
            // The owning module decides when the object is destroyed (often after a short delay),
            // so hide the bar right away rather than leave an empty bar on a corpse.
            _barRoot.SetActive(false);
        }

        private void Refresh(int current, int max)
        {
            if (!_health.IsAlive)
            {
                _barRoot.SetActive(false);
                return;
            }

            float fraction = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;

            if (fraction < 1f)
            {
                _hasBeenDamaged = true;
            }

            _barRoot.SetActive(!_hideUntilDamaged || _hasBeenDamaged);

            // The fill is anchored on the left edge: shrink its width, then shift its centre left
            // by half of what was lost, so it empties from right to left.
            float fillWidth = _width * fraction;
            _fillTransform.localScale = new Vector3(fillWidth, _height, 1f);
            _fillTransform.localPosition = new Vector3((fillWidth - _width) * 0.5f, 0f, 0f);
        }

        /// <summary>Creates "Health Bar" > "Background" + "Fill" as children, with SpriteRenderers on the FX layer.</summary>
        private void BuildBar()
        {
            _barRoot = new GameObject("Health Bar");
            _barRoot.transform.SetParent(transform, false);
            _barRoot.transform.localPosition = _offset;

            Transform background = CreateQuad("Background", _backgroundColor, BackgroundSortingOrder);
            background.localScale = new Vector3(_width, _height, 1f);

            _fillTransform = CreateQuad("Fill", _fillColor, FillSortingOrder);
            _fillTransform.localScale = new Vector3(_width, _height, 1f);

            _barRoot.SetActive(!_hideUntilDamaged);
        }

        private Transform CreateQuad(string objectName, Color color, int sortingOrder)
        {
            GameObject quad = new GameObject(objectName);
            quad.transform.SetParent(_barRoot.transform, false);

            SpriteRenderer spriteRenderer = quad.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = GetPixelSprite();
            spriteRenderer.color = color;
            spriteRenderer.sortingLayerName = SortingLayerName;
            spriteRenderer.sortingOrder = sortingOrder;
            return quad.transform;
        }

        /// <summary>
        /// Makes the shared 1x1 white sprite the first time a bar needs it. Pixels-per-unit is 1, so
        /// a localScale of (1, 0.125) gives exactly a 1 x 0.125 unit rectangle. Point filtering keeps edges sharp.
        /// </summary>
        private static Sprite GetPixelSprite()
        {
            if (s_pixelSprite != null)
            {
                return s_pixelSprite;
            }

            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            texture.filterMode = FilterMode.Point;
            texture.hideFlags = HideFlags.HideAndDontSave;

            s_pixelSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            s_pixelSprite.name = "WorldHealthBar Pixel";
            s_pixelSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_pixelSprite;
        }
    }
}

using DebtDungeon.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// A line at the top-centre of the HUD that always says what to do next, plus an arrow on the screen edge
    /// that points to the nearest open exit while it's off screen.
    /// Before any exit opens: "Destroy a goblin or spider hut to open an exit".
    /// After: which hut fell (or how many exits are open) and how far away the nearest exit is, in tiles
    /// (1 world unit = 1 tile). Listens to ExitSpawner.ExitOpened and ExitsCleared and asks ExitSpawner for the
    /// nearest exit, so it never has to search the scene. A new floor puts it back to the first message.
    /// Below it, a raid alert appears for a few seconds when Core's GameEvents.RaidStarted fires (Larry's director
    /// raises it as a raid party sets off), in the raiding faction's colour, with a warning if it's heading your way.
    /// Put it on the GameManager's object in the Main scene, next to ExitSpawner, PlayerBootstrap and HudScreen.
    /// </summary>
    [DisallowMultipleComponent]
    public class ObjectiveTracker : MonoBehaviour
    {
        private const string FindExitText = "Destroy a goblin or spider hut to open an exit";

        // How far in from each screen edge the arrow sits, as a fraction of the screen (viewport units).
        // The same margin decides when the exit counts as "on screen" and the arrow hides.
        private const float EdgeMargin = 0.06f;
        private const float ArrowSize = 48f;
        private const int ArrowTexturePixels = 32;

        // Raid alert: how long it stays up, and how close (in tiles) the raid's target must be to the player
        // for the "heading your way" warning.
        private const float RaidAlertSeconds = 5f;
        private const float NearbyRaidTiles = 20f;

        // Faction colours from the art direction: goblins green, spiders purple, undead bone white.
        private static readonly Color GoblinColor = new Color(0.55f, 0.85f, 0.3f, 1f);
        private static readonly Color SpiderColor = new Color(0.78f, 0.55f, 0.98f, 1f);
        private static readonly Color UndeadColor = new Color(0.88f, 0.85f, 0.72f, 1f);

        [Tooltip("Leave empty to use the ExitSpawner on this object.")]
        [SerializeField] private ExitSpawner _exitSpawner;

        [Tooltip("Leave empty to use the PlayerBootstrap on this object.")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        private GameObject _root;
        private TextMeshProUGUI _objectiveText;
        private RectTransform _arrow;
        private Camera _camera;
        private string _fallenHutName;     // the faction of the first hut that fell, for the one-exit message
        private int _lastDistance = -1;    // the text is only rebuilt when this or the exit count changes
        private int _lastExitCount = -1;

        private GameObject _raidBanner;
        private TextMeshProUGUI _raidText;
        private float _raidHideTime;       // Time.time when the raid alert hides (game time, so pausing holds it)

        private void Awake()
        {
            if (_exitSpawner == null)
            {
                _exitSpawner = GetComponent<ExitSpawner>();
            }

            if (_bootstrap == null)
            {
                _bootstrap = GetComponent<PlayerBootstrap>();
            }

            Build();
            _objectiveText.text = FindExitText;
            _arrow.gameObject.SetActive(false);
            _raidBanner.SetActive(false);
        }

        private void OnEnable()
        {
            GameEvents.GameStateChanged += OnGameStateChanged;
            GameEvents.RaidStarted += OnRaidStarted;
            if (_exitSpawner != null)
            {
                _exitSpawner.ExitOpened += OnExitOpened;
                _exitSpawner.ExitsCleared += OnExitsCleared;
            }
        }

        private void OnDisable()
        {
            GameEvents.GameStateChanged -= OnGameStateChanged;
            GameEvents.RaidStarted -= OnRaidStarted;
            if (_exitSpawner != null)
            {
                _exitSpawner.ExitOpened -= OnExitOpened;
                _exitSpawner.ExitsCleared -= OnExitsCleared;
            }
        }

        private void Start()
        {
            if (_exitSpawner == null)
            {
                Debug.LogWarning("ObjectiveTracker found no ExitSpawner, so it can't point to the exit.", this);
            }

            // Cinemachine moves the Main Camera; it exists by Start. Looked up once, not every frame.
            _camera = Camera.main;
        }

        // Same rule as the HUD: hidden behind the death and results screens.
        private void OnGameStateChanged(GameState previous, GameState current)
        {
            _root.SetActive(current != GameState.Dead && current != GameState.Won);
        }

        private void OnExitOpened(Faction faction, LevelExit exit)
        {
            // Only the first exit's faction is named; once a second opens, the text counts exits instead.
            if (_exitSpawner.OpenExitCount == 1)
            {
                _fallenHutName = faction == Faction.Spider ? "spider" : "goblin";
            }

            _lastDistance = -1; // forces the text to be written on the next frame
        }

        // A new floor: no exits yet, so back to the first message and no arrow.
        private void OnExitsCleared()
        {
            _objectiveText.text = FindExitText;
            _arrow.gameObject.SetActive(false);
            _lastDistance = -1;
            _lastExitCount = -1;
            _raidBanner.SetActive(false); // the old floor's raids are gone with it
        }

        // A raid party set off. Shows the alert, or restarts its timer if another raid starts while it's up.
        private void OnRaidStarted(Faction raider, Vector3 targetPosition)
        {
            bool headingForPlayer = false;
            if (_bootstrap != null && _bootstrap.PlayerObject != null)
            {
                Vector2 playerPosition = _bootstrap.PlayerObject.transform.position;
                headingForPlayer = Vector2.Distance(playerPosition, targetPosition) <= NearbyRaidTiles;
            }

            string raiderName = GetRaiderName(raider);
            _raidText.text = headingForPlayer
                ? $"A {raiderName} raid is heading your way!"
                : $"A {raiderName} raid is on the march!";
            _raidText.color = GetFactionColor(raider);

            _raidBanner.SetActive(true);
            _raidHideTime = Time.time + RaidAlertSeconds;
        }

        // Hides the raid alert once its time is up. Runs before the exit checks so it works with no exit open.
        private void UpdateRaidAlert()
        {
            if (_raidBanner.activeSelf && Time.time >= _raidHideTime)
            {
                _raidBanner.SetActive(false);
            }
        }

        // Play-mode tests before Larry's director raises the event: right-click this component's header.
        [ContextMenu("Debug: Pretend A Goblin Raid Started Far Away")]
        private void DebugRaidFar()
        {
            GameEvents.RaiseRaidStarted(Faction.Goblin, new Vector3(9999f, 9999f, 0f));
        }

        [ContextMenu("Debug: Pretend A Spider Raid Is Heading For The Player")]
        private void DebugRaidNear()
        {
            Vector3 target = _bootstrap != null && _bootstrap.PlayerObject != null
                ? _bootstrap.PlayerObject.transform.position
                : Vector3.zero;
            GameEvents.RaiseRaidStarted(Faction.Spider, target);
        }

        private static string GetRaiderName(Faction faction)
        {
            switch (faction)
            {
                case Faction.Goblin: return "goblin";
                case Faction.Spider: return "spider";
                case Faction.Undead: return "undead";
                default: return "enemy";
            }
        }

        private static Color GetFactionColor(Faction faction)
        {
            switch (faction)
            {
                case Faction.Goblin: return GoblinColor;
                case Faction.Spider: return SpiderColor;
                case Faction.Undead: return UndeadColor;
                default: return UIKit.WarningText;
            }
        }

        // LateUpdate: runs after movement, so the arrow uses this frame's player and camera positions.
        private void LateUpdate()
        {
            UpdateRaidAlert();

            if (_exitSpawner == null || !_exitSpawner.IsExitOpen)
            {
                return;
            }

            if (_bootstrap == null || _bootstrap.PlayerObject == null)
            {
                return;
            }

            // Asked every frame because the player moves: the nearest of two exits can change as they walk.
            Vector3 playerPosition = _bootstrap.PlayerObject.transform.position;
            LevelExit nearest = _exitSpawner.GetNearestExit(playerPosition);
            if (nearest == null)
            {
                return;
            }

            UpdateObjectiveText(playerPosition, nearest.transform.position);
            UpdateArrow(nearest.transform.position);
        }

        private void UpdateObjectiveText(Vector2 playerPosition, Vector2 exitPosition)
        {
            int distance = Mathf.RoundToInt(Vector2.Distance(playerPosition, exitPosition));
            int exitCount = _exitSpawner.OpenExitCount;

            // Only rebuild the string when the whole-tile distance or the number of exits changes, not every frame.
            if (distance == _lastDistance && exitCount == _lastExitCount)
            {
                return;
            }

            _lastDistance = distance;
            _lastExitCount = exitCount;

            if (exitCount == 1)
            {
                _objectiveText.text = $"A {_fallenHutName} hut fell. Reach the exit: {distance} tiles away";
            }
            else
            {
                _objectiveText.text = $"{exitCount} exits open. Nearest: {distance} tiles away";
            }
        }

        private void UpdateArrow(Vector3 exitPosition)
        {
            if (_camera == null)
            {
                return;
            }

            // Viewport space: (0,0) is the bottom-left of the screen, (1,1) the top-right.
            Vector3 viewport = _camera.WorldToViewportPoint(exitPosition);
            bool onScreen = viewport.x >= EdgeMargin && viewport.x <= 1f - EdgeMargin &&
                            viewport.y >= EdgeMargin && viewport.y <= 1f - EdgeMargin;

            if (_arrow.gameObject.activeSelf == onScreen)
            {
                _arrow.gameObject.SetActive(!onScreen);
            }

            if (onScreen)
            {
                return;
            }

            // Direction from the screen centre to the exit. Dividing by the larger of |x| and |y| (relative to
            // the space left inside the margin) pushes the point back onto the margin rectangle, so the arrow
            // slides along the screen edge instead of leaving it.
            Vector2 fromCentre = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
            float limit = 0.5f - EdgeMargin;
            float overshoot = Mathf.Max(Mathf.Abs(fromCentre.x), Mathf.Abs(fromCentre.y)) / limit;
            Vector2 edgePoint = new Vector2(0.5f, 0.5f) + fromCentre / overshoot;

            // Viewport and anchor coordinates are both 0-1 across the screen, so the point can be used as anchors.
            _arrow.anchorMin = edgePoint;
            _arrow.anchorMax = edgePoint;

            // The angle is worked out in pixels: on a wide screen one viewport unit across is longer than one up.
            float angle = Mathf.Atan2(fromCentre.y * Screen.height, fromCentre.x * Screen.width) * Mathf.Rad2Deg;
            _arrow.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void Build()
        {
            // Sorting order 1: drawn over the HUD (0), under the menus.
            Canvas canvas = UIKit.CreateCanvas(transform, "Objective Canvas", 1);
            _root = canvas.gameObject;

            // Top-centre, inside the safe area (5% down from the top edge), clear of the HUD's top-left block.
            RectTransform banner = UIKit.CreatePanel(canvas.transform, "Objective", new Color(0f, 0f, 0f, 0.6f));
            banner.anchorMin = new Vector2(0.5f, 0.95f);
            banner.anchorMax = new Vector2(0.5f, 0.95f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.anchoredPosition = Vector2.zero;
            banner.sizeDelta = new Vector2(760f, 48f);

            _objectiveText = UIKit.CreateText(banner, string.Empty, 26f, TextAlignmentOptions.Center, UIKit.Accent);
            UIKit.Stretch(_objectiveText.rectTransform);
            UIKit.FitText(_objectiveText, 18f);

            // Raid alert: a second, reddish strip just under the objective banner.
            RectTransform raidBanner = UIKit.CreatePanel(canvas.transform, "Raid Alert", new Color(0.3f, 0.05f, 0.05f, 0.75f));
            raidBanner.anchorMin = new Vector2(0.5f, 0.95f);
            raidBanner.anchorMax = new Vector2(0.5f, 0.95f);
            raidBanner.pivot = new Vector2(0.5f, 1f);
            raidBanner.anchoredPosition = new Vector2(0f, -56f);
            raidBanner.sizeDelta = new Vector2(760f, 44f);
            _raidBanner = raidBanner.gameObject;

            _raidText = UIKit.CreateText(raidBanner, string.Empty, 24f, TextAlignmentOptions.Center, UIKit.WarningText);
            UIKit.Stretch(_raidText.rectTransform);
            UIKit.FitText(_raidText, 16f);

            // The arrow is an Image whose position is set with anchors in UpdateArrow; its pivot is its centre,
            // so it rotates in place.
            GameObject arrowObject = new GameObject("Exit Arrow", typeof(RectTransform), typeof(Image));
            arrowObject.transform.SetParent(canvas.transform, false);
            _arrow = (RectTransform)arrowObject.transform;
            _arrow.pivot = new Vector2(0.5f, 0.5f);
            _arrow.sizeDelta = new Vector2(ArrowSize, ArrowSize);
            _arrow.anchoredPosition = Vector2.zero;

            Image arrowImage = arrowObject.GetComponent<Image>();
            arrowImage.sprite = CreateArrowSprite();
            arrowImage.color = UIKit.Accent;
            arrowImage.raycastTarget = false;
        }

        /// <summary>
        /// Placeholder art made in code: a white triangle pointing right (+X), so a rotation of 0 points right
        /// and the Image's color tints it. Swapped for a real sprite in the art pass.
        /// </summary>
        private static Sprite CreateArrowSprite()
        {
            int size = ArrowTexturePixels;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;

            float middle = (size - 1) * 0.5f;
            for (int x = 0; x < size; x++)
            {
                // The triangle is full height on the left edge and narrows to a point on the right edge.
                float halfHeight = (size - 1 - x) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    bool inside = Mathf.Abs(y - middle) <= halfHeight;
                    texture.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }

            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}

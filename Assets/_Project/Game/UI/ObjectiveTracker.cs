using DebtDungeon.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// A parchment card in the HUD's top-right column (Spellbook style, Dec 6; it was a line at the top centre)
    /// that always says what to do next, plus an arrow on the screen edge
    /// that points to the nearest open exit while it's off screen.
    /// Before any exit opens: "Destroy an enemy camp's spawner to open an exit" (Dec 9: was "a goblin or spider hut";
    /// huts are side structures since Core v1.17, and only main structures open an exit).
    /// After: which hut fell (or how many exits are open) and how far away the nearest exit is, in tiles
    /// (1 world unit = 1 tile). Listens to ExitSpawner.ExitOpened and ExitsCleared and asks ExitSpawner for the
    /// nearest exit, so it never has to search the scene. A new floor puts it back to the first message.
    /// At the top centre, a raid alert appears for a few seconds when Core's GameEvents.RaidStarted fires (Larry's
    /// director raises it as a raid party sets off), marked in the raiding faction's colour, with a warning if
    /// it's heading your way.
    /// Put it on the GameManager's object in the Main scene, next to ExitSpawner, PlayerBootstrap and HudScreen.
    /// </summary>
    [DisallowMultipleComponent]
    public class ObjectiveTracker : MonoBehaviour
    {
        private const string FindExitText = "Destroy an enemy camp's spawner to open an exit. Escape with gold to pay your debt.";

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
        private Image _raidMarker;         // small square in the raiding faction's colour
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
                _fallenHutName = GetRaiderName(faction); // goblin / spider / undead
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
            _raidMarker.color = GetFactionColor(raider);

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
                _objectiveText.text = $"A {_fallenHutName} camp fell. Reach the exit: {distance} tiles away";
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

            // Spellbook HUD (Dec 6): the objective is a parchment card in the top-right column, between the HUD's
            // currency strip and its points tag (HudArt keeps the column's measurements so the two line up).
            RectTransform card = HudArt.Frame(canvas.transform, "Objective", HudArt.Outline, HudArt.Vellum, 4f);
            RectTransform cardOuter = (RectTransform)card.parent;
            cardOuter.anchorMin = new Vector2(1f, 1f);
            cardOuter.anchorMax = new Vector2(1f, 1f);
            cardOuter.pivot = new Vector2(1f, 1f);
            cardOuter.anchoredPosition = new Vector2(-HudArt.ScreenMargin, -HudArt.ObjectiveTop);
            cardOuter.sizeDelta = new Vector2(HudArt.ObjectiveWidth, HudArt.ObjectiveHeight);

            TextMeshProUGUI heading = HudArt.Text(card, "OBJECTIVE", 15f, TextAlignmentOptions.TopLeft, HudArt.VioletInk, false);
            UIKit.Stretch(heading.rectTransform);
            heading.rectTransform.offsetMin = new Vector2(14f, 8f);
            heading.rectTransform.offsetMax = new Vector2(-14f, -8f);

            _objectiveText = HudArt.Text(card, string.Empty, 22f, TextAlignmentOptions.TopLeft, HudArt.Ink, false);
            UIKit.Stretch(_objectiveText.rectTransform);
            _objectiveText.rectTransform.offsetMin = new Vector2(14f, 8f);
            _objectiveText.rectTransform.offsetMax = new Vector2(-14f, -30f);
            UIKit.FitText(_objectiveText, 15f);

            // Raid alert: a parchment banner at the top centre. Crimson ink, with a square in the raiders' colour
            // (faction colours like light green can't be read as text on parchment).
            RectTransform banner = HudArt.Frame(canvas.transform, "Raid Alert", HudArt.Outline, HudArt.Vellum, 4f);
            RectTransform bannerOuter = (RectTransform)banner.parent;
            bannerOuter.anchorMin = new Vector2(0.5f, 1f);
            bannerOuter.anchorMax = new Vector2(0.5f, 1f);
            bannerOuter.pivot = new Vector2(0.5f, 1f);
            bannerOuter.anchoredPosition = new Vector2(0f, -HudArt.ScreenMargin);
            bannerOuter.sizeDelta = new Vector2(640f, 54f);
            _raidBanner = bannerOuter.gameObject;

            RectTransform marker = HudArt.Frame(banner, "Faction Marker", HudArt.Outline, UIKit.WarningText, 3f);
            RectTransform markerOuter = (RectTransform)marker.parent;
            markerOuter.anchorMin = new Vector2(0f, 0.5f);
            markerOuter.anchorMax = new Vector2(0f, 0.5f);
            markerOuter.pivot = new Vector2(0f, 0.5f);
            markerOuter.anchoredPosition = new Vector2(16f, 0f);
            markerOuter.sizeDelta = new Vector2(22f, 22f);
            _raidMarker = marker.GetComponent<Image>();

            _raidText = HudArt.Text(banner, string.Empty, 24f, TextAlignmentOptions.Center, HudArt.Alarm, false);
            UIKit.Stretch(_raidText.rectTransform);
            _raidText.rectTransform.offsetMin = new Vector2(46f, 0f);
            _raidText.rectTransform.offsetMax = new Vector2(-16f, 0f);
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
            arrowImage.color = HudArt.VioletLight;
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

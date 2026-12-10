using DebtDungeon.Core;
using DebtDungeon.Player;
using DebtDungeon.Progression;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The in-game HUD, "Spellbook" style (Chris/Claude, Dec 6; mockup: Magic B on the HUD design canvas).
    /// - Bottom centre: a long, low spellbook holding the ability slots (Shift, Q, 1–2 on the left page, 3–5 and the
    ///   potion on the right), with a health orb on its left and an energy orb on its right. The ring round the
    ///   health orb is the defense: violet Shroud for Magic, steel Armor for Martial. Under the book, a nameplate
    ///   (name, level, XP); above it, the status badges (Slowed, Poisoned, In combat).
    /// - Top left: the minimap (MinimapView), drawn from FogOfWar's explored tiles.
    /// - Top right: floor, gold and debt; under that ObjectiveTracker's objective card.
    ///   (Dec 9: the "points waiting" tag is gone; the level-up banner from LevelUpFeedback says when a skill point is
    ///   ready, and stats grow on their own.)
    /// - Dec 9 (playtest: "the HUD covers incoming enemies"): everything at the bottom sits in one group that is
    ///   scaled by _bottomHudScale around the bottom-centre of the screen, so it shrinks as a unit.
    /// Same data as before: health, defense, XP from Progression; energy from PlayerEnergy (orb hides without it);
    /// abilities from AbilityRunner; potions from HealthPotions; debt from DebtLedger; gold from RunStatsTracker.
    /// Values are read every frame, but text is only rewritten when something changed.
    /// Put it on the GameManager's object in the Main scene, next to PlayerBootstrap and RunStatsTracker.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudScreen : MonoBehaviour
    {
        private static readonly Color SlowedColor = new Color(0.45f, 0.7f, 1f, 1f);
        private static readonly Color PoisonedColor = new Color(0.55f, 0.9f, 0.35f, 1f);
        private static readonly Color CombatColor = new Color(0.95f, 0.55f, 0.4f, 1f);
        private static readonly Color NoEnergyFlashColor = new Color(0.85f, 0.15f, 0.15f, 1f);
        private static readonly Color ReadyFlashColor = Color.white;

        // Spellbook geometry, in the canvas's 1920 x 1080 reference pixels
        // (Dec 6, second pass: smaller and longer, with the nameplate underneath)
        private const float SlotSize = 66f;
        private const float SlotGap = 30f;
        private const float SpineGap = 96f;      // extra space between the two pages
        private const float PagePaddingX = 64f;
        private const float PagePaddingTop = 12f;
        private const float PagePaddingBottom = 32f;  // room for each ability's name under its slot
        private const float BookBorder = 5f;
        private const float BookBottom = 58f;    // leaves room for the nameplate underneath
        private const float OrbSize = 170f;
        private const float OrbOverlap = 18f;    // the orbs tuck slightly over the book's edges
        private const float OrbBottom = 34f;
        private const float NameplateBottom = 12f;
        private const float XpBarWidth = 360f;

        [Tooltip("Leave empty to use the PlayerBootstrap on this object.")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        [Tooltip("Leave empty to use the RunStatsTracker on this object.")]
        [SerializeField] private RunStatsTracker _stats;

        [Tooltip("Size of the spellbook, orbs, nameplate and badges at the bottom (1 = the Dec 6 size). Playtest: smaller, " +
                 "so enemies coming from below stay visible.")]
        [SerializeField, Range(0.5f, 1f)] private float _bottomHudScale = 0.78f;

        private GameObject _root;

        // Top left
        private MinimapView _minimap;

        // Nameplate (under the book) and badges (above it)
        private TextMeshProUGUI _nameText;
        private TextMeshProUGUI _levelText;
        private RectTransform _xpFill;
        private TextMeshProUGUI _xpText;
        private GameObject _slowedBadge;
        private GameObject _poisonedBadge;
        private GameObject _combatBadge;

        // Top right
        private TextMeshProUGUI _floorText;
        private TextMeshProUGUI _goldText;
        private GameObject _debtLabel;
        private TextMeshProUGUI _debtText;

        // Bottom
        private OrbView _healthOrb;
        private OrbView _energyOrb;
        private Image _defenseRing;
        private TextMeshProUGUI _healthCaption;
        private TextMeshProUGUI _energyCaption;
        private GameObject _abilityBar;
        private AbilitySlotView[] _abilitySlots;
        private PotionSlotView _potionSlot;

        // Found once on the spawned player (Game may reference Player). Any can be missing on a test prefab.
        private StatusEffects _statusEffects;
        private PlayerEnergy _energy;
        private AbilityRunner _abilityRunner;
        private Potions _potions;
        private ICombatState _combatState;
        private bool _hasLookedForPlayerParts;

        private string _lastName;
        private int _lastLevel = -1;
        private int _lastDepth = -1;
        private int _lastGold = -1;
        private int _lastDebt = -1;
        private int _lastXp = -1;
        private string _lastHealthCaption;
        private int _lastEnergyCurrent = -1;
        private int _lastEnergyMax = -1;

        private void Awake()
        {
            if (_bootstrap == null)
            {
                _bootstrap = GetComponent<PlayerBootstrap>();
            }

            if (_stats == null)
            {
                _stats = GetComponent<RunStatsTracker>();
            }

            Build();

            // The level-up banner and burst (Dec 9) live on this object too; added here so the Main scene needs no
            // extra setup. It finds this HUD's canvas through BannerParent.
            if (!TryGetComponent(out LevelUpFeedback _))
            {
                gameObject.AddComponent<LevelUpFeedback>();
            }

            // FogOfWar and ExitSpawner live on this same GameManager object; either may be missing in a test scene
            _minimap = new MinimapView(_root.transform, GetComponent<FogOfWar>(), GetComponent<ExitSpawner>());
        }

        private void OnEnable()
        {
            GameEvents.GameStateChanged += OnGameStateChanged;
        }

        private void OnDisable()
        {
            GameEvents.GameStateChanged -= OnGameStateChanged;
        }

        private void OnDestroy()
        {
            // The player can be destroyed first (scene change); a destroyed runner compares equal to null, and
            // its events go with it, so there's nothing left to unsubscribe from then.
            if (_abilityRunner != null)
            {
                _abilityRunner.AbilityReady -= OnAbilityReady;
                _abilityRunner.InsufficientEnergy -= OnInsufficientEnergy;
            }
        }

        // Matthew's AbilityRunner events (slot 1–5, 6 for Q, 7 for Shift). A short flash on that slot.
        private void OnAbilityReady(int slotNumber)
        {
            FlashSlot(slotNumber, ReadyFlashColor);
        }

        private void OnInsufficientEnergy(int slotNumber)
        {
            FlashSlot(slotNumber, NoEnergyFlashColor);
        }

        private void FlashSlot(int slotNumber, Color color)
        {
            foreach (AbilitySlotView slot in _abilitySlots)
            {
                if (slot.SlotNumber == slotNumber)
                {
                    slot.Flash(color);
                    return;
                }
            }
        }

        // Hidden behind the end screens; stays visible (dimmed by the backdrop) while paused.
        private void OnGameStateChanged(GameState previous, GameState current)
        {
            _root.SetActive(current != GameState.Dead && current != GameState.Won);
        }

        private void Update()
        {
            if (_bootstrap == null || _bootstrap.Character == null)
            {
                return;
            }

            CharacterData character = _bootstrap.Character;
            CharacterProgress progress = character.Progress;

            FindPlayerParts();
            UpdateNameAndLevel(character.Name, progress.Level);
            UpdateXp(progress);
            UpdateTopRight();
            UpdateHealthAndDefense();
            UpdateEnergy();
            UpdateStatusBadges();
            UpdateAbilityBar();

            if (_bootstrap.PlayerObject != null)
            {
                _minimap.Update(_bootstrap.PlayerObject.transform.position);
            }
        }

        // PlayerBootstrap spawns the player in its Awake, so it exists by the first Update; look only once.
        private void FindPlayerParts()
        {
            if (_hasLookedForPlayerParts || _bootstrap.PlayerObject == null)
            {
                return;
            }

            _hasLookedForPlayerParts = true;
            _statusEffects = _bootstrap.PlayerObject.GetComponent<StatusEffects>();
            _combatState = _bootstrap.PlayerObject.GetComponent<ICombatState>();
            _energy = _bootstrap.PlayerObject.GetComponent<PlayerEnergy>();
            _abilityRunner = _bootstrap.PlayerObject.GetComponent<AbilityRunner>();
            _potions = _bootstrap.PlayerObject.GetComponent<Potions>();

            if (_abilityRunner != null)
            {
                _abilityRunner.AbilityReady += OnAbilityReady;
                _abilityRunner.InsufficientEnergy += OnInsufficientEnergy;
            }
        }

        private void UpdateNameAndLevel(string characterName, int level)
        {
            if (characterName == _lastName && level == _lastLevel)
            {
                return;
            }

            _lastName = characterName;
            _lastLevel = level;
            _nameText.text = characterName;
            _levelText.text = $"LV {level}";
            // The nameplate is a layout row, so the tag and XP bar move over by themselves when the name's width changes
        }

        private void UpdateXp(CharacterProgress progress)
        {
            int xpKey = progress.IsMaxLevel ? int.MaxValue : progress.CurrentXp;
            if (xpKey == _lastXp)
            {
                return;
            }

            _lastXp = xpKey;
            if (progress.IsMaxLevel)
            {
                _xpFill.anchorMax = Vector2.one;
                _xpText.text = "XP MAX";
                return;
            }

            float fraction = progress.XpToNextLevel > 0 ? Mathf.Clamp01((float)progress.CurrentXp / progress.XpToNextLevel) : 0f;
            _xpFill.anchorMax = new Vector2(fraction, 1f);
            _xpText.text = $"XP {progress.CurrentXp}/{progress.XpToNextLevel}";
        }

        private void UpdateTopRight()
        {
            // RunSession.Depth goes up when Greg's FloorBootstrap builds the next floor in place.
            if (RunSession.Depth != _lastDepth)
            {
                _lastDepth = RunSession.Depth;
                _floorText.text = $"FLOOR {_lastDepth}/{RunSession.FloorsPerRun}";
            }

            int gold = _stats != null ? _stats.Gold : 0;
            if (gold != _lastGold)
            {
                _lastGold = gold;
                _goldText.text = gold.ToString();
            }

            // Read every frame like gold (text only rewritten on a change); simpler than subscribing to DebtChanged.
            int debt = DebtLedger.Debt;
            if (debt != _lastDebt)
            {
                _lastDebt = debt;
                bool showDebt = DebtLedger.HasSave;
                _debtLabel.SetActive(showDebt);
                _debtText.gameObject.SetActive(showDebt);
                _debtText.text = showDebt ? DebtLedger.Format(debt) : string.Empty;
            }

        }

        // Health fills the left orb; Armor or Shroud fills the ring round it (hidden if the player has neither).
        private void UpdateHealthAndDefense()
        {
            Health health = _bootstrap.PlayerHealth;
            if (health == null)
            {
                return;
            }

            _healthOrb.Set(health.CurrentHealth, health.MaxHealth);

            PlayerDefenses defenses = _bootstrap.Defenses;
            EquipmentAbsorber absorber = null;
            string defenseName = string.Empty;
            Color ringColor = HudArt.Armor;

            if (defenses != null && defenses.Armor != null)
            {
                absorber = defenses.Armor;
                defenseName = "ARMOR";
            }
            else if (defenses != null && defenses.Shroud != null)
            {
                absorber = defenses.Shroud;
                defenseName = "SHROUD";
                ringColor = HudArt.Shroud;
            }

            bool hasDefense = absorber != null;
            if (_defenseRing.gameObject.activeSelf != hasDefense)
            {
                _defenseRing.gameObject.SetActive(hasDefense);
            }

            string caption = $"HEALTH {health.CurrentHealth}/{health.MaxHealth}";
            if (hasDefense)
            {
                _defenseRing.color = ringColor;
                _defenseRing.fillAmount = absorber.MaxDurability > 0
                    ? Mathf.Clamp01((float)absorber.CurrentDurability / absorber.MaxDurability)
                    : 0f;
                caption += $" · {defenseName} {absorber.CurrentDurability}/{absorber.MaxDurability}";
            }

            // Compare strings so the caption is only rebuilt in TextMeshPro when a number actually changed
            if (caption != _lastHealthCaption)
            {
                _lastHealthCaption = caption;
                _healthCaption.text = caption;
            }
        }

        private void UpdateEnergy()
        {
            bool hasEnergy = _energy != null;
            if (_energyOrb.Root.activeSelf != hasEnergy)
            {
                _energyOrb.Root.SetActive(hasEnergy);
                _energyCaption.gameObject.SetActive(hasEnergy);
            }

            if (!hasEnergy)
            {
                return;
            }

            _energyOrb.Set(_energy.CurrentEnergy, _energy.MaxEnergy);
            if (_energy.CurrentEnergy != _lastEnergyCurrent || _energy.MaxEnergy != _lastEnergyMax)
            {
                _lastEnergyCurrent = _energy.CurrentEnergy;
                _lastEnergyMax = _energy.MaxEnergy;
                _energyCaption.text = $"ENERGY {_lastEnergyCurrent}/{_lastEnergyMax}";
            }
        }

        private void UpdateStatusBadges()
        {
            SetActiveIfChanged(_slowedBadge, _statusEffects != null && _statusEffects.IsSlowed);
            SetActiveIfChanged(_poisonedBadge, _statusEffects != null && _statusEffects.IsPoisoned);
            SetActiveIfChanged(_combatBadge, _combatState != null && _combatState.InCombat);
        }

        private void UpdateAbilityBar()
        {
            bool hasRunner = _abilityRunner != null;
            if (_abilityBar.activeSelf != hasRunner)
            {
                _abilityBar.SetActive(hasRunner);
            }

            if (!hasRunner)
            {
                return;
            }

            int energy = _energy != null ? _energy.CurrentEnergy : int.MaxValue;
            foreach (AbilitySlotView slot in _abilitySlots)
            {
                AbilityDefinition ability = _abilityRunner.GetSlot(slot.SlotNumber);
                slot.Show(ability, _abilityRunner.GetCooldownRemaining(ability), energy);
                slot.UpdateFlash();
            }

            _potionSlot.Show(_potions != null ? _potions.QuantityHealth : 0);
        }

        private static void SetActiveIfChanged(GameObject target, bool visible)
        {
            if (target.activeSelf != visible)
            {
                target.SetActive(visible);
            }
        }

        // ---------- Building the HUD (once, in Awake) ----------

        private void Build()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "HUD Canvas", 0);
            _root = canvas.gameObject;

            BuildTopRight(canvas.transform);

            // One zero-size group pinned to the bottom-centre of the screen. Everything below is placed relative to
            // that same point (PlaceBottomCentre), so scaling the group shrinks the whole bottom HUD toward it.
            RectTransform bottom = UIKit.CreateGroup(canvas.transform, "Bottom HUD");
            PlaceBottomCentre(bottom, 0f, 0f, 0f, 0f);
            bottom.localScale = new Vector3(_bottomHudScale, _bottomHudScale, 1f);

            BuildSpellbook(bottom);
            BuildOrbs(bottom);
            BuildNameplate(bottom);
            BuildBadges(bottom);
        }

        // Under the book: name, level tag, then a long XP bar with its numbers, centred as one row. A layout row
        // sizes each piece to its content, so a long name just pushes the rest along.
        private void BuildNameplate(Transform canvas)
        {
            RectTransform plate = UIKit.CreateGroup(canvas, "Nameplate");
            PlaceBottomCentre(plate, 0f, NameplateBottom, BookWidth(), 30f);
            HorizontalLayoutGroup row = UIKit.AddHorizontalLayout(plate, 12f, 0);
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            _nameText = HudArt.Text(plate, string.Empty, 26f, TextAlignmentOptions.Left, Color.white, true);
            _nameText.textWrappingMode = TextWrappingModes.NoWrap;

            RectTransform levelFill = HudArt.Frame(plate, "Level Tag", HudArt.Outline, HudArt.Violet, 3f);
            UIKit.SetSize(levelFill.parent, 26f, 70f);
            _levelText = HudArt.Text(levelFill, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.Page, false);
            UIKit.Stretch(_levelText.rectTransform);

            RectTransform xpFill = HudArt.Frame(plate, "XP Bar", HudArt.Outline, HudArt.Outline, 3f);
            UIKit.SetSize(xpFill.parent, 12f, XpBarWidth);
            _xpFill = UIKit.CreatePanel(xpFill, "XP", HudArt.Xp);
            UIKit.Stretch(_xpFill);

            _xpText = HudArt.Text(plate, string.Empty, 15f, TextAlignmentOptions.Left, HudArt.LightText, true);
            _xpText.textWrappingMode = TextWrappingModes.NoWrap;
        }

        // Above the book, centred. Hidden badges take no space, so the shown ones stay centred together.
        private void BuildBadges(Transform canvas)
        {
            float bookHeight = SlotSize + PagePaddingTop + PagePaddingBottom + 2f * BookBorder;
            RectTransform badges = UIKit.CreateGroup(canvas, "Status Badges");
            PlaceBottomCentre(badges, 0f, BookBottom + bookHeight + 10f, BookWidth(), 28f);
            HorizontalLayoutGroup row = UIKit.AddHorizontalLayout(badges, 9f, 0);
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childForceExpandWidth = false;
            _slowedBadge = CreateBadge(badges, "SLOWED", SlowedColor);
            _poisonedBadge = CreateBadge(badges, "POISONED", PoisonedColor);
            _combatBadge = CreateBadge(badges, "IN COMBAT", CombatColor);
        }

        private void BuildTopRight(Transform canvas)
        {
            // Currency strip: floor, gold, debt, right-aligned in a dark box
            RectTransform stripFill = HudArt.Frame(canvas, "Currency", HudArt.Violet, HudArt.DarkPanel, 3f);
            RectTransform strip = (RectTransform)stripFill.parent;
            PlaceTopRight(strip, HudArt.ScreenMargin, HudArt.ObjectiveWidth, HudArt.CurrencyHeight);

            HorizontalLayoutGroup row = UIKit.AddHorizontalLayout(stripFill, 12f, 0);
            row.padding = new RectOffset(16, 16, 0, 0);
            row.childAlignment = TextAnchor.MiddleRight;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            _floorText = HudArt.Text(stripFill, string.Empty, 18f, TextAlignmentOptions.Left, HudArt.VioletLight, false);
            AddSpacer(stripFill, 10f);
            Image coin = HudArt.Picture(stripFill, "Coin", HudArt.Coin, Color.white);
            coin.preserveAspect = true;
            UIKit.SetSize(coin, 22f, 22f);
            _goldText = HudArt.Text(stripFill, string.Empty, 30f, TextAlignmentOptions.Left, HudArt.Gold, false);
            AddSpacer(stripFill, 10f);
            _debtLabel = HudArt.Text(stripFill, "DEBT", 15f, TextAlignmentOptions.Left, HudArt.Debt, false).gameObject;
            _debtText = HudArt.Text(stripFill, string.Empty, 30f, TextAlignmentOptions.Left, HudArt.Debt, false);
        }

        /// <summary>The HUD canvas, so LevelUpFeedback can put its banner on it. Null before Awake.</summary>
        public Transform BannerParent => _root != null ? _root.transform : null;

        // The open book: two pages of slots with a spine line between, on a violet shadow
        private void BuildSpellbook(Transform canvas)
        {
            int[] slotNumbers = { 7, 6, 1, 2, 3, 4, 5 };
            string[] keyLabels = { "SHIFT", "Q", "1", "2", "3", "4", "5" };

            float width = BookWidth();
            float height = SlotSize + PagePaddingTop + PagePaddingBottom + 2f * BookBorder;

            RectTransform book = UIKit.CreateGroup(canvas, "Spellbook");
            PlaceBottomCentre(book, 0f, BookBottom, width, height);
            _abilityBar = book.gameObject;

            // Two shadow layers peeking out underneath: a dark edge, then a violet band in front of it
            RectTransform edge = UIKit.CreatePanel(book, "Shadow Edge", HudArt.Outline);
            UIKit.Stretch(edge);
            edge.offsetMin = new Vector2(0f, -11f);
            edge.offsetMax = new Vector2(0f, -11f);
            RectTransform band = UIKit.CreatePanel(book, "Shadow Band", HudArt.Violet);
            UIKit.Stretch(band);
            band.offsetMin = new Vector2(BookBorder, -7f);
            band.offsetMax = new Vector2(-BookBorder, -7f);

            RectTransform pages = HudArt.Frame(book, "Pages", HudArt.Outline, HudArt.Vellum, BookBorder);
            UIKit.Stretch((RectTransform)pages.parent);

            RectTransform spine = UIKit.CreatePanel(pages, "Spine", HudArt.FadedInk);
            spine.anchorMin = new Vector2(0.5f, 0f);
            spine.anchorMax = new Vector2(0.5f, 1f);
            spine.sizeDelta = new Vector2(3f, -12f);

            _abilitySlots = new AbilitySlotView[slotNumbers.Length];
            for (int i = 0; i < 8; i++)
            {
                // Slots 0–3 on the left page; 4–7 on the right, pushed over by the spine gap
                float x = PagePaddingX + i * (SlotSize + SlotGap) + (i >= 4 ? SpineGap - SlotGap : 0f);
                RectTransform slot = UIKit.CreateGroup(pages, i < 7 ? "Slot " + keyLabels[i] : "Slot Potion");
                HudArt.PlaceTopLeft(slot, x, PagePaddingTop, SlotSize, SlotSize);

                if (i < 7)
                {
                    _abilitySlots[i] = new AbilitySlotView(slot, slotNumbers[i], keyLabels[i]);
                }
                else
                {
                    _potionSlot = new PotionSlotView(slot);
                }
            }
        }

        private void BuildOrbs(Transform canvas)
        {
            // Each orb's centre sits just outside the book, tucked OrbOverlap pixels over its edge
            float orbX = BookWidth() * 0.5f + OrbSize * 0.5f - OrbOverlap;

            _healthOrb = new OrbView(canvas, "Health Orb", HudArt.Health, new Color(0.11f, 0.04f, 0.07f, 1f), true);
            PlaceBottomCentre((RectTransform)_healthOrb.Root.transform, -orbX, OrbBottom, OrbSize, OrbSize);
            _defenseRing = _healthOrb.RingFill;

            _energyOrb = new OrbView(canvas, "Energy Orb", HudArt.Energy, new Color(0.03f, 0.08f, 0.11f, 1f), false);
            PlaceBottomCentre((RectTransform)_energyOrb.Root.transform, orbX, OrbBottom, OrbSize, OrbSize);

            _healthCaption = HudArt.Text(canvas, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.LightText, true);
            PlaceBottomCentre(_healthCaption.rectTransform, -orbX, 8f, 420f, 24f);
            _energyCaption = HudArt.Text(canvas, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.LightText, true);
            PlaceBottomCentre(_energyCaption.rectTransform, orbX, 8f, 280f, 24f);
        }

        // 8 slots, the gaps between them, the spine gap, the page padding and the book's border
        private static float BookWidth()
        {
            return 8 * SlotSize + 6 * SlotGap + SpineGap + 2f * PagePaddingX + 2f * BookBorder;
        }

        // A dark tag with a coloured border and text. Starts hidden; UpdateStatusBadges shows it while it applies.
        private static GameObject CreateBadge(Transform parent, string label, Color color)
        {
            RectTransform fill = HudArt.Frame(parent, label + " Badge", color, HudArt.Outline, 3f);
            RectTransform badge = (RectTransform)fill.parent;
            UIKit.SetSize(badge, 28f, 132f).flexibleWidth = 0f;
            TextMeshProUGUI text = HudArt.Text(fill, label, 14f, TextAlignmentOptions.Center, color, false);
            UIKit.Stretch(text.rectTransform);
            badge.gameObject.SetActive(false);
            return badge.gameObject;
        }

        private static void AddSpacer(Transform parent, float width)
        {
            UIKit.SetSize(UIKit.CreateGroup(parent, "Spacer"), 1f, width);
        }

        private static void PlaceTopRight(RectTransform rect, float top, float width, float height)
        {
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-HudArt.ScreenMargin, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        // x is measured from the screen's centre line, bottom from the screen's bottom edge
        private static void PlaceBottomCentre(RectTransform rect, float x, float bottom, float width, float height)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(x, bottom);
            rect.sizeDelta = new Vector2(width, height);
        }

        /// <summary>
        /// A small ink tag under a slot holding a name in light text: readable over the vellum page or the dungeon.
        /// Fixed width (slots are 96 px apart, so neighbouring tags never touch); a long name shrinks to fit.
        /// Returns the text; tag is the box, for showing and hiding.
        /// </summary>
        private static TextMeshProUGUI CreateNameTag(RectTransform slot, out GameObject tag)
        {
            RectTransform fill = HudArt.Frame(slot, "Name Tag", HudArt.Outline, HudArt.Ink, 2f);
            RectTransform box = (RectTransform)fill.parent;
            box.anchorMin = new Vector2(0.5f, 0f);
            box.anchorMax = new Vector2(0.5f, 0f);
            box.pivot = new Vector2(0.5f, 1f);
            box.anchoredPosition = new Vector2(0f, -4f);
            box.sizeDelta = new Vector2(92f, 23f);
            tag = box.gameObject;

            TextMeshProUGUI text = HudArt.Text(fill, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.Page, false);
            UIKit.Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(4f, 0f);
            text.rectTransform.offsetMax = new Vector2(-4f, 0f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            UIKit.FitText(text, 11f);
            return text;
        }

        /// <summary>
        /// A glass orb of liquid: an optional ring round it (track + fill, used for Armor/Shroud), a dark outline, the
        /// empty glass, the liquid (the circle sprite in Filled/Vertical mode, so fillAmount 0.7 = 70% full from the
        /// bottom), a highlight glint, and the current value in the middle.
        /// </summary>
        private class OrbView
        {
            private const float RingThickness = 11f; // the ring sprite's band is 14% of the radius (85 px orb radius)

            private readonly Image _liquid;
            private readonly TextMeshProUGUI _value;
            private int _lastCurrent = -1;
            private int _lastMax = -1;

            public OrbView(Transform parent, string name, Color liquidColor, Color glassColor, bool withRing)
            {
                RectTransform root = UIKit.CreateGroup(parent, name);
                Root = root.gameObject;

                Image track = HudArt.Picture(root, "Ring Track", HudArt.Ring, HudArt.RingTrack);
                UIKit.Stretch(track.rectTransform);

                if (withRing)
                {
                    // Radial360 from the top, clockwise: the ring empties back toward 12 o'clock as it drains
                    RingFill = HudArt.Picture(root, "Ring Fill", HudArt.Ring, HudArt.Shroud);
                    UIKit.Stretch(RingFill.rectTransform);
                    RingFill.type = Image.Type.Filled;
                    RingFill.fillMethod = Image.FillMethod.Radial360;
                    RingFill.fillOrigin = (int)Image.Origin360.Top;
                    RingFill.fillClockwise = true;
                }

                Image outline = HudArt.Picture(root, "Outline", HudArt.Circle, HudArt.Outline);
                Inset(outline.rectTransform, RingThickness - 3f);

                Image glass = HudArt.Picture(root, "Glass", HudArt.Circle, glassColor);
                Inset(glass.rectTransform, RingThickness + 2f);

                _liquid = HudArt.Picture(root, "Liquid", HudArt.Circle, liquidColor);
                Inset(_liquid.rectTransform, RingThickness + 2f);
                _liquid.type = Image.Type.Filled;
                _liquid.fillMethod = Image.FillMethod.Vertical;
                _liquid.fillOrigin = (int)Image.OriginVertical.Bottom;

                Image glint = HudArt.Picture(root, "Glint", HudArt.Circle, new Color(1f, 1f, 1f, 0.35f));
                RectTransform glintRect = glint.rectTransform;
                glintRect.anchorMin = new Vector2(0.3f, 0.72f);
                glintRect.anchorMax = new Vector2(0.3f, 0.72f);
                glintRect.sizeDelta = new Vector2(26f, 14f);

                _value = HudArt.Text(root, string.Empty, 28f, TextAlignmentOptions.Center, Color.white, true);
                UIKit.Stretch(_value.rectTransform);
            }

            public GameObject Root { get; }

            /// <summary>The defense ring's fill, or null for an orb made without a ring.</summary>
            public Image RingFill { get; }

            public void Set(int current, int max)
            {
                if (current == _lastCurrent && max == _lastMax)
                {
                    return;
                }

                _lastCurrent = current;
                _lastMax = max;
                _liquid.fillAmount = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
                _value.text = current.ToString();
            }

            private static void Inset(RectTransform rect, float inset)
            {
                UIKit.Stretch(rect);
                rect.offsetMin = new Vector2(inset, inset);
                rect.offsetMax = new Vector2(-inset, -inset);
            }
        }

        /// <summary>
        /// One ability slot on a page: an inked square with its hotkey big in the middle (or the ability's icon, with
        /// the key small in the corner), the name in an ink tag underneath, an ink shade that shrinks as the
        /// cooldown runs out, and the seconds left. Empty slots show only their faded key.
        /// An empty slot is just a faded outline. Name and icon fade when there isn't enough energy.
        /// Flash(color) tints the page behind the slot, fading back over FlashDuration (unscaled time).
        /// </summary>
        private class AbilitySlotView
        {
            private static readonly Color CooldownShade = new Color(0.14f, 0.09f, 0.18f, 0.78f);
            private static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
            private const float FlashDuration = 0.35f;

            private readonly Image _border;
            private readonly Image _page;
            private readonly Image _icon;
            private readonly TextMeshProUGUI _key;
            private readonly RectTransform _cooldownShade;
            private readonly TextMeshProUGUI _nameText;
            private readonly GameObject _nameTag;
            private readonly TextMeshProUGUI _bigKey;
            private readonly TextMeshProUGUI _cooldownText;
            private Color _pageColor = HudArt.Page;
            private Color _flashColor;
            private float _flashStartTime;
            private bool _isFlashing;

            private AbilityDefinition _lastAbility;
            private int _lastTenths = -1;
            private bool _lastAffordable = true;
            private bool _hasShown;

            public AbilitySlotView(RectTransform slot, int slotNumber, string keyLabel)
            {
                SlotNumber = slotNumber;

                RectTransform pageRect = HudArt.Frame(slot, "Ink", HudArt.Ink, HudArt.Page, 4f);
                UIKit.Stretch((RectTransform)pageRect.parent);
                _border = pageRect.parent.GetComponent<Image>();
                _page = pageRect.GetComponent<Image>();

                _icon = HudArt.Picture(pageRect, "Icon", null, Color.white);
                _icon.preserveAspect = true;
                _icon.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                _icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _icon.rectTransform.anchoredPosition = new Vector2(0f, 5f);
                _icon.rectTransform.sizeDelta = new Vector2(34f, 34f);

                // The hotkey, big in the middle of the slot (shrinks to fit "SHIFT"). Hidden when there's an icon.
                _bigKey = HudArt.Text(pageRect, keyLabel, 30f, TextAlignmentOptions.Center, HudArt.Ink, false);
                UIKit.Stretch(_bigKey.rectTransform);
                _bigKey.rectTransform.offsetMin = new Vector2(4f, 0f);
                _bigKey.rectTransform.offsetMax = new Vector2(-4f, 0f);
                _bigKey.textWrappingMode = TextWrappingModes.NoWrap;
                UIKit.FitText(_bigKey, 14f);

                // The name, in a small ink tag under the slot (light text on dark, so it reads over anything)
                _nameText = CreateNameTag(slot, out _nameTag);

                // Small key in the corner: only used when an icon fills the middle
                _key = HudArt.Text(pageRect, keyLabel, 13f, TextAlignmentOptions.TopLeft, HudArt.VioletInk, false);
                UIKit.Stretch(_key.rectTransform);
                _key.rectTransform.offsetMin = new Vector2(4f, 0f);
                _key.rectTransform.offsetMax = new Vector2(0f, -1f);

                // Anchored to the bottom; its top anchor is the fraction of cooldown left (set in Show)
                _cooldownShade = UIKit.CreatePanel(pageRect, "Cooldown", CooldownShade);
                UIKit.Stretch(_cooldownShade);
                _cooldownShade.anchorMax = new Vector2(1f, 0f);

                _cooldownText = HudArt.Text(pageRect, string.Empty, 22f, TextAlignmentOptions.Center, Color.white, true);
                UIKit.Stretch(_cooldownText.rectTransform);
            }

            public int SlotNumber { get; }

            public void Flash(Color color)
            {
                _flashColor = color;
                _flashStartTime = Time.unscaledTime;
                _isFlashing = true;
                _page.color = color;
            }

            public void UpdateFlash()
            {
                if (!_isFlashing)
                {
                    return;
                }

                // Unscaled time, so a flash that starts right before a pause still finishes
                float progress = (Time.unscaledTime - _flashStartTime) / FlashDuration;
                if (progress >= 1f)
                {
                    _page.color = _pageColor;
                    _isFlashing = false;
                    return;
                }

                _page.color = Color.Lerp(_flashColor, _pageColor, progress);
            }

            public void Show(AbilityDefinition ability, float cooldownRemaining, int energy)
            {
                // Cooldown shown to a tenth of a second; 0 when ready
                int tenths = ability != null ? Mathf.CeilToInt(cooldownRemaining * 10f) : 0;
                bool affordable = ability == null || energy >= ability.EnergyCost;

                if (_hasShown && ability == _lastAbility && tenths == _lastTenths && affordable == _lastAffordable)
                {
                    return;
                }

                bool abilityChanged = !_hasShown || ability != _lastAbility;
                _hasShown = true;
                _lastAbility = ability;
                _lastTenths = tenths;
                _lastAffordable = affordable;

                if (abilityChanged)
                {
                    bool empty = ability == null;

                    // Empty slot: a faded outline with nothing inside
                    _border.color = empty ? HudArt.FadedInk : HudArt.Ink;
                    _pageColor = empty ? Clear : HudArt.Page;
                    if (!_isFlashing)
                    {
                        _page.color = _pageColor;
                    }

                    _nameText.text = empty ? string.Empty : ability.DisplayName;
                    _nameTag.SetActive(!empty);
                    _icon.sprite = empty ? null : ability.Icon;
                    _icon.enabled = !empty && ability.Icon != null;

                    // Big key in the middle unless an icon is there; then the small corner key instead.
                    // Empty slots still show their key, faded, so the layout of keys is always visible.
                    _bigKey.enabled = !_icon.enabled;
                    _key.enabled = _icon.enabled;
                }

                // Not enough energy: key, name and icon fade like faded ink
                Color inkNow = ability != null && affordable ? HudArt.Ink : HudArt.FadedInk;
                _bigKey.color = inkNow;
                _key.color = ability != null && affordable ? HudArt.VioletInk : HudArt.FadedInk;
                _nameText.color = affordable ? HudArt.Page : HudArt.FadedInk;
                _icon.color = affordable ? Color.white : new Color(1f, 1f, 1f, 0.4f);

                float fraction = ability != null && ability.Cooldown > 0f ? Mathf.Clamp01(cooldownRemaining / ability.Cooldown) : 0f;
                _cooldownShade.anchorMax = new Vector2(1f, fraction);
                _cooldownText.text = tenths > 0 ? (tenths / 10f).ToString("0.0") : string.Empty;
            }
        }

        /// <summary>The last slot on the right page: the potion flask, how many are left, and the E key.</summary>
        private class PotionSlotView
        {
            private readonly Image _flask;
            private readonly TextMeshProUGUI _count;
            private int _lastCount = -1;

            public PotionSlotView(RectTransform slot)
            {
                RectTransform pageRect = HudArt.Frame(slot, "Ink", HudArt.Ink, HudArt.Page, 4f);
                UIKit.Stretch((RectTransform)pageRect.parent);

                _flask = HudArt.Picture(pageRect, "Flask", HudArt.Flask, Color.white);
                _flask.preserveAspect = true;
                _flask.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                _flask.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _flask.rectTransform.sizeDelta = new Vector2(32f, 41f);

                TextMeshProUGUI key = HudArt.Text(pageRect, "E", 13f, TextAlignmentOptions.TopLeft, HudArt.VioletInk, false);
                UIKit.Stretch(key.rectTransform);
                key.rectTransform.offsetMin = new Vector2(4f, 0f);
                key.rectTransform.offsetMax = new Vector2(0f, -1f);

                _count = HudArt.Text(pageRect, string.Empty, 17f, TextAlignmentOptions.BottomRight, HudArt.Ink, false);
                UIKit.Stretch(_count.rectTransform);
                _count.rectTransform.offsetMax = new Vector2(-4f, 0f);

                // Labelled under the slot like the abilities
                CreateNameTag(slot, out _).text = "Potion";
            }

            public void Show(int count)
            {
                if (count == _lastCount)
                {
                    return;
                }

                _lastCount = count;
                _count.text = $"x{count}";
                _flask.color = count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                _count.color = count > 0 ? HudArt.Ink : HudArt.FadedInk;
            }
        }
    }
}

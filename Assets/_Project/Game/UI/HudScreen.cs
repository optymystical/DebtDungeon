using DebtDungeon.Core;
using DebtDungeon.Player;
using DebtDungeon.Progression;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The in-game HUD.
    /// - Bottom centre (Dec 10 rework): an action bar in its own dark-slate-and-gold colours, so it stands out from
    ///   the parchment parts of the HUD. Three groups: basic attack, movement and defensive (RMB, Shift, Q); the five
    ///   abilities (1-5); the two potions (R, E). Each slot shows the ability's icon, its key in a big gold chip on
    ///   the top edge, its energy cost in the corner, a clock-style cooldown sweep with the seconds left, and its name
    ///   underneath (names can be hidden in Options > General). Keys come from KeyBindings, so a rebound key shows
    ///   its new label straight away. The health orb sits on the bar's left, the energy orb on its right.
    ///   Under the bar: the nameplate (name, level, XP). Above it: status badges (Slowed, Poisoned, In combat).
    /// - Top left: the minimap (MinimapView), drawn from FogOfWar's explored tiles.
    /// - Top right: floor, gold and debt; under that ObjectiveTracker's objective card.
    /// Everything at the bottom sits in one group scaled by _bottomHudScale around the bottom-centre of the screen,
    /// so it shrinks as a unit (playtest: "the HUD covers incoming enemies").
    /// Data: health, defense, XP from Progression; energy from PlayerEnergy; abilities and cooldowns from AbilityRunner;
    /// potions from Potions; debt from DebtLedger; gold from RunStatsTracker. Values are read every frame, but text
    /// and images are only rewritten when something changed.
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

        // Action bar geometry, in the canvas's 1920 x 1080 reference pixels (before _bottomHudScale).
        private const float SlotSize = 64f;
        private const float SlotGap = 10f;
        private const float GroupGap = 28f;
        private const float BarPaddingX = 22f;
        private const float BarPaddingTop = 18f;     // room for the key chips that sit on the slots' top edges
        private const float NameHeight = 18f;        // the ability name under each slot
        private const float BarPaddingBottom = 8f;
        private const float BarBorder = 3f;
        private const float BarBottom = 50f;         // leaves room for the nameplate underneath
        private const float OrbSize = 156f;
        private const float OrbOverlap = 20f;        // the orbs tuck slightly over the bar's ends
        private const float OrbBottom = 34f;
        private const float NameplateBottom = 14f;
        private const float XpBarWidth = 360f;

        // Slot numbers AbilityRunner uses (1-5 actives, 6 defensive, 7 movement), plus 0 for the basic attack.
        private const int BasicAttackSlot = 0;

        // The bar's layout, left to right: which ability slot each place shows and which input action its key is.
        private static readonly int[] SlotNumbers = { BasicAttackSlot, 7, 6, 1, 2, 3, 4, 5 };
        private static readonly string[] SlotActions =
        {
            "Player/Attack", "Player/Sprint", "Player/Defensive Ability",
            "Player/Ability 1", "Player/Ability 2", "Player/Ability 3", "Player/Ability 4", "Player/Ability 5",
        };
        private const string HealthPotionAction = "Player/Health Potion";
        private const string EnergyPotionAction = "Player/Energy Potion";

        [Tooltip("Leave empty to use the PlayerBootstrap on this object.")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        [Tooltip("Leave empty to use the RunStatsTracker on this object.")]
        [SerializeField] private RunStatsTracker _stats;

        [Tooltip("Size of the action bar, orbs, nameplate and badges at the bottom (1 = full size). Playtest: smaller, " +
                 "so enemies coming from below stay visible.")]
        [SerializeField, Range(0.5f, 1f)] private float _bottomHudScale = 0.72f;

        private GameObject _root;

        // Top left
        private MinimapView _minimap;

        // Nameplate (under the bar) and badges (above it)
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
        private GameObject _actionBar;
        private AbilitySlotView[] _abilitySlots;
        private PotionSlotView _healthPotionSlot;
        private PotionSlotView _energyPotionSlot;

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
        private int _lastXpLevel = -1;
        private string _lastHealthCaption;
        private int _lastEnergyCurrent = -1;
        private int _lastEnergyMax = -1;

        // Potions share one cooldown, and Potions only says whether it's running (not how long is left), so the HUD
        // notes when it starts and counts down from Potions.Cooldown itself.
        private bool _potionWasOnCooldown;
        private float _potionCooldownStart;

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
            RefreshKeyLabels();
            ApplyNameVisibility();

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
            KeyBindings.Changed += RefreshKeyLabels;
            GameSettings.SettingsChanged += ApplyNameVisibility;
        }

        private void OnDisable()
        {
            GameEvents.GameStateChanged -= OnGameStateChanged;
            KeyBindings.Changed -= RefreshKeyLabels;
            GameSettings.SettingsChanged -= ApplyNameVisibility;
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

        // Matthew's AbilityRunner events (slot 1-5, 6 for Q, 7 for Shift). A short flash on that slot.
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

        // Every key chip reads its label from the live bindings, so Options > Controls changes show at once.
        private void RefreshKeyLabels()
        {
            for (int i = 0; i < _abilitySlots.Length; i++)
            {
                _abilitySlots[i].SetKey(KeyBindings.GetLabel(SlotActions[i]));
            }

            _healthPotionSlot.SetKey(KeyBindings.GetLabel(HealthPotionAction));
            _energyPotionSlot.SetKey(KeyBindings.GetLabel(EnergyPotionAction));
        }

        private void ApplyNameVisibility()
        {
            bool show = GameSettings.ShowAbilityNames;
            foreach (AbilitySlotView slot in _abilitySlots)
            {
                slot.SetNameVisible(show);
            }

            _healthPotionSlot.SetNameVisible(show);
            _energyPotionSlot.SetNameVisible(show);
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
            UpdateActionBar();
            UpdatePotions();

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
            // QA sweep (Dec 16, card "XP display fails to update"): redraw when the level changes too, not only the
            // XP. A level-up that leaves CurrentXp the same (e.g. 40 -> level up -> 40) used to look unchanged, so
            // the bar kept the old level's "XP 40/100" until the next kill.
            int xpKey = progress.IsMaxLevel ? int.MaxValue : progress.CurrentXp;
            if (xpKey == _lastXp && progress.Level == _lastXpLevel)
            {
                return;
            }

            _lastXp = xpKey;
            _lastXpLevel = progress.Level;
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

        private void UpdateActionBar()
        {
            bool hasRunner = _abilityRunner != null;
            if (_actionBar.activeSelf != hasRunner)
            {
                _actionBar.SetActive(hasRunner);
            }

            if (!hasRunner)
            {
                return;
            }

            int energy = _energy != null ? _energy.CurrentEnergy : int.MaxValue;
            foreach (AbilitySlotView slot in _abilitySlots)
            {
                AbilityDefinition ability = slot.SlotNumber == BasicAttackSlot
                    ? _abilityRunner.CurrentBasicAttack
                    : _abilityRunner.GetSlot(slot.SlotNumber);
                slot.Show(ability, _abilityRunner.GetCooldownRemaining(ability), energy);
                slot.UpdateFlash();
            }
        }

        private void UpdatePotions()
        {
            int health = _potions != null ? _potions.QuantityHealth : 0;
            int energy = _potions != null ? _potions.QuantityEnergy : 0;

            float remaining = 0f;
            float total = _potions != null ? _potions.Cooldown : 0f;
            bool onCooldown = _potions != null && _potions.OnCooldown;
            if (onCooldown && !_potionWasOnCooldown)
            {
                _potionCooldownStart = Time.time;
            }

            _potionWasOnCooldown = onCooldown;
            if (onCooldown && total > 0f)
            {
                remaining = Mathf.Max(0f, total - (Time.time - _potionCooldownStart));
            }

            _healthPotionSlot.Show(health, remaining, total);
            _energyPotionSlot.Show(energy, remaining, total);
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

            BuildActionBar(bottom);
            BuildOrbs(bottom);
            BuildNameplate(bottom);
            BuildBadges(bottom);
        }

        // Under the bar: name, level tag, then a long XP bar with its numbers, centred as one row. A layout row
        // sizes each piece to its content, so a long name just pushes the rest along.
        private void BuildNameplate(Transform parent)
        {
            RectTransform plate = UIKit.CreateGroup(parent, "Nameplate");
            PlaceBottomCentre(plate, 0f, NameplateBottom, BarWidth(), 30f);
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

        // Above the bar, centred. Hidden badges take no space, so the shown ones stay centred together.
        private void BuildBadges(Transform parent)
        {
            RectTransform badges = UIKit.CreateGroup(parent, "Status Badges");
            PlaceBottomCentre(badges, 0f, BarBottom + BarHeight() + 10f, BarWidth(), 28f);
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

        // The bar: a dark slate box with a gold trim, holding the slot groups left to right.
        private void BuildActionBar(Transform parent)
        {
            float width = BarWidth();
            float height = BarHeight();

            RectTransform barFill = HudArt.Frame(parent, "Action Bar", HudArt.BarTrim, HudArt.BarBack, BarBorder);
            RectTransform bar = (RectTransform)barFill.parent;
            PlaceBottomCentre(bar, 0f, BarBottom, width, height);
            _actionBar = bar.gameObject;

            // A thin dark line just inside the gold, so the trim reads as a bevel rather than a flat outline
            RectTransform innerLine = UIKit.CreatePanel(barFill, "Inner Line", HudArt.Outline);
            UIKit.Stretch(innerLine);
            innerLine.GetComponent<Image>().raycastTarget = false;
            RectTransform innerFill = UIKit.CreatePanel(innerLine, "Fill", HudArt.BarBack);
            UIKit.Stretch(innerFill);
            innerFill.offsetMin = new Vector2(2f, 2f);
            innerFill.offsetMax = new Vector2(-2f, -2f);
            innerFill.GetComponent<Image>().raycastTarget = false;

            _abilitySlots = new AbilitySlotView[SlotNumbers.Length];
            float x = BarPaddingX - BarBorder;
            for (int i = 0; i < SlotNumbers.Length; i++)
            {
                // Group break after the third slot (RMB, Shift, Q)
                if (i == 3)
                {
                    x += GroupGap - SlotGap;
                    AddDivider(innerFill, x - GroupGap * 0.5f);
                }

                RectTransform slot = UIKit.CreateGroup(innerFill, "Slot " + SlotActions[i]);
                HudArt.PlaceTopLeft(slot, x, BarPaddingTop - BarBorder, SlotSize, SlotSize);
                _abilitySlots[i] = new AbilitySlotView(slot, SlotNumbers[i]);
                x += SlotSize + SlotGap;
            }

            // Group break before the potions
            x += GroupGap - SlotGap;
            AddDivider(innerFill, x - GroupGap * 0.5f);

            RectTransform healthSlot = UIKit.CreateGroup(innerFill, "Slot Health Potion");
            HudArt.PlaceTopLeft(healthSlot, x, BarPaddingTop - BarBorder, SlotSize, SlotSize);
            _healthPotionSlot = new PotionSlotView(healthSlot, HudArt.Flask, "Health");
            x += SlotSize + SlotGap;

            RectTransform energySlot = UIKit.CreateGroup(innerFill, "Slot Energy Potion");
            HudArt.PlaceTopLeft(energySlot, x, BarPaddingTop - BarBorder, SlotSize, SlotSize);
            _energyPotionSlot = new PotionSlotView(energySlot, HudArt.EnergyFlask, "Energy");
        }

        // A short gold tick between slot groups.
        private static void AddDivider(Transform parent, float centreX)
        {
            Color trim = HudArt.BarTrim;
            RectTransform divider = UIKit.CreatePanel(parent, "Divider", new Color(trim.r, trim.g, trim.b, 0.55f));
            divider.GetComponent<Image>().raycastTarget = false;
            HudArt.PlaceTopLeft(divider, centreX - 1f, BarPaddingTop - BarBorder + 10f, 2f, SlotSize - 20f);
        }

        private void BuildOrbs(Transform parent)
        {
            // Each orb's centre sits just outside the bar, tucked OrbOverlap pixels over its end
            float orbX = BarWidth() * 0.5f + OrbSize * 0.5f - OrbOverlap;

            _healthOrb = new OrbView(parent, "Health Orb", HudArt.Health, new Color(0.11f, 0.04f, 0.07f, 1f), true);
            PlaceBottomCentre((RectTransform)_healthOrb.Root.transform, -orbX, OrbBottom, OrbSize, OrbSize);
            _defenseRing = _healthOrb.RingFill;

            _energyOrb = new OrbView(parent, "Energy Orb", HudArt.Energy, new Color(0.03f, 0.08f, 0.11f, 1f), false);
            PlaceBottomCentre((RectTransform)_energyOrb.Root.transform, orbX, OrbBottom, OrbSize, OrbSize);

            _healthCaption = HudArt.Text(parent, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.LightText, true);
            PlaceBottomCentre(_healthCaption.rectTransform, -orbX, 8f, 420f, 24f);
            _energyCaption = HudArt.Text(parent, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.LightText, true);
            PlaceBottomCentre(_energyCaption.rectTransform, orbX, 8f, 280f, 24f);
        }

        // 10 slots (8 abilities + 2 potions), the gaps inside the 3 groups, the 2 group gaps, and the padding.
        private static float BarWidth()
        {
            return 2f * BarPaddingX + 10f * SlotSize + 7f * SlotGap + 2f * GroupGap;
        }

        private static float BarHeight()
        {
            return BarPaddingTop + SlotSize + 4f + NameHeight + BarPaddingBottom;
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

        // "Crackle II (Electrify)" -> "Crackle II": the bar only has room for the short name. The Tab screen shows the rest.
        private static string ShortName(string displayName)
        {
            if (string.IsNullOrEmpty(displayName))
            {
                return string.Empty;
            }

            int bracket = displayName.IndexOf(" (");
            return bracket > 0 ? displayName.Substring(0, bracket) : displayName;
        }

        // ---------- Slot pieces shared by abilities and potions ----------

        /// <summary>
        /// The key chip: a gold tag sitting across the slot's top edge, dark text, as big as the slot allows.
        /// Gold on dark is the highest-contrast pair on the HUD, so the key is the first thing the eye finds.
        /// </summary>
        private static TextMeshProUGUI CreateKeyChip(RectTransform slot, out Image chipFill)
        {
            RectTransform fill = HudArt.Frame(slot, "Key Chip", HudArt.Outline, HudArt.KeyChip, 2f);
            RectTransform chip = (RectTransform)fill.parent;
            chip.anchorMin = new Vector2(0.5f, 1f);
            chip.anchorMax = new Vector2(0.5f, 1f);
            chip.pivot = new Vector2(0.5f, 0.5f);
            chip.anchoredPosition = new Vector2(0f, 1f);
            chip.sizeDelta = new Vector2(46f, 26f);
            chipFill = fill.GetComponent<Image>();

            TextMeshProUGUI text = HudArt.Text(fill, string.Empty, 20f, TextAlignmentOptions.Center, HudArt.KeyChipText, false);
            UIKit.Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(2f, 0f);
            text.rectTransform.offsetMax = new Vector2(-2f, 0f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            UIKit.FitText(text, 11f);
            return text;
        }

        // Wider chip for long labels ("SHIFT", "SPACE") so they stay readable; short ones keep a compact chip.
        private static void SizeKeyChip(TextMeshProUGUI keyText, string label)
        {
            RectTransform chip = (RectTransform)keyText.transform.parent.parent;
            float width = label.Length <= 2 ? 30f : Mathf.Min(SlotSize + 8f, 14f + label.Length * 11f);
            chip.sizeDelta = new Vector2(width, 26f);
        }

        // The name under a slot: light text, outlined, shrinks to fit.
        private static TextMeshProUGUI CreateNameLabel(RectTransform slot)
        {
            TextMeshProUGUI text = HudArt.Text(slot, string.Empty, 15f, TextAlignmentOptions.Center, HudArt.LightText, true);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -3f);
            rect.sizeDelta = new Vector2(SlotSize + SlotGap - 2f, NameHeight);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            UIKit.FitText(text, 10f);
            return text;
        }

        // The clock-style cooldown: a dark square whose covered part shrinks back toward 12 o'clock as it runs out.
        private static Image CreateCooldownSweep(RectTransform parent)
        {
            Image sweep = HudArt.Picture(parent, "Cooldown", HudArt.Square, HudArt.CooldownSweep);
            UIKit.Stretch(sweep.rectTransform);
            sweep.type = Image.Type.Filled;
            sweep.fillMethod = Image.FillMethod.Radial360;
            sweep.fillOrigin = (int)Image.Origin360.Top;
            sweep.fillClockwise = false;
            sweep.fillAmount = 0f;
            return sweep;
        }

        // Seconds left: whole seconds above 1, tenths below (so the last second still visibly counts down).
        private static string FormatSeconds(float seconds)
        {
            if (seconds <= 0f)
            {
                return string.Empty;
            }

            return seconds >= 1f ? Mathf.CeilToInt(seconds).ToString() : seconds.ToString("0.0");
        }

        /// <summary>
        /// A glass orb of liquid: an optional ring round it (track + fill, used for Armor/Shroud), a dark outline, the
        /// empty glass, the liquid (the circle sprite in Filled/Vertical mode, so fillAmount 0.7 = 70% full from the
        /// bottom), a highlight glint, and the current value in the middle.
        /// </summary>
        private class OrbView
        {
            private const float RingThickness = 11f; // the ring sprite's band is 14% of the radius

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
        /// One ability slot (MOBA-style): the icon filling a dark square, the key in a gold chip across the top edge,
        /// the energy cost in a small blue tag in the bottom-right corner (red when you can't afford it, and the icon
        /// turns blue-grey), a dark clock sweep plus the seconds left while it cools down, and the name underneath.
        /// An empty slot is a dim square with a grey chip, so the key layout is always visible.
        /// Flash(color) tints the border (ready = white, not enough energy = red), fading over FlashDuration.
        /// </summary>
        private class AbilitySlotView
        {
            private const float FlashDuration = 0.35f;

            private readonly Image _border;
            private readonly Image _icon;
            private readonly TextMeshProUGUI _fallback;   // the ability's initials when it has no icon yet
            private readonly Image _sweep;
            private readonly TextMeshProUGUI _seconds;
            private readonly TextMeshProUGUI _keyText;
            private readonly Image _keyFill;
            private readonly GameObject _costTag;
            private readonly TextMeshProUGUI _costText;
            private readonly TextMeshProUGUI _nameText;
            private Color _borderColor = HudArt.SlotBorder;
            private Color _flashColor;
            private float _flashStartTime;
            private bool _isFlashing;
            private bool _nameVisible = true;

            private AbilityDefinition _lastAbility;
            private int _lastTenths = -1;
            private bool _lastAffordable = true;
            private bool _hasShown;

            public AbilitySlotView(RectTransform slot, int slotNumber)
            {
                SlotNumber = slotNumber;

                RectTransform inner = HudArt.Frame(slot, "Slot", HudArt.SlotBorder, HudArt.SlotBack, 3f);
                UIKit.Stretch((RectTransform)inner.parent);
                _border = inner.parent.GetComponent<Image>();

                _icon = HudArt.Picture(inner, "Icon", null, Color.white);
                UIKit.Stretch(_icon.rectTransform);
                _icon.enabled = false;

                _fallback = HudArt.Text(inner, string.Empty, 22f, TextAlignmentOptions.Center, HudArt.LightText, true);
                UIKit.Stretch(_fallback.rectTransform);

                _sweep = CreateCooldownSweep(inner);

                _seconds = HudArt.Text(inner, string.Empty, 28f, TextAlignmentOptions.Center, Color.white, true);
                UIKit.Stretch(_seconds.rectTransform);

                // Energy cost: bottom-right corner, small dark tag with blue numbers (Dota's mana-cost spot)
                RectTransform costFill = HudArt.Frame(inner, "Cost", HudArt.Outline, HudArt.CostChip, 1f);
                RectTransform cost = (RectTransform)costFill.parent;
                cost.anchorMin = new Vector2(1f, 0f);
                cost.anchorMax = new Vector2(1f, 0f);
                cost.pivot = new Vector2(1f, 0f);
                cost.anchoredPosition = Vector2.zero;
                cost.sizeDelta = new Vector2(24f, 16f);
                _costTag = cost.gameObject;
                _costText = HudArt.Text(costFill, string.Empty, 13f, TextAlignmentOptions.Center, HudArt.CostText, false);
                UIKit.Stretch(_costText.rectTransform);

                _keyText = CreateKeyChip(slot, out _keyFill);
                _nameText = CreateNameLabel(slot);
            }

            public int SlotNumber { get; }

            public void SetKey(string label)
            {
                _keyText.text = label;
                SizeKeyChip(_keyText, label);
            }

            public void SetNameVisible(bool visible)
            {
                _nameVisible = visible;
                _nameText.gameObject.SetActive(visible && _lastAbility != null);
            }

            public void Flash(Color color)
            {
                _flashColor = color;
                _flashStartTime = Time.unscaledTime;
                _isFlashing = true;
                _border.color = color;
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
                    _border.color = _borderColor;
                    _isFlashing = false;
                    return;
                }

                _border.color = Color.Lerp(_flashColor, _borderColor, progress);
            }

            public void Show(AbilityDefinition ability, float cooldownRemaining, int energy)
            {
                // Cooldown tracked to a tenth of a second; 0 when ready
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
                    ShowAbility(ability);
                }

                bool hasCost = ability != null && ability.EnergyCost > 0;
                _costTag.SetActive(hasCost);
                if (hasCost)
                {
                    _costText.text = ability.EnergyCost.ToString();
                    _costText.color = affordable ? HudArt.CostText : HudArt.NoEnergyText;
                }

                // Not enough energy: the icon goes blue-grey, like a spell you can't cast yet
                _icon.color = affordable ? Color.white : HudArt.NoEnergyTint;
                _fallback.color = affordable ? HudArt.LightText : HudArt.NoEnergyTint;

                float fraction = ability != null && ability.Cooldown > 0f ? Mathf.Clamp01(cooldownRemaining / ability.Cooldown) : 0f;
                _sweep.fillAmount = fraction;
                _seconds.text = tenths > 0 ? FormatSeconds(tenths / 10f) : string.Empty;
            }

            private void ShowAbility(AbilityDefinition ability)
            {
                bool empty = ability == null;
                _borderColor = empty ? HudArt.SlotBorder * 0.7f : HudArt.SlotBorder;
                if (!_isFlashing)
                {
                    _border.color = _borderColor;
                }

                _icon.sprite = empty ? null : ability.Icon;
                _icon.enabled = !empty && ability.Icon != null;

                // No icon yet (a new Beta ability): show its initials so the slot still says what it is
                _fallback.text = !empty && ability.Icon == null ? Initials(ability.DisplayName) : string.Empty;

                _keyFill.color = empty ? HudArt.KeyChipEmpty : HudArt.KeyChip;
                _nameText.text = empty ? string.Empty : ShortName(ability.DisplayName);
                _nameText.gameObject.SetActive(_nameVisible && !empty);
            }

            private static string Initials(string displayName)
            {
                if (string.IsNullOrEmpty(displayName))
                {
                    return "?";
                }

                string[] words = displayName.Split(' ');
                return words.Length > 1 && words[1].Length > 0
                    ? (words[0].Substring(0, 1) + words[1].Substring(0, 1)).ToUpperInvariant()
                    : displayName.Substring(0, Mathf.Min(2, displayName.Length)).ToUpperInvariant();
            }
        }

        /// <summary>
        /// A potion slot: the flask, how many you carry in a corner tag, its key chip, the shared potion cooldown
        /// sweep, and the label underneath. With none left the flask fades and the count turns red.
        /// </summary>
        private class PotionSlotView
        {
            private readonly Image _flask;
            private readonly TextMeshProUGUI _count;
            private readonly Image _sweep;
            private readonly TextMeshProUGUI _seconds;
            private readonly TextMeshProUGUI _keyText;
            private readonly TextMeshProUGUI _nameText;
            private int _lastCount = -1;
            private int _lastTenths = -1;

            public PotionSlotView(RectTransform slot, Sprite flask, string label)
            {
                RectTransform inner = HudArt.Frame(slot, "Slot", HudArt.SlotBorder, HudArt.SlotBack, 3f);
                UIKit.Stretch((RectTransform)inner.parent);

                _flask = HudArt.Picture(inner, "Flask", flask, Color.white);
                _flask.preserveAspect = true;
                UIKit.Stretch(_flask.rectTransform);
                _flask.rectTransform.offsetMin = new Vector2(10f, 7f);
                _flask.rectTransform.offsetMax = new Vector2(-10f, -9f);

                _sweep = CreateCooldownSweep(inner);
                _seconds = HudArt.Text(inner, string.Empty, 26f, TextAlignmentOptions.Center, Color.white, true);
                UIKit.Stretch(_seconds.rectTransform);

                RectTransform countFill = HudArt.Frame(inner, "Count", HudArt.Outline, HudArt.CostChip, 1f);
                RectTransform count = (RectTransform)countFill.parent;
                count.anchorMin = new Vector2(1f, 0f);
                count.anchorMax = new Vector2(1f, 0f);
                count.pivot = new Vector2(1f, 0f);
                count.anchoredPosition = Vector2.zero;
                count.sizeDelta = new Vector2(24f, 18f);
                _count = HudArt.Text(countFill, string.Empty, 15f, TextAlignmentOptions.Center, Color.white, false);
                UIKit.Stretch(_count.rectTransform);

                _keyText = CreateKeyChip(slot, out _);
                _nameText = CreateNameLabel(slot);
                _nameText.text = label;
            }

            public void SetKey(string label)
            {
                _keyText.text = label;
                SizeKeyChip(_keyText, label);
            }

            public void SetNameVisible(bool visible)
            {
                _nameText.gameObject.SetActive(visible);
            }

            public void Show(int count, float cooldownRemaining, float cooldownTotal)
            {
                if (count != _lastCount)
                {
                    _lastCount = count;
                    _count.text = count.ToString();
                    _count.color = count > 0 ? Color.white : HudArt.NoEnergyText;
                    _flask.color = count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                }

                int tenths = Mathf.CeilToInt(cooldownRemaining * 10f);
                if (tenths == _lastTenths)
                {
                    return;
                }

                _lastTenths = tenths;
                _sweep.fillAmount = cooldownTotal > 0f ? Mathf.Clamp01(cooldownRemaining / cooldownTotal) : 0f;
                _seconds.text = FormatSeconds(tenths / 10f);
            }
        }
    }
}

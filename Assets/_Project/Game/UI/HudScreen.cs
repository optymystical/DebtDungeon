using DebtDungeon.Core;
using DebtDungeon.Player;
using DebtDungeon.Progression;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The in-game HUD: name and level, which floor of the run (RunSession.Depth), health, armor or Shroud, XP, gold, the debt (from DebtLedger), status
    /// badges (Slowed, Poisoned, In combat), and a reminder when points are waiting to be spent.
    /// Energy reads Player's PlayerEnergy; the bar hides if the player has none.
    /// The ability bar (Shift, Q, 1–5) along the bottom reads Player's AbilityRunner: name, cooldown and energy.
    /// Reads values every frame but only rewrites text when something changed.
    /// Put it on the GameManager's object in the Main scene, next to PlayerBootstrap and RunStatsTracker.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudScreen : MonoBehaviour
    {
        private static readonly Color HealthColor = new Color(0.8f, 0.25f, 0.25f, 1f);
        private static readonly Color ArmorColor = new Color(0.75f, 0.7f, 0.6f, 1f);
        private static readonly Color ShroudColor = new Color(0.55f, 0.45f, 0.95f, 1f);
        private static readonly Color XpColor = new Color(0.95f, 0.8f, 0.3f, 1f);
        private static readonly Color EnergyColor = new Color(0.3f, 0.75f, 0.85f, 1f);
        private static readonly Color SlowedColor = new Color(0.45f, 0.7f, 1f, 1f);
        private static readonly Color PoisonedColor = new Color(0.55f, 0.9f, 0.35f, 1f);
        private static readonly Color CombatColor = new Color(0.95f, 0.55f, 0.4f, 1f);
        private static readonly Color NoEnergyFlashColor = new Color(0.85f, 0.15f, 0.15f, 0.9f);
        private static readonly Color ReadyFlashColor = new Color(1f, 1f, 1f, 0.5f);

        [Tooltip("Leave empty to use the PlayerBootstrap on this object.")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        [Tooltip("Leave empty to use the RunStatsTracker on this object.")]
        [SerializeField] private RunStatsTracker _stats;

        private GameObject _root;
        private TextMeshProUGUI _nameText;
        private TextMeshProUGUI _floorText;
        private HudBar _healthBar;
        private HudBar _energyBar;
        private HudBar _defenseBar;
        private HudBar _xpBar;
        private TextMeshProUGUI _goldText;
        private TextMeshProUGUI _debtText;
        private TextMeshProUGUI _pointsText;
        private GameObject _slowedBadge;
        private GameObject _poisonedBadge;
        private GameObject _combatBadge;

        // Found once on the spawned player (Game may reference Player). Either can be missing on a test prefab.
        private StatusEffects _statusEffects;
        private PlayerEnergy _energy;
        private AbilityRunner _abilityRunner;
        private GameObject _abilityBar;
        private AbilitySlotView[] _abilitySlots;
        private ICombatState _combatState;
        private bool _hasLookedForPlayerParts;

        private string _lastName;
        private int _lastLevel = -1;
        private int _lastDepth = -1;
        private int _lastGold = -1;
        private int _lastDebt = -1;
        private int _lastStatPoints = -1;
        private int _lastSkillPoints = -1;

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

        // Matthew's AbilityRunner events (slot 1–5, or 6 for Q). A short flash on that slot of the bar.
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

            // Only rebuild the string when the name or level changed, not every frame.
            if (character.Name != _lastName || progress.Level != _lastLevel)
            {
                _lastName = character.Name;
                _lastLevel = progress.Level;
                _nameText.text = $"{_lastName}   Lv {_lastLevel}";
            }

            // RunSession.Depth goes up when Greg's FloorBootstrap builds the next floor in place.
            if (RunSession.Depth != _lastDepth)
            {
                _lastDepth = RunSession.Depth;
                _floorText.text = $"Floor {_lastDepth} of {RunSession.FloorsPerRun}";
            }

            if (_bootstrap.PlayerHealth != null)
            {
                _healthBar.Set(_bootstrap.PlayerHealth.CurrentHealth, _bootstrap.PlayerHealth.MaxHealth);
            }

            UpdateDefenseBar();
            UpdateStatusBadges();
            UpdateEnergyBar();
            UpdateAbilityBar();

            if (progress.IsMaxLevel)
            {
                _xpBar.SetLabel("XP  MAX", 1f);
            }
            else
            {
                _xpBar.Set(progress.CurrentXp, progress.XpToNextLevel, "XP");
            }

            int gold = _stats != null ? _stats.Gold : 0;
            if (gold != _lastGold)
            {
                _lastGold = gold;
                _goldText.text = $"Gold  {gold}";
            }

            // Read every frame like gold (text only rewritten on a change); simpler than subscribing to DebtChanged.
            int debt = DebtLedger.Debt;
            if (debt != _lastDebt)
            {
                _lastDebt = debt;
                _debtText.text = DebtLedger.HasSave ? $"Debt  {DebtLedger.Format(debt)}" : string.Empty;
            }

            if (progress.UnspentStatPoints != _lastStatPoints || progress.UnspentSkillPoints != _lastSkillPoints)
            {
                _lastStatPoints = progress.UnspentStatPoints;
                _lastSkillPoints = progress.UnspentSkillPoints;
                bool hasPoints = _lastStatPoints > 0 || _lastSkillPoints > 0;
                _pointsText.text = hasPoints ? $"Tab: {_lastStatPoints} stat / {_lastSkillPoints} skill points to spend" : string.Empty;
            }
        }

        private void UpdateStatusBadges()
        {
            // PlayerBootstrap spawns the player in its Awake, so it exists by the first Update; look only once.
            if (!_hasLookedForPlayerParts && _bootstrap.PlayerObject != null)
            {
                _hasLookedForPlayerParts = true;
                _statusEffects = _bootstrap.PlayerObject.GetComponent<StatusEffects>();
                _combatState = _bootstrap.PlayerObject.GetComponent<ICombatState>();
                _energy = _bootstrap.PlayerObject.GetComponent<PlayerEnergy>();
                _abilityRunner = _bootstrap.PlayerObject.GetComponent<AbilityRunner>();

                if (_abilityRunner != null)
                {
                    _abilityRunner.AbilityReady += OnAbilityReady;
                    _abilityRunner.InsufficientEnergy += OnInsufficientEnergy;
                }
            }

            // SetActive only when the value changes; Unity ignores a SetActive to the same value anyway,
            // but checking activeSelf first keeps it obvious.
            SetBadge(_slowedBadge, _statusEffects != null && _statusEffects.IsSlowed);
            SetBadge(_poisonedBadge, _statusEffects != null && _statusEffects.IsPoisoned);
            SetBadge(_combatBadge, _combatState != null && _combatState.InCombat);
        }

        // Runs after UpdateStatusBadges, which finds _energy on the spawned player.
        private void UpdateEnergyBar()
        {
            bool hasEnergy = _energy != null;
            if (_energyBar.Root.activeSelf != hasEnergy)
            {
                _energyBar.Root.SetActive(hasEnergy);
            }

            if (hasEnergy)
            {
                _energyBar.Set(_energy.EnergyCurrent, _energy.EnergyMax);
            }
        }

        // Runs after UpdateStatusBadges, which finds _abilityRunner on the spawned player.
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

            int energy = _energy != null ? _energy.EnergyCurrent : int.MaxValue;
            foreach (AbilitySlotView slot in _abilitySlots)
            {
                AbilityDefinition ability = _abilityRunner.GetSlot(slot.SlotNumber);
                slot.Show(ability, _abilityRunner.GetCooldownRemaining(ability), energy);
                slot.UpdateFlash();
            }
        }

        private static void SetBadge(GameObject badge, bool visible)
        {
            if (badge.activeSelf != visible)
            {
                badge.SetActive(visible);
            }
        }

        private void UpdateDefenseBar()
        {
            PlayerDefenses defenses = _bootstrap.Defenses;
            EquipmentAbsorber absorber = null;
            string label = string.Empty;
            Color color = ArmorColor;

            if (defenses != null && defenses.Armor != null)
            {
                absorber = defenses.Armor;
                label = "Armor";
            }
            else if (defenses != null && defenses.Shroud != null)
            {
                absorber = defenses.Shroud;
                label = "Shroud";
                color = ShroudColor;
            }

            _defenseBar.Root.SetActive(absorber != null);
            if (absorber != null)
            {
                _defenseBar.SetColor(color);
                _defenseBar.Set(absorber.CurrentDurability, absorber.MaxDurability, label);
            }
        }

        private void Build()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "HUD Canvas", 0);
            _root = canvas.gameObject;

            // Top-left block, inside the safe 90% of the screen: anchored 5% in from the left and top edges.
            RectTransform block = UIKit.CreateGroup(canvas.transform, "Status");
            block.anchorMin = new Vector2(0.05f, 0.95f);
            block.anchorMax = new Vector2(0.05f, 0.95f);
            block.pivot = new Vector2(0f, 1f);
            block.anchoredPosition = Vector2.zero;
            block.sizeDelta = new Vector2(480f, 400f);
            UIKit.AddVerticalLayout(block, 8f, 0).childAlignment = TextAnchor.UpperLeft;

            _nameText = UIKit.CreateText(block, string.Empty, 30f, TextAlignmentOptions.Left, UIKit.TextColor);
            _floorText = UIKit.CreateText(block, string.Empty, 22f, TextAlignmentOptions.Left, UIKit.MutedText);
            _healthBar = new HudBar(block, "Health", HealthColor);
            _energyBar = new HudBar(block, "Energy", EnergyColor);
            _defenseBar = new HudBar(block, "Defense", ArmorColor);
            _xpBar = new HudBar(block, "XP", XpColor);
            _goldText = UIKit.CreateText(block, string.Empty, 26f, TextAlignmentOptions.Left, XpColor);
            _debtText = UIKit.CreateText(block, string.Empty, 22f, TextAlignmentOptions.Left, UIKit.WarningText);
            _pointsText = UIKit.CreateText(block, string.Empty, 22f, TextAlignmentOptions.Left, UIKit.Accent);

            RectTransform badges = UIKit.CreateGroup(block, "Status Badges");
            UIKit.AddHorizontalLayout(badges, 8f, 0).childAlignment = TextAnchor.MiddleLeft;
            UIKit.SetSize(badges, 30f);
            _slowedBadge = CreateBadge(badges, "Slowed", SlowedColor);
            _poisonedBadge = CreateBadge(badges, "Poisoned", PoisonedColor);
            _combatBadge = CreateBadge(badges, "In combat", CombatColor);

            BuildAbilityBar(canvas.transform);
        }

        // Bottom-center row: Shift (dodge or blink, slot 7), Q, then 1–5. Slots are placed by anchors (not a
        // layout group), so they never shift.
        private void BuildAbilityBar(Transform canvas)
        {
            int[] slotNumbers = { 7, 6, 1, 2, 3, 4, 5 };
            string[] keyLabels = { "Shift", "Q", "1", "2", "3", "4", "5" };
            const float slotWidth = 130f;
            const float gap = 8f;

            RectTransform bar = UIKit.CreateGroup(canvas, "Ability Bar");
            bar.anchorMin = new Vector2(0.5f, 0.05f);
            bar.anchorMax = new Vector2(0.5f, 0.05f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = new Vector2(slotNumbers.Length * slotWidth + (slotNumbers.Length - 1) * gap, 80f);
            _abilityBar = bar.gameObject;

            _abilitySlots = new AbilitySlotView[slotNumbers.Length];
            for (int i = 0; i < slotNumbers.Length; i++)
            {
                RectTransform slot = UIKit.CreatePanel(bar, "Slot " + keyLabels[i], new Color(0f, 0f, 0f, 0.6f));
                slot.anchorMin = new Vector2(0f, 0f);
                slot.anchorMax = new Vector2(0f, 1f);
                slot.pivot = new Vector2(0f, 0.5f);
                slot.anchoredPosition = new Vector2(i * (slotWidth + gap), 0f);
                slot.sizeDelta = new Vector2(slotWidth, 0f);
                _abilitySlots[i] = new AbilitySlotView(slot, slotNumbers[i], keyLabels[i]);
            }
        }

        // A small dark tag with colored text. Starts hidden; UpdateStatusBadges shows it while the effect is on.
        private static GameObject CreateBadge(Transform parent, string label, Color color)
        {
            RectTransform badge = UIKit.CreatePanel(parent, label + " Badge", new Color(0f, 0f, 0f, 0.6f));
            UIKit.SetSize(badge, 30f, 130f).flexibleWidth = 0f;
            TextMeshProUGUI text = UIKit.CreateText(badge, label, 20f, TextAlignmentOptions.Center, color);
            UIKit.Stretch(text.rectTransform);
            badge.gameObject.SetActive(false);
            return badge.gameObject;
        }

        /// <summary>
        /// One ability slot: key label, ability name, a dark overlay that shrinks as the cooldown runs out,
        /// and the seconds left. The name turns grey when there isn't enough energy. Text only changes when needed.
        /// Flash(color) tints the slot's background, which fades back to normal over FlashDuration.
        /// </summary>
        private class AbilitySlotView
        {
            private static readonly Color CooldownShade = new Color(0f, 0f, 0f, 0.65f);
            private const float FlashDuration = 0.35f;

            private readonly UnityEngine.UI.Image _background;
            private readonly Color _normalColor;
            private Color _flashColor;
            private float _flashStartTime;
            private bool _isFlashing;

            private readonly RectTransform _cooldownOverlay;
            private readonly TextMeshProUGUI _nameText;
            private readonly TextMeshProUGUI _cooldownText;
            private AbilityDefinition _lastAbility;
            private int _lastTenths = -1;
            private bool _lastAffordable = true;
            private bool _hasShown;

            public AbilitySlotView(RectTransform slot, int slotNumber, string keyLabel)
            {
                SlotNumber = slotNumber;

                // Cached once here, when the slot is built (not looked up every frame).
                _background = slot.GetComponent<UnityEngine.UI.Image>();
                _normalColor = _background.color;

                _cooldownOverlay = UIKit.CreatePanel(slot, "Cooldown", CooldownShade);
                UIKit.Stretch(_cooldownOverlay);
                _cooldownOverlay.anchorMax = new Vector2(1f, 0f);

                TextMeshProUGUI key = UIKit.CreateText(slot, keyLabel, 20f, TextAlignmentOptions.TopLeft, UIKit.Accent);
                UIKit.Stretch(key.rectTransform);
                key.rectTransform.offsetMin = new Vector2(8f, 4f);
                key.rectTransform.offsetMax = new Vector2(-8f, -4f);

                _nameText = UIKit.CreateText(slot, string.Empty, 18f, TextAlignmentOptions.Center, UIKit.TextColor);
                UIKit.Stretch(_nameText.rectTransform);
                _nameText.rectTransform.offsetMin = new Vector2(6f, 4f);
                _nameText.rectTransform.offsetMax = new Vector2(-6f, -20f);
                UIKit.FitText(_nameText, 12f);

                _cooldownText = UIKit.CreateText(slot, string.Empty, 26f, TextAlignmentOptions.Center, UIKit.TextColor);
                UIKit.Stretch(_cooldownText.rectTransform);
            }

            public int SlotNumber { get; }

            /// <summary>Starts (or restarts) a flash in this color.</summary>
            public void Flash(Color color)
            {
                _flashColor = color;
                _flashStartTime = Time.unscaledTime;
                _isFlashing = true;
                _background.color = color;
            }

            /// <summary>Called every frame by the HUD; fades an active flash back to the normal background.</summary>
            public void UpdateFlash()
            {
                if (!_isFlashing)
                {
                    return;
                }

                // Unscaled time, so a flash that starts right before a pause still finishes.
                float progress = (Time.unscaledTime - _flashStartTime) / FlashDuration;
                if (progress >= 1f)
                {
                    _background.color = _normalColor;
                    _isFlashing = false;
                    return;
                }

                _background.color = Color.Lerp(_flashColor, _normalColor, progress);
            }

            public void Show(AbilityDefinition ability, float cooldownRemaining, int energy)
            {
                // Cooldown shown to a tenth of a second; 0 when ready.
                int tenths = ability != null ? Mathf.CeilToInt(cooldownRemaining * 10f) : 0;
                bool affordable = ability == null || energy >= ability.EnergyCost;

                if (_hasShown && ability == _lastAbility && tenths == _lastTenths && affordable == _lastAffordable)
                {
                    return;
                }

                _hasShown = true;
                _lastAbility = ability;
                _lastTenths = tenths;
                _lastAffordable = affordable;

                _nameText.text = ability != null ? ability.DisplayName : string.Empty;
                _nameText.color = affordable ? UIKit.TextColor : UIKit.MutedText;

                float fraction = ability != null && ability.Cooldown > 0f ? Mathf.Clamp01(cooldownRemaining / ability.Cooldown) : 0f;
                _cooldownOverlay.anchorMax = new Vector2(1f, fraction);
                _cooldownText.text = tenths > 0 ? (tenths / 10f).ToString("0.0") : string.Empty;
            }
        }

        /// <summary>
        /// One labelled bar: a dark background with a colored fill whose right edge sits at the filled fraction.
        /// Moving the fill's anchor works without a sprite (an Image's Filled mode needs one).
        /// </summary>
        private class HudBar
        {
            private readonly RectTransform _fill;
            private readonly UnityEngine.UI.Image _fillImage;
            private readonly TextMeshProUGUI _label;
            private readonly string _name;
            private int _lastCurrent = -1;
            private int _lastMax = -1;

            public HudBar(Transform parent, string name, Color color)
            {
                _name = name;
                RectTransform background = UIKit.CreatePanel(parent, name + " Bar", new Color(0f, 0f, 0f, 0.6f));
                UIKit.SetSize(background, 30f);
                Root = background.gameObject;

                _fill = UIKit.CreatePanel(background, "Fill", color);
                UIKit.Stretch(_fill);
                _fillImage = _fill.GetComponent<UnityEngine.UI.Image>();

                _label = UIKit.CreateText(background, string.Empty, 20f, TextAlignmentOptions.Center, UIKit.TextColor);
                UIKit.Stretch(_label.rectTransform);
            }

            public GameObject Root { get; }

            public void SetColor(Color color)
            {
                _fillImage.color = color;
            }

            public void Set(int current, int max, string labelPrefix = null)
            {
                if (current == _lastCurrent && max == _lastMax)
                {
                    return;
                }

                _lastCurrent = current;
                _lastMax = max;
                float fraction = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
                SetLabel($"{labelPrefix ?? _name}  {current} / {max}", fraction);
            }

            public void SetLabel(string text, float fraction)
            {
                _fill.anchorMax = new Vector2(fraction, 1f);
                _label.text = text;
            }
        }
    }
}

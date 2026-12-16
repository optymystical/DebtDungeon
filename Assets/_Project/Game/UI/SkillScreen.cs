using System.Collections.Generic;
using DebtDungeon.Core;
using DebtDungeon.Player;
using DebtDungeon.Progression;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The character screen (Tab). Two pages:
    ///   Character: who you are, how each stat grows per level, HP, energy, burden, worn gear and owned abilities.
    ///   Skill Trees: buy skill tree nodes with skill points.
    /// Stats are no longer spent by hand (Beta): they grow by the preset's growth each level (CharacterData), so the
    /// Character page only reads them. All rules live in Progression (CharacterData, CharacterSkills); this class only
    /// draws them and passes clicks along, so refusals (in combat, no points) come back as text from the same rules.
    /// Buying a node in a tree the worn gear can't use asks first, since its abilities stay inactive until that gear
    /// is worn. It doesn't pause the game: since the QA sweep (Dec 16) it slows it to GameManager.MenuSlowMotionScale and
    /// blocks gameplay input while open. Put it on the GameManager's object in the Main scene, next to PlayerBootstrap.
    /// </summary>
    [DisallowMultipleComponent]
    public class SkillScreen : MonoBehaviour
    {
        private static readonly EquipmentSlot[] WornSlots =
            { EquipmentSlot.Weapon, EquipmentSlot.Armor, EquipmentSlot.Foci, EquipmentSlot.Shroud };

        private enum Page { Character, SkillTrees }

        [Tooltip("Leave empty to use the PlayerBootstrap on this object.")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        // Opens and closes the screen while playing. Dec 10: the project-wide "Player/Open Skills" action (Tab by
        // default), so Options > Controls can rebind it. Found in Awake.
        private const string ToggleActionPath = "Player/Open Skills";
        private InputAction _toggleAction;
        private TextMeshProUGUI _titleText;

        private CharacterData _character;
        private ICombatState _combatState;
        private PlayerEnergy _energy;
        private List<SkillTreeDefinition> _trees = new List<SkillTreeDefinition>();
        private bool _isDirty;
        private Page _page = Page.Character;

        // The in-combat value the open screen was last drawn with. Combat has no event, so Update compares
        // against this and redraws when it flips (buttons unlock as soon as combat ends, and lock if it starts).
        private bool _wasInCombat;

        private GameObject _root;

        // True while this screen has slowed the game and blocked gameplay input (QA sweep, Dec 16).
        private bool _isSlowingGame;

        // Header: one button per page. The open page's button is greyed out (not clickable).
        private Button _characterTabButton;
        private Button _treesTabButton;

        // Character page: three fixed columns.
        private GameObject _characterPage;
        private RectTransform _statsList;
        private RectTransform _resourcesList;
        private RectTransform _gearList;

        // Skill Trees page: a points line above the tree panels.
        private GameObject _treesPage;
        private TextMeshProUGUI _treePointsText;
        private RectTransform _treeRow;

        private TextMeshProUGUI _detailsText;
        private TextMeshProUGUI _statusText;

        // "Buy anyway?" box for trees the worn gear can't use. _pendingTree is the tree waiting for an answer.
        private GameObject _confirmPanel;
        private TextMeshProUGUI _confirmText;
        private Button _confirmCancelButton;
        private SkillTreeDefinition _pendingTree;

        private void Awake()
        {
            if (_bootstrap == null)
            {
                _bootstrap = GetComponent<PlayerBootstrap>();
            }

            _toggleAction = InputSystem.actions != null ? InputSystem.actions.FindAction(ToggleActionPath) : null;
            if (_toggleAction == null)
            {
                Debug.LogWarning("SkillScreen: the input action " + ToggleActionPath + " is missing, so the screen can't open.", this);
            }

            Build();
            _root.SetActive(false);
            _confirmPanel.SetActive(false);
        }

        private void Start()
        {
            if (_bootstrap == null || _bootstrap.Character == null)
            {
                Debug.LogError("SkillScreen needs a PlayerBootstrap with a spawned character.", this);
                enabled = false;
                return;
            }

            _character = _bootstrap.Character;
            _trees = _bootstrap.Catalog.GetSkillTrees(_character.Archetype);

            if (_bootstrap.PlayerObject != null)
            {
                // Null until Player's In-combat flag exists; null means "not in combat", so buying is allowed.
                _combatState = _bootstrap.PlayerObject.GetComponent<ICombatState>();
                // Null if the player has no energy component; the energy line then shows a dash.
                _energy = _bootstrap.PlayerObject.GetComponent<PlayerEnergy>();
            }

            _character.Progress.ProgressChanged += MarkDirty;
            _character.Stats.StatsChanged += MarkDirty;
            _character.Skills.SkillsChanged += MarkDirty;
            _character.Loadout.LoadoutChanged += MarkDirty;
        }

        private void OnEnable()
        {
            GameEvents.GameStateChanged += OnGameStateChanged;
            UITooltipTarget.HoverChanged += OnHoverChanged;
            KeyBindings.Changed += MarkDirty;
        }

        private void OnDisable()
        {
            GameEvents.GameStateChanged -= OnGameStateChanged;
            UITooltipTarget.HoverChanged -= OnHoverChanged;
            KeyBindings.Changed -= MarkDirty;

            // Leaving the scene with the screen open: don't leave the game slowed or the input blocked.
            if (_isSlowingGame)
            {
                _isSlowingGame = false;
                GameEvents.SetGameplayInputBlocked(false);
                GameManager.SetMenuSlowMotion(false);
            }
        }

        private void OnDestroy()
        {
            if (_character == null)
            {
                return;
            }

            _character.Progress.ProgressChanged -= MarkDirty;
            _character.Stats.StatsChanged -= MarkDirty;
            _character.Skills.SkillsChanged -= MarkDirty;
            _character.Loadout.LoadoutChanged -= MarkDirty;
        }

        private void Update()
        {
            if (_toggleAction != null && _toggleAction.WasPressedThisFrame() && GameEvents.CurrentGameState == GameState.Playing)
            {
                SetOpen(!_root.activeSelf);
            }

            if (_root.activeSelf)
            {
                bool inCombat = IsInCombat();
                if (inCombat != _wasInCombat)
                {
                    _wasInCombat = inCombat;
                    _isDirty = true;
                }
            }

            // Several events can fire in one frame (a level-up changes XP, stats and points); redraw once.
            if (_isDirty && _root.activeSelf)
            {
                _isDirty = false;
                Redraw();
            }
        }

        private void OnGameStateChanged(GameState previous, GameState current)
        {
            if (current != GameState.Playing)
            {
                SetOpen(false);
            }
        }

        private void SetOpen(bool open)
        {
            HideConfirm();
            _root.SetActive(open);

            // QA sweep (Dec 16): while this screen is open the game keeps running, but in slow motion, and the
            // player's gameplay input is ignored, so clicking a node doesn't swing the weapon (Core v1.20).
            if (_isSlowingGame != open)
            {
                _isSlowingGame = open;
                GameEvents.SetGameplayInputBlocked(open);
                GameManager.SetMenuSlowMotion(open);
            }

            if (!open)
            {
                return;
            }

            // The level-up banner says "Skill point ready: press TAB", so with a point to spend we open on the trees.
            // Otherwise the screen reopens on whichever page was last used.
            if (_character.Progress.UnspentSkillPoints > 0)
            {
                _page = Page.SkillTrees;
            }

            _wasInCombat = IsInCombat();
            _statusText.text = string.Empty;
            ShowPage(_page);
        }

        private void ShowPage(Page page)
        {
            _page = page;
            HideConfirm();
            _characterPage.SetActive(page == Page.Character);
            _treesPage.SetActive(page == Page.SkillTrees);

            // The open page's button can't be pressed, which also shows which page you're on.
            _characterTabButton.interactable = page != Page.Character;
            _treesTabButton.interactable = page != Page.SkillTrees;

            _detailsText.text = page == Page.Character
                ? "Hover a stat, gear or ability for details."
                : "Hover a tree or node for details.";
            Redraw();
        }

        private void MarkDirty()
        {
            _isDirty = true;
        }

        // Same rule Progression uses: no ICombatState means "not in combat".
        private bool IsInCombat()
        {
            return _combatState != null && _combatState.InCombat;
        }

        private void OnHoverChanged(string text)
        {
            if (_root.activeSelf && !string.IsNullOrEmpty(text))
            {
                _detailsText.text = text;
            }
        }

        // ----- Drawing -----

        // Only the open page is rebuilt; the hidden one is redrawn when it's shown (ShowPage calls Redraw).
        private void Redraw()
        {
            int points = _character.Progress.UnspentSkillPoints;
            UIKit.SetButtonLabel(_treesTabButton, points > 0 ? $"Skill Trees  ({points})" : "Skill Trees");
            _titleText.text = $"Character   ({KeyBindings.GetLabel(ToggleActionPath)} to close)";

            if (_page == Page.Character)
            {
                DrawStats();
                DrawResources();
                DrawGear();
            }
            else
            {
                DrawTrees();
            }
        }

        private void DrawStats()
        {
            UIKit.ClearChildren(_statsList);
            CharacterProgress progress = _character.Progress;
            PresetDefinition preset = _character.Preset;

            UIKit.CreateText(_statsList, _character.Name, 32f, TextAlignmentOptions.Left, UIKit.TextColor);
            if (preset != null)
            {
                TextMeshProUGUI presetLabel = UIKit.CreateText(_statsList, $"{_character.Archetype} · {preset.DisplayName}", 24f, TextAlignmentOptions.Left, UIKit.Accent);
                presetLabel.raycastTarget = true;
                UITooltipTarget.Attach(presetLabel, $"{preset.DisplayName}\nFocus: {preset.FocusStat} (grows fastest)\n\n{preset.Description}");
            }

            string xp = progress.IsMaxLevel ? "MAX" : $"{progress.CurrentXp} / {progress.XpToNextLevel}";
            UIKit.CreateText(_statsList, $"Level {progress.Level}   XP {xp}", 24f, TextAlignmentOptions.Left, UIKit.TextColor);

            // QA sweep (Dec 16, card "Barely anything causes critical damage"): Accuracy, its crit chance and growth
            int accuracy = CombatRules.BaseAccuracy + progress.AccuracyBonus;
            int critChance = Mathf.Clamp(accuracy - 100, 0, 100);
            TextMeshProUGUI accuracyLabel = UIKit.CreateText(_statsList,
                $"Accuracy  {accuracy}%   <color=#1E7A72>· crit {critChance}%</color>   <color=#7A6A52>+{CharacterProgress.AccuracyPerLevel}/lvl</color>",
                24f, TextAlignmentOptions.MidlineLeft, UIKit.TextColor);
            UIKit.SetSize(accuracyLabel, 44f);
            UIKit.FitText(accuracyLabel, 18f);
            accuracyLabel.raycastTarget = true; // so the tooltip can see the mouse
            UITooltipTarget.Attach(accuracyLabel,
                $"Accuracy {accuracy}%. Your chance to hit is your Accuracy (up to 100%), lowered by enemies that dodge.\n\n" +
                $"Any Accuracy over 100% is your crit chance: {critChance}% right now. A crit deals double damage.\n" +
                $"Grows by {CharacterProgress.AccuracyPerLevel} every level.");

            UIKit.CreateText(_statsList, "Stats", 28f, TextAlignmentOptions.Left, UIKit.TextColor);
            foreach (StatType stat in ArchetypeStats.GetStats(_character.Archetype))
            {
                int value = _character.Stats.GetStat(stat);
                float power = StatRules.GetPower(value);
                int growth = preset != null ? preset.GetGrowthPerLevel(stat) : 0;

                // Name the worn gear that scales with this stat, so it's clear which stats matter right now.
                string usedBy = GetGearUsingStat(stat);
                string usedByText = usedBy.Length > 0 ? $"   <color=#1E7A72>· {usedBy}</color>" : string.Empty;
                string growthText = growth > 0 ? $"   <color=#7A6A52>+{growth}/lvl</color>" : string.Empty;

                TextMeshProUGUI label = UIKit.CreateText(_statsList, $"{stat}  {value}{growthText}{usedByText}", 24f, TextAlignmentOptions.MidlineLeft, UIKit.TextColor);
                UIKit.SetSize(label, 44f);
                UIKit.FitText(label, 18f);
                label.raycastTarget = true; // so the tooltip can see the mouse

                string usedByTip = usedBy.Length > 0 ? $"\n\nUsed by your {usedBy}." : string.Empty;
                string growthTip = growth > 0 ? $"\nGrows by {growth} every level." : string.Empty;
                UITooltipTarget.Attach(label, $"{stat} {value}. Power = stat / 10 = {power:0.0}. Abilities and attacks that scale with {stat} multiply by this.{growthTip}{usedByTip}");
            }

            UIKit.CreateText(_statsList, "Stats rise on their own each level, by your preset's growth.", 20f, TextAlignmentOptions.Left, UIKit.MutedText);
        }

        private void DrawResources()
        {
            UIKit.ClearChildren(_resourcesList);

            UIKit.CreateText(_resourcesList, "Health", 28f, TextAlignmentOptions.Left, UIKit.TextColor);
            if (_bootstrap.PlayerHealth != null)
            {
                UIKit.CreateText(_resourcesList, $"Max HP {_bootstrap.PlayerHealth.MaxHealth}", 24f, TextAlignmentOptions.Left, UIKit.TextColor);
            }
            UIKit.CreateText(_resourcesList, "Constitution raises it. Health potions refill it.", 20f, TextAlignmentOptions.Left, UIKit.MutedText);

            // Energy is explained here rather than on the HUD (the HUD keeps only the orb).
            UIKit.CreateText(_resourcesList, "Energy", 28f, TextAlignmentOptions.Left, UIKit.TextColor);
            string energyLine = _energy != null ? $"Max Energy {_energy.MaxEnergy}" : "Max Energy -";
            UIKit.CreateText(_resourcesList, energyLine, 24f, TextAlignmentOptions.Left, UIKit.TextColor);
            UIKit.CreateText(_resourcesList, $"Abilities ({AbilityKeysText()}) spend energy. It refills on its own, a little every second, so if an ability won't fire, wait a moment.", 20f, TextAlignmentOptions.Left, UIKit.MutedText);

            UIKit.CreateText(_resourcesList, "Burden", 28f, TextAlignmentOptions.Left, UIKit.TextColor);
            Loadout loadout = _character.Loadout;
            int speed = Mathf.RoundToInt(loadout.MoveSpeedMultiplier * 100f);
            Color burdenColor = loadout.BurdenSteps > 0 ? UIKit.WarningText : UIKit.TextColor;
            UIKit.CreateText(_resourcesList, $"Burden {loadout.BurdenSteps}/{Loadout.MaxBurdenSteps}   Move speed {speed}%", 24f, TextAlignmentOptions.Left, burdenColor);
            UIKit.CreateText(_resourcesList, "Heavy gear and affixes add burden. Each step slows you down.", 20f, TextAlignmentOptions.Left, UIKit.MutedText);
        }

        private void DrawGear()
        {
            UIKit.ClearChildren(_gearList);

            UIKit.CreateText(_gearList, "Equipped", 28f, TextAlignmentOptions.Left, UIKit.TextColor);
            bool anyGear = false;
            foreach (EquipmentSlot slot in WornSlots)
            {
                EquipmentDefinition item = _character.Loadout.GetEquipped(slot);
                if (item == null)
                {
                    continue;
                }

                anyGear = true;
                string statNote = TryGetScalingStat(item, out StatType itemStat) ? $"  (uses {itemStat})" : string.Empty;
                TextMeshProUGUI label = UIKit.CreateText(_gearList, $"{slot}: {item.DisplayName}{statNote}", 22f, TextAlignmentOptions.Left, UIKit.TextColor);
                label.raycastTarget = true;
                UITooltipTarget.Attach(label, item.Description);
            }

            foreach (EquippedAffix affix in _character.Loadout.Affixes)
            {
                anyGear = true;
                UIKit.CreateText(_gearList, $"Affix: {affix.Affix.DisplayName} ({affix.Form})", 22f, TextAlignmentOptions.Left, UIKit.TextColor);
            }

            if (!anyGear)
            {
                UIKit.CreateText(_gearList, "Nothing worn.", 22f, TextAlignmentOptions.Left, UIKit.MutedText);
            }

            UIKit.CreateText(_gearList, "Owned abilities", 28f, TextAlignmentOptions.Left, UIKit.TextColor);
            List<OwnedSkillAbility> owned = _character.Skills.GetOwnedAbilities(_character.Loadout);
            if (owned.Count == 0)
            {
                UIKit.CreateText(_gearList, "None yet. Buy them on the Skill Trees page.", 22f, TextAlignmentOptions.Left, UIKit.MutedText);
            }

            foreach (OwnedSkillAbility row in owned)
            {
                string text = row.IsActive ? row.Ability.DisplayName : $"{row.Ability.DisplayName}  (inactive: {row.InactiveReason})";
                TextMeshProUGUI label = UIKit.CreateText(_gearList, text, 22f, TextAlignmentOptions.Left, row.IsActive ? UIKit.TextColor : UIKit.WarningText);
                label.raycastTarget = true;
                UITooltipTarget.Attach(label, DescribeAbility(row.Ability, null));
            }

            int points = _character.Progress.UnspentSkillPoints;
            if (points > 0)
            {
                string plural = points == 1 ? string.Empty : "s";
                UIKit.CreateText(_gearList, $"{points} skill point{plural} to spend on the Skill Trees page.", 22f, TextAlignmentOptions.Left, UIKit.Accent);
            }
        }

        private void DrawTrees()
        {
            int points = _character.Progress.UnspentSkillPoints;
            _treePointsText.text = $"Skill points: {points}   (one per level)";

            UIKit.ClearChildren(_treeRow);
            if (_trees.Count == 0)
            {
                TextMeshProUGUI none = UIKit.CreateText(_treeRow, "No skill trees for this archetype yet.", 26f, TextAlignmentOptions.Center, UIKit.MutedText);
                UIKit.Stretch(none.rectTransform);
                return;
            }

            // Dec 13: trees that need gear (Martial's weapon and armor trees) only show while that gear is worn.
            // Points already spent in a hidden tree stay spent; the tree comes back when its gear is worn again.
            List<SkillTreeDefinition> shownTrees = GetShownTrees();
            int hiddenCount = _trees.Count - shownTrees.Count;
            if (hiddenCount > 0)
            {
                _treePointsText.text += hiddenCount == 1
                    ? "   ·   1 tree hidden: its gear isn't worn"
                    : $"   ·   {hiddenCount} trees hidden: their gear isn't worn";
            }

            if (shownTrees.Count == 0)
            {
                TextMeshProUGUI none = UIKit.CreateText(_treeRow, "Wear a weapon or armor to see its skill tree.", 26f, TextAlignmentOptions.Center, UIKit.MutedText);
                UIKit.Stretch(none.rectTransform);
                return;
            }

            CharacterSkills skills = _character.Skills;
            List<RectTransform> panels = new List<RectTransform>();
            foreach (SkillTreeDefinition tree in shownTrees)
            {
                RectTransform panel = UIKit.CreatePanel(_treeRow, tree.DisplayName, UIKit.PanelColor);
                panels.Add(panel);
                UIKit.AddVerticalLayout(panel, 8f, 16);

                TextMeshProUGUI title = UIKit.CreateText(panel, tree.DisplayName, 30f, TextAlignmentOptions.Center, UIKit.TextColor);
                title.raycastTarget = true;
                UITooltipTarget.Attach(title, tree.Description);

                string gearNote = tree.GetEquipmentNote();
                if (gearNote != null)
                {
                    bool usable = tree.IsUsableWith(_character.Loadout);
                    string gearText = usable ? gearNote + " (worn)" : gearNote + " (not worn: abilities inactive)";
                    UIKit.CreateText(panel, gearText, 22f, TextAlignmentOptions.Center, usable ? UIKit.MutedText : UIKit.WarningText);
                }

                for (int i = 0; i < tree.NodeCount; i++)
                {
                    DrawNode(panel, tree, i, skills);
                }
            }

            // The trees share their area equally, pinned with anchors so they never move.
            UIKit.PlaceColumns(16f, panels.ToArray());
        }

        // The archetype's trees minus any whose required gear isn't worn. Trees with no gear requirement (all of
        // Magic's) always show. Checked on every redraw, so swapping armor at the station updates the list.
        private List<SkillTreeDefinition> GetShownTrees()
        {
            List<SkillTreeDefinition> shown = new List<SkillTreeDefinition>();
            foreach (SkillTreeDefinition tree in _trees)
            {
                if (!tree.RequiresEquipment || tree.IsUsableWith(_character.Loadout))
                {
                    shown.Add(tree);
                }
            }

            return shown;
        }

        private void DrawNode(Transform panel, SkillTreeDefinition tree, int index, CharacterSkills skills)
        {
            SkillNode node = tree.Nodes[index];
            SkillNodeState state = skills.GetNodeState(tree, index);
            AbilityDefinition ability = node.GrantedAbilities.Count > 0 ? node.GrantedAbilities[0] : null;
            string abilityName = ability != null ? ability.DisplayName : "?";
            string tooltip = DescribeAbility(ability, node.GetUpgradeNote());

            if (state == SkillNodeState.Next)
            {
                SkillTreeDefinition choice = tree; // copy for the click handler
                Button unlock = UIKit.CreateButton(panel, $"{index + 1}. Unlock {abilityName}", () => UnlockNext(choice), 56f);
                unlock.interactable = skills.CanUnlockNextNode(tree, _combatState, out string reason);
                UITooltipTarget.Attach(unlock, unlock.interactable ? tooltip : reason + "\n\n" + tooltip);
                return;
            }

            string stateText = state == SkillNodeState.Owned ? "Owned" : "Locked";
            Color color = state == SkillNodeState.Owned ? UIKit.Accent : UIKit.MutedText;
            TextMeshProUGUI label = UIKit.CreateText(panel, $"{index + 1}. {abilityName}  ({stateText})", 24f, TextAlignmentOptions.Left, color);
            label.raycastTarget = true;
            UITooltipTarget.Attach(label, tooltip);
        }

        // The stat an item scales with: the weapon's or Foci's attack stat, or the armor's or Shroud's defensive stat.
        // Affixes and other items don't scale, so they return false.
        private static bool TryGetScalingStat(EquipmentDefinition item, out StatType stat)
        {
            if (item is WeaponDefinition weapon)
            {
                stat = weapon.ScalingStat;
                return true;
            }
            if (item is FociDefinition foci)
            {
                stat = foci.ScalingStat;
                return true;
            }
            if (item is ArmorDefinition armor)
            {
                stat = armor.ScalingStat;
                return true;
            }
            if (item is ShroudDefinition shroud)
            {
                stat = shroud.ScalingStat;
                return true;
            }

            stat = default;
            return false;
        }

        // Names of the worn items that scale with this stat, e.g. "Sword" or "Leather Coat". Empty if none.
        private string GetGearUsingStat(StatType stat)
        {
            string names = string.Empty;
            foreach (EquipmentSlot slot in WornSlots)
            {
                EquipmentDefinition item = _character.Loadout.GetEquipped(slot);
                if (item != null && TryGetScalingStat(item, out StatType itemStat) && itemStat == stat)
                {
                    names = names.Length == 0 ? item.DisplayName : names + ", " + item.DisplayName;
                }
            }
            return names;
        }

        // ----- Actions -----

        // Trees can be bought without their gear (Alpha rule), but their abilities stay inactive until it's worn,
        // so a tree the current gear can't use asks first instead of spending the point straight away.
        private void UnlockNext(SkillTreeDefinition tree)
        {
            if (!tree.IsUsableWith(_character.Loadout))
            {
                ShowConfirm(tree);
                return;
            }

            TryUnlock(tree);
        }

        private void TryUnlock(SkillTreeDefinition tree)
        {
            if (!_character.Skills.TryUnlockNextNode(tree, _combatState, out string reason))
            {
                _statusText.text = reason;
            }
        }

        private void ShowConfirm(SkillTreeDefinition tree)
        {
            _pendingTree = tree;
            string need = tree.GetEquipmentNote() ?? "Needs different gear";
            _confirmText.text = $"{tree.DisplayName}: {need}, and you're not wearing it.\n\n" +
                                "Its abilities won't work until you do. Spend a skill point anyway?";
            _confirmPanel.SetActive(true);

            // Cancel first, so pressing Enter by accident doesn't spend the point.
            UIKit.Select(_confirmCancelButton);
        }

        private void ConfirmUnlock()
        {
            SkillTreeDefinition tree = _pendingTree;
            HideConfirm();
            if (tree != null)
            {
                TryUnlock(tree); // the normal rules still apply (in combat, no points)
            }
        }

        private void HideConfirm()
        {
            _pendingTree = null;
            if (_confirmPanel != null)
            {
                _confirmPanel.SetActive(false);
            }
        }

        // ----- Helpers -----

        // "1 2 3 4 5 and Q" from the live bindings, so the explanations follow Options > Controls.
        private static string AbilityKeysText()
        {
            string keys = string.Empty;
            for (int i = 1; i <= 5; i++)
            {
                keys += (i > 1 ? " " : string.Empty) + KeyBindings.GetLabel("Player/Ability " + i);
            }

            return keys + " and " + KeyBindings.GetLabel("Player/Defensive Ability");
        }

        private static string DescribeAbility(AbilityDefinition ability, string upgradeNote)
        {
            if (ability == null)
            {
                return string.Empty;
            }

            string kind = ability.Kind == AbilityKind.Passive ? "Passive"
                : ability.Kind == AbilityKind.Defensive ? KeyBindings.GetLabel("Player/Defensive Ability") + " (defensive)"
                : "Keys " + AbilityKeysText();
            string cost = ability.Kind == AbilityKind.Passive ? string.Empty : $"   Energy {ability.EnergyCost}   Cooldown {ability.Cooldown:0.#} s";
            string upgrade = string.IsNullOrEmpty(upgradeNote) ? string.Empty : upgradeNote + "\n";
            return $"{ability.DisplayName}\n{upgrade}{kind}{cost}\n\n{ability.Description}";
        }

        // A panel holding a vertical list; returns the list (where the rows go) and hands back the panel to place.
        private static RectTransform CreateColumn(Transform parent, string name, out RectTransform panel)
        {
            panel = UIKit.CreatePanel(parent, name, UIKit.PanelColor);
            UIKit.AddVerticalLayout(panel, 8f, 20);
            RectTransform list = UIKit.CreateGroup(panel, name + " List");
            UIKit.AddVerticalLayout(list, 8f, 0);
            return list;
        }

        private void Build()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "Skill Screen Canvas", 50);
            _root = canvas.gameObject;

            RectTransform backdrop = UIKit.CreatePanel(canvas.transform, "Backdrop", new Color(0f, 0f, 0f, 0.85f));
            UIKit.Stretch(backdrop);
            UIKit.AddVerticalLayout(backdrop, 16f, 48);

            // Header: the title takes the spare width; the two page buttons keep a fixed width on the right.
            RectTransform header = UIKit.CreateGroup(backdrop, "Header");
            UIKit.AddHorizontalLayout(header, 16f, 0).childForceExpandWidth = false;
            UIKit.SetSize(header, 64f);
            _titleText = UIKit.CreateText(header, "Character", 44f, TextAlignmentOptions.MidlineLeft, UIKit.TitleOnDark);
            UIKit.SetSize(_titleText, 64f).flexibleWidth = 1f;
            _characterTabButton = UIKit.CreateButton(header, "Character", () => ShowPage(Page.Character), 60f);
            UIKit.SetSize(_characterTabButton, 60f, 260f);
            _treesTabButton = UIKit.CreateButton(header, "Skill Trees", () => ShowPage(Page.SkillTrees), 60f);
            UIKit.SetSize(_treesTabButton, 60f, 300f);

            // Both pages fill the same fixed-height area; only one is active at a time.
            RectTransform pageArea = UIKit.CreateGroup(backdrop, "Page Area");
            UIKit.SetSize(pageArea, 640f);

            // Character page: stats 1, resources 1, gear and abilities 1.2. No layout group on the page itself:
            // the columns are pinned with anchors (UIKit.PlaceColumns), so they never move as text changes.
            RectTransform characterPage = UIKit.CreateGroup(pageArea, "Character Page");
            UIKit.Stretch(characterPage);
            _characterPage = characterPage.gameObject;
            _statsList = CreateColumn(characterPage, "Stats", out RectTransform statsPanel);
            _resourcesList = CreateColumn(characterPage, "Resources", out RectTransform resourcesPanel);
            _gearList = CreateColumn(characterPage, "Gear", out RectTransform gearPanel);
            UIKit.PlaceColumns(24f, new[] { statsPanel, resourcesPanel, gearPanel }, new[] { 1f, 1f, 1.2f });

            // Skill Trees page: the points line on top, the tree panels filling the rest.
            RectTransform treesPage = UIKit.CreateGroup(pageArea, "Skill Trees Page");
            UIKit.Stretch(treesPage);
            UIKit.AddVerticalLayout(treesPage, 12f, 0);
            _treesPage = treesPage.gameObject;
            _treePointsText = UIKit.CreateText(treesPage, string.Empty, 28f, TextAlignmentOptions.Center, UIKit.TitleOnDark);
            _treeRow = UIKit.CreateGroup(treesPage, "Trees");
            UIKit.SetSize(_treeRow, 580f);

            RectTransform details = UIKit.CreatePanel(backdrop, "Details", UIKit.PanelColor);
            UIKit.SetSize(details, 190f);
            UIKit.AddVerticalLayout(details, 4f, 16);
            _detailsText = UIKit.CreateText(details, string.Empty, 24f, TextAlignmentOptions.TopLeft, UIKit.TextColor);
            UIKit.FitText(_detailsText, 18f); // long ability descriptions shrink to fit, but never below 18
            _statusText = UIKit.CreateText(backdrop, string.Empty, 24f, TextAlignmentOptions.Center, UIKit.WarningOnDark);

            // The unusable-tree confirmation, drawn over everything else on this canvas.
            RectTransform confirm = UIKit.CreatePanel(canvas.transform, "Confirm Unusable Tree", UIKit.Backdrop);
            UIKit.Stretch(confirm);
            _confirmPanel = confirm.gameObject;
            RectTransform window = UIKit.CreatePanel(confirm, "Window", UIKit.PanelColor);
            UIKit.Center(window, new Vector2(760f, 420f));
            UIKit.AddVerticalLayout(window, 16f, 40);
            UIKit.CreateText(window, "Buy this tree?", 48f, TextAlignmentOptions.Center, UIKit.Accent);
            _confirmText = UIKit.CreateText(window, string.Empty, 26f, TextAlignmentOptions.Center, UIKit.TextColor);
            UIKit.CreateButton(window, "Buy Anyway", ConfirmUnlock, 60f);
            _confirmCancelButton = UIKit.CreateButton(window, "Cancel", HideConfirm, 60f);
        }
    }
}

using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Progression
{
    /// <summary>
    /// A ready-made character: archetype, the three starting stats, how much each stat grows per level, and a
    /// default loadout. Progression rework (Dec 9): there are no stat points any more. Each preset focuses on one of
    /// its archetype's 3 stats, and every level-up raises all 3 by the preset's growth (focus +2, the others +1).
    /// The creator builds a character from one of these, then lets the player change the loadout.
    /// Design data only: never change these values at runtime.
    /// </summary>
    [CreateAssetMenu(fileName = "Preset_New", menuName = "Debt Dungeon/Preset")]
    public class PresetDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string _displayName;

        [SerializeField, TextArea] private string _description;

        [SerializeField] private Archetype _archetype = Archetype.Martial;

        [Header("Starting Stats (in the archetype's order; focus 12, then 11 and 10)")]
        [Tooltip("Martial: Strength. Magic: Reach.")]
        [SerializeField, Min(0)] private int _firstAttackStat = 10;

        [Tooltip("Martial: Dexterity. Magic: Grasp.")]
        [SerializeField, Min(0)] private int _secondAttackStat = 10;

        [Tooltip("Martial: Constitution. Magic: Build. Drives max HP.")]
        [SerializeField, Min(0)] private int _defensiveStat = 10;

        [Header("Growth per Level (same order; the focus stat grows fastest)")]
        [Tooltip("Martial: Strength. Magic: Reach.")]
        [SerializeField, Min(0)] private int _firstAttackGrowth = 1;

        [Tooltip("Martial: Dexterity. Magic: Grasp.")]
        [SerializeField, Min(0)] private int _secondAttackGrowth = 1;

        [Tooltip("Martial: Constitution. Magic: Build.")]
        [SerializeField, Min(0)] private int _defensiveGrowth = 1;

        [Header("Default Loadout")]
        [Tooltip("Weapon, armor, Foci or Shroud the character starts with. Must all be this archetype's gear.")]
        [SerializeField] private List<EquipmentDefinition> _startingEquipment = new List<EquipmentDefinition>();

        /// <summary>Name shown in the creator, e.g. "Bladesworn".</summary>
        public string DisplayName => _displayName;

        /// <summary>Creator description.</summary>
        public string Description => _description;

        /// <summary>The preset's archetype.</summary>
        public Archetype Archetype => _archetype;

        /// <summary>
        /// The stat this preset is built around: the one that grows fastest (the first one if two tie).
        /// Shown in the creator, e.g. "Breaker (Strength)".
        /// </summary>
        public StatType FocusStat
        {
            get
            {
                int firstStat = (int)_archetype * StatRules.StatsPerArchetype;
                StatType focus = (StatType)firstStat;

                for (int i = 1; i < StatRules.StatsPerArchetype; i++)
                {
                    StatType stat = (StatType)(firstStat + i);
                    if (GetGrowthPerLevel(stat) > GetGrowthPerLevel(focus))
                    {
                        focus = stat;
                    }
                }

                return focus;
            }
        }

        /// <summary>The default gear, in the order it's equipped.</summary>
        public IReadOnlyList<EquipmentDefinition> StartingEquipment => _startingEquipment;

        /// <summary>The starting value for one of the archetype's stats. 0 for other archetypes' stats.</summary>
        public int GetStartingStat(StatType stat)
        {
            if (!StatRules.BelongsTo(stat, _archetype))
            {
                return 0;
            }

            return PickBySlot(stat, _firstAttackStat, _secondAttackStat, _defensiveStat);
        }

        /// <summary>How much one of the archetype's stats rises on every level-up. 0 for other archetypes' stats.</summary>
        public int GetGrowthPerLevel(StatType stat)
        {
            if (!StatRules.BelongsTo(stat, _archetype))
            {
                return 0;
            }

            return PickBySlot(stat, _firstAttackGrowth, _secondAttackGrowth, _defensiveGrowth);
        }

        // Position within the archetype's group of 3: 0 and 1 are attack stats, 2 is the defensive stat.
        private static int PickBySlot(StatType stat, int first, int second, int defensive)
        {
            int slot = (int)stat % StatRules.StatsPerArchetype;
            switch (slot)
            {
                case 0:
                    return first;
                case 1:
                    return second;
                default:
                    return defensive;
            }
        }

        /// <summary>Builds a fresh character's stats from this preset.</summary>
        public CharacterStats CreateStats()
        {
            CharacterStats stats = new CharacterStats(_archetype);
            int firstStat = (int)_archetype * StatRules.StatsPerArchetype;

            for (int i = 0; i < StatRules.StatsPerArchetype; i++)
            {
                StatType stat = (StatType)(firstStat + i);
                stats.SetBaseStat(stat, GetStartingStat(stat));
            }

            return stats;
        }

        /// <summary>
        /// Equips the default gear onto a loadout. Returns false (and logs why) if any item is refused,
        /// which means the preset asset is set up wrong.
        /// </summary>
        public bool TryApplyStartingLoadout(Loadout loadout)
        {
            bool allEquipped = true;

            for (int i = 0; i < _startingEquipment.Count; i++)
            {
                if (!loadout.TryEquip(_startingEquipment[i], out string refusalReason))
                {
                    Debug.LogError($"{name}: starting item refused. {refusalReason}", this);
                    allEquipped = false;
                }
            }

            return allEquipped;
        }

        /// <summary>Editor check: warns about gear from another archetype, which the loadout would refuse.</summary>
        private void OnValidate()
        {
            for (int i = 0; i < _startingEquipment.Count; i++)
            {
                EquipmentDefinition item = _startingEquipment[i];
                if (item != null && item.Archetype != _archetype)
                {
                    Debug.LogWarning($"{name}: {item.name} is {item.Archetype} gear, but this is a {_archetype} preset.", this);
                }
            }
        }
    }
}

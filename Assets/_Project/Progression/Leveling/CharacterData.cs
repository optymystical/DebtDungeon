using DebtDungeon.Core;

namespace DebtDungeon.Progression
{
    /// <summary>
    /// Everything about the player's character in one object: name, stats, loadout and progress.
    /// The creator builds it from a preset; Game carries it from the MainMenu scene into the run.
    /// Progression rework (Dec 9): stats grow on their own. Every level-up adds the preset's growth to each of the
    /// archetype's 3 stats, so there are no stat points to spend.
    /// </summary>
    public class CharacterData
    {
        private const string DefaultName = "Unnamed Debtor";

        private CharacterData(string name, PresetDefinition preset, CharacterStats stats, Loadout loadout,
            CharacterProgress progress, CharacterSkills skills)
        {
            Name = name;
            Preset = preset;
            Stats = stats;
            Loadout = loadout;
            Progress = progress;
            Skills = skills;

            // The character owns its progress, so this subscription lives exactly as long as both do.
            Progress.LeveledUp += ApplyLevelGrowth;
        }

        /// <summary>The character's name. A blank name becomes "Unnamed Debtor".</summary>
        public string Name { get; }

        /// <summary>The preset the character was built from. Its growth raises the stats on every level-up.</summary>
        public PresetDefinition Preset { get; }

        /// <summary>The character's archetype.</summary>
        public Archetype Archetype => Stats.Archetype;

        /// <summary>Base stats plus modifiers. Other modules read these as IStatProvider.</summary>
        public CharacterStats Stats { get; }

        /// <summary>Worn gear.</summary>
        public Loadout Loadout { get; }

        /// <summary>Level, XP and unspent skill points.</summary>
        public CharacterProgress Progress { get; }

        /// <summary>Skill tree nodes bought.</summary>
        public CharacterSkills Skills { get; }

        /// <summary>Builds a level-1 character from a preset: its stats, its default gear and a fresh progress track.</summary>
        public static CharacterData CreateFromPreset(PresetDefinition preset, string characterName, LevelCurveDefinition curve)
        {
            CharacterStats stats = preset.CreateStats();
            Loadout loadout = new Loadout(stats);
            preset.TryApplyStartingLoadout(loadout);
            return Assemble(characterName, preset, stats, loadout, curve);
        }

        /// <summary>Builds a level-1 character from the creator's blueprint: the preset's stats with the blueprint's gear.</summary>
        public static CharacterData CreateFromBlueprint(CharacterBlueprint blueprint)
        {
            CharacterStats stats = blueprint.Preset.CreateStats();
            Loadout loadout = new Loadout(stats);
            blueprint.ApplyLoadout(loadout);
            return Assemble(blueprint.Name, blueprint.Preset, stats, loadout, blueprint.LevelCurve);
        }

        /// <summary>The shared last step of both builders: tidy the name and add fresh progress and skills.</summary>
        private static CharacterData Assemble(string characterName, PresetDefinition preset, CharacterStats stats,
            Loadout loadout, LevelCurveDefinition curve)
        {
            string name = string.IsNullOrWhiteSpace(characterName) ? DefaultName : characterName.Trim();
            CharacterProgress progress = new CharacterProgress(curve);
            CharacterSkills skills = new CharacterSkills(stats.Archetype, progress);
            return new CharacterData(name, preset, stats, loadout, progress, skills);
        }

        // Runs once per level gained (CharacterProgress raises LeveledUp once per level, even for a big XP reward).
        // Raises each of the archetype's 3 base stats by the preset's growth. SetBaseStat raises StatsChanged, so max
        // HP, armor scaling and the stat panel all update from that.
        private void ApplyLevelGrowth(int newLevel)
        {
            if (Preset == null)
            {
                return; // only tests build characters without a preset
            }

            int firstStat = (int)Archetype * StatRules.StatsPerArchetype;

            for (int i = 0; i < StatRules.StatsPerArchetype; i++)
            {
                StatType stat = (StatType)(firstStat + i);
                int growth = Preset.GetGrowthPerLevel(stat);
                if (growth > 0)
                {
                    Stats.SetBaseStat(stat, Stats.GetBaseStat(stat) + growth);
                }
            }
        }
    }
}

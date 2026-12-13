using System.Collections.Generic;
using DebtDungeon.Core;
using NUnit.Framework;
using UnityEditor;

namespace DebtDungeon.Progression.Tests
{
    /// <summary>Checks the real preset assets in Data/Presets (Trello: "Presets").</summary>
    public class PresetTests
    {
        private const string PresetsFolder = "Assets/_Project/Data/Presets";
        private const int BaseMaxHealth = 50;
        private const int HealthPerPoint = 5;

        // Acceptance test (Trello): does each preset load with the right stats and gear?
        // Progression rework (Dec 9): the focus stat starts at 12, the other two at 11 and 10.
        // Dec 13: each Martial preset starts in one armor weight (Light, Medium, Heavy).
        [TestCase("Preset_Breaker", Archetype.Martial, 12, 10, 11, "greatsword", "leather_coat")]
        [TestCase("Preset_Bladesworn", Archetype.Martial, 11, 12, 10, "sword", "leather_jerkin")]
        [TestCase("Preset_Vanguard", Archetype.Martial, 11, 10, 12, "greatsword", "plate_mail")]
        [TestCase("Preset_Farseer", Archetype.Magic, 12, 10, 11, "scroll", "bastion")]
        [TestCase("Preset_Stormcaller", Archetype.Magic, 11, 12, 10, "wand", "bastion")]
        [TestCase("Preset_Warden", Archetype.Magic, 11, 10, 12, "scroll", "bastion")]
        public void Preset_LoadsWithRightStatsAndGear(
            string assetName,
            Archetype archetype,
            int firstAttack,
            int secondAttack,
            int defensive,
            params string[] gearIds)
        {
            PresetDefinition preset = LoadPreset(assetName);
            CharacterStats stats = preset.CreateStats();
            Loadout loadout = new Loadout(stats);

            Assert.AreEqual(archetype, stats.Archetype);
            int firstStat = (int)archetype * StatRules.StatsPerArchetype;
            Assert.AreEqual(firstAttack, stats.GetStat((StatType)firstStat));
            Assert.AreEqual(secondAttack, stats.GetStat((StatType)(firstStat + 1)));
            Assert.AreEqual(defensive, stats.GetStat((StatType)(firstStat + 2)));

            Assert.IsTrue(preset.TryApplyStartingLoadout(loadout), "A starting item was refused.");
            List<string> equippedIds = new List<string>();
            foreach (EquipmentSlot slot in new[] { EquipmentSlot.Weapon, EquipmentSlot.Armor, EquipmentSlot.Foci, EquipmentSlot.Shroud })
            {
                EquipmentDefinition item = loadout.GetEquipped(slot);
                if (item != null)
                {
                    equippedIds.Add(item.Id);
                }
            }

            CollectionAssert.AreEquivalent(gearIds, equippedIds);
        }

        // Each preset grows its focus stat by 2 per level and the other two by 1 (2-1-1).
        [TestCase("Preset_Breaker", StatType.Strength)]
        [TestCase("Preset_Bladesworn", StatType.Dexterity)]
        [TestCase("Preset_Vanguard", StatType.Constitution)]
        [TestCase("Preset_Farseer", StatType.Reach)]
        [TestCase("Preset_Stormcaller", StatType.Grasp)]
        [TestCase("Preset_Warden", StatType.Build)]
        public void Preset_FocusStatGrowsByTwo_OthersByOne(string assetName, StatType focus)
        {
            PresetDefinition preset = LoadPreset(assetName);
            int firstStat = (int)preset.Archetype * StatRules.StatsPerArchetype;

            Assert.AreEqual(focus, preset.FocusStat);
            for (int i = 0; i < StatRules.StatsPerArchetype; i++)
            {
                StatType stat = (StatType)(firstStat + i);
                Assert.AreEqual(stat == focus ? 2 : 1, preset.GetGrowthPerLevel(stat), stat.ToString());
            }

            Assert.AreEqual(0, preset.GetGrowthPerLevel(StatType.Willpower), "Other archetypes' stats never grow.");
        }

        [Test]
        public void ThereAreSixPresets_ThreePerBetaArchetype()
        {
            string[] guids = AssetDatabase.FindAssets("t:PresetDefinition", new[] { PresetsFolder });
            int martial = 0;
            int magic = 0;

            foreach (string guid in guids)
            {
                PresetDefinition preset = AssetDatabase.LoadAssetAtPath<PresetDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (preset.Archetype == Archetype.Martial)
                {
                    martial++;
                }
                else if (preset.Archetype == Archetype.Magic)
                {
                    magic++;
                }
            }

            Assert.AreEqual(3, martial);
            Assert.AreEqual(3, magic);
        }

        [Test]
        public void ConstitutionFocus_StartsWithMoreHealth()
        {
            int bladesworn = PlayerStats.CalculateMaxHealth(LoadPreset("Preset_Bladesworn").CreateStats(), BaseMaxHealth, HealthPerPoint);
            int vanguard = PlayerStats.CalculateMaxHealth(LoadPreset("Preset_Vanguard").CreateStats(), BaseMaxHealth, HealthPerPoint);

            Assert.AreEqual(100, bladesworn); // Constitution 10
            Assert.AreEqual(110, vanguard);   // Constitution 12
        }

        private static PresetDefinition LoadPreset(string assetName)
        {
            PresetDefinition preset = AssetDatabase.LoadAssetAtPath<PresetDefinition>($"{PresetsFolder}/{assetName}.asset");
            Assert.IsNotNull(preset, $"Missing {assetName}.asset in {PresetsFolder}");
            return preset;
        }
    }
}

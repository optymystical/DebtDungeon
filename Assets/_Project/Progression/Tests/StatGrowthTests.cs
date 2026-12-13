using DebtDungeon.Core;
using NUnit.Framework;
using UnityEngine;

namespace DebtDungeon.Progression.Tests
{
    /// <summary>
    /// Edit Mode tests for automatic stat growth (Trello: "Progression rework: skill points only, stats grow by
    /// preset"). Replaces the old stat-point tests; the file keeps its old name so its .meta stays valid.
    /// </summary>
    public class StatGrowthTests
    {
        private const string PresetPath = "Assets/_Project/Data/Presets/Preset_Vanguard.asset";

        [Test]
        public void LevelUp_GrowsEachStatByThePresetsGrowth()
        {
            CharacterData character = CharacterData.CreateFromPreset(LoadVanguard(), "Test", Curve());

            character.Progress.AddXp(50); // level 2

            Assert.AreEqual(12, character.Stats.GetStat(StatType.Strength));     // 11 + 1
            Assert.AreEqual(11, character.Stats.GetStat(StatType.Dexterity));    // 10 + 1
            Assert.AreEqual(14, character.Stats.GetStat(StatType.Constitution)); // 12 + 2 (focus)
        }

        [Test]
        public void SeveralLevelsAtOnce_GrowOncePerLevel()
        {
            CharacterData character = CharacterData.CreateFromPreset(LoadVanguard(), "Test", Curve());

            character.Progress.AddXp(160); // 50 for level 2, 100 for level 3

            Assert.AreEqual(3, character.Progress.Level);
            Assert.AreEqual(16, character.Stats.GetStat(StatType.Constitution)); // 12 + 2 + 2
        }

        [Test]
        public void AtLevelTen_FocusIsThirty_OthersAreTwenty()
        {
            CharacterData character = CharacterData.CreateFromPreset(LoadVanguard(), "Test", Curve());

            character.Progress.AddXp(100000); // straight to the cap: 9 level-ups

            Assert.AreEqual(10, character.Progress.Level);
            Assert.AreEqual(30, character.Stats.GetStat(StatType.Constitution)); // 12 + 9 x 2
            Assert.AreEqual(20, character.Stats.GetStat(StatType.Strength));     // 11 + 9
            Assert.AreEqual(19, character.Stats.GetStat(StatType.Dexterity));    // 10 + 9
        }

        [Test]
        public void ConstitutionGrowth_RaisesMaxHealthByTheFormula()
        {
            CharacterData character = CharacterData.CreateFromPreset(LoadVanguard(), "Test", Curve());

            character.Progress.AddXp(50); // Constitution 12 -> 14

            Assert.AreEqual(120, PlayerStats.CalculateMaxHealth(character.Stats, 50, 5));
        }

        [Test]
        public void OtherArchetypesStats_NeverGrow()
        {
            CharacterData character = CharacterData.CreateFromPreset(LoadVanguard(), "Test", Curve());

            character.Progress.AddXp(100000);

            Assert.AreEqual(0, character.Stats.GetStat(StatType.Reach));
            Assert.AreEqual(0, character.Stats.GetStat(StatType.Willpower));
        }

        [Test]
        public void BlankName_BecomesUnnamedDebtor()
        {
            CharacterData character = CharacterData.CreateFromPreset(LoadVanguard(), "   ", Curve());

            Assert.AreEqual("Unnamed Debtor", character.Name);
        }

        private static PresetDefinition LoadVanguard()
        {
            PresetDefinition preset = UnityEditor.AssetDatabase.LoadAssetAtPath<PresetDefinition>(PresetPath);
            Assert.IsNotNull(preset, $"Missing {PresetPath}");
            return preset;
        }

        private static LevelCurveDefinition Curve()
        {
            return ScriptableObject.CreateInstance<LevelCurveDefinition>();
        }
    }
}

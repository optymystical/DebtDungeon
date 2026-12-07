using System;
using System.Collections.Generic;
using DebtDungeon.Progression;
using NUnit.Framework;
using UnityEditor;

namespace DebtDungeon.Game.Tests
{
    /// <summary>Edit Mode tests for carrying the character between scenes (Trello: "Scene flow and bootstrap").</summary>
    public class RunSessionTests
    {
        private const string PresetPath = "Assets/_Project/Data/Presets/Preset_Bladesworn.asset";
        private const string CurvePath = "Assets/_Project/Data/Progression/LevelCurve_Default.asset";

        [SetUp]
        public void SetUp()
        {
            RunSession.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            RunSession.Clear();
        }

        [Test]
        public void WithoutABlueprint_NoCharacterIsBuilt()
        {
            Assert.IsFalse(RunSession.HasBlueprint);
            Assert.IsNull(RunSession.CreateCharacterForRun());
        }

        // Acceptance test (Trello, Game Manager card): does Retry start a fresh run?
        [Test]
        public void EachRun_GetsAFreshLevelOneCharacter()
        {
            RunSession.SetBlueprint(CreateBlueprint("Ada"));

            CharacterData firstRun = RunSession.CreateCharacterForRun();
            firstRun.Progress.AddXp(500);
            CharacterData retry = RunSession.CreateCharacterForRun();

            Assert.AreNotSame(firstRun, retry);
            Assert.AreEqual(1, retry.Progress.Level);
            Assert.AreEqual("Ada", retry.Name);
        }

        [Test]
        public void SettingNull_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => RunSession.SetBlueprint(null));
        }

        // Run seed card: a seed set from a bug report is the seed the floor gets built with - GR
        [Test]
        public void SetSeed_IsTheSeedUsed()
        {
            RunSession.SetSeed(424242);
            Assert.AreEqual(424242, RunSession.Seed);
        }

        [Test]
        public void RollNewSeed_StoresTheSeedItReturns()
        {
            int rolled = RunSession.RollNewSeed();
            Assert.AreEqual(rolled, RunSession.Seed);
        }

        // Next-floor card: a run is exactly 3 floors, and the depth never passes the last one
        [Test]
        public void AdvanceDepth_GoesFrom1To3_ThenStops()
        {
            RunSession.StartAtDepth(1);

            Assert.IsTrue(RunSession.AdvanceDepth());
            Assert.IsTrue(RunSession.AdvanceDepth());
            Assert.AreEqual(RunSession.FloorsPerRun, RunSession.Depth);
            Assert.IsTrue(RunSession.IsFinalFloor);
            Assert.IsFalse(RunSession.AdvanceDepth(), "Advanced past the last floor.");
            Assert.AreEqual(RunSession.FloorsPerRun, RunSession.Depth);
        }

        [Test]
        public void StartAtDepth_StaysInsideTheRun()
        {
            RunSession.StartAtDepth(0);
            Assert.AreEqual(1, RunSession.Depth);

            RunSession.StartAtDepth(99);
            Assert.AreEqual(RunSession.FloorsPerRun, RunSession.Depth);
        }

        // Each floor gets its own seed, and the same run seed always rebuilds the same floors
        [Test]
        public void FloorSeed_DiffersPerFloor_AndRepeatsForTheSameRun()
        {
            RunSession.SetSeed(424242);
            RunSession.StartAtDepth(1);
            int floorOne = RunSession.FloorSeed;
            RunSession.AdvanceDepth();
            int floorTwo = RunSession.FloorSeed;

            Assert.AreNotEqual(floorOne, floorTwo);

            RunSession.StartAtDepth(1);
            Assert.AreEqual(floorOne, RunSession.FloorSeed);
        }

        private static CharacterBlueprint CreateBlueprint(string characterName)
        {
            PresetDefinition preset = AssetDatabase.LoadAssetAtPath<PresetDefinition>(PresetPath);
            LevelCurveDefinition curve = AssetDatabase.LoadAssetAtPath<LevelCurveDefinition>(CurvePath);
            Assert.IsNotNull(preset, $"Missing {PresetPath}");
            Assert.IsNotNull(curve, $"Missing {CurvePath}");
            return new CharacterBlueprint(preset, characterName, new List<EquipmentDefinition>(preset.StartingEquipment), new List<EquippedAffix>(), curve);
        }
    }
}

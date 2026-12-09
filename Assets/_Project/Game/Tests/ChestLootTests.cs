using NUnit.Framework;

namespace DebtDungeon.Game.Tests
{
    /// <summary>Edit Mode tests for chest contents (Trello: "Chests").</summary>
    public class ChestLootTests
    {
        private const int Rolls = 500;
        private const int BaseGold = 15;
        private const int GoldPerDepth = 10;
        private const int Variance = 5;

        [Test]
        public void Gold_StaysInItsRange_OnEveryFloor()
        {
            System.Random random = new System.Random(1);
            for (int depth = 1; depth <= RunSession.FloorsPerRun; depth++)
            {
                int expected = BaseGold + GoldPerDepth * (depth - 1);
                for (int i = 0; i < Rolls; i++)
                {
                    int gold = ChestLoot.Roll(random, depth, BaseGold, GoldPerDepth, Variance, 0f).Gold;
                    Assert.That(gold, Is.InRange(expected - Variance, expected + Variance), "Floor " + depth);
                }
            }
        }

        // Exploring deeper pays off: floor 3 chests average more gold than floor 1's
        [Test]
        public void DeeperFloors_PayMoreGoldOnAverage()
        {
            Assert.Greater(AverageGold(3), AverageGold(1));
        }

        [Test]
        public void PotionChance_OfZeroAndOne_IsRespected()
        {
            System.Random random = new System.Random(2);
            for (int i = 0; i < Rolls; i++)
            {
                Assert.IsFalse(ChestLoot.Roll(random, 1, BaseGold, GoldPerDepth, Variance, 0f).Potions > 0);
                Assert.IsTrue(ChestLoot.Roll(random, 1, BaseGold, GoldPerDepth, Variance, 1f).Potions > 0);
            }
        }

        [Test]
        public void SameSeed_RollsTheSameLoot()
        {
            ChestReward first = ChestLoot.Roll(new System.Random(77), 2, BaseGold, GoldPerDepth, Variance, 0.25f);
            ChestReward second = ChestLoot.Roll(new System.Random(77), 2, BaseGold, GoldPerDepth, Variance, 0.25f);

            Assert.AreEqual(first.Gold, second.Gold);
            Assert.AreEqual(first.Potions > 0, second.Potions > 0);
        }

        private static float AverageGold(int depth)
        {
            System.Random random = new System.Random(3);
            int total = 0;
            for (int i = 0; i < Rolls; i++)
            {
                total += ChestLoot.Roll(random, depth, BaseGold, GoldPerDepth, Variance, 0f).Gold;
            }

            return (float)total / Rolls;
        }
    }
}

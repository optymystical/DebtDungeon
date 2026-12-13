using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>What one chest holds.</summary>
    public readonly struct ChestReward
    {
        public ChestReward(int gold, int potions)
        {
            Gold = gold;
            Potions = potions;
        }

        public int Gold { get; }
        public int Potions { get; }
    }

    /// <summary>Rolls chest contents. Deeper floors pay more; the same random sequence always gives the same loot.</summary>
    public static class ChestLoot
    {
        /// <summary>
        /// Gold is baseGold plus goldPerDepth for each floor below the first, give or take up to goldVariance (never below 1).
        /// The chest also holds up to three potions when a roll lands under potionChance.
        /// </summary>
        public static ChestReward Roll(System.Random random, int depth, int baseGold, int goldPerDepth, int goldVariance, float potionChance)
        {
            int gold = baseGold + goldPerDepth * (depth - 1) + random.Next(-goldVariance, goldVariance + 1);
            int potions = random.NextDouble() < potionChance ? 1 : 0;
            potions += random.NextDouble() < potionChance ? 1 : 0;
            potions += random.NextDouble() < potionChance ? 1 : 0;
            return new ChestReward(Mathf.Max(1, gold), potions);
        }
    }
}

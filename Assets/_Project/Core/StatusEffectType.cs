namespace DebtDungeon.Core
{
    /// <summary>
    /// The status effects anything in the game can apply (projectiles, traps, abilities) and receive
    /// (the player, units). Applied through IStatusReceiver.
    /// </summary>
    public enum StatusEffectType
    {
        /// <summary>Moves slower. Doesn't stack: reapplying refreshes the timer to whichever ends later.</summary>
        Slowed = 0,

        /// <summary>Takes Poison damage every second. Armor and Shrouds never absorb it. Doesn't stack: refreshes.</summary>
        Poisoned = 1,

        /// <summary>Buff from Flow State. Stacks up to 3 and fades over time. (Not built yet.)</summary>
        Strengthened = 2,

        /// <summary>Debuff from Flow State. Stacks up to 3 and fades over time. (Not built yet.)</summary>
        Weakened = 3,

        /// <summary>
        /// Core v1.19 (Chill). Attacks slower: magnitude is the attack-time multiplier (1.5 = windup and cooldown
        /// last 1.5x as long). Doesn't stack: reapplying refreshes the timer. AI units use it; the player ignores it.
        /// </summary>
        Chilled = 4,

        /// <summary>
        /// Core v1.19 (Degrade). Easier to hit: magnitude is the Accuracy added to attacks against it (20 = +20).
        /// Read through IDefenseModifier and CombatRules.RollHitAgainst. Doesn't stack: refreshes. AI units use it.
        /// </summary>
        Degraded = 5,

        /// <summary>
        /// Core v1.20 (QA sweep). On fire, from the Fire tree's Flame: magnitude is damage per tick, ticking like
        /// Poisoned (it used Poisoned as a stand-in before). Its own type so it can be shown (orange tint). AI units
        /// use it; the player ignores it.
        /// </summary>
        Burning = 6,

        /// <summary>
        /// Core v1.20 (QA sweep). Covered in acid, from the Acid tree's Glob: magnitude is damage per tick, ticking
        /// like Poisoned (it used Poisoned as a stand-in before). Its own type so it can be shown (yellow tint). AI
        /// units use it; the player ignores it.
        /// </summary>
        Stained = 7,
    }
}

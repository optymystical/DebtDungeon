using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    /// <summary>
    /// A passive skill (Limber, Close Quarters, Careful Steps, Frostbite, Chill, Degrade, Mark...): no key, no energy, always on while granted.
    /// It is a set of modifiers; AbilityRunner adds up the ones from every granted passive.
    /// Leave a field at 0 when the passive doesn't use it. Set Kind = Passive on every asset.
    /// </summary>
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Passive")]
    public class PassiveDefinition : AbilityDefinition
    {
        [Header("Limber: after one of your attacks lands")]
        [Tooltip("Accuracy added to your next attack after one of yours lands (above 100 = crit chance).")]
        [SerializeField] private int _accuracyBonusAfterHit;

        [Tooltip("Seconds that bonus waits for your next attack before it's lost.")]
        [SerializeField, Min(0f)] private float _bonusWindow = 3f;

        [Header("Close Quarters: defense")]
        [Tooltip("Accuracy added to enemy melee attacks against you (negative = harder to hit you).")]
        [SerializeField] private int _meleeAccuracyAgainstYou;

        [Header("Careful Steps & Trudge: movement")]
        [Tooltip("Burden steps taken off while this is granted (each step is 10% movement speed).")]
        [SerializeField, Min(0)] private int _burdenRelief;

        [Header("Nimble: movement")]
        [Tooltip("How much further dodging takes you while this is granted.")]
        [SerializeField, Min(0)] private float _dodgeDistanceMultiplier;

        [Header("Frostbite: defense")]
        [Tooltip("How much more Frostbite slows the target per increment.")]
        [SerializeField, Min(0f)] private float _slowIncrement;

        [Tooltip("How many stacks of Frostbite can be applied to the same target.")]
        [SerializeField, Min(0)] private int _maxFrostbiteStacks;

        [Header("Chill: Frost also slows attacks")]
        [Tooltip("Attack-time multiplier on enemies Frost slows (1.5 = their windup and cooldown take 50% longer). " +
                 "Leave 0 on other passives.")]
        [SerializeField, Min(0f)] private float _chillAttackTimeMultiplier;

        [Header("Degrade: Glob's acid makes enemies easier to hit")]
        [Tooltip("Accuracy added to every attack against an enemy stained by Glob (20 = one Advantage step; " +
                 "over 100 becomes crit chance).")]
        [SerializeField, Min(0)] private int _degradeAccuracy;

        [Header("Mark: bow hits build up on one target")]
        [Tooltip("Extra damage per Mark stack, as a fraction of the arrow's damage (0.15 = +15% per stack).")]
        [SerializeField, Range(0f, 1f)] private float _markDamagePerStack;

        [Tooltip("Most Mark stacks one target can have.")]
        [SerializeField, Min(0)] private int _markMaxStacks;

        [Tooltip("Seconds after your last bow hit on the Marked target before the Mark falls off.")]
        [SerializeField, Min(0f)] private float _markDuration = 5f;

        [Header("Melt: offense")]
        [Tooltip("How much damage Melt does when a melted enemy attacks.")]
        [SerializeField, Min(0)] private int _meltDamage;

        [Header("Ignition: offense")]
        [Tooltip("How much extra damage Flame does on Burning targets.")]
        [SerializeField, Min(0)] private int _ignitionDamage;

        [Header("Brand: offense")]
        [Tooltip("How much longer Flame's Burning lasts.")]
        [SerializeField, Min(0)] private int _brandDuration;

        public int AccuracyBonusAfterHit => _accuracyBonusAfterHit;
        public float BonusWindow => _bonusWindow;
        public int MeleeAccuracyAgainstYou => _meleeAccuracyAgainstYou;
        public int BurdenRelief => _burdenRelief;
        public float DodgeDistanceMultiplier => _dodgeDistanceMultiplier;
        public float SlowIncrement => _slowIncrement;
        public int MaxFrostbiteStacks => _maxFrostbiteStacks;
        public float ChillAttackTimeMultiplier => _chillAttackTimeMultiplier;
        public int DegradeAccuracy => _degradeAccuracy;
        public float MarkDamagePerStack => _markDamagePerStack;
        public int MarkMaxStacks => _markMaxStacks;
        public float MarkDuration => _markDuration;
        public int MeltDamage => _meltDamage;
        public int IgnitionDamage => _ignitionDamage;
        public int BrandDuration => _brandDuration;
    }
}

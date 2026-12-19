using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    // Sprint abilities: dodge for martial and blink for magic
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Sprint")]
    public class SprintSkillDefinition : SkillDefinition
    {
        // QA sweep (Dec 16, card "Dash animation": Shift played the sword swing): dodge and blink move the player,
        // they don't strike, so no attack frames (SkillDefinition.PlaysAttackAnimation).
        public override bool PlaysAttackAnimation => false;

        public enum SprintType
        {
            Blink = 0,
            Dodge = 1
        }

        [Header("Sprint")]
        [SerializeField] private SprintType _type = SprintType.Blink;

        [Tooltip("Stat whose Power scales it: Reach for Blink, Dexterity for Dodge.")]
        [SerializeField] private StatType _powerStat = StatType.Reach;

        [Tooltip("Distance per Power. (Blink: Reach 20 = Power 2 = 2 with 1.)")]
        [SerializeField, Min(0f)] private float _distancePerPower = 1f;

        [Tooltip("Seconds it lasts.")]
        [SerializeField, Min(0.1f)] private float _duration = 0.5f;

        public SprintType Type => _type;

        public override void Execute(SkillContext context)
        {
            // Never weaker than the listed value (same rule as armor and Shroud scaling).
            float power = Mathf.Max(1f, context.Runner.GetPower(_powerStat));

            // Pass to AbilityRunner to handle the details
            context.Runner.Sprint(_type, context.Direction, power * _distancePerPower, _duration);
        }
    }
}

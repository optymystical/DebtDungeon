using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Blind Fire")]
    public class BlindFireDefinition : SkillDefinition
    {
        [SerializeField] private BasicAttackDefinition _basicAttack;

        public override void Execute(SkillContext context)
        {
            context.Runner.BlindFire(_basicAttack, context);
        }
    }
}

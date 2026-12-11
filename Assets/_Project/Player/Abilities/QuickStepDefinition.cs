using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Quick Step")]
    public class QuickStepDefinition : SkillDefinition
    {
        public override void Execute(SkillContext context)
        {
            context.Runner.ResetDodge(this);
        }
    }
}

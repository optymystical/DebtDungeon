using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Dash")]
    public class DashDefinition : SkillDefinition
    {
        public override void Execute(SkillContext context)
        {
            //context.Runner.ResetDodge(this);
        }
    }
}

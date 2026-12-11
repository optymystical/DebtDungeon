using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Spin Down")]
    public class SpinDownDefinition : SkillDefinition
    {
        [SerializeField] private BasicAttackDefinition _basicAttack;
        //private int _baseDamage => _basicAttack.BaseDamage;
        //public int BaseDamage => _baseDamage;

        public override void Execute(SkillContext context)
        {
            context.Runner.SpinDown(_basicAttack, context);
        }
    }
}

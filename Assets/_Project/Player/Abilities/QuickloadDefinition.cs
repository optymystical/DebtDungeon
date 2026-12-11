using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Quick Load")]
    public class QuickloadDefinition : SkillDefinition
    {
        [SerializeField, Min (1f)] private float _fireRateMultiplier;

        public override void Execute(SkillContext context)
        {
            //context.Runner.SpinDown(_basicAttack, context);
        }
    }
}

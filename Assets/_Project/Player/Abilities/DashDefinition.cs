using UnityEngine;
using System.Collections;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Dash")]
    public class DashDefinition : SkillDefinition
    {
        [Tooltip("Speed Multiplier: how much Dash speeds up the player.")]
        [SerializeField, Min(1f)] private float _dashMultiplier;

        [Tooltip("Speed Multiplier: how much Dash speeds up the player.")]
        [SerializeField, Min(1f)] private float _duration;

        public override void Execute(SkillContext context)
        {
            context.User.GetComponent<PlayerController>().SetDashMultiplier(_dashMultiplier);
            context.Runner.StartCoroutine(DashTimer(context));
        }

        private IEnumerator DashTimer(SkillContext context)
        {
            yield return new WaitForSeconds(_duration);
            context.User.GetComponent<PlayerController>().SetDashMultiplier(1f);
        }
    }
}

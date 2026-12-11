using UnityEngine;
using System.Collections;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Trudge")]
    public class TrudgeDefinition : SkillDefinition
    {
        [Tooltip("Duration: how long Trudge lasts.")]
        [SerializeField, Min(1f)] private float _duration;

        public override void Execute(SkillContext context)
        {
            PlayerController playerController = context.User.GetComponent<PlayerController>();
            int burdenSteps = playerController.CurrentBurdenStep;
            playerController.SetBurdenSteps(0);
            context.Runner.StartCoroutine(TrudgeTimer(context, burdenSteps));
        }

        private IEnumerator TrudgeTimer(SkillContext context, int burdenSteps)
        {
            yield return new WaitForSeconds(_duration);
            context.User.GetComponent<PlayerController>().SetBurdenSteps(burdenSteps);
        }
    }
}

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
            playerController.SetIgnoreBurdenSpeed(true);
            context.Runner.StartCoroutine(TrudgeTimer(playerController));
        }

        private IEnumerator TrudgeTimer(PlayerController playerController)
        {
            yield return new WaitForSeconds(_duration);
            playerController.SetIgnoreBurdenSpeed(false);
        }
    }
}

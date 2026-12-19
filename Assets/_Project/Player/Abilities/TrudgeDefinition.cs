using DebtDungeon.Core;
using UnityEngine;
using System.Collections;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Trudge")]
    public class TrudgeDefinition : SkillDefinition
    {
        // QA sweep (Dec 16): a self-buff, not a strike, so no weapon swing (SkillDefinition.PlaysAttackAnimation)
        public override bool PlaysAttackAnimation => false;

        [Tooltip("Duration: how long Trudge lasts.")]
        [SerializeField, Min(1f)] private float _duration;

        [Header("Sound Effects")]
        [Tooltip("Plays when the skill is used (Dec 13).")]
        [SerializeField] private AudioClip _castClip;

        public override void Execute(SkillContext context)
        {
            PlayerController playerController = context.User.GetComponent<PlayerController>();
            playerController.SetIgnoreBurdenSpeed(true);
            SoundSettings.PlaySfx(context.User.GetComponent<AudioSource>(), _castClip);
            context.Runner.StartCoroutine(TrudgeTimer(playerController));
        }

        private IEnumerator TrudgeTimer(PlayerController playerController)
        {
            yield return new WaitForSeconds(_duration);
            playerController.SetIgnoreBurdenSpeed(false);
        }
    }
}

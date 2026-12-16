using DebtDungeon.Core;
using UnityEngine;
using System.Collections;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Dash")]
    public class DashDefinition : SkillDefinition
    {
        // QA sweep (Dec 16): a self-buff, not a strike, so no weapon swing (SkillDefinition.PlaysAttackAnimation)
        public override bool PlaysAttackAnimation => false;

        [Tooltip("Dash Multiplier: how much Dash speeds up the player.")]
        [SerializeField, Min(1f)] private float _dashMultiplier;

        [Tooltip("Duration: how long Dash lasts.")]
        [SerializeField, Min(1f)] private float _duration;

        [Header("Sound Effects")]
        [Tooltip("Plays when the skill is used (Dec 13).")]
        [SerializeField] private AudioClip _castClip;

        public override void Execute(SkillContext context)
        {
            context.User.GetComponent<PlayerController>().SetDashMultiplier(_dashMultiplier);
            SoundSettings.PlaySfx(context.User.GetComponent<AudioSource>(), _castClip);
            context.Runner.StartCoroutine(DashTimer(context));
        }

        private IEnumerator DashTimer(SkillContext context)
        {
            yield return new WaitForSeconds(_duration);
            context.User.GetComponent<PlayerController>().SetDashMultiplier(1f);
        }
    }
}

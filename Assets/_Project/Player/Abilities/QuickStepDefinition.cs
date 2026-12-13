using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Quick Step")]
    public class QuickStepDefinition : SkillDefinition
    {
        [Header("Sound Effects")]
        [Tooltip("Plays when the skill is used (Dec 13).")]
        [SerializeField] private AudioClip _castClip;

        public override void Execute(SkillContext context)
        {
            context.Runner.ResetDodge();
            SoundSettings.PlaySfx(context.User.GetComponent<AudioSource>(), _castClip);
        }
    }
}

using UnityEngine;
using System.Collections;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Quick Load")]
    public class QuickloadDefinition : SkillDefinition
    {
        [Tooltip("Fire Rate Multiplier: how fast you shoot.")]
        [SerializeField, Min(0.1f)] private float _fireRateMultiplier;

        [Tooltip("Duration: how long Quick Load lasts.")]
        [SerializeField, Min(1f)] private float _duration;

        public override void Execute(SkillContext context)
        {
            context.Runner.SetQuickLoadMultiplier(_fireRateMultiplier);
            context.Runner.StartCoroutine(QuickLoadTimer(context));
        }

        private IEnumerator QuickLoadTimer(SkillContext context)
        {
            yield return new WaitForSeconds(_duration);
            context.Runner.SetQuickLoadMultiplier(1f);
        }
    }
}

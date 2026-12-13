using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Body Slam")]
    public class BodySlamDefinition : SkillDefinition
    {
        [Tooltip("Damage: how much base damage Body Slam does.")]
        [SerializeField, Min(1f)] private float _baseDamage;

        [Tooltip("Distance per Power.")]
        [SerializeField, Min(0f)] private float _distancePerPower = 2f;

        [Tooltip("Seconds it lasts.")]
        [SerializeField, Min(0.1f)] private float _duration = 0.25f;

        // Dodge w/ shorter duration/distance and if hit enemy, deal damage
        public override void Execute(SkillContext context)
        {
            // Short dodge
            float power = Mathf.Max(1f, context.Runner.GetPower(Core.StatType.Constitution));
            context.Runner.Sprint(SprintSkillDefinition.SprintType.Dodge, context.Direction,
                power * _distancePerPower, _duration);

            // Tell playerController it's slamming and how much damage to do
            int damage = Mathf.RoundToInt(_baseDamage * context.Runner.GetModifiedPower(Core.StatType.Constitution));
            context.User.GetComponent<PlayerController>().BeginBodySlam(damage);
        }
    }
}

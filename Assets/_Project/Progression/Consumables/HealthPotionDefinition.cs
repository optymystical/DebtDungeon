using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Progression
{
    [CreateAssetMenu(fileName = "Health_Potion_New", menuName = "Debt Dungeon/Consumables/Health Potion")]
    public class HealthPotionDefinition : ConsumableDefinition
    {
        public override void Use(GameObject user, int magnitude)
        {
            Health health = user.GetComponent<Health>();
            health.Heal(magnitude);
        }
    }
}

using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Health_Potion_New", menuName = "Debt Dungeon/Consumables/Health Potion")]
    public class HealthPotionDefinition : ConsumableDefinition
    {
        public override void Use(GameObject user)
        {
            Health health = user.GetComponent<Health>();
            Debug.Log("HP: " + health.CurrentHealth);
            Debug.Log("Drinking health potion");
            health.Heal(Magnitude);
            Debug.Log("HP: " + health.CurrentHealth);
        }
    }
}

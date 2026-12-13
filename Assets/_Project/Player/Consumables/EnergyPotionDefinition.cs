using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Energy_Potion_New", menuName = "Debt Dungeon/Consumables/Energy Potion")]
    public class EnergyPotionDefinition : ConsumableDefinition
    {
        public override void Use(GameObject user)
        {
            PlayerEnergy energy = user.GetComponent<PlayerEnergy>();
            energy.RechargeEnergy(Magnitude);
        }
    }
}

using DebtDungeon.Core;
using System;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class HealthPotions : MonoBehaviour
    {
        [SerializeField] private int _potionCap;
        private int _quantity;

        private void OnEnable()
        {
            //GameEvents.PotionFound += Add;
        }

        private void OnDisable()
        {
            //GameEvents.PotionFound -= Add;
        }

        // Adds health potions up to the cap
        private void Add(int quantity)
        {
            _quantity += quantity;
            if (_quantity > _potionCap)
            {
                _quantity = _potionCap;
            }
        }
    }
}

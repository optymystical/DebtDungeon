using DebtDungeon.Core;
using System;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class HealthPotions : MonoBehaviour
    {
        [SerializeField] private int _potionCap;
        [SerializeField] private HealthPotionDefinition _healthPotion;
        [SerializeField] private Health _health;
        private int _quantity = 0;

        private void OnEnable()
        {
            //GameEvents.PotionFound += Add;
        }

        private void OnDisable()
        {
            //GameEvents.PotionFound -= Add;
        }

        // Adds health potions up to the cap. Returns false if player is already at cap.
        private bool Add(int quantity)
        {
            _quantity += quantity;
            if (_quantity > _potionCap)
            {
                _quantity = _potionCap;
                return false;
            }
            return true;
        }

        private void OnTriggerEnter2D(Collider2D collision)
        {
            if (collision.CompareTag("HealthPotion"))
            {
                if (Add(1))
                {
                    Destroy(collision.gameObject);
                }
            }
        }

        public bool TryDrinkPotion()
        {
            if (_health.CurrentHealth == _health.MaxHealth)
            {
                Debug.Log("Already at full health");
                return false;
            }
            if (_quantity == 0)
            {
                Debug.Log("No health potions");
                return false;
            }

            _healthPotion.Use(gameObject);
            return true;
        }
    }
}

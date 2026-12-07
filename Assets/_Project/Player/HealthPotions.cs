using DebtDungeon.Core;
using System;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class HealthPotions : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private HealthPotionDefinition _healthPotion;
        [SerializeField] private Health _health;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _pickupClip;
        [SerializeField] private AudioClip _drinkClip;

        [Header("Settings")]
        [SerializeField] private int _potionCap = 3;
        [SerializeField] private int _cooldown = 5;

        private int _quantity = 0;
        private bool _onCooldown = false;
        private float _timer = 0;

        public int Quantity => _quantity;
        public int Cooldown => _cooldown;
        public bool OnCooldown => _onCooldown;

        private void OnEnable()
        {
            GameEvents.PotionFound += OnPotionFound;
        }

        private void OnDisable()
        {
            GameEvents.PotionFound -= OnPotionFound;
        }

        // Simple timer for the potion cooldown
        private void Update()
        {
            if (_onCooldown)
            {
                _timer += Time.deltaTime;
            }
            if (_timer >= _cooldown)
            {
                _onCooldown = false;
                _timer = 0;
            }
        }

        // If the player's potions are already capped, nothing happens (potion is destroyed, essentially)
        private void OnPotionFound(int quantity)
        {
            TryAddPotion(quantity);
        }

        // Adds health potions up to the cap. Returns false if player is already at cap.
        private bool TryAddPotion(int quantity)
        {
            _quantity += quantity;
            if (_quantity > _potionCap)
            {
                _quantity = _potionCap;
                return false;
            }

            SoundSettings.PlaySfx(_audioSource, _pickupClip);
            return true;
        }

        private void OnTriggerEnter2D(Collider2D collision)
        {
            if (collision.TryGetComponent(out HealthPotionPickup pickup))
            {
                if (TryAddPotion(1))
                {
                    Destroy(collision.gameObject);
                }
            }
        }

        // Player attempts to drink a health potion
        public bool TryDrinkPotion()
        {
            // Ignore if the player has none, is at full health, or it is on CD
            if (_quantity == 0 || _health.CurrentHealth == _health.MaxHealth || _onCooldown)
            {
                return false;
            }

            SoundSettings.PlaySfx(_audioSource, _drinkClip);
            _healthPotion.Use(gameObject);
            _quantity--;
            _onCooldown = true;
            return true;
        }
    }
}

using Codice.Client.BaseCommands;
using DebtDungeon.Core;
using System;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class Potions : MonoBehaviour
    {
        public enum PotionTypes
        {
            Health,
            Energy
        } 

        [Header("References")]
        [SerializeField] private HealthPotionDefinition _healthPotion;
        [SerializeField] private EnergyPotionDefinition _energyPotion;
        [SerializeField] private Health _health;
        [SerializeField] private PlayerEnergy _energy;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _pickupClip;
        [SerializeField] private AudioClip _drinkClip;
        [SerializeField] private HealthPotionPickup _healthPotionPrefab;
        [SerializeField] private EnergyPotionPickup _energyPotionPrefab;

        [Header("Settings")]
        [SerializeField] private int _potionCap = 3;
        [SerializeField] private int _cooldown = 5;
        [SerializeField] private float _spawnDistance = 0.5f;
        [SerializeField] private float _potionTypeChance = 0.5f;
        [SerializeField] private float _commonChance = 1f;
        [SerializeField] private float _uncommonChance = 5f;
        [SerializeField] private float _rareChance = 10f;
        [SerializeField] private float _bossChance = 25f;

        private int _quantityHealth = 0;
        private int _quantityEnergy = 0;
        private System.Random _random = new System.Random(1);

        // All potions share the same CD/timer
        private bool _onCooldown = false;
        private float _timer = 0;

        public int QuantityHealth => _quantityHealth;
        public int QuantityEnergy => _quantityEnergy;
        public int Cooldown => _cooldown;
        public bool OnCooldown => _onCooldown;

        private void OnEnable()
        {
            GameEvents.SpawnPotion += OnSpawnPotion;
            GameEvents.ActorKilled += OnActorKilled;
            GameEvents.FloorGenerated += OnFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.SpawnPotion -= OnSpawnPotion;
            GameEvents.ActorKilled -= OnActorKilled;
            GameEvents.FloorGenerated -= OnFloorGenerated;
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
        private void OnSpawnPotion(int count, Vector2 spawnerPoint)
        {
            // Potion pickup's collider info
            Collider2D col = _healthPotionPrefab.GetComponent<Collider2D>();
            Vector2 min = new Vector2(-col.bounds.extents.x, -col.bounds.extents.y);
            Vector2 max = new Vector2(col.bounds.extents.x, col.bounds.extents.y);

            // Roll for each potion's type
            for (int i = 0; i < count; i++)
            {
                // 50% chance each potion is health or energy
                PotionPickup potion = _random.NextDouble() < _potionTypeChance ? _healthPotionPrefab : _energyPotionPrefab;

                // Random point around spawnPoint, but not too close to player
                Vector2 edgePoint = UnityEngine.Random.onUnitCircle * _spawnDistance;
                Vector2 spawnPoint = spawnerPoint + edgePoint;
                float minDistance = 1f;
                while (Vector2.Distance((Vector2)transform.position, spawnPoint) < minDistance
                    || Physics2D.OverlapAreaAll(spawnPoint + min, spawnPoint + max, LayerMask.NameToLayer("Walls")).Length != 0)
                {
                    edgePoint = UnityEngine.Random.onUnitCircle * _spawnDistance;
                    spawnPoint = spawnerPoint + edgePoint;
                }

                // Instantiate potion near spawnPoint
                Instantiate(potion, spawnPoint, Quaternion.identity);
            }
        }

        // Mobs have a chance to drop a potion based on their rarity
        private void OnActorKilled(KillInfo info)
        {
            // Ignore player deaths
            if (info.VictimFaction == Faction.Player)
            {
                return;
            }

            // Potion drop chance: common 1%, uncommon 5%, rare 10%, boss 25%
            float chance = 0f;
            switch (info.VictimRarity)
            {
                case MobRarity.Common:
                    Debug.Log("Common");
                    chance = _commonChance;
                    break;
                case MobRarity.Uncommon:
                    Debug.Log("Uncommon");
                    chance = _uncommonChance;
                    break;
                case MobRarity.Rare:
                    Debug.Log("Rare");
                    chance = _rareChance;
                    break;
                case MobRarity.Boss:
                    Debug.Log("Boss");
                    chance = _bossChance;
                    break;
            }

            // Spawn a potion at the dead mob's position, if there is one
            bool dropPotion = _random.NextDouble() < chance;
            if (dropPotion)
            {
                OnSpawnPotion(1, info.Position);
            }
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            // Destroy all active potion pickups in the scene
            PotionPickup[] potions = FindObjectsByType<PotionPickup>(FindObjectsSortMode.None);
            foreach (PotionPickup potion in potions)
            {
                Destroy(potion);
            }
        }

        // Adds potions up to their separate caps. Returns false if player is already at that cap.
        private bool TryAddPotion(PotionTypes potionType)
        {
            int quantity = 0;
            if (potionType == PotionTypes.Health)
            {
                quantity = _quantityHealth;
            }
            else if (potionType == PotionTypes.Energy)
            {
                quantity = _quantityEnergy;
            }

            quantity++;
            if (quantity > _potionCap)
            {
                quantity = _potionCap;
                return false;
            }

            if (potionType == PotionTypes.Health)
            {
                _quantityHealth++;
            }
            else if (potionType == PotionTypes.Energy)
            {
                _quantityEnergy++;
            }

            SoundSettings.PlaySfx(_audioSource, _pickupClip);
            return true;
        }

        private void OnTriggerEnter2D(Collider2D collision)
        {
            if (collision.TryGetComponent(out HealthPotionPickup healthPickup))
            {
                if (TryAddPotion(PotionTypes.Health))
                {
                    Destroy(collision.gameObject);
                }
            }
            if (collision.TryGetComponent(out EnergyPotionPickup energyPickup))
            {
                if (TryAddPotion(PotionTypes.Energy))
                {
                    Destroy(collision.gameObject);
                }
            }
        }

        // Player attempts to drink a potion
        public bool TryDrinkPotion(PotionTypes potionType)
        {
            if (potionType == PotionTypes.Health)
            {
                // Ignore if the player has none, is at full health, or it is on CD
                if (_quantityHealth == 0 || _health.CurrentHealth == _health.MaxHealth || _onCooldown)
                {
                    return false;
                }
                _healthPotion.Use(gameObject);
                _quantityHealth--;
            }

            else if (potionType == PotionTypes.Energy)
            {
                // Ignore if the player has none, is at full energy, or it is on CD
                if (_quantityEnergy == 0 || _energy.CurrentEnergy == _energy.MaxEnergy || _onCooldown)
                {
                    return false;
                }
                _energyPotion.Use(gameObject);
                _quantityEnergy--;
            }

            SoundSettings.PlaySfx(_audioSource, _drinkClip);
            _onCooldown = true;
            return true;
        }
    }
}

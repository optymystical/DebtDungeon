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
        [SerializeField] private float _commonChance = 0.01f;
        [SerializeField] private float _uncommonChance = 0.05f;
        [SerializeField] private float _rareChance = 0.10f;
        [SerializeField] private float _bossChance = 0.25f;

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

                // Random point around spawnPoint, but not too close to player.
                // Dec 13 (Chris/Claude): this used to loop until it found a spot, which froze the game when a mob
                // died within half a tile of the player (no point on the circle is 1 unit away) or in a tight
                // corner. Now it tries a fixed number of times and otherwise drops the potion on the mob's spot.
                // Also GetMask: NameToLayer gives the layer's number, not a mask, so walls were never checked.
                const float minDistance = 1f;
                const int maxTries = 16;
                int wallMask = LayerMask.GetMask("Walls");
                Vector2 spawnPoint = spawnerPoint;
                for (int attempt = 0; attempt < maxTries; attempt++)
                {
                    Vector2 candidate = spawnerPoint + UnityEngine.Random.insideUnitCircle.normalized * _spawnDistance;
                    bool tooClose = Vector2.Distance(transform.position, candidate) < minDistance;
                    bool inWall = Physics2D.OverlapArea(candidate + min, candidate + max, wallMask) != null;
                    if (!tooClose && !inWall)
                    {
                        spawnPoint = candidate;
                        break;
                    }
                }

                // Failsafe if all 16 checks fail due to mob dying in tight space: skip this potion
                if (Physics2D.OverlapArea(spawnPoint + min, spawnPoint + max, wallMask) != null)
                {
                    continue;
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
                    chance = _commonChance;
                    break;
                case MobRarity.Uncommon:
                    chance = _uncommonChance;
                    break;
                case MobRarity.Rare:
                    chance = _rareChance;
                    break;
                case MobRarity.Boss:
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
                // Dec 13: the whole pickup, not just its script (that left an un-pickable potion on the floor).
                Destroy(potion.gameObject);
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

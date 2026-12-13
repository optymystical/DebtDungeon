using DebtDungeon.Core;
using Unity.Cinemachine;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class ScreenShake : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AbilityRunner _abilityRunner;
        [SerializeField] private CinemachineImpulseSource impulseSource;

        [Header("Settings")]
        [SerializeField] private float _impulseForce = 1;

        private void OnEnable()
        {
            _abilityRunner.PlayerAttacking += HandlePlayerAttacking;
            GameEvents.ActorDamaged += HandleActorDamage;
            GameEvents.SpawnerDestroyed += HandleSpawnerDestroyed;
        }

        private void OnDisable()
        {
            _abilityRunner.PlayerAttacking -= HandlePlayerAttacking;
            GameEvents.ActorDamaged -= HandleActorDamage;
            GameEvents.SpawnerDestroyed -= HandleSpawnerDestroyed;
        }

        public void Shake()
        {
            if (impulseSource != null)
            {
                impulseSource.GenerateImpulse(_impulseForce);
            }
        }

        private void HandlePlayerAttacking(bool isHeavy)
        {
            if (isHeavy)
            {
                Shake();
            }
        }

        private void HandleActorDamage(Health health, DamageInfo info, int damage)
        {
            if (health.Faction == Faction.Player)
            {
                Shake();
            }
        }

        private void HandleSpawnerDestroyed(Faction faction, Vector3 position)
        {
            // Assumes only the player can destroy spawners
            Shake();
        }
    }
}

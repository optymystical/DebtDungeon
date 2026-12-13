using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class FlameProjectile : Projectile
    {
        [SerializeField] private FlameDefinition _flameDefinition;
        [SerializeField] private PassiveDefinition _ignitionDefinition;

        private new void OnTriggerEnter2D(Collider2D other)
        {
            Health targetHealth = other.GetComponentInParent<Health>();
            if (targetHealth != null && targetHealth.IsAlive)
            {
                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();
                if (receiver != null)
                {
                    // TODO: replace Poisoned w/ Burning status, once added in Core
                    receiver.ApplyStatus(StatusEffectType.Poisoned, _flameDefinition.BurnDuration,
                        _flameDefinition.DamagePerTick, _user, Faction.Player, 1);

                    // If Player has Ignition passive
                    if (_user.GetComponent<AbilityRunner>().HasPassive(_ignitionDefinition))
                    {
                        BurnTracker burnTracker = _user.GetComponent<BurnTracker>();
                        // If they are currently burning, add ignition damage
                        if (burnTracker.BurningMobs.TryGetValue(other.gameObject, out float readyAt)
                            && readyAt <= Time.time)
                        {
                            _ignitionDamage = _ignitionDefinition.IgnitionDamage;
                        }
                        // Add mob to tracker
                        burnTracker.AddToTracker(other.gameObject, _flameDefinition.BurnDuration);
                    }
                }
            }
            // To deal damage to the target with possibly added IgnitionDamage
            base.OnTriggerEnter2D(other);
        }
    }
}

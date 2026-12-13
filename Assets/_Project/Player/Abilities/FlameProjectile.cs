using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class FlameProjectile : Projectile
    {
        [SerializeField] private FlameDefinition _flameDefinition;
        [SerializeField] private PassiveDefinition _ignitionDefinition;
        [SerializeField] private PassiveDefinition _brandDefinition;

        private new void OnTriggerEnter2D(Collider2D other)
        {
            Health targetHealth = other.GetComponentInParent<Health>();
            if (targetHealth != null && targetHealth.IsAlive)
            {
                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();
                if (receiver != null)
                {
                    float burnDuration = _flameDefinition.BurnDuration;

                    // If Player has Ignition passive (a prereq of Brand passive)
                    if (_user.GetComponent<AbilityRunner>().HasPassive(_ignitionDefinition))
                    {
                        BurnTracker burnTracker = _user.GetComponent<BurnTracker>();
                        // If they are currently burning, add ignition damage
                        if (burnTracker.BurningMobs.TryGetValue(other.gameObject, out float readyAt)
                            && readyAt <= Time.time)
                        {
                            _ignitionDamage = _ignitionDefinition.IgnitionDamage;
                            // If they also have Brand, lengthen Burning duration
                            if (_user.GetComponent<AbilityRunner>().HasPassive(_brandDefinition))
                            {
                                burnDuration += _brandDefinition.BrandDuration;
                            }
                        }
                        // Add mob to tracker
                        burnTracker.AddToTracker(other.gameObject, _flameDefinition.BurnDuration);
                    }

                    // TODO: replace Poisoned w/ Burning status, once added in Core
                    receiver.ApplyStatus(StatusEffectType.Poisoned, burnDuration,
                        _flameDefinition.DamagePerTick, _user, Faction.Player, 1);
                }
            }
            // To deal damage to the target with possibly added IgnitionDamage
            base.OnTriggerEnter2D(other);
        }
    }
}

using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class GlobProjectile : Projectile
    {
        [SerializeField] private GlobDefinition _globDefinition;
        [SerializeField] private PassiveDefinition _meltDefinition;

        private new void OnTriggerEnter2D(Collider2D other)
        {
            base.OnTriggerEnter2D(other);
            Health targetHealth = other.GetComponentInParent<Health>();
            if (targetHealth != null && targetHealth.IsAlive)
            {
                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();
                if (receiver != null)
                {
                    // TODO: replace Poisoned w/ Stained status, once added in Core
                    receiver.ApplyStatus(StatusEffectType.Poisoned, _globDefinition.StainDuration,
                        _globDefinition.DamagePerTick, _user, Faction.Player, 1);

                    // If Player has Melt passive, add mob to tracker
                    if (_user.GetComponent<AbilityRunner>().HasPassive(_meltDefinition))
                    {
                        _user.GetComponent<MeltTracker>().AddToTracker(other.gameObject, _globDefinition.StainDuration);
                    }
                }
            }
        }
    }
}

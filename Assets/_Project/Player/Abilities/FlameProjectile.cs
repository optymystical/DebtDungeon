using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class FlameProjectile : Projectile
    {
        [SerializeField] private FlameDefinition _flameDefinition;
        [SerializeField] private GameObject _player;

        private new void OnTriggerEnter2D(Collider2D other)
        {
            base.OnTriggerEnter2D(other);
            Health targetHealth = other.GetComponentInParent<Health>();
            if (targetHealth != null && targetHealth.IsAlive)
            {
                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();
                //if (receiver == null && targetHealth.Faction != Faction.Player)
                //{
                //    receiver = targetHealth.gameObject.AddComponent<StatusEffectReceiver2D>();
                //}

                if (receiver != null)
                {
                    // TODO: replace Poisoned w/ Burning status, once added in Core
                    receiver.ApplyStatus(StatusEffectType.Poisoned, _flameDefinition.BurnDuration,
                        _flameDefinition.DamagePerTick, _player, Faction.Player, 1);
                }
            }
        }
    }
}

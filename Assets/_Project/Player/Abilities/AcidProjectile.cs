using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class GlobProjectile : Projectile
    {
        [SerializeField] private GlobDefinition _globDefinition;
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
                    receiver.ApplyStatus(StatusEffectType.Poisoned, _globDefinition.StainDuration,
                        _globDefinition.DamagePerTick, _player, Faction.Player, 1);
                }
            }
        }
    }
}

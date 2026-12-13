using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class GlobProjectile : Projectile
    {
        [SerializeField] private GlobDefinition _globDefinition;
        [SerializeField] private PassiveDefinition _meltDefinition;

        // Dec 13 (Chris/Claude): moved into Projectile's AfterHit hook (only on a hit, only on enemies) and
        // added Degrade.
        protected override void AfterHit(Health target, HitResult result)
        {
            if (result == HitResult.Miss)
            {
                return;
            }

            IStatusReceiver receiver = target.GetComponent<IStatusReceiver>();
            if (receiver == null)
            {
                return;
            }

            // TODO: replace Poisoned w/ Stained status, once added in Core
            receiver.ApplyStatus(StatusEffectType.Poisoned, _globDefinition.StainDuration,
                _globDefinition.DamagePerTick, _user, Faction.Player, 1);

            AbilityRunner runner = _user.GetComponent<AbilityRunner>();

            // If Player has Melt passive, add mob to tracker
            if (runner.HasPassive(_meltDefinition))
            {
                _user.GetComponent<MeltTracker>().AddToTracker(target.gameObject, _globDefinition.StainDuration);
            }

            // Degrade (node 3): while stained, everyone's attacks against it get extra Accuracy (Core v1.19).
            int degradeAccuracy = runner.GetDegradeAccuracy();
            if (degradeAccuracy > 0)
            {
                receiver.ApplyStatus(StatusEffectType.Degraded, _globDefinition.StainDuration,
                    degradeAccuracy, _user, Faction.Player, 1);
            }
        }
    }
}

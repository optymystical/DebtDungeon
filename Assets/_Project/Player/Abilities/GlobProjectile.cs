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

            ApplyStained(receiver);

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

        private void ApplyStained(IStatusReceiver receiver)
        {
            // QA sweep (Dec 16, Core v1.20): its own Stained status now (was Poisoned as a stand-in). It ticks the same
            // way, and the enemy shows an acid-yellow tint while stained (card "Elemental Debuffs").
            receiver.ApplyStatus(StatusEffectType.Stained, _globDefinition.StainDuration,
                _globDefinition.DamagePerTick, _user, Faction.Player, 1);
        }

        // Projectile explodes when it's destroyed, applying Stained to enemies in a small radius
        private void OnDestroy()
        {
            Vector2 pos = (Vector2)transform.position;
            float radius = _globDefinition.ExplosionRadius;
            int enemyMask = (1 << LayerMask.NameToLayer("Goblin"))
            | (1 << LayerMask.NameToLayer("Spider"))
            | (1 << LayerMask.NameToLayer("Undead"));

            Collider2D[] allColliders = Physics2D.OverlapCircleAll(pos, radius, enemyMask);

            //Collider2D[] goblinColliders = Physics2D.OverlapCircleAll(pos, radius, 1 << enemyMask);
            //Collider2D[] spiderColliders = Physics2D.OverlapCircleAll(pos, radius, 1 << enemyMask);
            //Collider2D[] undeadColliders = Physics2D.OverlapCircleAll(pos, radius, 1 << enemyMask);

            //int total = goblinColliders.Length + spiderColliders.Length + undeadColliders.Length;
            //Collider2D[] allColliders = new Collider2D[total];
            //goblinColliders.CopyTo(allColliders, 0);
            //spiderColliders.CopyTo(allColliders, goblinColliders.Length);
            //undeadColliders.CopyTo(allColliders, goblinColliders.Length + spiderColliders.Length);

            foreach (Collider2D collider in allColliders)
            {
                IStatusReceiver receiver = collider.GetComponentInParent<IStatusReceiver>();
                if (receiver != null)
                {
                    ApplyStained(receiver);
                }
            }
        }
    }
}

using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class FrostProjectile : Projectile
    {
        [SerializeField] private FrostDefinition _frostDefinition;
        [SerializeField] private PassiveDefinition _frostbiteDefinition;

        // Dec 13 (Chris/Claude): Frostbite and Chill built, using Projectile's AfterHit hook (only on a hit).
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

            AbilityRunner runner = _user.GetComponent<AbilityRunner>();

            // Frostbite (node 2): each Frost hit while the slow is still on adds a stack, up to the passive's max.
            // Each stack is one Slow Increment: 25% / 50% / 75% slower with the default 0.25.
            int stacks = 1;
            if (runner.HasPassive(_frostbiteDefinition))
            {
                stacks = FrostbiteTracker.For(_user).AddStack(target.gameObject, _frostDefinition.SlowDuration,
                    _frostbiteDefinition.MaxFrostbiteStacks);
            }
            float slowMultiplier = Mathf.Max(0.1f, 1.0f - _frostDefinition.SlowMagnitude);

            // We only care about stacks beyond the first
            for (int i = 1; i < stacks; i++)
            {
                slowMultiplier -= _frostbiteDefinition.SlowIncrement;
            }                    

            // Tell mob to Slow itself. The source is the player who cast it (was the Player prefab asset).
            receiver.ApplyStatus(StatusEffectType.Slowed, _frostDefinition.SlowDuration,
                slowMultiplier, _user, Faction.Player, 1);

            // Chill (node 3): while Frost's slow is on, the enemy also attacks slower (Core v1.19 Chilled).
            float attackTimeMultiplier = runner.GetChillAttackTimeMultiplier();
            if (attackTimeMultiplier > 1f)
            {
                receiver.ApplyStatus(StatusEffectType.Chilled, _frostDefinition.SlowDuration,
                    attackTimeMultiplier, _user, Faction.Player, 1);
            }
        }
    }
}

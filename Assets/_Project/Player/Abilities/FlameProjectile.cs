using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class FlameProjectile : Projectile
    {
        [SerializeField] private FlameDefinition _flameDefinition;
        [SerializeField] private PassiveDefinition _ignitionDefinition;
        [SerializeField] private PassiveDefinition _brandDefinition;

        // How long this hit's burn lasts: Flame's duration, plus Brand's when it lands on a burning target.
        private float _burnDuration;

        // Dec 13 (Chris/Claude): moved from OnTriggerEnter2D into Projectile's hooks. Before the roll we check
        // whether the target is already burning (that decides Ignition and Brand); after a hit we set it burning.
        // Before, the burn was applied even when the bolt missed, or touched a friendly.
        protected override void BeforeHit(Health target)
        {
            _burnDuration = _flameDefinition.BurnDuration;
            AbilityRunner runner = _user.GetComponent<AbilityRunner>();

            // If Player has Ignition passive (a prereq of Brand passive)
            if (runner.HasPassive(_ignitionDefinition))
            {
                BurnTracker burnTracker = _user.GetComponent<BurnTracker>();
                // If they are currently burning (their burn ends later than now), add ignition damage.
                // Keyed by the Health's object so a child collider still finds the same mob.
                if (burnTracker.BurningMobs.TryGetValue(target.gameObject, out float burnEndsAt)
                    && burnEndsAt > Time.time)
                {
                    _ignitionDamage = _ignitionDefinition.IgnitionDamage;
                    // If they also have Brand, lengthen Burning duration
                    if (runner.HasPassive(_brandDefinition))
                    {
                        _burnDuration += _brandDefinition.BrandDuration;
                    }
                }
            }
        }

        protected override void AfterHit(Health target, HitResult result)
        {
            if (result == HitResult.Miss)
            {
                return;
            }

            if (_user.GetComponent<AbilityRunner>().HasPassive(_ignitionDefinition))
            {
                // Add mob to tracker with the burn it actually gets (Brand makes it longer)
                _user.GetComponent<BurnTracker>().AddToTracker(target.gameObject, _burnDuration);
            }

            IStatusReceiver receiver = target.GetComponent<IStatusReceiver>();
            if (receiver != null)
            {
                // QA sweep (Dec 16, Core v1.20): its own Burning status now (was Poisoned as a stand-in). It ticks the
                // same way, and the enemy shows an orange tint while it burns (card "Elemental Debuffs").
                receiver.ApplyStatus(StatusEffectType.Burning, _burnDuration,
                    _flameDefinition.DamagePerTick, _user, Faction.Player, 1);
            }
        }
    }
}

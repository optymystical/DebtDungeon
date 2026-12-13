using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class FrostProjectile : Projectile
    {
        [SerializeField] private FrostDefinition _frostDefinition;
        [SerializeField] private PassiveDefinition _frostbiteDefinition;
        [SerializeField] private GameObject _player;

        private new void OnTriggerEnter2D(Collider2D other)
        {
            base.OnTriggerEnter2D(other);
            Health targetHealth = other.GetComponentInParent<Health>();
            if (targetHealth != null && targetHealth.IsAlive)
            {
                AbilityRunner runner = _user.GetComponent<AbilityRunner>();
                float slowMultiplier = 1.0f - _frostDefinition.SlowIncrement;

                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();
                if (receiver != null)
                {
                    // Check to decrease slowMultiplier if Frostbite passive is present
                    if (runner.HasPassive(_frostbiteDefinition))
                    {
                        // If target is currently Slowed, increase the increment one step unless at max
                        //if (runner.FrostBitenMobs.TryGetValue(targetHealth, out (float, int) timeStackPair)
                        //    && Time.time <= timeStackPair.Item1)
                        //{
                        //    //_frostbiteDefinition.MaxFrostbiteStacks;
                        //    // Adjust slowMultiplier based on number of current stacks on mob
                        //    // 1: lower it another increment (50%), 2+: lower it two increments (25%)
                        //    int currentStacks = timeStackPair.Item2;
                        //    switch (currentStacks)
                        //    {
                        //        case 1:
                        //            slowMultiplier -= _frostDefinition.SlowIncrement;
                        //            timeStackPair.Item2++;
                        //            break;
                        //        case 2:
                        //            slowMultiplier -= _frostDefinition.SlowIncrement * 2;
                        //            timeStackPair.Item2++;
                        //            break;
                        //        case 3:
                        //            slowMultiplier -= _frostDefinition.SlowIncrement * 2;
                        //            break;
                        //    }
                        //}
                        //// If not (this is the first hit or their Slow wore off), add it to/update the dictionary
                        //// Tell AbilityRunner that this target is Slowed until this timestamp
                        //else
                        //{
                        //    runner.FrostBitenMobs[targetHealth] = (Time.time + _frostDefinition.SlowDuration, 1);
                        //}
                    }

                    // Tell mob to Slow itself
                    receiver.ApplyStatus(StatusEffectType.Slowed, _frostDefinition.SlowDuration,
                        slowMultiplier, _player, Faction.Player, 1);
                }
            }
        }
    }
}

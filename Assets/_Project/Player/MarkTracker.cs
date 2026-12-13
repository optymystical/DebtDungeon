using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    /// <summary>
    /// Dec 13 (Chris/Claude): Mark, Rapid Weapons node 3. Only one enemy can be Marked at a time. Your first bow
    /// hit on an enemy Marks it; every later bow hit on it adds a stack (up to the passive's max) and deals bonus
    /// damage for each stack, so with the default numbers hit 2 deals +15%, hit 3 +30%, then +45%. Hitting a
    /// different enemy moves the Mark there. The Mark falls off a few seconds after your last hit on it.
    /// Lives on the player; Projectile adds it the first time an arrow hits, so no prefab needs editing.
    /// </summary>
    public class MarkTracker : MonoBehaviour
    {
        private GameObject _markedTarget;
        private int _stacks;
        private float _expiresAt;

        /// <summary>Who is Marked right now (null if nobody). Useful for a future marker sprite.</summary>
        public GameObject MarkedTarget => _markedTarget != null && Time.time < _expiresAt ? _markedTarget : null;
        public int Stacks => MarkedTarget != null ? _stacks : 0;

        /// <summary>The player's tracker, added on first use.</summary>
        public static MarkTracker For(GameObject player)
        {
            if (!player.TryGetComponent(out MarkTracker tracker))
            {
                tracker = player.AddComponent<MarkTracker>();
            }
            return tracker;
        }

        private void OnEnable()
        {
            GameEvents.ActorKilled += HandleActorKilled;
        }

        private void OnDisable()
        {
            GameEvents.ActorKilled -= HandleActorKilled;
        }

        /// <summary>
        /// Called by an arrow that landed (not a miss). Updates the Mark and returns the bonus damage this hit
        /// gets, based on the arrow's own damage. Returns 0 if the player has no Mark passive.
        /// </summary>
        public int RegisterBowHit(GameObject target, int arrowDamage, PassiveDefinition mark)
        {
            if (mark == null || target == null)
            {
                return 0;
            }

            bool sameTarget = target == _markedTarget && Time.time < _expiresAt;
            if (sameTarget)
            {
                _stacks = Mathf.Min(_stacks + 1, mark.MarkMaxStacks);
            }
            else
            {
                // A new target: Mark it. The first hit only applies the Mark.
                _markedTarget = target;
                _stacks = 0;
            }
            _expiresAt = Time.time + mark.MarkDuration;

            return Mathf.RoundToInt(arrowDamage * mark.MarkDamagePerStack * _stacks);
        }

        // Pooled enemies come back as new ones (UnitPoolManager), so drop the Mark when its target dies.
        private void HandleActorKilled(KillInfo info)
        {
            if (info.Victim != null && info.Victim == _markedTarget)
            {
                _markedTarget = null;
                _stacks = 0;
            }
        }
    }
}

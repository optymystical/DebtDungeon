using DebtDungeon.Core;
using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.Player
{
    /// <summary>
    /// Dec 13 (Chris/Claude): Frostbite, Cold node 2. Remembers how many Frost stacks each enemy has and when they
    /// wear off, so each Frost hit inside the slow's duration adds a stack (25% / 50% / 75% slower with the
    /// default numbers). Lives on the player; FrostProjectile adds it the first time it's needed, so no prefab
    /// needs editing. Works like BurnTracker: keyed by the enemy's root object (the one with Health).
    /// </summary>
    public class FrostbiteTracker : MonoBehaviour
    {
        private struct FrostStacks
        {
            public int Count;
            public float EndsAt;
        }

        private readonly Dictionary<GameObject, FrostStacks> _stacks = new Dictionary<GameObject, FrostStacks>();

        /// <summary>The player's tracker, added on first use.</summary>
        public static FrostbiteTracker For(GameObject player)
        {
            if (!player.TryGetComponent(out FrostbiteTracker tracker))
            {
                tracker = player.AddComponent<FrostbiteTracker>();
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
        /// Adds one stack to the target (up to maxStacks) and restarts its timer. If its stacks had already worn
        /// off, it starts again at 1. Returns the new stack count.
        /// </summary>
        public int AddStack(GameObject target, float duration, int maxStacks)
        {
            int count = 1;
            if (_stacks.TryGetValue(target, out FrostStacks current) && current.EndsAt > Time.time)
            {
                count = Mathf.Min(current.Count + 1, Mathf.Max(1, maxStacks));
            }

            _stacks[target] = new FrostStacks { Count = count, EndsAt = Time.time + duration };
            return count;
        }

        // Pooled enemies come back as new ones (UnitPoolManager), so forget a target when it dies.
        private void HandleActorKilled(KillInfo info)
        {
            if (info.Victim != null)
            {
                _stacks.Remove(info.Victim);
            }
        }
    }
}

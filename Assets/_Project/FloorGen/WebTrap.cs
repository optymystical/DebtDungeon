using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// A sticky web. Anything inside it is Slowed through Core's IStatusReceiver, from any faction, and stays slowed
    /// briefly after leaving. Always visible, so players can route around it, or lure enemies through it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class WebTrap : MonoBehaviour
    {
        // Checking four times a second is plenty for a slow, and cheaper than every frame
        private const float TickSeconds = 0.25f;

        [Tooltip("Speed multiplier while slowed: 0.4 = 40% speed.")]
        [SerializeField, Range(0.1f, 1f)] private float _speedMultiplier = 0.4f;
        [Tooltip("How long the slow lasts after the last touch.")]
        [SerializeField, Min(TickSeconds)] private float _slowSeconds = 1f;

        private BoxCollider2D _area;
        private float _nextTick;

        // Runs when the component is first added in the Editor: makes the collider a trigger for you
        private void Reset()
        {
            GetComponent<BoxCollider2D>().isTrigger = true;
        }

        private void Awake()
        {
            _area = GetComponent<BoxCollider2D>();
        }

        private void Update()
        {
            if (Time.time < _nextTick)
            {
                return;
            }

            _nextTick = Time.time + TickSeconds;
            Bounds bounds = _area.bounds;
            foreach (Collider2D hit in Physics2D.OverlapBoxAll(bounds.center, bounds.size, 0f))
            {
                IStatusReceiver receiver = hit.GetComponentInParent<IStatusReceiver>();
                if (receiver != null)
                {
                    // Reapplying keeps the later end time (Core v1.5), so the slow lasts while inside plus _slowSeconds
                    receiver.ApplyStatus(StatusEffectType.Slowed, _slowSeconds, _speedMultiplier, gameObject, Faction.Neutral, 1);
                }
            }
        }
    }
}

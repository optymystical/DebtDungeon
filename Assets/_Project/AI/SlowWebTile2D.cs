using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(Collider2D))]
    public class SlowWebTile2D : MonoBehaviour
    {
        [SerializeField] private float _lifetime = 10.0f;
        [SerializeField] private float _slowDuration = 1.5f;
        [SerializeField, Range(0.1f, 0.9f)] private float _slowMultiplier = 0.55f;

        private SpiderQueenBossAbility _owner;
        private LayerMask _hostileMask;

        public void Initialize(SpiderQueenBossAbility owner, LayerMask hostileMask)
        {
            _owner = owner;
            _hostileMask = hostileMask;
            Destroy(gameObject, _lifetime);
        }

        private void Awake()
        {
            GetComponent<Collider2D>().isTrigger = true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other == null || (_hostileMask.value & (1 << other.gameObject.layer)) == 0)
            {
                return;
            }

            Health targetHealth = other.GetComponentInParent<Health>();
            if (targetHealth != null && targetHealth.IsAlive)
            {
                IStatusReceiver receiver = targetHealth.GetComponent<IStatusReceiver>();
                if (receiver == null && targetHealth.Faction != Faction.Player)
                {
                    receiver = targetHealth.gameObject.AddComponent<StatusEffectReceiver2D>();
                }

                if (receiver != null)
                {
                    GameObject sourceObj = _owner != null ? _owner.gameObject : gameObject;
                    receiver.ApplyStatus(StatusEffectType.Slowed, _slowDuration, _slowMultiplier, sourceObj, Faction.Spider, 1);
                }
            }

            if (_owner != null)
            {
                _owner.NotifyWebTripped(transform.position);
            }
        }
    }
}

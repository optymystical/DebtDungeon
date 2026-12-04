using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(Collider2D))]
    public class FloorCoinBait2D : MonoBehaviour
    {
        [SerializeField] private float _lifetime = 3.0f;

        private GoblinKingBossAbility _owner;
        private LayerMask _hostileMask;
        private bool _triggered;

        public void Initialize(GoblinKingBossAbility owner, LayerMask hostileMask)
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
            if (_triggered || other == null)
            {
                return;
            }

            if ((_hostileMask.value & (1 << other.gameObject.layer)) == 0)
            {
                return;
            }

            Health target = other.GetComponentInParent<Health>();
            if (target != null && target.IsAlive)
            {
                _triggered = true;
                if (_owner != null)
                {
                    _owner.TriggerGreedDashSlash(transform.position);
                }

                Destroy(gameObject);
            }
        }
    }
}

using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(Collider2D))]
    public class BonePile2D : MonoBehaviour
    {
        [SerializeField] private LayerMask _crusherMask; // Player layer (can walk over to crush)
        [SerializeField] private GameObject _crushVfxPrefab;

        public bool IsCrushed { get; private set; }

        private Health _health;

        private void Awake()
        {
            GetComponent<Collider2D>().isTrigger = true;
            _health = GetComponent<Health>();
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Died += HandleDamagedToDeath;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Died -= HandleDamagedToDeath;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (IsCrushed || other == null)
            {
                return;
            }

            if ((_crusherMask.value & (1 << other.gameObject.layer)) != 0)
            {
                Crush();
            }
        }

        private void HandleDamagedToDeath(KillInfo kill)
        {
            Crush();
        }

        public void Crush()
        {
            if (IsCrushed)
            {
                return;
            }

            IsCrushed = true;
            if (_crushVfxPrefab != null)
            {
                Instantiate(_crushVfxPrefab, transform.position, Quaternion.identity);
            }

            Destroy(gameObject);
        }

        public void ConsumeAndDestroy()
        {
            IsCrushed = true;
            Destroy(gameObject);
        }
    }
}

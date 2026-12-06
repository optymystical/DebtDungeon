using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.AI
{
    public class AcidPuddle2D : MonoBehaviour
    {
        [SerializeField] private float _durationSeconds = 4.0f;
        [SerializeField] private float _radius = 1.45f;

        public float Radius => _radius; // Broodguard shows this area before the puddle appears (Dec 6)
        [SerializeField] private int _tickDamage = 3;
        [SerializeField] private float _tickInterval = 0.8f;
        [SerializeField] private float _fadeSeconds = 1.1f;
        [SerializeField] private LayerMask _targetMask;

        private GameObject _owner;
        private Faction _ownerFaction;
        private Animator _animator;
        private float _lifeTimer;
        private float _tickTimer;
        private bool _fadeTriggered;

        private static readonly int FadeTriggerHash = Animator.StringToHash("Fade");

        private void Awake()
        {
            _animator = GetComponent<Animator>();
        }

        public void Initialize(GameObject owner, Faction ownerFaction)
        {
            _owner = owner;
            _ownerFaction = ownerFaction;
            _lifeTimer = _durationSeconds;
            _tickTimer = 0.25f;
            _fadeTriggered = false;
        }

        private void Update()
        {
            _lifeTimer -= Time.deltaTime;

            if (!_fadeTriggered && _lifeTimer <= _fadeSeconds)
            {
                _fadeTriggered = true;
                if (_animator != null)
                {
                    _animator.SetTrigger(FadeTriggerHash);
                }
            }

            if (_lifeTimer <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            _tickTimer -= Time.deltaTime;
            if (_tickTimer <= 0f)
            {
                _tickTimer = _tickInterval;
                ApplyTick();
            }
        }

        private void ApplyTick()
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _radius, _targetMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null)
                {
                    continue;
                }
                Health victim = hits[i].GetComponentInParent<Health>();
                if (victim == null || !victim.IsAlive || victim.Faction == _ownerFaction)
                {
                    continue;
                }

                victim.TakeDamage(new DamageInfo(_tickDamage, DamageType.Poison, _owner, _ownerFaction, false));

                IStatusReceiver receiver = victim.GetComponent<IStatusReceiver>();
                if (receiver != null)
                {
                    receiver.ApplyStatus(StatusEffectType.Slowed, 1.0f, 0.75f, _owner, _ownerFaction, 1);
                }
            }
        }
    }
}

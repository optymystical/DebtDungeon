using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class PlayerAnimationController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Health _health;
        [SerializeField] private AbilityRunner _abilityRunner;

        private Animator _animator;
        private Rigidbody2D _rb;

        // Trigger hashes
        private int _attackingTrigger;
        private int _blinkingTrigger;
        private int _dodgingTrigger;
        private int _hurtTrigger;
        private int _deadTrigger;

        private void OnEnable()
        {
            _abilityRunner.PlayerAttacking += PlayAttacking;
            _abilityRunner.PlayerBlinking += PlayBlinking;
            _abilityRunner.PlayerDodging += PlayDodging;
            _health.Damaged += PlayHurt;
            _health.Died += PlayDeath;
        }

        private void OnDisable()
        {
            _abilityRunner.PlayerAttacking -= PlayAttacking;
            _abilityRunner.PlayerBlinking -= PlayBlinking;
            _abilityRunner.PlayerDodging -= PlayDodging;
            _health.Damaged -= PlayHurt;
            _health.Died -= PlayDeath;
        }

        private void Start()
        {
            _animator = GetComponent<Animator>();
            _rb = GetComponent<Rigidbody2D>();

            _blinkingTrigger = Animator.StringToHash("Blinking");
            _dodgingTrigger = Animator.StringToHash("Dodging");
            _attackingTrigger = Animator.StringToHash("Attacking");
            _hurtTrigger = Animator.StringToHash("Hurt");
            _deadTrigger = Animator.StringToHash("Dead");
        }

        private void Update()
        {
            // Update speed parameter based on movement
            float speed = _rb.linearVelocity.magnitude;
            _animator.SetFloat("Speed", speed);
        }

        // SetTriggers
        private void PlayDodging()
        {
            _animator.SetTrigger(_dodgingTrigger);
        }

        private void PlayBlinking()
        {
            _animator.SetTrigger(_blinkingTrigger);
        }

        private void PlayAttacking()
        {
            _animator.SetTrigger(_attackingTrigger);
        }

        private void PlayHurt(DamageInfo info, int damage)
        {
            _animator.SetTrigger(_hurtTrigger);
        }

        private void PlayDeath(KillInfo info)
        {
            _animator.SetTrigger(_deadTrigger);
        }
    }
}

using DebtDungeon.Core;
using System.Collections;
using UnityEngine;
using static UnityEditor.Experimental.GraphView.GraphView;

namespace DebtDungeon.Player
{
    public class HitFeedback : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Health _health;
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private Rigidbody2D _rigidBody;

        [Header("Settings")]
        [SerializeField] private float _knockbackForce = 1f;
        [SerializeField] private float _knockbackDelay = 0.5f;
        [SerializeField] private PlayerCombatState _playerCombatState;
        private Color _originalColor;
        private bool _isKnockingBack = false;
        private Coroutine _flashRoutine;
        private Coroutine _knockbackRoutine;
        public bool IsKnockingBack => _isKnockingBack;

        [Header("Sound Effects")]
        private AudioSource _audioSource;
        [SerializeField] private AudioClip _hurtClip;

        private void Awake()
        {
            _audioSource = GetComponent<AudioSource>();

            if (_health == null)
            {
                _health = GetComponent<Health>();
            }

            _originalColor = _spriteRenderer.color;
        }
        public void PlayerHit(DamageInfo info, int damage)
        {
            _playerCombatState.MarkInCombat();
            FlashSprite();
            SoundSettings.PlaySfx(_audioSource, _hurtClip);

            // Wrap-up fix (Chris/Claude): poison ticks are damage over time, not a hit, so they don't knock back.
            if (info.Type != DamageType.Poison)
            {
                Knockback(info.Source);
            }
        }

        private void OnEnable()
        {
            _health.Damaged += PlayerHit;
        }

        private void OnDisable()
        {
            _health.Damaged -= PlayerHit;
        }

        private void FlashSprite()
        {
            // Restart the flash on every hit, so an older hit's timer can't end the new flash early.
            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
            }

            _spriteRenderer.color = Color.red;
            _flashRoutine = StartCoroutine(ChangeColor(_knockbackDelay, _originalColor));
        }
        private IEnumerator ChangeColor(float delayTime, Color color)
        {
            yield return new WaitForSeconds(delayTime);
            _spriteRenderer.color = color;
        }

        private void Knockback(GameObject source)
        {
            if (source == null)
            {
                return;
            }

            _isKnockingBack = true;

            Vector2 direction = (transform.position - source.transform.position).normalized;
            _rigidBody.AddForce(direction * _knockbackForce, ForceMode2D.Impulse);

            if (_knockbackRoutine != null)
            {
                StopCoroutine(_knockbackRoutine);
            }

            _knockbackRoutine = StartCoroutine(ResetKnockback());
        }

        private IEnumerator ResetKnockback()
        {
            yield return new WaitForSeconds(_knockbackDelay);
            _isKnockingBack = false;
        }
    }
}

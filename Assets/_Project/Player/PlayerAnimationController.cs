using System.Collections;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    /// <summary>
    /// Plays the player's animations. With the top-down art (a SpriteRig2D on the player), the sprite turns to face
    /// the mouse, winds up when an attack or skill starts its windup, and releases when it fires; the rig handles
    /// idle, walk and hurt by itself. Without a rig, it drives the original Animator parameters as before.
    /// Art pass edit (Chris/Claude), Dec 5: rig support added; LastY now reads velocity.y (it read .x).
    /// </summary>
    public class PlayerAnimationController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Health _health;
        [SerializeField] private AbilityRunner _abilityRunner;

        private Animator _animator;
        private Rigidbody2D _rb;
        private SpriteRig2D _rig;
        private PlayerController _controller;

        // Trigger hashes
        private int _attackingTrigger;
        private int _blinkingTrigger;
        private int _dodgingTrigger;
        private int _hurtTrigger;
        private int _deadTrigger;

        private void OnEnable()
        {
            _abilityRunner.PlayerAttacking += PlayAttacking;
            _abilityRunner.PlayerWindingUp += PlayWindingUp;
            _abilityRunner.PlayerSkillReleased += PlaySkillReleased;
            _abilityRunner.PlayerBlinking += PlayBlinking;
            _abilityRunner.PlayerDodging += PlayDodging;
            _health.Damaged += PlayHurt;
            _health.Died += PlayDeath;
        }

        private void OnDisable()
        {
            _abilityRunner.PlayerAttacking -= PlayAttacking;
            _abilityRunner.PlayerWindingUp -= PlayWindingUp;
            _abilityRunner.PlayerSkillReleased -= PlaySkillReleased;
            _abilityRunner.PlayerBlinking -= PlayBlinking;
            _abilityRunner.PlayerDodging -= PlayDodging;
            _health.Damaged -= PlayHurt;
            _health.Died -= PlayDeath;
        }

        private void Start()
        {
            _animator = GetComponent<Animator>();
            _rb = GetComponent<Rigidbody2D>();
            _rig = GetComponent<SpriteRig2D>();
            _controller = GetComponent<PlayerController>();

            _blinkingTrigger = Animator.StringToHash("Blinking");
            _dodgingTrigger = Animator.StringToHash("Dodging");
            _attackingTrigger = Animator.StringToHash("Attacking");
            _hurtTrigger = Animator.StringToHash("Hurt");
            _deadTrigger = Animator.StringToHash("Dead");
        }

        private void Update()
        {
            if (_rig != null)
            {
                // Top-down: always face the mouse, so the swing goes where the player aims.
                if (_controller != null)
                {
                    _rig.SetFacing(_controller.AimDirection);
                }

                return;
            }

            if (!HasAnimator())
            {
                return;
            }

            // Update parameters based on movement
            _animator.SetFloat("MoveX", _rb.linearVelocity.x);
            _animator.SetFloat("MoveY", _rb.linearVelocity.y);
            float speed = _rb.linearVelocity.magnitude;
            _animator.SetFloat("Speed", speed);

            if (speed > 0)
            {
                _animator.SetBool("isWalking", true);
            }
            else
            {
                _animator.SetBool("isWalking", false);
                _animator.SetFloat("LastX", _rb.linearVelocity.x);
                _animator.SetFloat("LastY", _rb.linearVelocity.y);
            }
        }

        private bool HasAnimator()
        {
            return _animator != null && _animator.enabled && _animator.runtimeAnimatorController != null;
        }

        private void PlayWindingUp(float seconds)
        {
            if (_rig != null)
            {
                _rig.PlayWindup(seconds);
            }
        }

        private void PlaySkillReleased()
        {
            if (_rig != null)
            {
                _rig.PlayAttack();
            }
        }

        // SetTriggers
        private void PlayDodging()
        {
            // QA sweep (Dec 16, professor's note "visual effect for the blink/dodge"): with the top-down art, a roll
            // leaves a short trail of fading copies of the player (it no longer plays the weapon's attack frames).
            if (_rig != null)
            {
                StartCoroutine(AfterimageTrail(4, 0.05f, DodgeTint));
                return;
            }

            if (HasAnimator())
            {
                _animator.SetTrigger(_dodgingTrigger);
            }
        }

        private void PlayBlinking()
        {
            // QA sweep (Dec 16): a blink leaves one bright copy where the player vanished from.
            if (_rig != null)
            {
                StartCoroutine(AfterimageTrail(1, 0f, BlinkTint));
                return;
            }

            if (HasAnimator())
            {
                _animator.SetTrigger(_blinkingTrigger);
            }
        }

        // ---- Afterimages (QA sweep, Dec 16) ----
        private static readonly Color DodgeTint = new Color(0.55f, 0.95f, 0.9f, 0.55f); // player teal
        private static readonly Color BlinkTint = new Color(0.65f, 0.9f, 1f, 0.75f);
        private const float AfterimageSeconds = 0.25f;

        // Copies whatever frame the rig shows, a few times in a row, each fading out on its own.
        private IEnumerator AfterimageTrail(int count, float interval, Color tint)
        {
            SpriteRenderer visual = _rig.VisualTransform != null ? _rig.VisualTransform.GetComponent<SpriteRenderer>() : null;
            if (visual == null)
            {
                yield break;
            }

            for (int i = 0; i < count; i++)
            {
                SpawnAfterimage(visual, tint);
                if (interval > 0f)
                {
                    yield return new WaitForSeconds(interval);
                }
            }
        }

        private void SpawnAfterimage(SpriteRenderer source, Color tint)
        {
            if (source.sprite == null)
            {
                return;
            }

            GameObject ghost = new GameObject("Afterimage");
            ghost.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            ghost.transform.localScale = source.transform.lossyScale;

            SpriteRenderer ghostRenderer = ghost.AddComponent<SpriteRenderer>();
            ghostRenderer.sprite = source.sprite;
            ghostRenderer.sortingLayerID = source.sortingLayerID;
            ghostRenderer.sortingOrder = source.sortingOrder - 1; // behind the player
            ghostRenderer.color = tint;

            // The fade runs here on the player (not on the ghost), so no extra component is needed.
            StartCoroutine(FadeAndDestroy(ghostRenderer, tint));
        }

        private static IEnumerator FadeAndDestroy(SpriteRenderer ghostRenderer, Color tint)
        {
            float elapsed = 0f;
            while (elapsed < AfterimageSeconds && ghostRenderer != null)
            {
                elapsed += Time.deltaTime;
                Color color = tint;
                color.a = tint.a * (1f - elapsed / AfterimageSeconds);
                ghostRenderer.color = color;
                yield return null;
            }

            if (ghostRenderer != null)
            {
                Destroy(ghostRenderer.gameObject);
            }
        }

        private void PlayAttacking(bool isHeavy)
        {
            if (_rig != null)
            {
                _rig.PlayAttack();
                return;
            }

            if (HasAnimator())
            {
                _animator.SetTrigger(_attackingTrigger);
            }
        }

        // With the rig, hurt and death frames are handled by the rig itself (it listens to Health).
        private void PlayHurt(DamageInfo info, int damage)
        {
            if (_rig == null && HasAnimator())
            {
                _animator.SetTrigger(_hurtTrigger);
            }
        }

        private void PlayDeath(KillInfo info)
        {
            if (_rig == null && HasAnimator())
            {
                _animator.SetTrigger(_deadTrigger);
            }
        }
    }
}

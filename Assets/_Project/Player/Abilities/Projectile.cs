using DebtDungeon.Core;
using UnityEngine;
using System.Collections;

namespace DebtDungeon.Player
{
    public class Projectile : MonoBehaviour
    {
        private Rigidbody2D _rb;
        private Vector2 _direction;
        private float _lifetime;
        protected GameObject _user;
        private Faction _faction;
        private int _damage;
        private int _accuracy;
        private DamageType _damageType;
        private AudioClip _hitClip;
        protected int _ignitionDamage = 0;

        [Tooltip("Dec 13: tick on the Arrow so its hits count for the Rapid Weapons tree's Mark passive.")]
        [SerializeField] private bool _countsAsBowHit;

        // Dec 13: a projectile only ever hits once. Destroy() waits until the end of the frame, so without this
        // a bolt touching two enemies in the same physics step could damage both.
        private bool _hasHit;

        /// <summary>
        /// Wrap-up addition (Chris/Claude): raised when the projectile reaches a living enemy, with the roll result
        /// (Miss included). Crackle listens to it to start its chain. Basic attacks don't use it.
        /// </summary>
        public event System.Action<Health, HitResult> Hit;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
        }

        public void Launch(Vector2 direction, float lifetime, GameObject user, Faction faction, int damage,
            int accuracy, DamageType damageType, AudioClip hitClip)
        {
            // Store data
            _direction = direction;
            _lifetime = lifetime;
            _user = user;
            _faction = faction;
            _damage = damage;
            _accuracy = accuracy;
            _damageType = damageType;
            _hitClip = hitClip;

            // Move projectile
            _rb.linearVelocity = direction;

            // Timer to destroy projectile
            StartCoroutine(ProjectileTimer(lifetime));
        }

        private IEnumerator ProjectileTimer(float lifetime)
        {
            yield return new WaitForSeconds(lifetime);
            Destroy(gameObject);
        }

        /// <summary>
        /// Dec 13 (Chris/Claude): runs just before the hit roll on a living enemy. Flame overrides it to add
        /// Ignition damage (it has to know whether the target was already burning before this hit).
        /// </summary>
        protected virtual void BeforeHit(Health target)
        {
        }

        /// <summary>
        /// Dec 13 (Chris/Claude): runs after the roll on a living enemy, Miss included. Flame, Frost and Glob
        /// override it to put their effects on the target, only when the roll hit.
        /// </summary>
        protected virtual void AfterHit(Health target, HitResult result)
        {
        }

        // When the projectile collides. Subclasses use BeforeHit/AfterHit instead of their own OnTriggerEnter2D,
        // so the faction, alive and "already hit" checks live in one place.
        protected void OnTriggerEnter2D(Collider2D collision)
        {
            if (_hasHit)
            {
                return;
            }

            // Walls remove them
            if (collision.gameObject.layer == LayerMask.NameToLayer("Walls"))
            {
                AudioSource audioSource = _user != null ? _user.GetComponent<AudioSource>() : null;
                if (audioSource != null)
                {
                    SoundSettings.PlaySfx(audioSource, _hitClip);
                }
                Destroy(gameObject);
                return;
            }

            // They try to hit and damage living enemies
            Health targetsHealth = collision.GetComponentInParent<Health>();
            if (targetsHealth != null && targetsHealth.gameObject != _user && _faction != targetsHealth.Faction
                && targetsHealth.IsAlive)
            {
                _hasHit = true;
                // _user can be gone if the player died while the projectile was flying; skip the extras then.
                bool userAlive = _user != null;
                if (userAlive)
                {
                    BeforeHit(targetsHealth);
                }

                // Dec 13: RollHitAgainst, so the target's IDefenseModifier counts (Degrade makes stained enemies
                // easier to hit). With no modifier it rolls exactly like RollHit did.
                HitResult result = CombatRules.RollHitAgainst(_accuracy, targetsHealth, false);
                if (result != HitResult.Miss)
                {
                    AudioSource audioSource = userAlive ? _user.GetComponent<AudioSource>() : null;
                    if (audioSource != null)
                    {
                        SoundSettings.PlaySfx(audioSource, _hitClip);
                    }

                    int damage = _damage + _ignitionDamage;
                    if (_countsAsBowHit && userAlive)
                    {
                        damage += GetMarkBonus(targetsHealth.gameObject, damage);
                    }

                    targetsHealth.TakeDamage(new DamageInfo(CombatRules.GetDamage(damage, result),
                        _damageType, _user, _faction, result == HitResult.Critical));
                }
                Hit?.Invoke(targetsHealth, result);
                if (userAlive)
                {
                    AfterHit(targetsHealth, result);
                }
                Destroy(gameObject);
            }
        }

        // Mark (Rapid Weapons node 3): bonus damage from the player's Mark stacks on this target, 0 without Mark.
        private int GetMarkBonus(GameObject target, int arrowDamage)
        {
            if (!_user.TryGetComponent(out AbilityRunner runner))
            {
                return 0;
            }

            PassiveDefinition mark = runner.GetMarkPassive();
            if (mark == null)
            {
                return 0;
            }
            return MarkTracker.For(_user).RegisterBowHit(target, arrowDamage, mark);
        }
    }
}

using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Attack_", menuName = "Debt Dungeon/Abilities/Melee Attack")]
    public class MeleeAttackDefinition : BasicAttackDefinition
    {
        [SerializeField] private float _range;
        [SerializeField] private float _radius;

        // Wrap-up addition (Chris/Claude): optional slash sprite shown where the swing lands. Empty = no effect.
        [SerializeField] private Sprite _swingSprite;

        public float Range => _range;
        public float Radius => _radius;

        [Header("Sound Effects")]
        [SerializeField] private AudioClip _swordHitClip;

        public override void Execute(GameObject user, Faction userFaction, Vector2 direction, int damage, int accuracy)
        {
            // Find all colliders hit
            Vector2 center = (Vector2)user.transform.position + direction * _range;
            Collider2D[] colliders = Physics2D.OverlapCircleAll(center, _radius);
            SwingEffect.Spawn(_swingSprite, center, direction, _radius);

            // One hit sound per swing, however many enemies it catches (a swarm used to play one per enemy).
            bool hitAnything = false;
            // Dec 13: an enemy with several colliders (body + hurtbox) used to be hit once per collider.
            HashSet<Health> alreadyHit = new HashSet<Health>();
            foreach (Collider2D collider in colliders)
            {
                // Only attack valid colliders
                Health targetsHealth = collider.GetComponentInParent<Health>();
                if (targetsHealth != null && collider.gameObject != user && targetsHealth.IsAlive
                    && targetsHealth.Faction != Faction.Player && alreadyHit.Add(targetsHealth))
                {
                    // Dec 13: RollHitAgainst so Degrade (and any other defender modifier) counts.
                    HitResult result = CombatRules.RollHitAgainst(accuracy, targetsHealth, true);
                    if (result != HitResult.Miss)
                    {
                        hitAnything = true;
                        targetsHealth.TakeDamage(new DamageInfo(CombatRules.GetDamage(damage, result), DamageType, user,
                            userFaction, result == HitResult.Critical));
                    }
                }
            }

            if (hitAnything)
            {
                AudioSource audioSource = user.GetComponentInParent<AudioSource>();
                if (audioSource != null)
                {
                    SoundSettings.PlaySfx(audioSource, _swordHitClip);
                }
            }
        }
    }
}

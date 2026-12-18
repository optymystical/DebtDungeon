using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Glob")]
    public class GlobDefinition : SkillDefinition
    {
        [SerializeField] private GlobProjectile _projectilePrefab;
        [SerializeField] private float _speed;
        [SerializeField] private float _lifetime;
        [SerializeField] private int _baseDamage;
        [SerializeField] private StatType _scalingStat = StatType.Build;
        [SerializeField, Min(1f)] private float _stainDuration;
        [SerializeField, Min(1)] private int _damagePerTick;
        [SerializeField, Min(0.1f)] private float _explosionRadius;

        public GlobProjectile ProjectilePrefab => _projectilePrefab;
        public float Speed => _speed;
        public float Lifetime => _lifetime;
        public float BaseDamage => _baseDamage;
        public StatType ScalingStat => _scalingStat;
        public float StainDuration => _stainDuration;
        public float DamagePerTick => _damagePerTick;
        public float ExplosionRadius => _explosionRadius;

        [Header("Sound Effects")]
        [SerializeField] private AudioClip _globCastClip;
        [SerializeField] private AudioClip _globHitClip;

        public override void Execute(SkillContext context)
        {
            GlobProjectile projectile = Instantiate(_projectilePrefab, (Vector2)(context.User.transform.position)
                + context.Direction * 0.6f, context.User.transform.rotation);

            float power = context.Runner.GetModifiedPower(_scalingStat);

            AudioSource audioSource = context.User.GetComponent<AudioSource>();
            SoundSettings.PlaySfx(audioSource, _globCastClip);

            projectile.Launch(context.Direction * _speed, _lifetime, context.User, context.UserFaction,
                Mathf.RoundToInt(_baseDamage * power), context.Accuracy, DamageType.Magic, _globHitClip); // QA sweep: was BaseAccuracy (no level Accuracy)
        }
    }
}

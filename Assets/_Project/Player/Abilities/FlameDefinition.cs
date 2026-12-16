using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Flame")]
    public class FlameDefinition : SkillDefinition
    {
        [SerializeField] private FlameProjectile _projectilePrefab;
        [SerializeField] private float _speed;
        [SerializeField] private float _lifetime;
        [SerializeField] private int _baseDamage;
        [SerializeField] private StatType _scalingStat = StatType.Reach;
        [SerializeField, Min(1f)] private float _burnDuration;
        [SerializeField, Min(1)] private int _damagePerTick;

        public FlameProjectile ProjectilePrefab => _projectilePrefab;
        public float Speed => _speed;
        public float Lifetime => _lifetime;
        public float BaseDamage => _baseDamage;
        public StatType ScalingStat => _scalingStat;
        public float BurnDuration => _burnDuration;
        public float DamagePerTick => _damagePerTick;

        [Header("Sound Effects")]
        [SerializeField] private AudioClip _flameCastClip;
        [SerializeField] private AudioClip _flameHitClip;

        public override void Execute(SkillContext context)
        {
            FlameProjectile projectile = Instantiate(_projectilePrefab, (Vector2)(context.User.transform.position)
                + context.Direction * 0.6f, context.User.transform.rotation);

            float power = context.Runner.GetModifiedPower(_scalingStat);

            AudioSource audioSource = context.User.GetComponent<AudioSource>();
            SoundSettings.PlaySfx(audioSource, _flameCastClip);

            projectile.Launch(context.Direction * _speed, _lifetime, context.User, context.UserFaction,
                Mathf.RoundToInt(_baseDamage * power), context.Accuracy, DamageType.Magic, _flameHitClip); // QA sweep: was BaseAccuracy (no level Accuracy)
        }
    }
}

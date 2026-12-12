using DebtDungeon.Core;
using UnityEngine;
using static Codice.Client.Common.EventTracking.TrackFeatureUseEvent.Features.DesktopGUI.Filters;

namespace DebtDungeon.Player
{
    [CreateAssetMenu(fileName = "Ability_", menuName = "Debt Dungeon/Abilities/Frost")]
    public class FrostDefinition : SkillDefinition
    {
        [SerializeField] private FrostProjectile _projectilePrefab;
        [SerializeField] private float _speed;
        [SerializeField] private float _lifetime;
        [SerializeField] private int _baseDamage;
        [SerializeField] private StatType _scalingStat = StatType.Grasp;
        [SerializeField] private float _slowDuration = 1f;
        [SerializeField, Range(0.1f, 0.9f)] private float _slowMultiplier = 0.55f;

        public FrostProjectile ProjectilePrefab => _projectilePrefab;
        public float Speed => _speed;
        public float Lifetime => _lifetime;
        public float BaseDamage => _baseDamage;
        public StatType ScalingStat => _scalingStat;
        public float SlowDuration => _slowDuration;
        public float SlowMultiplier => _slowMultiplier;

        [Header("Sound Effects")]
        [SerializeField] private AudioClip _frostCastClip;
        [SerializeField] private AudioClip _frostHitClip;

        public override void Execute(SkillContext context)
        {
            FrostProjectile projectile = Instantiate(_projectilePrefab, (Vector2)(context.User.transform.position)
                + context.Direction * 0.6f, context.User.transform.rotation);

            float power = context.Runner.GetModifiedPower(_scalingStat);

            AudioSource audioSource = context.User.GetComponent<AudioSource>();
            SoundSettings.PlaySfx(audioSource, _frostCastClip);

            projectile.Launch(context.Direction * _speed, _lifetime, context.User, context.UserFaction,
                Mathf.RoundToInt(_baseDamage * power), CombatRules.BaseAccuracy, DamageType.Magic, _frostHitClip);
        }
    }
}

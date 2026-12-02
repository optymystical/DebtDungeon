using DebtDungeon.Core;
//using Unity.Cinemachine;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class ScreenShake : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AbilityRunner _abilityRunner;
        //[SerializeField] private CinemachineCamera vcam;

        [SerializeField] [Range(0.1f, 5f)] private float amplitude = 1f;
        [SerializeField] [Range(0.1f, 3f)] private float duration = 0.5f;

        //private CinemachineBasicMultiChannelPerlin _noise;
        private float _timer;

        private void Awake()
        {
            //_noise = vcam.GetCinemachineComponent<CinemachineBasicMultiChannelPerlin>();
        }

        private void OnEnable()
        {
            _abilityRunner.PlayerAttacking += HandlePlayerAttacking;
            GameEvents.ActorDamaged += HandleActorDamage;
            GameEvents.SpawnerDestroyed += HandleSpawnerDestroyed;
        }

        private void OnDisable()
        {
            GameEvents.ActorDamaged -= HandleActorDamage;
            GameEvents.SpawnerDestroyed -= HandleSpawnerDestroyed;
        }

        private void Update()
        {
            if (_timer > 0f)
            {
                _timer -= Time.deltaTime;
                //_noise.AmplitudeGain = Mathf.Lerp(0f, amplitude, _timer / duration);
            }
            else
            {
                //_noise.AmplitudeGain = 0f;
            }
        }

        public void Shake()
        {
            //_noise.AmplitudeGain = amplitude;
            _timer = duration;
        }

        private void HandlePlayerAttacking(bool isHeavy)
        {
            if (isHeavy)
            {
                Shake();
            }
        }

        private void HandleActorDamage(Health health, DamageInfo info, int damage)
        {
            if (health.Faction == Faction.Player)
            {
                Shake();
            }
        }

        private void HandleSpawnerDestroyed(Faction faction, Vector3 position)
        {
            // Assumes only the player can destroy spawners
            Shake();
        }
    }
}

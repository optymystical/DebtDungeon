using UnityEngine;
using System;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Manages the growth of spiderlings into adult spiders.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(CombatAgent2D), typeof(FactionAI2D))]
    public class SpiderlingGrowth : MonoBehaviour
    {
        [SerializeField] private float _defaultMinGrowSeconds = 18f;
        [SerializeField] private float _defaultMaxGrowSeconds = 30f;

        private Health _health;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;
        private Vector3 _homePos;
        private Vector3 _rivalTargetPos;
        private Func<Faction, (GameObject prefab, UnitConfig config)> _pickWeightedAdult;
        private Action<Faction, FactionAI2D> _registerUnitCallback;

        private float _growTimer;
        private bool _configured;
        private bool _matured;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _growTimer = UnityEngine.Random.Range(_defaultMinGrowSeconds, _defaultMaxGrowSeconds);
        }

        public void Configure(
            IFloorQuery floor,
            FactionData factionData,
            LayerMask obstacleMask,
            Vector3 homePos,
            Vector3 rivalTargetPos,
            float minGrowSeconds,
            float maxGrowSeconds,
            Func<Faction, (GameObject prefab, UnitConfig config)> pickWeightedAdult,
            Action<Faction, FactionAI2D> registerUnitCallback)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _homePos = homePos;
            _rivalTargetPos = rivalTargetPos;
            _pickWeightedAdult = pickWeightedAdult;
            _registerUnitCallback = registerUnitCallback;
            _growTimer = UnityEngine.Random.Range(minGrowSeconds, maxGrowSeconds);
            _configured = true;
        }

        private void Update()
        {
            if (_matured || !_configured || _health == null || !_health.IsAlive)
            {
                return;
            }

            if (GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            _growTimer -= Time.deltaTime;
            if (_growTimer <= 0f)
            {
                MatureIntoAdult();
            }
        }

        private void MatureIntoAdult()
        {
            _matured = true;

            if (_pickWeightedAdult == null)
            {
                return;
            }

            (GameObject adultPrefab, UnitConfig adultConfig) = _pickWeightedAdult(Faction.Spider);
            if (adultPrefab == null)
            {
                return;
            }

            // Capture exact HP ratio before replacing the spiderling
            float hpRatio = _health.MaxHealth > 0
                ? Mathf.Clamp01((float)_health.CurrentHealth / _health.MaxHealth)
                : 1f;

            Vector3 spawnPos = transform.position;
            GameObject adultObj = Instantiate(adultPrefab, spawnPos, Quaternion.identity);

            if (adultObj.TryGetComponent(out CombatAgent2D combat) && adultConfig != null)
            {
                combat.Initialize(adultConfig);
            }

            if (adultObj.TryGetComponent(out Health adultHealth))
            {
                int fullHp = adultHealth.MaxHealth;
                int targetHp = Mathf.Max(1, Mathf.RoundToInt(fullHp * hpRatio));
                // Dec 13 (Chris/Claude): set the HP directly instead of dealing damage. A damage hit made the new
                // adult flash, get knocked back, show a damage number, play a hurt sound, and turn to fight the
                // spiderling that just became it. Clamping max down to targetHp and back up leaves current = targetHp.
                if (targetHp < fullHp)
                {
                    adultHealth.SetMaxHealth(targetHp, false);
                    adultHealth.SetMaxHealth(fullHp, false);
                }
            }

            if (adultObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(_floor);
                ai.ConfigureRole(UnitRole.Resident, _homePos, _obstacleMask, _factionData, _rivalTargetPos);
                _registerUnitCallback?.Invoke(Faction.Spider, ai);

                if (adultObj.TryGetComponent(out SpiderBroodSummoner summoner))
                {
                    summoner.ConfigureDirect(_floor, _factionData, _obstacleMask, _homePos, _rivalTargetPos, _pickWeightedAdult, _registerUnitCallback);
                }
            }

            AIBarkPopup.Spawn(spawnPos + Vector3.up * 0.9f, AIBarkType.Rally);
            Destroy(gameObject);
        }
    }
}

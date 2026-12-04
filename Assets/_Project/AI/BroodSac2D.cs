using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(Health))]
    public class BroodSac2D : MonoBehaviour
    {
        [SerializeField] private float _hatchDelay = 5.0f;
        [SerializeField] private int _hatchCount = 3;

        private Health _health;
        private Faction _faction;
        private GameObject _skitterlingPrefab;
        private UnitConfig _skitterlingConfig;
        private LayerMask _obstacleMask;
        private float _timer;
        private bool _resolved;

        public void Initialize(Faction faction, GameObject skitterlingPrefab, UnitConfig config, LayerMask obstacleMask)
        {
            _faction = faction;
            _skitterlingPrefab = skitterlingPrefab;
            _skitterlingConfig = config;
            _obstacleMask = obstacleMask;
            _timer = _hatchDelay;
        }

        private void Awake()
        {
            _health = GetComponent<Health>();
        }

        private void OnEnable()
        {
            _health.Died += HandleSacDestroyed;
        }

        private void OnDisable()
        {
            _health.Died -= HandleSacDestroyed;
        }

        private void Update()
        {
            if (_resolved)
            {
                return;
            }

            _timer -= Time.deltaTime;
            float pulse = 1.0f + Mathf.Sin(Time.time * 10f) * 0.08f;
            transform.localScale = Vector3.one * pulse;

            if (_timer <= 0f)
            {
                Hatch();
            }
        }

        private void HandleSacDestroyed(KillInfo kill)
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;
            Destroy(gameObject, 0.1f);
        }

        private void Hatch()
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;

            if (_skitterlingPrefab != null)
            {
                for (int i = 0; i < _hatchCount; i++)
                {
                    Vector2 offset = Random.insideUnitCircle.normalized * 0.65f;
                    Vector3 spawnPos = transform.position + (Vector3)offset;
                    GameObject unit = Instantiate(_skitterlingPrefab, spawnPos, Quaternion.identity);

                    if (unit.TryGetComponent(out CombatAgent2D combat) && _skitterlingConfig != null)
                    {
                        combat.Initialize(_skitterlingConfig);
                    }

                    if (unit.TryGetComponent(out FactionAI2D ai))
                    {
                        ai.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, null, spawnPos);
                    }
                }
            }

            Destroy(gameObject);
        }
    }
}

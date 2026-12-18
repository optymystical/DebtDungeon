using UnityEngine;
using System.Collections;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Handles Bloater exploding.
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D))]
    public class BloaterAbility : MonoBehaviour
    {
        [Header("Fuse")]
        [SerializeField] private float _triggerRadius = 1.4f;
        [SerializeField] private float _fuseDuration = 0.9f;
        [SerializeField] private float _swellScale = 1.28f;
        [SerializeField] private Color _swellTint = new Color(0.75f, 1f, 0.35f);

        [Header("Blast")]
        [SerializeField] private float _blastRadius = 1.55f; // ~3x3 tiles
        [SerializeField] private int _blastDamage = 26;
        [SerializeField] private float _blastKnockback = 8.0f;
        [SerializeField] private LayerMask _allActorsMask;
        [SerializeField] private GameObject _explosionVfxPrefab;

        private CombatAgent2D _agent;
        private FactionAI2D _ai;
        private bool _isPrimed;
        private bool _hasDetonated;
        private Vector3 _initialScale;
        private AttackTelegraph2D _blastTelegraph;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _ai = GetComponent<FactionAI2D>();
            _initialScale = transform.localScale;
        }

        private void OnEnable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.Died += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (_agent.Health != null)
            {
                _agent.Health.Died -= HandleDied;
            }
        }

        private void Update()
        {
            if (_isPrimed || _hasDetonated || !_agent.IsAlive)
            {
                return;
            }

            if (_ai != null && _ai.CurrentState == AIState.Attack)
            {
                StartFuse();
                return;
            }

            // Any hostile enters trigger range
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _triggerRadius, _allActorsMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null || hits[i].gameObject == gameObject)
                {
                    continue;
                }

                Health candidate = hits[i].GetComponentInParent<Health>();
                if (candidate != null && candidate.IsAlive && candidate.Faction != _agent.Faction)
                {
                    StartFuse();
                    break;
                }
            }
        }

        private void StartFuse()
        {
            if (_isPrimed || _hasDetonated)
            {
                return;
            }

            _isPrimed = true;
            AIBarkPopup.Spawn(transform.position + Vector3.up * 0.9f, AIBarkType.Alert);

            // Telegraph pass (Dec 6): show the real blast radius filling up over the fuse
            _blastTelegraph = AttackTelegraph2D.Circle(transform.position, _blastRadius, _fuseDuration, transform);
            StartCoroutine(FuseRoutine());
        }

        private IEnumerator FuseRoutine()
        {
            float elapsed = 0f;
            while (elapsed < _fuseDuration)
            {
                if (_hasDetonated)
                {
                    yield break;
                }

                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / _fuseDuration);
                transform.localScale = Vector3.Lerp(_initialScale, _initialScale * _swellScale, t);

                if (_agent.VisualRenderer != null)
                {
                    _agent.VisualRenderer.color = Color.Lerp(Color.white, _swellTint, t);
                }

                yield return null;
            }

            Detonate();
        }

        private void HandleDied(KillInfo kill)
        {
            Detonate();
        }

        private void Detonate()
        {
            if (_hasDetonated)
            {
                return;
            }

            _hasDetonated = true;

            if (_blastTelegraph != null)
            {
                _blastTelegraph.Complete();
                _blastTelegraph = null;
            }

            if (_explosionVfxPrefab != null)
            {
                Instantiate(_explosionVfxPrefab, transform.position, Quaternion.identity);
            }

            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _blastRadius, _allActorsMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null || hits[i].gameObject == gameObject)
                {
                    continue;
                }

                Health victim = hits[i].GetComponentInParent<Health>();
                if (victim == null || !victim.IsAlive)
                {
                    continue;
                }

                victim.TakeDamage(new DamageInfo(_blastDamage, DamageType.Poison, gameObject, _agent.Faction, false));

                if (victim.TryGetComponent(out CombatAgent2D victimAgent))
                {
                    Vector2 pushDir = ((Vector2)victim.transform.position - (Vector2)transform.position).normalized;
                    victimAgent.QueueKnockback(pushDir, _blastKnockback);
                }
            }

            NoiseEventBus.EmitNoise(transform.position, 10.0f);

            // 1. Trigger normal death first so XP, gold, and kill events still fire
            if (_agent.Health != null && _agent.Health.IsAlive)
            {
                _agent.Health.TakeDamage(new DamageInfo(9999, DamageType.Poison, gameObject, _agent.Faction, false));
            }

            // 2. Hide visuals & collider immediately so the body is gone during the explosion flash
            if (TryGetComponent(out Collider2D col))
            {
                col.enabled = false;
            }

            if (_agent.VisualRenderer != null)
            {
                _agent.VisualRenderer.enabled = false;
            }

            if (TryGetComponent(out SpriteRig2D rig) && rig.VisualTransform != null)
            {
                rig.VisualTransform.gameObject.SetActive(false);
            }

            // 3. Remove the Bloater from the scene (swap for gameObject.SetActive(false) if pooled)
            Destroy(gameObject);
        }
    }
}

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Spider Queen boss abilities:
    /// - Web movement - double speed across webs, slow on floor
    /// - Web Barrage: web with Slow patches that triggers a dash
    /// - Brood Sacs - lays 2 destructible Egg Sacs that hatch
    /// - Ceiling Drop - attack from above with AoE damage
    /// - Venom Fang - rapid lifesteal bite
    /// AI-Assisted: Gemini used for ability script; tested and verified in Unity 6.3 LTS.
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D), typeof(FactionAI2D))]
    public class SpiderQueenBossAbility : MonoBehaviour
    {
        [Header("Masks & References")]
        [SerializeField] private LayerMask _hostileMask;
        [SerializeField] private LayerMask _webTileMask;
        [SerializeField] private LayerMask _obstacleMask;

        [Header("Web Movement")]
        [SerializeField] private float _baseStoneSpeed = 2.0f;
        [SerializeField] private float _webbedSpeedMultiplier = 2.0f;

        [Header("Web Barrage")]
        [SerializeField] private float _silkBarrageCooldown = 7.0f;
        [SerializeField] private int _silkLineCount = 3;
        [SerializeField] private float _silkSpreadDegrees = 50f;
        [SerializeField] private float _silkLineLength = 4.5f;
        [SerializeField] private float _silkStepSpacing = 0.9f;
        [SerializeField] private GameObject _slowWebTilePrefab;
        [SerializeField] private float _webAlertDashSpeed = 12.5f;
        [SerializeField] private float _webAlertDashDuration = 0.32f;

        [Header("Brood Sacs")]
        [SerializeField] private float _broodSacCooldown = 16.0f;
        [SerializeField] private int _sacsPerCast = 2;
        [SerializeField] private float _sacSpawnRadius = 4.0f;
        [SerializeField] private GameObject _broodSacPrefab;
        [SerializeField] private GameObject _skitterlingPrefab;
        [SerializeField] private UnitConfig _skitterlingConfig;

        [Header("Ceiling Drop")]
        [SerializeField] private float _ceilingDropCooldown = 15.0f;
        [SerializeField] private float _ceilingAirTime = 1.2f;
        [SerializeField] private float _shadowTrackSpeed = 3.2f;
        [SerializeField] private float _slamRadius = 1.85f;
        [SerializeField] private int _slamDamage = 28;
        [SerializeField] private GameObject _slamVfxPrefab;

        [Header("Venom Fang")]
        [SerializeField] private float _flurryCooldown = 5.5f;
        [SerializeField] private float _flurryTriggerRange = 2.1f;
        [SerializeField] private int _flurryHits = 3;
        [SerializeField] private float _flurryHitInterval = 0.18f;
        [SerializeField] private int _flurryDamagePerHit = 9;
        [SerializeField] private int _flurryHealPerHit = 10;
        [Tooltip("Telegraph pass (Dec 6): the bite zone is shown this long before the first bite.")]
        [SerializeField] private float _flurryWindupSeconds = 0.4f;

        private CombatAgent2D _agent;

        // QA sweep (Dec 16, Chris/Claude): Chill reaches special attacks too, at StatusEffectReceiver2D's smaller
        // share. Attack cooldowns and windups are multiplied by this when they start (summons aren't attacks, so
        // they're left alone). 1 when not Chilled.
        private StatusEffectReceiver2D _status;

        private float ChillTime(float seconds)
        {
            return seconds * StatusEffectReceiver2D.SpecialTimeMultiplierFor(_status);
        }
        private Rigidbody2D _rb;
        private Collider2D[] _colliders;

        private float _silkTimer = 2.0f;
        private float _broodSacTimer = 5.5f;
        private float _ceilingDropTimer = 9.0f;
        private float _flurryTimer = 1.5f;

        private bool _isAirborne;
        private bool _isBusy;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _status = GetComponent<StatusEffectReceiver2D>();
            _rb = GetComponent<Rigidbody2D>();
            _colliders = GetComponentsInChildren<Collider2D>(true);
        }

        private void Update()
        {
            if (!_agent.IsAlive || _isAirborne)
            {
                return;
            }

            _silkTimer -= Time.deltaTime;
            _broodSacTimer -= Time.deltaTime;
            _ceilingDropTimer -= Time.deltaTime;
            _flurryTimer -= Time.deltaTime;

            UpdateWebTetheredSpeed();

            if (_isBusy)
            {
                return;
            }

            Transform target = FindNearestHostile(10.0f);
            if (target == null)
            {
                return;
            }

            float distToTarget = Vector2.Distance(transform.position, target.position);

            // Ceiling Drop Ambush
            if (_ceilingDropTimer <= 0f)
            {
                _ceilingDropTimer = ChillTime(_ceilingDropCooldown);
                StartCoroutine(CeilingDropRoutine(target));
                return;
            }

            // Brood Sacs
            if (_broodSacTimer <= 0f)
            {
                _broodSacTimer = _broodSacCooldown;
                LayBroodSacs();
            }

            // Venom Fang 
            if (_flurryTimer <= 0f && distToTarget <= _flurryTriggerRange && IsTargetWebbedOrPoisoned(target))
            {
                _flurryTimer = ChillTime(_flurryCooldown);
                StartCoroutine(VenomFangFlurryRoutine(target));
                return;
            }

            // Web Barrage
            if (_silkTimer <= 0f && distToTarget <= _silkLineLength + 2.0f)
            {
                _silkTimer = ChillTime(_silkBarrageCooldown);
                FireSilkLineBarrage(target.position);
            }
        }

        private void UpdateWebTetheredSpeed()
        {
            if (_agent.Stats == null)
            {
                return;
            }

            bool onWeb = Physics2D.OverlapPoint(transform.position, _webTileMask) != null;
            _agent.Stats.MoveSpeed = onWeb
                ? _baseStoneSpeed * _webbedSpeedMultiplier
                : _baseStoneSpeed;
        }

        private void FireSilkLineBarrage(Vector3 targetPos)
        {
            if (_slowWebTilePrefab == null)
            {
                return;
            }

            Vector2 baseDir = ((Vector2)targetPos - (Vector2)transform.position).normalized;
            if (baseDir == Vector2.zero)
            {
                baseDir = Vector2.down;
            }

            float startAngle = -_silkSpreadDegrees * 0.5f;
            float stepAngle = _silkLineCount > 1 ? _silkSpreadDegrees / (_silkLineCount - 1) : 0f;

            for (int line = 0; line < _silkLineCount; line++)
            {
                float angle = startAngle + stepAngle * line;
                Vector2 lineDir = Quaternion.Euler(0f, 0f, angle) * baseDir;

                for (float d = _silkStepSpacing; d <= _silkLineLength; d += _silkStepSpacing)
                {
                    Vector2 tilePos = (Vector2)transform.position + lineDir * d;
                    if (Physics2D.OverlapCircle(tilePos, 0.25f, _obstacleMask) != null)
                    {
                        break; // Stop silk line at walls
                    }

                    GameObject webObj = Instantiate(_slowWebTilePrefab, tilePos, Quaternion.identity);
                    if (webObj.TryGetComponent(out SlowWebTile2D webTile))
                    {
                        webTile.Initialize(this, _hostileMask);
                    }
                }
            }
        }

        
        public void NotifyWebTripped(Vector2 webPosition)
        {
            if (!_agent.IsAlive || _isAirborne || _isBusy)
            {
                return;
            }

            StartCoroutine(WebAlertDashRoutine(webPosition));
        }

        private IEnumerator WebAlertDashRoutine(Vector2 webPos)
        {
            _isBusy = true;
            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.1f, AIBarkType.Alert);

            Vector2 dir = (webPos - (Vector2)transform.position).normalized;
            float elapsed = 0f;

            while (elapsed < _webAlertDashDuration && _agent.IsAlive)
            {
                elapsed += Time.fixedDeltaTime;
                if (_rb != null)
                {
                    _rb.linearVelocity = dir * _webAlertDashSpeed;
                }
                yield return new WaitForFixedUpdate();
            }

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
            }

            _isBusy = false;
        }

        private void LayBroodSacs()
        {
            if (_broodSacPrefab == null)
            {
                return;
            }

            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.1f, AIBarkType.Alert);

            for (int s = 0; s < _sacsPerCast; s++)
            {
                Vector2 spawnPos = transform.position;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    float angle = (s * 180f + Random.Range(-45f, 45f)) * Mathf.Deg2Rad;
                    Vector2 candidate = (Vector2)transform.position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * _sacSpawnRadius;
                    if (Physics2D.OverlapCircle(candidate, 0.45f, _obstacleMask) == null)
                    {
                        spawnPos = candidate;
                        break;
                    }
                }

                GameObject sacObj = Instantiate(_broodSacPrefab, spawnPos, Quaternion.identity);
                if (sacObj.TryGetComponent(out BroodSac2D sac))
                {
                    sac.Initialize(_agent.Faction, _skitterlingPrefab, _skitterlingConfig, _obstacleMask);
                }
            }
        }

        private IEnumerator CeilingDropRoutine(Transform target)
        {
            _isAirborne = true;
            _isBusy = true;

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
            }

            SetBodyActive(false);

            // Telegraph pass (Dec 6): the old shadow prefab drew on the Default sorting layer, underneath the floor,
            // so it never showed; it was also a 3:1 side-view ellipse. Now the landing zone is the real slam circle,
            // sliding after the target and filling over the air time: it lands when the fill does.
            Vector3 dropPos = target != null ? target.position : transform.position;
            AttackTelegraph2D landing = AttackTelegraph2D.Circle(dropPos, _slamRadius, _ceilingAirTime);
            float elapsed = 0f;

            while (elapsed < _ceilingAirTime)
            {
                elapsed += Time.deltaTime;
                if (target != null)
                {
                    dropPos = Vector3.MoveTowards(dropPos, target.position, _shadowTrackSpeed * Time.deltaTime);
                    if (landing != null)
                    {
                        landing.MoveTo(dropPos);
                    }
                }
                yield return null;
            }

            if (landing != null)
            {
                landing.Complete();
            }

            transform.position = dropPos;
            SetBodyActive(true);
            _isAirborne = false;

            if (_slamVfxPrefab != null)
            {
                Instantiate(_slamVfxPrefab, transform.position, Quaternion.identity);
            }

            NoiseEventBus.EmitNoise(transform.position, 11.0f);

            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _slamRadius, _hostileMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null)
                {
                    continue;
                }

                Health victim = hits[i].GetComponentInParent<Health>();
                if (victim != null && victim.IsAlive && victim.Faction != _agent.Faction)
                {
                    victim.TakeDamage(new DamageInfo(_slamDamage, DamageType.Poison, gameObject, _agent.Faction, true));
                    if (victim.TryGetComponent(out CombatAgent2D victimAgent))
                    {
                        Vector2 pushDir = ((Vector2)victim.transform.position - (Vector2)transform.position).normalized;
                        victimAgent.QueueKnockback(pushDir, 7.0f);
                    }
                }
            }

            _isBusy = false;
        }

        private IEnumerator VenomFangFlurryRoutine(Transform target)
        {
            _isBusy = true;

            // Telegraph pass (Dec 6): the bites used to start instantly. Show their reach (the same distance checked
            // below) around the Queen, then bite.
            float windup = ChillTime(_flurryWindupSeconds);
            AttackTelegraph2D biteZone = AttackTelegraph2D.Circle(transform.position, _flurryTriggerRange + 0.4f, windup, transform);
            yield return new WaitForSeconds(windup);
            if (biteZone != null)
            {
                biteZone.Complete();
            }

            for (int hit = 0; hit < _flurryHits; hit++)
            {
                if (!_agent.IsAlive || target == null)
                {
                    break;
                }

                if (Vector2.Distance(transform.position, target.position) <= _flurryTriggerRange + 0.4f)
                {
                    Health victim = target.GetComponentInParent<Health>();
                    if (victim != null && victim.IsAlive)
                    {
                        victim.TakeDamage(new DamageInfo(_flurryDamagePerHit, DamageType.Poison, gameObject, _agent.Faction, false));
                        if (_agent.Health != null && _agent.Health.IsAlive)
                        {
                            _agent.Health.Heal(_flurryHealPerHit);
                        }
                    }
                }

                yield return new WaitForSeconds(_flurryHitInterval);
            }

            _isBusy = false;
        }

        private void SetBodyActive(bool visible)
        {
            if (_agent.VisualRenderer != null)
            {
                _agent.VisualRenderer.enabled = visible;
            }

            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null)
                {
                    _colliders[i].enabled = visible;
                }
            }
        }

        private bool IsTargetWebbedOrPoisoned(Transform target)
        {
            if (target == null)
            {
                return false;
            }

            // Standing on a web tile
            if (Physics2D.OverlapPoint(target.position, _webTileMask) != null)
            {
                return true;
            }

            // StatusEffectReceiver2D attached once webbed
            if (target.GetComponentInParent<StatusEffectReceiver2D>() != null)
            {
                return true;
            }
                        
            Collider2D nearbyWeb = Physics2D.OverlapCircle(target.position, 1.2f, _webTileMask);
            return nearbyWeb != null;
        }

        private Transform FindNearestHostile(float radius)
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, radius, _hostileMask);
            Transform best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null)
                {
                    continue;
                }

                Health candidate = hits[i].GetComponentInParent<Health>();
                if (candidate == null || !candidate.IsAlive || candidate.Faction == _agent.Faction)
                {
                    continue;
                }

                float d = Vector2.Distance(transform.position, candidate.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = candidate.transform;
                }
            }

            return best;
        }
    }
}

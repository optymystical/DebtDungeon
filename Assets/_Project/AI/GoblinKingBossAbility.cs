using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Goblin King boss abilities:
    /// - Phase 1 Ranged Fighting: ranged coin-shots, melee rushes, and summons Grunts + Slingers
    /// - Phase 2 Aggression melee rush
    /// - Warhorn Rally: summons Grunts and Slinger and buffs active Goblins' move speed (+25% for 5s)
    /// - Coin-Shot - fires a 5-coin cone that leaves floor coins for 3s and punishes the greedy
    /// - Bodyguard Swap: one-time position swap with the farthest healthy Goblin when cornered
    /// AI-Assisted: Gemini used for ability script; tested and verified in Unity 6.3 LTS.
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D), typeof(FactionAI2D))]
    public class GoblinKingBossAbility : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private LayerMask _hostileMask; 
        [SerializeField] private LayerMask _goblinMask;  
        [SerializeField] private LayerMask _obstacleMask;
        [SerializeField] private GameObject _smokeVfxPrefab;

        [Header("Phase 1 & Phase 2")]
        [SerializeField, Range(0.1f, 0.9f)] private float _phase2HealthRatio = 0.40f;
        [SerializeField] private float _kiteTriggerDistance = 2.4f;
        [SerializeField] private float _backHopForce = 9.0f;
        [SerializeField] private float _backHopCooldown = 4.5f;
        [SerializeField] private float _phase2SpeedMultiplier = 1.25f;
        [SerializeField] private float _phase2AttackCooldownMultiplier = 0.70f;

        [Header("Warhorn Rally")]
        [SerializeField] private float _warhornCooldown = 14.0f;
        [SerializeField] private float _warhornBuffRadius = 10.0f;
        [SerializeField] private float _warhornSpeedMultiplier = 1.25f;
        [SerializeField] private float _warhornBuffDuration = 5.0f;
        [SerializeField] private GameObject _gruntPrefab;
        [SerializeField] private UnitConfig _gruntConfig;
        [SerializeField] private GameObject _slingerPrefab;
        [SerializeField] private UnitConfig _slingerConfig;
        [SerializeField] private float _summonSpawnRadius = 3.5f;

        [Header("Coin-Shot")]
        [SerializeField] private float _coinShotCooldown = 6.5f;
        [SerializeField] private float _coinShotRange = 4.2f;
        [SerializeField] private int _coinCount = 5;
        [SerializeField] private float _coinSpreadDegrees = 36f;
        [SerializeField] private float _coinSpeed = 9.0f;
        [Tooltip("Telegraph pass (Dec 6): the coin lanes are shown this long before the coins fly.")]
        [SerializeField] private float _coinShotWindupSeconds = 0.5f;
        [SerializeField] private int _coinDamage = 9;
        [SerializeField] private GameObject _coinProjectilePrefab;
        [SerializeField] private GameObject _floorCoinBaitPrefab;
        [SerializeField] private float _greedDashSpeed = 13.5f;
        [SerializeField] private float _greedDashDuration = 0.28f;
        [SerializeField] private int _greedSlashDamage = 18;
        [SerializeField] private float _greedSlashRadius = 1.35f;
        [Tooltip("Telegraph pass (Dec 6): pause before the dash, showing where the slash will land.")]
        [SerializeField] private float _greedDashWindupSeconds = 0.35f;

        [Header("Bodyguard Swap")]
        [SerializeField] private float _swapTriggerDistance = 2.0f;
        [SerializeField] private float _swapSearchRadius = 9.5f;

        private CombatAgent2D _agent;
        private FactionAI2D _ai;

        // QA sweep (Dec 16, Chris/Claude): Chill reaches special attacks too, at StatusEffectReceiver2D's smaller
        // share. Attack cooldowns and windups are multiplied by this when they start (summons aren't attacks, so
        // they're left alone). 1 when not Chilled.
        private StatusEffectReceiver2D _status;

        private float ChillTime(float seconds)
        {
            return seconds * StatusEffectReceiver2D.SpecialTimeMultiplierFor(_status);
        }
        private Rigidbody2D _rb;

        private bool _isPhase2;
        private bool _hasUsedBodyguardSwap;
        private bool _isDashing;

        private float _warhornTimer = 3.0f;
        private float _coinShotTimer = 2.0f;
        private float _backHopTimer;
        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _ai = GetComponent<FactionAI2D>();
            _status = GetComponent<StatusEffectReceiver2D>();
            _rb = GetComponent<Rigidbody2D>();
        }

        private void Update()
        {
            if (!_agent.IsAlive)
            {
                return;
            }

            _warhornTimer -= Time.deltaTime;
            _coinShotTimer -= Time.deltaTime;
            _backHopTimer -= Time.deltaTime;

            CheckPhaseTransition();

            Transform target = FindNearestHostile(9.5f);
            if (target == null)
            {
                return;
            }

            float distToTarget = Vector2.Distance(transform.position, target.position);

            // Bodyguard Swap
            if (!_isPhase2 && !_hasUsedBodyguardSwap &&
                _agent.Health.CurrentHealth <= _agent.Health.MaxHealth * 0.75f &&
                distToTarget <= _swapTriggerDistance)
            {
                if (TryRoyalBodyguardSwap())
                {
                    return;
                }
            }

            // Warhorn Rally - summon Grunts and Slinger and buff nearby Goblins
            if (_warhornTimer <= 0f)
            {
                _warhornTimer = _warhornCooldown;
                ExecuteWarhornRally();
            }

            // Coin-Shot
            if (_coinShotTimer <= 0f && distToTarget <= _coinShotRange + 1.5f)
            {
                _coinShotTimer = ChillTime(_coinShotCooldown);
                StartCoroutine(CoinShotRoutine(target.position));
            }

            // Phase 1
            if (!_isPhase2 && _backHopTimer <= 0f && distToTarget <= _kiteTriggerDistance)
            {
                _backHopTimer = _backHopCooldown;
                Vector2 awayDir = ((Vector2)transform.position - (Vector2)target.position).normalized;
                if (awayDir == Vector2.zero)
                {
                    awayDir = Vector2.up;
                }

                _agent.QueueKnockback(awayDir, _backHopForce);
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.1f, AIBarkType.Alert);
            }
        }

        private void CheckPhaseTransition()
        {
            if (_isPhase2 || _agent.Health == null)
            {
                return;
            }

            if (_agent.Health.CurrentHealth <= _agent.Health.MaxHealth * _phase2HealthRatio)
            {
                _isPhase2 = true;
                AIBarkPopup.Spawn(transform.position + Vector3.up * 1.2f, AIBarkType.Alert);
                NoiseEventBus.EmitNoise(transform.position, 11.0f);

                if (_agent.VisualRenderer != null)
                {
                    _agent.VisualRenderer.color = new Color(1f, 0.65f, 0.65f);
                }

                // Switch to aggressive brawler
                if (_agent.Stats != null)
                {
                    _agent.Stats.IsRangedKiter = false;
                    _agent.Stats.MoveSpeed *= _phase2SpeedMultiplier;
                    _agent.Stats.AttackCooldownSeconds *= _phase2AttackCooldownMultiplier;
                }
            }
        }

        private void ExecuteWarhornRally()
        {
            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.2f, AIBarkType.Alert);
            NoiseEventBus.EmitNoise(transform.position, 12.0f);

            // Summon 2 Grunts + 1 Slinger around room edges
            SpawnReinforcement(_gruntPrefab, _gruntConfig);
            SpawnReinforcement(_gruntPrefab, _gruntConfig);
            SpawnReinforcement(_slingerPrefab, _slingerConfig);

            // Buff all active Goblins within radius (+25% move speed for 5s)
            Collider2D[] allies = Physics2D.OverlapCircleAll(transform.position, _warhornBuffRadius, _goblinMask);
            for (int i = 0; i < allies.Length; i++)
            {
                if (allies[i] == null || allies[i].gameObject == gameObject)
                {
                    continue;
                }

                CombatAgent2D allyAgent = allies[i].GetComponentInParent<CombatAgent2D>();
                if (allyAgent != null && allyAgent.IsAlive)
                {
                    StartCoroutine(ApplySpeedBuffRoutine(allyAgent));
                }
            }
        }

        private IEnumerator ApplySpeedBuffRoutine(CombatAgent2D ally)
        {
            if (ally == null || ally.Stats == null)
            {
                yield break;
            }

            float originalSpeed = ally.Stats.MoveSpeed;
            ally.Stats.MoveSpeed = originalSpeed * _warhornSpeedMultiplier;

            SpriteRenderer sr = ally.VisualRenderer;
            Color prevColor = sr != null ? sr.color : Color.white;
            if (sr != null)
            {
                sr.color = new Color(1f, 0.78f, 0.55f);
            }

            AIBarkPopup.Spawn(ally.transform.position + Vector3.up * 0.85f, AIBarkType.Alert);

            yield return new WaitForSeconds(_warhornBuffDuration);

            if (ally != null && ally.IsAlive && ally.Stats != null)
            {
                ally.Stats.MoveSpeed = originalSpeed;
                if (ally.VisualRenderer != null)
                {
                    ally.VisualRenderer.color = prevColor;
                }
            }
        }

        private void SpawnReinforcement(GameObject prefab, UnitConfig config)
        {
            if (prefab == null)
            {
                return;
            }

            // QA fix (card "Goblins are outside of the dungeon"): the void past the outer wall has no collider,
            // so the wall check alone let reinforcements spawn out there. The spot must also be a walkable floor tile.
            IFloorQuery floor = _ai != null ? _ai.Floor : null;
            Vector2 spawnPos = (Vector2)transform.position;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                if (dir == Vector2.zero)
                {
                    dir = Vector2.right;
                }

                Vector2 candidate = (Vector2)transform.position + dir * _summonSpawnRadius;
                if (floor != null && !floor.IsWalkable(floor.WorldToCell(candidate)))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.35f, _obstacleMask) == null)
                {
                    spawnPos = candidate;
                    break;
                }
            }

            GameObject unit = Instantiate(prefab, spawnPos, Quaternion.identity);
            if (unit.TryGetComponent(out CombatAgent2D combat) && config != null)
            {
                combat.Initialize(config);
            }

            if (unit.TryGetComponent(out FactionAI2D unitAi))
            {
                unitAi.SetFloorQuery(floor);
                unitAi.ConfigureRole(UnitRole.Resident, transform.position, _obstacleMask, null, spawnPos);
            }
        }

        // Telegraph pass (Dec 6): the fan used to fire the instant the cooldown ended. Now the aim is locked first and
        // every coin's lane is shown; the coins fly when the lanes fill. Lanes follow the King, since that's where the
        // coins start from.
        private IEnumerator CoinShotRoutine(Vector3 targetPos)
        {
            Vector2 baseDir = ((Vector2)targetPos - (Vector2)transform.position).normalized;
            if (baseDir == Vector2.zero)
            {
                baseDir = Vector2.down;
            }

            // A coin flies straight until it hits something, at most its range + 1.5 (TelegraphedProjectile2D)
            TelegraphedProjectile2D coinShot = _coinProjectilePrefab != null
                ? _coinProjectilePrefab.GetComponent<TelegraphedProjectile2D>()
                : null;
            float laneWidth = coinShot != null ? Mathf.Max(0.3f, coinShot.CollisionRadius * 2f) : 0.4f;
            float laneLength = _coinShotRange + 1.5f;
            float coinWindup = ChillTime(_coinShotWindupSeconds);

            float startAngle = -_coinSpreadDegrees * 0.5f;
            float stepAngle = _coinCount > 1 ? _coinSpreadDegrees / (_coinCount - 1) : 0f;
            for (int i = 0; i < _coinCount; i++)
            {
                Vector2 laneDir = Quaternion.Euler(0f, 0f, startAngle + stepAngle * i) * baseDir;
                AttackTelegraph2D.Line(transform.position, laneDir, laneLength, laneWidth, coinWindup, transform);
            }

            yield return new WaitForSeconds(coinWindup);

            if (_agent.IsAlive)
            {
                FireCoinShot(baseDir);
            }
        }

        private void FireCoinShot(Vector2 baseDir)
        {
            UnitConfig coinConfig = _agent.Stats != null
                ? Instantiate(_agent.Stats)
                : ScriptableObject.CreateInstance<UnitConfig>();

            coinConfig.AttackDamage = _coinDamage;
            coinConfig.DamageType = DamageType.Physical;
            coinConfig.ProjectileSpeed = _coinSpeed;
            coinConfig.PreferredRange = _coinShotRange;
            coinConfig.AoERadius = 0f;
            coinConfig.KnockbackForce = 1.5f;
            coinConfig.ShowGroundWarningCircle = false;

            float startAngle = -_coinSpreadDegrees * 0.5f;
            float stepAngle = _coinCount > 1 ? _coinSpreadDegrees / (_coinCount - 1) : 0f;

            for (int i = 0; i < _coinCount; i++)
            {
                float angle = startAngle + stepAngle * i;
                Vector2 shotDir = Quaternion.Euler(0f, 0f, angle) * baseDir;
                Vector2 landingPos = (Vector2)transform.position + shotDir * _coinShotRange;

                if (_coinProjectilePrefab != null)
                {
                    GameObject projObj = Instantiate(_coinProjectilePrefab, transform.position, Quaternion.identity);
                    if (projObj.TryGetComponent(out TelegraphedProjectile2D proj))
                    {
                        proj.Initialize(
                            transform.position,
                            landingPos,
                            gameObject,
                            _agent.Faction,
                            coinConfig,
                            _hostileMask,
                            _obstacleMask);
                    }
                }

                // FloorCoinBait pickups
                if (_floorCoinBaitPrefab != null && Physics2D.OverlapCircle(landingPos, 0.25f, _obstacleMask) == null)
                {
                    GameObject baitObj = Instantiate(_floorCoinBaitPrefab, landingPos, Quaternion.identity);
                    if (baitObj.TryGetComponent(out FloorCoinBait2D bait))
                    {
                        bait.Initialize(this, _hostileMask);
                    }
                }
            }

            Destroy(coinConfig);
        }

        
        public void TriggerGreedDashSlash(Vector2 baitPosition)
        {
            if (!_agent.IsAlive || _isDashing)
            {
                return;
            }

            StartCoroutine(GreedDashSlashRoutine(baitPosition));
        }

        private IEnumerator GreedDashSlashRoutine(Vector2 targetPos)
        {
            _isDashing = true;
            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.1f, AIBarkType.Alert);

            Vector2 dir = (targetPos - (Vector2)transform.position).normalized;

            // Telegraph pass (Dec 6): show the slash circle where the dash ends (speed x time, ignoring walls), filling
            // over the pause and the dash, so it lands exactly when the fill does.
            Vector2 dashEnd = (Vector2)transform.position + dir * (_greedDashSpeed * _greedDashDuration);
            float dashWindup = ChillTime(_greedDashWindupSeconds);
            AttackTelegraph2D slashWarning = AttackTelegraph2D.Circle(dashEnd, _greedSlashRadius, dashWindup + _greedDashDuration);

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
            }

            yield return new WaitForSeconds(dashWindup);

            float elapsed = 0f;

            while (elapsed < _greedDashDuration && _agent.IsAlive)
            {
                elapsed += Time.fixedDeltaTime;
                if (_rb != null)
                {
                    _rb.linearVelocity = dir * _greedDashSpeed;
                }
                yield return new WaitForFixedUpdate();
            }

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
            }

            if (slashWarning != null)
            {
                slashWarning.MoveTo(transform.position); // a wall may have stopped the dash short
                slashWarning.Complete();
            }

            // Execute follow-up slash at the end of the dash
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _greedSlashRadius, _hostileMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null)
                {
                    continue;
                }

                Health victim = hits[i].GetComponentInParent<Health>();
                if (victim != null && victim.IsAlive && victim.Faction != _agent.Faction)
                {
                    victim.TakeDamage(new DamageInfo(_greedSlashDamage, DamageType.Physical, gameObject, _agent.Faction, true));
                    if (victim.TryGetComponent(out CombatAgent2D victimAgent))
                    {
                        victimAgent.QueueKnockback(dir, 6.5f);
                    }
                }
            }

            _isDashing = false;
        }

        private bool TryRoyalBodyguardSwap()
        {
            Collider2D[] allies = Physics2D.OverlapCircleAll(transform.position, _swapSearchRadius, _goblinMask);
            Transform farthestAlly = null;
            float bestDist = 3.0f;

            for (int i = 0; i < allies.Length; i++)
            {
                if (allies[i] == null || allies[i].gameObject == gameObject)
                {
                    continue;
                }

                Health allyHealth = allies[i].GetComponentInParent<Health>();
                if (allyHealth != null && allyHealth.IsAlive && allyHealth.CurrentHealth >= allyHealth.MaxHealth * 0.5f)
                {
                    float d = Vector2.Distance(transform.position, allyHealth.transform.position);
                    if (d > bestDist)
                    {
                        bestDist = d;
                        farthestAlly = allyHealth.transform;
                    }
                }
            }

            if (farthestAlly == null)
            {
                return false;
            }

            _hasUsedBodyguardSwap = true;
            Vector3 kingOldPos = transform.position;
            Vector3 allyOldPos = farthestAlly.position;

            if (_smokeVfxPrefab != null)
            {
                Instantiate(_smokeVfxPrefab, kingOldPos, Quaternion.identity);
                Instantiate(_smokeVfxPrefab, allyOldPos, Quaternion.identity);
            }

            transform.position = allyOldPos;
            farthestAlly.position = kingOldPos;
            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.1f, AIBarkType.Alert);
            return true;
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

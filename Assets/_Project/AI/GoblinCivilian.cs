using UnityEngine;
using DebtDungeon.Core;
using System;
using System.Collections.Generic;

namespace DebtDungeon.AI
{
    [RequireComponent(typeof(CombatAgent2D), typeof(Health), typeof(Rigidbody2D))]
    public class GoblinCivilian : MonoBehaviour
    {
        public enum CivilianState
        {
            Wander,
            FleeToBarracks,
            ReportToBarracks
        }

        [Header("Movement")]
        [SerializeField] private float _wanderSpeed = 2.1f;
        [SerializeField] private float _fleeSpeed = 4.2f;
        [SerializeField] private float _musterSpeed = 3.6f;
        [SerializeField] private float _wanderRadius = 4.5f;

        [Header("Perception")]
        [SerializeField] private float _threatDetectRadius = 6.5f;
        [SerializeField] private LayerMask _threatMask;

        private const float WaypointTolerance = 0.35f;
        private const float RepathCooldown = 0.75f;

        private CombatAgent2D _agent;
        private Health _health;
        private Rigidbody2D _rb;
        private IFloorQuery _floor;
        private FactionData _factionData;
        private LayerMask _obstacleMask;

        private Vector3 _homeHutPos;
        private Vector3 _moveTarget;
        private GoblinBarracks _assignedBarracks;
        private CivilianState _state = CivilianState.Wander;
        private float _wanderWaitTimer;
        private float _scanTimer;
        private float _steerFlip = 1f;

        private List<Vector2> _barracksPath;
        private int _barracksWaypointIndex;
        private float _repathTimer;

        public CivilianState State => _state;
        public bool IsAlive => _health != null && _health.IsAlive;
        public bool IsAvailableForMuster => IsAlive && _state == CivilianState.Wander;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _health = GetComponent<Health>();
            _rb = GetComponent<Rigidbody2D>();
            _steerFlip = UnityEngine.Random.value < 0.5f ? 1f : -1f;
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Damaged += HandleDamaged;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Damaged -= HandleDamaged;
            }
        }

        public void ResetForPool()
        {
            _state = CivilianState.Wander;
            _assignedBarracks = null;
            _wanderWaitTimer = 0f;
            _scanTimer = 0f;
            ClearBarracksPath();
        }

        public void Initialize(IFloorQuery floor, FactionData factionData, LayerMask obstacleMask, Vector3 homeHutPos)
        {
            _floor = floor;
            _factionData = factionData;
            _obstacleMask = obstacleMask;
            _homeHutPos = homeHutPos;
            _state = CivilianState.Wander;
            ClearBarracksPath();
            PickNewWanderPoint();
        }

        public void SetBarracks(GoblinBarracks barracks)
        {
            _assignedBarracks = barracks;
        }

        public void OrderReportToBarracks(GoblinBarracks barracks)
        {
            if (!IsAlive || barracks == null || barracks.IsDestroyed)
            {
                return;
            }

            _assignedBarracks = barracks;
            _state = CivilianState.ReportToBarracks;
            ClearBarracksPath();
            AIBarkPopup.Spawn(transform.position + Vector3.up * 0.9f, AIBarkType.Rally);
        }

        private void HandleDamaged(DamageInfo info, int amount)
        {
            if (!IsAlive)
            {
                return;
            }

            TriggerFlee();
        }

        private void TriggerFlee()
        {
            if (_state != CivilianState.FleeToBarracks)
            {
                AIBarkPopup.Spawn(transform.position + Vector3.up * 0.9f, AIBarkType.Flee);
                ClearBarracksPath();
            }

            _state = CivilianState.FleeToBarracks;
        }

        private void Update()
        {
            if (!IsAlive || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            _scanTimer -= Time.deltaTime;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 0.35f;
                CheckForThreats();
            }

            switch (_state)
            {
                case CivilianState.Wander:
                    UpdateWander();
                    break;

                case CivilianState.FleeToBarracks:
                    UpdateMoveToBarracks(_fleeSpeed, recruitOnArrival: true);
                    break;

                case CivilianState.ReportToBarracks:
                    UpdateMoveToBarracks(_musterSpeed, recruitOnArrival: true);
                    break;
            }
        }

        private void CheckForThreats()
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _threatDetectRadius, _threatMask);
            bool threatNearby = false;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null)
                {
                    continue;
                }

                Health other = hits[i].GetComponentInParent<Health>();
                if (other == null || !other.IsAlive || other.Faction == Faction.Goblin)
                {
                    continue;
                }

                bool hostile = other.Faction == Faction.Player
                    || (_factionData != null && _factionData.IsHostile(Faction.Goblin, other.Faction));

                if (hostile)
                {
                    threatNearby = true;
                    break;
                }
            }

            if (threatNearby)
            {
                TriggerFlee();
            }
            else if (_state == CivilianState.FleeToBarracks)
            {
                _state = CivilianState.Wander;
                ClearBarracksPath();
                PickNewWanderPoint();
            }
        }

        private void UpdateWander()
        {
            if (_wanderWaitTimer > 0f)
            {
                _wanderWaitTimer -= Time.deltaTime;
                _rb.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 toTarget = (Vector2)_moveTarget - (Vector2)transform.position;
            if (toTarget.magnitude <= 0.35f)
            {
                _rb.linearVelocity = Vector2.zero;
                _wanderWaitTimer = UnityEngine.Random.Range(1.2f, 3.0f);
                PickNewWanderPoint();
                return;
            }

            MoveTowardSimple(_moveTarget, _wanderSpeed);
        }

        private void UpdateMoveToBarracks(float speed, bool recruitOnArrival)
        {
            if (_assignedBarracks == null || _assignedBarracks.IsDestroyed)
            {
                // No living Barracks left—return to Wander around home
                _state = CivilianState.Wander;
                ClearBarracksPath();
                PickNewWanderPoint();
                return;
            }

            Vector3 barracksPos = _assignedBarracks.transform.position;
            float dist = Vector2.Distance(transform.position, barracksPos);

            if (dist <= _assignedBarracks.RecruitRadius)
            {
                _rb.linearVelocity = Vector2.zero;
                ClearBarracksPath();
                if (recruitOnArrival && _assignedBarracks.NeedsTroops())
                {
                    _assignedBarracks.TryRecruitCivilian(this);
                }
                else
                {
                    _state = CivilianState.Wander;
                    PickNewWanderPoint();
                }

                return;
            }

            MoveTowardBarracksWithPath(barracksPos, speed);
        }

        private void MoveTowardBarracksWithPath(Vector3 barracksPos, float speed)
        {
            _repathTimer -= Time.deltaTime;

            bool needsPath = _barracksPath == null || _barracksWaypointIndex >= _barracksPath.Count;
            if (needsPath && _repathTimer <= 0f)
            {
                _repathTimer = RepathCooldown;
                Func<Vector2Int, bool> walkable = _floor != null ? _floor.IsWalkable : null;
                _barracksPath = Pathfinding2D.FindPath(transform.position, barracksPos, _obstacleMask, walkable);
                _barracksWaypointIndex = 0;
            }

            if (_barracksPath != null && _barracksWaypointIndex < _barracksPath.Count)
            {
                Vector2 nextPoint = _barracksPath[_barracksWaypointIndex];
                if (Vector2.Distance(transform.position, nextPoint) <= WaypointTolerance)
                {
                    _barracksWaypointIndex++;
                    if (_barracksWaypointIndex < _barracksPath.Count)
                    {
                        nextPoint = _barracksPath[_barracksWaypointIndex];
                    }
                }

                MoveTowardSimple(nextPoint, speed);
                return;
            }

            MoveTowardSimple(barracksPos, speed);
        }

        private void ClearBarracksPath()
        {
            _barracksPath?.Clear();
            _barracksWaypointIndex = 0;
            _repathTimer = 0f;
        }

        // Simple wall-feeler steering (no A* pathfinding)
        private void MoveTowardSimple(Vector3 target, float speed)
        {
            Vector2 origin = transform.position;
            Vector2 dir = ((Vector2)target - origin).normalized;

            if (_obstacleMask.value != 0 && Physics2D.CircleCast(origin, 0.28f, dir, 0.9f, _obstacleMask))
            {
                Vector2 leftProbe = Quaternion.Euler(0f, 0f, 45f * _steerFlip) * dir;
                Vector2 rightProbe = Quaternion.Euler(0f, 0f, -45f * _steerFlip) * dir;

                if (!Physics2D.CircleCast(origin, 0.28f, leftProbe, 0.9f, _obstacleMask))
                {
                    dir = leftProbe;
                }
                else if (!Physics2D.CircleCast(origin, 0.28f, rightProbe, 0.9f, _obstacleMask))
                {
                    dir = rightProbe;
                }
                else
                {
                    _steerFlip = -_steerFlip;
                    dir = Quaternion.Euler(0f, 0f, 90f * _steerFlip) * dir;
                }
            }

            _rb.linearVelocity = dir * speed;
            if (Mathf.Abs(dir.x) > 0.05f && TryGetComponent(out SpriteRenderer sr))
            {
                sr.flipX = dir.x < 0f;
            }
        }

        private void PickNewWanderPoint()
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * _wanderRadius;
                Vector3 candidate = _homeHutPos + (Vector3)offset;
                Vector2Int cell = _floor != null ? _floor.WorldToCell(candidate) : Vector2Int.zero;
                if (_floor != null && (!_floor.IsOnFloor(cell) || !_floor.IsWalkable(cell)))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.3f, _obstacleMask) == null)
                {
                    _moveTarget = candidate;
                    return;
                }
            }

            _moveTarget = _homeHutPos;
        }
    }
}

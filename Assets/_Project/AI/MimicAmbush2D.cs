using DebtDungeon.Core;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.AI
{
    /// <summary>
    /// Mimics, enemy unit hidesas a gold chest until the player interacts 
    /// </summary>
    [RequireComponent(typeof(CombatAgent2D), typeof(FactionAI2D), typeof(Health))]
    public class MimicAmbush2D : MonoBehaviour
    {
        private const string InteractActionName = "Player/Interact";

        [Header("Disguise")]
        [SerializeField] private Sprite _closedChestSprite;
        [SerializeField] private float _interactRadius = 1.15f;
       // [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private LayerMask _playerMask;

        [Header("Ambush")]
        [SerializeField] private float _revealDelay = 0.25f;
        [SerializeField] private float _lungeSpeed = 11.5f;
        [SerializeField] private float _lungeDuration = 0.22f;
        [SerializeField] private int _chompDamage = 16;
        [SerializeField] private float _chompRadius = 1.25f;
        [SerializeField] private float _chompKnockback = 6.0f;

        [Header("References")]
        [SerializeField] private Animator _animator;
        [SerializeField] private string _revealTriggerName = "Reveal";
        [SerializeField] private GameObject _worldHealthBarRoot;

        private CombatAgent2D _agent;
        private FactionAI2D _ai;
        private Health _health;
        private Rigidbody2D _rb;
        private InputAction _interactAction;
        private bool _isAwakened;

        public bool IsAwakened => _isAwakened;

        private void Awake()
        {
            _agent = GetComponent<CombatAgent2D>();
            _ai = GetComponent<FactionAI2D>();
            _health = GetComponent<Health>();
            _rb = GetComponent<Rigidbody2D>();

            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>();
            }

            if (InputSystem.actions != null)
            {
                _interactAction = InputSystem.actions.FindAction(InteractActionName);
            }

            SetDisguisedState();
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Damaged += HandleDamagedWhileDisguised;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Damaged -= HandleDamagedWhileDisguised;
            }
        }

        private void SetDisguisedState()
        {
            _isAwakened = false;

            // Freeze physics movement while disguised
            if (_ai != null)
            {
                _ai.enabled = false;
            }

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
                _rb.bodyType = RigidbodyType2D.Kinematic;
            }

            if (_animator != null)
            {
                _animator.enabled = false;
            }

            if (_agent.VisualRenderer != null && _closedChestSprite != null)
            {
                _agent.VisualRenderer.sprite = _closedChestSprite;
            }

            // Art pass (Chris/Claude): the top-down rig draws the mimic, so it shows the closed chest instead.
            if (TryGetComponent(out SpriteRig2D rig) && _closedChestSprite != null)
            {
                rig.Freeze(_closedChestSprite);
            }

            if (_worldHealthBarRoot != null)
            {
                _worldHealthBarRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (_isAwakened || !_agent.IsAlive || GameEvents.CurrentGameState != GameState.Playing)
            {
                return;
            }

            bool interactPressed = _interactAction != null && _interactAction.WasPressedThisFrame();
            if (!interactPressed)
            {
                return;
            }

            // Check if player is within range and presses key
            Collider2D playerCol = Physics2D.OverlapCircle(transform.position, _interactRadius, _playerMask);
            if (playerCol != null)
            {
                TriggerAmbush(playerCol.transform);
            }
        }
        
        public void Interact(Transform interactor)
        {
            if (!_isAwakened && _agent.IsAlive)
            {
                TriggerAmbush(interactor);
            }
        }

        private void HandleDamagedWhileDisguised(DamageInfo info, int damageTaken)
        {
            if (_isAwakened || !_agent.IsAlive)
            {
                return;
            }

            Transform attacker = info.Source != null ? info.Source.transform : null;
            TriggerAmbush(attacker);
        }

        public void TriggerAmbush(Transform target)
        {
            if (_isAwakened)
            {
                return;
            }

            _isAwakened = true;
            StartCoroutine(AmbushSequenceRoutine(target));
        }

        private IEnumerator AmbushSequenceRoutine(Transform target)
        {
            AIBarkPopup.Spawn(transform.position + Vector3.up * 1.05f, AIBarkType.Alert);
            NoiseEventBus.EmitNoise(transform.position, 9.0f);

            if (_worldHealthBarRoot != null)
            {
                _worldHealthBarRoot.SetActive(true);
            }

            if (TryGetComponent(out SpriteRig2D revealRig))
            {
                revealRig.Unfreeze(); // art pass: back to the mimic's own frames
            }

            if (_animator != null)
            {
                _animator.enabled = true;
                if (!string.IsNullOrEmpty(_revealTriggerName))
                {
                    _animator.SetTrigger(_revealTriggerName);
                }
            }

            yield return new WaitForSeconds(_revealDelay);

            if (!_agent.IsAlive)
            {
                yield break;
            }

            // Restore physics
            if (_rb != null)
            {
                _rb.bodyType = RigidbodyType2D.Dynamic;
            }

            // Surprise lunge
            if (target != null && _rb != null)
            {
                Vector2 dir = ((Vector2)target.position - (Vector2)transform.position).normalized;
                if (dir == Vector2.zero)
                {
                    dir = Vector2.down;
                }

                float elapsed = 0f;
                while (elapsed < _lungeDuration && _agent.IsAlive)
                {
                    elapsed += Time.fixedDeltaTime;
                    _rb.linearVelocity = dir * _lungeSpeed;
                    yield return new WaitForFixedUpdate();
                }

                _rb.linearVelocity = Vector2.zero;

                // Surprise chomp hit
                Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, _chompRadius, _playerMask);
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i] == null)
                    {
                        continue;
                    }

                    Health victim = hits[i].GetComponentInParent<Health>();
                    if (victim != null && victim.IsAlive && victim.Faction != _agent.Faction)
                    {
                        victim.TakeDamage(new DamageInfo(_chompDamage, DamageType.Physical, gameObject, _agent.Faction, true));
                        if (victim.TryGetComponent(out CombatAgent2D victimAgent))
                        {
                            victimAgent.QueueKnockback(dir, _chompKnockback);
                        }
                    }
                }
            }

            // Back to FactionAI2D
            if (_ai != null && _agent.IsAlive)
            {
                _ai.enabled = true;
            }
        }
    }
}

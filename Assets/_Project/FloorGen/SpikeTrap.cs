using System;
using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.FloorGen
{
    /// <summary>
    /// A spike trap. Anything stepping on it arms it: the spikes flash red as a warning, then strike everything standing
    /// on the trap, from any faction (traps are Neutral, which Health lets hurt everyone). Lure enemies over it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class SpikeTrap : MonoBehaviour
    {
        private const float BlinkPeriod = 0.15f;

        private enum TrapState
        {
            Ready,
            Armed,
            Cooling
        }

        [SerializeField] private SpriteRenderer _sprite;
        [SerializeField, Min(1)] private int _damage = 30;
        [Tooltip("Warning time between stepping on the trap and the strike: the visible cue.")]
        [SerializeField, Min(0.05f)] private float _armSeconds = 0.6f;
        [SerializeField, Min(0f)] private float _cooldownSeconds = 2f;
        [SerializeField] private Color _readyColor = new Color(0.65f, 0.65f, 0.65f);
        [SerializeField] private Color _warningColor = new Color(1f, 0.25f, 0.2f);
        [SerializeField] private Color _cooldownColor = new Color(0.35f, 0.35f, 0.35f);

        private readonly HashSet<Health> _struck = new HashSet<Health>();
        private BoxCollider2D _area;
        private TrapState _state = TrapState.Ready;
        private float _timer;
        private SpriteRig2D _rig; // art pass (Chris/Claude): animated spikes, if the prefab has the rig

        // Dec 10 (Chris/Claude, sound hookup): announced so Game can play the trap sounds without FloorGen holding
        // any audio. The position is the trap's. Static, so Game listens once instead of finding every trap.
        public static event Action<Vector3> AnyTrapArmed;
        public static event Action<Vector3> AnyTrapStruck;

        // Domain reload is off: forget last Play session's listeners.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            AnyTrapArmed = null;
            AnyTrapStruck = null;
        }

        // Runs when the component is first added in the Editor: makes the collider a trigger for you
        private void Reset()
        {
            GetComponent<BoxCollider2D>().isTrigger = true;
        }

        private void Awake()
        {
            _area = GetComponent<BoxCollider2D>();
            _rig = GetComponent<SpriteRig2D>();
            if (_sprite == null)
            {
                Debug.LogError("SpikeTrap needs its child SpriteRenderer assigned.", this);
                enabled = false;
                return;
            }

            _sprite.color = _readyColor;
        }

        private void Update()
        {
            if (_state == TrapState.Ready)
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_state == TrapState.Armed)
            {
                // Blink between warning and normal so the cue reads even at a glance
                bool warningOn = Mathf.Repeat(_timer, BlinkPeriod) < BlinkPeriod * 0.5f;
                _sprite.color = warningOn ? _warningColor : _readyColor;
                if (_timer <= 0f)
                {
                    Strike();
                }
            }
            else if (_timer <= 0f)
            {
                _state = TrapState.Ready;
                _sprite.color = _readyColor;
                if (_rig != null)
                {
                    _rig.ReturnToIdle(); // art pass: spikes retract
                }
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_state != TrapState.Ready)
            {
                return;
            }

            Health health = other.GetComponentInParent<Health>();
            if (health != null && health.IsAlive)
            {
                _state = TrapState.Armed;
                _timer = _armSeconds;
                AnyTrapArmed?.Invoke(transform.position);
                if (_rig != null)
                {
                    _rig.PlayWindup(_armSeconds); // art pass: spikes rattle up through the warning
                }
            }
        }

        // Hits whoever is on the trap at strike time, so stepping off during the warning dodges it
        private void Strike()
        {
            _state = TrapState.Cooling;
            _timer = _cooldownSeconds;
            _sprite.color = _cooldownColor;
            AnyTrapStruck?.Invoke(transform.position);
            if (_rig != null)
            {
                _rig.PlayAttack(true); // art pass: spikes shoot up and stay up while cooling down
            }

            _struck.Clear();
            Bounds bounds = _area.bounds;
            foreach (Collider2D hit in Physics2D.OverlapBoxAll(bounds.center, bounds.size, 0f))
            {
                Health health = hit.GetComponentInParent<Health>();
                // A unit with several colliders is still hit only once
                if (health == null || !_struck.Add(health))
                {
                    continue;
                }

                health.TakeDamage(new DamageInfo(_damage, DamageType.Physical, gameObject, Faction.Neutral));
            }
        }
    }
}

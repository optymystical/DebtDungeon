using System;
using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.Core
{
    /// <summary>One unit's frames for each state, all drawn facing down. Part of Core v1.15.</summary>
    [Serializable]
    public class SpriteFrameSet
    {
        public Sprite[] Idle;
        public Sprite[] Walk;
        public Sprite[] Windup;
        public Sprite[] Attack;
        public Sprite[] Hurt;
    }

    /// <summary>A frame set used only by one archetype (the player looks different as Martial and as Magic).</summary>
    [Serializable]
    public class ArchetypeFrameSet
    {
        public Archetype Archetype;
        public SpriteFrameSet Frames;
    }

    /// <summary>
    /// Core v1.15. Shows a unit or structure with the top-down art: a frame-by-frame sprite animation on a child
    /// "Visual" renderer, turned to face where the unit moves or aims.
    ///
    /// Why a child: every sprite is drawn facing down, so facing means rotating it. Rotating the unit itself would
    /// also turn its collider, health bar and child objects, so only the Visual child turns.
    ///
    /// The unit's own SpriteRenderer (the "source") stays where it is, because existing code tints and flashes it
    /// (attack telegraph orange, hit flash red, blink hiding the player). It no longer draws: each frame its colour and
    /// on/off state are copied onto the Visual. For structures that don't rotate, source and visual can be the same
    /// renderer and nothing is copied.
    ///
    /// States: Idle and Walk loop (chosen from the Rigidbody2D's speed); Windup plays across the windup time and holds
    /// its last frame; Attack plays once (or holds, e.g. an opened chest); Hurt shows briefly when Health is damaged.
    /// AI, Player and FloorGen call PlayWindup / PlayAttack / ReturnToIdle; facing comes from movement or SetFacing.
    /// </summary>
    [DisallowMultipleComponent]
    public class SpriteRig2D : MonoBehaviour
    {
        private enum RigState { Locomotion, Windup, Attack, Hurt, Frozen, Dead }

        [Header("Renderers")]
        [Tooltip("The renderer other scripts tint and flash. Its colour and enabled state are copied to the Visual.")]
        [SerializeField] private SpriteRenderer _source;
        [Tooltip("The renderer that shows the frames and rotates. May be the same as Source for structures.")]
        [SerializeField] private SpriteRenderer _visual;

        [Header("Frames (all drawn facing down)")]
        [SerializeField] private SpriteFrameSet _frames = new SpriteFrameSet();
        [Tooltip("Player only: a different set per archetype, picked by UseArchetype when the character spawns.")]
        [SerializeField] private ArchetypeFrameSet[] _archetypeFrames;

        [Header("Timing")]
        [SerializeField, Min(0.1f)] private float _idleFps = 3f;
        [SerializeField, Min(0.1f)] private float _walkFps = 9f;
        [SerializeField, Min(0.1f)] private float _attackFps = 14f;
        [SerializeField, Min(0f)] private float _hurtSeconds = 0.14f;
        [Tooltip("Speed (units per second) above which the walk cycle plays.")]
        [SerializeField, Min(0f)] private float _walkThreshold = 0.15f;

        [Header("Facing")]
        [Tooltip("Off for structures and props: they never turn.")]
        [SerializeField] private bool _rotate = true;
        [Tooltip("On for enemies: face the way they move. The player turns this off and calls SetFacing with the aim.")]
        [SerializeField] private bool _faceMovement = true;
        [Tooltip("Degrees per second, so a unit turns smoothly instead of snapping.")]
        [SerializeField, Min(30f)] private float _turnSpeed = 900f;

        private Rigidbody2D _body;
        private Health _health;
        private RigState _state = RigState.Locomotion;
        private float _stateTime;      // seconds since the current state started
        private float _windupSeconds;  // how long the current windup lasts
        private bool _holdAttack;      // stay on the last attack frame until ReturnToIdle
        private float _angle;          // current facing, degrees (0 = facing down)
        private float _targetAngle;
        private Sprite _frozenSprite;  // shown while frozen (the mimic's disguise)

        // Shorthands for the current set, so the state code reads simply.
        private Sprite[] IdleFrames => _frames.Idle;
        private Sprite[] WalkFrames => _frames.Walk;
        private Sprite[] WindupFrames => _frames.Windup;
        private Sprite[] AttackFrames => _frames.Attack;
        private Sprite[] HurtFrames => _frames.Hurt;

        /// <summary>True while a windup or attack is playing (useful to stop turning mid-swing).</summary>
        public bool IsAttacking => _state == RigState.Windup || _state == RigState.Attack;

        /// <summary>The transform of the art you actually see, e.g. for a pulse or pop effect. Null if unassigned.</summary>
        public Transform VisualTransform => _visual != null ? _visual.transform : null;

        // ---------------------------------------------------------------- Fog of war support (Core v1.16)

        private static readonly List<SpriteRig2D> ActiveRigs = new List<SpriteRig2D>();
        private Renderer[] _fogRenderers;
        private int _fogChildCount = -1;

        /// <summary>v1.16: every enabled rig, so Game's fog of war can check them without searching the scene.</summary>
        public static IReadOnlyList<SpriteRig2D> Active => ActiveRigs;

        /// <summary>v1.16: true for units that walk around (they face their movement); false for structures, props and the player.</summary>
        public bool IsMobile => _faceMovement;

        /// <summary>v1.16: true while the fog of war hides this object.</summary>
        public bool HiddenByFog { get; private set; }

        /// <summary>
        /// v1.16: hides or shows every renderer on this object and its children (art, health bar, text) for the fog
        /// of war. Uses forceRenderingOff, so it never fights scripts that turn renderers on and off.
        /// </summary>
        public void SetHiddenByFog(bool hidden)
        {
            if (HiddenByFog == hidden)
            {
                return;
            }

            HiddenByFog = hidden;
            ApplyFogToRenderers(true);
        }

        // Domain reload is off, so clear the list left over from the last Play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveRigs.Clear();
        }

        // Children can appear later (a health bar is made on first damage), so the renderer list is refreshed
        // whenever the child count changes. The source renderer stays off no matter what: the art draws instead.
        private void ApplyFogToRenderers(bool force)
        {
            if (force || _fogRenderers == null || transform.childCount != _fogChildCount)
            {
                _fogRenderers = GetComponentsInChildren<Renderer>(true);
                _fogChildCount = transform.childCount;
            }

            foreach (Renderer fogRenderer in _fogRenderers)
            {
                if (fogRenderer != null && fogRenderer != _source)
                {
                    fogRenderer.forceRenderingOff = HiddenByFog;
                }
            }
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            _health = GetComponent<Health>();

            if (_source == null)
            {
                _source = GetComponent<SpriteRenderer>();
            }

            if (_visual == null)
            {
                _visual = _source;
            }

            // The source keeps its sprite (so its bounds stay right for health bars) but stops drawing it.
            if (_source != null && _visual != _source)
            {
                _source.forceRenderingOff = true;
            }

            ShowFrame(IdleFrames, 0);
        }

        private void OnEnable()
        {
            ActiveRigs.Add(this);
            if (_health != null)
            {
                _health.Damaged += OnDamaged;
                _health.Died += OnDied;
            }
        }

        private void OnDisable()
        {
            ActiveRigs.Remove(this);
            if (_health != null)
            {
                _health.Damaged -= OnDamaged;
                _health.Died -= OnDied;
            }
        }

        /// <summary>Switches to the frame set for an archetype, if this rig has one (the player's Martial or Magic look).</summary>
        public void UseArchetype(Archetype archetype)
        {
            if (_archetypeFrames == null)
            {
                return;
            }

            foreach (ArchetypeFrameSet set in _archetypeFrames)
            {
                if (set != null && set.Archetype == archetype && set.Frames != null)
                {
                    _frames = set.Frames;
                    ShowFrame(IdleFrames, 0);
                    return;
                }
            }
        }

        /// <summary>
        /// Core v1.20 (QA sweep, Dec 16): switches to any frame set, e.g. the player's look for the gear they wear
        /// (Game's PlayerLooks picks it). Ignored if the set is missing or has no idle frames, so a gap in the
        /// data keeps the current look instead of showing nothing.
        /// </summary>
        public void UseFrames(SpriteFrameSet frames)
        {
            if (frames == null || frames.Idle == null || frames.Idle.Length == 0)
            {
                return;
            }

            _frames = frames;
            if (_state == RigState.Locomotion)
            {
                ShowFrame(IdleFrames, 0);
            }
        }

        /// <summary>Face a direction (the player's aim). Ignored for zero vectors and non-rotating rigs.</summary>
        public void SetFacing(Vector2 direction)
        {
            if (direction.sqrMagnitude > 0.0001f)
            {
                // Sprites face down (-Y), so a direction's angle is measured from "down": atan2 + 90 degrees.
                _targetAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 90f;
            }
        }

        /// <summary>Starts the windup frames, spread over the windup time; the last frame holds until PlayAttack.</summary>
        public void PlayWindup(float seconds)
        {
            if (_state == RigState.Dead || _state == RigState.Frozen)
            {
                return;
            }

            _windupSeconds = Mathf.Max(0.05f, seconds);
            Enter(RigState.Windup);
        }

        /// <summary>Plays the release frames once, then goes back to idle/walk (or holds the last frame).</summary>
        public void PlayAttack(bool holdLastFrame = false)
        {
            if (_state == RigState.Dead || _state == RigState.Frozen)
            {
                return;
            }

            _holdAttack = holdLastFrame;
            Enter(RigState.Attack);
        }

        /// <summary>Back to idle/walk, e.g. when a spike trap resets.</summary>
        public void ReturnToIdle()
        {
            if (_state != RigState.Dead && _state != RigState.Frozen)
            {
                Enter(RigState.Locomotion);
            }
        }

        /// <summary>Shows one fixed sprite (the mimic's chest disguise) until Unfreeze.</summary>
        public void Freeze(Sprite sprite)
        {
            Enter(RigState.Frozen);
            _frozenSprite = sprite;
        }

        public void Unfreeze()
        {
            if (_state == RigState.Frozen)
            {
                Enter(RigState.Locomotion);
            }
        }

        private void Enter(RigState state)
        {
            _state = state;
            _stateTime = 0f;
        }

        private void OnDamaged(DamageInfo info, int amount)
        {
            if (_state == RigState.Locomotion && HurtFrames != null && HurtFrames.Length > 0)
            {
                Enter(RigState.Hurt);
            }
        }

        private void OnDied(KillInfo kill)
        {
            Enter(RigState.Dead);
            ShowFrame(HurtFrames != null && HurtFrames.Length > 0 ? HurtFrames : IdleFrames, 0);
        }

        private void LateUpdate()
        {
            CopySourceState();

            if (HiddenByFog)
            {
                ApplyFogToRenderers(false); // catches a health bar created while hidden
            }

            if (_state == RigState.Frozen)
            {
                // Re-applied every frame, so it works even if Freeze ran before this rig's Awake.
                if (_visual != null && _frozenSprite != null)
                {
                    _visual.sprite = _frozenSprite;
                }

                return;
            }

            if (_state == RigState.Dead)
            {
                return;
            }

            _stateTime += Time.deltaTime;
            Vector2 velocity = _body != null ? _body.linearVelocity : Vector2.zero;

            if (_rotate)
            {
                UpdateFacing(velocity);
            }

            switch (_state)
            {
                case RigState.Windup:
                    // Spread the frames over the windup, then hold the last one until the release.
                    int windupCount = Length(WindupFrames);
                    int index = Mathf.Min(windupCount - 1, Mathf.FloorToInt(_stateTime / _windupSeconds * windupCount));
                    ShowFrame(WindupFrames, index);
                    break;

                case RigState.Attack:
                    int attackIndex = Mathf.FloorToInt(_stateTime * _attackFps);
                    if (attackIndex >= Length(AttackFrames) && !_holdAttack)
                    {
                        Enter(RigState.Locomotion);
                        goto case RigState.Locomotion;
                    }

                    ShowFrame(AttackFrames, Mathf.Min(attackIndex, Length(AttackFrames) - 1));
                    break;

                case RigState.Hurt:
                    if (_stateTime >= _hurtSeconds)
                    {
                        Enter(RigState.Locomotion);
                        goto case RigState.Locomotion;
                    }

                    ShowFrame(HurtFrames, 0);
                    break;

                case RigState.Locomotion:
                    bool walking = velocity.magnitude > _walkThreshold && Length(WalkFrames) > 0;
                    Sprite[] frames = walking ? WalkFrames : IdleFrames;
                    float fps = walking ? _walkFps : _idleFps;
                    ShowFrame(frames, Mathf.FloorToInt(Time.time * fps));
                    break;
            }
        }

        private void UpdateFacing(Vector2 velocity)
        {
            // Enemies face where they move, but hold their facing while winding up so the swing points at the target.
            if (_faceMovement && !IsAttacking && velocity.sqrMagnitude > _walkThreshold * _walkThreshold)
            {
                SetFacing(velocity);
            }

            _angle = Mathf.MoveTowardsAngle(_angle, _targetAngle, _turnSpeed * Time.deltaTime);

            // World rotation, not local: some roots already rotate themselves (the player's controller turns
            // toward the mouse or its movement). A local rotation would stack on top of that and point sideways.
            _visual.transform.rotation = Quaternion.Euler(0f, 0f, _angle);
        }

        // Existing scripts tint, flash and hide the source renderer; the visual has to look the same.
        private void CopySourceState()
        {
            if (_source == null || _visual == null || _source == _visual)
            {
                return;
            }

            _visual.color = _source.color;
            _visual.enabled = _source.enabled;
        }

        private void ShowFrame(Sprite[] frames, int index)
        {
            int count = Length(frames);
            if (count == 0 || _visual == null)
            {
                return;
            }

            // Modulo loops the cycle; flipping a negative index keeps it in range.
            int safeIndex = index < 0 ? -index : index;
            _visual.sprite = frames[safeIndex % count];
        }

        private static int Length(Sprite[] frames)
        {
            return frames == null ? 0 : frames.Length;
        }
    }
}

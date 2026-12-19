using UnityEngine;
using UnityEngine.Events;

namespace DebtDungeon.Vfx
{
    /// <summary>
    /// Undead King channel / summon effect.
    /// Parent the prefab to the King at local (0,0,0), then:
    ///   Begin()   - rune circle + soul aura fade in and loop
    ///   Release() - channel completes: summon pulse plays and the channel fades out (raise your undead now)
    ///   Cancel()  - channel interrupted: fades out, no pulse
    /// The ground layer sorts under the King and the aura layer over him.
    /// </summary>
    public class UndeadKingChannelVfx : MonoBehaviour
    {
        [Header("Layers")]
        public SpriteFrameAnimator ground;
        public SpriteFrameAnimator aura;
        public SpriteFrameAnimator pulse;

        [Header("Fading")]
        public float fadeInSeconds = 0.3f;
        public float fadeOutSeconds = 0.25f;
        [Tooltip("Faster fade used when the channel completes, so the pulse takes over.")]
        public float releaseFadeSeconds = 0.12f;
        [Range(0f, 1f), Tooltip("The aura is busy; lower this if it hides the King too much.")]
        public float auraOpacity = 1f;

        [Header("Behaviour")]
        [Tooltip("The art is lit from the top-left and wisps rise up the screen, so keep it upright when the King rotates.")]
        public bool lockRotation = true;
        public bool beginOnEnable;
        public bool destroyWhenDone;

        [Header("Events")]
        public UnityEvent onBegin;
        public UnityEvent onRelease;
        public UnityEvent onCancel;

        enum State { Idle, FadingIn, Active, FadingOut }

        State _state = State.Idle;
        float _alpha;
        float _fadeOutDuration;
        bool _everBegan;
        SpriteRenderer _groundSr;
        SpriteRenderer _auraSr;

        public bool IsChanneling { get { return _state == State.FadingIn || _state == State.Active; } }

        void Awake()
        {
            if (ground != null) _groundSr = ground.GetComponent<SpriteRenderer>();
            if (aura != null) _auraSr = aura.GetComponent<SpriteRenderer>();
            ApplyAlpha(0f);
        }

        void OnEnable()
        {
            if (beginOnEnable) Begin();
        }

        public void Begin()
        {
            if (IsChanneling) return;
            _everBegan = true;
            _state = State.FadingIn;
            if (ground != null && !ground.IsPlaying) ground.Play();
            if (aura != null && !aura.IsPlaying) aura.Play();
            onBegin.Invoke();
        }

        public void Release()
        {
            if (!IsChanneling) return;
            if (pulse != null) pulse.Play();
            onRelease.Invoke();
            StartFadeOut(releaseFadeSeconds);
        }

        public void Cancel()
        {
            if (!IsChanneling) return;
            onCancel.Invoke();
            StartFadeOut(fadeOutSeconds);
        }

        void StartFadeOut(float seconds)
        {
            _state = State.FadingOut;
            _fadeOutDuration = Mathf.Max(0.01f, seconds);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (_state)
            {
                case State.FadingIn:
                    _alpha = Mathf.Min(1f, _alpha + dt / Mathf.Max(0.01f, fadeInSeconds));
                    ApplyAlpha(_alpha);
                    if (_alpha >= 1f) _state = State.Active;
                    break;

                case State.FadingOut:
                    _alpha = Mathf.Max(0f, _alpha - dt / _fadeOutDuration);
                    ApplyAlpha(_alpha);
                    if (_alpha <= 0f)
                    {
                        if (ground != null) ground.Stop();
                        if (aura != null) aura.Stop();
                        _state = State.Idle;
                    }
                    break;

                case State.Idle:
                    if (destroyWhenDone && _everBegan && (pulse == null || !pulse.IsPlaying))
                        Destroy(gameObject);
                    break;
            }
        }

        void LateUpdate()
        {
            if (lockRotation) transform.rotation = Quaternion.identity;
        }

        void ApplyAlpha(float a)
        {
            SetAlpha(_groundSr, a);
            SetAlpha(_auraSr, a * auraOpacity);
        }

        static void SetAlpha(SpriteRenderer sr, float a)
        {
            if (sr == null) return;
            Color c = sr.color;
            c.a = a;
            sr.color = c;
        }
    }
}

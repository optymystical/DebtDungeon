using UnityEngine;
using UnityEngine.Events;

namespace DebtDungeon.Vfx
{
    /// <summary>
    /// Undead King eruption: a warning telegraph on the ground, then the eruption, then a scorch decal.
    /// Instantiate it at the target point (Quaternion.identity). It runs by itself:
    ///   telegraph loops for <see cref="telegraphSeconds"/> -> eruption plays once -> scorch fades -> destroys itself.
    /// Drive it from your boss AI instead by turning off <see cref="autoErupt"/> and calling <see cref="Erupt"/>.
    /// Damage: do it while <see cref="DamageActive"/> is true, or use the onDamageWindow events.
    /// </summary>
    public class UndeadKingEruptionVfx : MonoBehaviour
    {
        [Header("Layers")]
        public SpriteFrameAnimator telegraph;
        public SpriteFrameAnimator blast;
        public SpriteRenderer scorch;
        public Sprite[] scorchVariants;

        [Header("Timing")]
        [Min(0f), Tooltip("How long the warning shows before the eruption (the player's dodge window).")]
        public float telegraphSeconds = 1.2f;
        [Tooltip("Off: wait for Erupt() to be called.")]
        public bool autoErupt = true;
        [Tooltip("Blast frames (0-based, inclusive) in which the fire is dangerous.")]
        public int damageStartFrame = 3;
        public int damageEndFrame = 5;

        [Header("Scorch decal")]
        public int scorchAppearFrame = 1;
        public float scorchHoldSeconds = 3f;
        public float scorchFadeSeconds = 2f;

        [Header("Lifetime")]
        [Tooltip("Disable instead of Destroy, for object pools.")]
        public bool disableInsteadOfDestroy;

        [Header("Events")]
        public UnityEvent onEruptStart;
        public UnityEvent onDamageWindowStart;
        public UnityEvent onDamageWindowEnd;
        public UnityEvent onFinished;

        enum Phase { Telegraph, Erupting, Done }

        Phase _phase;
        float _timer;
        bool _scorchActive;
        float _scorchTimer;
        bool _listening;

        public bool DamageActive { get; private set; }
        public bool IsTelegraphing { get { return _phase == Phase.Telegraph; } }

        void Awake()
        {
            if (blast != null && !_listening)
            {
                blast.onFrame.AddListener(OnBlastFrame);
                blast.onFinished.AddListener(OnBlastFinished);
                _listening = true;
            }
        }

        void OnDestroy()
        {
            if (blast != null && _listening)
            {
                blast.onFrame.RemoveListener(OnBlastFrame);
                blast.onFinished.RemoveListener(OnBlastFinished);
            }
        }

        void OnEnable()
        {
            _phase = Phase.Telegraph;
            _timer = 0f;
            _scorchActive = false;
            _scorchTimer = 0f;
            DamageActive = false;

            if (blast != null) blast.Stop();
            if (telegraph != null) telegraph.Play();

            if (scorch != null)
            {
                if (scorchVariants != null && scorchVariants.Length > 0)
                    scorch.sprite = scorchVariants[Random.Range(0, scorchVariants.Length)];
                scorch.flipX = Random.value < 0.5f;
                scorch.flipY = Random.value < 0.5f;
                SetScorchAlpha(0f);
            }
        }

        /// <summary>Skip the rest of the telegraph and erupt now.</summary>
        public void Erupt()
        {
            if (_phase != Phase.Telegraph) return;
            _phase = Phase.Erupting;
            if (telegraph != null) telegraph.Stop();
            if (blast != null) blast.Play();
            onEruptStart.Invoke();
        }

        /// <summary>Abort before the eruption (for example the King died while winding up).</summary>
        public void Cancel()
        {
            if (_phase != Phase.Telegraph) return;
            if (telegraph != null) telegraph.Stop();
            Finish();
        }

        void Update()
        {
            if (_phase == Phase.Telegraph)
            {
                if (autoErupt)
                {
                    _timer += Time.deltaTime;
                    if (_timer >= telegraphSeconds) Erupt();
                }
                return;
            }

            if (_phase != Phase.Erupting) return;

            if (_scorchActive && scorch != null)
            {
                _scorchTimer += Time.deltaTime;
                float intoFade = _scorchTimer - scorchHoldSeconds;
                float a = intoFade <= 0f ? 1f : 1f - Mathf.Clamp01(intoFade / Mathf.Max(0.01f, scorchFadeSeconds));
                SetScorchAlpha(a);
                if (_scorchTimer >= scorchHoldSeconds + scorchFadeSeconds) _scorchActive = false;
            }

            bool blastDone = blast == null || !blast.IsPlaying;
            bool scorchDone = scorch == null || blast == null || (_scorchTimer > 0f && !_scorchActive);
            if (blastDone && scorchDone) Finish();
        }

        void OnBlastFrame(int frame)
        {
            if (frame == scorchAppearFrame)
            {
                _scorchActive = true;
                _scorchTimer = 0.0001f;
                SetScorchAlpha(1f);
            }
            if (frame == damageStartFrame && !DamageActive)
            {
                DamageActive = true;
                onDamageWindowStart.Invoke();
            }
            if (frame > damageEndFrame && DamageActive) EndDamageWindow();
        }

        void OnBlastFinished()
        {
            if (DamageActive) EndDamageWindow();
        }

        void EndDamageWindow()
        {
            DamageActive = false;
            onDamageWindowEnd.Invoke();
        }

        void Finish()
        {
            if (_phase == Phase.Done) return;
            _phase = Phase.Done;
            if (DamageActive) EndDamageWindow();
            onFinished.Invoke();
            if (disableInsteadOfDestroy) gameObject.SetActive(false);
            else Destroy(gameObject);
        }

        void SetScorchAlpha(float a)
        {
            if (scorch == null) return;
            Color c = scorch.color;
            c.a = a;
            scorch.color = c;
        }
    }
}

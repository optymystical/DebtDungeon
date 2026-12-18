using UnityEngine;
using UnityEngine.Events;

namespace DebtDungeon.Vfx
{
    /// <summary>
    /// One-shot Bloater death explosion.
    /// Plays the burst frames once, shows a random ground splat that fades out, fires
    /// <see cref="onPeak"/> when the gas cloud is at full size, then destroys (or disables) itself.
    /// Build the prefab with the menu:  Debt Dungeon > Build Bloater Explosion Prefab.
    /// Spawn it with Quaternion.identity: the art is lit from the top-left, so do not rotate it.
    /// </summary>
    public class BloaterExplosionVfx : MonoBehaviour
    {
        [Header("Burst (animated)")]
        public SpriteRenderer burst;
        public Sprite[] burstFrames;
        [Min(1f)] public float framesPerSecond = 12f;
        [Tooltip("0-based frame where the cloud is at full size. Apply area damage / poison from this event.")]
        public int peakFrame = 4;
        public UnityEvent onPeak;

        [Header("Ground splat")]
        public SpriteRenderer splat;
        public Sprite[] splatVariants;
        [Tooltip("Burst frame at which the splat appears.")]
        public int splatAppearFrame = 3;
        public float splatHoldSeconds = 2.5f;
        public float splatFadeSeconds = 1.5f;

        [Header("Audio (optional)")]
        public AudioSource audioSource;
        public AudioClip[] clips;
        public Vector2 pitchRange = new Vector2(0.92f, 1.08f);

        [Header("Lifetime")]
        [Tooltip("Disable instead of Destroy, for object pools.")]
        public bool disableInsteadOfDestroy;

        float _time;
        int _frame;
        bool _peaked;

        void OnEnable()
        {
            _time = 0f;
            _frame = -1;
            _peaked = false;

            if (burst != null)
            {
                burst.enabled = true;
                if (burstFrames != null && burstFrames.Length > 0) burst.sprite = burstFrames[0];
            }

            if (splat != null)
            {
                if (splatVariants != null && splatVariants.Length > 0)
                    splat.sprite = splatVariants[Random.Range(0, splatVariants.Length)];
                // Flipping keeps the pixels crisp and gives each splat a different silhouette.
                splat.flipX = Random.value < 0.5f;
                splat.flipY = Random.value < 0.5f;
                SetSplatAlpha(0f);
            }

            if (audioSource != null && clips != null && clips.Length > 0)
            {
                audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
                audioSource.PlayOneShot(clips[Random.Range(0, clips.Length)]);
            }
        }

        void Update()
        {
            _time += Time.deltaTime;

            float frameDuration = 1f / Mathf.Max(1f, framesPerSecond);
            int count = burstFrames != null ? burstFrames.Length : 0;
            int frame = Mathf.Min(Mathf.FloorToInt(_time / frameDuration), count);

            if (frame != _frame)
            {
                _frame = frame;
                if (burst != null)
                {
                    if (frame < count) burst.sprite = burstFrames[frame];
                    else burst.enabled = false;
                }
                if (!_peaked && frame >= peakFrame)
                {
                    _peaked = true;
                    onPeak?.Invoke();
                }
            }

            float splatStart = splatAppearFrame * frameDuration;
            float splatEnd = splatStart + splatHoldSeconds + splatFadeSeconds;
            if (splat != null)
            {
                float alpha = 0f;
                if (_time >= splatStart)
                {
                    float intoFade = _time - splatStart - splatHoldSeconds;
                    alpha = intoFade <= 0f ? 1f : 1f - Mathf.Clamp01(intoFade / Mathf.Max(0.01f, splatFadeSeconds));
                }
                SetSplatAlpha(alpha);
            }

            float total = Mathf.Max(count * frameDuration, splat != null ? splatEnd : 0f);
            if (_time >= total) Finish();
        }

        void SetSplatAlpha(float a)
        {
            Color c = splat.color;
            c.a = a;
            splat.color = c;
        }

        void Finish()
        {
            if (disableInsteadOfDestroy) gameObject.SetActive(false);
            else Destroy(gameObject);
        }
    }
}

using UnityEngine;
using UnityEngine.Events;

namespace DebtDungeon.Vfx
{
    [System.Serializable]
    public class IntUnityEvent : UnityEvent<int> { }

    /// <summary>
    /// Minimal flip-book player for pixel-art VFX. Plays <see cref="frames"/> on the SpriteRenderer
    /// next to it, once or looping, and tells you about every frame and when it ends.
    /// Used by the Undead King channel, eruption and raise-burst prefabs.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpriteFrameAnimator : MonoBehaviour
    {
        public enum FinishAction { Hide, Disable, Destroy }

        public Sprite[] frames;
        [Min(1f)] public float framesPerSecond = 12f;
        public bool loop;
        [Tooltip("Start playing as soon as the object is enabled. Turn off when a parent script starts it.")]
        public bool playOnEnable = true;
        [Tooltip("What happens after the last frame of a non-looping animation.")]
        public FinishAction whenFinished = FinishAction.Hide;
        public bool randomFlipX;

        public IntUnityEvent onFrame;
        public UnityEvent onFinished;

        public bool IsPlaying { get; private set; }
        public int Frame { get; private set; } = -1;

        SpriteRenderer _sr;
        float _time;

        SpriteRenderer Sr
        {
            get
            {
                if (_sr == null) _sr = GetComponent<SpriteRenderer>();
                return _sr;
            }
        }

        void OnEnable()
        {
            if (playOnEnable) Play();
            else if (!IsPlaying) Sr.enabled = false;
        }

        public void Play()
        {
            _time = 0f;
            Frame = -1;
            IsPlaying = true;
            if (randomFlipX) Sr.flipX = Random.value < 0.5f;
            Sr.enabled = true;
            if (frames == null || frames.Length == 0)
            {
                Finish();
                return;
            }
            SetFrame(0);
        }

        public void Stop(bool hide = true)
        {
            IsPlaying = false;
            if (hide) Sr.enabled = false;
        }

        void Update()
        {
            if (!IsPlaying) return;

            _time += Time.deltaTime;
            int count = frames.Length;
            int index = Mathf.FloorToInt(_time * framesPerSecond);

            if (loop) index %= count;
            else if (index >= count)
            {
                Finish();
                return;
            }
            SetFrame(index);
        }

        void SetFrame(int index)
        {
            if (index == Frame) return;
            Frame = index;
            Sr.sprite = frames[index];
            if (onFrame != null) onFrame.Invoke(index);
        }

        void Finish()
        {
            IsPlaying = false;
            if (onFinished != null) onFinished.Invoke();
            switch (whenFinished)
            {
                case FinishAction.Hide: Sr.enabled = false; break;
                case FinishAction.Disable: gameObject.SetActive(false); break;
                case FinishAction.Destroy: Destroy(gameObject); break;
            }
        }
    }
}

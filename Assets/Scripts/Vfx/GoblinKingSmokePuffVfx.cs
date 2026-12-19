using UnityEngine;
using UnityEngine.Events;

namespace DebtDungeon.Vfx
{
    /// <summary>
    /// Goblin King smoke puff. One-shot: billows out, thins and dissolves, then destroys itself.
    /// <see cref="onCovered"/> fires on the frame where the smoke fully hides the King, so you can
    /// hide / show / move him there for a vanish, appear or teleport trick.
    /// Spawn with Quaternion.identity (the art is lit from the top-left, so do not rotate it).
    /// </summary>
    [DefaultExecutionOrder(-10)]
    [RequireComponent(typeof(SpriteFrameAnimator))]
    public class GoblinKingSmokePuffVfx : MonoBehaviour
    {
        [Tooltip("0-based frame at which the smoke fully covers the King (big puff: 3, small puff: 2).")]
        public int coverFrame = 3;
        public UnityEvent onCovered;
        public UnityEvent onFinished;

        SpriteFrameAnimator _anim;
        bool _covered;

        /// <summary>Instantiate a puff at a world position.</summary>
        public static GoblinKingSmokePuffVfx Spawn(GoblinKingSmokePuffVfx prefab, Vector3 position)
        {
            return Instantiate(prefab, position, Quaternion.identity);
        }

        void Awake()
        {
            _anim = GetComponent<SpriteFrameAnimator>();
            _anim.onFrame.AddListener(OnFrame);
            _anim.onFinished.AddListener(OnAnimFinished);
        }

        void OnDestroy()
        {
            if (_anim == null) return;
            _anim.onFrame.RemoveListener(OnFrame);
            _anim.onFinished.RemoveListener(OnAnimFinished);
        }

        void OnEnable()
        {
            _covered = false;
        }

        void OnFrame(int frame)
        {
            if (_covered || frame < coverFrame) return;
            _covered = true;
            onCovered.Invoke();
        }

        void OnAnimFinished()
        {
            onFinished.Invoke();
        }
    }
}

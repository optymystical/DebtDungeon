using DebtDungeon.Core;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// A tutorial sign in the starting room. Its text fades in while the player stands near it and fades out when
    /// they walk away, so the room stays readable instead of covered in text.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class TutorialSign : MonoBehaviour
    {
        [SerializeField] private TextMeshPro _text;
        [Tooltip("Seconds to fade fully in or out.")]
        [SerializeField, Min(0.01f)] private float _fadeSeconds = 0.25f;

        private float _targetAlpha;

        /// <summary>Sets the message. SignPlacer calls it right after placing the sign.</summary>
        public void Initialize(string message)
        {
            _text.text = message;
        }

        // Runs when the component is first added in the Editor: makes the collider a trigger for you
        private void Reset()
        {
            GetComponent<Collider2D>().isTrigger = true;
        }

        private void Awake()
        {
            if (_text == null)
            {
                Debug.LogError("TutorialSign needs its TextMeshPro child assigned.", this);
                enabled = false;
                return;
            }

            _text.alpha = 0f;
        }

        // Unscaled time, so the text still finishes fading if the game is paused mid-fade
        private void Update()
        {
            _text.alpha = Mathf.MoveTowards(_text.alpha, _targetAlpha, Time.unscaledDeltaTime / _fadeSeconds);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (IsPlayer(other))
            {
                _targetAlpha = 1f;
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (IsPlayer(other))
            {
                _targetAlpha = 0f;
            }
        }

        private static bool IsPlayer(Collider2D other)
        {
            Health health = other.GetComponentInParent<Health>();
            return health != null && health.Faction == Faction.Player;
        }
    }
}

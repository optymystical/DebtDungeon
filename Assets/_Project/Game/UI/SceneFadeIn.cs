using System.Collections;
using DebtDungeon.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Opens the Main scene on black and fades in once the floor is ready, so the player never sees the floor being
    /// placed or the camera jumping onto them. Waits for GameEvents.FloorGenerated (FloorIntegration snaps the camera
    /// then), plus a few frames for Cinemachine to settle. If no floor ever arrives (a test scene), it fades in anyway
    /// after _maxWait, so the screen can't stay black. FloorIntegration adds it to the GameManager at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public class SceneFadeIn : MonoBehaviour
    {
        [Tooltip("Seconds the fade from black takes.")]
        [SerializeField] private float _fadeDuration = 0.6f;

        [Tooltip("Longest wait for the floor before fading in anyway.")]
        [SerializeField] private float _maxWait = 2f;

        // Above every other canvas (the end screen is 110), so nothing shows through before the fade.
        private const int SortingOrder = 200;

        // Frames to wait after the floor is ready: Cinemachine moves the camera in LateUpdate, so one frame is enough,
        // but a second one covers the frame the floor's tiles first draw in.
        private const int SettleFrames = 2;

        private CanvasGroup _group;
        private bool _floorReady;

        private void Awake()
        {
            Canvas canvas = UIKit.CreateCanvas(transform, "Fade Canvas", SortingOrder);
            _group = canvas.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 1f;
            _group.blocksRaycasts = false; // never eats clicks, even while black

            RectTransform black = UIKit.CreatePanel(canvas.transform, "Black", Color.black);
            UIKit.Stretch(black);
            black.GetComponent<Image>().raycastTarget = false;
        }

        private void OnEnable()
        {
            GameEvents.FloorGenerated += OnFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
        }

        private void Start()
        {
            StartCoroutine(FadeIn());
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            _floorReady = true;
        }

        // A coroutine runs a little each frame: "yield return null" means "continue next frame".
        // Unscaled time, so a paused game (time scale 0) still finishes the fade.
        private IEnumerator FadeIn()
        {
            float waited = 0f;
            while (!_floorReady && waited < _maxWait)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            for (int i = 0; i < SettleFrames; i++)
            {
                yield return null;
            }

            float elapsed = 0f;
            while (elapsed < _fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                _group.alpha = 1f - Mathf.Clamp01(elapsed / _fadeDuration);
                yield return null;
            }

            // Done for this scene: remove the canvas so it costs nothing for the rest of the run.
            Destroy(_group.gameObject);
            enabled = false;
        }
    }
}

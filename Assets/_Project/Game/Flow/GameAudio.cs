using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// One per scene, on the GameManager's object: loops this scene's music track at the music volume and
    /// hands the menu sounds to UISounds and the pickup sounds to GameplaySounds. MainMenu gets the menu track;
    /// Main gets the dungeon track. Every GoldCollected plays the gold sound.
    /// Moving between menus inside one scene (title, options, creator) never restarts the music,
    /// because they're all screens in the same scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameAudio : MonoBehaviour
    {
        [Tooltip("Loops while this scene is open. Leave empty for silence.")]
        [SerializeField] private AudioClip _music;

        [Tooltip("Plays when the selection moves to another button.")]
        [SerializeField] private AudioClip _uiMove;

        [Tooltip("Plays when a button is pressed.")]
        [SerializeField] private AudioClip _uiClick;

        [Tooltip("Plays whenever gold is picked up: drops, bait coins and chests.")]
        [SerializeField] private AudioClip _goldPickup;

        [Tooltip("Plays when a chest's lid opens (the gold sound follows from the gold inside).")]
        [SerializeField] private AudioClip _chestOpen;

        [Tooltip("Plays with the level-up banner (Main only). Audio/SFX/sfx_ui_levelup_placeholder.wav.")]
        [SerializeField] private AudioClip _levelUp;

        private AudioSource _musicSource;

        private void Awake()
        {
            UISounds.SetClips(_uiMove, _uiClick);
            GameplaySounds.SetClips(_goldPickup, _chestOpen);
            GameplaySounds.SetLevelUpClip(_levelUp);

            if (_music == null)
            {
                return;
            }

            _musicSource = gameObject.AddComponent<AudioSource>();
            _musicSource.clip = _music;
            _musicSource.loop = true;
            _musicSource.playOnAwake = false;
            ApplyVolume();
            _musicSource.Play();
        }

        private void OnEnable()
        {
            GameSettings.VolumeChanged += ApplyVolume;
            GameEvents.GoldCollected += OnGoldCollected;
        }

        private void OnDisable()
        {
            GameSettings.VolumeChanged -= ApplyVolume;
            GameEvents.GoldCollected -= OnGoldCollected;
        }

        private void OnGoldCollected(int amount)
        {
            GameplaySounds.PlayGold();
        }

        private void ApplyVolume()
        {
            if (_musicSource != null)
            {
                // AudioSource.volume is linear: 0.5 really is half the signal, which is what the card asks for.
                // (An Audio Mixer works in decibels instead, where "half the slider" isn't half the volume.)
                _musicSource.volume = GameSettings.MusicVolume;
            }
        }
    }
}

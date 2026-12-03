using System;
using UnityEngine;

namespace DebtDungeon.Core
{
    /// <summary>
    /// The sound-effect volume, in Core so every module can use it (Player, AI, FloorGen traps).
    /// Game's GameSettings owns the saved option and pushes it here; modules only read it.
    /// Master volume needs nothing from anyone: it's AudioListener.volume, which scales every sound.
    /// </summary>
    public static class SoundSettings
    {
        /// <summary>0 to 1. Multiply any sound effect by this (PlaySfx does it for you).</summary>
        public static float SfxVolume { get; private set; } = 1f;

        /// <summary>Raised when the SFX volume changes. Only needed for looping sounds; one-shots read SfxVolume when they play.</summary>
        public static event Action SfxVolumeChanged;

        // Domain reload is off, so clear the event and the value each time Play starts.
        // SubsystemRegistration runs before GameSettings loads the saved option (BeforeSceneLoad).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SfxVolume = 1f;
            SfxVolumeChanged = null;
        }

        /// <summary>Called by Game's GameSettings when the option loads or the slider moves. Modules shouldn't call it.</summary>
        public static void SetSfxVolume(float volume)
        {
            SfxVolume = Mathf.Clamp01(volume);
            SfxVolumeChanged?.Invoke();
        }

        /// <summary>
        /// Plays a sound effect on this source at the SFX volume. PlayOneShot lets sounds overlap
        /// (two quick hits both play) instead of the second cutting off the first.
        /// </summary>
        public static void PlaySfx(AudioSource source, AudioClip clip)
        {
            PlaySfx(source, clip, 1f);
        }

        /// <summary>Same, with a per-sound loudness (0 to 1) on top, e.g. 0.5 for a quieter footstep.</summary>
        public static void PlaySfx(AudioSource source, AudioClip clip, float volumeScale)
        {
            if (source == null || clip == null)
            {
                return;
            }

            source.PlayOneShot(clip, volumeScale * SfxVolume);
        }
    }
}

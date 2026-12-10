using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Plays world pickup sounds (gold, chests) and the level-up chime at the SFX volume, from one shared AudioSource.
    /// Same pattern as UISounds: GameAudio hands over the clips, anything in Game calls Play.
    /// Gold doesn't need a caller: GameAudio plays it whenever GameEvents.GoldCollected fires,
    /// so drops, bait coins and chests all sound the same without touching AI's code.
    /// </summary>
    public static class GameplaySounds
    {
        private static AudioClip _goldClip;
        private static AudioClip _chestOpenClip;
        private static AudioClip _levelUpClip;
        private static AudioSource _source;

        // Domain reload is off, so forget the last Play session's clips and (destroyed) source.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _goldClip = null;
            _chestOpenClip = null;
            _levelUpClip = null;
            _source = null;
        }

        /// <summary>Called by GameAudio. A null clip keeps the one already set.</summary>
        public static void SetClips(AudioClip goldClip, AudioClip chestOpenClip)
        {
            if (goldClip != null)
            {
                _goldClip = goldClip;
            }

            if (chestOpenClip != null)
            {
                _chestOpenClip = chestOpenClip;
            }
        }

        /// <summary>Called by GameAudio (Dec 9). A null clip keeps the one already set.</summary>
        public static void SetLevelUpClip(AudioClip levelUpClip)
        {
            if (levelUpClip != null)
            {
                _levelUpClip = levelUpClip;
            }
        }

        /// <summary>The player levelled up (LevelUpFeedback calls this with its banner).</summary>
        public static void PlayLevelUp()
        {
            Play(_levelUpClip);
        }

        /// <summary>Gold was picked up (from GameEvents.GoldCollected).</summary>
        public static void PlayGold()
        {
            Play(_goldClip);
        }

        /// <summary>A chest's lid opened.</summary>
        public static void PlayChestOpen()
        {
            Play(_chestOpenClip);
        }

        private static void Play(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }

            // Unity's == null is also true for a destroyed object, e.g. after the scene unloaded.
            if (_source == null)
            {
                GameObject soundObject = new GameObject("Gameplay Sounds");
                _source = soundObject.AddComponent<AudioSource>();
                _source.playOnAwake = false;
            }

            // PlayOneShot lets several pickups in a row overlap instead of cutting each other off.
            _source.PlayOneShot(clip, GameSettings.SfxVolume);
        }
    }
}

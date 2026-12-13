using System;
using UnityEngine;

namespace DebtDungeon.AI
{
    /// <summary>Moments in the AI that have their own sound. Game's WorldSounds plays them.</summary>
    public enum AISoundCue
    {
        /// <summary>A necromancer, the Undead King or his channelers raised undead.</summary>
        UndeadRaised = 0,

        /// <summary>The Spider Queen (or a broodguard) summoned spiderlings, or the queen burst out of her pit.</summary>
        SpiderSummon = 1,

        /// <summary>A spiderling hatched from a pit or a brood sac.</summary>
        SpiderHatch = 2,
    }

    /// <summary>
    /// Dec 13 (Chris/Claude): lets AI announce sound moments without knowing about audio, the same way FloorGen's
    /// SpikeTrap does (AnyTrapArmed). Game listens and plays the sound; AI never references Game.
    /// </summary>
    public static class AISoundCues
    {
        public static event Action<AISoundCue, Vector3> Played;

        public static void Raise(AISoundCue cue, Vector3 position)
        {
            Played?.Invoke(cue, position);
        }

        // Domain reload is off in this project, so clear old listeners when play starts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Played = null;
        }
    }
}

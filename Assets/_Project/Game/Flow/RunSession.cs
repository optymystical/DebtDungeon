using System;
using DebtDungeon.Progression;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Carries the creator's choices from the MainMenu scene into the Main scene. It holds the blueprint, not a
    /// character: the Main scene builds a fresh level-1 character from it every time it loads, so Retry is just
    /// "load Main again". Static so it survives scene loads without a DontDestroyOnLoad object, the same way
    /// GameEvents does. Gregory's run seed can live here too once his card lands.
    /// </summary>
    public static class RunSession
    {
        /// <summary>The creator's choices for this run, or null before the first Confirm.</summary>
        public static CharacterBlueprint Blueprint { get; private set; }

        /// <summary>True once the creator has confirmed a character.</summary>
        public static bool HasBlueprint => Blueprint != null;

        // Adding per Chris' approval - GR

        /// <summary>The floor seed for the current run. 0 until a seed is rolled or set.</summary>
        public static int Seed { get; private set; }

        /// <summary>Rolls a fresh floor seed for a new run and returns it.</summary>
        public static int RollNewSeed()
        {
            Seed = UnityEngine.Random.Range(0, int.MaxValue);
            return Seed;
        }

        /// <summary>Uses a specific floor seed, e.g. to rebuild a bug floor from the seed in its log.</summary>
        public static void SetSeed(int seed)
        {
            Seed = seed;
        }

        /// <summary>Floors in one run. Escaping the last one completes the run.</summary>
        public const int FloorsPerRun = 3;

        // Mixes the run seed with the depth so every floor differs but the whole run replays from one seed
        private const int FloorSeedMultiplier = 7919;

        /// <summary>Which floor of the run the player is on, from 1 to FloorsPerRun.</summary>
        public static int Depth { get; private set; } = 1;

        /// <summary>True on the run's last floor, where the exit completes the run.</summary>
        public static bool IsFinalFloor => Depth >= FloorsPerRun;

        /// <summary>The seed for the current floor, made from the run seed and the depth.</summary>
        public static int FloorSeed => unchecked(Seed * FloorSeedMultiplier + Depth);

        /// <summary>Starts the run on this floor (1 normally; deeper for testing), kept inside 1..FloorsPerRun.</summary>
        public static void StartAtDepth(int depth)
        {
            Depth = Mathf.Clamp(depth, 1, FloorsPerRun);
        }

        /// <summary>Moves to the next floor. Returns false if the run is already on its last floor.</summary>
        public static bool AdvanceDepth()
        {
            if (IsFinalFloor)
            {
                return false;
            }

            Depth++;
            return true;
        }

        /// <summary>Stores the creator's choices. Called by the creator screen just before GameManager.StartRun.</summary>
        public static void SetBlueprint(CharacterBlueprint blueprint)
        {
            if (blueprint == null)
            {
                throw new ArgumentNullException(nameof(blueprint));
            }

            Blueprint = blueprint;
        }

        /// <summary>
        /// Builds a fresh level-1 character for a run (first try or Retry). Returns null if nothing was confirmed,
        /// e.g. the Main scene was opened directly; the bootstrap then falls back to a default preset.
        /// </summary>
        public static CharacterData CreateCharacterForRun()
        {
            return HasBlueprint ? Blueprint.Build() : null;
        }

        /// <summary>Forgets the blueprint.</summary>
        public static void Clear()
        {
            Blueprint = null;
        }

        /// <summary>Forgets the last session's blueprint when Play mode starts (static data outlives scenes).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Blueprint = null;
            Seed = 0; // Added - GR
            Depth = 1;
        }
    }
}

using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Dec 10 (Chris/Claude): every piece of music the dungeon uses, plus the knobs for how MusicDirector blends
    /// them. One asset, Data/Audio/MusicLibrary.asset, referenced from GameAudio in the Main scene.
    ///
    /// All tracks share one tempo and key (90 BPM, 4/4, D minor), so any layer can sit on top of any exploration
    /// track and they stay in time with each other.
    /// </summary>
    [CreateAssetMenu(fileName = "MusicLibrary", menuName = "Debt Dungeon/Audio/Music Library")]
    public class MusicLibrary : ScriptableObject
    {
        [Header("Tempo (every track below is written at this tempo)")]
        [SerializeField, Min(30f)] private float _bpm = 90f;
        [SerializeField, Min(1)] private int _beatsPerBar = 4;

        [Header("Exploration: full pieces, played one after another")]
        [Tooltip("Played in a shuffled rotation. Each one plays through once, then there's a quiet gap.")]
        [SerializeField] private AudioClip[] _explorationTracks = new AudioClip[0];
        [Tooltip("Seconds of ambience-only quiet between two exploration tracks (random in this range).")]
        [SerializeField] private Vector2 _gapSeconds = new Vector2(12f, 30f);

        [Header("Faction layers: loops that fade in over the exploration track")]
        [SerializeField] private AudioClip _goblinLayer;
        [SerializeField] private AudioClip _spiderLayer;
        [SerializeField] private AudioClip _undeadLayer;
        [Tooltip("Seconds for a faction layer to fade fully in or out.")]
        [SerializeField, Min(0.1f)] private float _layerFadeSeconds = 3f;
        [Tooltip("Exploration volume while a faction layer is up (1 = no change). Makes room for the layer.")]
        [SerializeField, Range(0f, 1f)] private float _exploreDuck = 0.55f;

        [Header("Combat")]
        [Tooltip("Loops under everything from the start (silent) so it is always in time; fades up in combat.")]
        [SerializeField] private AudioClip _combatLoop;
        [Tooltip("Seconds for combat music to come in. Short, so a fight feels immediate.")]
        [SerializeField, Min(0.05f)] private float _combatFadeInSeconds = 0.75f;
        [Tooltip("Seconds for combat music to fade back out once the fight is over.")]
        [SerializeField, Min(0.1f)] private float _combatFadeOutSeconds = 3f;
        [Tooltip("Extra seconds combat music holds after the player stops counting as in combat (which itself lasts 5 s after the last hit).")]
        [SerializeField, Min(0f)] private float _combatHoldSeconds = 2f;
        [Tooltip("Once combat music starts it plays at least this long, so short scuffles don't flap it on and off.")]
        [SerializeField, Min(0f)] private float _combatMinimumSeconds = 8f;

        [Header("Ambience (wind, drips): its own volume slider")]
        [SerializeField] private AudioClip _ambienceLoop;
        [Tooltip("Ambience level before the Ambience volume slider.")]
        [SerializeField, Range(0f, 1f)] private float _ambienceLevel = 1f;

        public float Bpm => _bpm;
        public int BeatsPerBar => _beatsPerBar;
        /// <summary>Seconds in one bar: 2.667 s at 90 BPM in 4/4.</summary>
        public double BarSeconds => _beatsPerBar * 60.0 / _bpm;

        public AudioClip[] ExplorationTracks => _explorationTracks;
        public Vector2 GapSeconds => _gapSeconds;
        public AudioClip GoblinLayer => _goblinLayer;
        public AudioClip SpiderLayer => _spiderLayer;
        public AudioClip UndeadLayer => _undeadLayer;
        public float LayerFadeSeconds => _layerFadeSeconds;
        public float ExploreDuck => _exploreDuck;
        public AudioClip CombatLoop => _combatLoop;
        public float CombatFadeInSeconds => _combatFadeInSeconds;
        public float CombatFadeOutSeconds => _combatFadeOutSeconds;
        public float CombatHoldSeconds => _combatHoldSeconds;
        public float CombatMinimumSeconds => _combatMinimumSeconds;
        public AudioClip AmbienceLoop => _ambienceLoop;
        public float AmbienceLevel => _ambienceLevel;
    }
}

using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Dec 10 (Chris/Claude): adaptive music for the dungeon. GameAudio adds it in Main when a MusicLibrary is set.
    ///
    /// Three ideas, all from how games usually do this:
    /// 1. One bar clock. Every track is 90 BPM, so the director picks one start time (dspTime, the audio
    ///    hardware's clock) and lines everything up to whole bars from it. PlayScheduled starts a clip exactly
    ///    on a bar, which a normal Play() in Update can't do (frames don't land on bars).
    /// 2. Vertical layering for territory. The goblin, spider and undead layers (and the combat loop) all start
    ///    at the first bar and loop forever at volume 0. Entering a faction's territory only turns its volume
    ///    up, so the layer is always in time with the exploration track underneath. Nothing restarts.
    /// 3. Horizontal sequencing for exploration: one full piece plays, then a quiet gap (ambience only), then the
    ///    next piece starts on a bar. Two AudioSources take turns so the next one can be scheduled early.
    ///
    /// Territory rule (from Chris): a faction's layer comes in when the player steps into that faction's Major
    /// territory, stays while they're anywhere in its Major or Minor territory, and fades out once they leave
    /// its Minor territory. That gap between "in" and "out" (hysteresis) stops it flickering at a border.
    ///
    /// Combat: while the player counts as in combat (ICombatState: hit or chased in the last 5 s), the combat
    /// loop fades up and the exploration music and layers fade down underneath (they keep playing silently).
    /// </summary>
    [DisallowMultipleComponent]
    public class MusicDirector : MonoBehaviour
    {
        // How often the player's position is checked against the territory map. Walking speed makes 4x a second plenty.
        private const float TerritoryCheckInterval = 0.25f;
        // Schedule the next exploration piece this many seconds before it's due, so the audio thread has it ready.
        private const double ScheduleAheadSeconds = 4.0;
        // Small lead before the first bar, so PlayScheduled is never asked to start in the past.
        private const double StartLeadSeconds = 0.3;

        private MusicLibrary _library;
        private PlayerBootstrap _bootstrap;
        private IFloorQuery _floor;
        private Transform _player;
        private ICombatState _combatState;

        private double _clockStart;   // dspTime of bar 0
        private double _barSeconds;

        // Exploration: two sources that take turns. _current plays now; the other gets the next piece scheduled.
        private readonly AudioSource[] _exploreSources = new AudioSource[2];
        private int _current;
        private int[] _order;
        private int _orderPosition;
        private double _currentEnds;      // dspTime the current piece finishes
        private double _nextStarts;       // dspTime the scheduled piece starts
        private bool _nextScheduled;

        // Faction layers, indexed 0 = goblin, 1 = spider, 2 = undead
        private static readonly Faction[] LayerFactions = { Faction.Goblin, Faction.Spider, Faction.Undead };
        private readonly AudioSource[] _layerSources = new AudioSource[3];
        private readonly float[] _layerLevels = new float[3];
        private Faction _territory = Faction.Neutral;   // whose layer is wanted right now (Neutral = none)
        private float _territoryTimer;

        private AudioSource _combatSource;
        private float _combatLevel;
        private bool _combatMusicOn;
        private float _combatStartedAt;
        private float _lastInCombatAt = -999f;

        private AudioSource _ambienceSource;
        private float _exploreLevel = 1f;

        /// <summary>Called once by GameAudio right after it adds this component.</summary>
        public void Init(MusicLibrary library)
        {
            _library = library;
        }

        private void Awake()
        {
            _bootstrap = GetComponent<PlayerBootstrap>();
        }

        private void OnEnable()
        {
            GameEvents.FloorGenerated += OnFloorGenerated;
            GameSettings.VolumeChanged += ApplyVolumes;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
            GameSettings.VolumeChanged -= ApplyVolumes;
        }

        private void Start()
        {
            if (_library == null)
            {
                enabled = false;
                return;
            }

            // The floor may already exist if FloorGenerated fired before this component was added.
            if (_floor == null && TryGetComponent(out FloorIntegration integration))
            {
                _floor = integration.CurrentFloor;
            }

            _barSeconds = _library.BarSeconds;
            _clockStart = AudioSettings.dspTime + StartLeadSeconds;

            for (int i = 0; i < _exploreSources.Length; i++)
            {
                _exploreSources[i] = CreateSource("Exploration " + (i + 1), false);
            }

            AudioClip[] layerClips = { _library.GoblinLayer, _library.SpiderLayer, _library.UndeadLayer };
            for (int i = 0; i < _layerSources.Length; i++)
            {
                _layerSources[i] = StartSilentLoop(layerClips[i], LayerFactions[i] + " layer");
            }

            _combatSource = StartSilentLoop(_library.CombatLoop, "Combat");

            if (_library.AmbienceLoop != null)
            {
                // Ambience isn't tied to the bar clock (it has no beat), so a plain looping Play is enough.
                _ambienceSource = CreateSource("Ambience", true);
                _ambienceSource.clip = _library.AmbienceLoop;
                _ambienceSource.Play();
            }

            BuildShuffledOrder();
            if (_order.Length > 0)
            {
                // The first piece starts right on bar 0, under the scene fade-in.
                AudioClip first = _library.ExplorationTracks[_order[0]];
                _exploreSources[_current].clip = first;
                _exploreSources[_current].PlayScheduled(_clockStart);
                _currentEnds = _clockStart + ClipSeconds(first);
                _orderPosition = 1;
            }

            ApplyVolumes();
        }

        private void Update()
        {
            if (_player == null && _bootstrap != null && _bootstrap.PlayerObject != null)
            {
                _player = _bootstrap.PlayerObject.transform;
                _combatState = _bootstrap.PlayerObject.GetComponent<ICombatState>();
            }

            UpdateExplorationQueue();

            _territoryTimer -= Time.unscaledDeltaTime;
            if (_territoryTimer <= 0f)
            {
                _territoryTimer = TerritoryCheckInterval;
                _territory = WantedLayerFaction();
            }

            UpdateCombatWanted();
            UpdateLevels(Time.unscaledDeltaTime);
            ApplyVolumes();
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            _floor = floor;
            TurnCombatMusicOff();
        }

        // ---------- exploration sequencing ----------

        private void UpdateExplorationQueue()
        {
            if (_order == null || _order.Length == 0)
            {
                return;
            }

            double now = AudioSettings.dspTime;

            // A few seconds before the current piece ends: pick the gap and schedule the next piece on a bar.
            if (!_nextScheduled && now >= _currentEnds - ScheduleAheadSeconds)
            {
                float gap = Random.Range(_library.GapSeconds.x, _library.GapSeconds.y);
                _nextStarts = NextBarAtOrAfter(_currentEnds + gap);

                AudioClip next = _library.ExplorationTracks[_order[_orderPosition]];
                _orderPosition++;
                if (_orderPosition >= _order.Length)
                {
                    BuildShuffledOrder(_order[_order.Length - 1]);
                    _orderPosition = 0;
                }

                AudioSource other = _exploreSources[1 - _current];
                other.clip = next;
                other.PlayScheduled(_nextStarts);
                _nextScheduled = true;
            }

            // The scheduled piece has started: it becomes the current one.
            if (_nextScheduled && now >= _nextStarts)
            {
                _current = 1 - _current;
                _currentEnds = _nextStarts + ClipSeconds(_exploreSources[_current].clip);
                _nextScheduled = false;
            }
        }

        /// <summary>Shuffles the track order (Fisher-Yates). avoidFirst stops a piece repeating across two rounds.</summary>
        private void BuildShuffledOrder(int avoidFirst = -1)
        {
            int count = _library.ExplorationTracks.Length;
            _order = new int[count];
            for (int i = 0; i < count; i++)
            {
                _order[i] = i;
            }

            for (int i = count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (_order[i], _order[j]) = (_order[j], _order[i]);
            }

            if (count > 1 && _order[0] == avoidFirst)
            {
                (_order[0], _order[1]) = (_order[1], _order[0]);
            }
        }

        private double NextBarAtOrAfter(double dspTime)
        {
            double bars = System.Math.Ceiling((dspTime - _clockStart) / _barSeconds);
            return _clockStart + bars * _barSeconds;
        }

        private static double ClipSeconds(AudioClip clip)
        {
            return clip == null ? 0.0 : (double)clip.samples / clip.frequency;
        }

        // ---------- territory ----------

        /// <summary>Which faction's layer should be up, with the Major-in / Minor-out rule.</summary>
        private Faction WantedLayerFaction()
        {
            if (_floor == null || _player == null)
            {
                return Faction.Neutral;
            }

            Vector2Int cell = _floor.WorldToCell(_player.position);
            if (!_floor.IsOnFloor(cell))
            {
                return _territory; // in the border rock for a moment: keep whatever was playing
            }

            Faction owner = _floor.GetFactionAt(cell);
            ChunkIntensity intensity = _floor.GetIntensityAt(cell);
            bool hasLayer = LayerIndex(owner) >= 0;

            if (hasLayer && intensity == ChunkIntensity.Major)
            {
                return owner; // stepped into the heart of a faction: its layer comes in
            }

            if (_territory != Faction.Neutral && owner == _territory && intensity == ChunkIntensity.Minor)
            {
                return _territory; // still on their outskirts: keep it
            }

            return Faction.Neutral; // left their territory (or never entered the Major part)
        }

        private static int LayerIndex(Faction faction)
        {
            for (int i = 0; i < LayerFactions.Length; i++)
            {
                if (LayerFactions[i] == faction)
                {
                    return i;
                }
            }
            return -1;
        }

        // ---------- combat ----------

        private void UpdateCombatWanted()
        {
            float now = Time.unscaledTime;
            if (_combatState != null && _combatState.InCombat)
            {
                _lastInCombatAt = now;
            }

            bool wanted = now - _lastInCombatAt <= _library.CombatHoldSeconds;
            if (wanted && !_combatMusicOn)
            {
                _combatMusicOn = true;
                _combatStartedAt = now;
            }
            else if (!wanted && _combatMusicOn && now - _combatStartedAt >= _library.CombatMinimumSeconds)
            {
                _combatMusicOn = false;
            }
        }

        private void TurnCombatMusicOff()
        {
            _lastInCombatAt = -999f;
            _combatMusicOn = false;
        }

        // ---------- levels and volume ----------

        private void UpdateLevels(float deltaTime)
        {
            float layerStep = deltaTime / _library.LayerFadeSeconds;
            int wantedLayer = LayerIndex(_territory);
            for (int i = 0; i < _layerLevels.Length; i++)
            {
                float target = i == wantedLayer ? 1f : 0f;
                _layerLevels[i] = Mathf.MoveTowards(_layerLevels[i], target, layerStep);
            }

            float combatStep = deltaTime / (_combatMusicOn ? _library.CombatFadeInSeconds : _library.CombatFadeOutSeconds);
            _combatLevel = Mathf.MoveTowards(_combatLevel, _combatMusicOn ? 1f : 0f, combatStep);

            // Exploration makes room for a layer (duck) over the same fade time as the layer itself.
            // (Combat is handled in ApplyVolumes.) The step covers the 1 -> duck distance in LayerFadeSeconds.
            float duckTarget = wantedLayer >= 0 ? _library.ExploreDuck : 1f;
            float duckStep = layerStep * Mathf.Max(0.01f, 1f - _library.ExploreDuck);
            _exploreLevel = Mathf.MoveTowards(_exploreLevel, duckTarget, duckStep);
        }

        private void ApplyVolumes()
        {
            if (_library == null)
            {
                return;
            }

            float music = GameSettings.MusicVolume;
            // Equal-power curve: as combat goes 0 -> 1 the rest goes 1 -> 0 without a dip in loudness halfway.
            float underCombat = Mathf.Cos(_combatLevel * Mathf.PI * 0.5f);
            float combatGain = Mathf.Sin(_combatLevel * Mathf.PI * 0.5f);

            for (int i = 0; i < _exploreSources.Length; i++)
            {
                if (_exploreSources[i] != null)
                {
                    _exploreSources[i].volume = music * _exploreLevel * underCombat;
                }
            }

            for (int i = 0; i < _layerSources.Length; i++)
            {
                if (_layerSources[i] != null)
                {
                    _layerSources[i].volume = music * _layerLevels[i] * underCombat;
                }
            }

            if (_combatSource != null)
            {
                _combatSource.volume = music * combatGain;
            }

            if (_ambienceSource != null)
            {
                _ambienceSource.volume = GameSettings.AmbienceVolume * _library.AmbienceLevel;
            }
        }

        // ---------- sources ----------

        private AudioSource CreateSource(string label, bool loop)
        {
            // One child object per source so they're easy to find (and solo) in the Hierarchy while testing.
            GameObject child = new GameObject("Music: " + label);
            child.transform.SetParent(transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;    // music is 2D: not affected by where the listener is
            source.priority = 0;         // never stolen by a burst of sound effects
            source.volume = 0f;
            return source;
        }

        private AudioSource StartSilentLoop(AudioClip clip, string label)
        {
            if (clip == null)
            {
                return null;
            }

            AudioSource source = CreateSource(label, true);
            source.clip = clip;
            source.PlayScheduled(_clockStart);
            return source;
        }
    }
}

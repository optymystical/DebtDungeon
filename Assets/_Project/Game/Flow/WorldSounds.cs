using System.Collections.Generic;
using DebtDungeon.AI;
using DebtDungeon.Core;
using DebtDungeon.FloorGen;
using DebtDungeon.Player;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Dec 10 (Chris/Claude): the dungeon's world sounds and positional audio. GameAudio adds it in Main when a
    /// SoundLibrary is set.
    ///
    /// Positional audio: the scene's AudioListener sits on the camera, 10 units behind the floor (z = -10), so
    /// every sound would be heard "from far away" and almost centred. This moves listening to a new listener that
    /// follows the player at z = 0. World sounds play from pooled 3D AudioSources at their position, so a goblin to
    /// the left is heard on the left and fades out with distance (linear rolloff, silent past ~16 tiles).
    ///
    /// What it plays (everything listens to an event or reads state; nothing in another module calls it):
    /// - player footsteps (stone or water by the tile's speed) and a "slowed" sound when the player gets slowed
    /// - creature movement: spiders skitter, goblins patter, undead rattle, from any moving unit nearby, even
    ///   one hidden by fog, so you hear a faction before you see it
    /// - enemy hurt (when not hurt by the player, whose hits already have weapon sounds), faction death sounds,
    ///   the player's death
    /// - spike traps arming and striking, structures collapsing, the raid horn, the exit appearing
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldSounds : MonoBehaviour
    {
        private const int PoolSize = 24;
        private const float CreatureCheckInterval = 0.1f;
        private const float PlayerStride = 0.9f;       // world units walked per footstep
        private const float SlowedCooldown = 1.5f;     // don't repeat the slowed sound while standing in a web
        private const float EnemyHurtCooldown = 0.06f; // a raid brawl shouldn't stack 10 thuds in one frame
        private const int MaxCreatureSoundsPerCheck = 2;

        private SoundLibrary _library;
        private PlayerBootstrap _bootstrap;
        private IFloorQuery _floor;
        private ExitSpawner _exitSpawner;

        private Transform _listener;
        private readonly AudioSource[] _pool = new AudioSource[PoolSize];
        private int _nextPoolIndex;

        // player
        private Transform _player;
        private StatusEffects _status;
        private Vector3 _lastPlayerPosition;
        private float _playerDistanceWalked;
        private bool _wasSlowed;
        private float _lastSlowedSoundAt = -99f;

        // creatures: how far each moving unit has walked since its last sound
        private class CreatureTrack
        {
            public Health Health;
            public Vector3 LastPosition;
            public float Distance;
        }
        private readonly Dictionary<SpriteRig2D, CreatureTrack> _creatures = new Dictionary<SpriteRig2D, CreatureTrack>();
        private readonly List<SpriteRig2D> _gone = new List<SpriteRig2D>();
        private float _creatureTimer;
        private float _lastEnemyHurtAt = -99f;
        // Dec 13: a pit can hatch several spiderlings in one frame; play each AI cue at most this often.
        private const float AICueCooldown = 0.25f;
        private readonly float[] _lastAICueAt = { -99f, -99f, -99f };

        /// <summary>Called once by GameAudio right after it adds this component.</summary>
        public void Init(SoundLibrary library)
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
            GameEvents.ActorDamaged += OnActorDamaged;
            GameEvents.ActorKilled += OnActorKilled;
            GameEvents.PlayerDied += OnPlayerDied;
            GameEvents.SpawnerDestroyed += OnStructureDestroyed;
            GameEvents.SideStructureDestroyed += OnStructureDestroyed;
            GameEvents.RaidStarted += OnRaidStarted;
            SpikeTrap.AnyTrapArmed += OnTrapArmed;
            SpikeTrap.AnyTrapStruck += OnTrapStruck;
            AISoundCues.Played += OnAISoundCue;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
            GameEvents.ActorDamaged -= OnActorDamaged;
            GameEvents.ActorKilled -= OnActorKilled;
            GameEvents.PlayerDied -= OnPlayerDied;
            GameEvents.SpawnerDestroyed -= OnStructureDestroyed;
            GameEvents.SideStructureDestroyed -= OnStructureDestroyed;
            GameEvents.RaidStarted -= OnRaidStarted;
            SpikeTrap.AnyTrapArmed -= OnTrapArmed;
            SpikeTrap.AnyTrapStruck -= OnTrapStruck;
            AISoundCues.Played -= OnAISoundCue;
            if (_exitSpawner != null)
            {
                _exitSpawner.ExitOpened -= OnExitOpened;
            }
        }

        private void Start()
        {
            if (_library == null)
            {
                enabled = false;
                return;
            }

            if (_floor == null && TryGetComponent(out FloorIntegration integration))
            {
                _floor = integration.CurrentFloor;
            }

            _exitSpawner = GetComponent<ExitSpawner>();
            if (_exitSpawner == null)
            {
                _exitSpawner = FindFirstObjectByType<ExitSpawner>(); // once, at start: not in Update
            }
            if (_exitSpawner != null)
            {
                _exitSpawner.ExitOpened += OnExitOpened;
            }

            CreateListener();
            for (int i = 0; i < PoolSize; i++)
            {
                _pool[i] = CreatePooledSource(i);
            }
        }

        private void LateUpdate()
        {
            if (_player == null && _bootstrap != null && _bootstrap.PlayerObject != null)
            {
                _player = _bootstrap.PlayerObject.transform;
                _status = _bootstrap.PlayerObject.GetComponent<StatusEffects>();
                _lastPlayerPosition = _player.position;
            }

            if (_player != null)
            {
                // The listener follows the player on the floor's plane (z = 0), after movement for this frame.
                Vector3 p = _player.position;
                _listener.position = new Vector3(p.x, p.y, 0f);
                UpdateFootsteps();
                UpdateSlowed();
            }

            _creatureTimer -= Time.deltaTime;
            if (_creatureTimer <= 0f)
            {
                _creatureTimer = CreatureCheckInterval;
                UpdateCreatures();
            }
        }

        // ---------- listener and pool ----------

        private void CreateListener()
        {
            // Only one AudioListener may be enabled; switch off the camera's (it's left in the scene untouched).
            foreach (AudioListener existing in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                existing.enabled = false;
            }

            GameObject listenerObject = new GameObject("Audio Listener (follows player)");
            listenerObject.transform.SetParent(transform, false);
            listenerObject.AddComponent<AudioListener>();
            _listener = listenerObject.transform;
        }

        private AudioSource CreatePooledSource(int index)
        {
            GameObject sourceObject = new GameObject("World Sound " + index);
            sourceObject.transform.SetParent(transform, false);
            AudioSource source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;                       // fully 3D: panned and faded by distance
            source.rolloffMode = AudioRolloffMode.Linear;   // predictable: full volume near, silent at the edge
            source.minDistance = _library.FullVolumeDistance;
            source.maxDistance = _library.SilentDistance;
            source.dopplerLevel = 0f;                       // no pitch bending from moving
            return source;
        }

        /// <summary>
        /// Plays a clip at a world position. spatial 1 = fully positional; lower values keep some of it audible
        /// everywhere (used for alerts like the raid horn). Round-robins through the pool, so with lots going on
        /// the oldest sound is the one that gets cut.
        /// </summary>
        private void PlayAt(AudioClip clip, Vector3 position, float volume, float pitchJitter = 0.05f, float spatial = 1f)
        {
            if (clip == null || _pool[0] == null)
            {
                return;
            }

            AudioSource source = _pool[_nextPoolIndex];
            _nextPoolIndex = (_nextPoolIndex + 1) % PoolSize;
            source.transform.position = new Vector3(position.x, position.y, 0f);
            source.spatialBlend = spatial;
            source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            source.clip = clip;
            source.volume = volume * SoundSettings.SfxVolume;
            source.Play();
        }

        // ---------- player ----------

        private void UpdateFootsteps()
        {
            Vector3 position = _player.position;
            float moved = Vector2.Distance(position, _lastPlayerPosition);
            _lastPlayerPosition = position;

            // A blink or a respawn teleports: that's not walking.
            if (moved > 2f)
            {
                return;
            }

            _playerDistanceWalked += moved;
            if (_playerDistanceWalked < PlayerStride)
            {
                return;
            }
            _playerDistanceWalked = 0f;

            bool inWater = false;
            if (_floor != null)
            {
                inWater = _floor.GetMoveSpeedMultiplier(_floor.WorldToCell(position)) < 0.99f;
            }
            AudioClip step = SoundLibrary.Pick(inWater ? _library.FootstepsWater : _library.FootstepsStone);
            PlayAt(step, position, 0.8f, 0.08f, 0f); // the player's own steps: centred
        }

        private void UpdateSlowed()
        {
            bool slowed = _status != null && _status.IsSlowed;
            if (slowed && !_wasSlowed && Time.time - _lastSlowedSoundAt > SlowedCooldown)
            {
                _lastSlowedSoundAt = Time.time;
                PlayAt(_library.Slowed, _player.position, 0.9f, 0.03f, 0f);
            }
            _wasSlowed = slowed;
        }

        // ---------- creatures ----------

        private void UpdateCreatures()
        {
            if (_listener == null)
            {
                return;
            }

            Vector2 ear = _listener.position;
            float hearing = _library.SilentDistance;
            int played = 0;

            IReadOnlyList<SpriteRig2D> rigs = SpriteRig2D.Active;
            for (int i = 0; i < rigs.Count; i++)
            {
                SpriteRig2D rig = rigs[i];
                if (rig == null || !rig.IsMobile)
                {
                    continue; // structures and props don't walk
                }

                if (!_creatures.TryGetValue(rig, out CreatureTrack track))
                {
                    track = new CreatureTrack
                    {
                        Health = rig.GetComponentInParent<Health>(), // once per unit, then cached
                        LastPosition = rig.transform.position
                    };
                    _creatures.Add(rig, track);
                }

                Vector3 position = rig.transform.position;
                track.Distance += Vector2.Distance(position, track.LastPosition);
                track.LastPosition = position;

                if (track.Health == null || !track.Health.IsAlive || played >= MaxCreatureSoundsPerCheck)
                {
                    continue;
                }

                float stride;
                AudioClip[] set;
                switch (track.Health.Faction)
                {
                    case Faction.Spider: stride = 1.3f; set = _library.SpiderSkitter; break;
                    case Faction.Goblin: stride = 1.1f; set = _library.GoblinPatter; break;
                    case Faction.Undead: stride = 1.2f; set = _library.UndeadRattle; break;
                    default: continue; // the player has footsteps; neutral things are silent
                }

                if (track.Distance < stride)
                {
                    continue;
                }
                track.Distance = 0f;

                if (Vector2.Distance(position, ear) > hearing)
                {
                    continue; // too far to hear: skip the sound (but the stride still resets)
                }

                PlayAt(SoundLibrary.Pick(set), position, 0.7f, 0.1f);
                played++;
            }

            // Forget units that died or were destroyed, so the dictionary doesn't grow all run.
            _gone.Clear();
            foreach (KeyValuePair<SpriteRig2D, CreatureTrack> pair in _creatures)
            {
                if (pair.Key == null)
                {
                    _gone.Add(pair.Key);
                }
            }
            for (int i = 0; i < _gone.Count; i++)
            {
                _creatures.Remove(_gone[i]);
            }
        }

        // ---------- events ----------

        private void OnFloorGenerated(IFloorQuery floor)
        {
            _floor = floor;
        }

        private void OnActorDamaged(Health target, DamageInfo damage, int damageTaken)
        {
            if (target == null || damageTaken <= 0 || target.Faction == Faction.Player || damage.SourceFaction == Faction.Player)
            {
                return;
            }

            if (Time.time - _lastEnemyHurtAt < EnemyHurtCooldown)
            {
                return;
            }
            _lastEnemyHurtAt = Time.time;
            PlayAt(_library.EnemyHurt, target.transform.position, 0.6f, 0.1f);
        }

        private void OnActorKilled(KillInfo kill)
        {
            AudioClip clip;
            switch (kill.VictimFaction)
            {
                case Faction.Goblin: clip = _library.GoblinDeath; break;
                case Faction.Spider: clip = _library.SpiderDeath; break;
                case Faction.Undead: clip = _library.UndeadDeath; break;
                default: return; // the player's death has its own event (below)
            }

            // Only walking units get a death cry. Structures die through Health too, but their collapse sound
            // comes from the structure events instead (they have no rig, or a rig that doesn't walk).
            SpriteRig2D rig = kill.Victim != null ? kill.Victim.GetComponentInChildren<SpriteRig2D>() : null;
            if (rig == null || !rig.IsMobile)
            {
                return;
            }

            PlayAt(clip, kill.Position, 0.85f, 0.08f);
        }

        private void OnPlayerDied(KillInfo kill)
        {
            PlayAt(_library.PlayerDeath, kill.Position, 1f, 0f, 0f);
        }

        private void OnStructureDestroyed(Faction faction, Vector3 position)
        {
            PlayAt(_library.StructureDestroyed, position, 1f, 0.05f, 0.7f); // heard further away than a footstep
        }

        private void OnRaidStarted(Faction raider, Vector3 target)
        {
            // An alert: mostly non-positional so it's heard anywhere, with a hint of direction toward the target.
            PlayAt(_library.RaidHorn, target, 0.8f, 0.02f, 0.35f);
        }

        private void OnTrapArmed(Vector3 position)
        {
            PlayAt(_library.TrapArm, position, 0.9f, 0.05f);
        }

        private void OnTrapStruck(Vector3 position)
        {
            PlayAt(_library.TrapStrike, position, 1f, 0.05f);
        }

        // Dec 13: necromancer raise, spider summon and spiderling hatch, announced by AI through AISoundCues.
        private void OnAISoundCue(AISoundCue cue, Vector3 position)
        {
            int index = (int)cue;
            if (index < 0 || index >= _lastAICueAt.Length || Time.time - _lastAICueAt[index] < AICueCooldown)
            {
                return;
            }
            _lastAICueAt[index] = Time.time;

            switch (cue)
            {
                case AISoundCue.UndeadRaised:
                    PlayAt(_library.UndeadRaised, position, 0.9f, 0.04f, 0.8f); // carries a bit further
                    break;
                case AISoundCue.SpiderSummon:
                    PlayAt(_library.SpiderSummon, position, 0.9f, 0.05f, 0.8f);
                    break;
                case AISoundCue.SpiderHatch:
                    PlayAt(_library.SpiderHatch, position, 0.7f, 0.12f);
                    break;
            }
        }

        private void OnExitOpened(Faction faction, LevelExit exit)
        {
            Vector3 position = exit != null ? exit.transform.position : _listener.position;
            PlayAt(_library.ExitAppear, position, 1f, 0f, 0.5f);
        }
    }
}

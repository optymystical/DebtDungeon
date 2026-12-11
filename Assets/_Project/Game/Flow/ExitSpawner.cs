using System;
using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Alpha win rule: the first spawner of each faction destroyed, by anyone (the player or a rival raid), opens
    /// an exit where it stood. So a floor can have up to one goblin exit and one spider exit; later huts of a
    /// faction that already has an exit open nothing. Listens to Core's GameEvents.SpawnerDestroyed, which Larry's
    /// FactionSpawner2D raises, so Game needs no reference to the spawners themselves.
    /// A new floor (GameEvents.FloorGenerated) removes every exit. Put it on the GameManager's object in Main.
    /// </summary>
    [DisallowMultipleComponent]
    public class ExitSpawner : MonoBehaviour
    {
        [Tooltip("Leave empty to use the GameManager on this object.")]
        [SerializeField] private GameManager _gameManager;

        [Tooltip("Leave empty to use the PlayerBootstrap on this object (only used by the debug menu items).")]
        [SerializeField] private PlayerBootstrap _bootstrap;

        [Tooltip("The exit prefab: a sprite, a trigger collider and a LevelExit component.")]
        [SerializeField] private LevelExit _exitPrefab;

        // One entry per faction whose first hut has fallen on this floor. The key is how we know a faction
        // already has its exit, so a second goblin hut is ignored but the first spider hut still counts.
        private readonly Dictionary<Faction, LevelExit> _exitsByFaction = new Dictionary<Faction, LevelExit>();

        /// <summary>True once at least one exit is on the floor.</summary>
        public bool IsExitOpen => _exitsByFaction.Count > 0;

        /// <summary>How many exits are open on this floor (0, 1 or 2 in Alpha).</summary>
        public int OpenExitCount => _exitsByFaction.Count;

        /// <summary>
        /// Raised right after an exit appears. Parameters: the faction whose hut fell, and its exit.
        /// The objective tracker listens to it to switch its text and start pointing the arrow.
        /// </summary>
        public event Action<Faction, LevelExit> ExitOpened;

        /// <summary>Raised after a new floor removed every exit, so the objective tracker can start over.</summary>
        public event Action ExitsCleared;

        private void Awake()
        {
            if (_gameManager == null)
            {
                _gameManager = GetComponent<GameManager>();
            }

            if (_bootstrap == null)
            {
                _bootstrap = GetComponent<PlayerBootstrap>();
            }

            if (_exitPrefab == null)
            {
                Debug.LogError("ExitSpawner has no exit prefab, so the floor can't be won.", this);
            }
        }

        private void OnEnable()
        {
            GameEvents.SpawnerDestroyed += OnSpawnerDestroyed;
            GameEvents.FloorGenerated += OnFloorGenerated; // GR
        }

        private void OnDisable()
        {
            GameEvents.SpawnerDestroyed -= OnSpawnerDestroyed;
            GameEvents.FloorGenerated -= OnFloorGenerated; // GR
        }

        /// <summary>The open exit closest to this position, or null while none is open.</summary>
        public LevelExit GetNearestExit(Vector3 position)
        {
            LevelExit nearest = null;
            float nearestDistance = float.MaxValue;

            foreach (LevelExit exit in _exitsByFaction.Values)
            {
                // Unity's == null is also true for a destroyed object, so a removed exit is skipped.
                if (exit == null)
                {
                    continue;
                }

                // Squared distance: same order as real distance, without a square root per exit.
                float distance = ((Vector2)(exit.transform.position - position)).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = exit;
                }
            }

            return nearest;
        }

        private void OnSpawnerDestroyed(Faction faction, Vector3 position)
        {
            // Only the first hut of each faction counts; later ones of that faction change nothing.
            if (_exitsByFaction.ContainsKey(faction) || _exitPrefab == null)
            {
                return;
            }

            LevelExit exit = Instantiate(_exitPrefab, position, Quaternion.identity);
            exit.Initialize(_gameManager);
            _exitsByFaction.Add(faction, exit);
            if (Debug.isDebugBuild)
            {
                Debug.Log($"The first {faction} hut fell. An exit is open at {position}.", exit);
            }
            ExitOpened?.Invoke(faction, exit);
        }

        // A new floor closes the old exits; each faction's first fallen hut on the next floor opens a new one - GR
        private void OnFloorGenerated(IFloorQuery floor)
        {
            foreach (LevelExit exit in _exitsByFaction.Values)
            {
                if (exit != null)
                {
                    Destroy(exit.gameObject);
                }
            }

            _exitsByFaction.Clear();
            ExitsCleared?.Invoke();
        }

        // Play-mode tests without a real spawner: right-click this component's header > one of these items.
        // Each raises the same Core event a dying hut does, a few units from the player.
        [ContextMenu("Debug: Pretend A Goblin Hut Died Next To The Player")]
        private void DebugGoblinHutDestroyed()
        {
            DebugSpawnerDestroyed(Faction.Goblin, Vector3.right * 2f);
        }

        [ContextMenu("Debug: Pretend A Spider Hut Died Near The Player")]
        private void DebugSpiderHutDestroyed()
        {
            DebugSpawnerDestroyed(Faction.Spider, Vector3.left * 6f);
        }

        private void DebugSpawnerDestroyed(Faction faction, Vector3 offset)
        {
            if (!Application.isPlaying || _bootstrap == null || _bootstrap.PlayerObject == null)
            {
                Debug.LogWarning("Enter Play mode in Main first.", this);
                return;
            }

            GameEvents.RaiseSpawnerDestroyed(faction, _bootstrap.PlayerObject.transform.position + offset);
        }
    }
}

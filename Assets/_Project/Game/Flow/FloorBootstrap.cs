using DebtDungeon.FloorGen;
using UnityEngine;
using DebtDungeon.AI;
using DebtDungeon.Core;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Builds the run's floors in the Main scene. Every load of Main is a new run (Retry included): a fresh run
    /// seed and floor 1. Escaping a floor builds the next one in place, so the player object, and its character,
    /// carries straight on. Escaping the last floor ends the run, which GameManager handles.
    /// </summary>
    [DisallowMultipleComponent]
    public class FloorBootstrap : MonoBehaviour
    {
        [SerializeField] private FloorGenerator _floorGenerator;

        [Header("Debug")]
        [Tooltip("Build this exact run instead of rolling a new seed. Copy the run seed from the log or pause menu.")]
        [SerializeField] private bool _useSeedOverride;
        [SerializeField] private int _seedOverride;
        [Tooltip("Start the run on this floor instead of floor 1, to test deeper floors and the run's end.")]
        [SerializeField, Range(1, RunSession.FloorsPerRun)] private int _startDepth = 1;

        /// <summary>True on the run's last floor, where the exit completes the run instead of going deeper.</summary>
        public bool IsFinalFloor => RunSession.IsFinalFloor;

        // Start, not Awake: listeners like AI's FactionFloorDirector subscribe in OnEnable, and every OnEnable
        // in the scene runs before any Start, so nobody misses FloorGenerated
        private void Start()
        {
            if (_floorGenerator == null)
            {
                Debug.LogError("FloorBootstrap needs the scene's FloorGenerator.", this);
                return;
            }

            if (_useSeedOverride)
            {
                RunSession.SetSeed(_seedOverride);
            }
            else
            {
                RunSession.RollNewSeed();
            }

            RunSession.StartAtDepth(_startDepth);
            BuildCurrentFloor();
        }

        /// <summary>
        /// Builds the next floor of the run in place. Returns false on the last floor, where the exit ends the run instead.
        /// </summary>
        public bool TryBuildNextFloor()
        {
            if (_floorGenerator == null || !RunSession.AdvanceDepth())
            {
                return false;
            }

            ClearLeftoverEnemies();
            BuildCurrentFloor();
            return true;
        }

        private void BuildCurrentFloor()
        {
            Debug.Log("Run seed " + RunSession.Seed + ": building floor " + RunSession.Depth + " of " + RunSession.FloorsPerRun + ".", this);
            _floorGenerator.Generate(RunSession.FloorSeed, RunSession.Depth);
        }

        // QA fix (card "Went to next floor, surrounded by monsters"): the AI director clears the units it tracks,
        // but some spawners never register theirs (boss summons, raised dead, civilians), so those units survived
        // the floor change and were waiting at the new start. Before the next floor is built, every enemy still in
        // the scene goes back to the pool. It runs before FloorGenerated, so the new floor's units are never touched.
        private static void ClearLeftoverEnemies()
        {
            FactionAI2D[] units = FindObjectsByType<FactionAI2D>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                Health health = units[i].GetComponent<Health>();
                if (health != null && health.Faction == Faction.Player)
                {
                    continue; // never touch anything on the player's side
                }

                // Pooled units go back to their pool; anything else is destroyed (UnitPoolManager handles both)
                UnitPoolManager.Despawn(units[i].gameObject);
            }
        }

        // Play-mode test without destroying a spawner: right-click this component's header > this item
        [ContextMenu("Debug: Skip To Next Floor")]
        private void DebugSkipToNextFloor()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Enter Play mode first.", this);
                return;
            }

            if (!TryBuildNextFloor())
            {
                Debug.LogWarning("Already on the last floor; its exit ends the run.", this);
            }
        }
    }
}

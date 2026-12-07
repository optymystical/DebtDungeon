using DebtDungeon.FloorGen;
using UnityEngine;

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

            BuildCurrentFloor();
            return true;
        }

        private void BuildCurrentFloor()
        {
            Debug.Log("Run seed " + RunSession.Seed + ": building floor " + RunSession.Depth + " of " + RunSession.FloorsPerRun + ".", this);
            _floorGenerator.Generate(RunSession.FloorSeed, RunSession.Depth);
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

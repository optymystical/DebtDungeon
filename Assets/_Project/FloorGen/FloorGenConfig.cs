using System.Collections.Generic;
using UnityEngine;
using DebtDungeon.Core;

namespace DebtDungeon.FloorGen
{

    /// <summary>
    /// Tuning values for floor generation. One share asset, so the sandbox and Main scenes build the same way
    /// </summary>
    [CreateAssetMenu(fileName = "FloorGenConfig", menuName = "DebtDungeon/Floor Gen/Floor Gen Config")]
    public class FloorGenConfig : ScriptableObject
    {
        [Header("Grid")]
        [Tooltip("Chunks per side. 5 = a 5x5 floor.")]
        [SerializeField, Min(3)] private int _gridSize = 5;

        [Header("Factions")]
        [Tooltip("The two factions that claim territory on this floor. Alpha has two slots; Beta turns these into a list.")]
        [SerializeField] private Faction _firstFaction = Faction.Goblin;
        [SerializeField] private Faction _secondFaction = Faction.Spider;
        [Tooltip("QoL pass (Chris/Claude, Dec 6): each floor picks two factions from the pool below, using the floor "
                 + "seed, instead of the two slots above. The third shows up only as a few strays in Neutral chunks.")]
        [SerializeField] private bool _randomFactionPair;
        [Tooltip("Beta (Floor 3): every faction in the pool below claims territory at once, instead of a pair. Overrides Random Faction Pair.")]
        [SerializeField] private bool _everyFactionInPool;
        [SerializeField] private List<Faction> _factionPool = new List<Faction> { Faction.Goblin, Faction.Spider, Faction.Undead };

        [Header("Shape")]
        [Tooltip("Outlines this floor can roll; one is picked per seed. Full = every cell (the Alpha square).")]
        [SerializeField] private List<FloorShape> _shapePool = new List<FloorShape> { FloorShape.Full };

        [Header("Rooms")]
        [Tooltip("Beta: chance each eligible Neutral or Minor cell starts a multi-cell room (2x1, 2x2 or L). 0 = single rooms only.")]
        [SerializeField, Range(0f, 1f)] private float _multiCellRoomChance;

        [Header("Hotspots")]
        [Tooltip("Minimum distance, in chunk cells, from the start to each hotsppot and between the two hotspots")]
        [SerializeField, Min(1)] private int _minHotspotDistance = 2;
        [Tooltip("Cells within this many steps of the start (diagonals count) can't be Major, so a run never starts beside an enemy camp.")]
        [SerializeField, Min(0)] private int _startSafeRadius = 1;
        [Tooltip("Weakest hotspot strength a seed can roll.")]
        [SerializeField, Min(0f)] private float _minHotspotStrength = 0.8f;
        [Tooltip("Strongest hotspot strength a seed can roll.")]
        [SerializeField, Min(0f)] private float _maxHotspotStrength = 1.2f;
        [Tooltip("Distance, in chunk cells, where a hotspot's influence fades to zero.")]
        [SerializeField, Min(0.1f)] private float _heatRadius = 3f;

        [Header("Intensity")]
        [Tooltip("Heat needed for a faction to claim a cell as Minor territory.")]
        [SerializeField, Range(0f, 1f)] private float _minorThreshold = 0.35f;
        [Tooltip("Heat needed for a Major stronghold.")]
        [SerializeField, Range(0f, 1.5f)] private float _majorThreshold = 0.75f;
        [SerializeField, Min(1)] private int _maxMajorPerFaction = 2;

        [Header("Connections")]
        [Tooltip("Extra links added after the spanning tree so floors have loops. 6 tested best in the Week 2 evidence test.")]
        [SerializeField, Min(0)] private int _extraConnections = 6;

        [Header("Markers")]
        [Tooltip("Chance each Enemy marker holds an enemy, rolled once per floor.")]
        [SerializeField, Range(0f, 1f)] private float _singleEnemyChance = 0.6f;

        [Tooltip("Chance each Spike or Web trap marker becomes a trap, rolled once per floor.")]
        [SerializeField, Range(0f, 1f)] private float _trapChance = 0.5f;

        [Tooltip("Beta: chance each Minor cell turns one of its enemy spots into a side structure (hut, egg sack, graveyard).")]
        [SerializeField, Range(0f, 1f)] private float _sideStructureChance;

        [Tooltip("Move speed on water tiles: 1 = normal, 0.5 = half speed.")]
        [SerializeField, Range(0.1f, 1f)] private float _waterSpeedMultiplier = 0.5f;

        public int GridSize => _gridSize;
        public int MinHotspotDistance => _minHotspotDistance;
        public float MinHotspotStrength => _minHotspotStrength;
        public float MaxHotspotStrength => _maxHotspotStrength;
        public float HeatRadius => _heatRadius;
        public float MinorThreshold => _minorThreshold;
        public float MajorThreshold => _majorThreshold;
        public int MaxMajorPerFaction => _maxMajorPerFaction;
        public int ExtraConnections => _extraConnections;
        public float SingleEnemyChance => _singleEnemyChance;
        public float WaterSpeedMultiplier => _waterSpeedMultiplier;
        public int StartSafeRadius => _startSafeRadius;
        public Faction FirstFaction => _firstFaction;
        public Faction SecondFaction => _secondFaction;
        public bool RandomFactionPair => _randomFactionPair;
        public bool EveryFactionInPool => _everyFactionInPool;
        public IReadOnlyList<Faction> FactionPool => _factionPool;
        public IReadOnlyList<FloorShape> ShapePool => _shapePool;
        public float TrapChance => _trapChance;
        public float MultiCellRoomChance => _multiCellRoomChance;
        public float SideStructureChance => _sideStructureChance;

        private void OnValidate()
        {
            // keeping the ranges sensible when a team mate drags one value past the other
            if (_maxHotspotStrength < _minHotspotStrength)
            {
                _maxHotspotStrength = _minHotspotStrength;
            }

            if (_majorThreshold < _minorThreshold)
            {
                _majorThreshold = _minorThreshold;
            }
            // Each slot needs a real, different enemy faction; anything else falls back to the Alpha pair
            if (!IsEnemyFaction(_firstFaction) || !IsEnemyFaction(_secondFaction) || _firstFaction == _secondFaction)
            {
                Debug.LogWarning(name + ": faction slots must be two different enemy factions. Reset to Goblin and Spider.", this);
                _firstFaction = Faction.Goblin;
                _secondFaction = Faction.Spider;
            }

            // Each faction's hotspot is always Major. Keeping hotspots outside the safe zone means every faction
            // keeps at least one Major cell, so every floor has a spawner (and therefore an exit) to reach.
            _minHotspotDistance = Mathf.Max(_minHotspotDistance, _startSafeRadius + 1);
        }

        private static bool IsEnemyFaction(Faction faction)
        {
            return faction != Faction.Neutral && faction != Faction.Player;
        }
    }
}

using UnityEngine;
using System;
using System.Collections.Generic;
using DebtDungeon.Core;

namespace DebtDungeon.AI
{
    [Serializable]
    public class FactionSpawnSet
    {
        public Faction Faction;
        public GameObject SpawnerPrefab;

        [Header("Guard Role")]
        public GameObject GuardPrefab;
        public UnitConfig GuardConfig;

        [Header("Resident Rarity Tiers (Common / Rare / Rarest)")]
        [Tooltip("Common Resident (e.g. Goblin Grunt / Spider Web Weaver).")]
        public GameObject ResidentPrefab;
        public UnitConfig ResidentConfig;

        [Tooltip("Rare Resident (e.g. Goblin Slinger / Spider Specialist).")]
        public GameObject RarePrefab;
        public UnitConfig RareConfig;
        [Tooltip("Rarest Resident (e.g. Orc Brute / Spider Broodguard). Falls back to Rare/Common if None.")]
        public GameObject RarestPrefab;
        public UnitConfig RarestConfig;

    }

    [Serializable]
    public struct FloorDepthWeight
    {
        [Min(1)] public int FloorDepth;
        [Min(0)] public float CommonWeight;
        [Min(0)] public float RareWeight;
        [Min(0)] public float RarestWeight;
    }

    [Serializable]
    public class FactionFloorWeightTable
    {
        public Faction Faction;
        public List<FloorDepthWeight> WeightsByFloor = new List<FloorDepthWeight>
        {
            new FloorDepthWeight { FloorDepth = 1, CommonWeight = 80f, RareWeight = 20f, RarestWeight = 0f },
            new FloorDepthWeight { FloorDepth = 2, CommonWeight = 60f, RareWeight = 30f, RarestWeight = 10f },
            new FloorDepthWeight { FloorDepth = 3, CommonWeight = 40f, RareWeight = 40f, RarestWeight = 20f }
        };

        public FloorDepthWeight GetWeightsForFloor(int floorDepth)
        {
            if (WeightsByFloor == null || WeightsByFloor.Count == 0)
            {
                return new FloorDepthWeight { FloorDepth = floorDepth, CommonWeight = 80f, RareWeight = 20f, RarestWeight = 0f };
            }

            FloorDepthWeight best = WeightsByFloor[0];
            int bestDepth = int.MinValue;

            for (int i = 0; i < WeightsByFloor.Count; i++)
            {
                FloorDepthWeight entry = WeightsByFloor[i];
                if (entry.FloorDepth <= floorDepth && entry.FloorDepth >= bestDepth)
                {
                    best = entry;
                    bestDepth = entry.FloorDepth;
                }
            }

            return best;
        }
    }

    [Serializable]
    public class FactionRaidSettings
    {
        public Faction Faction;
        [Min(5f)] public float RaidIntervalSeconds = 45f;
        [Min(1)] public int MinResidentsToRally = 4;
        [Min(0.5f)] public float RallyOffsetDistance = 2.2f;
        public AudioClip RaidHornCue;

        [HideInInspector] public float Timer;
        [HideInInspector] public float RallyElapsed;
        [HideInInspector] public bool IsRallying;
        [HideInInspector] public Vector2 ActiveRallyPoint;
        [HideInInspector] public List<FactionAI2D> RaidSquad = new List<FactionAI2D>();
    }

    /// <summary>
    /// Orchestrates floor-wide enemy placement upon GameEvents.FloorGenerated,
    /// enforces map-wide population caps per faction, and runs per-faction raid timers
    /// (gathering Residents at a rally point, playing a raid sound cue, and targeting nearest enemy Minor/Major chunks).
    /// </summary>
    public class FactionFloorDirector : MonoBehaviour
    {
        [Header("Diplomacy & Masks")]
        [SerializeField] private FactionData _factionData;
        [SerializeField] private LayerMask _obstacleMask;

        [Header("Floor Depth & Per-Faction Spawn Weights")]
        [Tooltip("0 = auto-increment per generated floor (1, 2, 3...).")]
        [SerializeField, Min(0)] private int _debugFloorDepthOverride = 0;
        [SerializeField]
        private List<FactionFloorWeightTable> _floorWeightTables = new List<FactionFloorWeightTable>
        {
            new FactionFloorWeightTable { Faction = Faction.Goblin },
            new FactionFloorWeightTable { Faction = Faction.Spider }
        };

        [Header("Faction Prefab Sets")]
        [SerializeField] private List<FactionSpawnSet> _factionSets = new List<FactionSpawnSet>();

        [Header("Map-Wide Faction Population Caps (8 Total Per Faction)")]
        [SerializeField, Min(1)] private int _maxResidentsPerFaction = 6;
        [SerializeField, Min(1)] private int _maxGuardsPerFaction = 2;

        [Header("Neutral Encounters (strays)")]
        [Tooltip("Fewest strays placed in Neutral chunks when a floor is built.")]
        [SerializeField, Min(0)] private int _minNeutralEncounters = 2;
        [Tooltip("Most strays placed in Neutral chunks when a floor is built.")]
        [SerializeField, Min(0)] private int _extraNeutralEncounters = 3;
        [SerializeField, Min(1f)] private float _minNeutralSpacing = 4.5f;
        [Tooltip("Strays mostly come from the faction with no territory on this floor. A faction that does have "
                 + "territory here is this much as likely (0.5 = half).")]
        [SerializeField, Range(0f, 1f)] private float _presentFactionStrayWeight = 0.5f;
        [Tooltip("No stray is placed closer than this to the player's start.")]
        [SerializeField, Min(0f)] private float _strayStartClearance = 14f;

        [Header("Mimic Spawns")]        
        [SerializeField] private GameObject _mimicPrefab;
        [SerializeField] private UnitConfig _mimicConfig;        
        [SerializeField, Range(0f, 1f)] private float _mimicChestChance = 0.25f;
        [SerializeField, Min(0)] private int _maxMimicsPerFloor = 2;        
        [SerializeField, Min(0f)] private float _mimicStartClearance = 12f;

        [Header("Goblin Barracks & Civilians")]
        [SerializeField] private GameObject _goblinCivilianHutPrefab;
        [SerializeField, Min(1)] private int _maxGoblinCivilianHuts = 2;
        [SerializeField, Min(1)] private int _maxGoblinCivilians = 6;
        [SerializeField, Min(2f)] private float _musterCheckInterval = 4f;

        [Header("Per-Faction Raid Scheduler")]
        [SerializeField]
        private List<FactionRaidSettings> _raidSettings = new List<FactionRaidSettings>
        {
            new FactionRaidSettings { Faction = Faction.Goblin, RaidIntervalSeconds = 45f, MinResidentsToRally = 4 },
            new FactionRaidSettings { Faction = Faction.Spider, RaidIntervalSeconds = 50f, MinResidentsToRally = 4 }
        };

        [Tooltip("Dec 6: how long a raid squad has to gather at its rally point. Was a fixed 8 s, too short once " +
                 "units patrol their whole territory instead of standing by the spawner.")]
        [SerializeField, Min(2f)] private float _rallyTimeoutSeconds = 15f;

        private readonly Dictionary<Faction, List<FactionAI2D>> _unitsByFaction = new Dictionary<Faction, List<FactionAI2D>>();
        private readonly List<FactionSpawner2D> _activeSpawners = new List<FactionSpawner2D>();
        private readonly List<MimicAmbush2D> _activeMimics = new List<MimicAmbush2D>();
        private readonly List<GoblinBarracks> _activeGoblinBarracks = new List<GoblinBarracks>();
        private readonly List<GoblinCivilianHut> _activeGoblinCivilianHuts = new List<GoblinCivilianHut>();
        private readonly List<GoblinCivilian> _activeGoblinCivilians = new List<GoblinCivilian>();

        private IFloorQuery _currentFloor;
        private int _generatedFloorCount;
        private float _musterTimer;

        public int ActiveFloorDepth => _debugFloorDepthOverride > 0
            ? _debugFloorDepthOverride
            : Mathf.Max(1, _generatedFloorCount);

        private void Awake()
        {
            ResetAllRaidTimers();
            EnsureFactionBuckets();
        }

        private void Start()
        {
            // Support standalone sandbox scenes where spawners are placed manually in the Hierarchy
            if (_currentFloor == null)
            {
                //Reset Exit Floor state

                FactionSpawner2D[] sceneSpawners = FindObjectsByType<FactionSpawner2D>(FindObjectsSortMode.None);
                for (int i = 0; i < sceneSpawners.Length; i++)
                {
                    if (sceneSpawners[i] != null && !_activeSpawners.Contains(sceneSpawners[i]))
                    {
                        _activeSpawners.Add(sceneSpawners[i]);
                    }
                }

                for (int i = 0; i < _activeSpawners.Count; i++)
                {
                    FactionSpawner2D spawner = _activeSpawners[i];
                    Vector3 rivalPos = FindRivalTargetPosition(spawner.Faction, spawner.transform.position);
                    spawner.ConfigureFromFloor(
                        null,
                        _factionData,
                        _obstacleMask,
                        rivalPos,
                        CanSpawnForFaction,
                        RegisterSpawnedUnit,
                        PickWeightedResidentForFaction);
                }
            }
        }

        private void OnEnable()
        {
            GameEvents.FloorGenerated += HandleFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= HandleFloorGenerated;
        }

        private void Update()
        {
            RemoveDeadUnits();
            UpdateGoblinMuster(); 

            for (int i = 0; i < _raidSettings.Count; i++)
            {
                UpdateFactionRaid(_raidSettings[i]);
            }
        }

        /// <summary>Allows external floor/run managers to explicitly set the current floor depth (1, 2, 3...).</summary>
        public void SetFloorDepth(int floorDepth)
        {
            _generatedFloorCount = Mathf.Max(1, floorDepth);
        }

        public (GameObject prefab, UnitConfig config) PickWeightedResidentForFaction(Faction faction)
        {
            FactionSpawnSet set = GetSpawnSet(faction);
            if (set == null)
            {
                return (null, null);
            }

            FloorDepthWeight weights = GetWeightsForFactionAndFloor(faction, ActiveFloorDepth);

            
            float wCommon = set.ResidentPrefab != null ? Mathf.Max(0f, weights.CommonWeight) : 0f;
            float wRare = set.RarePrefab != null ? Mathf.Max(0f, weights.RareWeight) : 0f;
            float wRarest = set.RarestPrefab != null ? Mathf.Max(0f, weights.RarestWeight) : 0f;

            float totalWeight = wCommon + wRare + wRarest;
            if (totalWeight <= 0f)
            {
                return (set.ResidentPrefab, set.ResidentConfig);
            }

            float roll = UnityEngine.Random.Range(0f, totalWeight);
            if (roll < wRarest && set.RarestPrefab != null)
            {
                return (set.RarestPrefab, set.RarestConfig != null ? set.RarestConfig : set.ResidentConfig);
            }

            if (roll < wRarest + wRare && set.RarePrefab != null)
            {
                return (set.RarePrefab, set.RareConfig != null ? set.RareConfig : set.ResidentConfig);
            }

            return (set.ResidentPrefab, set.ResidentConfig);
        }

        private FloorDepthWeight GetWeightsForFactionAndFloor(Faction faction, int floorDepth)
        {
            for (int i = 0; i < _floorWeightTables.Count; i++)
            {
                if (_floorWeightTables[i].Faction == faction)
                {
                    return _floorWeightTables[i].GetWeightsForFloor(floorDepth);
                }
            }

            return new FloorDepthWeight { FloorDepth = floorDepth, CommonWeight = 80f, RareWeight = 20f, RarestWeight = 0f };
        }

        private void ResetAllRaidTimers()
        {
            for (int i = 0; i < _raidSettings.Count; i++)
            {
                _raidSettings[i].Timer = _raidSettings[i].RaidIntervalSeconds;
                _raidSettings[i].RallyElapsed = 0f;
                _raidSettings[i].IsRallying = false;
                _raidSettings[i].RaidSquad.Clear();
            }
        }

        private void EnsureFactionBuckets()
        {
            for (int i = 0; i < _factionSets.Count; i++)
            {
                Faction f = _factionSets[i].Faction;
                if (!_unitsByFaction.ContainsKey(f))
                {
                    _unitsByFaction[f] = new List<FactionAI2D>();
                }
            }
        }

        private void HandleFloorGenerated(IFloorQuery floor)
        {
            _currentFloor = floor;            
            //Reset Exit Floor state
            ResetAllRaidTimers();

            CleanupPreviousFloorEntities();
            _unitsByFaction.Clear();
            _activeSpawners.Clear();
            _activeMimics.Clear();
            _activeGoblinBarracks.Clear();
            _activeGoblinCivilianHuts.Clear();
            _activeGoblinCivilians.Clear();
            EnsureFactionBuckets();

            if (_currentFloor == null)
            {
                return;
            }
            
            _generatedFloorCount = Mathf.Max(1, floor.Depth);

            ProcessFloorSpawnPoints(_currentFloor);
        }
        private void CleanupPreviousFloorEntities()
        {
            foreach (KeyValuePair<Faction, List<FactionAI2D>> pair in _unitsByFaction)
            {
                List<FactionAI2D> roster = pair.Value;
                if (roster == null)
                {
                    continue;
                }

                for (int i = 0; i < roster.Count; i++)
                {
                    if (roster[i] != null)
                    {
                        Destroy(roster[i].gameObject);
                    }
                }
            }

            for (int i = 0; i < _activeSpawners.Count; i++)
            {
                if (_activeSpawners[i] != null)
                {
                    Destroy(_activeSpawners[i].gameObject);
                }
            }

            for (int i = 0; i < _activeMimics.Count; i++)
            {
                if (_activeMimics[i] != null)
                {
                    Destroy(_activeMimics[i].gameObject);
                }
            }

            for (int i = 0; i < _activeGoblinBarracks.Count; i++)
            {
                if (_activeGoblinBarracks[i] != null)
                {
                    Destroy(_activeGoblinBarracks[i].gameObject);
                }
            }

            for (int i = 0; i < _activeGoblinCivilianHuts.Count; i++)
            {
                if (_activeGoblinCivilianHuts[i] != null)
                {
                    Destroy(_activeGoblinCivilianHuts[i].gameObject);
                }
            }

            for (int i = 0; i < _activeGoblinCivilians.Count; i++) 
            {
                if (_activeGoblinCivilians[i] != null)
                {
                    Destroy(_activeGoblinCivilians[i].gameObject);
                }
            }

                SlowWebTile2D[] webs = FindObjectsByType<SlowWebTile2D>(FindObjectsSortMode.None);
            for (int i = 0; i < webs.Length; i++)
            {
                if (webs[i] != null)
                {
                    Destroy(webs[i].gameObject);
                }
            }

            BroodSac2D[] sacs = FindObjectsByType<BroodSac2D>(FindObjectsSortMode.None);
            for (int i = 0; i < sacs.Length; i++)
            {
                if (sacs[i] != null)
                {
                    Destroy(sacs[i].gameObject);
                }
            }

            BonePile2D[] piles = FindObjectsByType<BonePile2D>(FindObjectsSortMode.None);
            for (int i = 0; i < piles.Length; i++)
            {
                if (piles[i] != null)
                {
                    Destroy(piles[i].gameObject);
                }
            }

            FloorCoinBait2D[] coins = FindObjectsByType<FloorCoinBait2D>(FindObjectsSortMode.None);
            for (int i = 0; i < coins.Length; i++)
            {
                if (coins[i] != null)
                {
                    Destroy(coins[i].gameObject);
                }
            }
        }

        private void ProcessFloorSpawnPoints(IFloorQuery floor)
        {
            IReadOnlyList<SpawnPoint> spawnPoints = floor.GetSpawnPoints();
            if (spawnPoints != null)
            {
                // 1. Place faction spawners on verified walkable tiles
                for (int i = 0; i < spawnPoints.Count; i++)
                {
                    SpawnPoint sp = spawnPoints[i];
                    if (sp.Type != SpawnPointType.Spawner)
                    {
                        continue;
                    }

                    FactionSpawnSet set = GetSpawnSet(sp.Faction);
                    if (set == null || set.SpawnerPrefab == null)
                    {
                        continue;
                    }

                    Vector3 safeSpawnerPos = FindNearestWalkablePosition(sp.Position, 5);
                    GameObject spawnerObj = Instantiate(set.SpawnerPrefab, safeSpawnerPos, Quaternion.identity);
                    if (spawnerObj.TryGetComponent(out GoblinBarracks barracks))
                    {
                        _activeGoblinBarracks.Add(barracks);
                    }                    
                    else if (spawnerObj.TryGetComponent(out FactionSpawner2D spawner))
                    {
                        _activeSpawners.Add(spawner);
                    }
                }

                for (int i = 0; i < _activeSpawners.Count; i++)
                {
                    FactionSpawner2D spawner = _activeSpawners[i];
                    Vector3 rivalPos = FindRivalTargetPosition(spawner.Faction, spawner.transform.position);
                    spawner.ConfigureFromFloor(
                        floor,
                        _factionData,
                        _obstacleMask,
                        rivalPos,
                        CanSpawnForFaction,
                        RegisterSpawnedUnit,
                        PickWeightedResidentForFaction);
                }

                for (int i = 0; i < _activeGoblinBarracks.Count; i++)
                {
                    GoblinBarracks barracks = _activeGoblinBarracks[i];
                    Vector3 rivalPos = FindRivalTargetPosition(Faction.Goblin, barracks.transform.position);
                    barracks.ConfigureFromFloor(
                        floor,
                        _factionData,
                        _obstacleMask,
                        rivalPos,
                        CanSpawnForFaction,
                        RegisterSpawnedUnit,
                        PickWeightedResidentForFaction);
                }

                    // 2. Place standalone enemies on verified walkable tiles (including specialists)
                    for (int i = 0; i < spawnPoints.Count; i++)
                {
                    SpawnPoint sp = spawnPoints[i];
                    if (sp.Type != SpawnPointType.SingleEnemy)
                    {
                        continue;
                    }

                    FactionSpawnSet set = GetSpawnSet(sp.Faction);
                    if (set == null)
                    {
                        continue;
                    }

                    Vector3 safeSpawnPos = FindNearestWalkablePosition(sp.Position, 5);
                    Vector2Int tileCell = floor.WorldToCell(safeSpawnPos);
                    if (!IsValidFloorTile(floor, tileCell))
                    {
                        continue;
                    }

                    ChunkIntensity intensity = floor.GetIntensityAt(tileCell);
                    UnitRole role = intensity == ChunkIntensity.Minor ? UnitRole.Guard : UnitRole.Resident;

                    if (!CanSpawnForFaction(sp.Faction, role))
                    {
                        continue;
                    }

                    GameObject prefab;
                    UnitConfig config;

                    if (role == UnitRole.Guard)
                    {
                        prefab = set.GuardPrefab;
                        config = set.GuardConfig;
                    }
                    else
                    {
                        (prefab, config) = PickWeightedResidentForFaction(sp.Faction);
                    }

                    if (prefab == null)
                    {
                        continue;
                    }

                    GameObject unitObj = Instantiate(prefab, safeSpawnPos, Quaternion.identity);

                    CombatAgent2D combat = unitObj.GetComponent<CombatAgent2D>();
                    if (combat != null && config != null)
                    {
                        combat.Initialize(config);
                    }

                    FactionAI2D ai = unitObj.GetComponent<FactionAI2D>();
                    if (ai != null)
                    {
                        ai.SetFloorQuery(floor);
                        Vector2 rivalPos = FindRivalTargetPosition(sp.Faction, safeSpawnPos);
                        ai.ConfigureRole(role, safeSpawnPos, _obstacleMask, _factionData, rivalPos);
                        RegisterSpawnedUnit(sp.Faction, ai);
                    }
                }
            }

            // 3. Populate extra neutral encounters on walkable neutral chunks
            SpawnNeutralEncounters(floor);
            SpawnMimicEncounters(floor);
            SpawnGoblinCivilianHuts(floor);
        }

        // QoL pass (Chris/Claude, Dec 6): a few strays in the Neutral chunks, mostly from the faction that has no
        // territory on this floor (each floor picks 2 of the 3 factions). Factions that do hold territory here are
        // _presentFactionStrayWeight as likely. Strays patrol the Neutral chunks (PatrolScope.Wilds).
        private void SpawnNeutralEncounters(IFloorQuery floor)
        {
            int maxStrays = Mathf.Max(_minNeutralEncounters, _extraNeutralEncounters);
            if (maxStrays <= 0)
            {
                return;
            }

            // Weighted faction list: absent factions weigh 1, present ones _presentFactionStrayWeight
            List<FactionSpawnSet> sets = new List<FactionSpawnSet>();
            List<float> weights = new List<float>();
            float totalWeight = 0f;
            for (int i = 0; i < _factionSets.Count; i++)
            {
                FactionSpawnSet set = _factionSets[i];
                if (set.Faction == Faction.Neutral || set.ResidentPrefab == null)
                {
                    continue;
                }

                bool hasTerritory = floor.GetChunkCells(set.Faction, ChunkIntensity.Minor).Count > 0
                                    || floor.GetChunkCells(set.Faction, ChunkIntensity.Major).Count > 0;
                float weight = hasTerritory ? _presentFactionStrayWeight : 1f;
                if (weight <= 0f)
                {
                    continue;
                }

                sets.Add(set);
                weights.Add(weight);
                totalWeight += weight;
            }

            // Neutral chunks have Neutral intensity (the old code asked for Minor/Major Neutral chunks, which never
            // exist, so no stray ever spawned). The start chunk is skipped.
            Vector2Int startCell = floor.TileToChunkCell(floor.WorldToCell(floor.PlayerStart));
            List<Vector2Int> candidateChunks = new List<Vector2Int>();
            foreach (Vector2Int cell in floor.GetChunkCells(Faction.Neutral, ChunkIntensity.Neutral))
            {
                if (cell != startCell)
                {
                    candidateChunks.Add(cell);
                }
            }

            if (sets.Count == 0 || candidateChunks.Count == 0)
            {
                return;
            }

            int target = UnityEngine.Random.Range(_minNeutralEncounters, maxStrays + 1);
            List<Vector3> placedPositions = new List<Vector3>();
            int spawned = 0;

            for (int attempt = 0; attempt < target * 10 && spawned < target; attempt++)
            {
                FactionSpawnSet chosenSet = PickWeightedSet(sets, weights, totalWeight);
                if (!CanSpawnForFaction(chosenSet.Faction, UnitRole.Resident))
                {
                    continue;
                }

                Vector2Int chunkCell = candidateChunks[UnityEngine.Random.Range(0, candidateChunks.Count)];
                BoundsInt bounds = floor.GetChunkTileBounds(chunkCell);
                Vector3 safePos = FindNearestWalkablePosition(GetWalkableChunkCenter(bounds), 5);

                if (!IsValidFloorTile(floor, floor.WorldToCell(safePos))
                    || Vector3.Distance(safePos, floor.PlayerStart) < _strayStartClearance)
                {
                    continue;
                }

                bool tooClose = false;
                for (int p = 0; p < placedPositions.Count; p++)
                {
                    if (Vector3.Distance(safePos, placedPositions[p]) < _minNeutralSpacing)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose)
                {
                    continue;
                }

                (GameObject prefab, UnitConfig config) = PickWeightedResidentForFaction(chosenSet.Faction);
                if (prefab == null)
                {
                    continue;
                }

                GameObject unitObj = Instantiate(prefab, safePos, Quaternion.identity);
                if (unitObj.TryGetComponent(out CombatAgent2D combat) && config != null)
                {
                    combat.Initialize(config);
                }

                if (unitObj.TryGetComponent(out FactionAI2D ai))
                {
                    ai.SetFloorQuery(floor);
                    Vector2 rivalPos = FindRivalTargetPosition(chosenSet.Faction, safePos);
                    ai.ConfigureRole(UnitRole.Resident, safePos, _obstacleMask, _factionData, rivalPos);
                    RegisterSpawnedUnit(chosenSet.Faction, ai);
                    ai.SetPatrolScope(PatrolScope.Wilds);
                }

                placedPositions.Add(safePos);
                spawned++;
            }
        }

        private void SpawnMimicEncounters(IFloorQuery floor)
        {
            if (_mimicPrefab == null || _maxMimicsPerFloor <= 0 || _mimicChestChance <= 0f)
            {
                return;
            }

            IReadOnlyList<SpawnPoint> spawnPoints = floor.GetSpawnPoints();
            if (spawnPoints == null || spawnPoints.Count == 0)
            {
                return;
            }

            int spawned = 0;

            // Primary pass: place disguised mimics 2-5 tiles away from real Chest markers
            for (int i = 0; i < spawnPoints.Count && spawned < _maxMimicsPerFloor; i++)
            {
                SpawnPoint sp = spawnPoints[i];
                if (sp.Type != SpawnPointType.Chest)
                {
                    continue;
                }

                if (Vector2.Distance(sp.Position, floor.PlayerStart) < _mimicStartClearance)
                {
                    continue;
                }

                if (UnityEngine.Random.value > _mimicChestChance)
                {
                    continue;
                }

                if (TryFindMimicSpotNearPoint(floor, sp.Position, 2f, 5f, out Vector3 mimicPos))
                {
                    SpawnMimicAt(floor, mimicPos);
                    spawned++;
                }
            }

            // Fallback pass: if no chest-adjacent mimics spawned on this seed, place one on a SingleEnemy marker in Minor/Major territory
            if (spawned == 0)
            {
                for (int i = 0; i < spawnPoints.Count && spawned < _maxMimicsPerFloor; i++)
                {
                    SpawnPoint sp = spawnPoints[i];
                    if (sp.Type != SpawnPointType.SingleEnemy)
                    {
                        continue;
                    }

                    if (Vector2.Distance(sp.Position, floor.PlayerStart) < _mimicStartClearance)
                    {
                        continue;
                    }

                    ChunkIntensity intensity = floor.GetIntensityAt(floor.WorldToCell(sp.Position));
                    if (intensity == ChunkIntensity.Neutral)
                    {
                        continue;
                    }

                    if (UnityEngine.Random.value > _mimicChestChance)
                    {
                        continue;
                    }

                    if (TryFindMimicSpotNearPoint(floor, sp.Position, 0.5f, 2.5f, out Vector3 mimicPos))
                    {
                        SpawnMimicAt(floor, mimicPos);
                        spawned++;
                    }
                }
            }
        }

        private void SpawnGoblinCivilianHuts(IFloorQuery floor)
        {
            if (_goblinCivilianHutPrefab == null || _maxGoblinCivilianHuts <= 0)
            {
                return;
            }

            List<Vector2Int> goblinChunks = new List<Vector2Int>();
            IReadOnlyList<Vector2Int> minor = floor.GetChunkCells(Faction.Goblin, ChunkIntensity.Minor);
            IReadOnlyList<Vector2Int> major = floor.GetChunkCells(Faction.Goblin, ChunkIntensity.Major);
            if (minor != null)
            {
                goblinChunks.AddRange(minor);
            }
            if (major != null)
            {
                goblinChunks.AddRange(major);
            }

            if (goblinChunks.Count == 0)
            {
                return;
            }

            int placed = 0;
            for (int attempt = 0; attempt < _maxGoblinCivilianHuts * 6 && placed < _maxGoblinCivilianHuts; attempt++)
            {
                Vector2Int chunkCell = goblinChunks[UnityEngine.Random.Range(0, goblinChunks.Count)];
                BoundsInt bounds = floor.GetChunkTileBounds(chunkCell);
                Vector3 candidate = FindNearestWalkablePosition(GetWalkableChunkCenter(bounds), 5);
                Vector2Int tileCell = floor.WorldToCell(candidate);

                if (!floor.IsOnFloor(tileCell) || !floor.IsWalkable(tileCell))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.8f, _obstacleMask) != null)
                {
                    continue;
                }

                bool tooClose = false;
                for (int h = 0; h < _activeGoblinCivilianHuts.Count; h++)
                {
                    if (_activeGoblinCivilianHuts[h] != null && Vector3.Distance(candidate, _activeGoblinCivilianHuts[h].transform.position) < 4.5f)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose)
                {
                    continue;
                }

                GameObject hutObj = Instantiate(_goblinCivilianHutPrefab, candidate, Quaternion.identity);
                if (hutObj.TryGetComponent(out GoblinCivilianHut hut))
                {
                    hut.Configure(
                        floor,
                        _factionData,
                        _obstacleMask,
                        () => _activeGoblinCivilians.Count < _maxGoblinCivilians,
                        RegisterGoblinCivilian);
                    _activeGoblinCivilianHuts.Add(hut);
                    placed++;
                }
            }
        }

        private void RegisterGoblinCivilian(GoblinCivilian civilian)
        {
            if (civilian == null || _activeGoblinCivilians.Contains(civilian))
            {
                return;
            }

            if (_activeGoblinBarracks.Count > 0 && _activeGoblinBarracks[0] != null)
            {
                civilian.SetBarracks(_activeGoblinBarracks[0]);
            }

            _activeGoblinCivilians.Add(civilian);
        }

        private void UpdateGoblinMuster()
        {
            _activeGoblinBarracks.RemoveAll(b => b == null || b.IsDestroyed);
            _activeGoblinCivilianHuts.RemoveAll(h => h == null || h.IsDestroyed);
            _activeGoblinCivilians.RemoveAll(c => c == null || !c.IsAlive);

            if (_activeGoblinBarracks.Count == 0 || _activeGoblinCivilians.Count == 0)
            {
                return;
            }

            _musterTimer -= Time.deltaTime;
            if (_musterTimer > 0f)
            {
                return;
            }

            _musterTimer = _musterCheckInterval;
            GoblinBarracks barracks = _activeGoblinBarracks[0];
            if (!barracks.NeedsTroops())
            {
                return;
            }

            GoblinCivilian closest = null;
            float bestDistSq = float.MaxValue;
            Vector3 barracksPos = barracks.transform.position;

            for (int i = 0; i < _activeGoblinCivilians.Count; i++)
            {
                GoblinCivilian civ = _activeGoblinCivilians[i];
                if (!civ.IsAvailableForMuster)
                {
                    continue;
                }

                float dSq = (civ.transform.position - barracksPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    closest = civ;
                }
            }

            if (closest != null)
            {
                closest.OrderReportToBarracks(barracks);
            }
        }

        private void SpawnMimicAt(IFloorQuery floor, Vector3 mimicPos)
        {
            GameObject mimicObj = Instantiate(_mimicPrefab, mimicPos, Quaternion.identity, transform);

            if (mimicObj.TryGetComponent(out CombatAgent2D combat) && _mimicConfig != null)
            {
                combat.Initialize(_mimicConfig);
            }

            if (mimicObj.TryGetComponent(out FactionAI2D ai))
            {
                ai.SetFloorQuery(floor);
                ai.ConfigureRole(UnitRole.Guard, mimicPos, _obstacleMask, _factionData, Vector2.zero);
            }

            if (mimicObj.TryGetComponent(out MimicAmbush2D mimic))
            {
                _activeMimics.Add(mimic);
            }
        }

        private bool TryFindMimicSpotNearPoint(IFloorQuery floor, Vector3 anchorPos, float minDist, float maxDist, out Vector3 result)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
                if (dir == Vector2.zero)
                {
                    dir = Vector2.right;
                }

                float dist = UnityEngine.Random.Range(minDist, maxDist);
                Vector3 candidate = anchorPos + (Vector3)(dir * dist);
                Vector2Int cell = floor.WorldToCell(candidate);

                if (!IsValidFloorTile(floor, cell))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.45f, _obstacleMask) != null)
                {
                    continue;
                }

                result = candidate;
                return true;
            }

            result = Vector3.zero;
            return false;
        }

        private bool TryFindOffsetMimicTile(IFloorQuery floor, Vector3 chestPos, out Vector3 mimicPos)
        {
            mimicPos = chestPos;
            Vector2Int chestCell = floor.WorldToCell(chestPos);
            Vector2Int chunkCell = floor.TileToChunkCell(chestCell);
            BoundsInt chunkBounds = floor.GetChunkTileBounds(chunkCell);

            // Pick a walkable tile 2..5 tiles away inside the same chunk so it never stacks on the real chest
            for (int attempt = 0; attempt < 16; attempt++)
            {
                int dx = UnityEngine.Random.Range(-5, 6);
                int dy = UnityEngine.Random.Range(-5, 6);
                if (Mathf.Abs(dx) < 2 && Mathf.Abs(dy) < 2)
                {
                    continue;
                }

                Vector2Int candidate = new Vector2Int(chestCell.x + dx, chestCell.y + dy);
                if (!chunkBounds.Contains(new Vector3Int(candidate.x, candidate.y, 0)))
                {
                    continue;
                }

                if (IsValidFloorTile(floor, candidate))
                {
                    mimicPos = floor.CellToWorld(candidate);
                    return true;
                }
            }

            return false;
        }

        // Roulette-wheel pick: roll 0..total and walk the list until the running sum passes the roll.
        private static FactionSpawnSet PickWeightedSet(List<FactionSpawnSet> sets, List<float> weights, float total)
        {
            float roll = UnityEngine.Random.Range(0f, total);
            for (int i = 0; i < sets.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0f)
                {
                    return sets[i];
                }
            }

            return sets[sets.Count - 1];
        }

        private bool CanSpawnForFaction(Faction faction, UnitRole role)
        {
            if (!_unitsByFaction.TryGetValue(faction, out List<FactionAI2D> roster))
            {
                return true;
            }

            int livingCount = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i] != null && roster[i].IsAlive && roster[i].Role == role)
                {
                    livingCount++;
                }
            }

            int cap = role == UnitRole.Guard ? _maxGuardsPerFaction : _maxResidentsPerFaction;
            return livingCount < cap;
        }

        private void RegisterSpawnedUnit(Faction faction, FactionAI2D unit)
        {
            if (unit == null)
            {
                return;
            }

            if (!_unitsByFaction.TryGetValue(faction, out List<FactionAI2D> roster))
            {
                roster = new List<FactionAI2D>();
                _unitsByFaction[faction] = roster;
            }

            if (!roster.Contains(unit))
            {
                roster.Add(unit);

                // QoL pass: elites (the Rare and Rarest tiers) patrol only their faction's Major chunks;
                // commons patrol all of its territory. Every spawn path ends here, so one check covers them all.
                unit.SetPatrolScope(IsElite(faction, unit.Stats) ? PatrolScope.Stronghold : PatrolScope.Territory);
            }
        }

        // An elite is a unit using its faction's Rare or Rarest config (e.g. Slinger and Orc for goblins).
        private bool IsElite(Faction faction, UnitConfig stats)
        {
            FactionSpawnSet set = GetSpawnSet(faction);
            if (set == null || stats == null)
            {
                return false;
            }

            return (set.RareConfig != null && stats == set.RareConfig)
                || (set.RarestConfig != null && stats == set.RarestConfig);
        }

        private void RemoveDeadUnits()
        {
            _activeSpawners.RemoveAll(s => s == null || s.IsDestroyed);
            _activeMimics.RemoveAll(m => m == null);

            foreach (KeyValuePair<Faction, List<FactionAI2D>> pair in _unitsByFaction)
            {
                pair.Value.RemoveAll(u => u == null || !u.IsAlive);
            }
        }

        private void UpdateFactionRaid(FactionRaidSettings cfg)
        {
            cfg.RaidSquad.RemoveAll(u => u == null || !u.IsAlive);

            if (!cfg.IsRallying)
            {
                cfg.Timer -= Time.deltaTime;
                if (cfg.Timer > 0f)
                {
                    return;
                }

                List<FactionAI2D> availableResidents = GetAvailableResidents(cfg.Faction);
                if (availableResidents.Count < cfg.MinResidentsToRally)
                {
                    cfg.Timer = 3f;
                    return;
                }

                FactionSpawner2D homeSpawner = GetActiveSpawner(cfg.Faction);
                Vector2 origin = homeSpawner != null
                    ? (Vector2)homeSpawner.transform.position
                    : (cfg.Faction == Faction.Goblin && _activeGoblinBarracks.Count > 0)
                    ? (Vector2)_activeGoblinBarracks[0].transform.position
                    : (Vector2)availableResidents[0].transform.position;

                Vector3 targetPos = FindRivalTargetPosition(cfg.Faction, origin);
                if (targetPos == Vector3.zero)
                {
                    cfg.Timer = cfg.RaidIntervalSeconds;
                    return;
                }

                Vector2 toTarget = ((Vector2)targetPos - origin).normalized;
                if (toTarget == Vector2.zero)
                {
                    toTarget = Vector2.right;
                }

                Vector2 rawRally = origin + toTarget * cfg.RallyOffsetDistance;
                cfg.ActiveRallyPoint = FindNearestWalkablePosition(rawRally, 4);

                cfg.RaidSquad.Clear();

                // Dec 6: take the residents closest to the rally point, not the first ones on the roster. With
                // territory patrols, the first ones could be on the far side of the territory and miss the rally.
                // Sort compares squared distances (no square root needed just to order them).
                Vector2 rallyPoint = cfg.ActiveRallyPoint;
                availableResidents.Sort((a, b) =>
                    ((Vector2)a.transform.position - rallyPoint).sqrMagnitude.CompareTo(
                    ((Vector2)b.transform.position - rallyPoint).sqrMagnitude));

                for (int i = 0; i < cfg.MinResidentsToRally; i++)
                {
                    FactionAI2D unit = availableResidents[i];
                    unit.BeginRally(cfg.ActiveRallyPoint);
                    cfg.RaidSquad.Add(unit);
                }

                cfg.RallyElapsed = 0f;
                cfg.IsRallying = true;
                return;
            }

            if (cfg.RaidSquad.Count < 2)
            {
                AbortAndReleaseSquad(cfg);
                return;
            }

            cfg.RallyElapsed += Time.deltaTime;
            bool timedOut = cfg.RallyElapsed >= _rallyTimeoutSeconds;

            List<FactionAI2D> assembledUnits = new List<FactionAI2D>();
            for (int i = 0; i < cfg.RaidSquad.Count; i++)
            {
                if (cfg.RaidSquad[i].IsAtRallyPoint(2.25f))
                {
                    assembledUnits.Add(cfg.RaidSquad[i]);
                }
            }

            bool allAssembled = assembledUnits.Count == cfg.RaidSquad.Count;

            if (allAssembled || timedOut)
            {
                if (assembledUnits.Count >= 2)
                {
                    for (int i = 0; i < cfg.RaidSquad.Count; i++)
                    {
                        if (!assembledUnits.Contains(cfg.RaidSquad[i]))
                        {
                            cfg.RaidSquad[i].CancelRally();
                        }
                    }

                    FactionSpawner2D homeSpawner = GetActiveSpawner(cfg.Faction);
                    Vector2 origin = homeSpawner != null ? (Vector2)homeSpawner.transform.position : cfg.ActiveRallyPoint;
                    Vector3 finalTarget = FindRivalTargetPosition(cfg.Faction, origin);

                    if (finalTarget != Vector3.zero)
                    {
                        PlayRaidCueSound(cfg, origin);
                        GameEvents.RaiseRaidStarted(cfg.Faction, finalTarget);

                        for (int i = 0; i < assembledUnits.Count; i++)
                        {
                            assembledUnits[i].TriggerRaidState(finalTarget);
                        }

                        cfg.RaidSquad.Clear();
                        cfg.IsRallying = false;
                        cfg.Timer = cfg.RaidIntervalSeconds;
                    }
                    else
                    {
                        AbortAndReleaseSquad(cfg);
                    }
                }
                else
                {
                    AbortAndReleaseSquad(cfg);
                }
            }
        }

        private void AbortAndReleaseSquad(FactionRaidSettings cfg)
        {
            for (int i = 0; i < cfg.RaidSquad.Count; i++)
            {
                if (cfg.RaidSquad[i] != null && cfg.RaidSquad[i].IsAlive)
                {
                    cfg.RaidSquad[i].CancelRally();
                }
            }

            cfg.RaidSquad.Clear();
            cfg.RallyElapsed = 0f;
            cfg.IsRallying = false;
            cfg.Timer = cfg.RaidIntervalSeconds;
        }

        private void PlayRaidCueSound(FactionRaidSettings cfg, Vector2 origin)
        {
            if (cfg.RaidHornCue != null)
            {
                AudioSource.PlayClipAtPoint(cfg.RaidHornCue, origin, SoundSettings.SfxVolume);
            }
            else
            {
                Debug.Log($"[RaidCue] {cfg.Faction} war horn sounded at {origin}!");
            }
        }

        private List<FactionAI2D> GetAvailableResidents(Faction faction)
        {
            List<FactionAI2D> result = new List<FactionAI2D>();
            if (!_unitsByFaction.TryGetValue(faction, out List<FactionAI2D> roster))
            {
                return result;
            }

            for (int i = 0; i < roster.Count; i++)
            {
                FactionAI2D unit = roster[i];
                if (unit != null && unit.IsAlive && unit.Role == UnitRole.Resident &&
                    unit.CurrentState != AIState.Raid && unit.CurrentState != AIState.Rally)
                {
                    result.Add(unit);
                }
            }

            return result;
        }

        private FactionSpawner2D GetActiveSpawner(Faction faction)
        {
            for (int i = 0; i < _activeSpawners.Count; i++)
            {
                if (_activeSpawners[i] != null && !_activeSpawners[i].IsDestroyed && _activeSpawners[i].Faction == faction)
                {
                    return _activeSpawners[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Targets the nearest hostile Minor chunk first (if defenders exist),
        /// otherwise falls back to the nearest hostile Major chunk / spawner.
        /// </summary>
        private Vector3 FindRivalTargetPosition(Faction sourceFaction, Vector3 originPos)
        {
            // 1. Check nearest hostile Minor chunk first
            if (_currentFloor != null)
            {
                Vector3 bestMinorTarget = Vector3.zero;
                float bestMinorDist = float.MaxValue;

                for (int i = 0; i < _factionSets.Count; i++)
                {
                    Faction candidateFaction = _factionSets[i].Faction;
                    if (candidateFaction == sourceFaction)
                    {
                        continue;
                    }

                    if (_factionData != null && !_factionData.IsHostile(sourceFaction, candidateFaction))
                    {
                        continue;
                    }

                    IReadOnlyList<Vector2Int> minorChunks = _currentFloor.GetChunkCells(candidateFaction, ChunkIntensity.Minor);
                    if (minorChunks == null)
                    {
                        continue;
                    }

                    for (int c = 0; c < minorChunks.Count; c++)
                    {
                        BoundsInt chunkBounds = _currentFloor.GetChunkTileBounds(minorChunks[c]);
                        Vector3 worldPos = GetWalkableChunkCenter(chunkBounds);

                        // Only target Minor chunks that still have living hostile defenders nearby
                        if (!HasLivingHostilesNear(worldPos, candidateFaction, 6f))
                        {
                            continue;
                        }

                        float dist = Vector3.Distance(originPos, worldPos);
                        if (dist < bestMinorDist)
                        {
                            bestMinorDist = dist;
                            bestMinorTarget = worldPos;
                        }
                    }
                }

                if (bestMinorTarget != Vector3.zero)
                {
                    return bestMinorTarget;
                }
            }

            // 2. Fallback: nearest hostile Major chunk spawner
            Vector3 bestMajorTarget = Vector3.zero;
            float bestMajorDist = float.MaxValue;

            for (int i = 0; i < _activeSpawners.Count; i++)
            {
                FactionSpawner2D candidate = _activeSpawners[i];
                if (candidate == null || candidate.IsDestroyed || candidate.Faction == sourceFaction)
                {
                    continue;
                }

                if (_factionData != null && !_factionData.IsHostile(sourceFaction, candidate.Faction))
                {
                    continue;
                }

                float dist = Vector3.Distance(originPos, candidate.transform.position);
                if (dist < bestMajorDist)
                {
                    bestMajorDist = dist;
                    bestMajorTarget = candidate.transform.position;
                }
            }

            if (sourceFaction != Faction.Goblin && _activeGoblinBarracks.Count > 0 && !_activeGoblinBarracks[0].IsDestroyed)
            {
                float dist = Vector3.Distance(originPos, _activeGoblinBarracks[0].transform.position);
                if(dist < bestMajorDist)
                {
                    bestMajorDist = dist;
                    bestMajorTarget = _activeGoblinBarracks[0].transform.position;
                }
            }

                if (bestMajorTarget == Vector3.zero && _currentFloor != null)
            {
                for (int i = 0; i < _factionSets.Count; i++)
                {
                    Faction candidateFaction = _factionSets[i].Faction;
                    if (candidateFaction == sourceFaction)
                    {
                        continue;
                    }

                    if (_factionData != null && !_factionData.IsHostile(sourceFaction, candidateFaction))
                    {
                        continue;
                    }

                    IReadOnlyList<Vector2Int> majorChunks = _currentFloor.GetChunkCells(candidateFaction, ChunkIntensity.Major);
                    if (majorChunks != null && majorChunks.Count > 0)
                    {
                        BoundsInt chunkBounds = _currentFloor.GetChunkTileBounds(majorChunks[0]);
                        return GetWalkableChunkCenter(chunkBounds);
                    }
                }
            }

            return bestMajorTarget;
        }

        private Vector3 GetWalkableChunkCenter(BoundsInt chunkBounds)
        {
            if (_currentFloor == null)
            {
                return Vector3.zero;
            }

            Vector2Int centerTile = new Vector2Int(
                Mathf.RoundToInt(chunkBounds.center.x),
                Mathf.RoundToInt(chunkBounds.center.y));

            if (IsValidFloorTile(_currentFloor, centerTile))
            {
                return _currentFloor.CellToWorld(centerTile);
            }

            // Spiral outward up to 6 tiles to find the nearest walkable floor tile inside the chunk
            for (int radius = 1; radius <= 6; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius)
                        {
                            continue;
                        }

                        Vector2Int candidate = new Vector2Int(centerTile.x + dx, centerTile.y + dy);
                        if (chunkBounds.Contains(new Vector3Int(candidate.x, candidate.y, 0)) &&
                            IsValidFloorTile(_currentFloor, candidate))
                        {
                            return _currentFloor.CellToWorld(candidate);
                        }
                    }
                }
            }

            return _currentFloor.CellToWorld(centerTile);
        }

        private Vector3 FindNearestWalkablePosition(Vector3 rawPos, int maxRadiusTiles = 5)
        {
            if (_currentFloor != null)
            {
                Vector2Int originCell = _currentFloor.WorldToCell(rawPos);
                if (IsValidFloorTile(_currentFloor, originCell))
                {
                    return _currentFloor.CellToWorld(originCell);
                }

                for (int radius = 1; radius <= maxRadiusTiles; radius++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        for (int dy = -radius; dy <= radius; dy++)
                        {
                            if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius)
                            {
                                continue;
                            }

                            Vector2Int candidate = new Vector2Int(originCell.x + dx, originCell.y + dy);
                            if (IsValidFloorTile(_currentFloor, candidate))
                            {
                                return _currentFloor.CellToWorld(candidate);
                            }
                        }
                    }
                }
            }
            else
            {
                if (Physics2D.OverlapCircle(rawPos, 0.35f, _obstacleMask) == null)
                {
                    return rawPos;
                }

                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI * 2f / 12f;
                    Vector3 candidate = rawPos + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 1.1f;
                    if (Physics2D.OverlapCircle(candidate, 0.35f, _obstacleMask) == null)
                    {
                        return candidate;
                    }
                }
            }

            return rawPos;
        }

        private bool HasLivingHostilesNear(Vector3 center, Faction targetFaction, float radius)
        {
            if (!_unitsByFaction.TryGetValue(targetFaction, out List<FactionAI2D> roster))
            {
                return false;
            }

            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i] != null && roster[i].IsAlive &&
                    Vector3.Distance(center, roster[i].transform.position) <= radius)
                {
                    return true;
                }
            }

            return false;
        }
        private FactionSpawnSet GetSpawnSet(Faction faction)
        {
            for (int i = 0; i < _factionSets.Count; i++)
            {
                if (_factionSets[i].Faction == faction)
                {
                    return _factionSets[i];
                }
            }

            return null;
        }
        private static bool IsValidFloorTile(IFloorQuery floor, Vector2Int cell)
        {
            return floor != null && floor.IsOnFloor(cell) && floor.IsWalkable(cell);
        }
    }
}

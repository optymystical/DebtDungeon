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

        [Header("Residents")]        
        public GameObject ResidentPrefab;
        public UnitConfig ResidentConfig;       
        public GameObject RarePrefab;
        public UnitConfig RareConfig;        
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
    public struct FloorPacingSettings
    {
        [Min(1)] public int FloorDepth;        
        [Min(0.25f)] public float SpawnIntervalMultiplier;
        [Min(1)] public int MaxResidentsPerFaction;
        [Min(1)] public int MaxGuardsPerFaction;
        [Min(1)] public int MaxGoblinCivilians;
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
    /// enforces map-wide population caps per faction, manages faction-specific structures
    /// (Goblin Barracks/Huts, Spider Pits/Brood Sacs, Undead Crypts/Graveyards),
    /// and runs per-faction raid timers.
    /// </summary>
    public class FactionFloorDirector : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private FactionData _factionData;
        [SerializeField] private LayerMask _obstacleMask;

        [Header("Floor Scaling")]
        [SerializeField, Min(0)] private int _debugFloorDepthOverride = 0;
        [Tooltip("Chase speed multiplier on Floor 1 so new players aren't outrun.")]
        [SerializeField, Range(0.5f, 1f)] private float _floor1ChaseSpeedMultiplier = 0.75f;
        [SerializeField]
        private List<FloorPacingSettings> _floorPacing = new List<FloorPacingSettings>
        {
            new FloorPacingSettings { FloorDepth = 1, SpawnIntervalMultiplier = 1.45f, MaxResidentsPerFaction = 6, MaxGuardsPerFaction = 2, MaxGoblinCivilians = 6 },
            new FloorPacingSettings { FloorDepth = 2, SpawnIntervalMultiplier = 1.00f, MaxResidentsPerFaction = 8, MaxGuardsPerFaction = 3, MaxGoblinCivilians = 8 },
            new FloorPacingSettings { FloorDepth = 3, SpawnIntervalMultiplier = 0.75f, MaxResidentsPerFaction = 10, MaxGuardsPerFaction = 4, MaxGoblinCivilians = 10 }
        };
        [SerializeField]
        private List<FactionFloorWeightTable> _floorWeightTables = new List<FactionFloorWeightTable>
        {
            new FactionFloorWeightTable { Faction = Faction.Goblin },
            new FactionFloorWeightTable { Faction = Faction.Spider },
            new FactionFloorWeightTable { Faction = Faction.Undead }
        };

        [Header("Faction Prefab Sets")]
        [SerializeField] private List<FactionSpawnSet> _factionSets = new List<FactionSpawnSet>();

        [Header("Fallback Population Caps (Used If Pacing Table Is Empty)")]
        [SerializeField, Min(1)] private int _maxResidentsPerFaction = 6;
        [SerializeField, Min(1)] private int _maxGuardsPerFaction = 2;

        [Header("Neutral Strays")]
        [SerializeField, Min(0)] private int _minNeutralEncounters = 2;
        [SerializeField, Min(0)] private int _extraNeutralEncounters = 3;
        [SerializeField, Min(1f)] private float _minNeutralSpacing = 4.5f;
        [SerializeField, Range(0f, 1f)] private float _presentFactionStrayWeight = 0.5f;
        [SerializeField, Min(0f)] private float _strayStartClearance = 14f;

        [Tooltip("QA fix: extra huts, sacs and graveyards keep at least this far from every other structure.")]
        [SerializeField] private float _minStructureSpacing = 6f;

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

        [Header("Spider Pit & Brood Sacks")]
        [SerializeField] private GameObject _spiderBroodSacPrefab;
        [SerializeField, Min(1)] private int _maxBroodSacsPerFloor = 3;

        [Header("Undead Crypt & Graveyards")]
        [SerializeField] private GameObject _undeadGraveyardPrefab;
        [SerializeField, Min(1)] private int _maxUndeadGraveyardsPerFloor = 2;

        [Header("Raid Scheduler")]
        [SerializeField]
        private List<FactionRaidSettings> _raidSettings = new List<FactionRaidSettings>
        {
            new FactionRaidSettings { Faction = Faction.Goblin, RaidIntervalSeconds = 45f, MinResidentsToRally = 4 },
            new FactionRaidSettings { Faction = Faction.Spider, RaidIntervalSeconds = 50f, MinResidentsToRally = 4 },
            new FactionRaidSettings { Faction = Faction.Undead, RaidIntervalSeconds = 55f, MinResidentsToRally = 4 }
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
        private readonly List<SpiderPitSpawner> _activeSpiderPits = new List<SpiderPitSpawner>();
        private readonly List<UndeadCrypt> _activeUndeadCrypts = new List<UndeadCrypt>();
        private readonly List<UndeadGraveyard> _activeUndeadGraveyards = new List<UndeadGraveyard>();

        private IFloorQuery _currentFloor;
        private int _generatedFloorCount;
        private float _musterTimer;

        public int ActiveFloorDepth => _debugFloorDepthOverride > 0
            ? _debugFloorDepthOverride
            : Mathf.Max(1, _generatedFloorCount);

        private FloorPacingSettings GetPacingForCurrentFloor()
        {
            int floorDepth = ActiveFloorDepth;
            if (_floorPacing == null || _floorPacing.Count == 0)
            {
                return new FloorPacingSettings
                {
                    FloorDepth = floorDepth,
                    SpawnIntervalMultiplier = floorDepth <= 1 ? 1.45f : (floorDepth == 2 ? 1f : 0.75f),
                    MaxResidentsPerFaction = _maxResidentsPerFaction + Mathf.Max(0, floorDepth - 1) * 2,
                    MaxGuardsPerFaction = _maxGuardsPerFaction + Mathf.Max(0, floorDepth - 1),
                    MaxGoblinCivilians = _maxGoblinCivilians + Mathf.Max(0, floorDepth - 1) * 2
                };
            }

            FloorPacingSettings best = _floorPacing[0];
            int bestDepth = int.MinValue;

            for (int i = 0; i < _floorPacing.Count; i++)
            {
                FloorPacingSettings entry = _floorPacing[i];
                if (entry.FloorDepth <= floorDepth && entry.FloorDepth >= bestDepth)
                {
                    best = entry;
                    bestDepth = entry.FloorDepth;
                }
            }

            return best;
        }

        private float GetChaseMultiplierForCurrentFloor()
        {
            return ActiveFloorDepth <= 1 ? _floor1ChaseSpeedMultiplier : 1f;
        }

        private void Awake()
        {
            ResetAllRaidTimers();
            EnsureFactionBuckets();
        }

        private void Start()
        {
            if (_currentFloor == null)
            {
                FactionSpawner2D[] sceneSpawners = FindObjectsByType<FactionSpawner2D>(FindObjectsSortMode.None);
                for (int i = 0; i < sceneSpawners.Length; i++)
                {
                    if (sceneSpawners[i] != null && !_activeSpawners.Contains(sceneSpawners[i]))
                    {
                        _activeSpawners.Add(sceneSpawners[i]);
                    }
                }

                float intervalMult = GetPacingForCurrentFloor().SpawnIntervalMultiplier;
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
                    spawner.SetSpawnIntervalMultiplier(intervalMult);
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
            PlayerFlowField.SetFloor(floor);
            ResetAllRaidTimers();

            CleanupPreviousFloorEntities();
            _unitsByFaction.Clear();
            _activeSpawners.Clear();
            _activeMimics.Clear();
            _activeGoblinBarracks.Clear();
            _activeGoblinCivilianHuts.Clear();
            _activeGoblinCivilians.Clear();
            _activeSpiderPits.Clear();
            _activeUndeadCrypts.Clear();
            _activeUndeadGraveyards.Clear();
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
                        UnitPoolManager.Despawn(roster[i].gameObject);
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

            for (int i = 0; i < _activeSpiderPits.Count; i++)
            {
                if (_activeSpiderPits[i] != null)
                {
                    Destroy(_activeSpiderPits[i].gameObject);
                }
            }

            for (int i = 0; i < _activeUndeadCrypts.Count; i++)
            {
                if (_activeUndeadCrypts[i] != null)
                {
                    Destroy(_activeUndeadCrypts[i].gameObject);
                }
            }

            for (int i = 0; i < _activeUndeadGraveyards.Count; i++)
            {
                if (_activeUndeadGraveyards[i] != null)
                {
                    Destroy(_activeUndeadGraveyards[i].gameObject);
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
            float spawnIntervalMult = GetPacingForCurrentFloor().SpawnIntervalMultiplier;
            IReadOnlyList<SpawnPoint> spawnPoints = floor.GetSpawnPoints();
            if (spawnPoints != null)
            {
                // Place faction main structures on verified walkable tiles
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
                    else if (spawnerObj.TryGetComponent(out SpiderPitSpawner spiderPit))
                    {
                        _activeSpiderPits.Add(spiderPit);
                    }
                    else if (spawnerObj.TryGetComponent(out UndeadCrypt crypt))
                    {
                        _activeUndeadCrypts.Add(crypt);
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
                    spawner.SetSpawnIntervalMultiplier(spawnIntervalMult);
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

                for (int i = 0; i < _activeSpiderPits.Count; i++)
                {
                    SpiderPitSpawner pit = _activeSpiderPits[i];
                    Vector3 rivalPos = FindRivalTargetPosition(Faction.Spider, pit.transform.position);
                    pit.ConfigureFromFloor(
                        floor,
                        _factionData,
                        _obstacleMask,
                        rivalPos,
                        CanSpawnForFaction,
                        RegisterSpawnedUnit,
                        PickWeightedResidentForFaction);
                    pit.SetSpawnIntervalMultiplier(spawnIntervalMult);
                }

                // Core v1.18: place faction side structures at FloorGen SideStructure markers
                int placedHuts = 0;
                int placedSacs = 0;
                int placedGraveyards = 0;

                for (int i = 0; i < spawnPoints.Count; i++)
                {
                    SpawnPoint sp = spawnPoints[i];
                    if (sp.Type != SpawnPointType.SideStructure)
                    {
                        continue;
                    }

                    Vector3 safePos = FindNearestWalkablePosition(sp.Position, 5);
                    Vector3 rivalPos = FindRivalTargetPosition(sp.Faction, safePos);

                    if (sp.Faction == Faction.Goblin && _goblinCivilianHutPrefab != null && placedHuts < _maxGoblinCivilianHuts)
                    {
                        GameObject hutObj = Instantiate(_goblinCivilianHutPrefab, safePos, Quaternion.identity);
                        if (hutObj.TryGetComponent(out GoblinCivilianHut hut))
                        {
                            int maxCivs = Mathf.Max(1, GetPacingForCurrentFloor().MaxGoblinCivilians);
                            hut.Configure(
                                floor,
                                _factionData,
                                _obstacleMask,
                                () => _activeGoblinCivilians.Count < maxCivs,
                                RegisterGoblinCivilian);
                            hut.SetSpawnIntervalMultiplier(spawnIntervalMult);
                            _activeGoblinCivilianHuts.Add(hut);
                            placedHuts++;
                        }
                    }
                    else if (sp.Faction == Faction.Spider && _spiderBroodSacPrefab != null && placedSacs < _maxBroodSacsPerFloor)
                    {
                        GameObject sacObj = Instantiate(_spiderBroodSacPrefab, safePos, Quaternion.identity);
                        if (sacObj.TryGetComponent(out BroodSac2D sac))
                        {
                            SpiderPitSpawner nearestPit = FindNearestSpiderPit(safePos);
                            sac.SetupFromPit(
                                nearestPit,
                                floor,
                                _factionData,
                                _obstacleMask,
                                rivalPos,
                                CanSpawnForFaction,
                                RegisterSpawnedUnit,
                                PickWeightedResidentForFaction);
                            placedSacs++;
                        }
                    }
                    else if (sp.Faction == Faction.Undead && _undeadGraveyardPrefab != null && placedGraveyards < _maxUndeadGraveyardsPerFloor)
                    {
                        GameObject gyObj = Instantiate(_undeadGraveyardPrefab, safePos, Quaternion.identity);
                        if (gyObj.TryGetComponent(out UndeadGraveyard graveyard))
                        {
                            graveyard.Configure(
                                floor,
                                _factionData,
                                _obstacleMask,
                                rivalPos,
                                CanSpawnForFaction,
                                RegisterSpawnedUnit,
                                PickWeightedResidentForFaction);
                            graveyard.SetSpawnIntervalMultiplier(spawnIntervalMult);
                            _activeUndeadGraveyards.Add(graveyard);
                            placedGraveyards++;
                        }
                    }
                }

                // Place standalone enemies on verified walkable tiles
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

                    GameObject unitObj = UnitPoolManager.Spawn(prefab, safeSpawnPos, Quaternion.identity);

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

                        if (unitObj.TryGetComponent(out SpiderBroodSummoner summoner))
                        {
                            SpiderPitSpawner nearestPit = FindNearestSpiderPit(safeSpawnPos);
                            if (nearestPit != null)
                            {
                                summoner.Configure(nearestPit, CanSpawnForFaction);
                            }
                            else
                            {
                                summoner.ConfigureDirect(
                                    floor,
                                    _factionData,
                                    _obstacleMask,
                                    safeSpawnPos,
                                    rivalPos,
                                    PickWeightedResidentForFaction,
                                    RegisterSpawnedUnit,
                                    CanSpawnForFaction);
                            }
                        }
                    }
                }
            }

            // Populate neutral encounters
            SpawnNeutralEncounters(floor);
            SpawnMimicEncounters(floor);
            SpawnGoblinCivilianHuts(floor);
            SpawnSpiderBroodSacs(floor);
            SpawnUndeadGraveyardsAndCrypts(floor);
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
            if (_goblinCivilianHutPrefab == null || _activeGoblinCivilianHuts.Count >= _maxGoblinCivilianHuts)
            {
                return;
            }

            FloorPacingSettings pacing = GetPacingForCurrentFloor();
            int maxCiviliansForFloor = Mathf.Max(1, pacing.MaxGoblinCivilians);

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

            for (int attempt = 0; attempt < _maxGoblinCivilianHuts * 6 && _activeGoblinCivilianHuts.Count < _maxGoblinCivilianHuts; attempt++)
            {
                Vector2Int chunkCell = goblinChunks[UnityEngine.Random.Range(0, goblinChunks.Count)];
                BoundsInt bounds = floor.GetChunkTileBounds(chunkCell);
                Vector3 candidate = FindNearestWalkablePosition(GetWalkableChunkCenter(bounds), 5);
                Vector2Int tileCell = floor.WorldToCell(candidate);

                if (!IsValidFloorTile(floor, tileCell))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.8f, _obstacleMask) != null)
                {
                    continue;
                }

                if (IsTooCloseToStructure(candidate))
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
                        () => _activeGoblinCivilians.Count < maxCiviliansForFloor,
                        RegisterGoblinCivilian);
                    hut.SetSpawnIntervalMultiplier(pacing.SpawnIntervalMultiplier);
                    _activeGoblinCivilianHuts.Add(hut);
                }
            }
        }
        
        private void RegisterGoblinCivilian(GoblinCivilian civilian)
        {
            if (civilian == null || _activeGoblinCivilians.Contains(civilian))
            {
                return;
            }

            GoblinBarracks nearestBarracks = FindNearestGoblinBarracks(civilian.transform.position);
            if (nearestBarracks != null)
            {
                civilian.SetBarracks(nearestBarracks);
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

            for (int b = 0; b < _activeGoblinBarracks.Count; b++)
            {
                GoblinBarracks barracks = _activeGoblinBarracks[b];
                if (barracks == null || barracks.IsDestroyed || !barracks.NeedsTroops())
                {
                    continue;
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
                    break;
                }
            }
        }

        private void SpawnSpiderBroodSacs(IFloorQuery floor)
        {
            int existingSacs = FindObjectsByType<BroodSac2D>(FindObjectsSortMode.None).Length;
            if (_spiderBroodSacPrefab == null || existingSacs >= _maxBroodSacsPerFloor)
            {
                return;
            }

            List<Vector2Int> spiderChunks = new List<Vector2Int>();
            IReadOnlyList<Vector2Int> minor = floor.GetChunkCells(Faction.Spider, ChunkIntensity.Minor);
            IReadOnlyList<Vector2Int> major = floor.GetChunkCells(Faction.Spider, ChunkIntensity.Major);
            if (minor != null)
            {
                spiderChunks.AddRange(minor);
            }
            if (major != null)
            {
                spiderChunks.AddRange(major);
            }

            if (spiderChunks.Count == 0)
            {
                return;
            }

            int placed = 0;
            for (int attempt = 0; attempt < _maxBroodSacsPerFloor * 6 && existingSacs + placed < _maxBroodSacsPerFloor; attempt++)
            {
                Vector2Int chunkCell = spiderChunks[UnityEngine.Random.Range(0, spiderChunks.Count)];
                BoundsInt bounds = floor.GetChunkTileBounds(chunkCell);
                Vector3 candidate = FindNearestWalkablePosition(GetWalkableChunkCenter(bounds), 5);
                Vector2Int tileCell = floor.WorldToCell(candidate);

                if (!IsValidFloorTile(floor, tileCell))
                {
                    continue;
                }

                if (Physics2D.OverlapCircle(candidate, 0.6f, _obstacleMask) != null)
                {
                    continue;
                }

                if (IsTooCloseToStructure(candidate))
                {
                    continue;
                }

                GameObject sacObj = Instantiate(_spiderBroodSacPrefab, candidate, Quaternion.identity);
                if (sacObj.TryGetComponent(out BroodSac2D sac))
                {
                    SpiderPitSpawner nearestPit = FindNearestSpiderPit(candidate);
                    Vector3 rivalPos = FindRivalTargetPosition(Faction.Spider, candidate);
                    sac.SetupFromPit(
                        nearestPit,
                        floor,
                        _factionData,
                        _obstacleMask,
                        rivalPos,
                        CanSpawnForFaction,
                        RegisterSpawnedUnit,
                        PickWeightedResidentForFaction);
                }

                placed++;
            }
        }

        private void SpawnUndeadGraveyardsAndCrypts(IFloorQuery floor)
        {
            float spawnIntervalMult = GetPacingForCurrentFloor().SpawnIntervalMultiplier;

            if (_undeadGraveyardPrefab != null && _activeUndeadGraveyards.Count < _maxUndeadGraveyardsPerFloor)
            {
                List<Vector2Int> undeadChunks = new List<Vector2Int>();
                IReadOnlyList<Vector2Int> minor = floor.GetChunkCells(Faction.Undead, ChunkIntensity.Minor);
                IReadOnlyList<Vector2Int> major = floor.GetChunkCells(Faction.Undead, ChunkIntensity.Major);
                if (minor != null)
                {
                    undeadChunks.AddRange(minor);
                }
                if (major != null)
                {
                    undeadChunks.AddRange(major);
                }

                for (int attempt = 0; attempt < _maxUndeadGraveyardsPerFloor * 6 && _activeUndeadGraveyards.Count < _maxUndeadGraveyardsPerFloor; attempt++)
                {
                    if (undeadChunks.Count == 0)
                    {
                        break;
                    }

                    Vector2Int chunkCell = undeadChunks[UnityEngine.Random.Range(0, undeadChunks.Count)];
                    BoundsInt bounds = floor.GetChunkTileBounds(chunkCell);
                    Vector3 candidate = FindNearestWalkablePosition(GetWalkableChunkCenter(bounds), 5);
                    Vector2Int tileCell = floor.WorldToCell(candidate);

                    if (!IsValidFloorTile(floor, tileCell))
                    {
                        continue;
                    }

                    if (Physics2D.OverlapCircle(candidate, 0.75f, _obstacleMask) != null)
                    {
                        continue;
                    }

                    if (IsTooCloseToStructure(candidate))
                    {
                        continue;
                    }

                    GameObject gyObj = Instantiate(_undeadGraveyardPrefab, candidate, Quaternion.identity);
                    if (gyObj.TryGetComponent(out UndeadGraveyard graveyard))
                    {
                        Vector3 rivalPos = FindRivalTargetPosition(Faction.Undead, candidate);
                        graveyard.Configure(
                            floor,
                            _factionData,
                            _obstacleMask,
                            rivalPos,
                            CanSpawnForFaction,
                            RegisterSpawnedUnit,
                            PickWeightedResidentForFaction);
                        graveyard.SetSpawnIntervalMultiplier(spawnIntervalMult);
                        _activeUndeadGraveyards.Add(graveyard);
                    }
                }
            }

            for (int i = 0; i < _activeUndeadCrypts.Count; i++)
            {
                UndeadCrypt crypt = _activeUndeadCrypts[i];
                if (crypt == null)
                {
                    continue;
                }

                Vector3 rivalPos = FindRivalTargetPosition(Faction.Undead, crypt.transform.position);
                crypt.ConfigureFromFloor(
                    floor,
                    _factionData,
                    _obstacleMask,
                    rivalPos,
                    CanSpawnForFaction,
                    RegisterSpawnedUnit,
                    PickWeightedResidentForFaction,
                    _activeUndeadGraveyards);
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
                ai.SetChaseSpeedMultiplier(GetChaseMultiplierForCurrentFloor());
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

            FloorPacingSettings pacing = GetPacingForCurrentFloor();
            int cap = role == UnitRole.Guard
                ? Mathf.Max(1, pacing.MaxGuardsPerFaction)
                : Mathf.Max(1, pacing.MaxResidentsPerFaction);
            return livingCount < cap;
        }

        private void RegisterSpawnedUnit(Faction faction, FactionAI2D unit)
        {
            if (unit == null)
            {
                return;
            }

            unit.SetChaseSpeedMultiplier(GetChaseMultiplierForCurrentFloor());

            if (!_unitsByFaction.TryGetValue(faction, out List<FactionAI2D> roster))
            {
                roster = new List<FactionAI2D>();
                _unitsByFaction[faction] = roster;
            }

            if (!roster.Contains(unit))
            {
                roster.Add(unit);
                unit.SetPatrolScope(IsElite(faction, unit.Stats) ? PatrolScope.Stronghold : PatrolScope.Territory);
            }
        }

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
            _activeSpiderPits.RemoveAll(p => p == null || p.IsDestroyed);
            _activeUndeadCrypts.RemoveAll(c => c == null || c.IsDestroyed);
            _activeUndeadGraveyards.RemoveAll(g => g == null || g.IsDestroyed);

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

                Vector2 origin = GetFactionRaidOrigin(cfg.Faction, availableResidents[0].transform.position);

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

                    Vector2 origin = GetFactionRaidOrigin(cfg.Faction, cfg.ActiveRallyPoint);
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

        private Vector2 GetFactionRaidOrigin(Faction faction, Vector3 fallbackPos)
        {
            FactionSpawner2D homeSpawner = GetActiveSpawner(faction);
            if (homeSpawner != null)
            {
                return homeSpawner.transform.position;
            }

            if (faction == Faction.Goblin)
            {
                GoblinBarracks barracks = FindNearestGoblinBarracks(fallbackPos);
                if (barracks != null)
                {
                    return barracks.transform.position;
                }
            }
            else if (faction == Faction.Spider)
            {
                SpiderPitSpawner pit = FindNearestSpiderPit(fallbackPos);
                if (pit != null)
                {
                    return pit.transform.position;
                }
            }
            else if (faction == Faction.Undead)
            {
                UndeadCrypt crypt = FindNearestUndeadCrypt(fallbackPos);
                if (crypt != null)
                {
                    return crypt.transform.position;
                }
            }

            return fallbackPos;
        }

        private GoblinBarracks FindNearestGoblinBarracks(Vector3 fromPos)
        {
            GoblinBarracks best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _activeGoblinBarracks.Count; i++)
            {
                GoblinBarracks b = _activeGoblinBarracks[i];
                if (b == null || b.IsDestroyed)
                {
                    continue;
                }

                float dSq = (b.transform.position - fromPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = b;
                }
            }

            return best;
        }

        private SpiderPitSpawner FindNearestSpiderPit(Vector3 fromPos)
        {
            SpiderPitSpawner best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _activeSpiderPits.Count; i++)
            {
                SpiderPitSpawner p = _activeSpiderPits[i];
                if (p == null || p.IsDestroyed)
                {
                    continue;
                }

                float dSq = (p.transform.position - fromPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = p;
                }
            }

            return best;
        }

        private UndeadCrypt FindNearestUndeadCrypt(Vector3 fromPos)
        {
            UndeadCrypt best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _activeUndeadCrypts.Count; i++)
            {
                UndeadCrypt c = _activeUndeadCrypts[i];
                if (c == null || c.IsDestroyed)
                {
                    continue;
                }

                float dSq = (c.transform.position - fromPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            return best;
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
        /// Targets the nearest hostile Minor chunk otherwise falls back to the nearest hostile Major chunk.
        /// </summary>
        private Vector3 FindRivalTargetPosition(Faction sourceFaction, Vector3 originPos)
        {
            // Check nearest hostile Minor chunk first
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

            // Fallback: nearest hostile Major chunk 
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

            if (sourceFaction != Faction.Goblin && (_factionData == null || _factionData.IsHostile(sourceFaction, Faction.Goblin)))
            {
                for (int i = 0; i < _activeGoblinBarracks.Count; i++)
                {
                    GoblinBarracks b = _activeGoblinBarracks[i];
                    if (b == null || b.IsDestroyed)
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(originPos, b.transform.position);
                    if (dist < bestMajorDist)
                    {
                        bestMajorDist = dist;
                        bestMajorTarget = b.transform.position;
                    }
                }
            }

            if (sourceFaction != Faction.Spider && (_factionData == null || _factionData.IsHostile(sourceFaction, Faction.Spider)))
            {
                for (int i = 0; i < _activeSpiderPits.Count; i++)
                {
                    SpiderPitSpawner p = _activeSpiderPits[i];
                    if (p == null || p.IsDestroyed)
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(originPos, p.transform.position);
                    if (dist < bestMajorDist)
                    {
                        bestMajorDist = dist;
                        bestMajorTarget = p.transform.position;
                    }
                }
            }

            if (sourceFaction != Faction.Undead && (_factionData == null || _factionData.IsHostile(sourceFaction, Faction.Undead)))
            {
                for (int i = 0; i < _activeUndeadCrypts.Count; i++)
                {
                    UndeadCrypt c = _activeUndeadCrypts[i];
                    if (c == null || c.IsDestroyed)
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(originPos, c.transform.position);
                    if (dist < bestMajorDist)
                    {
                        bestMajorDist = dist;
                        bestMajorTarget = c.transform.position;
                    }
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

        // QA fix (card "Camp's Spawn On Top of Each Other"): top-up huts, sacs and graveyards were placed at chunk
        // centers, often right on the barracks, pit or crypt there
        private bool IsTooCloseToStructure(Vector3 candidate)
        {
            float minSquared = _minStructureSpacing * _minStructureSpacing;
            return AnyWithin(_activeGoblinBarracks, candidate, minSquared)
                || AnyWithin(_activeSpiderPits, candidate, minSquared)
                || AnyWithin(_activeUndeadCrypts, candidate, minSquared)
                || AnyWithin(_activeSpawners, candidate, minSquared)
                || AnyWithin(_activeGoblinCivilianHuts, candidate, minSquared)
                || AnyWithin(_activeUndeadGraveyards, candidate, minSquared)
                || AnyWithin(new List<BroodSac2D>(FindObjectsByType<BroodSac2D>(FindObjectsSortMode.None)), candidate, minSquared);
        }

        private static bool AnyWithin<T>(List<T> structures, Vector3 candidate, float minSquared) where T : Component
        {
            for (int i = 0; i < structures.Count; i++)
            {
                if (structures[i] != null && (structures[i].transform.position - candidate).sqrMagnitude < minSquared)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

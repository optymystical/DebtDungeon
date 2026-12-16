using DebtDungeon.Core;
using DebtDungeon.Player;
using DebtDungeon.Progression;
using Unity.Cinemachine;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Spawns the player in the Main scene and wires Progression onto it: stats and max HP, armor/Shroud,
    /// XP from kills, archetype and burden move speed, and (once Player has an ability runner) the ability granter.
    /// The character comes from RunSession (the creator's choices, rebuilt fresh every run). If the scene was
    /// opened directly, a fallback preset is used so the scene still plays.
    /// Runs before other scripts (execution order -100) so the HUD and skill screen can read Character in Start.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class PlayerBootstrap : MonoBehaviour
    {
        [SerializeField] private GameObject _playerPrefab;

        [Tooltip("Where the player appears. Leave empty to use this object's position.")]
        [SerializeField] private Transform _spawnPoint;

        [SerializeField] private ProgressionCatalog _catalog;

        [Tooltip("Used when the Main scene is opened directly (no character from the creator). Empty = the catalog's first preset.")]
        [SerializeField] private PresetDefinition _fallbackPreset;

        [Tooltip("The CameraTarget's MouseLean (Player). The Cinemachine camera follows that target; it gets the spawned player here.")]
        [SerializeField] private MouseLean _cameraTarget;

        [Header("Movement ability (Shift)")]
        [Tooltip("Granted to Martial characters: Data/Abilities/Placeholder/Ability_Dodge.")]
        [SerializeField] private AbilityDefinition _dodgeAbility;

        [Tooltip("Granted to Magic characters: Data/Abilities/Placeholder/Ability_Blink.")]
        [SerializeField] private AbilityDefinition _blinkAbility;

        [Header("Art")]
        [Tooltip("QA sweep (Dec 16): Data/Game/PlayerLooks, the player's art for each held + worn gear pair.")]
        [SerializeField] private PlayerLooks _playerLooks;

        private PlayerController _controller;
        private AbilityGranter _abilityGranter;
        private AbilityRunner _abilityRunner;
        private SpriteRig2D _rig;

        /// <summary>The character for this run.</summary>
        public CharacterData Character { get; private set; }

        /// <summary>The spawned player object.</summary>
        public GameObject PlayerObject { get; private set; }

        /// <summary>The player's Health (Core).</summary>
        public Health PlayerHealth { get; private set; }

        /// <summary>The player's armor and Shroud (Progression).</summary>
        public PlayerDefenses Defenses { get; private set; }

        /// <summary>The ProgressionCatalog, for screens that list trees and items.</summary>
        public ProgressionCatalog Catalog => _catalog;

        private void Awake()
        {
            if (_playerPrefab == null || _catalog == null)
            {
                Debug.LogError("PlayerBootstrap needs the player prefab and the ProgressionCatalog assigned.", this);
                enabled = false;
                return;
            }

            Character = RunSession.CreateCharacterForRun();
            if (Character == null)
            {
                Character = CharacterData.CreateFromPreset(GetFallbackPreset(), "Test Debtor", _catalog.LevelCurve);
            }

            SpawnPlayer();
        }

        private void OnDestroy()
        {
            if (Character != null)
            {
                Character.Loadout.LoadoutChanged -= ApplyBurden;
                Character.Skills.SkillsChanged -= ApplyBurden;
                Character.Progress.LeveledUp -= ApplyLevelAccuracy;
                Character.Loadout.LoadoutChanged -= ApplyLook;
            }

            _abilityGranter?.Dispose();
        }

        private void SpawnPlayer()
        {
            Vector3 position = _spawnPoint != null ? _spawnPoint.position : transform.position;
            PlayerObject = Instantiate(_playerPrefab, position, Quaternion.identity);

            PlayerHealth = PlayerObject.GetComponent<Health>();
            if (PlayerHealth == null)
            {
                Debug.LogError("The player prefab needs Core's Health component.", PlayerObject);
                return;
            }

            // Progression's player components are added here, so the Player prefab stays Player-only.
            GetOrAdd<PlayerStats>(PlayerObject).Initialize(Character.Stats);
            Defenses = GetOrAdd<PlayerDefenses>(PlayerObject);
            Defenses.Initialize(Character.Loadout, Character.Stats);
            GetOrAdd<PlayerProgression>(PlayerObject).Initialize(Character);

            if (_cameraTarget != null)
            {
                _cameraTarget.SetPlayer(PlayerObject.transform);
                SnapCameraToPlayer();
            }
            else
            {
                Debug.LogWarning("PlayerBootstrap has no Camera Target, so the camera won't follow the player.", this);
            }

            _controller = PlayerObject.GetComponent<PlayerController>();
            if (_controller != null)
            {
                // Matthew's archetype speed (Magic moves a little slower than Martial). The archetype comes from
                // Progression's character, the controller is Player's, so Game hands one to the other.
                _controller.SetArchetype(Character.Archetype);
            }

            // Art pass: the player's top-down art depends on the archetype (Martial or Magic).
            // QA sweep (Dec 16): and then on the gear: ApplyLook picks the look for the held + worn items.
            _rig = PlayerObject.GetComponent<SpriteRig2D>();
            if (_rig != null)
            {
                _rig.UseArchetype(Character.Archetype);
                ApplyLook();
                Character.Loadout.LoadoutChanged += ApplyLook;
            }

            // Abilities: granted only once Player has a component implementing Core's IAbilityUser.
            IAbilityUser abilityUser = PlayerObject.GetComponent<IAbilityUser>();

            // Stats feed ability power (Strengthened/Weakened scale off it). AbilityRunner is Player's IAbilityUser.
            _abilityRunner = PlayerObject.GetComponent<AbilityRunner>();
            if (_abilityRunner != null)
            {
                _abilityRunner.SetStats(Character.Stats);

                // QA sweep (Dec 16): +2 Accuracy per level (Progression's rule), handed to Player now and on level-up
                ApplyLevelAccuracy(Character.Progress.Level);
                Character.Progress.LeveledUp += ApplyLevelAccuracy;
            }
            if (abilityUser != null)
            {
                _abilityGranter = new AbilityGranter(Character.Loadout, Character.Skills, abilityUser);
                GrantMovementAbility(abilityUser);
            }
            else
            {
                Debug.LogWarning("Player has no IAbilityUser yet (Ability framework card). Skills can be bought but aren't granted.", PlayerObject);
            }

            // Subscribed after the granter, so these run after it has granted or revoked abilities
            // (Careful Steps changes burden only while it's granted).
            ApplyBurden();
            Character.Loadout.LoadoutChanged += ApplyBurden;
            Character.Skills.SkillsChanged += ApplyBurden;
        }

        /// <summary>
        /// Puts the camera on the player at once, skipping Cinemachine's damping glide. Called when the player spawns
        /// and again when FloorIntegration moves the player to the floor's start, so a run opens on the player
        /// instead of sliding across the map from wherever the camera was.
        /// </summary>
        public void SnapCameraToPlayer()
        {
            if (_cameraTarget == null || PlayerObject == null)
            {
                return;
            }

            // The target (MouseLean) normally catches up in its own Update; move it now so this frame is right too.
            Vector3 playerPosition = PlayerObject.transform.position;
            _cameraTarget.transform.position = new Vector3(playerPosition.x, playerPosition.y, _cameraTarget.transform.position.z);

            // PreviousStateIsValid = false tells a Cinemachine camera to forget where it was, so on its next update
            // it jumps straight to its target with no damping. Looked up only here (spawn and floor start), not per frame.
            CinemachineCamera[] cameras = FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
            foreach (CinemachineCamera virtualCamera in cameras)
            {
                virtualCamera.PreviousStateIsValid = false;
            }
        }

        // Every character gets its archetype's movement ability on Shift: Martial dodges, Magic blinks.
        // It isn't on a skill tree or an item, so the AbilityGranter (which only syncs the abilities it granted
        // from trees and gear) never revokes it.
        private void GrantMovementAbility(IAbilityUser abilityUser)
        {
            AbilityDefinition ability = Character.Archetype == Archetype.Magic ? _blinkAbility : _dodgeAbility;
            if (ability == null)
            {
                Debug.LogWarning($"PlayerBootstrap has no movement ability set for {Character.Archetype}, so Shift does nothing.", this);
                return;
            }

            abilityUser.GrantAbility(ability);
        }

        // QA sweep (Dec 16, cards "Bow animation fix" and "Using magic scroll still shows wand"): the player's art
        // follows the gear. Martial looks by weapon + armor, Magic by focus + shroud (PlayerLooks). With no table
        // or no match the archetype's default look from UseArchetype stays.
        private void ApplyLook()
        {
            if (_rig == null || _playerLooks == null)
            {
                return;
            }

            bool isMagic = Character.Archetype == Archetype.Magic;
            EquipmentDefinition held = Character.Loadout.GetEquipped(isMagic ? EquipmentSlot.Foci : EquipmentSlot.Weapon);
            EquipmentDefinition worn = Character.Loadout.GetEquipped(isMagic ? EquipmentSlot.Shroud : EquipmentSlot.Armor);
            _rig.UseFrames(_playerLooks.Find(held, worn));
        }

        // QA sweep (Dec 16): the level's Accuracy (Progression) goes to the AbilityRunner (Player). Game connects them.
        private void ApplyLevelAccuracy(int newLevel)
        {
            if (_abilityRunner != null)
            {
                _abilityRunner.SetLevelAccuracyBonus(Character.Progress.AccuracyBonus);
            }
        }

        // Burden lives on the loadout (Progression); movement lives on the controller (Player). Game connects them.
        private void ApplyBurden()
        {
            if (_controller != null)
            {
                // Careful Steps (a Player passive) takes steps off the loadout's burden.
                int relief = _abilityRunner != null ? _abilityRunner.GetBurdenRelief() : 0;
                _controller.SetBurdenSteps(Mathf.Max(0, Character.Loadout.BurdenSteps - relief));
            }
        }

        // Play-mode test without attacks: right-click this component's header > this item.
        // Adds exactly enough XP to reach the next level, through the same CharacterProgress.AddXp a kill uses,
        // so the level-up event, stat growth, skill points, HUD and run stats all react as they would in play.
        [ContextMenu("Debug: Grant XP To Next Level")]
        private void DebugGrantLevel()
        {
            if (!Application.isPlaying || Character == null)
            {
                Debug.LogWarning("Enter Play mode in Main first.", this);
                return;
            }

            CharacterProgress progress = Character.Progress;
            if (progress.IsMaxLevel)
            {
                Debug.Log("Already at the max level.", this);
                return;
            }

            progress.AddXp(progress.XpToNextLevel - progress.CurrentXp);
        }

        private PresetDefinition GetFallbackPreset()
        {
            if (_fallbackPreset != null)
            {
                return _fallbackPreset;
            }

            Archetype firstArchetype = _catalog.GetArchetypes()[0];
            return _catalog.GetPresets(firstArchetype)[0];
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : target.AddComponent<T>();
        }
    }
}

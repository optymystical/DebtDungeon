using System;
using UnityEngine;

namespace DebtDungeon.Core
{
    /// <summary>
    /// The shared event hub. Systems announce what happened here instead of calling each other.
    /// Subscribe in OnEnable and unsubscribe in OnDisable, every time.
    /// </summary>
    public static class GameEvents
    {
        /// <summary>The floor finished generating. Raised by FloorGen. AI and Game start from this.</summary>
        public static event Action<IFloorQuery> FloorGenerated;

        /// <summary>Anything with Health died. Raised automatically by Health. Progression awards XP; Game drops gold.</summary>
        public static event Action<KillInfo> ActorKilled;

        /// <summary>
        /// Core v1.8. Anything with Health took a hit: (who was hit, the hit, the damage that got through after
        /// armor/Shroud). Raised automatically by Health, right after its own Damaged event. Game shows damage numbers.
        /// </summary>
        public static event Action<Health, DamageInfo, int> ActorDamaged;

        /// <summary>The player died. Raised automatically by Health, right after ActorKilled. Game shows the death screen.</summary>
        public static event Action<KillInfo> PlayerDied;

        /// <summary>The player reached a new level (the parameter). Raised by Progression. UI shows the level-up popup.</summary>
        public static event Action<int> PlayerLeveledUp;

        /// <summary>
        /// A faction's main structure (its spawner) was destroyed at a position. Raised by AI. Game spawns the exit on
        /// the first one. Core v1.18: side structures do NOT raise this; they raise SideStructureDestroyed.
        /// </summary>
        public static event Action<Faction, Vector3> SpawnerDestroyed;

        /// <summary>
        /// Core v1.18. A faction's side structure (a goblin hut, a spider egg sack, an undead graveyard) was destroyed
        /// at a position. Raised by AI. Never opens the exit; Game only uses it for messages and stats.
        /// </summary>
        public static event Action<Faction, Vector3> SideStructureDestroyed;

        /// <summary>
        /// Core v1.14. A faction sent a raid party: (the raiding faction, where the raid is heading). Raised by AI's
        /// FactionFloorDirector when the party sets off. Game shows a raid alert on the HUD.
        /// </summary>
        public static event Action<Faction, Vector3> RaidStarted;

        /// <summary>The player picked up gold (the amount). Raised by Game's gold pickups and chests. The HUD adds it to the score.</summary>
        public static event Action<int> GoldCollected;

        /// <summary>
        /// Renamed from PotionFound(int) on Dec 9 (recorded in Core v1.18). Potions (the count) should drop on the ground around a point,
        /// e.g. a chest that was just opened. Raised by Game's chests and by Player when an enemy drops one.
        /// Player's potion system spawns the pickups.
        /// </summary>
        public static event Action<int, Vector2> SpawnPotion;

        /// <summary>
        /// The game flow changed state (previous, current). Raised by Game. Player ignores attack and ability input
        /// unless the state is Playing; menus show and hide their screens.
        /// </summary>
        public static event Action<GameState, GameState> GameStateChanged;

        /// <summary>
        /// The last state announced through GameStateChanged. Lets something created later (e.g. the player,
        /// spawned after Playing began) check the state without having heard the event.
        /// </summary>
        public static GameState CurrentGameState { get; private set; } = GameState.MainMenu;

        /// <summary>
        /// Core v1.20: true while a menu that sits on top of play is open (the Tab character/skills screen, the
        /// equipment station). The game keeps running underneath, but the player's gameplay input (move, attack,
        /// abilities, potions) is ignored, so clicking a menu button doesn't also swing the weapon. Only Game sets
        /// it; Player reads it. The pause menu and end screens don't need it: those states already block input.
        /// </summary>
        public static bool IsGameplayInputBlocked { get; private set; }

        /// <summary>Core v1.20: Game calls this when a menu over play opens (true) or closes (false).</summary>
        public static void SetGameplayInputBlocked(bool blocked)
        {
            IsGameplayInputBlocked = blocked;
        }

        /// <summary>Announces that the floor is ready.</summary>
        public static void RaiseFloorGenerated(IFloorQuery floor)
        {
            FloorGenerated?.Invoke(floor);
        }

        /// <summary>Announces a hit. Only Health should call this.</summary>
        public static void RaiseActorDamaged(Health target, DamageInfo damage, int damageTaken)
        {
            ActorDamaged?.Invoke(target, damage, damageTaken);
        }

        /// <summary>Announces a death. Health calls this; other code shouldn't need to.</summary>
        public static void RaiseActorKilled(KillInfo kill)
        {
            ActorKilled?.Invoke(kill);
        }

        /// <summary>Announces the player's death. Health calls this; other code shouldn't need to.</summary>
        public static void RaisePlayerDied(KillInfo kill)
        {
            PlayerDied?.Invoke(kill);
        }

        /// <summary>Announces a level-up.</summary>
        public static void RaisePlayerLeveledUp(int newLevel)
        {
            PlayerLeveledUp?.Invoke(newLevel);
        }

        /// <summary>Announces a destroyed spawner.</summary>
        public static void RaiseSpawnerDestroyed(Faction faction, Vector3 position)
        {
            SpawnerDestroyed?.Invoke(faction, position);
        }

        /// <summary>Announces that a raid party set off toward a position. Only AI's director should call this.</summary>
        public static void RaiseRaidStarted(Faction raider, Vector3 targetPosition)
        {
            RaidStarted?.Invoke(raider, targetPosition);
        }

        /// <summary>Announces a destroyed side structure. Only AI should call this.</summary>
        public static void RaiseSideStructureDestroyed(Faction faction, Vector3 position)
        {
            SideStructureDestroyed?.Invoke(faction, position);
        }

        /// <summary>Announces collected gold.</summary>
        public static void RaiseGoldCollected(int amount)
        {
            GoldCollected?.Invoke(amount);
        }

        /// <summary>Announces potions to drop around a point.</summary>
        public static void RaiseSpawnPotion(int count, Vector2 spawnPoint)
        {
            SpawnPotion?.Invoke(count, spawnPoint);
        }

        /// <summary>Announces a game state change. Only Game's state machine should call this.</summary>
        public static void RaiseGameStateChanged(GameState previous, GameState current)
        {
            CurrentGameState = current;
            GameStateChanged?.Invoke(previous, current);
        }

        /// <summary>
        /// Clears every listener when Play mode starts. Static events outlive scenes, so without this a listener
        /// left over from the last play session (if domain reload is off) could fire on a destroyed object.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearAllListeners()
        {
            FloorGenerated = null;
            ActorKilled = null;
            ActorDamaged = null;
            PlayerDied = null;
            PlayerLeveledUp = null;
            SpawnerDestroyed = null;
            SideStructureDestroyed = null;
            RaidStarted = null;
            GoldCollected = null;
            SpawnPotion = null;
            GameStateChanged = null;
            CurrentGameState = GameState.MainMenu;
            IsGameplayInputBlocked = false;
        }
    }
}

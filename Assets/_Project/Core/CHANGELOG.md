# Core changelog

Every Core change gets a version bump and an entry here. "Affects" lists module numbers:
1 FloorGen, 2 AI, 3 Player & Combat, 4 Progression, UI = HUD/menus.

## v1.20 — Dec 16, 2026 (QA sweep)

- `GameEvents.IsGameplayInputBlocked` and `SetGameplayInputBlocked(bool)`: true while a menu over play is open (the
  Tab screen). Game sets it; Player's `PlayerController` ignores gameplay input while it's true, so clicking a menu
  button no longer swings the weapon. Cleared with the other statics when Play starts. Additive. *(3, UI)*
- `SpriteRig2D.UseFrames(SpriteFrameSet)`: switch to any frame set at runtime. Game uses it for the player's look per
  held + worn gear (`PlayerLooks`). A missing or empty set is ignored, so the current look stays. Additive. *(3, UI)*
- `StatusEffectType.Burning = 6` and `StatusEffectType.Stained = 7` (magnitude = damage per tick), for the Fire tree's
  Flame and the Acid tree's Glob, which used `Poisoned` as a stand-in. AI's `StatusEffectReceiver2D` ticks them through
  its poison damage-over-time as before and tints the unit (Poisoned green, Slowed grey, Chilled blue, Burning orange,
  Stained yellow; the newest shows). Player's `StatusEffects` ignores them. Added at the end of the enum, so no stored
  value changes. Additive. *(2, 3)*

## v1.19 — Dec 13, 2026

- `StatusEffectType.Chilled = 4` (magnitude = attack-time multiplier) and `StatusEffectType.Degraded = 5`
  (magnitude = Accuracy added to attacks against the unit), for the Cold tree's Chill and the Acid tree's Degrade.
  Added at the end of the enum, so no stored value changes. AI's `StatusEffectReceiver2D` handles both and now
  implements `IDefenseModifier`; Player's `StatusEffects` ignores them. Additive. *(2, 3)*

## v1.18 — Dec 10, 2026

- Main and side structures: `SpawnPointType.SideStructure = 4` (goblin hut, spider egg sack, undead graveyard) and
  `GameEvents.SideStructureDestroyed(Faction, Vector3)` with `RaiseSideStructureDestroyed`. The existing `Spawner`
  type and `SpawnerDestroyed` event now mean the faction's main structure; only those open the exit, so AI raises
  `SpawnerDestroyed` for main structures only. Additive. *(1, 2, UI)*
- Irregular floors: `IFloorQuery.HasChunk(chunkCell)` (false for a switched-off cell) and `IsOnFloor(tileCell)`
  (inside the floor's shape). Both have defaults (every cell used), so FloorGen and `DebugFloorQuery` keep compiling;
  FloorGen overrides `HasChunk` once cave-like floors switch cells off. AI can use `IsOnFloor` to keep summons on the
  map. Additive. *(1, 2, UI)*
- Recorded late: `GameEvents.PotionFound(int)` became `SpawnPotion(int count, Vector2 spawnPoint)` and
  `RaiseSpawnPotion` (Matthew, Dec 9, already in develop): potions drop on the ground around the point. *(3, UI)*

## v1.17 — Dec 9, 2026

- New `MobRarity` enum (`Common`, `Uncommon`, `Rare`, `Boss`), `IKillReward.Rarity` (defaults to `Common`), and
  `KillInfo.VictimRarity` (filled by `Health` at death). Lets Player/Game scale potion drop rates on
  `GameEvents.ActorKilled` without referencing AI. Additive. *(2, 3, UI)*

## v1.16 — Dec 6, 2026

- `SpriteRig2D` fog-of-war support, for Game's new `FogOfWar`: static `Active` (every enabled rig), `IsMobile`
  (units that walk around vs structures, props and the player), `HiddenByFog` and `SetHiddenByFog(bool)`, which
  hides every renderer on the object and its children through `forceRenderingOff` (so it never fights scripts that
  turn renderers on and off; a health bar created while hidden is caught too). Additive. *(2, UI)*

## v1.15 — Dec 5, 2026

- New `SpriteRig2D` component (with `SpriteFrameSet` and `ArchetypeFrameSet`) for the top-down art pass. It animates a
  child "TopDownArt" renderer (idle / walk / windup / attack / hurt, all drawn facing down) and rotates it toward
  movement or aim. The unit's own SpriteRenderer stays the one scripts tint and flash: it stops drawing
  (`forceRenderingOff`) and its colour and enabled state are copied to the art every frame.
  API: `SetFacing`, `PlayWindup(seconds)`, `PlayAttack(hold)`, `ReturnToIdle`, `Freeze/Unfreeze` (mimic disguise),
  `UseArchetype` (player Martial/Magic), read-only `VisualTransform` (the art's transform, e.g. for a pulse). The art
  uses world rotation, so a root that turns itself (the player) doesn't add to it. Hurt and death come from Core
  `Health` events. Added by the
  "Debt Dungeon > Art Pass > Apply Top-Down Art" editor tool. Additive. *(1, 2, 3, UI)*

## v1.14 — Dec 4, 2026

- `GameEvents.RaidStarted(Faction raider, Vector3 targetPosition)` and `RaiseRaidStarted`: a raid party set off.
  Raised by AI's `FactionFloorDirector` when the party leaves (next to the war horn); Game's objective tracker shows
  a raid alert ("A goblin raid is on the march!", plus a warning when it's heading toward the player). Cleared on
  Play start like the other events. Additive. *(2, UI)*
- Follows v1.13 (Larry's `Faction.Undead` and Greg's `PotionFound`).

## v1.13 — Dec 4, 2026

- `Faction.Undead = 4` (Larry, Dec 2): supports the Undead faction roster, spawners, and floor territory chunks.
  Additive: existing values unchanged. *(1, 2)*
- `GameEvents.PotionFound(int count)` and `RaisePotionFound` (Greg): health potions the player found. Raised by
  Game's chests; Player's potion system listens and adds them (Player can't reference Game, so the event lives here,
  next to `GoldCollected`). Cleared on Play start like the other events. Additive. *(3, UI)*

## v1.12 — Dec 2, 2026

- New static `SoundSettings`: `SfxVolume` (0–1), `SfxVolumeChanged`, and `PlaySfx(source, clip[, volumeScale])`,
  which plays a one-shot at the SFX volume. Game's `GameSettings` pushes the saved option in on load and whenever
  the slider moves (`SetSfxVolume`; modules only read). Lets combat, enemy and trap sounds follow the Options
  slider without referencing Game. Master volume already applies to everything through `AudioListener.volume`.
  Additive: nothing existing changed. *(1, 2, 3)*

## v1.11 — Dec 2, 2026

- `IFloorQuery.Depth`: which floor of the run this is (1 = first). FloorGen's `FloorQuery` reports the depth it was
  built for; Game's `DebugFloorQuery` returns 1. AI reads it in `HandleFloorGenerated` instead of counting events,
  so spawn weights stay right when a run starts deeper for testing. Every `IFloorQuery` implementer must add it. *(1, 2, UI)*

## v1.10 — Nov 28, 2026

- New `WorldHealthBar` component: a small bar above anything with `Health` (found on the same object or a parent).
  Builds its own sprites at runtime (FX sorting layer), resizes on `Health.HealthChanged`, hides on `Died`.
  Inspector: width, height, offset, fill/background colour, and "hide until damaged" (on by default; turn it off
  for bosses). AI adds it to enemy, hut and boss prefabs. Additive: nothing existing changed. *(2)*

## v1.9 — Nov 19, 2026

- `Health.SetInvulnerable(bool)` and `Health.IsInvulnerable`: while on, `TakeDamage` returns before anything else
  (no absorbers, no `Damaged`, no `ActorDamaged`). Used by Game's showcase-room ghost mode (debug only).
  Additive: nothing existing changed. *(UI)*

## v1.8 — Nov 19, 2026

- `GameEvents.ActorDamaged(Health target, DamageInfo damage, int damageTaken)`: raised by `Health.TakeDamage`
  right after its own `Damaged` event, for every hit that gets through the faction and i-frame checks
  (damageTaken can be 0 when absorbers soaked it). Cleared on Play start like the other events. Game's
  `DamageNumbers` and Player's Limber passive listen to it. Additive: nothing existing changed. *(3, UI)*

## v1.7 — Nov 19, 2026

- New `IDefenseModifier.GetDefenderAccuracyModifier(bool isMeleeAttack)`: lets a defender change the Accuracy of
  attacks against it. Player's `AbilityRunner` implements it (Close Quarters: -20 vs melee). *(2, 3)*
- `CombatRules.RollHitAgainst(int accuracy, Component defender, bool isMeleeAttack)`: adds the defender's
  modifier (found with `GetComponentInParent<IDefenseModifier>()`) and rolls as usual; with no modifier it equals
  `RollHit`. AI's melee roll now uses it. *(2, 3)*
- `Health.AddAbsorber(IDamageAbsorber absorber, bool runFirst)`: with runFirst the absorber goes in front of the
  others (Shield and Brace soak before armor and the Shroud). The one-argument version is unchanged. *(3, 4)*
- All additive: existing calls compile and behave the same.

## v1.6 — Nov 16, 2026

- `ICombatState.MarkInCombat()`: starts or restarts the 5 s in-combat timer. Lets AI keep the player in combat
  while chasing (the GDD counts being chased as in combat) without referencing Player. AI caches
  `GetComponent<ICombatState>()` when it targets the player and calls this about once per second during Chase
  or Attack. Player's `PlayerCombatState` already had this public method, so it needs no change; any other
  class implementing `ICombatState` (Progression's test fakes) must add it. *(2, 3, 4)*

## v1.5 — Nov 16, 2026

- New `StatusEffectType` enum (Slowed, Poisoned, Strengthened, Weakened). *(2, 3, 1 for traps)*
- New `IStatusReceiver.ApplyStatus(type, duration, magnitude, source, sourceFaction, stacks)`. Player's
  `StatusEffects` and AI's `StatusEffectReceiver2D` implement it; projectiles, traps and abilities call it through
  `GetComponent<IStatusReceiver>()`, so no module references another. Magnitude is the speed multiplier for Slowed
  and damage per 1 s tick for Poisoned. Slowed and Poisoned don't stack (reapplying keeps the later end time);
  Strengthened and Weakened stack to 3 (not built yet). Additive: nothing existing changed. *(1, 2, 3)*

## v1.4 — Nov 13, 2026

- New `GameState` enum (MainMenu, CharacterCreation, Playing, Paused, Dead, Won). *(3, UI)*
- `GameEvents.GameStateChanged(previous, current)` and `GameEvents.CurrentGameState` (the last state announced).
  Raised only by Game's state machine. Player should ignore attack and ability input unless the state is Playing,
  since `Time.timeScale = 0` stops movement but not input read in `Update`. Additive: nothing existing changed. *(3, UI)*

## v1.3 — Nov 12, 2026

- `Health.RescaleMaxHealth(int)`: changes max HP and keeps the same fraction of current HP (half stays half;
  a living character never drops below 1). Additive: nothing existing changed. *(4; anything else that changes max HP)*

## v1.2 — Alpha sprint (Nov 10, 2026)

First version committed to the repo. Everything below is new compared with the v1.1 plan.

**Enums**
- `Faction` (Neutral, Player, Goblin, Spider) lives only in Core; FloorGen's own copy goes away. *(1, 2)*
- `StatType` is the 9 Flow State stats, grouped Martial → Magic → Mental. `Archetype` is Martial, Magic, Mental
  (Mental is Beta but stays so the stat math holds). *(3, 4)*
- New `SpawnPointType` (Spawner, SingleEnemy, Chest, Station), `HitResult` (Miss, Hit, Critical),
  `AbilityKind` (BasicAttack, Defensive, Active, Passive). *(1, 2, 3)*

**Stats** *(3, 4)*
- `StatRules`: `GetArchetype`, `BelongsTo` (stat ÷ 3), `GetDefensiveStat`, `GetPower` (stat ÷ 10).
- `StatModifier` is a read-only struct (Stat, Value, Source).
- `IStatProvider.RemoveModifier(mod)` is replaced by `RemoveModifiersFromSource(source)`; adds `Archetype`.

**Combat** *(2, 3, 4)*
- `CombatRules.RollHit(accuracy)` and `GetDamage(baseDamage, result)`. Hit chance = min(Accuracy, 100%);
  Accuracy above 100% is crit chance, capped at 100%; crits deal 2×.
- `DamageInfo` is a read-only struct: Amount, Type, Source, SourceFaction, IsCritical.
- New `IDamageAbsorber` for armor and Shrouds (Durability + Limit), applied by `Health`.
- New `ICombatState { bool InCombat }`. Player implements it; the station and upgrade UI read it.
- New `IKillReward` (XpReward, GoldReward, DisplayName) on enemies and spawners.
- New `KillInfo` struct: victim, killer, both factions, killer name, position, XP and gold.

**Health** *(2, 3, 4)*
- Shared `Health` component in Core: faction, max HP, optional i-frames, absorbers, `HealthChanged`, `Damaged`, `Died`.
- Ignores hits from its own faction (traps are Neutral, so they hurt everyone).
- Raises `GameEvents.ActorKilled` on every death and `PlayerDied` for the player. It never destroys its GameObject.

**Abilities** *(3, 4)*
- `AbilityDefinition` gains `Kind`; fields are `[SerializeField] private` with read-only properties.
- `IAbilityUser` gains `RevokeAbility` and `HasAbility`. Progression only grants abilities whose equipment is worn,
  so the runner never checks gear.

**Floor** *(1, 2, 3)*
- `SpawnPoint` gains `Type`. `IFloorQuery` gains `GetMoveSpeedMultiplier(tileCell)` (water) and `TileToChunkCell`.
  Parameter names now say whether they take a tile cell or a chunk cell.

**Events** *(all)*
- `ActorKilled` and `PlayerDied` now send `KillInfo`. New `PlayerLeveledUp(int)`, `SpawnerDestroyed(Faction, Vector3)`,
  `GoldCollected(int)`. All listeners are cleared when Play mode starts.

## v1.1 — contract from the Alpha plan (never committed)

Faction and ChunkIntensity enums; `DamageType`, `DamageInfo`, `IDamageable`; `Archetype`, placeholder `StatType`,
`StatRules`, `StatModifier`, `IStatProvider`; `AbilityDefinition`, `IAbilityUser`; `SpawnPoint`, `IFloorQuery`;
`GameEvents` (`FloorGenerated`, `ActorKilled`, `PlayerDied`).


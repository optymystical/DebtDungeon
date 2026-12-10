namespace DebtDungeon.Core
{
    /// <summary>
    /// What a floor spawn point is for. FloorGen places them; AI and Game each pick out the types they care about.
    /// </summary>
    public enum SpawnPointType
    {
        /// <summary>
        /// A faction's main structure: the destructible spawner in a Major chunk (goblin barracks, spider pit, undead
        /// crypt). AI builds it. Destroying one opens the exit.
        /// </summary>
        Spawner = 0,

        /// <summary>A single enemy, rolled at generation. AI spawns the unit.</summary>
        SingleEnemy = 1,

        /// <summary>A chest that gives gold. Game places it.</summary>
        Chest = 2,

        /// <summary>The out-of-combat station in the spawn chunk. Game places it.</summary>
        Station = 3,

        /// <summary>
        /// Core v1.18. A faction's side structure (goblin hut, spider egg sack, undead graveyard). FloorGen places the
        /// marker with the faction set; AI builds the structure. Destroying one never opens the exit.
        /// </summary>
        SideStructure = 4
    }
}

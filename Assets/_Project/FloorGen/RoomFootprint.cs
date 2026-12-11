namespace DebtDungeon.FloorGen
{
    /// <summary>How many grid cells a chunk covers, and in what shape (Beta: multi-cell rooms). Authored unrotated.</summary>
    public enum RoomFootprint
    {
        Single = 0, // 1x1: every Alpha chunk
        Wide = 1,   // 2x1: cells (0,0) (1,0)
        Square = 2, // 2x2
        Corner = 3  // L: cells (0,0) (1,0) (0,1); the top-right quarter is empty
    }
}

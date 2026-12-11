using System.Runtime.CompilerServices;

// The test assembly can use FloorGen's internal setters (FloorRoom.Chunk, FloorCell.Openings), so tests can build
// exact situations without making those setters public to the rest of the game.
[assembly: InternalsVisibleTo("DebtDungeon.FloorGen.Tests")]

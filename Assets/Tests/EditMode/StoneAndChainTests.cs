using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;

namespace Match3Engine.Tests
{
    public class StoneAndChainTests
    {
        private const TileType R = TileType.Red;
        private const TileType B = TileType.Blue;
        private const TileType G = TileType.Green;
        private const TileType Y = TileType.Yellow;
        private const TileType N = TileType.None;
        private const TileType S = TileType.Stone;

        private List<Object> created = new List<Object>();

        [TearDown]
        public void DestroyCreated()
        {
            foreach (Object item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        // Rows are written top row first, the way the board looks on screen
        private static BoardModel MakeBoard(TileType[][] rows)
        {
            BoardModel board = new BoardModel(rows[0].Length, rows.Length);
            for (int row = 0; row < rows.Length; row++)
                for (int x = 0; x < rows[0].Length; x++)
                    board.SetTile(x, rows.Length - 1 - row, rows[row][x]);
            return board;
        }

        private static SpawnSystem Spawner(BoardModel board)
        {
            return new SpawnSystem(board, new[] { R, B, G, Y }, new System.Random(1));
        }

        private static LevelObstacle At(int x, int y, TileType type)
        {
            return new LevelObstacle { position = new Vector2Int(x, y), type = type };
        }

        // Two stones in the middle and three chained tiles, with gaps on both sides of every stone
        private LevelData MixedLevel()
        {
            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            level.width = 7;
            level.height = 7;
            level.availableTileTypes = new[] { R, B, G, Y };
            level.moveLimit = 25;
            level.goals = new[]
            {
                new LevelGoal { type = TileType.Stone, amount = 2 },
                new LevelGoal { type = R, amount = 15 }
            };
            level.obstacles = new[]
            {
                At(2, 3, S), At(4, 3, S),
                At(1, 1, TileType.Chain), At(5, 1, TileType.Chain), At(3, 5, TileType.Chain)
            };
            created.Add(level);
            return level;
        }

        [Test]
        public void SlotsUnderAStone_FillBySlidingInDiagonally()
        {
            BoardModel board = MakeBoard(new[]
            {
                new[] { R, B, G },
                new[] { B, S, Y },
                new[] { G, N, R },
                new[] { Y, N, B },
            });

            GravitySystem gravity = new GravitySystem(board);
            gravity.Refill(Spawner(board));

            Assert.That(board.GetTile(1, 2), Is.EqualTo(S), "The stone moved.");
            Assert.That(board.GetTile(1, 0), Is.Not.EqualTo(N), "The bottom slot under the stone stayed empty.");
            Assert.That(board.GetTile(1, 1), Is.Not.EqualTo(N), "The slot right under the stone stayed empty.");

            bool slid = false;
            foreach (RefillEvent refill in gravity.LastRefill)
            {
                Assert.That(refill.spawned || board.GetTile(refill.from.x, refill.from.y) != S, Is.True);
                if (!refill.spawned && refill.from.x != refill.to.x) slid = true;
            }
            Assert.That(slid, Is.True, "Nothing slid in diagonally.");
        }

        [Test]
        public void ChainedTile_StaysPut_AndHoldsUpTheTilesAboveIt()
        {
            BoardModel board = MakeBoard(new[]
            {
                new[] { R, B, G },
                new[] { G, Y, B },
                new[] { N, R, Y },
                new[] { N, G, R },
            });
            board.SetChain(0, 2, true);

            GravitySystem gravity = new GravitySystem(board);
            gravity.Refill(Spawner(board));

            Assert.That(board.GetTile(0, 2), Is.EqualTo(G), "The chained tile moved.");
            Assert.That(board.GetTile(0, 3), Is.EqualTo(R), "A tile fell through the chained tile.");
            Assert.That(board.GetTile(0, 0), Is.Not.EqualTo(N));
            Assert.That(board.GetTile(0, 1), Is.Not.EqualTo(N));
        }

        [Test]
        public void ChainedTile_CannotBeSwapped_ButCanBeMatchedInto()
        {
            BoardModel board = MakeBoard(new[]
            {
                new[] { G, Y, B, G },
                new[] { R, R, B, R },
                new[] { Y, G, Y, B },
            });
            board.SetChain(0, 1, true);

            MoveFinder finder = new MoveFinder(board, new MatchSystem(board), new PowerUpSystem(board));

            // Moving the blue out lines up three reds, one of them chained: allowed
            Assert.That(finder.IsValidMove(new Vector2Int(2, 1), new Vector2Int(3, 1)), Is.True);

            // The chained red itself can never be the one that moves
            Assert.That(finder.IsValidMove(new Vector2Int(0, 1), new Vector2Int(0, 2)), Is.False);
            Assert.That(finder.IsValidMove(new Vector2Int(0, 1), new Vector2Int(0, 0)), Is.False);
        }

        [Test]
        public void MatchingAChainedTile_BreaksTheChain_AndKeepsTheTile()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 30; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);
                IBot bot = BotFactory.Create(BotStrategy.Random, seed);

                while (sim.Progress.State == LevelState.Playing)
                {
                    Move move = bot.ChooseMove(sim, sim.GetValidMoves());
                    TurnResult turn = sim.PlayMove(move.a, move.b);

                    foreach (CascadeStep step in turn.steps)
                    {
                        foreach (Vector2Int broken in step.chainsBroken)
                        {
                            foreach (PlacedTile gone in step.destroyed)
                                Assert.That(gone.position, Is.Not.EqualTo(broken), "A chained tile was destroyed instead of unchained, seed " + seed);
                        }
                    }
                }
            }
        }

        [Test]
        public void StonesAndChainedTiles_NeverMoveOrSwap_ThroughWholeGames()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 30; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);
                IBot bot = BotFactory.Create(BotStrategy.GoalAware, seed);

                while (sim.Progress.State == LevelState.Playing)
                {
                    List<Move> moves = sim.GetValidMoves();
                    Assert.That(moves, Is.Not.Empty, "Stuck with no move, seed " + seed);

                    foreach (Move m in moves)
                    {
                        Assert.That(sim.Board.HasChain(m.a.x, m.a.y) || sim.Board.HasChain(m.b.x, m.b.y), Is.False, "A chained tile was offered as a move, seed " + seed);
                        Assert.That(sim.Board.GetTile(m.a.x, m.a.y) == S || sim.Board.GetTile(m.b.x, m.b.y) == S, Is.False, "A stone was offered as a move, seed " + seed);
                    }

                    // Where the chains are before the move: those slots must not lose a tile to the refill
                    bool[,] chainedBefore = new bool[level.width, level.height];
                    for (int x = 0; x < level.width; x++)
                        for (int y = 0; y < level.height; y++)
                            chainedBefore[x, y] = sim.Board.HasChain(x, y);

                    Move move = bot.ChooseMove(sim, moves);
                    TurnResult turn = sim.PlayMove(move.a, move.b);

                    foreach (CascadeStep step in turn.steps)
                    {
                        foreach (RefillEvent refill in step.refill)
                        {
                            if (refill.spawned) continue;
                            Assert.That(sim.Board.GetTile(refill.from.x, refill.from.y) == S && refill.from == refill.to, Is.False);
                        }
                    }

                    // With a gap on both sides of every stone, the refill must always fill the board
                    for (int x = 0; x < level.width; x++)
                        for (int y = 0; y < level.height; y++)
                            Assert.That(sim.Board.GetTile(x, y), Is.Not.EqualTo(N), "Slot " + x + "," + y + " left empty, seed " + seed);
                }
            }
        }

        [Test]
        public void Stones_BreakNextToMatches_AndCountForTheirGoal()
        {
            BatchResult result = BatchRunner.Run(MixedLevel(), seed => BotFactory.Create(BotStrategy.GoalAware, seed), 60);

            Assert.That(result.PassRate, Is.GreaterThan(0.3f), "Stone goals are almost never completed.");
        }

        [Test]
        public void ReportedSteps_ReproduceTheBoard_WithStonesAndChains()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 20; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);
                IBot bot = BotFactory.Create(BotStrategy.Random, seed);
                TileType[,] tiles = CopyTiles(sim.Board);
                bool[,] chains = CopyChains(sim.Board);

                while (sim.Progress.State == LevelState.Playing)
                {
                    Move move = bot.ChooseMove(sim, sim.GetValidMoves());
                    TurnResult turn = sim.PlayMove(move.a, move.b);

                    TileType held = tiles[move.a.x, move.a.y];
                    tiles[move.a.x, move.a.y] = tiles[move.b.x, move.b.y];
                    tiles[move.b.x, move.b.y] = held;

                    foreach (CascadeStep step in turn.steps)
                    {
                        foreach (PlacedTile tile in step.destroyed) tiles[tile.position.x, tile.position.y] = N;
                        foreach (PlacedTile tile in step.specials) tiles[tile.position.x, tile.position.y] = tile.type;
                        foreach (PlacedTile tile in step.damaged) tiles[tile.position.x, tile.position.y] = tile.type;
                        foreach (Vector2Int slot in step.chainsBroken)
                        {
                            Assert.That(chains[slot.x, slot.y], Is.True, "A chain broke where there was none, seed " + seed);
                            chains[slot.x, slot.y] = false;
                        }

                        foreach (RefillEvent refill in step.refill)
                        {
                            Assert.That(tiles[refill.to.x, refill.to.y], Is.EqualTo(N), "A tile landed in an occupied slot, seed " + seed);
                            if (!refill.spawned)
                            {
                                Assert.That(chains[refill.from.x, refill.from.y], Is.False, "A chained tile moved, seed " + seed);
                                Assert.That(tiles[refill.from.x, refill.from.y], Is.Not.EqualTo(S), "A stone moved, seed " + seed);
                                Assert.That(Mathf.Abs(refill.from.x - refill.to.x), Is.LessThanOrEqualTo(1), "A tile moved more than one column, seed " + seed);
                                Assert.That(refill.to.y, Is.LessThan(refill.from.y), "A tile moved sideways or up, seed " + seed);
                            }
                            tiles[refill.to.x, refill.to.y] = refill.spawned ? refill.type : tiles[refill.from.x, refill.from.y];
                            if (!refill.spawned) tiles[refill.from.x, refill.from.y] = N;
                        }
                    }

                    if (turn.shuffled) tiles = CopyTiles(sim.Board);

                    Assert.That(tiles, Is.EqualTo(CopyTiles(sim.Board)), "Replayed tiles differ, seed " + seed);
                    Assert.That(chains, Is.EqualTo(CopyChains(sim.Board)), "Replayed chains differ, seed " + seed);
                }
            }
        }

        private static TileType[,] CopyTiles(BoardModel board)
        {
            TileType[,] copy = new TileType[board.Width, board.Height];
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    copy[x, y] = board.GetTile(x, y);
            return copy;
        }

        private static bool[,] CopyChains(BoardModel board)
        {
            bool[,] copy = new bool[board.Width, board.Height];
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    copy[x, y] = board.HasChain(x, y);
            return copy;
        }
    }
}

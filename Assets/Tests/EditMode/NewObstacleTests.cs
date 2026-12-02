using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;

namespace Match3Engine.Tests
{
    // Strong crates (Crate2, Crate3) and ice
    public class NewObstacleTests
    {
        private List<LevelData> created = new List<LevelData>();

        [TearDown]
        public void DestroyLevels()
        {
            foreach (LevelData level in created) Object.DestroyImmediate(level);
            created.Clear();
        }

        private static LevelObstacle At(int x, int y, TileType type)
        {
            return new LevelObstacle { position = new Vector2Int(x, y), type = type };
        }

        private LevelData MakeLevel(int moveLimit, LevelGoal[] goals, params LevelObstacle[] obstacles)
        {
            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            level.width = 7;
            level.height = 7;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow };
            level.moveLimit = moveLimit;
            level.goals = goals;
            level.obstacles = obstacles;
            created.Add(level);
            return level;
        }

        // Ice across the bottom two rows, a strong crate in each corner of the middle
        private LevelData MixedLevel()
        {
            List<LevelObstacle> obstacles = new List<LevelObstacle>();
            for (int x = 0; x < 7; x++)
            {
                obstacles.Add(At(x, 0, TileType.Ice));
                obstacles.Add(At(x, 1, TileType.Ice));
            }
            obstacles.Add(At(1, 3, TileType.Crate3));
            obstacles.Add(At(5, 3, TileType.Crate3));
            obstacles.Add(At(3, 4, TileType.Crate2));
            obstacles.Add(At(3, 6, TileType.Hole));

            return MakeLevel(30, new[]
            {
                new LevelGoal { type = TileType.Ice, amount = 14 },
                new LevelGoal { type = TileType.Crate, amount = 3 }
            }, obstacles.ToArray());
        }

        [Test]
        public void StrongCrates_LoseOneLevelPerHit()
        {
            Assert.That(TileTypes.Weakened(TileType.Crate3), Is.EqualTo(TileType.Crate2));
            Assert.That(TileTypes.Weakened(TileType.Crate2), Is.EqualTo(TileType.Crate));
            Assert.That(TileTypes.Weakened(TileType.Crate), Is.EqualTo(TileType.None));

            foreach (TileType crate in new[] { TileType.Crate, TileType.Crate2, TileType.Crate3 })
            {
                Assert.That(TileTypes.IsCrate(crate), Is.True);
                Assert.That(TileTypes.IsObstacle(crate), Is.True);
            }
            Assert.That(TileTypes.IsObstacle(TileType.Ice), Is.False, "Ice is a layer, not something in the grid.");
        }

        [Test]
        public void StrongCrates_CannotBeSwapped_AndBreakNextToMatches()
        {
            BoardModel board = new BoardModel(4, 2);
            // Bottom row: three reds and a two-hit crate; top row: a three-hit crate over the first red
            board.SetTile(0, 0, TileType.Red);
            board.SetTile(1, 0, TileType.Red);
            board.SetTile(2, 0, TileType.Red);
            board.SetTile(3, 0, TileType.Crate2);
            board.SetTile(0, 1, TileType.Crate3);
            board.SetTile(1, 1, TileType.Blue);
            board.SetTile(2, 1, TileType.Green);
            board.SetTile(3, 1, TileType.Yellow);

            MatchSystem matches = new MatchSystem(board);
            MoveFinder finder = new MoveFinder(board, matches, new PowerUpSystem(board));

            Assert.That(finder.IsValidMove(new Vector2Int(3, 0), new Vector2Int(3, 1)), Is.False, "A strong crate was swapped.");

            MatchResult result = matches.FindMatches(new Vector2Int(-1, -1), new Vector2Int(-1, -1));
            Assert.That(result.matchedTiles, Has.Member(new Vector2Int(3, 0)), "A two-hit crate next to a match was not hit.");
            Assert.That(result.matchedTiles, Has.Member(new Vector2Int(0, 1)), "A three-hit crate next to a match was not hit.");
        }

        [Test]
        public void Level_StartsWithItsStrongCratesAndIce()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 10; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);

                Assert.That(sim.Board.GetTile(1, 3), Is.EqualTo(TileType.Crate3));
                Assert.That(sim.Board.GetTile(3, 4), Is.EqualTo(TileType.Crate2));

                for (int x = 0; x < 7; x++)
                {
                    Assert.That(sim.Board.HasIce(x, 0) && sim.Board.HasIce(x, 1), Is.True, "Missing ice, seed " + seed);
                    Assert.That(sim.Board.GetTile(x, 0), Is.Not.EqualTo(TileType.None), "Ice slots still get a tile, seed " + seed);
                }

                Assert.That(sim.Board.HasIce(3, 3), Is.False);
            }
        }

        [Test]
        public void ThroughWholeGames_CratesOnlyWeakenOneStepAtATime_AndIceOnlyBreaks()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 25; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);
                IBot bot = BotFactory.Create(BotStrategy.GoalAware, seed);

                int iceBefore = CountIce(sim.Board);
                int iceGoalBefore = sim.Progress.GetRemaining(TileType.Ice);

                while (sim.Progress.State == LevelState.Playing)
                {
                    Move move = bot.ChooseMove(sim, sim.GetValidMoves());
                    TurnResult turn = sim.PlayMove(move.a, move.b);

                    int broken = 0;
                    foreach (CascadeStep step in turn.steps)
                    {
                        broken += step.iceBroken.Count;

                        foreach (PlacedTile hit in step.damaged)
                        {
                            Assert.That(hit.type == TileType.Crate || hit.type == TileType.Crate2, Is.True, "A crate weakened to " + hit.type + ", seed " + seed);
                        }

                        foreach (PlacedTile gone in step.destroyed)
                        {
                            Assert.That(gone.type, Is.Not.EqualTo(TileType.Crate2).And.Not.EqualTo(TileType.Crate3), "A strong crate vanished in one hit, seed " + seed);
                        }
                    }

                    int iceNow = CountIce(sim.Board);
                    Assert.That(iceNow, Is.EqualTo(iceBefore - broken), "Ice appeared or vanished without being reported, seed " + seed);
                    iceBefore = iceNow;
                }

                // The level has 14 ice and asks for 14, so every broken piece must have counted
                Assert.That(iceGoalBefore - sim.Progress.GetRemaining(TileType.Ice), Is.EqualTo(14 - CountIce(sim.Board)),
                    "Broken ice did not count toward the ice goal, seed " + seed);
            }
        }

        [Test]
        public void IceAndStrongCrateGoals_CanBeCompleted()
        {
            BatchResult result = BatchRunner.Run(MixedLevel(), seed => BotFactory.Create(BotStrategy.GoalAware, seed), 60);

            Assert.That(result.PassRate, Is.GreaterThan(0.3f), "Ice and strong-crate goals are almost never completed.");
        }

        [Test]
        public void Preview_CountsIceUnderTheMatch_AsGoalProgress()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 15; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);

                foreach (Move move in sim.GetValidMoves())
                {
                    MovePreview preview = sim.PreviewMove(move.a, move.b);
                    GameSimulation copy = sim.Clone(seed);
                    TurnResult turn = copy.PlayMove(move.a, move.b);

                    int iceInFirstStep = turn.steps[0].iceBroken.Count;
                    Assert.That(preview.goalTilesDestroyed, Is.GreaterThanOrEqualTo(Mathf.Min(iceInFirstStep, sim.Progress.GetRemaining(TileType.Ice))),
                        "Ice the move would break is missing from its preview, seed " + seed);
                }
            }
        }

        [Test]
        public void ReportedSteps_ReproduceTheBoard_WithStrongCratesAndIce()
        {
            LevelData level = MixedLevel();

            for (int seed = 1; seed <= 15; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);
                IBot bot = BotFactory.Create(BotStrategy.Random, seed);
                TileType[,] tiles = CopyTiles(sim.Board);
                bool[,] ice = CopyIce(sim.Board);

                while (sim.Progress.State == LevelState.Playing)
                {
                    Move move = bot.ChooseMove(sim, sim.GetValidMoves());
                    TurnResult turn = sim.PlayMove(move.a, move.b);

                    TileType held = tiles[move.a.x, move.a.y];
                    tiles[move.a.x, move.a.y] = tiles[move.b.x, move.b.y];
                    tiles[move.b.x, move.b.y] = held;

                    foreach (CascadeStep step in turn.steps)
                    {
                        foreach (PlacedTile tile in step.destroyed) tiles[tile.position.x, tile.position.y] = TileType.None;
                        foreach (PlacedTile tile in step.specials) tiles[tile.position.x, tile.position.y] = tile.type;
                        foreach (PlacedTile tile in step.damaged) tiles[tile.position.x, tile.position.y] = tile.type;
                        foreach (Vector2Int slot in step.iceBroken)
                        {
                            Assert.That(ice[slot.x, slot.y], Is.True, "Ice broke where there was none, seed " + seed);
                            ice[slot.x, slot.y] = false;
                        }

                        foreach (TileMove fall in step.falls)
                        {
                            Assert.That(tiles[fall.to.x, fall.to.y], Is.EqualTo(TileType.None), "A tile fell into an occupied slot, seed " + seed);
                            tiles[fall.to.x, fall.to.y] = tiles[fall.from.x, fall.from.y];
                            tiles[fall.from.x, fall.from.y] = TileType.None;
                        }

                        foreach (PlacedTile tile in step.spawns) tiles[tile.position.x, tile.position.y] = tile.type;
                    }

                    if (turn.shuffled) tiles = CopyTiles(sim.Board);

                    Assert.That(tiles, Is.EqualTo(CopyTiles(sim.Board)), "Replayed tiles differ, seed " + seed);
                    Assert.That(ice, Is.EqualTo(CopyIce(sim.Board)), "Replayed ice differs, seed " + seed);
                }
            }
        }

        private static int CountIce(BoardModel board)
        {
            int count = 0;
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    if (board.HasIce(x, y)) count++;
            return count;
        }

        private static TileType[,] CopyTiles(BoardModel board)
        {
            TileType[,] copy = new TileType[board.Width, board.Height];
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    copy[x, y] = board.GetTile(x, y);
            return copy;
        }

        private static bool[,] CopyIce(BoardModel board)
        {
            bool[,] copy = new bool[board.Width, board.Height];
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    copy[x, y] = board.HasIce(x, y);
            return copy;
        }
    }
}

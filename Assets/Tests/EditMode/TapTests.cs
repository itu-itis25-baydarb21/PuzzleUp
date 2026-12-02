using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;

namespace Match3Engine.Tests
{
    // Power-ups fire on a tap: a move whose two slots are the same
    public class TapTests
    {
        private LevelData level;

        [SetUp]
        public void CreateLevel()
        {
            level = ScriptableObject.CreateInstance<LevelData>();
            level.width = 6;
            level.height = 6;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow };
            level.moveLimit = 20;
            level.goals = new[] { new LevelGoal { type = TileType.Red, amount = 500 } };
        }

        [TearDown]
        public void DestroyLevel()
        {
            Object.DestroyImmediate(level);
        }

        [Test]
        public void Tap_IsOnlyValidOnAPowerUp()
        {
            GameSimulation sim = new GameSimulation(level, 1);
            Vector2Int slot = new Vector2Int(2, 2);

            Assert.That(sim.IsValidMove(slot, slot), Is.False, "Tapping a plain tile must do nothing.");

            sim.Board.SetTile(2, 2, TileType.TNT);
            Assert.That(sim.IsValidMove(slot, slot), Is.True);
            Assert.That(sim.GetValidMoves(), Has.Member(new Move(slot, slot)), "The tap is missing from the list of moves.");
        }

        [Test]
        public void TappingARocket_ClearsItsRow_AndCostsAMove()
        {
            GameSimulation sim = new GameSimulation(level, 2);
            sim.Board.SetTile(1, 3, TileType.RocketHorizontal);
            Vector2Int slot = new Vector2Int(1, 3);

            TurnResult turn = sim.PlayMove(slot, slot);

            Assert.That(turn.valid, Is.True);
            Assert.That(sim.Progress.MovesLeft, Is.EqualTo(19));
            Assert.That(turn.steps[0].activated, Has.Count.EqualTo(1));
            Assert.That(turn.steps[0].activated[0].type, Is.EqualTo(TileType.RocketHorizontal));

            List<Vector2Int> destroyed = new List<Vector2Int>();
            foreach (PlacedTile tile in turn.steps[0].destroyed) destroyed.Add(tile.position);
            for (int x = 0; x < level.width; x++) Assert.That(destroyed, Has.Member(new Vector2Int(x, 3)), "Row slot " + x + " survived the rocket.");
            Assert.That(destroyed, Has.Count.EqualTo(level.width));
        }

        [Test]
        public void TappingTNT_ClearsTheSquareAroundIt()
        {
            GameSimulation sim = new GameSimulation(level, 3);
            sim.Board.SetTile(3, 3, TileType.TNT);

            TurnResult turn = sim.PlayMove(new Vector2Int(3, 3), new Vector2Int(3, 3));

            Assert.That(turn.steps[0].destroyed, Has.Count.EqualTo(9));
        }

        [Test]
        public void TappingAColourBall_ClearsTheMostCommonColour()
        {
            GameSimulation sim = new GameSimulation(level, 4);
            sim.Board.SetTile(0, 0, TileType.ColorBomb);

            TileType target = sim.MostCommonColour();
            int count = 0;
            for (int x = 0; x < level.width; x++)
                for (int y = 0; y < level.height; y++)
                    if (sim.Board.GetTile(x, y) == target) count++;

            TurnResult turn = sim.PlayMove(Vector2Int.zero, Vector2Int.zero);

            int destroyedOfTarget = 0;
            foreach (PlacedTile tile in turn.steps[0].destroyed)
            {
                Assert.That(tile.type == target || tile.type == TileType.ColorBomb, Is.True, "The colour ball hit a " + tile.type);
                if (tile.type == target) destroyedOfTarget++;
            }
            Assert.That(destroyedOfTarget, Is.EqualTo(count));
        }

        [Test]
        public void SwappingAPowerUp_ReportsItAsActivated()
        {
            GameSimulation sim = new GameSimulation(level, 5);
            sim.Board.SetTile(2, 2, TileType.RocketVertical);

            TurnResult turn = sim.PlayMove(new Vector2Int(2, 2), new Vector2Int(3, 2));

            Assert.That(turn.valid, Is.True);
            Assert.That(turn.steps[0].activated, Has.Count.EqualTo(1));
            Assert.That(turn.steps[0].activated[0].position, Is.EqualTo(new Vector2Int(3, 2)), "The rocket fires from where it was swapped to.");
        }

        [Test]
        public void PlainMatch_ActivatesNothing()
        {
            GameSimulation sim = new GameSimulation(level, 6);
            Move move = sim.GetValidMoves()[0];
            while (move.a == move.b) Assert.Fail("A fresh board should have no power-ups.");

            TurnResult turn = sim.PlayMove(move.a, move.b);

            Assert.That(turn.steps[0].activated, Is.Empty);
        }

        [Test]
        public void FourInARow_MakesAVerticalRocket_AndFourInAColumn_AHorizontalOne()
        {
            // Four reds side by side on the bottom row
            BoardModel row = new BoardModel(5, 3);
            for (int x = 0; x < 5; x++) for (int y = 0; y < 3; y++) row.SetTile(x, y, (x + y) % 2 == 0 ? TileType.Blue : TileType.Green);
            for (int x = 0; x < 4; x++) row.SetTile(x, 0, TileType.Red);

            MatchResult rowMatch = new MatchSystem(row).FindMatches(new Vector2Int(1, 0), new Vector2Int(1, 1));
            Assert.That(rowMatch.specialsToCreate.Values, Has.Member(TileType.RocketVertical), "Four in a row should make a rocket that clears a column.");

            // Four reds stacked in the first column
            BoardModel column = new BoardModel(3, 5);
            for (int x = 0; x < 3; x++) for (int y = 0; y < 5; y++) column.SetTile(x, y, (x + y) % 2 == 0 ? TileType.Blue : TileType.Green);
            for (int y = 0; y < 4; y++) column.SetTile(0, y, TileType.Red);

            MatchResult columnMatch = new MatchSystem(column).FindMatches(new Vector2Int(0, 1), new Vector2Int(1, 1));
            Assert.That(columnMatch.specialsToCreate.Values, Has.Member(TileType.RocketHorizontal), "Four in a column should make a rocket that clears a row.");
        }

        [Test]
        public void BotsMayTap_AndTheGameStillPlaysOutCleanly()
        {
            // Whole games where the bots can choose taps; every move they pick must be accepted
            for (int seed = 1; seed <= 20; seed++)
            {
                GameSimulation sim = new GameSimulation(level, seed);
                IBot bot = BotFactory.Create(BotStrategy.GoalAware, seed);

                while (sim.Progress.State == LevelState.Playing)
                {
                    Move move = bot.ChooseMove(sim, sim.GetValidMoves());
                    Assert.That(sim.PlayMove(move.a, move.b).valid, Is.True, "Seed " + seed);
                }
            }
        }
    }
}

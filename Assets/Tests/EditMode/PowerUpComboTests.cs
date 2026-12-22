using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;
using Match3Engine.View;

namespace Match3Engine.Tests
{
    // Two power-ups swapped into each other, and power-ups set off by an explosion
    public class PowerUpComboTests
    {
        private const int size = 9;
        private static readonly Vector2Int from = new Vector2Int(3, 4);
        private static readonly Vector2Int to = new Vector2Int(4, 4);

        private LevelData level;
        private GameSimulation sim;

        [SetUp]
        public void CreateBoard()
        {
            level = ScriptableObject.CreateInstance<LevelData>();
            level.width = size;
            level.height = size;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow };
            level.moveLimit = 20;
            level.goals = new[] { new LevelGoal { type = TileType.Red, amount = 500 } };
            sim = new GameSimulation(level, 1);

            // Pairs of colours in rows, so nothing matches by itself
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    sim.Board.SetTile(x, y, (x + y / 2 * 2) % 4 < 2 ? (y % 2 == 0 ? TileType.Blue : TileType.Green) : (y % 2 == 0 ? TileType.Yellow : TileType.Pink));
        }

        [TearDown]
        public void DestroyLevel()
        {
            Object.DestroyImmediate(level);
        }

        private CascadeStep Swap(TileType a, TileType b)
        {
            sim.Board.SetTile(from.x, from.y, a);
            sim.Board.SetTile(to.x, to.y, b);

            MovePreview preview = sim.PreviewMove(from, to);
            TurnResult turn = sim.PlayMove(from, to);

            Assert.That(turn.valid, Is.True);
            Assert.That(preview.tilesDestroyed, Is.EqualTo(turn.steps[0].destroyed.Count + turn.steps[0].damaged.Count + turn.steps[0].chainsBroken.Count),
                "What a bot is shown must be what really happens.");
            return turn.steps[0];
        }

        private static HashSet<Vector2Int> Destroyed(CascadeStep step)
        {
            return new HashSet<Vector2Int>(step.destroyed.Select(tile => tile.position));
        }

        private static HashSet<Vector2Int> Slots(System.Func<int, int, bool> included)
        {
            HashSet<Vector2Int> slots = new HashSet<Vector2Int>();
            for (int x = 0; x < size; x++) for (int y = 0; y < size; y++) if (included(x, y)) slots.Add(new Vector2Int(x, y));
            return slots;
        }

        [TestCase(TileType.RocketHorizontal, TileType.RocketHorizontal)]
        [TestCase(TileType.RocketHorizontal, TileType.RocketVertical)]
        [TestCase(TileType.RocketVertical, TileType.RocketVertical)]
        public void TwoRockets_ClearTheRowAndTheColumn_WhicheverWayTheyPoint(TileType a, TileType b)
        {
            Assert.That(Destroyed(Swap(a, b)), Is.EquivalentTo(Slots((x, y) => x == to.x || y == to.y)));
        }

        [TestCase(TileType.RocketHorizontal, TileType.TNT)]
        [TestCase(TileType.TNT, TileType.RocketVertical)]
        public void RocketAndTNT_ClearThreeRowsAndThreeColumns(TileType a, TileType b)
        {
            Assert.That(Destroyed(Swap(a, b)), Is.EquivalentTo(Slots((x, y) => Mathf.Abs(x - to.x) <= 1 || Mathf.Abs(y - to.y) <= 1)));
        }

        [Test]
        public void TwoTNTs_MakeOneBigExplosion()
        {
            Assert.That(Destroyed(Swap(TileType.TNT, TileType.TNT)), Is.EquivalentTo(Slots((x, y) => Mathf.Abs(x - to.x) <= 3 && Mathf.Abs(y - to.y) <= 3)));
        }

        [Test]
        public void TwoColourBalls_ClearTheWholeBoard()
        {
            Assert.That(Destroyed(Swap(TileType.ColorBomb, TileType.ColorBomb)), Has.Count.EqualTo(size * size));
        }

        [TestCase(TileType.ColorBomb, TileType.RocketHorizontal)]
        [TestCase(TileType.RocketVertical, TileType.ColorBomb)]
        [TestCase(TileType.ColorBomb, TileType.TNT)]
        [TestCase(TileType.TNT, TileType.ColorBomb)]
        public void AColourBallAndAnother_TurnTheMostCommonColourIntoIt_AndFireThemAll(TileType a, TileType b)
        {
            sim.Board.SetTile(from.x, from.y, a);
            sim.Board.SetTile(to.x, to.y, b);
            TileType colour = sim.MostCommonColour();
            HashSet<Vector2Int> ofColour = Slots((x, y) => sim.Board.GetTile(x, y) == colour);
            bool tnt = a == TileType.TNT || b == TileType.TNT;

            CascadeStep step = Swap(a, b);

            Assert.That(step.activated[0].shape, Is.EqualTo(BlastShape.ColourToPowerUps));

            List<Blast> volley = step.activated.Where(blast => blast.fromBall).ToList();
            Assert.That(volley, Has.Count.EqualTo(ofColour.Count + 1), "Every tile of the colour, and the power-up itself.");
            Assert.That(ofColour, Is.SubsetOf(volley.Select(blast => blast.position)));
            Assert.That(volley.All(blast => (blast.type == TileType.TNT) == tnt), Is.True);

            HashSet<Vector2Int> expected = new HashSet<Vector2Int>(volley.SelectMany(blast => blast.slots));
            expected.Add(step.activated[0].position);
            Assert.That(Destroyed(step), Is.EquivalentTo(expected));

            // A turned tile still counts as its own colour
            Assert.That(step.destroyed.Count(tile => tile.type == colour), Is.EqualTo(ofColour.Count));
        }

        [Test]
        public void APowerUpCaughtInAnExplosion_GoesOffToo_AndSoOn()
        {
            sim.Board.SetTile(1, 4, TileType.RocketHorizontal);
            sim.Board.SetTile(6, 4, TileType.RocketVertical);
            sim.Board.SetTile(6, 7, TileType.TNT);

            CascadeStep step = sim.PlayMove(new Vector2Int(1, 4), new Vector2Int(1, 4)).steps[0];

            Assert.That(step.activated.Select(blast => blast.position), Is.EqualTo(new[] { new Vector2Int(1, 4), new Vector2Int(6, 4), new Vector2Int(6, 7) }));
            Assert.That(Destroyed(step), Is.EquivalentTo(Slots((x, y) => y == 4 || x == 6 || (Mathf.Abs(x - 6) <= 1 && Mathf.Abs(y - 7) <= 1))));
        }

        [Test]
        public void AChainedPowerUp_OnlyLosesItsChain()
        {
            sim.Board.SetTile(1, 4, TileType.RocketHorizontal);
            sim.Board.SetTile(6, 4, TileType.TNT);
            sim.Board.SetChain(6, 4, true);

            CascadeStep step = sim.PlayMove(new Vector2Int(1, 4), new Vector2Int(1, 4)).steps[0];

            Assert.That(step.activated, Has.Count.EqualTo(1));
            Assert.That(step.chainsBroken, Is.EqualTo(new[] { new Vector2Int(6, 4) }));
        }

        [Test]
        public void AStrongCrate_LosesALayerForEveryBlastThatReachesIt()
        {
            // The rocket reaches both crates; the TNT it sets off also reaches the nearer one
            sim.Board.SetTile(1, 4, TileType.RocketHorizontal);
            sim.Board.SetTile(6, 4, TileType.TNT);
            sim.Board.SetTile(7, 4, TileType.Crate3);
            sim.Board.SetTile(8, 4, TileType.Crate2);

            CascadeStep step = sim.PlayMove(new Vector2Int(1, 4), new Vector2Int(1, 4)).steps[0];

            Assert.That(step.damaged.Single(crate => crate.position == new Vector2Int(7, 4)).type, Is.EqualTo(TileType.Crate), "Two blasts, two layers.");
            Assert.That(step.damaged.Single(crate => crate.position == new Vector2Int(8, 4)).type, Is.EqualTo(TileType.Crate), "Only the rocket reaches this one.");
        }

        [Test]
        public void EverythingDestroyed_HasItsMomentOnScreen()
        {
            sim.Board.SetTile(0, 0, TileType.TNT);
            sim.Board.SetTile(8, 8, TileType.ColorBomb);

            foreach (TileType partner in new[] { TileType.RocketHorizontal, TileType.TNT, TileType.Propeller, TileType.ColorBomb, TileType.Blue })
            {
                CascadeStep step = Swap(TileType.ColorBomb, partner);
                BlastTimeline timeline = new BlastTimeline(step.activated);

                Assert.That(Destroyed(step), Is.SubsetOf(timeline.reached.Keys));
                for (int i = 0; i < step.activated.Count; i++)
                {
                    Blast blast = step.activated[i];
                    Assert.That(timeline.reached[blast.position], Is.GreaterThanOrEqualTo(timeline.starts[i]), "A power-up vanished before it went off.");
                    if (blast.fromBall) Assert.That(timeline.turns[blast], Is.LessThan(timeline.starts[i]), "A tile fired before it had turned.");
                }
                Assert.That(timeline.reached.Values.Max(), Is.LessThan(3f), "Nobody wants to wait longer than this.");
            }
        }

        [Test]
        public void TheSameSeed_StillPlaysOutTheSame_WithCombos()
        {
            string[] games = new string[2];

            for (int run = 0; run < 2; run++)
            {
                GameSimulation game = new GameSimulation(level, 7);
                IBot bot = BotFactory.Create(BotStrategy.Greedy, 7);
                game.Board.SetTile(4, 4, TileType.ColorBomb);
                game.Board.SetTile(4, 5, TileType.TNT);

                while (game.Progress.State == LevelState.Playing)
                {
                    Move move = bot.ChooseMove(game, game.GetValidMoves());
                    game.PlayMove(move.a, move.b);
                    games[run] += move.a + "" + move.b + game.Progress.TotalRemaining + ";";
                }
            }

            Assert.That(games[1], Is.EqualTo(games[0]));
        }
    }
}

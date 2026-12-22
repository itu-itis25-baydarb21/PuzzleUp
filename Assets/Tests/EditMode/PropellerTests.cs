using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;
using Match3Engine.View;

namespace Match3Engine.Tests
{
    // Four in a square: the match, the propeller it makes, where it flies and what it carries
    public class PropellerTests
    {
        private const int size = 9;
        private static readonly Vector2Int from = new Vector2Int(3, 4);
        private static readonly Vector2Int to = new Vector2Int(4, 4);
        private static readonly Vector2Int none = new Vector2Int(-1, -1);

        private readonly List<LevelData> levels = new List<LevelData>();

        [TearDown]
        public void DestroyLevels()
        {
            foreach (LevelData level in levels) Object.DestroyImmediate(level);
            levels.Clear();
        }

        // A board where nothing matches by itself
        private GameSimulation Board(params LevelGoal[] goals)
        {
            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            level.width = level.height = size;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow, TileType.Pink };
            level.moveLimit = 20;
            level.goals = goals.Length > 0 ? goals : new[] { new LevelGoal { type = TileType.Purple, amount = 500 } };
            levels.Add(level);

            GameSimulation sim = new GameSimulation(level, 1);
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    sim.Board.SetTile(x, y, (x + y / 2 * 2) % 4 < 2 ? (y % 2 == 0 ? TileType.Blue : TileType.Green) : (y % 2 == 0 ? TileType.Yellow : TileType.Pink));
            return sim;
        }

        // Reads rows from the top down; '.' is a hole
        private static BoardModel Read(params string[] rows)
        {
            BoardModel board = new BoardModel(rows[0].Length, rows.Length);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[0].Length; x++)
                {
                    char c = rows[rows.Length - 1 - y][x];
                    board.SetTile(x, y, c == 'R' ? TileType.Red : c == 'B' ? TileType.Blue : TileType.Hole);
                }
            return board;
        }

        [TestCase(TileType.Propeller, "RR", "RR")]
        [TestCase(TileType.Propeller, "RR.", "RRR")]
        [TestCase(TileType.Propeller, "RRR", "RRR")]
        [TestCase(TileType.RocketVertical, "RR..", "RRRR")]
        [TestCase(TileType.RocketHorizontal, "R.", "R.", "RR", "RR")]
        [TestCase(TileType.TNT, "R..", "R..", "RRR")]
        [TestCase(TileType.TNT, "RRR", "RRR", "RRR")]
        [TestCase(TileType.ColorBomb, "RR...", "RRRRR")]
        public void TheShapeDecidesThePowerUp_TheStrongestFirst(TileType expected, params string[] rows)
        {
            BoardModel board = Read(rows);
            MatchResult result = new MatchSystem(board).FindMatches(none, none);

            Assert.That(result.specialsToCreate.Values, Is.EqualTo(new[] { expected }));
            Assert.That(result.matchedTiles, Has.Count.EqualTo(string.Concat(rows).Count(c => c == 'R')));
        }

        [Test]
        public void ASwapThatOnlyMakesASquare_IsAMove_AndLeavesAPropellerWhereThePlayerWent()
        {
            GameSimulation sim = Board();
            sim.Board.SetTile(4, 4, TileType.Red);
            sim.Board.SetTile(5, 4, TileType.Red);
            sim.Board.SetTile(4, 5, TileType.Red);
            sim.Board.SetTile(5, 5, TileType.Blue);
            sim.Board.SetTile(6, 5, TileType.Red);

            CascadeStep step = sim.PlayMove(new Vector2Int(6, 5), new Vector2Int(5, 5)).steps[0];

            Assert.That(step.specials.Single().type, Is.EqualTo(TileType.Propeller));
            Assert.That(step.specials.Single().position, Is.EqualTo(new Vector2Int(5, 5)));
        }

        [Test]
        public void AFreshBoard_HasNoSquares()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                LevelData level = ScriptableObject.CreateInstance<LevelData>();
                level.width = level.height = 8;
                level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow };
                level.moveLimit = 5;
                level.goals = new[] { new LevelGoal { type = TileType.Red, amount = 5 } };
                levels.Add(level);

                Assert.That(new MatchSystem(new GameSimulation(level, seed).Board).FindMatches(none, none).matchedTiles, Is.Empty);
            }
        }

        private static HashSet<Vector2Int> Beside(Vector2Int slot)
        {
            return new HashSet<Vector2Int> { slot, slot + Vector2Int.up, slot + Vector2Int.down, slot + Vector2Int.left, slot + Vector2Int.right };
        }

        private static HashSet<Vector2Int> Destroyed(CascadeStep step)
        {
            return new HashSet<Vector2Int>(step.destroyed.Select(tile => tile.position));
        }

        [Test]
        public void ItBreaksTheTilesBesideIt_AndFliesToWhatTheGoalsNeed()
        {
            Vector2Int crate = new Vector2Int(2, 7), stone = new Vector2Int(8, 8), red = new Vector2Int(0, 0);

            // The goal's obstacle before the goal's colour, and that before any other obstacle
            GameSimulation sim = Board(new LevelGoal { type = TileType.Crate, amount = 1 }, new LevelGoal { type = TileType.Red, amount = 5 });
            sim.Board.SetTile(to.x, to.y, TileType.Propeller);
            sim.Board.SetTile(crate.x, crate.y, TileType.Crate);
            sim.Board.SetTile(stone.x, stone.y, TileType.Stone);
            sim.Board.SetTile(red.x, red.y, TileType.Red);

            CascadeStep step = sim.PlayMove(to, to).steps[0];
            Assert.That(step.activated.Single().target, Is.EqualTo(crate));
            Assert.That(Destroyed(step), Is.EquivalentTo(Beside(to).Append(crate)));

            sim = Board(new LevelGoal { type = TileType.Red, amount = 5 });
            sim.Board.SetTile(to.x, to.y, TileType.Propeller);
            sim.Board.SetTile(stone.x, stone.y, TileType.Stone);
            sim.Board.SetTile(red.x, red.y, TileType.Red);
            Assert.That(sim.PlayMove(to, to).steps[0].activated.Single().target, Is.EqualTo(red));
        }

        [Test]
        public void ItCracksIceTheGoalsNeed()
        {
            GameSimulation sim = Board(new LevelGoal { type = TileType.Ice, amount = 1 });
            sim.Board.SetTile(to.x, to.y, TileType.Propeller);
            sim.Board.SetIce(1, 6, true);

            CascadeStep step = sim.PlayMove(to, to).steps[0];
            Assert.That(step.iceBroken, Is.EqualTo(new[] { new Vector2Int(1, 6) }));
            Assert.That(sim.Progress.State, Is.EqualTo(LevelState.Won));
        }

        private CascadeStep Swap(GameSimulation sim, TileType a, TileType b)
        {
            sim.Board.SetTile(from.x, from.y, a);
            sim.Board.SetTile(to.x, to.y, b);

            MovePreview preview = sim.PreviewMove(from, to);
            CascadeStep step = sim.PlayMove(from, to).steps[0];

            Assert.That(preview.tilesDestroyed, Is.EqualTo(step.destroyed.Count + step.damaged.Count + step.chainsBroken.Count), "What a bot is shown must be what really happens.");

            BlastTimeline timeline = new BlastTimeline(step.activated);
            Assert.That(Destroyed(step), Is.SubsetOf(timeline.reached.Keys), "Everything destroyed needs its moment on screen.");
            Assert.That(timeline.reached.Values.Max(), Is.LessThan(3f));
            return step;
        }

        [TestCase(TileType.Propeller, TileType.TNT)]
        [TestCase(TileType.TNT, TileType.Propeller)]
        [TestCase(TileType.Propeller, TileType.RocketHorizontal)]
        [TestCase(TileType.RocketVertical, TileType.Propeller)]
        public void ItCarriesARocketOrTNT_WhichGoesOffWhereItLands(TileType a, TileType b)
        {
            Vector2Int crate = new Vector2Int(1, 7);
            GameSimulation sim = Board(new LevelGoal { type = TileType.Crate, amount = 9 });
            sim.Board.SetTile(crate.x, crate.y, TileType.Crate2);

            CascadeStep step = Swap(sim, a, b);
            TileType cargo = a == TileType.Propeller ? b : a;

            Assert.That(step.activated.Select(blast => blast.type), Is.EqualTo(new[] { TileType.Propeller, cargo }));
            Assert.That(step.activated[1].position, Is.EqualTo(crate));

            HashSet<Vector2Int> expected = Beside(to);
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    if (cargo == TileType.TNT ? Mathf.Abs(x - crate.x) <= 1 && Mathf.Abs(y - crate.y) <= 1 : cargo == TileType.RocketHorizontal ? y == crate.y : x == crate.x) expected.Add(new Vector2Int(x, y));
            expected.Remove(crate);
            Assert.That(Destroyed(step), Is.EquivalentTo(expected));

            // The crate is hit once, by the cargo, not by the landing as well
            Assert.That(step.damaged.Single().type, Is.EqualTo(TileType.Crate));

            BlastTimeline timeline = new BlastTimeline(step.activated);
            Assert.That(timeline.starts[1], Is.EqualTo(BlastTimeline.FlightTime(to, crate)).Within(0.001f), "It goes off when it lands.");
        }

        [Test]
        public void TwoPropellers_FlyToThreePlaces()
        {
            GameSimulation sim = Board(new LevelGoal { type = TileType.Crate, amount = 9 });
            Vector2Int[] crates = { new Vector2Int(0, 8), new Vector2Int(8, 8), new Vector2Int(8, 0) };
            foreach (Vector2Int crate in crates) sim.Board.SetTile(crate.x, crate.y, TileType.Crate);

            CascadeStep step = Swap(sim, TileType.Propeller, TileType.Propeller);

            Assert.That(step.activated.Select(blast => blast.target.Value), Is.EquivalentTo(crates));
            Assert.That(Destroyed(step), Is.EquivalentTo(Beside(to).Concat(crates)));
        }

        [Test]
        public void AColourBall_TurnsAWholeColourIntoPropellers()
        {
            GameSimulation sim = Board(new LevelGoal { type = TileType.Crate, amount = 9 });
            sim.Board.SetTile(8, 8, TileType.Crate);
            sim.Board.SetTile(from.x, from.y, TileType.ColorBomb);
            sim.Board.SetTile(to.x, to.y, TileType.Propeller);
            TileType colour = sim.MostCommonColour();
            int ofColour = 0;
            for (int x = 0; x < size; x++) for (int y = 0; y < size; y++) if (sim.Board.GetTile(x, y) == colour) ofColour++;

            CascadeStep step = Swap(sim, TileType.ColorBomb, TileType.Propeller);

            List<Blast> flights = step.activated.Where(blast => blast.type == TileType.Propeller).ToList();
            Assert.That(flights, Has.Count.EqualTo(ofColour + 1));
            Assert.That(flights[0].target, Is.EqualTo(new Vector2Int(8, 8)), "The first one takes what the goals need.");

            List<Vector2Int> targets = flights.Where(blast => blast.target.HasValue).Select(blast => blast.target.Value).ToList();
            Assert.That(targets, Is.Unique);
            Assert.That(targets.Intersect(flights.Select(blast => blast.position)), Is.Empty, "None flies to another one.");
        }

        [Test]
        public void AHint_NamesTheTilesThatWouldMatch_AndTheOneToDrag()
        {
            GameSimulation sim = Board();
            sim.Board.SetTile(4, 4, TileType.Red);
            sim.Board.SetTile(5, 4, TileType.Red);
            sim.Board.SetTile(4, 5, TileType.Red);
            sim.Board.SetTile(5, 5, TileType.Blue);
            sim.Board.SetTile(6, 5, TileType.Red);

            // The same swap, named from either side
            foreach (Move move in new[] { new Move(new Vector2Int(6, 5), new Vector2Int(5, 5)), new Move(new Vector2Int(5, 5), new Vector2Int(6, 5)) })
            {
                TileType before = sim.Board.GetTile(6, 5);
                MoveHint hint = sim.HintFor(move);

                Assert.That(hint.from, Is.EqualTo(new Vector2Int(6, 5)));
                Assert.That(hint.to, Is.EqualTo(new Vector2Int(5, 5)));
                Assert.That(hint.tiles, Is.EquivalentTo(new[] { new Vector2Int(4, 4), new Vector2Int(5, 4), new Vector2Int(4, 5), new Vector2Int(6, 5) }));
                Assert.That(sim.Board.GetTile(6, 5), Is.EqualTo(before), "Looking must not change the board.");
            }

            MoveHint chosen = HintTimer.Choose(sim);
            Assert.That(sim.IsValidMove(chosen.from, chosen.to), Is.True);
            Assert.That(chosen.tiles, Has.Count.GreaterThanOrEqualTo(3));
        }
    }
}

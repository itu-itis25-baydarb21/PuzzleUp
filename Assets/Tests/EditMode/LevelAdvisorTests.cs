using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Players;

namespace Match3Engine.Tests
{
    public class LevelAdvisorTests
    {
        private List<Object> created = new List<Object>();
        private PlayerModelSettings settings;

        [SetUp]
        public void CreateSettings()
        {
            settings = ScriptableObject.CreateInstance<PlayerModelSettings>();
            created.Add(settings);
        }

        [TearDown]
        public void DestroyCreated()
        {
            foreach (Object item in created) if (item != null) Object.DestroyImmediate(item);
            created.Clear();
        }

        private LevelData MakeLevel(int moves, int goal, params LevelObstacle[] obstacles)
        {
            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            level.width = 8;
            level.height = 8;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow, TileType.Pink };
            level.moveLimit = moves;
            level.goals = new[]
            {
                new LevelGoal { type = TileType.Red, amount = goal },
                new LevelGoal { type = TileType.Blue, amount = goal }
            };
            level.obstacles = obstacles;
            created.Add(level);
            return level;
        }

        private static LevelObstacle At(int x, int y, TileType type)
        {
            return new LevelObstacle { position = new Vector2Int(x, y), type = type };
        }

        private static int Supply(LevelData level, TileType goalType)
        {
            int count = 0;
            foreach (LevelObstacle obstacle in level.obstacles)
                if (goalType == TileType.Crate ? TileTypes.IsCrate(obstacle.type) : obstacle.type == goalType) count++;
            return count;
        }

        [Test]
        public void EveryVariant_IsALevelThatCanBePlayed()
        {
            LevelData level = MakeLevel(11, 20, At(1, 1, TileType.Crate), At(2, 1, TileType.Crate2), At(5, 0, TileType.Ice), At(0, 7, TileType.Hole));
            level.goals = new[]
            {
                new LevelGoal { type = TileType.Red, amount = 20 },
                new LevelGoal { type = TileType.Crate, amount = 2 },
                new LevelGoal { type = TileType.Ice, amount = 1 }
            };

            List<LevelVariant> variants = LevelAdvisor.MakeVariants(level);
            foreach (LevelVariant variant in variants) created.Add(variant.level);

            Assert.That(variants.Count, Is.GreaterThan(8), "Too few variations to choose from.");
            Assert.That(variants[0].description, Is.EqualTo("As it is"));
            Assert.That(JsonUtility.ToJson(variants[0].level), Is.EqualTo(JsonUtility.ToJson(level)), "The first entry must be the level unchanged.");

            HashSet<string> seen = new HashSet<string>();
            foreach (LevelVariant variant in variants)
            {
                LevelData v = variant.level;
                string where = variant.description;

                Assert.That(seen.Add(JsonUtility.ToJson(v)), Is.True, "Two variants are the same level: " + where);
                Assert.That(v.moveLimit, Is.InRange(5, 50), where);
                Assert.That(v.availableTileTypes.Length, Is.InRange(3, 5), where);
                Assert.That(v.goals, Is.Not.Empty, where);

                foreach (LevelGoal goal in v.goals)
                {
                    Assert.That(goal.amount, Is.GreaterThan(0), where);

                    if (goal.type >= TileType.Red && goal.type <= TileType.Pink)
                        Assert.That(v.availableTileTypes, Has.Member(goal.type), "A goal on a colour not in play: " + where);
                    else
                        Assert.That(goal.amount, Is.LessThanOrEqualTo(Supply(v, goal.type)), "A goal asks for more than the level has: " + where);
                }
            }
        }

        [Test]
        public void Variants_IncludeEachKindOfChange()
        {
            List<LevelVariant> variants = LevelAdvisor.MakeVariants(MakeLevel(11, 20, At(3, 3, TileType.Crate)));
            List<string> descriptions = new List<string>();
            foreach (LevelVariant variant in variants)
            {
                created.Add(variant.level);
                descriptions.Add(variant.description);
            }

            Assert.That(descriptions, Has.Some.StartsWith("Moves 11 → 8"));
            Assert.That(descriptions, Has.Some.StartsWith("Moves 11 → 14"));
            Assert.That(descriptions, Has.Some.StartsWith("Goals ×0.75"));
            Assert.That(descriptions, Has.Some.StartsWith("Colours 5 → 4"));
            Assert.That(descriptions, Has.Some.EqualTo("Remove all crates"));
        }

        [Test]
        public void Run_IsRepeatable_AndPlaysEveryVariantWithTheWholeCrowd()
        {
            LevelData level = MakeLevel(11, 20);

            AdvisorRun first = new AdvisorRun(level, settings, 40);
            first.RunToEnd();
            AdvisorRun second = new AdvisorRun(level, settings, 40);
            second.RunToEnd();

            Assert.That(first.StepsDone, Is.EqualTo(ObstaclePlacer.HeatGames + first.Variants.Count * 40));
            Assert.That(first.StepsDone, Is.EqualTo(first.TotalSteps));
            Assert.That(first.Variants.FindAll(v => v.description.StartsWith("Add ")), Is.Not.Empty, "No obstacle placement was tried.");
            for (int i = 0; i < first.Variants.Count; i++)
            {
                Assert.That(first.Variants[i].report.players, Is.EqualTo(40));
                Assert.That(second.Variants[i].Score, Is.EqualTo(first.Variants[i].Score), first.Variants[i].description);
            }

            first.Release(null);
            second.Release(null);
        }

        [Test]
        public void Best_OnlyOffersImprovements_BestFirst()
        {
            LevelData level = MakeLevel(11, 20);
            AdvisorRun run = new AdvisorRun(level, settings, 60);
            run.RunToEnd();

            List<LevelVariant> best = LevelAdvisor.Best(run.Variants, 3);

            Assert.That(best.Count, Is.LessThanOrEqualTo(3));
            float previous = float.MaxValue;
            foreach (LevelVariant variant in best)
            {
                Assert.That(variant.Score, Is.GreaterThan(run.Variants[0].Score), "Offered a change that is not better: " + variant.description);
                Assert.That(variant.Score, Is.LessThanOrEqualTo(previous), "Not sorted best first.");
                previous = variant.Score;
            }

            run.Release(null);
        }

        [Test]
        public void ForALevelThatIsFarTooEasy_TheTopSuggestionMakesItHarder()
        {
            // 25 moves for 20 + 20 is a free pass: nobody pays. Anything that helps must make it harder.
            LevelData level = MakeLevel(25, 20);
            AdvisorRun run = new AdvisorRun(level, settings, 80);
            run.RunToEnd();

            List<LevelVariant> best = LevelAdvisor.Best(run.Variants, 3);
            Assert.That(best, Is.Not.Empty, "Nothing was suggested for a level nobody pays on.");

            LevelData top = best[0].level;
            bool harder = top.moveLimit < level.moveLimit
                || top.availableTileTypes.Length > level.availableTileTypes.Length
                || top.goals[0].amount > level.goals[0].amount
                || top.obstacles.Length > level.obstacles.Length;
            Assert.That(harder, Is.True, "The top suggestion made a too-easy level easier: " + best[0].description);

            run.Release(null);
        }

        [Test]
        public void Score_RewardsRevenue_AndChargesForLostPlayers()
        {
            LevelReport earning = new LevelReport { players = 100, quit = 5, revenue = 8f };
            LevelReport losing = new LevelReport { players = 100, quit = 60, revenue = 12f };
            LevelReport idle = new LevelReport { players = 100, quit = 0, revenue = 0f };

            Assert.That(LevelAdvisor.Score(earning), Is.GreaterThan(LevelAdvisor.Score(idle)));
            Assert.That(LevelAdvisor.Score(earning), Is.GreaterThan(LevelAdvisor.Score(losing)), "Losing most players must outweigh a little extra revenue.");
        }
    }
}

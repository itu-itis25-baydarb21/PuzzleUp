using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Players;

namespace Match3Engine.Tests
{
    public class ObstaclePlacerTests
    {
        private List<Object> created = new List<Object>();

        [TearDown]
        public void DestroyCreated()
        {
            foreach (Object item in created) if (item != null) Object.DestroyImmediate(item);
            created.Clear();
        }

        private LevelData MakeLevel(params LevelObstacle[] obstacles)
        {
            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            level.width = 8;
            level.height = 8;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow, TileType.Pink };
            level.moveLimit = 15;
            level.goals = new[] { new LevelGoal { type = TileType.Red, amount = 20 } };
            level.obstacles = obstacles;
            created.Add(level);
            return level;
        }

        private static LevelObstacle At(int x, int y, TileType type)
        {
            return new LevelObstacle { position = new Vector2Int(x, y), type = type };
        }

        private static List<Vector2Int> Row(int y, int fromX, int toX)
        {
            List<Vector2Int> cells = new List<Vector2Int>();
            for (int x = fromX; x <= toX; x++) cells.Add(new Vector2Int(x, y));
            return cells;
        }

        [Test]
        public void AWallOfStones_SealsTheBoardBelowIt()
        {
            LevelData level = MakeLevel();

            Assert.That(ObstaclePlacer.Seals(level, TileType.Stone, Row(4, 0, 7)), Is.True, "Nothing can get past a full row of stones.");
            Assert.That(ObstaclePlacer.Seals(level, TileType.Chain, Row(4, 0, 7)), Is.True, "Chained tiles hold up everything above them too.");
        }

        [Test]
        public void AGapInTheWall_LetsTilesSlideThrough()
        {
            LevelData level = MakeLevel();

            // Stones in every other slot: each slot under a stone is fed diagonally from an open neighbour
            List<Vector2Int> alternate = new List<Vector2Int> { new Vector2Int(0, 4), new Vector2Int(2, 4), new Vector2Int(4, 4), new Vector2Int(6, 4) };
            Assert.That(ObstaclePlacer.Seals(level, TileType.Stone, alternate), Is.False);

            // A single gap is not enough: a slide only comes from the slot diagonally above,
            // so the slots under the far end of the wall stay empty
            Assert.That(ObstaclePlacer.Seals(level, TileType.Stone, Row(4, 0, 6)), Is.True);
            Assert.That(ObstaclePlacer.Seals(level, TileType.Stone, Row(0, 0, 7)), Is.False, "Stones on the bottom row have nothing below them.");
        }

        [Test]
        public void CratesAndIce_NeverSeal()
        {
            LevelData level = MakeLevel();

            Assert.That(ObstaclePlacer.Seals(level, TileType.Crate, Row(4, 0, 7)), Is.False);
            Assert.That(ObstaclePlacer.Seals(level, TileType.Ice, Row(4, 0, 7)), Is.False);
        }

        [Test]
        public void BusiestCells_ComeInMirroredPairs_OnTheHottestFreeSlots()
        {
            LevelData level = MakeLevel(At(2, 5, TileType.Crate));

            float[,] heat = new float[8, 8];
            heat[2, 5] = 100f; heat[5, 5] = 100f;   // the hottest pair, but one of its slots is taken
            heat[1, 3] = 50f; heat[6, 3] = 50f;
            heat[3, 6] = 40f; heat[4, 6] = 40f;

            List<Vector2Int> cells = ObstaclePlacer.BusiestFreeCells(level, heat, TileType.Stone, 4);

            Assert.That(cells, Has.Count.EqualTo(4));
            Assert.That(cells, Has.Member(new Vector2Int(1, 3)));
            Assert.That(cells, Has.Member(new Vector2Int(6, 3)));
            Assert.That(cells, Has.Member(new Vector2Int(3, 6)));
            Assert.That(cells, Has.Member(new Vector2Int(4, 6)));
            Assert.That(cells, Has.No.Member(new Vector2Int(2, 5)), "A taken slot was offered.");
        }

        [Test]
        public void BusiestCells_SkipAPlacementThatWouldSeal()
        {
            // Stones in columns 3 and 6 of a row: stones between them would leave the slots under the
            // middle of that run with nothing open diagonally above
            LevelData level = MakeLevel(At(2, 4, TileType.Stone), At(5, 4, TileType.Stone));
            Assert.That(ObstaclePlacer.Seals(level, TileType.Stone, new List<Vector2Int>()), Is.False, "The starting board must be fine.");

            float[,] heat = new float[8, 8];
            heat[3, 4] = 100f; heat[4, 4] = 100f;
            heat[0, 1] = 10f; heat[7, 1] = 10f;

            List<Vector2Int> cells = ObstaclePlacer.BusiestFreeCells(level, heat, TileType.Stone, 2);

            Assert.That(cells, Has.No.Member(new Vector2Int(3, 4)));
            Assert.That(cells, Has.Member(new Vector2Int(0, 1)));
            Assert.That(cells, Has.Member(new Vector2Int(7, 1)));
        }

        [Test]
        public void Heatmap_CountsWhereTilesWereCleared()
        {
            LevelData level = MakeLevel(At(0, 7, TileType.Hole));
            float[,] heat = ObstaclePlacer.Heatmap(level, BotStrategy.GoalAware, 4, 1);

            float total = 0f;
            foreach (float value in heat) total += value;

            Assert.That(total, Is.GreaterThan(10f), "Four games cleared hardly anything.");
            Assert.That(heat[0, 7], Is.EqualTo(0f), "A hole was counted as cleared.");
        }

        [Test]
        public void Proposals_AreDescribedByRowAndColumn()
        {
            LevelData level = MakeLevel();
            float[,] heat = new float[8, 8];
            heat[2, 7] = 9f; heat[5, 7] = 9f;

            List<KeyValuePair<string, LevelData>> proposals = ObstaclePlacer.Propose(level, heat);
            foreach (KeyValuePair<string, LevelData> proposal in proposals) created.Add(proposal.Value);

            KeyValuePair<string, LevelData> stones = proposals.Find(p => p.Key.Contains("stones"));
            Assert.That(stones.Key, Does.Contain("row 1: columns 3, 6"), stones.Key);
            Assert.That(stones.Value.obstacles, Has.Length.EqualTo(2));
            Assert.That(level.obstacles, Is.Empty, "The original level was changed.");
        }
    }
}

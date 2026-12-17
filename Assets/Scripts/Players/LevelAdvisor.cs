using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Players
{
    // One possible change to a level, and what the simulated players did with it
    public class LevelVariant
    {
        // What changed, in a few words, e.g. "Moves 11 → 9"
        public string description;
        public LevelData level;
        public LevelReport report = new LevelReport();

        public float Score => LevelAdvisor.Score(report);
    }

    // Suggests changes to a level that have actually been tried: every variation is played by the
    // same crowd of simulated players, and the best ones are offered to the designer with numbers.
    public static class LevelAdvisor
    {
        // The colours a level can use, in the order the designer switches them on
        public static readonly TileType[] Palette =
        {
            TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow, TileType.Pink
        };

        // How much revenue one lost player costs in the ranking: a percent of players lost
        // weighs as much as 0.3 revenue per 100 players. A first guess, like the model's other numbers.
        public const float costPerPercentLost = 0.3f;

        // Revenue per 100 players, minus a cost for every player the level drives away
        public static float Score(LevelReport report)
        {
            return report.RevenuePer100Players - costPerPercentLost * report.QuitRate * 100f;
        }

        // Nearby versions of the level, each one change away from it. The first entry is the level
        // itself, unchanged, so the others can be compared against it on equal terms.
        public static List<LevelVariant> MakeVariants(LevelData original)
        {
            List<LevelVariant> variants = new List<LevelVariant>();
            variants.Add(new LevelVariant { description = "As it is", level = Copy(original) });

            // Moves: small steps for a level that is nearly right, and bigger ones (a fifth and
            // about a third) for a level that is far off, where a step of one or two changes nothing
            List<int> moveOptions = new List<int>();
            foreach (int change in new[] { -3, -2, -1, 1, 2, 3 }) moveOptions.Add(original.moveLimit + change);
            foreach (float factor in new[] { 0.65f, 0.8f, 1.2f }) moveOptions.Add(Mathf.RoundToInt(original.moveLimit * factor));

            foreach (int moves in moveOptions)
            {
                if (moves < 5 || moves > 50 || moves == original.moveLimit) continue;

                LevelData level = Copy(original);
                level.moveLimit = moves;
                Add(variants, level, "Moves " + original.moveLimit + " → " + moves);
            }

            // Goals, all scaled together
            foreach (float factor in new[] { 0.75f, 1.25f, 1.5f })
            {
                LevelData level = Copy(original);
                ScaleGoals(level, factor);
                Add(variants, level, "Goals ×" + factor.ToString("0.##", CultureInfo.InvariantCulture) + " (" + DescribeGoals(level) + ")");
            }

            // Colours
            int colours = original.availableTileTypes != null ? original.availableTileTypes.Length : Palette.Length;
            foreach (int change in new[] { -1, 1 })
            {
                int count = colours + change;
                if (count < 3 || count > Palette.Length) continue;

                LevelData level = Copy(original);
                SetColours(level, count);
                if (level.goals.Length == 0) continue;
                Add(variants, level, "Colours " + colours + " → " + count);
            }

            // Obstacles: take away each kind there is
            foreach (TileType kind in ObstacleKinds(original))
            {
                LevelData level = Copy(original);
                RemoveObstacles(level, kind);
                if (level.goals.Length == 0) continue;
                Add(variants, level, "Remove all " + KindName(kind));
            }

            // New obstacles are added later, by AddPlacements, once bots have shown where the play happens
            return variants;
        }

        // Adds the obstacle placements proposed from a heat map; returns how many were new
        public static int AddPlacements(List<LevelVariant> variants, LevelData original, float[,] heat)
        {
            int before = variants.Count;
            foreach (KeyValuePair<string, LevelData> proposal in ObstaclePlacer.Propose(original, heat))
                Add(variants, proposal.Value, proposal.Key);
            return variants.Count - before;
        }

        // The best variants that beat the level as it is, best first
        public static List<LevelVariant> Best(List<LevelVariant> tried, int count)
        {
            float baseline = tried[0].Score;
            List<LevelVariant> better = new List<LevelVariant>();

            for (int i = 1; i < tried.Count; i++)
                if (tried[i].Score > baseline) better.Add(tried[i]);

            better.Sort((a, b) => b.Score.CompareTo(a.Score));
            if (better.Count > count) better.RemoveRange(count, better.Count - count);
            return better;
        }

        // ---------- Building variants ----------

        private static void Add(List<LevelVariant> variants, LevelData level, string description)
        {
            // A change that ended up changing nothing is not worth trying
            string json = JsonUtility.ToJson(level);
            foreach (LevelVariant existing in variants)
            {
                if (JsonUtility.ToJson(existing.level) == json)
                {
                    Discard(level);
                    return;
                }
            }

            variants.Add(new LevelVariant { description = description, level = level });
        }

        // Destroy is the runtime way and DestroyImmediate the edit-mode way; this works in both
        public static void Discard(LevelData level)
        {
            if (Application.isPlaying) Object.Destroy(level);
            else Object.DestroyImmediate(level);
        }

        public static LevelData Copy(LevelData original)
        {
            LevelData copy = ScriptableObject.CreateInstance<LevelData>();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(original), copy);
            copy.name = original.name;
            return copy;
        }

        private static void ScaleGoals(LevelData level, float factor)
        {
            List<LevelGoal> goals = new List<LevelGoal>();

            foreach (LevelGoal goal in level.goals)
            {
                int amount;
                if (IsColour(goal.type))
                {
                    // Colour goals move in fives, as in the designer
                    amount = Mathf.Clamp(Mathf.RoundToInt(goal.amount * factor / 5f) * 5, 5, 95);
                }
                else
                {
                    amount = Mathf.Clamp(Mathf.RoundToInt(goal.amount * factor), 1, Supply(level, goal.type));
                }

                goals.Add(new LevelGoal { type = goal.type, amount = amount });
            }

            level.goals = goals.ToArray();
        }

        private static void SetColours(LevelData level, int count)
        {
            level.availableTileTypes = new TileType[count];
            System.Array.Copy(Palette, level.availableTileTypes, count);

            // A goal on a colour that is no longer in play can never be met
            List<LevelGoal> goals = new List<LevelGoal>();
            foreach (LevelGoal goal in level.goals)
            {
                if (IsColour(goal.type) && System.Array.IndexOf(level.availableTileTypes, goal.type) < 0) continue;
                goals.Add(goal);
            }
            level.goals = goals.ToArray();
        }

        private static List<TileType> ObstacleKinds(LevelData level)
        {
            List<TileType> kinds = new List<TileType>();
            if (level.obstacles == null) return kinds;

            foreach (LevelObstacle obstacle in level.obstacles)
            {
                // All three crate strengths count as one kind
                TileType kind = TileTypes.IsCrate(obstacle.type) ? TileType.Crate : obstacle.type;
                if (!kinds.Contains(kind)) kinds.Add(kind);
            }
            return kinds;
        }

        private static void RemoveObstacles(LevelData level, TileType kind)
        {
            List<LevelObstacle> kept = new List<LevelObstacle>();
            foreach (LevelObstacle obstacle in level.obstacles)
            {
                TileType type = TileTypes.IsCrate(obstacle.type) ? TileType.Crate : obstacle.type;
                if (type != kind) kept.Add(obstacle);
            }
            level.obstacles = kept.ToArray();

            // Goals on what was removed shrink to what is left, or go
            List<LevelGoal> goals = new List<LevelGoal>();
            foreach (LevelGoal goal in level.goals)
            {
                if (IsColour(goal.type))
                {
                    goals.Add(goal);
                    continue;
                }

                int supply = Supply(level, goal.type);
                if (supply > 0) goals.Add(new LevelGoal { type = goal.type, amount = Mathf.Min(goal.amount, supply) });
            }
            level.goals = goals.ToArray();
        }

        // How many of a goal's obstacle the level starts with
        private static int Supply(LevelData level, TileType goalType)
        {
            int count = 0;
            if (level.obstacles == null) return 0;

            foreach (LevelObstacle obstacle in level.obstacles)
            {
                if (goalType == TileType.Crate ? TileTypes.IsCrate(obstacle.type) : obstacle.type == goalType) count++;
            }
            return count;
        }

        private static bool IsColour(TileType type)
        {
            return type >= TileType.Red && type <= TileType.Pink;
        }

        private static string DescribeGoals(LevelData level)
        {
            List<string> parts = new List<string>();
            foreach (LevelGoal goal in level.goals) parts.Add(goal.type + " " + goal.amount);
            return string.Join(", ", parts.ToArray());
        }

        private static string KindName(TileType kind)
        {
            switch (kind)
            {
                case TileType.Crate: return "crates";
                case TileType.Ice: return "ice";
                case TileType.Stone: return "stones";
                case TileType.Chain: return "chains";
                case TileType.Hole: return "holes";
                default: return kind.ToString().ToLowerInvariant();
            }
        }
    }

    // Plays every variant with the same crowd, one player at a time, so the designer's screen
    // can spread the work over frames. Using the same players and seeds for every variant means
    // the differences come from the change, not from luck.
    public class AdvisorRun
    {
        public List<LevelVariant> Variants { get; private set; }

        // First a few bot games for the heat map, then every variant with the whole crowd. Until the
        // heat map is done, the obstacle placements it leads to are counted as the most there can be.
        public int TotalSteps => HeatGames + (Variants.Count + (heatDone ? 0 : ObstaclePlacer.MaxProposals)) * population.Count;
        public int StepsDone { get; private set; }
        public bool IsDone => heatDone && playerSteps >= Variants.Count * population.Count;

        // The slot-by-slot heat map from the bot games, once they are done
        public float[,] Heat { get; private set; }

        private int HeatGames => ObstaclePlacer.HeatGames;

        private readonly List<PlayerProfile> population;
        private readonly PlayerModelSettings settings;
        private readonly int seed;
        private int heatGamesPlayed;
        private bool heatDone;
        private int playerSteps;

        public AdvisorRun(LevelData level, PlayerModelSettings modelSettings, int players, int runSeed = 1)
        {
            settings = modelSettings;
            seed = runSeed;
            population = PlayerPopulation.Generate(modelSettings, players, runSeed);
            Variants = LevelAdvisor.MakeVariants(level);
            Heat = new float[level.width, level.height];
        }

        public void Step()
        {
            if (IsDone) return;

            if (!heatDone)
            {
                ObstaclePlacer.PlayHeatGame(Variants[0].level, settings.strategy, seed + 500000 + heatGamesPlayed, Heat);
                heatGamesPlayed++;
                StepsDone++;

                if (heatGamesPlayed >= HeatGames)
                {
                    ObstaclePlacer.Average(Heat, HeatGames);
                    LevelAdvisor.AddPlacements(Variants, Variants[0].level, Heat);
                    heatDone = true;
                }
                return;
            }

            int variant = playerSteps / population.Count;
            int player = playerSteps % population.Count;

            LevelAnalyzer.SimulatePlayer(Variants[variant].level, population[player], settings, seed + player * 1000, Variants[variant].report);
            playerSteps++;
            StepsDone++;
        }

        public void RunToEnd()
        {
            while (!IsDone) Step();
        }

        // The level copies were made for this run; the ones not kept should go when it is over
        public void Release(ICollection<LevelVariant> keep)
        {
            foreach (LevelVariant variant in Variants)
            {
                if (keep == null || !keep.Contains(variant)) LevelAdvisor.Discard(variant.level);
            }
        }
    }
}

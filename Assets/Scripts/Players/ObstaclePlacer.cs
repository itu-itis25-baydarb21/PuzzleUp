using System.Collections.Generic;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;

namespace Match3Engine.Players
{
    // Proposes where to put new obstacles. An obstacle matters most where the play happens, so the
    // level is first played by bots to see which slots get cleared most (the heat map); obstacles
    // then go on the busiest free slots, in mirrored pairs so the board stays tidy. A placement that
    // would leave any slot unable to refill is never proposed.
    public static class ObstaclePlacer
    {
        // How many bot games the heat map is built from
        public const int HeatGames = 24;

        // The most placements Propose can return: one per kind
        public static int MaxProposals => kinds.Length;

        // The kinds proposed, and how many of each
        private static readonly TileType[] kinds = { TileType.Stone, TileType.Crate, TileType.Ice, TileType.Chain };
        private static readonly int[] counts = { 2, 4, 4, 2 };

        // For every slot, how many tiles were cleared there in an average game
        public static float[,] Heatmap(LevelData level, BotStrategy strategy, int games, int firstSeed)
        {
            float[,] heat = new float[level.width, level.height];

            for (int game = 0; game < games; game++) PlayHeatGame(level, strategy, firstSeed + game, heat);
            Average(heat, games);

            return heat;
        }

        // Plays one bot game and adds every cleared or hit slot to the heat map
        public static void PlayHeatGame(LevelData level, BotStrategy strategy, int seed, float[,] heat)
        {
            GameSimulation simulation = new GameSimulation(level, seed);
            IBot bot = BotFactory.Create(strategy, seed);

            while (simulation.Progress.State == LevelState.Playing)
            {
                List<Move> moves = simulation.GetValidMoves();
                if (moves.Count == 0) break;

                Move move = bot.ChooseMove(simulation, moves);
                TurnResult turn = simulation.PlayMove(move.a, move.b);

                foreach (CascadeStep step in turn.steps)
                {
                    foreach (PlacedTile tile in step.destroyed) Add(heat, tile.position, 1f);
                    foreach (PlacedTile tile in step.damaged) Add(heat, tile.position, 1f);
                }
            }
        }

        // Turns totals over a number of games into a per-game average
        public static void Average(float[,] heat, int games)
        {
            if (games <= 0) return;

            for (int x = 0; x < heat.GetLength(0); x++)
                for (int y = 0; y < heat.GetLength(1); y++)
                    heat[x, y] /= games;
        }

        private static void Add(float[,] heat, Vector2Int at, float amount)
        {
            if (at.x < 0 || at.y < 0 || at.x >= heat.GetLength(0) || at.y >= heat.GetLength(1)) return;
            heat[at.x, at.y] += amount;
        }

        // One proposal per obstacle kind: a copy of the level with the obstacles placed, and its description
        public static List<KeyValuePair<string, LevelData>> Propose(LevelData level, float[,] heat)
        {
            List<KeyValuePair<string, LevelData>> proposals = new List<KeyValuePair<string, LevelData>>();

            for (int i = 0; i < kinds.Length; i++)
            {
                List<Vector2Int> cells = BusiestFreeCells(level, heat, kinds[i], counts[i]);
                if (cells.Count < counts[i]) continue;

                LevelData placed = LevelAdvisor.Copy(level);
                Place(placed, kinds[i], cells);
                proposals.Add(new KeyValuePair<string, LevelData>(Describe(level, kinds[i], cells), placed));
            }

            return proposals;
        }

        // The busiest free slots, taken in mirrored pairs (x and width-1-x on the same row), skipping
        // any pair that would leave part of the board unable to refill
        public static List<Vector2Int> BusiestFreeCells(LevelData level, float[,] heat, TileType kind, int count)
        {
            HashSet<Vector2Int> taken = new HashSet<Vector2Int>();
            if (level.obstacles != null)
                foreach (LevelObstacle obstacle in level.obstacles) taken.Add(obstacle.position);

            // Every slot on the left half (and the middle column of an odd board), scored by its pair
            List<Vector2Int> anchors = new List<Vector2Int>();
            for (int x = 0; x < (level.width + 1) / 2; x++)
                for (int y = 0; y < level.height; y++)
                    anchors.Add(new Vector2Int(x, y));

            anchors.Sort((a, b) => PairHeat(heat, b, level.width).CompareTo(PairHeat(heat, a, level.width)));

            List<Vector2Int> chosen = new List<Vector2Int>();
            foreach (Vector2Int anchor in anchors)
            {
                if (chosen.Count >= count) break;

                Vector2Int mirror = new Vector2Int(level.width - 1 - anchor.x, anchor.y);
                List<Vector2Int> pair = new List<Vector2Int> { anchor };
                if (mirror != anchor) pair.Add(mirror);

                if (chosen.Count + pair.Count > count) continue;

                bool free = true;
                foreach (Vector2Int cell in pair) free &= !taken.Contains(cell);
                if (!free) continue;

                List<Vector2Int> trial = new List<Vector2Int>(chosen);
                trial.AddRange(pair);
                if (Seals(level, kind, trial)) continue;

                chosen.AddRange(pair);
            }

            return chosen;
        }

        private static float PairHeat(float[,] heat, Vector2Int anchor, int width)
        {
            int mirrorX = width - 1 - anchor.x;
            return mirrorX == anchor.x ? heat[anchor.x, anchor.y] : (heat[anchor.x, anchor.y] + heat[mirrorX, anchor.y]) / 2f;
        }

        // True if, with these obstacles added, some slot could never be refilled: the board is emptied
        // and refilled with the game's own refill rules, and any slot left empty is sealed off.
        // Only stones and chains hold tiles up; crates fall and ice is under the tiles, so those never seal.
        public static bool Seals(LevelData level, TileType kind, List<Vector2Int> added)
        {
            if (kind != TileType.Stone && kind != TileType.Chain) return false;

            BoardModel board = new BoardModel(level.width, level.height);

            List<LevelObstacle> all = new List<LevelObstacle>(level.obstacles ?? new LevelObstacle[0]);
            foreach (Vector2Int cell in added) all.Add(new LevelObstacle { type = kind, position = cell });

            foreach (LevelObstacle obstacle in all)
            {
                Vector2Int at = obstacle.position;
                if (at.x < 0 || at.y < 0 || at.x >= level.width || at.y >= level.height) continue;

                // A chain holds whatever tile is under it; any colour stands in for it here
                if (obstacle.type == TileType.Chain)
                {
                    board.SetTile(at.x, at.y, TileType.Red);
                    board.SetChain(at.x, at.y, true);
                }
                else if (TileTypes.IsObstacle(obstacle.type))
                {
                    board.SetTile(at.x, at.y, obstacle.type);
                }
            }

            TileType[] colours = level.availableTileTypes != null && level.availableTileTypes.Length > 0
                ? level.availableTileTypes
                : new[] { TileType.Red, TileType.Blue, TileType.Green };
            SpawnSystem spawner = new SpawnSystem(board, colours, new System.Random(1));
            new GravitySystem(board).Refill(spawner);

            for (int x = 0; x < level.width; x++)
                for (int y = 0; y < level.height; y++)
                    if (board.GetTile(x, y) == TileType.None) return true;

            return false;
        }

        private static void Place(LevelData level, TileType kind, List<Vector2Int> cells)
        {
            List<LevelObstacle> obstacles = new List<LevelObstacle>(level.obstacles ?? new LevelObstacle[0]);
            foreach (Vector2Int cell in cells) obstacles.Add(new LevelObstacle { type = kind, position = cell });
            level.obstacles = obstacles.ToArray();
        }

        private static string Describe(LevelData level, TileType kind, List<Vector2Int> cells)
        {
            string name;
            switch (kind)
            {
                case TileType.Stone: name = "stones"; break;
                case TileType.Crate: name = "crates"; break;
                case TileType.Ice: name = "ice"; break;
                case TileType.Chain: name = "chains"; break;
                default: name = kind.ToString().ToLowerInvariant(); break;
            }

            return "Add " + cells.Count + " " + name + " where play is busiest (" + DescribeCells(level, cells) + ")";
        }

        // "row 2: columns 3, 6; row 5: columns 1, 8", counting from the top left from 1, as a person reads the grid
        public static string DescribeCells(LevelData level, List<Vector2Int> cells)
        {
            SortedDictionary<int, List<int>> rows = new SortedDictionary<int, List<int>>();
            foreach (Vector2Int cell in cells)
            {
                int row = level.height - cell.y;
                if (!rows.ContainsKey(row)) rows[row] = new List<int>();
                rows[row].Add(cell.x + 1);
            }

            List<string> parts = new List<string>();
            foreach (KeyValuePair<int, List<int>> row in rows)
            {
                row.Value.Sort();
                parts.Add("row " + row.Key + ": column" + (row.Value.Count > 1 ? "s " : " ") + string.Join(", ", row.Value.ConvertAll(c => c.ToString()).ToArray()));
            }

            return string.Join("; ", parts.ToArray());
        }
    }
}

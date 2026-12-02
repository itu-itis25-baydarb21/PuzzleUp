using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Commands;
using Match3Engine.Core;
using Match3Engine.Systems;

namespace Match3Engine.Simulation
{
    // One attempt at a level, with no visuals at all. A whole move resolves instantly here,
    // so bots can play thousands of games, and the same seed always plays out the same way.
    public class GameSimulation
    {
        public BoardModel Board { get; private set; }
        public LevelProgress Progress { get; private set; }

        private CommandSystem commandSystem;
        private MatchSystem matchSystem;
        private GravitySystem gravitySystem;
        private SpawnSystem spawnSystem;
        private PowerUpSystem powerUpSystem;
        private MoveFinder moveFinder;
        private System.Random random;
        private LevelData level;

        // Scratch space for PreviewMove, one counter per tile type
        private int[] destroyedPerType = new int[System.Enum.GetValues(typeof(TileType)).Length];

        // The power-ups that fired in the last FindDestruction
        private List<PlacedTile> lastActivated = new List<PlacedTile>();

        private const int maxShuffleAttempts = 50;
        private static readonly Vector2Int noSwap = new Vector2Int(-1, -1);

        public GameSimulation(LevelData levelData, int seed)
        {
            Board = new BoardModel(levelData.width, levelData.height);
            Progress = new LevelProgress(levelData.moveLimit, levelData.goals);

            BuildSystems(levelData, seed);
            PlaceObstacles(levelData);
            FillStartingBoard();
        }

        private void PlaceObstacles(LevelData levelData)
        {
            if (levelData.obstacles == null) return;

            foreach (LevelObstacle obstacle in levelData.obstacles)
            {
                // Ice goes on the layer under the tiles; the slot still gets a random tile
                if (obstacle.type == TileType.Ice)
                {
                    Board.SetIce(obstacle.position.x, obstacle.position.y, true);
                    continue;
                }

                // A chain goes on the layer over the tiles; it locks whatever tile is dealt there
                if (obstacle.type == TileType.Chain)
                {
                    Board.SetChain(obstacle.position.x, obstacle.position.y, true);
                    continue;
                }

                // Anything else in this list is ignored; slots off the board are ignored by SetTile
                if (!TileTypes.IsObstacle(obstacle.type)) continue;

                Board.SetTile(obstacle.position.x, obstacle.position.y, obstacle.type);
            }
        }

        // Used by Clone: takes over a board and progress that already exist
        private GameSimulation(LevelData levelData, int seed, BoardModel board, LevelProgress progress)
        {
            Board = board;
            Progress = progress;

            BuildSystems(levelData, seed);
        }

        private void BuildSystems(LevelData levelData, int seed)
        {
            level = levelData;
            random = new System.Random(Seeds.Mix(seed, 10));

            commandSystem = new CommandSystem();
            matchSystem = new MatchSystem(Board);
            gravitySystem = new GravitySystem(Board);
            spawnSystem = new SpawnSystem(Board, level.availableTileTypes, random);
            powerUpSystem = new PowerUpSystem(Board);
            moveFinder = new MoveFinder(Board, matchSystem, powerUpSystem);
        }

        // An independent copy of this game in its current state. The copy gets its own seed, so the
        // tiles it spawns are a guess at the future, not a peek at what this game will really deal.
        public GameSimulation Clone(int seed)
        {
            BoardModel boardCopy = new BoardModel(Board.Width, Board.Height);

            for (int x = 0; x < Board.Width; x++)
            {
                for (int y = 0; y < Board.Height; y++)
                {
                    boardCopy.SetTile(x, y, Board.GetTile(x, y));
                    boardCopy.SetIce(x, y, Board.HasIce(x, y));
                    boardCopy.SetChain(x, y, Board.HasChain(x, y));
                }
            }

            return new GameSimulation(level, seed, boardCopy, Progress.Clone());
        }

        // What a swap would destroy straight away, without playing it. Cascades and new tiles
        // are not included, because a player cannot see those coming either.
        public MovePreview PreviewMove(Vector2Int posA, Vector2Int posB)
        {
            MovePreview preview = new MovePreview();

            if (!IsValidMove(posA, posB)) return preview;

            TileType typeA = Board.GetTile(posA.x, posA.y);
            TileType typeB = Board.GetTile(posB.x, posB.y);

            // Trying the swap on my data grid, looking, then putting it back
            Board.SetTile(posA.x, posA.y, typeB);
            Board.SetTile(posB.x, posB.y, typeA);

            MatchResult toDestroy = FindDestruction(posA, posB);

            foreach (Vector2Int pos in toDestroy.matchedTiles)
            {
                TileType type = Board.GetTile(pos.x, pos.y);

                // A strong crate only gets weaker, and a chained tile only loses its chain,
                // so neither does anything for a goal yet
                if (type == TileType.Crate2 || type == TileType.Crate3 || Board.HasChain(pos.x, pos.y)) continue;

                destroyedPerType[(int)type]++;
                if (Board.HasIce(pos.x, pos.y)) destroyedPerType[(int)TileType.Ice]++;
            }

            for (int type = 0; type < destroyedPerType.Length; type++)
            {
                // Only tiles a goal still needs count as goal progress
                preview.goalTilesDestroyed += Mathf.Min(destroyedPerType[type], Progress.GetRemaining((TileType)type));
                destroyedPerType[type] = 0;
            }

            preview.valid = true;
            preview.tilesDestroyed = toDestroy.matchedTiles.Count;
            preview.powerUpsCreated = toDestroy.specialsToCreate.Count;

            Board.SetTile(posA.x, posA.y, typeA);
            Board.SetTile(posB.x, posB.y, typeB);

            return preview;
        }

        // What gets destroyed first once the two tiles have been swapped on the board
        // Also fills lastActivated with the power-ups that fire
        private MatchResult FindDestruction(Vector2Int posA, Vector2Int posB)
        {
            lastActivated.Clear();

            TileType typeAtA = Board.GetTile(posA.x, posA.y);
            TileType typeAtB = Board.GetTile(posB.x, posB.y);

            bool isPowerUpA = powerUpSystem.IsPowerUp(typeAtA);
            bool isPowerUpB = powerUpSystem.IsPowerUp(typeAtB);

            // A tap: the power-up fires on its own. A colour ball with nothing swapped into it
            // takes the colour there is most of.
            if (posA == posB && isPowerUpA)
            {
                MatchResult tapped = new MatchResult();
                TileType target = typeAtA == TileType.ColorBomb ? MostCommonColour() : TileType.None;
                tapped.matchedTiles.UnionWith(powerUpSystem.GetExplosionArea(posA, typeAtA, target));
                lastActivated.Add(new PlacedTile(posA, typeAtA));
                return tapped;
            }

            if (isPowerUpA || isPowerUpB)
            {
                MatchResult explosion = new MatchResult();

                if (isPowerUpA)
                {
                    explosion.matchedTiles.UnionWith(powerUpSystem.GetExplosionArea(posA, typeAtA, typeAtB));
                    lastActivated.Add(new PlacedTile(posA, typeAtA));
                }
                if (isPowerUpB)
                {
                    explosion.matchedTiles.UnionWith(powerUpSystem.GetExplosionArea(posB, typeAtB, typeAtA));
                    lastActivated.Add(new PlacedTile(posB, typeAtB));
                }

                return explosion;
            }

            // Passing the swap coordinates so specials spawn where the player touched
            return matchSystem.FindMatches(posA, posB);
        }

        public bool IsValidMove(Vector2Int a, Vector2Int b)
        {
            return Progress.State == LevelState.Playing && moveFinder.IsValidMove(a, b);
        }

        // The base colour with the most tiles on the board; the lowest one wins a tie
        public TileType MostCommonColour()
        {
            System.Array.Clear(destroyedPerType, 0, destroyedPerType.Length);

            for (int x = 0; x < Board.Width; x++)
                for (int y = 0; y < Board.Height; y++)
                    destroyedPerType[(int)Board.GetTile(x, y)]++;

            TileType best = TileType.None;
            int bestCount = 0;
            for (TileType colour = TileType.Red; colour <= TileType.Pink; colour++)
            {
                if (destroyedPerType[(int)colour] > bestCount)
                {
                    best = colour;
                    bestCount = destroyedPerType[(int)colour];
                }
            }

            System.Array.Clear(destroyedPerType, 0, destroyedPerType.Length);
            return best;
        }

        public List<Move> GetValidMoves()
        {
            if (Progress.State != LevelState.Playing) return new List<Move>();
            return moveFinder.FindValidMoves();
        }

        // Plays one swap all the way through: every cascade, the shuffle if needed, win or lose
        public TurnResult PlayMove(Vector2Int posA, Vector2Int posB)
        {
            TurnResult turn = new TurnResult();

            if (!IsValidMove(posA, posB)) return turn;

            turn.valid = true;
            Progress.UseMove();

            Run(new SwapCommand(Board, posA, posB));

            MatchResult toDestroy = FindDestruction(posA, posB);
            List<PlacedTile> fired = new List<PlacedTile>(lastActivated);

            // Keep resolving until a full pass finds nothing left to match
            while (toDestroy.matchedTiles.Count > 0)
            {
                turn.steps.Add(ResolveStep(toDestroy));
                toDestroy = matchSystem.FindMatches(noSwap, noSwap);
            }

            // The view shows the power-ups' own effects at the start of the first step
            if (turn.steps.Count > 0) turn.steps[0].activated.AddRange(fired);

            Progress.Evaluate();

            if (Progress.State == LevelState.Playing && !moveFinder.HasValidMove())
            {
                Shuffle();
                turn.shuffled = true;
            }

            return turn;
        }

        // Gives the player more moves, bringing a lost game back to life.
        // Returns false if the game is already won.
        public bool AddMoves(int count)
        {
            if (!Progress.AddMoves(count)) return false;

            // A game that ended was never checked for a dead board, so I check now
            if (!moveFinder.HasValidMove()) Shuffle();

            return true;
        }

        private CascadeStep ResolveStep(MatchResult result)
        {
            CascadeStep step = new CascadeStep();

            // Recording what is about to be destroyed, before the types are wiped
            List<Vector2Int> hitCrates = new List<Vector2Int>();
            List<Vector2Int> hitChains = new List<Vector2Int>();
            foreach (Vector2Int pos in result.matchedTiles)
            {
                TileType type = Board.GetTile(pos.x, pos.y);

                // A chained tile survives: the hit only breaks its chain
                if (Board.HasChain(pos.x, pos.y))
                {
                    hitChains.Add(pos);
                    continue;
                }

                // A strong crate survives the hit as a weaker crate
                if (type == TileType.Crate2 || type == TileType.Crate3)
                {
                    hitCrates.Add(pos);
                    continue;
                }

                step.destroyed.Add(new PlacedTile(pos, type));
                Progress.Collect(type);

                // Clearing a tile also cracks the ice under it
                if (Board.HasIce(pos.x, pos.y))
                {
                    Board.SetIce(pos.x, pos.y, false);
                    step.iceBroken.Add(pos);
                    Progress.Collect(TileType.Ice);
                }
            }

            foreach (Vector2Int pos in hitCrates) result.matchedTiles.Remove(pos);
            foreach (Vector2Int pos in hitChains) result.matchedTiles.Remove(pos);

            foreach (var special in result.specialsToCreate)
            {
                step.specials.Add(new PlacedTile(special.Key, special.Value));
            }

            Run(new DestroyCommand(Board, result));

            foreach (Vector2Int pos in hitCrates)
            {
                TileType weaker = TileTypes.Weakened(Board.GetTile(pos.x, pos.y));
                Board.SetTile(pos.x, pos.y, weaker);
                step.damaged.Add(new PlacedTile(pos, weaker));
            }

            foreach (Vector2Int pos in hitChains)
            {
                Board.SetChain(pos.x, pos.y, false);
                step.chainsBroken.Add(pos);
            }

            Run(new RefillCommand(gravitySystem, spawnSystem));
            step.refill.AddRange(gravitySystem.LastRefill);

            return step;
        }

        private void Run(ICommand command)
        {
            commandSystem.EnqueueCommand(command);
            commandSystem.ProcessNextCommand();
        }

        // A fresh board with no matches on it and at least one move to make
        private void FillStartingBoard()
        {
            for (int attempt = 0; attempt < maxShuffleAttempts; attempt++)
            {
                spawnSystem.FillWithoutMatches();
                if (moveFinder.HasValidMove()) return;
            }
        }

        // Mixes the tiles already on the board until there is a move again
        private void Shuffle()
        {
            // Crates and holes stay where they are; everything else trades places
            List<Vector2Int> slots = new List<Vector2Int>();
            List<TileType> tiles = new List<TileType>();

            for (int x = 0; x < Board.Width; x++)
            {
                for (int y = 0; y < Board.Height; y++)
                {
                    TileType type = Board.GetTile(x, y);

                    // Obstacles, chained tiles and sealed-off gaps all stay where they are
                    if (TileTypes.IsObstacle(type) || type == TileType.None || Board.HasChain(x, y)) continue;

                    slots.Add(new Vector2Int(x, y));
                    tiles.Add(type);
                }
            }

            for (int attempt = 0; attempt < maxShuffleAttempts; attempt++)
            {
                for (int i = tiles.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    TileType swapped = tiles[i];
                    tiles[i] = tiles[j];
                    tiles[j] = swapped;
                }

                for (int i = 0; i < slots.Count; i++)
                    Board.SetTile(slots[i].x, slots[i].y, tiles[i]);

                bool hasMatches = matchSystem.FindMatches(noSwap, noSwap).matchedTiles.Count > 0;
                if (!hasMatches && moveFinder.HasValidMove()) return;
            }

            // These tiles cannot be arranged into a playable board, so I deal a new one
            FillStartingBoard();
        }
    }
}

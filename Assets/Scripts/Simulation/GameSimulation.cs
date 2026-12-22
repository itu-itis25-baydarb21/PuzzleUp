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
        // Goes up whenever the same moves would play out differently, so that what real people did under
        // one set of rules is never compared with bots playing under another. 1: power-ups did not combine
        // or set each other off. 2: they do. 3: four in a square match, and make a propeller.
        public const int RulesVersion = 3;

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
            powerUpSystem = new PowerUpSystem(Board, type => Progress.GetRemaining(type));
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

                // A strong crate that only gets weaker, and a chained tile that only loses its chain,
                // do nothing for a goal yet
                if (Board.HasChain(pos.x, pos.y)) continue;
                if (TileTypes.IsCrate(type))
                {
                    if (AfterHits(type, toDestroy.HitsOn(pos)) != TileType.None) continue;
                    type = TileType.Crate;
                }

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
        private MatchResult FindDestruction(Vector2Int posA, Vector2Int posB)
        {
            if (powerUpSystem.IsPowerUp(Board.GetTile(posA.x, posA.y)) || powerUpSystem.IsPowerUp(Board.GetTile(posB.x, posB.y)))
                return powerUpSystem.Explode(posA, posB);

            // Passing the swap coordinates so specials spawn where the player touched
            return matchSystem.FindMatches(posA, posB);
        }

        // What is left of a crate after every blast that reached it: None when it is gone
        private static TileType AfterHits(TileType crate, int hits)
        {
            for (int i = 0; i < hits; i++) crate = TileTypes.Weakened(crate);
            return crate;
        }

        public bool IsValidMove(Vector2Int a, Vector2Int b)
        {
            return Progress.State == LevelState.Playing && moveFinder.IsValidMove(a, b);
        }

        // Which tiles to point at to show someone a move: the one to drag, and those it would match with.
        // For a power-up, just the two slots of the move.
        public MoveHint HintFor(Move move)
        {
            MoveHint hint = new MoveHint { from = move.a, to = move.b };

            TileType typeA = Board.GetTile(move.a.x, move.a.y);
            TileType typeB = Board.GetTile(move.b.x, move.b.y);
            if (powerUpSystem.IsPowerUp(typeA) || powerUpSystem.IsPowerUp(typeB))
            {
                hint.tiles.Add(move.a);
                if (move.b != move.a) hint.tiles.Add(move.b);
                return hint;
            }

            Board.SetTile(move.a.x, move.a.y, typeB);
            Board.SetTile(move.b.x, move.b.y, typeA);
            HashSet<Vector2Int> matched = matchSystem.FindMatches(move.a, move.b).matchedTiles;
            Board.SetTile(move.a.x, move.a.y, typeA);
            Board.SetTile(move.b.x, move.b.y, typeB);

            // The tile that lands in the match is the one to drag
            if (!matched.Contains(move.b))
            {
                hint.from = move.b;
                hint.to = move.a;
            }

            foreach (Vector2Int slot in matched)
            {
                // Crates and stones beside the match are not part of it
                if (TileTypes.IsObstacle(Board.GetTile(slot.x, slot.y))) continue;
                hint.tiles.Add(slot == move.a ? move.b : slot == move.b ? move.a : slot);
            }

            return hint;
        }

        // The colour a tapped colour ball takes
        public TileType MostCommonColour()
        {
            return powerUpSystem.MostCommonColour(null);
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

            // Keep resolving until a full pass finds nothing left to match
            while (toDestroy.matchedTiles.Count > 0)
            {
                turn.steps.Add(ResolveStep(toDestroy));
                toDestroy = matchSystem.FindMatches(noSwap, noSwap);
            }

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
            step.activated.AddRange(result.blasts);

            // Recording what is about to be destroyed, before the types are wiped
            List<PlacedTile> hitCrates = new List<PlacedTile>();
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

                if (TileTypes.IsCrate(type))
                {
                    // A strong crate survives as a weaker one, unless enough blasts reached it at once
                    TileType left = AfterHits(type, result.HitsOn(pos));
                    if (left != TileType.None)
                    {
                        hitCrates.Add(new PlacedTile(pos, left));
                        continue;
                    }
                    type = TileType.Crate;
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

            foreach (PlacedTile crate in hitCrates) result.matchedTiles.Remove(crate.position);
            foreach (Vector2Int pos in hitChains) result.matchedTiles.Remove(pos);

            foreach (var special in result.specialsToCreate)
            {
                step.specials.Add(new PlacedTile(special.Key, special.Value));
            }

            Run(new DestroyCommand(Board, result));

            foreach (PlacedTile crate in hitCrates)
            {
                Board.SetTile(crate.position.x, crate.position.y, crate.type);
                step.damaged.Add(crate);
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

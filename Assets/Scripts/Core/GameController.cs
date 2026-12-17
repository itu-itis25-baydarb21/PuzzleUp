using Match3Engine.Simulation;
using Match3Engine.View;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;

namespace Match3Engine.Core
{
    [System.Serializable]
    public struct TileSpriteMapping
    {
        public TileType type;
        public Sprite sprite;
    }

    // Plays one level on screen. The simulation decides everything instantly;
    // my job here is to replay what it reports, one animated step at a time.
    public class GameController : MonoBehaviour
    {
        private GameSimulation simulation;

        // True from the moment a swap starts until the board has fully settled
        private bool isBusy;

        // Moves and goals as currently shown on screen. The simulation is always a full
        // turn ahead of the animation, so I keep my own copy and advance it step by step.
        public LevelProgress Progress { get; private set; }

        // The game itself. A bot reads this to choose its move.
        public GameSimulation Simulation => simulation;

        // True while a move is being animated. Swaps sent now are ignored.
        public bool IsBusy => isBusy;

        // The seed the current attempt was dealt from
        public int CurrentSeed { get; private set; }

        // Counts every attempt started, so anyone watching can tell a new one has begun
        public int AttemptsStarted { get; private set; }

        [Header("Level")]
        public LevelData level;

        [Tooltip("The same seed always deals the same tiles. 0 picks a new seed every time.")]
        public int seed;

        [Header("View References")]
        public BoardView boardView;
        public LevelHud levelHud;

        [Tooltip("Particles, power-up effects and shake. Optional: the game plays without it.")]
        public BoardEffects effects;

        [Tooltip("Sounds. If empty, one is added to this object, with every clip synthesised.")]
        public GameAudio sounds;
        public TileSpriteMapping[] tileSprites;

        private void Awake()
        {
            if (sounds == null) sounds = gameObject.AddComponent<GameAudio>();
        }

        private void Start()
        {
            if (level == null)
            {
                Debug.LogError("GameController has no level assigned.", this);
                return;
            }

            levelHud.Bind(GetSpriteForType);
            StartLevel(level);
        }

        // Puts a level on screen, replacing whatever was being played. The board is rebuilt,
        // so the new level may be a different size.
        public void StartLevel(LevelData newLevel)
        {
            // Anything still animating belongs to the old level
            StopAllCoroutines();
            isBusy = false;

            level = newLevel;
            BeginAttempt();

            boardView.InitializeBoard(simulation.Board);
            if (effects != null) effects.ResetCamera();
            boardView.CenterAndScaleCamera(level.width, level.height);

            ShowSimulationState();
        }

        // A fresh game of the same level
        private void BeginAttempt()
        {
            CurrentSeed = seed != 0 ? seed : System.Environment.TickCount;
            AttemptsStarted++;
            simulation = new GameSimulation(level, CurrentSeed);
        }

        // Starts the level over. With seed 0 this deals a new board; with a fixed seed, the same one.
        public void RestartLevel()
        {
            if (simulation == null || isBusy) return;

            BeginAttempt();
            boardView.SetBoard(simulation.Board);
            ShowSimulationState();
        }

        // Jumps the screen straight to where the simulation is now, with no animation.
        // Used at the start, and after a game was finished off-screen.
        public void ShowSimulationState()
        {
            if (simulation == null || isBusy) return;

            Progress = simulation.Progress.Clone();
            boardView.SyncVisualsWithData(GetSpriteForType);
            levelHud.Refresh(Progress);
        }

        // Extra moves after running out, as bought after a near miss. Returns false if refused.
        public bool AddMoves(int count)
        {
            if (simulation == null || isBusy) return false;
            if (!simulation.AddMoves(count)) return false;

            // The board may have been shuffled, so the screen is redrawn from the simulation
            ShowSimulationState();
            return true;
        }

        // Helper method to find the right image for my tile types
        public Sprite GetSpriteForType(TileType type)
        {
            foreach (var mapping in tileSprites)
            {
                if (mapping.type == type) return mapping.sprite;
            }
            return null;
        }


        public void ProcessPlayerSwap(Vector2Int posA, Vector2Int posB)
        {
            // No more moves once the level has been won or lost
            if (Progress == null || Progress.State != LevelState.Playing) return;

            // Ignoring swipes while the board is still animating, or ones that leave the board
            if (isBusy) return;
            if (!simulation.Board.IsValidPosition(posA.x, posA.y) || !simulation.Board.IsValidPosition(posB.x, posB.y)) return;

            // A tap only means something on a power-up; anywhere else it is ignored without any animation
            if (posA == posB && !simulation.IsValidMove(posA, posB)) return;

            // Starting my timeline routine so animations have time to play
            StartCoroutine(PlayTurnRoutine(posA, posB));
        }

        private IEnumerator PlayTurnRoutine(Vector2Int posA, Vector2Int posB)
        {
            isBusy = true;

            // The simulation resolves the whole move right now. Everything after this is animation.
            TurnResult turn = simulation.PlayMove(posA, posB);

            // A tap fires on the spot; only a real swap has tiles to slide
            bool tap = posA == posB;
            if (!tap)
            {
                sounds.Swap();
                boardView.SwapVisuals(posA, posB);
                yield return new WaitForSeconds(0.25f);
            }

            if (!turn.valid)
            {
                // The swap did nothing, so the tiles slide back and no move is spent
                boardView.SwapVisuals(posA, posB);
                yield return new WaitForSeconds(0.25f);

                isBusy = false;
                yield break;
            }

            Progress.UseMove();
            levelHud.Refresh(Progress);

            for (int i = 0; i < turn.steps.Count; i++)
            {
                yield return PlayStepRoutine(turn.steps[i], i);
            }

            if (turn.shuffled)
            {
                // No moves were left, so the simulation mixed the board
                boardView.SyncVisualsWithData(GetSpriteForType);
                yield return new WaitForSeconds(0.3f);
            }

            // The board has settled, so now I can show if the level is won or lost
            Progress.Evaluate();
            levelHud.Refresh(Progress);

            if (Progress.State == LevelState.Won)
            {
                sounds.Win();
                if (effects != null) effects.Celebrate(new Vector2((simulation.Board.Width - 1) / 2f, (simulation.Board.Height - 1) / 2f));
            }
            else if (Progress.State == LevelState.Lost)
            {
                sounds.Lose();
            }

            isBusy = false;
        }

        // Shows one cascade: tiles disappear, then the survivors and the new tiles fall together
        // cascade counts the steps of one move from 0, so each chain reaction can sound a little higher
        private IEnumerator PlayStepRoutine(CascadeStep step, int cascade)
        {
            foreach (PlacedTile powerUp in step.activated) sounds.PowerUp(powerUp.type);

            // Power-ups go off first, each with its own effect, a beat before the tiles pop
            if (step.activated.Count > 0 && effects != null)
            {
                List<Vector2> targets = new List<Vector2>();
                foreach (PlacedTile tile in step.destroyed) targets.Add(tile.position);

                foreach (PlacedTile powerUp in step.activated)
                    effects.PowerUp(powerUp.position, powerUp.type, simulation.Board.Width, simulation.Board.Height, targets);

                yield return new WaitForSeconds(0.12f);
            }

            foreach (PlacedTile tile in step.destroyed)
            {
                Progress.Collect(tile.type);
            }
            foreach (Vector2Int slot in step.iceBroken)
            {
                Progress.Collect(TileType.Ice);
            }
            levelHud.Refresh(Progress);

            if (step.destroyed.Count > 0) sounds.Match(cascade);
            if (step.damaged.Count > 0 || step.chainsBroken.Count > 0) sounds.CrateHit();

            boardView.ClearTiles(step.destroyed);
            boardView.ShowNewPowerUps(step.specials, GetSpriteForType);
            boardView.HitCrates(step.damaged, GetSpriteForType);
            boardView.ClearIce(step.iceBroken);
            boardView.ClearChains(step.chainsBroken);

            if (effects != null)
            {
                foreach (PlacedTile tile in step.destroyed) effects.Burst(tile.position, tile.type);
                foreach (PlacedTile crate in step.damaged) effects.Burst(crate.position, TileType.Crate);
                foreach (Vector2Int slot in step.iceBroken) effects.Burst(slot, TileType.Ice);
                foreach (Vector2Int slot in step.chainsBroken) effects.Burst(slot, TileType.Chain);
            }
            yield return new WaitForSeconds(0.2f);

            boardView.PlayRefill(step.refill, GetSpriteForType);

            // Waiting for every tile to land before I show the next cascade
            yield return new WaitUntil(() => !boardView.IsDropping);
            yield return new WaitForSeconds(0.1f);
        }
    }
}

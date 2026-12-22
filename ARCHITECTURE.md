# Puzzle Up! — Architecture

A match-3 studio game built in Unity: the player runs a studio, designs levels, publishes them into a game, and lives off what simulated players spend on it. The code lives in a single namespace root, `Match3Engine`, and is organised around one idea: **the game is plain data that resolves instantly, and the view only replays what happened**.

| | |
|---|---|
| Unity version | 6000.3.10f1 (Unity 6) |
| Render pipeline | Built-in, 2D feature set |
| Input | A bot plays the board. UI buttons use the new Input System (`com.unity.inputsystem` 1.18.0) through `InputSystemUIInputModule` |
| Assemblies | `Match3Engine` (all game code, `Assets/Scripts`), `Match3Engine.Editor` (`Assets/Editor`) and `Match3Engine.Tests.EditMode` (`Assets/Tests/EditMode`) |
| Tests | 148 edit-mode tests that run whole games with no scene |
| Scene | `Assets/Scenes/SampleScene.unity` (the only scene in the build) |

## 1. Project layout

```
Assets/
├── Scenes/SampleScene.unity      Single gameplay scene
├── Prefabs/TilePrefab.prefab     One tile: SpriteRenderer + TileView
├── Sprites/                      Tile and power-up sheets, propeller/crate/ice placeholders, and UI/ (backdrop, cell, badge, tick; generated)
├── Scripts/
│   ├── Match3Engine.asmdef       Assembly for all game code
│   ├── Core/                     Data model + on-screen controller
│   │   ├── TileType.cs           Enum of colours, power-ups and obstacles
│   │   ├── BoardModel.cs         The grid (pure C#)
│   │   ├── LevelData.cs          ScriptableObject: board size, colours, obstacles, move limit, goals
│   │   ├── LevelProgress.cs      Moves left, goal progress, won/lost (pure C#)
│   │   ├── Seeds.cs              Scrambles seeds before they create a random generator
│   │   └── GameController.cs     MonoBehaviour that animates one level on screen
│   ├── Commands/                 Board mutations as ICommand objects
│   │   ├── ICommand.cs
│   │   ├── SwapCommand.cs
│   │   ├── DestroyCommand.cs
│   │   └── RefillCommand.cs
│   ├── Systems/                  Game rules (pure C#, except InputSystem)
│   │   ├── CommandSystem.cs      FIFO command queue
│   │   ├── MatchSystem.cs        Match detection + power-up creation rules
│   │   ├── GravitySystem.cs      Refill: straight falls, new tiles from the top, diagonal slides
│   │   ├── SpawnSystem.cs        Seeded new tiles and the match-free starting fill
│   │   ├── MoveFinder.cs         Which swaps are valid
│   │   ├── PowerUpSystem.cs      Explosions: areas, combinations, chain reactions
│   │   └── InputSystem.cs        MonoBehaviour: swipe → swap request (disabled in the scene)
│   ├── Simulation/               A whole game with no visuals (pure C#)
│   │   ├── GameSimulation.cs     Resolves a full move instantly; owns board, progress, systems
│   │   ├── MoveHint.cs           A move as it is shown to a player: what to drag, and what it matches with
│   │   ├── TurnResult.cs         What a move did, as steps the view can replay
│   │   └── MovePreview.cs        What a swap would destroy straight away
│   ├── Players/                  Simulated players: who they are, when they pay, when they quit (pure C#)
│   │   ├── PlayerModelSettings.cs  ScriptableObject with every tunable number; PlayerProfile, SpenderType
│   │   ├── LevelAnalyzer.cs      Runs a population through a level; LevelReport, PlayerPopulation
│   │   ├── CohortSimulation.cs   A group of new players going through a whole game; CohortReport
│   │   ├── LevelVerdict.cs       One-line rating of a report
│   │   ├── LevelAdvisor.cs       Suggestions: variants of a level, AdvisorRun, scoring
│   │   ├── ObstaclePlacer.cs     Heat map from bot games; where new obstacles should go; the no-sealing check
│   │   ├── ModelCalibrator.cs    Fits skill, buying and patience to real players
│   │   └── Stats.cs              95% confidence intervals: Wilson for rates, normal for means
│   ├── Studio/                   The company layer
│   │   ├── StudioSettings.cs     ScriptableObject with the studio's rules and prices
│   │   ├── StudioState.cs        Money, month, published levels, last month's numbers (pure C#)
│   │   └── StudioScreen.cs       The studio home screen; saving; running a month
│   ├── Playtest/                 Real people playing: the log, the session, the summary
│   │   ├── PlaytestLog.cs        CSV of attempts plus each tested level as JSON
│   │   ├── HumanPlaytest.cs      MonoBehaviour: a person plays, is offered moves, can give up
│   │   ├── PlaytestSession.cs    A user test: fixed levels in rotating order, a survey after each
│   │   ├── PlaytestExport.cs     One-file bundle of the log for participants to send back
│   │   └── PlaytestAnalysis.cs   Turns the log into per-level HumanSummary and SurveySummary
│   ├── Designer/                 The in-game level editor (uGUI)
│   │   ├── LevelDesigner.cs      The designer screen: edit, test, suggest, watch
│   │   ├── SuggestionPanel.cs    The suggestions overlay with Apply buttons
│   │   └── Stepper.cs            A number with minus and plus buttons
│   ├── View/                     Presentation
│   │   ├── BoardView.cs          Grid of TileViews, camera fitting
│   │   ├── TileView.cs           One tile: eased slides, drops, pops, squash and wobble
│   │   ├── HintTimer.cs          Points out a move to a person who has been still for a while
│   │   ├── BoardEffects.cs       Pooled particles, power-up beams and rings, camera shake, confetti
│   │   ├── GameAudio.cs          Sounds, synthesised at start-up: swap, match, crate, power-ups, win, lose
│   │   ├── Ease.cs               Easing curves and a tween coroutine
│   │   ├── LevelHud.cs           Moves, goals and result text (uGUI + TextMesh Pro)
│   │   └── WatchControls.cs      Speed, skip and play-again buttons
│   └── AI/                       Simulated players (pure C#)
│       ├── Bots.cs               IBot, the four strategies, SkillBot, BotFactory
│       ├── BatchRunner.cs        Plays a level many times and collects the results
│       └── BotPlayer.cs          MonoBehaviour: a bot playing the level on screen
├── Plugins/WebGL/PlaytestDownload.jslib   Lets a browser build save the playtest log as a download
├── Editor/                       Menu commands: Puzzle Up > Run Bot Batch, Run Player Model, Playtest Report, Calibrate, Import Participant Files
├── Tests/EditMode/               Simulation, bots, obstacles, player model, verdict, advisor, obstacle placer, calibration, studio, playtest and statistics tests + test assembly definition
├── Levels/                       Level_01 (plain board), Level_02 (crates and holes; the one the scene loads), Examples/ (easy, medium, hard), Test/ (the four user-test levels)
├── Settings/                     PlayerModel.asset (the player model's numbers), Studio.asset (the studio's rules)
├── TextMesh Pro/                 TMP essential resources (imported package content)
├── InputSystem_Actions.inputactions   Unity default asset; not used by game code
└── _Recovery/0.unity             Unity crash-recovery scene, not part of the game
```

## 2. Layers

```mermaid
flowchart TD
    LD["LevelDesigner<br/>(MonoBehaviour)"] -->|StartLevel(level)| GC
    LD -->|"SimulatePlayer × population"| PM["LevelAnalyzer<br/>(player model)"]
    PM -->|play attempts| SIM
    BP["BotPlayer<br/>(MonoBehaviour)"] -->|ProcessPlayerSwap(a, b)| GC
    BP -->|read board, choose move| SIM
    Bots["Batch runs, tests<br/>(no scene needed)"] -->|PlayMove(a, b)| SIM

    GC["GameController<br/>(MonoBehaviour)"] -->|PlayMove(a, b)| SIM
    SIM -->|TurnResult| GC
    GC -->|replay steps| BV

    subgraph Simulation [Simulation — pure C#]
        SIM[GameSimulation]
        SIM --> CS[CommandSystem] --> CMD["Swap / Destroy / Gravity / Spawn<br/>(ICommand)"]
        SIM -->|query| MF[MoveFinder]
        SIM -->|query| MS[MatchSystem]
        SIM -->|query| PS[PowerUpSystem]
        CMD --> GS[GravitySystem]
        CMD --> SS[SpawnSystem]
        CMD -->|write| BM["BoardModel"]
        SIM --> LP[LevelProgress]
    end

    subgraph View
        BV[BoardView] --> TV["TileView × (W×H)"]
        HUD[LevelHud]
    end

    GC --> HUD
```

Dependency rules that the code currently follows:

- **`GameSimulation` is the game.** It owns the board, the progress, the systems and the random generator, and never touches a `MonoBehaviour`, a scene or a frame. Anything that can call `PlayMove` can play: the on-screen controller, a test, or a bot.
- **A move resolves completely before anything is drawn.** `PlayMove` returns a `TurnResult` describing what happened; the board is already in its final state.
- **The view replays, it does not decide.** `BoardView` is told which tiles were destroyed, which fell and which spawned. It only reads the model directly for a full repaint (start of level, after a shuffle).
- **One seed, one game.** All of a game's randomness comes from a single `System.Random` created from the seed, so the same level, seed and moves always give the same result.
- **Seeds are scrambled first.** `System.Random` gives related numbers for related seeds, and this code uses many (attempts 1, 2, 3 of one player; the board and the bot of one game). Every generator is therefore created from `Seeds.Mix(seed, salt)` with its own salt: boards, each kind of bot, the population and each player's purchase decisions.

## 3. Core

### `TileType`
One enum covers both tile families, and their order matters:

- `None` — empty cell
- `Red, Blue, Green, Yellow, Purple, Pink` — base colours. `MatchSystem.IsBaseColor` relies on these being the contiguous range `Red..Pink`.
- `RocketHorizontal, RocketVertical, TNT, ColorBomb`, and `Propeller` at the end of the enum — power-ups (`TileTypes.IsPowerUp`)
- `Crate, Hole, Crate2, Crate3, Ice, Stone, Chain` — obstacles. New values are added at the end so the numbers saved in levels and scenes never shift. `TileTypes.IsCrate`, `IsObstacle` and `Weakened` hold the shared rules.

### Obstacles

| | Crate | Strong crate (`Crate2`, `Crate3`) | Stone | Ice | Chain | Hole |
|---|---|---|---|---|---|---|
| What it is | A box in a slot | A box that takes 2 or 3 hits | A fixed block | A layer **under** a tile | A lock **over** a tile | A slot that is not part of the board |
| Swapped by the player | No | No | No | The tile on it can be | No, the tile is locked | No |
| Takes part in matches | No | No | No | The tile on it does | Yes, the tile can be matched into | No |
| Gravity | Falls like a tile | Falls like a tile | Never moves; nothing falls through it | Never moves | The tile never moves; nothing falls through it | Never moves; tiles fall straight past it |
| A hit | Breaks | Becomes the next weaker crate | Breaks | Breaks when the tile on top is destroyed | Breaks; the tile stays and is free again | — |
| Hit by | A match next to it, or an explosion over it | Same as a crate | Same as a crate | A match or explosion that destroys the tile on it | A match or explosion that includes the tile | — |
| Goal | `Crate` (counts complete breaks) | (counts once broken) | `Stone` | `Ice` | No | No |

Ice and chains live on their own layers: `BoardModel.HasIce` / `SetIce` and `HasChain` / `SetChain`, placed from a `LevelObstacle` of type `Ice` or `Chain`. A chain hit is reported in `CascadeStep.chainsBroken`, and the tile is left out of `destroyed`. A strong crate that is hit is reported in `CascadeStep.damaged` (with the weaker type it became) rather than `destroyed`; broken ice is reported in `CascadeStep.iceBroken`. `PreviewMove` counts the ice under a match as goal progress, so bots go after it, and does not count a strong crate's hit.

Where each rule lives: `MoveFinder.CanBeSwapped`, `MatchSystem.AddAdjacentCrates`, the hole skip in `GravitySystem.ApplyGravity`, the hole check in `PowerUpSystem.Area`, `GameSimulation.ResolveStep` for crate damage and ice, and `SpawnSystem.FillWithoutMatches` and `GameSimulation.Shuffle`, which both leave crates and holes where they are.

### `BoardModel`
A `TileType[width, height]` grid with bounds-safe accessors. `GetTile` returns `None` for out-of-range coordinates and `SetTile` silently ignores them, so systems can probe neighbours without their own bounds checks.

Coordinates are `(x, y)` with `(0, 0)` at the **bottom-left**; `y` increases upward. Grid coordinates equal world coordinates — tile `(x, y)` is drawn at world position `(x, y)` with one unit per cell. Input and the camera both depend on this.

### `LevelData`
A `ScriptableObject` (create via **Assets → Create → Puzzle Up → Level**) holding everything that defines a level: `width`, `height`, `availableTileTypes`, `obstacles` (a list of `LevelObstacle { position, type }` placing crates and holes; every other slot gets a random tile), `moveLimit`, and `goals` — a list of `LevelGoal { type, amount }`, each meaning "destroy this many tiles of this colour".

### `LevelProgress`
Plain C# state for one attempt: `MovesLeft`, the remaining count per goal colour, and `State` (`Playing`, `Won`, `Lost`).

- `UseMove()` — called for every swap that does something. A swap that is reverted costs nothing.
- `Collect(type)` — called for every tile destroyed, by a match or a power-up.
- `Evaluate()` — called once the board has settled after a move: `Won` if every goal is complete, otherwise `Lost` if no moves remain. A goal completed on the last move is a win.

### `GameController`
Inspector-configured: the `LevelData` to play, a `seed` (0 means a new one every run), a `BoardView` and `LevelHud` reference, and a `TileType → Sprite` table (`TileSpriteMapping[]`).

`StartLevel(level)` puts a level on screen: it stops any animation still running, creates a `GameSimulation`, has the view rebuild the tile grid (the new level may be a different size), fits the camera and paints the starting board. `Start()` calls it with the Inspector's level; the designer calls it with the level being edited.

`RestartLevel()` deals a new attempt of the same level onto the existing tile views (a new board with seed 0, the same board with a fixed seed). `ShowSimulationState()` jumps the screen straight to wherever the simulation is, with no animation; it is used at the start and after a game was finished off-screen. Both are ignored while a move is animating. `Simulation`, `IsBusy` and `CurrentSeed` are exposed for whoever is playing.

It keeps its own `LevelProgress` for what is **shown on screen**. The simulation's progress is always a full turn ahead of the animation, so the controller advances its copy step by step as each cascade is displayed. Both end every turn with the same values.

## 4. Turn flow

### In the simulation (instant)

`GameSimulation.PlayMove(posA, posB)`:

```mermaid
flowchart TD
    A["PlayMove(a, b)"] --> B{"MoveFinder.IsValidMove?"}
    B -- no --> X["return TurnResult { valid = false }<br/>nothing changed"]
    B -- yes --> C["spend a move, SwapCommand"]
    C --> D{Either tile a power-up?}
    D -- yes --> E[PowerUpSystem.Explode]
    D -- no --> F["MatchSystem.FindMatches(a, b)"]
    E --> L
    F --> L

    subgraph L [Cascade loop]
        direction TB
        M["ResolveStep: record + count destroyed tiles<br/>DestroyCommand → RefillCommand<br/>add a CascadeStep to the result"] --> N[FindMatches]
        N -- matches --> M
    end

    L -- no matches --> G[LevelProgress.Evaluate]
    G --> H{Still playing and no valid move?}
    H -- yes --> I[Shuffle, mark result.shuffled]
    H -- no --> R[return TurnResult]
    I --> R
```

The swap positions are only passed to `FindMatches` on the first pass; later passes use `(-1, -1)` so that power-ups created by chain reactions are placed by shape rather than by player touch.

A `TurnResult` holds `valid`, `shuffled`, and one `CascadeStep` per cascade. Each step lists `activated` (every blast, in order), `destroyed` (position and the type it had), `specials` (power-ups created), `damaged` (strong crates hit), `iceBroken`, `chainsBroken`, and `refill`: every fall, diagonal slide and new tile in the order they happened.

**Starting board.** `SpawnSystem.FillWithoutMatches` never places a third tile in a row, and the fill is repeated until `MoveFinder` finds at least one move.

**Tapping a power-up.** `PlayMove(pos, pos)` on a power-up fires it on its own and costs a move. A colour ball fired by a tap clears the colour there is most of on the board (`MostCommonColour`). The power-ups that fired are reported in the first step's `CascadeStep.activated`, for both taps and swaps, so the view can show their effect.

**Trying a move without playing it.** Bots need this, and neither call changes the game:

- `PreviewMove(a, b)` returns a `MovePreview`: how many tiles the swap destroys straight away, how many of those a goal still needs, and how many power-ups it creates. Cascades are not included.
- `Clone(seed)` returns an independent copy of the game in its current state. The copy has its own random generator, so the tiles it spawns are a guess at the future, not a look at what the real game will deal.

**Extra moves.** `AddMoves(count)` gives the player more moves and puts a lost game back into play, shuffling first if the board has no move. It is refused once the game is won. The player model uses it for bought moves.

**Shuffle.** When a turn ends with no valid move, the tiles on the board are randomly rearranged until there are no matches and at least one move. If 50 attempts fail, a fresh board is dealt.

### On screen (animated)

`BotPlayer` (or, in a playtest, the swipe input) calls `GameController.ProcessPlayerSwap(posA, posB)`, which starts `PlayTurnRoutine`:

1. Call `simulation.PlayMove` — the turn is now decided.
2. Slide the two tiles (0.25 s). A tap has no slide. If the result is not valid, slide them back and stop; no move is spent.
3. For each `CascadeStep`: show each fired power-up's effect and wait a beat (0.12 s); count the destroyed tiles on the HUD; pop the destroyed tiles with a coloured burst each, grow new power-ups in, shake hit strong crates, crack ice; wait 0.2 s; then drop survivors and new tiles together and wait on `BoardView.IsDropping`.
4. If the board was shuffled, repaint it from the model.
5. Evaluate the on-screen progress and show the result if the level ended. A win also fires confetti.

The swipe input treats a press and release less than a quarter of a tile apart as a tap. A tap anywhere except on a power-up is ignored without any animation.

`GameController` holds an `isBusy` flag for the whole turn: `ProcessPlayerSwap` ignores swipes while it is set, rejects swaps where either cell is off the board, and accepts nothing once the level is won or lost.

### Command pattern
Every board mutation is an `ICommand` with a single `Execute()` method. `CommandSystem` holds a `Queue<ICommand>`; `GameSimulation` always enqueues one command and immediately processes it, so the queue is never more than one deep. The pattern is in place as a seam (for replay, undo, or deferred execution) rather than being exploited today — `ICommand` has no `Undo`. The starting fill and the shuffle write to the board directly, not through commands.

| Command | Effect on the model |
|---|---|
| `SwapCommand` | Exchanges two cells |
| `DestroyCommand` | Sets every matched cell to `None`, then writes any power-ups from `MatchResult.specialsToCreate` |
| `RefillCommand` | Delegates to `GravitySystem.Refill(spawnSystem)`: falls, new tiles and diagonal slides until the board is full |

## 5. Systems

### `MatchSystem`
`FindMatches(swapPosA, swapPosB)` scans the **whole board** and returns a `MatchResult`:

- `matchedTiles` — every cell to clear
- `specialsToCreate` — `position → power-up type` to place after clearing

Steps:

1. **Horizontal runs** of 3+ identical base colours, row by row.
2. **Vertical runs** of 3+, column by column.
3. **2×2 squares** of one colour.
4. **Merge** any of these that share a cell, repeated until stable. This is what turns a crossing row and column into a single L/T group.
5. **Classify** each merged group by its shape, the strongest first:

| Group | Result |
|---|---|
| 5 or more in a straight line | `ColorBomb` |
| A row and a column that cross (L, T or cross) | `TNT` |
| 4 in a row | `RocketVertical` (clears its column: the rocket points across the match, as in Candy Crush and Royal Match) |
| 4 in a column | `RocketHorizontal` (clears the row) |
| A 2×2 square, with or without a line of three on it | `Propeller` |
| 3 in a line | Clear only |

6. **Place** the power-up: at the swapped cell if it is in the group; otherwise (cascades) at the cell with the most in-group neighbours, i.e. the intersection.

Power-up tiles are never part of a match (`IsBaseColor` filters them out).

### `PowerUpSystem`
`Explode(a, b)` fires the power-ups of a move and returns a `MatchResult`, so the regular `DestroyCommand` can be reused. On its own, each one destroys:

| Power-up | Area |
|---|---|
| `RocketHorizontal` | Entire row |
| `RocketVertical` | Entire column |
| `TNT` | 3×3 around the tile, clamped to the board |
| `ColorBomb` | Every tile of the colour it was swapped with; tapped or set off by another, the colour there is most of |
| `Propeller` | The four tiles beside it, and one more anywhere on the board that it flies to |

Two swapped into each other make one bigger explosion, as in Royal Match, centred where the player dropped the first:

| Combination | What it does |
|---|---|
| Rocket + rocket | The row and the column, whichever way the two pointed |
| Rocket + TNT | Three rows and three columns |
| TNT + TNT | 7×7 |
| Propeller + rocket or TNT | The propeller breaks the four tiles beside it and carries the other along; it goes off where they land (`Blast.cargo`, `carriedBy`) |
| Propeller + propeller | Three fly out, each to its own target |
| Colour ball + rocket, TNT or propeller | Every tile of the most common colour becomes that power-up and fires. Rockets alternate between rows and columns in a checkerboard, not at random, so that `PreviewMove` shows a bot exactly what will happen |
| Colour ball + colour ball | The whole board |

**Where a propeller flies** (`ChooseTarget`): to an obstacle the goals still need, then a colour they need, then any other obstacle, then anything. Among equals it takes the farthest, and never a slot that is already being hit or another power-up. Nothing about it is random, so a bot weighing the move sees where it will land.

**Chain reactions.** Any power-up an explosion reaches goes off too, and so on until none is left. One held by a chain only loses its chain.

Every explosion is a `Blast` (where, what, its shape and its slots), listed in the order they happen in `MatchResult.blasts` and then `CascadeStep.activated`. `MatchResult.hits` counts how many blasts reached each slot: a strong crate loses one layer per blast. A tile turned by a colour ball still counts for its own colour's goal.

**`GameSimulation.RulesVersion`** goes up whenever the same moves would play out differently; combinations and chain reactions made it 2, matching squares and the propeller made it 3. It is written with every playtest attempt (see `CurrentRulesOnly`).

### `GravitySystem`
`Refill(spawner)` refills the board the way Candy Crush does, repeating until nothing more can happen:

1. **Straight falls.** In every column, each empty slot takes the nearest tile above it. Holes are looked past; a stone or a chained tile stops the search, so nothing falls through them.
2. **New tiles.** Every column that is open to the top gets new tiles in its empty slots, lowest first.
3. **Diagonal slides.** Only when 1 and 2 can do nothing more: one empty slot that cannot be reached from above (it sits under a stone or a chained tile) takes a tile from the slot diagonally above it, left first. Then back to 1.

Every fall, slide and new tile is recorded in order in `LastRefill` as a `RefillEvent` (a move from one slot to another, or a spawn with its type), and becomes `CascadeStep.refill`. A slot with no way in at all, such as one walled in by stones on every side above, stays empty until something breaks. `ApplyGravity` is the straight-falls part on its own.

### `SpawnSystem`
`SpawnAt(x, y)` puts a uniformly random entry from `availableTileTypes` into one slot, using the simulation's seeded `System.Random`; the refill calls it for each new tile. `FillWithoutMatches` deals a whole board, skipping any colour that would complete a line of three or a 2×2 square.

### `MoveFinder`
The single definition of a legal move. **A move whose two slots are the same is a tap**: it is valid on any power-up, which then fires where it stands. Otherwise it is used by the simulation and available to bots. `IsValidMove(a, b)` requires two neighbouring cells on the board and either a power-up among them, or that the swap puts one of the two tiles into a line of three (checked with `MatchSystem.HasMatchAt`, on the model, then undone). `FindValidMoves()` lists every legal swap and tap once; `HasValidMove()` stops at the first.

### `InputSystem`
Polls `Mouse.current` and `Touchscreen.current` each frame. Press and release positions are converted to world space; if the drag is longer than `0.5` units, the start position is rounded to a grid cell and the dominant axis of the drag picks the neighbour. Result: `gameController.ProcessPlayerSwap(posA, posB)`.

Note the class shares its name with the `UnityEngine.InputSystem` namespace; it resolves correctly because it lives in `Match3Engine.Systems`.

## 6. Bots

A bot is anything implementing `IBot`: given the simulation and the list of valid moves, return one. Each bot has its own seeded random generator, so a bot and a seed always make the same choices.

| Bot | How it chooses |
|---|---|
| `RandomBot` | Any valid move |
| `GreedyBot` | The move whose `PreviewMove` destroys the most tiles |
| `GoalAwareBot` | Highest score of `goal tiles × 10 + power-ups created × 5 + tiles destroyed` |
| `LookAheadBot` | Shortlists the 6 best moves by the goal-aware score, plays each on a `Clone`, and scores the goal progress actually made (cascades included) plus the best goal-aware follow-up move. A copy that wins outright scores highest. |

Ties are broken at random. `SkillBot` wraps a strategy with a skill from 0 to 1: each turn it uses the strategy with that probability and plays a random valid move otherwise. `BotFactory.Create(strategy, seed)` and `BotFactory.Create(strategy, skill, seed)` build them.

### `BatchRunner`
`PlayGame(level, bot, seed)` plays one whole game headless and returns a `GameResult { won, movesLeft, goalProgress }`. `Run(level, createBot, games, firstSeed)` plays many; game *i* uses seed `firstSeed + i` for both the board and the bot, so the same call always returns the same `BatchResult`. That result keeps every `GameResult` and offers `PassRate`, `AverageMovesLeft` (wins only) and `AverageProgressWhenLost`.

### Watching a bot play
`BotPlayer` is the on-screen player. Each frame, if the controller is not busy and the level is still running, it waits `thinkTime` seconds, asks its bot for a move and sends it to `GameController.ProcessPlayerSwap` — the same entry point a swipe uses. Its `strategy` and `skill` are set in the Inspector.

- **Seed.** The bot is created from `GameController.CurrentSeed`, so a fixed seed always shows the same game, and that game is identical to the one `BatchRunner` plays for the same seed, strategy and skill.
- **Speed.** `SetSpeed` sets `Time.timeScale`, which scales the animation delays, the tile movement and the think time together. It is reset to 1 when the component is disabled.
- **Skip.** `Skip()` waits for the move on screen to finish, plays the rest of the game directly on the simulation, then calls `ShowSimulationState()`.
- **Play again.** `PlayAgain()` calls `RestartLevel()` and discards the bot so a new one is made for the new seed.

### Running a batch from the editor
**Puzzle Up → Run Bot Batch** plays the selected `LevelData` asset (or, with none selected, the level on the open scene's `GameController`) 1,000 times with each strategy and with `GoalAwareBot` at skill 0.25, 0.5 and 0.75, and prints a table to the Console. The whole run takes roughly 30 seconds, most of it the look-ahead bot.

## 7. Player model

Bots answer "can this level be beaten?". The player model answers what the game is actually about: **what does this level earn, and how many players does it lose?** It is plain C# in `Match3Engine.Players` and runs headless.

### Who the players are
`PlayerPopulation.Generate(settings, seed)` creates a crowd of `PlayerProfile`s:

| Attribute | How it is drawn (defaults) |
|---|---|
| `skill` | Bell-shaped around 0.5, spread 0.2, clamped to 0–1. Fed to `SkillBot` as the chance of playing the strategy's move rather than a random one. |
| `patience` | Evenly between 2 and 5 |
| `spender` | 10% `Often`, 25% `Sometimes`, the remaining 65% `Never` |

### What one player does on a level
`LevelAnalyzer.SimulatePlayer` loops over attempts, each a fresh `GameSimulation` played by a `SkillBot`:

```mermaid
flowchart TD
    A[Play an attempt to the end] --> B{Won?}
    B -- yes --> P[Passed]
    B -- no --> C{"Near miss?<br/>goal progress ≥ 85%"}
    C -- yes --> D{"Buys extra moves?<br/>chance by spender type"}
    D -- yes --> E["Revenue += price<br/>AddMoves(5), keep playing"] --> B
    D -- no --> F
    C -- no --> F["Frustration += 0.5 + (1 − progress)"]
    F --> G{Frustration > patience?}
    G -- yes --> Q[Quit the game]
    G -- no --> A
```

- The buy chance on a near miss is 0 for `Never`, 0.3 for `Sometimes`, 0.8 for `Often`, and extra moves can be bought once per attempt.
- A close loss adds about 0.5 frustration and a hopeless one up to 1.5, so the same number of fails drives players away faster on a level that feels out of reach.
- A player still stuck after 30 attempts is counted as having quit.
- Winning halves a player's frustration rather than clearing it (`frustrationKeptAfterWin`). This only matters when levels are played in a row, as in the studio.

Every number above is a field on `PlayerModelSettings`, a `ScriptableObject`. The project's copy is `Assets/Settings/PlayerModel.asset`; edit it in the Inspector to tune the model.

### The report
`LevelAnalyzer.Run(level, settings, seed)` sends the whole population through and returns a `LevelReport`: `FirstAttemptPassRate`, `AverageAttemptsToPass`, `RevenuePer100Players`, `QuitRate`, `NearMissShare` (how many fails were close enough to sell moves on), plus the raw lists `movesLeftOnWin` and `progressOnFail`. Every player ends as either passed or quit. The same level, settings and seed always give the same report.

### A whole game
`CohortSimulation` sends a group of new players through a list of levels in order. Each level's `LevelReport` only counts the players who passed the one before; a player who quits never sees the next level, and frustration follows them from level to level. `SimulateNextPlayer()` handles one player so a long run can be spread over frames; `CohortSimulation.Run` does it in one call. The result is a `CohortReport`: `started`, `finished`, `Retention`, `Revenue`, `LevelsPlayed` and the per-level reports.

### From the editor
**Puzzle Up → Run Player Model** prints the single-level report for the selected `LevelData` assets, or for every level in the project if none is selected. With the default settings and 300 players:

| Level | First-try pass | Attempts to pass | Revenue per 100 | Quit | Near miss (of fails) |
|---|---|---|---|---|---|
| `Example_Easy` (25 moves, 20 + 20) | 100% | 1.0 | 0.0 | 0% | none failed |
| `Example_Medium` (11 moves, 20 + 20) | 57% | 1.7 | 6.0 | 4% | 48% |
| `Example_Hard` (7 moves, 30 + 30) | 1% | 2.7 | 1.3 | 93% | 5% |

This is the shape the game is built on: the easy level earns nothing, the hard one loses almost everyone, and the one in between makes the money at the cost of some players.

### How sure the numbers are
Every figure comes from a few hundred simulated players, so it carries noise: run the same level with another crowd and it moves. `LevelReport` keeps what each player spent (`revenueByPlayer`) and gives each headline figure with its 95% confidence interval (`Stats`):

- **Rates** (first-try pass, players lost) use the Wilson score interval, which stays inside 0–100% and behaves at small samples and at rates near 0 or 1, unlike the textbook ±1.96 standard errors.
- **Revenue** is a mean of what each player spent, with a normal-approximation interval.

The designer shows them as "Revenue per 100 players: 9.0 ± 1.5", and the Run Player Model table has the same margins. The playtest report gives each real-player rate with its interval too, which is the honest way to show 12 people.

### Calibrating against people
**Puzzle Up → Calibrate Player Model from Playtests** fits the model to the playtest log (`ModelCalibrator`). Every level played by at least three people takes part; each candidate setting is judged by running the model on those very levels with 150 players, weighting each level by how many people played it. Three numbers are fitted one after another, each against the behaviour it controls most directly:

| Fitted | Matched to | Search |
|---|---|---|
| Average skill | first-try pass rate | 0.05 to 0.95 in steps of 0.05, least squared error |
| Both buy chances, scaled together | share of near-miss offers people accepted | the ratio of the people's rate to the model's; skipped if nobody was offered |
| Patience range, shifted as a whole | how often people pressed "I'd stop playing here" | −1.5 to +4 in steps of 0.5 |

The result is saved as `Assets/Settings/PlayerModel_Calibrated.asset`; the original is never changed, so switching the designer and studio to the fitted model is a deliberate step. `Playtests/Calibration.md` lists what changed and, level by level, the people's rates (with intervals) against the model before and after. A fit should be checked on a level that was left out of it.

## 8. Level designer

The screen the game opens on, and the place the core loop happens: **edit the level → test it on the simulated players → read the result → adjust → watch a bot play it**. It is uGUI on its own canvas, drawn over the board.

### `LevelDesigner`
Holds the level being edited as a `LevelData` created in memory. On start it loads the last design from `designer_level.json` in `Application.persistentDataPath`, or copies the level assigned to `GameController` if there is none. Every edit is saved back to that file straight away.

| Control | What it sets | Range |
|---|---|---|
| Board grid | Tap a slot to cycle it: tile → crate → crate ×2 → crate ×3 → ice → stone → chain → hole → tile | — |
| Width, Height | Board size. Obstacles that fall outside a smaller board are dropped. | 5–10 |
| Colours | How many of Red, Blue, Green, Yellow, Pink are in play, in that order | 3–5 |
| Moves | Move limit | 5–50 |
| Goals | One stepper each for the five colours (steps of 5), crates, ice and stones (steps of 1) | 0–95; crates, ice and stones up to the number placed |

A goal's stepper is locked at 0 when the level cannot supply it: a colour that is switched off, or crates when none are placed. `ReadLevelFromControls` is the single place where the controls are copied into the level and these limits are applied.

**Test level** runs the player model on the level: the population from `PlayerModelSettings`, a few players per frame in a coroutine so the screen stays responsive, with a progress percentage. It then shows first-try pass rate, attempts to pass, revenue per 100 players and players lost, under a one-line verdict. Any edit cancels a running test and clears the old numbers, since they describe a level that no longer exists.

**Watch** hands the level to `GameController.StartLevel`, configures `BotPlayer` with the model's strategy and the chosen player — the **Player** button cycles Weak (skill 0.25), Average (0.5), Strong (0.8) — and hides the designer. **Edit** on the play screen brings it back. The bot is disabled whenever the designer is showing.

### Suggestions
**Suggest** (charged at `StudioSettings.suggestCost`, $6 by default) asks `LevelAdvisor` for nearby versions of the level, each one change away from it, and plays all of them with the same crowd of 150 simulated players and the same seeds (`AdvisorRun`), so differences come from the change rather than from luck. `SuggestionPanel` runs this a few players per frame with a progress line, then shows the level's own numbers and the best three variants that beat it, each with an **Apply** button. Applying copies the variant into the design and shows its measured numbers as the level's results straight away.

| Variation | Values tried |
|---|---|
| Moves | ±1, ±2, ±3, and ×0.65, ×0.8, ×1.2 (big steps for a level that is far off, where a step of one changes nothing) |
| Goals, all together | ×0.75, ×1.25, ×1.5; colour goals stay in fives, obstacle goals stay within what the level has |
| Colours | one fewer, one more (goals on a colour that leaves play are dropped) |
| Obstacles | remove all of one kind (each kind present) |
| New obstacles | 2 stones, 4 crates, 4 ice, 2 chains, each on the busiest free slots (below) |

**Where new obstacles go** (`ObstaclePlacer`). An obstacle matters most where the play happens, so before the crowd plays, `AdvisorRun` plays 24 bot games (the model's strategy) and counts how often each slot was cleared or hit: the heat map. Each kind is then placed on the hottest free slots, in mirrored pairs (column *x* and its mirror on the same row) so the board stays symmetrical. A placement is refused if it would seal part of the board: the board is emptied and refilled with the game's own `GravitySystem` and `SpawnSystem`, and any slot left empty can never be refilled. Only stones and chains can seal, since crates fall and ice sits under the tiles. The description names the slots, counted from the top left as a person reads the grid, for example "Add 2 stones where play is busiest (row 4: columns 3, 6)", and Apply puts them on the grid.

Variants are ranked by `LevelAdvisor.Score` = revenue per 100 players − 0.3 × percent of players lost, so a change that earns a little more but drives players away does not win. A variant that turns out identical to another is skipped. The level copies made for a run are destroyed once it is closed or a suggestion is applied.

### `LevelVerdict`
Turns a `LevelReport` into one of five ratings, checked in this order:

| Rating | When |
|---|---|
| Too hard | 40% or more of players quit |
| Too easy | Revenue under 1 per 100 players and at least 80% pass first try |
| Costly | 20% or more quit |
| Sweet spot | Revenue of 3 or more per 100 players |
| Flat | Anything else |

### `Stepper`
A reusable minus / value / plus control with `min`, `max` and `step`. `Changed` fires only for button presses; `SetValue` and `SetRange` from code are silent. A button that would do nothing is greyed out.

### Playing it yourself
**Play it yourself** puts the level on the board for a person, using the swipe `InputSystem`, so the player model's assumptions can be checked against real people. `HumanPlaytest` handles the session:

- **Every attempt is logged** to `Playtest/attempts.csv` in `Application.persistentDataPath`: session, level, attempt number, won or lost, moves left and used, goal progress, whether extra moves were offered and bought, time taken, the version of the game rules, and the device. The level itself is saved next to it as `level_<key>.json`, where the key is a hash of its JSON.
- **A near miss** (the same threshold as the player model, 85% of the goal) shows "So close! Buy 5 more moves for $1?". Buying adds the moves through `GameController.AddMoves` and play continues. No money changes hands; it records the stated choice.
- **After a loss** the person can press Play Again or **I'd stop playing here**, which logs a `gave_up` row and returns to the designer.
- One session (one press of the button) counts as one player. A new person should start a new session.
- **The device** (`PlaytestLog.Device`) is eight random characters a browser makes up once and keeps. It says nothing about the person; it only lets the report see that a test was opened again on the same phone. It is empty outside a browser, where people take turns on one computer. Clearing the browser's data makes a new one.
- **A hint** (`HintTimer`) points out a move after 5 seconds without a touch, and again every 3: its tiles swell, and the one to drag leans the way it should go. It picks any move that makes a match rather than the best one, so it keeps people from getting stuck without playing for them. Bots never see it.

### A user test (`PlaytestSession`)
**User test** on the studio screen runs the fixed test for one participant, so the device can be handed over:

1. An intro page with the participant number and how to play.
2. The four levels in `Assets/Levels/Test/`, the same for everyone. The order is the list turned round by one place per participant (`OrderFor`), so across participants every level is played first, second, third and fourth equally often and learning does not favour any one of them.
3. Each level ends on a win, on "I'd stop playing here", or after 5 lost attempts. Then two questions, both 1 to 5: how hard it was, and whether they would play another level like it. Both must be answered to go on. (The first participants were asked how much fun it was instead; all of them answered 5, which measured nothing. Those answers stay in their own `fun` column, apart from `play_again`.)
4. A thank-you page.

Everything a participant reads is in Turkish: the test's own pages in the scene, and the play screen through `HumanPlaytest.SetTurkish`, which is switched back when the test ends. The rest of the game is in English.

The attempts go to the usual log, under a session named after the participant and the level's place in their order (`P07-3f9a-2`). The answers go to `Playtest/survey.csv`. Participant numbers count up on the device (`participants.txt`); a browser build can be given one in its link, `index.html?p=7`. Four random letters are added, so two people who are each "participant 1" in their own browsers stay apart. The designer's **Test level** button loads the same four levels one after another, for looking at them in the editor.

**For people who play in a browser** (WebGL build), the log lives in the browser's own storage, out of reach. **Save my answers** on the thank-you page downloads all of it (attempts, survey and the levels) as one text file, through `Plugins/WebGL/PlaytestDownload.jslib`, for the participant to send back. On a desktop it writes the same file into the data folder. **Puzzle Up → Import Participant Files...** merges a folder of those files into this computer's log, skipping rows it already has, so the report and the calibration include everyone.

**Puzzle Up → Playtest Report** (editor menu) takes the attempts made inside a user test (`PlaytestAnalysis.UserTestOnly`; levels played from the designer are left out, because someone who practised a level first would count as two people), and played under today's rules (`CurrentRulesOnly`; the bots always play by those, and rows from before the rules were noted count as version 1), keeps only the first time each level was played on each device (`FirstPlaysOnly`; someone who opens the test again already knows the levels and would count as a second person), groups them by level and session, runs the player model on the same saved level, and writes a side-by-side table to `Playtests/PlaytestReport.md` in the project, with a copy of the CSVs. Each real-player rate carries its 95% interval, and the survey's averages are given for each level. The calibration uses the same rows. With at least three players, some but not all passing first try, it also reports the bot skill whose first-try pass rate matches the people's. **Puzzle Up → Open Playtest Data Folder** shows the raw log.

## 9. Studio

The company layer: the frame that gives the designer a reason to care. The player has money, a game made of published levels, and a monthly crowd of new players.

```mermaid
flowchart LR
    S[Studio screen] -->|Design a level| D[Level designer]
    D -->|"Test ($3)"| D
    D -->|"Publish ($10)"| S
    D -->|Back| S
    D -->|Watch| W[Bot plays on the board]
    W -->|Edit| D
    S -->|Run a month| M["New players go through<br/>every level in order"]
    M -->|sales + ads, next month's crowd| S
```

### The rules (`StudioSettings`, `Assets/Settings/Studio.asset`)

| Rule | Default |
|---|---|
| Starting money | $30 |
| Testing a level in the designer | $3 each time |
| Publishing a level | $10 |
| Sales | $1 per extra-moves purchase (`PlayerModelSettings.extraMovesPrice`) |
| Ad income | $0.02 every time any player starts any level |
| New players in month 1 | 200 |
| Next month's new players | This month's × a factor from 0.6 (everyone quit) to 1.4 (everyone finished the game), kept between 50 and 600 |
| Longest game | 15 levels |
| Running costs | $4 in month 1, $1 more every month after |
| Players who finished the game | Wait for new levels. In a month with new ones they come back and play only those; in a month without, half of them stop waiting. |
| Goal | $150 at the end of a month, by the end of month 12 |
| Bankrupt | Money below zero at the end of a month. Only Start a new studio helps. |

Testing costs money so that a level cannot be tuned by endless free trial and error. Watching a bot play is free. Ad income means a game that only keeps its players still earns a little, so an easy game is poor rather than dead.

The last four rules keep money a constraint. Without them, income grew with every level and every player while costs stayed fixed, and after a few decent levels nothing was at stake. Rising running costs mean a studio has to keep growing. Waiting players mean a game that stops getting new levels loses its most loyal players. The goal gives a run an end, and bankruptcy gives it a way to fail.

### `StudioState`
Plain serializable data with the rules applied to it: `money`, `month`, `cohortSize`, the published `levels` (each stored as JSON), and last month's per-level `LevelStats`. `TrySpend`, `PublishBlocker` / `Publish` and `ApplyMonth(report, rules)` are the only ways it changes. `ApplyMonth(report, rules, returning)` books sales and ad income from new and returning players, pays the running cost, records the funnel, updates the waiting players, checks bankruptcy and the goal, sets next month's cohort from retention, and advances the month. The waiting players are a count plus `levelsPlayedByWaiting`, the number of levels they have all played; `HasNewLevelsForWaiting` says whether there is something for them.

### `StudioScreen`
The home screen and the owner of the state. It loads `studio.json` from `Application.persistentDataPath` on start and saves after every change. It shows money, month and new players, a table of the game level by level (players who reached it, passed, quit, and sales, from last month), and a summary line.

- **Design a level** opens the designer. The designer asks this screen for money (`TrySpend`) when testing and calls `Publish` when publishing.
- **Run a month** rebuilds the levels from JSON and runs a `CohortSimulation` of the new players and, if there are new levels for them, a second one of the waiting players on the new levels only, in a coroutine, a few players per frame with a progress percentage, then applies the result. The cohort's seed comes from the month number, so a given month of a given game always plays out the same.
- **Start a new studio** wipes the save back to the starting money with no levels.

## 10. View

### `BoardView`
- `InitializeBoard(model)` — instantiates one `TilePrefab` per cell under the `Board` transform and stores them in a `TileView[,]` that mirrors the model. Also creates a `SpriteMask` the size of the board at runtime and sets every tile to `VisibleInsideMask`, so tiles waiting above the board are hidden until they fall into it.
- `SyncVisualsWithData(getSprite)` — full repaint from the model. Called for the starting board and after a shuffle.
- `ClearTiles(destroyed)` / `PlaceTiles(specials, getSprite)` — remove the sprites of destroyed tiles and show power-ups created in place.
- `PlayRefill(events, getSprite)` — replays a refill in order. A move exchanges the moving view with the empty (sprite-less) view at its destination in the array; a spawn gives the empty view its new sprite and stacks it above its column. Each view collects the slots it passes through, and at the end falls along its own path, so diagonal slides animate too.
- `IsDropping` — true while any tile is still falling.
- `SwapVisuals(a, b)` — exchanges two `TileView` references and retargets them, which is what produces the swap animation.
- `CenterAndScaleCamera(w, h)` — centres the orthographic camera on the board and sizes it to fit with 2 units of padding, whichever of width or height is tighter.

### Look and feel
Modelled on Royal Match and Candy Crush. All timings are constants or Inspector fields so they can be tuned.

| Moment | What happens |
|---|---|
| Swap | Eased slide, 0.18 s, fast then settling (OutCubic) |
| Tile destroyed | Swells to 1.25× in 0.06 s, shrinks to nothing in 0.12 s, with 10 particles in its colour |
| Landing after a fall | Squashes wider and shorter, springs back in 0.14 s |
| New power-up | Grows in from nothing with a slight overshoot, 0.28 s |
| Strong crate hit | Shows its weaker sprite and wobbles, 0.22 s |
| Rocket | Two rockets fly out along its row or column, and each tile pops as they pass it; a light beam and a small camera shake |
| TNT | A fireball and a shock wave; tiles pop from the middle outwards; strongest shake |
| Colour ball | It swells and shakes while it reaches out to its tiles one by one, and goes last |
| Propeller | Spins up, swings over in an arc and lands with a ring; a rocket or TNT it carries hangs under it and goes off on landing |
| Hint | The tiles of a possible move swell twice, 1.1 s |
| Colour ball + rocket, TNT or propeller | The tiles turn one by one, nearest first, then fire in the same order |
| Two colour balls | Rings sweep over the whole board |
| Power-up waiting | Breathes slowly, so it stands out |
| Button pressed | Gives a little under the finger and springs back (`PressScale`) |
| Win | Confetti in every tile colour, and the result banner pops in |
| Goal count drops | The goal icon punches up in size; a finished goal shows a green tick |
| 3 moves or fewer | The moves number turns red and pulses |

The board sits on a sky backdrop with clouds and hills (a sprite parented to the camera; it covers the view and is cropped, not stretched). Buttons and panels use the three white nine-slice sprites in `Sprites/UI` (`Button`, `Panel`, `Rounded`), tinted per image: gold for the main choice, white for the other, blue panels. Every slot that is part of the board gets a checkerboard cell over a darker, slightly larger frame piece, so together they form a frame that follows the board's shape; holes get neither. Tiles are drawn at 0.88 of a slot so the cell shows around them.

### `BlastTimeline`
The simulation settles an explosion at once; `BlastTimeline` works out when each part of it shows. It gives every blast a start, and every slot the moment it is first reached (0.035 s per slot for a rocket), so a power-up in a chain goes off when the blast gets to it. `GameController.PlayBlastsRoutine` plays those moments in order. It is plain C#, so a test checks that everything destroyed has its moment.

### `BoardEffects`
One `ParticleSystem` (always running, fed only by `Emit`) and a small pool of sprite renderers for beams and rings, all made at start-up from a generated soft-circle sprite, so nothing is instantiated per event. Colours per tile type are set in the Inspector. `Shake` moves the camera and returns it to where it was; `GameController.StartLevel` calls `ResetCamera` before re-centring.

### `GameAudio`
Every sound is synthesised in code when the game starts (`AudioClip.Create`), so there are no audio files: a pop for a match, a click for a swap, a knock for a crate or chain, a whoosh for a rocket, a thump for TNT, a whirr for a propeller, a run of rising notes for a colour bomb, a short fanfare for a win and two falling notes for a loss. Each chain reaction plays the match a semitone higher, as in Candy Crush. Eight `AudioSource`s take turns, so each sound keeps its own pitch. The same sound is not restarted within 50 ms, so a fast bot does not stack it into a roar. A clip set in the Inspector replaces the synthesised one, which is how real recordings would go in. `GameController` adds the component itself if none is assigned; `Muted` is saved in `PlayerPrefs`.

### `TileView`
Holds a `SpriteRenderer`. `UpdateVisuals` assigns the sprite and rescales it to fit 0.88 of a cell regardless of source size, and cancels any running effect. It has two ways of moving:

- `MoveToPosition` — an eased slide over a fixed 0.18 s. Used for swaps.
- `DropAlong(path)` — falls through a list of slots in turn with constant acceleration (50 units/s², capped at 25 units/s), carrying its speed from one slot to the next, and lands exactly on the last one. Used for every refill.

`SnapToPosition` teleports with no animation. Views are never destroyed or instantiated after start-up: a cleared tile's view keeps its place in the array with no sprite and is reused for the next spawn. Clearing itself is still an instant sprite removal.

### `LevelHud`
Sits on the `HudCanvas`. A top bar holds a round moves badge and one item per goal (its tile icon and remaining count, or a tick when done), built from an inactive template once `Bind` has given it the tile sprites. `Refresh(progress)` updates them and shows a dimmed full-screen panel with "Level Complete!" or "Out of Moves" when the level ends. It only displays what the controller gives it.

### `WatchControls`
Sits on the `HudCanvas` and wires the buttons to `BotPlayer`: three speed buttons (1×, 2×, 4×, the active one tinted), Skip, and Play Again on the result panel. It also shows which bot is playing.

## 11. Scene wiring

`SampleScene` has six root objects. The game opens on the studio screen.

| GameObject | Components | Notes |
|---|---|---|
| `Main Camera` | Camera | Repositioned and resized at runtime by `BoardView` |
| `GameManager` | `GameController`, `BoardView`, `BotPlayer`, `InputSystem` (disabled) | All references are wired in the Inspector. `BotPlayer` is set to GoalAware at skill 0.5 |
| `EventSystem` | EventSystem, `InputSystemUIInputModule` | Needed for the UI buttons |
| `Board` | Transform only | Parent for instantiated tiles |
| `HudCanvas` | Canvas, CanvasScaler, GraphicRaycaster, `LevelHud`, `WatchControls` | Screen Space Overlay, scales with screen size (1080×1920 reference). Children: `MovesText`, `GoalsText`, `WatchBar` (speed, skip and edit buttons), `BotLabel`, `ResultPanel` → `ResultText`, `AgainButton` |
| `DesignerCanvas` | Canvas (sorting order 10), CanvasScaler, GraphicRaycaster, `LevelDesigner`, `StudioScreen`, `HumanPlaytest`, `SuggestionPanel`, `PlaytestSession` | Two opaque full-screen children, one shown at a time: `StudioScreen` (stats, level table, Design / Run a month, User test / reset) and `Screen`, the designer (board grid, steppers, Test / Suggest / Player / Watch, Back to studio / Play it yourself / Publish / Test level, results). Over them, hidden until needed: `SuggestionPanel`, and the user test's `PlaytestIntro`, `PlaytestSurvey` (two rows of five buttons, `Difficulty1`–`5` and `PlayAgain1`–`5`) and `PlaytestThanks` |

`GameController` points at `Assets/Levels/Level_02.asset`. This is what the designer starts from the first time; after that it loads the saved design. Published levels live in the studio's save, not in assets.

- Board is **8 × 8**, 25 moves, five colours (Red, Green, Blue, Yellow, Pink). `Purple` exists in the enum but is not spawned and has no sprite.
- Obstacles: a hole in each corner, and eight crates in a 4 × 2 block near the bottom.
- Goals: 8 Crates and 15 Blue.

`Level_01` is the earlier plain level: 8 × 8, 20 moves, 20 Red and 20 Blue, no obstacles.

`tileSprites` on `GameController` maps every tile type on the board to its sprite. A hole has none; it shows as a gap.

### The browser build
**Build Profiles → Web**, or `unity command build run --target WebGL --output-path Builds/WebGL --confirm true` after switching the platform. The player settings are set for the user test: gzip compression with the decompression fallback on, so the build runs from any static web host without special server headers, and file names made from a hash of their contents, so a browser never mixes files of an old and a new build after an update. `Builds/` is ignored by git.

The page comes from the project's own template, `Assets/WebGLTemplates/PuzzleUp`. It keeps the game a 9:16 box, the largest that fits the window, and is made for phones as well: scrolling, pull-to-refresh, pinch and double-tap zoom are blocked so a swipe only reaches the game, and the playtest log is kept in the browser's storage so a reload does not lose it.

**Where it is published.** The build is copied to the `gh-pages` branch, alone, and GitHub Pages serves it at `https://itu-itis25-baydarb21.github.io/PuzzleUp/`. Everyone gets the same link. It opens straight on the user test and ends on its thank-you page, because the first participants played other levels in the studio before starting; `?studio` at the end of the link opens the whole game. With no number in it, each browser picks a random participant number, which also picks one of the four level orders, so the orders come out about even; `?p=7` still sets the number by hand. On a shared computer, where people take turns, the number comes from a counter instead, so the orders rotate strictly.

**How the answers come back.** After every survey answer the game posts everything played so far to a Google Form (`PlaytestExport.FormAction` and `FormField`, the form's one paragraph question). The form has to accept answers without signing in. Its responses sheet, downloaded with *File → Download → Comma-separated values*, goes in through **Puzzle Up → Import Responses from Google Sheet (CSV)...**; each participant sends after every level, so rows repeat, and the import adds only new ones. **Send my answers** stays as a spare way when sending is off (`FormField` empty): on a phone it opens the share sheet (WhatsApp, Mail), on a computer it downloads the file, and those files go in through **Import Participant Files...**.

## 12. Known limitations

Behaviours visible in the current code that are worth knowing before extending it:

1. **There is one save.** The design being edited and the studio's state are saved, with no slots.
2. **A shuffle is not animated.** The board is simply repainted in its new arrangement.
3. **The bot comparison only appears in the Console.** The designer shows the player model's numbers, but the per-strategy bot table is still an editor menu.
4. **The look-ahead bot is slow** compared with the others — about 16 seconds per 1,000 games on `Level_01`, against 1 to 3 seconds.
5. **A tile in flight does not wait for the one ahead of it.** Each view follows its own path at the same time, so during a long diagonal refill two tiles can briefly overlap on screen.
6. **The propeller, crate, strong crate, ice, stone and chain sprites are generated placeholders**, and the board has no background, so a hole is only visible as a missing tile.
7. **People can only play through Play it yourself.** The swipe `InputSystem` stays disabled otherwise, so it does not compete with a bot.
8. **Speed is global.** It uses `Time.timeScale`, so anything else that runs on game time speeds up with it.
9. **The designer's test looks at one level on its own.** It uses a fresh crowd with no frustration, so a level can test well and still lose tired players when it sits late in a hard game. Only running a month shows that.
10. **Extra moves can only be bought in play by a person.** The bots on screen are never offered them; in the headless model the simulated players are.
11. **The model's numbers are first guesses until a calibration has been run.** The calibrator needs a real user test, at least three people per level, to mean anything.
12. **The designer is laid out for a portrait screen.** It is a single 1080 × 1920 column; a wide Game view squeezes it.
13. **The verdict thresholds are first guesses**, like the rest of the player model's numbers.
14. **The designer has no automated tests.** Its rating rules do; the screen itself was checked by driving it in the editor.
15. **Published levels cannot be edited, reordered or removed.** The only way back is to start a new studio.
16. **The economy's new rules are first guesses too.** Running costs, waiting players and the goal are tuned by feel, not against a target curve.
17. **Every month's crowd is drawn the same way.** The mix of skill, patience and spending does not shift over time. Returning players are drawn fresh from the same mix, although those who finished a game are in truth more skilled and patient than average.
18. **Months vary by luck.** With a few hundred players and under one in ten buying, the same level can earn noticeably more or less from one month to the next.
19. **The player model has not been checked against real people yet.** The user test, the report and the calibrator are the tools for that; spending and quitting stay stated choices, not real behaviour.
20. **Human play has no automated tests.** The log format and the summary do; the screen was checked by driving it in the editor.
21. **The sounds are synthesised placeholders**, and there is no music. There is no mute button on screen yet; `GameAudio.Muted` exists for one.
22. **The backdrop, cells, badge and tick are generated placeholders**, like the crate and ice sprites.
23. **The look and feel have no automated tests.** They were checked by capturing the effects in the editor.


## 13. Extension points

- **New tile colour** — add it inside the `Red..Pink` range of `TileType`, then add it to `availableTileTypes` and `tileSprites` in the Inspector.
- **New power-up** — add the enum value at the end and to `TileTypes.IsPowerUp`, extend `PowerUpSystem` (`ShapeOf`, `Area`, and `Combine` for its combinations), add a creation rule in `MatchSystem` (`Group.PowerUp`), a delay in `BlastTimeline`, an effect and a sound, map a sprite, and raise `RulesVersion`.
- **New board action** — implement `ICommand`, run it from `GameSimulation`, and report its effect in `CascadeStep` so the view can show it.
- **New bot** — implement `IBot` (or extend `ScoringBot` and write only `Score`), then add it to `BotStrategy` and `BotFactory`.
- **New level** — create a `LevelData` asset and assign it to `GameController.level`.
- **New obstacle** — add it at the end of `TileType`, then decide each column of the obstacle table in section 3 and put the rule in the matching system: swapping in `MoveFinder`, breaking in `MatchSystem` / `GameSimulation.ResolveStep`, and whether it blocks falls in `GravitySystem.IsFixed`. Map a sprite on `GameController`.
- **New goal type** — `LevelGoal` only knows "collect a colour"; other goals need a new field there and a rule in `LevelProgress`.

## 14. Version control

The project root is a git repository on branch `main`, with `origin` at `github.com/itu-itis25-baydarb21/PuzzleUp`. `Assets/`, `Packages/` and `ProjectSettings/` are tracked; `Library/`, `Temp/`, `Logs/`, `UserSettings/` and generated solution/project files are excluded by the standard Unity `.gitignore`.

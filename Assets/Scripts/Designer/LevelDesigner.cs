using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Players;
using Match3Engine.Playtest;
using Match3Engine.Studio;
using Match3Engine.View;

namespace Match3Engine.Designer
{
    // The screen where the level is made: set the board and the rules, send the simulated
    // players at it, read what it earns and loses, and watch a bot play it.
    public class LevelDesigner : MonoBehaviour
    {
        [Header("Game")]
        [SerializeField] private GameController gameController;
        [SerializeField] private BotPlayer botPlayer;
        [SerializeField] private WatchControls watchControls;
        [SerializeField] private PlayerModelSettings playerModel;
        [SerializeField] private StudioScreen studio;
        [SerializeField] private HumanPlaytest playtest;

        [Header("Screens")]
        [SerializeField] private GameObject designerScreen;
        [SerializeField] private UnityEngine.UI.Button backButton;
        [SerializeField] private TMP_Text titleText;

        [Header("Board")]
        [SerializeField] private RectTransform gridArea;
        [SerializeField] private UnityEngine.UI.Button cellTemplate;
        [SerializeField] private Color tileColor = new Color(1f, 1f, 1f, 0.3f);
        [SerializeField] private Color holeColor = new Color(0f, 0f, 0f, 0.35f);

        [Header("Level")]
        [SerializeField] private Stepper widthStepper;
        [SerializeField] private Stepper heightStepper;
        [SerializeField] private Stepper coloursStepper;
        [SerializeField] private Stepper movesStepper;

        [Tooltip("One stepper, type and icon per goal the designer can set.")]
        [SerializeField] private Stepper[] goalSteppers;
        [SerializeField] private TileType[] goalTypes;
        [SerializeField] private UnityEngine.UI.Image[] goalIcons;

        [Header("Testing")]
        [SerializeField] private UnityEngine.UI.Button testButton;
        [SerializeField] private TMP_Text testButtonLabel;
        [SerializeField] private UnityEngine.UI.Button watchButton;
        [SerializeField] private UnityEngine.UI.Button playerButton;
        [SerializeField] private TMP_Text playerButtonLabel;
        [SerializeField] private TMP_Text resultsText;
        [SerializeField] private TMP_Text verdictText;

        [Header("Studio")]
        [SerializeField] private UnityEngine.UI.Button publishButton;
        [SerializeField] private TMP_Text publishButtonLabel;
        [SerializeField] private UnityEngine.UI.Button studioButton;
        [SerializeField] private UnityEngine.UI.Button playButton;

        [Header("Suggestions")]
        [SerializeField] private UnityEngine.UI.Button suggestButton;
        [SerializeField] private TMP_Text suggestButtonLabel;
        [SerializeField] private SuggestionPanel suggestions;

        [Header("Test levels")]
        [Tooltip("The fixed set used for user tests. The button loads them into the designer one after another.")]
        [SerializeField] private LevelData[] presetLevels;
        [SerializeField] private UnityEngine.UI.Button presetButton;
        [SerializeField] private TMP_Text presetButtonLabel;

        // The colours a level can use, in the order they are switched on
        private static readonly TileType[] palette =
        {
            TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow, TileType.Pink
        };

        // Which kind of player the Watch button shows
        private static readonly string[] playerNames = { "Weak", "Average", "Strong" };
        private static readonly float[] playerSkills = { 0.25f, 0.5f, 0.8f };
        private int playerIndex = 1;

        // The preset the button loads next
        private int presetIndex;

        // Colour goals go up in fives, so the top of their range is a multiple of five
        private const int maxColourGoal = 95;

        // The level being edited. It lives in memory and is saved to disk after every change.
        private LevelData level;
        private Dictionary<Vector2Int, TileType> obstacles = new Dictionary<Vector2Int, TileType>();
        private List<UnityEngine.UI.Button> cells = new List<UnityEngine.UI.Button>();
        private Sprite cellSprite;
        private Coroutine testRoutine;

        private string SavePath => Path.Combine(Application.persistentDataPath, "designer_level.json");

        private void Awake()
        {
            // Nobody plays while the level is being designed
            botPlayer.enabled = false;
        }

        private void Start()
        {
            cellSprite = cellTemplate.image.sprite;
            cellTemplate.gameObject.SetActive(false);

            LoadLevel();

            widthStepper.Changed += value => OnSizeChanged();
            heightStepper.Changed += value => OnSizeChanged();
            coloursStepper.Changed += value => OnLevelEdited();
            movesStepper.Changed += value => OnLevelEdited();
            foreach (Stepper goal in goalSteppers) goal.Changed += value => OnLevelEdited();

            testButton.onClick.AddListener(TestLevel);
            suggestButton.onClick.AddListener(Suggest);
            watchButton.onClick.AddListener(WatchLevel);
            playerButton.onClick.AddListener(NextPlayer);
            backButton.onClick.AddListener(Show);
            publishButton.onClick.AddListener(PublishLevel);
            studioButton.onClick.AddListener(BackToStudio);
            playButton.onClick.AddListener(PlayLevel);
            if (presetButton != null) presetButton.onClick.AddListener(LoadNextPreset);
            ShowPresetChoice();

            testButtonLabel.text = "Test level\n" + Dollars(studio.Rules.testCost);
            publishButtonLabel.text = "Publish\n" + Dollars(studio.Rules.publishCost);
            suggestButtonLabel.text = "Suggest\n" + Dollars(studio.Rules.suggestCost);

            for (int i = 0; i < goalIcons.Length; i++)
            {
                goalIcons[i].sprite = gameController.GetSpriteForType(goalTypes[i]);
                goalIcons[i].preserveAspect = true;
            }

            // The grid is sized from its area, so the layout has to be worked out before I build it
            Canvas.ForceUpdateCanvases();

            ShowLevel();
            ShowPlayerChoice();
            ShowMessage("Design a level, then test it.");
        }

        // ---------- Loading and saving ----------

        private void LoadLevel()
        {
            level = ScriptableObject.CreateInstance<LevelData>();

            // Starting from the last design if there is one, otherwise from the scene's level
            string json = File.Exists(SavePath) ? File.ReadAllText(SavePath) : JsonUtility.ToJson(gameController.level);
            JsonUtility.FromJsonOverwrite(json, level);
            ReadObstacles();
        }

        // Rebuilds my slot-by-slot obstacle map from the level's obstacle list
        private void ReadObstacles()
        {
            obstacles.Clear();
            if (level.obstacles != null)
            {
                foreach (LevelObstacle obstacle in level.obstacles)
                {
                    if (TileTypes.IsObstacle(obstacle.type) || obstacle.type == TileType.Ice || obstacle.type == TileType.Chain)
                        obstacles[obstacle.position] = obstacle.type;
                }
            }
        }

        private void SaveLevel()
        {
            File.WriteAllText(SavePath, JsonUtility.ToJson(level));
        }

        // ---------- Showing the level on the controls ----------

        private void ShowLevel()
        {
            widthStepper.SetValue(level.width);
            heightStepper.SetValue(level.height);
            movesStepper.SetValue(level.moveLimit);
            coloursStepper.SetValue(level.availableTileTypes != null ? level.availableTileTypes.Length : palette.Length);

            for (int i = 0; i < goalSteppers.Length; i++)
            {
                int amount = 0;
                if (level.goals != null)
                {
                    foreach (LevelGoal goal in level.goals)
                        if (goal.type == goalTypes[i]) amount += goal.amount;
                }

                goalSteppers[i].SetRange(0, maxColourGoal);
                goalSteppers[i].SetValue(amount);
            }

            // Reading everything back makes the level agree with what the controls allow
            ReadLevelFromControls();
            RebuildGrid();
        }

        // ---------- Reacting to edits ----------

        private void OnSizeChanged()
        {
            ReadLevelFromControls();
            RebuildGrid();
            LevelChanged();
        }

        private void OnLevelEdited()
        {
            ReadLevelFromControls();
            LevelChanged();
        }

        private void LevelChanged()
        {
            SaveLevel();

            // Old numbers describe a level that no longer exists
            StopTest();
            ShowMessage("Level changed. Test it again.");
        }

        // Copies the controls into the level, keeping everything inside what a level allows
        private void ReadLevelFromControls()
        {
            level.width = widthStepper.Value;
            level.height = heightStepper.Value;
            level.moveLimit = movesStepper.Value;

            level.availableTileTypes = new TileType[coloursStepper.Value];
            System.Array.Copy(palette, level.availableTileTypes, coloursStepper.Value);

            // Obstacles that fell off a smaller board are dropped
            List<Vector2Int> outside = new List<Vector2Int>();
            foreach (Vector2Int position in obstacles.Keys)
            {
                if (position.x >= level.width || position.y >= level.height) outside.Add(position);
            }
            foreach (Vector2Int position in outside) obstacles.Remove(position);

            int crateCount = 0;
            int iceCount = 0;
            int stoneCount = 0;
            List<LevelObstacle> obstacleList = new List<LevelObstacle>();
            foreach (KeyValuePair<Vector2Int, TileType> obstacle in obstacles)
            {
                obstacleList.Add(new LevelObstacle { position = obstacle.Key, type = obstacle.Value });
                if (TileTypes.IsCrate(obstacle.Value)) crateCount++;
                if (obstacle.Value == TileType.Ice) iceCount++;
                if (obstacle.Value == TileType.Stone) stoneCount++;
            }
            level.obstacles = obstacleList.ToArray();

            // A goal can only ask for something the level actually has
            List<LevelGoal> goals = new List<LevelGoal>();
            for (int i = 0; i < goalSteppers.Length; i++)
            {
                TileType type = goalTypes[i];

                if (type == TileType.Crate) goalSteppers[i].SetRange(0, crateCount);
                else if (type == TileType.Ice) goalSteppers[i].SetRange(0, iceCount);
                else if (type == TileType.Stone) goalSteppers[i].SetRange(0, stoneCount);
                else goalSteppers[i].SetRange(0, System.Array.IndexOf(level.availableTileTypes, type) >= 0 ? maxColourGoal : 0);

                if (goalSteppers[i].Value > 0) goals.Add(new LevelGoal { type = type, amount = goalSteppers[i].Value });
            }
            level.goals = goals.ToArray();
        }

        // ---------- The board grid ----------

        private void RebuildGrid()
        {
            foreach (UnityEngine.UI.Button cell in cells) Destroy(cell.gameObject);
            cells.Clear();

            float cellSize = Mathf.Min(gridArea.rect.width / level.width, gridArea.rect.height / level.height);

            for (int x = 0; x < level.width; x++)
            {
                for (int y = 0; y < level.height; y++)
                {
                    Vector2Int position = new Vector2Int(x, y);

                    UnityEngine.UI.Button cell = Instantiate(cellTemplate, gridArea);
                    cell.gameObject.SetActive(true);
                    cell.name = "Cell " + x + "," + y;

                    RectTransform rect = (RectTransform)cell.transform;
                    rect.sizeDelta = new Vector2(cellSize - 6f, cellSize - 6f);
                    rect.anchoredPosition = new Vector2(
                        (x - (level.width - 1) / 2f) * cellSize,
                        (y - (level.height - 1) / 2f) * cellSize);

                    cell.onClick.AddListener(() => CycleCell(position, cell));
                    ShowCell(position, cell);

                    cells.Add(cell);
                }
            }
        }

        // What a slot can be, in the order tapping goes through them. None is a plain tile.
        private static readonly TileType[] cellCycle =
        {
            TileType.None, TileType.Crate, TileType.Crate2, TileType.Crate3, TileType.Ice, TileType.Stone, TileType.Chain, TileType.Hole
        };

        // Tapping a slot moves it to the next kind, and back round to a plain tile
        private void CycleCell(Vector2Int position, UnityEngine.UI.Button cell)
        {
            TileType current;
            obstacles.TryGetValue(position, out current);

            TileType next = cellCycle[(System.Array.IndexOf(cellCycle, current) + 1) % cellCycle.Length];
            if (next == TileType.None) obstacles.Remove(position);
            else obstacles[position] = next;

            ShowCell(position, cell);
            OnLevelEdited();
        }

        private void ShowCell(Vector2Int position, UnityEngine.UI.Button cell)
        {
            TileType type;
            obstacles.TryGetValue(position, out type);

            if (TileTypes.IsCrate(type) || type == TileType.Ice || type == TileType.Stone || type == TileType.Chain)
            {
                cell.image.sprite = gameController.GetSpriteForType(type);
                cell.image.type = UnityEngine.UI.Image.Type.Simple;
                cell.image.color = Color.white;
            }
            else
            {
                cell.image.sprite = cellSprite;
                cell.image.type = UnityEngine.UI.Image.Type.Sliced;
                cell.image.color = type == TileType.Hole ? holeColor : tileColor;
            }
        }

        // ---------- Testing ----------

        private void TestLevel()
        {
            if (!HasGoal()) return;

            // Playtesting is not free, so a level cannot be tuned by endless trial and error
            if (!studio.TrySpend(studio.Rules.testCost))
            {
                ShowMessage("Not enough money to test.");
                return;
            }
            ShowMoney();

            StopTest();
            testRoutine = StartCoroutine(TestRoutine());
        }

        private bool HasGoal()
        {
            if (level.goals.Length > 0) return true;

            ShowMessage("Add at least one goal first.");
            return false;
        }

        // Runs the whole population through the level a few players per frame,
        // so the screen keeps responding while it works
        private IEnumerator TestRoutine()
        {
            const int seed = 1;

            List<PlayerProfile> population = PlayerPopulation.Generate(playerModel, seed);
            LevelReport report = new LevelReport();
            System.Diagnostics.Stopwatch frameTimer = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < population.Count; i++)
            {
                LevelAnalyzer.SimulatePlayer(level, population[i], playerModel, seed + i * 1000, report);

                if (frameTimer.ElapsedMilliseconds > 12)
                {
                    ShowMessage("Testing... " + (i * 100 / population.Count) + "%");
                    yield return null;
                    frameTimer.Restart();
                }
            }

            testRoutine = null;
            ShowReport(report);
        }

        private void StopTest()
        {
            if (testRoutine == null) return;

            StopCoroutine(testRoutine);
            testRoutine = null;
        }

        private void ShowReport(LevelReport report)
        {
            CultureInfo culture = CultureInfo.InvariantCulture;

            // Each figure comes from a few hundred simulated players, so it carries its 95% margin
            Estimate firstTry = report.FirstAttemptPassEstimate;
            Estimate revenue = report.RevenuePer100Estimate;
            Estimate lost = report.QuitEstimate;

            resultsText.text =
                "First-try pass: " + (firstTry.value * 100f).ToString("0", culture) + "% ± " + (firstTry.Margin * 100f).ToString("0", culture) + "\n" +
                "Attempts to pass: " + report.AverageAttemptsToPass.ToString("0.0", culture) + "\n" +
                "Revenue per 100 players: " + revenue.value.ToString("0.0", culture) + " ± " + revenue.Margin.ToString("0.0", culture) + "\n" +
                "Players lost: " + (lost.value * 100f).ToString("0", culture) + "% ± " + (lost.Margin * 100f).ToString("0", culture);

            verdictText.text = LevelVerdict.Describe(LevelVerdict.Rate(report));
        }

        private void ShowMessage(string message)
        {
            resultsText.text = "";
            verdictText.text = message;
        }

        // ---------- Watching ----------

        private void NextPlayer()
        {
            playerIndex = (playerIndex + 1) % playerNames.Length;
            ShowPlayerChoice();
        }

        private void ShowPlayerChoice()
        {
            playerButtonLabel.text = "Player:\n" + playerNames[playerIndex];
        }

        // ---------- Suggestions ----------

        // Pays for the advisor and lets it try variations of the level
        private void Suggest()
        {
            if (!HasGoal()) return;

            if (!studio.TrySpend(studio.Rules.suggestCost))
            {
                ShowMessage("Not enough money for suggestions.");
                return;
            }
            ShowMoney();

            StopTest();
            suggestions.Open(level);
        }

        // Turns the design into the suggested variation. Its numbers were just measured, so they
        // are shown as the level's results straight away.
        public void ApplySuggestion(LevelData suggested, LevelReport report, string description)
        {
            StopTest();

            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(suggested), level);
            ReadObstacles();
            ShowLevel();
            SaveLevel();

            ShowReport(report);
            verdictText.text = "Applied: " + description + ". " + verdictText.text;
        }

        // Replaces the design with the next of the fixed test levels; free, since it is only loading
        private void LoadNextPreset()
        {
            if (presetLevels == null || presetLevels.Length == 0) return;

            StopTest();
            suggestions.Close();

            LevelData preset = presetLevels[presetIndex];
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(preset), level);
            ReadObstacles();
            ShowLevel();
            SaveLevel();

            ShowMessage("Loaded test level " + (presetIndex + 1) + " of " + presetLevels.Length + ": " + preset.name + ".");

            presetIndex = (presetIndex + 1) % presetLevels.Length;
            ShowPresetChoice();
        }

        private void ShowPresetChoice()
        {
            if (presetButtonLabel == null || presetLevels == null || presetLevels.Length == 0) return;
            presetButtonLabel.text = "Test level\n" + (presetIndex + 1) + " / " + presetLevels.Length;
        }

        private void WatchLevel()
        {
            suggestions.Close();
            if (!HasGoal()) return;

            StopTest();

            gameController.StartLevel(level);
            botPlayer.Configure(playerModel.strategy, playerSkills[playerIndex]);
            botPlayer.enabled = true;
            watchControls.Refresh();

            designerScreen.SetActive(false);
        }

        // A real person plays the level, and every attempt goes into the playtest log
        private void PlayLevel()
        {
            suggestions.Close();
            if (!HasGoal()) return;

            StopTest();
            botPlayer.enabled = false;
            playtest.Begin(level);

            designerScreen.SetActive(false);
        }

        // ---------- Studio ----------

        private void PublishLevel()
        {
            if (!HasGoal()) return;

            string blocker = studio.PublishBlocker();
            if (blocker != null)
            {
                ShowMessage(blocker);
                return;
            }

            StopTest();
            studio.Publish(level);
            ShowMessage("Design a level, then test it.");

            studio.Show();
        }

        private void BackToStudio()
        {
            StopTest();
            studio.Show();
        }

        private void ShowMoney()
        {
            titleText.text = "Level Designer   " + Dollars(studio.Money);
        }

        private static string Dollars(float amount)
        {
            return "$" + amount.ToString("0.#", CultureInfo.InvariantCulture);
        }

        // ---------- Showing and hiding this screen ----------

        // Opens the designer, from the studio or back from watching
        public void Show()
        {
            botPlayer.enabled = false;
            playtest.End();
            designerScreen.SetActive(true);

            // The grid is sized from its area, which only has a size once the screen is showing
            Canvas.ForceUpdateCanvases();
            RebuildGrid();
            ShowMoney();
        }

        public void Hide()
        {
            suggestions.Close();
            designerScreen.SetActive(false);
        }
    }
}

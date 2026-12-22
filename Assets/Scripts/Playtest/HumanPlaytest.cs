using System.Globalization;
using TMPro;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Designer;
using Match3Engine.Players;
using Match3Engine.View;

namespace Match3Engine.Playtest
{
    // A real person plays the level in place of a bot, and every attempt is written to the
    // playtest log. They are offered extra moves after a near miss and can say they would stop
    // playing, so the log measures the same things the player model predicts.
    public class HumanPlaytest : MonoBehaviour
    {
        [Header("Game")]
        [SerializeField] private GameController gameController;
        [SerializeField] private Systems.InputSystem swipeInput;
        [SerializeField] private WatchControls watchControls;
        [SerializeField] private PlayerModelSettings playerModel;
        [SerializeField] private LevelDesigner designer;

        [Header("Extra moves offer")]
        [SerializeField] private GameObject offerPanel;
        [SerializeField] private TMP_Text offerText;
        [SerializeField] private UnityEngine.UI.Button buyButton;
        [SerializeField] private UnityEngine.UI.Button declineButton;

        [Header("After losing")]
        [SerializeField] private UnityEngine.UI.Button giveUpButton;

        [Header("Turkish in a user test")]
        [SerializeField] private LevelHud hud;
        [SerializeField] private TMP_Text movesLabel;
        [SerializeField] private TMP_Text againLabel;
        [SerializeField] private TMP_Text botLabel;

        // The participants are Turkish, so during a user test the play screen is too.
        // The rest of the game, and a designer's own playtest, stay in English.
        private bool turkish;

        public bool IsActive { get; private set; }

        // Raised in a playtest session when the person is done with the level:
        // "won", "gave_up", or "max_attempts". Outside a session, giving up returns to the designer.
        public event System.Action<string> Finished;

        // True when this level was started by a playtest session rather than the designer
        private bool inSession;

        // In a playtest session, the number of lost attempts after which the level ends anyway
        private int maxAttempts;

        private LevelData level;
        private string session;
        private string levelKey;
        private string levelDescription;

        private int attempt;
        private int seenAttempts;
        private float attemptStart;
        private bool offered;
        private bool bought;
        private bool resolved;

        private void Awake()
        {
            buyButton.onClick.AddListener(Buy);
            declineButton.onClick.AddListener(Decline);
            giveUpButton.onClick.AddListener(GiveUp);

            offerPanel.SetActive(false);
            giveUpButton.gameObject.SetActive(false);
            swipeInput.enabled = false;
        }

        // Switches the play screen's fixed texts
        public void SetTurkish(bool on)
        {
            turkish = on;

            hud.WonText = on ? "Kazandın!" : "Level Complete!";
            hud.LostText = on ? "Hamlen bitti" : "Out of Moves";
            movesLabel.text = on ? "HAMLE" : "MOVES";
            againLabel.text = on ? "Tekrar dene" : "Play Again";
            LabelOf(giveUpButton).text = on ? "Burada bırakırdım" : "I'd stop playing here";
            LabelOf(buyButton).text = on ? "Satın al" : "Buy";
            LabelOf(declineButton).text = on ? "Hayır, istemem" : "No thanks";
        }

        private static TMP_Text LabelOf(UnityEngine.UI.Button button)
        {
            return button.GetComponentInChildren<TMP_Text>(true);
        }

        // Puts the level on screen for a person to play, as a new session. A session name groups the
        // attempts of one person on one level; without one, the time is used. maxAttemptsAllowed 0 means no limit.
        public void Begin(LevelData levelToPlay, string sessionName = null, int maxAttemptsAllowed = 0)
        {
            maxAttempts = maxAttemptsAllowed;
            inSession = sessionName != null;
            level = levelToPlay;

            string json = JsonUtility.ToJson(level);
            levelKey = PlaytestLog.KeyFor(json);
            levelDescription = PlaytestLog.Describe(level);
            PlaytestLog.SaveLevel(levelKey, json);

            session = sessionName ?? System.DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            attempt = 0;

            gameController.StartLevel(level);
            seenAttempts = gameController.AttemptsStarted;
            StartAttempt();

            swipeInput.enabled = true;
            gameController.ShowHints = true;
            watchControls.SetHumanMode(true);
            if (turkish) botLabel.text = "Taşları değiştirmek için kaydır.";
            IsActive = true;
        }

        // Called when leaving the play screen, however that happens
        public void End()
        {
            if (!IsActive) return;

            IsActive = false;
            swipeInput.enabled = false;
            gameController.ShowHints = false;
            offerPanel.SetActive(false);
            giveUpButton.gameObject.SetActive(false);
            watchControls.SetHumanMode(false);
        }

        private void StartAttempt()
        {
            attempt++;
            attemptStart = Time.time;
            offered = false;
            bought = false;
            resolved = false;
            giveUpButton.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!IsActive) return;

            // Play Again deals a new board, which is a new attempt
            if (gameController.AttemptsStarted != seenAttempts)
            {
                seenAttempts = gameController.AttemptsStarted;
                StartAttempt();
            }

            if (resolved || gameController.IsBusy || offerPanel.activeSelf) return;

            LevelProgress progress = gameController.Progress;
            if (progress == null || progress.State == LevelState.Playing) return;

            // A near miss: the one moment the game asks for money, exactly as in the player model
            if (progress.State == LevelState.Lost && !offered && progress.GoalProgress >= playerModel.nearMissProgress)
            {
                offered = true;
                string percent = (progress.GoalProgress * 100f).ToString("0", CultureInfo.InvariantCulture);
                string price = "$" + playerModel.extraMovesPrice.ToString("0.##", CultureInfo.InvariantCulture);
                offerText.text = turkish
                    ? "Çok yaklaştın! Hedefin %" + percent + " kadarını topladın.\n" + price + " karşılığında " + playerModel.extraMoves + " hamle daha alır mısın?"
                    : "So close! You collected " + percent + "% of the goal.\nBuy " + playerModel.extraMoves + " more moves for " + price + "?";
                offerPanel.SetActive(true);
                return;
            }

            Resolve(progress.State == LevelState.Won ? "won" : "lost");
        }

        private void Buy()
        {
            bought = true;
            offerPanel.SetActive(false);
            gameController.AddMoves(playerModel.extraMoves);
        }

        private void Decline()
        {
            // The next Update records the attempt as lost
            offerPanel.SetActive(false);
        }

        private void Resolve(string outcome)
        {
            resolved = true;

            LevelProgress progress = gameController.Progress;
            int movesGiven = level.moveLimit + (bought ? playerModel.extraMoves : 0);

            PlaytestLog.Append(new PlaytestRecord
            {
                time = System.DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                session = session,
                levelKey = levelKey,
                levelDescription = levelDescription,
                attempt = attempt,
                outcome = outcome,
                movesLeft = progress.MovesLeft,
                movesUsed = movesGiven - progress.MovesLeft,
                goalProgress = progress.GoalProgress,
                offered = offered,
                bought = bought,
                seconds = Time.time - attemptStart,
                device = PlaytestLog.Device
            });

            // After a loss the person chooses: try again, or say they would stop playing here
            if (outcome == "lost") giveUpButton.gameObject.SetActive(true);

            if (!inSession || Finished == null) return;
            if (outcome == "won") Finished("won");
            else if (maxAttempts > 0 && attempt >= maxAttempts) Finished("max_attempts");
        }

        private void GiveUp()
        {
            PlaytestLog.Append(new PlaytestRecord
            {
                time = System.DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                session = session,
                levelKey = levelKey,
                levelDescription = levelDescription,
                attempt = attempt,
                outcome = "gave_up",
                goalProgress = gameController.Progress.GoalProgress,
                movesLeft = gameController.Progress.MovesLeft,
                device = PlaytestLog.Device
            });

            if (inSession && Finished != null) Finished("gave_up");
            else designer.Show();
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Studio;

namespace Match3Engine.Playtest
{
    // A ready-made playtest for one participant: the same set of test levels for everyone, in an order
    // that rotates from one participant to the next, with two survey questions after each level.
    // Hand the device over after pressing Start playtest; nothing else needs touching.
    public class PlaytestSession : MonoBehaviour
    {
        [Header("Game")]
        [SerializeField] private HumanPlaytest playtest;
        [SerializeField] private StudioScreen studio;
        [Tooltip("The play screen's Edit button, hidden so a participant cannot wander into the designer.")]
        [SerializeField] private GameObject editButton;

        [Header("Test")]
        [Tooltip("Every participant plays all of these. The order rotates per participant to balance out learning.")]
        [SerializeField] private LevelData[] testLevels;
        [Tooltip("After this many lost attempts on one level, it ends and the survey comes up.")]
        [SerializeField] private int maxAttemptsPerLevel = 5;

        [Header("Screens")]
        [SerializeField] private UnityEngine.UI.Button openButton;
        [SerializeField] private GameObject introPanel;
        [SerializeField] private TMP_Text introText;
        [SerializeField] private UnityEngine.UI.Button startButton;

        [SerializeField] private GameObject surveyPanel;
        [SerializeField] private TMP_Text surveyTitle;
        [Tooltip("Five buttons, 1 to 5, for 'How hard was it?'")]
        [SerializeField] private UnityEngine.UI.Button[] difficultyButtons;
        [Tooltip("Five buttons, 1 to 5, for 'How much fun was it?'")]
        [SerializeField] private UnityEngine.UI.Button[] funButtons;
        [SerializeField] private UnityEngine.UI.Button nextButton;

        [SerializeField] private GameObject thanksPanel;
        [SerializeField] private TMP_Text thanksText;
        [Tooltip("Saves the participant's answers as one file; in a browser build, as a download to send back.")]
        [SerializeField] private UnityEngine.UI.Button saveButton;
        [SerializeField] private UnityEngine.UI.Button finishButton;

        [SerializeField] private Color answerColor = Color.white;
        [SerializeField] private Color chosenColor = new Color(1f, 0.85f, 0.3f);

        private int participant;

        // The participant number plus a few random letters, so that two people who are both
        // "participant 1" in their own browsers still get separate sessions in the merged data
        private string participantTag;
        private List<LevelData> order = new List<LevelData>();
        private int current;
        private string currentOutcome;
        private int difficulty;
        private int fun;

        private void Awake()
        {
            openButton.onClick.AddListener(Open);
            startButton.onClick.AddListener(PlayNext);
            nextButton.onClick.AddListener(SubmitSurvey);
            finishButton.onClick.AddListener(Close);
            saveButton.onClick.AddListener(() => PlaytestExport.Save(participantTag));
#if UNITY_WEBGL && !UNITY_EDITOR
            // In a browser the file leaves the device, so the button says so
            TMP_Text saveLabel = saveButton.GetComponentInChildren<TMP_Text>();
            if (saveLabel != null) saveLabel.text = "Send my answers";
#endif

            for (int i = 0; i < difficultyButtons.Length; i++)
            {
                int value = i + 1;
                difficultyButtons[i].onClick.AddListener(() => { difficulty = value; ShowAnswers(); });
            }
            for (int i = 0; i < funButtons.Length; i++)
            {
                int value = i + 1;
                funButtons[i].onClick.AddListener(() => { fun = value; ShowAnswers(); });
            }

            playtest.Finished += OnLevelFinished;

            introPanel.SetActive(false);
            surveyPanel.SetActive(false);
            thanksPanel.SetActive(false);
        }

        // The order participant n plays the levels in: the list turned round by n - 1 places,
        // so each level is played first, second, third... equally often across participants
        public static List<T> OrderFor<T>(IList<T> levels, int participantNumber)
        {
            List<T> rotated = new List<T>();
            int shift = levels.Count > 0 ? (participantNumber - 1) % levels.Count : 0;

            for (int i = 0; i < levels.Count; i++) rotated.Add(levels[(i + shift) % levels.Count]);
            return rotated;
        }

        private void Open()
        {
            if (testLevels == null || testLevels.Length == 0) return;

#if UNITY_WEBGL && !UNITY_EDITOR
            bool ownDevice = true;
#else
            bool ownDevice = false;
#endif
            participant = ChooseParticipant(ParticipantFromAddress(Application.absoluteURL), ownDevice, new System.Random());
            participantTag = "P" + participant.ToString("00", CultureInfo.InvariantCulture) + "-" + System.Guid.NewGuid().ToString("N").Substring(0, 4);
            order = OrderFor(testLevels, participant);
            current = 0;

            studio.HideAll();
            introText.text = "Participant " + participant + "\n\n"
                + "You will play " + order.Count + " short levels.\n"
                + "Swipe to swap two tiles. Tap a rocket, TNT or colour ball to fire it.\n"
                + "Collect what the top bar asks for before the moves run out.\n\n"
                + "After each level there are two quick questions.";
            introPanel.SetActive(true);
        }

        private void PlayNext()
        {
            introPanel.SetActive(false);
            surveyPanel.SetActive(false);

            if (current >= order.Count)
            {
                playtest.End();
                editButton.SetActive(true);
#if UNITY_WEBGL && !UNITY_EDITOR
                thanksText.text = PlaytestExport.SendsAutomatically
                    ? "That was the last level.\n\nYour answers have been sent. You can close this page."
                    : PlaytestExport.OnTouchDevice
                        ? "That was the last level.\n\nPlease press Send my answers and send the file with WhatsApp or Mail."
                        : "That was the last level.\n\nPlease press Send my answers and send the downloaded file back.";
                // With automatic sending the file is only a spare copy
                saveButton.gameObject.SetActive(!PlaytestExport.SendsAutomatically);
#else
                thanksText.text = "That was the last level.\n\nYour answers are saved on this computer.";
#endif
                thanksPanel.SetActive(true);
                return;
            }

            editButton.SetActive(false);
            playtest.Begin(order[current], SessionName(), maxAttemptsPerLevel);
        }

        private void OnLevelFinished(string outcome)
        {
            // Only levels started by this session count; a designer's own playtest is left alone
            if (order.Count == 0 || current >= order.Count) return;

            currentOutcome = outcome;
            StartCoroutine(ShowSurveyAfterAMoment());
        }

        // A short pause, so a win's banner and confetti are seen before the questions
        private IEnumerator ShowSurveyAfterAMoment()
        {
            yield return new WaitForSecondsRealtime(currentOutcome == "won" ? 1.5f : 0.3f);

            playtest.End();
            difficulty = 0;
            fun = 0;
            surveyTitle.text = "Level " + (current + 1) + " of " + order.Count;
            ShowAnswers();
            surveyPanel.SetActive(true);
        }

        private void ShowAnswers()
        {
            for (int i = 0; i < difficultyButtons.Length; i++)
                difficultyButtons[i].image.color = i + 1 == difficulty ? chosenColor : answerColor;
            for (int i = 0; i < funButtons.Length; i++)
                funButtons[i].image.color = i + 1 == fun ? chosenColor : answerColor;

            nextButton.interactable = difficulty > 0 && fun > 0;
        }

        private void SubmitSurvey()
        {
            if (difficulty == 0 || fun == 0) return;

            LevelData level = order[current];
            PlaytestLog.AppendSurvey(new SurveyRecord
            {
                time = System.DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                participant = participant,
                session = SessionName(),
                levelKey = PlaytestLog.KeyFor(JsonUtility.ToJson(level)),
                levelDescription = PlaytestLog.Describe(level),
                position = current + 1,
                outcome = currentOutcome,
                difficulty = difficulty,
                fun = fun
            });
            PlaytestExport.Submit();

            current++;
            PlayNext();
        }

        private string SessionName()
        {
            return participantTag + "-" + (current + 1);
        }

        // Which participant number to use. A number in the link wins. In a browser everyone plays on their
        // own device from the same link, so a device-local counter would make every one of them
        // participant 1; a random number instead spreads people evenly over the level orders. On a
        // shared computer, where people take turns, the counter keeps the orders in strict rotation.
        public static int ChooseParticipant(int fromLink, bool ownDevice, System.Random random)
        {
            if (fromLink > 0) return fromLink;
            return ownDevice ? random.Next(1, 10000) : PlaytestLog.NextParticipant();
        }

        // A browser build can be given its participant number in the link, e.g. ...index.html?p=7,
        // which keeps the level order balanced across people who each play in their own browser
        public static int ParticipantFromAddress(string address)
        {
            if (string.IsNullOrEmpty(address)) return 0;

            int query = address.IndexOf('?');
            if (query < 0) return 0;

            foreach (string pair in address.Substring(query + 1).Split('&'))
            {
                if (!pair.StartsWith("p=")) continue;

                int number;
                if (int.TryParse(pair.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number > 0) return number;
            }

            return 0;
        }

        private void Close()
        {
            thanksPanel.SetActive(false);
            order.Clear();
            studio.Show();
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Players;

namespace Match3Engine.Designer
{
    // The suggestions overlay: tries variations of the level on the simulated players, then offers
    // the best few with their numbers next to the level's own, each with an Apply button.
    public class SuggestionPanel : MonoBehaviour
    {
        [SerializeField] private LevelDesigner designer;
        [SerializeField] private PlayerModelSettings playerModel;
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text statusText;

        [Tooltip("One per suggestion slot, top to bottom.")]
        [SerializeField] private GameObject[] cards;
        [SerializeField] private TMP_Text[] cardTexts;
        [SerializeField] private UnityEngine.UI.Button[] applyButtons;
        [SerializeField] private UnityEngine.UI.Button closeButton;

        [Tooltip("Players per variation. Fewer than a full test, as there are many variations to try.")]
        [SerializeField] private int playersPerVariant = 150;

        private Coroutine runRoutine;
        private AdvisorRun run;
        private readonly List<LevelVariant> shown = new List<LevelVariant>();

        private static readonly CultureInfo culture = CultureInfo.InvariantCulture;

        private void Awake()
        {
            closeButton.onClick.AddListener(Close);
            for (int i = 0; i < applyButtons.Length; i++)
            {
                int slot = i;
                applyButtons[i].onClick.AddListener(() => Apply(slot));
            }
            panel.SetActive(false);
        }

        public bool IsOpen => panel.activeSelf;

        // Starts trying variations of this level. The level is copied, so editing it meanwhile is safe.
        public void Open(LevelData level)
        {
            Close();
            panel.SetActive(true);
            foreach (GameObject card in cards) card.SetActive(false);

            run = new AdvisorRun(level, playerModel, playersPerVariant);
            runRoutine = StartCoroutine(RunRoutine());
        }

        private IEnumerator RunRoutine()
        {
            System.Diagnostics.Stopwatch frameTimer = System.Diagnostics.Stopwatch.StartNew();

            while (!run.IsDone)
            {
                run.Step();

                if (frameTimer.ElapsedMilliseconds > 12)
                {
                    statusText.text = "Trying " + (run.Variants.Count - 1) + " variations on " + playersPerVariant + " players... "
                        + (run.StepsDone * 100 / run.TotalSteps) + "%";
                    yield return null;
                    frameTimer.Restart();
                }
            }

            runRoutine = null;
            ShowResults();
        }

        private void ShowResults()
        {
            LevelVariant current = run.Variants[0];
            shown.Clear();
            shown.AddRange(LevelAdvisor.Best(run.Variants, cards.Length));

            statusText.text = shown.Count == 0
                ? "None of the " + (run.Variants.Count - 1) + " variations did better than the level as it is.\nNow: " + Numbers(current.report)
                : "Now: " + Numbers(current.report) + "\nRanked by revenue, minus a cost for every player lost.";

            for (int i = 0; i < cards.Length; i++)
            {
                bool used = i < shown.Count;
                cards[i].SetActive(used);
                if (!used) continue;

                cardTexts[i].text = "<b>" + shown[i].description + "</b>\n" + Numbers(shown[i].report);
            }

            // Only the suggestions on screen are kept; the rest of the copies go
            run.Release(shown);
        }

        private static string Numbers(LevelReport report)
        {
            return "Revenue " + report.RevenuePer100Players.ToString("0.0", culture)
                + "   Lost " + (report.QuitRate * 100f).ToString("0", culture) + "%"
                + "   First try " + (report.FirstAttemptPassRate * 100f).ToString("0", culture) + "%";
        }

        private void Apply(int slot)
        {
            if (slot >= shown.Count) return;

            designer.ApplySuggestion(shown[slot].level, shown[slot].report, shown[slot].description);
            Close();
        }

        public void Close()
        {
            if (runRoutine != null)
            {
                StopCoroutine(runRoutine);
                runRoutine = null;
                run.Release(null);
            }
            else
            {
                foreach (LevelVariant variant in shown) LevelAdvisor.Discard(variant.level);
            }

            shown.Clear();
            run = null;
            panel.SetActive(false);
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.View
{
    // Shows the moves left, the goals and the final result of the level
    public class LevelHud : MonoBehaviour
    {
        [SerializeField] private TMP_Text movesText;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private TMP_Text resultText;

        [Header("Goals")]
        [Tooltip("Holds one item per goal, laid out by its layout group.")]
        [SerializeField] private RectTransform goalsContainer;

        [Tooltip("Inactive template with children Icon (Image), Count (text) and Check (Image).")]
        [SerializeField] private GameObject goalTemplate;

        [Header("Moves")]
        [SerializeField] private Color movesColor = Color.white;
        [SerializeField] private Color lowMovesColor = new Color(1f, 0.35f, 0.3f);
        [SerializeField] private int lowMovesWarning = 3;

        [Header("Result")]
        [Tooltip("Scales in when the level ends. Usually the result text's own object.")]
        [SerializeField] private RectTransform resultBanner;

        // What the banner says, so a user test can show it in the participants' language
        public string WonText { get; set; } = "Level Complete!";
        public string LostText { get; set; } = "Out of Moves";

        private class GoalItem
        {
            public TileType type;
            public GameObject root;
            public TMP_Text count;
            public GameObject check;
            public int shown = -1;
        }

        private readonly List<GoalItem> goalItems = new List<GoalItem>();
        private System.Func<TileType, Sprite> spriteFor;
        private LevelState shownState = LevelState.Playing;
        private Coroutine movesPulse;

        // Gives the HUD the tile pictures, so goals can be shown as icons
        public void Bind(System.Func<TileType, Sprite> getSprite)
        {
            spriteFor = getSprite;
        }

        // My controller calls this whenever the moves, goals or state change
        public void Refresh(LevelProgress progress)
        {
            ShowMoves(progress);
            ShowGoals(progress);
            ShowResult(progress);
        }

        private void ShowMoves(LevelProgress progress)
        {
            movesText.text = progress.MovesLeft.ToString();

            bool low = progress.State == LevelState.Playing && progress.MovesLeft <= lowMovesWarning;
            movesText.color = low ? lowMovesColor : movesColor;

            if (low && movesPulse == null && isActiveAndEnabled) movesPulse = StartCoroutine(PulseMoves());
        }

        // Running low: the number throbs until the level ends or moves are added
        private IEnumerator PulseMoves()
        {
            Transform target = movesText.transform;
            while (movesText.color == lowMovesColor)
            {
                yield return Ease.Tween(0.35f, t => target.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(t * Mathf.PI)), t => t);
            }
            target.localScale = Vector3.one;
            movesPulse = null;
        }

        private void ShowGoals(LevelProgress progress)
        {
            if (!GoalsMatch(progress)) BuildGoals(progress);

            foreach (GoalItem item in goalItems)
            {
                int remaining = progress.GetRemaining(item.type);

                item.count.text = remaining.ToString();
                item.count.gameObject.SetActive(remaining > 0);
                item.check.SetActive(remaining <= 0);

                // A goal that just went down gets a little punch
                if (item.shown >= 0 && remaining < item.shown && isActiveAndEnabled)
                {
                    Transform icon = item.root.transform;
                    StartCoroutine(Ease.Tween(0.25f, t => icon.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(t * Mathf.PI)), t => t));
                }
                item.shown = remaining;
            }
        }

        private bool GoalsMatch(LevelProgress progress)
        {
            if (goalItems.Count != progress.Goals.Count) return false;

            for (int i = 0; i < goalItems.Count; i++)
                if (goalItems[i].type != progress.Goals[i].type) return false;

            return true;
        }

        private void BuildGoals(LevelProgress progress)
        {
            foreach (GoalItem old in goalItems) Destroy(old.root);
            goalItems.Clear();

            foreach (LevelGoal goal in progress.Goals)
            {
                GameObject root = Instantiate(goalTemplate, goalsContainer);
                root.name = goal.type + "Goal";
                root.SetActive(true);

                UnityEngine.UI.Image icon = root.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
                icon.sprite = spriteFor != null ? spriteFor(goal.type) : null;
                icon.preserveAspect = true;

                goalItems.Add(new GoalItem
                {
                    type = goal.type,
                    root = root,
                    count = root.transform.Find("Count").GetComponent<TMP_Text>(),
                    check = root.transform.Find("Check").gameObject
                });
            }
        }

        private void ShowResult(LevelProgress progress)
        {
            bool ended = progress.State != LevelState.Playing;
            resultPanel.SetActive(ended);

            if (progress.State == LevelState.Won) resultText.text = WonText;
            else if (progress.State == LevelState.Lost) resultText.text = LostText;

            // The banner pops in once, the moment the level ends
            if (ended && shownState == LevelState.Playing && resultBanner != null && isActiveAndEnabled)
            {
                StartCoroutine(Ease.Tween(0.4f, t => resultBanner.localScale = Vector3.one * t, Ease.OutBack));
            }
            shownState = progress.State;
        }
    }
}

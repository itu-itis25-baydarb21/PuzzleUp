using UnityEngine;

namespace Match3Engine.Studio
{
    // The rules of running the studio. These are meant to be tuned.
    [CreateAssetMenu(fileName = "Studio", menuName = "Puzzle Up/Studio Settings")]
    public class StudioSettings : ScriptableObject
    {
        [Header("Money")]
        [Min(0f)] public float startingMoney = 30f;

        [Tooltip("Paid every time a level is tested in the designer.")]
        [Min(0f)] public float testCost = 3f;

        [Tooltip("Paid every time the designer asks for suggestions, which tries many variations of the level.")]
        [Min(0f)] public float suggestCost = 6f;

        [Tooltip("Paid to add a level to the game.")]
        [Min(0f)] public float publishCost = 10f;

        [Tooltip("Earned each time any player starts any level, on top of what players buy.")]
        [Min(0f)] public float adIncomePerLevelPlayed = 0.02f;

        [Tooltip("Paid every month to keep the studio running: servers, staff, rent.")]
        [Min(0f)] public float runningCost = 4f;

        [Tooltip("How much the monthly running cost goes up each month, as the studio grows.")]
        [Min(0f)] public float runningCostGrowth = 1f;

        [Header("Goal")]
        [Tooltip("The studio wins by having this much money at the end of a month...")]
        [Min(0f)] public float goalMoney = 150f;
        [Tooltip("...no later than the end of this month.")]
        [Min(1)] public int goalMonth = 12;

        [Header("Players")]
        [Tooltip("How many new players arrive in the first month.")]
        [Min(1)] public int startingCohort = 200;
        [Min(1)] public int minCohort = 50;
        [Min(1)] public int maxCohort = 600;

        [Tooltip("Next month's arrivals are this month's times a factor between these two, set by how many players stayed to the end.")]
        [Min(0f)] public float growthWhenEveryoneQuits = 0.6f;
        [Min(0f)] public float growthWhenEveryoneStays = 1.4f;

        [Tooltip("Players who finished every level wait for new ones. In a month with no new level, this share of them gives up waiting.")]
        [Range(0f, 1f)] public float waitingChurn = 0.5f;

        [Header("Game")]
        [Min(1)] public int maxLevels = 15;

        // The running cost of a given month: month 1 pays the base, each later month a little more
        public float RunningCostFor(int month)
        {
            return runningCost + runningCostGrowth * Mathf.Max(0, month - 1);
        }

        // Word of mouth: a game that keeps its players brings in more of them next month
        public int NextCohort(int current, float retention)
        {
            float growth = Mathf.Lerp(growthWhenEveryoneQuits, growthWhenEveryoneStays, Mathf.Clamp01(retention));
            return Mathf.Clamp(Mathf.RoundToInt(current * growth), minCohort, maxCohort);
        }
    }
}

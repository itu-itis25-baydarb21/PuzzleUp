using System.Collections.Generic;
using Match3Engine.Players;

namespace Match3Engine.Studio
{
    // How one published level did last month
    [System.Serializable]
    public class LevelStats
    {
        public int players;
        public int passed;
        public int quit;
        public float revenue;
    }

    // Everything about the studio that is saved between sessions. Plain data plus its rules.
    [System.Serializable]
    public class StudioState
    {
        public float money;
        public int month = 1;

        // New players arriving this month
        public int cohortSize;

        // The published levels in order, each stored as JSON
        public List<string> levels = new List<string>();

        // Last month's result. Levels published since then have no entry yet.
        public bool hasRun;
        public List<LevelStats> lastStats = new List<LevelStats>();
        public int lastStarted;
        public int lastFinished;
        public float lastSales;
        public float lastAdIncome;
        public float lastRunningCost;

        // Players who finished every level and are waiting for new ones. They have played the
        // first levelsPlayedByWaiting levels; when more exist they come back for those alone.
        public int waitingPlayers;
        public int levelsPlayedByWaiting;

        // Last month's returning players: how many came back, how many of those are still waiting
        // for more, and how many gave up waiting because nothing new came out
        public int lastReturned;
        public int lastReturnedFinished;
        public int lastStoppedWaiting;

        // Money went below zero at the end of a month. Only a reset helps then.
        public bool bankrupt;

        // Whether the goal (rules.goalMoney by rules.goalMonth) has been reached
        public bool goalReached;

        public static StudioState CreateNew(StudioSettings rules)
        {
            StudioState state = new StudioState();
            state.money = rules.startingMoney;
            state.cohortSize = rules.startingCohort;
            return state;
        }

        // The goal is lost once its month is over without it being reached
        public bool GoalMissed(StudioSettings rules)
        {
            return !goalReached && month > rules.goalMonth;
        }

        // The levels players waiting for new content would come back for this month: from the first
        // they have not played to the end of the game. Empty if nothing new has been published.
        public int FirstNewLevelForWaiting => levelsPlayedByWaiting;
        public bool HasNewLevelsForWaiting => waitingPlayers > 0 && levels.Count > levelsPlayedByWaiting;

        public bool TrySpend(float cost)
        {
            if (money < cost) return false;

            money -= cost;
            return true;
        }

        // Why a level cannot be published right now, or null if it can
        public string PublishBlocker(StudioSettings rules)
        {
            if (levels.Count >= rules.maxLevels) return "Your game already has " + rules.maxLevels + " levels.";
            if (money < rules.publishCost) return "Not enough money to publish.";
            return null;
        }

        public bool Publish(string levelJson, StudioSettings rules)
        {
            if (PublishBlocker(rules) != null) return false;

            money -= rules.publishCost;
            levels.Add(levelJson);
            return true;
        }

        // Books a month that has been played: income, last month's numbers, and next month's arrivals.
        // returning is what the waiting players did on the new levels, or null if none came back.
        public void ApplyMonth(CohortReport report, StudioSettings rules, CohortReport returning = null)
        {
            lastStats.Clear();
            foreach (LevelReport level in report.levels)
            {
                lastStats.Add(new LevelStats
                {
                    players = level.players,
                    passed = level.passed,
                    quit = level.quit,
                    revenue = level.revenue
                });
            }

            hasRun = true;
            lastStarted = report.started;
            lastFinished = report.finished;
            lastSales = report.Revenue;
            lastAdIncome = report.LevelsPlayed * rules.adIncomePerLevelPlayed;

            // Returning players: they pay and watch ads like anyone else
            lastReturned = 0;
            lastReturnedFinished = 0;
            lastStoppedWaiting = 0;
            int stillWaiting;

            if (returning != null)
            {
                lastReturned = returning.started;
                lastReturnedFinished = returning.finished;
                lastSales += returning.Revenue;
                lastAdIncome += returning.LevelsPlayed * rules.adIncomePerLevelPlayed;
                stillWaiting = returning.finished;
            }
            else
            {
                // Nothing new to play: some of the waiting players drift away
                lastStoppedWaiting = UnityEngine.Mathf.RoundToInt(waitingPlayers * rules.waitingChurn);
                stillWaiting = waitingPlayers - lastStoppedWaiting;
            }

            // Everyone waiting now has played every level in the game
            waitingPlayers = stillWaiting + report.finished;
            levelsPlayedByWaiting = levels.Count;

            lastRunningCost = rules.RunningCostFor(month);
            money += lastSales + lastAdIncome - lastRunningCost;

            if (money < 0f) bankrupt = true;
            if (!goalReached && month <= rules.goalMonth && money >= rules.goalMoney) goalReached = true;

            cohortSize = rules.NextCohort(cohortSize, report.Retention);
            month++;
        }
    }
}

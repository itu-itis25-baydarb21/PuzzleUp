using System.Collections.Generic;
using System.Text.RegularExpressions;
using Match3Engine.Simulation;

namespace Match3Engine.Playtest
{
    // What real people did on one level, in the same terms as the player model's LevelReport
    public class HumanSummary
    {
        public string levelKey;
        public string levelDescription;

        // Each session counts as one player
        public int players;

        public int passed;
        public int passedOnFirstAttempt;
        public int attemptsByPassers;

        // Players who said they would stop playing, and players who simply left without
        // either winning or saying so (the test ended, not the player's patience)
        public int gaveUp;
        public int unfinished;

        public int attempts;
        public int failedAttempts;
        public int nearMisses;
        public int offers;
        public int purchases;

        public float FirstAttemptPassRate => players > 0 ? (float)passedOnFirstAttempt / players : 0f;
        public float PassRate => players > 0 ? (float)passed / players : 0f;
        public float GiveUpRate => players > 0 ? (float)gaveUp / players : 0f;
        public float AverageAttemptsToPass => passed > 0 ? (float)attemptsByPassers / passed : 0f;
        public float NearMissShare => failedAttempts > 0 ? (float)nearMisses / failedAttempts : 0f;
        public float BuyRate => offers > 0 ? (float)purchases / offers : 0f;
    }

    // What participants answered about one level
    public class SurveySummary
    {
        public string levelKey;
        public string levelDescription;
        public List<float> difficulty = new List<float>();

        // Only the answers of people who were asked that question, so either can be empty
        public List<float> fun = new List<float>();
        public List<float> playAgain = new List<float>();

        public int Answers => difficulty.Count;
    }

    public static class PlaytestAnalysis
    {
        // Only the attempts made inside a user test. Its sessions are named after the participant
        // ("P2545-b1a7-1"); a level played from the designer has the time instead ("20261221-232646").
        // Someone who tries a level in the designer and then again in the test would otherwise be
        // counted as two people, and their practice as a stranger's first try.
        public static List<PlaytestRecord> UserTestOnly(List<PlaytestRecord> records)
        {
            return records.FindAll(record => Regex.IsMatch(record.session ?? "", @"^P\d+-"));
        }

        // Only the attempts played under today's rules. The bots always play by those, and the same level is
        // easier or harder under others.
        public static List<PlaytestRecord> CurrentRulesOnly(List<PlaytestRecord> records)
        {
            return records.FindAll(record => record.rules == GameSimulation.RulesVersion);
        }

        // Only the first time each level was played in each browser. Someone who opens the test again already
        // knows the level, and would count as a second person. Rows without a device are all kept.
        public static List<PlaytestRecord> FirstPlaysOnly(List<PlaytestRecord> records)
        {
            Dictionary<string, PlaytestRecord> first = new Dictionary<string, PlaytestRecord>();
            foreach (PlaytestRecord record in records)
            {
                if (string.IsNullOrEmpty(record.device)) continue;

                string key = record.device + "|" + record.levelKey;
                PlaytestRecord earliest;
                if (!first.TryGetValue(key, out earliest) || string.CompareOrdinal(record.time, earliest.time) < 0) first[key] = record;
            }

            return records.FindAll(record => string.IsNullOrEmpty(record.device) || first[record.device + "|" + record.levelKey].session == record.session);
        }

        // The answers given about those attempts
        public static List<SurveyRecord> SurveysOf(List<PlaytestRecord> records, List<SurveyRecord> surveys)
        {
            HashSet<string> sessions = new HashSet<string>();
            foreach (PlaytestRecord record in records) sessions.Add(record.session);
            return surveys.FindAll(survey => sessions.Contains(survey.session));
        }

        // Groups survey answers by level
        public static List<SurveySummary> SummarizeSurveys(List<SurveyRecord> records)
        {
            Dictionary<string, SurveySummary> byLevel = new Dictionary<string, SurveySummary>();
            List<SurveySummary> summaries = new List<SurveySummary>();

            foreach (SurveyRecord record in records)
            {
                SurveySummary summary;
                if (!byLevel.TryGetValue(record.levelKey, out summary))
                {
                    summary = new SurveySummary { levelKey = record.levelKey, levelDescription = record.levelDescription };
                    byLevel[record.levelKey] = summary;
                    summaries.Add(summary);
                }

                summary.difficulty.Add(record.difficulty);
                if (record.fun > 0) summary.fun.Add(record.fun);
                if (record.playAgain > 0) summary.playAgain.Add(record.playAgain);
            }

            return summaries;
        }

        // Groups the log by level, then by session, and counts what happened
        public static List<HumanSummary> Summarize(List<PlaytestRecord> records, float nearMissProgress)
        {
            Dictionary<string, HumanSummary> byLevel = new Dictionary<string, HumanSummary>();
            Dictionary<string, List<PlaytestRecord>> bySession = new Dictionary<string, List<PlaytestRecord>>();
            List<string> order = new List<string>();

            foreach (PlaytestRecord record in records)
            {
                string sessionKey = record.levelKey + "|" + record.session;
                List<PlaytestRecord> session;
                if (!bySession.TryGetValue(sessionKey, out session))
                {
                    session = new List<PlaytestRecord>();
                    bySession[sessionKey] = session;
                    order.Add(sessionKey);
                }
                session.Add(record);
            }

            List<HumanSummary> summaries = new List<HumanSummary>();

            foreach (string sessionKey in order)
            {
                List<PlaytestRecord> session = bySession[sessionKey];
                PlaytestRecord first = session[0];

                HumanSummary summary;
                if (!byLevel.TryGetValue(first.levelKey, out summary))
                {
                    summary = new HumanSummary { levelKey = first.levelKey, levelDescription = first.levelDescription };
                    byLevel[first.levelKey] = summary;
                    summaries.Add(summary);
                }

                summary.players++;

                int wonOnAttempt = 0;
                bool gaveUp = false;

                foreach (PlaytestRecord record in session)
                {
                    if (record.outcome == "gave_up")
                    {
                        gaveUp = true;
                        continue;
                    }

                    summary.attempts++;
                    if (record.offered) summary.offers++;
                    if (record.bought) summary.purchases++;

                    if (record.outcome == "won")
                    {
                        if (wonOnAttempt == 0) wonOnAttempt = record.attempt;
                    }
                    else
                    {
                        summary.failedAttempts++;
                        if (record.goalProgress >= nearMissProgress) summary.nearMisses++;
                    }
                }

                if (wonOnAttempt > 0)
                {
                    summary.passed++;
                    summary.attemptsByPassers += wonOnAttempt;
                    if (wonOnAttempt == 1) summary.passedOnFirstAttempt++;
                }
                else if (gaveUp) summary.gaveUp++;
                else summary.unfinished++;
            }

            return summaries;
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Match3Engine.AI;
using Match3Engine.Core;
using Match3Engine.Players;
using Match3Engine.Playtest;

namespace Match3Engine.EditorTools
{
    // Puzzle Up > Playtest Report: puts what real people did next to what the player model
    // predicts for the same levels, and writes it to Playtests/PlaytestReport.md.
    public static class PlaytestReportMenu
    {
        private const string settingsPath = "Assets/Settings/PlayerModel.asset";
        private const string outputFolder = "Playtests";
        private const int skillSearchGames = 300;
        private const int minPlayersForSkill = 3;

        private static readonly CultureInfo culture = CultureInfo.InvariantCulture;

        [MenuItem("Puzzle Up/Playtest Report")]
        private static void WriteReport()
        {
            List<PlaytestRecord> records = PlaytestLog.ReadAll(PlaytestLog.AttemptsPath);
            if (records.Count == 0)
            {
                Debug.LogWarning("Playtest Report: no playtests yet. Use 'Play it yourself' in the designer first. Looked in " + PlaytestLog.AttemptsPath);
                return;
            }

            PlayerModelSettings settings = AssetDatabase.LoadAssetAtPath<PlayerModelSettings>(settingsPath);
            bool usingDefaults = settings == null;
            if (usingDefaults) settings = ScriptableObject.CreateInstance<PlayerModelSettings>();

            List<HumanSummary> summaries = PlaytestAnalysis.Summarize(records, settings.nearMissProgress);

            StringBuilder report = new StringBuilder();
            report.AppendLine("# Playtest report");
            report.AppendLine();
            report.AppendLine("Generated " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm", culture) + " from " + records.Count + " logged rows.");
            report.AppendLine("Each person-and-level session counts as one player. The model column is " + settings.populationSize + " simulated players on the same level.");
            report.AppendLine();
            report.AppendLine("**Read with care:** with a handful of people, a difference of one player moves these percentages a lot. Buying and quitting were stated choices with no real money involved.");
            report.AppendLine();

            try
            {
                for (int i = 0; i < summaries.Count; i++)
                {
                    HumanSummary human = summaries[i];
                    EditorUtility.DisplayProgressBar("Playtest Report", human.levelDescription, (float)i / summaries.Count);

                    report.AppendLine("## " + human.levelDescription);
                    report.AppendLine();

                    LevelData level = LoadLevel(human.levelKey);
                    if (level == null)
                    {
                        report.AppendLine("_The level file for this playtest is missing, so there is no model comparison._");
                        report.AppendLine();
                        AppendHumanOnly(report, human);
                        continue;
                    }

                    LevelReport model = LevelAnalyzer.Run(level, settings);

                    report.AppendLine("| | Real players | Player model |");
                    report.AppendLine("|---|---|---|");
                    report.AppendLine("| Players | " + human.players + " | " + model.players + " |");
                    report.AppendLine("| First-try pass | " + Percent(human.FirstAttemptPassRate) + " | " + Percent(model.FirstAttemptPassRate) + " |");
                    report.AppendLine("| Eventually passed | " + Percent(human.PassRate) + " | " + Percent(model.PassRate) + " |");
                    report.AppendLine("| Attempts to pass | " + Attempts(human.passed, human.AverageAttemptsToPass) + " | " + Attempts(model.passed, model.AverageAttemptsToPass) + " |");
                    report.AppendLine("| Near misses (of failed attempts) | " + Percent(human.NearMissShare) + " | " + Percent(model.NearMissShare) + " |");
                    report.AppendLine("| Bought extra moves when offered | " + Percent(human.BuyRate) + " (" + human.purchases + " of " + human.offers + ") | " + Percent(model.BuyRate) + " |");
                    report.AppendLine("| Gave up / quit | " + Percent(human.GiveUpRate) + " | " + Percent(model.QuitRate) + " |");
                    if (human.unfinished > 0)
                        report.AppendLine("| Left without finishing or giving up | " + human.unfinished + " | — |");
                    report.AppendLine();
                    // With almost no players, or nobody passing, any matching skill would be noise
                    if (human.players >= minPlayersForSkill && human.passedOnFirstAttempt > 0 && human.passedOnFirstAttempt < human.players)
                    {
                        float matchingSkill = FindMatchingSkill(level, settings, human.FirstAttemptPassRate);
                        report.AppendLine("A " + settings.strategy + " bot passes this level on the first try as often as these players did at **skill " + matchingSkill.ToString("0.0", culture) + "** (the model's crowd averages " + settings.skillAverage.ToString("0.0", culture) + ").");
                    }
                    else
                    {
                        report.AppendLine("_No bot skill estimate: it needs at least " + minPlayersForSkill + " players, with some but not all passing first try._");
                    }
                    report.AppendLine();

                    Object.DestroyImmediate(level);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (usingDefaults) Object.DestroyImmediate(settings);
            }

            // Kept inside the project so it can be committed and shown
            Directory.CreateDirectory(outputFolder);
            string reportPath = Path.Combine(outputFolder, "PlaytestReport.md");
            File.WriteAllText(reportPath, report.ToString());
            File.Copy(PlaytestLog.AttemptsPath, Path.Combine(outputFolder, "attempts.csv"), true);

            Debug.Log(report.ToString());
            Debug.Log("Playtest report written to " + Path.GetFullPath(reportPath));
        }

        [MenuItem("Puzzle Up/Open Playtest Data Folder")]
        private static void OpenDataFolder()
        {
            Directory.CreateDirectory(PlaytestLog.Folder);
            EditorUtility.RevealInFinder(PlaytestLog.AttemptsPath);
        }

        private static LevelData LoadLevel(string key)
        {
            string path = PlaytestLog.LevelPath(key);
            if (!File.Exists(path)) return null;

            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(path), level);
            return level;
        }

        // The bot skill whose first-try pass rate is closest to the people's
        private static float FindMatchingSkill(LevelData level, PlayerModelSettings settings, float targetPassRate)
        {
            float bestSkill = 0f;
            float bestGap = float.MaxValue;

            for (int step = 0; step <= 10; step++)
            {
                float skill = step / 10f;
                float passRate = BatchRunner.Run(level, seed => BotFactory.Create(settings.strategy, skill, seed), skillSearchGames).PassRate;
                float gap = Mathf.Abs(passRate - targetPassRate);

                if (gap < bestGap)
                {
                    bestGap = gap;
                    bestSkill = skill;
                }
            }

            return bestSkill;
        }

        private static void AppendHumanOnly(StringBuilder report, HumanSummary human)
        {
            report.AppendLine("| | Real players |");
            report.AppendLine("|---|---|");
            report.AppendLine("| Players | " + human.players + " |");
            report.AppendLine("| First-try pass | " + Percent(human.FirstAttemptPassRate) + " |");
            report.AppendLine("| Bought extra moves when offered | " + Percent(human.BuyRate) + " |");
            report.AppendLine("| Gave up | " + Percent(human.GiveUpRate) + " |");
            report.AppendLine();
        }

        private static string Percent(float fraction)
        {
            return (fraction * 100f).ToString("0", culture) + "%";
        }

        // An average over nobody is not zero, it is unknown
        private static string Attempts(int passed, float average)
        {
            return passed > 0 ? average.ToString("0.0", culture) : "—";
        }
    }
}

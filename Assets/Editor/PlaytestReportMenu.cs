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
            List<PlaytestRecord> all = PlaytestLog.ReadAll(PlaytestLog.AttemptsPath);
            List<PlaytestRecord> inTest = PlaytestAnalysis.UserTestOnly(all);
            List<PlaytestRecord> underTheseRules = PlaytestAnalysis.CurrentRulesOnly(inTest);
            List<PlaytestRecord> records = PlaytestAnalysis.FirstPlaysOnly(underTheseRules);
            if (records.Count == 0)
            {
                Debug.LogWarning("Playtest Report: no user test under the current rules yet" + (inTest.Count > 0 ? " (" + inTest.Count + " rows were played under older ones)" : "") + ". Run one with 'User test' in the studio, or import the answers first. Looked in " + PlaytestLog.AttemptsPath);
                return;
            }

            PlayerModelSettings settings = AssetDatabase.LoadAssetAtPath<PlayerModelSettings>(settingsPath);
            bool usingDefaults = settings == null;
            if (usingDefaults) settings = ScriptableObject.CreateInstance<PlayerModelSettings>();

            List<HumanSummary> summaries = PlaytestAnalysis.Summarize(records, settings.nearMissProgress);
            List<SurveySummary> surveys = PlaytestAnalysis.SummarizeSurveys(PlaytestAnalysis.SurveysOf(records, PlaytestLog.ReadSurveys(PlaytestLog.SurveyPath)));

            StringBuilder report = new StringBuilder();
            report.AppendLine("# Playtest report");
            report.AppendLine();
            report.AppendLine("Generated " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm", culture) + " from " + records.Count + " logged rows of the user test. "
                + (all.Count - inTest.Count) + " rows of levels played outside it are left out, " + (inTest.Count - underTheseRules.Count) + " played under older game rules, and " + (underTheseRules.Count - records.Count) + " of people playing a level again in the same browser.");
            report.AppendLine("Each person-and-level session counts as one player. The model column is " + settings.populationSize + " simulated players on the same level.");
            report.AppendLine();
            report.AppendLine("**Read with care:** with a handful of people, a difference of one player moves these percentages a lot, which is why each real-player rate carries its 95% confidence interval (Wilson). Buying and quitting were stated choices with no real money involved.");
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
                    report.AppendLine("| First-try pass | " + WithInterval(human.passedOnFirstAttempt, human.players) + " | " + Percent(model.FirstAttemptPassRate) + " |");
                    report.AppendLine("| Eventually passed | " + WithInterval(human.passed, human.players) + " | " + Percent(model.PassRate) + " |");
                    report.AppendLine("| Attempts to pass | " + Attempts(human.passed, human.AverageAttemptsToPass) + " | " + Attempts(model.passed, model.AverageAttemptsToPass) + " |");
                    report.AppendLine("| Near misses (of failed attempts) | " + Percent(human.NearMissShare) + " | " + Percent(model.NearMissShare) + " |");
                    report.AppendLine("| Bought extra moves when offered | " + WithInterval(human.purchases, human.offers) + " (" + human.purchases + " of " + human.offers + ") | " + Percent(model.BuyRate) + " |");
                    report.AppendLine("| Gave up / quit | " + WithInterval(human.gaveUp, human.players) + " | " + Percent(model.QuitRate) + " |");
                    if (human.unfinished > 0)
                        report.AppendLine("| Left without finishing or giving up | " + human.unfinished + " | — |");
                    report.AppendLine();
                    AppendSurvey(report, surveys, human.levelKey);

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
            if (File.Exists(PlaytestLog.SurveyPath)) File.Copy(PlaytestLog.SurveyPath, Path.Combine(outputFolder, "survey.csv"), true);

            Debug.Log(report.ToString());
            Debug.Log("Playtest report written to " + Path.GetFullPath(reportPath));
        }

        private const string calibratedPath = "Assets/Settings/PlayerModel_Calibrated.asset";
        private const int calibrationPlayers = 150;
        private const int minPlayersToCalibrate = 3;

        // Fits the player model to the playtest data and saves the result next to the original,
        // which is left untouched. Writes what changed, and how well it fits, to Playtests/Calibration.md.
        [MenuItem("Puzzle Up/Calibrate Player Model from Playtests")]
        private static void Calibrate()
        {
            PlayerModelSettings settings = AssetDatabase.LoadAssetAtPath<PlayerModelSettings>(settingsPath);
            if (settings == null)
            {
                Debug.LogWarning("Calibrate: no player model at " + settingsPath);
                return;
            }

            List<CalibrationTarget> targets = new List<CalibrationTarget>();
            foreach (HumanSummary human in PlaytestAnalysis.Summarize(PlaytestAnalysis.FirstPlaysOnly(PlaytestAnalysis.CurrentRulesOnly(PlaytestAnalysis.UserTestOnly(PlaytestLog.ReadAll(PlaytestLog.AttemptsPath)))), settings.nearMissProgress))
            {
                LevelData level = LoadLevel(human.levelKey);
                if (level == null || human.players < minPlayersToCalibrate) continue;

                targets.Add(new CalibrationTarget
                {
                    name = human.levelDescription,
                    level = level,
                    players = human.players,
                    passedFirstTry = human.passedOnFirstAttempt,
                    gaveUp = human.gaveUp,
                    offers = human.offers,
                    purchases = human.purchases
                });
            }

            if (targets.Count == 0)
            {
                Debug.LogWarning("Calibrate: no level has been played by at least " + minPlayersToCalibrate + " people yet.");
                return;
            }

            StringBuilder report = new StringBuilder();
            report.AppendLine("# Player model calibration");
            report.AppendLine();
            report.AppendLine("Fitted on " + targets.Count + " level(s) played by real people, " + calibrationPlayers + " simulated players per check. "
                + "The original model is unchanged; the fitted one is saved as `" + calibratedPath + "`.");
            report.AppendLine();

            PlayerModelSettings fitted;
            try
            {
                EditorUtility.DisplayProgressBar("Calibrate Player Model", "Fitting skill, buying and patience...", 0.3f);

                StringBuilder changes = new StringBuilder();
                PlayerModelSettings start = Object.Instantiate(settings);
                start.populationSize = calibrationPlayers;
                fitted = ModelCalibrator.Calibrate(targets, start, calibrationPlayers, changes);

                report.AppendLine("## What changed");
                report.AppendLine();
                foreach (string line in changes.ToString().Split('\n'))
                    if (line.Trim().Length > 0) report.AppendLine("- " + line.Trim());
                report.AppendLine();

                EditorUtility.DisplayProgressBar("Calibrate Player Model", "Comparing before and after...", 0.8f);

                report.AppendLine("## Fit, level by level");
                report.AppendLine();
                report.AppendLine("| Level | People | First-try pass: people | before | after | Gave up: people | before | after |");
                report.AppendLine("|---|---|---|---|---|---|---|---|");
                foreach (CalibrationTarget target in targets)
                {
                    LevelReport before = LevelAnalyzer.Run(target.level, start);
                    LevelReport after = LevelAnalyzer.Run(target.level, fitted);
                    report.AppendLine("| " + target.name + " | " + target.players
                        + " | " + WithInterval(target.passedFirstTry, target.players) + " | " + Percent(before.FirstAttemptPassRate) + " | " + Percent(after.FirstAttemptPassRate)
                        + " | " + WithInterval(target.gaveUp, target.players) + " | " + Percent(before.QuitRate) + " | " + Percent(after.QuitRate) + " |");
                }
                report.AppendLine();
                report.AppendLine("A fit inside the people's confidence interval is as close as this many people allow. "
                    + "To check the fit honestly, play a level the calibration did not use and compare again.");

                Object.DestroyImmediate(start);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                foreach (CalibrationTarget target in targets) Object.DestroyImmediate(target.level);
            }

            fitted.populationSize = settings.populationSize;
            PlayerModelSettings existing = AssetDatabase.LoadAssetAtPath<PlayerModelSettings>(calibratedPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(fitted, existing);
                existing.name = "PlayerModel_Calibrated";
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(fitted);
            }
            else
            {
                fitted.name = "PlayerModel_Calibrated";
                AssetDatabase.CreateAsset(fitted, calibratedPath);
            }
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(outputFolder);
            string path = Path.Combine(outputFolder, "Calibration.md");
            File.WriteAllText(path, report.ToString());
            Debug.Log(report.ToString());
            Debug.Log("Calibration written to " + Path.GetFullPath(path));
        }

        // Merges the files participants sent back (from a browser build's Save my answers) into this
        // computer's playtest log, so the report and the calibration include them. Rows already in the
        // log are skipped, so importing the same file twice does no harm.
        [MenuItem("Puzzle Up/Import Participant Files...")]
        private static void ImportParticipantFiles()
        {
            string folder = EditorUtility.OpenFolderPanel("Folder with the participants' puzzleup_playtest_*.txt files", "", "");
            if (string.IsNullOrEmpty(folder)) return;

            int files = 0, attempts = 0, answers = 0;
            foreach (string path in Directory.GetFiles(folder, "puzzleup_playtest_*.txt"))
            {
                ImportBundle(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path), ref attempts, ref answers);
                files++;
            }

            Debug.Log("Imported " + files + " participant file(s): " + attempts + " new attempts, " + answers + " new survey answers.");
        }

        // The browser build sends its answers to a Google Form. In the form's responses sheet use
        // File > Download > Comma-separated values, and pick that file here. Each participant sends after
        // every level, so the sheet repeats rows; only new rows are added.
        [MenuItem("Puzzle Up/Import Responses from Google Sheet (CSV)...")]
        private static void ImportSheet()
        {
            string path = EditorUtility.OpenFilePanel("Responses sheet downloaded as CSV", "", "csv");
            if (string.IsNullOrEmpty(path)) return;

            int responses = 0, attempts = 0, answers = 0;
            foreach (string cell in PlaytestExport.BundlesInCsv(File.ReadAllText(path)))
            {
                ImportBundle(cell, "sheet_" + responses, ref attempts, ref answers);
                responses++;
            }

            Debug.Log("Imported " + responses + " response(s) from the sheet: " + attempts + " new attempts, " + answers + " new survey answers.");
        }

        // Adds one participant's bundle to this computer's playtest log, skipping rows already there
        private static void ImportBundle(string bundle, string name, ref int attempts, ref int answers)
        {
            string unpacked = Path.Combine(Path.GetTempPath(), "PuzzleUpImport", name);
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
            PlaytestExport.Unbundle(bundle, unpacked);

            attempts += MergeLines(Path.Combine(unpacked, "attempts.csv"), PlaytestLog.AttemptsPath, PlaytestLog.Header);
            answers += MergeLines(Path.Combine(unpacked, "survey.csv"), PlaytestLog.SurveyPath, PlaytestLog.SurveyHeader);

            foreach (string level in Directory.GetFiles(unpacked, "level_*.json"))
            {
                string target = Path.Combine(PlaytestLog.Folder, Path.GetFileName(level));
                if (!File.Exists(target)) File.Copy(level, target);
            }
        }

        // Appends the lines of one CSV to another, leaving out its header and any line already there
        private static int MergeLines(string from, string to, string header)
        {
            if (!File.Exists(from)) return 0;

            Directory.CreateDirectory(Path.GetDirectoryName(to));
            HashSet<string> existing = new HashSet<string>(File.Exists(to) ? File.ReadAllLines(to) : new string[0]);
            if (!File.Exists(to)) File.WriteAllText(to, header + "\n");

            int added = 0;
            foreach (string line in File.ReadAllLines(from))
            {
                if (line.Length == 0 || line.StartsWith("time,") || existing.Contains(line)) continue;

                File.AppendAllText(to, line + "\n");
                existing.Add(line);
                added++;
            }

            return added;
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

        // A rate from a handful of people, with its 95% interval, e.g. "40% (19–64%)"
        private static string WithInterval(int count, int total)
        {
            if (total <= 0) return "—";
            Estimate rate = Stats.Proportion(count, total);
            return Percent(rate.value) + " (" + Percent(rate.low) + "–" + Percent(rate.high) + ")";
        }

        private static void AppendSurvey(StringBuilder report, List<SurveySummary> surveys, string levelKey)
        {
            foreach (SurveySummary survey in surveys)
            {
                if (survey.levelKey != levelKey) continue;

                report.AppendLine("Survey (1 to 5): difficulty " + Average(survey.difficulty)
                    + ", would play another like it " + Average(survey.playAgain)
                    + ", fun (asked of the first participants only) " + Average(survey.fun) + ".");
                report.AppendLine();
            }
        }

        // The mean of some answers with its margin and their number, e.g. "**3.5 ± 0.8** (6 answers)"
        private static string Average(List<float> answers)
        {
            if (answers.Count == 0) return "— (0 answers)";
            Estimate mean = Stats.Mean(answers);
            return "**" + mean.value.ToString("0.0", culture) + " ± " + mean.Margin.ToString("0.0", culture) + "** (" + answers.Count + " answers)";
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

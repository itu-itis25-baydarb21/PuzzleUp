using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using Match3Engine.Simulation;

namespace Match3Engine.Playtest
{
    // One row of the playtest log: how one attempt by a real person ended
    public class PlaytestRecord
    {
        public string time;

        // One session is one person playing one level, from pressing Play to leaving
        public string session;

        public string levelKey;
        public string levelDescription;

        public int attempt;

        // "won", "lost", or "gave_up" (the person said they would stop playing)
        public string outcome;

        public int movesLeft;
        public int movesUsed;
        public float goalProgress;

        // Whether extra moves were offered after a near miss, and whether they were taken
        public bool offered;
        public bool bought;

        public float seconds;

        // The game rules it was played under (GameSimulation.RulesVersion)
        public int rules = GameSimulation.RulesVersion;

        // Which browser it was played in (PlaytestLog.Device); empty when people share one computer
        public string device = "";
    }

    // A participant's answers after one level of a playtest session
    public class SurveyRecord
    {
        public string time;
        public int participant;
        public string session;
        public string levelKey;
        public string levelDescription;

        // Where in this participant's order the level came, from 1
        public int position;

        // How the level ended for them: "won", "gave_up" or "max_attempts"
        public string outcome;

        // From 1 (very easy) to 5 (very hard)
        public int difficulty;

        // From 1 to 5, or 0 when the question was not asked. The first participants were asked how much
        // fun it was; everyone answered 5, so later ones are asked if they would play another like it.
        // The two are kept apart because their answers cannot be compared.
        public int fun;
        public int playAgain;
    }

    // Reads and writes the playtest log: a CSV of attempts, plus each tested level as JSON
    // so the same level can be given to the simulated players later.
    public static class PlaytestLog
    {
        public const string Header = "time,session,level_key,level,attempt,outcome,moves_left,moves_used,goal_progress,offered,bought,seconds,rules,device";

        private static readonly CultureInfo culture = CultureInfo.InvariantCulture;

        public static string Folder => Path.Combine(Application.persistentDataPath, "Playtest");
        public static string AttemptsPath => Path.Combine(Folder, "attempts.csv");
        public static string LevelPath(string key) => Path.Combine(Folder, "level_" + key + ".json");
        public static string SurveyPath => Path.Combine(Folder, "survey.csv");
        private static string DevicePath => Path.Combine(Folder, "device.txt");
        private static string ParticipantsPath => Path.Combine(Folder, "participants.txt");

        public const string SurveyHeader = "time,participant,session,level_key,level,position,outcome,difficulty,fun,play_again";

        // A few random letters that stay the same in one browser, so that someone who opens the test again is
        // not counted as a new player. They say nothing about the person or the phone. Empty outside a
        // browser, where several people take turns on the same computer.
        public static string Device
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                Directory.CreateDirectory(Folder);
                if (!File.Exists(DevicePath)) File.WriteAllText(DevicePath, System.Guid.NewGuid().ToString("N").Substring(0, 8));
                return File.ReadAllText(DevicePath).Trim();
#else
                return "";
#endif
            }
        }

        // Hands out participant numbers 1, 2, 3... that survive between runs of the game
        public static int NextParticipant()
        {
            Directory.CreateDirectory(Folder);

            int last = 0;
            if (File.Exists(ParticipantsPath)) int.TryParse(File.ReadAllText(ParticipantsPath).Trim(), NumberStyles.Integer, culture, out last);

            int next = last + 1;
            File.WriteAllText(ParticipantsPath, next.ToString(culture));
            return next;
        }

        public static void AppendSurvey(SurveyRecord record)
        {
            Directory.CreateDirectory(Folder);

            if (!File.Exists(SurveyPath)) File.WriteAllText(SurveyPath, SurveyHeader + "\n");
            File.AppendAllText(SurveyPath, SurveyToCsv(record) + "\n");
        }

        public static string SurveyToCsv(SurveyRecord record)
        {
            return string.Join(",", new[]
            {
                record.time,
                record.participant.ToString(culture),
                record.session,
                record.levelKey,
                (record.levelDescription ?? "").Replace(',', ';'),
                record.position.ToString(culture),
                record.outcome,
                record.difficulty.ToString(culture),
                record.fun.ToString(culture),
                record.playAgain.ToString(culture)
            });
        }

        public static SurveyRecord SurveyFromCsv(string line)
        {
            string[] parts = line.Split(',');
            if (parts.Length < 9) return null;

            SurveyRecord record = new SurveyRecord();
            record.time = parts[0];
            int.TryParse(parts[1], NumberStyles.Integer, culture, out record.participant);
            record.session = parts[2];
            record.levelKey = parts[3];
            record.levelDescription = parts[4];
            int.TryParse(parts[5], NumberStyles.Integer, culture, out record.position);
            record.outcome = parts[6];
            int.TryParse(parts[7], NumberStyles.Integer, culture, out record.difficulty);
            int.TryParse(parts[8], NumberStyles.Integer, culture, out record.fun);
            // Rows from before the play again question end here
            if (parts.Length > 9) int.TryParse(parts[9], NumberStyles.Integer, culture, out record.playAgain);
            return record;
        }

        public static List<SurveyRecord> ReadSurveys(string path)
        {
            List<SurveyRecord> records = new List<SurveyRecord>();
            if (!File.Exists(path)) return records;

            foreach (string line in File.ReadAllLines(path))
            {
                if (line.Length == 0 || line.StartsWith("time,")) continue;

                SurveyRecord record = SurveyFromCsv(line);
                if (record != null) records.Add(record);
            }

            return records;
        }

        public static void Append(PlaytestRecord record)
        {
            Directory.CreateDirectory(Folder);

            if (!File.Exists(AttemptsPath)) File.WriteAllText(AttemptsPath, Header + "\n");
            File.AppendAllText(AttemptsPath, ToCsv(record) + "\n");
        }

        public static void SaveLevel(string key, string levelJson)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(LevelPath(key), levelJson);
        }

        public static List<PlaytestRecord> ReadAll(string path)
        {
            List<PlaytestRecord> records = new List<PlaytestRecord>();
            if (!File.Exists(path)) return records;

            foreach (string line in File.ReadAllLines(path))
            {
                if (line.Length == 0 || line.StartsWith("time,")) continue;

                PlaytestRecord record = FromCsv(line);
                if (record != null) records.Add(record);
            }

            return records;
        }

        public static string ToCsv(PlaytestRecord record)
        {
            // The level description is the only free text, so commas in it are swapped out
            return string.Join(",", new[]
            {
                record.time,
                record.session,
                record.levelKey,
                (record.levelDescription ?? "").Replace(',', ';'),
                record.attempt.ToString(culture),
                record.outcome,
                record.movesLeft.ToString(culture),
                record.movesUsed.ToString(culture),
                record.goalProgress.ToString("0.###", culture),
                record.offered ? "1" : "0",
                record.bought ? "1" : "0",
                record.seconds.ToString("0.#", culture),
                record.rules.ToString(culture),
                record.device ?? ""
            });
        }

        public static PlaytestRecord FromCsv(string line)
        {
            string[] parts = line.Split(',');
            if (parts.Length < 12) return null;

            PlaytestRecord record = new PlaytestRecord();
            record.time = parts[0];
            record.session = parts[1];
            record.levelKey = parts[2];
            record.levelDescription = parts[3];
            int.TryParse(parts[4], NumberStyles.Integer, culture, out record.attempt);
            record.outcome = parts[5];
            int.TryParse(parts[6], NumberStyles.Integer, culture, out record.movesLeft);
            int.TryParse(parts[7], NumberStyles.Integer, culture, out record.movesUsed);
            float.TryParse(parts[8], NumberStyles.Float, culture, out record.goalProgress);
            record.offered = parts[9] == "1";
            record.bought = parts[10] == "1";
            float.TryParse(parts[11], NumberStyles.Float, culture, out record.seconds);
            // Rows from before the rules were noted down end here; all of them were played under the first ones
            if (parts.Length < 13 || !int.TryParse(parts[12], NumberStyles.Integer, culture, out record.rules)) record.rules = 1;
            record.device = parts.Length > 13 ? parts[13].Trim() : "";
            return record;
        }

        // A short name that is the same every time for the same level, and different for any change.
        // FNV-1a over the level's JSON.
        public static string KeyFor(string levelJson)
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char c in levelJson)
                {
                    hash ^= c;
                    hash *= 16777619u;
                }
                return hash.ToString("x8");
            }
        }

        // Readable summary of a level for the log, e.g. "8x8 5 colours 11 moves Blue 15 Crate 8 obstacles 12"
        public static string Describe(Core.LevelData level)
        {
            StringBuilder text = new StringBuilder();
            text.Append(level.width).Append('x').Append(level.height);
            text.Append(' ').Append(level.availableTileTypes != null ? level.availableTileTypes.Length : 0).Append(" colours");
            text.Append(' ').Append(level.moveLimit).Append(" moves");

            if (level.goals != null)
            {
                foreach (Core.LevelGoal goal in level.goals) text.Append(' ').Append(goal.type).Append(' ').Append(goal.amount);
            }

            int obstacles = level.obstacles != null ? level.obstacles.Length : 0;
            if (obstacles > 0) text.Append(" obstacles ").Append(obstacles);

            return text.ToString();
        }
    }
}

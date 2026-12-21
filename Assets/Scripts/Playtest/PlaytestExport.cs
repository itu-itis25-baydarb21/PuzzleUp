using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Match3Engine.Playtest
{
    // Gets the playtest log out of the game. In a browser build the data lives in the browser's own
    // storage, out of reach, so it is offered to the participant as a file they send back: through the
    // share sheet on a phone, as a download on a computer.
    // Elsewhere the files are already on disk, and the folder is opened instead.
    public static class PlaytestExport
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void PlaytestDownload(string fileName, string text);

        [DllImport("__Internal")]
        private static extern int PlaytestIsTouchDevice();

        [DllImport("__Internal")]
        private static extern void PlaytestSubmit(string url, string field, string text);
#endif

        // The Google Form that collects the answers of a browser build: one paragraph question, filled
        // with the whole bundle. Its responses sheet is downloaded as CSV and imported in the editor
        // (Puzzle Up > Import Responses from Google Sheet). An empty field turns sending off.
        public const string FormAction = "https://docs.google.com/forms/d/e/1FAIpQLSfrqmprIhJqtwrbfz6C4usoLGgbaDjYXmr-GPujTuueClHRUg/formResponse";
        public const string FormField = "entry.826696248";

        public static bool SendsAutomatically
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return FormField.Length > 0;
#else
                return false;
#endif
            }
        }

        // Sends everything played so far to the form. Called after every survey answer, so a participant
        // who stops half way still counts; each send repeats the earlier rows, and the import skips repeats.
        public static void Submit()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (FormField.Length > 0) PlaytestSubmit(FormAction, FormField, Bundle());
#endif
        }

        // True in a browser on a phone or tablet, where Save opens the share sheet instead of downloading
        public static bool OnTouchDevice
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return PlaytestIsTouchDevice() == 1;
#else
                return false;
#endif
            }
        }

        // One file with both logs, each under its own heading line, so a single attachment is enough
        public static string Bundle()
        {
            StringBuilder text = new StringBuilder();

            text.AppendLine("# attempts");
            if (File.Exists(PlaytestLog.AttemptsPath)) text.Append(File.ReadAllText(PlaytestLog.AttemptsPath));

            text.AppendLine("# survey");
            if (File.Exists(PlaytestLog.SurveyPath)) text.Append(File.ReadAllText(PlaytestLog.SurveyPath));

            text.AppendLine("# levels");
            if (Directory.Exists(PlaytestLog.Folder))
                foreach (string path in Directory.GetFiles(PlaytestLog.Folder, "level_*.json"))
                    text.AppendLine(Path.GetFileNameWithoutExtension(path).Substring("level_".Length) + "\t" + File.ReadAllText(path).Replace("\n", "").Replace("\r", ""));

            return text.ToString();
        }

        // Splits a bundle back into its files, writing them into a folder; returns how many levels it held
        public static int Unbundle(string bundle, string folder)
        {
            Directory.CreateDirectory(folder);

            StringBuilder attempts = new StringBuilder();
            StringBuilder survey = new StringBuilder();
            StringBuilder current = null;
            int levels = 0;

            foreach (string raw in bundle.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line == "# attempts") { current = attempts; continue; }
                if (line == "# survey") { current = survey; continue; }
                if (line == "# levels") { current = null; continue; }
                if (line.Length == 0) continue;

                if (current != null)
                {
                    current.Append(line).Append('\n');
                }
                else
                {
                    // key, a tab, then the level's JSON. The tab may have become spaces on the way
                    // through a web form, so the JSON is found by its opening brace instead
                    int brace = line.IndexOf('{');
                    if (brace <= 0) continue;
                    string key = line.Substring(0, brace).Trim();
                    if (key.Length == 0) continue;
                    File.WriteAllText(Path.Combine(folder, "level_" + key + ".json"), line.Substring(brace));
                    levels++;
                }
            }

            File.WriteAllText(Path.Combine(folder, "attempts.csv"), attempts.ToString());
            File.WriteAllText(Path.Combine(folder, "survey.csv"), survey.ToString());
            return levels;
        }

        // The cells of a CSV file that hold a playtest bundle. Cells may be quoted and span several lines.
        public static List<string> BundlesInCsv(string csv)
        {
            List<string> bundles = new List<string>();
            StringBuilder cell = new StringBuilder();
            bool quoted = false;

            for (int i = 0; i <= csv.Length; i++)
            {
                char c = i < csv.Length ? csv[i] : '\n';
                if (quoted)
                {
                    if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cell.Append(c);
                    continue;
                }

                if (c == '"') quoted = true;
                else if (c == ',' || c == '\n')
                {
                    string value = cell.ToString().Replace("\r\n", "\n").Trim();
                    if (value.StartsWith("# attempts")) bundles.Add(value);
                    cell.Length = 0;
                }
                else if (c != '\r') cell.Append(c);
            }

            return bundles;
        }

        public static void Save(string participantTag)
        {
            string name = "puzzleup_playtest_" + participantTag + ".txt";

#if UNITY_WEBGL && !UNITY_EDITOR
            PlaytestDownload(name, Bundle());
#else
            Directory.CreateDirectory(PlaytestLog.Folder);
            File.WriteAllText(Path.Combine(PlaytestLog.Folder, name), Bundle());
            Application.OpenURL("file://" + PlaytestLog.Folder);
#endif
        }
    }
}

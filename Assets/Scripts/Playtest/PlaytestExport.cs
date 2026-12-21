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
#endif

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
                    int tab = line.IndexOf('\t');
                    if (tab <= 0) continue;
                    File.WriteAllText(Path.Combine(folder, "level_" + line.Substring(0, tab) + ".json"), line.Substring(tab + 1));
                    levels++;
                }
            }

            File.WriteAllText(Path.Combine(folder, "attempts.csv"), attempts.ToString());
            File.WriteAllText(Path.Combine(folder, "survey.csv"), survey.ToString());
            return levels;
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

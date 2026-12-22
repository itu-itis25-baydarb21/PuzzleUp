using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Match3Engine.Players;
using Match3Engine.Playtest;

namespace Match3Engine.Tests
{
    public class PlaytestSessionTests
    {
        [Test]
        public void Order_RotatesSoEveryLevelIsPlayedInEveryPositionEquallyOften()
        {
            string[] levels = { "A", "B", "C", "D" };
            int[,] timesInPosition = new int[4, 4];

            // Eight participants: two full rotations
            for (int participant = 1; participant <= 8; participant++)
            {
                List<string> order = PlaytestSession.OrderFor(levels, participant);

                Assert.That(order, Is.EquivalentTo(levels), "A participant did not get every level exactly once.");
                for (int position = 0; position < 4; position++)
                    timesInPosition[System.Array.IndexOf(levels, order[position]), position]++;
            }

            for (int level = 0; level < 4; level++)
                for (int position = 0; position < 4; position++)
                    Assert.That(timesInPosition[level, position], Is.EqualTo(2), levels[level] + " in position " + (position + 1));
        }

        [Test]
        public void FirstParticipant_PlaysTheLevelsInTheirListedOrder()
        {
            Assert.That(PlaytestSession.OrderFor(new[] { "A", "B", "C" }, 1), Is.EqualTo(new[] { "A", "B", "C" }));
            Assert.That(PlaytestSession.OrderFor(new[] { "A", "B", "C" }, 2), Is.EqualTo(new[] { "B", "C", "A" }));
        }

        [Test]
        public void SurveyAnswers_SurviveAWriteAndRead()
        {
            SurveyRecord original = new SurveyRecord
            {
                time = "2026-12-17T10:00:00",
                participant = 7,
                session = "P07-2",
                levelKey = "abc123",
                levelDescription = "8x8, 5 colours",
                position = 2,
                outcome = "gave_up",
                difficulty = 4,
                playAgain = 2
            };

            SurveyRecord back = PlaytestLog.SurveyFromCsv(PlaytestLog.SurveyToCsv(original));

            Assert.That(back.participant, Is.EqualTo(7));
            Assert.That(back.session, Is.EqualTo("P07-2"));
            Assert.That(back.position, Is.EqualTo(2));
            Assert.That(back.outcome, Is.EqualTo("gave_up"));
            Assert.That(back.difficulty, Is.EqualTo(4));
            Assert.That(back.playAgain, Is.EqualTo(2));
            Assert.That(back.fun, Is.EqualTo(0), "not asked any more");
            Assert.That(back.levelDescription, Does.Not.Contain(","));
        }

        [Test]
        public void OldFunAnswers_AreStillRead_AndKeptApartFromPlayAgain()
        {
            List<SurveyRecord> answers = new List<SurveyRecord>
            {
                PlaytestLog.SurveyFromCsv("2026-12-21T23:31:51,2545,P2545-b1a7-1,lvl,8x8,1,won,2,5"),
                PlaytestLog.SurveyFromCsv("2026-12-22T12:00:00,17,P17-aaaa-1,lvl,8x8,1,won,4,0,3"),
            };

            SurveySummary summary = PlaytestAnalysis.SummarizeSurveys(answers)[0];

            Assert.That(summary.difficulty, Is.EqualTo(new[] { 2f, 4f }));
            Assert.That(summary.fun, Is.EqualTo(new[] { 5f }));
            Assert.That(summary.playAgain, Is.EqualTo(new[] { 3f }));
        }

        [Test]
        public void SurveySummary_GroupsAnswersByLevel()
        {
            List<SurveyRecord> answers = new List<SurveyRecord>
            {
                new SurveyRecord { levelKey = "easy", difficulty = 1, fun = 3 },
                new SurveyRecord { levelKey = "hard", difficulty = 5, fun = 2 },
                new SurveyRecord { levelKey = "easy", difficulty = 2, fun = 4 },
            };

            List<SurveySummary> summaries = PlaytestAnalysis.SummarizeSurveys(answers);

            Assert.That(summaries, Has.Count.EqualTo(2));
            Assert.That(summaries[0].levelKey, Is.EqualTo("easy"));
            Assert.That(summaries[0].Answers, Is.EqualTo(2));
            Assert.That(Stats.Mean(summaries[0].difficulty).value, Is.EqualTo(1.5f));
            Assert.That(Stats.Mean(summaries[0].fun).value, Is.EqualTo(3.5f));
        }
    }

    public class PlaytestExportTests
    {
        [Test]
        public void ParticipantNumber_IsReadFromTheLink()
        {
            Assert.That(PlaytestSession.ParticipantFromAddress("https://example.test/puzzle/index.html?p=7"), Is.EqualTo(7));
            Assert.That(PlaytestSession.ParticipantFromAddress("https://example.test/index.html?lang=tr&p=12"), Is.EqualTo(12));
            Assert.That(PlaytestSession.ParticipantFromAddress("https://example.test/index.html"), Is.EqualTo(0));
            Assert.That(PlaytestSession.ParticipantFromAddress("https://example.test/index.html?p=abc"), Is.EqualTo(0));
            Assert.That(PlaytestSession.ParticipantFromAddress(""), Is.EqualTo(0));
        }

        [Test]
        public void ThePublishedPage_OpensOnTheTest_UnlessTheLinkAsksForTheStudio()
        {
            Assert.That(PlaytestSession.OpensOnTheTest("https://example.test/PuzzleUp/"), Is.True);
            Assert.That(PlaytestSession.OpensOnTheTest("https://example.test/PuzzleUp/?p=7"), Is.True);
            Assert.That(PlaytestSession.OpensOnTheTest("https://example.test/studio/?p=7"), Is.True, "only the part after ? counts");
            Assert.That(PlaytestSession.OpensOnTheTest("https://example.test/PuzzleUp/?studio"), Is.False);
            Assert.That(PlaytestSession.OpensOnTheTest(null), Is.True);
        }

        [Test]
        public void OneSharedLink_SpreadsPeopleOverAllLevelOrders()
        {
            // A number in the link still wins
            Assert.That(PlaytestSession.ChooseParticipant(7, true, new System.Random(1)), Is.EqualTo(7));

            // Without one, people on their own devices get random numbers, and with them every order
            var random = new System.Random(42);
            var firstLevels = new int[4];
            for (int person = 0; person < 400; person++)
            {
                int number = PlaytestSession.ChooseParticipant(0, true, random);
                Assert.That(number, Is.InRange(1, 9999));
                firstLevels[PlaytestSession.OrderFor(new[] { 0, 1, 2, 3 }, number)[0]]++;
            }
            foreach (int count in firstLevels) Assert.That(count, Is.InRange(70, 130), "each of the 4 orders gets about a quarter");
        }

        [Test]
        public void SheetCsv_GivesBackEachBundle_EvenWithQuotesCommasAndLineBreaks()
        {
            string bundleA = "# attempts\nrow-a1\n# survey\nrow-s1\n# levels\nabc123 {\"width\":8,\"height\":8}";
            string bundleB = "# attempts\nrow-b1\n# survey\n# levels";
            string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            string csv = "Timestamp,data\r\n"
                + "21/12/2026 20:00:00," + Quote(bundleA) + "\r\n"
                + "21/12/2026 20:05:00," + Quote(bundleB) + "\r\n";

            var bundles = PlaytestExport.BundlesInCsv(csv);

            Assert.That(bundles, Is.EqualTo(new[] { bundleA, bundleB }));

            string folder = Path.Combine(Path.GetTempPath(), "PuzzleUpSheetTest");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Assert.That(PlaytestExport.Unbundle(bundles[0], folder), Is.EqualTo(1), "a level whose tab became a space is still read");
            Assert.That(File.ReadAllText(Path.Combine(folder, "level_abc123.json")), Is.EqualTo("{\"width\":8,\"height\":8}"));
            Directory.Delete(folder, true);
        }

        [Test]
        public void Bundle_SplitsBackIntoItsFiles()
        {
            string bundle =
                "# attempts\n" + PlaytestLog.Header + "\nrow-a1\nrow-a2\n" +
                "# survey\n" + PlaytestLog.SurveyHeader + "\nrow-s1\n" +
                "# levels\nabc123\t{\"width\":8}\n";

            string folder = Path.Combine(Path.GetTempPath(), "PuzzleUpBundleTest");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);

            int levels = PlaytestExport.Unbundle(bundle, folder);

            Assert.That(levels, Is.EqualTo(1));
            Assert.That(File.ReadAllLines(Path.Combine(folder, "attempts.csv")), Is.EqualTo(new[] { PlaytestLog.Header, "row-a1", "row-a2" }));
            Assert.That(File.ReadAllLines(Path.Combine(folder, "survey.csv")), Is.EqualTo(new[] { PlaytestLog.SurveyHeader, "row-s1" }));
            Assert.That(File.ReadAllText(Path.Combine(folder, "level_abc123.json")), Is.EqualTo("{\"width\":8}"));

            Directory.Delete(folder, true);
        }
    }

    public class StatsTests
    {
        [Test]
        public void Proportion_GivesTheWilsonInterval()
        {
            // 5 of 10: the Wilson 95% interval is about 23.7% to 76.3%
            Estimate half = Stats.Proportion(5, 10);
            Assert.That(half.value, Is.EqualTo(0.5f));
            Assert.That(half.low, Is.EqualTo(0.237f).Within(0.002f));
            Assert.That(half.high, Is.EqualTo(0.763f).Within(0.002f));
        }

        [Test]
        public void Proportion_StaysInsideZeroToOne_ForAllOrNothing()
        {
            Estimate none = Stats.Proportion(0, 12);
            Estimate all = Stats.Proportion(12, 12);

            Assert.That(none.low, Is.EqualTo(0f));
            Assert.That(none.high, Is.GreaterThan(0.1f), "Zero out of 12 must not claim certainty.");
            Assert.That(all.high, Is.EqualTo(1f));
            Assert.That(all.low, Is.LessThan(0.9f), "Twelve out of 12 must not claim certainty.");
        }

        [Test]
        public void Proportion_NarrowsAsTheSampleGrows()
        {
            Assert.That(Stats.Proportion(50, 100).Margin, Is.LessThan(Stats.Proportion(5, 10).Margin));
            Assert.That(Stats.Proportion(0, 0).Margin, Is.EqualTo(0f));
        }

        [Test]
        public void Mean_GivesTheNormalInterval()
        {
            Estimate mean = Stats.Mean(new List<float> { 2f, 4f, 4f, 4f, 5f, 5f, 7f, 9f });

            Assert.That(mean.value, Is.EqualTo(5f));
            // Sample sd is 2.138, so the margin is 1.96 * 2.138 / sqrt(8) = 1.48
            Assert.That(mean.Margin, Is.EqualTo(1.48f).Within(0.01f));
        }
    }
}

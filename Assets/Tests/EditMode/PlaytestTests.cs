using System.Collections.Generic;
using NUnit.Framework;
using Match3Engine.Playtest;

namespace Match3Engine.Tests
{
    public class PlaytestTests
    {
        private static PlaytestRecord Row(string session, int attempt, string outcome, float progress = 0.5f, bool offered = false, bool bought = false, string level = "lvl1")
        {
            return new PlaytestRecord
            {
                time = "2026-12-02T10:00:00",
                session = session,
                levelKey = level,
                levelDescription = "8x8 5 colours 11 moves Blue 15",
                attempt = attempt,
                outcome = outcome,
                movesLeft = outcome == "won" ? 2 : 0,
                movesUsed = 9,
                goalProgress = progress,
                offered = offered,
                bought = bought,
                seconds = 42.5f
            };
        }

        [Test]
        public void Record_SurvivesAWriteAndRead()
        {
            PlaytestRecord original = Row("s1", 2, "lost", 0.875f, true, true);
            original.levelDescription = "8x8, with a comma";

            PlaytestRecord back = PlaytestLog.FromCsv(PlaytestLog.ToCsv(original));

            Assert.That(back.session, Is.EqualTo("s1"));
            Assert.That(back.attempt, Is.EqualTo(2));
            Assert.That(back.outcome, Is.EqualTo("lost"));
            Assert.That(back.goalProgress, Is.EqualTo(0.875f).Within(0.001f));
            Assert.That(back.offered, Is.True);
            Assert.That(back.bought, Is.True);
            Assert.That(back.seconds, Is.EqualTo(42.5f).Within(0.01f));
            Assert.That(back.levelDescription, Does.Not.Contain(","), "A comma in the description would break the CSV.");
        }

        [Test]
        public void LevelKey_IsStable_AndChangesWithTheLevel()
        {
            Assert.That(PlaytestLog.KeyFor("{\"moveLimit\":11}"), Is.EqualTo(PlaytestLog.KeyFor("{\"moveLimit\":11}")));
            Assert.That(PlaytestLog.KeyFor("{\"moveLimit\":11}"), Is.Not.EqualTo(PlaytestLog.KeyFor("{\"moveLimit\":12}")));
        }

        [Test]
        public void Summary_CountsEachSessionAsOnePlayer()
        {
            List<PlaytestRecord> log = new List<PlaytestRecord>
            {
                // Ayşe wins first try
                Row("ayse", 1, "won", 1f),

                // Bora loses closely, is offered moves and declines, then wins on the second try
                Row("bora", 1, "lost", 0.9f, offered: true),
                Row("bora", 2, "won", 1f),

                // Can loses badly twice and says he would stop playing
                Row("can", 1, "lost", 0.3f),
                Row("can", 2, "lost", 0.4f),
                Row("can", 2, "gave_up", 0.4f),

                // Deniz loses closely, buys moves, still loses, then leaves without deciding
                Row("deniz", 1, "lost", 0.95f, offered: true, bought: true),
            };

            HumanSummary summary = PlaytestAnalysis.Summarize(log, 0.85f)[0];

            Assert.That(summary.players, Is.EqualTo(4));
            Assert.That(summary.passed, Is.EqualTo(2));
            Assert.That(summary.passedOnFirstAttempt, Is.EqualTo(1));
            Assert.That(summary.AverageAttemptsToPass, Is.EqualTo(1.5f));
            Assert.That(summary.gaveUp, Is.EqualTo(1));
            Assert.That(summary.unfinished, Is.EqualTo(1));

            Assert.That(summary.attempts, Is.EqualTo(6), "A give-up row is a decision, not another attempt.");
            Assert.That(summary.failedAttempts, Is.EqualTo(4));
            Assert.That(summary.nearMisses, Is.EqualTo(2));
            Assert.That(summary.offers, Is.EqualTo(2));
            Assert.That(summary.purchases, Is.EqualTo(1));
            Assert.That(summary.BuyRate, Is.EqualTo(0.5f));
        }

        [Test]
        public void UserTestOnly_LeavesOutLevelsPlayedFromTheDesigner()
        {
            List<PlaytestRecord> log = new List<PlaytestRecord>
            {
                // The same person tries the level in the designer first, then in the test
                Row("20261221-232646", 1, "won", 1f),
                Row("P2545-b1a7-1", 1, "won", 1f),
                Row("P01-1", 1, "won", 1f),
            };

            List<PlaytestRecord> test = PlaytestAnalysis.UserTestOnly(log);

            Assert.That(test.ConvertAll(record => record.session), Is.EqualTo(new[] { "P2545-b1a7-1", "P01-1" }));
            Assert.That(PlaytestAnalysis.Summarize(test, 0.85f)[0].players, Is.EqualTo(2));
        }

        [Test]
        public void Summary_KeepsLevelsApart()
        {
            List<PlaytestRecord> log = new List<PlaytestRecord>
            {
                Row("s1", 1, "won", 1f, level: "easy"),
                Row("s2", 1, "lost", 0.2f, level: "hard"),
                Row("s2", 1, "gave_up", 0.2f, level: "hard"),
                Row("s3", 1, "won", 1f, level: "easy"),
            };

            List<HumanSummary> summaries = PlaytestAnalysis.Summarize(log, 0.85f);

            Assert.That(summaries, Has.Count.EqualTo(2));
            Assert.That(summaries[0].levelKey, Is.EqualTo("easy"));
            Assert.That(summaries[0].players, Is.EqualTo(2));
            Assert.That(summaries[0].FirstAttemptPassRate, Is.EqualTo(1f));
            Assert.That(summaries[1].levelKey, Is.EqualTo("hard"));
            Assert.That(summaries[1].GiveUpRate, Is.EqualTo(1f));
        }

        [Test]
        public void OldRows_CountAsPlayedUnderTheFirstRules_AndAreKeptApart()
        {
            PlaytestRecord old = PlaytestLog.FromCsv("2026-12-21T23:31:51,P2545-b1a7-1,lvl,8x8,1,won,3,9,1,0,0,40");
            PlaytestRecord now = PlaytestLog.FromCsv(PlaytestLog.ToCsv(new PlaytestRecord { time = "t", session = "P17-aaaa-1", levelKey = "lvl", outcome = "won" }));

            Assert.That(old.rules, Is.EqualTo(1));
            Assert.That(now.rules, Is.EqualTo(Match3Engine.Simulation.GameSimulation.RulesVersion));

            List<PlaytestRecord> kept = PlaytestAnalysis.CurrentRulesOnly(new List<PlaytestRecord> { old, now });
            Assert.That(kept, Is.EqualTo(new List<PlaytestRecord> { now }));

            // Their survey answers go with them
            List<SurveyRecord> surveys = PlaytestAnalysis.SurveysOf(kept, new List<SurveyRecord>
            {
                new SurveyRecord { session = "P2545-b1a7-1" },
                new SurveyRecord { session = "P17-aaaa-1" }
            });
            Assert.That(surveys, Has.Count.EqualTo(1));
            Assert.That(surveys[0].session, Is.EqualTo("P17-aaaa-1"));
        }

        [Test]
        public void SomeoneOpeningTheTestAgain_IsNotASecondPlayer()
        {
            PlaytestRecord first = Row("P10-aaaa-1", 1, "lost"), firstAgain = Row("P10-aaaa-1", 2, "won");
            PlaytestRecord replay = Row("P99-bbbb-1", 1, "won"), otherLevel = Row("P99-bbbb-2", 1, "won", level: "lvl2");
            PlaytestRecord someoneElse = Row("P20-cccc-1", 1, "won"), shared = Row("P1-dddd-1", 1, "won"), sharedToo = Row("P2-eeee-1", 1, "won");

            first.time = "2026-12-21T10:00:00"; firstAgain.time = "2026-12-21T10:02:00";
            replay.time = "2026-12-22T09:00:00"; otherLevel.time = "2026-12-22T09:05:00";
            first.device = firstAgain.device = replay.device = otherLevel.device = "phone1";
            someoneElse.device = "phone2";

            // The order of the rows does not matter; people sharing one computer have no device
            List<PlaytestRecord> kept = PlaytestAnalysis.FirstPlaysOnly(new List<PlaytestRecord> { replay, first, firstAgain, otherLevel, someoneElse, shared, sharedToo });
            Assert.That(kept, Is.EqualTo(new List<PlaytestRecord> { first, firstAgain, otherLevel, someoneElse, shared, sharedToo }));

            Assert.That(PlaytestLog.FromCsv(PlaytestLog.ToCsv(someoneElse)).device, Is.EqualTo("phone2"));
            Assert.That(PlaytestLog.FromCsv("t,s,k,l,1,won,3,9,1,0,0,40").device, Is.EqualTo(""));
        }
    }
}

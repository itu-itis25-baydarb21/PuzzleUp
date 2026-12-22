using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Players;

namespace Match3Engine.Tests
{
    public class CalibrationTests
    {
        private List<Object> created = new List<Object>();

        [TearDown]
        public void DestroyCreated()
        {
            foreach (Object item in created) if (item != null) Object.DestroyImmediate(item);
            created.Clear();
        }

        private LevelData MakeLevel(int moves)
        {
            LevelData level = ScriptableObject.CreateInstance<LevelData>();
            level.width = 8;
            level.height = 8;
            level.availableTileTypes = new[] { TileType.Red, TileType.Blue, TileType.Green, TileType.Yellow, TileType.Pink };
            level.moveLimit = moves;
            level.goals = new[]
            {
                new LevelGoal { type = TileType.Red, amount = 20 },
                new LevelGoal { type = TileType.Blue, amount = 20 }
            };
            created.Add(level);
            return level;
        }

        private PlayerModelSettings MakeSettings(float skill)
        {
            PlayerModelSettings settings = ScriptableObject.CreateInstance<PlayerModelSettings>();
            settings.populationSize = 120;
            settings.skillAverage = skill;
            created.Add(settings);
            return settings;
        }

        // "People" whose behaviour is exactly what the model does at a known skill
        private CalibrationTarget FakePeople(LevelData level, PlayerModelSettings truth, int people)
        {
            LevelReport report = LevelAnalyzer.Run(level, truth, 77);
            return new CalibrationTarget
            {
                name = "moves " + level.moveLimit,
                level = level,
                players = people,
                passedFirstTry = Mathf.RoundToInt(report.FirstAttemptPassRate * people),
                gaveUp = Mathf.RoundToInt(report.QuitRate * people)
            };
        }

        [Test]
        public void Skill_IsRecoveredFromPeopleWhoPlayLikeAKnownSkill()
        {
            PlayerModelSettings truth = MakeSettings(0.3f);
            List<CalibrationTarget> targets = new List<CalibrationTarget>
            {
                FakePeople(MakeLevel(14), truth, 200),
                FakePeople(MakeLevel(11), truth, 200)
            };

            float fitted = ModelCalibrator.FitSkill(targets, MakeSettings(0.7f), 0.1f);

            Assert.That(fitted, Is.EqualTo(0.3f).Within(0.15f), "The calibration did not find the skill the 'people' were simulated with.");
        }

        [Test]
        public void BuyScale_IsOne_WhenNobodyWasOffered()
        {
            CalibrationTarget target = new CalibrationTarget { level = MakeLevel(11), players = 10, offers = 0 };
            Assert.That(ModelCalibrator.FitBuyScale(new[] { target }, MakeSettings(0.5f)), Is.EqualTo(1f));
        }

        [Test]
        public void BuyScale_FollowsHowOftenPeopleBought()
        {
            PlayerModelSettings settings = MakeSettings(0.5f);
            LevelData level = MakeLevel(11);

            // Few players buy, so it takes many of them before the share that does is more than luck
            settings.populationSize = 600;

            float keen = ModelCalibrator.FitBuyScale(new[] { new CalibrationTarget { level = level, players = 10, offers = 10, purchases = 8 } }, settings);
            float reluctant = ModelCalibrator.FitBuyScale(new[] { new CalibrationTarget { level = level, players = 10, offers = 10, purchases = 1 } }, settings);

            Assert.That(keen, Is.GreaterThan(reluctant));
            Assert.That(settings.buyChanceOften * keen, Is.LessThanOrEqualTo(1.0001f), "A buy chance was pushed past certainty.");
        }

        [Test]
        public void Calibrate_LeavesTheOriginalSettingsAlone()
        {
            PlayerModelSettings start = MakeSettings(0.5f);
            List<CalibrationTarget> targets = new List<CalibrationTarget> { FakePeople(MakeLevel(12), MakeSettings(0.35f), 50) };

            PlayerModelSettings fitted = ModelCalibrator.Calibrate(targets, start, 60, null, 0.2f);
            created.Add(fitted);

            Assert.That(start.skillAverage, Is.EqualTo(0.5f));
            Assert.That(start.patienceMin, Is.EqualTo(2f));
            Assert.That(fitted, Is.Not.SameAs(start));
        }
    }
}

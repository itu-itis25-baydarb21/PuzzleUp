using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Players
{
    // What real people did on one level, as the calibration needs it
    public class CalibrationTarget
    {
        public string name;
        public LevelData level;

        // How many people played it, which also weighs the level in the fit
        public int players;
        public int passedFirstTry;
        public int gaveUp;
        public int offers;
        public int purchases;

        public float FirstTryRate => players > 0 ? (float)passedFirstTry / players : 0f;
        public float GiveUpRate => players > 0 ? (float)gaveUp / players : 0f;
    }

    // Tunes the player model to match real people. Three numbers are fitted, one after another,
    // each against the behaviour it most directly controls:
    //   1. average skill   <- how often people passed on the first try
    //   2. buy chances     <- how often people bought extra moves when offered
    //   3. patience        <- how often people said they would stop playing
    // Every candidate is judged by running the model on the very levels the people played.
    public static class ModelCalibrator
    {
        public static PlayerModelSettings Calibrate(IList<CalibrationTarget> targets, PlayerModelSettings start, int simulatedPlayers, StringBuilder log, float skillStep = 0.05f)
        {
            PlayerModelSettings fitted = Object.Instantiate(start);
            fitted.name = start.name + " (calibrated)";
            fitted.populationSize = simulatedPlayers;

            fitted.skillAverage = FitSkill(targets, fitted, skillStep);
            log?.AppendLine("Average skill: " + start.skillAverage.ToString("0.00", CultureInfo.InvariantCulture) + " -> " + fitted.skillAverage.ToString("0.00", CultureInfo.InvariantCulture));

            float scale = FitBuyScale(targets, fitted);
            fitted.buyChanceSometimes = Mathf.Clamp01(start.buyChanceSometimes * scale);
            fitted.buyChanceOften = Mathf.Clamp01(start.buyChanceOften * scale);
            log?.AppendLine("Buy chances: " + Pair(start.buyChanceSometimes, start.buyChanceOften) + " -> " + Pair(fitted.buyChanceSometimes, fitted.buyChanceOften)
                + (TotalOffers(targets) == 0 ? " (no offers were made to people, so left as they were)" : ""));

            float shift = FitPatienceShift(targets, fitted);
            fitted.patienceMin = start.patienceMin + shift;
            fitted.patienceMax = start.patienceMax + shift;
            log?.AppendLine("Patience: " + Pair(start.patienceMin, start.patienceMax) + " -> " + Pair(fitted.patienceMin, fitted.patienceMax));

            return fitted;
        }

        // The average skill whose first-try pass rates are closest to the people's, weighing each
        // level by how many people played it
        public static float FitSkill(IList<CalibrationTarget> targets, PlayerModelSettings settings, float step = 0.05f)
        {
            float original = settings.skillAverage;
            float best = original;
            float bestError = float.MaxValue;

            for (float skill = step; skill < 1f - step / 2f; skill += step)
            {
                settings.skillAverage = skill;

                float error = 0f;
                foreach (CalibrationTarget target in targets)
                {
                    LevelReport model = LevelAnalyzer.Run(target.level, settings);
                    float gap = model.FirstAttemptPassRate - target.FirstTryRate;
                    error += target.players * gap * gap;
                }

                if (error < bestError)
                {
                    bestError = error;
                    best = skill;
                }
            }

            settings.skillAverage = original;
            return Mathf.Round(best * 100f) / 100f;
        }

        // How much to scale the buy chances by so the model's buy rate matches the people's
        public static float FitBuyScale(IList<CalibrationTarget> targets, PlayerModelSettings settings)
        {
            int offers = TotalOffers(targets);
            if (offers == 0) return 1f;

            int purchases = 0;
            foreach (CalibrationTarget target in targets) purchases += target.purchases;
            float humanRate = (float)purchases / offers;

            int modelOffers = 0, modelPurchases = 0;
            foreach (CalibrationTarget target in targets)
            {
                LevelReport model = LevelAnalyzer.Run(target.level, settings);
                modelOffers += model.nearMissOffers;
                modelPurchases += model.purchases;
            }

            if (modelOffers == 0 || modelPurchases == 0) return 1f;

            float modelRate = (float)modelPurchases / modelOffers;

            // Never past certainty for the keenest spenders
            float limit = settings.buyChanceOften > 0f ? 1f / settings.buyChanceOften : 10f;
            return Mathf.Clamp(humanRate / modelRate, 0f, limit);
        }

        // How far to move the whole patience range so the model's quit rate matches how often
        // people said they would stop
        public static float FitPatienceShift(IList<CalibrationTarget> targets, PlayerModelSettings settings)
        {
            float originalMin = settings.patienceMin;
            float originalMax = settings.patienceMax;
            float best = 0f;
            float bestError = float.MaxValue;

            for (float shift = -1.5f; shift <= 4.01f; shift += 0.5f)
            {
                if (originalMin + shift < 0.5f) continue;

                settings.patienceMin = originalMin + shift;
                settings.patienceMax = originalMax + shift;

                float error = 0f;
                foreach (CalibrationTarget target in targets)
                {
                    LevelReport model = LevelAnalyzer.Run(target.level, settings);
                    float gap = model.QuitRate - target.GiveUpRate;
                    error += target.players * gap * gap;
                }

                if (error < bestError)
                {
                    bestError = error;
                    best = shift;
                }
            }

            settings.patienceMin = originalMin;
            settings.patienceMax = originalMax;
            return best;
        }

        private static int TotalOffers(IList<CalibrationTarget> targets)
        {
            int offers = 0;
            foreach (CalibrationTarget target in targets) offers += target.offers;
            return offers;
        }

        private static string Pair(float a, float b)
        {
            return a.ToString("0.00", CultureInfo.InvariantCulture) + "–" + b.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}

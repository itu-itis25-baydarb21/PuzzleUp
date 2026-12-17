using System.Collections.Generic;

namespace Match3Engine.Players
{
    // A value with its 95% confidence interval
    public struct Estimate
    {
        public float value;
        public float low;
        public float high;

        // Half the interval's width: the "±" figure
        public float Margin => (high - low) / 2f;
    }

    // Small statistics helpers for reporting how sure a number is
    public static class Stats
    {
        private const float z95 = 1.959964f;

        // A proportion such as a pass rate, with the Wilson score interval. Unlike the textbook
        // "p ± 1.96 SE", it stays inside 0..1 and behaves well for small samples and for rates near
        // 0 or 1, which is exactly the playtest case (10-20 people, levels everyone passes).
        public static Estimate Proportion(int successes, int trials)
        {
            if (trials <= 0) return new Estimate();

            float n = trials;
            float p = successes / n;
            float z2 = z95 * z95;
            float centre = (p + z2 / (2f * n)) / (1f + z2 / n);
            float spread = z95 * (float)System.Math.Sqrt(p * (1f - p) / n + z2 / (4f * n * n)) / (1f + z2 / n);

            // At none or all, the matching end is exactly 0 or 1; float rounding would leave it a hair off
            float low = successes <= 0 ? 0f : System.Math.Max(0f, centre - spread);
            float high = successes >= trials ? 1f : System.Math.Min(1f, centre + spread);

            return new Estimate { value = p, low = low, high = high };
        }

        // A mean with a normal-approximation interval (mean ± 1.96 standard errors)
        public static Estimate Mean(IList<float> values)
        {
            if (values == null || values.Count == 0) return new Estimate();

            float sum = 0f;
            foreach (float v in values) sum += v;
            float mean = sum / values.Count;

            if (values.Count == 1) return new Estimate { value = mean, low = mean, high = mean };

            float squares = 0f;
            foreach (float v in values) squares += (v - mean) * (v - mean);
            float sd = (float)System.Math.Sqrt(squares / (values.Count - 1));
            float margin = z95 * sd / (float)System.Math.Sqrt(values.Count);

            return new Estimate { value = mean, low = mean - margin, high = mean + margin };
        }

        public static float StandardDeviation(IList<float> values)
        {
            if (values == null || values.Count < 2) return 0f;

            float sum = 0f;
            foreach (float v in values) sum += v;
            float mean = sum / values.Count;

            float squares = 0f;
            foreach (float v in values) squares += (v - mean) * (v - mean);
            return (float)System.Math.Sqrt(squares / (values.Count - 1));
        }
    }
}

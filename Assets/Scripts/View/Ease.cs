using System.Collections;
using UnityEngine;

namespace Match3Engine.View
{
    // The easing curves and the one tween helper the feel layer uses
    public static class Ease
    {
        public static float OutCubic(float t)
        {
            float u = 1f - t;
            return 1f - u * u * u;
        }

        // Overshoots a little past 1 and settles back, the classic 1.70158 amount
        public static float OutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static float InCubic(float t)
        {
            return t * t * t;
        }

        // Board tweens run on game time, so the watch-mode speed buttons speed them up too
        public static IEnumerator Tween(float duration, System.Action<float> apply, System.Func<float, float> ease)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                apply(ease(t));
                yield return null;
            }

            apply(ease(1f));
        }
    }
}

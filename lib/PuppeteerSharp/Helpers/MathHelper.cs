using System;

namespace PuppeteerSharp.Helpers
{
    internal static class MathHelper
    {
        // JavaScript's Math.round rounds halves up (towards +Infinity). Math.Round
        // rounds them to even, or away from zero.
        internal static decimal RoundHalfUp(decimal value) => Math.Floor(value + 0.5m);

        // Adding 0.5 first would round 0.49999999999999994 up, because the sum is 1.
        internal static double RoundHalfUp(double value)
        {
            var floor = Math.Floor(value);
            return value - floor >= 0.5 ? floor + 1 : floor;
        }
    }
}

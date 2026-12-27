using System;

namespace PuppeteerSharp.Helpers
{
    internal static class MathHelper
    {
        // JavaScript's Math.round rounds halves up (towards +Infinity). Math.Round
        // rounds them to even, or away from zero.
        internal static decimal RoundHalfUp(decimal value) => Math.Floor(value + 0.5m);

        internal static double RoundHalfUp(double value) => Math.Floor(value + 0.5);
    }
}

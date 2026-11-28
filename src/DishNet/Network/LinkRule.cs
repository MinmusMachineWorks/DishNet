using System;

namespace DishNet.Network
{
    /// <summary>
    /// The range and strength parts of the link rule (docs/DESIGN.md §3), with no KSP types so
    /// they're easy to check by hand.
    /// </summary>
    public static class LinkRule
    {
        /// <summary>
        /// The range two antennas reach each other at, under the Standard model: the shorter of the
        /// two. 0 if either is 0.
        /// </summary>
        public static double Range(double a, double b)
        {
            if (a <= 0.0 || b <= 0.0) return 0.0;
            return Math.Min(a, b);
        }

        /// <summary>
        /// Link strength at <paramref name="distance"/> for a link of <paramref name="range"/>:
        /// 1 up to the knee, then <c>1 − u^power</c> with <c>u = (x − knee) / (1 − knee)</c>, 0 at
        /// the range and beyond.
        /// </summary>
        public static double Strength(double distance, double range)
        {
            if (range <= 0.0 || distance >= range) return 0.0;
            double x = distance / range;
            double knee = Config.StrengthKnee;
            if (x <= knee) return 1.0;
            double u = (x - knee) / (1.0 - knee);
            return Math.Max(0.0, 1.0 - Math.Pow(u, Config.StrengthPower));
        }
    }
}

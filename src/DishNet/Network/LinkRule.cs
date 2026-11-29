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
        /// The range two antennas reach each other at (§3, step 3, before the multiplier): the range
        /// model's answer, capped at each antenna's range times its clamp (RemoteTech's
        /// <c>CheckRange</c>). Standard is the shorter range; Root adds the square root of their
        /// product. 0 if either is 0.
        /// </summary>
        public static double Range(double a, double clampA, double b, double clampB, bool root)
        {
            if (a <= 0.0 || b <= 0.0) return 0.0;
            double model = root ? Math.Min(a, b) + Math.Sqrt(a * b) : Math.Min(a, b);
            return Math.Min(model, Math.Min(a * clampA, b * clampB));
        }

        /// <summary>
        /// The several-omnis bonus added to a vessel's longest omni: the other omnis' ranges times
        /// <paramref name="multiplier"/> (RemoteTech's <c>MultipleAntennaMultiplier</c>; 0 is off).
        /// </summary>
        public static double OmniBonus(double longest, double total, double multiplier) =>
            multiplier > 0.0 ? Math.Max(0.0, total - longest) * multiplier : 0.0;

        /// <summary>
        /// Whether a target at <paramref name="target"/> lies in a cone from <paramref name="from"/>
        /// centered on <paramref name="center"/>, with <paramref name="cosHalfAngle"/> the cosine of
        /// half the cone (RemoteTech's <c>IsInFieldOfView</c>). Directions are (x, y, z) offsets.
        /// </summary>
        public static bool InCone(double cx, double cy, double cz, double tx, double ty, double tz, double cosHalfAngle)
        {
            double cl = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            double tl = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            if (cl <= 0.0 || tl <= 0.0) return false;
            return (cx * tx + cy * ty + cz * tz) / (cl * tl) >= cosHalfAngle;
        }

        /// <summary>
        /// <see cref="InCone"/> with the center's direction already a unit vector
        /// (<paramref name="ux"/>, <paramref name="uy"/>, <paramref name="uz"/>): no square root when
        /// the cone is 180° or narrower.
        /// </summary>
        public static bool InUnitCone(double ux, double uy, double uz, double tx, double ty, double tz, double cosHalfAngle)
        {
            double squared = tx * tx + ty * ty + tz * tz;
            if (squared <= 0.0) return false;
            double dot = ux * tx + uy * ty + uz * tz;
            if (cosHalfAngle >= 0.0) return dot >= 0.0 && dot * dot >= cosHalfAngle * cosHalfAngle * squared;
            return dot >= cosHalfAngle * Math.Sqrt(squared);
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

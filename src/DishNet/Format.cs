using KSP.Localization;

namespace DishNet
{
    /// <summary>Number formatting for part menus and info.</summary>
    public static class Format
    {
        public static string Distance(double meters) => meters > 0.0 ? KSPUtil.PrintSI(meters, Localizer.Format("#autoLOC_7001411")) : Localizer.Format("#DishNet_None");

        public static string Rate(double ecPerSecond) => Localizer.Format("#DishNet_Rate", ecPerSecond.ToString("0.###"));

        /// <summary>A wait: "4.2 s" under 10 s, "42 s" under a minute, then stock's compact form ("3m 12s").</summary>
        public static string Wait(double seconds)
        {
            if (seconds < 0.0) seconds = 0.0;
            if (seconds < 60.0) return Localizer.Format("#DishNet_Seconds", seconds.ToString(seconds < 10.0 ? "0.0" : "0"));
            return KSPUtil.PrintDateDeltaCompact(seconds, true, true);
        }
    }
}

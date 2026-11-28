using KSP.Localization;

namespace DishNet
{
    /// <summary>Number formatting for part menus and info.</summary>
    public static class Format
    {
        public static string Distance(double meters) => meters > 0.0 ? KSPUtil.PrintSI(meters, Localizer.Format("#autoLOC_7001411")) : Localizer.Format("#DishNet_None");

        public static string Rate(double ecPerSecond) => Localizer.Format("#DishNet_Rate", ecPerSecond.ToString("0.###"));
    }
}

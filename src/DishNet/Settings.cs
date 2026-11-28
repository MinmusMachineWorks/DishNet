using KSP.Localization;

namespace DishNet
{
    /// <summary>Where commands to an uncrewed vessel come from (docs/DESIGN.md §7).</summary>
    public enum CommandsFrom
    {
        /// <summary>The nearest control source by path length: a ground station, a crewed control point or a staffed Uplink.</summary>
        NearestStation,
        /// <summary>Stock's rule: the same path as <c>ControlPath</c>, which goes to a home station whenever one can be reached.</summary>
        HomeStationFirst,
    }

    /// <summary>
    /// DishNet's difficulty settings, in the same section as stock CommNet's.
    /// </summary>
    public class DishNetParams : GameParameters.CustomParameterNode
    {
        public override string Title => Localizer.Format("#DishNet_Settings_Title");
        public override string DisplaySection => Localizer.Format("#autoLoc_6002170"); // stock CommNet's section
        public override string Section => "Advanced";
        public override int SectionOrder => 3;
        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;
        public override bool HasPresets => false;

        [GameParameters.CustomParameterUI("#DishNet_Settings_CommandsFrom", toolTip = "#DishNet_Settings_CommandsFrom_Tip")]
        public CommandsFrom commandsFrom = CommandsFrom.NearestStation;

        /// <summary>The current game's settings, or null outside a game.</summary>
        public static DishNetParams Current => HighLogic.CurrentGame?.Parameters.CustomParams<DishNetParams>();
    }
}

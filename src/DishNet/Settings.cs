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
    /// DishNet's difficulty settings, on a tab of their own. Stock's Advanced tab already has
    /// three columns (its own, CommNet's and LightLag's); KSP pages a tab with more than three,
    /// but draws every page at once, which breaks the window (docs/DESIGN.md §13).
    /// </summary>
    public class DishNetParams : GameParameters.CustomParameterNode
    {
        public override string Title => Localizer.Format("#DishNet_Settings_Network");
        public override string DisplaySection => Localizer.Format("#DishNet_Settings_Title");
        public override string Section => "DishNet";
        public override int SectionOrder => 1;
        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;
        public override bool HasPresets => false;

        [GameParameters.CustomParameterUI("#DishNet_Settings_CommandsFrom", toolTip = "#DishNet_Settings_CommandsFrom_Tip")]
        public CommandsFrom commandsFrom = CommandsFrom.NearestStation;

        /// <summary>The current game's settings, or null outside a game.</summary>
        public static DishNetParams Current => HighLogic.CurrentGame?.Parameters.CustomParams<DishNetParams>();
    }
}

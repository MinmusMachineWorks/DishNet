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

    /// <summary>How two antennas' ranges combine into the range they reach each other at (docs/DESIGN.md §3).</summary>
    public enum RangeModel
    {
        /// <summary>The shorter of the two.</summary>
        Standard,
        /// <summary>RemoteTech's root model: the shorter plus the square root of their product.</summary>
        Root,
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

    /// <summary>
    /// DishNet's range settings (docs/DESIGN.md §2, §3), RemoteTech's: the range model, a
    /// multiplier on every link's range, the clamps that cap how far the range model can stretch
    /// an antenna, and the several-omnis bonus. A second column on the DishNet tab.
    /// </summary>
    public class DishNetRangeParams : GameParameters.CustomParameterNode
    {
        public override string Title => Localizer.Format("#DishNet_Settings_Ranges");
        public override string DisplaySection => Localizer.Format("#DishNet_Settings_Title");
        public override string Section => "DishNet";
        public override int SectionOrder => 2;
        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;
        public override bool HasPresets => false;

        [GameParameters.CustomParameterUI("#DishNet_Settings_RangeModel", toolTip = "#DishNet_Settings_RangeModel_Tip")]
        public RangeModel rangeModel = RangeModel.Standard;

        [GameParameters.CustomFloatParameterUI("#DishNet_Settings_RangeMultiplier", toolTip = "#DishNet_Settings_RangeMultiplier_Tip",
            minValue = 0.1f, maxValue = 10f, stepCount = 100, displayFormat = "F1", addTextField = true)]
        public float rangeMultiplier = 1f;

        [GameParameters.CustomFloatParameterUI("#DishNet_Settings_OmniClamp", toolTip = "#DishNet_Settings_Clamp_Tip",
            minValue = 1f, maxValue = 1000f, stepCount = 1000, displayFormat = "F0", addTextField = true)]
        public float omniClamp = 100f;

        [GameParameters.CustomFloatParameterUI("#DishNet_Settings_DishClamp", toolTip = "#DishNet_Settings_Clamp_Tip",
            minValue = 1f, maxValue = 10000f, stepCount = 10000, displayFormat = "F0", addTextField = true)]
        public float dishClamp = 1000f;

        [GameParameters.CustomFloatParameterUI("#DishNet_Settings_MultipleOmni", toolTip = "#DishNet_Settings_MultipleOmni_Tip",
            minValue = 0f, maxValue = 1f, stepCount = 21, displayFormat = "F2", addTextField = true)]
        public float multipleAntennaMultiplier = 0f;

        /// <summary>The current game's range settings, or null outside a game.</summary>
        public static DishNetRangeParams Current => HighLogic.CurrentGame?.Parameters.CustomParams<DishNetRangeParams>();
    }
}

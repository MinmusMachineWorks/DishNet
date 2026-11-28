using KSP.Localization;

namespace DishNet.Modules
{
    /// <summary>
    /// Stock's science transmitter on every part with a DishNet antenna: added from a RemoteTech
    /// antenna's <c>TRANSMITTER</c> block, or renamed from a stock part's own
    /// <c>ModuleDataTransmitter</c> (GameData/DishNet/Transmitters.cfg). Its antenna power plays no
    /// part in DishNet's links, so the part info shows only the packet figures and the part menu
    /// hides stock's "Antenna Rating". Beside a <see cref="ModuleRTAntenna"/>, its "Antenna State"
    /// is hidden too: the antenna's status shows the transmitter's progress while it sends.
    /// <see cref="Vessel.DishNetVessel"/> uses it only while the part's antenna works.
    /// </summary>
    [KSPModule("#DishNet_Transmitter")]
    public class ModuleDishNetTransmitter : ModuleDataTransmitter
    {
        /// <summary>
        /// The part-menu section a DishNet antenna and its transmitter share, so range, status and
        /// the transmit buttons show together.
        /// </summary>
        public static BasePAWGroup Group => _group ?? (_group = new BasePAWGroup("DishNet", Localizer.Format("#DishNet_Group"), false));
        private static BasePAWGroup _group;

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            Fields[nameof(powerText)].guiActive = false;
            Fields[nameof(powerText)].guiActiveEditor = false;
            // A switchable antenna's status shows this transmitter's progress while it sends.
            if (part.FindModuleImplementing<ModuleRTAntenna>() != null) Fields[nameof(statusText)].guiActive = false;
            JoinGroup(this);
        }

        public override string GetInfo() =>
            Localizer.Format("#DishNet_Info_Transmitter", packetSize.ToString("0.0"), (packetSize / packetInterval).ToString("0.0##"),
                (packetResourceCost / packetInterval).ToString("0.0#"));

        public override string GetModuleDisplayName() => Localizer.Format("#DishNet_Transmitter");

        /// <summary>
        /// Puts a module's part-menu lines in <see cref="Group"/>: its fields, and its buttons when
        /// <paramref name="buttons"/> is set. An antenna's on/off buttons stay out: stock's part menu
        /// moves a line that appears inside a section to the section's end (docs/DESIGN.md §13),
        /// and outside one they keep their place.
        /// </summary>
        public static void JoinGroup(PartModule module, bool buttons = true)
        {
            foreach (BaseField field in module.Fields) field.group = Group;
            if (!buttons) return;
            foreach (BaseEvent e in module.Events) e.group = Group;
        }
    }
}

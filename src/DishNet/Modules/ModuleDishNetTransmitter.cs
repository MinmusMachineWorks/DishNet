using KSP.Localization;

namespace DishNet.Modules
{
    /// <summary>
    /// The science transmitter DishNet's patch adds from a RemoteTech antenna's <c>TRANSMITTER</c>
    /// block (GameData/DishNet/Transmitters.cfg). It's stock's transmitter; its antenna power
    /// plays no part in DishNet's links, so the part info shows only the packet figures, and
    /// <see cref="Vessel.DishNetVessel"/> uses it only while the part's antenna works.
    /// </summary>
    [KSPModule("#DishNet_Transmitter")]
    public class ModuleDishNetTransmitter : ModuleDataTransmitter
    {
        public override string GetInfo() =>
            Localizer.Format("#DishNet_Info_Transmitter", packetSize.ToString("0.0"), (packetSize / packetInterval).ToString("0.0##"),
                (packetResourceCost / packetInterval).ToString("0.0#"));

        public override string GetModuleDisplayName() => Localizer.Format("#DishNet_Transmitter");
    }
}

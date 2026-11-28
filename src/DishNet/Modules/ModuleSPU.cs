namespace DishNet.Modules
{
    /// <summary>
    /// RemoteTech's signal processor on probe cores. DishNet uses it only to carry the
    /// command-station keys: a part with <c>IsRTCommandStation</c> makes the vessel a multi-hop
    /// control source once <c>ceil(RTCommandMinCrew / 3)</c> pilots (at least 1) are aboard
    /// (docs/DESIGN.md §12, pick 14).
    /// </summary>
    [KSPModule("#DishNet_SPU")]
    public class ModuleSPU : PartModule
    {
        [KSPField(isPersistant = true)] public bool IsRTCommandStation = false;
        [KSPField(isPersistant = true)] public int RTCommandMinCrew = 6;

        /// <summary>Pilots this part needs to act as a command station.</summary>
        public int PilotsNeeded => System.Math.Max(1, (RTCommandMinCrew + 2) / 3);

        public override string GetInfo() =>
            IsRTCommandStation ? KSP.Localization.Localizer.Format("#DishNet_Info_CommandStation", PilotsNeeded) : "";
    }

    /// <summary>RemoteTech's marker on antenna parts. DishNet reads nothing from it; it's here so RT's configs load.</summary>
    public class ModuleSPUPassive : PartModule { }
}

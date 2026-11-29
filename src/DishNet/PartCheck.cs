using DishNet.Modules;
using UnityEngine;

namespace DishNet
{
    /// <summary>
    /// Once, at the first main menu: logs how the parts came out of the config passes
    /// (docs/DESIGN.md §6, layer 2), so a mod's patch that went wrong shows in the log.
    /// <list type="bullet">
    /// <item>Each auto antenna (<c>Fallback.cfg</c>), with what it was made from, so it can get a
    /// hand-made patch.</item>
    /// <item>Each part with a DishNet antenna and no science transmitter.</item>
    /// <item>A count of parts with DishNet antennas.</item>
    /// </list>
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class PartCheck : MonoBehaviour
    {
        private void Start()
        {
            int antennas = 0, auto = 0, missing = 0;
            foreach (AvailablePart info in PartLoader.LoadedPartsList)
            {
                Part prefab = info.partPrefab;
                if (prefab == null) continue;
                bool hasAntenna = false, hasTransmitter = false, hasSurfaceUplink = false;
                foreach (PartModule module in prefab.Modules)
                {
                    if (module is ModuleRTAntenna antenna)
                    {
                        hasAntenna = true;
                        if (antenna.auto)
                        {
                            auto++;
                            Log.Info($"auto antenna: {info.name} ({antenna.AutoSummary})");
                        }
                    }
                    else if (module is ModuleRTAntennaPassive) hasAntenna = true;
                    else if (module is ModuleSurfaceUplink) hasSurfaceUplink = true;
                    else if (module is ModuleDataTransmitter) hasTransmitter = true;
                }
                if (!hasAntenna && !hasSurfaceUplink) continue;
                antennas++;
                if (!hasTransmitter)
                {
                    missing++;
                    Log.Warn($"{info.name} has a DishNet antenna and no science transmitter");
                }
            }
            Log.Info($"parts with DishNet antennas: {antennas}, auto: {auto}, without a transmitter: {missing}");
            Destroy(this);
        }
    }
}

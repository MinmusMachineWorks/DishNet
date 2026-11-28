using CommNet;
using UnityEngine;

namespace DishNet.Network
{
    /// <summary>
    /// Stock's network component, building a <see cref="DishNetwork"/> instead of a
    /// <see cref="CommNetwork"/>. Stock's <c>ResetNetwork</c> isn't virtual, so this class
    /// doesn't run stock's <c>Awake</c> (which calls it) and resets the network itself.
    /// </summary>
    public class DishNetNetwork : CommNetNetwork
    {
        protected override void Awake()
        {
            ReplaceStockVesselModules();
            Instance = this;
            if (HighLogic.LoadedScene == GameScenes.TRACKSTATION)
                GameEvents.onPlanetariumTargetChanged.Add(OnMapFocusChange);
            GameEvents.OnGameSettingsApplied.Add(ResetDishNet);
            ResetDishNet();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            GameEvents.OnGameSettingsApplied.Remove(ResetDishNet);
        }

        /// <summary>A new, empty network: stations re-read, then every node re-adds itself.</summary>
        public void ResetDishNet()
        {
            Stations.Refresh();
            CommNet = new DishNetwork();
            GameEvents.CommNet.OnNetworkInitialized.Fire();
        }

        /// <summary>Asks for a rebuild on the next frame (after a station's range changes).</summary>
        public void RequestRebuild() => queueRebuild = true;

        /// <summary>
        /// A vessel created before the stock module was taken out of the module list (one loaded
        /// in the same scene as the patch) still has stock's <see cref="CommNetVessel"/>; give it
        /// DishNet's.
        /// </summary>
        private static void ReplaceStockVesselModules()
        {
            if (FlightGlobals.Vessels == null) return;
            foreach (global::Vessel v in FlightGlobals.Vessels)
            {
                if (v == null || v.Connection == null || v.Connection is Vessel.DishNetVessel) continue;
                Log.Info($"replacing {v.Connection.GetType().Name} on {v.vesselName}");
                CommNetVessel old = v.Connection;
                v.Connection = v.gameObject.AddComponent<Vessel.DishNetVessel>();
                Object.Destroy(old);
            }
        }
    }
}

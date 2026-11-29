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

        private float _lastRebuild = float.MinValue;

        /// <summary>
        /// Stock's rebuild timer, held to one timer rebuild per <c>minRebuildSeconds</c> of real
        /// time (DishNet.cfg): in high time warp stock's timer fires about once a frame (docs/DESIGN.md
        /// §13, "Performance"). A rebuild that's asked for, or that new nodes need, isn't held.
        /// What started each rebuild is counted for <see cref="RebuildStats"/>.
        /// </summary>
        protected override void Update()
        {
            bool queued = queueRebuild;
            bool dirty = commNet != null && commNet.IsDirty;
            float now = Time.realtimeSinceStartup;
            if (!queued && !dirty && now - _lastRebuild < Config.MinRebuildSeconds) return;
            double before = prevUpdate;
            base.Update();
            if (prevUpdate != before)
            {
                _lastRebuild = now;
                RebuildStats.Started(queued, dirty);
            }
        }

        /// <summary>Asks for a rebuild on the next frame (after a station's range changes).</summary>
        public void RequestRebuild() => queueRebuild = true;

        /// <summary>
        /// A player's change to the network (a dish's target, a dish opened or closed, a vessel's
        /// network): rebuilds on the next frame, not at stock's next timer rebuild, up to 5 s of game
        /// time away with the vessel unpacked. Nothing outside flight and the Tracking Station.
        /// </summary>
        public static void Changed() => (Instance as DishNetNetwork)?.RequestRebuild();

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

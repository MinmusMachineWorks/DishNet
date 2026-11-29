using System;
using System.Collections.Generic;
using DishNet.Network;
using Expansions.Serenity.DeployedScience.Runtime;
using KSP.Localization;

namespace DishNet.Modules
{
    /// <summary>
    /// The dish a Breaking Ground central station gets from its cluster's antennas, such as the
    /// HG-48 (docs/DESIGN.md §6). Stock adds a working antenna's power to the station
    /// (<c>ModuleGroundExpControl</c>); DishNet gives the station a dish instead, read from stock's
    /// cluster records (<see cref="DeployedScience"/>), so it works loaded or unloaded.
    /// <list type="bullet">
    /// <item>It exists while the cluster is powered and has an enabled antenna part besides the
    /// station. Its numbers come from the largest such antenna's power by
    /// <see cref="AntennaTiers"/>; two don't add up. It draws nothing of its own.</item>
    /// <item>Its target defaults to Mission Control. The button is for a kerbal on EVA beside the
    /// station (stock's 20 m), and isn't delayed: LightLag delays only the active vessel's.</item>
    /// </list>
    /// </summary>
    [KSPModule("#DishNet_DeployedDish")]
    public class ModuleDeployedDish : PartModule
    {
        /// <summary>The dish's target, saved as on any DishNet dish.</summary>
        [KSPField(isPersistant = true)] public string RTAntennaTarget = DishTarget.MissionControlId.ToString();

        [KSPField(guiName = "#DishNet_DishRange", guiActive = true, guiActiveUnfocused = true, unfocusedRange = 20f)]
        public string GUI_DishRange = "";

        private float _nextGui;

        public DishTarget Target => DishTarget.Parse(RTAntennaTarget);

        /// <summary>The target an unloaded station's dish has, from its saved state.</summary>
        public DishTarget TargetUnloaded(ProtoPartModuleSnapshot snapshot)
        {
            string saved = RTAntennaTarget;
            snapshot?.moduleValues?.TryGetValue(nameof(RTAntennaTarget), ref saved);
            return DishTarget.Parse(saved);
        }

        /// <summary>
        /// The dish the station with part <paramref name="stationPartId"/> (its <c>persistentId</c>)
        /// has now: false with none.
        /// </summary>
        public static bool ClusterDish(uint stationPartId, out TierAntenna dish)
        {
            dish = default;
            DeployedScience science = DeployedScience.Instance;
            if (science == null || science.DeployedScienceClusters == null) return false;
            if (!science.DeployedScienceClusters.TryGetValue(stationPartId, out DeployedScienceCluster cluster) || cluster == null) return false;
            if (!cluster.IsPowered || cluster.AntennaParts == null) return false;
            double power = 0.0;
            List<DeployedSciencePart> antennas = cluster.AntennaParts;
            for (int i = 0; i < antennas.Count; i++)
            {
                DeployedSciencePart antenna = antennas[i];
                if (antenna == null || !antenna.Enabled || antenna.PartId == stationPartId) continue;
                power = Math.Max(power, antenna.AntennaBoosterPower);
            }
            if (power <= 0.0) return false;
            dish = AntennaTiers.For(AntennaType.DIRECT, power);
            return dish.Dish > 0.0 || dish.Omni > 0.0;
        }

        public override void OnStart(StartState state)
        {
            ModuleDishNetTransmitter.JoinGroup(this);
            UpdateGui();
        }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || UnityEngine.Time.time < _nextGui) return;
            _nextGui = UnityEngine.Time.time + 1f;
            UpdateGui();
        }

        private void UpdateGui()
        {
            TierAntenna dish = default;
            bool has = HighLogic.LoadedSceneIsFlight && ClusterDish(part.persistentId, out dish) && dish.Dish > 0.0;
            GUI_DishRange = has ? Format.Distance(dish.Dish) : "";
            Fields[nameof(GUI_DishRange)].guiActive = Fields[nameof(GUI_DishRange)].guiActiveUnfocused = has;
            BaseEvent target = Events[nameof(EventTarget)];
            target.guiActive = target.guiActiveUnfocused = has;
            target.guiName = Localizer.Format("#DishNet_TargetIs", Target.DisplayName);
        }

        /// <summary>Moves the dish to the next target, as on any DishNet dish.</summary>
        [KSPEvent(guiActive = false, guiActiveUnfocused = true, externalToEVAOnly = true, unfocusedRange = 20f, guiName = "#DishNet_Target")]
        public void EventTarget()
        {
            List<DishTarget> all = DishTarget.All(vessel != null ? vessel.id : Guid.Empty);
            Guid current = Target.Id;
            int index = all.FindIndex(t => t.Id == current);
            RTAntennaTarget = all[(index + 1) % all.Count].ToString();
            UpdateGui();
        }
    }
}

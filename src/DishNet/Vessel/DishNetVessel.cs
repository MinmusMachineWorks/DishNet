using System.Collections.Generic;
using CommNet;
using DishNet.Modules;
using DishNet.Network;
using Experience.Effects;

namespace DishNet.Vessel
{
    /// <summary>
    /// A vessel's CommNet module. Stock still works out control points (crew, <c>multiHop</c>)
    /// and stock antenna power; this class adds the vessel's DishNet antennas (omnis, and dishes
    /// with their cones and targets) to its node, RT
    /// command stations, science gating by antenna, and the command path (docs/DESIGN.md §7).
    /// </summary>
    public class DishNetVessel : CommNetVessel
    {
        private readonly CommPath _commandPath = new CommPath();

        /// <summary>
        /// The path commands come along: to the nearest control source under "Commands from:
        /// Nearest station", or <see cref="CommNetVessel.ControlPath"/> under "Home station
        /// first". Empty with no connection. LightLag measures its delay along this path.
        /// </summary>
        public CommPath CommandPath => _commandPath;

        /// <summary>This vessel's node as DishNet's node type.</summary>
        public DishNode Node => comm as DishNode;

        protected override void OnStart()
        {
            VesselType type = vessel.vesselType;
            if (type == VesselType.Flag || type <= VesselType.Unknown || type == VesselType.DeployedSciencePart)
            {
                vessel.vesselModules.Remove(this);
                vessel.connection = null;
                Destroy(this);
                return;
            }
            comm = new DishNode(transform) { Vessel = vessel };
            comm.OnNetworkPreUpdate = OnNetworkPreUpdate;
            comm.OnNetworkPostUpdate = OnNetworkPostUpdate;
            comm.OnLinkCreateSignalModifier = GetSignalStrengthModifier;
            vessel.connection = this;
            networkInitialised = false;
            if (CommNetNetwork.Initialized) OnNetworkInitialized();
            GameEvents.CommNet.OnNetworkInitialized.Add(OnNetworkInitialized);
            if (HighLogic.LoadedScene == GameScenes.TRACKSTATION)
                GameEvents.onPlanetariumTargetChanged.Add(OnMapFocusChange);
        }

        protected override void UpdateComm()
        {
            base.UpdateComm();
            DishNode node = Node;
            if (node == null || vessel == null) return;

            double omni = 0.0, omniTotal = 0.0;
            node.Dishes.Clear();
            bool anyActive = false;
            bool commandStation = false;
            int pilots = -1;
            bool loaded = vessel.loaded;
            int count = loaded ? vessel.Parts.Count : vessel.protoVessel.protoPartSnapshots.Count;
            for (int p = 0; p < count; p++)
            {
                ProtoPartSnapshot snapshot = loaded ? null : vessel.protoVessel.protoPartSnapshots[p];
                Part part = loaded ? vessel.Parts[p] : snapshot.partInfo?.partPrefab;
                if (part == null) continue;
                for (int m = 0; m < part.Modules.Count; m++)
                {
                    PartModule module = part.Modules[m];
                    double range = 0.0;
                    if (module is ModuleRTAntenna antenna)
                    {
                        ProtoPartModuleSnapshot saved = loaded ? null : snapshot.FindModule(module, m);
                        range = loaded ? antenna.Omni : antenna.OmniUnloaded(saved);
                        double dish = loaded ? antenna.Dish : antenna.DishUnloaded(saved);
                        if (dish > 0.0)
                        {
                            anyActive = true;
                            node.Dishes.Add(new Dish
                            {
                                Range = dish,
                                CosHalfAngle = antenna.CosHalfAngle,
                                Target = loaded ? antenna.Target : antenna.TargetUnloaded(saved),
                            });
                        }
                    }
                    else if (module is ModuleRTAntennaPassive passive)
                        range = passive.Omni;
                    else if (module is ModuleSPU spu && spu.IsRTCommandStation && !commandStation)
                    {
                        if (pilots < 0) pilots = CountPilots();
                        commandStation = pilots >= spu.PilotsNeeded;
                    }
                    if (range > 0.0)
                    {
                        anyActive = true;
                        omniTotal += range;
                        if (range > omni) omni = range;
                    }
                }
            }

            node.OmniRange = omni;
            node.OmniTotal = omniTotal;
            hasScienceAntenna = anyActive;
            if (commandStation)
            {
                node.isControlSource = true;
                node.isControlSourceMultiHop = true;
            }
        }

        /// <summary>Crew who can fly the vessel and aren't inactive, as stock counts them for control points.</summary>
        private int CountPilots()
        {
            int pilots = 0;
            List<ProtoCrewMember> crew = vessel.GetVesselCrew();
            for (int i = 0; i < crew.Count; i++)
                if (crew[i].HasEffect<FullVesselControlSkill>() && !crew[i].inactive) pilots++;
            return pilots;
        }

        protected override bool CreateControlConnection()
        {
            bool changed = base.CreateControlConnection();
            UpdateCommandPath();
            return changed;
        }

        private void UpdateCommandPath()
        {
            _commandPath.Clear();
            if (!IsConnected || comm == null) return;
            CommandsFrom mode = DishNetParams.Current?.commandsFrom ?? CommandsFrom.NearestStation;
            if (mode == CommandsFrom.NearestStation && comm.Net is DishNetwork net && net.FindNearestControlSource(comm, _commandPath))
                return;
            _commandPath.AddRange(controlPath);
            _commandPath.UpdateFromPath();
        }

        /// <summary>
        /// Stock's choice of transmitter, limited to parts whose DishNet antenna is working: a
        /// <c>ModuleRTAntenna</c> that's on and powered, or an unlocked passive omni.
        /// </summary>
        public override IScienceDataTransmitter GetBestTransmitter()
        {
            if (!IsConnected || !IsConnectedHome || !vessel.loaded) return null;
            IScienceDataTransmitter best = null;
            float bestScore = float.MaxValue;
            for (int p = 0; p < vessel.Parts.Count; p++)
            {
                Part part = vessel.Parts[p];
                if (!PartCanTransmit(part)) continue;
                for (int m = 0; m < part.Modules.Count; m++)
                {
                    if (!(part.Modules[m] is IScienceDataTransmitter transmitter) || !transmitter.CanTransmit()) continue;
                    float score = ScienceUtil.GetTransmitterScore(transmitter);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = transmitter;
                    }
                }
            }
            return best;
        }

        private static bool PartCanTransmit(Part part)
        {
            for (int m = 0; m < part.Modules.Count; m++)
            {
                if (part.Modules[m] is ModuleRTAntenna antenna && antenna.CanTransmitScience) return true;
                if (part.Modules[m] is ModuleRTAntennaPassive passive && passive.Omni > 0.0) return true;
            }
            return false;
        }
    }
}

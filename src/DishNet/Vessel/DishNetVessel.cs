using System;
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
    /// command stations, Surface Uplinks (a command station, or a home station when staffed for
    /// science), science gating by antenna, and the command path (docs/DESIGN.md §7).
    /// </summary>
    public class DishNetVessel : CommNetVessel
    {
        private readonly CommPath _commandPath = new CommPath();

        /// <summary>
        /// The path commands come along: to the nearest control source under "Commands from:
        /// Nearest station", or <see cref="CommNetVessel.ControlPath"/> under "Home station
        /// first". Empty with no connection. LightLag measures its delay along this path.
        /// <para>Stock works an unloaded vessel's control out once, so on an unloaded vessel (other
        /// than the Tracking Station's camera vessel) this is the path when it unloaded or the scene
        /// started; <see cref="FindCommandPath"/> works it out now.</para>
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

        /// <summary>Adds a dish; a network-targeting one keeps the member the network aimed it at (<see cref="DishNetwork.AimNode"/>).</summary>
        private static void AddDish(DishNode node, double range, double cosHalfAngle, DishTarget target, long key) =>
            node.Dishes.Add(new Dish
            {
                Range = range,
                CosHalfAngle = cosHalfAngle,
                Target = target,
                Key = key,
                Aim = target.Kind == TargetKind.Network ? DishNetwork.Instance?.AimNode(key) : null,
            });

        protected override void UpdateComm()
        {
            base.UpdateComm();
            DishNode node = Node;
            if (node == null || vessel == null) return;

            double omni = 0.0, omniTotal = 0.0;
            node.Dishes.Clear();
            bool anyActive = false;
            bool commandStation = false, uplinkHome = false;
            Guid network = Guid.Empty;
            int pilots = -1;
            bool loaded = vessel.loaded;
            int count = loaded ? vessel.Parts.Count : vessel.protoVessel.protoPartSnapshots.Count;
            for (int p = 0; p < count; p++)
            {
                ProtoPartSnapshot snapshot = loaded ? null : vessel.protoVessel.protoPartSnapshots[p];
                Part part = loaded ? vessel.Parts[p] : snapshot.partInfo?.partPrefab;
                if (part == null) continue;
                uint flightId = loaded ? part.flightID : snapshot.flightID;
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
                            AddDish(node, dish, antenna.CosHalfAngle, loaded ? antenna.Target : antenna.TargetUnloaded(saved), Dish.KeyOf(flightId, m));
                        }
                    }
                    else if (module is ModuleDeployedDish deployed)
                    {
                        uint stationId = loaded ? part.persistentId : snapshot.persistentId;
                        if (ModuleDeployedDish.ClusterDish(stationId, out TierAntenna tier))
                        {
                            if (tier.Dish > 0.0)
                            {
                                anyActive = true;
                                ProtoPartModuleSnapshot saved = loaded ? null : snapshot.FindModule(module, m);
                                AddDish(node, tier.Dish, Math.Cos(tier.Angle * 0.5 * Math.PI / 180.0),
                                    loaded ? deployed.Target : deployed.TargetUnloaded(saved), Dish.KeyOf(flightId, m));
                            }
                            else range = tier.Omni;
                        }
                    }
                    else if (module is ModuleDishNetNetwork member && network == Guid.Empty)
                    {
                        network = loaded ? member.Network : ModuleDishNetNetwork.NetworkUnloaded(snapshot.FindModule(module, m));
                    }
                    else if (module is ModuleRTAntennaPassive passive)
                        range = passive.Omni;
                    else if (module is ModuleSPU spu && spu.IsRTCommandStation && !commandStation)
                    {
                        if (pilots < 0) pilots = CountPilots();
                        commandStation = pilots >= spu.PilotsNeeded;
                    }
                    else if (module is ModuleSurfaceUplink uplink)
                    {
                        ProtoPartModuleSnapshot saved = loaded ? null : snapshot.FindModule(module, m);
                        if (loaded ? uplink.Working : uplink.WorkingUnloaded(saved, vessel))
                        {
                            range = uplink.OmniRange;
                            uplink.Staffing(vessel, out bool command, out bool science, out _, out _);
                            commandStation |= command;
                            uplinkHome |= science;
                        }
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
            node.NetworkId = network;
            hasScienceAntenna = anyActive;
            // A staffed science Uplink makes the vessel a home station (§7). Stock never sets a
            // vessel's isHome, so it's set here on every update.
            node.isHome = uplinkHome;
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

        /// <summary>
        /// The command path from <paramref name="comm"/> on the network as it is now, chosen as
        /// <see cref="CommandPath"/> is, into <paramref name="path"/> (empty with none);
        /// <paramref name="scratch"/> holds stock's control path along the way.
        /// </summary>
        public static void FindCommandPath(CommNode comm, CommPath path, CommPath scratch)
        {
            path.Clear();
            if (comm?.Net == null) return;
            CommandsFrom mode = DishNetParams.Current?.commandsFrom ?? CommandsFrom.NearestStation;
            if (mode == CommandsFrom.NearestStation && comm.Net is DishNetwork net && net.FindNearestControlSource(comm, path)) return;
            path.Clear();
            scratch.Clear();
            if (!comm.Net.FindHome(comm, scratch)) comm.Net.FindClosestControlSource(comm, scratch);
            if (scratch.signal == CommNet.SignalStrength.None) return;
            path.AddRange(scratch);
            path.UpdateFromPath();
        }

        private void UpdateCommandPath()
        {
            long start = RebuildStats.Now;
            _commandPath.Clear();
            if (IsConnected && comm != null)
            {
                CommandsFrom mode = DishNetParams.Current?.commandsFrom ?? CommandsFrom.NearestStation;
                if (!(mode == CommandsFrom.NearestStation && comm.Net is DishNetwork net && net.FindNearestControlSource(comm, _commandPath)))
                {
                    _commandPath.AddRange(controlPath);
                    _commandPath.UpdateFromPath();
                }
            }
            RebuildStats.CommandPath(start);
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
                if (part.Modules[m] is ModuleSurfaceUplink uplink && uplink.Working) return true;
            }
            return false;
        }
    }
}

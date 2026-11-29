using System;
using System.Collections.Generic;
using KSP.Localization;

namespace DishNet.Network
{
    /// <summary>What a dish's target is (docs/DESIGN.md §4).</summary>
    public enum TargetKind
    {
        /// <summary>No target: the dish sees nothing.</summary>
        None,
        /// <summary>Whichever vessel is active.</summary>
        ActiveVessel,
        /// <summary>A body: the cone is centered on it.</summary>
        Body,
        /// <summary>A vessel, by its id.</summary>
        Vessel,
        /// <summary>A ground station, by its node name.</summary>
        Station,
        /// <summary>A network (<see cref="DishNetworks"/>): one member at a time.</summary>
        Network,
    }

    /// <summary>
    /// A dish's target, saved as RemoteTech saves it: a Guid string in <c>RTAntennaTarget</c>.
    /// <list type="bullet">
    /// <item>None is the empty Guid; the active vessel is RemoteTech's fixed Guid; a vessel is
    /// its <c>Vessel.id</c>.</item>
    /// <item>A body is RemoteTech's Guid made from its name, so a RemoteTech save's body targets
    /// read the same.</item>
    /// <item>Mission Control is RemoteTech's Mission Control Guid. Any other ground station gets a
    /// Guid made from its node name the same way.</item>
    /// <item>A network is its id from the save (<see cref="DishNetworks"/>), which RemoteTech would
    /// read as an unknown vessel.</item>
    /// <item>An empty string (a dish never targeted) is the home body.</item>
    /// </list>
    /// </summary>
    public readonly struct DishTarget
    {
        public static readonly Guid ActiveVesselId = new Guid("35b89a0d664c43c6bec8d0840afc97b2");
        public static readonly Guid MissionControlId = new Guid("5105f5a9-d628-41c6-ad4b-21154e8fc488");

        public readonly TargetKind Kind;
        /// <summary>The saved Guid.</summary>
        public readonly Guid Id;
        /// <summary>The body, for a body target.</summary>
        public readonly CelestialBody Body;
        /// <summary>The station's node name, for a station target.</summary>
        public readonly string Station;

        private DishTarget(TargetKind kind, Guid id, CelestialBody body = null, string station = null)
        {
            Kind = kind;
            Id = id;
            Body = body;
            Station = station;
        }

        public static DishTarget None => new DishTarget(TargetKind.None, Guid.Empty);
        public static DishTarget ActiveVessel => new DishTarget(TargetKind.ActiveVessel, ActiveVesselId);
        public static DishTarget OfBody(CelestialBody body) => new DishTarget(TargetKind.Body, BodyId(body), body);
        public static DishTarget OfVessel(Guid id) => new DishTarget(TargetKind.Vessel, id);
        public static DishTarget OfStation(string name) => new DishTarget(TargetKind.Station, StationId(name), station: name);
        public static DishTarget OfNetwork(Guid id) => new DishTarget(TargetKind.Network, id);

        /// <summary>The home body, the target of a dish nobody has targeted yet.</summary>
        public static DishTarget Home
        {
            get
            {
                CelestialBody home = FlightGlobals.GetHomeBody();
                return home != null ? OfBody(home) : None;
            }
        }

        /// <summary>The string saved in <c>RTAntennaTarget</c>.</summary>
        public override string ToString() => Id.ToString();

        private static readonly Dictionary<string, DishTarget> Parsed = new Dictionary<string, DishTarget>();

        /// <summary>Reads a saved target. Anything that isn't a Guid is no target.</summary>
        public static DishTarget Parse(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return Home;
            if (Parsed.TryGetValue(saved, out DishTarget known) && (known.Kind != TargetKind.Station || Stations.Has(known.Station))) return known;
            DishTarget target;
            if (!TryParseGuid(saved, out Guid id) || id == Guid.Empty) target = None;
            else if (id == ActiveVesselId) target = ActiveVessel;
            else if (id == MissionControlId) target = Stations.MissionControl != null ? OfStation(Stations.MissionControl) : new DishTarget(TargetKind.Station, id);
            else if (BodyById(id) is CelestialBody body) target = OfBody(body);
            else if (Stations.ByGuid(id) is string station) target = OfStation(station);
            else if (DishNetworks.Has(id)) target = OfNetwork(id);
            else target = OfVessel(id);
            // Kept: bodies, the active vessel, none, and stations once the stations are known. Not
            // kept: vessels and networks, since a network made later can have an id read before.
            bool keep = target.Kind == TargetKind.Station ? target.Station != null : target.Kind != TargetKind.Vessel && target.Kind != TargetKind.Network;
            if (keep) Parsed[saved] = target;
            return target;
        }

        private static bool TryParseGuid(string s, out Guid id)
        {
            try
            {
                id = new Guid(s);
                return true;
            }
            catch (FormatException)
            {
                id = Guid.Empty;
                return false;
            }
            catch (OverflowException)
            {
                id = Guid.Empty;
                return false;
            }
        }

        /// <summary>The name shown on the part menu's target button.</summary>
        public string DisplayName
        {
            get
            {
                switch (Kind)
                {
                    case TargetKind.ActiveVessel: return Localizer.Format("#DishNet_Target_ActiveVessel");
                    case TargetKind.Body: return Body.displayName.LocalizeRemoveGender();
                    case TargetKind.Network: return DishNetworks.NameOf(Id) ?? Localizer.Format("#DishNet_Target_None");
                    case TargetKind.Station:
                        return Station != null ? Stations.DisplayName(Station) : Localizer.Format("#DishNet_Target_MissionControl");
                    case TargetKind.Vessel:
                        global::Vessel vessel = FlightGlobals.FindVessel(Id);
                        if (vessel != null) return vessel.GetDisplayName();
                        ProtoVessel proto = FindProtoVessel(Id);
                        return proto != null ? Localizer.Format(proto.vesselName) : Localizer.Format("#DishNet_Target_Unknown");
                    default: return Localizer.Format("#DishNet_Target_None");
                }
            }
        }

        /// <summary>
        /// Every target a dish on <paramref name="own"/> can pick, in the order the part-menu button
        /// cycles them: the active vessel; networks by name; ground stations, Mission Control first;
        /// bodies, each planet followed by its moons; other vessels by name; then no target.
        /// </summary>
        public static List<DishTarget> All(Guid own)
        {
            var list = new List<DishTarget> { ActiveVessel };
            foreach (KeyValuePair<Guid, string> network in DishNetworks.All()) list.Add(OfNetwork(network.Key));
            if (Stations.Names.Count == 0) list.Add(new DishTarget(TargetKind.Station, MissionControlId));
            foreach (string station in Stations.Names) list.Add(OfStation(station));
            if (FlightGlobals.Bodies != null && FlightGlobals.Bodies.Count > 0)
                AddBodies(FlightGlobals.Bodies[0], list);
            var vessels = new List<KeyValuePair<string, Guid>>();
            if (HighLogic.CurrentGame?.flightState != null && !HighLogic.LoadedSceneIsFlight && HighLogic.LoadedScene != GameScenes.TRACKSTATION)
            {
                foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels)
                    if (pv.vesselID != own && Targetable(pv.vesselType)) vessels.Add(new KeyValuePair<string, Guid>(Localizer.Format(pv.vesselName), pv.vesselID));
            }
            else if (FlightGlobals.Vessels != null)
            {
                foreach (global::Vessel v in FlightGlobals.Vessels)
                    if (v != null && v.id != own && Targetable(v.vesselType)) vessels.Add(new KeyValuePair<string, Guid>(v.GetDisplayName(), v.id));
            }
            vessels.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.CurrentCultureIgnoreCase));
            foreach (KeyValuePair<string, Guid> v in vessels) list.Add(OfVessel(v.Value));
            list.Add(None);
            return list;
        }

        private static void AddBodies(CelestialBody body, List<DishTarget> list)
        {
            list.Add(OfBody(body));
            foreach (CelestialBody child in body.orbitingBodies) AddBodies(child, list);
        }

        /// <summary>Vessels a dish can target: not debris, flags, asteroids, kerbals on EVA or deployed science.</summary>
        internal static bool Targetable(VesselType type) =>
            type > VesselType.Unknown && type != VesselType.Debris && type != VesselType.SpaceObject && type != VesselType.Flag
            && type != VesselType.EVA && type != VesselType.DeployedScienceController && type != VesselType.DeployedSciencePart;

        private static ProtoVessel FindProtoVessel(Guid id)
        {
            if (HighLogic.CurrentGame?.flightState == null) return null;
            foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels)
                if (pv.vesselID == id) return pv;
            return null;
        }

        private static Dictionary<Guid, CelestialBody> _bodies;

        private static CelestialBody BodyById(Guid id)
        {
            if (_bodies == null || _bodies.Count == 0)
            {
                _bodies = new Dictionary<Guid, CelestialBody>();
                if (FlightGlobals.Bodies != null)
                    foreach (CelestialBody body in FlightGlobals.Bodies) _bodies[BodyId(body)] = body;
            }
            return _bodies.TryGetValue(id, out CelestialBody found) ? found : null;
        }

        /// <summary>RemoteTech's Guid for a body (<c>RTUtil.Guid(CelestialBody)</c>).</summary>
        public static Guid BodyId(CelestialBody body) => NameGuid(body.GetName());

        /// <summary>A station's Guid: RemoteTech's Mission Control Guid for Mission Control, else made from its node name.</summary>
        public static Guid StationId(string name) => name == Stations.MissionControl ? MissionControlId : NameGuid(name);

        /// <summary>
        /// RemoteTech's name-to-Guid rule: the name's characters, repeated to fill 16 bytes (each
        /// character's low byte).
        /// </summary>
        public static Guid NameGuid(string name)
        {
            if (string.IsNullOrEmpty(name)) return Guid.Empty;
            var bytes = new byte[16];
            for (int i = 0, j = 0; i < 16; ++i, ++j)
            {
                if (j >= name.Length) j = 0;
                bytes[i] = (byte)name[j];
            }
            int a = (bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3];
            short b = (short)((bytes[4] << 8) | bytes[5]);
            short c = (short)((bytes[6] << 8) | bytes[7]);
            return new Guid(a, b, c, bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15]);
        }
    }
}

using CommNet;
using Contracts;
using ContractConfigurator;
using DishNet.Network;
using KSP.Localization;
using UnityEngine;

namespace DishNet.Contracts
{
    /// <summary>
    /// The vessel is a multi-hop control source (§9): a stock control point, an RT command
    /// station or a staffed Uplink. Contract Configurator's own situation checks say where.
    /// </summary>
    public class CommandStationFactory : ParameterFactory
    {
        public override ContractParameter Generate(Contract contract) => new CommandStationParameter(title);
    }

    public class CommandStationParameter : DishNetParameter
    {
        public CommandStationParameter() : this(null) { }

        public CommandStationParameter(string title) : base(title)
        {
            if (string.IsNullOrEmpty(title)) this.title = Localizer.Format("#DishNet_CC_CommandStation");
        }

        protected override bool Meets(global::Vessel vessel)
        {
            CommNode node = Net.NodeOf(vessel);
            return node != null && node.isControlSource && node.isControlSourceMultiHop;
        }
    }

    /// <summary>The vessel is a home station: a staffed Uplink with its scientist (§9, §7).</summary>
    public class ScienceStationFactory : ParameterFactory
    {
        public override ContractParameter Generate(Contract contract) => new ScienceStationParameter(title);
    }

    public class ScienceStationParameter : DishNetParameter
    {
        public ScienceStationParameter() : this(null) { }

        public ScienceStationParameter(string title) : base(title)
        {
            if (string.IsNullOrEmpty(title)) this.title = Localizer.Format("#DishNet_CC_ScienceStation");
        }

        protected override bool Meets(global::Vessel vessel) => Net.NodeOf(vessel)?.isHome ?? false;
    }

    /// <summary>
    /// The vessel's nearest command source, the one "Commands from: Nearest station" would pick
    /// whatever the setting is (§9), is <c>vessel</c> (a contract vessel), or <c>station</c> (a
    /// ground station's name), or with neither, a vessel in <c>targetBody</c>'s sphere of influence.
    /// </summary>
    public class ControlledFromFactory : ParameterFactory
    {
        protected VesselIdentifier vessel;
        protected string station;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<VesselIdentifier>(configNode, "vessel", x => vessel = x, this, (VesselIdentifier)null);
            valid &= ConfigNodeUtil.ParseValue<string>(configNode, "station", x => station = x, this, (string)null);
            valid &= ConfigNodeUtil.MutuallyExclusive(configNode, new[] { "vessel" }, new[] { "station" }, this);
            if (vessel == null && station == null) valid &= ValidateTargetBody(configNode);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) =>
            new ControlledFromParameter(vessel?.identifier, station, vessel == null && station == null ? targetBody : null, title);
    }

    public class ControlledFromParameter : DishNetParameter
    {
        protected string vesselKey, station;
        private float _nextTitle;

        public ControlledFromParameter() : this(null, null, null, null) { }

        public ControlledFromParameter(string vesselKey, string station, CelestialBody body, string title) : base(title)
        {
            this.vesselKey = vesselKey;
            this.station = station;
            targetBody = body;
        }

        protected override string GetParameterTitle()
        {
            if (!string.IsNullOrEmpty(title)) return title;
            if (vesselKey != null) return Localizer.Format("#DishNet_CC_ControlledFrom", ContractVesselTracker.GetDisplayName(vesselKey));
            if (station != null) return Localizer.Format("#DishNet_CC_ControlledFrom", DishNet.Network.Stations.DisplayName(station));
            return Localizer.Format("#DishNet_CC_ControlledFromBody", targetBody != null ? targetBody.displayName : "?");
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            if (vesselKey != null) node.AddValue("vesselKey", vesselKey);
            if (station != null) node.AddValue("station", station);
            if (targetBody != null) node.AddValue("targetBody", targetBody.name);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            vesselKey = node.GetValue("vesselKey");
            station = node.GetValue("station");
            targetBody = ConfigNodeUtil.ParseValue<CelestialBody>(node, "targetBody", (CelestialBody)null);
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            if (vesselKey == null || Time.unscaledTime < _nextTitle) return;
            _nextTitle = Time.unscaledTime + 1f;
            GetTitle();
        }

        protected override bool Meets(global::Vessel vessel)
        {
            CommNode source = Net.NearestControlSource(Net.NodeOf(vessel));
            if (source == null) return false;
            if (vesselKey != null)
            {
                global::Vessel wanted = ContractVesselTracker.Instance?.GetAssociatedVessel(vesselKey);
                return wanted != null && source is DishNode dish && dish.Vessel == wanted;
            }
            if (station != null) return !(source is DishNode) && source.name == station;
            return targetBody != null && source is DishNode d && d.Vessel != null && d.Vessel.mainBody == targetBody;
        }
    }

    /// <summary>
    /// The vessel's path home has at least <c>minHops</c> links, so it goes through a relay (§9);
    /// with <c>uncrewedOnly</c>, every relay on it is uncrewed.
    /// </summary>
    public class RelayHopsFactory : ParameterFactory
    {
        protected int minHops;
        protected bool uncrewedOnly;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<int>(configNode, "minHops", x => minHops = x, this, 2, x => Validation.GE(x, 1));
            valid &= ConfigNodeUtil.ParseValue<bool>(configNode, "uncrewedOnly", x => uncrewedOnly = x, this, false);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) => new RelayHopsParameter(minHops, uncrewedOnly, title);
    }

    public class RelayHopsParameter : DishNetParameter
    {
        protected int minHops;
        protected bool uncrewedOnly;
        private readonly CommPath _path = new CommPath();

        public RelayHopsParameter() : this(2, false, null) { }

        public RelayHopsParameter(int minHops, bool uncrewedOnly, string title) : base(title)
        {
            this.minHops = minHops;
            this.uncrewedOnly = uncrewedOnly;
            if (string.IsNullOrEmpty(title))
                this.title = Localizer.Format(uncrewedOnly ? "#DishNet_CC_RelayHopsUncrewed" : "#DishNet_CC_RelayHops", minHops - 1);
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("minHops", minHops);
            node.AddValue("uncrewedOnly", uncrewedOnly);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            minHops = ConfigNodeUtil.ParseValue<int>(node, "minHops", 2);
            uncrewedOnly = ConfigNodeUtil.ParseValue<bool>(node, "uncrewedOnly", false);
        }

        protected override bool Meets(global::Vessel vessel)
        {
            if (!Net.PathHome(Net.NodeOf(vessel), _path) || _path.Count < minHops) return false;
            if (!uncrewedOnly) return true;
            // The relays: every node on the path but its ends.
            for (int i = 0; i < _path.Count - 1; i++)
                if (Net.Crewed(_path[i].b)) return false;
            return true;
        }
    }
}

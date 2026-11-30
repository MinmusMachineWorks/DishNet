using Contracts;
using ContractConfigurator;
using KSP.Localization;
using UnityEngine;

namespace DishNet.Contracts
{
    /// <summary>RT's <c>KSCConnectivity</c>: the vessel has a path home (or, with <c>hasConnectivity = false</c>, none).</summary>
    public class KSCConnectivityFactory : ParameterFactory
    {
        protected bool hasConnectivity;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<bool>(configNode, "hasConnectivity", x => hasConnectivity = x, this, true);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) => new KSCConnectivityParameter(hasConnectivity, title);
    }

    public class KSCConnectivityParameter : DishNetParameter
    {
        protected bool hasConnectivity;

        public KSCConnectivityParameter() : this(true, null) { }

        public KSCConnectivityParameter(bool hasConnectivity, string title) : base(title)
        {
            this.hasConnectivity = hasConnectivity;
            this.title = string.IsNullOrEmpty(title)
                ? Localizer.GetStringByTag(hasConnectivity ? "#cc.remotetech.param.KSCConnectivity" : "#cc.remotetech.param.KSCConnectivity.x")
                : title;
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("hasConnectivity", hasConnectivity);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            hasConnectivity = ConfigNodeUtil.ParseValue<bool>(node, "hasConnectivity", true);
        }

        protected override bool Meets(global::Vessel vessel) => Net.ConnectedHome(Net.NodeOf(vessel), false) == hasConnectivity;
    }

    /// <summary>RT's <c>VesselConnectivity</c>: a direct link between the vessel and the named one (or, with <c>hasConnectivity = false</c>, none).</summary>
    public class VesselConnectivityFactory : ParameterFactory
    {
        protected bool hasConnectivity;
        protected VesselIdentifier vessel;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<bool>(configNode, "hasConnectivity", x => hasConnectivity = x, this, true);
            valid &= ConfigNodeUtil.ParseValue<VesselIdentifier>(configNode, "vessel", x => vessel = x, this);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) => new VesselConnectivityParameter(vessel.identifier, hasConnectivity, title);
    }

    public class VesselConnectivityParameter : DishNetParameter
    {
        protected bool hasConnectivity;
        protected string vesselKey;
        private float _nextTitle;

        public VesselConnectivityParameter() : this(null, true, null) { }

        public VesselConnectivityParameter(string vesselKey, bool hasConnectivity, string title) : base(title)
        {
            this.vesselKey = vesselKey;
            this.hasConnectivity = hasConnectivity;
        }

        protected override string GetParameterTitle() => !string.IsNullOrEmpty(title) ? title
            : Localizer.Format(hasConnectivity ? "#cc.remotetech.param.VesselConnectivity" : "#cc.remotetech.param.VesselConnectivity.x",
                ContractVesselTracker.GetDisplayName(vesselKey));

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("hasConnectivity", hasConnectivity);
            node.AddValue("vesselKey", vesselKey);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            hasConnectivity = ConfigNodeUtil.ParseValue<bool>(node, "hasConnectivity", true);
            vesselKey = node.GetValue("vesselKey");
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            // The other vessel's name can change, or it can be picked later.
            if (Time.unscaledTime < _nextTitle) return;
            _nextTitle = Time.unscaledTime + 1f;
            GetTitle();
        }

        protected override bool Meets(global::Vessel vessel)
        {
            global::Vessel other = ContractVesselTracker.Instance?.GetAssociatedVessel(vesselKey);
            CommNet.CommNode a = Net.NodeOf(vessel), b = Net.NodeOf(other);
            bool linked = a != null && b != null && a != b && a.ContainsKey(b);
            return linked == hasConnectivity;
        }
    }

    /// <summary>
    /// RT's <c>SignalDelay</c>: the one-way delay along the vessel's command path, in seconds,
    /// between <c>minSignalDelay</c> and <c>maxSignalDelay</c>. RT measures to the KSC; DishNet
    /// measures the command path on purpose, so it matches the delay LightLag applies (§9).
    /// </summary>
    public class SignalDelayFactory : ParameterFactory
    {
        protected double minSignalDelay, maxSignalDelay;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "minSignalDelay", x => minSignalDelay = x, this, 0.0, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "maxSignalDelay", x => maxSignalDelay = x, this, double.MaxValue, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.AtLeastOne(configNode, new[] { "minSignalDelay", "maxSignalDelay" }, this);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) => new SignalDelayParameter(minSignalDelay, maxSignalDelay, title);
    }

    public class SignalDelayParameter : DishNetParameter
    {
        protected double minSignalDelay, maxSignalDelay;

        public SignalDelayParameter() : this(0.0, double.MaxValue, null) { }

        public SignalDelayParameter(double minSignalDelay, double maxSignalDelay, string title) : base(title)
        {
            this.minSignalDelay = minSignalDelay;
            this.maxSignalDelay = maxSignalDelay;
            if (!string.IsNullOrEmpty(title)) return;
            string count = maxSignalDelay == double.MaxValue ? Localizer.Format("#cc.param.count.atLeast", minSignalDelay.ToString("N1"))
                : minSignalDelay == 0.0 ? Localizer.Format("#cc.param.count.atMost", maxSignalDelay.ToString("N1"))
                : Localizer.Format("#cc.param.count.between", minSignalDelay.ToString("N1"), maxSignalDelay.ToString("N1"));
            this.title = Localizer.Format("#cc.remotetech.param.SignalDelay", count);
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("minSignalDelay", minSignalDelay);
            node.AddValue("maxSignalDelay", maxSignalDelay);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            minSignalDelay = ConfigNodeUtil.ParseValue<double>(node, "minSignalDelay", 0.0);
            maxSignalDelay = ConfigNodeUtil.ParseValue<double>(node, "maxSignalDelay", double.MaxValue);
        }

        protected override bool Meets(global::Vessel vessel)
        {
            double delay = Net.CommandDelay(Net.NodeOf(vessel));
            return delay >= minSignalDelay && delay <= maxSignalDelay;
        }
    }
}

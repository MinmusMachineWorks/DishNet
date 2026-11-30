using System;
using System.Collections.Generic;
using Contracts;
using ContractConfigurator;
using DishNet.Modules;
using DishNet.Network;
using KSP.Localization;

namespace DishNet.Contracts
{
    /// <summary>
    /// <c>HasAntenna</c> in both syntaxes (§9). It replaces Contract Configurator's own type of
    /// the same name (a type from another assembly wins), and hands Contract Configurator's syntax
    /// (<c>antennaType</c> RELAY, TRANSMIT or EITHER, <c>minAntennaPower</c>,
    /// <c>maxAntennaPower</c>: stock's antenna power) back to it unchanged. RT's syntax
    /// (<c>antennaType</c> Omni or Dish, <c>minRange</c>, <c>maxRange</c>, <c>targetBody</c>,
    /// <c>activeVessel</c>, <c>minCount</c>, <c>maxCount</c>) reads DishNet's
    /// <c>ModuleRTAntenna</c>; with no antenna-power key, a node is RT's.
    /// </summary>
    public class HasAntennaFactory : ContractConfigurator.HasAntennaFactory
    {
        private bool _rt;
        private int _minCount, _maxCount;
        private bool _activeVessel;
        private double _minRange, _maxRange;
        private HasAntennaParameter.AntennaType? _type;

        public override bool Load(ConfigNode configNode)
        {
            string type = configNode.GetValue("antennaType");
            _rt = !(configNode.HasValue("minAntennaPower") || configNode.HasValue("maxAntennaPower"))
                || (type != null && (type.Equals("Omni", StringComparison.OrdinalIgnoreCase) || type.Equals("Dish", StringComparison.OrdinalIgnoreCase)));
            if (!_rt) return base.Load(configNode);

            // Contract Configurator's own Load reads the common keys, and wants an antenna power
            // and its own antenna types: give it a power of 0 and hold RT's type back.
            bool hasTargetBody = configNode.HasValue("targetBody");
            if (type != null) configNode.RemoveValue("antennaType");
            configNode.AddValue("minAntennaPower", 0);
            bool valid = base.Load(configNode);
            configNode.RemoveValue("minAntennaPower");
            if (type != null) configNode.AddValue("antennaType", type);

            // The base filled in the contract's target body; RT's syntax has none unless it's given.
            if (!hasTargetBody)
            {
                configNode.RemoveValue("targetBody");
                valid &= ConfigNodeUtil.ParseValue<CelestialBody>(configNode, "targetBody", x => _targetBody = x, this, (CelestialBody)null);
            }
            valid &= ConfigNodeUtil.ParseValue<int>(configNode, "minCount", x => _minCount = x, this, 1, x => Validation.GE(x, 0));
            valid &= ConfigNodeUtil.ParseValue<int>(configNode, "maxCount", x => _maxCount = x, this, int.MaxValue, x => Validation.GE(x, 0));
            valid &= ConfigNodeUtil.ParseValue<bool>(configNode, "activeVessel", x => _activeVessel = x, this, false);
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "minRange", x => _minRange = x, this, 0.0, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "maxRange", x => _maxRange = x, this, double.MaxValue, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<HasAntennaParameter.AntennaType?>(configNode, "antennaType", x => _type = x, this, (HasAntennaParameter.AntennaType?)null);
            valid &= ConfigNodeUtil.MutuallyExclusive(configNode, new[] { "activeVessel" }, new[] { "targetBody" }, this);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) => !_rt ? base.Generate(contract)
            : new HasAntennaParameter(_minCount, _maxCount, _targetBody, _activeVessel, _type, _minRange, _maxRange, title);
    }

    /// <summary>RT's <c>HasAntenna</c> on DishNet's antennas: how many of the vessel's antennas meet every filter given.</summary>
    public class HasAntennaParameter : DishNetParameter
    {
        public enum AntennaType { Dish, Omni }

        protected int minCount, maxCount;
        protected bool activeVessel;
        protected AntennaType? antennaType;
        protected double minRange, maxRange;

        /// <summary>One antenna as RT's filters see it.</summary>
        private struct Antenna
        {
            public bool IsDish, Activated, Powered;
            public double Range;
            public DishTarget Target;
        }

        private readonly List<Antenna> _antennas = new List<Antenna>();

        public HasAntennaParameter() : this(1, int.MaxValue, null, false, null, 0.0, double.MaxValue, null) { }

        public HasAntennaParameter(int minCount, int maxCount, CelestialBody targetBody, bool activeVessel, AntennaType? antennaType,
            double minRange, double maxRange, string title) : base(title)
        {
            this.minCount = minCount;
            this.maxCount = maxCount;
            this.targetBody = targetBody;
            this.activeVessel = activeVessel;
            this.antennaType = antennaType;
            this.minRange = minRange;
            this.maxRange = maxRange;
        }

        protected override string GetParameterTitle()
        {
            if (!string.IsNullOrEmpty(title)) return title;
            var parts = new List<string>();
            if (antennaType != null) parts.Add(Localizer.Format("#cc.remotetech.param.HasAntenna.type", antennaType == AntennaType.Dish ? "Dish" : "Omni"));
            if (activeVessel) parts.Add(Localizer.Format("#cc.remotetech.param.HasAntenna.target", Localizer.Format("#DishNet_Target_ActiveVessel")));
            else if (targetBody != null) parts.Add(Localizer.Format("#cc.remotetech.param.HasAntenna.target", targetBody.displayName));
            if (minRange > 0.0 || maxRange != double.MaxValue)
            {
                string count = maxRange == double.MaxValue ? Localizer.Format("#cc.param.count.atLeast", Format.Distance(minRange))
                    : minRange == 0.0 ? Localizer.Format("#cc.param.count.atMost", Format.Distance(maxRange))
                    : Localizer.Format("#cc.param.count.between", Format.Distance(minRange), Format.Distance(maxRange));
                parts.Add(Localizer.Format("#cc.remotetech.param.HasAntenna.range", count));
            }
            string antenna = Localizer.Format("#DishNet_CC_Antenna");
            return parts.Count == 0 ? antenna : antenna + ": " + string.Join(", ", parts);
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("minRange", minRange);
            if (maxRange != double.MaxValue) node.AddValue("maxRange", maxRange);
            if (targetBody != null) node.AddValue("targetBody", targetBody.name);
            node.AddValue("activeVessel", activeVessel);
            node.AddValue("minCount", minCount);
            node.AddValue("maxCount", maxCount);
            if (antennaType != null) node.AddValue("antennaType", antennaType);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            minRange = ConfigNodeUtil.ParseValue<double>(node, "minRange", 0.0);
            maxRange = ConfigNodeUtil.ParseValue<double>(node, "maxRange", double.MaxValue);
            targetBody = ConfigNodeUtil.ParseValue<CelestialBody>(node, "targetBody", (CelestialBody)null);
            activeVessel = ConfigNodeUtil.ParseValue<bool>(node, "activeVessel", false);
            minCount = ConfigNodeUtil.ParseValue<int>(node, "minCount", 1);
            maxCount = ConfigNodeUtil.ParseValue<int>(node, "maxCount", int.MaxValue);
            antennaType = ConfigNodeUtil.ParseValue<AntennaType?>(node, "antennaType", (AntennaType?)null);
        }

        protected override bool Meets(global::Vessel vessel)
        {
            Read(vessel);
            // RT also wants a body target's dish to reach the body from the home world.
            double bodyDistance = !activeVessel && targetBody != null && FlightGlobals.GetHomeBody() != null
                ? (FlightGlobals.GetHomeBody().position - targetBody.position).magnitude : 0.0;
            int count = 0;
            foreach (Antenna a in _antennas)
            {
                if (antennaType == AntennaType.Dish && !a.IsDish) continue;
                if (antennaType == AntennaType.Omni && a.IsDish) continue;
                if (activeVessel && !(!a.IsDish || a.Target.Kind == TargetKind.ActiveVessel)) continue;
                if (!activeVessel && targetBody != null && !(a.IsDish && a.Target.Kind == TargetKind.Body && a.Target.Body == targetBody)) continue;
                if (!a.Activated || !a.Powered) continue;
                if (a.Range < minRange || a.Range > maxRange || a.Range < bodyDistance) continue;
                count++;
            }
            return count >= minCount && count <= maxCount;
        }

        /// <summary>The vessel's DishNet antennas, from its parts when loaded, else from its saved modules.</summary>
        private void Read(global::Vessel vessel)
        {
            _antennas.Clear();
            bool loaded = vessel.loaded;
            int parts = loaded ? vessel.Parts.Count : vessel.protoVessel.protoPartSnapshots.Count;
            for (int p = 0; p < parts; p++)
            {
                ProtoPartSnapshot snapshot = loaded ? null : vessel.protoVessel.protoPartSnapshots[p];
                Part part = loaded ? vessel.Parts[p] : snapshot.partInfo?.partPrefab;
                if (part == null) continue;
                for (int m = 0; m < part.Modules.Count; m++)
                {
                    if (!(part.Modules[m] is ModuleRTAntenna antenna)) continue;
                    var a = new Antenna { IsDish = antenna.IsDish };
                    if (loaded)
                    {
                        a.Activated = antenna.IsRTActive && !antenna.IsRTBroken;
                        a.Powered = antenna.IsRTPowered;
                        a.Range = Math.Max(antenna.Omni, antenna.Dish);
                        a.Target = antenna.Target;
                    }
                    else
                    {
                        ProtoPartModuleSnapshot saved = snapshot.FindModule(antenna, m);
                        bool active = false, powered = false, broken = false;
                        if (saved?.moduleValues != null)
                        {
                            saved.moduleValues.TryGetValue("IsRTActive", ref active);
                            saved.moduleValues.TryGetValue("IsRTPowered", ref powered);
                            saved.moduleValues.TryGetValue("IsRTBroken", ref broken);
                        }
                        a.Activated = active && !broken;
                        a.Powered = powered;
                        a.Range = Math.Max(antenna.OmniUnloaded(saved), antenna.DishUnloaded(saved));
                        a.Target = antenna.TargetUnloaded(saved);
                    }
                    _antennas.Add(a);
                }
            }
        }
    }
}

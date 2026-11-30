using System;
using System.Collections.Generic;
using CommNet;
using Contracts;
using ContractConfigurator;
using ContractConfigurator.Parameters;
using DishNet.Modules;
using KSP.Localization;
using UnityEngine;

namespace DishNet.Contracts
{
    /// <summary>
    /// What a coverage check counts (§9, "Coverage"): with <c>uncrewedOnly</c>, only uncrewed
    /// vessels with uncrewed paths home; the point's own omni (<c>terminalRange</c> in meters, or
    /// <c>terminalPart</c>'s configured omni; none for what the network reaches at all); and the
    /// points' altitude (<c>altitude</c>, 10 km by default).
    /// </summary>
    public struct CoverageSpec
    {
        public bool UncrewedOnly;
        /// <summary>The point's omni range, m; infinity for none (what the network reaches).</summary>
        public double Terminal;
        public double Altitude;

        public string Key => $"{(UncrewedOnly ? 1 : 0)}|{Terminal:R}|{Altitude:R}";

        public static bool Load(ConfigNode node, IContractConfiguratorFactory obj, out CoverageSpec spec)
        {
            bool uncrewed = false;
            double range = 0.0, altitude = 10000.0;
            string part = null;
            bool valid = ConfigNodeUtil.ParseValue<bool>(node, "uncrewedOnly", x => uncrewed = x, obj, false);
            valid &= ConfigNodeUtil.ParseValue<double>(node, "terminalRange", x => range = x, obj, 0.0, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<string>(node, "terminalPart", x => part = x, obj, (string)null);
            valid &= ConfigNodeUtil.ParseValue<double>(node, "altitude", x => altitude = x, obj, 10000.0, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.MutuallyExclusive(node, new[] { "terminalRange" }, new[] { "terminalPart" }, obj);
            if (part != null)
            {
                range = PartOmni(part);
                if (!(range > 0.0))
                {
                    LoggingUtil.LogError(obj, "{0}: terminalPart '{1}' isn't a part with a DishNet omni", obj.ErrorPrefix(), part);
                    valid = false;
                }
            }
            spec = new CoverageSpec { UncrewedOnly = uncrewed, Terminal = range > 0.0 ? range : double.PositiveInfinity, Altitude = altitude };
            return valid;
        }

        /// <summary>A part's configured omni range, after every patch (a planet pack's scaling included); 0 with none.</summary>
        private static double PartOmni(string name)
        {
            AvailablePart part = PartLoader.getPartInfoByName(name.Replace('_', '.'));
            ModuleRTAntenna antenna = part?.partPrefab?.FindModuleImplementing<ModuleRTAntenna>();
            return antenna != null ? Math.Max(antenna.Mode1OmniRange, antenna.Mode0OmniRange) : 0.0;
        }

        public void Save(ConfigNode node)
        {
            node.AddValue("uncrewedOnly", UncrewedOnly);
            if (!double.IsInfinity(Terminal)) node.AddValue("terminalRange", Terminal);
            node.AddValue("altitude", Altitude);
        }

        public static CoverageSpec Read(ConfigNode node)
        {
            double terminal = ConfigNodeUtil.ParseValue<double>(node, "terminalRange", 0.0);
            return new CoverageSpec
            {
                UncrewedOnly = ConfigNodeUtil.ParseValue<bool>(node, "uncrewedOnly", false),
                Terminal = terminal > 0.0 ? terminal : double.PositiveInfinity,
                Altitude = ConfigNodeUtil.ParseValue<double>(node, "altitude", 10000.0),
            };
        }
    }

    /// <summary>
    /// A body's coverage (§9, "Coverage"): the share of 64 points on a Fibonacci lattice over the
    /// whole body, poles included, that a node with a path home reaches (<c>DishNetwork.Reaches</c>:
    /// DishNet's own link rule, line of sight included). The whole body is checked at one instant,
    /// on demand: again once the last answer is older than its caller allows (a few seconds for
    /// an active contract, a minute for an offer). The answers are saved, for a scene before the
    /// network is up.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToExistingCareerGames | ScenarioCreationOptions.AddToNewCareerGames,
        GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.SPACECENTER)]
    public class DishNetCoverage : ScenarioModule
    {
        public const int Points = 64;
        /// <summary>How old an answer an active contract accepts, in real seconds.</summary>
        public const float ActiveAge = 5f;
        /// <summary>How old an answer an offer accepts, in real seconds.</summary>
        public const float OfferAge = 60f;

        private struct Entry
        {
            public double Coverage;
            /// <summary>When it was worked out, in real time; -infinity for an answer loaded from the save.</summary>
            public float At;
        }

        public static DishNetCoverage Instance { get; private set; }
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        private static readonly Dictionary<string, Entry> Unsaved = new Dictionary<string, Entry>();

        public override void OnAwake()
        {
            base.OnAwake();
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>The share of <paramref name="body"/>'s points covered, between 0 and 1, no older than <paramref name="maxAge"/> real seconds when the network is up.</summary>
        public static double Coverage(CelestialBody body, CoverageSpec spec, float maxAge)
        {
            if (body == null) return 0.0;
            Dictionary<string, Entry> entries = Instance != null ? Instance._entries : Unsaved;
            string key = body.name + "|" + spec.Key;
            bool known = entries.TryGetValue(key, out Entry entry);
            if (Net.Ready && (!known || Time.unscaledTime - entry.At > maxAge))
            {
                entry = new Entry { Coverage = Compute(body, spec), At = Time.unscaledTime };
                entries[key] = entry;
                known = true;
            }
            return known ? entry.Coverage : 0.0;
        }

        private static double Compute(CelestialBody body, CoverageSpec spec)
        {
            Network.DishNetwork net = Net.Network;
            HashSet<CommNode> sources = Net.HomeNodes(spec.UncrewedOnly);
            double golden = Math.PI * (3.0 - Math.Sqrt(5.0));
            int covered = 0;
            Dictionary<CommNode, int> byNode = Config.DebugLog ? new Dictionary<CommNode, int>() : null;
            for (int i = 0; i < Points; i++)
            {
                double z = 1.0 - (2.0 * i + 1.0) / Points;
                double latitude = Math.Asin(z) * 180.0 / Math.PI;
                double longitude = (i * golden * 180.0 / Math.PI) % 360.0;
                Vector3d point = body.GetWorldSurfacePosition(latitude, longitude, spec.Altitude);
                bool any = false;
                foreach (CommNode source in sources)
                {
                    if (!net.Reaches(source, point, spec.Terminal)) continue;
                    any = true;
                    if (byNode == null) break;
                    byNode.TryGetValue(source, out int n);
                    byNode[source] = n + 1;
                }
                if (any) covered++;
            }
            if (byNode != null)
            {
                // Each node's own count: a point two nodes reach counts for both.
                var parts = new List<string>();
                foreach (KeyValuePair<CommNode, int> pair in byNode) parts.Add(Localizer.Format(pair.Key.displayName) + " " + pair.Value);
                Debug.Log($"[DishNet] coverage {body.name}|{spec.Key}: {covered}/{Points}; occluder radius {net.OccluderRadius(body) / 1000.0:N1} km (body {body.Radius / 1000.0:N1} km); points per node: {string.Join(", ", parts)}");
            }
            return (double)covered / Points;
        }

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            foreach (KeyValuePair<string, Entry> pair in _entries)
            {
                ConfigNode entry = node.AddNode("COVERAGE");
                entry.AddValue("key", pair.Key);
                entry.AddValue("coverage", pair.Value.Coverage);
            }
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            _entries.Clear();
            foreach (ConfigNode entry in node.GetNodes("COVERAGE"))
            {
                string key = entry.GetValue("key");
                double coverage = 0.0;
                if (key != null && entry.TryGetValue("coverage", ref coverage))
                    _entries[key] = new Entry { Coverage = coverage, At = float.NegativeInfinity };
            }
        }
    }

    /// <summary>RT's <c>CelestialBodyCoverage</c> parameter: <c>targetBody</c>'s coverage is at least <c>coverage</c> (0 to 1), with DishNet's coverage keys (<see cref="CoverageSpec"/>).</summary>
    public class CelestialBodyCoverageFactory : ParameterFactory
    {
        protected double coverage;
        protected CoverageSpec spec;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "coverage", x => coverage = x, this, 1.0, x => Validation.BetweenInclusive(x, 0.0, 1.0));
            valid &= CoverageSpec.Load(configNode, this, out spec);
            valid &= ValidateTargetBody(configNode);
            return valid;
        }

        public override ContractParameter Generate(Contract contract) =>
            ValidateTargetBody() ? new CelestialBodyCoverageParameter(coverage, spec, targetBody, title) : null;
    }

    /// <summary>
    /// Complete while the body's coverage is at least the share asked for. A drop counts only
    /// after it has lasted <see cref="DishNetParameter.Grace"/> seconds (§9, "Short dips don't count").
    /// </summary>
    public class CelestialBodyCoverageParameter : ContractConfiguratorParameter
    {
        protected double coverage;
        protected CoverageSpec spec;
        private double _current = -1.0, _lastMet = double.NegativeInfinity;
        private float _nextCheck;

        public CelestialBodyCoverageParameter() : this(0.0, default, null, null) { }

        public CelestialBodyCoverageParameter(double coverage, CoverageSpec spec, CelestialBody targetBody, string title) : base(title)
        {
            this.coverage = coverage;
            this.spec = spec;
            this.targetBody = targetBody;
            disableOnStateChange = false;
        }

        protected override string GetParameterTitle()
        {
            if (!string.IsNullOrEmpty(title)) return title;
            string body = targetBody != null ? targetBody.displayName : "?";
            return _current >= 0.0 && state != ParameterState.Complete
                ? Localizer.Format("#cc.remotetech.param.CelestialBodyCoverage.inProgress", body, (_current * 100).ToString("N0"), (coverage * 100).ToString("N0"))
                : Localizer.Format("#cc.remotetech.param.CelestialBodyCoverage", body, (coverage * 100).ToString("N0"));
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            node.AddValue("coverage", coverage);
            if (targetBody != null) node.AddValue("targetBody", targetBody.name);
            spec.Save(node);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            coverage = ConfigNodeUtil.ParseValue<double>(node, "coverage", 1.0);
            targetBody = ConfigNodeUtil.ParseValue<CelestialBody>(node, "targetBody", (CelestialBody)null);
            spec = CoverageSpec.Read(node);
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            if (targetBody == null || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!Net.Ready) return;
            _current = DishNetCoverage.Coverage(targetBody, spec, DishNetCoverage.ActiveAge);
            double now = Planetarium.GetUniversalTime();
            if (_current >= coverage) _lastMet = now;
            SetState(now - _lastMet < DishNetParameter.Grace ? ParameterState.Complete : ParameterState.Incomplete);
            GetTitle();
        }
    }

    /// <summary>RT's <c>CelestialBodyCoverage</c> requirement: <c>targetBody</c>'s coverage is between <c>minCoverage</c> and <c>maxCoverage</c> (0 to 1), with DishNet's coverage keys.</summary>
    public class CelestialBodyCoverageRequirement : ContractRequirement
    {
        protected double minCoverage, maxCoverage;
        protected CoverageSpec spec;

        public override bool LoadFromConfig(ConfigNode configNode)
        {
            bool valid = base.LoadFromConfig(configNode);
            checkOnActiveContract = configNode.HasValue("checkOnActiveContract") && checkOnActiveContract;
            valid &= ConfigNodeUtil.ParseValue<bool>(configNode, "invertRequirement", x => invertRequirement = x, this, false, x => Validation.EQ(x, false));
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "minCoverage", x => minCoverage = x, this, 0.0, x => Validation.BetweenInclusive(x, 0.0, 1.0));
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "maxCoverage", x => maxCoverage = x, this, 1.0, x => Validation.BetweenInclusive(x, 0.0, 1.0));
            valid &= CoverageSpec.Load(configNode, this, out spec);
            valid &= ValidateTargetBody(configNode);
            return valid;
        }

        public override void OnSave(ConfigNode configNode)
        {
            configNode.AddValue("minCoverage", minCoverage);
            configNode.AddValue("maxCoverage", maxCoverage);
            spec.Save(configNode);
        }

        public override void OnLoad(ConfigNode configNode)
        {
            minCoverage = ConfigNodeUtil.ParseValue<double>(configNode, "minCoverage", 0.0);
            maxCoverage = ConfigNodeUtil.ParseValue<double>(configNode, "maxCoverage", 1.0);
            spec = CoverageSpec.Read(configNode);
        }

        public override bool RequirementMet(ConfiguredContract contract)
        {
            if (!ValidateTargetBody()) return false;
            double coverage = DishNetCoverage.Coverage(targetBody, spec, DishNetCoverage.OfferAge);
            return coverage >= minCoverage && coverage <= maxCoverage;
        }

        protected override string RequirementText()
        {
            string body = targetBody == null ? Localizer.GetStringByTag("#cc.req.ProgressCelestialBody.genericBody") : targetBody.displayName;
            if (minCoverage > 0 && maxCoverage < 1.0)
                return Localizer.Format("#cc.scansat.req.SCANsatCoverage.between", (minCoverage * 100).ToString("N0"), (maxCoverage * 100).ToString("N0"), "DishNet", body);
            if (minCoverage > 0)
                return Localizer.Format("#cc.scansat.req.SCANsatCoverage.atLeast", (minCoverage * 100).ToString("N0"), "DishNet", body);
            return Localizer.Format("#cc.scansat.req.SCANsatCoverage.atMost", (maxCoverage * 100).ToString("N0"), "DishNet", body);
        }
    }
}

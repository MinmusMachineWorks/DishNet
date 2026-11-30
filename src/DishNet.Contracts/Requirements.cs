using System;
using CommNet;
using ContractConfigurator;
using ContractConfigurator.ExpressionParser;
using DishNet.Modules;
using DishNet.Network;
using KSP.Localization;

[assembly: KSPAssemblyDependency("DishNet", 0, 0)]

namespace DishNet.Contracts
{
    /// <summary>
    /// RT's <c>ActiveVesselRange</c>: a vessel in <c>targetBody</c>'s sphere of influence with a
    /// path home has an omni, or a dish aimed at the active vessel, longer than <c>range</c>.
    /// </summary>
    public class ActiveVesselRangeRequirement : ContractRequirement
    {
        protected double range;

        public override bool LoadFromConfig(ConfigNode configNode)
        {
            bool valid = base.LoadFromConfig(configNode);
            checkOnActiveContract = configNode.HasValue("checkOnActiveContract") && checkOnActiveContract;
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "range", x => range = x, this);
            valid &= ValidateTargetBody(configNode);
            return valid;
        }

        public override void OnSave(ConfigNode configNode) => configNode.AddValue("range", range);

        public override void OnLoad(ConfigNode configNode) => range = ConfigNodeUtil.ParseValue<double>(configNode, "range", 0.0);

        public override bool RequirementMet(ConfiguredContract contract)
        {
            if (!ValidateTargetBody() || !Net.Ready) return false;
            double best = 0.0;
            foreach (CommNode node in Net.HomeNodes(false))
            {
                if (!(node is DishNode dish) || dish.Vessel == null || dish.Vessel.mainBody != targetBody) continue;
                best = Math.Max(best, dish.OmniRange);
                foreach (Dish one in dish.Dishes)
                    if (one.Target.Kind == TargetKind.ActiveVessel) best = Math.Max(best, one.Range);
            }
            return best > range;
        }

        protected override string RequirementText()
        {
            string body = targetBody == null ? Localizer.GetStringByTag("#cc.req.ProgressCelestialBody.genericBody") : targetBody.displayName;
            return Localizer.Format(invertRequirement ? "#cc.remotetech.req.activeVesselRange.x" : "#cc.remotetech.req.activeVesselRange", body, (range / 1000.0).ToString("N0"));
        }
    }

    /// <summary>
    /// An unlocked part, from any mod, has a DishNet dish of at least <c>minRange</c> (with the
    /// range multiplier), so a contract can wait until a dish could reach its target (§9).
    /// </summary>
    public class DishRangeUnlockedRequirement : ContractRequirement
    {
        protected double minRange;

        public override bool LoadFromConfig(ConfigNode configNode)
        {
            bool valid = base.LoadFromConfig(configNode);
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "minRange", x => minRange = x, this, 0.0, x => Validation.GE(x, 0.0));
            return valid;
        }

        public override void OnSave(ConfigNode configNode) => configNode.AddValue("minRange", minRange);

        public override void OnLoad(ConfigNode configNode) => minRange = ConfigNodeUtil.ParseValue<double>(configNode, "minRange", 0.0);

        public override bool RequirementMet(ConfiguredContract contract) => LongestUnlockedDish() >= minRange;

        /// <summary>The longest DishNet dish on any unlocked part, with the range multiplier; 0 with none. Every part counts outside career.</summary>
        public static double LongestUnlockedDish()
        {
            double multiplier = DishNetRangeParams.Current?.rangeMultiplier ?? 1.0;
            double longest = 0.0;
            foreach (AvailablePart part in PartLoader.LoadedPartsList)
            {
                ModuleRTAntenna antenna = part?.partPrefab?.FindModuleImplementing<ModuleRTAntenna>();
                if (antenna == null || !(antenna.Mode1DishRange * multiplier > longest)) continue;
                if (ResearchAndDevelopment.Instance == null || (ResearchAndDevelopment.PartTechAvailable(part) && ResearchAndDevelopment.PartModelPurchased(part)))
                    longest = antenna.Mode1DishRange * multiplier;
            }
            return longest;
        }

        protected override string RequirementText() =>
            Localizer.Format(invertRequirement ? "#DishNet_CC_DishRangeUnlocked_x" : "#DishNet_CC_DishRangeUnlocked", Format.Distance(minRange));
    }

    /// <summary>
    /// DishNet's methods on a body in Contract Configurator's expressions (§9):
    /// <list type="bullet">
    /// <item><c>IsStar()</c>: KSP's own flag. Contract Configurator's <c>IsSun()</c> means only its
    /// first body, so a planet pack's second star would otherwise count as a planet.</item>
    /// <item><c>CompletedContract("type")</c>: a contract of that type with this body as its
    /// target has been completed, so a pack can run a chain per body (Contract Configurator's
    /// <c>CompleteContract</c> counts every body together).</item>
    /// <item><c>DishCanReach()</c>: an unlocked dish reaches this body from the home world at
    /// their farthest: the apoapses summed from each up to the body they both orbit (the home
    /// world's and a planet's; a home moon's own).</item>
    /// <item><c>NearestChild()</c>: the body orbiting this one with the smallest semi-major axis,
    /// null with none (Contract Configurator's lists have no minimum).</item>
    /// </list>
    /// </summary>
    public class DishNetExpressions : IExpressionParserRegistrer
    {
        public void RegisterExpressionParsers()
        {
            ExpressionParser<CelestialBody>.RegisterMethod(new Method<CelestialBody, bool>("IsStar", cb => cb != null && cb.isStar));
            ExpressionParser<CelestialBody>.RegisterMethod(new Method<CelestialBody, string, bool>("CompletedContract", CompletedContract, false));
            ExpressionParser<CelestialBody>.RegisterMethod(new Method<CelestialBody, CelestialBody>("NearestChild", NearestChild));
            ExpressionParser<CelestialBody>.RegisterMethod(new Method<CelestialBody, bool>("DishCanReach", DishCanReach, false));
        }

        private static bool DishCanReach(CelestialBody body)
        {
            CelestialBody home = FlightGlobals.GetHomeBody();
            if (body == null || home == null) return false;
            if (body == home) return true;
            // The apoapses (from each parent's center) from each body up to the one they both orbit.
            var homeChain = new System.Collections.Generic.Dictionary<CelestialBody, double>();
            double sum = 0.0;
            for (CelestialBody b = home; b != null; b = b.referenceBody == b ? null : b.referenceBody)
            {
                homeChain[b] = sum;
                if (b.orbit == null) break;
                sum += b.orbit.ApR;
            }
            double other = 0.0;
            for (CelestialBody b = body; b != null; b = b.referenceBody == b ? null : b.referenceBody)
            {
                if (homeChain.TryGetValue(b, out double fromHome)) return DishRangeUnlockedRequirement.LongestUnlockedDish() >= fromHome + other;
                if (b.orbit == null) break;
                other += b.orbit.ApR;
            }
            return false;
        }

        private static CelestialBody NearestChild(CelestialBody body)
        {
            CelestialBody nearest = null;
            if (body == null) return null;
            foreach (CelestialBody child in body.orbitingBodies)
                if (child?.orbit != null && (nearest == null || child.orbit.semiMajorAxis < nearest.orbit.semiMajorAxis)) nearest = child;
            return nearest;
        }

        private static bool CompletedContract(CelestialBody body, string type)
        {
            // Contract Configurator test-parses expressions while it loads, before any game's contracts exist.
            if (body == null || type == null || !global::Contracts.ContractSystem.loaded) return false;
            if (!ConfiguredContract.CompletedContractsByName.TryGetValue(type, out var list)) return false;
            foreach (ConfiguredContract contract in list)
                if (contract.targetBody == body) return true;
            return false;
        }
    }
}

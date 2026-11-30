using System;
using System.Collections.Generic;
using ContractConfigurator.Parameters;
using UnityEngine;

namespace DishNet.Contracts
{
    /// <summary>
    /// A vessel condition on DishNet's network (docs/DESIGN.md §9). Checked once a second while
    /// the network is up: every vessel in a vessel parameter group (which picks the vessel that
    /// meets it), else the active vessel only.
    /// <para>Short dips don't count (§9): a vessel that stops meeting the condition keeps meeting
    /// it until that has lasted <see cref="Grace"/> seconds of game time, so a point that drops out
    /// for a moment doesn't restart a hold (Contract Configurator's <c>Duration</c>).</para>
    /// </summary>
    public abstract class DishNetParameter : VesselParameter
    {
        /// <summary>How long, in game seconds, a failure has to last before it counts.</summary>
        public const double Grace = 60.0;

        private readonly Dictionary<Guid, double> _lastMet = new Dictionary<Guid, double>();
        private float _nextCheck;

        protected DishNetParameter(string title) : base(title) { }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!Net.Ready) return;
            if (GetParameterGroupHost() == null)
            {
                if (FlightGlobals.ActiveVessel != null) CheckVessel(FlightGlobals.ActiveVessel);
                return;
            }
            List<global::Vessel> vessels = FlightGlobals.Vessels;
            for (int i = 0; i < vessels.Count; i++)
                if (Net.NodeOf(vessels[i]) != null) CheckVessel(vessels[i]);
        }

        protected override bool CanCheckVesselMeetsCondition(global::Vessel vessel) =>
            Net.Ready && Net.NodeOf(vessel) != null && base.CanCheckVesselMeetsCondition(vessel);

        protected sealed override bool VesselMeetsCondition(global::Vessel vessel)
        {
            double now = Planetarium.GetUniversalTime();
            if (Meets(vessel))
            {
                _lastMet[vessel.id] = now;
                return true;
            }
            return _lastMet.TryGetValue(vessel.id, out double last) && now - last < Grace;
        }

        /// <summary>Whether <paramref name="vessel"/> meets the condition now; it has a DishNet node.</summary>
        protected abstract bool Meets(global::Vessel vessel);
    }
}

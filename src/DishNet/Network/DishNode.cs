using CommNet;
using UnityEngine;

namespace DishNet.Network
{
    /// <summary>
    /// A vessel's node. It carries the vessel's DishNet antennas, rebuilt by
    /// <see cref="Vessel.DishNetVessel"/> before each network rebuild. Ground stations stay
    /// stock <see cref="CommNode"/>s; their range comes from <see cref="Stations"/>.
    /// </summary>
    public class DishNode : CommNode
    {
        /// <summary>The longest active omni on the vessel, in meters; 0 with none (docs/DESIGN.md §3, step 2).</summary>
        public double OmniRange;

        /// <summary>The vessel this node belongs to.</summary>
        public global::Vessel Vessel { get; set; }

        public DishNode(Transform transform) : base(transform) { }

        public override string ToString() => base.ToString() + $" Omni={OmniRange:E2}";
    }
}

using System.Collections.Generic;
using CommNet;
using UnityEngine;

namespace DishNet.Network
{
    /// <summary>A working dish on a vessel: its range now, its cone and its target (docs/DESIGN.md §3, §4).</summary>
    public struct Dish
    {
        public double Range;
        /// <summary>Cosine of half the cone (<c>DishAngle</c> / 2).</summary>
        public double CosHalfAngle;
        public DishTarget Target;
    }

    /// <summary>
    /// A vessel's node. It carries the vessel's DishNet antennas, rebuilt by
    /// <see cref="Vessel.DishNetVessel"/> before each network rebuild. Ground stations stay
    /// stock <see cref="CommNode"/>s; their range comes from <see cref="Stations"/>.
    /// </summary>
    public class DishNode : CommNode
    {
        /// <summary>The longest active omni on the vessel, in meters; 0 with none (docs/DESIGN.md §3, step 2).</summary>
        public double OmniRange;

        /// <summary>Every active omni's range added up, for the several-omnis bonus.</summary>
        public double OmniTotal;

        /// <summary>The vessel's working dishes.</summary>
        public readonly List<Dish> Dishes = new List<Dish>();

        /// <summary>The vessel this node belongs to.</summary>
        public global::Vessel Vessel { get; set; }

        public DishNode(Transform transform) : base(transform) { }

        public override string ToString() => base.ToString() + $" Omni={OmniRange:E2} Dishes={Dishes.Count}";
    }
}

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
        /// <summary>Which dish this is, across rebuilds: <see cref="KeyOf"/>.</summary>
        public long Key;
        /// <summary>For a network target, the member it aims at this rebuild (set by <see cref="DishNetwork"/>); null with none.</summary>
        public CommNode Aim;

        // Worked out once per rebuild by DishNetwork.Prepare, from this rebuild's positions, so the
        // link check for each pair doesn't look the target up again. A network target's are worked
        // out from its Aim, again each time the aim changes.
        /// <summary>Whether <see cref="Direct"/>, <see cref="HasCone"/> and the unit vector are set.</summary>
        public bool Prepared;
        /// <summary>The node the dish targets directly (a vessel, station, the active vessel, or a network's member it aims at); null for a body or none.</summary>
        public CommNode Direct;
        /// <summary>Whether the cone has a center: false for no target, or a target that isn't in the network.</summary>
        public bool HasCone;
        /// <summary>Unit vector from the dish's vessel to the cone's center.</summary>
        public double Ux, Uy, Uz;

        /// <summary>A dish's key: its part's <c>flightID</c> and the module's index on the part, the same loaded or not.</summary>
        public static long KeyOf(uint flightId, int moduleIndex) => ((long)flightId << 8) | (uint)(moduleIndex & 0xFF);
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

        /// <summary>The network the vessel is in (<see cref="DishNetworks"/>); empty with none.</summary>
        public System.Guid NetworkId;

        /// <summary>The vessel's working dishes.</summary>
        public readonly List<Dish> Dishes = new List<Dish>();

        /// <summary>The vessel this node belongs to.</summary>
        public global::Vessel Vessel { get; set; }

        public DishNode(Transform transform) : base(transform) { }

        public override string ToString() => base.ToString() + $" Omni={OmniRange:E2} Dishes={Dishes.Count}";
    }
}

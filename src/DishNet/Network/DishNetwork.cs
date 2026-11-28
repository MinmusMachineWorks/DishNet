using System;
using System.Collections.Generic;
using CommNet;

namespace DishNet.Network
{
    /// <summary>
    /// The network: stock's <see cref="CommNetwork"/> with DishNet's link rule (docs/DESIGN.md §3)
    /// in place of stock's antenna-power rule, a distance tie-break in stock's path search (§7,
    /// Ties), and the command-path search (§7, "Commands from").
    /// </summary>
    public class DishNetwork : CommNetwork
    {
        /// <summary>The running network, or null when DishNet's network isn't up.</summary>
        public static DishNetwork Instance => CommNetNetwork.Instance != null ? CommNetNetwork.Instance.CommNet as DishNetwork : null;

        private readonly Dictionary<CommNode, double> _pathLength = new Dictionary<CommNode, double>();
        private readonly HashSet<CommNode> _done = new HashSet<CommNode>();
        private readonly Dictionary<CommNode, CommNode> _previous = new Dictionary<CommNode, CommNode>();

        /// <summary>How far a node reaches: a vessel's longest active omni, or a ground station's range.</summary>
        public static double RangeOf(CommNode node) => node is DishNode dish ? dish.OmniRange : Stations.RangeOf(node);

        /// <summary>
        /// The link rule (§3) for one pair. Range first (Standard: the shorter end), then line of
        /// sight (stock's occlusion), then plasma (stock's multiplier). Every link relays.
        /// </summary>
        protected override bool SetNodeConnection(CommNode a, CommNode b)
        {
            // Two ground stations never link, as in stock.
            if (a.isHome && b.isHome && !(a is DishNode) && !(b is DishNode))
            {
                Disconnect(a, b);
                return false;
            }

            double range = LinkRule.Range(RangeOf(a), RangeOf(b));
            if (range <= 0.0)
            {
                Disconnect(a, b);
                return false;
            }

            Vector3d aPos = a.precisePosition;
            Vector3d bPos = b.precisePosition;
            double distance = Distance(a, b);
            if (distance >= range)
            {
                Disconnect(a, b);
                return false;
            }

            if (distance > 0.0 && !TestOcclusion(aPos, a.occluder, bPos, b.occluder, distance))
            {
                Disconnect(a, b);
                return false;
            }

            double plasma = a.GetSignalStrengthMultiplier(b) * b.GetSignalStrengthMultiplier(a);
            double strength = LinkRule.Strength(distance, range) * plasma;
            if (!(strength > 0.0))
            {
                Disconnect(a, b);
                return false;
            }

            CommLink link = Connect(a, b, Math.Max(distance, 1e-7));
            link.strengthRR = link.strengthAR = link.strengthBR = strength;
            link.aCanRelay = link.bCanRelay = link.bothRelay = true;
            return true;
        }

        /// <summary>Distance between two nodes as stock measures it, with their distance offsets.</summary>
        public static double Distance(CommNode a, CommNode b)
        {
            double distance = (b.precisePosition - a.precisePosition).magnitude + a.distanceOffset + b.distanceOffset;
            return distance > 0.0 ? distance : 0.0;
        }

        /// <summary>
        /// Stock's search for the strongest path to a node that matches <paramref name="where"/>
        /// (used by <c>FindHome</c> and <c>FindClosestControlSource</c>), with one change: among
        /// paths of equal strength, the shorter wins. Under DishNet's curve many paths are at full
        /// strength, and stock would take whichever it found first.
        /// </summary>
        public override CommNode FindClosestWhere(CommNode start, CommPath path, Func<CommNode, CommNode, bool> where)
        {
            path?.Clear();
            if (start == null || where == null) return null;
            if (isDirty) Rebuild();

            IncrementPathingID();
            for (int i = nodes.Count; i-- > 0;)
            {
                CommNode node = nodes[i];
                node.bestCost = double.MinValue;
                node.bestLink = null;
                node.bestLinkNode = null;
                node.isInCandidateList = false;
            }
            _pathLength.Clear();
            candidates.Clear();
            start.bestCost = 1.0;
            start.pathingID = pathingID;
            _pathLength[start] = 0.0;
            candidates.Enqueue(start);
            start.isInCandidateList = true;

            while (candidates.Count > 0)
            {
                CommNode from = candidates.Dequeue();
                from.isInCandidateList = false;
                double fromLength = _pathLength[from];
                foreach (KeyValuePair<CommNode, CommLink> pair in from)
                {
                    CommNode to = pair.Key;
                    if (to == start) continue;
                    double strength = pair.Value.GetSignalStrength(start);
                    if (!(strength > 0.0)) continue;
                    double cost = from.bestCost * strength;
                    double length = fromLength + Distance(from, to);
                    double toLength = _pathLength.TryGetValue(to, out double known) ? known : double.MaxValue;
                    if (!Better(cost, length, to.bestCost, toLength)) continue;
                    to.bestCost = cost;
                    to.bestLinkNode = from;
                    to.bestLink = pair.Value;
                    to.pathingID = pathingID;
                    _pathLength[to] = length;
                    if (!to.isInCandidateList)
                    {
                        candidates.Enqueue(to);
                        to.isInCandidateList = true;
                    }
                }
            }

            CommNode best = null;
            double bestLength = double.MaxValue;
            for (int i = nodes.Count; i-- > 0;)
            {
                CommNode node = nodes[i];
                if (node == start || node.bestLinkNode == null || !where(start, node)) continue;
                double length = _pathLength[node];
                if (best == null || Better(node.bestCost, length, best.bestCost, bestLength))
                {
                    best = node;
                    bestLength = length;
                }
            }
            if (best == null) return null;
            if (path != null) BuildPath(start, best, path, n => n.bestLinkNode, n => n.bestLink);
            return best;
        }

        /// <summary>
        /// The command path under "Commands from: Nearest station" (§7): the shortest path, by
        /// length, to any control source (a ground station, a crewed control point within its
        /// <c>multiHop</c> rule, or a staffed Uplink). Returns false with no control source in reach.
        /// </summary>
        public bool FindNearestControlSource(CommNode start, CommPath path)
        {
            path?.Clear();
            if (start == null) return false;
            if (isDirty) Rebuild();

            _pathLength.Clear();
            _previous.Clear();
            _done.Clear();
            _pathLength[start] = 0.0;
            while (true)
            {
                CommNode current = null;
                double currentLength = double.MaxValue;
                foreach (KeyValuePair<CommNode, double> pair in _pathLength)
                {
                    if (_done.Contains(pair.Key) || pair.Value >= currentLength) continue;
                    current = pair.Key;
                    currentLength = pair.Value;
                }
                if (current == null) return false;
                if (current != start && (current.isHome || IsControlSource(start, current)))
                {
                    if (path != null) BuildPath(start, current, path, n => _previous[n], n => n[_previous[n]]);
                    return true;
                }
                _done.Add(current);
                foreach (KeyValuePair<CommNode, CommLink> pair in current)
                {
                    CommNode to = pair.Key;
                    if (_done.Contains(to) || !(pair.Value.GetSignalStrength(start) > 0.0)) continue;
                    double length = currentLength + Distance(current, to);
                    if (_pathLength.TryGetValue(to, out double known) && known <= length) continue;
                    _pathLength[to] = length;
                    _previous[to] = current;
                }
            }
        }

        /// <summary>Stronger wins; at equal strength (to a relative 1e-9), shorter wins.</summary>
        private static bool Better(double cost, double length, double otherCost, double otherLength)
        {
            double tolerance = 1e-9 * Math.Max(Math.Abs(cost), Math.Abs(otherCost));
            if (cost > otherCost + tolerance) return true;
            if (cost < otherCost - tolerance) return false;
            return length < otherLength;
        }

        /// <summary>Fills <paramref name="path"/> from start to end, as stock builds its paths.</summary>
        private static void BuildPath(CommNode start, CommNode end, CommPath path, Func<CommNode, CommNode> previous, Func<CommNode, CommLink> linkTo)
        {
            path.Clear();
            CommNode node = end;
            int guard = 0;
            while (node != start && guard++ < 10000)
            {
                CommNode before = previous(node);
                CommLink networkLink = linkTo(node);
                var link = new CommLink();
                link.Set(before, node, Distance(before, node), networkLink.GetSignalStrength(start));
                path.Insert(0, link);
                node = before;
            }
            path.UpdateFromPath();
        }
    }
}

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

        // The range settings and target lookups, fixed for one rebuild.
        private bool _root;
        private double _multiplier = 1.0, _omniClamp = 100.0, _dishClamp = 1000.0, _omniBonus;
        private readonly Dictionary<Guid, CommNode> _vesselNodes = new Dictionary<Guid, CommNode>();
        private readonly Dictionary<string, CommNode> _stationNodes = new Dictionary<string, CommNode>();
        private CommNode _activeNode;

        /// <summary>
        /// Reads the range settings and indexes the nodes by vessel and station, so dish targets
        /// resolve once per rebuild, then rebuilds as stock does.
        /// </summary>
        public override void Rebuild()
        {
            DishNetRangeParams settings = DishNetRangeParams.Current;
            _root = settings != null && settings.rangeModel == RangeModel.Root;
            _multiplier = settings != null ? settings.rangeMultiplier : 1.0;
            _omniClamp = settings != null ? settings.omniClamp : 100.0;
            _dishClamp = settings != null ? settings.dishClamp : 1000.0;
            _omniBonus = settings != null ? settings.multipleAntennaMultiplier : 0.0;

            _vesselNodes.Clear();
            _stationNodes.Clear();
            _activeNode = null;
            global::Vessel active = FlightGlobals.ActiveVessel;
            if (active == null && HighLogic.LoadedScene == GameScenes.TRACKSTATION)
                active = PlanetariumCamera.fetch?.target?.vessel;
            for (int i = 0; i < nodes.Count; i++)
            {
                CommNode node = nodes[i];
                if (node is DishNode dish)
                {
                    if (dish.Vessel == null) continue;
                    _vesselNodes[dish.Vessel.id] = node;
                    if (dish.Vessel == active) _activeNode = node;
                }
                else if (node.isHome && node.name != null)
                {
                    _stationNodes[node.name] = node;
                }
            }
            base.Rebuild();
        }

        /// <summary>
        /// The longest range two nodes reach each other at (§3, steps 2 and 3): over every pair of
        /// antennas, one at each end, that each end can use toward the other. A ground station is a
        /// single omni.
        /// </summary>
        public double PairRange(CommNode a, CommNode b)
        {
            DishNode da = a as DishNode, db = b as DishNode;
            double omniA = da != null ? da.OmniRange + LinkRule.OmniBonus(da.OmniRange, da.OmniTotal, _omniBonus) : Stations.RangeOf(a);
            double omniB = db != null ? db.OmniRange + LinkRule.OmniBonus(db.OmniRange, db.OmniTotal, _omniBonus) : Stations.RangeOf(b);
            double dishA = BestDishThatSees(da, a, b);
            double dishB = BestDishThatSees(db, b, a);
            double best = Math.Max(
                Math.Max(LinkRule.Range(omniA, _omniClamp, omniB, _omniClamp, _root), LinkRule.Range(omniA, _omniClamp, dishB, _dishClamp, _root)),
                Math.Max(LinkRule.Range(dishA, _dishClamp, omniB, _omniClamp, _root), LinkRule.Range(dishA, _dishClamp, dishB, _dishClamp, _root)));
            return best * _multiplier;
        }

        /// <summary>The longest dish on <paramref name="node"/> that sees <paramref name="other"/> (§3, step 2); 0 with none.</summary>
        private double BestDishThatSees(DishNode node, CommNode self, CommNode other)
        {
            if (node == null) return 0.0;
            double best = 0.0;
            for (int i = 0; i < node.Dishes.Count; i++)
            {
                Dish dish = node.Dishes[i];
                if (dish.Range > best && Sees(dish, self, other)) best = dish.Range;
            }
            return best;
        }

        /// <summary>
        /// A dish sees another node when it targets that vessel or station, targets the active
        /// vessel and the node is it, or the node is inside the cone centered on the target (§4).
        /// </summary>
        private bool Sees(Dish dish, CommNode self, CommNode other)
        {
            DishTarget target = dish.Target;
            Vector3d center;
            switch (target.Kind)
            {
                case TargetKind.Vessel:
                    if (other is DishNode o && o.Vessel != null && o.Vessel.id == target.Id) return true;
                    if (!_vesselNodes.TryGetValue(target.Id, out CommNode vesselNode)) return false;
                    center = vesselNode.precisePosition;
                    break;
                case TargetKind.Station:
                    if (target.Station == null || !_stationNodes.TryGetValue(target.Station, out CommNode stationNode)) return false;
                    if (other == stationNode) return true;
                    center = stationNode.precisePosition;
                    break;
                case TargetKind.ActiveVessel:
                    if (_activeNode == null) return false;
                    if (other == _activeNode) return true;
                    center = _activeNode.precisePosition;
                    break;
                case TargetKind.Body:
                    center = target.Body.position;
                    break;
                default:
                    return false;
            }
            Vector3d from = self.precisePosition;
            Vector3d toCenter = center - from;
            Vector3d toOther = other.precisePosition - from;
            return LinkRule.InCone(toCenter.x, toCenter.y, toCenter.z, toOther.x, toOther.y, toOther.z, dish.CosHalfAngle);
        }

        /// <summary>
        /// The link rule (§3) for one pair. Range first (the best pair of antennas the two ends can
        /// use), then line of sight (stock's occlusion), then plasma (stock's multiplier). Every
        /// link relays.
        /// </summary>
        protected override bool SetNodeConnection(CommNode a, CommNode b)
        {
            // Two ground stations never link, as in stock.
            if (a.isHome && b.isHome && !(a is DishNode) && !(b is DishNode))
            {
                Disconnect(a, b);
                return false;
            }

            double range = PairRange(a, b);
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

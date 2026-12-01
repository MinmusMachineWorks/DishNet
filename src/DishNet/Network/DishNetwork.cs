using System;
using System.Collections.Generic;
using CommNet;
using KSP.UI.Screens;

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
        /// <summary>
        /// The vessel an "active vessel" target follows, and the map's focused vessel (§4): the
        /// active vessel in flight; in the Tracking Station, the selected vessel while the camera is
        /// on it, and none otherwise. Stock has no way to deselect there, so moving the camera to a
        /// body stands in for it.
        /// </summary>
        public static global::Vessel FocusedVessel()
        {
            if (FlightGlobals.ActiveVessel != null) return FlightGlobals.ActiveVessel;
            if (HighLogic.LoadedScene != GameScenes.TRACKSTATION) return null;
            global::Vessel selected = SpaceTracking.Instance != null ? SpaceTracking.Instance.SelectedVessel : null;
            MapObject focus = PlanetariumCamera.fetch != null ? PlanetariumCamera.fetch.target : null;
            return selected != null && focus != null && focus.vessel == selected ? selected : null;
        }

        /// <summary>Counts network updates, so a caller can tell its copy of a path is from an older one.</summary>
        public int Version { get; private set; }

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
        /// <summary>Each network's members this rebuild.</summary>
        private readonly Dictionary<Guid, List<DishNode>> _members = new Dictionary<Guid, List<DishNode>>();
        /// <summary>The member each network-targeting dish aims at, by dish key, kept across rebuilds (§4: it keeps a member while it can link, unless another is much nearer).</summary>
        private readonly Dictionary<long, Guid> _aims = new Dictionary<long, Guid>();
        /// <summary>Why a network dish can't link to a member (<see cref="CandidatesOf"/>).</summary>
        public struct Candidate
        {
            public DishNode Member;
            /// <summary>In range, but a body is in the way; otherwise out of range.</summary>
            public bool Blocked;
        }
        /// <summary>For each network dish that found no member this rebuild, every member it tried and why it failed, by dish key.</summary>
        private readonly Dictionary<long, List<Candidate>> _candidates = new Dictionary<long, List<Candidate>>();
        private readonly List<Candidate> _tried = new List<Candidate>();

        /// <summary>A network dish leaves the member it's on for one it can link to at under this fraction of the distance (§4, "One member at a time").</summary>
        private const double SwitchCloser = 0.75;
        // Reused each rebuild, so a rebuild makes no garbage of its own.
        private readonly HashSet<long> _usedKeys = new HashSet<long>();
        private readonly List<long> _staleKeys = new List<long>();
        // This rebuild's nodes by index (PrepareNodes): position, distance offset, omni (with the
        // bonus), longest dish, whether a ground station, and where its dishes start in the dish
        // arrays (node i's are _firstDish[i] up to _firstDish[i + 1]).
        private int _count;
        private CommNode[] _node = new CommNode[0];
        private double[] _x = new double[0], _y = new double[0], _z = new double[0], _offset = new double[0], _omni = new double[0], _longestDish = new double[0];
        private bool[] _groundStation = new bool[0];
        private int[] _firstDish = new int[1];
        // Every dish this rebuild: range, cone, unit vector to the cone's center, direct target, and key.
        private long[] _dishKey = new long[0];
        private double[] _dishRange = new double[0], _dishCos = new double[0], _ux = new double[0], _uy = new double[0], _uz = new double[0];
        private bool[] _hasCone = new bool[0];
        private CommNode[] _direct = new CommNode[0];
        // Which pairs had a link when this rebuild began (_linked[i * _count + j]), so a pair that
        // doesn't link looks its old link up only if it had one.
        private bool[] _linked = new bool[0];
        private readonly Dictionary<CommNode, int> _index = new Dictionary<CommNode, int>();
        /// <summary>The bodies that can block a link, with their positions and outer radii this rebuild (<see cref="InSight"/>).</summary>
        private Occluder[] _occluders = new Occluder[0];
        private double[] _occluderX = new double[0], _occluderY = new double[0], _occluderZ = new double[0], _occluderR2 = new double[0];
        private int _occluderCount;

        /// <summary>
        /// Reads the range settings and indexes the nodes by vessel and station, so dish targets
        /// resolve once per rebuild, then rebuilds as stock does.
        /// </summary>
        public override void Rebuild()
        {
            long start = RebuildStats.Now;
            DishNetRangeParams settings = DishNetRangeParams.Current;
            _root = settings != null && settings.rangeModel == RangeModel.Root;
            _multiplier = settings != null ? settings.rangeMultiplier : 1.0;
            _omniClamp = settings != null ? settings.omniClamp : 100.0;
            _dishClamp = settings != null ? settings.dishClamp : 1000.0;
            _omniBonus = settings != null ? settings.multipleAntennaMultiplier : 0.0;

            _vesselNodes.Clear();
            _stationNodes.Clear();
            _activeNode = null;
            global::Vessel active = FocusedVessel();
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
            RebuildStats.Rebuilt(start, nodes.Count, _vesselNodes.Count);
        }

        protected override void PreUpdateNodes()
        {
            long start = RebuildStats.Now;
            base.PreUpdateNodes();
            RebuildStats.Antennas(start);
        }

        /// <summary>
        /// The link rule for every pair of nodes, as stock's loop does it, but over this rebuild's
        /// flat copies of the nodes (<see cref="PrepareNodes"/>) rather than through
        /// <see cref="SetNodeConnection"/>: each pair is a few array reads until it's close enough
        /// to link.
        /// </summary>
        protected override void UpdateNetwork()
        {
            Version++;
            _antennas.Clear();
            // Stock has moved every node and DishNet has read every loaded vessel's antennas by now,
            // so network dishes are aimed with the same positions the links are checked at.
            long aims = RebuildStats.Now;
            PrepareOccluders();
            int networkDishes = AimNetworkDishes();
            RebuildStats.Aims(aims, networkDishes);

            long start = RebuildStats.Now;
            PrepareNodes();
            int count = _count;
            for (int i = 0; i < count - 1; i++)
                for (int j = i + 1; j < count; j++)
                    LinkPair(i, j);
            RebuildStats.Links(start);
        }

        /// <summary>
        /// Once per rebuild, after stock has moved every node and DishNet has read every loaded
        /// vessel's antennas and aimed its network dishes: each node's position, omni and longest
        /// dish, and each dish's range, cone and direct target, in flat arrays by node index, so
        /// <see cref="LinkPair"/> doesn't work them out for every pair.
        /// </summary>
        private void PrepareNodes()
        {
            int count = nodes.Count;
            int dishes = 0;
            for (int i = 0; i < count; i++)
                if (nodes[i] is DishNode dish) dishes += dish.Dishes.Count;
            if (_node.Length < count)
            {
                int size = Math.Max(count, _node.Length * 2);
                _node = new CommNode[size];
                _x = new double[size]; _y = new double[size]; _z = new double[size];
                _offset = new double[size]; _omni = new double[size]; _longestDish = new double[size];
                _groundStation = new bool[size];
                _firstDish = new int[size + 1];
            }
            if (_dishRange.Length < dishes)
            {
                int size = Math.Max(dishes, _dishRange.Length * 2);
                _dishRange = new double[size]; _dishCos = new double[size];
                _ux = new double[size]; _uy = new double[size]; _uz = new double[size];
                _hasCone = new bool[size];
                _direct = new CommNode[size];
                _dishKey = new long[size];
            }
            _count = count;
            int k = 0;
            for (int i = 0; i < count; i++)
            {
                CommNode node = nodes[i];
                Vector3d position = node.precisePosition;
                _node[i] = node;
                _x[i] = position.x; _y[i] = position.y; _z[i] = position.z;
                _offset[i] = node.distanceOffset;
                _firstDish[i] = k;
                double longest = 0.0;
                if (node is DishNode dish)
                {
                    _groundStation[i] = false;
                    _omni[i] = Omni(dish);
                    for (int d = 0; d < dish.Dishes.Count; d++, k++)
                    {
                        Dish one = dish.Dishes[d];
                        Prepare(ref one, dish);
                        dish.Dishes[d] = one;
                        _dishRange[k] = one.Range;
                        _dishCos[k] = one.CosHalfAngle;
                        _direct[k] = one.Direct;
                        _dishKey[k] = one.Key;
                        _hasCone[k] = one.HasCone;
                        _ux[k] = one.Ux; _uy[k] = one.Uy; _uz[k] = one.Uz;
                        if (one.Range > longest) longest = one.Range;
                    }
                }
                else
                {
                    _groundStation[i] = node.isHome;
                    _omni[i] = Stations.RangeOf(node);
                }
                _longestDish[i] = longest;
            }
            _firstDish[count] = k;
            MarkLinked(count);
        }

        /// <summary>Marks the pairs stock's link list links now, by node index.</summary>
        private void MarkLinked(int count)
        {
            int cells = count * count;
            if (_linked.Length < cells) _linked = new bool[Math.Max(cells, _linked.Length * 2)];
            else Array.Clear(_linked, 0, cells);
            _index.Clear();
            for (int i = 0; i < count; i++) _index[_node[i]] = i;
            for (int l = 0; l < links.Count; l++)
            {
                CommLink link = links[l];
                if (link == null || link.a == null || link.b == null) continue;
                if (!_index.TryGetValue(link.a, out int i) || !_index.TryGetValue(link.b, out int j)) continue;
                _linked[i * count + j] = _linked[j * count + i] = true;
            }
        }

        /// <summary>
        /// The link rule (§3) for nodes <paramref name="i"/> and <paramref name="j"/>. Range first
        /// (the best pair of antennas the two ends can use), then line of sight (stock's occlusion),
        /// then plasma (stock's multiplier). Every link relays.
        /// </summary>
        private bool LinkPair(int i, int j)
        {
            CommNode a = _node[i], b = _node[j];
            // Two ground stations never link, as in stock.
            if (_groundStation[i] && _groundStation[j]) return Unlink(i, j);

            // No link reaches past what each end's longest dish would give if it saw the other: rule
            // the pair out on that before working out which dishes see each other. Most pairs in a
            // big network stop here.
            double dx = _x[j] - _x[i], dy = _y[j] - _y[i], dz = _z[j] - _z[i];
            double squared = dx * dx + dy * dy + dz * dz;
            double offsets = _offset[i] + _offset[j];
            double bound = BestRange(_omni[i], _longestDish[i], _omni[j], _longestDish[j]);
            if (!(bound > 0.0) || (offsets == 0.0 ? squared >= bound * bound : Math.Sqrt(squared) + offsets >= bound))
            {
                RebuildStats.RuledOut();
                return Unlink(i, j);
            }

            double dishA = BestDish(i, b, dx, dy, dz, out int kA);
            double dishB = BestDish(j, a, -dx, -dy, -dz, out int kB);
            double range = dishA == _longestDish[i] && dishB == _longestDish[j] ? bound : BestRange(_omni[i], dishA, _omni[j], dishB);
            double distance = Math.Max(0.0, Math.Sqrt(squared) + offsets);
            if (!(range > 0.0) || distance >= range) return Unlink(i, j);

            if (distance > 0.0 && !InSight(new Vector3d(_x[i], _y[i], _z[i]), a.occluder, new Vector3d(_x[j], _y[j], _z[j]), b.occluder, distance))
                return Unlink(i, j);

            double plasma = a.GetSignalStrengthMultiplier(b) * b.GetSignalStrengthMultiplier(a);
            double strength = LinkRule.Strength(distance, range) * plasma;
            if (!(strength > 0.0)) return Unlink(i, j);

            CommLink link = Connect(a, b, Math.Max(distance, 1e-7));
            link.strengthRR = link.strengthAR = link.strengthBR = strength;
            link.aCanRelay = link.bCanRelay = link.bothRelay = true;
            RecordAntennas(link, a, i, kA, dishA, j, kB, dishB);
            return true;
        }

        /// <summary>
        /// Which antenna each end of a link uses (§3, "Which antennas carry a link"): at each end a
        /// dish's key, or 0 for its omni (a ground station's antenna counts as its omni).
        /// </summary>
        public struct LinkAntennas
        {
            /// <summary>The end <see cref="DishA"/> belongs to.</summary>
            public CommNode A;
            public long DishA, DishB;

            /// <summary>The dish <paramref name="end"/> uses, or 0 for its omni.</summary>
            public long DishAt(CommNode end) => end == A ? DishA : DishB;
        }

        /// <summary>This rebuild's links and the antennas each uses (<see cref="RecordAntennas"/>).</summary>
        private readonly Dictionary<CommLink, LinkAntennas> _antennas = new Dictionary<CommLink, LinkAntennas>();

        /// <summary>The antennas <paramref name="link"/> uses, from the last rebuild; false for a link it didn't make.</summary>
        public bool TryGetAntennas(CommLink link, out LinkAntennas antennas) => _antennas.TryGetValue(link, out antennas);

        /// <summary>Whether <paramref name="end"/>'s dish <paramref name="dishKey"/> carries <paramref name="link"/>.</summary>
        public bool Carries(CommLink link, CommNode end, long dishKey) =>
            dishKey != 0 && _antennas.TryGetValue(link, out LinkAntennas antennas) && antennas.DishAt(end) == dishKey;

        /// <summary>
        /// Records which of the four pairings (§3, step 3) gives the link its range: each end's omni,
        /// or its longest dish that sees the other (<paramref name="kA"/>, <paramref name="kB"/>, its
        /// index in the dish arrays, -1 with none). On a tie the omni wins, so a dish counts as
        /// carrying a link only when the link needs it.
        /// </summary>
        private void RecordAntennas(CommLink link, CommNode a, int i, int kA, double dishA, int j, int kB, double dishB)
        {
            double omniA = _omni[i], omniB = _omni[j];
            bool useDishA = false, useDishB = false;
            double best = LinkRule.Range(omniA, _omniClamp, omniB, _omniClamp, _root);
            double range = LinkRule.Range(omniA, _omniClamp, dishB, _dishClamp, _root);
            if (range > best) { best = range; useDishB = true; }
            range = LinkRule.Range(dishA, _dishClamp, omniB, _omniClamp, _root);
            if (range > best) { best = range; useDishA = true; useDishB = false; }
            range = LinkRule.Range(dishA, _dishClamp, dishB, _dishClamp, _root);
            if (range > best) { useDishA = true; useDishB = true; }
            _antennas[link] = new LinkAntennas
            {
                A = a,
                DishA = useDishA && kA >= 0 ? _dishKey[kA] : 0,
                DishB = useDishB && kB >= 0 ? _dishKey[kB] : 0,
            };
        }

        /// <summary>
        /// The longest dish on node <paramref name="i"/> that sees <paramref name="other"/>, which
        /// lies (<paramref name="tx"/>, <paramref name="ty"/>, <paramref name="tz"/>) away (§3, step
        /// 2); 0 with none, and <paramref name="dish"/> its index in the dish arrays (-1 with none).
        /// The same rule as <see cref="Sees"/>, over the prepared arrays.
        /// </summary>
        private double BestDish(int i, CommNode other, double tx, double ty, double tz, out int dish)
        {
            double best = 0.0;
            dish = -1;
            for (int k = _firstDish[i], end = _firstDish[i + 1]; k < end; k++)
            {
                double range = _dishRange[k];
                if (range > best && (_direct[k] == other || (_hasCone[k] && LinkRule.InUnitCone(_ux[k], _uy[k], _uz[k], tx, ty, tz, _dishCos[k]))))
                {
                    best = range;
                    dish = k;
                }
            }
            return best;
        }

        /// <summary>No link between nodes <paramref name="i"/> and <paramref name="j"/>: removes the one they had when the rebuild began, if any. Returns false.</summary>
        private bool Unlink(int i, int j)
        {
            if (_linked[i * _count + j]) Disconnect(_node[i], _node[j]);
            return false;
        }

        /// <summary>
        /// A dish's direct target and cone direction, from <paramref name="self"/>'s position now
        /// (see <see cref="Dish.Prepared"/>). A network dish targets the member it's aimed at.
        /// </summary>
        private void Prepare(ref Dish dish, CommNode self)
        {
            dish.Prepared = true;
            dish.Direct = null;
            dish.HasCone = false;
            DishTarget target = dish.Target;
            Vector3d center;
            switch (target.Kind)
            {
                case TargetKind.Network:
                    if (dish.Aim == null) return;
                    dish.Direct = dish.Aim;
                    center = dish.Aim.precisePosition;
                    break;
                case TargetKind.Vessel:
                    if (!_vesselNodes.TryGetValue(target.Id, out dish.Direct)) return;
                    center = dish.Direct.precisePosition;
                    break;
                case TargetKind.Station:
                    if (target.Station == null || !_stationNodes.TryGetValue(target.Station, out dish.Direct)) return;
                    center = dish.Direct.precisePosition;
                    break;
                case TargetKind.ActiveVessel:
                    if (_activeNode == null) return;
                    dish.Direct = _activeNode;
                    center = _activeNode.precisePosition;
                    break;
                case TargetKind.Body:
                    if (target.Body == null) return;
                    center = target.Body.position;
                    break;
                default:
                    return;
            }
            Vector3d toCenter = center - self.precisePosition;
            double length = toCenter.magnitude;
            if (!(length > 0.0)) return;
            dish.Ux = toCenter.x / length;
            dish.Uy = toCenter.y / length;
            dish.Uz = toCenter.z / length;
            dish.HasCone = true;
        }

        /// <summary>A node's omni: a vessel's with the bonus as of the last rebuild, or a station's.</summary>
        private double Omni(CommNode node) =>
            node is DishNode dish ? dish.OmniRange + LinkRule.OmniBonus(dish.OmniRange, dish.OmniTotal, _omniBonus) : Stations.RangeOf(node);

        protected override void PostUpdateNodes()
        {
            long start = RebuildStats.Now;
            base.PostUpdateNodes();
            RebuildStats.Control(start);
        }

        /// <summary>
        /// Points every network-targeting dish at one member (§4, "Networks"). Members with a path
        /// home (<see cref="ReachesHome"/>) come first: a dish never leaves one for one without, and
        /// leaves one without for the nearest one with that it can link to. Among members alike, it
        /// keeps the member it aimed at last while it can still link to it, unless it can link to
        /// another at under <see cref="SwitchCloser"/> of that distance; otherwise it takes the
        /// nearest member it can link to, otherwise none. It runs at the start of <see cref="UpdateNetwork"/>, after stock has moved
        /// every node and every loaded vessel has read its antennas, so an aim is judged at the same
        /// positions as the links. A member's own network dish that hasn't been aimed yet this
        /// rebuild uses its last aim, so a pair of network dishes settles within a rebuild or two.
        /// <para>The aim is kept by dish in <c>_aims</c>, not only on the <see cref="Dish"/>: stock
        /// rebuilds every loaded vessel's antennas in each rebuild, and
        /// <see cref="Vessel.DishNetVessel"/> makes its dishes again then, taking their aims from
        /// <see cref="AimNode"/>. An unloaded vessel's dishes aren't rebuilt.</para>
        /// </summary>
        /// <returns>How many network dishes there are.</returns>
        private int AimNetworkDishes()
        {
            HashSet<long> used = _usedKeys;
            used.Clear();
            // This rebuild's members, and every dish worked out again from the positions now.
            foreach (List<DishNode> list in _members.Values) list.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!(nodes[i] is DishNode member)) continue;
                for (int d = 0; d < member.Dishes.Count; d++)
                {
                    Dish one = member.Dishes[d];
                    one.Prepared = false;
                    member.Dishes[d] = one;
                }
                if (member.Vessel == null || member.NetworkId == Guid.Empty) continue;
                if (!_members.TryGetValue(member.NetworkId, out List<DishNode> list)) _members[member.NetworkId] = list = new List<DishNode>();
                list.Add(member);
            }
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!(nodes[i] is DishNode node)) continue;
                for (int d = 0; d < node.Dishes.Count; d++)
                {
                    Dish dish = node.Dishes[d];
                    if (dish.Target.Kind != TargetKind.Network) continue;
                    used.Add(dish.Key);
                    dish.Aim = null;
                    dish.Prepared = false;
                    _tried.Clear();
                    if (_members.TryGetValue(dish.Target.Id, out List<DishNode> members))
                    {
                        // The member from last time, while it can still link, unless another is
                        // well under its distance, or reaches home when it doesn't.
                        DishNode kept = null;
                        double nearest = double.MaxValue;
                        bool aimHome = false;
                        if (_aims.TryGetValue(dish.Key, out Guid last) && _vesselNodes.TryGetValue(last, out CommNode lastNode)
                            && lastNode is DishNode lastMember && lastMember.NetworkId == dish.Target.Id && lastMember != node && CheckAim(node, d, lastMember) == AimCheck.Links)
                        {
                            kept = lastMember;
                            dish.Aim = lastMember;
                            nearest = Distance(node, lastMember) * SwitchCloser;
                            aimHome = ReachesHome(lastMember);
                        }
                        foreach (DishNode member in members)
                        {
                            if (member == node || member == kept) continue;
                            bool home = ReachesHome(member);
                            if (aimHome && !home) continue; // never trade a member that reaches home for one that doesn't
                            double distance = Distance(node, member);
                            if (home == aimHome && !(distance < nearest)) continue;
                            AimCheck check = CheckAim(node, d, member);
                            if (check == AimCheck.Links)
                            {
                                nearest = distance;
                                dish.Aim = member;
                                aimHome = home;
                            }
                            else if (dish.Aim == null) _tried.Add(new Candidate { Member = member, Blocked = check == AimCheck.Blocked });
                        }
                    }
                    node.Dishes[d] = dish;
                    DishNode aimed = dish.Aim as DishNode;
                    Guid now = aimed?.Vessel != null ? aimed.Vessel.id : Guid.Empty;
                    Guid before = _aims.TryGetValue(dish.Key, out Guid had) ? had : Guid.Empty;
                    if (now != before) LogAim(node, dish, before, aimed);
                    if (now != Guid.Empty) _aims[dish.Key] = now;
                    else _aims.Remove(dish.Key);
                    // With no member, every member was tried (nothing set a nearer bound).
                    if (dish.Aim == null && _tried.Count > 0)
                    {
                        if (!_candidates.TryGetValue(dish.Key, out List<Candidate> list)) _candidates[dish.Key] = list = new List<Candidate>();
                        list.Clear();
                        list.AddRange(_tried);
                    }
                    else _candidates.Remove(dish.Key);
                }
            }
            if (_candidates.Count > 0)
            {
                _staleKeys.Clear();
                foreach (long key in _candidates.Keys) if (!used.Contains(key)) _staleKeys.Add(key);
                foreach (long key in _staleKeys) _candidates.Remove(key);
            }
            if (_aims.Count > used.Count)
            {
                _staleKeys.Clear();
                foreach (long key in _aims.Keys) if (!used.Contains(key)) _staleKeys.Add(key);
                foreach (long key in _staleKeys) _aims.Remove(key);
            }
            return used.Count;
        }

        /// <summary>
        /// Whether a member had a path home at the last network update (its vessel's
        /// <c>connection.IsConnected</c>): the aim is chosen before this update's paths exist.
        /// </summary>
        private static bool ReachesHome(DishNode member) => member.Vessel?.connection?.IsConnected ?? false;

        /// <summary>Logs a network dish moving to another member, or to none.</summary>
        private void LogAim(DishNode node, Dish dish, Guid before, DishNode aimed)
        {
            string from = before != Guid.Empty && _vesselNodes.TryGetValue(before, out CommNode was) && was is DishNode wasMember && wasMember.Vessel != null
                ? wasMember.Vessel.vesselName : "none";
            string to = aimed?.Vessel != null ? $"{aimed.Vessel.vesselName} at {Distance(node, aimed):E3} m" : "none";
            Log.Detail($"network dish on {node.Vessel?.vesselName} ({DishNetworks.NameOf(dish.Target.Id) ?? dish.Target.Id.ToString()}): {from} -> {to}");
        }

        /// <summary>Whether <paramref name="node"/>'s dish <paramref name="index"/>, aimed at <paramref name="member"/>, would link to it (in range under §3 and in line of sight), and if not, which of the two it fails.</summary>
        private enum AimCheck { Links, Blocked, OutOfRange }

        private AimCheck CheckAim(DishNode node, int index, DishNode member)
        {
            Dish saved = node.Dishes[index];
            Dish aimed = saved;
            aimed.Aim = member;
            Prepare(ref aimed, node);
            node.Dishes[index] = aimed;
            double range = PairRange(node, member);
            node.Dishes[index] = saved;
            double distance = Distance(node, member);
            if (range <= 0.0 || distance >= range) return AimCheck.OutOfRange;
            return distance <= 0.0 || InSight(node.precisePosition, node.occluder, member.precisePosition, member.occluder, distance)
                ? AimCheck.Links : AimCheck.Blocked;
        }

        /// <summary>
        /// For a network dish (by <see cref="Dish.Key"/>) that found no member this rebuild, each
        /// member and why it can't link; null when it has a member or its network has no other.
        /// </summary>
        public List<Candidate> CandidatesOf(long key) => _candidates.TryGetValue(key, out List<Candidate> list) ? list : null;

        /// <summary>The node dish <paramref name="key"/> aims at, from this rebuild's aims; null with none.</summary>
        public CommNode AimNode(long key) =>
            _aims.TryGetValue(key, out Guid id) && _vesselNodes.TryGetValue(id, out CommNode node) ? node : null;

        /// <summary>The vessel a network-targeting dish aims at now (by its <see cref="Dish.Key"/>), or null.</summary>
        public global::Vessel AimOf(long key) =>
            _aims.TryGetValue(key, out Guid id) && _vesselNodes.TryGetValue(id, out CommNode n) && n is DishNode d ? d.Vessel : null;

        /// <summary>
        /// The longest range two nodes reach each other at (§3, steps 2 and 3), for
        /// <see cref="CheckAim"/>: <see cref="BestRange"/> over each end's best dish that sees the
        /// other. A ground station is a single omni. <see cref="LinkPair"/> works the same out
        /// from the prepared arrays.
        /// </summary>
        private double PairRange(CommNode a, CommNode b) =>
            BestRange(Omni(a), BestDishThatSees(a as DishNode, a, b), Omni(b), BestDishThatSees(b as DishNode, b, a));

        /// <summary>
        /// The best of the four antenna pairings, one antenna at each end (an omni or the given
        /// dish, 0 for none), under the range model, with the multiplier.
        /// </summary>
        private double BestRange(double omniA, double dishA, double omniB, double dishB)
        {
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
            // A node that joined since the last rebuild, or a network dish being re-aimed, hasn't
            // been prepared yet.
            if (!dish.Prepared) Prepare(ref dish, self);
            if (other == dish.Direct) return true;
            if (!dish.HasCone) return false;
            Vector3d toOther = other.precisePosition - self.precisePosition;
            return LinkRule.InUnitCone(dish.Ux, dish.Uy, dish.Uz, toOther.x, toOther.y, toOther.z, dish.CosHalfAngle);
        }

        /// <summary>
        /// Stock's per-pair hook. <see cref="UpdateNetwork"/> doesn't call it; it's here for any
        /// other caller, and runs <see cref="LinkPair"/> on this rebuild's arrays.
        /// </summary>
        protected override bool SetNodeConnection(CommNode a, CommNode b)
        {
            if (_index.TryGetValue(a, out int i) && _index.TryGetValue(b, out int j) && i != j && i < _count && j < _count && _node[i] == a && _node[j] == b)
            {
                _linked[i * _count + j] = _linked[j * _count + i] = a.ContainsKey(b);
                return LinkPair(i, j);
            }
            Disconnect(a, b);
            return false;
        }

        /// <summary>
        /// The outer radius of the occluder nearest <paramref name="body"/>'s center as of the last
        /// rebuild, 0 with none: what blocks a line at that body (for the coverage debug line).
        /// </summary>
        public double OccluderRadius(CelestialBody body)
        {
            double best = double.MaxValue, radius = 0.0;
            if (body == null) return 0.0;
            for (int i = 0; i < _occluderCount; i++)
            {
                double d = (_occluders[i].position - body.position).sqrMagnitude;
                if (d < best) { best = d; radius = _occluders[i].radius; }
            }
            return radius;
        }

        /// <summary>
        /// The bodies' positions and outer radii, copied once per rebuild after stock has moved them.
        /// An occluder with no radius is one stock never lets block (<c>OccluderHorizonCulling</c>
        /// with a zero axis).
        /// </summary>
        private void PrepareOccluders()
        {
            int count = occluders.Count;
            if (_occluders.Length < count)
            {
                _occluders = new Occluder[count];
                _occluderX = new double[count];
                _occluderY = new double[count];
                _occluderZ = new double[count];
                _occluderR2 = new double[count];
            }
            _occluderCount = count;
            for (int i = 0; i < count; i++)
            {
                Occluder o = occluders[i];
                _occluders[i] = o;
                _occluderX[i] = o.position.x;
                _occluderY[i] = o.position.y;
                _occluderZ[i] = o.position.z;
                _occluderR2[i] = o.radius > 0.0 ? o.radius * o.radius : -1.0;
            }
        }

        /// <summary>
        /// Stock's line-of-sight test (<c>CommNetwork.TestOcclusion</c>) with the same answer, made
        /// cheaper: a body is tried with stock's exact <c>Raycast</c> only if the line between the
        /// two ends comes within its outer radius, which is a bound on stock's ellipsoid. The ends'
        /// own occluders are skipped, as in stock.
        /// </summary>
        private bool InSight(Vector3d a, Occluder aOccluder, Vector3d b, Occluder bOccluder, double distance)
        {
            long start = RebuildStats.Now;
            RebuildStats.OcclusionTest();
            bool clear = true;
            double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
            double length2 = dx * dx + dy * dy + dz * dz;
            for (int i = 0; i < _occluderCount; i++)
            {
                Occluder o = _occluders[i];
                double r2 = _occluderR2[i];
                if (r2 < 0.0 || o == aOccluder || o == bOccluder) continue;
                double fx = a.x - _occluderX[i], fy = a.y - _occluderY[i], fz = a.z - _occluderZ[i];
                double t = length2 > 0.0 ? -(fx * dx + fy * dy + fz * dz) / length2 : 0.0;
                if (t < 0.0) t = 0.0; else if (t > 1.0) t = 1.0;
                double cx = fx + t * dx, cy = fy + t * dy, cz = fz + t * dz;
                if (cx * cx + cy * cy + cz * cz > r2) continue;
                RebuildStats.Raycast();
                if (o.Raycast(a, b))
                {
                    clear = false;
                    break;
                }
            }
            RebuildStats.Sight(start);
            return clear;
        }

        /// <summary>Distance between two nodes as stock measures it, with their distance offsets.</summary>
        /// <summary>
        /// Whether <paramref name="a"/> and <paramref name="b"/> are in range of each other under §3,
        /// as of the last rebuild (its positions and aims), line of sight not counted. For the map's
        /// target lines: a dish's unlinked target is out of range, or in range with a body between.
        /// </summary>
        /// <summary>
        /// The retarget check (§4, "Retarget warning"): the far ends of the hops of
        /// <paramref name="path"/> at <paramref name="node"/> that its dish <paramref name="key"/>
        /// carries (the antenna record) and that wouldn't hold with that dish aimed at
        /// <paramref name="target"/>, the vessel's other dishes and its omni still counting (the
        /// rule of <see cref="PairRange"/>, with the dish's cone moved). A network target is
        /// checked at the member the dish would most likely aim at, the nearest in reach
        /// (<see cref="LikelyAim"/>). From the last rebuild's positions; whether the network would
        /// route around the gap isn't checked.
        /// </summary>
        public List<CommNode> WouldCut(DishNode node, long key, DishTarget target, CommPath path)
        {
            var cut = new List<CommNode>();
            if (node == null || path == null) return cut;
            int index = node.Dishes.FindIndex(d => d.Key == key);
            if (index < 0) return cut;
            Dish moved = node.Dishes[index];
            moved.Target = target;
            moved.Prepared = false;
            moved.Aim = target.Kind == TargetKind.Network ? LikelyAim(node, moved, target.Id) : null;
            foreach (CommLink hop in path)
            {
                CommNode other = hop.a == node ? hop.b : hop.b == node ? hop.a : null;
                if (other == null || !node.TryGetValue(other, out CommLink link) || !Carries(link, node, key)) continue;
                double best = 0.0;
                for (int i = 0; i < node.Dishes.Count; i++)
                {
                    Dish dish = i == index ? moved : node.Dishes[i];
                    if (dish.Range > best && Sees(dish, node, other)) best = dish.Range;
                }
                double range = BestRange(Omni(node), best, Omni(other), BestDishThatSees(other as DishNode, other, node));
                if (!(Distance(node, other) < range)) cut.Add(other);
            }
            return cut;
        }

        /// <summary>
        /// The member of <paramref name="network"/> nearest <paramref name="node"/> that
        /// <paramref name="dish"/>, aimed straight at it, would reach, preferring one with a path
        /// home (<see cref="ReachesHome"/>); null with none.
        /// </summary>
        private CommNode LikelyAim(DishNode node, Dish dish, Guid network)
        {
            if (!_members.TryGetValue(network, out List<DishNode> members)) return null;
            CommNode best = null;
            double nearest = double.MaxValue;
            bool bestHome = false;
            foreach (DishNode member in members)
            {
                if (member == node) continue;
                bool home = ReachesHome(member);
                if (bestHome && !home) continue;
                double distance = Distance(node, member);
                double range = BestRange(Omni(node), dish.Range, Omni(member), BestDishThatSees(member, member, node));
                if (distance < range && (distance < nearest || home && !bestHome))
                {
                    nearest = distance;
                    best = member;
                    bestHome = home;
                }
            }
            return best;
        }

        /// <summary>
        /// A node's antennas for LightLag's signal estimate (§8, "Next contact"), in the shape
        /// <c>LightLagAPI.SetLinkModelProvider</c> reads: the omni (a vessel's with the bonus, a
        /// station's range), every link relays, and each dish's range, cone and target. A network
        /// dish names the member it aims at now (its cone's center), if any, and lists every
        /// member as <c>member</c>, since it re-aims at whichever it can link to; an active-vessel
        /// dish names the focused vessel now.
        /// Null for a node that isn't a vessel or a ground station.
        /// </summary>
        public ConfigNode LinkModel(CommNode node)
        {
            var model = new ConfigNode("ANTENNAS");
            model.AddValue("relay", true);
            if (!(node is DishNode vessel))
            {
                if (!node.isHome) return null;
                model.AddValue("omni", Stations.RangeOf(node));
                return model;
            }
            model.AddValue("omni", Omni(vessel));
            foreach (Dish dish in vessel.Dishes)
            {
                if (!(dish.Range > 0.0)) continue;
                var entry = new ConfigNode("DISH");
                entry.AddValue("range", dish.Range);
                entry.AddValue("cosHalfAngle", dish.CosHalfAngle);
                DishTarget target = dish.Target;
                switch (target.Kind)
                {
                    case TargetKind.Vessel: entry.AddValue("vessel", target.Id); break;
                    case TargetKind.Station: if (target.Station != null) entry.AddValue("station", target.Station); break;
                    case TargetKind.Body: if (target.Body != null) entry.AddValue("body", target.Body.bodyName); break;
                    case TargetKind.Network:
                        if ((dish.Aim ?? AimNode(dish.Key)) is DishNode aim && aim.Vessel != null) entry.AddValue("vessel", aim.Vessel.id);
                        if (_members.TryGetValue(target.Id, out List<DishNode> members))
                            foreach (DishNode member in members)
                                if (member != vessel && member.Vessel != null) entry.AddValue("member", member.Vessel.id);
                        break;
                    case TargetKind.ActiveVessel:
                        if (_activeNode is DishNode active && active.Vessel != null) entry.AddValue("vessel", active.Vessel.id);
                        break;
                }
                model.AddNode(entry);
            }
            return model;
        }

        /// <summary>The range two nodes reach each other at, given each end's omni and the dish it uses (0 for none): <see cref="BestRange"/>, for LightLag's signal estimate.</summary>
        public double ModelRange(double omniA, double dishA, double omniB, double dishB) => BestRange(omniA, dishA, omniB, dishB);

        /// <summary>
        /// Whether <paramref name="node"/> reaches a point in space that has an omni of
        /// <paramref name="terminalOmni"/> (the coverage check, §9 "Coverage"), with this rebuild's
        /// range settings, positions and occluders, so the point should be worked out in the same
        /// frame as the rebuild. In range of the node's omni, or of its longest dish whose cone,
        /// centered on its target, contains the point (a dish aimed at the active vessel counts,
        /// as in RemoteTech); then line of sight, with the point's body blocking. Infinity for
        /// <paramref name="terminalOmni"/> means what the network reaches, whatever is there.
        /// </summary>
        public bool Reaches(CommNode node, Vector3d point, double terminalOmni)
        {
            if (node == null || !(terminalOmni > 0.0)) return false;
            Vector3d from = node.precisePosition;
            Vector3d to = point - from;
            double distance = to.magnitude + node.distanceOffset;
            double dish = 0.0;
            if (node is DishNode vessel)
                for (int i = 0; i < vessel.Dishes.Count; i++)
                {
                    Dish one = vessel.Dishes[i];
                    if (!(one.Range > dish)) continue;
                    if (!one.Prepared) Prepare(ref one, node);
                    if ((one.HasCone && LinkRule.InUnitCone(one.Ux, one.Uy, one.Uz, to.x, to.y, to.z, one.CosHalfAngle))
                        || one.Target.Kind == TargetKind.ActiveVessel)
                        dish = one.Range;
                }
            double terminal = double.IsInfinity(terminalOmni) ? double.MaxValue : terminalOmni;
            double range = BestRange(Omni(node), dish, terminal, 0.0);
            if (!(range > 0.0) || distance >= range) return false;
            return InSight(from, node.occluder, point, null, Math.Max(distance, 0.0));
        }

        public bool InRange(CommNode a, CommNode b)
        {
            double range = PairRange(a, b);
            return range > 0.0 && Distance(a, b) < range;
        }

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
            if (path != null) BuildPath(start, best, path, fromPrevious: false);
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
                    if (path != null) BuildPath(start, current, path, fromPrevious: true);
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
        /// <summary>
        /// Fills <paramref name="path"/> from <paramref name="start"/> to <paramref name="end"/>, walking
        /// back by <c>_previous</c> (<see cref="FindNearestControlSource"/>) or by stock's
        /// <c>bestLinkNode</c> (<see cref="FindClosestWhere"/>).
        /// </summary>
        private void BuildPath(CommNode start, CommNode end, CommPath path, bool fromPrevious)
        {
            path.Clear();
            CommNode node = end;
            int guard = 0;
            while (node != start && guard++ < 10000)
            {
                CommNode before = fromPrevious ? _previous[node] : node.bestLinkNode;
                CommLink networkLink = fromPrevious ? node[before] : node.bestLink;
                var link = new CommLink();
                link.Set(before, node, Distance(before, node), networkLink.GetSignalStrength(start));
                path.Insert(0, link);
                node = before;
            }
            path.UpdateFromPath();
        }
    }
}

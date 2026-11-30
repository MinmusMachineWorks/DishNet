using System.Collections.Generic;
using CommNet;
using DishNet.Network;
using DishNet.Vessel;

namespace DishNet.Contracts
{
    /// <summary>
    /// DishNet's network as the contract types read it (docs/DESIGN.md §9): which nodes have a
    /// path home, worked out again after each network update for every vessel, loaded or not
    /// (stock keeps an unloaded vessel's own control path only from when it was worked out), and
    /// paths searched on demand.
    /// </summary>
    internal static class Net
    {
        /// <summary>The speed of light, m/s, as LightLag uses it.</summary>
        public const double LightSpeed = 299792458.0;

        private static int _version = -1;
        private static DishNetwork _network;
        private static readonly HashSet<CommNode> Home = new HashSet<CommNode>();
        private static readonly HashSet<CommNode> UncrewedHome = new HashSet<CommNode>();
        private static readonly Queue<CommNode> Queue = new Queue<CommNode>();
        private static readonly CommPath PathScratch = new CommPath(), Scratch = new CommPath();

        public static DishNetwork Network => DishNetwork.Instance;

        /// <summary>The network is up and has been built at least once.</summary>
        public static bool Ready => Network != null && Network.Version > 0;

        public static DishNode NodeOf(global::Vessel vessel) => vessel?.connection?.Comm as DishNode;

        /// <summary>A vessel with crew aboard (a ground station has none).</summary>
        public static bool Crewed(CommNode node) => node is DishNode dish && dish.Vessel != null && dish.Vessel.GetCrewCount() > 0;

        /// <summary>
        /// Whether <paramref name="node"/> has a path home: to a ground station, or to a staffed
        /// science Uplink (a home station, §7). With <paramref name="uncrewedOnly"/>, through
        /// uncrewed vessels only, and the node itself uncrewed; home stations count whatever their crew.
        /// </summary>
        public static bool ConnectedHome(CommNode node, bool uncrewedOnly)
        {
            Refresh();
            return node != null && (uncrewedOnly ? UncrewedHome : Home).Contains(node);
        }

        /// <summary>Every node with a path home (<see cref="ConnectedHome"/>), home stations included.</summary>
        public static HashSet<CommNode> HomeNodes(bool uncrewedOnly)
        {
            Refresh();
            return uncrewedOnly ? UncrewedHome : Home;
        }

        private static void Refresh()
        {
            DishNetwork net = Network;
            if (net == null)
            {
                _network = null;
                Home.Clear();
                UncrewedHome.Clear();
                return;
            }
            if (net == _network && net.Version == _version) return;
            _network = net;
            _version = net.Version;
            Fill(net, Home, false);
            Fill(net, UncrewedHome, true);
        }

        /// <summary>A breadth-first walk out from every home station over the network's links.</summary>
        private static void Fill(DishNetwork net, HashSet<CommNode> set, bool uncrewedOnly)
        {
            set.Clear();
            Queue.Clear();
            for (int i = 0; i < net.Count; i++)
            {
                CommNode node = net[i];
                if (node != null && node.isHome && set.Add(node)) Queue.Enqueue(node);
            }
            while (Queue.Count > 0)
            {
                CommNode from = Queue.Dequeue();
                foreach (KeyValuePair<CommNode, CommLink> pair in from)
                {
                    CommNode to = pair.Key;
                    if (to == null || set.Contains(to) || (uncrewedOnly && Crewed(to))) continue;
                    set.Add(to);
                    Queue.Enqueue(to);
                }
            }
        }

        /// <summary>The strongest path home, as stock finds it (shorter on a tie, §7), into <paramref name="path"/>; false with none.</summary>
        public static bool PathHome(CommNode node, CommPath path)
        {
            path.Clear();
            return node != null && Network != null && Network.FindHome(node, path) && path.Count > 0;
        }

        /// <summary>
        /// The command path's length over the speed of light: the one-way delay LightLag applies
        /// along the same path (§8), worked out here so it doesn't need LightLag. Infinity with
        /// no command path.
        /// </summary>
        public static double CommandDelay(CommNode node)
        {
            if (node == null) return double.PositiveInfinity;
            DishNetVessel.FindCommandPath(node, PathScratch, Scratch);
            if (PathScratch.Count == 0) return double.PositiveInfinity;
            double length = 0.0;
            foreach (CommLink hop in PathScratch) length += DishNetwork.Distance(hop.a, hop.b);
            return length / LightSpeed;
        }

        /// <summary>
        /// The node the "Nearest station" command search ends at (§7): the nearest control source
        /// by path length, whatever "Commands from" is set to; null with none in reach.
        /// </summary>
        public static CommNode NearestControlSource(CommNode node)
        {
            if (node == null || Network == null || !Network.FindNearestControlSource(node, PathScratch) || PathScratch.Count == 0) return null;
            return PathScratch[PathScratch.Count - 1].b;
        }
    }
}

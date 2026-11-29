using System.Diagnostics;
using UnityEngine;

namespace DishNet.Network
{
    /// <summary>
    /// What network rebuilds cost (docs/DESIGN.md §13, "Performance"): with <c>debug</c> on, every
    /// <c>statsSeconds</c> of real time (DishNet.cfg; 0 turns it off), one log line with the
    /// rebuilds since the last one, the network's size, and the time per rebuild by phase.
    /// <list type="bullet">
    /// <item><b>antennas:</b> stock's node pre-update, where each loaded vessel's antennas are read
    /// (<see cref="Vessel.DishNetVessel"/>).</item>
    /// <item><b>aims:</b> network dishes picking a member.</item>
    /// <item><b>links:</b> the link rule for every pair, line of sight included.</item>
    /// <item><b>control:</b> stock's node post-update: each vessel's control state and paths,
    /// of which <b>command paths</b> is DishNet's own search for LightLag.</item>
    /// </list>
    /// Timing uses <see cref="Stopwatch.GetTimestamp"/>, which costs next to nothing.
    /// </summary>
    internal static class RebuildStats
    {
        private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;

        private static int _rebuilds, _nodes, _vessels, _pairs, _occlusionTests, _networkDishes, _ruledOut, _raycasts;
        private static long _sight;
        private static long _antennas, _aims, _links, _control, _commandPaths, _total, _max;
        private static float _nextReport = -1f;
        private static int _byTimer, _byQueue, _byDirty, _byUpdate;
        private static float _maxWarp;

        public static long Now => Stopwatch.GetTimestamp();

        public static bool On => Config.StatsSeconds > 0.0 && Config.DebugLog;

        public static void Antennas(long start) => _antennas += Now - start;
        public static void Aims(long start, int networkDishes) { _aims += Now - start; _networkDishes = networkDishes; }
        public static void Links(long start) => _links += Now - start;
        public static void Control(long start) => _control += Now - start;
        public static void CommandPath(long start) => _commandPaths += Now - start;
        public static void OcclusionTest() => _occlusionTests++;
        public static void RuledOut() => _ruledOut++;
        public static void Raycast() => _raycasts++;
        public static void Sight(long start) => _sight += Now - start;

        /// <summary>A rebuild stock's timer started: asked for (queued), nodes added (dirty), or the interval.</summary>
        public static void Started(bool queued, bool dirty)
        {
            _byUpdate++;
            if (queued) _byQueue++;
            else if (dirty) _byDirty++;
            else _byTimer++;
        }

        /// <summary>Ends one rebuild that began at <paramref name="start"/>, and logs when it's time.</summary>
        public static void Rebuilt(long start, int nodes, int vessels)
        {
            if (!On) return;
            long took = Now - start;
            _total += took;
            if (took > _max) _max = took;
            _rebuilds++;
            _nodes = nodes;
            _vessels = vessels;
            _pairs = nodes * (nodes - 1) / 2;
            if (TimeWarp.CurrentRate > _maxWarp) _maxWarp = TimeWarp.CurrentRate;

            float now = Time.realtimeSinceStartup;
            if (_nextReport < 0f) _nextReport = now + (float)Config.StatsSeconds;
            if (now < _nextReport) return;
            _nextReport = now + (float)Config.StatsSeconds;
            double n = _rebuilds;
            Log.Info($"rebuilds in the last {Config.StatsSeconds:0} s: {_rebuilds}; {_nodes} nodes ({_vessels} vessels), {_pairs} pairs ({_ruledOut / n:0} ruled out by reach), {_networkDishes} network dishes, "
                + $"{_occlusionTests / n:0} sight tests ({_raycasts / n:0} body raycasts) per rebuild; per rebuild {Ms(_total) / n:0.000} ms (max {Ms(_max):0.000}): "
                + $"antennas {Ms(_antennas) / n:0.000}, aims {Ms(_aims) / n:0.000}, links {Ms(_links) / n:0.000} (sight {Ms(_sight) / n:0.000}), "
                + $"control {Ms(_control) / n:0.000} (command paths {Ms(_commandPaths) / n:0.000}); "
                + $"started by the timer {_byTimer}, a request {_byQueue}, new nodes {_byDirty}, other code {_rebuilds - _byUpdate}; warp up to {_maxWarp:0.#}×");
            _rebuilds = _occlusionTests = _ruledOut = _raycasts = _byTimer = _byQueue = _byDirty = _byUpdate = 0;
            _maxWarp = 0f;
            _antennas = _aims = _links = _sight = _control = _commandPaths = _total = _max = 0;
        }

        private static double Ms(long ticks) => ticks * MsPerTick;
    }
}

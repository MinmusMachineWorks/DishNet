using System;

namespace DishNet
{
    /// <summary>
    /// Values from <c>GameData/DishNet/DishNet.cfg</c> (the <c>DISHNET_SETTINGS</c> node), read
    /// once at the main menu. Missing keys keep the defaults here.
    /// </summary>
    public static class Config
    {
        /// <summary>Signal strength is 1 up to this fraction of a link's range (docs/DESIGN.md §3).</summary>
        public static double StrengthKnee = 0.25;

        /// <summary>Beyond the knee, strength is <c>1 − u^StrengthPower</c>.</summary>
        public static double StrengthPower = 3.0;

        /// <summary>Ground-station omni range by Tracking Station level 1, 2 and 3, in meters (§7).</summary>
        public static double StationRangeLevel1 = 4e6;
        public static double StationRangeLevel2 = 75e6;
        public static double StationRangeLevel3 = 75e6;

        /// <summary>The smallest deep-space range Mission Control gets at the top level (§7).</summary>
        public static double DeepSpaceMinimum = 250e9;

        /// <summary>Mission Control's top-level range is at least this many times the largest apoapsis of a body orbiting the sun.</summary>
        public static double DeepSpaceApoapsisFactor = 2.0;

        /// <summary>Seconds of real time between rebuild-cost log lines (<see cref="Network.RebuildStats"/>); 0 turns them off.</summary>
        public static double StatsSeconds = 60.0;

        /// <summary>The least real time between two rebuilds stock's timer starts, in seconds; 0 leaves stock's timer as it is.</summary>
        public static float MinRebuildSeconds = 0.1f;

        /// <summary>Whether <see cref="Log.Detail"/> lines and the rebuild-cost line are logged (<c>debug</c>).</summary>
        public static bool DebugLog
        {
            get
            {
                if (!_loaded) Load();
                return _debug;
            }
        }
        private static bool _debug;

        private static bool _loaded;

        /// <summary>Reads the node, if it hasn't been read yet.</summary>
        public static void Load()
        {
            if (_loaded || GameDatabase.Instance == null) return;
            ConfigNode[] nodes = GameDatabase.Instance.GetConfigNodes("DISHNET_SETTINGS");
            if (nodes.Length == 0)
            {
                Log.Warn("no DISHNET_SETTINGS node; using built-in defaults");
                _loaded = true;
                return;
            }
            ConfigNode node = nodes[nodes.Length - 1];
            Read(node, "strengthKnee", ref StrengthKnee);
            Read(node, "strengthPower", ref StrengthPower);
            Read(node, "stationRangeLevel1", ref StationRangeLevel1);
            Read(node, "stationRangeLevel2", ref StationRangeLevel2);
            Read(node, "stationRangeLevel3", ref StationRangeLevel3);
            Read(node, "deepSpaceMinimum", ref DeepSpaceMinimum);
            Read(node, "deepSpaceApoapsisFactor", ref DeepSpaceApoapsisFactor);
            Read(node, "statsSeconds", ref StatsSeconds);
            node.TryGetValue("minRebuildSeconds", ref MinRebuildSeconds);
            MinRebuildSeconds = Math.Max(0f, MinRebuildSeconds);
            node.TryGetValue("debug", ref _debug);
            StrengthKnee = Math.Max(0.0, Math.Min(0.99, StrengthKnee));
            StrengthPower = Math.Max(0.1, StrengthPower);
            _loaded = true;
            Log.Info($"settings: knee {StrengthKnee}, power {StrengthPower}, stations {StationRangeLevel1:E2}/{StationRangeLevel2:E2}/{StationRangeLevel3:E2} m, debug {(_debug ? "on" : "off")}");
        }

        private static void Read(ConfigNode node, string key, ref double value)
        {
            double parsed = value;
            if (node.TryGetValue(key, ref parsed)) value = parsed;
        }
    }
}

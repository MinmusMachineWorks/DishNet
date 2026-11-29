using System;

namespace DishNet.MapUI
{
    /// <summary>Which dish target lines (chevrons) the map draws for each vessel in scope.</summary>
    public enum TargetShow { Off, Unlinked, All }

    /// <summary>
    /// What the map view draws besides stock's link mode (docs/DESIGN.md §4, "Map options"): whose
    /// lines, then one choice per layer, set from DishNet's icons in the comms row (the cone icon,
    /// and the options panel). Flight and the Tracking Station each keep their own, as stock keeps
    /// its modes. Saved for the install, not the save, in
    /// <c>GameData/DishNet/PluginData/MapOptions.cfg</c>.
    /// </summary>
    public class MapOptions
    {
        /// <summary>In flight, every shown vessel's lines drawn as the focused vessel's are: stock's link mode, target lines, cones, potential targets. The Tracking Station doesn't use it: it draws every vessel unless the camera is on the selected one.</summary>
        public bool EveryVessel;
        /// <summary>A dish's cone, with its target line or a drawn link the dish carries, or with a body target always.</summary>
        public bool Cones = true;
        public TargetShow Targets = TargetShow.Unlinked;
        /// <summary>Potential targets: a network dish with no member draws a line to each member it could aim at.</summary>
        public bool PotentialTargets = true;

        private static readonly MapOptions FlightOptions = new MapOptions();
        private static readonly MapOptions TrackingOptions = new MapOptions();
        private static bool _loaded;

        private static string FilePath => KSPUtil.ApplicationRootPath + "GameData/DishNet/PluginData/MapOptions.cfg";

        /// <summary>The options for the scene now: the Tracking Station's there, flight's elsewhere.</summary>
        public static MapOptions Current
        {
            get
            {
                if (!_loaded) Load();
                return HighLogic.LoadedScene == GameScenes.TRACKSTATION ? TrackingOptions : FlightOptions;
            }
        }

        private static void Load()
        {
            _loaded = true;
            try
            {
                if (!System.IO.File.Exists(FilePath)) return;
                ConfigNode root = ConfigNode.Load(FilePath);
                ConfigNode node = root?.GetNode("DISHNET_MAP") ?? root;
                if (node == null) return;
                FlightOptions.Read(node.GetNode("FLIGHT"));
                TrackingOptions.Read(node.GetNode("TRACKINGSTATION"));
            }
            catch (Exception e)
            {
                Log.Warn($"map options: couldn't read {FilePath}: {e.Message}");
            }
        }

        /// <summary>Writes both scenes' options to the file.</summary>
        public static void Save()
        {
            try
            {
                var node = new ConfigNode("DISHNET_MAP");
                FlightOptions.Write(node.AddNode("FLIGHT"));
                TrackingOptions.Write(node.AddNode("TRACKINGSTATION"));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
                var file = new ConfigNode();
                file.AddNode(node);
                file.Save(FilePath);
            }
            catch (Exception e)
            {
                Log.Warn($"map options: couldn't write {FilePath}: {e.Message}");
            }
        }

        private void Read(ConfigNode node)
        {
            if (node == null) return;
            node.TryGetValue("everyVessel", ref EveryVessel);
            node.TryGetValue("cones", ref Cones);
            node.TryGetValue("potentialTargets", ref PotentialTargets);
            if (Enum.TryParse(node.GetValue("targets"), out TargetShow targets)) Targets = targets;
        }

        private void Write(ConfigNode node)
        {
            node.AddValue("everyVessel", EveryVessel);
            node.AddValue("cones", Cones);
            node.AddValue("targets", Targets);
            node.AddValue("potentialTargets", PotentialTargets);
        }
    }
}

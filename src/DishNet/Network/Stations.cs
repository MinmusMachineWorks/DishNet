using System;
using System.Collections.Generic;
using CommNet;
using UnityEngine;

namespace DishNet.Network
{
    /// <summary>
    /// Ground-station ranges (docs/DESIGN.md §7). Every stock <see cref="CommNetHome"/> in the
    /// scene that stock puts in the network is a station, by <c>CommNetHome.CreateNode</c>'s rule
    /// (<see cref="InNetwork"/>). Their nodes stay stock's; this class only says how far each one
    /// reaches, by name, and lists them for the target picker.
    /// </summary>
    public static class Stations
    {
        private static string _lastSummary;
        private static readonly Dictionary<string, double> Ranges = new Dictionary<string, double>();
        private static readonly Dictionary<string, string> DisplayNames = new Dictionary<string, string>();
        private static readonly Dictionary<Guid, string> ById = new Dictionary<Guid, string>();
        private static readonly List<string> NameList = new List<string>();

        /// <summary>The stations' node names, Mission Control first, then by name. Empty before the network starts.</summary>
        public static IReadOnlyList<string> Names => NameList;

        /// <summary>Whether a station of this node name is in the scene.</summary>
        public static bool Has(string name) => name != null && Ranges.ContainsKey(name);

        /// <summary>The station a dish target's Guid names (<see cref="DishTarget.StationId"/>), or null.</summary>
        public static string ByGuid(Guid id) => ById.TryGetValue(id, out string name) ? name : null;

        /// <summary>The station's name as the game shows it.</summary>
        public static string DisplayName(string name) =>
            DisplayNames.TryGetValue(name, out string shown) && !string.IsNullOrEmpty(shown) ? KSP.Localization.Localizer.Format(shown) : name;

        /// <summary>The name of the station that gets the deep-space range: the KSC, or the one nearest the space center.</summary>
        public static string MissionControl { get; private set; }

        /// <summary>The other stations' range, for a home node DishNet's list doesn't have (<see cref="RangeOf"/>).</summary>
        private static double _otherRange;
        private static readonly HashSet<string> Unknown = new HashSet<string>();

        /// <summary>
        /// The station's range in meters; 0 for a node that isn't a ground station. A home node
        /// that stock put in the network but the list doesn't have (it should match stock's rule,
        /// <see cref="InNetwork"/>) gets the other stations' range, with a warning once, rather
        /// than none, which would cut its links.
        /// </summary>
        public static double RangeOf(CommNode node)
        {
            if (node == null || node.name == null) return 0.0;
            if (Ranges.TryGetValue(node.name, out double range)) return range;
            if (!node.isHome) return 0.0;
            if (Unknown.Add(node.name)) Log.Warn($"station {node.name} is in the network but not in DishNet's list; giving it {_otherRange:E3} m");
            return _otherRange;
        }

        /// <summary>
        /// Works out every station's range from the scene's homes and the Tracking Station's level.
        /// Called when the network is created and when the Tracking Station is upgraded.
        /// </summary>
        public static void Refresh()
        {
            Ranges.Clear();
            DisplayNames.Clear();
            ById.Clear();
            NameList.Clear();
            CommNetHome[] homes = UnityEngine.Object.FindObjectsOfType<CommNetHome>();
            MissionControl = PickMissionControl(homes);
            int level = TrackingStationLevel();
            double other = level <= 1 ? Config.StationRangeLevel1 : level == 2 ? Config.StationRangeLevel2 : Config.StationRangeLevel3;
            double mission = level <= 1 ? Config.StationRangeLevel1 : level == 2 ? Config.StationRangeLevel2 : DeepSpaceRange();
            _otherRange = other;
            Unknown.Clear();
            foreach (CommNetHome home in homes)
            {
                if (string.IsNullOrEmpty(home.nodeName) || !InNetwork(home)) continue;
                Ranges[home.nodeName] = home.nodeName == MissionControl ? mission : other;
                DisplayNames[home.nodeName] = home.displaynodeName;
            }
            NameList.AddRange(Ranges.Keys);
            NameList.Sort((a, b) => a == MissionControl ? -1 : b == MissionControl ? 1 : string.CompareOrdinal(DisplayName(a), DisplayName(b)));
            foreach (string name in NameList) ById[DishTarget.StationId(name)] = name;
            // Logged when it changes (a new save, an upgrade); otherwise only with debug on.
            string summary = $"stations: {Ranges.Count}, Tracking Station level {level}, Mission Control {MissionControl ?? "none"} at {mission:E3} m, others {other:E3} m";
            if (summary != _lastSummary) Log.Info(summary);
            else Log.Detail(summary);
            _lastSummary = summary;
        }

        /// <summary>
        /// 1, 2 or 3. A pack with more levels (OPM's fourth) counts every level from the third up
        /// as 3. Outside career it's the top level, as stock's facilities are.
        /// </summary>
        public static int TrackingStationLevel()
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER) return 3;
            float normalized = ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.TrackingStation);
            int max = ScenarioUpgradeableFacilities.GetFacilityLevelCount(SpaceCenterFacility.TrackingStation); // the top level's index: 2 in stock
            if (max <= 0) return 3;
            int index = Mathf.RoundToInt(normalized * max); // 0-based
            return Math.Min(3, index + 1);
        }

        /// <summary><c>max(deepSpaceMinimum, factor × the largest apoapsis of a body orbiting the sun)</c>.</summary>
        public static double DeepSpaceRange()
        {
            double largest = 0.0;
            if (FlightGlobals.Bodies != null && FlightGlobals.Bodies.Count > 0)
            {
                CelestialBody sun = FlightGlobals.Bodies[0];
                foreach (CelestialBody body in FlightGlobals.Bodies)
                {
                    if (body == sun || body.orbit == null || body.referenceBody != sun) continue;
                    largest = Math.Max(largest, body.orbit.ApR);
                }
            }
            return Math.Max(Config.DeepSpaceMinimum, Config.DeepSpaceApoapsisFactor * largest);
        }

        /// <summary>
        /// Whether stock gives <paramref name="home"/> a node (<c>CommNetHome.CreateNode</c>): KSC's
        /// always; a permanent one (a Making History launch site, such as the Desert Launch Site)
        /// with "Allow other launch sites", whatever the extra-stations setting; the others (the
        /// extra stations) with "Enable Extra Groundstations".
        /// </summary>
        private static bool InNetwork(CommNetHome home)
        {
            Game game = HighLogic.CurrentGame;
            if (home.isKSC || game?.Parameters == null) return true;
            if (home.isPermanent) return game.Parameters.Difficulty.AllowOtherLaunchSites;
            return game.Parameters.CustomParams<CommNetParams>()?.enableGroundStations ?? true;
        }

        private static string PickMissionControl(CommNetHome[] homes)
        {
            foreach (CommNetHome home in homes)
                if (home.isKSC && !string.IsNullOrEmpty(home.nodeName)) return home.nodeName;

            Vector3 center = SpaceCenter.Instance != null ? SpaceCenter.Instance.transform.position : Vector3.zero;
            string best = null;
            float bestDistance = float.MaxValue;
            foreach (CommNetHome home in homes)
            {
                if (string.IsNullOrEmpty(home.nodeName)) continue;
                Transform t = home.nodeTransform != null ? home.nodeTransform : home.transform;
                float distance = SpaceCenter.Instance != null ? (t.position - center).sqrMagnitude : 0f;
                if (distance < bestDistance) { bestDistance = distance; best = home.nodeName; }
            }
            return best;
        }
    }
}

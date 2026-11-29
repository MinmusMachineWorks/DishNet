using System.Reflection;
using KSP.UI.Screens.Mapview;
using UnityEngine;

namespace DishNet.UI
{
    /// <summary>
    /// Stock's map icons, for the target picker's rows: the sprites stock's <see cref="MapNode"/>
    /// draws for vessels by type, bodies and KSC's sites (its private <c>iconSprites</c>, in the
    /// order <see cref="MapNode.GetIconIndex"/> picks from). They're read from any map node the
    /// game has loaded, which is in flight and the Tracking Station; the editor loads none, so
    /// there the rows have icons only once a flight scene has been visited this game session
    /// (null until then).
    /// </summary>
    internal static class Icons
    {
        private static readonly FieldInfo SpritesField = typeof(MapNode).GetField("iconSprites", BindingFlags.Instance | BindingFlags.NonPublic);
        private static Sprite[] _sprites;
        private static bool _logged;

        // MapNode.GetIconIndex's indices.
        private const int BodyIndex = 6, KscIndex = 27, LaunchSiteIndex = 25, RelayIndex = 24, GenericIndex = 22;

        public static Sprite Body => At(BodyIndex);
        /// <summary>Mission Control's is KSC's; the other ground stations get the launch site's.</summary>
        public static Sprite Station(bool missionControl) => At(missionControl ? KscIndex : LaunchSiteIndex);
        public static Sprite Network => At(RelayIndex);

        public static Sprite Vessel(VesselType type)
        {
            switch (type)
            {
                case VesselType.Debris: return At(7);
                case VesselType.SpaceObject: return At(21);
                case VesselType.Probe: return At(18);
                case VesselType.Rover: return At(19);
                case VesselType.Lander: return At(14);
                case VesselType.Ship: return At(20);
                case VesselType.Station: return At(0);
                case VesselType.Base: return At(5);
                case VesselType.EVA: return At(13);
                case VesselType.Flag: return At(11);
                case VesselType.Plane: return At(23);
                case VesselType.Relay: return At(RelayIndex);
                case VesselType.DeployedScienceController: return At(28);
                case VesselType.DeployedGroundPart: return At(29);
                default: return At(GenericIndex);
            }
        }

        /// <summary>A body's icon tint: its orbit's color, as the map draws it, or a warm white for the Sun.</summary>
        public static Color BodyColor(CelestialBody body)
        {
            Color color = body != null && body.orbitDriver != null ? body.orbitDriver.orbitColor : new Color(1f, 0.92f, 0.6f);
            color.a = 1f;
            return color;
        }

        private static Sprite At(int index)
        {
            // A cached sprite that Unity has since unloaded compares equal to null.
            if (_sprites == null || _sprites.Length == 0 || _sprites[0] == null) Find();
            return _sprites != null && index < _sprites.Length ? _sprites[index] : null;
        }

        private static void Find()
        {
            _sprites = null;
            if (SpritesField == null) return;
            foreach (MapNode node in Resources.FindObjectsOfTypeAll<MapNode>())
            {
                if (SpritesField.GetValue(node) is Sprite[] sprites && sprites.Length > 29 && sprites[0] != null)
                {
                    _sprites = sprites;
                    if (!_logged)
                    {
                        _logged = true;
                        Log.Detail($"icons: {sprites.Length} map icons from {node.name}");
                    }
                    return;
                }
            }
        }
    }
}

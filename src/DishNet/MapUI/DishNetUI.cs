using System.Collections.Generic;
using CommNet;
using DishNet.Network;
using KSP.Localization;
using UnityEngine;

namespace DishNet.MapUI
{
    /// <summary>
    /// The map view's link lines (docs/DESIGN.md §4, "Map view"), in place of stock's drawing:
    /// stock's modes, colors and mode button, but each line is its own pooled
    /// <see cref="LineRenderer"/>, as in RealAntennas' <c>RACommNetUI</c>. Stock draws every line as
    /// one <c>VectorLine</c> and makes it again whenever a link comes or goes, which flickers.
    /// <list type="bullet">
    /// <item><b>Path</b> and <b>first hop:</b> the vessel's command path
    /// (<see cref="Vessel.DishNetVessel.CommandPath"/>), the path LightLag measures.</item>
    /// <item><b>Vessel links</b> and <b>network:</b> as in stock. <b>None</b> draws no links.</item>
    /// <item>The rest follows <see cref="MapOptions"/>: whose lines (the focused vessel's, or every
    /// vessel's as if each were focused, stock's mode included); target lines (chevrons toward the
    /// target); dish cones (grey edges), shown with their dish's target line or a drawn link the dish
    /// carries; and, for a
    /// network dish with no member, chevrons from it toward each member (amber if a body is in the way,
    /// grey if out of range).</item>
    /// <item>The focused vessel is the active vessel in flight, and in the Tracking Station the
    /// selected one while the camera is on it; with none, the Tracking Station draws every
    /// vessel's lines.</item>
    /// <item>Lines to vessels the map's vessel-type filter hides aren't drawn, except the focused
    /// vessel's own.</item>
    /// </list>
    /// </summary>
    public class DishNetUI : CommNetUI
    {
        /// <summary>Line widths on screen, in pixels: links, cone edges, chevron lines (each chevron as tall as this).</summary>
        private const float LinkPixels = 2f, ConePixels = 1.25f, ChevronPixels = 12f;

        /// <summary>Solid lines' material: a plain hard-edged one (<c>Sprites/Default</c>), shared. Stock's telemetry texture fades out across its width and looks soft on thin lines.</summary>
        private Material _solid;
        /// <summary>Target lines' material: <see cref="_solid"/>'s shader with the chevron texture, shared.</summary>
        private Material _chevronMaterial;

        /// <summary>Faint, so cones don't read as vessel orbits.</summary>
        private static readonly Color ConeColor = new Color(0.7f, 0.7f, 0.7f, 0.3f);
        private static readonly Color TargetColor = new Color(0.45f, 0.75f, 1f, 0.8f);
        private static readonly Color BlockedColor = new Color(1f, 0.65f, 0.15f, 0.8f);
        private static readonly Color OutOfRangeColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);

        /// <summary>A cone on a vessel or station target narrower than this (cosine of half of 1°) is drawn only as the link line, which it would hide under.</summary>
        private static readonly double NarrowCone = System.Math.Cos(0.5 * System.Math.PI / 180.0);

        /// <summary>The axis cones spread across, so each lies in that body's equatorial plane, which stays put as the camera turns (RT's choice): the map's focus body's.</summary>
        private Vector3d _coneUp = Vector3d.up;

        private RendererPool _links, _cones, _chevrons;
        /// <summary>The links drawn this frame, so a link on several paths is drawn once.</summary>
        private readonly HashSet<CommLink> _drawn = new HashSet<CommLink>();
        private Camera _camera;

        protected override void Awake()
        {
            base.Awake();
            Shader shader = Shader.Find("Sprites/Default");
            _solid = shader != null ? new Material(shader) : lineMaterial;
            _links = new RendererPool(() => CreateRenderer("DishNetLink", LineKind.Solid));
            _cones = new RendererPool(() => CreateRenderer("DishNetCone", LineKind.Solid));
            _chevrons = new RendererPool(() => CreateRenderer("DishNetTarget", LineKind.Chevrons));
        }

        protected override void OnDestroy()
        {
            _links?.DestroyAll();
            _cones?.DestroyAll();
            _chevrons?.DestroyAll();
            if (_solid != null && _solid != lineMaterial) Destroy(_solid);
            if (_chevronMaterial != null) Destroy(_chevronMaterial);
            base.OnDestroy();
        }

        public override void Hide()
        {
            ReturnAll();
            base.Hide();
        }

        /// <summary>Runs in LateUpdate (BetterLateThanNever) while the map is shown. Picks the vessel and mode as stock does, then draws.</summary>
        protected override void UpdateDisplay()
        {
            ReturnAll();
            if (CommNetNetwork.Instance == null || MapView.fetch == null) return;

            MapObject focus = PlanetariumCamera.fetch != null ? PlanetariumCamera.fetch.target : null;
            MapOptions options = MapOptions.Current;
            // The focused vessel, the same one an "active vessel" dish target follows.
            if (FlightGlobals.ActiveVessel == null)
            {
                useTSBehavior = true;
                vessel = DishNetwork.FocusedVessel();
            }
            else
            {
                useTSBehavior = false;
                vessel = FlightGlobals.ActiveVessel;
            }
            if (!HasNode)
            {
                useTSBehavior = true;
                // With no vessel's links to draw, stock's globe only turns the network on and off.
                if (!EveryVessel && ModeTrackingStation != DisplayMode.None && ModeTrackingStation != DisplayMode.Network)
                {
                    ScreenMessages.PostScreenMessage(Localizer.Format("#autoLOC_118264", Localizer.Format(DisplayMode.Network.displayDescription())), 5f);
                    ModeTrackingStation = DisplayMode.Network;
                }
            }
            Mode = useTSBehavior ? ModeTrackingStation : ModeFlightMap;

            if (draw3dLines != MapView.Draw3DLines)
            {
                draw3dLines = MapView.Draw3DLines;
                int layer = Layer(draw3dLines);
                _links.SetLayer(layer);
                _cones.SetLayer(layer);
                _chevrons.SetLayer(layer);
            }
            _camera = PlanetariumCamera.Camera;
            if (_camera == null) return;

            CelestialBody frame = focus == null ? null : focus.vessel != null ? focus.vessel.mainBody : focus.celestialBody;
            _coneUp = frame != null ? (Vector3d)frame.transform.up : Vector3d.up;

            CommNetwork net = CommNetNetwork.Instance.CommNet;
            CommNode node = HasNode ? vessel.connection.Comm : null;
            _drawn.Clear();

            // Whose lines: the focused vessel's, or with every vessel, each shown vessel's as if it were focused.
            _scope.Clear();
            if (node is DishNode focused && focused.Vessel != null) _scope.Add(focused);
            if (EveryVessel)
                for (int i = 0; i < net.Count; i++)
                    if (net[i] is DishNode other && other != node && other.Vessel != null && Visible(other)) _scope.Add(other);

            // Links: stock's mode, for each vessel in scope; network is every link whoever's in scope.
            if (Mode == DisplayMode.Network)
            {
                List<CommLink> links = net.Links;
                for (int i = 0; i < links.Count; i++)
                    if (Visible(links[i].a) && Visible(links[i].b)) DrawLink(links[i], (float)links[i].GetBestSignal());
            }
            else if (Mode != DisplayMode.None)
                foreach (DishNode scoped in _scope)
                    DrawLinks(scoped, scoped == node);

            // Dishes, after the links so a cone can tell whether its dish's link is drawn.
            foreach (DishNode scoped in _scope)
                if (scoped.Dishes.Count > 0 && (options.Cones || options.Targets != TargetShow.Off || options.PotentialTargets))
                    DrawDishes(scoped, options.Cones, options.Targets, options.PotentialTargets);
        }

        /// <summary>The vessels whose lines are drawn this frame (<see cref="EveryVessel"/>).</summary>
        private readonly List<DishNode> _scope = new List<DishNode>();

        /// <summary>Whether the focused vessel is in the network, so stock's other link modes have something to draw.</summary>
        private bool HasNode => vessel != null && vessel.connection != null && vessel.connection.Comm?.Net != null;

        /// <summary>
        /// Whether every shown vessel's lines are drawn: in flight, <see cref="MapOptions.EveryVessel"/>;
        /// in the Tracking Station, unless the camera is on the selected vessel (which narrows the map
        /// to it, so the option isn't offered there).
        /// </summary>
        private bool EveryVessel => FlightGlobals.ActiveVessel == null ? !HasNode : MapOptions.Current.EveryVessel;

        /// <summary>
        /// Stock lets the globe step through every mode only with a vessel in the network, and
        /// otherwise turns the network on and off. Every vessel gives those modes something to draw,
        /// so with it every mode is allowed: always in the Tracking Station, selected or not.
        /// </summary>
        public override void ClampAndSetMode(ref DisplayMode curMode, DisplayMode newMode)
        {
            if (!HasNode && !EveryVessel)
                newMode = curMode != DisplayMode.None ? DisplayMode.None : DisplayMode.Network;
            Mode = curMode = newMode;
        }

        /// <summary>Command paths of unloaded vessels, worked out for the map, and the network update they're from.</summary>
        private readonly Dictionary<DishNode, CommPath> _paths = new Dictionary<DishNode, CommPath>();
        private readonly CommPath _scratch = new CommPath();
        private int _pathsVersion = -1;

        /// <summary>
        /// A vessel's command path as the network is now. A loaded vessel keeps its own up to date;
        /// stock works an unloaded vessel's out only once, so the map works it out again after each
        /// network update, for the vessels it draws paths for.
        /// </summary>
        private CommPath PathOf(DishNode scoped)
        {
            if (scoped.Vessel.loaded) return (scoped.Vessel.connection as Vessel.DishNetVessel)?.CommandPath;
            int version = DishNetwork.Instance?.Version ?? 0;
            if (version != _pathsVersion)
            {
                _pathsVersion = version;
                _fresh.Clear();
            }
            if (!_paths.TryGetValue(scoped, out CommPath path)) _paths[scoped] = path = new CommPath();
            if (_fresh.Add(scoped)) Vessel.DishNetVessel.FindCommandPath(scoped, path, _scratch);
            return path;
        }

        /// <summary>The unloaded vessels whose path <see cref="PathOf"/> has worked out since the last network update.</summary>
        private readonly HashSet<DishNode> _fresh = new HashSet<DishNode>();

        /// <summary>One vessel's links in stock's mode: its first hop, its command path, or every link it has.</summary>
        private void DrawLinks(DishNode scoped, bool focused)
        {
            CommPath path = Mode == DisplayMode.FirstHop || Mode == DisplayMode.Path ? PathOf(scoped) : null;
            switch (Mode)
            {
                case DisplayMode.FirstHop:
                    if (path != null && path.Count > 0) DrawHop(path[0]);
                    break;
                case DisplayMode.Path:
                    if (path != null)
                        for (int i = 0; i < path.Count; i++) DrawHop(path[i]);
                    break;
                case DisplayMode.VesselLinks:
                    foreach (CommLink link in scoped.Values)
                        if (focused || (Visible(link.a) && Visible(link.b)))
                            DrawLink(link, (float)link.GetSignalStrength(link.a != scoped, link.b != scoped));
                    break;
            }
        }

        /// <summary>Whether the map's own vessel-type filter shows <paramref name="node"/>'s vessel; ground stations always show.</summary>
        private static bool Visible(CommNode node) =>
            !(node is DishNode dish) || dish.Vessel == null || MapViewFiltering.CheckAgainstFilter(dish.Vessel);

        /// <summary>A command path's hop, by the network's own link, so a link on several paths is drawn once; a hop whose link is gone isn't drawn.</summary>
        private void DrawHop(CommLink hop)
        {
            if (hop?.a == null || hop.b == null || !hop.a.TryGetValue(hop.b, out CommLink link)) return;
            DrawLink(link, (float)hop.signalStrength);
        }

        /// <summary>One link, colored by strength as stock colors it, unless it's drawn already this frame.</summary>
        private void DrawLink(CommLink link, float strength)
        {
            if (link?.a == null || link.b == null || !_drawn.Add(link)) return;
            float lerp = Mathf.Pow(Mathf.Clamp01(strength), colorLerpPower);
            Color color = swapHighLow ? Color.Lerp(colorHigh, colorLow, lerp) : Color.Lerp(colorLow, colorHigh, lerp);
            SetLine(_links.Get(), Scaled(link.a.position), Scaled(link.b.position), color, LinkPixels);
        }

        /// <summary>
        /// Each of <paramref name="node"/>'s dishes that has a target in the network (§4, "Map
        /// view"). Target lines (chevrons toward the target, as long as the cone): with
        /// <see cref="TargetShow.Unlinked"/>, to a vessel or station target it isn't linked to; with
        /// <see cref="TargetShow.All"/>, to every target, a body's center included. With
        /// <paramref name="cones"/>, the cone of a dish whose target line is drawn, or a drawn link it
        /// carries (<see cref="ConeCarriesDrawnLink"/>), and of every
        /// dish aimed at a body (its cone is the only picture of what it covers): two edges, as long as the dish's range or the distance to the target, whichever
        /// is shorter, spread across <see cref="_coneUp"/>. With <paramref name="potential"/>, a
        /// network dish with no member draws chevrons toward each member.
        /// </summary>
        private void DrawDishes(DishNode node, bool cones, TargetShow targets, bool potential)
        {
            if (node.Vessel == null) return;
            Vector3d from = node.Vessel.GetWorldPos3D();
            for (int d = 0; d < node.Dishes.Count; d++)
            {
                Dish dish = node.Dishes[d];
                Vector3d center;
                CommNode direct = dish.Direct;
                if (direct is DishNode target && target.Vessel != null) center = target.Vessel.GetWorldPos3D();
                else if (direct != null) center = direct.position;
                else if (dish.Target.Kind == TargetKind.Body && dish.Target.Body != null) center = dish.Target.Body.position;
                else
                {
                    if (potential && dish.Target.Kind == TargetKind.Network) DrawCandidates(node, dish, from);
                    continue;
                }

                Vector3d axis = center - from;
                double distance = axis.magnitude;
                if (!(distance > 0.0)) continue;
                double length = System.Math.Min(distance, dish.Range);
                Vector3d direction = axis / distance;
                Vector3 start = Scaled(from);

                bool linked = direct != null && node.ContainsKey(direct);
                bool targetLine = targets == TargetShow.All || (targets == TargetShow.Unlinked && direct != null && !linked);
                if (targetLine) SetChevrons(start, Scaled(from + direction * length), TargetColor);

                if (!cones || (direct != null && dish.CosHalfAngle > NarrowCone)) continue;
                if (direct != null && !targetLine && !ConeCarriesDrawnLink(node, dish)) continue;
                Vector3d side = Vector3d.Cross(direction, _coneUp);
                if (side.sqrMagnitude < 1e-6) side = Vector3d.Cross(direction, Vector3d.right);
                side = side.normalized;
                double cos = System.Math.Max(-1.0, System.Math.Min(1.0, dish.CosHalfAngle));
                double sin = System.Math.Sqrt(1.0 - cos * cos);
                Vector3d edge1 = from + (direction * cos + side * sin) * length;
                Vector3d edge2 = from + (direction * cos - side * sin) * length;
                // Each edge its own line, so its width is right at both ends.
                SetLine(_cones.Get(), start, Scaled(edge1), ConeColor, ConePixels);
                SetLine(_cones.Get(), start, Scaled(edge2), ConeColor, ConePixels);
            }
        }

        /// <summary>
        /// Whether <paramref name="dish"/> carries one of <paramref name="node"/>'s drawn links, to
        /// its target or to anything else in its cone (say a dish aimed at Mission Control whose
        /// path runs through another station in the cone), as the link check recorded it
        /// (<see cref="DishNetwork.Carries"/>).
        /// </summary>
        private bool ConeCarriesDrawnLink(DishNode node, Dish dish)
        {
            DishNetwork net = DishNetwork.Instance;
            if (net == null) return false;
            foreach (CommLink link in node.Values)
                if (_drawn.Contains(link) && net.Carries(link, node, dish.Key)) return true;
            return false;
        }

        /// <summary>
        /// A network dish with no member: a chevron line from the dish toward every member, amber if
        /// it's in range but a body is in the way, grey if it's out of range
        /// (<see cref="DishNetwork.CandidatesOf"/>).
        /// </summary>
        private void DrawCandidates(DishNode node, Dish dish, Vector3d from)
        {
            List<DishNetwork.Candidate> candidates = DishNetwork.Instance?.CandidatesOf(dish.Key);
            if (candidates == null) return;
            Vector3 start = Scaled(from);
            for (int i = 0; i < candidates.Count; i++)
            {
                DishNode member = candidates[i].Member;
                if (member?.Vessel == null || member == node || !Visible(member)) continue;
                SetChevrons(start, Scaled(member.Vessel.GetWorldPos3D()), candidates[i].Blocked ? BlockedColor : OutOfRangeColor);
            }
        }

        /// <summary>The most chevrons on one line; past that it stops short.</summary>
        private const int MaxChevrons = 200;
        private readonly Vector3[] _chevronPoints = new Vector3[MaxChevrons + 1];
        private readonly float[] _chevronWidths = new float[MaxChevrons + 1];
        private readonly float[] _chevronAlong = new float[MaxChevrons + 1];

        /// <summary>
        /// A line of chevrons pointing from <paramref name="start"/> toward <paramref name="end"/>:
        /// a target line (where a dish points) or a potential target's (where it could), from the dish. Each is its own segment of the line, sized where it sits so every
        /// one is <see cref="ChevronPixels"/> tall and twice that long on screen, even on a line
        /// running away from the camera (one tiling rate for the whole line stretches them at the
        /// near end and squashes them at the far one). It ends at the last whole chevron.
        /// </summary>
        private void SetChevrons(Vector3 start, Vector3 end, Color color)
        {
            Vector3 axis = end - start;
            float length = axis.magnitude;
            if (!(length > 0f)) return;
            Vector3 direction = axis / length;
            int n = 0;
            float along = 0f;
            _chevronPoints[0] = start;
            _chevronWidths[0] = Width(start, ChevronPixels);
            _chevronAlong[0] = 0f;
            while (n < MaxChevrons)
            {
                float step = 2f * _chevronWidths[n];
                if (along + step > length) break;
                along += step;
                n++;
                _chevronPoints[n] = start + direction * along;
                _chevronWidths[n] = Width(_chevronPoints[n], ChevronPixels);
                _chevronAlong[n] = along;
            }
            if (n == 0) return;

            LineRenderer line = _chevrons.Get();
            line.positionCount = n + 1;
            var keys = new Keyframe[n + 1];
            for (int i = 0; i <= n; i++)
            {
                line.SetPosition(i, _chevronPoints[i]);
                keys[i] = new Keyframe(_chevronAlong[i] / along, _chevronWidths[i]);
            }
            for (int i = 0; i <= n; i++)
            {
                int a = Mathf.Max(0, i - 1), b = Mathf.Min(n, i + 1);
                float slope = (keys[b].value - keys[a].value) / Mathf.Max(1e-6f, keys[b].time - keys[a].time);
                keys[i].inTangent = keys[i].outTangent = slope;
            }
            line.widthMultiplier = 1f;
            line.widthCurve = new AnimationCurve(keys);
            line.startColor = line.endColor = color;
            line.enabled = true;
        }

        private static Texture2D _chevron;

        /// <summary>One bold chevron (›) pointing along the line, white on clear, in a tile twice as long as it's tall; mipmapped so it stays clean at its small size on screen.</summary>
        private static Texture2D Chevron()
        {
            if (_chevron != null) return _chevron;
            const int w = 64, h = 32;
            const float stroke = 3.5f;
            _chevron = new Texture2D(w, h, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var tip = new Vector2(42f, h / 2f);
            var top = new Vector2(20f, h - 4f);
            var bottom = new Vector2(20f, 4f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(Distance(p, top, tip), Distance(p, bottom, tip));
                _chevron.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(stroke + 0.5f - d)));
            }
            _chevron.Apply();
            return _chevron;
        }

        private static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        private void SetLine(LineRenderer line, Vector3 start, Vector3 end, Color color, float pixels)
        {
            line.positionCount = 2;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            line.startColor = line.endColor = color;
            line.startWidth = Width(start, pixels);
            line.endWidth = Width(end, pixels);
            line.enabled = true;
        }

        /// <summary>The width in scaled space that shows as <paramref name="pixels"/> on screen at <paramref name="scaled"/>.</summary>
        private float Width(Vector3 scaled, float pixels)
        {
            float distance = Vector3.Distance(_camera.transform.position, scaled);
            return distance * 2f * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, _camera.pixelHeight) * pixels;
        }

        private static Vector3 Scaled(Vector3d world) => ScaledSpace.LocalToScaledSpace(world);

        private void ReturnAll()
        {
            _links?.ReturnAll();
            _cones?.ReturnAll();
            _chevrons?.ReturnAll();
        }

        private enum LineKind { Solid, Chevrons }

        private LineRenderer CreateRenderer(string name, LineKind kind)
        {
            LineRenderer line = new GameObject(name).AddComponent<LineRenderer>();
            if (kind == LineKind.Chevrons)
            {
                // One chevron per segment (SetChevrons), so they can share one material.
                if (_chevronMaterial == null) _chevronMaterial = new Material(_solid) { mainTexture = Chevron() };
                line.sharedMaterial = _chevronMaterial;
                line.textureMode = LineTextureMode.RepeatPerSegment;
            }
            else
            {
                line.sharedMaterial = _solid;
                line.textureMode = LineTextureMode.Stretch;
            }
            line.gameObject.layer = Layer(MapView.fetch != null && MapView.Draw3DLines);
            line.receiveShadows = false;
            line.generateLightingData = false;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.useWorldSpace = true;
            line.enabled = false;
            return line;
        }

        /// <summary>The layer RA draws on: the map's 3D lines layer zoomed in, scaled scenery zoomed out.</summary>
        private static int Layer(bool draw3D) => draw3D ? 31 : 10;

        /// <summary>
        /// Line renderers handed out in draw order each frame and all taken back at the start of the
        /// next; it grows to the most drawn in one frame (RA's pattern).
        /// </summary>
        private sealed class RendererPool
        {
            private readonly List<LineRenderer> _renderers = new List<LineRenderer>();
            private readonly System.Func<LineRenderer> _create;
            private int _used;

            public RendererPool(System.Func<LineRenderer> create) => _create = create;

            public LineRenderer Get()
            {
                if (_used == _renderers.Count) _renderers.Add(_create());
                else if (_renderers[_used] == null) _renderers[_used] = _create();
                return _renderers[_used++];
            }

            public void ReturnAll()
            {
                for (int i = 0; i < _used; i++)
                    if (_renderers[i] != null) _renderers[i].enabled = false;
                _used = 0;
            }

            public void SetLayer(int layer)
            {
                foreach (LineRenderer line in _renderers)
                    if (line != null) line.gameObject.layer = layer;
            }

            public void DestroyAll()
            {
                foreach (LineRenderer line in _renderers)
                    if (line != null) Destroy(line.gameObject);
                _renderers.Clear();
                _used = 0;
            }
        }
    }
}

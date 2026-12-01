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
    /// carries, on any vessel at an end of a drawn link, in scope or not; and, for a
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
        /// <summary>Chevrons' material: <see cref="_solid"/>'s shader with the chevron texture.</summary>
        private Material _chevronMaterial;
        /// <summary>
        /// Every chevron line drawn this frame, as one mesh of camera-facing quads, one per chevron
        /// (<see cref="SetChevrons"/>), rebuilt each frame; colors are per vertex.
        /// </summary>
        private GameObject _chevronObject;
        private Mesh _chevronMesh;
        private readonly List<Vector3> _chevronVertices = new List<Vector3>();
        private readonly List<Vector2> _chevronUVs = new List<Vector2>();
        private readonly List<Color> _chevronColors = new List<Color>();
        private readonly List<int> _chevronTriangles = new List<int>();

        /// <summary>Faint, so cones don't read as vessel orbits.</summary>
        private static readonly Color ConeColor = new Color(0.7f, 0.7f, 0.7f, 0.3f);
        private static readonly Color TargetColor = new Color(0.45f, 0.75f, 1f, 0.8f);
        private static readonly Color BlockedColor = new Color(1f, 0.65f, 0.15f, 0.8f);
        private static readonly Color OutOfRangeColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);

        /// <summary>A cone on a vessel or station target narrower than this (cosine of half of 1°) is drawn only as the link line, which it would hide under.</summary>
        private static readonly double NarrowCone = System.Math.Cos(0.5 * System.Math.PI / 180.0);

        /// <summary>The axis cones spread across, so each lies in that body's equatorial plane, which stays put as the camera turns (RT's choice): the map's focus body's.</summary>
        private Vector3d _coneUp = Vector3d.up;

        private RendererPool _links, _cones;
        /// <summary>The links drawn this frame, so a link on several paths is drawn once.</summary>
        private readonly HashSet<CommLink> _drawn = new HashSet<CommLink>();
        private Camera _camera;

        protected override void Awake()
        {
            base.Awake();
            Shader shader = Shader.Find("Sprites/Default");
            _solid = shader != null ? new Material(shader) : lineMaterial;
            _links = new RendererPool(() => CreateRenderer("DishNetLink"));
            _cones = new RendererPool(() => CreateRenderer("DishNetCone"));

            _chevronMaterial = new Material(_solid) { mainTexture = Chevron() };
            _chevronMesh = new Mesh { name = "DishNetChevrons" };
            _chevronMesh.MarkDynamic();
            _chevronObject = new GameObject("DishNetChevrons");
            _chevronObject.layer = Layer(MapView.fetch != null && MapView.Draw3DLines);
            _chevronObject.AddComponent<MeshFilter>().sharedMesh = _chevronMesh;
            MeshRenderer renderer = _chevronObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _chevronMaterial;
            renderer.receiveShadows = false;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        protected override void OnDestroy()
        {
            _links?.DestroyAll();
            _cones?.DestroyAll();
            if (_chevronObject != null) Destroy(_chevronObject);
            if (_chevronMesh != null) Destroy(_chevronMesh);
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
                if (_chevronObject != null) _chevronObject.layer = layer;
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
            // Cones follow the drawn links: a dish at either end of one that carries it shows its
            // cone, whoever's in scope (a relay on the focused vessel's path, say).
            if (options.Cones && _drawn.Count > 0)
            {
                _ends.Clear();
                foreach (CommLink link in _drawn)
                {
                    if (link.a is DishNode a && a.Vessel != null && a.Dishes.Count > 0 && !_scope.Contains(a)) _ends.Add(a);
                    if (link.b is DishNode b && b.Vessel != null && b.Dishes.Count > 0 && !_scope.Contains(b)) _ends.Add(b);
                }
                foreach (DishNode end in _ends) DrawDishes(end, true, TargetShow.Off, false, linkedOnly: true);
            }
            FlushChevrons();
        }

        /// <summary>The vessels whose lines are drawn this frame (<see cref="EveryVessel"/>).</summary>
        private readonly List<DishNode> _scope = new List<DishNode>();

        /// <summary>Vessels outside <see cref="_scope"/> at an end of a drawn link, for their cones.</summary>
        private readonly HashSet<DishNode> _ends = new HashSet<DishNode>();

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
        /// <see cref="TargetShow.Unlinked"/>, to a vessel or station target it isn't linked to, or a
        /// body target out of its reach (<see cref="TargetLineColor"/>'s grey); with
        /// <see cref="TargetShow.All"/>, to every target, a body's center included. With
        /// <paramref name="cones"/>, the cone of a dish whose target line is drawn, or a drawn link it
        /// carries (<see cref="ConeCarriesDrawnLink"/>), and of every
        /// dish aimed at a body (its cone is the only picture of what it covers): two edges, as long as the dish's range or the distance to the target, whichever
        /// is shorter, spread across <see cref="_coneUp"/>. With <paramref name="potential"/>, a
        /// network dish with no member draws chevrons toward each member. With
        /// <paramref name="linkedOnly"/> (a vessel outside the scope at an end of a drawn link), only
        /// the cones of dishes that carry a drawn link, a body target's included.
        /// </summary>
        private void DrawDishes(DishNode node, bool cones, TargetShow targets, bool potential, bool linkedOnly = false)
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
                bool targetLine = false;
                if (targets != TargetShow.Off)
                {
                    Color lineColor = TargetLineColor(node, dish, direct, linked, distance);
                    // Unlinked: a vessel or station it has no link to, or a body out of its reach.
                    targetLine = targets == TargetShow.All || (direct != null ? !linked : lineColor == OutOfRangeColor);
                    if (targetLine) SetChevrons(start, Scaled(from + direction * length), lineColor);
                }

                if (!cones || (direct != null && dish.CosHalfAngle > NarrowCone)) continue;
                if ((direct != null || linkedOnly) && !targetLine && !ConeCarriesDrawnLink(node, dish)) continue;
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
        /// A target line's color: blue when the vessel links to its target; for a vessel or station
        /// it has no link to, the potential-target colors, grey when it's out of range and amber when
        /// it's in range with a body in the way. A dish aimed at a body links to whatever is in its
        /// cone, not to the body, so its line is blue while the dish carries a link, grey when even
        /// the near edge of the body's SOI is past the dish's range (nothing there could link), and
        /// blue otherwise.
        /// </summary>
        private static Color TargetLineColor(DishNode node, Dish dish, CommNode direct, bool linked, double distance)
        {
            if (linked) return TargetColor;
            DishNetwork net = DishNetwork.Instance;
            if (net == null) return TargetColor;
            if (direct != null) return net.InRange(node, direct) ? BlockedColor : OutOfRangeColor;
            if (dish.Target.Kind != TargetKind.Body || dish.Target.Body == null) return TargetColor;
            foreach (CommLink link in node.Values)
                if (net.Carries(link, node, dish.Key)) return TargetColor;
            return distance - dish.Target.Body.sphereOfInfluence > dish.Range ? OutOfRangeColor : TargetColor;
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

        /// <summary>Chevrons' spacing on screen, in pixels: each is a tile twice as long as it's tall.</summary>
        private const float ChevronSpacing = 2f * ChevronPixels;
        /// <summary>The most chevrons in one frame, all lines together; past that, lines stop short.</summary>
        private const int MaxChevrons = 6000;
        /// <summary>The most chevrons tried along one line's visible part.</summary>
        private const int MaxSteps = 20000;
        /// <summary>
        /// The least foreshortening the spacing follows: a line pointing almost at the camera
        /// spaces its chevrons as one at this, √0.15 ≈ 0.39 of <see cref="ChevronSpacing"/>.
        /// </summary>
        private const float MinForeshortening = 0.15f;

        /// <summary>
        /// A line of chevrons pointing from <paramref name="start"/> toward <paramref name="end"/>:
        /// a target line (where a dish points) or a potential target's (where it could), from the
        /// dish. Each chevron is its own camera-facing quad, <see cref="ChevronPixels"/> tall
        /// wherever it sits, the next one starting where it ends. They're spaced on screen, partly
        /// following perspective: the spacing is <see cref="ChevronSpacing"/> times the square root
        /// of the line's foreshortening there (1 across the screen, toward 0 pointing at the camera;
        /// at least <see cref="MinForeshortening"/>), so a line running away from the camera
        /// squeezes its chevrons a little, as perspective does, without packing them into a streak
        /// (spaced in space, they'd squeeze by the whole foreshortening). The foreshortening at a
        /// point is its screen length per length along the line over what it would be across the
        /// screen at that depth: U·w₀·w₁·p / (L·w), with p the size of a pixel at depth 1 and L the
        /// line's length. A point at screen
        /// distance u from the start is found exactly from the ends' depths (a line's projection is
        /// a line, and its screen distance goes as t / depth): t = u·w₀ / (U·w₁ − u·(w₁ − w₀)), with
        /// U the line's whole length on screen. Only the part on screen (with a margin) gets
        /// chevrons, counted from where it comes on screen: the dish when it's on screen, else the
        /// margin's edge. That point barely moves while the camera holds still, even as the dish
        /// moves off screen, so neither do the chevrons; they slide as the camera moves. The line
        /// ends at its last whole chevron. A part behind the camera is cut off.
        /// </summary>
        private void SetChevrons(Vector3 start, Vector3 end, Color color)
        {
            Matrix4x4 view = _camera.worldToCameraMatrix;
            float nearest = _camera.nearClipPlane * 2f;
            float w0 = -view.MultiplyPoint(start).z, w1 = -view.MultiplyPoint(end).z;
            if (w0 < nearest && w1 < nearest) return;
            if (w0 < nearest)
            {
                start = Vector3.Lerp(start, end, (nearest - w0) / (w1 - w0));
                w0 = nearest;
            }
            else if (w1 < nearest)
            {
                end = Vector3.Lerp(start, end, (nearest - w0) / (w1 - w0));
                w1 = nearest;
            }

            Vector2 s0 = _camera.WorldToScreenPoint(start), s1 = _camera.WorldToScreenPoint(end);
            float total = (s1 - s0).magnitude;
            if (total < ChevronSpacing) return;
            float margin = 2f * ChevronSpacing;
            if (!ClipToRect(s0, s1, new Rect(-margin, -margin, _camera.pixelWidth + 2f * margin, _camera.pixelHeight + 2f * margin), out float from, out float to))
                return;
            float visibleFrom = from * total, visibleTo = to * total;

            Vector3 camera = _camera.transform.position;
            float perPixel = 2f * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, _camera.pixelHeight);
            // The line's foreshortening at t is shortening / depth(t): see Foreshortening.
            float shortening = total * w0 * w1 * perPixel / Mathf.Max(1e-6f, (end - start).magnitude);
            // Counted from where the line comes on screen (the dish, when it's on screen).
            float u = visibleFrom;
            for (int guard = 0; guard < MaxSteps && u < visibleTo && _chevronVertices.Count < 4 * MaxChevrons; guard++)
            {
                float ta = AtScreenDistance(u, total, w0, w1);
                float step = ChevronSpacing * Mathf.Sqrt(Mathf.Clamp(shortening / Mathf.Lerp(w0, w1, ta), MinForeshortening, 1f));
                if (u + step > total) break;
                u += step;
                float tb = AtScreenDistance(u, total, w0, w1);
                Vector3 a = Vector3.LerpUnclamped(start, end, ta), b = Vector3.LerpUnclamped(start, end, tb);
                Vector3 side = Vector3.Cross(b - a, (a + b) * 0.5f - camera);
                if (side.sqrMagnitude < 1e-20f) continue;
                side.Normalize();
                float ha = 0.5f * ChevronPixels * perPixel * Mathf.Lerp(w0, w1, ta);
                float hb = 0.5f * ChevronPixels * perPixel * Mathf.Lerp(w0, w1, tb);

                int v = _chevronVertices.Count;
                _chevronVertices.Add(a - side * ha);
                _chevronVertices.Add(a + side * ha);
                _chevronVertices.Add(b + side * hb);
                _chevronVertices.Add(b - side * hb);
                _chevronUVs.Add(new Vector2(0f, 0f));
                _chevronUVs.Add(new Vector2(0f, 1f));
                _chevronUVs.Add(new Vector2(1f, 1f));
                _chevronUVs.Add(new Vector2(1f, 0f));
                for (int c = 0; c < 4; c++) _chevronColors.Add(color);
                _chevronTriangles.Add(v);
                _chevronTriangles.Add(v + 1);
                _chevronTriangles.Add(v + 2);
                _chevronTriangles.Add(v);
                _chevronTriangles.Add(v + 2);
                _chevronTriangles.Add(v + 3);
            }
        }

        /// <summary>The fraction of the way along a line at screen distance <paramref name="u"/> from its start, from its screen length and its ends' depths (<see cref="SetChevrons"/>).</summary>
        private static float AtScreenDistance(float u, float total, float w0, float w1) => u * w0 / (total * w1 - u * (w1 - w0));

        /// <summary>The part of the screen segment <paramref name="a"/>–<paramref name="b"/> inside <paramref name="rect"/>, as fractions of the way along it (Liang–Barsky); false if none.</summary>
        private static bool ClipToRect(Vector2 a, Vector2 b, Rect rect, out float from, out float to)
        {
            from = 0f;
            to = 1f;
            Vector2 d = b - a;
            return Clip(-d.x, a.x - rect.xMin, ref from, ref to) && Clip(d.x, rect.xMax - a.x, ref from, ref to)
                && Clip(-d.y, a.y - rect.yMin, ref from, ref to) && Clip(d.y, rect.yMax - a.y, ref from, ref to)
                && from < to;
        }

        /// <summary>One edge of <see cref="ClipToRect"/>: narrows [from, to]; false if the segment is wholly outside it.</summary>
        private static bool Clip(float p, float q, ref float from, ref float to)
        {
            if (p == 0f) return q >= 0f;
            float r = q / p;
            if (p < 0f) from = Mathf.Max(from, r);
            else to = Mathf.Min(to, r);
            return true;
        }

        /// <summary>Hands this frame's chevrons to their mesh (empty with none).</summary>
        private void FlushChevrons()
        {
            if (_chevronMesh == null) return;
            _chevronMesh.Clear();
            if (_chevronVertices.Count == 0) return;
            _chevronMesh.SetVertices(_chevronVertices);
            _chevronMesh.SetUVs(0, _chevronUVs);
            _chevronMesh.SetColors(_chevronColors);
            _chevronMesh.SetTriangles(_chevronTriangles, 0);
            _chevronMesh.RecalculateBounds();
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

        /// <summary>
        /// The width in scaled space that shows as <paramref name="pixels"/> on screen at
        /// <paramref name="scaled"/>: from its depth in front of the camera, not its distance, which
        /// is longer toward the screen's edges and would widen lines there.
        /// </summary>
        private float Width(Vector3 scaled, float pixels)
        {
            float depth = Mathf.Max(-_camera.worldToCameraMatrix.MultiplyPoint(scaled).z, _camera.nearClipPlane);
            return depth * 2f * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, _camera.pixelHeight) * pixels;
        }

        private static Vector3 Scaled(Vector3d world) => ScaledSpace.LocalToScaledSpace(world);

        private void ReturnAll()
        {
            _links?.ReturnAll();
            _cones?.ReturnAll();
            _chevronVertices.Clear();
            _chevronUVs.Clear();
            _chevronColors.Clear();
            _chevronTriangles.Clear();
            _chevronMesh?.Clear();
        }

        private LineRenderer CreateRenderer(string name)
        {
            LineRenderer line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = _solid;
            line.textureMode = LineTextureMode.Stretch;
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

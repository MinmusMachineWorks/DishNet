using System;
using System.Collections.Generic;
using DishNet.Modules;
using DishNet.Network;
using KSP.Localization;
using KSP.UI.Screens;
using TMPro;
using ToolbarControl_NS;
using UnityEngine;
using UnityEngine.UI;
using static DishNet.UI.Widgets;

namespace DishNet.UI
{
    /// <summary>
    /// The target picker (docs/DESIGN.md §4, "Picking a target"), opened by a dish's "Target:"
    /// button in flight and in the editor, or for the whole vessel by DishNet's toolbar button
    /// (stock's or Blizzy's, through ToolbarControl), which opens it on the dish last set there or
    /// the vessel's first and stays lit while the window is open. At the top, every dish on the vessel, the one being set
    /// lit; below, a scrolling list: the picks used most (no target, the active vessel, Mission
    /// Control, the home body), then the bodies as a tree, each with its ground stations (the home
    /// body's), its networks, the vessels in its SOI and its moons under it, branches opening and
    /// closing. A network sits under the deepest body whose SOI holds all its members
    /// (<see cref="PlaceNetworks"/>); when they're all in that one SOI, they're listed under the
    /// network, which opens and closes like a body. The ground stations are the ones in the game
    /// (<see cref="Stations"/>).
    /// The dish's target is lit. Each row has stock's map icon for what it is (<see cref="Icons"/>:
    /// a vessel's type, a body in its orbit's color, a ground station, a network), and a vessel in a
    /// network has the network's name after its own, in <see cref="Widgets.Tag"/>'s blue, the color
    /// of the network's own row. Built
    /// with <see cref="Widgets"/>.
    /// <para>A pick calls <see cref="ModuleRTAntenna.SetTarget"/> from <see cref="Pick"/>, which
    /// LightLag's rules in <c>GameData/DishNet/LightLag.cfg</c> name, so LightLag delays it and
    /// saves it with its queue. Like any command it needs control.</para>
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class TargetPicker : MonoBehaviour
    {
        private const float Width = 400f, ListHeight = 380f, Indent = 14f, IconSize = 16f;

        public static TargetPicker Instance { get; private set; }

        /// <summary>Where the window sits (top-left corner, from the canvas's top-left), kept for the game session.</summary>
        private static Vector2 _position = new Vector2(300f, -90f);
        /// <summary>The bodies whose branch is open, by name, kept for the game session.</summary>
        private static readonly HashSet<string> Expanded = new HashSet<string>();

        private GameObject _root;
        private RectTransform _rect, _dishList, _list;
        private TextMeshProUGUI _title;

        private ModuleRTAntenna _dish;
        private readonly List<ModuleRTAntenna> _dishes = new List<ModuleRTAntenna>();
        /// <summary>The dish rows: the dish, the row's glass and label, and the amber state at its right when the dish isn't working (<see cref="DishState"/>).</summary>
        private readonly List<(ModuleRTAntenna dish, Image background, TextMeshProUGUI label, TextMeshProUGUI state)> _dishRows = new List<(ModuleRTAntenna, Image, TextMeshProUGUI, TextMeshProUGUI)>();
        /// <summary>
        /// The target rows: the target, the row's glass and label, its icon when the icon follows
        /// the label's color (a body's keeps its own), and whether it's a network's, whose label is
        /// in <see cref="Widgets.Tag"/>'s blue, as the network's name is beside its members.
        /// </summary>
        private readonly List<(Guid id, Image background, TextMeshProUGUI label, Image icon, bool network)> _rows = new List<(Guid, Image, TextMeshProUGUI, Image, bool)>();
        private readonly Dictionary<CelestialBody, List<VesselEntry>> _vessels = new Dictionary<CelestialBody, List<VesselEntry>>();
        /// <summary>The networks under each body, by name, and the body each network is under.</summary>
        private readonly Dictionary<CelestialBody, List<Guid>> _networksAt = new Dictionary<CelestialBody, List<Guid>>();
        private readonly Dictionary<Guid, CelestialBody> _networkBody = new Dictionary<Guid, CelestialBody>();
        /// <summary>The networks whose members are all in one SOI: each lists its members under its own row (<see cref="NetworkGroup"/>).</summary>
        private readonly HashSet<Guid> _grouped = new HashSet<Guid>();

        /// <summary>A vessel the dish can target, as its row shows it.</summary>
        private struct VesselEntry
        {
            public string Name;
            public Guid Id;
            public VesselType Type;
            public Guid Network;
        }
        private float _nextRefresh;

        /// <summary>ToolbarControl's id for DishNet, registered at the main menu (<see cref="ToolbarRegistration"/>).</summary>
        public const string ToolbarId = "DishNet";
        private ToolbarControl _toolbar;
        /// <summary>The toolbar button was clicked on a vessel with no dish: it goes back off next frame, out of its own click.</summary>
        private bool _untoggle;
        private readonly ClickBlock _block = new ClickBlock("DishNetTargetPicker");
        /// <summary>The dish last set, so the toolbar button opens on it while it's on the vessel.</summary>
        private ModuleRTAntenna _lastDish;

        private bool Visible => _root != null && _root.activeSelf;

        public void Start()
        {
            if (!HighLogic.LoadedSceneIsFlight && !HighLogic.LoadedSceneIsEditor)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            _toolbar = gameObject.AddComponent<ToolbarControl>();
            _toolbar.AddToAllToolbars(OpenForVessel, HideWindow,
                ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW | ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH,
                ToolbarId, "DishNetTargetPicker", "DishNet/Textures/picker-38", "DishNet/Textures/picker-24", Localizer.Format("#DishNet_Picker_Toolbar"));
        }

        public void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _block.Release();
            if (_root != null) Destroy(_root);
            if (_toolbar != null)
            {
                _toolbar.OnDestroy();
                Destroy(_toolbar);
            }
        }

        /// <summary>The toolbar button: the picker on the dish last set on this vessel, else its first; with no dish, a message.</summary>
        private void OpenForVessel()
        {
            List<ModuleRTAntenna> dishes = DishesIn(ShipParts());
            if (dishes.Count == 0)
            {
                ScreenMessages.PostScreenMessage(Localizer.Format("#DishNet_Picker_NoDishes"), 4f);
                _untoggle = true;
                return;
            }
            Show(_lastDish != null && dishes.Contains(_lastDish) ? _lastDish : dishes[0]);
        }

        /// <summary>Opens the picker on <paramref name="dish"/>, or closes it if it's already open on that dish.</summary>
        public static void Open(ModuleRTAntenna dish)
        {
            if (Instance == null || dish == null) return;
            if (Instance.Visible && Instance._dish == dish)
            {
                Instance.Close();
                return;
            }
            Instance.Show(dish);
        }

        private void Show(ModuleRTAntenna dish)
        {
            if (_root == null && !Build()) return;
            _dish = dish;
            _dishes.Clear();
            _dishes.AddRange(DishesOn(dish));
            Gather();
            ExpandTo(OwnBody(dish));
            ExpandTarget(dish.Target);
            _root.SetActive(true);
            _rect.SetAsLastSibling();
            Rebuild();
            _toolbar?.SetTrue(false);
        }

        /// <summary>Closes the window and puts the toolbar button out.</summary>
        public void Close()
        {
            HideWindow();
            _toolbar?.SetFalse(false);
        }

        private void HideWindow()
        {
            if (_root != null) _root.SetActive(false);
            _dish = null;
        }

        public void Update()
        {
            if (_untoggle)
            {
                _untoggle = false;
                _toolbar?.SetFalse(false);
            }
            _block.Update(_rect);
            if (!Visible) return;
            if (_dish == null || _dish.part == null || !StillThere(_dish))
            {
                // Another vessel (or in the editor, the dish removed): the picker stays open on its dishes, if it has any.
                List<ModuleRTAntenna> dishes = DishesIn(ShipParts());
                if (dishes.Count > 0) Show(dishes[0]);
                else Close();
                return;
            }
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.5f;
            RefreshMarks();
        }

        /// <summary>
        /// Sets the dish's target. LightLag's rules name this method, so the
        /// <see cref="ModuleRTAntenna.SetTarget"/> call in it is the player's command, delayed and
        /// saved like a part-menu button.
        /// </summary>
        private void Pick(DishTarget target)
        {
            if (_dish == null) return;
            if (HighLogic.LoadedSceneIsFlight && _dish.vessel != null && !_dish.vessel.IsControllable)
            {
                ScreenMessages.PostScreenMessage(Localizer.Format("#DishNet_Picker_NoControl"), 4f);
                return;
            }
            _dish.SetTarget(target.ToString());
            RefreshMarks();
        }

        // ---- the window ----

        private bool Build()
        {
            GameObject glass = Window("DishNetTargetPicker", Width, _position, out _root);
            if (glass == null) return false;
            _rect = (RectTransform)_root.transform;
            _title = Header(glass.transform, _rect, Close, moved => _position = moved);

            Text("DishesLabel", glass.transform, Localizer.Format("#DishNet_Picker_Dishes"), 11f, Dim, FontStyles.UpperCase);
            GameObject dishes = Group("Dishes", glass.transform);
            Vertical(dishes, 2f, new RectOffset(0, 0, 0, 0));
            _dishList = (RectTransform)dishes.transform;
            Rule(glass.transform);

            _list = ScrollList(glass.transform, ListHeight);
            _root.SetActive(false);
            return true;
        }

        private void Rebuild()
        {
            _lastDish = _dish;
            _title.text = Localizer.Format("#DishNet_Picker_Title", VesselName(_dish));
            ClearChildren(_dishList);
            ClearChildren(_list);
            _dishRows.Clear();
            _rows.Clear();
            _aims.Clear();

            foreach (ModuleRTAntenna dish in _dishes)
            {
                ModuleRTAntenna one = dish;
                Button button = Row(_dishList, "", 0, false, false, null, null, out Image background, out TextMeshProUGUI label, out _);
                button.onClick.AddListener(() =>
                {
                    _dish = one;
                    ExpandTarget(one.Target);
                    Rebuild();
                });
                TextMeshProUGUI state = Text("State", button.transform, "", 11f, Amber, FontStyles.UpperCase);
                _dishRows.Add((one, background, label, state));
            }

            Gather();
            Guid own = _dish.vessel != null ? _dish.vessel.id : Guid.Empty;

            Section("#DishNet_Picker_Pinned");
            TargetRow(DishTarget.None, 0, null);
            TargetRow(DishTarget.ActiveVessel, 0, ActiveVesselIcon());
            if (Stations.MissionControl != null) TargetRow(DishTarget.OfStation(Stations.MissionControl), 0, Icons.Station(true));
            CelestialBody home = FlightGlobals.GetHomeBody();
            if (home != null) TargetRow(DishTarget.OfBody(home), 0, Icons.Body, Icons.BodyColor(home));

            Section("#DishNet_Picker_Bodies");
            if (FlightGlobals.Bodies != null && FlightGlobals.Bodies.Count > 0) BodyRows(FlightGlobals.Bodies[0], 0, own);

            RefreshMarks();
        }

        /// <summary>
        /// A body's row, and if its branch is open, its ground stations (the home body's), its
        /// networks, the vessels in its SOI and its moons. Clicking the row only opens or closes the
        /// branch; the row's Aim button picks the body, so opening a branch can't retarget the dish.
        /// A network whose members are all in this SOI lists them under its own row, and they're not
        /// listed again among the body's vessels.
        /// </summary>
        private void BodyRows(CelestialBody body, int depth, Guid own)
        {
            bool home = body == FlightGlobals.GetHomeBody();
            _vessels.TryGetValue(body, out List<VesselEntry> vessels);
            _networksAt.TryGetValue(body, out List<Guid> networks);
            bool hasChildren = body.orbitingBodies.Count > 0 || (vessels != null && vessels.Count > 0) || (networks != null && networks.Count > 0)
                || (home && Stations.Names.Count > 0);
            bool open = Expanded.Contains(body.name);
            DishTarget target = DishTarget.OfBody(body);
            Button button = Row(_list, target.DisplayName, depth, hasChildren, open, Icons.Body, null, out Image background, out TextMeshProUGUI label, out Image icon);
            if (icon != null) icon.color = Icons.BodyColor(body);
            if (hasChildren)
                button.onClick.AddListener(() =>
                {
                    if (!Expanded.Remove(body.name)) Expanded.Add(body.name);
                    Rebuild();
                });
            Aim(button, target);
            _rows.Add((target.Id, background, label, null, false));
            if (!open) return;

            if (home)
                foreach (string station in Stations.Names) TargetRow(DishTarget.OfStation(station), depth + 1, Icons.Station(station == Stations.MissionControl));
            if (networks != null)
                foreach (Guid network in networks)
                    if (_grouped.Contains(network)) NetworkGroup(network, vessels, depth + 1, own);
                    else TargetRow(DishTarget.OfNetwork(network), depth + 1, Icons.Network);
            if (vessels != null)
                foreach (VesselEntry vessel in vessels)
                    if (vessel.Id != own && !_grouped.Contains(vessel.Network))
                        TargetRow(DishTarget.OfVessel(vessel.Id), depth + 1, Icons.Vessel(vessel.Type), name: vessel.Name,
                            tag: vessel.Network != Guid.Empty ? DishNetworks.NameOf(vessel.Network) : null);
            foreach (CelestialBody moon in body.orbitingBodies) BodyRows(moon, depth + 1, own);
        }

        /// <summary>
        /// A network whose members are all in one SOI: its row, which opens and closes like a body's
        /// (with an Aim button to pick it), and when open its members by name, without the network
        /// tag. With no member to list (the dish's own vessel isn't), a plain row that picks it.
        /// </summary>
        private void NetworkGroup(Guid network, List<VesselEntry> vessels, int depth, Guid own)
        {
            var members = new List<VesselEntry>();
            if (vessels != null)
                foreach (VesselEntry vessel in vessels)
                    if (vessel.Network == network && vessel.Id != own) members.Add(vessel);
            DishTarget target = DishTarget.OfNetwork(network);
            if (members.Count == 0)
            {
                TargetRow(target, depth, Icons.Network);
                return;
            }
            string key = GroupKey(network);
            bool open = Expanded.Contains(key);
            Button button = Row(_list, target.DisplayName, depth, true, open, Icons.Network, null, out Image background, out TextMeshProUGUI label, out Image icon);
            button.onClick.AddListener(() =>
            {
                if (!Expanded.Remove(key)) Expanded.Add(key);
                Rebuild();
            });
            Aim(button, target);
            _rows.Add((target.Id, background, label, icon, true));
            if (!open) return;
            foreach (VesselEntry member in members)
                TargetRow(DishTarget.OfVessel(member.Id), depth + 1, Icons.Vessel(member.Type), name: member.Name);
        }

        /// <summary>A network group's key in <see cref="Expanded"/>, beside the bodies' names.</summary>
        private static string GroupKey(Guid network) => "network:" + network;

        /// <summary>The Aim buttons shown, by the target each picks, so <see cref="RefreshMarks"/> can name them.</summary>
        private readonly List<(Guid id, TextMeshProUGUI label)> _aims = new List<(Guid, TextMeshProUGUI)>();

        /// <summary>
        /// The Aim button at a row's right, which picks <paramref name="target"/>; the row itself
        /// opens and closes. On the dish's current target it reads Unset and clears the target
        /// (<see cref="RefreshMarks"/>).
        /// </summary>
        private void Aim(Button row, DishTarget target)
        {
            Button aim = ActionButton(row.transform, Localizer.Format("#DishNet_Picker_Aim"));
            Size(aim.gameObject, 50f, 16f);
            aim.onClick.AddListener(() => Pick(_dish != null && _dish.Target.Id == target.Id ? DishTarget.None : target));
            _aims.Add((target.Id, aim.GetComponentInChildren<TextMeshProUGUI>()));
        }

        /// <summary>A target's row; its icon follows the label's color unless <paramref name="iconColor"/> is given. A network's row is blue (<see cref="RefreshMarks"/>).</summary>
        private void TargetRow(DishTarget target, int depth, Sprite sprite, Color? iconColor = null, string name = null, string tag = null)
        {
            Button button = Row(_list, name ?? target.DisplayName, depth, false, false, sprite, tag, out Image background, out TextMeshProUGUI label, out Image icon);
            if (icon != null && iconColor.HasValue) icon.color = iconColor.Value;
            button.onClick.AddListener(() => Pick(target));
            _rows.Add((target.Id, background, label, iconColor.HasValue ? null : icon, target.Kind == TargetKind.Network));
        }

        /// <summary>The active vessel's type icon; in the editor, a probe's.</summary>
        private static Sprite ActiveVesselIcon() =>
            Icons.Vessel(HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.vesselType : VesselType.Probe);

        private void Section(string label)
        {
            TextMeshProUGUI text = Text("Section", _list, Localizer.Format(label), 11f, Dim, FontStyles.UpperCase);
            Size(text.gameObject, -1f, 18f);
        }

        /// <summary>
        /// A list row: dark glass, brighter under the pointer, its label indented by
        /// <paramref name="depth"/>, the whole row one button. With <paramref name="expandable"/>, a
        /// + or - in front shows whether the branch is open.
        /// With a <paramref name="sprite"/>, the icon before the label (<paramref name="icon"/>, null
        /// without one; a gap keeps the labels lined up); with a <paramref name="tag"/>, that text at
        /// the row's right in <see cref="Widgets.Tag"/>'s color, kept whole while the label shortens.
        /// </summary>
        private static Button Row(Transform parent, string text, int depth, bool expandable, bool open, Sprite sprite, string tag,
            out Image background, out TextMeshProUGUI label, out Image icon)
        {
            GameObject row = Panel("Row", parent, Choice);
            Horizontal(row, 4f, new RectOffset(6 + Mathf.RoundToInt(depth * Indent), 6, 1, 1)).childAlignment = TextAnchor.MiddleLeft;
            Size(row, -1f, 20f);
            Button button = GlassButton(row);
            background = row.GetComponent<Image>();

            if (expandable)
            {
                GameObject expander = Group("Expand", row.transform);
                Size(expander, 14f, 18f);
                Horizontal(expander, 0f, new RectOffset(0, 0, 0, 0)).childAlignment = TextAnchor.MiddleCenter;
                Text("Sign", expander.transform, open ? "-" : "+", 13f, Green).alignment = TextAlignmentOptions.Center;
            }
            else Size(Group("Space", row.transform), 14f, 18f);

            icon = null;
            GameObject iconGo = Group("Icon", row.transform);
            Size(iconGo, IconSize, IconSize);
            if (sprite != null)
            {
                icon = iconGo.AddComponent<Image>();
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.color = Dim;
            }

            label = Text("Label", row.transform, text, 12f, Dim);
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            if (!string.IsNullOrEmpty(tag))
            {
                TextMeshProUGUI tagText = Text("Tag", row.transform, tag, 11f, Tag);
                Size(tagText.gameObject, Mathf.Ceil(tagText.GetPreferredValues(tag).x) + 1f, -1f);
            }
            return button;
        }

        /// <summary>Lights the selected dish and the dish's target, and names each dish's target; cheap, so it runs twice a second while open.</summary>
        private void RefreshMarks()
        {
            if (_dish == null) return;
            foreach (var (dish, background, label, state) in _dishRows)
            {
                bool chosen = dish == _dish;
                label.text = Localizer.Format("#DishNet_Picker_Dish", dish.part.partInfo.title, dish.Target.DisplayName);
                background.color = chosen ? Chosen : Choice;
                label.color = chosen ? Green : Dim;
                string problem = DishState(dish);
                string text = problem != null ? Localizer.Format(problem) : "";
                if (state.text != text)
                {
                    state.text = text;
                    // Kept whole while the label shortens, as a vessel's network tag is.
                    Size(state.gameObject, text.Length > 0 ? Mathf.Ceil(state.GetPreferredValues(text).x) + 1f : 0f, -1f);
                }
            }
            Guid current = _dish.Target.Id;
            foreach (var (id, label) in _aims)
                label.text = Localizer.Format(id == current ? "#DishNet_Picker_Unset" : "#DishNet_Picker_Aim");
            foreach (var (id, background, label, icon, network) in _rows)
            {
                bool chosen = id == current;
                background.color = chosen ? Chosen : Choice;
                label.color = network ? (chosen ? TagLit : Tag) : chosen ? Green : Dim;
                if (icon != null) icon.color = label.color;
            }
        }

        // ---- what's listed ----

        private void Gather()
        {
            GatherVessels();
            PlaceNetworks();
        }

        /// <summary>
        /// Puts each network under the deepest body whose SOI holds every member: the members' SOI
        /// bodies' lowest common parent in the body tree. Members all at Kerbin, or one at the Mun,
        /// put it under Kerbin; one at Kerbin and one at Duna, under the Sun. The dish's own vessel
        /// counts as a member. A network with no members has no such body, so it goes under the
        /// root (the Sun).
        /// </summary>
        private void PlaceNetworks()
        {
            foreach (List<Guid> list in _networksAt.Values) list.Clear();
            _networkBody.Clear();
            _grouped.Clear();
            var common = new Dictionary<Guid, CelestialBody>();
            var spread = new HashSet<Guid>();
            foreach (KeyValuePair<CelestialBody, List<VesselEntry>> body in _vessels)
                foreach (VesselEntry vessel in body.Value)
                    if (vessel.Network != Guid.Empty)
                    {
                        if (common.TryGetValue(vessel.Network, out CelestialBody sofar))
                        {
                            if (sofar != body.Key) spread.Add(vessel.Network);
                            common[vessel.Network] = CommonParent(sofar, body.Key);
                        }
                        else common[vessel.Network] = body.Key;
                    }
            foreach (Guid network in common.Keys)
                if (!spread.Contains(network)) _grouped.Add(network);

            CelestialBody root = FlightGlobals.Bodies != null && FlightGlobals.Bodies.Count > 0 ? FlightGlobals.Bodies[0] : null;
            if (root == null) return;
            foreach (KeyValuePair<Guid, string> network in DishNetworks.All())
            {
                CelestialBody body = common.TryGetValue(network.Key, out CelestialBody found) && found != null ? found : root;
                _networkBody[network.Key] = body;
                if (!_networksAt.TryGetValue(body, out List<Guid> list)) _networksAt[body] = list = new List<Guid>();
                list.Add(network.Key);
            }
        }

        /// <summary>The deepest body that is <paramref name="a"/> or one of its parents and also <paramref name="b"/> or one of its parents.</summary>
        private static CelestialBody CommonParent(CelestialBody a, CelestialBody b)
        {
            var chain = new HashSet<CelestialBody>();
            for (CelestialBody x = a; x != null; x = Parent(x)) chain.Add(x);
            for (CelestialBody y = b; y != null; y = Parent(y))
                if (chain.Contains(y)) return y;
            return null;
        }

        private static CelestialBody Parent(CelestialBody body) => body.referenceBody == body ? null : body.referenceBody;

        /// <summary>
        /// The vessels a dish can target, by the body whose SOI they're in, sorted by name: in flight
        /// the game's vessels (a vessel's network from its DishNet node, as the last rebuild read
        /// it), in the editor the saved ones (from their saved parts).
        /// </summary>
        private void GatherVessels()
        {
            foreach (List<VesselEntry> list in _vessels.Values) list.Clear();
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.Vessels != null)
            {
                foreach (global::Vessel v in FlightGlobals.Vessels)
                {
                    if (v == null || v.mainBody == null || !DishTarget.Targetable(v.vesselType)) continue;
                    Guid network = v.connection?.Comm is DishNode node ? node.NetworkId : ModuleDishNetNetwork.NetworkOf(v.protoVessel);
                    Add(v.mainBody, new VesselEntry { Name = v.GetDisplayName(), Id = v.id, Type = v.vesselType, Network = network });
                }
            }
            else if (HighLogic.CurrentGame?.flightState != null && FlightGlobals.Bodies != null)
            {
                foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels)
                {
                    int index = pv.orbitSnapShot != null ? pv.orbitSnapShot.ReferenceBodyIndex : -1;
                    if (index >= 0 && index < FlightGlobals.Bodies.Count && DishTarget.Targetable(pv.vesselType))
                        Add(FlightGlobals.Bodies[index], new VesselEntry
                        {
                            Name = Localizer.Format(pv.vesselName), Id = pv.vesselID, Type = pv.vesselType, Network = ModuleDishNetNetwork.NetworkOf(pv),
                        });
                }
            }
            foreach (List<VesselEntry> list in _vessels.Values)
                list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        }

        private void Add(CelestialBody body, VesselEntry vessel)
        {
            if (!_vessels.TryGetValue(body, out List<VesselEntry> list)) _vessels[body] = list = new List<VesselEntry>();
            list.Add(vessel);
        }

        /// <summary>
        /// Why a dish isn't working, as a string key, or null when it is: broken; off (not
        /// activated, or in flight not fully extended yet); or in flight, out of power. A target set
        /// on such a dish takes effect once it works.
        /// </summary>
        private static string DishState(ModuleRTAntenna dish)
        {
            if (dish.IsRTBroken) return "#DishNet_Picker_Broken";
            bool flight = HighLogic.LoadedSceneIsFlight;
            if (!dish.IsRTActive || (flight && !dish.Extended)) return "#DishNet_Picker_Off";
            if (flight && !dish.IsRTPowered) return "#DishNet_Picker_NoPower";
            return null;
        }

        /// <summary>Every dish on <paramref name="dish"/>'s vessel (in the editor, the ship being built), in part order.</summary>
        private static List<ModuleRTAntenna> DishesOn(ModuleRTAntenna dish)
        {
            List<ModuleRTAntenna> found = DishesIn(dish.vessel != null ? dish.vessel.parts : EditorLogic.fetch?.ship?.parts);
            if (!found.Contains(dish)) found.Insert(0, dish);
            return found;
        }

        private static List<ModuleRTAntenna> DishesIn(List<Part> parts)
        {
            var found = new List<ModuleRTAntenna>();
            if (parts != null)
                foreach (Part part in parts)
                    foreach (PartModule module in part.Modules)
                        if (module is ModuleRTAntenna antenna && antenna.IsDish) found.Add(antenna);
            return found;
        }

        /// <summary>The active vessel's parts in flight; the ship being built in the editor.</summary>
        private static List<Part> ShipParts() =>
            HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel?.parts : EditorLogic.fetch?.ship?.parts;

        private static bool StillThere(ModuleRTAntenna dish)
        {
            if (HighLogic.LoadedSceneIsFlight) return dish.vessel != null && dish.vessel == FlightGlobals.ActiveVessel;
            List<Part> parts = EditorLogic.fetch?.ship?.parts;
            return parts != null && parts.Contains(dish.part);
        }

        private static string VesselName(ModuleRTAntenna dish) =>
            dish.vessel != null ? dish.vessel.GetDisplayName() : EditorLogic.fetch?.ship?.shipName ?? "";

        /// <summary>The body the dish's vessel is at; in the editor, the home body.</summary>
        private static CelestialBody OwnBody(ModuleRTAntenna dish) =>
            dish.vessel != null && dish.vessel.mainBody != null ? dish.vessel.mainBody : FlightGlobals.GetHomeBody();

        /// <summary>The body a target sits under in the tree: itself, the home body for a station, a vessel's SOI body, a network's members' common body.</summary>
        private CelestialBody BodyOf(DishTarget target)
        {
            switch (target.Kind)
            {
                case TargetKind.Body: return target.Body;
                case TargetKind.Station: return FlightGlobals.GetHomeBody();
                case TargetKind.Vessel: return FlightGlobals.FindVessel(target.Id)?.mainBody;
                case TargetKind.Network: return _networkBody.TryGetValue(target.Id, out CelestialBody body) ? body : null;
                default: return null;
            }
        }

        /// <summary>Opens the branches down to <paramref name="target"/>, and for a vessel in a network group, the group.</summary>
        private void ExpandTarget(DishTarget target)
        {
            ExpandTo(BodyOf(target));
            if (target.Kind != TargetKind.Vessel) return;
            foreach (List<VesselEntry> list in _vessels.Values)
                foreach (VesselEntry vessel in list)
                    if (vessel.Id == target.Id && _grouped.Contains(vessel.Network)) Expanded.Add(GroupKey(vessel.Network));
        }

        /// <summary>Opens the branches down to <paramref name="body"/>.</summary>
        private static void ExpandTo(CelestialBody body)
        {
            for (CelestialBody b = body; b != null; b = Parent(b))
                Expanded.Add(b.name);
        }

        private static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }
}

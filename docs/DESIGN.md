# DishNet: design

A comms network for KSP 1.12.5 with RemoteTech's simple rules: omnis with a fixed range, and dishes with a range and a cone that you point. It replaces RealAntennas in the set. LightLag stays on top of it and keeps adding the delay and the queue; it gains two hooks in `LightLagAPI` so DishNet can supply the command path and the link rule for its estimate (§8).

The name is DishNet (decided 2026-11-27; free on CKAN and in the Minmus Machine Works org).

Background, in the folder above this repo: `../COMMS_COMPARISON.md` (what each mod has), `../COMMNET_RT_FEASIBILITY.md` §7 (the dish model), and the checkouts `../RemoteTech/` (`develop`) and `../src/RealAntennas` (master `4628e68`).

**Status (2026-11-29):** D0, D1, D3 and D4 are done and played in game; D2 is done but for the Surface Uplink Array, which is left to the end. D6's code and pack load in game, with most of the pack still to play. D5 isn't started (§11).

## 1. Goals

- **Readable links.** A link exists when both ends are in range, and each dish involved is pointed the right way. No decibels, bands, noise or data rates. You can plan a relay network with a calculator.
- **RemoteTech's numbers.** Its part configs (ranges, cone angles, power draw) work as they are, so nothing needs rebalancing.
- **Built on CommNet, like RealAntennas.** It fills `vessel.connection` with stock's control path, so LightLag, LightLagMechJeb, stock's "Require Signal for Control", the signal bar, KerbNet and science transmission all keep working.
- **No KSPBurst.** The link rule is cheap enough to run in plain C#.
- **LightLag's next-contact estimate works on it.** The link rule is distance plus cones, which the estimate can model (§8).

**Not goals:**
- a flight computer or autopilot (LightLag and MechJeb cover it);
- data rates or signal-strength gameplay beyond stock's science curve;
- support for anyone else's install. It's for personal use, so code and configs from RemoteTech and RealAntennas are reused freely.

## 2. Features

**Default** is what the first build does. **Setting** means a difficulty setting switches it. The decisions behind the rows are in §12.

| Feature | From | Default | Notes |
|---|---|---|---|
| Omni antennas with a fixed range | RT | On | `Mode1OmniRange` when active |
| Dishes with a range and a cone | RT | On | `Mode1DishRange`, `DishAngle` (full cone, degrees) |
| Dish targets: a body, a vessel, the active vessel, a ground station | RT | On | §4 |
| Range model | RT | Standard (the shorter range), **decided** | Setting: Standard or Root (min(a, b) + √(a·b)) |
| Range multiplier and clamp factors | RT | 1, omni clamp 100, dish clamp 1000 | Settings |
| Bonus for several omnis | RT | Off | Setting (`MultipleAntennaMultiplier`) |
| Line of sight | stock | On | Stock's body occlusion |
| Plasma blackout | stock | On | Stock's setting, applied in the link rule (§3) |
| Ground stations | stock + RT | §7 | The scene's stations; Mission Control alone gets the deep-space range at Tracking Station level 3 |
| Command stations | stock + RT | On | Stock's probe control points with enough pilots, RT command stations (`IsRTCommandStation`, §6) and the Surface Uplink Array (§7) |
| Antenna on/off and power | RT | One click, as in RT | Extending a stock deployable antenna is what turns it on (stock's Extend and Retract are the switch, §6); other antennas have DishNet's Activate. Fixed omnis (Communotron 16-S) start on; probe cores' omni is always on. **Decided:** an active antenna draws its `EnergyCost` EC/s all the time, as in RT; with no EC it drops to its off range (`Mode0…Range`, usually 0) |
| Antennas broken by flying them out in air | Stock | On, **decided** | Stock's wind breakage, not RT's `MaxQ` rip-off: a stock antenna keeps its `ModuleDeployableAntenna`, whose Extend and Retract switch the antenna (§6). Extended too fast in atmosphere, it breaks as stock's does; the antenna then counts as broken and off until an engineer repairs it on EVA (it comes back retracted). Shielded (fairing, cargo bay), it doesn't extend and doesn't work. RT's own parts have no stock module, so they don't break. Stock's "part failures" settings apply |
| Targeting window | RA | On | Cut down to RT's target types (§4) |
| Map view: cones and dish-to-target lines | RA | On | RA's map UI, simplified |
| Science transmission | stock | On | Stock `ModuleDataTransmitter` kept on parts for packets; signal strength from range (§3) |

## 3. Link rule

For each pair of nodes A and B at distance d (`DishNetwork.TryConnect`, overriding stock's):

1. **Plasma:** `m = A.GetSignalStrengthMultiplier(B) × B.GetSignalStrengthMultiplier(A)`, as stock does. If m is 0, there's no link.
2. **Antennas each end could use:**
   - every active omni;
   - every active dish that **sees** the other end: it targets that vessel or station directly, or targets the active vessel and the other end is the active vessel, or the other end is inside its cone (the angle between the dish's pointing direction and the other end is at most `DishAngle` / 2).
3. **Range for a pair of antennas a and b:** `min(model(a, b), a × clampA, b × clampB) × RangeMultiplier`. The model is `min(a, b)` (Standard) or `min(a, b) + √(a·b)` (Root, RT's `AdditiveRangeModel`). The clamp is 100 for an omni and 1000 for a dish.
4. **There's a link** when some antenna at A and some antenna at B reach each other at distance d, and the line between them clears every body (stock occlusion).
5. **Relaying** (decided 2026-11-27: every antenna relays, as in RT):
   - Any vessel with at least one working antenna is a hop that anyone's path can pass through, using all its antennas. Ground stations relay too.
   - Stock's `antennaType` (DIRECT or RELAY) is ignored for links. DishNet sets every node's relay flag, so stock's control-path search (`FindHome`, `FindClosestControlSource`) runs as stock's, with one override: equally strong paths are broken by distance (§7, Ties).
   - Relaying is automatic: no toggle.

This is RT's `AbstractRangeModel.TryFindConnectionCandidates`, moved onto CommNet nodes.

**Which antennas carry a link** (built 2026-11-28, step 1 of the plan with the retarget warning in §4): when the check makes a link, it records which of the four pairings in step 3 gave the range, so each end's antenna is known: its omni (a ground station's antenna counts as one), or the dish's key (`DishNetwork.LinkAntennas`, `TryGetAntennas`, `Carries`). The dish at each end is the longest one that sees the other, the one step 2 picks. On a tie the omni wins, so a dish counts as carrying a link only when the link needs it. The record is a table refilled on each rebuild, one entry per link made, from numbers the check already has. It's used by the map's cones and the picker's retarget warning (§4); a part-menu line naming what a dish carries could read it too.
- **What it doesn't say:** whether the link would survive without that dish. When two of a vessel's dishes see the same node, only the longer is recorded, and retargeting it leaves the other to carry the link. The retarget warning checks that itself (§4).

**Signal strength.** RT has none: a link is up or down. DishNet keeps stock's formula and only swaps in RT's range:
- **Link:** `strength = f(d / R) × m` for the best antenna pair (decided 2026-11-27):
  - `f(x) = 1` up to x = 0.25;
  - beyond that, `f(x) = 1 − u³` with `u = (x − 0.25) / 0.75`, which reaches 0 at x = 1.
  - It joins the flat part smoothly, stays very high through the middle of the range and drops steeply near the edge: 0.99 at x = 0.4, 0.96 at 0.5, 0.90 at 0.6, 0.78 at 0.7, 0.61 at 0.8, 0.35 at 0.9, 0.19 at 0.95.
  - On the signal bars: green out to about 72% of R, yellow to 85%, orange to 93%, red beyond.
  - The knee (0.25) and the power (3) are values in DishNet's settings config, so they can be tuned without a rebuild.
- **Path:** the product of its links' strengths, as stock does (`CommPath`).
- **What reads it, unchanged from stock:**
  - the signal bars: green above 0.75, yellow above 0.5, orange above 0.25, red below;
  - the transmit bonus: `1 + scienceCurve(path strength)`, from 0 at strength 0 to +40% at 1 (about +6% at 0.4, +18% at 0.6, +30% at 0.75), capped at the experiment's full value.
- **What it doesn't touch:** control, the delay, and transmission speed (packets stay stock's).
- **Why not stock's curve:** stock's link strength is a smoothstep of `1 − x` (the antenna's `rangeCurve`, keys (0, 0) and (1, 1) with flat tangents; `CommRangeModel.GetNormalizedRange`). RT's ranges are hard limits sized for "up or down", and Standard takes the shorter end, so stock's curve on RT's ranges would run low: a Communotron 16 at 1 Mm from KSC would be 0.65 (R = 2.5 Mm) against 0.997 in stock (R = 31.6 Mm at Tracking Station level 1). With this curve it's 0.99. An HG-5 at the Mun's distance (12 Mm, R = 20 Mm) is 0.90 (green, about +39% transmit bonus) instead of 0.35.

Stock's `IRangeModel` is replaced by one that returns these ranges, so stock's UI reads sensible values.

## 4. Dish targets

A target is saved on the antenna module as a string, as in RT (`RTAntennaTarget`, a Guid; `DishTarget`):
- **Encoding:** none is the empty Guid; the active vessel is RT's fixed Guid; a vessel is its `Vessel.id`; a body is RT's Guid made from its name; Mission Control is RT's Mission Control Guid; any other ground station gets a Guid made from its node name by the same rule; a network (DishNet's own, below) is its id from the save. So a RemoteTech save's targets read the same; RT would read a network target as an unknown vessel. An empty string, a dish never targeted, is none (decided 2026-12-04: a new dish starts with no target rather than the home body).

What each kind does:
- **Body:** the cone points at the body's center. Anything inside the cone is seen.
- **Vessel or ground station:** pointed straight at it, so it's seen whatever the cone angle (RT behavior).
- **Active vessel:** follows whichever vessel is active. In the Tracking Station, which has none, it follows the map's focused vessel (§4, "Map view"): the selected vessel while the camera is on it (decided 2026-11-28, one rule for both; RT used the camera's vessel). With the camera on a body there's none, so those dishes have no target: no cone and no links. The target changes as you select vessels, and the links follow at the next network update, within about half a second.
- **Network:** aims at one member of a group of vessels you named (below), and behaves exactly as if targeting that vessel.
- **None:** the dish sees nothing.

**Networks** (built 2026-11-27, played in game 2026-11-28; DishNet's own, RT has none):
- **What for:** dishes that can't aim at a body to cover a constellation. A dish on the ground can't (it's on the body), so a base's HG-48 or a lander's dish aims at "Mun Relays" and stays linked as they pass overhead. Short hops to a narrow cone can't either: from the Mun, an HG-55's 0.12° cone aimed at Kerbin is about 25 km wide there and misses Kerbin's relays, but aimed at "Kerbin Relays" it reaches one. At interplanetary range a body target already covers everything near the body.
- **One member at a time** (decided 2026-11-27, §12 pick 9): on each network update, at the same positions the links are then checked at, the dish keeps the member it aimed at last while it can still link to it, unless it can link to another member at under 75% of that distance (decided 2026-11-28: a dish on the Mun stayed on a relay while another was much closer); otherwise it takes the nearest member it can link to (in range under §3 and in line of sight), and none if there's no such member. The 75% margin keeps two members at about the same distance from swapping back and forth (`DishNetwork.SwitchCloser`). It then behaves exactly as if targeting that vessel: it sees it, and anything inside its cone around it. Its own vessel never counts. **Members with a path home come first** (decided 2026-11-30: a Mun probe aimed at the nearer of two Kerbin relays, which had no path to KSC, and had no signal while the other relay had one): a dish never moves from a member that had a path home at the last network update to one that didn't, and moves from one that didn't to the nearest one that did that it can link to, whatever the distances; the rules above apply among members alike, and with none reaching home it aims as before (`DishNetwork.ReachesHome`, the member vessel's `connection.IsConnected`). The member it's on is runtime state, not saved; after a load it picks again. This keeps a dish one aim, as with any target; the alternative, seeing every member in range with no cone, would be an omni with a dish's range inside the group.
- **A network is a list Mission Control keeps:** a name and an id (a Guid), saved by DishNet's scenario. Joining and leaving are ground-side, so they apply at once, with no delay and no signal needed; aiming a dish at a network is an ordinary command, delayed as any other.
- **Membership is on the vessel:** a `ModuleDishNetNetwork` on every part with a `ModuleCommand` (added by `Networks.cfg`) saves the vessel's network id, so it's set in the VAB and carried by the launched craft. A vessel is in at most one network; with several command parts, the button sets them all, a command part attached in the VAB (alone or in a subassembly) takes the craft's network, and the first one counts (after docking, say). The network list is read from vessels on each rebuild, loaded or unloaded.
- **The button:** "Network: none" on command parts, in the VAB and in flight, cycles none, the existing networks by name, and "New network…", which opens stock's text-entry dialog for a name: Create makes the network (or picks an existing one of that name), and No network puts the vessel in none. Each change is logged (`[DishNet] network of …`). Since it's ground-side, the button has RT's `skip_control` category, which LightLag doesn't delay, and stock's `guiActiveUncommand`, so it shows on a vessel with no control. Renaming and deleting a network are in the target picker (§4, "Picking a target", managing networks).
- **In the target cycle:** after the active vessel. The button shows the member in use, refreshed once a second: "Target: Mun Relays (Relay 2)", or "(none in reach)".
- **A deleted network:** a vessel's saved id that's no longer in the list reads as none, so its members leave it without the save being rewritten, and a dish aimed at it reads "No target" and reaches nothing until it's retargeted.
- **Logged** (with `debug = true` in DishNet.cfg): each time a network dish moves to another member or to none, KSP.log gets `network dish on <vessel> (<network>): <old member> -> <new member> at <distance> m`.

**Map view** (D3, built and played 2026-11-28): DishNet draws the map's lines itself (`MapUI.DishNetUI`, a `CommNetUI` subclass), each line its own pooled `LineRenderer` as in RA's `RACommNetUI`, so nothing is rebuilt when a link comes or goes (§13, the flicker). Stock's mode button, modes and colors (red to green by strength) stay.
- **Path** and **first hop** follow the command path (§7, "Commands from"), the path LightLag measures. Under "Home station first" that's stock's control path. For an unloaded vessel the map works the path out again after each network update, since stock's copy goes stale (§13).
- **Vessel links** and **network** are as in stock.
- **The focused vessel** is the active vessel in flight, and in the Tracking Station the selected one while the camera is on it (stock has none there; `DishNetwork.FocusedVessel`, which an "active vessel" dish target follows too, §4). With every vessel, each shown vessel's lines are drawn as the focused vessel's are (map options below). In the Tracking Station that's whenever no vessel is focused (decided 2026-11-28: with nothing selected it showed every link but no cones): selecting a vessel narrows the map to it, and moving the camera to a body (clicking its icon) widens it again. That stands in for deselecting, which stock has no control for: a vessel stays selected until it's deleted, recovered or untracked, or the scene changes.
- **Dishes:** which vessels' dishes are drawn, and which of their lines, is up to the map options below (by default the focused vessel's unlinked target lines, with their cones). A network dish's target is the member it's aimed at; with none it draws nothing (decided 2026-11-28, as RT: a cone shows where a dish points, linked or not, and a dish with no target draws nothing).
  - **The cone:** its two edges in a faint grey (30% opacity, so they don't read as vessel orbits), as long as the dish's range or the distance to the target, whichever is shorter. As in RT, the edges spread across the rotation axis of the body the map is focused on (the focused vessel's body, or the focused body), so a cone lies in that body's equatorial plane and stays put as the camera turns (first drawn facing the camera, which turned with it; changed 2026-11-28). A cone narrower than 1° on a vessel or station target isn't drawn: it would only hide under the link line. **When a cone shows** (decided 2026-11-28): with its dish's target line, or with a drawn link the dish carries, to its target or to anything else in its cone (a dish aimed at Mission Control whose path runs through another station in the cone shows its cone in path mode; asked for that day), from the link check's antenna record (§3, "Which antennas carry a link"), so a cone never shows on its own beside hidden links; and always for a dish aimed at a body, whose cone is the only picture of what it covers. **Cones follow the drawn links** (decided 2026-11-30: with every vessel off, the relay whose dish carried the focused Mun probe's link showed the green line but not its cone): a vessel outside the scope at an end of a drawn link shows the cones of its dishes that carry a drawn link (a body target's too), but none of its target lines, potential targets or other cones. So the links mode picks the cones as it picks the lines: path shows the cones along the path home, vessel links those of everything the vessel links to, network every link's.
  - **Target lines:** chevrons (›) pointing from the dish toward its target, blue when the vessel links to it; a vessel or station it has no link to gets the potential-target colors instead, grey when it's out of range under §3 and amber when it's in range with a body in the way (asked for 2026-11-28; `DishNetwork.InRange`, from the last rebuild's positions and aims). A dish aimed at a body links to whatever is in its cone, not to the body, so its line is blue while the dish carries a link (the antenna record, §3), grey when even the near edge of the body's SOI is past the dish's own range, so nothing there could link (a dish at Kerbin aimed at Eve or Duna; asked for that day), and blue otherwise (decided 2026-11-28, so the direction shows, and two vessels aimed at each other read apart), as long as the cone. By default (Unlinked) only toward a vessel or station the dish targets but has no link to, so you can see where it's pointing (a linked target already has its link line), and toward a body target out of the dish's reach, grey (asked for 2026-11-28); a body target in reach has its cone. The map options can show every target line instead. Each chevron is 12 pixels tall on screen wherever it sits on the line, the next starting where it ends: each is its own camera-facing quad in one mesh rebuilt each frame (`DishNetUI.SetChevrons`), sized at its own depth. They're spaced on screen, partly following perspective: 24 pixels (and as long) times the square root of the line's foreshortening there, which is 1 for a line across the screen and falls toward 0 as it points at the camera, floored at 0.15 (so at least about 9 pixels). A line running away from the camera squeezes its chevrons a little, as perspective would, without packing them into a streak (asked for 2026-11-28, after constant spacing looked flat). The foreshortening at a point is U·w₀·w₁·p / (L·w), with L the line's length and p a pixel's size at depth 1. A point at screen distance u along the line is found exactly from the ends' depths w₀ and w₁ and the line's screen length U: t = u·w₀ / (U·w₁ − u·(w₁ − w₀)). Only the part of a line on screen (with a margin) gets chevrons, counted from where it comes on screen: the dish when it's on screen, else the margin's edge. That point barely moves while the camera holds still, so neither do the chevrons; they slide as the camera moves (fine, decided 2026-11-29). Counted from a dish off screen, they crawled along the line with the camera still, as the vessel moved, since every small change added up over the steps before the visible part, and a line whose dish was far off screen could use up the step limit there and vanish (seen 2026-11-29 in the Tracking Station on a Mun probe's potential targets; anchoring them in space on a power-of-two grid instead stopped that but left uneven gaps). A part behind the camera is cut off. The line ends at its last whole chevron, so one shorter than a chevron on screen isn't drawn. (First drawn as one texture tiled along the whole line, 8 pixels tall with thin strokes, unreadable unless zoomed far in; then as one `LineRenderer` segment per chevron spaced in space, which packed them into a streak on a line running away from the camera and grew them toward the screen's edges, where size from distance rather than depth comes out too big; both seen 2026-11-28.)
  - **Two kinds of chevron line** (decided 2026-11-28): a target line is where a dish points; **potential targets** are where it could point. Both point away from the dish and share colors: blue linked, amber when a body is in the way, grey when out of range. A target line is blue unless its target doesn't link; potential targets are never blue.
  - **A network dish with no member** (asked for 2026-11-28; its potential targets): it has no target, so no cone, as RT draws nothing for a dish with no target. On the focused vessel (every vessel with every vessel on, and while the map options' potential-targets choice is on), a line of chevrons runs from the dish toward each member of its network instead, the way a target line points (decided 2026-11-28; first drawn dotted, then briefly pointing back from the members): amber if the member is in range but a body is in the way, grey if it's out of range (either end's antennas fall short). The reasons come from the aim step, which tries every member when none links (`DishNetwork.CandidatesOf`), so drawing them costs no extra checks.
- Lines keep the same width on screen at any zoom and screen size, worked out in pixels from the camera's field of view and each point's depth in front of the camera (not its distance, which is longer toward the screen's edges): 2 pixels for links, 1.25 for cone edges, 12 for chevron lines (the chevrons' height). Solid lines use a plain hard-edged material (`Sprites/Default`), not stock's telemetry texture, which fades out across its width and looked soft on thin lines (seen 2026-11-28).

**Map options** (decided 2026-11-28; built that day, not run in game yet): what to show is separate choices, not one cycle (`MapUI.MapOptions`, `MapOptionsButton`, `MapOptionsPanel`).
- **Stock's control:** one button at the map's lower left cycles five modes (left click next, right click back): none, first hop, path, vessel links, network. Flight and the Tracking Station each remember their own mode (path and network by default), and the Tracking Station with no vessel selected forces network. Each mode decides everything at once, and DishNet's dish lines ride along: with stock's control alone there's no way to show the path with every cone, or every dish's target, or turn cones off.
- **RT's control:** four buttons at the lower right, saved for the install rather than the save. **Path:** off, the focused vessel's path, or every vessel's path to its command station ("multipath"). **Links by type:** off, omni links, dish links, or both, colored by type (path, omni, dish, and links that can't relay). **Cones:** on or off, for every vessel. **Satellite:** opens the antenna list used to set targets. Every line skips vessels the map's own vessel-type filter hides.
- **DishNet's choices** (built: every vessel, links, cones, target lines, members, the vessel filter; link types and color by type dropped for now, 2026-11-29). First whose lines, then one choice per layer (decided 2026-11-28: every vessel is the one scope switch, rather than each layer having its own "this vessel / all"):
  0. **Every vessel** (flight only): off draws the focused vessel's lines only (default); on draws every shown vessel's as if each were focused, in every layer below. The Tracking Station has no such choice: it draws every vessel unless the camera is on the selected one. It replaces "every path" (RT's multipath, an extra layer on top of the links): with it on, path mode is every vessel's path. Cones along the drawn links show without it ("When a cone shows" above); what it adds is every vessel's other cones, target lines and potential targets.
  1. **Links:** stock's mode, which the globe steps: none, first hop, path, the vessel's links, every link; for each vessel in scope, so first hop, path and vessel links follow every vessel. A link drawn for several vessels is drawn once. None draws no links but leaves the other layers to their own choices. Stock steps through every mode only with a focused vessel in the network and otherwise only turns the network on and off; with every vessel, DishNet allows every mode there too, since they have something to draw. So the Tracking Station's globe always steps through all five, and path with the camera on a body is every vessel's command path.
  2. **Cones:** on (default) or off, from DishNet's cone icon. Shown with their dish's lines, and on any vessel whose dish carries a drawn link ("When a cone shows" above).
  3. **Target lines (chevrons):** off; unlinked targets (default); every target, linked or not, a body's center included.
  4. **Potential targets** (renamed from "network members" 2026-11-28): a network dish with no member draws a line to each member it could aim at (default, on), or off. The picker's hover adds its own (below).
  6. **The map's vessel-type filter** applies to every layer, as in RT (`MapViewFiltering.CheckAgainstFilter`), except the focused vessel's own lines.
  7. **Dropped for now** (2026-11-29, not needed): link types (omni links, dish links, both), which would read the link check's antenna record (§3, "Which antennas carry a link"), and link color by type (RT) beside stock's by strength.
- **Where** (decided 2026-11-28): in the row of communication icons at the top left (stock's `TelemetryUpdate`: signal bars, control state), with the rest of the comms UI. Stock's mode button (the globe) joins that row in map view, and LightLag's delay readout is already in it (`SignalBarWidget`, which joins the row's layout as its last item). DishNet's two icons go right after stock's globe, in the same layout, and show and hide with it. Each is a copy of the globe button with stock's mode code and mode images taken off (decided 2026-11-28: the Tracking Station's globe is a framed button, and bare icons beside it didn't look like buttons; in flight, art drawn edge to edge ran past the bar), so it has the globe's frame, size, hover states and tooltip in both scenes. DishNet's art goes in the globe's icon image inside the frame, drawn white and tinted green like LightLag's stopwatch. In the Tracking Station it's kept to the middle of the frame; in flight it's about the size of stock's icons and drawn a few texels above the tile's middle, since there the globe's icon image runs lower than the comms bar's dark inset (seen in a screenshot 2026-11-28: the art sat about 1.5 pixels low). The copy is made under an inactive parent, so stock's mode button never wakes up on it.
  - **Clicked through, as the globe is** (decided 2026-11-28): the common choices don't need a window. Stock's globe steps the links layer; DishNet's cone icon turns the cones on and off (either button), grey when off, and posts a screen message saying which, as stock does for its modes.
  - **The options icon** (sliders) opens a small panel under the row (uGUI, the same look as LightLag's flight computer and the target picker) for every vessel (flight only), target lines and potential targets. No choice is in two places. In the Tracking Station, which has no signal row, the icons go beside stock's mode button wherever that sits (found at run time from `CommNetUIModeButton`, with the hierarchy logged once, as LightLag does, to confirm it in game).
- **Saved** for the install, not the save, as RT does, in `GameData/DishNet/PluginData/MapOptions.cfg` (gitignored), with flight and the Tracking Station kept apart as stock keeps its modes. Each pick is saved at once.
- **The panel:** a title and ×, then a line each for every vessel (not in the Tracking Station), target lines and potential targets: its name and its choices as buttons, the one in use lit. The tooltip explaining the line shows over its name only, not over the buttons (asked for 2026-11-28).
- **The picker (later in D3)** highlights a hovered row's target and cone by drawing over these choices for as long as the hover lasts, as RA's `OverrideShownLinks` does. The hovered target is drawn as a potential target (decided 2026-11-28): a chevron line from the dish, colored as the row's link hint is (green: would link; amber: blocked by a body, or the other end can't reach back; grey: out of range), whatever the potential-targets choice. Hovering through the list shows each pick on the map in the same way a network dish's members already show.

**Where a dish actually points:** nowhere physical. As in RT, the part's own facing is ignored. A dish's cone is centered on its target's current position, wherever that is (RT's `IsInFieldOfView`). So a body's rotation doesn't matter: a dish on a base, a lander or a rover keeps pointing at its target on its own. What can break the link is the target dropping below the horizon (body occlusion), being out of range, or nothing being inside the cone.

**Ground bases:**
- **Mun (tidally locked):** a near-side base with a dish targeting Kerbin always sees Kerbin. The cone (90° for an HG-5) covers Kerbin's whole face, so the base links to whichever stations face the Mun. From Tracking Station level 2, every station reaches the Mun (75 Mm), so contact is continuous. A far-side base never sees Kerbin and needs a relay in orbit, targeted by vessel.
- **Minmus and other bodies that rotate:** Kerbin rises and sets. The dish still tracks it, but the link is down while Kerbin is below the horizon. Relays in orbit, or a dish targeting a relay vessel, cover the gap.
- **Interplanetary bases:** the home body rises and sets as at Minmus, and only Mission Control has the deep-space range, so contact needs the KSC above the probe's horizon *and* Kerbin above the base's. Relays near Kerbin and around the target planet remove both gaps.
- **The default target is the home body,** so a base works with no setup if it can see Kerbin.
- **Keeping a base in contact through relays, with no retargeting:** a dish aimed at one satellite loses it when that satellite sets, so a base shouldn't talk to relays with a dish. RT's pattern, which DishNet keeps:
  - **The base uses an omni** (Communotron 32, 5 Mm; EXP-VR-2T, 3 Mm; or a Communotron 16 for low relays). An omni needs no target, so whichever relay is overhead picks it up.
  - **Each relay satellite carries a dish targeting the body it orbits.** A body target's cone is centered on the body, so it covers every base on the face below once the satellite is high enough for the cone to hold the whole visible disk: altitude ≥ R / sin(cone / 2) − R. With an HG-5 (90°) that's 25 km over Minmus, 83 km over the Mun, 133 km over Duna, 207 km over Laythe; narrower dishes need several times that (a KR-7, 25°, needs 217 km over Minmus, 1158 km over Duna). Or it carries an omni of its own.
  - **The relay's other dish targets Kerbin** (or a relay near it) for the link home. Every antenna relays, so the base's signal goes base → whichever relay sees it → Kerbin.
  - Under Standard the base-to-relay link is the shorter of the two ranges, so the base's omni sets how high the relays can orbit (5 Mm with a Communotron 32).
- **No automatic target mode** (for example "nearest relay in view"): RT has none, and it would make a dish behave like an omni with a dish's range. Decided (2026-11-27): targets are set by hand, as in RT (§12 pick 9). The one exception is a network target: you choose the group, and the dish aims at one member at a time (above).

**Picking a target:**
- **First build (D1, done; replaced by the picker 2026-11-28, except on Breaking Ground's station dish, which still cycles):** a part-menu button that cycles through the targets ("Target: Kerbin"), like RT's antenna menu. It's a plain `KSPEvent`, so LightLag delays it and saves it with the queue, with no rules needed. The order: the active vessel; ground stations, Mission Control first; bodies, each planet followed by its moons; other vessels by name (not debris, flags, asteroids or kerbals); then no target. It shows in the VAB too, listing saved vessels. Like any button it needs control, so a probe out of contact can't retarget its dish (as in RT, where only an engineer's EVA override could).
- **Where the button can't be used,** a plain "Target: Kerbin" line shows the target instead: on a vessel with no control (stock hides the button then), and on another vessel's dish seen by a kerbal on EVA within 20 m.
- **Then, a target picker window** (designed 2026-11-27; first part built 2026-11-28 and opened in game: opening it, the dish list, the most-used picks, networks, the tree with sections that open and close, and the delayed pick; then icons and network tags on the rows, then search and the vessel-type filter; then managing networks (renaming and deleting); to come, last and maybe, the map hover and link hints and distances with the "can link now" filter (put off 2026-11-28 as possibly not needed)). Cycling through every body and vessel doesn't scale. RT's list was already a tree: bodies with the vessels in their SOI under them, collapsible, filtered by the map view's vessel filter, with an info panel on hover. The picker keeps that and adds search, filters and link hints:
  - **Opening it** (built): the part-menu "Target: Kerbin" button opens the window instead of cycling, in flight and in the editor; pressing it again on the same dish closes it. Opening it isn't a command, so the button gets a `LIGHTLAG_EXEMPTIONS` entry (`GameData/DishNet/LightLag.cfg`) and isn't delayed. The window lists every dish on the vessel at the top with its target, the one being set lit; clicking another switches to it, so a relay's two dishes are set in one place. A dish that isn't working has its state in amber at its row's right: "Off" (not activated, or in flight not fully extended yet), "No power" (in flight) or "Broken" (asked for 2026-11-28), so it's clear a target set there takes effect only once the dish works. It opens where it was last dragged to in the game session.
  - **Toolbar button** (asked for and built 2026-11-28, not run in game; the picker covers the whole vessel): DishNet's button, on stock's toolbar or Blizzy's through ToolbarControl, in flight, the map and the editor, opens the picker on the dish last set on the vessel, else its first; with no dish, a screen message. The button stays lit while the window is open, however it was opened, and goes out when it closes. When the active vessel changes (or in the editor the shown dish is removed), the window stays open on the new vessel's dishes, and closes if it has none. The icons are `GameData/DishNet/Textures/picker-38.png` and `picker-24.png` (a white dish with signal arcs, drawn for the mod); ToolbarControl registers DishNet at the main menu (`UI.ToolbarRegistration`).
  - **Pinned at the top** (built, as "Most used"): No target, Active vessel, Mission Control and the home body. Then the tree.
  - **Tree** (built): the Sun, then planets, then moons; each body row is a target itself. Under each body are its ground stations (the home body's), its networks by name, the vessels in its SOI by name, then its moons; in the editor, the saved vessels by their orbit's body. Clicking a body's row opens or closes its branch (a + or - in front shows which); the row's Aim button picks the body, so opening a branch can't retarget the dish by mistake. On the dish's current target the button reads Unset and clears the target instead (asked for 2026-11-28). The button has its own green-tinted glass and a thin green border, lighter under the pointer (`Widgets.ActionButton`), so it reads as a button apart from the row, which brightens too while the pointer is on the button (asked for 2026-11-28, after a branch opened that way was a pick). Every other row, the home body's in Most used included, picks on click. It opens with the branches down to the vessel's own body and to the current target expanded, and keeps what was opened or closed for the game session. The dish's own vessel isn't listed. The target in use is lit.
  - **Networks in the tree** (asked for and built 2026-11-28; not run in game): a network sits under the deepest body whose SOI holds all its members, their SOI bodies' lowest common parent: members all at Kerbin, or all but one with that one at the Mun, put it under Kerbin; one at Kerbin and one at Duna, under the Sun. The dish's own vessel counts as a member. A network with no members goes under the Sun. Opening the picker on a dish aimed at a network opens the branches down to it. This replaced a Networks section of its own.
  - **Icons and network tags** (built 2026-11-28, asked for that day; not run in game): each row has stock's map icon for what it is, from stock's `MapNode` (its `iconSprites`, read by reflection in `UI.Icons`): a vessel's type icon, as the map draws it; a body's icon in its orbit's color (a warm white for the Sun); KSC's site icon for Mission Control and the launch site's for the other ground stations; the relay icon for a network; the active vessel's type for Active vessel. Non-body icons follow the row's green. The editor has no map nodes, so there the rows have icons only once a flight scene has been visited in the game session. A vessel in a network has the network's name at the row's right, in blue so it doesn't read as part of the name, kept whole while a long vessel name shortens. A network's own row is in the same blue, name and icon (a brighter blue when it's the dish's target), so it doesn't read as a vessel (asked for 2026-11-28). In flight the network is the one the vessel's DishNet node had at the last rebuild; in the editor, the one its saved parts name (`ModuleDishNetNetwork.NetworkOf`). Thumbnails of the bodies (rendering each one's scaled-space model to a texture, as R&D's archive does) were weighed against the icons and left for later.
  - **Search** (built and played 2026-11-28): a field under the dish list. Typing filters every level by name (anywhere in it, any case) and keeps each match's parent bodies visible, every branch that holds a match open (a branch can't be closed while searching). A network that matches lists all its members; one that doesn't lists only the members that match. Most used is searched too, and a section with nothing left loses its header; with nothing at all, "No matches". While the field has focus, a `KEYBOARDINPUT` lock keeps typing from staging the vessel; stock shows it as its staging light in purple and the action-group buttons locked. Enter lets go of the field, so the vessel's keys work again (deselecting it, or uGUI's submit would focus it again). Picking the only match with Enter was tried and dropped (2026-11-28): a pick is made with its row or Aim button. A window opened afresh starts unsearched; switching dishes keeps the search.
  - **Filters** (vessel types built and played 2026-11-28): beside the field, a toggle per vessel type (relay, probe, ship, station, base, lander, rover, plane) with stock's map icon and the type's name as a tooltip; a hidden type's icon is faint. They hide those vessels everywhere in the tree, network groups included; a type with no toggle (dropped and deployed ground parts) is always listed. The first window in the game session starts them from the map view's filter, then they're the picker's own for the session. Put off with the link hints below (2026-11-28, possibly not needed): "can link now", which would hide everything out of reach, built with them since both need the same reach test.
  - **Each row** (put off to the end 2026-11-28, possibly not needed): the distance, and a link hint: green if it would link now; yellow if it's in range but blocked by a body, or the other end can't reach back; grey if it's out of range. For a body, whether its disk fits in the dish's cone from here (the coverage rule above).
  - **Managing networks** (built 2026-11-28, played 2026-11-29): each network row has an Edit button (before its Aim button, on a grouped one), which opens a blue-bordered panel under the search with the name in a field: **Rename** (or Enter) renames it, refusing an empty name or one another network has (any case), in amber; **Delete** asks first, saying how many vessels are in it, and a second press ("Delete it") deletes it; **Cancel** closes the panel. Both act at once, with no delay or signal: the list is Mission Control's, as joining is (`DishNetworks.Rename`, `Delete`). The command parts' "Network:" buttons follow, and the network rebuilds next frame. A new network is still made from that button ("New network…").
  - **Delay** (built): a pick calls `ModuleRTAntenna.SetTarget(string)` from `TargetPicker.Pick`, which `LightLag.cfg`'s `LIGHTLAG_WINDOW` names as the entry with `SetTarget` as the command, so the pick is delayed and **saved** with the queue (RA's targeting isn't, because its setter isn't on a part module). Like the button, a pick needs control: without it the pick is refused with a screen message. **Pending pick** (built and played 2026-11-28): the picker reads LightLag's queue (`LightLagAPI.GetQueue`, by reflection in `Integration.LightLagHook`) and shows the last unaborted `SetTarget` queued for each dish on its row ("To Mun in 4.2 s", the wait until it runs on board); the pending target's row is amber and its Aim button counts down. Refreshed five times a second.
  - **Retarget warning** (asked for, built and played 2026-11-28): when retargeting the dish would cut the vessel's command path, the pick asks first, in an amber panel under the search: "This dish carries the vessel's connection to Mission Control. Aiming it there cuts the link to Relay 2, and the vessel's control with it until another link forms." **Aim anyway** sends the pick (through `TargetPicker.Pick` again, so LightLag still delays it); **Cancel**, another dish, or reopening the window drops it. A pick that cuts nothing goes straight through and hides the panel. The path is the vessel's command path (`DishNetVessel.CommandPath`), else `ControlPath`; the check is `DishNetwork.WouldCut`, from the last rebuild's positions. The part-menu button only opens the picker, so it needs no warning of its own.
    - **Which links to check:** each hop of the command path that touches this vessel and that this dish carries, from the antenna record (§3, "Which antennas carry a link"). A dish that carries none of them gets no warning, at once.
    - **Would it cut them:** for each, the pair's range is checked again as if the dish were already aimed at the new target, with the vessel's other dishes and omnis still counting (the same rule as `PairRange`, with the dish's cone moved). The record alone isn't enough: with two dishes seeing the next hop, retargeting the recorded one leaves the other carrying the link. A network target is checked at the member it would most likely aim at: the nearest member the dish, aimed straight at it, would reach, preferring one with a path home (`DishNetwork.LikelyAim`; the real aim also weighs the member it had and body blocking).
    - **What it doesn't check:** whether the network would find another route around the gap; only a rebuild knows that, and running one as a test on each pick would be heavier and touch the live network. So the warning names the link it cuts ("cuts the link to Relay 2"), which can be this route rather than every route.
  - **Map view (D3; put off to the end 2026-11-28, possibly not needed):** hovering a row highlights the target and the dish's cone there, with a potential-target line colored like the row's hint (§4, "Map options", the picker). Everything else needs nothing from D3.
  - **Build:** uGUI built in code on KSP's app canvas, like LightLag's flight computer (`LightLag/src/LightLag/UI/FlightComputerPanel.cs`, whose layout code can be copied), and in its look. uGUI raycasts stop most clicks over that canvas from reaching the scene, but not the map's click on the vessel's own orbit, so the window holds a `MAP_UI` lock while the pointer is over it (`UI.ClickBlock`, §13). ClickThroughBlocker is for IMGUI windows such as RT's and RA's, so it doesn't apply. It follows the UI scale and hides with F2. While the search box has focus, a `ControlTypes.KEYBOARDINPUT` lock keeps typing from staging the vessel or toggling action groups, as the flight computer's delay field does.

## 5. Architecture

The skeleton is RA's way of replacing CommNet, minus its link budget:

| Class | Base | From | Job |
|---|---|---|---|
| `DishNetPatcher` | `ScenarioModule` (main menu) | RA `Network/ScenarioPatcher.cs` | Removes `CommNetVessel` from `VesselModuleManager` and moves stock's `CommNetScenario` to the Credits scene so it never loads |
| `DishNetScenario` | `CommNetScenario` | RA `RACommNetScenario.cs` | Adds the network and map UI components, sets the range model, builds ground stations |
| `DishNetNetwork` | `CommNetNetwork` | RA `Network/RACommNetNetwork.cs` | Owns the `DishNetwork`; rebuild timing stays stock's (so LightLag's "one rebuild old" rule holds), plus a rebuild queued on the player's network changes and the high-warp cap (§13, "Performance") |
| `DishNetwork` | `CommNetwork` | RA `RACommNetwork.cs`, RT `AbstractRangeModel` | `SetNodeConnection` with the rule in §3 (`LinkRule`); stock's path search (`FindClosestWhere`) with the distance tie-break; `FindNearestControlSource` for the command path (§7) |
| `DishNode` | `CommNode` | RA `RACommNode.cs` | A vessel's node: its longest active omni (`OmniRange`), all its omnis added up (for the several-omnis bonus), and its working dishes (range, cone, target) |
| `DishTarget` | struct | RT `RangeModelExtensions`, `RTUtil.Guid` | A dish target: parsing and saving RT's Guids, display names, the button's cycle order (§4) |
| `DishNetVessel` | `CommNetVessel` | RA `RACommNetVessel.cs` | Builds the node's antenna list from part modules, loaded or from the proto vessel; keeps stock's plasma calculation; sets the control source from stock's control points and the Uplink; finds the command path (§7) |
| `Stations` | static | | Each ground station's range, by node name, from the Tracking Station level (§7). Stock's `CommNetHome` nodes stay as they are |
| `ModuleSurfaceUplink` | `PartModule` | | The Uplink: landed check, pilot and scientist counts by experience effect, sets the vessel's control-source and home flags (§7) |
| `ModuleRTAntenna` | `PartModule` | RT `ModuleRTAntenna` | Ranges, cone, target, active state, EC, status. On a part with a stock `ModuleDeployableAntenna`, takes on, off and broken from it; elsewhere, has its own Activate and drives the part's animation (§6). RT's class name and config keys |
| `ModuleRTAntennaPassive` | `PartModule` | RT `ModuleRTAntennaPassive` | The always-on probe omni behind a tech (`OmniRange`, `TechRequired`) |
| `ModuleSPU`, `ModuleSPUPassive` | `PartModule` | RT | Carry RT's command-station fields (`IsRTCommandStation`, `RTCommandMinCrew`); no other behaviour (§6) |
| `ModuleSurfaceUplink` | `PartModule` | | The Surface Uplink Array: a 75 Mm omni while landed, extended and powered; with its crew, a command station or a home station (§7). `DishNetVessel` reads it on each update |
| `DishNetworks` | `ScenarioModule` | | The save's networks: names and ids (§4) |
| `ModuleDishNetNetwork` | `PartModule` | | On every command part: the vessel's network, and its "Network:" button (§4) |
| `ModuleDeployedDish` | `PartModule` | | On Breaking Ground's central station: the dish its cluster's HG-48 gives it, and its target button (§6) |
| `PartCheck` | `MonoBehaviour` (first main menu) | | Logs the parts with DishNet antennas, each auto antenna, and any without a science transmitter (§6) |
| `DishRangeModel` | `IRangeModel` | RT `RangeModel/` | Stock's code still asks the range model, but DishNet makes its links itself. `InRange` is always true, so stock's science check (`CanScienceTo`) doesn't refuse a DishNet link; `GetMaximumRange` is √(a·b) for stock's part info. `GetNormalizedRange` is always 0, so a mod working out links of its own from it finds none beyond DishNet's (§13, Science Relay). The range model setting applies to DishNet's own links (`LinkRule`), not here |
| `ModuleDishNetTransmitter` | `ModuleDataTransmitter` | | The science transmitter on every part with a DishNet antenna: added from a `TRANSMITTER` block, or renamed from a stock part's own (§6). Part info shows only the packet figures; the part menu hides stock's "Antenna Rating" and puts the transmitter in one "Communication" section with the part's DishNet antenna. Beside a `ModuleRTAntenna`, its "Antenna State" is hidden too, and the antenna's Status shows the transmitter's progress while it sends |
| `LightLagHook` | static | | Registers the command path with LightLag by reflection (§8) |
| `UI.TargetPicker` | `MonoBehaviour` | RT `UI/AntennaFragment.cs`, LightLag `UI/FlightComputerPanel.cs` | Target picker: the vessel's dishes, the most-used picks, networks, the SOI tree, search and the vessel-type filter (built); link hints and "can link now" (§4; later) |
| `UI.Widgets` | static | LightLag `UI/FlightComputerPanel.cs` | uGUI building blocks in the flight-computer look, for the picker and the map options panel |
| `UI.ToolbarRegistration` | `MonoBehaviour` (main menu, once) | ToolbarControl's own pattern | Registers DishNet with ToolbarControl; the picker adds the button |
| `UI.Icons` | static | stock `MapNode` | stock's map icons by vessel type, for bodies, stations and networks, for the picker's rows |
| `MapUI.DishNetUI` | `CommNetUI` | RA `MapUI/` | The map's link lines, cones, target and potential-target lines (§4) |
| `DishNetParams`, `DishNetRangeParams` | `GameParameters.CustomParameterNode` | | Settings, on their own DishNet tab in two columns, Network ("Commands from") and Ranges (range model, multiplier, clamps, several-omnis bonus) (§13: stock's Advanced tab can't take a fourth column) |
| `DishNet.Contracts.dll` | Contract Configurator types | `CC_RemoteTech` | Separate assembly, loads only with Contract Configurator (§9) |

Unloaded vessels: their antennas are read from `ProtoPartModuleSnapshot` values, as RA does, so relays work while on rails.

Estimated size: about 2,000–2,500 lines of C#, most of it adapted. The CommNet-replacement classes are about 1,200 lines in RA; the link rule is about 200 lines in RT.

## 6. Part configs

### How RT sets stock antennas

RT throws stock's numbers away. Its first patch removes every `ModuleDataTransmitter` from every part; then each antenna gets hand-set values (`RemoteTech_Squad_Antennas.cfg`):

| Part | Stock type, power | RT | Range | Cone | EC/s |
|---|---|---|---|---|---|
| Communotron 16-S | DIRECT, 500 k | omni, always on | 1.5 Mm | | 0.02 |
| Communotron 16 | DIRECT, 500 k | omni | 2.5 Mm | | 0.13 |
| HG-5 | RELAY, 5 M | dish | 20 Mm | 90° | 0.55 |
| Communotron DTS-M1 | DIRECT, 2 G | dish | 50 Mm | 45° | 0.82 |
| RA-2 | RELAY, 2 G | dish | 200 Mm | 12.5° | 1.15 |
| RA-15 | RELAY, 15 G | dish | 20 Gm | 0.25° | 0.95 |
| Communotron HG-55 | DIRECT, 15 G | dish | 25 Gm | 0.12° | 1.04 |
| Communotron 88-88 | DIRECT, 100 G | dish | 40 Gm | 0.06° | 0.93 |
| RA-100 | RELAY, 100 G | dish | 250 Gm | 0.025° | 1.1 |

Probe cores (and Making History's MPO probe and MTM stage) get a 3 km always-on omni behind `unmannedTech`, and launch clamps a 5 km one. Crewed pods get nothing; their stock internal antenna is gone.

**The pattern:**
- **Range comes in tiers by job, not from stock's power.** Stock's order is kept, but the numbers jump: omnis for low orbit (1.5–2.5 Mm), dishes for Kerbin's moons (20–200 Mm), and interplanetary dishes (20–250 Gm). The jump sits between stock's 2 G and 15 G parts.
- **The cone narrows as the range grows,** so that at full range a cone is roughly a moon system wide. The half-width at full range (range × tan(cone / 2)) is 20–55 Mm for every dish, about 20–25 Mm for most. So **cone ≈ 2 × atan(25 Mm / range)** reproduces RT's angles to within about a factor of 2.
- **Power draw:** omnis 0.02–0.13 EC/s, dishes about 0.5–1.2. Relays a little higher than direct dishes of the same tier.
- **`MaxQ` is 6 kPa** on the Communotron 16, HG-5, DTS-M1, HG-55 and 88-88. The RA relays and the 16-S have none, so they never break.
- **RT turns `ModuleDeployableAntenna` into `ModuleAnimateGeneric`** on the six deployable stock antennas, with its own buttons off, so its rip-off is the only breakage (RT issue #698). **DishNet doesn't:** its copy of the config leaves stock's module, and `DeployFxModules = 0` points at it.
  - **Stock's module is the switch (decided 2026-11-27):** the antenna is on while it's extending or extended, off while it's retracting or retracted, and broken while stock's module is broken. So stock's Extend and Retract buttons, action groups, EVA buttons, VAB extend, `retractable`, fairing check, wind breakage and EVA repair all apply unchanged, and `MaxQ` is read and ignored (§2, §12 pick 2). `ModuleRTAntenna` hides its own Activate and Deactivate there and adds only what stock lacks: the EC draw while on, the range and the status. RT's own Activate predates stock's module (KSP 1.2); with both, a part had two buttons for one thing.
  - **Any part with stock's module follows it, `DeployFxModules` or not** (fixed 2026-12-02): RT's configs for mod antennas mostly don't name one, so NFE's DR-3, RA-X1, RA-X2, RA-0-8, RA-5B and AX-4/5/30 showed DishNet's Activate beside stock's Extend. Without `DeployFxModules`, `ModuleRTAntenna` takes the part's `ModuleDeployableAntenna`. An empty list counts as none: Unity's copy of the prefab turns the unset array into an empty one (0.2.6 checked only for null, so the fix didn't reach placed parts).
  - **Parts with no stock deployable** (RT's own parts, a mod antenna without stock's module) keep `ModuleRTAntenna`'s Activate and Deactivate, which move a `ModuleAnimateGeneric` named by `DeployFxModules` with that module's own buttons hidden.
  - **The part menu** has one "Communication" section: `ModuleRTAntenna`'s Status, range and EC, and the transmitter's buttons. Stock's deployable status line and the transmitter's "Antenna State" are hidden; Status covers both, showing the transmitter's progress ("Uploading Data...") while it sends. The on/off buttons (stock's Extend or Retract, or DishNet's Activate or Deactivate) stay outside the section, right under it, where the menu keeps them in place (§13).
  - **On a loaded vessel the antenna works only once it's fully extended.** On an unloaded one, `IsRTActive` (saved from stock's state) is read: an antenna saved on and powered counts as out.

### Mods in the set

Scanned in `src/` (MKS-Fixed, USI Core and USITools, ExpPack, FTT, Malemute, Karbonite, NuclearRockets, WarpDrive, ART, SoundingRockets, KAS, Konstruction, USI-LS, SCANsat, EL, SSPXR, Firespitter):

| Part | Mod | Stock | RT config today | DishNet |
|---|---|---|---|---|
| Ranger_CommPak | MKS | RELAY, 5 M | `MKS_RT2.cfg`: omni 2.5 Mm, 0.13 EC/s (a Communotron 16) | Copy it |
| Malemute_RoverScienceLab (GeoLab) | Malemute | DIRECT, 1 M | USI patch: omni 5 Mm (0.5 Mm off), 0.2 EC/s | Copy it |
| USI_RadioScience | ExpPack | DIRECT, 10 G | none (dead under RT) | Needs one. By the tiers, an interplanetary direct dish: 25 Gm, 0.12°, about 1 EC/s |
| Karibou radial probe | MKS | INTERNAL | USI patch: probe omni | Copy it |
| MKS command parts | MKS | INTERNAL (from USITools) | `MKS_RT2.cfg`: 3 km omni on `MKS_*` command parts | Copy it; the generic probe rule (below) covers the rest |
| Sounding Rockets probe cores and nosecones | SR | INTERNAL | RT's `RemoteTech_SoundingRockets_Probes.cfg` | Copied without its last two patches, which with any USI mod installed set every passive omni's tech to the start node (so probe cores would skip `unmannedTech`). The nosecones keep their own start-node omni; the probe cores get the generic rule's |
| SSPX-R station cores | SSPX-R | INTERNAL | None: RT's `RemoteTech_StationPartsExpansion_Probes.cfg` names the old SSPX's crew-tube hubs, which SSPX-R doesn't have | Nothing: every SSPX-R command part needs crew, so none gets an antenna, as with crewed pods |
| Every other command part | USITools `Comms.cfg` | INTERNAL, 5 k | Removed | Generic rule (below) if it needs no crew; crewed parts get nothing |
| Ground Construction's Mobile Workshop (if installed) | GC | RELAY, 1 M | none | The fallback: a 5 Mm omni |

No other mod in the set adds an antenna. KAS, Konstruction, EL, SCANsat and the USI part packs have none. (Checked again 2026-11-27 for `ModuleDataTransmitter` and `ModuleDeployableAntenna`: the rest are INTERNAL transmitters on command parts.)

### Mods checked (2026-11-29, for play; not installed yet)

ReStock, ReStock+ and the Near Future suite, read from their GitHub sources (ReStocked master; Near Future Exploration, Spacecraft, Construction, Electrical, Propulsion, Solar, Launch Vehicles, Aeronautics). RT's folder has patches for them, which DishNet's copy applies as they are (layer 2):

| Mod | Antennas and command parts | How they're covered |
|---|---|---|
| ReStock | Stock's antennas and probes, new models, same part names | RT's stock configs. ReStock changes `ModuleDeployableAntenna`'s animation names, and DishNet keeps stock's module as the switch, so they follow. `RemoteTech_Restock_Antennas.cfg` moves RT's own Comm-32 and passive-antenna parts onto ReStock models. DishNet's Surface Uplink uses stock's 88-88 model, which ReStock's blacklist keeps from loading: `Patches/ReStock.cfg` gives it ReStock's 88-88 model and the animation names and depth mask ReStock gives stock's (found 2026-12-02: without it the part didn't compile and the Science Station contract failed to load) |
| ReStock+ | 4 antennas (fixed DTS-M1 and HG-55, the 4× HG-5 relay and its 1.11 copy); 3 drone cores; 4 crewed pods | `RemoteTech_RestockPlus_Antennas.cfg` for the antennas; the generic probe rule for the cores; nothing for the pods (crewed) |
| Near Future Exploration | 18 antennas, 6 reflectors, 8 probe cores | `RemoteTech_NearFutureExploration_*.cfg` for all of them; `Localization/NearFutureExploration_en-us.cfg` for the reflector texts. Its feeds and reflectors: below |
| Near Future Spacecraft | 9 command pods, all crewed but the Mk3-9 (`minimumCrew = 0`) | RT's patch names the Mk3-9 `mk3-9pod` and misses `command-mk3-9`; `Patches/NearFutureSpacecraft.cfg` does what it meant: `ModuleSPU`, no probe omni |
| Near Future Construction | Octo-Girder drone core | `RemoteTech_NearFuture_Probes.cfg` |
| Near Future Launch Vehicles | 2 drone cores | The generic probe rule |
| Near Future Electrical, Propulsion, Solar, Aeronautics | None | — |

None gets an auto antenna.

**Near Future Exploration's reflectors:** a reflector part (`ModuleDeployableReflector`, with RT's `AddedRange`) adds range to a feed antenna (`ModuleAntennaFeed`) whose feed ray hits its dish, while the reflector is deployed. With RT present its own `ModuleDataTransmitterFeedeable` patches are skipped (`NEEDS[!RemoteTech]`), and the feed writes `Mode1DishRange + AddedRange × FeedScale` into `ModuleRTAntenna.Mode1DishRange` by reflection, as a `float`, which DishNet's field is. **Unloaded:** `ModuleRTAntenna` saves `Mode1DishRange` as it is at the save (`WorkingDishRange`), and an unloaded vessel's dish uses that when on, so the bonus holds while the vessel is unloaded (RT does the same with `RTDishRange`). It's never loaded back into the field, which a loaded vessel starts from the part's own range, as the feed expects; a vessel saved before the key existed uses the part's own. **Texts:** NFE calls the bonus "power" ("Added Power: 9 G" in the VAB, "Reflector Buff" in the feed's part menu), stock CommNet's word and with no unit. `Localization/NearFutureExploration_en-us.cfg` defines NFE's English keys again to say dish range in meters ("Added Dish Range: 9 Gm", "Reflector Range: +8 Gm"). KSP keeps the first definition of a key in GameData path order, and `DishNet/` comes before `NearFutureExploration/`, so DishNet's win (§13).

### Every comm part in the set

Stock (with both DLCs), RT's own parts (copied into DishNet), and the set's mods. Ranges are RT's. "Stock type" is the part's `antennaType`, kept for reference only: every antenna relays (§3), so the **DishNet relay** column is the comparison that decided it (yes = stock's relay type, or the relay-class part of RT's own set).

| Part | From | Tech | Kind | Range | Cone | EC/s | Stock type | DishNet relay |
|---|---|---|---|---|---|---|---|---|
| Probe cores, MPO probe, MTM stage | stock | `unmannedTech` gate | omni, passive | 3 km | | 0 | INTERNAL (MPO: RELAY 2 G) | no |
| Reflectron DP-10 | RT | start | omni, always on | 500 km | | 0.01 | | no |
| Communotron 16-S | stock | engineering101 | omni, always on | 1.5 Mm | | 0.02 | DIRECT | no |
| Communotron 16 | stock | engineering101 | omni | 2.5 Mm | | 0.13 | DIRECT | no |
| MKS Ranger CommPak | MKS | MKS's | omni | 2.5 Mm | | 0.13 | RELAY | **yes** |
| CommTech EXP-VR-2T | RT | specializedElectrics | omni | 3 Mm | | 0.18 | | no |
| Communotron 32 | RT | largeElectrics | omni | 5 Mm | | 0.6 | | **yes** |
| Malemute GeoLab | Malemute | Malemute's | omni | 5 Mm (0.5 off) | | 0.2 | DIRECT | no |
| HG-5 | stock | basicScience | dish | 20 Mm | 90° | 0.55 | RELAY | **yes** |
| Communotron DTS-M1 | stock | precisionEngineering | dish | 50 Mm | 45° | 0.82 | DIRECT | no |
| Reflectron KR-7 | RT | electrics | dish | 90 Mm | 25° | 0.82 | | no |
| RA-2 | stock | precisionEngineering | dish | 200 Mm | 12.5° | 1.15 | RELAY | **yes** |
| RA-15 | stock | electronics | dish | 20 Gm | 0.25° | 0.95 | RELAY | **yes** |
| Communotron HG-55 | stock | electronics | dish | 25 Gm | 0.12° | 1.04 | DIRECT | no |
| Communotron Ground HG-48 | Breaking Ground | electronics | dish on its central station (see below) | 25 Gm (the fallback tier for 10 G) | 0.12° | 0 (the cluster's power) | DIRECT | no |
| USI RadioScience | ExpPack | ExpPack's | dish | 25 Gm (new patch) | 0.12° | 1.0 | DIRECT | no |
| Communotron 88-88 | stock | automation | dish | 40 Gm | 0.06° | 0.93 | DIRECT | no |
| Reflectron KR-14 | RT | largeElectrics | dish | 60 Gm | 0.04° | 0.93 | | no |
| RA-100 | stock | automation | dish | 250 Gm | 0.025° | 1.1 | RELAY | **yes** |
| CommTech-1 | RT | specializedElectrics | dish | 350 Gm | 0.006° | 2.6 | | **yes** |
| Reflectron GX-128 | RT | advScienceTech | dish | 400 Gm | 0.005° | 2.8 | | no |

- **Left out:** RT's Reflectron SS-5 and LL-5. They're hidden in RT (`category = -1`), old copies of the KR-7 and KR-14.
- **Crewed pods:** no antenna, as in RT.
- **Every dish defaults to pointing at the home body** (RA does the same), so a dish nobody has set reaches Kerbin.
- **The HG-48 gives its central station a dish** (built 2026-11-27, played in game 2026-11-28 aimed at a network; found on the 27th that it did nothing). It has no `ModuleDataTransmitter`, so the fallback doesn't catch it, and once deployed it's a vessel of its own of type `DeployedSciencePart`, which gets no network node in stock or in DishNet. RT left its patch commented out ("Unworkable due to physical separation between sat dish and controller"). Stock's own mechanism solves that:
  - **How stock does it** (KSP 1.12.5 code): `DeployedScience` keeps each cluster, saved with the game, with its antenna parts (`DeployedScienceCluster.AntennaParts`, each with `Enabled` and `AntennaBoosterPower`). The central station's `ModuleGroundExpControl.CommPower` is its own power plus its cluster's working antennas' (`RecalcBoosterPower`, saved as `boostedAntennaPower`).
  - **DishNet:** on each update, `DishNetVessel` looks up the central station's cluster (`DeployedScience.Instance.DeployedScienceClusters`, by the station part's `persistentId`, which works for loaded and unloaded vessels alike). While the cluster is powered and has an enabled antenna part other than the station, the station gets a dish whose numbers come from the largest such antenna's booster power by the fallback's tiers (§6 step 3): an HG-48 (10 G) is 25 Gm with a 0.12° cone. Two HG-48s don't add up. It draws no EC of its own; the cluster's power rule covers it, as in stock.
  - **Its target:** set by a `ModuleDeployedDish` on the central station (added to every part with a `ModuleGroundExpControl` by `Patches/BreakingGround.cfg`), saved as `RTAntennaTarget` like any dish, default Mission Control. Aimed at Mission Control, it reaches the KSC directly from the Mun, where a Kerbin target's narrow cone would miss the surface, and from Duna and beyond the cone around Mission Control covers all of Kerbin. Its "Target: Mission Control" button shows while the cluster has a working antenna, for a kerbal on EVA within 20 m (stock's range for the station's own menu); LightLag delays only the active vessel's buttons, so a kerbal there in person changes it at once. A network target ("Mun Relays") lets a base be covered by whichever relay is overhead.
  - **The station's own omni stays** RT's 400 km passive (`spaceExploration`), so probes and landers nearby still link to it.
  - **In every scene:** stock's `DeployedScience` scenario runs in flight, the tracking station, the space center and the VAB, so the station's dish is there whether the base is loaded or not.

**Relay coverage** was checked before deciding (2026-11-27): with stock's distinction, every range tier had both a relay and a direct part. Every antenna relays anyway, as in RT, so early omni satellites can relay for each other.

### How other mods' antennas are handled

In order:
1. **Mods with RT support** (RT's own folder, or the mod's `:NEEDS[RemoteTech]` files): their patches apply unchanged (layer 2 below). A patch file in `GameData/DishNet/Patches/<Mod>.cfg`, as LightLag's `Rules/` folder does, is only for a mod with no RT support, or to correct one.
2. **The generic probe rule** (`Fallback.cfg`, `:LAST[DishNet]`): a part with `ModuleCommand`, `minimumCrew = 0` (or none given) and no `ModuleRTAntenna` or `ModuleRTAntennaPassive` gets the 3 km probe omni behind `unmannedTech`, with a `ModuleSPU`. Crewed parts get nothing, as in RT, and so does a part a patch marks `DishNetNoProbeOmni = true` (the Mk3-9 pod, below). Every stock probe core already has RT's own patch, so in practice this catches mods' probe cores.
3. **The fallback for anything else** (`Fallback.cfg`, after the probe rule): a part with a `ModuleDataTransmitter` of type DIRECT or RELAY (or none given, stock's default DIRECT) and no DishNet antenna gets a `ModuleRTAntenna` with `auto = true`. When the part is first compiled, `ModuleRTAntenna.ApplyAuto` takes its numbers from that transmitter's type and power by RT's tiers (the transmitter is earlier among the part's modules, so it's loaded by then). It moves what the stock transmitter's `DeployFxModules` named, copied over by the same file, or else the part's `ModuleDeployableAntenna`:

   | Stock power | Becomes | Range | Cone | EC/s |
   |---|---|---|---|---|
   | up to 1 M | omni | 5 × power (the Communotron 16 and GeoLab match) | | 0.13 |
   | up to 100 M | dish | 20 Mm | 90° | 0.55 |
   | up to 5 G | dish | 50 Mm direct, 200 Mm relay | 45°, 12.5° | 0.8, 1.15 |
   | up to 50 G | dish | 25 Gm | 0.12° | 1.0 |
   | above | dish | 40 Gm direct, 250 Gm relay | 0.06°, 0.025° | 0.95, 1.1 |

   At the first main menu, `PartCheck` logs `[DishNet] auto antenna: <part> (<type> <power> → <result>)`, so a new mod's antennas work at once and the log says which ones still want a hand-made patch.

**Adding a mod to the set:** grep its parts and patches for `ModuleDataTransmitter`, `ModuleDeployableAntenna` and `:NEEDS[RemoteTech]`; an RT patch it ships or that RT's folder has applies as it is; for the rest, check the fallback's log line and write a patch if the tier is wrong.

**Also:**
- **Keep stock `ModuleDataTransmitter`** for science packets; its `antennaPower` is ignored for links. RT removes it and sends science through its own `TRANSMITTER` node; DishNet puts the transmitter back from that node's packet values (layer 2 below).
- **Module names and keys are RT's** (layer 1 below): `OmniRange` and `TechRequired` for `ModuleRTAntennaPassive`; `Mode0OmniRange`, `Mode1OmniRange`, `Mode0DishRange`, `Mode1DishRange`, `DishAngle`, `EnergyCost`, `MaxQ` and `DeployFxModules` for `ModuleRTAntenna`. DishNet's copies of RT's configs (`GameData/DishNet/RemoteTech/`) run as `:FOR[RemoteTech]`, which turns on every other mod's `NEEDS[RemoteTech]` (layer 2, since D2).
- **`ModuleSPU` decides nothing about local control.** LightLag decides that from stock. (`MKS_RT2.cfg`'s known gap, uncrewed MKS modules without `ModuleSPU`, doesn't matter here for that reason.)

### Mods that already support RemoteTech (decided 2026-11-27)

RemoteTech has been around since 2013, so many mods ship RT support. DishNet could use it as it stands instead of copying each mod's patch by hand (the per-mod approach above).

**How much there is** (searched 2026-11-27):
- **GitHub code search:**
  - 525 `.cfg` files with `NEEDS[RemoteTech]`, in about 100 repositories. The biggest are Realism Overhaul, ROCapsules, MKS, Bluedog, B9, the Near Future mods (through RT's own folder), LLL, JNSQ, KSP Interstellar, Kerbal Planetary Base Systems, FusTek, DSEV, Buffalo and MOLE.
  - 586 files with `ModuleRTAntenna`, and 222 with `IsRTCommandStation` (92 of them RO's).
  - 97 files in 35 repositories with `NEEDS[!RemoteTech]`, which apply only without RT.
  - GitHub search only covers default branches on GitHub, so mods hosted only on SpaceDock aren't counted.
- **RT's own folder:** 31 config files: stock, ReStock and ReStock+, Near Future (Exploration and the probes), FASA, AIES, LLL, NovaPunch, B9, SSPX, Universal Storage 2, Procedural Probes, HGR, MarkIV, Sounding Rockets, MechJeb, Vens Stock Revamp, CactEye, VDS hull camera, RLA.
- **CKAN:** about 50 modules declare a relation (kOS suggests RT, RO recommends it, about 10 "support" it). Most mods ship RT patches without saying so, so CKAN is a poor index.
- **In this set:** MKS (`MKS_RT2.cfg`, the Karibou probe) and Malemute (the GeoLab antenna).
- **C# code using `RemoteTech.API`** (21 repositories): kOS, kRPC, Kerbal Konstructs (adds its stations through `AddGroundStation`), Kerbalism, Ship Manifest, OhScrap, Kerbal Health, AGExt, Tarsier Space Tech, and Contract Configurator's `CC_RemoteTech`. None of these is in the set today.

**How they detect RT:**
- **Configs:** ModuleManager treats `NEEDS[RemoteTech]` as met when any of these exist: a loaded DLL whose assembly is named `RemoteTech`, any `:FOR[RemoteTech]` in any config, or a GameData folder named `RemoteTech` (`ModListGenerator.cs`).
- **Code:** an assembly named `RemoteTech` (`AssemblyLoader.loadedAssemblies`), then by reflection:
  - the static `RemoteTech.API.API` methods (`HasConnectionToKSC`, `GetSignalDelayToKSC`, `GetControlPath` and 31 more);
  - in some mods, `RemoteTech.Modules.ModuleRTAntenna` with fields such as `IsRTActive`, `IsRTBroken` and `EnergyCost`.
- **`CC_RemoteTech`** loads only when `KSPAssemblyDependency("RemoteTech", 1, 7)` is met. It also uses RT internals (`RTCore.Instance.Satellites`, `Network.FindPath`), so it can't run on a stand-in.

**Decided, in three layers:**
1. **RT's part-module names (D0).** DishNet's part modules take RT's class names and field names: `ModuleRTAntenna`, `ModuleRTAntennaPassive`, `ModuleSPU`, `ModuleSPUPassive`. They're used from D0, since D0 builds on RT's stock part configs. KSP finds a `MODULE` by class name in any assembly, so every RT patch works unchanged, including later `@MODULE[ModuleRTAntenna]` edits in any pass order.
   - `ModuleSPU` and `ModuleSPUPassive` only carry RT's fields. Local control stays stock's; the one thing they add is the command-station rule below.
   - **RT command stations:** `IsRTCommandStation = true` makes the part a multi-hop control point. It needs `RTCommandMinCrew` ÷ 3 pilots, rounded up, with a minimum of 1 (1–3 → 1, 4–6 → 2, 7–9 → 3). Pilots are counted the way stock counts them for control points (`FullVesselControlSkill`).
     - `RTCommandMinCrew` is an ordinary module field (RT's default is 6), so a config patch can change it, and the pilot count follows.
     - Every patch found uses 6 or leaves the default, so in practice it's 2 pilots.
     - On a part that also has stock's `ModuleProbeControlPoint` (the RC-L01 in RT's stock config), the vessel is a control source when either rule is met, so stock's easier rule (1 pilot) applies there.
2. **Turn on every `NEEDS[RemoteTech]` patch (done in D2).** DishNet's copy of RT's config folder keeps RT's `:FOR[RemoteTech]` passes, which meets `NEEDS[RemoteTech]` for every mod and gives `:AFTER[RemoteTech]` patches a pass to follow. All of RT's per-mod files are copied (each applies only with its mod), the Sounding Rockets one trimmed ("Mods in the set"). The stock part configs come from RT's folder too, without its first patch (the one that removes every `ModuleDataTransmitter`).
   - **Restoring stock's transmitter (in D0 already):** RT-style patches remove `ModuleDataTransmitter` from the parts they convert, and RT sends science through the antenna's `TRANSMITTER` node instead. `GameData/DishNet/Transmitters.cfg`, at `:LAST[DishNet_Transmitters]` (after `Fallback.cfg`'s `:LAST[DishNet]`, §13), gives each part with a `ModuleRTAntenna` or `ModuleRTAntennaPassive` `TRANSMITTER` block and no transmitter a `ModuleDishNetTransmitter` (stock's transmitter), with `packetInterval`, `packetSize` and `packetResourceCost` from that block (RT's defaults, 0.3, 2 and 15, for a key it leaves out). It's in D0 because RT's own parts have no stock transmitter. Science then keeps stock's home check (§7) on every part.
   - **Stock parts' own transmitters become DishNet's:** on a part with a `ModuleRTAntenna*`, the same file renames `ModuleDataTransmitter` to `ModuleDishNetTransmitter`, so every DishNet antenna's transmitter shows the same part info and part menu, without stock's antenna power, which DishNet's links don't read (it showed as "Antenna Rating: 500k" beside a 2.5 Mm omni range, found in game 2026-11-27). Crewed pods' internal transmitters have no DishNet antenna beside them, so they stay stock's.
   - **A stock transmitter on a `ModuleAnimateGeneric` antenna doesn't follow the animation:** the same file deletes `DeployFxModules` from a stock `ModuleDataTransmitter` on a part with a `ModuleRTAntenna` and no `ModuleDeployableAntenna` (a mod's RT-style config that swapped the module, as RT's own does). `ModuleAnimateGeneric` locks within 0.01 of fully open (a Communotron 16 saved at `animTime = 0.9967` under RT's swap), and stock's transmitter counts the antenna as open only at exactly 1, so `canComm` stays false. Stock's `ModuleDeployableAntenna` reports exactly 1 when extended, so stock antennas keep the check (found in game 2026-11-27).
   - **Which transmitter sends:** `DishNetVessel.GetBestTransmitter` picks, as stock does, among transmitters on parts whose DishNet antenna works: a `ModuleRTAntenna` that's on and powered, or an unlocked `ModuleRTAntennaPassive`. The vessel's `hasScienceAntenna` (stock's `CanScience`) is true only with such an antenna. So a crewed pod's internal antenna, or a mod antenna with no RT module, doesn't send science, as under RT.
   - **What stops applying:** patches marked `NEEDS[!RemoteTech]`. Most are a mod's stock-CommNet tuning that its RT values replace (Near Future Exploration's antenna feeds, OhScrap's antenna failures, Sounding Rockets with AntennaRange). Contract packs that switch to `CC_RemoteTech` types under RT (CleverSat's coverage requirement) need DishNet's versions of those types (§9), or their contract types fail to load.
   - **Check:** at the first main menu, `PartCheck` logs the number of parts with a DishNet antenna, each auto antenna, and a warning for each such part with no science transmitter, so a mod's patch that went wrong shows up.
   - This layer is why mods with RT support need no patch of their own ("How other mods' antennas are handled", above). `Patches/<Mod>.cfg` stays for mods with no RT support, and the generic probe rule and fallback stay.
3. **The RT API stand-in (later, optional, its own milestone).** A small separate assembly named `RemoteTech` containing `RemoteTech.API.API`, forwarding to DishNet (links, paths, stations, targets, blackout and power-down flags) and to LightLag (delay, `QueueCommandToFlightComputer`, `HasFlightComputer`).
   - **What it gets:** kOS's delay and connection checks, Kerbal Konstructs' stations, kRPC's and Kerbalism's RT support.
   - **The version must stay below 1.7** so that `CC_RemoteTech` doesn't load against it and fail. RT's contract types come from DishNet's own Contract Configurator types instead (§9).
   - **Not checked:** whether a mod that looks for `RemoteTech.Modules.ModuleRTAntenna` in that assembly finds the class if it lives in DishNet's assembly (type forwarding).
   - Not needed for anything in the set today.
- **CKAN:** DishNet doesn't `provide` RemoteTech. Mods that depend on RT's code (`ContractConfigurator-RemoteTech`, SETI-RemoteTech) would install and then not work.

## 7. Ground stations

### How the others do it

- **Stock:** 7 stations on Kerbin: the KSC, plus Harvester Massif, Nye Island, Mesa South, Crater Rim, North Station One and Baikerbanur when "Enable Extra Groundstations" is on. Making History's launch sites add their own when other launch sites are allowed. **Every station has the same power**, the DSN level of the Tracking Station: 2 G, 50 G, 250 G (`GameVariables.GetDSNRange`). Under stock's √ rule a Communotron 16 (500 k) reaches 31.6 Mm at level 1, an 88-88 (100 G) 158 Gm at level 3.
- **RT:** one station, Mission Control at the KSC: an omni of 4, 30 or 75 Mm by Tracking Station level (`UpgradeableOmni`), and no dish. Under Standard that 75 Mm caps every link to it, so anything past Kerbin's system needs a relay near Kerbin with a long dish pointed out.
- **RemoteTech - SETI Config** (CKAN `SETI-RemoteTech` 1.3.0.1, the user's old setup): 11 stations, all fixed (`UpgradeableMissionControlAntennas = False`). KSC Mission Control gets a 900 Gm omni from the start. Six stations spread round the equator get 9 Mm, and four more get 1 Mm. It also turns signal delay off (`EnableSignalDelay = False`), allows antenna toggling without a connection, and keeps the Standard range model and no multi-antenna bonus. It's skipped with GPP.
- **RA:** 14 stations in its own three classes (`PlanetPacks/Stock.cfg`): launch-site, "NKN" and DSN, the DSN ones being the KSC, Harvester Massif and Crater Rim.

### Planet packs

The most downloaded packs on CKAN (download counts from CKAN's repository data), plus JNSQ and KSRSS, which are popular but not on CKAN:

| Pack | CKAN downloads | Stations | Stock CommNet changes | RT changes |
|---|---|---|---|---|
| Real Solar System | 1.32 M | Its own CommNet station list | | 63 stations, many ranges (some 1.14 × 10¹⁴ m). Mostly played with RealAntennas through RO |
| Outer Planets Mod | 569 k | Stock | Adds a 4th Tracking Station level, DSN 2 T | Raises RT's GigaDish to 800 Gm |
| Promised Worlds | 324 k | Stock | none | none |
| Kcalbeloh System | 304 k | Stock | none | none |
| Galileo's Planet Pack | 262 k | Kerbal Konstructs stations | 88-88 and RA-100 upgrade to 1 T | 8 stations, each RT's 4/30/75 Mm |
| Cosmic Serenity | 217 k | Stock | none | none |
| Sigma Dimensions (rescaler) | 187 k | | Multiplies every antenna's power and the DSN levels by its rescale factor | none |
| RSS-Origin | 158 k | Stock | none | none |
| JNSQ | not on CKAN | Kerbal Konstructs stations (McMurdo, two observatories, …) | Every antenna's power × 4 | 4 stations at 4/30/75 Mm; RT antenna ranges × 4 |
| KSRSS | not on CKAN | Kopernicus `commnetStation` sites | Every antenna's power × 6 | 61 stations: one (Wenchang) at 2 T, the other 60 at 5 Mm |

Two things follow:
- **Stations:** every pack that moves or adds stations does it for stock CommNet (stock's own stations, Kopernicus `City2 { commnetStation = True }`, or Kerbal Konstructs ground stations). Fewer ship an RT list. So DishNet takes its stations from the `CommNetHome`s in the scene, like stock, and doesn't read RT's list.
- **Antenna scaling:** the bigger packs scale antennas. A pack's own `:NEEDS[RemoteTech]` patch for RT's module applies to DishNet's as it is (§6, layers 1 and 2), so JNSQ's × 4 needs nothing from DishNet; a patch of DishNet's own would scale it twice. DishNet ships a per-pack patch (`Patches/PlanetPacks/<Pack>.cfg`) only for packs that scale stock antennas and not RT's: KSRSS × 6, and Sigma Dimensions × its rescale value (read the way Sigma's own patch does, `#$@SigmaDimensions/Rescale$`).

### DishNet's stations (decided 2026-11-27)

- **Which:** every `CommNetHome` in the scene. Their nodes stay stock's; DishNet looks up each one's range by node name (`Stations`), refreshed when the network is created and when the Tracking Station is upgraded. Stock still decides which exist (`CommNetHome.CreateNode`): KSC's always; a permanent home (a Making History launch site, such as the Desert Launch Site) with "Allow other launch sites", whatever the extra-stations setting; the extra stations with "Enable Extra Groundstations". `Stations` lists only those (`Stations.InNetwork`, the same rule), so the target picker and the `stations: N` log line count only stations in the network (2026-11-28; before, every home was listed). A station left out gets no range from DishNet, so the rule must match stock's exactly: a first version that kept only KSC with extra stations off gave the Desert Launch Site, still a stock node, a range of 0, and a vessel above it lost its link (seen in game that day). As a backstop, a home node missing from the list gets the other stations' range, with a warning in the log, rather than none. Two stations never link to each other, as in stock.
- **Mission Control** is the station nearest the space center (the KSC, or a pack's moved one). It's the only one that gets the long range.
- **Ranges (omni, by Tracking Station level):**

  | Level | Mission Control | Every other station |
  |---|---|---|
  | 1 | 4 Mm | 4 Mm |
  | 2 | 75 Mm | 75 Mm |
  | 3 | Deep space (below) | 75 Mm |

  - Level 1 is RT's: low Kerbin orbit, so early probes need line of sight to a station.
  - Level 2 is RT's top value. It covers the Mun (12 Mm) and Minmus (47 Mm) directly.
  - **Level 3, deep space:** `max(250 Gm, 2 × the largest apoapsis of any body orbiting the sun)`, computed at load. That's 250 Gm in stock (Eeloo's apoapsis is 113.6 Gm), and more in OPM or KSRSS without a patch. Under Standard the vessel's own antenna is then the limit, so an 88-88 (40 Gm) or RA-100 (250 Gm) reaches the KSC directly.
  - A pack with a 4th Tracking Station level (OPM) gets the same deep-space value at 3 and 4.
- **Consequence of a single deep-space station:** Kerbin's rotation (about 6 hours) carries the KSC out of sight of anything beyond the Kerbin system for roughly half of each day. Without relays near Kerbin, deep-space contact comes and goes on that cycle, as with RT's single Mission Control. LightLag's estimate (§8) predicts those windows.
- **Played with OPM and MPE (2026-11-29):** OPM 2.2.12 and Minor Planets Expansion v1.1.1 need nothing from DishNet: no antenna scaling, no stations added, and OPM's own `OPM_RemoteTech.cfg` (the GigaDish at 800 Gm) applies through RT's pass. With OPM, MPE puts Soden on a 7.2 Tm, e = 0.841 orbit (apoapsis 13.3 Tm), so Mission Control's deep-space range is 26.5 Tm. Kept as is (decided 2026-11-29): under Standard the vessel's antenna is always the limit, so it only matters under Root, where it lengthens every link home. Ignoring eccentric orbits (Soden, the comet Geito) would give 1.35 Tm from Plock, if Root is ever used. OPM's fourth Tracking Station level (with Custom Barn Kit) counts as level 3.
- **Not checked:** whether Kerbal Konstructs' ground stations (JNSQ, GPP) are `CommNetHome`s that DishNet sees, or need their own hook.

### Control from bases, and the Surface Uplink Array (decided 2026-11-27)

A crewed base can stand in for Mission Control, so probes near it get a short delay. An expensive surface-only part makes a base a ground station of its own.

**How stock does it** (read from the KSP 1.12.5 code and part configs):
- **Control points:** a vessel is a control source when it has a part with `ModuleProbeControlPoint` and at least `minimumCrew` active pilots (crew with the `FullVesselControlSkill` effect) anywhere on the vessel (`CommNetVessel`). With `multiHop = False` it only controls vessels it links to directly (`CommNetwork.IsControlSource`).

  | Part | Pilots | Multi-hop |
  |---|---|---|
  | RC-001S | 1 | No |
  | RC-L01 | 1 | Yes |
  | Mk1-3 pod, Mk2 lander can, Making History 1.5 m lander | 2 | No |
  | MKS Tundra Pioneer (2.5 m and 3.75 m) | 1 | Yes |
  | MKS Duna Pioneer, Duna Logistics Center | 1 | No |
  | MKS Atlas Kerbitat, Farm and Factory (10 m and 20 m) | 1 | Yes |

- **One path, home first:** a vessel has a single `ControlPath` (`CreateControlConnection`). It's the strongest path to a home station (`FindHome`: the KSC or another ground station) whenever there is one. Only when there's none is it the strongest path to any control source (`FindClosestControlSource`), a crewed vessel included. So a probe that can reach Kerbin is always controlled from Kerbin, even with a crewed base next to it.
- **Science needs that path to end at home:** `ModuleDataTransmitter.CanTransmit` needs a signal and `ControlPath.IsLastHopHome()`, which only checks the last node's `isHome` flag (`CommPath`). When it fails, the transmitter refuses with "[part]: Unable to transmit!" and the data stays on board. The transmit bonus is that path's strength (`GetVesselSignalStrength`). So a probe controlled from a base because nothing else is in reach can't transmit science.
- **Homes are assumed to be control sources:** when `FindHome` finds a path, `CreateControlConnection` counts the vessel as connected. A node that's `isHome` but not a control source would still give control.
- **LightLag** measures the delay along `ControlPath`, so today a base only shortens the delay for vessels that can't reach a home station.
- **Traits:** stock Pilots have `FullVesselControlSkill`; Scientists are the only stock trait with `ScienceSkill` (the effect the science lab checks). MKS adds ten traits (Kolonist, Miner, Technician, Mechanic, Biologist, Geologist, Farmer, Medic, Quartermaster, Scout), and none has either effect. Quartermasters ("planet-wide logistics") have USI's `LogisticsSkill`, which USITools also gives Pilots. Biologists have `BotanySkill`, which USITools also gives Scientists.

**What RT does:** `IsRTCommandStation` (the RC-L01, and MKS's colony hub in `MKS_RT2.cfg`) with 6 crew of any trait. Commands come from the nearest command station or Mission Control, by distance.

**Decided:**
1. **Stock's control points stay exactly as they are**, on every part that has one. DishNet counts their pilots and honors `multiHop` the way stock does.
2. **Two paths per vessel:**
   - **`ControlPath`: stock's, unchanged.** It goes home first, so science, the transmit bonus, the signal bar, KerbNet and contracts all work with no patches.
   - **Command path: new.** This is the path commands take, and LightLag measures the delay along it. Under the "Commands from" setting:
     - **Nearest station** (default): the shortest path by distance to any control source, whether a ground station, a crewed control point or an Uplink (`DishNetwork.FindNearestControlSource`, Dijkstra over link lengths, using links with strength above 0). With none in reach it's `ControlPath`. A probe near a crewed base gets the base's delay while still sending its science home.
     - **Home station first:** stock's rule, the same path as `ControlPath`: the KSC or another home station, a staffed science Uplink included.
   - **Signal strength vs delay:** under DishNet, strength only affects the signal bar and the science bonus, and those always use the home path. So commands can go to the nearest station without giving up any strength.
   - **The switch:** a setting in DishNet's settings section. A per-vessel override is possible later; it would act at once (it's a ground-side choice), so `DishNet.cfg` exempts it from LightLag's delay.
3. **Ties:** under the §3 curve many paths are at full strength. DishNet overrides one thing in stock's search (`DishNetwork.FindClosestWhere`, which stock's `FindHome` and `FindClosestControlSource` both call): it still chooses the strongest path, but breaks ties (a relative 1e-9) by total length, so `ControlPath` goes to the nearer of two equally strong stations.
4. **The Surface Uplink Array part** (`DishNetSurfaceUplink`, `ModuleSurfaceUplink`; built in D2, not played in game yet). It uses stock's 88-88 dish at four times the size for now; it needs a model of its own, and its in-game test waits for that:
   - **Range:** a 75 Mm omni, the same as Kerbin's level 2 and 3 stations. That covers Duna to Ike (3.2 Mm apart), Kerbin to Minmus (47 Mm), and from Laythe, Vall (16–70 Mm away) whenever Jool isn't in the way, and Tylo (41–96 Mm) when it's within 75 Mm. Bop and Pol need relays.
   - **Landed or splashed only.** It does nothing in flight.
   - **The switch:** stock's Extend and Retract, as on stock's antennas (its `ModuleDeployableAntenna`). It works while the vessel is landed or splashed, it's extended and it has power; it draws its EC only then. An unloaded vessel uses the state saved when it was last loaded (`IsUplinkOn`) and whether it's landed now.
   - **Two levels of staffing**, both checked on each network update with the Uplink working:
     - **Command station, 3 pilots:** the vessel becomes a multi-hop control source. Probes can be flown from it, and under "Nearest station" their delay is measured to it. Science still has to reach a home station, through the Uplink as a relay or otherwise.
     - **Science station, 3 pilots plus 1 scientist:** the vessel is also `isHome`. Stock's own `CanTransmit` check then accepts it, so science sent to it counts as received, with no patch. Stock's home-first rule routes nearby probes to it, so their commands come from it under either "Commands from" setting.
     - **Scientists need the pilots:** a home has to be a control source too (stock connects anything that reaches a home), so a scientist alone does nothing.
     - **With fewer than 3 pilots** it's just a big relay.
     - **Not checked:** whether the Uplink's own vessel can transmit its science to itself, since its node is the home. Its crew have local control either way.
   - **Expensive:** 8 t, 150,000 funds, 5 EC/s, on `experimentalElectrics` (1,000 science), or with the Community Tech Tree on `specializedCommandCenters` (also 1,000), CTT's node for big command parts (`Patches/CommunityTechTree.cfg`). For scale, the RA-100 costs 3,000 and MKS's 3.75 m Tundra PDU 101,250.
   - **Who counts:** crew who aren't inactive, with any effect in the module's comma-separated lists (`PilotEffects`, `ScienceEffects`). The defaults are `FullVesselControlSkill` (Pilots) and `ScienceSkill` (Scientists). A patch for MKS (`Patches/MKS.cfg`, `:NEEDS[KolonyTools]`) adds `LogisticsSkill`, so Quartermasters count as pilots, and `BotanySkill`, so Biologists count as scientists. The numbers stay 3 and 1. Each kerbal counts once; one with both kinds of effect fills whichever is short, pilots first.
   - **Model:** stock's Communotron 88-88 at four times the size, with its deploy animation, and no new art. (Breaking Ground's HG-48 was the first idea, but it has no attach nodes and isn't always installed.)
   - **Map view** (with the rest of the Uplink, at the end; decided 2026-11-29): a staffed Uplink shows with the ground-station icon.
   - **Science:** the part has its own `ModuleDishNetTransmitter`, which may send while the Uplink works.
5. **What each option gives:**

   | Setup | Controls probes | Science home | Range |
   |---|---|---|---|
   | Mk1-3 pod with 2 pilots | Directly linked only | No | The vessel's antennas |
   | RC-L01 or Tundra Pioneer with 1 pilot | Through relays | No | The vessel's antennas |
| An RT command station (`IsRTCommandStation`) with 2 pilots | Through relays | No | The vessel's antennas |
   | Uplink with 3 pilots, landed | Through relays | No | 75 Mm omni |
   | Uplink with 3 pilots and 1 scientist, landed | Through relays | Yes, it's a station | 75 Mm omni |

**Example:** a probe at Ike, controlled from a crewed Duna base, has a delay of about 0.01 s (3.2 Mm). Through the KSC it would be 23 s to 115 s (Kerbin to Duna, 7 to 34 Gm).

## 8. LightLag

- **Delay along the command path (done in D0):** `LightLagAPI.SetCommandPathProvider(Func<Vessel, CommPath>)`. LightLag's delay and its flight computer's hop list follow the provider's path, or `ControlPath` when there's none or it returns null. DishNet registers `DishNetVessel.CommandPath` by reflection when its scenario starts (`Integration/LightLagHook.cs`); with an older LightLag it logs a warning and LightLag measures along `ControlPath`. Under "Home station first" it's the same path. The queue doesn't change.
- **Next-contact estimate (built in D4):** `LightLagAPI.SetLinkModelProvider(antennas, pairRange)`. LightLag's `ContactPredictor` covers a network whose replacement gives its link model, and stock's own `CommNetwork` otherwise. DishNet registers two functions by reflection (`Integration/LightLagHook.cs`), both over the last rebuild's state (`DishNetwork.LinkModel` and `ModelRange`):
  - `antennas(node)`: a vessel's omni (with the several-omnis bonus) and each working dish's range, cone and target, or a ground station's range as its omni; every node relays. A dish's target is a vessel id, a station name or a body name: a network dish names the member it aims at now (none when it can't link to any) and lists every member as `member`, so LightLag lets it re-aim at whichever it can link to then (fixed 2026-11-30: behind a moon the dish had no aim, so the estimate never saw the relays come back); an active-vessel dish names the focused vessel now. Other nodes are left out.
  - `pairRange(omniA, dishA, omniB, dishB)`: `BestRange` (§3, step 3), with the range model, the clamps and the multiplier.
  LightLag moves the nodes and bodies forward and does the rest: at each moment, each end's longest dish that sees the other (the target, or inside the cone around where the target is then), the pair's range from `pairRange`, then stock's occlusion and path rules. Its steps also stop short of a cone edge, so a cone sweeping past a relay isn't skipped. A network dish sees any member it can link to (in range with that dish, in sight), as `AimNetworkDishes` would pick one; it isn't held to one member, a small over-estimate when its cone would also have covered another node. **Not modelled:** plasma, and power or antennas changing. With an older LightLag (no `SetLinkModelProvider`) DishNet logs a warning and the estimate stays off. RA's adapter could give the same hook, if RA is ever back.
- **No API versioning** (decided 2026-11-27): the hooks are additions, and LightLagMechJeb uses only calls that stay as they are. DishNet's CKAN relation names the first LightLag release that has the hook it needs.
- **Rules file:** `GameData/LightLag/Rules/DishNet.cfg` with the target picker's `LIGHTLAG_WINDOW` node, and a `LIGHTLAG_EXEMPTIONS` entry for the part-menu target button once it opens the picker (opening it isn't a command). The "Network:" button needs no entry: it has RT's `skip_control` category (§4).
- **CKAN:** LightLag's `ckan/metadata.json` recommends DishNet (and suggests RealAntennas); DishNet recommends LightLag in return (§10).

LightLagMechJeb needs no change: it uses only `LightLagAPI`, never `RemoteTech.API`.

## 9. Contracts (decided 2026-11-27)

The goal is network-building contracts, coverage percentages among them, and compatibility with other packs that expect RT. The RemoteTech contract pack itself isn't a target.

### Who uses Contract Configurator's RT types

`CC_RemoteTech` ships inside Contract Configurator and loads only with RT 1.7 or later (§6). Packs that use its types or switch on RT (GitHub code search, 2026-11-27):

| Pack | What it uses under RT | Notes |
|---|---|---|
| CleverSat (stock-scale satellite contracts) | `CelestialBodyCoverage` requirement, at least 50% of the target body | Loads on DishNet's type (played 2026-11-29). Not in DishNet's plan (decided 2026-11-29): unmaintained since 2019, and stock's satellite contracts cover the same ground better (new, moved and network satellites) |
| Tourism (hotel contracts) | `AntennaPart` with `partModule = ModuleRTAntenna` | Works with §6 layer 1; needs no type (its RT patches apply and it loads, 2026-11-29) |
| Tourism Overhaul (hotel contracts) | `PartValidation` with `partModule = ModuleDataTransmitter`, no RT patch | Matches `ModuleDishNetTransmitter`: Contract Configurator's `PartHasModule` also accepts a module whose base class name matches (checked in its source, 2026-11-29). Installed in the play install, not yet played |
| Real Career (a replacement for stock's contracts), LRTR and an RP-0 fork (both RSS, RP-1-style) | `KSCConnectivity`, `VesselConnectivity` | Work with DishNet's types of the same name |
| RemoteTech contract pack | All of them | Not a target |
| CommNet Relays | Contract Configurator's own CommNet `HasAntenna` (antenna power) | Not RT-specific; broken under RA, which zeroes antenna power |
| Constellations (satellite and relay constellations, replaces stock's satellite contracts) | Contract Configurator's own `HasAntenna` (`antennaType = RELAY`, `minAntennaPower`) | Not used (checked 2026-11-29): DishNet's transmitters on RT parts are `DIRECT` at 500,000 power, so its relay contracts can't be met with them |
| Stock satellite and part contracts | The "Antenna" contract objective module | |

**How Contract Configurator registers types** (`ContractConfigurator.cs`):
- **Naming:** a type's name is its class name without "Factory" (parameters) or "Requirement" (requirements).
- **Parameters** (`ParameterFactory.Register`): a type from another assembly replaces Contract Configurator's own type of the same name; two outside assemblies with one name is an error. That's how `HasAntenna` gets replaced.
- **Requirements** (`ContractRequirement.Register`): any duplicate name is an error, and the first one registered wins. None of DishNet's requirement names is one of Contract Configurator's own (checked against its `Requirement/` folder).
- `CC_RemoteTech` won't load, so DishNet can register RT's names.

### DishNet's Contract Configurator types

**`DishNet.Contracts.dll`** (`src/DishNet.Contracts`), in DishNet's `Plugins` folder, with `KSPAssemblyDependency("ContractConfigurator", 2, 0)` so it loads only when Contract Configurator is installed. It's adapted from `CC_RemoteTech` (about 1,500 lines), with RT's type names and keys:

| Type | Kind | DishNet's check |
|---|---|---|
| `KSCConnectivity` | parameter | the vessel's node has a path home: a search from the home nodes, redone once per network rebuild |
| `VesselConnectivity` | parameter | a direct link between the vessel and a named vessel |
| `SignalDelay` | parameter | the command path's length ÷ c, the delay LightLag applies to that path. RT measures to the KSC; DishNet keeps the command path on purpose, so it matches what the player feels |
| `HasAntenna` | parameter | Both syntaxes. RT's (`antennaType` Omni or Dish, `minRange`, `maxRange`, `targetBody`, `activeVessel`) reads `ModuleRTAntenna`. Contract Configurator's own (`antennaType` RELAY, TRANSMIT or EITHER, `minAntennaPower`) reads stock's antenna power, as before |
| `CelestialBodyCoverage` | parameter and requirement | below |
| `ActiveVesselRange` | requirement | as RT |
| `CommandStation` (new) | parameter | the vessel is a multi-hop control source: a stock control point, an RT command station or a staffed Uplink. Used with Contract Configurator's own situation checks for landed, splashed or orbiting |
| `ScienceStation` (new) | parameter | the vessel is a staffed Uplink with its scientist (`isHome`) |
| `ControlledFrom` (new) | parameter | the given vessel or station is the vessel's nearest command source, the one "Commands from: Nearest station" would pick, whatever the setting is. Otherwise a player with "Home station first" could never complete it |
| `RelayHops` (new) | parameter | the vessel's path home has at least `minHops` links, so it goes through a relay |
| `DishRangeUnlocked` (new) | requirement | an unlocked part has a dish with at least `minRange`, whatever the part or mod |
| `IsStar()` (new) | expression method on a body | KSP's `CelestialBody.isStar`. Contract Configurator only treats its first body as the sun (`IsSun()`), so a planet pack's second star would otherwise count as a planet. Registered through `ExpressionParser.RegisterMethod`, which is public |
| `CompletedContract("type")` (new) | expression method on a body | a contract of that type with this body as its target was completed. Contract Configurator's `CompleteContract` requirement counts every body together, so per-body chains use this in their body lists |
| `NearestChild()` (new) | expression method on a body | the body orbiting it with the smallest semi-major axis (Contract Configurator's lists have no minimum) |
| `DishCanReach()` (new) | expression method on a body | an unlocked dish (as `DishRangeUnlocked`) reaches the body from the home world at their farthest: the orbits' apoapses (from each parent's center) summed from each body up to the one they both orbit |

**`RemoteTechCoverage()`:** this expression is in Contract Configurator's core, not in `CC_RemoteTech`. It reads `CC_RemoteTech`'s tracker and returns 1.0 when RT isn't there, so DishNet can't take it over. Packs using it see full coverage. DishNet's pack uses the `CelestialBodyCoverage` requirement instead.

**Stock contracts and Contract Configurator's own `HasAntenna` keep working:**
- `DishNetVessel` leaves stock's `antennaRelay` and `antennaTransmit` power as stock computes them from `ModuleDataTransmitter`, where RA zeroes them. DishNet's links ignore those values (§3).
- `ModuleRTAntenna` implements the "Antenna" contract objective, as RT's does.

### Coverage

- **RT's method** (`RemoteTechProgressTracker`, `RA_CONTRACTS_FEASIBILITY.md` §5):
  - 20 points within ±45° latitude, at 10 km.
  - One point checked every 20 physics frames, round robin over every body.
  - A fake satellite with an infinite omni at the point, then RT's path-finder to a ground station.
  - The result moves in 5% steps and is a rolling snapshot, each point from a different moment.
- **DishNet's method:** the link rule is DishNet's own (§3), so a point is tested directly, without adding a node to the network.
  - **Covered:** some node with a path home (`IsConnectedHome`, or a station) reaches the point. That means in range of one of its omnis, or of a dish whose target's cone contains the point, with line of sight. Dishes targeting the active vessel count, as in RT (decided 2026-11-27: kept).
  - **Uncrewed only** (`uncrewedOnly`, decided 2026-11-27): the vessel covering the point and every relay on its path home have no crew. Ground stations, including a staffed Uplink, still count as home. It's one more filter on the same pass, so both results are kept. Off by default, which is RT's meaning for other packs such as CleverSat; DishNet's own pack turns it on everywhere.
  - **The point's own antenna:** none by default (RT's meaning: what the network reaches). A contract can set `terminalRange` for a stricter Standard-model check: a distance, or `terminalPart` (a part name, such as `longAntenna`, the Communotron 16) to use that part's configured omni range, so it follows a planet pack's antenna scaling.
  - **Points:** a Fibonacci lattice of 64 points over the whole body, poles included. The altitude is per body, 10 km by default.
  - **Timing:** a whole body is checked at one instant, when a contract asks for it: an active contract's result is reused for up to 5 s, an offer's requirement for up to 60 s. Results are saved in the `DishNetCoverage` `ScenarioModule`.
  - `minCoverage` and `maxCoverage` work as in RT, so a contract can be offered only while coverage is poor.
  - **How much one relay covers:** a point at 10 km has a horizon of its own, about 10° of arc on Kerbin, so a relay sees points out to its own horizon angle plus that. At full-radius occlusion, a relay at 1,087 km covers about 42% of Kerbin's points and one at 187 km about 20%; a ground station covers about 1% (measured 2026-11-29). With `debug = true`, each coverage pass logs its count, the occluder radius used for the body and each node's points.

### DishNet's own pack (shape decided 2026-11-27)

`GameData/DishNet/Contracts/`, one file per contract type plus `DishNet.cfg` with the group, with designs written fresh. Contract Configurator reads contract configs wherever they are under `GameData`, and without it the files are inert. The group's agent is Contract Configurator's own Satellites agency, so the pack needs no logo of its own.

**Shape:**
- **Milestone chains:** one-time contracts (`maxCompletions = 1`), each offered after the one before it (`CompleteContract`).
- **Repeatables:** Remote operations only, one at a time per body (decided 2026-11-27: Restore coverage dropped, since switching relays off and on would farm it).
- **Coverage in two tiers:**
  - **Reach:** a point counts if the network reaches it at all (RT's meaning).
  - **Lander:** a point counts only if a Communotron 16 there could link to the network (`terminalPart = longAntenna`: 2.5 Mm in stock, 10 Mm with JNSQ's patch, 15 Mm with KSRSS's). Under the Standard model that means a relay within that range of the point, so lower orbits and more satellites.
  - A body's chain has one reach stage, then one lander stage, so a network gets upgraded over time (decided 2026-11-27: no 50% step).
  - **What the difference means:** a reach point counts if some home-connected antenna's range covers it, whatever is on the ground. A lander point also needs the link to close with a Communotron 16 at the point (stock figures from here on: 2.5 Mm). Under the Standard model a link's range is the shorter of the two ends, so every point has to be within 2.5 Mm of a relay that can see it. To cover a lander anywhere on its visible face, a relay has to orbit below about 2.3 Mm over the Mun, 2.2 Mm over Duna and 2.05 Mm over Laythe (from (R + h)² ≤ 2.5² + R²). These figures use the body's true radius. Stock occlusion, which DishNet's links use (§3), shrinks a body to 0.9 of its radius in vacuum (0.75 with an atmosphere) with the difficulty settings' default occlusion multipliers, so relays see a little past the true horizon and the limits come out somewhat higher. Each relay then sees less of the body, so it takes more of them. If every relay that covers the body does it with antennas of 2.5 Mm or less, the two tiers are the same and the network passes both at once.
- **Hold times:** a network condition has to hold without a break (Contract Configurator's `Duration`) for one rotation of the body, between 6 hours and 10 Kerbin days (21,600 to 216,000 s). Coverage points turn with the body, so a full rotation tests every longitude. For example: Kerbin 6 h, Minmus about 1.9 days, Duna about 3, the Mun about 6.4, Moho capped at 10. Station contracts and interplanetary relays hold for 1 day (decided 2026-11-27). First relay and Moon dish complete at once.
  - **Short dips don't count** (decided 2026-11-27): 95% of 64 points is 61, so one point dropping out for a moment would restart the hold. DishNet's parameters report a failure only after it has lasted 60 s of game time.
- **Rewards:** stock's own numbers (`Contracts.cfg`). Funds are multiplied by the target body's multiplier (`@targetBody.Multiplier()`, stock's contract destination weight, which is the body's recovery value); reputation isn't, as in stock. Science rewards are 0, as for stock satellites.
  - **How Contract Configurator pays** (`ConfiguredContract.cs`): it passes its rewards to stock's `SetFunds`, `SetReputation` and `SetScience`. Stock then multiplies them by the contract's prestige (1, 1.25 or 1.5 for trivial, significant and exceptional, from `GameVariables`) and by the difficulty's gain settings, as for its own contracts. A milestone is offered at whichever prestige the contract system rolls, so the table's numbers are the trivial ones.
  - By default it also hands over the target body, and stock then multiplies funds, reputation and science by the body's weight. DishNet's group sets `useTargetBodyForReward = false` and multiplies funds itself, so reputation isn't scaled and the weight isn't applied twice.
  - **Body weights** (stock `RecoveryValue`, read from the game's `sharedassets9.assets`, 2026-11-27): Kerbin 1, the Mun 2, Minmus 2.5, Duna, Ike and Eve 5, Gilly, Dres and Jool 6, Moho 7, Laythe, Vall, Tylo, Bop and Pol 8, Eeloo 10 (the sun 4). A planet pack (Kopernicus) can change them.
  - **Satellite base:** 16,000 advance, 41,000 on completion, 10 reputation. At the home world, funds are doubled and reputation is × 1.25, as stock does.
  - **Outpost base:** 36,000 advance, 91,000 on completion, 21 reputation.

**Milestone chains:**

| Contract | Offered after | Completes when | Reward |
|---|---|---|---|
| First relay | Start | An uncrewed probe has `KSCConnectivity` with `RelayHops` of at least 2, through uncrewed relays | Satellite × 1 |
| Home network | First relay | Reach coverage of the home world (`HomeWorld()`; Kerbin in stock) of at least 95%, held | Satellite × 1.5 |
| Moon dish | First relay; the home world has a moon (`HomeWorld().Children()`); and a dish that reaches the nearest one unlocked (`DishRangeUnlocked`, `minRange` = `NearestChild()`'s apoapsis plus the home world's radius: the Mun's 12.6 Mm in stock, so any DishNet dish passes) | An uncrewed vessel in the home world's sphere of influence, connected home, with a dish aimed at one of its moons (`HasAntenna`) | Satellite × 0.5 |
| *Body* network | Home network, and orbiting the body (`HaveOrbited`) | Reach coverage of at least 95%, held | Satellite × 2 |
| *Body* lander network | *Body* network, and the body has a surface (`HasSurface()`, so not Jool) | Lander coverage of at least 95%, held | Satellite × 2 |
| Interplanetary relay, *planet* | Home network, and a dish that reaches the planet unlocked (`DishCanReach()`: the home world's apoapsis + the planet's) | An uncrewed vessel in the home world's sphere of influence, connected home, with a dish aimed at the planet, and an uncrewed vessel in the planet's sphere of influence connected home, held for 1 day | Satellite × 1.5 |
| Remote command, *body* | *Body* network | A `CommandStation` landed or splashed on the body, or in orbit in its sphere of influence (decided 2026-11-27, so Jool gets one too), and a probe in the body's sphere of influence `ControlledFrom` it, held | Outpost × 1 |
| Science station, *body* | Remote command on that body, the body has a surface (`HasSurface()`), and the Uplink unlocked (`PartUnlocked`) | A `ScienceStation` landed or splashed on the body, held | Outpost × 1.5 |

**Per-body chains:** each per-body contract picks its body in a `DATA` node, at random from a list of the bodies it's open for (`AllBodies().Where(...)`, with `CompletedContract` for the stage before and against repeating this one), with `uniquenessCheck = CONTRACT_ACTIVE` so one body has one offer or contract of a type at a time. An empty list means no offer. Remote command's station group has no hold of its own: it defines its vessel as soon as it's met, and the probe's day starts from there.

Every coverage contract uses `uncrewedOnly`. *Body* runs over every body except stars and the home world, as each is reached; *planet* over every body orbiting the sun (`Sun()`) except stars and the home world. The interplanetary relays replace the single deep-space link, and their dish-range gate replaces its Tracking Station gate. Every body chain needs the home network done (decided 2026-11-27); RT's pack instead needs Kerbin at least 70% covered. The Uplink's price (150,000) is covered by Science station once the body multiplier applies.

**Repeatables:**

| Contract | Offered while | Completes when | Reward |
|---|---|---|---|
| Remote operations, *body* | Remote command on that body is done, and the body isn't the home world or one of its moons | A probe in the body's sphere of influence `ControlledFrom` a station there, with `SignalDelay` under 1 s | Satellite × 0.5 |

### Planet packs (decided 2026-11-27)

The pack names no body and no stock part range, so a Kopernicus pack works without a patch:
- **Bodies:** `HomeWorld()`, `Sun()`, `Children()`, `HasSurface()` and DishNet's `IsStar()` pick them, and the chains follow the player's progress (`HaveOrbited`).
- **Rewards:** `Multiplier()` reads each body's recovery value from the pack's config.
- **Hold times:** `RotationalPeriod()`, clamped as above.
- **Dish gates:** `DishRangeUnlocked` compares against the pack's real orbits, so a bigger system needs longer dishes. A body no dish can reach, such as another star's planets, is never offered.
- **Lander antenna:** `terminalPart = longAntenna` reads the Communotron 16's range after the pack's patches (§7, planet packs).
- **The stock figures in this section** (altitudes, hold times, body weights, the reward comparison) are examples only.

### Compared with the RemoteTech contract pack

The RT pack (`src/ContractPack-RemoteTech`, last changed 2018) has 11 contract types. Each can be completed once. Funds on completion are 3 × the advance, and no reward depends on the body.

| RT contract | Target | Completes when | Offered when | Hold | Advance / completion / reputation |
|---|---|---|---|---|---|
| Kerbin network, 3 satellites | Kerbin | 3 named satellites, each connected home and linked to the one before; circular (e ≤ 0.004), equatorial (≤ 1°), periapsis at least Kerbin's radius (600 km) | Kerbin coverage ≤ 60%; antenna and generator parts unlocked; not taken with the 4-satellite one | 2 days | 60,000 / 180,000 / 10 |
| Kerbin network, 4 satellites | Kerbin | The same with 4 satellites, periapsis at least 0.414 × the radius (249 km) | As above | 2 days | 80,000 / 240,000 / 13 |
| Moon dish | Kerbin | An orbiting vessel, connected home, with a dish aimed at one of Kerbin's moons | Generator unlocked | None | 5,000 / 15,000 / 1 |
| Moon network | The Mun, Minmus | 95% coverage | Kerbin coverage ≥ 70%, the moon's ≤ 70%; the active vessel in range of Kerbin (`ActiveVesselRange`) | 3 days | 40,000 / 120,000 / 2 |
| Inner-planet satellite | Kerbin | One vessel, connected home, with dishes aimed at each inner planet (Moho, Eve, Duna) | One of them ≤ 20% covered; the 88-88 dish unlocked | 4 days | 55,000 / 165,000 / 10 |
| Outer-planet satellite | Kerbin | The same for the outer planets (Dres, Jool, Eeloo) | GigaDish unlocked | 4 days | 100,000 / 300,000 / 15 |
| Every-planet satellite | Kerbin | Two vessels with dishes aimed at every planet, one in keostationary orbit above the KSC | A planet ≤ 20% covered; GigaDish unlocked | 7 days | 210,000 / 630,000 / 10 |
| Inner-planet network | Moho, Eve, Duna | 95% coverage | Kerbin ≥ 70%, the planet ≤ 70%; 88-88 unlocked | 7 days | 70,000 / 210,000 / 1 |
| Outer-planet network | Dres, Eeloo | 95% coverage | As above; GigaDish unlocked | 7 days | 70,000 / 210,000 / 1 |
| Gas-giant network | Jool | 95% coverage of every one of its moons | Kerbin ≥ 70%; GigaDish unlocked | 7 days | 25,005 / 75,015 / 2 (the advance adds the moon count, not a multiple of it, which looks like a bug) |
| Moon network, other planets | Ike, Gilly | 95% coverage | Kerbin ≥ 70%, the parent ≥ 70%, the moon ≤ 70% | 7 days | 70,000 / 210,000 / 1 |

**Reward comparison**, at trivial prestige with stock's body weights (above: the Mun 2, Duna 5, Laythe 8):

| Goal | RT pack | DishNet (§9 table) |
|---|---|---|
| Kerbin network (DishNet's Home network) | 60,000 / 180,000 / 10 | 48,000 / 123,000 / 19 |
| The Mun at 95% | 40,000 / 120,000 / 2 | 64,000 / 164,000 / 20 (plus the lander stage) |
| Duna at 95% | 70,000 / 210,000 / 1 | 160,000 / 410,000 / 20 |
| Laythe at 95% | Part of Jool's 25,005 / 75,015 / 2 | 256,000 / 656,000 / 20 |

**What the RT pack has that DishNet's list doesn't:**
1. **Set constellations:** named satellites in circular equatorial orbits (3 or 4 around Kerbin, keostationary). DishNet's list only asks for coverage, so any constellation counts.
2. **Dish-aiming contracts:** a dish aimed at a moon, and relay satellites with a dish at each inner, outer or every planet. This is the interplanetary backbone. DishNet now has Moon dish and one interplanetary relay per planet (below).
3. **Gating on the home network:** every RT body contract needs Kerbin at least 70% covered (and the parent planet, for moons).
4. **Gating on parts:** the 88-88 dish for inner planets, the GigaDish for outer ones.

**What DishNet's list has that the RT pack doesn't:** a lander tier per body, command and science stations, short-delay operations, the relay-hop first contract, and rewards that follow stock's per-body scaling.

**Added** (decided 2026-11-27):
- **Moon dish** (early, from RT): a Kerbin orbiter with a dish aimed at the Mun or Minmus, before the moon chains.
- **Interplanetary relay, per planet:** a dish aimed at the planet from the home world's sphere of influence, and a vessel at the planet connected home. It replaces the single deep-space link and is gated on a dish with enough range being unlocked, judged by range rather than part name so it works with any antenna mod.
- **Home network first:** body chains need the home network done.
- **Not added: set constellations.** Coverage already proves the network works. They could come back as an optional "named ring" contract.

**Needs:** Contract Configurator in the set (installed 2026-11-29 on both machines; SCANsat recommends it too).

## 10. Repo and build

- **Repo:** `MinmusMachineWorks/DishNet`, laid out like LightLag (one solution, `GameData/DishNet/`, `ckan/metadata.json`, the shared `release-mod.yml`).
- **Dependencies:** ModuleManager; ToolbarControl (CKAN `ToolbarController`, which brings ClickThroughBlocker) for the target picker's toolbar button on stock's toolbar or Blizzy's (decided 2026-11-28, asked for that day); Harmony2 only if a patch turns out to be needed.
- **Recommends:** LightLag (decided 2026-11-27), at least 0.1.0, LightLag's first release, which has the command-path hook (§8). Not a dependency: DishNet works without it, and the `SignalDelay` contract measures the path itself (§9).
- **Suggests:** Contract Configurator, for DishNet's contract pack (§9). The build of `DishNet.Contracts.dll` references it from the KSP install.
- **Conflicts:** RealAntennas, RemoteTech, CommNet Constellation.
- **Docs:** `AGENTS.md`, `README.md`, `docs/DESIGN.md` from the start, with LightLag's Rule #1.
- **Tests:** an in-game harness like LightLag's: a link appears and drops at the expected distances, a cone sees and stops seeing a target, target changes are delayed and saved under LightLag.

## 11. Milestones

1. **D0, omnis** (done 2026-11-27, run in game): the CommNet replacement and `ModuleRTAntenna` with omnis only (RT's module names, §6 layer 1), using RT's stock configs, including the constant EC draw, the probe cores' `unmannedTech` gate, the Standard range model, and the ground stations from §7 (Mission Control's deep-space range included), stock's control points, and the command path with the "Commands from" setting (§7), plus LightLag's command-path hook (§8). Probes connect to KSC by RT's ranges. LightLag works on it.
2. **D1, dishes** (done 2026-11-27, run in game: an HG-5 aimed at Kerbin held the link out to about 16 Mm with the Communotron 16 retracted): dish ranges, cones and the four targets, set from a part-menu button. Range model settings.
3. **D2, configs for the set** (code done 2026-11-27, builds; not run in game): turning on every `NEEDS[RemoteTech]` patch with the transmitter restore (§6 layer 2), patch files for mods without RT support, the generic probe rule, and the fallback with its log line. USI_RadioScience gets its own patch. The Surface Uplink Array and its MKS patch (§7). Then the HG-48's dish on its central station (§6), and network targets (§4), both played in game 2026-11-28. The Uplink's test waits for its own part model; everything about the Uplink, its map icon (from D3) included, is done together at the end (decided 2026-11-29).
4. **D3, map view** (link lines, dish cones and target lines, and the rebuild cap built 2026-11-28 and played; the record of which antennas carry each link (§3) built that day; the map options built and played that day; the target picker built and played 2026-11-28 and 29, all but the map hover and link hints, put off to the end): DishNet's own link lines, drawn with pooled renderers as RA's `RACommNetUI` does, in place of stock's (which flicker, §13); cones and dish-to-target lines. The staffed Uplink's ground-station icon moved to the Uplink's own work at the end (D2, decided 2026-11-29). A cap on how often stock's timer rebuilds the network in high time warp (about one rebuild per frame from 1,000×, §13 "Performance"), weighed against links lagging further behind in game time. Then the target picker window (§4), with the retarget warning; its map highlight is put off to the end (2026-11-28, possibly not needed).
5. **D4, LightLag estimate** (done 2026-11-29, played in game): the link-model hook in `LightLagAPI` (`SetLinkModelProvider`), DishNet's link model registered, the estimate on for DishNet's network (§8).
6. **D5, planet packs:** per-pack antenna scaling patches (KSRSS, Sigma Dimensions; JNSQ's own RT patch already applies) and the Kerbal Konstructs station check.
7. **D6, contracts** (code and pack done 2026-11-29; every type loads in game, First relay played, with CleverSat and Tourism loading on DishNet's types; stock's satellite contracts stay, CleverSat isn't used): `DishNet.Contracts.dll` (§9) with coverage, then DishNet's pack in `GameData/DishNet/Contracts/`. Still to play: the rest of the pack.

## 12. Your picks

All decided on 2026-11-27.

1. **Antenna power:** decided (2026-11-27): RT's constant EC draw while an antenna is on (for example 0.13 EC/s for a Communotron 16, 0.55 for an HG-5).
2. **Breaking in flight:** decided: stock's wind breakage and EVA repair, not RT's `MaxQ` rip-off (§2). Changed 2026-11-27 from "as RT does it": RT's swap to `ModuleAnimateGeneric` stops a hair short of open, which broke stock's transmitter check, and loses stock's fairing check and repair. Keeping stock's module fixes all three with less code.
3. **Ground stations:** decided (2026-11-27): §7. The scene's stations; Mission Control 4 Mm / 75 Mm / deep space by Tracking Station level, every other station 4 Mm / 75 Mm / 75 Mm. SETI's fixed ring of stations was considered and not used.
4. **Relaying:** decided (2026-11-27): every antenna relays, as in RT.
5. **Range model default:** decided: Standard.
6. **Probe core omni:** decided: behind `unmannedTech`, as in RT.
7. **Name:** decided: DishNet.
8. **Strength curve:** decided: 1 to a quarter of R, then `1 − u³` down to 0 at R (§3).
9. **Dish targeting:** decided (2026-11-27): RT-style. A dish keeps the target you set; there's no automatic mode. Bases use omnis, and relays aim a dish at the body they orbit (§4). Revised the same day: a dish can also target a network, a group of vessels you name, and then aims at one member at a time, keeping it while it can link unless another is much nearer (revised 2026-11-28, §4).
10. **Stock control points:** decided (2026-11-27): kept as stock on every part, pilots only, `multiHop` honored.
11. **Commands from:** decided (2026-11-27): a command path separate from stock's `ControlPath`, with "Nearest station" as the default and "Home station first" (named "Mission Control first" until 2026-11-27, when a staffed Uplink became a home station too) as the alternative. A setting now; a per-vessel override later if wanted.
12. **Surface Uplink Array:** decided (2026-11-27): surface only, expensive. 3 pilots make it a command station; 3 pilots plus 1 scientist make it a science station too, through stock's `isHome` check. Numbers: 75 Mm, 8 t, 150,000 funds, 5 EC/s, `experimentalElectrics`.
13. **MKS crew:** decided (2026-11-27): Quartermasters (`LogisticsSkill`) count as pilots and Biologists (`BotanySkill`) as scientists, through a `:NEEDS[KolonyTools]` patch.
14. **RT command stations** (`IsRTCommandStation` in other mods' patches): decided (2026-11-27): a multi-hop control point needing `RTCommandMinCrew` ÷ 3 pilots, rounded up, minimum 1 (2 pilots for RT's default of 6) (§6).
15. **Using mods' RT support:** decided (2026-11-27): layer 1 (RT's module names) in D0, layer 2 (`NEEDS[RemoteTech]` met, transmitters restored) in D2; layer 3, the API stand-in, later and only if a mod in the set needs it (kOS is the likely one).
16. **Contracts:** decided (2026-11-27): §9. Milestone chains plus repeatables; one reach stage then one lander stage per body; conditions held for a body's rotation; stock's satellite and outpost rewards; Moon dish, an interplanetary relay per planet, and the home network first; no body or stock part range named, so planet packs work unpatched; Remote command also accepts an orbiting station. `DishNet.Contracts.dll` with RT's Contract Configurator type names plus five new types and an `IsStar()` method; coverage by DishNet's own link test on a 64-point lattice; Contract Configurator added to the set. Milestone D6.

## 13. Risks

- **Performance:** stock rebuilds the network every 5 s in flight and every 0.5 s on rails (time warp), and whenever something queues one. DishNet queues one when the player changes a dish's target, opens or closes a dish, or changes a vessel's network (`DishNetNetwork.Changed`; asked for 2026-11-28), so the map and control follow the change on the next frame, not up to 5 s later. A pick delayed by LightLag queues it when the command arrives. everything DishNet does per link happens inside that rebuild, not per frame. The link check is over every pair of nodes, as stock's is, with range tested before stock's line-of-sight test, but in DishNet's own loop (`DishNetwork.UpdateNetwork` over `LinkPair`) rather than stock's virtual call per pair. Each rebuild first copies, once per node, its position, distance offset, omni and longest dish into flat arrays, and per dish its range, cone, direct target (a network dish's is the member it's aimed at) and the unit direction to its cone's center (`DishNetwork.PrepareNodes`). A pair farther apart than the range model gives the two ends' omnis and longest dishes is ruled out before any dish is checked, the cone test needs no square root, and a pair that doesn't link looks its old link up only if it had one (marked once per rebuild from stock's link list), not with two dictionary lookups as stock's `Disconnect` does. The line-of-sight test gives stock's answer (`CommNetwork.TestOcclusion`) more cheaply: the bodies' positions and outer radii are copied once per rebuild, and a body gets stock's exact ellipsoid `Raycast` only if the line between the two ends passes within its outer radius. Rebuilds reuse their lists and sets, so they make no garbage of their own. In high warp stock's timer starts a rebuild about once a frame (measured below), so DishNet lets the timer start one at most every `minRebuildSeconds` of real time (DishNet.cfg, default 0.1 s, about 10 a second; 0 is stock's timer). Rebuilds that are asked for or that new nodes need aren't held. The cost is that links lag further behind in game time in high warp: at 10,000×, up to about 1,000 s of game time between rebuilds, against about 300 s with stock's timer at 30 frames a second. Per frame there's only each loaded antenna's deploy-state check and, per physics tick, its EC draw (as in RT). With `debug = true` in DishNet.cfg (off by default), `RebuildStats` logs what rebuilds cost every `statsSeconds` (default 60; 0 is off): rebuild count, nodes, pairs, network dishes, sight tests, and milliseconds per rebuild for antennas, aims, links and control, with DishNet's command-path search on its own. It also counts what started each rebuild (stock's timer, a request, new nodes, or other code such as a path search finding the network dirty) and the highest warp in the window.
  - **Measured 2026-11-28** (the PC, a generated save with 105 vessels, 108 nodes, 5,778 pairs, 21 network dishes): about 1.75 ms per rebuild in steady flight before the link loop was reworked, of which links 1.3 ms (about 700 sight tests); after it, about 1.55 ms, of which links 1.1 ms (about 1,100 sight tests taking 0.26 ms; the rest is the arithmetic of some 5,000 pairs not ruled out by reach, about 170 ns each), control 0.33 ms (DishNet's command paths 0.03 ms of it; the rest is stock's own control-path search), antennas 0.04 ms, aims 0.03 ms. The first minute after loading averaged 7 ms with one 37 ms rebuild (every unloaded vessel read once). Rebuilds by warp, one vessel, a minute each: about 24 a minute at 1× (every 2.5 s), 139 at 100×, and about 2,000 a minute at 1,000× and 10,000× (some 33 a second, about one per frame), all started by stock's own timer, none by DishNet. At high warp that's about 65 ms of rebuild work per real second, some 2 ms in nearly every frame.
- **Switching a save over from RA:** vessels carry RA's `ModuleRealAntenna` state. Start a new save.
- **Stock contracts and KerbNet:** not checked. Contracts that ask for a relay or antenna power may read `ModuleDataTransmitter`, which stays; check in game.
- **Stock's link lines flicker (seen in game 2026-11-28):** zoomed in, where stock draws thin 3D lines, the lines sometimes blink, more often in time warp. `CommNetUI` destroys and recreates its line object whenever the number of points changes (a link appearing or going), and in warp the network rebuilds many times a second with links changing more often. DishNet draws its own lines with pooled `LineRenderer`s instead (§4, "Map view"), as RA's `RACommNetUI` does.
- **Missing glyphs in the monospace font (seen in game 2026-11-28):** the panels use a monospace font when one is loaded (stock has none; a mod brings one), and it lacks characters such as the minus sign, which draw as a missing-glyph box. The picker's expander uses an ASCII "-", and `Widgets.AddFallbacks` gives the font a loaded font that has each other character the panels draw (the ×) as a fallback, logging it. LightLag's flight computer does the same for its characters on the same shared font asset.
- **ToolbarControl's assembly name (seen in game 2026-11-28):** KSPBuildTools writes a `KSPAssemblyDependency` for each `ModReference`, named by the reference, and KSP skips a dll whose dependency no loaded assembly declares. `ToolbarControl.dll` declares itself `ToolbarController`, so the reference is named that (in `DishNet.csproj`); named `ToolbarControl`, DishNet didn't load at all. The generated `obj/.../DishNet.AssemblyInfo.cs` can stay stale across incremental builds, so a change there needs a clean build.
- **Stock's tooltip is one line (seen in game 2026-11-28):** `Tooltip_Text` sizes itself to its text without wrapping, so a long tip (the map options') ran off the screen. `Widgets.Wrap` breaks DishNet's tooltip text into lines of at most 60 characters at spaces; `Widgets.Tooltip` and the map buttons' tips go through it.
- **Clicks through a window onto the map (seen in game 2026-11-28):** a click on the picker over the vessel's own orbit also opened stock's add-maneuver menu. uGUI raycasts stop most of stock's clicks (`OrbitRenderer.OrbitCast` and the cameras ask `EventSystem.IsPointerOverGameObject`), but `OrbitTargeter.LateUpdate`'s cast on the vessel's own patches asks only for a `MAP_UI` control lock. So `UI/ClickBlock` holds that lock while the pointer is over the picker or the map options panel, set in `Update` before the targeter's `LateUpdate`, and kept through the frame a click closes the window in. ClickThroughBlocker is for IMGUI windows, so it doesn't cover these. LightLag's flight computer does the same.
- **ReStock blacklists stock's 88-88 model (found in game 2026-11-29):** `Restock.restockblacklist` stops `Squad/Parts/Utility/commDish88-88/` loading, so with ReStock the Surface Uplink Array, built on that model, fails to compile and doesn't exist, and DishNet's Science station contract fails to load (its `PartUnlocked` requirement names the part). Put off for now (the owner's play install leaves the Uplink out); the fix is a `NEEDS[ReStock]` patch that points the part at `ReStock/Assets/Communication/restock-antenna-stack-4` with ReStock's 88-88 keys (`animationName = Deploy`, `pivotName = Dish`, `ModuleRestockDepthMask`).
- **Other mods read `ModuleRTAntenna` by reflection (found 2026-11-29):** Dynamic Battery Storage's RemoteTech handler reads the module's `Consumption` property and casts the boxed value to `float`, so a `double` there would throw on every DishNet antenna. DishNet keeps RT's member types for anything another mod reads: `Consumption` is a `float`, as RT's is. Unlike RT's, DishNet's `Consumption` is the antenna's on draw in the editor whether it's on or not (decided 2026-12-02): DBS's planner otherwise counted only antennas switched on in the VAB, while it counts folded solar panels at full output. In flight it's the real draw: 0 while off or broken.
- **Probes Before Crew's RemoteTech patch applies under DishNet (found 2026-11-29):** its `ZsRemoteTechPatch.cfg` runs `:AFTER[RemoteTech]:NEEDS[CommunityTechTree]`, and DishNet's `:FOR[RemoteTech]` passes satisfy that. It moves RT's parts in the tree (the DP-10 goes to `start`) and changes four `Mode1DishRange` values: HG-55 25 → 10 G, RA-15 20 → 25 G, RA-100 250 → 100 G, CommTech-1 350 → 250 G. The owner accepts them for the play install. Its other file, `:AFTER[RemoteTech-Antennas]`, never runs. PBC puts the Stayputnik on `start`, while the built-in 3 km probe omni (`ModuleRTAntennaPassive`) still needs `unmannedTech`, so early probes need a DP-10.
- **Filter Extensions Default Config's RemoteTech patch applies under DishNet (found in the play install's log 2026-11-29):** `zFinal_FilterExtensions/zzz_RemoteTechAddMissingModuleSPUPassive.cfg` (Gordon Dry's, shipped by CKAN's `FilterExtensionsDefaultConfig`) runs under `NEEDS[RemoteTech]`. In the play install it applied 318 times, and the count of parts with a DishNet antenna went from 96 to 143. Its patches run `:AFTER[RemoteTech]`, before DishNet's `:LAST[DishNet]` fallback, and do this:
  - **Probes:** every probe's built-in omni is raised to 35 km, or 300 km for probes over 1 t, instead of DishNet's 3 km. Probes without one get it, so the generic probe rule skips them.
  - **Crewed pods:** each gets a 35 km to 300 km built-in omni and a `ModuleSPU`, so it can be flown without crew.
  - **Tech gates:** the modules are switched off by `moduleIsEnabled = false`, with `PARTUPGRADE`s on `unmannedTech` and `advUnmanned` to switch them back on. DishNet doesn't read `moduleIsEnabled`, so they work from the start.
  - **Transmitters:** at `:FINAL` it removes every `ModuleDataTransmitter*` from parts with RT modules. `ModuleDishNetTransmitter` doesn't match that name.
  - **Broken upgrade parts:** its two upgrade-icon parts point at a model path that doesn't exist (`zFinal/RT_Mod/...`), so they fail to compile.

  DishNet can't switch it off from a patch. The fix is to delete that one file; it was moved to the Trash in the play install on 2026-11-29. CKAN puts it back if Filter Extensions Default Config is updated or reinstalled. Its sibling `zzz_AntennaClassDescriptions.cfg` only runs `NEEDS[!RemoteTech]`, so it's inert.
- **Science Relay finds its own links (found 2026-12-01):** besides a path search over the network (`FindPath`, which follows DishNet's links), its "direct connection" pass, on unless "Require relay" is on (off on the Easy and Normal presets), asks stock's range model for a normalized range and turns it into a strength with each antenna's `rangeCurve`. A model that answered 1 would let any vessel in sight count at full strength at any distance. `DishRangeModel.GetNormalizedRange` returns 0, so that pass adds nothing, and both modes reduce to "a DishNet path exists": DishNet's links are two-way relays, so the path search already finds a direct link. The sending vessel still needs a path home, since its transmitter's `CanTransmit` asks for one, as in stock. LightLag queues its transfers (LightLag's COVERAGE.md).
- **Load order with LightLag:** none expected. LightLag reads the network after each rebuild.
- **Settings tabs hold three columns (found in game 2026-11-27):** with more than three on one tab, KSP's difficulty window splits it into pages ("Advanced (1)", "Advanced (2)"), but every page's button checks only the tab, so all pages light up and draw at once and the window's layout breaks (`DifficultyOptionsMenu.CreateDifficultWindow`). Stock's Advanced tab already has three (stock's, CommNet's, LightLag's "Signal Delay"), so DishNet's settings have their own tab.
- **`ModuleDeployablePart.SetUIWrite(false)` doesn't hide its buttons for long (found in game 2026-11-27):** it clears the Extend and Retract events' `active` flag once, but the module sets `active` again on each state change and never reads the override. Hiding them takes clearing `guiActive`, `guiActiveEditor` and `guiActiveUnfocused`, which nothing in the module turns back on. DishNet now keeps stock's buttons as the switch, so it hides only the status line (`showStatus` and the field's flags, since stock's `OnStart` and `SetUIRead` show it from `showStatus`).
- **Part-menu sections reorder themselves (found in game 2026-11-27):** stock's part menu places a line inside a section by its index in the whole menu, which is past the section's end, so a line that appears (Extend turning into Retract, Transmit into Stop) goes to the section's end, and any line whose place changed moves there too (`UIPartActionWindow.AddGroup`, `TrySetEventControl`). KSP Community Fixes' `PAWItemsOrder` fixes only the section header. So DishNet keeps the antenna's on/off buttons out of its section; Transmit Data and Stop Transmitting still swap inside it while sending, as they do in KSP Community Fixes' own "Communication" section (`PAWStockGroups`, group `CF_Comms`), which DishNet's replaces on parts with a DishNet antenna.
- **Stock rebuilds a loaded vessel's antennas inside each network rebuild, an unloaded one's once (found in game 2026-11-28):** `CommNetwork.Rebuild` calls each node's `OnNetworkPreUpdate`, and `CommNetVessel` runs `UpdateComm` there every time for a loaded vessel, but only on the first rebuild for an unloaded one. So a loaded vessel's dishes are made again in every rebuild, and anything kept on a dish (a network dish's member) is lost unless `UpdateComm` puts it back: the aims live in `DishNetwork` by dish key, and `DishNetVessel` takes them from there. Missing that made the active vessel's network dish link only while it was unloaded. The same hook is also where stock moves each node, so DishNet aims network dishes after it, at the start of the link check: aimed before it (found 2026-11-28), a dish kept a member that had just gone behind a body for one rebuild, and the map showed it pointing at a member it had no link to.
- **Stock works an unloaded vessel's control path out once (found in game 2026-11-28):** `CommNetVessel.OnNetworkPostUpdate` runs `CreateControlConnection` for an unloaded vessel only on its first update, and in the Tracking Station for the vessel the camera is on. Every other unloaded vessel keeps the path it had when it unloaded or the scene began, links long gone included. Stock never shows it, since its globe allows only none and network in the Tracking Station; DishNet's path and first-hop modes there and in every-vessel did (a probe behind the Mun drew a green line to a ground station in path mode, but none in vessel links). So the map works an unloaded vessel's command path out again after each network update (`DishNetVessel.FindCommandPath`, only for the vessels it draws paths for), and never draws a path hop whose link is gone.
- **ModuleManager runs `:LAST[...]` passes in name order** (seen in `KSP.log`: `:LAST[999_KSP-RECALL]` before `:LAST[DISHNET]`, with no KSP-Recall installed): the passes exist for any name used, mod or not. DishNet relies on it so `Transmitters.cfg` (`:LAST[DishNet_Transmitters]`) runs after `Fallback.cfg` (`:LAST[DishNet]`). Within one pass, the order of files isn't something to rely on.
- **RT's mod configs reach past their mod:** RT's Sounding Rockets file sets every passive antenna's tech to the start node whenever any USI mod is installed. DishNet's copy leaves those two patches out (§6).
- **Saved modules are matched by name:** KSP loads a saved part module at its index only if the name there matches, then looks for the name elsewhere on the part, and drops the data if it's gone (`Part.LoadModule`). A vessel saved before `Transmitters.cfg` renamed stock transmitters loads them with defaults ("Require Complete" off, queued data lost).
- **Another mod's strings (learned 2026-12-02):** KSP's `Localizer` reads the `Localization` nodes in reverse GameData path order, so the **first** definition of a key wins: a key defined again in DishNet's `Localization/` beats any mod whose folder sorts after `DishNet` (Near Future Exploration's does, `Localization/NearFutureExploration_en-us.cfg`). A Module Manager patch of another mod's `Localization` node doesn't work: MM 4.3.0 reloads the language on its patching thread, before it writes the patched nodes back into the game database, and nothing reloads it afterwards, so the patch shows in `ModuleManager.ConfigCache` but not in game.

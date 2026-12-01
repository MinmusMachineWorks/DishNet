# DishNet

RemoteTech's simple comms rules for KSP 1.12, built on CommNet: antennas with fixed ranges that you turn on and off, RemoteTech's part configs, and ground stations whose reach grows with the Tracking Station. It replaces stock's link rule and RealAntennas' link budget. [LightLag](https://github.com/MinmusMachineWorks/LightLag) adds light-speed delay and a command queue on top.

**Status:** D2 (configs for the set). D0 (omnis) and D1 (dishes, cones and targets) have been played in game; D2's networks and Breaking Ground station dish have been played too; its mod configs, fallback antennas and Surface Uplink Array (which still borrows stock's 88-88 model) build but haven't been played yet. D6's contracts build but haven't been played yet. The plan is in `docs/DESIGN.md`.

## How it works

- **Links:** two vessels link when some antenna on each reaches the other and they're in line of sight (stock's occlusion). Two antennas reach each other at the shorter of their two ranges (the Standard range model). Every antenna relays. Stock's plasma blackout still applies.
- **Dishes:** a dish has a range, a cone and a target, set in the target picker its part-menu button opens ("Target: Kerbin"): the active vessel, a network, a ground station, a body, another vessel, or none. The picker lists the vessel's dishes, the most-used picks, and every body with its stations, the networks whose members are all in its SOI, and the vessels in its SOI, each row with stock's map icon and a vessel's network beside its name. A search field filters it by name, and toggles beside it hide vessel types; with LightLag, a pick is delayed like any command. DishNet's toolbar button (stock's or Blizzy's) opens the picker for the whole vessel. A dish sees a vessel or station it targets directly, and anything inside its cone around the target; the part's facing doesn't matter. A new dish targets the home body.
- **Networks:** a command part's "Network:" button puts the vessel in a named network (in the VAB or in flight, with no signal needed). A dish aimed at a network links to one member at a time, preferring members with a path home: the one it had while it can still reach it, unless another is much closer (under 75% of the distance) or has a path home when it doesn't, otherwise the nearest it can reach. Its button shows which ("Target: Mun Relays (Relay 2)"). So a base or lander stays linked as relays pass overhead. The target picker's Edit button on a network renames or deletes it, at once.
- **Signal strength:** full out to a quarter of the link's range, then falling to 0 at the range. It sets the signal bars and stock's science bonus; whether a link exists depends only on range and sight.
- **Antennas:** RemoteTech's stock-part values and its own parts (Reflectron DP-10, Communotron 32 and the rest). An antenna draws its EC every second it's on, and stops working below 90% of that. Probe cores have a short omni (3 km on most) once Unmanned Tech is researched. Launch clamps give 5 km. A stock antenna that folds out is switched by stock's Extend and Retract (buttons, action groups, EVA) and works once it's fully out: shielded by a fairing or bay it stays in, and extended too fast in atmosphere it breaks as in stock, until an engineer repairs it on EVA. Antennas with nothing to fold out have DishNet's Activate and Deactivate. The part menu's Communication section shows the antenna's status (with the transmitter's progress while it sends), range and power use beside the transmit buttons, with the on/off button just under it; stock's antenna rating is hidden, since DishNet doesn't use it.
- **Ground stations:** every stock station (the KSC, plus the extra ones if "Enable Extra Groundstations" is on). Range by Tracking Station level: 4 Mm, then 75 Mm. At the top level, Mission Control (the KSC, or the station nearest a pack's space center) gets deep-space range: 250 Gm, or twice the largest planetary apoapsis if that's more.
- **Control:** stock's rules. A crewed pod controls the vessel, and stock's control points (pilots, multi-hop) work. A part with RemoteTech's command-station flag (the RC-L01) is a control source with 2 pilots aboard.
- **Surface Uplink Array** (Experimental Electrics, 8 t, 150,000 funds): a 75 Mm omni that works only landed or splashed, extended, at 5 EC/s. With 3 pilots aboard the base is a command station probes can be flown from; with a scientist as well it's a ground station of its own, and science sent to it counts as received. With MKS, Quartermasters count as pilots and Biologists as scientists.
- **Science** needs a working DishNet antenna on the transmitting part (on and powered, or an unlocked probe-core omni) and a path that ends at a ground station, as in stock.
- **Command path:** with LightLag, commands come from the nearest control source along the network (a ground station, a crewed vessel with a control point, a command station), and LightLag measures the delay along that path. Science still goes home.
- **Signal estimates:** with LightLag's "Signal estimates" setting on, its flight computer estimates the next contact or signal loss under DishNet's rules: omni and dish ranges, and dish cones around where their targets will be.
- **Map view:** DishNet draws the link lines itself, with stock's mode button and colors, so they don't flicker. Two DishNet icons sit beside stock's map-mode globe, in the comms icons at the top left. The cone icon turns dish cones on and off. The options icon opens a small panel for every vessel (draw each vessel's lines as the focused one's, the globe's mode included), target lines (off, unlinked, all) and potential targets. All of it is saved for the install. In the Tracking Station, the selected vessel counts as focused while the camera is on it; move the camera to a planet or moon and every vessel's lines are drawn (so the panel has no every-vessel choice there). The path modes follow the command path. A dish aimed at a vessel or station it has no link to shows a line of chevrons pointing toward it, grey if it's out of range, amber if a body is in the way. A dish aimed at a body too far for it to reach anything there (its whole SOI out of range) shows grey too. Its cone shows in grey, lying in the plane of the body the map is focused on, alongside that line or a drawn link the dish carries, and always for a dish aimed at a body. Cones follow the drawn links: any vessel's dish that carries a drawn link shows its cone, so path mode shows the cones along your path home without "every vessel". Potential targets, where a dish could point, show the same way in amber or grey: a network dish that can't reach any member shows chevrons pointing from it toward each member, amber if a body is in the way, grey if it's out of range.
- **Contracts** (with Contract Configurator): DishNet's own pack, a chain of network contracts. A first relay, then the home world's network (95% coverage by uncrewed relays, held for a rotation) and a dish to a moon. Then, per body as you reach it: a network, a lander network (coverage a Communotron 16 on the surface could link to), a command station with a probe flown from it, and a science station. Plus an interplanetary relay per planet once an unlocked dish reaches it, and a repeatable short-delay job at bodies with a command station. Rewards follow stock's numbers and each body's weight. DishNet also supplies Contract Configurator's RemoteTech types (`KSCConnectivity`, `HasAntenna`, `CelestialBodyCoverage` and the rest), so other packs written for RemoteTech work.

## Settings

In the difficulty settings, on the DishNet tab:

| Setting | Default | What it does |
|---|---|---|
| Commands from | Nearest station | Nearest station: commands come from the nearest control source. Home station first: stock's rule, a ground station whenever one can be reached. |
| Range model | Standard | Standard: two antennas reach each other at the shorter range. Root: the shorter plus the square root of their product. |
| Range multiplier | 1 | Multiplies every link's range. |
| Omni clamp, dish clamp | 100, 1000 | The range model can't stretch an antenna past this many times its own range (matters only under Root). |
| Several-omnis bonus | 0 (off) | Adds this fraction of a vessel's other omnis' ranges to its longest omni. |

`GameData/DishNet/DishNet.cfg` holds the numbers (strength curve, station ranges); a ModuleManager patch can change them. Its `minRebuildSeconds` (default 0.1) holds stock's rebuild timer to about 10 rebuilds a second in high time warp, and `debug = true` adds detail to `KSP.log` (network dishes changing member, what network rebuilds cost); what was loaded, warnings and rare events are logged either way.

## Mods

- **Needs:** ModuleManager.
- **Recommends:** LightLag (0.1.0 or later, for the command path).
- **Suggests:** Contract Configurator (2.14 or later), for the contracts.
- **Conflicts:** RealAntennas, RemoteTech, CommNet Constellation. Each replaces CommNet's network too.
- **Other mods' antennas:**
  - Mods' own RemoteTech patches apply as they are, and so do RemoteTech's patches for other mods (DishNet keeps RemoteTech's pass names, so ModuleManager's `NEEDS[RemoteTech]` is met). Patches marked `NEEDS[!RemoteTech]` stop applying.
  - A probe core with no RemoteTech patch gets the 3 km probe omni.
  - Any other antenna with no RemoteTech patch gets a DishNet antenna worked out from its stock power by RemoteTech's tiers, and `KSP.log` names it (`[DishNet] auto antenna:`), so it can get a proper patch.
  - The USI Exploration Pack's RadioScience dish gets DishNet's own patch (25 Gm).
  - Breaking Ground's HG-48 gives its central station a dish while the cluster is powered (25 Gm, 0.12°, from stock's antenna power by the same tiers), default target Mission Control. A kerbal on EVA beside the station sets its target.
- **Other contract packs:** packs written for RemoteTech's contract types work on DishNet's.
- **Science Relay:** it offers the vessels you have a DishNet path to, with or without its "Require relay" setting. The sending vessel still needs a path home to transmit, as with stock CommNet. LightLag delays its transfers like stock's Transmit.

## Building

```bash
dotnet build DishNet.sln -c Release
```

The KSP install the build points at needs ToolbarControl (CKAN `ToolbarController`) and Contract Configurator (CKAN `ContractConfigurator`), which the build references. The build fills `GameData/DishNet/Plugins/` (`DishNet.dll`, and `DishNet.Contracts.dll`, which loads only with Contract Configurator) and `GameData/DishNet/DishNet.version`. It doesn't copy anything into KSP: DishNet conflicts with RealAntennas, so installing it is a deliberate step. Machine paths (`KSPBT_GameRoot`, `KSPBT_ManagedPath`) go in a gitignored `Directory.Build.props.user`; without it, KSPBuildTools uses the default Steam path.

## Install

Install through CKAN as `DishNet`, after adding the [Minmus Machine Works repository](https://github.com/MinmusMachineWorks/KSP-Mods-CKAN). Releases are `testing` until 1.0, so CKAN offers them only with `ckan stability set --mod DishNet testing` (or a testing tolerance for the instance).

- **Requires:** ModuleManager and ToolbarControl (with its ClickThroughBlocker).
- **Recommends:** LightLag.
- **Conflicts with:** RealAntennas, RemoteTech and CommNet Constellation, which replace CommNet themselves.

## License

MIT for DishNet's code. The part configs in `GameData/DishNet/RemoteTech/`, the parts in `GameData/DishNet/Parts/` and their strings come from RemoteTech.

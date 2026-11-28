# DishNet

RemoteTech's simple comms rules for KSP 1.12, built on CommNet: antennas with fixed ranges that you turn on and off, RemoteTech's part configs, and ground stations whose reach grows with the Tracking Station. It replaces stock's link rule and RealAntennas' link budget. [LightLag](https://github.com/MinmusMachineWorks/LightLag) adds light-speed delay and a command queue on top.

**Status:** D1 (dishes). D0 (omnis) and D1 (dishes, cones and targets) have been played in game. The plan is in `docs/DESIGN.md`.

## How it works

- **Links:** two vessels link when some antenna on each reaches the other and they're in line of sight (stock's occlusion). Two antennas reach each other at the shorter of their two ranges (the Standard range model). Every antenna relays. Stock's plasma blackout still applies.
- **Dishes:** a dish has a range, a cone and a target, which its part-menu button cycles ("Target: Kerbin"): the active vessel, a ground station, a body, another vessel, or none. A dish sees a vessel or station it targets directly, and anything inside its cone around the target; the part's facing doesn't matter. A new dish targets the home body.
- **Signal strength:** full out to a quarter of the link's range, then falling to 0 at the range. It sets the signal bars and stock's science bonus; whether a link exists depends only on range and sight.
- **Antennas:** RemoteTech's stock-part values and its own parts (Reflectron DP-10, Communotron 32 and the rest). An antenna draws its EC every second it's on, and stops working below 90% of that. Probe cores have a short omni (3 km on most) once Unmanned Tech is researched. Launch clamps give 5 km. A stock antenna that folds out is switched by stock's Extend and Retract (buttons, action groups, EVA) and works once it's fully out: shielded by a fairing or bay it stays in, and extended too fast in atmosphere it breaks as in stock, until an engineer repairs it on EVA. Antennas with nothing to fold out have DishNet's Activate and Deactivate. The part menu's Communication section shows the antenna's status (with the transmitter's progress while it sends), range and power use beside the transmit buttons, with the on/off button just under it; stock's antenna rating is hidden, since DishNet doesn't use it.
- **Ground stations:** every stock station (the KSC, plus the extra ones if "Enable Extra Groundstations" is on). Range by Tracking Station level: 4 Mm, then 75 Mm. At the top level, Mission Control (the KSC, or the station nearest a pack's space center) gets deep-space range: 250 Gm, or twice the largest planetary apoapsis if that's more.
- **Control:** stock's rules. A crewed pod controls the vessel, and stock's control points (pilots, multi-hop) work. A part with RemoteTech's command-station flag (the RC-L01) is a control source with 2 pilots aboard.
- **Science** needs a working DishNet antenna on the transmitting part (on and powered, or an unlocked probe-core omni) and a path that ends at a ground station, as in stock.
- **Command path:** with LightLag, commands come from the nearest control source along the network (a ground station, a crewed vessel with a control point, a command station), and LightLag measures the delay along that path. Science still goes home.

## Settings

In the difficulty settings, on the DishNet tab:

| Setting | Default | What it does |
|---|---|---|
| Commands from | Nearest station | Nearest station: commands come from the nearest control source. Home station first: stock's rule, a ground station whenever one can be reached. |
| Range model | Standard | Standard: two antennas reach each other at the shorter range. Root: the shorter plus the square root of their product. |
| Range multiplier | 1 | Multiplies every link's range. |
| Omni clamp, dish clamp | 100, 1000 | The range model can't stretch an antenna past this many times its own range (matters only under Root). |
| Several-omnis bonus | 0 (off) | Adds this fraction of a vessel's other omnis' ranges to its longest omni. |

`GameData/DishNet/DishNet.cfg` holds the numbers (strength curve, station ranges); a ModuleManager patch can change them.

## Mods

- **Needs:** ModuleManager.
- **Recommends:** LightLag (0.1.0 or later, for the command path).
- **Conflicts:** RealAntennas, RemoteTech, CommNet Constellation. Each replaces CommNet's network too.
- **Other mods' antennas:** until D2 only stock parts and RemoteTech's own parts have DishNet antennas. Mods' own RemoteTech patches turn on in D2.

## Building

```bash
dotnet build DishNet.sln -c Release
```

The build fills `GameData/DishNet/Plugins/` and `GameData/DishNet/DishNet.version`. It doesn't copy anything into KSP: DishNet conflicts with RealAntennas, so installing it is a deliberate step. Machine paths (`KSPBT_GameRoot`, `KSPBT_ManagedPath`) go in a gitignored `Directory.Build.props.user`; without it, KSPBuildTools uses the default Steam path.

## Install

Remove RealAntennas (or RemoteTech, or CommNet Constellation) first, then copy `GameData/DishNet` into KSP's `GameData`.

## License

MIT for DishNet's code. The part configs in `GameData/DishNet/RemoteTech/`, the parts in `GameData/DishNet/Parts/` and their strings come from RemoteTech.

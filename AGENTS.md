# AGENTS.md

Instructions for AI coding agents (and humans) working in this repo.

## What this project is

**DishNet** is a KSP 1.12 mod that replaces CommNet's network with RemoteTech's rules:
- omnis and dishes with fixed ranges;
- RemoteTech's part modules and configs;
- ground stations that grow with the Tracking Station.

It keeps CommNet's classes, the way RealAntennas does, so stock's UI, science, contracts and LightLag keep working on it. LightLag (a separate mod, `../LightLag`) adds the delay and the queue, measured along DishNet's command path.

Read these before changing anything:
- `README.md`: user-facing overview, settings, build, install.
- `docs/DESIGN.md`: the design, every decision, milestones (D0–D6), risks.

## Rule #1: keep the docs in sync with the code

**Every change that alters behavior, scope, build, or design must update the docs in the same change.** A change isn't finished until the docs describe the code as it now stands.

| If you… | Update… |
|---|---|
| Change the link rule, strength curve or path search | `docs/DESIGN.md` §3 and §7, and the class comments |
| Add or change a part module or a key it reads | `docs/DESIGN.md` §5 and §6 |
| Add or change a config under `GameData/DishNet/` | Its header comment, and `docs/DESIGN.md` §6 |
| Change ground-station ranges or which stations exist | `GameData/DishNet/DishNet.cfg`, `docs/DESIGN.md` §7, the README |
| Add or change a setting | `Settings.cs`, `Localization/en-us.cfg`, and the README settings table |
| Change how DishNet hooks into LightLag | `docs/DESIGN.md` §8, and LightLag's `docs/DESIGN.md` §4 if LightLag's API changes (tell the user: LightLagMechJeb uses that API too) |
| Resolve an open question or finish a milestone | `docs/DESIGN.md` (mark it decided or done and say what was chosen) |
| Learn a non-obvious gotcha (CommNet internals, load order, another mod) | `docs/DESIGN.md` §13 |
| Change the build, dependencies, CI, or install layout | README "Building"/"Install", `ckan/metadata.json`, and "Build" below |

**Also:**
- Comments describe the code as it is, not its history ("was", "used to", "now").
- If you find docs that are already wrong, fix them or flag them.
- **Licensing isn't a constraint.** These mods are for the owner's own use. Code and configs from RemoteTech, RealAntennas or any other mod can be reused when that's the simplest route.
- **DishNet is installed in the owner's KSP from CKAN** (its releases; RealAntennas is removed there). Copy a dev build's `GameData/DishNet` into it only when asked to test a build; a CKAN reinstall or upgrade puts the release back.

## Repo layout

```
src/DishNet/                     DishNet.dll
  DishNetPatcher.cs              main menu: removes stock's CommNetVessel module and stock's CommNetScenario
  DishNetScenario.cs             CommNetScenario subclass: adds the network and stock's map UI, sets the range model, hooks LightLag
  Settings.cs                    DishNetParams ("Commands from") and DishNetRangeParams, on their own DishNet tab
  Config.cs                      DISHNET_SETTINGS from GameData/DishNet/DishNet.cfg
  Format.cs, Log.cs              part-menu formatting, [DishNet]-prefixed logging
  Network/DishNetNetwork.cs      CommNetNetwork subclass that builds a DishNetwork
  Network/DishNetwork.cs         link rule per pair, path search with the distance tie-break, nearest control source
  Network/LinkRule.cs            range (shorter end) and strength curve
  Network/DishNode.cs            a vessel's node: its omnis and its dishes
  Network/DishTarget.cs          dish targets: RT's Guids, names, networks, the button's cycle
  Network/Networks.cs            DishNetworks scenario: the save's network names and ids
  Network/AntennaTiers.cs        RT's power tiers, for auto antennas and the Breaking Ground station dish
  Network/Stations.cs            ground-station ranges by name and Tracking Station level
  Network/RebuildStats.cs        the rebuild-cost log line (statsSeconds in DishNet.cfg)
  Network/DishRangeModel.cs      the IRangeModel stock's code still asks
  Vessel/DishNetVessel.cs        CommNetVessel subclass: antennas, command stations, science gating, command path
  Modules/ModuleRTAntenna.cs     RemoteTech's switchable antenna: omni or dish, with its target button
  Modules/ModuleRTAntennaPassive.cs   always-on omni behind a tech
  Modules/ModuleSPU.cs           ModuleSPU (command-station keys) and ModuleSPUPassive (marker)
  Modules/ModuleDishNetTransmitter.cs stock's transmitter on every DishNet-antenna part; the shared part-menu section
  Modules/ModuleSurfaceUplink.cs the Surface Uplink Array: landed-only omni, command or home station when staffed
  Modules/ModuleDishNetNetwork.cs on command parts: the vessel's network and its "Network:" button
  Modules/ModuleDeployedDish.cs  on Breaking Ground's central station: the dish its cluster's HG-48 gives it
  MapUI/DishNetUI.cs             CommNetUI subclass: the map's link lines and dish cones (pooled LineRenderers), and chevron lines (one mesh)
  MapUI/MapOptions.cs            what the map draws per layer, saved in GameData/DishNet/PluginData/MapOptions.cfg
  MapUI/MapOptionsButton.cs      the cone and options icons in the comms row, beside stock's map-mode globe
  MapUI/MapOptionsPanel.cs       the map options panel (uGUI, LightLag's flight-computer look)
  UI/Widgets.cs                  uGUI building blocks in LightLag's flight-computer look
  UI/TargetPicker.cs             the target picker window a dish's "Target:" button opens
  UI/Icons.cs                    stock's map icons (vessel types, bodies, stations) for the picker's rows
  UI/ToolbarRegistration.cs      registers DishNet with ToolbarControl at the main menu, for the picker's toolbar button
  UI/ClickBlock.cs               a MAP_UI lock while the pointer is over a window, so map clicks don't reach the orbit under it
  PartCheck.cs                   first main menu: logs DishNet-antenna parts, auto antennas, missing transmitters
  Integration/LightLagHook.cs    gives LightLag the command path and the link model for its signal estimate, reads its queue; by reflection
src/DishNet.Contracts/           DishNet.Contracts.dll: Contract Configurator types (§9); loads only with Contract Configurator
  Net.cs                         shared network queries: path home, home-connected nodes, command delay, nearest control source
  DishNetParameter.cs            base vessel parameter: once-a-second checks, 60 s grace on failure
  Connectivity.cs                KSCConnectivity, VesselConnectivity, SignalDelay (RT's names)
  HasAntenna.cs                  HasAntenna in RT's syntax and Contract Configurator's own
  Coverage.cs                    CelestialBodyCoverage parameter and requirement, the DishNetCoverage scenario
  Stations.cs                    CommandStation, ScienceStation, ControlledFrom, RelayHops
  Requirements.cs                ActiveVesselRange, DishRangeUnlocked, and DishNet's expression methods on bodies
GameData/DishNet/                packaging root (Plugins/ and DishNet.version are build outputs, gitignored)
  DishNet.cfg                    DISHNET_SETTINGS
  LightLag.cfg                   LightLag's rules: the Target button isn't delayed, a pick in the picker is
  Fallback.cfg                   :LAST[DishNet]: the generic probe omni and the auto antenna for parts with no RT support
  Transmitters.cfg               :LAST[DishNet_Transmitters]: a transmitter from each antenna's TRANSMITTER block, stock's renamed
  Networks.cfg                   :LAST[DishNet]: ModuleDishNetNetwork on every command part
  RemoteTech/*.cfg               RemoteTech's configs for stock, its own parts and other mods, with RT's :FOR[RemoteTech] passes
  Patches/<Mod>.cfg              DishNet's own patches for mods without RT support, or to adjust one (BreakingGround, CommunityTechTree, ExplorationPack, MKS, NearFutureSpacecraft, ReStock)
  Parts/                         RemoteTech's parts, and DishNet's SurfaceUplink
  Localization/                  DishNet's strings, RemoteTech's part strings, and NFE's reflector texts (NearFutureExploration_en-us.cfg)
  Textures/                      the picker's toolbar icons (38 px stock, 24 px Blizzy)
  Contracts/                     DishNet's Contract Configurator pack: the group, one file per contract type
docs/DESIGN.md                   design, decisions, milestones
ckan/metadata.json               CKAN metadata template for the shared release workflow
```

**Reference checkouts beside this repo** (read-only, never modified from here):
- `../RemoteTech`: RemoteTech source and configs.
- `../src/RealAntennas`: RealAntennas, whose CommNet-replacement skeleton DishNet follows.
- `../LightLag`: the delay mod on top.
- Stock's decompiled `Assembly-CSharp` stays local and is never committed.

## Build

- **Build:** `dotnet build DishNet.sln -c Release`. It fills `GameData/DishNet/` only; nothing is copied into KSP.
- **Machine paths:** `KSPBT_GameRoot` and `KSPBT_ManagedPath` go in the gitignored `Directory.Build.props.user`. Without it, KSPBuildTools uses the default Steam path.
- **Dependencies:** the build references ToolbarControl (`GameData/001_ToolbarControl`, CKAN `ToolbarController`) and Contract Configurator (`GameData/ContractConfigurator`, CKAN `ContractConfigurator`) from the KSP install, so that install needs both.
- **CI:** `.github/workflows/release.yml` installs ToolbarController and ContractConfigurator through CKAN, builds the solution and hands `GameData/` to `MinmusMachineWorks/KSP-Mods-CKAN`'s `release-mod.yml`. A `v*.*.*` tag publishes a release (`release_status: testing` until 1.0). MinVer derives the version from the tag. CI uses .NET 8, so the solution stays a classic `.sln`.
- **Tests:** none yet. An in-game harness like LightLag's is planned (`docs/DESIGN.md` §10).

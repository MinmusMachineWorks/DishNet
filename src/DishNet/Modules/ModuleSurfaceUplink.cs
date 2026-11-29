using System;
using System.Collections.Generic;
using System.Text;
using KSP.Localization;

namespace DishNet.Modules
{
    /// <summary>
    /// The Surface Uplink Array (docs/DESIGN.md §7): a big omni that works only landed or splashed,
    /// and, staffed, makes its vessel a control source or a ground station of its own.
    /// <list type="bullet">
    /// <item>It works while the vessel is landed or splashed, the part's stock deployable is
    /// extended, and it has power (<c>EnergyCost</c> EC/s while extended and landed). Stock's
    /// Extend and Retract are its switch, as on stock's antennas.</item>
    /// <item>Working, it's an omni of <c>OmniRange</c>.</item>
    /// <item>With <c>PilotsNeeded</c> pilots aboard it's a multi-hop control source (a command
    /// station); with <c>ScientistsNeeded</c> scientists as well, the vessel is also a home
    /// station, so science sent to it counts as received.</item>
    /// <item>Who counts: crew with any effect named in <c>PilotEffects</c> or
    /// <c>ScienceEffects</c> (comma-separated), not inactive. Each kerbal counts once.</item>
    /// </list>
    /// <see cref="Vessel.DishNetVessel"/> reads it on each network update, loaded or not.
    /// </summary>
    [KSPModule("#DishNet_Uplink")]
    public class ModuleSurfaceUplink : PartModule, IContractObjectiveModule, IResourceConsumer
    {
        [KSPField] public float OmniRange = 75e6f;
        [KSPField] public float EnergyCost = 5f;
        [KSPField] public int PilotsNeeded = 3;
        [KSPField] public int ScientistsNeeded = 1;
        [KSPField] public string PilotEffects = "FullVesselControlSkill";
        [KSPField] public string ScienceEffects = "ScienceSkill";
        [KSPField] public string resourceName = "ElectricCharge";

        /// <summary>Extended and powered, saved for unloaded vessels (which also need to be landed).</summary>
        [KSPField(isPersistant = true)] public bool IsUplinkOn = false;

        [KSPField(guiName = "#DishNet_Status", guiActive = true)] public string GUI_Status = "";
        [KSPField(guiName = "#DishNet_OmniRange", guiActive = true)] public string GUI_OmniRange = "";
        [KSPField(guiName = "#DishNet_Uplink_Crew", guiActive = true)] public string GUI_Crew = "";

        private ModuleDeployablePart _deployable;
        private List<PartResourceDefinition> _consumed;
        private string[] _pilotEffects, _scienceEffects;

        /// <summary>Whether the vessel is on the ground or in the water.</summary>
        private static bool Grounded(global::Vessel v) => v != null && (v.Landed || v.Splashed);

        private bool Extended => _deployable == null || _deployable.deployState == ModuleDeployablePart.DeployState.EXTENDED;
        private bool Broken => _deployable != null && _deployable.deployState == ModuleDeployablePart.DeployState.BROKEN;

        /// <summary>Whether it works now, on a loaded vessel.</summary>
        public bool Working => IsUplinkOn && Grounded(vessel);

        /// <summary>Whether it works on an unloaded vessel, from its saved state.</summary>
        public bool WorkingUnloaded(ProtoPartModuleSnapshot snapshot, global::Vessel v)
        {
            bool on = IsUplinkOn;
            snapshot?.moduleValues?.TryGetValue(nameof(IsUplinkOn), ref on);
            return on && Grounded(v);
        }

        /// <summary>
        /// What its crew make it: a command station with enough pilots, a science station with
        /// enough scientists besides. A kerbal with both kinds of effect fills whichever is short.
        /// </summary>
        public void Staffing(global::Vessel v, out bool command, out bool science, out int pilots, out int scientists)
        {
            if (_pilotEffects == null) ParseEffects();
            int pilotOnly = 0, scienceOnly = 0, both = 0;
            List<ProtoCrewMember> crew = v.GetVesselCrew();
            for (int i = 0; i < crew.Count; i++)
            {
                ProtoCrewMember k = crew[i];
                if (k.inactive) continue;
                bool p = HasAny(k, _pilotEffects), s = HasAny(k, _scienceEffects);
                if (p && s) both++;
                else if (p) pilotOnly++;
                else if (s) scienceOnly++;
            }
            int bothAsPilots = Math.Min(both, Math.Max(0, PilotsNeeded - pilotOnly));
            pilots = pilotOnly + bothAsPilots;
            scientists = scienceOnly + both - bothAsPilots;
            command = pilots >= PilotsNeeded;
            science = command && scientists >= ScientistsNeeded;
        }

        private static bool HasAny(ProtoCrewMember k, string[] effects)
        {
            for (int i = 0; i < effects.Length; i++)
                if (k.HasEffect(effects[i])) return true;
            return false;
        }

        private void ParseEffects()
        {
            _pilotEffects = Split(PilotEffects);
            _scienceEffects = Split(ScienceEffects);
        }

        private static string[] Split(string list)
        {
            var names = new List<string>();
            foreach (string s in (list ?? "").Split(','))
                if (s.Trim().Length > 0) names.Add(s.Trim());
            return names.ToArray();
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            if (resHandler.inputResources.Count == 0)
            {
                resHandler.inputResources.Add(new ModuleResource
                {
                    name = resourceName,
                    title = KSPUtil.PrintModuleName(resourceName),
                    id = resourceName.GetHashCode(),
                    rate = EnergyCost,
                });
            }
            ModuleResource ec = resHandler.inputResources.Find(r => r.name == resourceName);
            if (ec != null) ec.rate = EnergyCost;
        }

        public override void OnAwake()
        {
            base.OnAwake();
            _consumed = new List<PartResourceDefinition>();
            foreach (ModuleResource r in resHandler.inputResources)
            {
                PartResourceDefinition def = PartResourceLibrary.Instance?.GetDefinition(r.name);
                if (def != null) _consumed.Add(def);
            }
        }

        public List<PartResourceDefinition> GetConsumedResources() => _consumed;

        public override void OnStart(StartState state)
        {
            ParseEffects();
            _deployable = part.FindModuleImplementing<ModuleDeployablePart>();
            if (_deployable != null)
            {
                // This module's status covers stock's.
                _deployable.showStatus = false;
                _deployable.Fields["status"].guiActive = _deployable.Fields["status"].guiActiveEditor = false;
            }
            ModuleDishNetTransmitter.JoinGroup(this, buttons: false);
            UpdateGui();
        }

        /// <summary>
        /// Draws power while extended on the ground, and is off below 90% of it, as DishNet's
        /// antennas are. Off the ground it does nothing and draws nothing.
        /// </summary>
        public void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight) return;
            bool on = false;
            if (Extended && !Broken && Grounded(vessel))
            {
                if (EnergyCost <= 0f) on = true;
                else
                {
                    string error = "";
                    on = resHandler.UpdateModuleResourceInputs(ref error, 1.0, 0.9, true, false, false) >= 0.9;
                }
            }
            IsUplinkOn = on;
            UpdateGui();
        }

        private void UpdateGui()
        {
            GUI_OmniRange = Format.Distance(OmniRange);
            if (!HighLogic.LoadedSceneIsFlight || vessel == null)
            {
                GUI_Status = Localizer.Format("#DishNet_Uplink_LandedOnly");
                GUI_Crew = CrewNeeded();
                return;
            }
            Staffing(vessel, out bool command, out bool science, out int pilots, out int scientists);
            GUI_Crew = Localizer.Format("#DishNet_Uplink_CrewIs", pilots, PilotsNeeded, scientists, ScientistsNeeded);
            GUI_Status = Broken ? Localizer.Format("#DishNet_Status_Broken")
                : !Grounded(vessel) ? Localizer.Format("#DishNet_Uplink_NotLanded")
                : _deployable != null && _deployable.deployState != ModuleDeployablePart.DeployState.EXTENDED
                    ? (_deployable.deployState == ModuleDeployablePart.DeployState.RETRACTED ? Localizer.Format("#DishNet_Status_Stowed") : Localizer.Format("#DishNet_Status_Moving"))
                : !IsUplinkOn ? Localizer.Format("#DishNet_Status_NoPower")
                : science ? Localizer.Format("#DishNet_Uplink_Science")
                : command ? Localizer.Format("#DishNet_Uplink_Command")
                : Localizer.Format("#DishNet_Uplink_Relay");
        }

        private string CrewNeeded() => Localizer.Format("#DishNet_Uplink_CrewNeeded", PilotsNeeded, ScientistsNeeded);

        public override string GetInfo()
        {
            var info = new StringBuilder();
            info.AppendLine(Localizer.Format("#DishNet_Info_Omni", Format.Distance(OmniRange)));
            info.AppendLine(Localizer.Format("#DishNet_Uplink_Info_Landed"));
            info.AppendLine(Localizer.Format("#DishNet_Uplink_Info_Command", PilotsNeeded));
            info.AppendLine(Localizer.Format("#DishNet_Uplink_Info_Science", PilotsNeeded, ScientistsNeeded));
            if (EnergyCost > 0f) info.AppendLine(Localizer.Format("#DishNet_Info_Energy", Format.Rate(EnergyCost)));
            return info.ToString().TrimEnd();
        }

        public string GetContractObjectiveType() => "Antenna";
        public bool CheckContractObjectiveValidity() => true;
    }
}

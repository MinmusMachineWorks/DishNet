using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using DishNet.Network;
using KSP.Localization;
using UnityEngine;

namespace DishNet.Modules
{
    /// <summary>
    /// An antenna that's on or off: an omni, or a dish with a cone and a target set from the part
    /// menu (docs/DESIGN.md §3, §4). RemoteTech's module name and config keys, so RT's part
    /// configs work unchanged (§6, layer 1).
    /// <para>
    /// On a part with stock's <c>ModuleDeployableAntenna</c>, stock's module is the switch: the
    /// antenna is on while it's extending or extended, and broken while it's broken. Stock's
    /// Extend and Retract buttons, actions, fairing check, wind breakage and EVA repair all apply,
    /// and this module adds the power draw, the range and the status. <c>MaxQ</c> is read but
    /// unused. On any other part this module has its own Activate and Deactivate, and moves a
    /// <c>ModuleAnimateGeneric</c> named by <c>DeployFxModules</c> to match.
    /// </para>
    /// </summary>
    [KSPModule("#DishNet_Antenna")]
    public class ModuleRTAntenna : PartModule, IContractObjectiveModule, IResourceConsumer
    {
        [KSPField] public float Mode0OmniRange = 0f;
        [KSPField] public float Mode1OmniRange = 0f;
        [KSPField] public float Mode0DishRange = -1f;
        [KSPField] public float Mode1DishRange = -1f;
        [KSPField] public float EnergyCost = 0f;
        [KSPField] public float DishAngle = 0f;
        [KSPField] public float MaxQ = -1f;
        [KSPField] public string resourceName = "ElectricCharge";
        /// <summary>
        /// Added by <c>Fallback.cfg</c> to a part with a stock antenna and no DishNet one: the
        /// numbers come from the part's stock transmitter when it loads (<see cref="ApplyAuto"/>).
        /// </summary>
        [KSPField] public bool auto = false;
        /// <summary>For an auto antenna, what it was made from and what it became, for the load log.</summary>
        public string AutoSummary = "";

        [KSPField(isPersistant = true)] public bool IsRTActive = false;
        [KSPField(isPersistant = true)] public bool IsRTPowered = false;
        [KSPField(isPersistant = true)] public bool IsRTBroken = false;
        [KSPField(isPersistant = true)] public bool IsNonRetractable = false;
        /// <summary>The dish target, kept as RemoteTech saves it (a Guid string, <see cref="DishTarget"/>); empty is the home body.</summary>
        [KSPField(isPersistant = true)] public string RTAntennaTarget = "";

        [KSPField(guiName = "#DishNet_Status", guiActive = true)] public string GUI_Status = "";
        [KSPField(guiName = "#DishNet_OmniRange", guiActive = true)] public string GUI_OmniRange = "";
        [KSPField(guiName = "#DishNet_DishRange", guiActive = true)] public string GUI_DishRange = "";
        [KSPField(guiName = "#DishNet_EnergyReq", guiActive = true)] public string GUI_EnergyReq = "";
        /// <summary>The target as a line, where the button can't be used: no control, or another vessel's part seen on EVA.</summary>
        [KSPField(guiName = "#DishNet_Target", guiActive = false, guiActiveUnfocused = true, unfocusedRange = 20f)] public string GUI_Target = "";

        /// <summary>Indices of the part's animation modules this antenna drives (RT's <c>DeployFxModules</c>).</summary>
        public int[] DeployFxIndices;

        /// <summary>Animation modules moved frame by frame (<c>ModuleAnimateGeneric</c>, on RemoteTech's own parts).</summary>
        private readonly List<IScalarModule> _deployFx = new List<IScalarModule>();
        /// <summary>Stock deployables (<c>ModuleDeployableAntenna</c>), whose state is the antenna's on, off and broken.</summary>
        private readonly List<ModuleDeployablePart> _deployables = new List<ModuleDeployablePart>();
        private List<PartResourceDefinition> _consumed;
        /// <summary>The part's science transmitter, whose progress the status shows while it sends.</summary>
        private ModuleDataTransmitter _transmitter;
        private Coroutine _animating;

        /// <summary>The omni range now, in meters: 0 when broken, off, unpowered, or not yet extended.</summary>
        public double Omni => IsRTBroken ? 0.0 : (IsRTActive && IsRTPowered && Extended ? Mode1OmniRange : Mode0OmniRange);

        /// <summary>Whether this antenna is a dish (RemoteTech: a <c>Mode1DishRange</c> is set).</summary>
        public bool IsDish => Mode1DishRange > 0f;

        /// <summary>The dish range now, in meters: 0 when broken, off, unpowered, not yet extended, or not a dish.</summary>
        public double Dish => IsRTBroken ? 0.0 : Math.Max(0.0, IsRTActive && IsRTPowered && Extended ? Mode1DishRange : Mode0DishRange);

        /// <summary>Cosine of half the cone.</summary>
        public double CosHalfAngle => Math.Cos(DishAngle * 0.5 * Math.PI / 180.0);

        /// <summary>The dish's target.</summary>
        public DishTarget Target => DishTarget.Parse(RTAntennaTarget);

        /// <summary>
        /// Every stock deployable on the antenna is fully extended (true with none). A stock antenna
        /// works only once it's out, and stays in if it's shielded (a fairing or bay).
        /// </summary>
        public bool Extended
        {
            get
            {
                foreach (ModuleDeployablePart d in _deployables)
                    if (d.deployState != ModuleDeployablePart.DeployState.EXTENDED) return false;
                return true;
            }
        }

        /// <summary>Stock's module switches this antenna (see the class summary).</summary>
        private bool StockSwitched => _deployables.Count > 0;

        /// <summary>
        /// EC per second while on. In the editor, the draw it has when on whether it's on or not, so
        /// Dynamic Battery Storage's planner counts it as it counts a folded solar panel's output.
        /// A float, as RT's is: Dynamic Battery Storage reads it by reflection and casts it to float
        /// (docs/DESIGN.md §13).
        /// </summary>
        public float Consumption =>
            IsRTBroken ? 0f : IsRTActive || HighLogic.LoadedSceneIsEditor ? EnergyCost : 0f;

        /// <summary>
        /// The omni an unloaded vessel's antenna has, from its saved state. On a stock-switched
        /// antenna, <c>IsRTActive</c> was saved from stock's state, so an antenna saved on and
        /// powered counts as out.
        /// </summary>
        public double OmniUnloaded(ProtoPartModuleSnapshot snapshot)
        {
            bool active = IsRTActive, powered = IsRTPowered, broken = IsRTBroken;
            ConfigNode values = snapshot?.moduleValues;
            if (values != null)
            {
                values.TryGetValue("IsRTActive", ref active);
                values.TryGetValue("IsRTPowered", ref powered);
                values.TryGetValue("IsRTBroken", ref broken);
            }
            if (broken) return 0.0;
            return active && powered ? Mode1OmniRange : Mode0OmniRange;
        }

        /// <summary>
        /// The dish range an unloaded vessel's antenna has, from its saved state, as
        /// <see cref="OmniUnloaded"/>. When on, it's the range saved with the vessel (with a
        /// reflector's bonus, say), or the part's own for a vessel saved before that was kept.
        /// </summary>
        public double DishUnloaded(ProtoPartModuleSnapshot snapshot)
        {
            bool active = IsRTActive, powered = IsRTPowered, broken = IsRTBroken;
            float working = Mode1DishRange;
            ConfigNode values = snapshot?.moduleValues;
            if (values != null)
            {
                values.TryGetValue("IsRTActive", ref active);
                values.TryGetValue("IsRTPowered", ref powered);
                values.TryGetValue("IsRTBroken", ref broken);
                if (Mode1DishRange > 0f) values.TryGetValue(WorkingDishKey, ref working);
            }
            if (broken) return 0.0;
            return Math.Max(0.0, active && powered ? working : Mode0DishRange);
        }

        /// <summary>The target an unloaded vessel's dish has, from its saved state.</summary>
        public DishTarget TargetUnloaded(ProtoPartModuleSnapshot snapshot)
        {
            string saved = RTAntennaTarget;
            snapshot?.moduleValues?.TryGetValue("RTAntennaTarget", ref saved);
            return DishTarget.Parse(saved);
        }

        /// <summary>Whether the antenna is on, powered and out, so its part's transmitter may send science.</summary>
        public bool CanTransmitScience => !IsRTBroken && IsRTActive && IsRTPowered && Extended;

        /// <summary>
        /// Saved key: the dish's range when on, as it was at the save (<see cref="Mode1DishRange"/>,
        /// which another mod may raise in flight: Near Future Exploration's reflectors do), so an
        /// unloaded vessel keeps it (<see cref="DishUnloaded"/>). Never loaded back into the
        /// field, which stays the part's own range when the vessel loads.
        /// </summary>
        private const string WorkingDishKey = "WorkingDishRange";

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            if (Mode1DishRange > 0f) node.SetValue(WorkingDishKey, Mode1DishRange, true);
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            if (node.HasValue("DeployFxModules"))
                DeployFxIndices = KSPUtil.ParseArray<int>(node.GetValue("DeployFxModules"), int.Parse);
            if (auto && HighLogic.LoadedScene == GameScenes.LOADING) ApplyAuto();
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
            Events[nameof(EventOpen)].guiName = Localizer.Format("#DishNet_Activate");
            Events[nameof(EventClose)].guiName = Localizer.Format("#DishNet_Deactivate");
            Actions[nameof(ActionOpen)].guiName = Localizer.Format("#DishNet_Activate");
            Actions[nameof(ActionClose)].guiName = Localizer.Format("#DishNet_Deactivate");
            Actions[nameof(ActionToggle)].guiName = Localizer.Format("#DishNet_Toggle");
            Fields[nameof(GUI_OmniRange)].guiActive = Mode1OmniRange > 0f;
            Fields[nameof(GUI_DishRange)].guiActive = IsDish;
            Events[nameof(EventTarget)].guiActive = Events[nameof(EventTarget)].guiActiveEditor = IsDish;
            Fields[nameof(GUI_Target)].guiActiveUnfocused = IsDish;
            if (IsDish && string.IsNullOrEmpty(RTAntennaTarget)) RTAntennaTarget = DishTarget.Home.ToString();
            UpdateTargetName();
            Fields[nameof(GUI_EnergyReq)].guiActive = EnergyCost > 0f;
            ModuleDishNetTransmitter.JoinGroup(this, buttons: false);
            _transmitter = part.FindModuleImplementing<ModuleDataTransmitter>();
            FindDeployFx();
            if (StockSwitched)
            {
                FollowStock();
                UpdateControls();
            }
            else
            {
                SetState(IsRTActive);
            }
        }

        /// <summary>
        /// Turns the antenna on or off and runs its deploy animation to match. On a stock-switched
        /// antenna it does nothing: stock's Extend and Retract do this.
        /// </summary>
        public void SetState(bool on)
        {
            if (StockSwitched) return;
            bool was = IsRTActive;
            IsRTActive = on && !IsRTBroken;
            if (IsRTActive != was) DishNetNetwork.Changed();
            if (!HighLogic.LoadedSceneIsFlight) IsRTPowered = IsRTActive;
            UpdateControls();
            UpdateGui();
            if (_deployFx.Count > 0)
            {
                if (_animating != null) StopCoroutine(_animating);
                _animating = StartCoroutine(Animate(IsRTActive ? 1f : 0f));
            }
        }

        /// <summary>Shows the buttons and actions that apply now; none on a stock-switched antenna.</summary>
        private void UpdateControls()
        {
            bool own = !StockSwitched;
            bool canOpen = own && !IsRTActive && !IsRTBroken;
            bool canClose = own && IsRTActive && !IsRTBroken && !IsNonRetractable;
            Events[nameof(EventOpen)].guiActive = Events[nameof(EventOpen)].active = canOpen;
            Events[nameof(EventClose)].guiActive = Events[nameof(EventClose)].active = canClose;
            Events[nameof(EventEditorOpen)].guiActiveEditor = canOpen;
            Events[nameof(EventEditorClose)].guiActiveEditor = own && IsRTActive && !IsRTBroken;
            Events[nameof(OverrideOpen)].guiActiveUnfocused = canOpen;
            Events[nameof(OverrideClose)].guiActiveUnfocused = canClose;
            Actions[nameof(ActionClose)].active = Actions[nameof(ActionToggle)].active = own && !IsRTBroken && !IsNonRetractable;
            Actions[nameof(ActionOpen)].active = own && !IsRTBroken;
        }

        private bool Animating
        {
            get
            {
                foreach (IScalarModule fx in _deployFx)
                    if (fx.IsMoving()) return true;
                foreach (ModuleDeployablePart d in _deployables)
                    if (d.IsMoving()) return true;
                return false;
            }
        }

        /// <summary>
        /// Opens the target picker on this dish (§4, "Picking a target"). Opening it isn't a
        /// command, so LightLag's rules in <c>GameData/DishNet/LightLag.cfg</c> exempt this button
        /// and delay the pick made in the picker instead.
        /// </summary>
        [KSPEvent(guiActive = true, guiActiveEditor = true, guiName = "#DishNet_Target")]
        public void EventTarget() => UI.TargetPicker.Open(this);

        /// <summary>Sets the dish's target from its saved form (a Guid string, <see cref="DishTarget"/>).</summary>
        public void SetTarget(string target)
        {
            target = target ?? "";
            if (target == RTAntennaTarget) return;
            RTAntennaTarget = target;
            UpdateTargetName();
            DishNetNetwork.Changed();
        }

        /// <summary>
        /// "Target: Kerbin"; for a network, with the member in use: "Target: Mun Relays (Relay 2)". The
        /// button and the target line both show it.
        /// </summary>
        private void UpdateTargetName()
        {
            DishTarget target = Target;
            string name = target.DisplayName;
            if (target.Kind == TargetKind.Network && HighLogic.LoadedSceneIsFlight)
            {
                global::Vessel aim = DishNetwork.Instance?.AimOf(DishNet.Network.Dish.KeyOf(part.flightID, part.Modules.IndexOf(this)));
                name = Localizer.Format("#DishNet_TargetVia", name, aim != null ? aim.GetDisplayName() : Localizer.Format("#DishNet_Target_NoMember"));
            }
            Events[nameof(EventTarget)].guiName = Localizer.Format("#DishNet_TargetIs", name);
            GUI_Target = name;
        }

        private float _nextTargetName;

        [KSPEvent(guiActive = true, guiName = "#DishNet_Activate")]
        public void EventOpen() { if (!Animating) SetState(true); }

        [KSPEvent(guiActive = true, guiName = "#DishNet_Deactivate")]
        public void EventClose() { if (!Animating) SetState(false); }

        [KSPEvent(guiActive = false, guiActiveEditor = true, guiName = "#DishNet_EditorOpen")]
        public void EventEditorOpen() => SetState(true);

        [KSPEvent(guiActive = false, guiActiveEditor = true, guiName = "#DishNet_EditorClose")]
        public void EventEditorClose() => SetState(false);

        [KSPEvent(guiActiveUnfocused = true, externalToEVAOnly = true, unfocusedRange = 5f, guiName = "#DishNet_ForceOpen")]
        public void OverrideOpen() => EventOpen();

        [KSPEvent(guiActiveUnfocused = true, externalToEVAOnly = true, unfocusedRange = 5f, guiName = "#DishNet_ForceClose")]
        public void OverrideClose() => EventClose();

        [KSPAction("#DishNet_Activate")]
        public void ActionOpen(KSPActionParam param) => EventOpen();

        [KSPAction("#DishNet_Deactivate")]
        public void ActionClose(KSPActionParam param) => EventClose();

        [KSPAction("#DishNet_Toggle")]
        public void ActionToggle(KSPActionParam param)
        {
            if (IsRTActive) EventClose(); else EventOpen();
        }

        public void Update()
        {
            if (StockSwitched && FollowStock()) UpdateGui();
            // Once a second: a network target's member changes with the network, and stock hides the
            // button without control (it isn't guiActiveUncommand), so the target line takes its place.
            if (IsDish && Time.time >= _nextTargetName && HighLogic.LoadedSceneIsFlight)
            {
                _nextTargetName = Time.time + 1f;
                if (Target.Kind == TargetKind.Network) UpdateTargetName();
                Fields[nameof(GUI_Target)].guiActive = vessel != null && !vessel.IsControllable;
            }
        }

        /// <summary>RemoteTech's constant draw: an active antenna takes EnergyCost EC/s, and is unpowered below 90% of it.</summary>
        public void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight) return;
            if (IsRTBroken || !IsRTActive)
            {
                IsRTPowered = false;
            }
            else if (EnergyCost <= 0f)
            {
                IsRTPowered = true;
            }
            else
            {
                string error = "";
                double got = resHandler.UpdateModuleResourceInputs(ref error, 1.0, 0.9, true, false, false);
                IsRTPowered = got >= 0.9;
            }
            UpdateGui();
        }

        /// <summary>
        /// Takes on and broken from stock's module: on while every deployable is extending or
        /// extended, broken while any is broken (by wind, or a failure mod). An engineer's repair
        /// leaves it retracted, so off. Returns whether anything changed. The saved
        /// <c>IsRTActive</c> and <c>IsRTBroken</c> then serve unloaded vessels.
        /// </summary>
        private bool FollowStock()
        {
            bool broken = false, on = true;
            foreach (ModuleDeployablePart d in _deployables)
            {
                ModuleDeployablePart.DeployState st = d.deployState;
                if (st == ModuleDeployablePart.DeployState.BROKEN) broken = true;
                if (st != ModuleDeployablePart.DeployState.EXTENDED && st != ModuleDeployablePart.DeployState.EXTENDING) on = false;
            }
            on &= !broken;
            if (broken == IsRTBroken && on == IsRTActive) return false;
            if (broken != IsRTBroken && HighLogic.LoadedSceneIsFlight)
                Log.Info($"{part.partInfo?.title} on {vessel?.vesselName}: {(broken ? "broken" : "repaired")}");
            IsRTBroken = broken;
            IsRTActive = on;
            if (!HighLogic.LoadedSceneIsFlight) IsRTPowered = IsRTActive;
            return true;
        }

        private void UpdateGui()
        {
            GUI_Status = _transmitter != null && _transmitter.IsBusy() ? _transmitter.statusText
                : IsRTBroken ? Localizer.Format("#DishNet_Status_Broken")
                : !IsRTActive ? Localizer.Format("#DishNet_Status_Off")
                : Animating ? Localizer.Format("#DishNet_Status_Moving")
                : !Extended ? Localizer.Format("#DishNet_Status_Stowed")
                : HighLogic.LoadedSceneIsFlight && !IsRTPowered ? Localizer.Format("#DishNet_Status_NoPower")
                : Localizer.Format("#DishNet_Status_On");
            GUI_OmniRange = Format.Distance(HighLogic.LoadedSceneIsFlight ? Omni : (IsRTActive ? Mode1OmniRange : Mode0OmniRange));
            GUI_DishRange = Format.Distance(HighLogic.LoadedSceneIsFlight ? Dish : Math.Max(0.0, IsRTActive ? Mode1DishRange : Mode0DishRange));
            GUI_EnergyReq = Format.Rate(Consumption);
        }

        public override string GetInfo()
        {
            var info = new StringBuilder();
            if (Mode1OmniRange > 0f)
                info.AppendLine(RangeInfo("#DishNet_Info_Omni", Mode0OmniRange, Mode1OmniRange));
            if (Mode1DishRange > 0f)
            {
                info.AppendLine(RangeInfo("#DishNet_Info_Dish", Mode0DishRange, Mode1DishRange));
                info.AppendLine(Localizer.Format("#DishNet_Info_Cone", DishAngle.ToString("0.###")));
            }
            if (IsRTActive) info.AppendLine(Localizer.Format("#DishNet_Info_DefaultOn"));
            if (IsNonRetractable) info.AppendLine(Localizer.Format("#DishNet_Info_NonRetractable"));
            if (EnergyCost > 0f) info.AppendLine(Localizer.Format("#DishNet_Info_Energy", Format.Rate(EnergyCost)));
            return info.ToString().TrimEnd();
        }

        /// <summary>A range line for the part info: just the range, or "off / on" when the antenna has a range while off.</summary>
        private static string RangeInfo(string key, float off, float on) =>
            off > 0f
                ? Localizer.Format(key + "_OffOn", Format.Distance(off), Format.Distance(on))
                : Localizer.Format(key, Format.Distance(on));

        /// <summary>
        /// Sets an auto antenna's numbers from the part's stock transmitter, by RemoteTech's tiers
        /// (docs/DESIGN.md §6, step 3). Runs while the part is first compiled: the transmitter comes
        /// earlier in the part's modules, so it's already loaded.
        /// </summary>
        private void ApplyAuto()
        {
            ModuleDataTransmitter stock = part.FindModuleImplementing<ModuleDataTransmitter>();
            if (stock == null) return;
            TierAntenna tier = AntennaTiers.For(stock.antennaType, stock.antennaPower);
            Mode0OmniRange = 0f;
            Mode1OmniRange = (float)tier.Omni;
            Mode0DishRange = tier.Dish > 0.0 ? 0f : -1f;
            Mode1DishRange = tier.Dish > 0.0 ? (float)tier.Dish : -1f;
            DishAngle = (float)tier.Angle;
            EnergyCost = (float)tier.EnergyCost;

            AutoSummary = $"{stock.antennaType} {stock.antennaPower:0.###E+0} → {tier.Summary}";
        }

        public string GetContractObjectiveType() => "Antenna";
        public bool CheckContractObjectiveValidity() => true;

        /// <summary>
        /// The animation modules named by <c>DeployFxModules</c>, by index (RemoteTech took every
        /// scalar module on the part), or without it the part's stock <c>ModuleDeployableAntenna</c>. A stock deployable keeps its own buttons and actions, in
        /// stock's place under the part-menu section; only its status line is hidden, since this
        /// module's status covers it. Any other module's buttons and actions are hidden, so this
        /// module is the only thing that moves it.
        /// </summary>
        private void FindDeployFx()
        {
            _deployFx.Clear();
            _deployables.Clear();
            int[] indices = DeployFxIndices;
            if (indices == null || indices.Length == 0)
            {
                // No DeployFxModules: most mod configs (RT's own for NFE, and auto antennas) don't name
                // one, so a stock deployable on the part is the switch, as on stock's antennas. Unity's
                // copy of the prefab turns an unset array into an empty one, so empty means unset too.
                int deployable = part.Modules.IndexOf(part.FindModuleImplementing<ModuleDeployableAntenna>());
                if (deployable < 0) return;
                indices = new[] { deployable };
            }
            foreach (int i in indices)
            {
                if (i < 0 || i >= part.Modules.Count || !(part.Modules[i] is IScalarModule fx))
                {
                    Log.Warn($"{part.partInfo?.name}: DeployFxModules index {i} isn't an animation module");
                    continue;
                }
                if (fx is ModuleDeployablePart deployable)
                {
                    // Stock's own OnStart shows the status line from showStatus, so clear both.
                    deployable.showStatus = false;
                    deployable.Fields["status"].guiActive = deployable.Fields["status"].guiActiveEditor = false;
                    _deployables.Add(deployable);
                }
                else
                {
                    fx.SetUIRead(false);
                    fx.SetUIWrite(false);
                    _deployFx.Add(fx);
                }
            }
        }

        /// <summary>Moves the antenna's animations to <paramref name="target"/> (0 in, 1 out), a step each frame.</summary>
        private IEnumerator Animate(float target)
        {
            while (true)
            {
                bool done = true;
                foreach (IScalarModule fx in _deployFx)
                {
                    if (Mathf.Abs(fx.GetScalar - target) <= 0.01f) continue;
                    if (fx.CanMove) fx.SetScalar(target);
                    done = false;
                }
                if (done) break;
                yield return null;
            }
            _animating = null;
        }
    }
}

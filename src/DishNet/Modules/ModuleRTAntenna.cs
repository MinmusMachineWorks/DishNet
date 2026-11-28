using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using KSP.Localization;
using UnityEngine;

namespace DishNet.Modules
{
    /// <summary>
    /// An antenna the player turns on and off. RemoteTech's module name and config keys, so RT's
    /// part configs work unchanged (docs/DESIGN.md §6, layer 1). Omnis only for now: the dish
    /// keys are read and shown but don't make links yet.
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

        [KSPField(isPersistant = true)] public bool IsRTActive = false;
        [KSPField(isPersistant = true)] public bool IsRTPowered = false;
        [KSPField(isPersistant = true)] public bool IsRTBroken = false;
        [KSPField(isPersistant = true)] public bool IsNonRetractable = false;
        /// <summary>The dish target, kept as RemoteTech saves it (a Guid string).</summary>
        [KSPField(isPersistant = true)] public string RTAntennaTarget = Guid.Empty.ToString();

        [KSPField(guiName = "#DishNet_Status", guiActive = true)] public string GUI_Status = "";
        [KSPField(guiName = "#DishNet_OmniRange", guiActive = true)] public string GUI_OmniRange = "";
        [KSPField(guiName = "#DishNet_EnergyReq", guiActive = true)] public string GUI_EnergyReq = "";

        /// <summary>Indices of the part's animation modules this antenna drives (RT's <c>DeployFxModules</c>).</summary>
        public int[] DeployFxIndices;

        private readonly List<IScalarModule> _deployFx = new List<IScalarModule>();
        private List<PartResourceDefinition> _consumed;
        private Coroutine _animating;

        /// <summary>The omni range now, in meters: 0 when broken, off or unpowered.</summary>
        public double Omni => IsRTBroken ? 0.0 : (IsRTActive && IsRTPowered ? Mode1OmniRange : Mode0OmniRange);

        /// <summary>EC per second while on.</summary>
        public double Consumption => IsRTBroken || !IsRTActive ? 0.0 : EnergyCost;

        /// <summary>The omni an unloaded vessel's antenna has, from its saved state.</summary>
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

        /// <summary>Whether the antenna is on and powered, so its part's transmitter may send science.</summary>
        public bool CanTransmitScience => !IsRTBroken && IsRTActive && IsRTPowered;

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            if (node.HasValue("DeployFxModules"))
                DeployFxIndices = KSPUtil.ParseArray<int>(node.GetValue("DeployFxModules"), int.Parse);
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
            Fields[nameof(GUI_EnergyReq)].guiActive = EnergyCost > 0f;
            FindDeployFx();
            SetState(IsRTActive);
        }

        /// <summary>Turns the antenna on or off and runs its deploy animation to match.</summary>
        public void SetState(bool on)
        {
            IsRTActive = on && !IsRTBroken;
            bool canOpen = !IsRTActive && !IsRTBroken;
            bool canClose = IsRTActive && !IsRTBroken && !IsNonRetractable;
            Events[nameof(EventOpen)].guiActive = Events[nameof(EventOpen)].active = canOpen;
            Events[nameof(EventClose)].guiActive = Events[nameof(EventClose)].active = canClose;
            Events[nameof(EventEditorOpen)].guiActiveEditor = canOpen;
            Events[nameof(EventEditorClose)].guiActiveEditor = IsRTActive && !IsRTBroken;
            Events[nameof(OverrideOpen)].guiActiveUnfocused = canOpen;
            Events[nameof(OverrideClose)].guiActiveUnfocused = canClose;
            Actions[nameof(ActionClose)].active = Actions[nameof(ActionToggle)].active = !IsRTBroken && !IsNonRetractable;
            Actions[nameof(ActionOpen)].active = !IsRTBroken;
            if (!HighLogic.LoadedSceneIsFlight) IsRTPowered = IsRTActive;
            UpdateGui();
            if (_deployFx.Count > 0)
            {
                if (_animating != null) StopCoroutine(_animating);
                _animating = StartCoroutine(Animate(IsRTActive ? 1f : 0f));
            }
        }

        private bool Animating
        {
            get
            {
                foreach (IScalarModule fx in _deployFx)
                    if (fx.IsMoving()) return true;
                return false;
            }
        }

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

        private void UpdateGui()
        {
            GUI_Status = IsRTBroken ? Localizer.Format("#DishNet_Status_Broken")
                : !IsRTActive ? Localizer.Format("#DishNet_Status_Off")
                : HighLogic.LoadedSceneIsFlight && !IsRTPowered ? Localizer.Format("#DishNet_Status_NoPower")
                : Localizer.Format("#DishNet_Status_On");
            GUI_OmniRange = Format.Distance(HighLogic.LoadedSceneIsFlight ? Omni : (IsRTActive ? Mode1OmniRange : Mode0OmniRange));
            GUI_EnergyReq = Format.Rate(Consumption);
        }

        public override string GetInfo()
        {
            var info = new StringBuilder();
            if (Mode1OmniRange > 0f)
                info.AppendLine(Localizer.Format("#DishNet_Info_Omni", Format.Distance(Mode0OmniRange), Format.Distance(Mode1OmniRange)));
            if (Mode1DishRange > 0f)
            {
                info.AppendLine(Localizer.Format("#DishNet_Info_Dish", Format.Distance(Mode0DishRange), Format.Distance(Mode1DishRange)));
                info.AppendLine(Localizer.Format("#DishNet_Info_Cone", DishAngle.ToString("0.###")));
            }
            if (IsRTActive) info.AppendLine(Localizer.Format("#DishNet_Info_DefaultOn"));
            if (IsNonRetractable) info.AppendLine(Localizer.Format("#DishNet_Info_NonRetractable"));
            if (EnergyCost > 0f) info.AppendLine(Localizer.Format("#DishNet_Info_Energy", Format.Rate(EnergyCost)));
            return info.ToString().TrimEnd();
        }

        public string GetContractObjectiveType() => "Antenna";
        public bool CheckContractObjectiveValidity() => true;

        /// <summary>The animation modules named by <c>DeployFxModules</c>, by index (RemoteTech took every scalar module on the part).</summary>
        private void FindDeployFx()
        {
            _deployFx.Clear();
            if (DeployFxIndices == null) return;
            foreach (int i in DeployFxIndices)
            {
                if (i < 0 || i >= part.Modules.Count || !(part.Modules[i] is IScalarModule fx))
                {
                    Log.Warn($"{part.partInfo?.name}: DeployFxModules index {i} isn't an animation module");
                    continue;
                }
                fx.SetUIRead(false);
                fx.SetUIWrite(false);
                _deployFx.Add(fx);
            }
        }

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

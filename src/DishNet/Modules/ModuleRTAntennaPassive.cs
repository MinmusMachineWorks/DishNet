using KSP.Localization;

namespace DishNet.Modules
{
    /// <summary>
    /// An always-on omni with no power draw, as on RemoteTech's probe cores. It works once
    /// <c>TechRequired</c> is researched (docs/DESIGN.md §12, pick 4).
    /// </summary>
    [KSPModule("#DishNet_PassiveAntenna")]
    public class ModuleRTAntennaPassive : PartModule
    {
        [KSPField] public float OmniRange = 0f;
        [KSPField] public string TechRequired = "None";

        [KSPField(guiName = "#DishNet_OmniRange", guiActive = true)] public string GUI_OmniRange = "";

        /// <summary>The omni range now: <c>OmniRange</c> once the tech is researched, else 0.</summary>
        public double Omni => Unlocked ? OmniRange : 0.0;

        /// <summary>
        /// RemoteTech's rule: unlocked with no tech named ("None"), outside career and science
        /// games, or once the node is researched.
        /// </summary>
        public bool Unlocked
        {
            get
            {
                if (string.IsNullOrEmpty(TechRequired) || TechRequired == "None") return true;
                if (HighLogic.CurrentGame == null || ResearchAndDevelopment.Instance == null) return true;
                if (HighLogic.CurrentGame.Mode != Game.Modes.CAREER && HighLogic.CurrentGame.Mode != Game.Modes.SCIENCE_SANDBOX) return true;
                return ResearchAndDevelopment.GetTechnologyState(TechRequired) == RDTech.State.Available;
            }
        }

        public override void OnStart(StartState state)
        {
            GUI_OmniRange = Format.Distance(Omni);
            ModuleDishNetTransmitter.JoinGroup(this, buttons: false);
        }

        public override string GetInfo()
        {
            if (OmniRange <= 0f) return "";
            string info = Localizer.Format("#DishNet_Info_Passive", Format.Distance(OmniRange));
            if (!string.IsNullOrEmpty(TechRequired) && TechRequired != "None")
                info += "\n" + Localizer.Format("#DishNet_Info_TechRequired", TechTitle(TechRequired));
            return info;
        }

        private static string TechTitle(string techId)
        {
            string title = ResearchAndDevelopment.GetTechnologyTitle(techId);
            return string.IsNullOrEmpty(title) ? techId : title;
        }
    }
}

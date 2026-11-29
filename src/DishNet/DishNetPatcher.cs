using System.Collections.Generic;
using CommNet;

namespace DishNet
{
    /// <summary>
    /// Takes stock CommNet out of the game at the main menu: stock's vessel module comes out of
    /// the module list (DishNet's, a subclass, stays), and the save's stock CommNetScenario is
    /// moved to a scene that never loads, so <see cref="DishNetScenario"/> runs in its place.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames | ScenarioCreationOptions.AddToAllMissionGames, GameScenes.MAINMENU)]
    public class DishNetPatcher : ScenarioModule
    {
        public override void OnAwake()
        {
            VesselModuleManager.RemoveModuleOfType(typeof(CommNetVessel));
            ProtoScenarioModule stock = StockScenario();
            if (stock != null && !IsPatched(stock)) Unload(stock);
        }

        /// <summary>The save's stock CommNetScenario entry, or null.</summary>
        internal static ProtoScenarioModule StockScenario()
        {
            List<ProtoScenarioModule> scenarios = HighLogic.CurrentGame?.scenarios;
            if (scenarios == null) return null;
            foreach (ProtoScenarioModule psm in scenarios)
                if (psm.moduleName == nameof(CommNetScenario)) return psm;
            return null;
        }

        internal static bool IsPatched(ProtoScenarioModule psm) => psm != null && psm.targetScenes.Contains(GameScenes.CREDITS);

        /// <summary>Moves stock's scenario to the credits scene and removes a running stock instance.</summary>
        internal static void Unload(ProtoScenarioModule psm = null)
        {
            psm = psm ?? StockScenario();
            if (psm != null)
            {
                Log.Detail("moving stock CommNetScenario out of play");
                psm.SetTargetScenes(new[] { GameScenes.CREDITS });
            }
            if (CommNetScenario.Instance != null && !(CommNetScenario.Instance is DishNetScenario))
            {
                Log.Detail("removing the running stock CommNetScenario");
                ScenarioRunner.RemoveModule(CommNetScenario.Instance);
            }
        }
    }
}

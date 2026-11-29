using CommNet;
using DishNet.Network;
using UnityEngine;

namespace DishNet
{
    /// <summary>
    /// Stock's CommNet scenario with DishNet's network and range model. Runs in every scene stock's
    /// does; does nothing when CommNet is off in the difficulty settings, as stock.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames | ScenarioCreationOptions.AddToAllMissionGames,
        GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.SPACECENTER, GameScenes.EDITOR)]
    public class DishNetScenario : CommNetScenario
    {
        private DishNetNetwork _network;
        private CommNetUI _ui;

        public static DishNetScenario Current => Instance as DishNetScenario;

        public override void OnAwake()
        {
            ProtoScenarioModule stock = DishNetPatcher.StockScenario();
            if (stock != null && !DishNetPatcher.IsPatched(stock))
            {
                DishNetPatcher.Unload(stock);
                CommNetNetwork running = FindObjectOfType<CommNetNetwork>();
                if (running != null && !(running is DishNetNetwork)) DestroyImmediate(running);
            }
            if (CommNetEnabled) base.OnAwake(); // sets Instance
        }

        protected override void Start()
        {
            if (!CommNetEnabled) return;
            Config.Load();
            RangeModel = new DishRangeModel();
            _ui = gameObject.AddComponent<MapUI.DishNetUI>();
            _network = gameObject.AddComponent<DishNetNetwork>();
            Integration.LightLagHook.Register();
            GameEvents.OnKSCFacilityUpgraded.Add(OnFacilityUpgraded);
            Log.Detail($"started in {HighLogic.LoadedScene}");
        }

        public void OnDestroy()
        {
            GameEvents.OnKSCFacilityUpgraded.Remove(OnFacilityUpgraded);
            if (_network != null) Destroy(_network);
            if (_ui != null) Destroy(_ui);
        }

        private void OnFacilityUpgraded(Upgradeables.UpgradeableFacility facility, int level)
        {
            if (facility == null || facility.id == null || !facility.id.Contains("TrackingStation")) return;
            Stations.Refresh();
            _network?.RequestRebuild();
        }
    }
}

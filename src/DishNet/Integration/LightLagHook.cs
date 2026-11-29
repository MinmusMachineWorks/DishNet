using System;
using System.Reflection;
using CommNet;

namespace DishNet.Integration
{
    /// <summary>
    /// Gives LightLag DishNet's command path (docs/DESIGN.md §8), and reads LightLag's queue for
    /// the target picker's picks on their way, by reflection, so DishNet runs without LightLag.
    /// With an older LightLag (no <c>SetCommandPathProvider</c>), LightLag measures along
    /// <c>ControlPath</c>; with no <c>GetQueue</c>, the picker shows no pick on its way.
    /// </summary>
    internal static class LightLagHook
    {
        private static bool _done;

        public static void Register()
        {
            if (_done) return;
            _done = true;
            Type api = FindType("LightLag.LightLagAPI");
            if (api == null) return;
            MethodInfo set = api.GetMethod("SetCommandPathProvider", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(Func<global::Vessel, CommPath>) }, null);
            if (set == null)
            {
                Log.Warn("this LightLag has no SetCommandPathProvider; its delay follows ControlPath, not the command path");
                return;
            }
            set.Invoke(null, new object[] { new Func<global::Vessel, CommPath>(CommandPath) });
            Log.Info("LightLag measures delay along DishNet's command path");
        }

        private static readonly ConfigNode[] NoQueue = new ConfigNode[0];
        private static MethodInfo _getQueue;
        private static bool _queueLookedUp;

        /// <summary>
        /// The vessel's LightLag queue, as <c>LightLagAPI.GetQueue</c> gives it (each command's
        /// saved node); empty without LightLag, or with one that has no <c>GetQueue</c>.
        /// </summary>
        public static ConfigNode[] Queue(Guid vesselId)
        {
            if (!_queueLookedUp)
            {
                _queueLookedUp = true;
                _getQueue = FindType("LightLag.LightLagAPI")?.GetMethod("GetQueue", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Guid) }, null);
            }
            if (_getQueue == null) return NoQueue;
            try
            {
                return _getQueue.Invoke(null, new object[] { vesselId }) as ConfigNode[] ?? NoQueue;
            }
            catch (Exception e)
            {
                Log.Warn($"LightLag's GetQueue failed, so the picker won't show picks on their way: {e.InnerException?.Message ?? e.Message}");
                _getQueue = null;
                return NoQueue;
            }
        }

        private static CommPath CommandPath(global::Vessel vessel) =>
            vessel?.connection is Vessel.DishNetVessel dish ? dish.CommandPath : null;

        private static Type FindType(string name)
        {
            foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
            {
                Type type = loaded.assembly.GetType(name, false);
                if (type != null) return type;
            }
            return null;
        }
    }
}

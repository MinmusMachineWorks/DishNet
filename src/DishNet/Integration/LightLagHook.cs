using System;
using System.Reflection;
using CommNet;

namespace DishNet.Integration
{
    /// <summary>
    /// Gives LightLag DishNet's command path (docs/DESIGN.md §8), by reflection, so DishNet runs
    /// without LightLag. With an older LightLag (no <c>SetCommandPathProvider</c>), LightLag
    /// measures along <c>ControlPath</c>.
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

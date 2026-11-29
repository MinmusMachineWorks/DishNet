using System;
using System.Collections.Generic;

namespace DishNet.Network
{
    /// <summary>
    /// The save's networks (docs/DESIGN.md §4): named groups of vessels a dish can target. This is
    /// Mission Control's list of names and ids; which vessel is in which network is saved on the
    /// vessel (<see cref="Modules.ModuleDishNetNetwork"/>).
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.EDITOR, GameScenes.TRACKSTATION, GameScenes.SPACECENTER)]
    public class DishNetworks : ScenarioModule
    {
        private static readonly Dictionary<Guid, string> Names = new Dictionary<Guid, string>();

        /// <summary>Every network, by name.</summary>
        public static List<KeyValuePair<Guid, string>> All()
        {
            var list = new List<KeyValuePair<Guid, string>>(Names);
            list.Sort((a, b) => string.Compare(a.Value, b.Value, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public static bool Has(Guid id) => Names.ContainsKey(id);

        /// <summary>The network's name, or null for no such network.</summary>
        public static string NameOf(Guid id) => Names.TryGetValue(id, out string name) ? name : null;

        /// <summary>Adds a network, or returns the one with that name.</summary>
        public static Guid Create(string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name)) return Guid.Empty;
            foreach (KeyValuePair<Guid, string> n in Names)
                if (string.Equals(n.Value, name, StringComparison.CurrentCultureIgnoreCase)) return n.Key;
            Guid id = Guid.NewGuid();
            Names[id] = name;
            Log.Info($"network created: {name}");
            return id;
        }

        public override void OnLoad(ConfigNode node)
        {
            Names.Clear();
            foreach (ConfigNode n in node.GetNodes("NETWORK"))
            {
                string id = n.GetValue("id"), name = n.GetValue("name");
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) continue;
                try { Names[new Guid(id)] = name; }
                catch (FormatException) { Log.Warn($"network {name}: bad id {id}"); }
            }
        }

        public override void OnSave(ConfigNode node)
        {
            foreach (KeyValuePair<Guid, string> n in Names)
            {
                ConfigNode entry = node.AddNode("NETWORK");
                entry.AddValue("id", n.Key.ToString());
                entry.AddValue("name", n.Value);
            }
        }
    }
}

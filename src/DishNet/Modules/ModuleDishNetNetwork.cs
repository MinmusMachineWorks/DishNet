using System;
using System.Collections.Generic;
using DishNet.Network;
using KSP.Localization;
using UnityEngine;

namespace DishNet.Modules
{
    /// <summary>
    /// The vessel's network (docs/DESIGN.md §4, "Networks"), on every command part. Its
    /// "Network:" button cycles no network, the save's networks and "New network…", in the VAB and
    /// in flight. Membership is Mission Control's bookkeeping, so the button is <c>skip_control</c>:
    /// it works without a signal and LightLag doesn't delay it. It sets every command part on the
    /// vessel; <see cref="Vessel.DishNetVessel"/> reads the first one. In the VAB, a command part
    /// attached to the craft takes the craft's network.
    /// </summary>
    [KSPModule("#DishNet_NetworkModule")]
    public class ModuleDishNetNetwork : PartModule
    {
        private const string InputLock = "DishNet_NetworkName";

        /// <summary>The network's id (a Guid string); empty for none.</summary>
        [KSPField(isPersistant = true)] public string NetworkId = "";

        /// <summary>The network this part names, or empty when it names none (or one that no longer exists).</summary>
        public Guid Network => Read(NetworkId);

        /// <summary>The network an unloaded vessel's part names, from its saved state.</summary>
        public static Guid NetworkUnloaded(ProtoPartModuleSnapshot snapshot)
        {
            string saved = "";
            snapshot?.moduleValues?.TryGetValue(nameof(NetworkId), ref saved);
            return Read(saved);
        }

        /// <summary>The network a saved vessel is in: what its first part with this module names, as <see cref="Vessel.DishNetVessel"/> reads it.</summary>
        public static Guid NetworkOf(ProtoVessel vessel)
        {
            if (vessel?.protoPartSnapshots == null) return Guid.Empty;
            foreach (ProtoPartSnapshot part in vessel.protoPartSnapshots)
                foreach (ProtoPartModuleSnapshot module in part.modules)
                    if (module.moduleName == nameof(ModuleDishNetNetwork))
                    {
                        Guid network = NetworkUnloaded(module);
                        if (network != Guid.Empty) return network;
                    }
            return Guid.Empty;
        }

        private static Guid Read(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return Guid.Empty;
            try
            {
                var id = new Guid(saved);
                return DishNetworks.Has(id) ? id : Guid.Empty;
            }
            catch (FormatException) { return Guid.Empty; }
        }

        public override void OnStart(StartState state)
        {
            ModuleDishNetTransmitter.JoinGroup(this);
            if (HighLogic.LoadedSceneIsEditor) GameEvents.onEditorPartEvent.Add(OnEditorPartEvent);
            UpdateName();
        }

        /// <summary>
        /// When this part is attached to the craft, alone or in a subassembly, it takes the network
        /// of the craft's other command parts (none included), so every command part agrees.
        /// </summary>
        private void OnEditorPartEvent(ConstructionEventType type, Part attached)
        {
            if (type != ConstructionEventType.PartAttached || attached == null || !InTree(part, attached)) return;
            List<Part> parts = EditorLogic.fetch?.ship?.parts;
            if (parts == null) return;
            foreach (Part p in parts)
            {
                if (InTree(p, attached)) continue;
                ModuleDishNetNetwork other = p.FindModuleImplementing<ModuleDishNetNetwork>();
                if (other == null) continue;
                if (NetworkId != other.NetworkId) Log.Detail($"network of attached {part.partInfo?.name}: the craft's ({(other.Network == Guid.Empty ? "none" : DishNetworks.NameOf(other.Network))})");
                NetworkId = other.NetworkId;
                UpdateName();
                return;
            }
        }

        /// <summary>Whether <paramref name="p"/> is <paramref name="root"/> or below it.</summary>
        private static bool InTree(Part p, Part root)
        {
            for (Part q = p; q != null; q = q.parent)
                if (q == root) return true;
            return false;
        }

        [KSPEvent(guiActive = true, guiActiveEditor = true, guiActiveUncommand = true, category = "skip_control", guiName = "#DishNet_Network")]
        public void EventNetwork()
        {
            List<KeyValuePair<Guid, string>> all = DishNetworks.All();
            Guid current = Network;
            int index = current == Guid.Empty ? -1 : all.FindIndex(n => n.Key == current);
            if (index + 1 < all.Count) SetAll(all[index + 1].Key);
            else AskName();
        }

        /// <summary>Puts the whole vessel in <paramref name="id"/> (empty for none).</summary>
        private void SetAll(Guid id)
        {
            string value = id == Guid.Empty ? "" : id.ToString();
            List<Part> parts = HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch?.ship?.parts : vessel?.parts;
            if (parts == null) parts = new List<Part> { part };
            Log.Detail($"network of {(HighLogic.LoadedSceneIsEditor ? "the craft" : vessel?.vesselName)}: {(id == Guid.Empty ? "none" : DishNetworks.NameOf(id))}");
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleDishNetNetwork network)
                    {
                        network.NetworkId = value;
                        network.UpdateName();
                    }
            DishNetNetwork.Changed();
        }

        /// <summary>Renames every loaded command part's "Network:" button, after a network is renamed or deleted (flight and the editor).</summary>
        public static void RefreshNames()
        {
            List<Part> parts = HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch?.ship?.parts : null;
            if (parts != null)
                foreach (Part p in parts) RefreshNames(p);
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.Vessels != null)
                foreach (global::Vessel v in FlightGlobals.Vessels)
                    if (v != null && v.loaded)
                        foreach (Part p in v.parts) RefreshNames(p);
        }

        private static void RefreshNames(Part p)
        {
            foreach (PartModule m in p.Modules)
                if (m is ModuleDishNetNetwork network) network.UpdateName();
        }

        private void UpdateName()
        {
            Guid id = Network;
            string name = id == Guid.Empty ? Localizer.Format("#DishNet_Network_None") : DishNetworks.NameOf(id);
            Events[nameof(EventNetwork)].guiName = Localizer.Format("#DishNet_NetworkIs", name);
        }

        /// <summary>Stock's text-entry dialog for a new network's name. Create makes it (or finds one by that name) and puts the vessel in it; No network, the cycle's next step, puts it in none.</summary>
        private void AskName()
        {
            string entered = "";
            InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT | ControlTypes.EDITOR_SOFT_LOCK, InputLock);
            PopupDialog.SpawnPopupDialog(
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new MultiOptionDialog("DishNetNewNetwork",
                    Localizer.Format("#DishNet_Network_NewPrompt"),
                    Localizer.Format("#DishNet_Network_NewTitle"),
                    HighLogic.UISkin,
                    new DialogGUITextInput("", false, 40, s => entered = s, 28f),
                    new DialogGUIHorizontalLayout(
                        new DialogGUIButton(Localizer.Format("#DishNet_Network_Create"), () =>
                        {
                            InputLockManager.RemoveControlLock(InputLock);
                            Guid id = DishNetworks.Create(entered);
                            SetAll(id);
                        }),
                        new DialogGUIButton(Localizer.Format("#DishNet_Network_NoneButton"), () =>
                        {
                            InputLockManager.RemoveControlLock(InputLock);
                            SetAll(Guid.Empty);
                        }))),
                false, HighLogic.UISkin);
        }

        private void OnDestroy()
        {
            GameEvents.onEditorPartEvent.Remove(OnEditorPartEvent);
            InputLockManager.RemoveControlLock(InputLock);
        }
    }
}

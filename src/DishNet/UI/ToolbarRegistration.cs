using ToolbarControl_NS;
using UnityEngine;

namespace DishNet.UI
{
    /// <summary>
    /// Registers DishNet with ToolbarControl once, at the main menu, so its settings list DishNet's
    /// button and the player can move it between stock's toolbar and Blizzy's
    /// (<see cref="TargetPicker"/> adds the button).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class ToolbarRegistration : MonoBehaviour
    {
        public void Start() => ToolbarControl.RegisterMod(TargetPicker.ToolbarId, "DishNet");
    }
}

using System;
using System.Collections.Generic;
using DishNet.UI;
using KSP.Localization;
using KSP.UI;
using KSP.UI.TooltipTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static DishNet.UI.Widgets;

namespace DishNet.MapUI
{
    /// <summary>
    /// The map options (docs/DESIGN.md §4, "Map options"), under DishNet's options icon in the comms
    /// row: every vessel (in flight only), target lines and potential targets, each a row of
    /// choices with the one in use lit. Stock's link mode and the cones are clicked through on their
    /// own icons, so they aren't here. Built with <see cref="Widgets"/>. A change is saved at once
    /// (<see cref="MapOptions.Save"/>).
    /// </summary>
    internal class MapOptionsPanel
    {
        private const float Width = 330f;

        private readonly Tooltip_Text _tooltipPrefab;
        private GameObject _root;
        private RectTransform _rect;
        private readonly ClickBlock _block = new ClickBlock("DishNetMapOptions");
        /// <summary>Each line's choices: its buttons and how to tell which one is in use.</summary>
        private readonly List<(Image[] backgrounds, TextMeshProUGUI[] labels, Func<int> current)> _lines = new List<(Image[], TextMeshProUGUI[], Func<int>)>();

        public MapOptionsPanel(Tooltip_Text tooltipPrefab) => _tooltipPrefab = tooltipPrefab;

        private bool Visible => _root != null && _root.activeSelf;

        /// <summary>Opens the panel just under <paramref name="under"/>, or closes it.</summary>
        public void Toggle(RectTransform under)
        {
            if (Visible)
            {
                Close();
                return;
            }
            if (_root == null && !Build()) return;
            _root.SetActive(true);
            _rect.SetAsLastSibling();
            var corners = new Vector3[4];
            under.GetWorldCorners(corners);
            _rect.position = corners[0];
            _rect.anchoredPosition += new Vector2(0f, -4f);
            UIMasterController.ClampToScreen(_rect, Vector2.zero);
            Refresh();
        }

        public void Close()
        {
            if (_root != null) _root.SetActive(false);
        }

        public void Destroy()
        {
            _block.Release();
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        /// <summary>
        /// Lights the choices in use, and keeps map clicks off what's under the panel; cheap, so it
        /// runs every frame (from the button's <c>Update</c>).
        /// </summary>
        public void Refresh()
        {
            _block.Update(_rect);
            if (!Visible) return;
            foreach (var (backgrounds, labels, current) in _lines)
            {
                int chosen = current();
                for (int i = 0; i < backgrounds.Length; i++)
                {
                    backgrounds[i].color = i == chosen ? Chosen : Choice;
                    labels[i].color = i == chosen ? Green : Dim;
                }
            }
        }

        private bool Build()
        {
            GameObject glass = Window("DishNetMapOptionsPanel", Width, Vector2.zero, out _root);
            if (glass == null) return false;
            _rect = (RectTransform)_root.transform;
            Header(glass.transform, _rect, Close).text = Localizer.Format("#DishNet_Map_Title");

            // The Tracking Station draws every vessel unless the camera is on the selected one, so it has no such choice.
            if (HighLogic.LoadedScene != GameScenes.TRACKSTATION)
                Choices(glass.transform, "#DishNet_Map_EveryVessel", "#DishNet_Map_EveryVessel_Tip", new[] { "#DishNet_Map_Off", "#DishNet_Map_On" },
                    () => MapOptions.Current.EveryVessel ? 1 : 0, i => MapOptions.Current.EveryVessel = i == 1);
            Choices(glass.transform, "#DishNet_Map_Targets", "#DishNet_Map_Targets_Tip", new[] { "#DishNet_Map_Off", "#DishNet_Map_Unlinked", "#DishNet_Map_All" },
                () => (int)MapOptions.Current.Targets, i => MapOptions.Current.Targets = (TargetShow)i);
            Choices(glass.transform, "#DishNet_Map_Potential", "#DishNet_Map_Potential_Tip", new[] { "#DishNet_Map_Off", "#DishNet_Map_On" },
                () => MapOptions.Current.PotentialTargets ? 1 : 0, i => MapOptions.Current.PotentialTargets = i == 1);

            _root.SetActive(false);
            return true;
        }

        /// <summary>A line of choices: its label on the left (the tooltip shows over the label only), then a button per choice; picking one sets it and saves.</summary>
        private void Choices(Transform parent, string label, string tip, string[] names, Func<int> current, Action<int> pick)
        {
            GameObject row = Group("Line", parent);
            Horizontal(row, 4f, new RectOffset(0, 0, 0, 0)).childAlignment = TextAnchor.MiddleLeft;
            // The tooltip is on the name alone, sized to its text, not on the choices or the gap before them.
            TextMeshProUGUI text = Text("Label", row.transform, Localizer.Format(label), 12f, Dim, FontStyles.UpperCase);
            text.raycastTarget = true;
            Tooltip(text.gameObject, _tooltipPrefab, Localizer.Format(tip));
            Group("Space", row.transform).AddComponent<LayoutElement>().flexibleWidth = 1f;

            var backgrounds = new Image[names.Length];
            var labels = new TextMeshProUGUI[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Button button = ChoiceButton(row.transform, Localizer.Format(names[i]), out labels[i]);
                backgrounds[i] = button.GetComponent<Image>();
                button.onClick.AddListener(() =>
                {
                    pick(index);
                    MapOptions.Save();
                    Refresh();
                });
            }
            _lines.Add((backgrounds, labels, current));
        }
    }
}

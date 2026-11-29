using System;
using System.Collections.Generic;
using System.Linq;
using KSP.Localization;
using KSP.UI;
using KSP.UI.TooltipTypes;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DishNet.MapUI
{
    /// <summary>
    /// The map options (docs/DESIGN.md §4, "Map options"), under DishNet's options icon in the comms
    /// row: every vessel (in flight only), target lines and potential targets, each a row of choices with the one in use
    /// lit. Stock's link mode and the cones are clicked through on their own icons, so they aren't
    /// here. Styled like LightLag's flight computer: green on dark
    /// glass, a monospace font if the game has one. A change is saved at once
    /// (<see cref="MapOptions.Save"/>).
    /// </summary>
    internal class MapOptionsPanel
    {
        private static readonly Color Green = new Color(0.49f, 1f, 0.54f);
        private static readonly Color Dim = new Color(0.31f, 0.68f, 0.36f);
        private static readonly Color Glass = new Color(0.043f, 0.059f, 0.047f, 0.95f);
        private static readonly Color Border = new Color(0.184f, 0.42f, 0.227f);
        private static readonly Color Line = new Color(0.118f, 0.239f, 0.141f);
        private static readonly Color Choice = new Color(0.063f, 0.102f, 0.071f, 1f);
        private static readonly Color Chosen = new Color(0.1f, 0.3f, 0.14f, 1f);
        private static readonly Color CloseGlass = new Color(0.3f, 0.09f, 0.09f, 1f);
        private const float Width = 330f;

        private static TMP_FontAsset _font;

        private readonly Tooltip_Text _tooltipPrefab;
        private GameObject _root;
        private RectTransform _rect;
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
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        /// <summary>Lights the choices in use; cheap, so it runs every frame while open.</summary>
        public void Refresh()
        {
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
            Canvas canvas = UIMasterController.Instance?.appCanvas;
            if (canvas == null) return false;
            if (_font == null) _font = FindFont();

            _root = new GameObject("DishNetMapOptionsPanel", typeof(RectTransform));
            _root.layer = canvas.gameObject.layer;
            _rect = (RectTransform)_root.transform;
            _rect.SetParent(canvas.transform, false);
            _rect.anchorMin = _rect.anchorMax = _rect.pivot = new Vector2(0f, 1f);
            _rect.sizeDelta = new Vector2(Width, 100f);
            _root.AddComponent<Image>().color = Border;
            Vertical(_root, 0f, new RectOffset(1, 1, 1, 1));
            _root.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject glass = Panel("Glass", _rect, Glass);
            Vertical(glass, 5f, new RectOffset(10, 10, 6, 10));

            GameObject header = Group("Header", glass.transform);
            Horizontal(header, 8f, new RectOffset(0, 0, 0, 2)).childAlignment = TextAnchor.MiddleLeft;
            TextMeshProUGUI title = Text("Title", header.transform, Localizer.Format("#DishNet_Map_Title"), 13f, Green, FontStyles.UpperCase);
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CloseButton(header.transform).onClick.AddListener(Close);
            Size(Panel("Rule", glass.transform, Line), -1f, 1f);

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

        /// <summary>A line: its label on the left (with the tooltip), then whatever goes in it.</summary>
        private GameObject LineRow(Transform parent, string label, string tip)
        {
            GameObject row = Group("Line", parent);
            Horizontal(row, 4f, new RectOffset(0, 0, 0, 0)).childAlignment = TextAnchor.MiddleLeft;
            TextMeshProUGUI text = Text("Label", row.transform, Localizer.Format(label), 12f, Dim, FontStyles.UpperCase);
            text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            if (_tooltipPrefab != null)
            {
                row.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
                var tooltip = row.AddComponent<TooltipController_Text>();
                tooltip.prefab = _tooltipPrefab;
                tooltip.RequireInteractable = false;
                tooltip.SetText(Localizer.Format(tip));
            }
            return row;
        }

        /// <summary>A line of choices; picking one sets it and saves.</summary>
        private void Choices(Transform parent, string label, string tip, string[] names, Func<int> current, Action<int> pick)
        {
            GameObject row = LineRow(parent, label, tip);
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

        // ---- building blocks, as in LightLag's flight computer ----

        private static TMP_FontAsset FindFont()
        {
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            TMP_FontAsset mono = fonts.FirstOrDefault(f => f.name.IndexOf("mono", StringComparison.OrdinalIgnoreCase) >= 0);
            return mono ?? TMP_Settings.defaultFontAsset;
        }

        private static GameObject Group(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject Panel(string name, Transform parent, Color color)
        {
            GameObject go = Group(name, parent);
            go.AddComponent<Image>().color = color;
            return go;
        }

        private static void Size(GameObject go, float width, float height)
        {
            var e = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (width >= 0) e.minWidth = e.preferredWidth = width;
            if (height >= 0) e.minHeight = e.preferredHeight = height;
        }

        private static VerticalLayoutGroup Vertical(GameObject go, float spacing, RectOffset padding)
        {
            var v = go.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = padding;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        private static HorizontalLayoutGroup Horizontal(GameObject go, float spacing, RectOffset padding)
        {
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = padding;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            return h;
        }

        private static TextMeshProUGUI Text(string name, Transform parent, string text, float size, Color color, FontStyles style = FontStyles.Normal)
        {
            GameObject go = Group(name, parent);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.enableWordWrapping = false;
            t.raycastTarget = false;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.text = text;
            return t;
        }

        private static Button ChoiceButton(Transform parent, string label, out TextMeshProUGUI text)
        {
            GameObject go = Panel("Choice", parent, Choice);
            Horizontal(go, 0f, new RectOffset(6, 6, 1, 1)).childAlignment = TextAnchor.MiddleCenter;
            Size(go, -1f, 20f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            button.colors = colors;
            text = Text("Text", go.transform, label, 11f, Dim, FontStyles.UpperCase);
            text.alignment = TextAlignmentOptions.Center;
            return button;
        }

        /// <summary>The ×: clear until the pointer is over it, then red glass.</summary>
        private static Button CloseButton(Transform parent)
        {
            GameObject go = Panel("Close", parent, Color.white);
            Size(go, 22f, 22f);
            Horizontal(go, 0f, new RectOffset(0, 0, 0, 0)).childAlignment = TextAnchor.MiddleCenter;
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            colors.highlightedColor = CloseGlass;
            colors.pressedColor = new Color(CloseGlass.r * 0.6f, CloseGlass.g * 0.6f, CloseGlass.b * 0.6f, 1f);
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
            TextMeshProUGUI text = Text("Text", go.transform, "×", 18f, Dim);
            text.alignment = TextAlignmentOptions.Center;
            return button;
        }
    }
}

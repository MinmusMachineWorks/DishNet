using System;
using System.Text;
using System.Linq;
using KSP.UI;
using KSP.UI.TooltipTypes;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DishNet.UI
{
    /// <summary>
    /// DishNet's uGUI building blocks, in LightLag's flight-computer look (green on dark glass, a
    /// monospace font if the game has one), shared by the map options panel and the target picker.
    /// Everything is built in code on KSP's app canvas, so it follows the UI scale, hides with F2
    /// and takes the clicks over it.
    /// </summary>
    internal static class Widgets
    {
        public static readonly Color Green = new Color(0.49f, 1f, 0.54f);
        public static readonly Color Dim = new Color(0.31f, 0.68f, 0.36f);
        public static readonly Color Amber = new Color(1f, 0.71f, 0.28f);
        public static readonly Color Grey = new Color(0.55f, 0.6f, 0.56f);
        public static readonly Color Glass = new Color(0.043f, 0.059f, 0.047f, 0.95f);
        public static readonly Color Border = new Color(0.184f, 0.42f, 0.227f);
        public static readonly Color Line = new Color(0.118f, 0.239f, 0.141f);
        public static readonly Color Choice = new Color(0.063f, 0.102f, 0.071f, 1f);
        public static readonly Color Chosen = new Color(0.1f, 0.3f, 0.14f, 1f);
        public static readonly Color CloseGlass = new Color(0.3f, 0.09f, 0.09f, 1f);
        public static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
        /// <summary>An action button inside a row (<see cref="ActionButton"/>): green-tinted glass, lighter under the pointer, darker pressed.</summary>
        public static readonly Color Action = new Color(0.11f, 0.24f, 0.14f, 1f);
        public static readonly Color ActionHover = new Color(0.2f, 0.42f, 0.25f, 1f);
        public static readonly Color ActionPressed = new Color(0.07f, 0.15f, 0.09f, 1f);
        /// <summary>A tag beside a name that isn't part of it, such as a vessel's network; also a network's own row.</summary>
        public static readonly Color Tag = new Color(0.45f, 0.72f, 0.95f);
        /// <summary><see cref="Tag"/>, lit: a network row that's the dish's target.</summary>
        public static readonly Color TagLit = new Color(0.68f, 0.88f, 1f);

        private static TMP_FontAsset _font;

        /// <summary>The characters past ASCII these panels draw: the close ×.</summary>
        private const string Symbols = "×";

        public static TMP_FontAsset Font
        {
            get
            {
                if (_font == null)
                {
                    TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                    TMP_FontAsset mono = fonts.FirstOrDefault(f => f.name.IndexOf("mono", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (mono != null) AddFallbacks(mono, fonts);
                    _font = mono ?? TMP_Settings.defaultFontAsset;
                }
                return _font;
            }
        }

        /// <summary>
        /// KSP's monospace font lacks some of <see cref="Symbols"/> (and the minus sign, so the
        /// picker's expander uses an ASCII "-"), which then draw as a missing glyph box: for each,
        /// a loaded font that has it (the default first) joins the monospace font's fallbacks,
        /// which TextMeshPro searches before its own. The font asset is shared with LightLag's
        /// flight computer, which does the same for its characters.
        /// </summary>
        private static void AddFallbacks(TMP_FontAsset font, TMP_FontAsset[] fonts)
        {
            var donors = new[] { TMP_Settings.defaultFontAsset }.Concat(fonts).Where(f => f != null && f != font);
            foreach (char c in Symbols)
            {
                if (TMP_FontUtilities.SearchForGlyph(font, c, out TMP_Glyph _) != null) continue;
                TMP_FontAsset donor = donors.FirstOrDefault(f => f.characterDictionary != null && f.characterDictionary.ContainsKey(c));
                if (donor == null)
                {
                    Log.Info($"widgets: no loaded font has '{c}' (U+{(int)c:X4})");
                    continue;
                }
                if (font.fallbackFontAssets == null) font.fallbackFontAssets = new System.Collections.Generic.List<TMP_FontAsset>();
                font.fallbackFontAssets.Add(donor);
                Log.Info($"widgets: font {font.name} lacks '{c}' (U+{(int)c:X4}), falling back to {donor.name}");
            }
        }

        /// <summary>
        /// A window on the app canvas: a one-pixel green border around dark glass, its top-left
        /// corner at <paramref name="position"/>, as tall as its content. Returns the glass, which
        /// lays its children out top to bottom; null with no canvas.
        /// </summary>
        public static GameObject Window(string name, float width, Vector2 position, out GameObject root)
        {
            root = null;
            Canvas canvas = UIMasterController.Instance?.appCanvas;
            if (canvas == null) return null;
            root = new GameObject(name, typeof(RectTransform));
            root.layer = canvas.gameObject.layer;
            var rect = (RectTransform)root.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, 100f);
            root.AddComponent<Image>().color = Border;
            Vertical(root, 0f, new RectOffset(1, 1, 1, 1));
            root.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            GameObject glass = Panel("Glass", rect, Glass);
            Vertical(glass, 5f, new RectOffset(10, 10, 6, 10));
            return glass;
        }

        /// <summary>A header line: the title (dragging it moves <paramref name="window"/>, kept on screen) and a ×.</summary>
        public static TextMeshProUGUI Header(Transform parent, RectTransform window, Action close, Action<Vector2> moved = null)
        {
            GameObject header = Group("Header", parent);
            Horizontal(header, 8f, new RectOffset(0, 0, 0, 2)).childAlignment = TextAnchor.MiddleLeft;
            header.AddComponent<Image>().color = Clear;
            WindowDrag drag = header.AddComponent<WindowDrag>();
            drag.Target = window;
            drag.Moved = moved;
            TextMeshProUGUI title = Text("Title", header.transform, "", 13f, Green, FontStyles.UpperCase);
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CloseButton(header.transform).onClick.AddListener(() => close());
            Rule(parent);
            return title;
        }

        /// <summary>
        /// A scrolling list <paramref name="height"/> tall: returns the content, which lays its
        /// children out top to bottom.
        /// </summary>
        public static RectTransform ScrollList(Transform parent, float height)
        {
            GameObject scroll = Group("Scroll", parent);
            Size(scroll, -1f, height);
            var scrollRect = scroll.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 30f;

            GameObject viewport = Group("Viewport", scroll.transform);
            var viewportRect = (RectTransform)viewport.transform;
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = viewportRect.offsetMax = Vector2.zero;
            viewport.AddComponent<RectMask2D>();
            // Takes the scroll wheel anywhere in the list, gaps included.
            viewport.AddComponent<Image>().color = Clear;

            GameObject content = Group("Content", viewport.transform);
            var contentRect = (RectTransform)content.transform;
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = contentRect.offsetMax = Vector2.zero;
            Vertical(content, 2f, new RectOffset(0, 0, 0, 0));
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = viewportRect;
            scrollRect.content = contentRect;
            return contentRect;
        }

        public static GameObject Group(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        public static GameObject Panel(string name, Transform parent, Color color)
        {
            GameObject go = Group(name, parent);
            go.AddComponent<Image>().color = color;
            return go;
        }

        /// <summary>A one-pixel line across.</summary>
        public static void Rule(Transform parent) => Size(Panel("Rule", parent, Line), -1f, 1f);

        public static void Size(GameObject go, float width, float height)
        {
            var e = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (width >= 0) e.minWidth = e.preferredWidth = width;
            if (height >= 0) e.minHeight = e.preferredHeight = height;
        }

        public static VerticalLayoutGroup Vertical(GameObject go, float spacing, RectOffset padding)
        {
            var v = go.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = padding;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Horizontal(GameObject go, float spacing, RectOffset padding)
        {
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = padding;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            return h;
        }

        public static TextMeshProUGUI Text(string name, Transform parent, string text, float size, Color color, FontStyles style = FontStyles.Normal)
        {
            GameObject go = Group(name, parent);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.enableWordWrapping = false;
            t.raycastTarget = false;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.text = text;
            return t;
        }

        /// <summary>A one-line text field of dark glass with a thin border, showing <paramref name="placeholder"/> while empty.</summary>
        public static TMP_InputField InputField(Transform parent, string placeholder)
        {
            GameObject go = Panel("Field", parent, Choice);
            Size(go, -1f, 20f);
            go.AddComponent<Outline>().effectColor = Border;

            GameObject area = Group("TextArea", go.transform);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(6f, 1f);
            areaRect.offsetMax = new Vector2(-6f, -1f);
            area.AddComponent<RectMask2D>();

            TextMeshProUGUI hint = Text("Placeholder", area.transform, placeholder, 12f, Grey, FontStyles.Italic);
            TextMeshProUGUI text = Text("Text", area.transform, "", 12f, Green);
            foreach (TextMeshProUGUI t in new[] { hint, text })
            {
                var rect = (RectTransform)t.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }

            var field = go.AddComponent<TMP_InputField>();
            field.textViewport = areaRect;
            field.textComponent = text;
            field.placeholder = hint;
            if (Font != null) field.fontAsset = Font;
            field.pointSize = 12f;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = 40;
            field.customCaretColor = true;
            field.caretColor = Green;
            field.selectionColor = new Color(Dim.r, Dim.g, Dim.b, 0.5f);
            field.targetGraphic = go.GetComponent<Image>();
            return field;
        }

        /// <summary>A small button of dark glass with its label centered, brighter under the pointer.</summary>
        public static Button ChoiceButton(Transform parent, string label, out TextMeshProUGUI text)
        {
            GameObject go = Panel("Choice", parent, Choice);
            Horizontal(go, 0f, new RectOffset(6, 6, 1, 1)).childAlignment = TextAnchor.MiddleCenter;
            Size(go, -1f, 20f);
            Button button = GlassButton(go);
            text = Text("Text", go.transform, label, 11f, Dim, FontStyles.UpperCase);
            text.alignment = TextAlignmentOptions.Center;
            return button;
        }

        /// <summary>
        /// A small button inside a row that is itself a button (the picker's Aim): its own colors
        /// and a one-pixel green border, so it reads apart from the row both at rest and under the
        /// pointer, when the row brightens too.
        /// </summary>
        public static Button ActionButton(Transform parent, string label)
        {
            GameObject go = Panel("Action", parent, Color.white);
            Horizontal(go, 0f, new RectOffset(6, 6, 1, 1)).childAlignment = TextAnchor.MiddleCenter;
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            ColorBlock colors = button.colors;
            colors.normalColor = Action;
            colors.highlightedColor = ActionHover;
            colors.pressedColor = ActionPressed;
            colors.selectedColor = Action;
            colors.colorMultiplier = 1f;
            SetColors(button, colors);
            Outline border = go.AddComponent<Outline>();
            border.effectColor = Border;
            border.effectDistance = new Vector2(1f, -1f);
            TextMeshProUGUI text = Text("Text", go.transform, label, 11f, Green, FontStyles.UpperCase);
            text.alignment = TextAlignmentOptions.Center;
            return button;
        }

        /// <summary>
        /// Gives a button its colors at once. Assigning <see cref="Selectable.colors"/> fades the
        /// tint from the default white over the fade time, so every button a list builds anew
        /// would flash white; the tint is set again with no fade.
        /// </summary>
        private static void SetColors(Button button, ColorBlock colors)
        {
            button.colors = colors;
            if (button.targetGraphic != null) button.targetGraphic.CrossFadeColor(colors.normalColor * colors.colorMultiplier, 0f, true, true);
        }

        /// <summary>Makes <paramref name="go"/>'s image a button that brightens under the pointer and dims when pressed.</summary>
        public static Button GlassButton(GameObject go)
        {
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.selectedColor = colors.normalColor;
            SetColors(button, colors);
            return button;
        }

        /// <summary>The ×: clear until the pointer is over it, then red glass.</summary>
        public static Button CloseButton(Transform parent)
        {
            GameObject go = Panel("Close", parent, Color.white);
            Size(go, 22f, 22f);
            Horizontal(go, 0f, new RectOffset(0, 0, 0, 0)).childAlignment = TextAnchor.MiddleCenter;
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            ColorBlock colors = button.colors;
            colors.normalColor = Clear;
            colors.highlightedColor = CloseGlass;
            colors.pressedColor = new Color(CloseGlass.r * 0.6f, CloseGlass.g * 0.6f, CloseGlass.b * 0.6f, 1f);
            colors.selectedColor = colors.normalColor;
            SetColors(button, colors);
            TextMeshProUGUI text = Text("Text", go.transform, "×", 18f, Dim);
            text.alignment = TextAlignmentOptions.Center;
            return button;
        }

        /// <summary>
        /// Gives <paramref name="go"/> stock's tooltip, its text wrapped (<see cref="Wrap"/>); it
        /// needs an image to catch the pointer, so a clear one is added if it has none.
        /// </summary>
        public static void Tooltip(GameObject go, Tooltip_Text prefab, string text)
        {
            if (prefab == null) return;
            if (go.GetComponent<Graphic>() == null) go.AddComponent<Image>().color = Clear;
            var tooltip = go.AddComponent<TooltipController_Text>();
            tooltip.prefab = prefab;
            tooltip.RequireInteractable = false;
            tooltip.SetText(Wrap(text));
        }

        /// <summary>
        /// Breaks <paramref name="text"/> into lines of at most <paramref name="width"/> characters
        /// at spaces, keeping its own line breaks. Stock's tooltip sizes itself to one line of its
        /// text, so a long tip would otherwise run off the screen (seen in game 2026-11-28).
        /// </summary>
        public static string Wrap(string text, int width = 60)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= width) return text;
            var wrapped = new StringBuilder(text.Length + 8);
            string[] lines = text.Split('\n');
            for (int l = 0; l < lines.Length; l++)
            {
                if (l > 0) wrapped.Append('\n');
                int length = 0;
                foreach (string word in lines[l].Split(' '))
                {
                    if (length > 0 && length + 1 + word.Length > width)
                    {
                        wrapped.Append('\n');
                        length = 0;
                    }
                    else if (length > 0)
                    {
                        wrapped.Append(' ');
                        length++;
                    }
                    wrapped.Append(word);
                    length += word.Length;
                }
            }
            return wrapped.ToString();
        }

        /// <summary>Drags a window by its header, kept on screen; tells <see cref="Moved"/> where it ended up.</summary>
        private sealed class WindowDrag : MonoBehaviour, IDragHandler, IEndDragHandler
        {
            public RectTransform Target;
            public Action<Vector2> Moved;

            public void OnDrag(PointerEventData eventData)
            {
                Canvas canvas = Target.GetComponentInParent<Canvas>();
                float scale = canvas != null ? canvas.scaleFactor : 1f;
                Target.anchoredPosition += eventData.delta / scale;
                UIMasterController.ClampToScreen(Target, Vector2.zero);
            }

            public void OnEndDrag(PointerEventData eventData) => Moved?.Invoke(Target.anchoredPosition);
        }
    }
}

using System;
using System.Collections;
using CommNet;
using KSP.Localization;
using KSP.UI;
using KSP.UI.TooltipTypes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DishNet.MapUI
{
    /// <summary>
    /// DishNet's two map icons (docs/DESIGN.md §4, "Map options"), in the comms row at the top left
    /// right after stock's map-mode button (the globe, <see cref="CommNetUIModeButton"/>), shown and
    /// hidden with it, so they're there in map view and the Tracking Station. LightLag's delay
    /// readout joins the same row as its last item.
    /// <list type="bullet">
    /// <item><b>Cones:</b> clicked on and off (either button), as the globe is clicked through. The
    /// icon is grey when they're off, and a screen message says which.</item>
    /// <item><b>Options:</b> opens the <see cref="MapOptionsPanel"/> under it, for the choices that
    /// aren't clicked through.</item>
    /// </list>
    /// Each is a copy of the globe with stock's code taken off: the same frame, size, hover states
    /// and tooltip, in flight and in the Tracking Station, with DishNet's art (drawn white, tinted)
    /// in the globe's icon image. Where the globe sits is logged once per game session.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class MapOptionsButton : MonoBehaviour
    {
        private static readonly Color IconColor = new Color(0.45f, 1f, 0.3f);
        private static readonly Color OffColor = new Color(0.55f, 0.55f, 0.55f);
        private static bool _logged;
        private static Sprite _coneSprite, _optionsSprite, _flightConeSprite, _flightOptionsSprite;

        private GameObject _cones, _options;
        private Image _conesIcon;
        private TooltipController_Text _conesTip;
        private RectTransform _globe;
        private MapOptionsPanel _panel;

        public void Start()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT && HighLogic.LoadedScene != GameScenes.TRACKSTATION)
            {
                Destroy(this);
                return;
            }
            StartCoroutine(Attach());
        }

        public void OnDestroy()
        {
            _panel?.Destroy();
            if (_cones != null) Destroy(_cones);
            if (_options != null) Destroy(_options);
        }

        /// <summary>Waits for the scene's UI to build, then sits beside stock's globe.</summary>
        private IEnumerator Attach()
        {
            for (float waited = 0; waited < 10f; waited += Time.unscaledDeltaTime)
            {
                CommNetUIModeButton globe = FindGlobe();
                if (globe != null && globe.transform.parent != null)
                {
                    Build(globe);
                    yield break;
                }
                yield return null;
            }
            Log.Info("map options: stock's map-mode button isn't in this scene, so there are no map icons");
        }

        private static CommNetUIModeButton FindGlobe()
        {
            foreach (CommNetUIModeButton button in Resources.FindObjectsOfTypeAll<CommNetUIModeButton>())
                if (button != null && button.gameObject.scene.IsValid()) return button;
            return null;
        }

        private void Build(CommNetUIModeButton globe)
        {
            _globe = (RectTransform)globe.transform;
            Transform row = _globe.parent;
            if (!_logged)
            {
                _logged = true;
                Log.Info($"map options: stock's map-mode button is {Path(_globe)} in {HighLogic.LoadedScene}; the row lays out {(row.GetComponent<HorizontalLayoutGroup>() != null ? "horizontally" : row.GetComponent<VerticalLayoutGroup>() != null ? "vertically" : "by hand")}");
            }
            TooltipController_Text stockTip = globe.GetComponent<TooltipController_Text>();
            Tooltip_Text prefab = stockTip != null ? stockTip.prefab : null;

            _cones = Icon(globe, "DishNetCones", 1, out _conesIcon, out _conesTip, out _);
            _cones.AddComponent<ClickThrough>().Click = ToggleCones;
            ShowCones();

            _options = Icon(globe, "DishNetMapOptions", 2, out Image optionsIcon, out TooltipController_Text optionsTip, out Button button);
            optionsIcon.sprite = Options();
            optionsIcon.color = IconColor;
            optionsTip?.SetText(UI.Widgets.Wrap(Localizer.Format("#DishNet_Map_Button")));
            _panel = new MapOptionsPanel(prefab);
            var optionsRect = (RectTransform)_options.transform;
            if (button == null) button = _options.AddComponent<Button>();
            button.onClick.AddListener(() => _panel.Toggle(optionsRect));

            _cones.SetActive(globe.gameObject.activeSelf);
            _options.SetActive(globe.gameObject.activeSelf);
        }

        /// <summary>
        /// A copy of stock's globe button, <paramref name="after"/> places after it in the row's
        /// layout (or beside it, where the row has none): its frame, size, hover states and tooltip,
        /// with stock's mode code and mode images taken off. <paramref name="image"/> is the icon
        /// image inside the frame (the globe's mode image), for DishNet's art.
        /// </summary>
        private static GameObject Icon(CommNetUIModeButton globe, string name, int after, out Image image, out TooltipController_Text tip, out Button button)
        {
            var globeRect = (RectTransform)globe.transform;
            Transform row = globeRect.parent;

            // Copied under an inactive parent, so none of the copy's components wakes up (stock's
            // mode button hides itself and listens for the network on waking) before they're removed.
            var holder = new GameObject("DishNetIconHolder");
            holder.SetActive(false);
            GameObject go = Instantiate(globe.gameObject, holder.transform, false);
            go.name = name;
            DestroyImmediate(go.GetComponent<CommNetUIModeButton>());
            image = null;
            foreach (UIStateImage state in go.GetComponentsInChildren<UIStateImage>(true))
            {
                image = state.image != null ? state.image : state.GetComponent<Image>();
                DestroyImmediate(state);
            }
            if (image == null)
            {
                // No mode image to reuse: an icon image filling the frame, a pixel in.
                var inner = new GameObject("Icon", typeof(RectTransform));
                inner.layer = go.layer;
                var innerRect = (RectTransform)inner.transform;
                innerRect.SetParent(go.transform, false);
                innerRect.anchorMin = Vector2.zero;
                innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = new Vector2(1f, 1f);
                innerRect.offsetMax = new Vector2(-1f, -1f);
                image = inner.AddComponent<Image>();
            }
            image.preserveAspect = true;
            image.raycastTarget = false;

            button = go.GetComponent<Button>();
            // Stock's copy may carry click calls saved with the prefab.
            if (button != null) button.onClick = new Button.ButtonClickedEvent();
            tip = go.GetComponent<TooltipController_Text>();
            if (tip != null) tip.RequireInteractable = false;

            var rect = (RectTransform)go.transform;
            rect.SetParent(row, false);
            Destroy(holder);
            rect.SetSiblingIndex(globeRect.GetSiblingIndex() + after);
            if (row.GetComponent<HorizontalOrVerticalLayoutGroup>() == null)
                rect.anchoredPosition = globeRect.anchoredPosition + new Vector2(after * (globeRect.rect.width + 4f), 0f);
            go.SetActive(false);
            return go;
        }

        /// <summary>Turns the cones on or off, saved, and says which on screen.</summary>
        private void ToggleCones()
        {
            MapOptions options = MapOptions.Current;
            options.Cones = !options.Cones;
            MapOptions.Save();
            ShowCones();
            ScreenMessages.PostScreenMessage(Localizer.Format("#DishNet_Map_ConesNow", ConeName(options.Cones)), 3f);
        }

        private void ShowCones()
        {
            bool cones = MapOptions.Current.Cones;
            _conesIcon.sprite = Cone();
            _conesIcon.color = cones ? IconColor : OffColor;
            _conesTip?.SetText(UI.Widgets.Wrap(Localizer.Format("#DishNet_Map_ConesButton", ConeName(cones))));
        }

        private static string ConeName(bool cones) => Localizer.Format(cones ? "#DishNet_Map_On" : "#DishNet_Map_Off");

        public void Update()
        {
            if (_cones == null) return;
            bool shown = _globe != null && _globe.gameObject.activeSelf;
            if (_cones.activeSelf != shown)
            {
                _cones.SetActive(shown);
                _options.SetActive(shown);
                if (shown) ShowCones();
            }
            if (!shown) _panel.Close();
            _panel.Refresh();
        }

        /// <summary>A left or right click, as stock's globe takes both.</summary>
        private sealed class ClickThrough : MonoBehaviour, IPointerClickHandler
        {
            public Action Click;

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left || eventData.button == PointerEventData.InputButton.Right)
                    Click?.Invoke();
            }
        }

        private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

        // ---- icons, drawn once in white so the Image tints them ----

        private const int Size = 64;

        private static bool InFlight => HighLogic.LoadedScene == GameScenes.FLIGHT;

        /// <summary>
        /// One dish's cone: two lines from a dot and the arc across them. In flight it's about the
        /// size of stock's icons and sits a little above the tile's middle, since the globe's icon
        /// image there runs lower than the comms bar's dark inset (seen in game 2026-11-28); the
        /// Tracking Station's framed button keeps it smaller and centered.
        /// </summary>
        private static Sprite Cone() => InFlight
            ? _flightConeSprite ?? (_flightConeSprite = Draw(a => ConeAlpha(a, new Vector2(12f, 35f), 40f, 30f)))
            : _coneSprite ?? (_coneSprite = Draw(a => ConeAlpha(a, new Vector2(15f, 32f), 34f, 30f)));

        /// <summary>The options: three sliders, each a line with a knob, sized and placed as <see cref="Cone"/> is.</summary>
        private static Sprite Options() => InFlight
            ? _flightOptionsSprite ?? (_flightOptionsSprite = Draw(p => Sliders(p, 35f, 15f, 11f, 53f, 5.5f)))
            : _optionsSprite ?? (_optionsSprite = Draw(p => Sliders(p, 32f, 12f, 14f, 50f, 5f)));

        private static float Sliders(Vector2 p, float middle, float spacing, float left, float right, float knob)
        {
            float alpha = 0f;
            float[] knobs = { 0.7f, 0.3f, 0.8f };
            for (int i = 0; i < 3; i++)
            {
                float row = middle + (i - 1) * spacing;
                alpha = Mathf.Max(alpha, Segment(p, new Vector2(left, row), new Vector2(right, row), 2.5f));
                float x = left + knobs[i] * (right - left);
                alpha = Mathf.Max(alpha, Mathf.Clamp01(knob + 0.5f - (p - new Vector2(x, row)).magnitude));
            }
            return alpha;
        }

        private static float ConeAlpha(Vector2 p, Vector2 vertex, float radius, float halfDegrees)
        {
            const float stroke = 2.5f;
            float half = halfDegrees * Mathf.Deg2Rad;
            Vector2 upper = vertex + radius * new Vector2(Mathf.Cos(half), Mathf.Sin(half));
            Vector2 lower = vertex + radius * new Vector2(Mathf.Cos(half), -Mathf.Sin(half));
            float alpha = Mathf.Max(Segment(p, vertex, upper, stroke), Segment(p, vertex, lower, stroke));
            Vector2 fromVertex = p - vertex;
            if (Mathf.Abs(Mathf.Atan2(fromVertex.y, fromVertex.x)) <= half + 0.02f)
                alpha = Mathf.Max(alpha, Mathf.Clamp01(stroke + 0.5f - Mathf.Abs(fromVertex.magnitude - radius)));
            return Mathf.Max(alpha, Mathf.Clamp01(5f + 0.5f - fromVertex.magnitude));
        }

        private static Sprite Draw(Func<Vector2, float> alphaAt)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alphaAt(new Vector2(x + 0.5f, y + 0.5f))));
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b, float halfWidth)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Mathf.Clamp01(halfWidth + 0.5f - (p - (a + t * ab)).magnitude);
        }
    }
}

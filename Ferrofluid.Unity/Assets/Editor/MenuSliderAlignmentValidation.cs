using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ChromaGLS.FerrofluidBundle
{
    // Layout regression for slider columns inside the modals' scroll content: every slider row
    // must share one label/slider column regardless of which nested control group owns it.
    //
    // Full BSML prefabs need in-game controllers, so the harness replicates the decompiled tag
    // output instead of instantiating them:
    //   * VerticalLayoutTag/HorizontalLayoutTag: stretch anchors 0..1, sizeDelta 0, a
    //     HorizontalOrVerticalLayoutGroup left at Unity defaults (child control+expand all true,
    //     UpperLeft alignment), a ContentSizeFitter whose fit modes come from the markup
    //     horizontal-fit/vertical-fit attributes — the vertical tag defaults horizontalFit to
    //     PreferredSize only (verticalFit Unconstrained); the horizontal tag mirrors that
    //     (verticalFit PreferredSize, horizontalFit Unconstrained) — and a LayoutElement.
    //   * GenericSliderSettingTag row: LayoutElement preferredWidth 90 with the label rect
    //     left-stretched to -52 and the slider anchored right at width 52 (the value label rides
    //     inside the control on the right edge). Section <text> rows contribute no preferred
    //     width; they are exempt from the column assert by design.
    // Everything else (fits, spacing, padding, child-control/expand flags, preferred/min/flexible
    // sizes) is read straight from the embedded markup, so the test exercises the shipped XML
    // through native Unity layout, not the source text.
    internal static class MenuSliderAlignmentValidation
    {
        private const float RowPreferredWidth = 90f;
        private const float RowControlWidth = 52f;
        private const float Tolerance = .01f;
        private static readonly List<string> Failures = new();
        private static readonly List<GameObject> Owned = new();
        private static readonly List<Row> Rows = new();
        private static readonly Dictionary<string, GameObject> NamedGroups = new();
        private static Assembly _plugin = null!;

        private sealed class Row
        {
            internal Row(string menu, string text, RectTransform label, RectTransform slider)
            {
                Menu = menu;
                Text = text;
                Label = label;
                Slider = slider;
            }

            internal string Menu { get; }
            internal string Text { get; }
            internal RectTransform Label { get; }
            internal RectTransform Slider { get; }
        }

        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuSliderAlignmentValidation));

        private static void RunRuntime()
        {
            Failures.Clear();
            Owned.Clear();
            Rows.Clear();
            NamedGroups.Clear();
            try
            {
                string repository = Directory.GetParent(Application.dataPath)!.Parent!.FullName;
                string pluginPath = Environment.GetEnvironmentVariable("FERROFLUID_VALIDATION_PLUGIN")
                    ?? Path.Combine(repository, "ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll");
                _plugin = Assembly.LoadFrom(pluginPath);
                Debug.Log($"[MenuSliderAlignmentValidation] dll={pluginPath}");

                ValidateMenu("ChromaGLS.Settings.parabolic-floor-light.bsml", "menu-light");
                ValidateMenu("ChromaGLS.Settings.ferrofluid-settings.bsml", "ferrofluid");
            }
            finally
            {
                foreach (GameObject go in Owned)
                    if (go != null)
                        UnityEngine.Object.DestroyImmediate(go);
                if (Failures.Count > 0)
                    throw new Exception($"{Failures.Count} slider-alignment checks failed: {string.Join(" | ", Failures)}");
            }
        }

        private static void ValidateMenu(string resource, string menu)
        {
            XElement markup;
            using (Stream stream = _plugin.GetManifestResourceStream(resource)
                ?? throw new Exception($"embedded resource {resource} missing"))
            {
                markup = XDocument.Load(stream).Root!;
            }

            // The scroll-view's content vertical is the measured root; its parent stands in for
            // the scroll viewport and gets resized during the run.
            XElement scrollView = markup.Descendants().FirstOrDefault(e => e.Name.LocalName == "scroll-view")
                ?? markup.Descendants().First(e => e.Name.LocalName == "vertical").Parent!;
            GameObject canvas = new($"{menu} canvas", typeof(RectTransform), typeof(Canvas));
            Owned.Add(canvas);
            GameObject viewport = new("viewport", typeof(RectTransform));
            viewport.transform.SetParent(canvas.transform, false);
            RectTransform viewportRect = (RectTransform)viewport.transform;
            viewportRect.anchorMin = new Vector2(.5f, .5f);
            viewportRect.anchorMax = new Vector2(.5f, .5f);
            viewportRect.pivot = new Vector2(.5f, .5f);
            viewportRect.sizeDelta = new Vector2(96f, 200f);
            viewportRect.anchoredPosition = Vector2.zero;
            RectTransform content = null!;
            foreach (XElement child in scrollView.Elements())
                content = Build(child, viewportRect, menu);
            Rebuild(content);

            void CheckRows(string state)
            {
                List<(string text, float labelLeft, float sliderLeft, float sliderRight)> measures = Rows
                    .Where(row => row.Menu == menu && row.Label.gameObject.activeInHierarchy)
                    .Select(row => Measure(content, row))
                    .ToList();
                if (measures.Count == 0)
                {
                    Failures.Add($"{menu}/{state}: no active slider rows");
                    return;
                }

                float referenceLabel = measures[0].labelLeft;
                float referenceLeft = measures[0].sliderLeft;
                float referenceRight = measures[0].sliderRight;
                foreach ((string text, float labelLeft, float sliderLeft, float sliderRight) in measures)
                {
                    if (Mathf.Abs(labelLeft - referenceLabel) > Tolerance
                        || Mathf.Abs(sliderLeft - referenceLeft) > Tolerance
                        || Mathf.Abs(sliderRight - referenceRight) > Tolerance)
                    {
                        Failures.Add($"{menu}/{state}: '{text}' slider column {labelLeft:F2}/{sliderLeft:F2}/{sliderRight:F2} != {referenceLabel:F2}/{referenceLeft:F2}/{referenceRight:F2}");
                    }
                }

                Debug.Log($"[MenuSliderAlignmentValidation] {menu}/{state}: {measures.Count} rows, column {referenceLabel:F2}/{referenceLeft:F2}/{referenceRight:F2} contentWidth={content.rect.width:F2}");
            }

            if (menu == "menu-light")
            {
                string[] states = { "Floor", "Parabola", "Cube", "Sphere" };
                // free-pose, floor-height, underside-depth, parabola, size, material-width,
                // floor-glow groups plus the Square/Circle-only frame-width hint.
                bool[][] masks =
                {
                    new[] { false, true, false, true, false, true, true },
                    new[] { true, false, true, true, false, true, false },
                    new[] { true, false, true, false, true, true, false },
                    new[] { true, false, false, false, true, true, false },
                };
                string[] ids =
                {
                    "free-pose-controls", "floor-height-controls", "underside-depth-controls",
                    "parabola-controls", "size-controls", "material-width-controls", "floor-glow-controls",
                };
                for (int state = 0; state < states.Length; state++)
                {
                    for (int group = 0; group < ids.Length; group++)
                        if (NamedGroups.TryGetValue(ids[group], out GameObject? go) && go != null)
                            go.SetActive(masks[state][group]);
                    Rebuild(content);
                    CheckRows(states[state]);
                }
            }
            else
            {
                CheckRows("all");
            }

            // Hide/show churn then a viewport width swing must not break column alignment.
            foreach (GameObject go in NamedGroups.Values)
                if (go != null)
                    go.SetActive(true);
            Rebuild(content);
            CheckRows("shown");
            foreach (float width in new[] { 90f, 96f })
            {
                viewportRect.sizeDelta = new Vector2(width, 200f);
                Rebuild(content);
                CheckRows($"viewport{width:F0}");
            }

            UnityEngine.Object.DestroyImmediate(canvas);
            Owned.Remove(canvas);
        }

        private static (string text, float labelLeft, float sliderLeft, float sliderRight) Measure(
            RectTransform content,
            Row row)
        {
            Vector3[] corners = new Vector3[4];
            row.Label.GetWorldCorners(corners);
            float labelLeft = content.InverseTransformPoint(corners[0]).x;
            row.Slider.GetWorldCorners(corners);
            float sliderLeft = content.InverseTransformPoint(corners[0]).x;
            float sliderRight = content.InverseTransformPoint(corners[2]).x;
            return (row.Text, labelLeft, sliderLeft, sliderRight);
        }

        private static void Rebuild(RectTransform root)
        {
            // Two passes: an outer ContentSizeFitter can resize after its nested fitter has
            // already measured, so the second pass settles the outer shrink-wrap.
            LayoutRebuilder.ForceRebuildLayoutImmediate(root);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(root);
        }

        private static RectTransform Build(XElement element, RectTransform parent, string menu)
        {
            string name = element.Name.LocalName;
            string id = (string?)element.Attribute("id") ?? name;
            GameObject go = new($"{menu}-{id}");
            Owned.Add(go);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            // BSML layout tags emit stretch anchors with a zero size delta.
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            switch (name)
            {
                case "vertical":
                    ApplyGroup<VerticalLayoutGroup>(go, element);
                    break;
                case "horizontal":
                    ApplyGroup<HorizontalLayoutGroup>(go, element);
                    break;
                case "slider-setting":
                case "bool-setting":
                case "dropdown-list-setting":
                case "increment-setting":
                    BuildRow(go, rect, element, menu);
                    break;
                case "text":
                    ApplyLayoutElement(go, element);
                    break;
                default:
                    ApplyLayoutElement(go, element);
                    break;
            }

            if (!string.IsNullOrEmpty((string?)element.Attribute("id")))
                NamedGroups[(string)element.Attribute("id")!] = go;
            foreach (XElement child in element.Elements())
                Build(child, rect, menu);
            return rect;
        }

        private static void BuildRow(GameObject go, RectTransform rect, XElement element, string menu)
        {
            LayoutElement layout = go.AddComponent<LayoutElement>();
            layout.preferredWidth = RowPreferredWidth;
            layout.preferredHeight = Float(element, "preferred-height", 7f);
            layout.minHeight = Float(element, "min-height", layout.preferredHeight);
            GameObject label = new("label", typeof(RectTransform));
            Owned.Add(label);
            RectTransform labelRect = (RectTransform)label.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = new Vector2(-RowControlWidth, 0f);
            GameObject slider = new("slider", typeof(RectTransform));
            Owned.Add(slider);
            RectTransform sliderRect = (RectTransform)slider.transform;
            sliderRect.SetParent(rect, false);
            sliderRect.anchorMin = new Vector2(1f, 0f);
            sliderRect.anchorMax = Vector2.one;
            sliderRect.pivot = new Vector2(1f, .5f);
            sliderRect.sizeDelta = new Vector2(RowControlWidth, 0f);
            sliderRect.anchoredPosition = Vector2.zero;
            if (element.Name.LocalName == "slider-setting")
                Rows.Add(new Row(menu, (string?)element.Attribute("text") ?? "row", labelRect, sliderRect));
        }

        private static void ApplyGroup<T>(GameObject go, XElement element)
            where T : HorizontalOrVerticalLayoutGroup
        {
            T group = go.AddComponent<T>();
            group.childControlWidth = Bool(element, "child-control-width", group.childControlWidth);
            group.childForceExpandWidth = Bool(element, "child-expand-width", group.childForceExpandWidth);
            group.childControlHeight = Bool(element, "child-control-height", group.childControlHeight);
            group.childForceExpandHeight = Bool(element, "child-expand-height", group.childForceExpandHeight);
            group.spacing = Float(element, "spacing", 0f);
            float pad = Float(element, "pad", 0f);
            group.padding = new RectOffset(
                (int)Float(element, "pad-left", pad),
                (int)Float(element, "pad-right", pad),
                (int)Float(element, "pad-top", pad),
                (int)Float(element, "pad-bottom", pad));
            ContentSizeFitter fitter = go.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = Fit(element, "horizontal-fit", typeof(T) == typeof(VerticalLayoutGroup)
                ? ContentSizeFitter.FitMode.PreferredSize
                : ContentSizeFitter.FitMode.Unconstrained);
            fitter.verticalFit = Fit(element, "vertical-fit", typeof(T) == typeof(HorizontalLayoutGroup)
                ? ContentSizeFitter.FitMode.PreferredSize
                : ContentSizeFitter.FitMode.Unconstrained);
            ApplyLayoutElement(go, element);
        }

        private static void ApplyLayoutElement(GameObject go, XElement element)
        {
            LayoutElement layout = go.AddComponent<LayoutElement>();
            if (element.Attribute("preferred-width") != null)
                layout.preferredWidth = Float(element, "preferred-width", 0f);
            if (element.Attribute("preferred-height") != null)
                layout.preferredHeight = Float(element, "preferred-height", 0f);
            if (element.Attribute("min-width") != null)
                layout.minWidth = Float(element, "min-width", 0f);
            if (element.Attribute("min-height") != null)
                layout.minHeight = Float(element, "min-height", 0f);
            if (element.Attribute("flexible-width") != null)
                layout.flexibleWidth = Float(element, "flexible-width", 0f);
            if (element.Attribute("flexible-height") != null)
                layout.flexibleHeight = Float(element, "flexible-height", 0f);
        }

        private static ContentSizeFitter.FitMode Fit(XElement element, string attribute, ContentSizeFitter.FitMode fallback)
        {
            string? value = (string?)element.Attribute(attribute);
            if (string.IsNullOrEmpty(value))
                return fallback;
            return Enum.Parse<ContentSizeFitter.FitMode>(value);
        }

        private static float Float(XElement element, string attribute, float fallback)
            => float.TryParse(
                (string?)element.Attribute(attribute),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out float value)
                ? value
                : fallback;

        private static bool Bool(XElement element, string attribute, bool fallback)
            => bool.TryParse((string?)element.Attribute(attribute), out bool value) ? value : fallback;
    }
}

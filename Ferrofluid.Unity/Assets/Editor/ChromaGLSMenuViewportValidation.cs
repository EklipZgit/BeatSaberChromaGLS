using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class ChromaGLSMenuViewportValidation
    {
        public static void Run() => FerrofluidValidationRunner.Run(typeof(ChromaGLSMenuViewportValidation));

        private static void RunRuntime()
        {
            Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
            Assembly bsml = Assembly.Load("BSML");
            using System.IO.Stream resource = bsml.GetManifestResourceStream("BeatSaberMarkupLanguage.Views.gameplay-setup.bsml")
                ?? throw new Exception("The installed BSML gameplay layout must be available.");
            XElement layout = XElement.Load(resource);
            XElement modsMarkup = layout.Descendants("tab").Single(element => (string)element.Attribute("id") == "mods-tab");
            XElement headerMarkup = modsMarkup.Elements("horizontal").First();
            Vector2 headerPosition = Vector((string)headerMarkup.Attribute("anchored-position"));
            Vector2 headerSize = Vector((string)headerMarkup.Attribute("size-delta"));
            MethodInfo configure = plugin.GetType("ChromaGLS.Settings.ChromaGLSSettingsUI", true)
                .GetMethod("ConfigureMenuViewport", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (Vector2 size in new[] { new Vector2(110f, 80f), new Vector2(130f, 95f) })
            {
                RectTransform root = Rect("GameplaySetup", null);
                try
                {
                    root.sizeDelta = size;
                    RectTransform mods = Rect("Mods", root);
                    mods.anchoredPosition = new Vector2(0f, Number(modsMarkup, "anchored-position-y"));
                    mods.sizeDelta = new Vector2(0f, Number(modsMarkup, "size-delta-y"));
                    RectTransform header = Rect("Header", mods);
                    header.anchorMin = new Vector2(0f, 1f);
                    header.anchorMax = Vector2.one;
                    header.pivot = new Vector2(.5f, 1f);
                    header.anchoredPosition = headerPosition;
                    header.sizeDelta = headerSize;
                    RectTransform selector = Rect("BSMLTabSelector", header);
                    selector.gameObject.AddComponent(bsml.GetType("BeatSaberMarkupLanguage.Components.TabSelector", true));
                    RectTransform tab = Rect("ChromaGLS", mods);
                    tab.gameObject.AddComponent(bsml.GetType("BeatSaberMarkupLanguage.Components.Tab", true));
                    RectTransform background = Rect("Background", tab);
                    RectTransform scroll = Rect("ScrollView", background);
                    RectTransform viewport = Rect("Viewport", scroll);
                    // The shipped EULA template has a -16/-6 viewport size delta and no vertical mask padding.
                    viewport.offsetMin = new Vector2(8f, 3f);
                    viewport.offsetMax = new Vector2(-8f, -3f);
                    viewport.gameObject.AddComponent<RectMask2D>().padding = new Vector4(-.2f, 0f, 0f, 0f);
                    RectTransform content = Rect("Content", viewport);
                    content.anchorMin = new Vector2(0f, 1f);
                    content.anchorMax = Vector2.one;
                    content.pivot = new Vector2(.5f, 1f);
                    content.sizeDelta = new Vector2(0f, 140f);
                    content.anchoredPosition = Vector2.zero;
                    RectTransform firstRow = Rect("FirstSetting", content);
                    firstRow.anchorMin = new Vector2(0f, 1f);
                    firstRow.anchorMax = Vector2.one;
                    firstRow.pivot = new Vector2(.5f, 1f);
                    firstRow.sizeDelta = new Vector2(0f, 8f);
                    firstRow.anchoredPosition = Vector2.zero;
                    float originalBottom = Edge(scroll, root, false);
                    for (int pass = 0; pass < 2; pass++)
                    {
                        root.gameObject.SetActive(pass == 0);
                        try
                        {
                            configure.Invoke(null, new object[] { viewport });
                        }
                        catch (TargetInvocationException exception) when (pass == 1)
                        {
                            throw new Exception("Viewport setup must find its tab while the GameplaySetup panel is inactive.", exception.InnerException);
                        }
                        float expectedTop = Edge(selector, root, false);
                        float clipTop = Edge(viewport, root, true);
                        Debug.Log($"[ChromaGLSMenuViewportValidation] panel={size} pass={pass} selectorBottom={expectedTop:R} clipTop={clipTop:R} gap={expectedTop - clipTop:R}");
                        Check(Mathf.Abs(clipTop - expectedTop) < .001f, "The scroll mask must start directly below the mod selector, not at the lower tab-content rectangle.");
                        Check(Mathf.Abs(Edge(scroll, root, true) - expectedTop) < .001f, "The scroll input bounds must match the visible area without overlapping the header.");
                        Check(Mathf.Abs(Edge(scroll, root, false) - originalBottom) < .001f, "Moving the top must preserve the allotted bottom edge.");
                        Check(Mathf.Abs(Edge(firstRow, root, true) - clipTop) < .001f && Edge(firstRow, root, false) >= Edge(viewport, root, false), "The first setting must fit inside the scroll mask at the top endpoint.");
                        Check(viewport.offsetMin.x == 8f && viewport.offsetMax.x == -8f, "The native horizontal scrollbar inset must be preserved.");
                    }
                }
                finally
                {
                    Object.DestroyImmediate(root.gameObject);
                }
            }
            Debug.Log("[ChromaGLSMenuViewportValidation] PASS: header-aligned clipping and input bounds, visible first row, preserved bottom/insets, and repeat setup.");
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            RectTransform rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static float Edge(RectTransform rect, Transform relativeTo, bool top)
            => relativeTo.InverseTransformPoint(rect.TransformPoint(new Vector3(0f, top ? rect.rect.yMax : rect.rect.yMin, 0f))).y;

        private static float Number(XElement element, string attribute)
            => float.Parse((string)element.Attribute(attribute), CultureInfo.InvariantCulture);

        private static Vector2 Vector(string text)
        {
            string[] values = text.Split(' ');
            return new Vector2(float.Parse(values[0], CultureInfo.InvariantCulture), float.Parse(values[1], CultureInfo.InvariantCulture));
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
    }
}

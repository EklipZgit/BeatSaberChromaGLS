using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class MenuLightSurfaceLayoutTests
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    [Test]
    public void TouchedFacesCountDistinctNetFaces()
    {
        object layout = NewLayout(2f, .2f, .2f, true);
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, .1f), .04f), Is.EqualTo(1));
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, 0f), .04f), Is.EqualTo(2));
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, .1f), .11f), Is.EqualTo(3));
        Assert.That(CountTouchedFaces(layout, new Vector2(0f, 0f), .04f), Is.EqualTo(3));
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, -.19f), .02f), Is.EqualTo(2));
    }

    [Test]
    public void TrihedralCornersRemoveTheWholeCircle()
    {
        object layout = NewLayout(2f, .2f, .2f, true);
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, .1f), .04f), Is.True);
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, 0f), .04f), Is.True);

        // Three parallel body faces (top + both sides) is a chain, not a corner.
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, .1f), .11f), Is.True);

        // Cap + top + side meet at the start-corner trihedral: removed whole.
        Assert.That(IsCircleAllowed(layout, new Vector2(0f, 0f), .04f), Is.False);
    }

    [Test]
    public void SeamCrossingsKeepTheWholeCircle()
    {
        object layout = NewLayout(2f, .2f, .2f, true);

        // The bottom-closure fold is a physical join: near + bottom wraps are whole.
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, -.19f), .02f), Is.True);
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, -.19f), .02f), Is.EqualTo(2));

        // One cap face, clear of every free cap edge.
        Assert.That(IsCircleAllowed(layout, new Vector2(-.1f, .1f), .02f), Is.True);

        // No face at all.
        Assert.That(IsCircleAllowed(layout, new Vector2(-.15f, .5f), .02f), Is.False);
    }

    [Test]
    public void FeatherFootprintRemovesTheWholeCircle()
    {
        object layout = NewLayout(2f, .2f, .2f, true);

        // The nominal core sits on the top face alone, but the .010m feather extent
        // reaches the start cap plus the near side: a real trihedral corner.
        Assert.That(CountTouchedFaces(layout, new Vector2(.1f, .1f), .095f), Is.EqualTo(1));
        Assert.That(IsCircleAllowed(layout, new Vector2(.1f, .1f), .095f), Is.True);
        Assert.That(IsCircleAllowed(layout, new Vector2(.1f, .1f), .105f), Is.False);
    }

    [Test]
    public void ZeroDepthConnectsTopToBottom()
    {
        object layout = NewLayout(2f, .2f, 0f, true);

        // The near/far faces and both caps collapse to zero area: the flat bar's
        // circle still transits them so top + bottom stay physically wrapped.
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, 0f), .04f), Is.EqualTo(2));
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, 0f), .04f), Is.True);
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, .1f), .04f), Is.True);
    }

    [Test]
    public void FloorGeometryKeepsPlanarPattern()
    {
        object light = NewLight("Floor");
        Set(light, "Height", 0f);
        object meshes = Create(light);
        object core = Field<object>(meshes, "Core");
        object reflection = Field<object>(meshes, "ReflectionCore");
        Assert.That(Field<object>(core, "SurfaceLayout"), Is.Null);
        Assert.That(Field<object>(core, "SurfaceUV"), Is.Null);
        Assert.That(Field<object>(reflection, "SurfaceLayout"), Is.Null);
        Assert.That(Field<object>(reflection, "SurfaceUV"), Is.Null);

        Vector2 unpatterned = (Vector2)PluginType("MenuLightCorePattern").GetField("UnpatternedUV", Members)!.GetValue(null)!;
        Vector3[] vertices = Field<Vector3[]>(core, "Vertices");
        int[] triangles = Field<int[]>(core, "Triangles");
        Vector2[] patternUV = Field<Vector2[]>(core, "PatternUV");
        Assert.That(patternUV, Is.Not.Null);
        Assert.That(patternUV.Length, Is.EqualTo(triangles.Length));
        for (int index = 0; index < triangles.Length; index += 3)
        {
            Vector3 a = vertices[triangles[index]];
            Vector3 b = vertices[triangles[index + 1]];
            Vector3 c = vertices[triangles[index + 2]];
            bool upward = Vector3.Cross(b - a, c - a).y > 0f;
            for (int i = 0; i < 3; i++)
            {
                Vector3 vertex = vertices[triangles[index + i]];
                Vector2 expected = upward ? new Vector2(vertex.x, vertex.z) : unpatterned;
                Assert.That(Vector2.Distance(patternUV[index + i], expected), Is.LessThan(1e-5f));
            }
        }

        Vector3[] reflectionVertices = Field<Vector3[]>(reflection, "Vertices");
        int[] reflectionTriangles = Field<int[]>(reflection, "Triangles");
        Vector2[] reflectionPatternUV = Field<Vector2[]>(reflection, "PatternUV");
        Assert.That(reflectionPatternUV, Is.Not.Null);
        Assert.That(reflectionPatternUV.Length, Is.EqualTo(reflectionTriangles.Length));
        for (int index = 0; index < reflectionTriangles.Length; index++)
        {
            Vector3 vertex = reflectionVertices[reflectionTriangles[index]];
            Assert.That(Vector2.Distance(reflectionPatternUV[index], new Vector2(vertex.x, vertex.z)), Is.LessThan(1e-5f));
        }
    }

    [Test]
    public void LayoutKeyTracksDimensionsOnly()
    {
        object first = NewLayout(2f, .2f, .2f, true);
        object same = NewLayout(2f, .2f, .2f, true);
        object deeper = NewLayout(2f, .2f, .1f, true);
        object uncapped = NewLayout(2f, .2f, .2f, false);
        Assert.That(Invoke(first, "HasSameTextureLayout", same), Is.EqualTo(true));
        Assert.That(Invoke(first, "HasSameTextureLayout", deeper), Is.EqualTo(false));
        Assert.That(Invoke(first, "HasSameTextureLayout", uncapped), Is.EqualTo(false));
    }

    [Test]
    public void AtlasDimensionsPreservePhysicalDensity()
    {
        object layout = NewLayout(2f, .2f, .2f, true);
        int width = Property<int>(layout, "TextureWidth");
        int height = Property<int>(layout, "TextureHeight");
        Assert.That(width, Is.EqualTo(1237));
        Assert.That(height, Is.EqualTo(418));
        Vector2 origin = Property<Vector2>(layout, "Origin");
        Assert.That(origin.x, Is.EqualTo(-.2f - (4f / 512f)).Within(1e-6f));
        Assert.That(origin.y, Is.EqualTo(-.2f - (4f / 512f)).Within(1e-6f));
        Vector2 uv = (Vector2)Invoke(layout, "NormalizeUV", (object)new Vector2(origin.x, origin.y));
        Assert.That(uv.x, Is.EqualTo(0f).Within(1e-6f));
        Assert.That(uv.y, Is.EqualTo(0f).Within(1e-6f));
        Vector2 opposite = (Vector2)Invoke(layout, "NormalizeUV", (object)new Vector2(origin.x + (width / 512f), origin.y + (height / 512f)));
        Assert.That(opposite.x, Is.EqualTo(1f).Within(1e-6f));
        Assert.That(opposite.y, Is.EqualTo(1f).Within(1e-6f));
    }

    [Test]
    public void CapParallelChainKeepsTheWholeCircle()
    {
        object layout = NewLayout(2f, .4f, .02f, true);

        // Start cap + top + bottom is a parallel chain through the cap, not a trihedral.
        Assert.That(CountTouchedFaces(layout, new Vector2(-.01f, .2f), .06f), Is.EqualTo(3));
        Assert.That(IsCircleAllowed(layout, new Vector2(-.01f, .2f), .06f), Is.True);
    }

    [Test]
    public void MiddleAnchorsKeepTheWholeCircle()
    {
        object layout = NewLayout(2f, .2f, .2f, true);

        // Sixteen canonical v positions across the whole body band, radius large enough to
        // touch all four longitudinal faces: no cap, so no trihedral and nothing is removed.
        for (int index = 0; index < 16; index++)
        {
            float v = -.2f + ((index + .5f) * (.8f / 16f));
            Assert.That(IsCircleAllowed(layout, new Vector2(1f, v), .35f), Is.True, $"middle sample v={v:R}");
        }

        // Every catalog anchor fully inside the body with s-margin must survive unchanged.
        JArray catalog = LoadCatalog();
        for (int index = 0; index < catalog.Count; index++)
        {
            JObject circle = (JObject)catalog[index];
            float radius = circle.Value<float>("radius");
            float feather = circle.Value<float>("feather_ratio");
            float footprint = 2f * (radius + (.002f * feather));
            float cx = circle.Value<float>("cx");
            float cy = circle.Value<float>("cy");
            for (int tileX = 0; tileX <= 1; tileX++)
            {
                for (int tileY = -1; tileY <= 0; tileY++)
                {
                    Vector2 center = new((tileX + cx) * 2f, (tileY + cy) * 2f);
                    if (center.x - footprint < 0f || center.x + footprint > 2f
                        || center.y < -.2f || center.y >= .6f)
                        continue;

                    Assert.That(
                        IsCircleAllowed(layout, center, footprint),
                        Is.True,
                        $"middle catalog anchor {index}:{tileX}:{tileY} at {center}");
                }
            }
        }
    }

    [Test]
    public void ClosedRingWrapsAroundTheSeam()
    {
        object layout = NewLayout(2f, .2f, .2f, false);
        Assert.That(IsCircleAllowed(layout, new Vector2(.05f, .1f), .1f), Is.True);
        IList projections = (IList)Invoke(layout, "CalculateProjections", new Vector2(.05f, .1f), .1f);
        bool wrapped = false;
        foreach (object projection in projections)
        {
            wrapped |= Field<int>(projection, "FaceIndex") == 0
                && Mathf.Abs(Field<Vector2>(projection, "Center").x - 2.05f) < 1e-4f;
        }

        Assert.That(wrapped, Is.True, "the closed ring must project a periodic copy across the s=0/L seam");
    }

    [Test]
    public void ProjectionsStayMetricAcrossBodySeam()
    {
        object layout = NewLayout(2f, .2f, .2f, true);
        IList projections = (IList)Invoke(layout, "CalculateProjections", new Vector2(1f, -.19f), .068f);
        Vector2 near = ProjectionCenter(projections, 1);
        Vector2 bottom = ProjectionCenter(projections, 3);
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, -.19f), .068f), Is.True);
        for (float s = .91f; s <= 1.09f; s += .01f)
        {
            float nearDistance = Vector2.Distance(new Vector2(s, -.2f), near);
            float bottomDistance = Vector2.Distance(new Vector2(s, .6f), bottom);
            Assert.That(nearDistance, Is.EqualTo(bottomDistance).Within(1e-5f), $"body seam s={s:R}");
        }
    }

    [Test]
    public void ProjectionsStayMetricAcrossCapSeam()
    {
        object layout = NewLayout(2f, .4f, .4f, true);
        IList projections = (IList)Invoke(layout, "CalculateProjections", new Vector2(.01f, -.2f), .068f);
        Vector2 near = ProjectionCenter(projections, 1);
        Vector2 cap = ProjectionCenter(projections, 4);
        Assert.That(IsCircleAllowed(layout, new Vector2(.01f, -.2f), .068f), Is.True);
        for (float t = -.29f; t <= -.11f; t += .01f)
        {
            float nearDistance = Vector2.Distance(new Vector2(0f, t), near);
            float capDistance = Vector2.Distance(new Vector2(t, 0f), cap);
            Assert.That(nearDistance, Is.EqualTo(capDistance).Within(1e-5f), $"cap seam t={t:R}");
        }
    }

    [Test]
    public void AcceptedCirclesStayWholeAndDeterministic()
    {
        object layout = NewLayout(4f, .18375f, .02f, true);
        IList first = (IList)Invoke(layout, "CalculateAcceptedCircles");
        IList second = (IList)Invoke(layout, "CalculateAcceptedCircles");
        Assert.That(first.Count, Is.EqualTo(second.Count));
        for (int index = 0; index < first.Count; index++)
        {
            object circle = first[index];
            Assert.That(Field<string>(circle, "Id"), Is.EqualTo(Field<string>(second[index], "Id")));
            Assert.That(Field<int>(circle, "CatalogIndex"), Is.EqualTo(Field<int>(second[index], "CatalogIndex")));
            Assert.That(Field<float>(circle, "Darkness"), Is.EqualTo(Field<float>(second[index], "Darkness")));
            Assert.That(Field<float>(circle, "FeatherRatio"), Is.EqualTo(Field<float>(second[index], "FeatherRatio")));
            Vector2 center = Field<Vector2>(circle, "Center");
            float footprint = Field<float>(circle, "FootprintRadius");
            int touched = CountTouchedFaces(layout, center, footprint);
            Assert.That(touched, Is.GreaterThanOrEqualTo(1), $"accepted circle {Field<string>(circle, "Id")}");
            Assert.That(IsCircleAllowed(layout, center, footprint), Is.True, $"accepted circle {Field<string>(circle, "Id")}");
            IList projections = (IList)Field<object>(circle, "Projections");
            Assert.That(projections.Count, Is.GreaterThanOrEqualTo(1), $"accepted circle {Field<string>(circle, "Id")}");
        }
    }

    [Test]
    public void ParallelBodyFoldsKeepTheWholeCircle()
    {
        object layout = NewLayout(2f, .2f, .2f, true);
        Assert.That(CountTouchedFaces(layout, new Vector2(1f, .1f), .11f), Is.EqualTo(3));
        Assert.That(IsCircleAllowed(layout, new Vector2(1f, .1f), .11f), Is.True, "A circle crossing parallel body folds must not be removed.");
    }

    [Test]
    public void UncappedLayoutsDoNotHaveEndCaps()
    {
        object layout = NewLayout(2f, .2f, .2f, false);
        Assert.That(
            IsCircleAllowed(layout, new Vector2(-.1f, .1f), .02f),
            Is.False,
            "Closed strips must not create circle anchors on nonexistent end caps.");
        Assert.That(
            IsCircleAllowed(layout, new Vector2(2.1f, .1f), .02f),
            Is.False,
            "Closed strips must not create circle anchors on nonexistent end caps.");
        Assert.That(CountTouchedFaces(layout, new Vector2(-.1f, .1f), .02f), Is.EqualTo(0));
        IList projections = (IList)Invoke(layout, "CalculateProjections", new Vector2(-.1f, .1f), .02f);
        Assert.That(projections.Count, Is.EqualTo(0));

        // Catalog anchors on an uncapped strip live on the four body faces only.
        IList circles = (IList)Invoke(layout, "CalculateAcceptedCircles");
        foreach (object circle in circles)
        {
            string id = Field<string>(circle, "Id");
            Assert.That(Field<Vector2>(circle, "Center").x, Is.GreaterThanOrEqualTo(0f).And.LessThan(2f), $"anchor {id}");
            IList circleProjections = (IList)Field<object>(circle, "Projections");
            foreach (object projection in circleProjections)
                Assert.That(Field<int>(projection, "FaceIndex"), Is.LessThan(4), $"anchor {id}");
        }

        // The capped layout still anchors on the start cap.
        Assert.That(IsCircleAllowed(NewLayout(2f, .2f, .2f, true), new Vector2(-.1f, .1f), .02f), Is.True);
    }

    private static int CountTouchedFaces(object layout, Vector2 center, float footprintRadius)
        => (int)Invoke(layout, "CountTouchedFaces", center, footprintRadius);

    private static bool IsCircleAllowed(object layout, Vector2 center, float footprintRadius)
        => (bool)Invoke(layout, "IsCircleAllowed", center, footprintRadius);

    private static Vector2 ProjectionCenter(IList projections, int faceIndex)
    {
        foreach (object projection in projections)
        {
            if (Field<int>(projection, "FaceIndex") == faceIndex)
                return Field<Vector2>(projection, "Center");
        }

        Assert.Fail($"expected a projection on face {faceIndex}");
        return Vector2.zero;
    }

    private static JArray LoadCatalog()
    {
        Assembly plugin = Assembly.Load("ChromaGLS");
        using Stream stream = plugin.GetManifestResourceStream("ChromaGLS.Settings.menu-light-circles.json")!;
        using StreamReader reader = new(stream);
        return JArray.Parse(reader.ReadToEnd());
    }

    private static object NewLayout(float length, float width, float depth, bool capEnds)
        => Activator.CreateInstance(PluginType("MenuLightSurfaceLayout"), Members, null, new object[] { length, width, depth, capEnds }, null)!;

    private static object NewLight(string name)
    {
        object config = Activator.CreateInstance(PluginType("Config"), true)!;
        Set(config, "MenuLightsJson", "[]");
        object store = Activator.CreateInstance(PluginType("MenuLightStore"), Members, null, new[] { config }, null)!;
        return Invoke(store, "CreateDefault", Enum.Parse(PluginType("MenuLightType"), name));
    }

    private static object Create(object light)
    {
        object enclosure = Activator.CreateInstance(PluginType("FerrofluidGrabEnclosure"), true)!;
        enclosure.GetType().GetField("Radius", Members)!.SetValue(enclosure, 3f);
        enclosure.GetType().GetField("FloorY", Members)!.SetValue(enclosure, 0f);
        enclosure.GetType().GetField("Center", Members)!.SetValue(enclosure, Vector3.zero);
        object?[] arguments = { enclosure, Vector3.zero, Vector3.forward, light, null };
        bool created = (bool)PluginType("MenuLightGeometry").GetMethod("TryCreate", Members)!.Invoke(null, arguments)!;
        Assert.That(created, Is.True, "the floor light must generate geometry");
        return arguments[4]!;
    }

    private static Type PluginType(string name)
        => Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings." + name, true)!;

    private static object Invoke(object instance, string method, params object[] arguments)
        => instance.GetType().GetMethod(method, Members)!.Invoke(instance, arguments)!;

    private static void Set(object instance, string property, object value)
        => instance.GetType().GetProperty(property, Members)!.SetValue(instance, value);

    private static T Field<T>(object instance, string field)
        => (T)instance.GetType().GetField(field, Members)!.GetValue(instance)!;

    private static T Property<T>(object instance, string property)
        => (T)instance.GetType().GetProperty(property, Members)!.GetValue(instance)!;
}

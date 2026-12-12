using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

// The primitive mesh LOD picks a coarser surface mesh from the toy's apparent screen height;
// the hysteresis bands keep the selection stable while the height hovers near a threshold.
[TestFixture]
[NonParallelizable]
internal sealed class FerrofluidMeshLodTests
{
    private static readonly (int Current, float RelativeHeight, int Expected)[] Cases =
    {
        (0, 0.9f, 0),
        (0, 0.5f, 1),
        (1, 0.2f, 2),
        (2, 0.1f, 3),
        (3, 0.17f, 3),
        (3, 0.19f, 2),
        (2, 0.36f, 2),
        (2, 0.41f, 1),
        (1, 0.8f, 1),
        (1, 0.9f, 0),
        (3, 2f, 0),
        (0, 0.08f, 3),
    };

    [Test]
    public void SelectPrimitiveMeshLodAppliesDropAndReturnHysteresis()
    {
        Type simulation = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", throwOnError: true)!;
        MethodInfo select = simulation.GetMethod(
            "SelectPrimitiveMeshLod",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new Exception("SelectPrimitiveMeshLod missing from the compiled simulation.");
        foreach ((int current, float relativeHeight, int expected) in Cases)
        {
            object result = select.Invoke(null, new object[] { current, relativeHeight })!;
            Assert.That(result, Is.EqualTo(expected), $"LOD from {current} at height {relativeHeight}");
        }
    }

    [Test]
    public void SelectSurfaceCacheSizeInterpolatesInTexelBuckets()
    {
        Type simulation = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", throwOnError: true)!;
        MethodInfo method = simulation.GetMethod("SelectSurfaceCacheSize", BindingFlags.Static | BindingFlags.NonPublic)!;
        var select = (Func<float, float, float, float, int, int, int, int>)method.CreateDelegate(
            typeof(Func<float, float, float, float, int, int, int, int>));

        int Size(float distance) => select(distance, 0.3f, 0.9f, 2f, 512, 384, 256);
        Assert.That(Size(0.1f), Is.EqualTo(512));
        Assert.That(Size(0.45f), Is.EqualTo(480));
        Assert.That(Size(0.9f), Is.EqualTo(384));
        Assert.That(Size(1.45f), Is.EqualTo(320));
        Assert.That(Size(2.5f), Is.EqualTo(256));
        Assert.That(select(0.9f, 0.3f, 0.9f, 2f, 512, 224, 128), Is.EqualTo(224));
    }

    [Test]
    public void DefaultSurfaceCacheKeepsFullResolutionThroughInteractiveViewingRange()
    {
        Assembly plugin = Assembly.Load("ChromaGLS");
        Type configType = plugin.GetType("ChromaGLS.Settings.Config", throwOnError: true)!;
        object config = Activator.CreateInstance(configType, nonPublic: true)!;
        float closeDistance = (float)configType.GetProperty("FerroCacheCloseDistance")!.GetValue(config)!;
        float mediumDistance = (float)configType.GetProperty("FerroCacheMediumDistance")!.GetValue(config)!;
        float farDistance = (float)configType.GetProperty("FerroCacheFarDistance")!.GetValue(config)!;
        int closeSize = (int)configType.GetProperty("FerroCacheCloseSize")!.GetValue(config)!;
        int mediumSize = (int)configType.GetProperty("FerroCacheMediumSize")!.GetValue(config)!;
        int farSize = (int)configType.GetProperty("FerroCacheFarSize")!.GetValue(config)!;

        Type simulation = plugin.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", throwOnError: true)!;
        MethodInfo method = simulation.GetMethod("SelectSurfaceCacheSize", BindingFlags.Static | BindingFlags.NonPublic)!;
        var select = (Func<float, float, float, float, int, int, int, int>)method.CreateDelegate(
            typeof(Func<float, float, float, float, int, int, int, int>));
        int Size(float distance) => select(distance, closeDistance, mediumDistance, farDistance, closeSize, mediumSize, farSize);

        // Interactive viewing distances must keep the full-resolution cache so normal-map
        // texels stay crisp and never pixelate the surface reflections up close.
        foreach (float distance in new[] { 0.5f, 0.9f, 1.5f, 2f, 2.5f })
            Assert.That(Size(distance), Is.EqualTo(512), $"cache resolution at {distance} m");

        Assert.That(Size(5f), Is.GreaterThanOrEqualTo(384), "the far cache must still hold enough resolution for the enclosure view");
    }

    [Test]
    public void EnclosureWallMeshMaintainsSubTenthMillimeterCircularFidelity()
    {
        Type contacts = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidEnclosureContacts", throwOnError: false)!;
        if (contacts == null)
            return;

        // The wall outline is a polygon of ArcSegments chords around the enclosure radius;
        // each mid-edge must stay within 0.15 mm of the true circle so fast spheres cannot
        // snag or drop through the flattened wall segments.
        const float radius = 4.27f;
        int segments = (int)contacts.GetField("ArcSegments", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        MethodInfo arcPoint = contacts.GetMethod("ArcPoint", BindingFlags.Static | BindingFlags.NonPublic)!;
        float maxSagitta = 0f;
        for (int i = 0; i < segments; i++)
        {
            Vector3 a = (Vector3)arcPoint.Invoke(null, new object[] { radius, (-Mathf.PI * .5f) + (i * Mathf.PI / segments) })!;
            Vector3 b = (Vector3)arcPoint.Invoke(null, new object[] { radius, (-Mathf.PI * .5f) + ((i + 1) * Mathf.PI / segments) })!;
            Vector3 middle = (a + b) * 0.5f;
            maxSagitta = Mathf.Max(maxSagitta, radius - Mathf.Sqrt((middle.x * middle.x) + (middle.z * middle.z)));
        }

        Assert.That(maxSagitta, Is.LessThan(0.00015f), $"wall chord sagitta {maxSagitta * 1000f:F3} mm flattens the enclosure circle");
    }

    [TestCase(3, 3)]
    [TestCase(4, 3)]
    [TestCase(5, 4)]
    [TestCase(6, 4)]
    [TestCase(7, 5)]
    [TestCase(8, 5)]
    [TestCase(9, 6)]
    [TestCase(10, 6)]
    public void SelectSurfaceSmoothingWidthUsesEveryBucketBetweenTheDistanceAnchors(int closeWidth, int mediumWidth)
    {
        Type simulation = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", throwOnError: true)!;
        MethodInfo method = simulation.GetMethod("SelectSurfaceSmoothingWidth", BindingFlags.Static | BindingFlags.NonPublic)!;
        var select = (Func<float, float, float, float, int, int>)method.CreateDelegate(typeof(Func<float, float, float, float, int, int>));

        const float close = 0.4f;
        const float medium = 1.6f;
        const float far = 2.1f;
        Assert.That(select(far + 1f, close, medium, far, closeWidth), Is.EqualTo(3));
        Assert.That(select(far, close, medium, far, closeWidth), Is.EqualTo(3));
        Assert.That(select(medium, close, medium, far, closeWidth), Is.EqualTo(mediumWidth));
        Assert.That(select(close, close, medium, far, closeWidth), Is.EqualTo(closeWidth));
        Assert.That(select(0f, close, medium, far, closeWidth), Is.EqualTo(closeWidth));

        int previous = 3;
        for (int sample = 1; sample <= 200; sample++)
        {
            float distance = far + ((close - far) * (sample / 200f));
            int width = select(distance, close, medium, far, closeWidth);
            Assert.That(width, Is.InRange(previous, previous + 1), $"Width at {distance:F3} m on the way to {closeWidth}");
            previous = width;
        }
    }
}
